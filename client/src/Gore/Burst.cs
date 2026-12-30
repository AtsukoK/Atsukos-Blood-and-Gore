using System.Collections.Generic;
using UnityEngine;
using EFT;

namespace Atsuko.Gore
{
    internal static partial class Cutter
    {
        internal static int HalvesBurst;
        internal static Transform Waist(Player p, GoreBody b)
        {
            if (b.HalfRoot != null) return b.HalfRoot;
            var h = p.PlayerBones?.Head?.Original; var s1 = h != null ? Rig.Up(h, "Spine1") : null;
            return (s1 != null ? UpperRoot(p, s1) : null) ?? (h != null ? Rig.Up(h, "Spine2") : null);
        }
        internal static Transform WaistOf(Player p) { var h = p.PlayerBones?.Head?.Original; var s1 = h != null ? Rig.Up(h, "Spine1") : null; return s1 != null ? UpperRoot(p, s1) : null; }
        internal static bool HalfGone(GoreBody b, Transform bone) => b.Halved && b.HalfRoot != null && bone != null && (bone.IsChildOf(b.HalfRoot) ? b.UpGone : b.LowGone);

        internal static bool BurstHalf(Player p, GoreBody b, bool up, Vector3 dir)
        {
            if (p == null || !b.Halved || b.HalfRoot == null || (up ? b.UpGone : b.LowGone) || !Plugin.Dismember.Value || Shots.IsLiving(p) || GoreApi.Spared(p)) return false;
            var pel = Rig.Up(b.HalfRoot, "Pelvis"); if (pel == null) return false;
            if (up) b.UpGone = true; else b.LowGone = true;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.up; HalvesBurst++;
            Transform mid = up ? b.HalfRoot : pel;
            foreach (var t in mid.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name; if (!(up ? n == "Base HumanLUpperarm" || n == "Base HumanRUpperarm" || n == "Base HumanHead" : n == "Base HumanLThigh1" || n == "Base HumanRThigh1")) continue;
                var limb = t;
                VcLink.Later("half bursts: a limb off", () =>
                {
                    if (p == null || limb == null || AlreadyOff(b, limb)) return;
                    Vector3 o = limb.position - mid.position; o = (o.sqrMagnitude > 1e-4f ? o.normalized : (Vector3)Random.onUnitSphere) + dir * 0.6f + Vector3.up * 0.6f;
                    Sever(p, limb, limb.position, o.normalized, Random.Range(1.6f, 2.6f), 0.3f);
                });
            }
            VcLink.Later("half bursts", () => { if (p != null && b.HalfRoot != null) Vanish(p, b, up, pel, dir); });
            return true;
        }

