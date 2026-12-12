using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.39 (user, experimental): a really close blast (within "Explosion: cut in half within", or a direct hit from an impact grenade)
    // can cut a body in half at the waist: the upper body comes off at the lower spine (Cutter.Sever with the spine forced: skin, gear,
    // ribs / organs placed on the upper spine all go with it), thrown away from the blast; guts, meat and bone spill from the cut and
    // blood bursts. Rarer than the chest blowouts. Dead bodies hit by a blast (already dead, not killed by it) get the same treatment
    // again: more openings + real pieces out, limbs torn off, and the cut-in-half chance: bodies already blown open come further apart.
    internal static partial class VcLink
    {
        static readonly Dictionary<Player, float> blastDone = new Dictionary<Player, float>();
        static readonly Dictionary<Player, float> halfBonus = new Dictionary<Player, float>();   // 1.0.46
        static readonly List<(Vector3 at, float reach, float when)> deadBlasts = new List<(Vector3, float, float)>();

        internal static bool Half(Player p, Vector3 src, bool known, bool dead)
        {
            if (!Plugin.HalfOn.Value || !Plugin.Dismember.Value || p == null) return false;
            var head = p.PlayerBones?.Head?.Original;
            if (head == null) return false;
            var s1 = Rig.Up(head, "Spine1"); var s2 = Rig.Up(head, "Spine2");
            if (s1 == null || s2 == null) { Plugin.Detail("[Gore] cut in half: spine bones not found"); return false; }
            var b = Cutter.Get(p);
            if (b.Halved || Cutter.AlreadyOff(b, s1)) return false;
            Vector3 waist = s1.position;
            // 1.0.42: the nearest of pelvis / lower / middle spine (a round on the belly or chest is a direct hit too)
            float d = Mathf.Min(Vector3.Distance(waist, src), Vector3.Distance(s2.position, src)), within = Plugin.HalfWithin.Value;
            if (s1.parent != null) d = Mathf.Min(d, Vector3.Distance(s1.parent.position, src));
            // 1.0.44 (user: RGO impact grenades thrown right at people / bodies still measured 1.1-1.3 m from the spine bones): the
            // nearest point on the chest / belly / pelvis hit boxes counts (a grenade going off on the body's surface is ~0 m)
            try
            {
                foreach (var bpc in ((Component)p).GetComponentsInChildren<BodyPartCollider>(false))
                {
                    if (bpc == null || (bpc.BodyPartType != EBodyPart.Chest && bpc.BodyPartType != EBodyPart.Stomach)) continue;
                    var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                    if (col == null) continue;
                    bool was = col.enabled;
                    Vector3 cp = was ? col.ClosestPoint(src) : col.bounds.ClosestPoint(src);
                    d = Mathf.Min(d, Vector3.Distance(cp, src));
                }
            }
            catch { }
            if (d > within) { Plugin.Detail($"[Gore] cut in half on {p.Profile?.Nickname}: blast too far from the torso ({d:0.00} m, needs {within:0.0})"); return false; }
            // a direct hit (impact grenade on the body) counts double; then less the farther it was, none past the limit
            // 1.0.42 (user: direct HEDP hits still did not split anyone; log: 0.32 m rolled 50 % and lost, 0.92 m only 10 %): a direct hit
            // (under 0.5 m) has its own high chance; out from there it falls from 1.6x to 0.5x the base chance at the limit
            // 1.0.46 (user: still very hard; log: thrown grenades come no nearer than 0.76-1.25 m, rolled 19-33 % and all lost): out
            // from a direct hit it is now 2.4x the base chance (0.6) falling to 1x (0.25) at the limit, and every close blast that
            // fails on a body makes the next one on it likelier (+0.15, up to +0.45): grenading a body again tears it apart
            float chance = d < 0.5f ? Plugin.HalfDirect.Value : Plugin.HalfChance.Value * Mathf.Lerp(2.4f, 1f, Mathf.InverseLerp(0.5f, within, d));
            if (!known) chance *= 0.6f;
            halfBonus.TryGetValue(p, out float bonus);
            chance += bonus;
            float roll = UnityEngine.Random.value;
            if (roll > Mathf.Clamp01(chance))
            {
                halfBonus[p] = Mathf.Min(bonus + 0.15f, 0.45f);
                Plugin.Detail($"[Gore] cut in half on {p.Profile?.Nickname}: roll said no ({d:0.00} m, chance {chance:0.00}{(bonus > 0f ? $" incl. +{bonus:0.00} from earlier blasts" : "")})");
                return false;
            }
            halfBonus.Remove(p);
            Vector3 away = waist - src; away.y = Mathf.Max(away.y, 0f);
            away = away.sqrMagnitude > 1e-4f ? away.normalized : UnityEngine.Random.onUnitSphere;
            float near = Mathf.Clamp01(1f - d / Mathf.Max(within, 0.1f));
            float push = Mathf.Lerp(3.5f, 6f, near) * Plugin.BlastThrow.Value;
            // 1.0.40: both halves stay ragdolls (the body must be a ragdoll first: a just-killed one becomes one a moment later, so it
            // waits up to 2 s); the old solid upper piece only when there is no ragdoll to split
            if (Plugin.HalfRagdoll.Value)
            {
                halfWait.Add(new HalfJob { P = p, Src = src, Away = away, Push = push, Near = near, D = d, Chance = chance, Dead = dead, S1 = s1, S2 = s2, Until = Time.time + 2f });
                return true;
            }
            return HalfSolid(p, b, s1, s2, waist, away, push, near, d, chance, dead);
        }

        sealed class HalfJob { public Player P; public Vector3 Src, Away; public float Push, Near, D, Chance, Until; public bool Dead; public Transform S1, S2; }
        static readonly List<HalfJob> halfWait = new List<HalfJob>();
        static void HalfTick()
        {
            if (halfWait.Count == 0) return;
            for (int i = halfWait.Count - 1; i >= 0; i--)
            {
                var j = halfWait[i];
                if (j.P == null || j.S1 == null || j.S2 == null) { halfWait.RemoveAt(i); continue; }
                bool ready = Cutter.RagdollReady(j.P, j.S1);
                if (!ready && Time.time < j.Until) continue;
                halfWait.RemoveAt(i);
                var b = Cutter.Get(j.P);
                if (b.Halved || Cutter.AlreadyOff(b, j.S1)) continue;
                try
                {
                    bool ok = ready && Cutter.SplitHalf(j.P, j.S1, j.S2, j.Away, j.Push);
                    if (ok) Spill(j.P, j.S1, j.S2, j.Away, j.Near, j.D, j.Chance, j.Dead, "ragdoll");
                    else { Plugin.Detail("[Gore] cut in half: no ragdoll to split, the upper body goes as one piece"); HalfSolid(j.P, b, j.S1, j.S2, j.S1.position, j.Away, j.Push, j.Near, j.D, j.Chance, j.Dead); }
                }
                catch (Exception e) { Plugin.Log.LogWarning("[Gore] cut in half (ragdoll): " + e.Message); }
            }
        }

        static bool HalfSolid(Player p, GoreBody b, Transform s1, Transform s2, Vector3 waist, Vector3 away, float push, float near, float d, float chance, bool dead)
        {
            if (!Cutter.Sever(p, s1, waist, (away + Vector3.up * 0.5f).normalized, push, 0.35f, s1, s2)) { Plugin.Detail($"[Gore] cut in half on {p.Profile?.Nickname}: the cut failed"); return false; }
            b.Halved = true;
            Spill(p, s1, s2, away, near, d, chance, dead, "solid upper piece");
            return true;
        }

        static void Spill(Player p, Transform s1, Transform s2, Vector3 away, float near, float d, float chance, bool dead, string how)
        {
            // the spill: out of the cut, both ways, mostly away from the blast and up
            Vector3 c = Vector3.Lerp(s1.position, s2.position, 0.35f);
            void Toss(Gibs.Kind k, int n, float s0, float s1x, float v0, float v1)
            {
                for (int i = 0; i < n; i++)
                {
                    Vector3 dd = away * UnityEngine.Random.Range(0.2f, 1f) + Vector3.up * UnityEngine.Random.Range(0.3f, 1.1f) + UnityEngine.Random.insideUnitSphere * 0.9f;
                    Gibs.Spawn(k, c + UnityEngine.Random.insideUnitSphere * 0.08f, dd.normalized * UnityEngine.Random.Range(v0, v1) * (0.8f + 0.5f * near), UnityEngine.Random.Range(s0, s1x));
                }
            }
            Toss(Gibs.Kind.Guts, UnityEngine.Random.Range(8, 14), 0.25f, 0.6f, 2f, 5f);
            Toss(Gibs.Kind.Meat, UnityEngine.Random.Range(6, 10), 0.3f, 0.6f, 2f, 5f);
            Toss(Gibs.Kind.Bone, UnityEngine.Random.Range(3, 6), 0.1f, 0.2f, 2.5f, 6f);
            Toss(Gibs.Kind.Torso, UnityEngine.Random.Range(1, 3), 0.8f, 1f, 2f, 4.5f);
            try
            {
                for (int i = 0; i < 5; i++) Blood.Burst(c, (away + UnityEngine.Random.insideUnitSphere).normalized, 1.2f, 1.8f);
                Blood.Mist(c, (away + Vector3.up * 0.4f).normalized, 70f, 60, 6f);
                Blood.HeadBlood(c, (away + Vector3.up * 0.4f).normalized, 1.6f, ((Component)p).transform);
                var pelvis = s1.parent;
                if (pelvis != null) Blood.Gush(pelvis, s1.position, Vector3.up, 1.4f);
            }
            catch { }
            Plugin.Detail($"[Gore] CUT IN HALF {p.Profile?.Nickname}{(dead ? " (dead body)" : "")} ({how}): blast {d:0.00} m, chance {chance:0.00}");
        }

        // 1.0.45 (user: blasts above a person / by the head should take the head, neck and the top of the chest away; nearly all
        // blasts made a chest / armpit opening, as BlastOpen flattens the blast's direction to the side): when the blast is nearer the
        // head than the pelvis and within "Explosion: upper body blast within" of the head, by chance (a direct hit near sure): the
        // head explodes off at the base of the neck (Head.Explode with the neck cut: storm of skull / brain / meat, gear flies), and
        // the top of the chest is torn open facing the blast (its real direction, from above too), with real pieces out + gibs.
        // Instead of the side openings / cut in half for that blast.
        internal static bool UpperBlast(Player p, Vector3 src, bool known, bool dead)
        {
            if (!Plugin.UpperOn.Value || p == null) return false;
            var head = p.PlayerBones?.Head?.Original;
            if (head == null) return false;
            var neck = head.parent; var pel = Rig.Up(head, "Pelvis");
            if (neck == null || pel == null) return false;
            float dh = Mathf.Min(Vector3.Distance(head.position, src), Vector3.Distance(neck.position, src));
            float dp = Vector3.Distance(pel.position, src);
            float within = Plugin.UpperWithin.Value;
            if (dh > within || dh > dp * 0.8f) return false;
            float chance = dh < 0.5f ? 1f : Plugin.UpperChance.Value * Mathf.Lerp(1f, 0.4f, Mathf.InverseLerp(0.5f, within, dh));
            if (!known) chance *= 0.6f;
            if (UnityEngine.Random.value > chance) { Plugin.Detail($"[Gore] upper body blast on {p.Profile?.Nickname}: roll said no ({dh:0.00} m from the head, chance {chance:0.00})"); return false; }
            var b = Cutter.Get(p);
            float near = Mathf.Clamp01(1f - dh / Mathf.Max(within, 0.1f));
            Vector3 dir = head.position - src; dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.down;
            bool headGone = false;
            if (Plugin.Dismember.Value && !Cutter.AlreadyOff(b, neck) && !Cutter.AlreadyOff(b, head))
                headGone = Head.Explode(p, b, head, head.position, dir, Mathf.Lerp(1.6f, 2.2f, near), neck);
            // 1.0.96 (log: upper body blast 15 ms median in one step): with the head gone, the chest top opens in its own step (the next
            // frame or so); without it, at once as before (the caller needs to know if anything happened)
            if (headGone)
            {
                Later("upper body blast: chest", () =>
                {
                    if (p == null) return;
                    int n = 0;
                    try { n = UpperChest(p, b, src, dir, neck, near); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] upper body blast chest: " + e.Message); }
                    Plugin.Detail($"[Gore] upper body blast on {p.Profile?.Nickname}: chest top opened {n}");
                });
                Plugin.Detail($"[Gore] UPPER BODY BLAST on {p.Profile?.Nickname}{(dead ? " (dead body)" : "")}: {dh:0.00} m from the head, head + neck gone, chest top next step");
                return true;
            }
            int opened = UpperChest(p, b, src, dir, neck, near);
            if (opened == 0) return false;
            Plugin.Detail($"[Gore] UPPER BODY BLAST on {p.Profile?.Nickname}{(dead ? " (dead body)" : "")}: {dh:0.00} m from the head, head + neck kept, chest top opened {opened}");
            return true;
        }

        static int UpperChest(Player p, GoreBody b, Vector3 src, Vector3 dir, Transform neck, float near)
        {
            int opened = 0;
            if (neck == null) return 0;
            if (Plugin.Cutting && Plugin.BlastOpens.Value)
            {
                foreach (var bpc in p.GetComponentsInChildren<BodyPartCollider>(false))
                {
                    if (bpc.BodyPartColliderType != EBodyPartColliderType.RibcageUp) continue;
                    var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                    if (col == null) break;
                    Vector3 cc = col.bounds.center;
                    Vector3 toward = src - cc; toward = toward.sqrMagnitude > 1e-4f ? toward.normalized : -dir;
                    // the top of the chest: from the collar bones, leaning to the blast's side (its true direction, above too)
                    Vector3 aim = cc + (neck.position - cc) * 0.6f + toward * 0.5f;
                    Vector3 at = col.ClosestPoint(aim);
                    if ((at - cc).sqrMagnitude < 1e-4f) at = cc + toward * 0.12f;
                    float size = Mathf.Lerp(1.4f, 1.8f, near) * Plugin.BlastOpenSize.Value;
                    if (Torso.OpenAt(p, b, bpc.transform, at, toward, -toward, 1.6f, size))
                    {
                        opened++;
                        BlastGibs(bpc.transform, at, toward, near);
                        int bo = Torso.BlastOut(b, toward, near);
                        if (bo > 0) Plugin.Detail($"[Gore] upper blast threw {bo} real rib / organ pieces out");
                    }
                    break;
                }
            }
            return opened;
        }

        // Ragdolls.BlastPost: every blast; the dead bodies near it are handled a moment later (the ones it killed go through OnDeath)
        internal static void BlastAt(Vector3 at, float reach)
        {
            if (deadBlasts.Count < 8) deadBlasts.Add((at, reach, Time.time + 0.35f));
        }

        static readonly Collider[] near = new Collider[256];
        internal static void DeadBlastTick()
        {
            HalfTick();
            if (deadBlasts.Count == 0) return;
            float now = Time.time;
            for (int i = deadBlasts.Count - 1; i >= 0; i--)
            {
                var (at, reach, when) = deadBlasts[i];
                if (now < when) continue;
                deadBlasts.RemoveAt(i);
                try { DeadBlast(at, reach); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast on dead bodies: " + e.Message); }
            }
        }

        static void DeadBlast(Vector3 at, float reach)
        {
            if (!Plugin.DeadBlasts.Value || Plugin.Flesh == null || reach < 1.5f) return;   // explosive rounds' tiny blasts: no
            float r = Mathf.Min(reach, 4f);
            int n = Physics.OverlapSphereNonAlloc(at, r, near, ~0, QueryTriggerInteraction.Collide);
            var seen = new HashSet<Player>();
            for (int i = 0; i < n; i++)
            {
                var col = near[i];
                if (col == null || !(col.GetComponent<BodyPartCollider>() is BodyPartCollider)) continue;
                var p = col.GetComponentInParent<Player>();
                if (p == null || p.IsYourPlayer || !seen.Add(p)) continue;
                bool alive; try { alive = p.HealthController == null || p.HealthController.IsAlive; } catch { alive = true; }
                if (alive) continue;
                if (blastDone.TryGetValue(p, out var t0) && Time.time - t0 < 1.5f) continue;   // killed by this blast: OnDeath did it
                blastDone[p] = Time.time;
                // 1.0.41: where the body really lies (the ragdoll's pelvis): p.Position stays where he died (log: '0.5 m from the dead
                // body' for a blast 2.5 m from its chest)
                var hb = p.PlayerBones?.Head?.Original; var pel = hb != null ? Rig.Up(hb, "Pelvis") : null;
                Vector3 c = pel != null ? pel.position : col.bounds.center;
                float d = Vector3.Distance(c, at);
                if (d > r) continue;
                Plugin.Detail($"[Gore] blast {d:0.0} m from the dead body of {p.Profile?.Nickname}");
                // 1.0.51: as jobs over the next frames (VcLink.RunJobs)
                Later("upper body blast (dead)", () =>
                {
                    if (p == null) return;
                    bool upper = false;
                    try { upper = UpperBlast(p, at, true, true); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] upper body blast (dead): " + e.Message); }
                    if (upper) return;
                    if (Plugin.Cutting && Plugin.BlastOpens.Value && d < 3f) { try { BlastOpen(p, at, true); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast opening (dead): " + e.Message); } }
                    Later("cut in half (dead)", () => { if (p != null) Half(p, at, true, true); });
                });
                if (Plugin.Dismember.Value && Plugin.BlastLimbs.Value) TearLimbs(p, at, true, "blast on a dead body");
            }
            if (halfBonus.Count > 200) { var hg = new List<Player>(); foreach (var k in halfBonus.Keys) if (k == null) hg.Add(k); foreach (var k in hg) halfBonus.Remove(k); }
            if (blastDone.Count > 300) { var gone = new List<Player>(); foreach (var k in blastDone.Keys) if (k == null) gone.Add(k); foreach (var k in gone) blastDone.Remove(k); }
        }
    }
}
