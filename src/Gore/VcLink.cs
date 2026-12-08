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
    // 0.9.0 (user, 2026-12-06): Visceral Combat and this mod both blew heads off, sometimes both on one head; when VC took the head (it
    // shrinks the head bone to nothing) the head burst's pieces hung on a bone that was gone and spun round wildly. Now each head gets
    // one or the other: when VC wants a head, a roll ("Head explosion: share left to Visceral Combat") gives it to VC (then this mod
    // leaves that head alone for good) or to this mod (VC is stopped and this mod's burst plays, owed if it has not yet). A head this
    // mod has already burst is never given to VC. Arms and legs: this mod's own cuts; VC's limb dismemberment is stopped (setting).
    // Also: explosion kills tear limbs off (this mod's cut, thrown away from the blast).
    internal static partial class VcLink
    {
        static readonly Dictionary<Player, bool> decided = new Dictionary<Player, bool>();   // true = VC took the head
        static readonly Dictionary<Player, float> owed = new Dictionary<Player, float>();    // our burst owed, until
        static bool patched; static int tries; static float nextTry, nextScan;
        static int vcHeads, ourHeads, vcLimbsStopped;
        static readonly FieldInfo lastInfo = AccessTools.Field(typeof(Player), "LastDamageInfo");
        const EDamageType Blast = EDamageType.Explosion | EDamageType.GrenadeFragment | EDamageType.Landmine | EDamageType.Artillery | EDamageType.ThermobaricExplosion;

        // Visceral Combat shrinks a dismembered part's bones to (nearly) nothing
        internal static bool HeadGone(Player p)
        {
            var h = p?.PlayerBones?.Head?.Original;
            return h != null && h.localScale.x < 0.2f;
        }
        internal static bool VcHead(Player p) => p != null && ((decided.TryGetValue(p, out var v) && v) || HeadGone(p));
        internal static bool Owed(Player p) => p != null && owed.ContainsKey(p);

        static void TryPatch()
        {
            if (patched || tries >= 12 || Time.realtimeSinceStartup < nextTry) return;
            tries++; nextTry = Time.realtimeSinceStartup + 5f;
            try
            {
                var t = AccessTools.TypeByName("VisceralCombat.Combined.Patches.KillPatch");
                if (t == null) { if (tries == 1) Plugin.Log.LogInfo("[Gore] Visceral Combat not found (yet): no head / limb sharing with it"); return; }
                var m = AccessTools.Method(t, "DismemberLimb");
                if (m == null) { Plugin.Log.LogWarning("[Gore] Visceral Combat: DismemberLimb not found"); tries = 99; return; }
                Plugin.H.Patch(m, prefix: new HarmonyMethod(typeof(VcLink), nameof(Pre)));
                patched = true;
                Plugin.Log.LogInfo("[Gore] Visceral Combat dismemberment linked: one head explosion per head, limbs " + (Plugin.VcLimbs.Value ? "left to VC" : "by this mod"));
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] Visceral Combat link: " + e.Message); tries = 99; }
        }

        static bool Pre(Player player, EBodyPart bodyPartType, ref Transform[] affectedLimbs)
        {
            try
            {
                if (player == null || player.IsYourPlayer) return true;
                if (bodyPartType == EBodyPart.Head)
                {
                    if (decided.TryGetValue(player, out var vc)) { if (vc) return true; affectedLimbs = Array.Empty<Transform>(); return false; }
                    var b = Cutter.Find(player);
                    if (b != null && Head.Burst(b))
                    {
                        decided[player] = false;
                        Plugin.Log.LogInfo($"[Gore] VC head explosion on {player.Profile?.Nickname} stopped: already burst by this mod");
                        affectedLimbs = Array.Empty<Transform>(); return false;
                    }
                    vc = UnityEngine.Random.value < Plugin.VcHeadShare.Value;
                    decided[player] = vc;
                    if (vc) vcHeads++; else { ourHeads++; owed[player] = Time.time + (IsBlast(player, out _) ? 0f : 0.35f); }   // 1.0.1: blast kills at once (was 2 s: no head hit ever comes from a grenade)
                    Plugin.Log.LogInfo($"[Gore] head of {player.Profile?.Nickname}: {(vc ? "Visceral Combat's explosion" : "this mod's burst (VC stopped)")} (so far VC {vcHeads}, ours {ourHeads})");
                    if (!vc) affectedLimbs = Array.Empty<Transform>();
                    return vc;
                }
                if (Plugin.VcLimbs.Value) return true;
                if (++vcLimbsStopped <= 5) Plugin.Log.LogInfo($"[Gore] VC limb dismemberment ({bodyPartType}) on {player.Profile?.Nickname} stopped: limbs are this mod's");
                affectedLimbs = Array.Empty<Transform>();
                return false;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] VC prefix: " + e.Message); return true; }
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

        static void RunJobs()
        {
            if (jobs.Count == 0) return;
            jobWatch.Restart();
            double budget = Plugin.GoreFrameMs.Value;
            int n = 0;
            do
            {
                var (what, run) = jobs.Dequeue(); n++;
                double t0 = jobWatch.Elapsed.TotalMilliseconds;
                try { run(); } catch (Exception e) { Plugin.Log.LogWarning($"[Gore] {what}: " + e.Message); }
                double ms = jobWatch.Elapsed.TotalMilliseconds - t0;
                if (ms > worstJob) { worstJob = ms; worstWhat = what; }
                if (ms >= 3.0) Plugin.Log.LogInfo($"[Gore] {what} took {ms:0.0} ms ({jobs.Count} step(s) left for later frames)");
            }
            while (jobs.Count > 0 && jobWatch.Elapsed.TotalMilliseconds < budget);
            if (jobs.Count == 0 && n > 0 && worstJob > 0) { Plugin.Log.LogInfo($"[Gore] blast steps done; slowest so far: {worstWhat} {worstJob:0.0} ms"); }
        }

        internal static void Tick()
        {
            TryPatch();
            RunJobs();   // 1.0.51: before Scan, so a death's steps start the frame after it
            Gibs.Pump();
            float now = Time.time;
            // owed bursts: the killing shot's own gore plays it if it is still waiting; else here, at the last head hit
            if (owed.Count > 0)
            {
                tmp.Clear(); tmp.AddRange(owed.Keys);
                foreach (var p in tmp)
                {
                    if (p == null) { owed.Remove(p); continue; }
                    var b = Cutter.Find(p);
                    if (b != null && Head.Burst(b)) { owed.Remove(p); continue; }
                    if (Shots.Waiting(p)) continue;
                    bool blast = IsBlast(p, out _);
                    if (!blast && (b == null || !b.HasHeadHit) && now < owed[p]) continue;
                    owed.Remove(p);
                    try { OwedBurst(p, b ?? Cutter.Get(p)); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] owed head burst: " + e.Message); }
                }
            }
            DeadBlastTick();   // 1.0.39
            Scan();   // 1.0.47 (user: grenade gore came late): every frame (was every 0.25 s on top of the host's death word)
            if (decided.Count > 200) { tmp.Clear(); foreach (var k in decided.Keys) if (k == null) tmp.Add(k); foreach (var k in tmp) decided.Remove(k); }
        }

        static void OwedBurst(Player p, GoreBody b)
        {
            if (HeadGone(p) || !Plugin.HeadChunks.Value) return;
            var head = p.PlayerBones?.Head?.Original;
            if (head == null) return;
            Vector3 at, dir;
            // 1.0.1: an explosion kill bursts the head away from the blast
            if (IsBlast(p, out var bdi) && (!b.HasHeadHit))
            {
                Vector3 src = bdi.MasterOrigin != Vector3.zero && (bdi.MasterOrigin - head.position).sqrMagnitude < 30f * 30f ? bdi.MasterOrigin
                            : bdi.Direction.sqrMagnitude > 0.01f ? head.position - bdi.Direction.normalized * 2f : head.position - Vector3.up;
                dir = (head.position - src).normalized; at = head.position - dir * 0.06f;
            }
            else if (b.HasHeadHit) { at = head.TransformPoint(b.HeadAt); dir = head.TransformDirection(b.HeadDir).normalized; }
            else
            {
                var eye = Cutter.Eye();
                at = head.position; dir = eye != null ? (head.position - eye.position).normalized : -head.forward;
            }
            Head.Punch = 1.2f;
            Head.Chunks(p, b, head, at, dir, Mathf.Max(b.HeadStrength, 1f), true, true);
            Plugin.Log.LogInfo($"[Gore] owed head burst on {p.Profile?.Nickname} (VC was stopped)");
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
            var eye = Cutter.Eye();
            Vector3 c = p.Position + Vector3.up;
            if (eye != null && (eye.position - c).sqrMagnitude > 120f * 120f) return;
            bool known = has && di.MasterOrigin != Vector3.zero && (di.MasterOrigin - c).sqrMagnitude < 30f * 30f;
            Vector3 src = known ? di.MasterOrigin : has && di.Direction.sqrMagnitude > 0.01f ? c - di.Direction.normalized * 2f : c + UnityEngine.Random.onUnitSphere * 2f;
            // 1.0.44 (log: a 40 mm kill measured 13.7 m from its blast: MasterOrigin is where it was FIRED from for launcher rounds):
            // the real explosion point (Grenade.Explosion, remembered) always wins when there is one
            if (Ragdolls.RecentBlast(c, out var rb, out _)) { src = rb; known = true; }   // 1.0.18
            blastDone[p] = Time.time;   // 1.0.39: the dead-body blast pass leaves this one alone
            // 1.0.51: as jobs, spread over the next frames (RunJobs)
            Later("upper body blast", () =>
            {
                if (p == null) return;
                bool upper = false;
                try { upper = UpperBlast(p, src, known, false); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] upper body blast: " + e.Message); }
                if (upper) return;
                if (chest) { try { BlastOpen(p, src, known); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast opening: " + e.Message); } }
                if (Plugin.Dismember.Value) Later("cut in half", () => { if (p != null) Half(p, src, known, false); });
            });
            if (!limbs) return;
            TearLimbs(p, src, known, "explosion kill");
        }

        static int TearLimbs(Player p, Vector3 src, bool known, string what)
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
                    Vector3 away = lc2 - src; away = away.sqrMagnitude > 1e-4f ? away.normalized : UnityEngine.Random.onUnitSphere;
                    Cutter.Sever(p, col.transform, lc2, (away + Vector3.up * 0.35f).normalized, Mathf.Max(push, 0.5f), place);
                });
            }
            Plugin.Log.LogInfo($"[Gore] {what} on {p.Profile?.Nickname}: {cut} limb(s) to tear off{(known ? "" : " (blast origin not known)")}");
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
            if (UnityEngine.Random.value > Mathf.Clamp01(Plugin.BlastOpenChance.Value)) { Plugin.Log.LogInfo("[Gore] blast opening: chance roll said no"); return; }
            var b = Cutter.Get(p);
            Plugin.Log.LogInfo($"[Gore] blast opening on {p.Profile?.Nickname}: blast {d:0.0} m{(known ? "" : " (side guessed)")}");
            foreach (var bpc0 in new[] { up, low })
            {
                var bpc = bpc0;
                if (bpc == null) continue;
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
                    float size = Mathf.Lerp(1.4f, 1.7f, near) * Plugin.BlastOpenSize.Value;   // ~0.17-0.21 m radius (1.0.26: the base size grew)
                    if (Torso.OpenAt(p, b, bpc.transform, at, toward, -toward, 1.5f, size)) { BlastGibs(bpc.transform, at, toward, near); int bo = Torso.BlastOut(b, toward, near); if (bo > 0) Plugin.Log.LogInfo($"[Gore] blast threw {bo} real rib / organ pieces out"); }
                });
            }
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
