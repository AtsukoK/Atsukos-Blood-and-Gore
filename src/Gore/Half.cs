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

        internal static bool Half(Player p, Vector3 src, bool known, bool dead, Vector3? from = null)
        {
            if (!Plugin.HalfOn.Value || !Plugin.Dismember.Value || p == null) return false;
            if (BodySync.Replay != null && !halfForce) return false;   // 1.2.91.29: a replay says itself who was cut in half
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
            // 1.2.91.30: a blast a little too far makes the next one likelier too (+0.08, half of a lost close one)
            if (d > within && !halfForce) { if (known && d < within * 2f) { halfBonus.TryGetValue(p, out float nb); halfBonus[p] = Mathf.Max(nb, Mathf.Min(nb + 0.08f, 0.45f)); } Plugin.Detail($"[Gore] cut in half on {p.Profile?.Nickname}: blast too far from the torso ({d:0.00} m, needs {within:0.0})"); return false; }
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
            Vector3 away = waist - (from ?? src); away.y = Mathf.Max(away.y, 0f);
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

        // Ragdolls.BlastPost: every blast; the dead bodies near it are handled a moment later (the ones it killed go through OnDeath).
        // 1.2.91.30 (user: dead bodies hardly split from explosions, one took no explosion damage at all; recording of that raid: 42
        // blasts within 1.7 m of a body, but only 21 when it was measured 0.35 s later, as the same blast had thrown the body away by
        // then; within 1.2 m 21 and 5): where the blast was as seen from each body is noted at the blast itself, before the push, and
        // everything after uses that. The bodies come from the list of corpses: the search for hit boxes round the blast stopped at 256
        // things of any kind (walls, loot, gibs, parts of other bodies), so bodies lying among many others were often never found.
        sealed class DeadHit { public Player P; public Vector3 Local; public float D; public bool Halved; }
        sealed class DeadBlastJob { public Vector3 At; public float Reach, T, When; public List<DeadHit> Hits; }
        static readonly List<DeadBlastJob> deadBlasts = new List<DeadBlastJob>();
        static readonly Dictionary<Player, float> killDone = new Dictionary<Player, float>();   // when an explosion kill did this body
        static readonly Dictionary<Player, float> deadDone = new Dictionary<Player, float>();   // when a blast on the dead body did it

        internal static void BlastAt(Vector3 at, float reach)
        {
            if (!Plugin.DeadBlasts.Value || Plugin.Flesh == null || reach < 1.5f) return;   // explosive rounds' tiny blasts: no
            if (GoreOps.Blasts && !BodySync.IAmLead) return;   // 1.2.47: in a synced Fika raid the lead decides and sends
            if (deadBlasts.Count >= 32) { Plugin.Detail("[Gore] blast on dead bodies: 32 still waiting, this one left out"); return; }
            try
            {
                float r = Mathf.Min(reach, 4f);
                List<DeadHit> hits = null;
                foreach (var c in Ragdolls.Corpses)
                {
                    if (c == null) continue;
                    var p = BodySync.PlayerOf(c);
                    if (p == null || p.IsYourPlayer) continue;
                    // 1.0.41: where the body really lies (the ragdoll's pelvis): p.Position stays where he died
                    var an = GoreOps.Anchor(p);
                    float d = Vector3.Distance(an.position, at);
                    bool halved = Cutter.IsHalved(p);
                    // the upper half of a body cut in half lies somewhere else
                    if (halved) { var hb = p.PlayerBones?.Head?.Original; if (hb != null && hb.parent != null) d = Mathf.Min(d, Vector3.Distance(hb.parent.position, at)); }
                    if (d > r) continue;
                    (hits ??= new List<DeadHit>()).Add(new DeadHit { P = p, D = d, Halved = halved, Local = an.InverseTransformPoint(at) });
                }
                if (hits != null) deadBlasts.Add(new DeadBlastJob { At = at, Reach = reach, T = Time.time, When = Time.time + 0.35f, Hits = hits });
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast on dead bodies (looking): " + e.Message); }
        }

        internal static void DeadBlastTick()
        {
            HalfTick();
            if (deadBlasts.Count == 0) return;
            float now = Time.time;
            for (int i = deadBlasts.Count - 1; i >= 0; i--)
            {
                var j = deadBlasts[i];
                if (now < j.When) continue;
                deadBlasts.RemoveAt(i);
                try { DeadBlast(j); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast on dead bodies: " + e.Message); }
            }
        }

        static void DeadBlast(DeadBlastJob j)
        {
            bool sync = GoreOps.Blasts;
            if (sync && !BodySync.IAmLead) return;
            int did = 0, killed = 0, just = 0;
            foreach (var h in j.Hits)
            {
                var p = h.P;
                if (p == null) continue;
                // killed by this very blast: OnDeath did it. 1.2.91.30: a later grenade counts again (it was nothing for 1.5 s after any blast)
                if (killDone.TryGetValue(p, out var k) && k >= j.T - 0.05f) { killed++; continue; }
                if (deadDone.TryGetValue(p, out var t0) && Time.time - t0 < 0.2f) { just++; continue; }   // rapid fire weapons: not every frame
                deadDone[p] = Time.time;
                // the blast where it was as seen from the body (a body in two pieces: where it really was)
                Vector3 src = h.Halved ? j.At : GoreOps.Anchor(p).TransformPoint(h.Local);
                Plugin.Detail($"[Gore] blast {h.D:0.0} m from the dead body of {p.Profile?.Nickname}");
                int seed = GoreOps.NewSeed();
                if (sync) { GoreOps.SendBlast(p, src, true, true, h.D, seed, j.At); BodySync.Claim(p, "blast on a dead body"); }
                BodyBlast(p, src, true, true, h.D, seed, true, sync, j.At);   // 1.2.47: the steps as before (1.0.51 jobs), seeded
                did++;
            }
            Plugin.Detail($"[Gore] blast on dead bodies: {j.Hits.Count} in reach, {did} done{(killed > 0 ? $", {killed} killed by this blast" : "")}{(just > 0 ? $", {just} hit by another blast just now" : "")}");
            if (halfBonus.Count > 200) { var hg = new List<Player>(); foreach (var k in halfBonus.Keys) if (k == null) hg.Add(k); foreach (var k in hg) halfBonus.Remove(k); }
            Forget(blastDone); Forget(killDone); Forget(deadDone);
        }

        static void Forget(Dictionary<Player, float> d)
        {
            if (d.Count <= 300) return;
            var gone = new List<Player>();
            foreach (var k in d.Keys) if (k == null) gone.Add(k);
            foreach (var k in gone) d.Remove(k);
        }
    }
}
