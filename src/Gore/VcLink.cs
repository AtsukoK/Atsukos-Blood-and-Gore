using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.Gore
{
    // Explosion kills tear limbs off (this mod's cut, thrown away from the blast), dead-body blasts, the gore job queues.
    // 1.0.99: everything that linked to Visceral Combat (its head / limb dismemberment shared with ours) is gone: the gore is ours.
    internal static partial class VcLink
    {
        static float nextScan;
        static readonly FieldInfo lastInfo = AccessTools.Field(typeof(Player), "LastDamageInfo");
        const EDamageType Blast = EDamageType.Explosion | EDamageType.GrenadeFragment | EDamageType.Landmine | EDamageType.Artillery | EDamageType.ThermobaricExplosion;

        // a head already taken off (its bone shrunk away)
        internal static bool HeadGone(Player p)
        {
            var h = p?.PlayerBones?.Head?.Original;
            return h != null && h.localScale.x < 0.2f;
        }

        static readonly List<Player> tmp = new List<Player>();
        static readonly HashSet<Player> watched = new HashSet<Player>();

        // 1.0.51 (user: small stutters on explosions): a blast kill's heavy steps (each 10-25 ms: mesh cuts, head explode) used to
        // run in one frame (50-100+ ms with several bodies). Now each is a job; RunJobs does them in order from the next frame on,
        // a new frame after "Explosion gore: work per frame (ms)" is used up. Jobs read positions when they run (bodies fly).
        static readonly Queue<(string What, Action Run)> jobs = new Queue<(string, Action)>();
        static readonly System.Diagnostics.Stopwatch jobWatch = new System.Diagnostics.Stopwatch();
        static double worstJob; static string worstWhat;
        internal static void Later(string what, Action run) => jobs.Enqueue((what, run));
        // 1.0.90 (user: still stutter; log: vest / backpack cuts 20-60 ms in the hit frame): gear holes wait for the next frames,
        // ahead of every other step (they are seen, the lower lods are not)
        static readonly Queue<(string What, Action Run)> soon = new Queue<(string, Action)>();
        internal static void Soon(string what, Action run) => soon.Enqueue((what, run));
        static int Left => jobs.Count + soon.Count;
        internal static bool Busy => Left > 0;

        static void RunJobs()
        {
            if (Left == 0) return;
            jobWatch.Restart();
            double budget = Plugin.GoreFrameMs.Value;
            int n = 0;
            do
            {
                var (what, run) = soon.Count > 0 ? soon.Dequeue() : jobs.Dequeue(); n++;
                double t0 = jobWatch.Elapsed.TotalMilliseconds;
                try { run(); } catch (Exception e) { Plugin.Log.LogWarning($"[Gore] {what}: " + e.Message); }
                double ms = jobWatch.Elapsed.TotalMilliseconds - t0;
                if (ms > worstJob) { worstJob = ms; worstWhat = what; }
                if (ms >= 3.0) Plugin.Detail($"[Gore] {what} took {ms:0.0} ms ({Left} step(s) left for later frames)");
            }
            while (Left > 0 && jobWatch.Elapsed.TotalMilliseconds < budget);
            // 1.0.88: only said when a step was slow (hidden lod holes are steps too now: it was said after every hit)
            if (Left == 0 && n > 0)
            {
                if (worstJob >= 3.0) Plugin.Detail($"[Gore] gore steps done; slowest: {worstWhat} {worstJob:0.0} ms");
                worstJob = 0;
            }
        }

        internal static void Tick()
        {
            RunJobs();   // 1.0.51: before Scan, so a death's steps start the frame after it
            Gibs.Pump();
            float now = Time.time;
            DeadBlastTick();   // 1.0.39
            Scan();   // 1.0.47 (user: grenade gore came late): every frame (was every 0.25 s on top of the host's death word)
        }

        // deaths: watched while alive; an explosion kill tears limbs off
        static void Scan()
        {
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null) { watched.Clear(); return; }
            var alive = gw.AllAlivePlayersList;
            if (alive != null) foreach (var p in alive) if (p != null && !p.IsYourPlayer) watched.Add(p);
            if (watched.Count == 0) return;
            tmp.Clear();
            foreach (var p in watched) if (p == null || p.HealthController == null || !p.HealthController.IsAlive) tmp.Add(p);
            foreach (var p in tmp)
            {
                watched.Remove(p);
                if (p == null) continue;
                try { OnDeath(p); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] explosion limbs: " + e.Message); }
            }
        }

        static bool IsBlast(Player p, out DamageInfo di)
        {
            di = default; bool has = false;
            try { if (lastInfo != null) { di = (DamageInfo)lastInfo.GetValue(p); has = true; } } catch { }
            return (p.LastDamageType & Blast) != 0 || (has && (di.DamageType & Blast) != 0);
        }

        static readonly List<BodyPartCollider> limbCols = new List<BodyPartCollider>();
        static void OnDeath(Player p)
        {
            if (Plugin.Flesh == null) return;
            bool limbs = Plugin.Dismember.Value && Plugin.BlastLimbs.Value, chest = Plugin.Cutting && Plugin.BlastOpens.Value;
            if (!limbs && !chest) return;
            EDamageType t = p.LastDamageType;
            DamageInfo di = default; bool has = false;
            try { if (lastInfo != null) { di = (DamageInfo)lastInfo.GetValue(p); has = true; } } catch { }
            if ((t & Blast) == 0 && !(has && (di.DamageType & Blast) != 0)) return;
            // 1.2.90 (log: every blast kill opened the chest 4 times and rolled the limbs twice): the dead-body blast pass (DeadBlast) runs
            // before this death scan in the same frame, already sees the body dead and does the whole blast; it is not done twice
            if (blastDone.TryGetValue(p, out var bt) && Time.time - bt < 1.5f) { Plugin.Detail($"[Gore] explosion kill on {p.Profile?.Nickname}: already done by the blast pass"); return; }
            // 1.2.47 Fika ragdoll sync: one player (the lead) decides the explosion gore and sends it (GoreOps), the rest wait for it
            bool sync = GoreOps.Blasts;
            if (sync && !BodySync.IAmLead) return;
            var eye = Cutter.Eye();
            Vector3 c = p.Position + Vector3.up;
            if (!sync && eye != null && (eye.position - c).sqrMagnitude > 120f * 120f) return;
            bool known = has && di.MasterOrigin != Vector3.zero && (di.MasterOrigin - c).sqrMagnitude < 30f * 30f;
            Vector3 src = known ? di.MasterOrigin : has && di.Direction.sqrMagnitude > 0.01f ? c - di.Direction.normalized * 2f : c + UnityEngine.Random.onUnitSphere * 2f;
            // 1.0.44 (log: a 40 mm kill measured 13.7 m from its blast: MasterOrigin is where it was FIRED from for launcher rounds):
            // the real explosion point (Grenade.Explosion, remembered) always wins when there is one
            if (Ragdolls.RecentBlast(c, out var rb, out _)) { src = rb; known = true; }   // 1.0.18
            int seed = GoreOps.NewSeed();
            if (sync) { GoreOps.SendBlast(p, src, known, false, 0f, seed); BodySync.Claim(p, "explosion kill"); }
            BodyBlast(p, src, known, false, 0f, seed, true, sync);
        }

        // 1.2.47: one body's explosion gore (killed by the blast, or dead 'd' m from it), each step with its own random seed so that
        // every machine given the same seed does the same (GoreOps)
        // 1.2.91.29 (user: the halves of a body are not in step): whether a body is cut in half hung on distances measured on each machine
        // (the body lies a little different everywhere), so one had two halves and the other a whole body pulled to both places. Now only
        // the machine that decides the blast rolls it and, if it happens, says so (op 2); 'half' false = wait for that word.
        internal static void BodyBlast(Player p, Vector3 src, bool known, bool dead, float d, int seed, bool half = true, bool tell = false, Vector3? thrownFrom = null)
        {
            if (p == null) return;
            // 1.2.91.30: the steps run over the next frames while the body is thrown by the same blast: the blast goes along with the body
            // (as it was seen from it), so distances and the side facing it stay right. Where things are thrown to: from the real place.
            Vector3 real = thrownFrom ?? src, src0 = src;
            var an = GoreOps.Anchor(p); bool whole = !Cutter.IsHalved(p);
            Vector3 local = an.InverseTransformPoint(src);
            Vector3 At() => whole && an != null && !Cutter.IsHalved(p) ? an.TransformPoint(local) : src0;
            if (!dead) killDone[p] = Time.time;
            blastDone[p] = Time.time;   // 1.0.39: the dead-body blast pass leaves this one alone
            bool limbs = Plugin.Dismember.Value && Plugin.BlastLimbs.Value, chest = Plugin.Cutting && Plugin.BlastOpens.Value;
            // 1.0.51: as jobs, spread over the next frames (RunJobs)
            Later(dead ? "upper body blast (dead)" : "upper body blast", () => GoreOps.Seeded(seed, () =>
            {
                if (p == null) return;
                src = At();
                bool upper = false;
                try { upper = UpperBlast(p, src, known, dead); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] upper body blast: " + e.Message); }
                if (upper) return;
                if (chest && (!dead || d < 3f)) { try { BlastOpen(p, src, known); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast opening: " + e.Message); } }
                if (Plugin.Dismember.Value && (!dead || d < 3f)) Later("head blast", () => GoreOps.Seeded(seed + 3, () => { try { if (p != null) HeadBlast(p, At(), known); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] head blast: " + e.Message); } }));
                if (Plugin.Dismember.Value) Later(dead ? "cut in half (dead)" : "cut in half", () => GoreOps.Seeded(seed + 1, () => { if (p == null || !half) return; Vector3 s = At(); if (Half(p, s, known, dead, real) && tell) GoreOps.SendHalf(p, s, seed + 1, real); }));
            }));
            if (limbs) GoreOps.Seeded(seed + 2, () => TearLimbs(p, src0, known, dead ? "blast on a dead body" : "explosion kill", real));
        }

        // 1.2.91 (user: heads stayed whole in most explosions; the upper body blast needs the blast by the head, a grenade lies on the floor):
        // a blast kill also blows part of the head away, on the side facing the blast, by chance (closer = likelier and more of it)
        static void HeadBlast(Player p, Vector3 src, bool known)
        {
            if (HeadGone(p)) return;
            var head = p.PlayerBones?.Head?.Original;
            if (head == null) return;
            var b = Cutter.Get(p);
            if (Cutter.AlreadyOff(b, head) || (head.parent != null && Cutter.AlreadyOff(b, head.parent))) return;
            float d = Vector3.Distance(head.position, src);
            float chance = Mathf.Clamp01(Plugin.BlastHeadChance.Value) * Mathf.Clamp01((3.5f - d) / 2.5f) * (known ? 1f : 0.6f);
            if (UnityEngine.Random.value > chance) { Plugin.Detail($"[Gore] head blast on {p.Profile?.Nickname}: roll said no ({d:0.0} m, chance {chance:0.00})"); return; }
            float near = Mathf.Clamp01((3.5f - d) / 3f);
            Vector3 dir = head.position - src; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.down;
            float oldPunch = Head.Punch, oldShare = Head.BlowShare;
            Head.Punch = Mathf.Lerp(1.3f, 2.0f, near);
            Head.BlowShare = Mathf.Lerp(0.22f, 0.5f, near) * UnityEngine.Random.Range(0.85f, 1.15f);
            try
            {
                // the same burst as a killing head shot (blowout, brain / skull pieces, gush, head blood), out of the side away from the blast
                Head.Chunks(p, b, head, head.position + dir * 0.08f, dir, Head.Punch, true, true);
                Plugin.Detail($"[Gore] head blast on {p.Profile?.Nickname}: blown open ({d:0.0} m, share {Head.BlowShare:0.00})");
            }
            finally { Head.Punch = oldPunch; Head.BlowShare = oldShare; }
        }

        static int TearLimbs(Player p, Vector3 src, bool known, string what, Vector3 from)
        {
            limbCols.Clear();
            foreach (var bpc in p.GetComponentsInChildren<BodyPartCollider>(false))
                switch (bpc.BodyPartColliderType)
                {
                    case EBodyPartColliderType.LeftThigh: case EBodyPartColliderType.RightThigh:
                    case EBodyPartColliderType.LeftCalf: case EBodyPartColliderType.RightCalf:
                    case EBodyPartColliderType.LeftUpperArm: case EBodyPartColliderType.RightUpperArm:
                    case EBodyPartColliderType.LeftForearm: case EBodyPartColliderType.RightForearm:
                        limbCols.Add(bpc); break;
                }
            // nearest the blast first (a little shuffled)
            limbCols.Sort((a, b) => Score(a, src).CompareTo(Score(b, src)));
            int cut = 0, max = Plugin.BlastLimbMax.Value;
            foreach (var bpc in limbCols)
            {
                if (cut >= max) break;
                var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                if (col == null || !col.enabled) continue;
                Vector3 lc = col.bounds.center;
                float d = Vector3.Distance(lc, src);
                float chance = Mathf.Clamp01(Plugin.BlastLimbChance.Value * Plugin.DismemberEase.Value) * Mathf.Clamp01((6f - d) / 4f) * (known ? 1f : 0.6f);
                if (UnityEngine.Random.value > chance) continue;
                // 1.0.2 (user: limbs should fly the way the blast pushes them): harder the closer it was, mostly away from the blast
                float push = Mathf.Lerp(6f, 3f, Mathf.Clamp01(d / 6f)) * UnityEngine.Random.Range(0.85f, 1.15f) * Plugin.BlastThrow.Value;
                float place = UnityEngine.Random.Range(0.35f, 0.75f);
                cut++;
                // 1.0.51: each cut its own job (a later frame); where the limb is now is read then
                Later("limb off (" + what + ")", () =>
                {
                    if (p == null || col == null || !col.enabled) return;
                    Vector3 lc2 = col.bounds.center;
                    Vector3 away = lc2 - from; away = away.sqrMagnitude > 1e-4f ? away.normalized : UnityEngine.Random.onUnitSphere;
                    Cutter.Sever(p, col.transform, lc2, (away + Vector3.up * 0.35f).normalized, Mathf.Max(push, 0.5f), place);
                });
            }
            Plugin.Detail($"[Gore] {what} on {p.Profile?.Nickname}: {cut} limb(s) to tear off{(known ? "" : " (blast origin not known)")}");
            return cut;
        }

        // 1.0.18 (user): in cut mode a blast kill tears the chest / belly open on the side facing the blast (a big opening: ribs and
        // guts show); the closer the blast, the bigger, and very close ones open both the chest and the belly
        static void BlastOpen(Player p, Vector3 src, bool known)
        {
            BodyPartCollider up = null, low = null;
            foreach (var bpc in p.GetComponentsInChildren<BodyPartCollider>(false))
            {
                if (bpc.BodyPartColliderType == EBodyPartColliderType.RibcageUp) up = bpc;
                else if (bpc.BodyPartColliderType == EBodyPartColliderType.RibcageLow) low = bpc;
            }
            var first = up ?? low; if (first == null) return;
            var col0 = first.Collider != null ? first.Collider : first.GetComponent<Collider>();
            if (col0 == null) return;
            float d = Vector3.Distance(col0.bounds.center, src);
            // 1.0.21 (user: blasts still opened nothing; log: one "too far" at 8.1 m, the rest lost the distance-scaled chance roll):
            // every blast kill opens the body, at any distance: an enormous cut over the chest AND the belly on the side facing the blast
            // (front, side or back), together baring that whole side of the torso. Closer = a little bigger still.
            float near = Mathf.Clamp01((8f - d) / 7f);
            if (UnityEngine.Random.value > Mathf.Clamp01(Plugin.BlastOpenChance.Value)) { Plugin.Detail("[Gore] blast opening: chance roll said no"); return; }
            var b = Cutter.Get(p);
            Plugin.Detail($"[Gore] blast opening on {p.Profile?.Nickname}: blast {d:0.0} m{(known ? "" : " (side guessed)")}");
            // 1.0.87: the insides first, as their own step (the first opening of a body built them in the same step as its cut)
            if (b.Torso == null) { var fb = first.transform; Later("blast opening: insides", () => { if (p != null) Torso.Prepare(p, b, fb); }); }
            // 1.2.90 (user: wants to see the whole ribcage a lot of the time, like the old blasts): by chance the chest opening is a big one
            bool bigRib = up != null && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BlastRibChance.Value);
            // 1.2.91.47 (user): or the belly blown open (big, the chest left whole) with guts hanging out of it, on the side facing the blast
            bool gutsOut = low != null && Plugin.BlastGuts != null && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BlastGuts.Value);
            if (gutsOut) { bigRib = false; Plugin.Detail($"[Gore] blast opening on {p.Profile?.Nickname}: the belly with hanging guts"); }
            foreach (var bpc0 in new[] { up, low })
            {
                var bpc = bpc0;
                if (bpc == null || gutsOut && bpc == up) continue;
                bool big = bigRib && bpc == up || gutsOut;
                // 1.0.51: each opening its own job (a later frame); read where the body is then
                Later("blast opening", () =>
                {
                    if (p == null || bpc == null) return;
                    var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                    if (col == null) return;
                    Vector3 cc = col.bounds.center;
                    Vector3 toward = src - cc; toward.y *= 0.3f;   // mostly the side facing it, not the top / bottom
                    if (toward.sqrMagnitude < 1e-4f) toward = p.Transform.forward;
                    toward.Normalize();
                    Vector3 at = col.ClosestPoint(cc + toward * 1f);
                    if ((at - cc).sqrMagnitude < 1e-4f) at = cc + toward * 0.12f;
                    // 1.2.88 (user: blasts cut away too much, bodies see-through): a blast opening is a normal wound now, sized like a big
                    // round's first opening (about 5-8 cm radius at the default sizes), not the old 17-21 cm ones; the size setting still scales it
                    float bp = Mathf.Lerp(1.8f, 2.6f, near) * Mathf.Pow(Plugin.BlastOpenSize.Value, 0.77f);
                    // the big one: the old blast size path (size != 1), ~0.11-0.126 m radius at the default sizes, held under the arms
                    float bs = big ? Mathf.Lerp(0.88f, 0.98f, near) * Plugin.BlastOpenSize.Value : 1f;
                    if (big && Mathf.Abs(bs - 1f) < 0.001f) bs = 0.999f;
                    if (big) Plugin.Detail($"[Gore] blast opening on {p.Profile?.Nickname}: the big ribcage one");
                    bool opened = Torso.OpenAt(p, b, bpc.transform, at, toward, -toward, big ? 1.5f : bp, bs);
                    if (opened) ArmsInOpening(p, b, at, toward, src);   // 1.2.91
                    if (opened) { BlastGibs(bpc.transform, at, toward, near); int bo = Torso.BlastOut(b, toward, near); if (bo > 0) Plugin.Detail($"[Gore] blast threw {bo} real rib / organ pieces out"); }
                    if (opened && gutsOut) HangGuts(p, bpc.transform, at, toward, b);   // 1.2.91.47
                });
            }
        }

        // 1.2.91.47 (user: ".50 cal + .338 body blowouts, like the grenade, only on the part the bullet hits"): the chest (or belly) blown open
        // where the round went in and, bigger, where it came out, rib / organ pieces and gibs thrown out of the exit; a belly one can leave
        // guts hanging out of the exit. Spread over frames like the blasts (Later); every random step under its own seed (Fika, replays)
        internal static void BulletBlowout(Player p, GoreBody b, bool belly, Vector3 inAt, Vector3 dir, Vector3 outAt, bool guts, int seed)
        {
            BodyPartCollider up = null, low = null;
            foreach (var bpc in p.GetComponentsInChildren<BodyPartCollider>(false))
            {
                if (bpc.BodyPartColliderType == EBodyPartColliderType.RibcageUp) up = bpc;
                else if (bpc.BodyPartColliderType == EBodyPartColliderType.RibcageLow) low = bpc;
            }
            var part = (belly ? low : up) ?? up ?? low; if (part == null) return;
            var bone = part.transform;
            Vector3 lIn = bone.InverseTransformPoint(inAt), lOut = bone.InverseTransformPoint(outAt), lDir = bone.InverseTransformDirection(dir);
            if (b.Torso == null) Later("bullet blowout: insides", () => { if (p != null && bone != null) Torso.Prepare(p, b, bone); });
            Later("bullet blowout: entry", () => GoreOps.Seeded(seed, () =>
            {
                if (p == null || bone == null) return;
                Vector3 d = bone.TransformDirection(lDir).normalized, at = bone.TransformPoint(lIn);
                Torso.OpenAt(p, b, bone, at, -d, d, 2.0f);
            }));
            Later("bullet blowout: exit", () => GoreOps.Seeded(seed + 1, () =>
            {
                if (p == null || bone == null) return;
                Vector3 d = bone.TransformDirection(lDir).normalized, at = bone.TransformPoint(lOut);
                float bs = belly ? 0.92f : UnityEngine.Random.Range(0.9f, 0.98f);
                bool opened = Torso.OpenAt(p, b, bone, at, d, -d, 1.5f, bs * Plugin.BlastOpenSize.Value);
                if (!opened) return;
                ArmsInOpening(p, b, at, d, at - d);
                BlastGibs(bone, at, d, 0.8f);
                int bo = Torso.BlastOut(b, d, 0.8f); if (bo > 0) Plugin.Detail($"[Gore] bullet blowout threw {bo} real rib / organ pieces out");
                if (guts) HangGuts(p, bone, at, d, b);
            }));
        }

        // 1.2.91.47: guts hanging out of a belly opening (out along n, the way it faces: front, side or back), the torso split's ropes
        static void HangGuts(Player p, Transform bone, Vector3 at, Vector3 n, GoreBody b)
        {
            float r = b?.Torso != null ? Mathf.Clamp(b.Torso.R, 0.05f, 0.1f) : 0.07f;
            Vector3 C = at - n * 0.03f;
            int count = UnityEngine.Random.Range(2, 4);
            var g = GutRope.Spawn(bone, C, (n + Vector3.down * 0.35f).normalized, r, count, n * 0.8f);
            Plugin.Detail($"[Gore] guts hanging out of the belly of {p.Profile?.Nickname}: {(g != null ? count + " strips" : "not made (no model)")}");
        }

        // 1.2.91 (user: a blast opening that reaches an arm should take the arm off, not cut its sleeve see-through): an upper arm / forearm
        // lying in the opening (within its radius sideways, from 8 cm under the skin to 12 cm out) is torn off at that spot
        static int ArmsInOpening(Player p, GoreBody b, Vector3 at, Vector3 n, Vector3 src)
        {
            if (!Plugin.Dismember.Value || b?.Torso == null) return 0;
            float r = Mathf.Max(b.Torso.R, 0.04f) * 1.25f;
            int took = 0;
            foreach (var bpc in p.GetComponentsInChildren<BodyPartCollider>(false))
            {
                var ty = bpc.BodyPartColliderType;
                if (ty != EBodyPartColliderType.LeftUpperArm && ty != EBodyPartColliderType.RightUpperArm && ty != EBodyPartColliderType.LeftForearm && ty != EBodyPartColliderType.RightForearm) continue;
                var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                if (col == null || !col.enabled) continue;
                Vector3 cp = col.ClosestPoint(at);
                Vector3 d = cp - at; float along = Vector3.Dot(d, n);
                if (along < -0.08f || along > 0.12f || (d - n * along).magnitude > r) continue;
                Vector3 away = cp - src; away = away.sqrMagnitude > 1e-4f ? away.normalized : n;
                var ct = col.transform; Vector3 at2 = cp;
                took++;
                Plugin.Detail($"[Gore] blast opening on {p.Profile?.Nickname} reached the arm {ct.name}: torn off");
                Later("arm in the opening", () => { if (p != null && ct != null) Cutter.Sever(p, ct, at2, (away + Vector3.up * 0.3f).normalized, 3f * Plugin.BlastThrow.Value); });
            }
            return took;
        }

        // 1.0.18 (user): the old rib pieces, gut pieces, bone shards and meat fly out of a blast opening, away from the blast
        // 1.0.23 (user: a bunch of bloody organ gibs exploding out of the chest): mostly gut pieces and meat, some rib pieces and bone
        // shards, burst OUT of the opening (towards the blast side, up and spread), some thrown through and out the far side; a blood
        // spray and a pour from the opening with them. Every piece leaves wet marks where it lands (GibBlood).
        static void BlastGibs(Transform bone, Vector3 at, Vector3 toward, float near)
        {
            if (!Plugin.BlastGibs.Value) return;
            float k = Plugin.BlastGibCount.Value;
            Vector3 o = at + toward * 0.05f;
            void Throw(Gibs.Kind kind, int n, float s0, float s1, float v0, float v1)
            {
                n = Mathf.RoundToInt(n * k);
                for (int i = 0; i < n; i++)
                {
                    Vector3 d = (UnityEngine.Random.value < 0.75f ? toward : -toward) * 0.8f + Vector3.up * UnityEngine.Random.Range(0.2f, 1f) + UnityEngine.Random.insideUnitSphere * 0.8f;
                    Gibs.Spawn(kind, o + UnityEngine.Random.insideUnitSphere * 0.08f, d.normalized * UnityEngine.Random.Range(v0, v1) * (0.75f + 0.5f * near), UnityEngine.Random.Range(s0, s1));
                }
            }
            Throw(Gibs.Kind.Guts, 6 + Mathf.RoundToInt(near * 5f), 0.35f, 0.65f, 2.5f, 6f);
            Throw(Gibs.Kind.Meat, 5 + Mathf.RoundToInt(near * 4f), 0.5f, 1.0f, 3f, 7f);
            Throw(Gibs.Kind.Torso, 2 + Mathf.RoundToInt(near * 2f), 0.55f, 0.85f, 2f, 5f);
            Throw(Gibs.Kind.Bone, 3 + Mathf.RoundToInt(near * 3f), 0.12f, 0.25f, 3f, 8f);
            try
            {
                Blood.HeadBlood(at, (toward + Vector3.up * 0.4f).normalized, 1.2f + 0.6f * near, bone);
                Blood.Gush(bone, at, toward, 1.2f + 0.4f * near);
            }
            catch { }
        }

        static float Score(BodyPartCollider bpc, Vector3 src)
        {
            var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
            return (col != null ? Vector3.Distance(col.bounds.center, src) : 99f) + UnityEngine.Random.Range(0f, 0.6f);
        }
    }
}
