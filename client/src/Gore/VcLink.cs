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
    internal static partial class VcLink
    {
        static float nextScan;
        const EDamageType Blast = EDamageType.Explosion | EDamageType.GrenadeFragment | EDamageType.Landmine | EDamageType.Artillery | EDamageType.ThermobaricExplosion;

        internal static bool HeadGone(Player p)
        {
            var h = p?.PlayerBones?.Head?.Original;
            return h != null && h.localScale.x < 0.2f;
        }

        static readonly List<Player> tmp = new List<Player>();
        static readonly HashSet<Player> watched = new HashSet<Player>(Atsuko.BloodFlow.Spt5.PtrEq<Player>.I);

        static readonly Queue<(string What, Action Run)> jobs = new Queue<(string, Action)>();
        static readonly System.Diagnostics.Stopwatch jobWatch = new System.Diagnostics.Stopwatch();
        static double worstJob; static string worstWhat;
        internal static void Later(string what, Action run) => jobs.Enqueue((what, run));
        static readonly Queue<(string What, Action Run)> soon = new Queue<(string, Action)>();
        internal static void Soon(string what, Action run) => soon.Enqueue((what, run));
        static readonly Queue<(string What, Action Run)> main = new Queue<(string, Action)>();
        internal static bool OldOrder;
        static float mainFrom = -1f; static int mainFrame, mainN;
        internal static void First(string what, Action run)
        {
            if (mainFrom < 0f) { mainFrom = Time.realtimeSinceStartup; mainFrame = Time.frameCount; mainN = 0; }
            mainN++;
            if (OldOrder) { jobs.Enqueue((what, () => { try { run(); } finally { mainN--; if (mainN == 0) MainDone(); } })); return; }
            main.Enqueue((what, run));
        }
        static void MainDone()
        {
            Plugin.Detail($"[Gore] explosion: limbs, halves, heads and openings done {(Time.realtimeSinceStartup - mainFrom) * 1000f:0} ms / {Time.frameCount - mainFrame} frame(s) after the first was asked for ({jobs.Count + soon.Count} small step(s) follow)");
            mainFrom = -1f;
        }
        static int Left => jobs.Count + soon.Count + main.Count;
        internal static bool Busy => Left > 0;

        static readonly int sT_explosion_jobs = Atsuko.Gore.Steps.Id("explosion jobs");
        static int heldJobs;
        static void RunJobs()
        { long __st1 = Atsuko.Gore.Steps.T0(); try {
            if (Left == 0) return;
            bool act = main.Count > 0;
            if (!act && Atsuko.BloodFlow.FrameShare.HitNow && heldJobs < 3) { heldJobs++; return; }
            heldJobs = 0;
            jobWatch.Restart();
            double budget = act ? Mathf.Max(Plugin.BlastNowMs.Value, Plugin.GoreFrameMs.Value) : Atsuko.BloodFlow.FrameShare.OfFollow(Plugin.GoreFrameMs.Value);
            int n = 0;
            do
            {
                bool m = main.Count > 0; var (what, run) = m ? main.Dequeue() : soon.Count > 0 ? soon.Dequeue() : jobs.Dequeue(); n++;
                double t0 = jobWatch.Elapsed.TotalMilliseconds;
                try { run(); } catch (Exception e) { Plugin.Log.LogWarning($"[Gore] {what}: " + e.Message); }
                if (m && main.Count == 0) { MainDone(); act = false; budget = Plugin.GoreFrameMs.Value; }
                double ms = jobWatch.Elapsed.TotalMilliseconds - t0;
                if (ms > worstJob) { worstJob = ms; worstWhat = what; }
                if (ms >= 3.0) Plugin.Detail($"[Gore] {what} took {ms:0.0} ms ({Left} step(s) left for later frames)");
            }
            while (Left > 0 && jobWatch.Elapsed.TotalMilliseconds < budget);
            Atsuko.BloodFlow.FrameShare.Follow(jobWatch.Elapsed.TotalMilliseconds);
            if (Left == 0 && n > 0)
            {
                if (worstJob >= 3.0) Plugin.Detail($"[Gore] gore steps done; slowest: {worstWhat} {worstJob:0.0} ms");
                worstJob = 0;
            }
        } finally { Atsuko.Gore.Steps.Add(sT_explosion_jobs, __st1); } }

        internal static void Tick()
        {
            RunJobs();
            Gibs.Pump();
            float now = Time.time;
            DeadBlastTick();
            Scan();
        }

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
            try { di = p.LastDamageInfo; has = true; } catch { }
            return (p.LastDamageType & Blast) != 0 || (has && (di.DamageType & Blast) != 0) || CoreKill(p, has, di);
        }

        internal static bool CoreKill(Player p, bool has, DamageInfo di)
        {
            const EDamageType shot = EDamageType.Bullet;
            if (p == null || !has || (di.DamageType & shot) == 0 && (p.LastDamageType & shot) == 0) return false;
            return GoreOps.ExplosiveAmmo(di.SourceId) && Ragdolls.JustBlasted(p.Position + Vector3.up, 4.5f, 1.5f);
        }

        static readonly List<BodyPartCollider> limbCols = new List<BodyPartCollider>();
        static void OnDeath(Player p)
        {
            if (Plugin.Flesh == null) return;
            bool limbs = Plugin.Dismember.Value && Plugin.BlastLimbs.Value, chest = Plugin.Cutting && Plugin.BlastOpens.Value;
            if (!limbs && !chest) return;
            EDamageType t = p.LastDamageType;
            DamageInfo di = default; bool has = false;
            try { di = p.LastDamageInfo; has = true; } catch { }
            bool core = false;
            if ((t & Blast) == 0 && !(has && (di.DamageType & Blast) != 0)) { core = CoreKill(p, has, di); if (!core) return; }
            if (blastDone.TryGetValue(p, out var bt) && Time.time - bt < 1.5f) { Plugin.Detail($"[Gore] explosion kill on {p.Profile?.Nickname}: already done by the blast pass"); return; }
            bool sync = GoreOps.Blasts;
            if (sync && !BodySync.IAmLead) return;
            var eye = Cutter.Eye();
            Vector3 c = p.Position + Vector3.up;
            if (!sync && eye != null && (eye.position - c).sqrMagnitude > 120f * 120f) return;
            bool known = has && di.MasterOrigin != Vector3.zero && (di.MasterOrigin - c).sqrMagnitude < 30f * 30f;
            Vector3 src = known ? di.MasterOrigin : has && di.Direction.sqrMagnitude > 0.01f ? c - di.Direction.normalized * 2f : c + UnityEngine.Random.onUnitSphere * 2f;
            if (Ragdolls.RecentBlast(c, out var rb, out _)) { src = rb; known = true; }
            int seed = GoreOps.NewSeed(); float pw = Ragdolls.Power(src);
            if (core) Plugin.Detail($"[Gore] {p.Profile?.Nickname}: a bullet kill by an explosive weapon, done as an explosion kill");
            if (sync) { GoreOps.SendBlast(p, src, known, false, 0f, seed, null, pw); BodySync.Claim(p, "explosion kill"); }
            BodyBlast(p, src, known, false, 0f, seed, true, sync, null, pw);
        }

        internal static void BodyBlast(Player p, Vector3 src, bool known, bool dead, float d, int seed, bool half = true, bool tell = false, Vector3? thrownFrom = null, float pw = 1f)
        {
            if (p == null) return;
            BodyFreeze.Wake(p);
            if (pw > 1.01f) Plugin.Detail($"[Gore] blast power on {p.Profile?.Nickname}: x{pw:0.00} (distances count as that much shorter)");
            Vector3 real = thrownFrom ?? src, src0 = src;
            var an = GoreOps.Anchor(p); bool whole = !Cutter.IsHalved(p);
            Vector3 local = an.InverseTransformPoint(src);
            Vector3 At() => whole && an != null && !Cutter.IsHalved(p) ? Fast.TPoint(an, local) : src0;
            if (!dead) killDone[p] = Time.time;
            blastDone[p] = Time.time;
            bool limbs = Plugin.Dismember.Value && Plugin.BlastLimbs.Value, chest = Plugin.Cutting && Plugin.BlastOpens.Value;
            if (VoxBody.Solid && Cutter.IsHalved(p)) Later("blast on halves", () => { if (p != null) Cutter.BlastHalves(p, Cutter.Get(p), real); });
            if (!OldOrder) Gibs.Hurry();
            First(dead ? "upper body blast (dead)" : "upper body blast", () => GoreOps.Seeded(seed, () =>
            {
                if (p == null) return;
                src = At();
                bool upper = false;
                try { upper = UpperBlast(p, src, known, dead, pw); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] upper body blast: " + e.Message); }
                if (upper) return;
                if (chest && (!dead || d < 3f * pw)) { try { BlastOpen(p, src, known, pw); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast opening: " + e.Message); } }
                if (Plugin.Dismember.Value && (!dead || d < 3f * pw)) First("head blast", () => GoreOps.Seeded(seed + 3, () => { try { if (p != null) HeadBlast(p, At(), known, pw); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] head blast: " + e.Message); } }));
                if (Plugin.Dismember.Value) First(dead ? "cut in half (dead)" : "cut in half", () => GoreOps.Seeded(seed + 1, () => { if (p == null || !half) return; Vector3 s = At(); if (Half(p, s, known, dead, real, pw) && tell) GoreOps.SendHalf(p, s, seed + 1, real); }));
            }));
            if (limbs) GoreOps.Seeded(seed + 2, () => TearLimbs(p, src0, known, dead ? "blast on a dead body" : "explosion kill", real, pw));
        }

        static void HeadBlast(Player p, Vector3 src, bool known, float pw)
        {
            if (HeadGone(p)) return;
            var head = p.PlayerBones?.Head?.Original;
            if (head == null) return;
            var b = Cutter.Get(p);
            if (Cutter.AlreadyOff(b, head) || (head.parent != null && Cutter.AlreadyOff(b, head.parent))) return;
            float d = Vector3.Distance(head.position, src) / pw;
            float chance = Mathf.Clamp01(Plugin.BlastHeadChance.Value) * Mathf.Clamp01((3.5f - d) / 2.5f) * (known ? 1f : 0.6f);
            if (UnityEngine.Random.value > chance) { Plugin.Detail($"[Gore] head blast on {p.Profile?.Nickname}: roll said no ({d:0.0} m, chance {chance:0.00})"); return; }
            float near = Mathf.Clamp01((3.5f - d) / 3f);
            Vector3 dir = head.position - src; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.down;
            float oldPunch = Head.Punch, oldShare = Head.BlowShare;
            Head.Punch = Mathf.Lerp(1.3f, 2.0f, near);
            Head.BlowShare = Mathf.Lerp(0.22f, 0.5f, near) * UnityEngine.Random.Range(0.85f, 1.15f);
            try
            {
                Head.Chunks(p, b, head, head.position + dir * 0.08f, dir, Head.Punch, true, true);
                Plugin.Detail($"[Gore] head blast on {p.Profile?.Nickname}: blown open ({d:0.0} m, share {Head.BlowShare:0.00})");
            }
            finally { Head.Punch = oldPunch; Head.BlowShare = oldShare; }
        }

        static int TearLimbs(Player p, Vector3 src, bool known, string what, Vector3 from, float pw)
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
            limbCols.Sort((a, b) => Score(a, src).CompareTo(Score(b, src)));
            int cut = 0, max = Mathf.RoundToInt(Plugin.BlastLimbMax.Value * pw);
            foreach (var bpc in limbCols)
            {
                if (cut >= max) break;
                var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                if (col == null || !col.enabled) continue;
                Vector3 lc = col.bounds.center;
                float d = Vector3.Distance(lc, src) / pw;
                float chance = Mathf.Clamp01(Plugin.BlastLimbChance.Value * Plugin.DismemberEase.Value) * Mathf.Clamp01((6f - d) / 4f) * (known ? 1f : 0.6f);
                if (UnityEngine.Random.value > chance) continue;
                float push = Mathf.Lerp(6f, 3f, Mathf.Clamp01(d / 6f)) * UnityEngine.Random.Range(0.85f, 1.15f) * Plugin.BlastThrow.Value;
                float place = UnityEngine.Random.Range(0.35f, 0.75f);
                cut++;
                First("limb off (" + what + ")", () =>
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

        static void BlastOpen(Player p, Vector3 src, bool known, float pw)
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
            float d = Vector3.Distance(col0.bounds.center, src) / pw;
            float near = Mathf.Clamp01((8f - d) / 7f);
            if (UnityEngine.Random.value > Mathf.Clamp01(Plugin.BlastOpenChance.Value)) { Plugin.Detail("[Gore] blast opening: chance roll said no"); return; }
            var b = Cutter.Get(p);
            Plugin.Detail($"[Gore] blast opening on {p.Profile?.Nickname}: blast {d:0.0} m{(known ? "" : " (side guessed)")}");
            if (VoxBody.Solid && Plugin.SolidBlast.Value > 0f) { SolidBlast(p, b, src, d, near, up, low, pw); return; }
            if (b.Torso == null) { var fb = first.transform; Later("blast opening: insides", () => { if (p != null) Torso.Prepare(p, b, fb); }); }
            bool bigRib = up != null && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BlastRibChance.Value);
            bool gutsOut = low != null && Plugin.BlastGuts != null && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BlastGuts.Value);
            if (gutsOut) { bigRib = false; Plugin.Detail($"[Gore] blast opening on {p.Profile?.Nickname}: the belly with hanging guts"); }
            foreach (var bpc0 in new[] { up, low })
            {
                var bpc = bpc0;
                if (bpc == null || gutsOut && bpc == up) continue;
                bool big = bigRib && bpc == up || gutsOut;
                First("blast opening", () =>
                {
                    if (p == null || bpc == null) return;
                    var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                    if (col == null) return;
                    Vector3 cc = col.bounds.center;
                    Vector3 toward = src - cc; toward.y *= 0.3f;
                    if (toward.sqrMagnitude < 1e-4f) toward = p.Transform.forward;
                    toward.Normalize();
                    Vector3 at = col.ClosestPoint(cc + toward * 1f);
                    if ((at - cc).sqrMagnitude < 1e-4f) at = cc + toward * 0.12f;
                    float bp = Mathf.Lerp(1.8f, 2.6f, near) * Mathf.Pow(Plugin.BlastOpenSize.Value, 0.77f);
                    float bs = big ? Mathf.Lerp(0.88f, 0.98f, near) * Plugin.BlastOpenSize.Value : 1f;
                    if (big && Mathf.Abs(bs - 1f) < 0.001f) bs = 0.999f;
                    if (big) Plugin.Detail($"[Gore] blast opening on {p.Profile?.Nickname}: the big ribcage one");
                    bool opened = Torso.OpenAt(p, b, bpc.transform, at, toward, -toward, big ? 1.5f : bp, bs);
                    if (opened) ArmsInOpening(p, b, at, toward, src);
                    if (opened) { BlastGibs(bpc.transform, at, toward, near); int bo = Torso.BlastOut(b, toward, near); if (bo > 0) Plugin.Detail($"[Gore] blast threw {bo} real rib / organ pieces out"); }
                    if (opened && gutsOut) HangGuts(p, bpc.transform, at, toward, b);
                });
            }
        }

        static void SolidBlast(Player p, GoreBody b, Vector3 src, float d, float near, BodyPartCollider up, BodyPartCollider low, float pw)
        {
            float vio = Plugin.SolidBlast.Value, close = Mathf.Clamp01((3f - d) / 2.4f);
            bool gutsOut = low != null && !b.Halved && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BlastGuts.Value + 0.4f * close * vio);
            Vector3 Facing(Collider col) { Vector3 t = src - col.bounds.center; t.y *= 0.5f; return t.sqrMagnitude > 1e-4f ? t.normalized : p.Transform.forward; }
            Collider Col(BodyPartCollider q) => q == null ? null : q.Collider != null ? q.Collider : q.GetComponent<Collider>();
            foreach (var part in new[] { up, low })
            {
                var bpc = part; if (bpc == null || Cutter.HalfGone(b, bpc.transform)) continue;
                First("solid blast", () =>
                {
                    var col = p != null ? Col(bpc) : null; if (col == null || !col.enabled) return;
                    Vector3 cc = col.bounds.center, to = Facing(col), at = col.ClosestPoint(cc + to); if ((at - cc).sqrMagnitude < 1e-4f) at = cc + to * 0.12f;
                    float size = Mathf.Lerp(0.6f, 1.5f, close) * vio * Plugin.BlastOpenSize.Value * Mathf.Lerp(1f, 1.5f, pw - 1f);
                    VoxBody.Crater(p, b, bpc.transform, at, to, size, Mathf.RoundToInt(Mathf.Lerp(3f, 10f, near) * vio));
                    BlastGibs(bpc.transform, at, to, near);
                    if (gutsOut && bpc == low) { b.GutsOut++; HangGuts(p, bpc.transform, at, to, b); }
                });
            }
            var limbs = new List<BodyPartCollider>();
            foreach (var q in p.GetComponentsInChildren<BodyPartCollider>(false))
                if (q.BodyPartType == EBodyPart.LeftArm || q.BodyPartType == EBodyPart.RightArm || q.BodyPartType == EBodyPart.LeftLeg || q.BodyPartType == EBodyPart.RightLeg) limbs.Add(q);
            int n = limbs.Count == 0 ? 0 : Mathf.RoundToInt(Mathf.Lerp(2f, 9f, close) * vio);
            for (int i = 0; i < n; i++)
            {
                var q = limbs[UnityEngine.Random.Range(0, limbs.Count)]; Vector3 off = UnityEngine.Random.insideUnitSphere; float r = UnityEngine.Random.Range(0.014f, 0.024f) * Mathf.Lerp(0.8f, 1.5f, close);
                Later("solid blast: fragment", () =>
                {
                    var col = p != null ? Col(q) : null; if (col == null || !col.enabled || Cutter.HalfGone(b, q.transform)) return;
                    Vector3 to = Facing(col); VoxBody.Bite(p, b, q.transform, col.ClosestPoint(col.bounds.center + to * 0.3f + off * 0.2f), to, r, 0f, true);
                });
            }
            Plugin.Detail($"[Gore] solid blast on {p.Profile?.Nickname}: {d:0.0} m, {n} fragments in the limbs{(gutsOut ? ", guts out" : "")}");
        }

        static readonly int sT_body_blowout = Atsuko.Gore.Steps.Id("body blowout");
        internal static void BulletBlowout(Player p, GoreBody b, bool belly, Vector3 inAt, Vector3 dir, Vector3 outAt, bool guts, int seed)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            BodyPartCollider up = null, low = null;
            foreach (var bpc in p.GetComponentsInChildren<BodyPartCollider>(false))
            {
                if (bpc.BodyPartColliderType == EBodyPartColliderType.RibcageUp) up = bpc;
                else if (bpc.BodyPartColliderType == EBodyPartColliderType.RibcageLow) low = bpc;
            }
            var part = (belly ? low : up) ?? up ?? low; if (part == null) return;
            var bone = part.transform;
            Vector3 lIn = bone.InverseTransformPoint(inAt), lOut = bone.InverseTransformPoint(outAt), lDir = bone.InverseTransformDirection(dir);
            if (b.Torso == null && !VoxBody.Solid) Later("bullet blowout: insides", () => { if (p != null && bone != null) Torso.Prepare(p, b, bone); });
            Later("bullet blowout: entry", () => GoreOps.Seeded(seed, () =>
            {
                if (p == null || bone == null) return;
                Vector3 d = Fast.TDir(bone, lDir).normalized, at = Fast.TPoint(bone, lIn);
                if (VoxBody.Solid) VoxBody.Crater(p, b, bone, at, -d, 0.6f, 0); else Torso.OpenAt(p, b, bone, at, -d, d, 2.0f);
            }));
            Later("bullet blowout: exit", () => GoreOps.Seeded(seed + 1, () =>
            {
                if (p == null || bone == null) return;
                Vector3 d = Fast.TDir(bone, lDir).normalized, at = Fast.TPoint(bone, lOut);
                float bs = belly ? 0.92f : UnityEngine.Random.Range(0.9f, 0.98f);
                bool opened = VoxBody.Solid ? VoxBody.Crater(p, b, bone, at, d, 1.2f * Plugin.BlastOpenSize.Value, 3) : Torso.OpenAt(p, b, bone, at, d, -d, 1.5f, bs * Plugin.BlastOpenSize.Value);
                if (!opened) return;
                ArmsInOpening(p, b, at, d, at - d);
                BlastGibs(bone, at, d, 0.8f);
                int bo = Torso.BlastOut(b, d, 0.8f); if (bo > 0) Plugin.Detail($"[Gore] bullet blowout threw {bo} real rib / organ pieces out");
                if (guts) HangGuts(p, bone, at, d, b);
            }));
        } finally { Atsuko.Gore.Steps.Add(sT_body_blowout, __st0); } }

        internal static void HangGuts(Player p, Transform bone, Vector3 at, Vector3 n, GoreBody b)
        {
            float r = b?.Torso != null ? Mathf.Clamp(b.Torso.R, 0.05f, 0.1f) : 0.07f;
            Vector3 C = at - n * 0.03f;
            int count = UnityEngine.Random.Range(2, 4);
            var g = GutRope.Spawn(bone, C, (n + Vector3.down * 0.35f).normalized, r, count, n * 0.8f);
            Plugin.Detail($"[Gore] guts hanging out of the belly of {p.Profile?.Nickname}: {(g != null ? count + " strips" : "not made (no model)")}");
        }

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