        static void Vanish(Player p, GoreBody b, bool up, Transform pel, Vector3 dir)
        {
            var body = ((Component)p).transform; InsideMerge.Touch(b); BodyFreeze.HitNear(pel.position); Ragdolls.WakeBody(p);
            var set = new HashSet<Transform>((up ? b.HalfRoot : pel).GetComponentsInChildren<Transform>(true), Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
            if (!up) foreach (var t in b.HalfRoot.GetComponentsInChildren<Transform>(true)) set.Remove(t);
            Vector3 c = up ? Vector3.Lerp(b.HalfRoot.position, p.PlayerBones?.Head?.Original != null ? p.PlayerBones.Head.Original.position : b.HalfRoot.position, 0.35f) : pel.position;
            int tris = 0, hid = 0;
            var skins = new List<SkinnedMeshRenderer>(Skins(p));
            foreach (var s in body.GetComponentsInChildren<SkinnedMeshRenderer>(true)) if (s != null && !skins.Contains(s) && !s.name.Contains("(gore")) skins.Add(s);
            foreach (var s0 in skins)
            {
                var s = s0; if (s == null || s.sharedMesh == null) continue;
                var bones = s.bones; if (bones == null || bones.Length == 0) continue;
                bool any = false, other = false;
                foreach (var t in bones) { if (t == null || t.name.StartsWith("Gore half sink")) continue; if (set.Contains(t)) any = true; else other = true; }
                if (!any) continue;
                if (!other || !s.sharedMesh.isReadable) { if (!other) { HiddenGear.Hide(s, body); hid++; } continue; }
                System.Action job = null;
                job = () =>
                {
                    if (s == null) return;
                    if (ThreadCuts.Busy(s)) { ThreadCuts.After(s, job); return; }
                    var m = Own(b, s); if (m == null) return; var bw = m.WeightRead(); var bn = s.bones; if (bw == null || bw.Length != m.vertexCount) return;
                    var inSet = new bool[bn.Length]; for (int i = 0; i < bn.Length; i++) inSet[i] = bn[i] != null && set.Contains(bn[i]);
                    var off = new bool[bw.Length];
                    for (int i = 0; i < bw.Length; i++) { var w = bw[i]; off[i] = (inSet[w.boneIndex0] ? w.weight0 : 0f) + (inSet[w.boneIndex1] ? w.weight1 : 0f) + (inSet[w.boneIndex2] ? w.weight2 : 0f) + (inSet[w.boneIndex3] ? w.weight3 : 0f) > 0.5f; }
                    tris += GoreMesh.Drop(m, off, false);
                };
                job();
            }
            foreach (var g in b.Made) if (g != null && g.transform.parent != null && set.Contains(g.transform.parent)) g.SetActive(false);
            foreach (var r in body.GetComponentsInChildren<MeshRenderer>(true))
                if (r != null && set.Contains(r.transform) && !Ours(r.transform) && !r.forceRenderingOff && r.enabled) { HiddenGear.Hide(r, body); hid++; }
            Limb.Drop(b, set); MeatMesh.Mark(b.Meat);
            Blood.LimbOff(p, set, null, c, Vector3.up);
            if (up) b.UpHid = true; else b.LowHid = true;
            if (p.IsAI && !(b.UpHid && b.LowHid))
            {
                foreach (var rb in body.GetComponentsInChildren<Rigidbody>(true)) if (rb != null && set.Contains(rb.transform)) { rb.velocity = Vector3.zero; rb.isKinematic = true; }
                foreach (var k in body.GetComponentsInChildren<Collider>(true)) if (k != null && set.Contains(k.transform)) k.enabled = false;
            }
            void Toss(Gibs.Kind k, int n, float s0, float s1, float v0, float v1)
            {
                for (int i = 0; i < n; i++)
                {
                    Vector3 d = Random.insideUnitSphere + dir * 0.35f + Vector3.up * Random.Range(0.2f, 0.9f);
                    Gibs.Spawn(k, c + Random.insideUnitSphere * 0.12f, d.normalized * Random.Range(v0, v1), Random.Range(s0, s1));
                }
            }
            if (up) { Toss(Gibs.Kind.Torso, Random.Range(6, 10), 0.7f, 1f, 2f, 5.5f); Toss(Gibs.Kind.Guts, Random.Range(6, 9), 0.3f, 0.7f, 2f, 5f); }
            else Toss(Gibs.Kind.Guts, Random.Range(3, 6), 0.25f, 0.5f, 2f, 5f);
            Toss(Gibs.Kind.Bone, Random.Range(5, 9), 0.1f, 0.22f, 2.5f, 6.5f); Toss(Gibs.Kind.Meat, Random.Range(10, 16), 0.3f, 0.7f, 1.5f, 5.5f);
            int freed = GutRope.Release(set, body, c), flung = 0;
            for (int i = 0; i < 2; i++) if (GutRope.Fly(body, c + Random.insideUnitSphere * 0.08f, (dir * 0.5f + Vector3.up + Random.insideUnitSphere).normalized, Random.Range(2, 4), Random.Range(2.5f, 4.5f)) != null) flung++;
            try
            {
                for (int i = 0; i < 6; i++) Blood.Burst(c, (dir * 0.4f + Random.onUnitSphere).normalized, 1.2f, 1.8f);
                Blood.Mist(c, (dir + Vector3.up).normalized, 90f, 70, 6f); Blood.HeadBlood(c, (dir + Vector3.up * 0.5f).normalized, 1.6f, body);
            }
            catch { }
            Plugin.Detail($"[Gore] HALF BURST on {p.Profile?.Nickname}: the {(up ? "upper" : "lower")} half, {tris} triangles, {hid} pieces hidden, {freed} hanging guts let go, {flung} bunches flung");
        }

        internal static void BlastHalves(Player p, GoreBody b, Vector3 src)
        {
            if (!b.Halved || b.HalfRoot == null) return; VoxBody.StumpBlast(p, src, Plugin.SolidBlast.Value);
            int need = Plugin.SolidBurst.Value; if (need <= 0) return;
            var pel = Rig.Up(b.HalfRoot, "Pelvis");
            for (int k = 0; k < 2; k++)
            {
                var t = k == 0 ? b.HalfRoot : pel; if (t == null) continue; float d = Vector3.Distance(t.position, src); if (d > 1.8f) continue;
                float dmg = need * Plugin.SolidBlast.Value * Mathf.Lerp(1.6f, 0.3f, d / 1.8f);
                if (k == 0) b.UpDmg += dmg; else b.LowDmg += dmg;
                if ((k == 0 ? b.UpDmg : b.LowDmg) >= need) BurstHalf(p, b, k == 0, t.position - src);
            }
        }
    }
}
