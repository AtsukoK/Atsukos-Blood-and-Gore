using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static partial class VcLink
    {
        static readonly Dictionary<Player, float> blastDone = new Dictionary<Player, float>(Atsuko.BloodFlow.Spt5.PtrEq<Player>.I);
        static readonly Dictionary<Player, float> halfBonus = new Dictionary<Player, float>(Atsuko.BloodFlow.Spt5.PtrEq<Player>.I);

        internal static bool Half(Player p, Vector3 src, bool known, bool dead, Vector3? from = null, float pw = 1f)
        {
            if (!Plugin.HalfOn.Value || !Plugin.Dismember.Value || p == null) return false;
            if (BodySync.Replay != null && !halfForce) return false;
            var head = p.PlayerBones?.Head?.Original;
            if (head == null) return false;
            var s1 = Rig.Up(head, "Spine1"); var s2 = Rig.Up(head, "Spine2");
            if (s1 == null || s2 == null) { Plugin.Detail("[Gore] cut in half: spine bones not found"); return false; }
            var b = Cutter.Get(p);
            if (b.Halved || Cutter.AlreadyOff(b, s1)) return false;
            Vector3 waist = s1.position;
            float d = Mathf.Min(Vector3.Distance(waist, src), Vector3.Distance(s2.position, src)), within = Plugin.HalfWithin.Value;
            if (s1.parent != null) d = Mathf.Min(d, Vector3.Distance(s1.parent.position, src));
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
            float real = d; d /= pw;
            if (d > within && !halfForce) { if (known && d < within * 2f) { halfBonus.TryGetValue(p, out float nb); halfBonus[p] = Mathf.Max(nb, Mathf.Min(nb + 0.08f, 0.45f)); } Plugin.Detail($"[Gore] cut in half on {p.Profile?.Nickname}: blast too far from the torso ({real:0.00} m, needs {within * pw:0.0})"); return false; }
            float chance = d < 0.5f ? Plugin.HalfDirect.Value : Plugin.HalfChance.Value * Mathf.Lerp(2.4f, 1f, Mathf.InverseLerp(0.5f, within, d));
            chance *= Mathf.Sqrt(pw);
            if (!known) chance *= 0.6f;
            halfBonus.TryGetValue(p, out float bonus);
            chance += bonus;
            float roll = UnityEngine.Random.value;
            if (roll > Mathf.Clamp01(chance))
            {
                halfBonus[p] = Mathf.Min(bonus + 0.15f, 0.45f);
                Plugin.Detail($"[Gore] cut in half on {p.Profile?.Nickname}: roll said no ({real:0.00} m, chance {chance:0.00}{(bonus > 0f ? $" incl. +{bonus:0.00} from earlier blasts" : "")})");
                return false;
            }
            halfBonus.Remove(p);
            Vector3 away = waist - (from ?? src); away.y = Mathf.Max(away.y, 0f);
            away = away.sqrMagnitude > 1e-4f ? away.normalized : UnityEngine.Random.onUnitSphere;
            float near = Mathf.Clamp01(1f - d / Mathf.Max(within, 0.1f));
            float push = Mathf.Lerp(3.5f, 6f, near) * Plugin.BlastThrow.Value;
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
                    if (ok && VoxBody.On && Plugin.SolidBurst.Value > 0 && j.D < 0.45f * Plugin.SolidBlast.Value && b.HalfRoot != null)
                    { var pel = Rig.Up(b.HalfRoot, "Pelvis"); if (pel != null) Cutter.BurstHalf(j.P, b, Vector3.Distance(b.HalfRoot.position, j.Src) < Vector3.Distance(pel.position, j.Src), j.Away); }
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

        internal static bool UpperBlast(Player p, Vector3 src, bool known, bool dead, float pw = 1f)
        {
            if (!Plugin.UpperOn.Value || p == null) return false;
            var head = p.PlayerBones?.Head?.Original;
            if (head == null) return false;
            var neck = head.parent; var pel = Rig.Up(head, "Pelvis");
            if (neck == null || pel == null) return false;
            float dh = Mathf.Min(Vector3.Distance(head.position, src), Vector3.Distance(neck.position, src));
            float dp = Vector3.Distance(pel.position, src);
            float within = Plugin.UpperWithin.Value * Mathf.Lerp(1f, 1.4f, pw - 1f);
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
            if (headGone)
            {
                First("upper body blast: chest", () =>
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
                    Vector3 aim = cc + (neck.position - cc) * 0.6f + toward * 0.5f;
                    Vector3 at = col.ClosestPoint(aim);
                    if ((at - cc).sqrMagnitude < 1e-4f) at = cc + toward * 0.12f;
                    float size = Mathf.Lerp(1.4f, 1.8f, near) * Plugin.BlastOpenSize.Value;
                    if (VoxBody.Solid ? VoxBody.Crater(p, b, bpc.transform, at, toward, size * 0.75f, 8) : Torso.OpenAt(p, b, bpc.transform, at, toward, -toward, 1.6f, size))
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

        sealed class DeadHit { public Player P; public Vector3 Local; public float D; public bool Halved; }
        sealed class DeadBlastJob { public Vector3 At; public float Pw = 1f; public float Reach, T, When; public List<DeadHit> Hits; }
        static readonly List<DeadBlastJob> deadBlasts = new List<DeadBlastJob>();
        static readonly Dictionary<Player, float> killDone = new Dictionary<Player, float>(Atsuko.BloodFlow.Spt5.PtrEq<Player>.I);
        static readonly Dictionary<Player, float> deadDone = new Dictionary<Player, float>(Atsuko.BloodFlow.Spt5.PtrEq<Player>.I);

        internal static void BlastAt(Vector3 at, float reach)
        {
            if (!Plugin.DeadBlasts.Value || Plugin.Flesh == null || reach < 1.5f) return;
            if (GoreOps.Blasts && !BodySync.IAmLead) return;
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
                    var an = GoreOps.Anchor(p);
                    float d = Vector3.Distance(an.position, at);
                    bool halved = Cutter.IsHalved(p);
                    if (halved) { var hb = p.PlayerBones?.Head?.Original; if (hb != null && hb.parent != null) d = Mathf.Min(d, Vector3.Distance(hb.parent.position, at)); }
                    if (d > r) continue;
                    (hits ??= new List<DeadHit>()).Add(new DeadHit { P = p, D = d, Halved = halved, Local = an.InverseTransformPoint(at) });
                }
                if (hits != null) deadBlasts.Add(new DeadBlastJob { At = at, Reach = reach, T = Time.time, When = Time.unscaledTime + (OldOrder ? 0.35f : 0.05f), Hits = hits });
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast on dead bodies (looking): " + e.Message); }
        }

        internal static void DeadBlastTick()
        {
            HalfTick();
            if (deadBlasts.Count == 0) return;
            float now = Time.unscaledTime;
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
            j.Pw = Ragdolls.Power(j.At);
            foreach (var h in j.Hits)
            {
                var p = h.P;
                if (p == null) continue;
                if (killDone.TryGetValue(p, out var k) && k >= j.T - 0.05f) { killed++; continue; }
                if (deadDone.TryGetValue(p, out var t0) && Time.time - t0 < 0.2f) { just++; continue; }
                deadDone[p] = Time.time;
                Vector3 src = h.Halved ? j.At : GoreOps.Anchor(p).TransformPoint(h.Local);
                Plugin.Detail($"[Gore] blast {h.D:0.0} m from the dead body of {p.Profile?.Nickname}");
                int seed = GoreOps.NewSeed(); float pw = j.Pw;
                if (sync) { GoreOps.SendBlast(p, src, true, true, h.D, seed, j.At, pw); BodySync.Claim(p, "blast on a dead body"); }
                BodyBlast(p, src, true, true, h.D, seed, true, sync, j.At, pw);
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
