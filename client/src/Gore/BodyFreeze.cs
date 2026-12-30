using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.Gore
{
    internal static class BodyFreeze
    {
        internal static readonly HashSet<IntPtr> Live = new HashSet<IntPtr>();
        sealed class Twin
        {
            public SkinnedMeshRenderer S; public GameObject Go; public MeshRenderer R; public Mesh M, From;
            public LODGroup Lod; public int Check; public System.IntPtr FromH;
            public Transform T; public GameObject G;
        }
        sealed class Body
        {
            public Transform Root; public readonly List<Twin> Tw = new List<Twin>();
            public Transform[] Probe = new Transform[0]; public Vector3[] P = new Vector3[0]; public Quaternion[] Q = new Quaternion[0];
            public float StillSince, NoFreezeUntil, NextAdd; public bool Frozen;
        }
        static readonly Dictionary<Transform, Body> bodies = new Dictionary<Transform, Body>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
        static readonly List<Body> order = new List<Body>();
        static readonly List<Transform> roots = new List<Transform>();
        static readonly List<SkinnedMeshRenderer> smrTmp = new List<SkinnedMeshRenderer>();
        static readonly List<Material> matA = new List<Material>(), matB = new List<Material>();
        static readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        static float nextList; static int at, logs;
        static long lastTick; static double owed;
        internal static int Frozen, Thaws, Baked;
        static bool suspended;
        static readonly System.Diagnostics.Stopwatch budget = new System.Diagnostics.Stopwatch();
        const float Quiet = 2f;

        internal static bool On => Plugin.FreezeBodies == null || Plugin.FreezeBodies.Value;
        static int MaxBodies => Plugin.FreezeMax != null ? Plugin.FreezeMax.Value : 60;

        internal static string Summary()
        {
            int tw = 0; foreach (var b in order) if (b.Frozen) tw += b.Tw.Count;
            return $"frozen still bodies: {Frozen} now ({tw} meshes), {Baked} baked so far, {Thaws} woken; hanging gut strips frozen {GutRope.GutsFrozen}";
        }

        internal static void HitNear(Vector3 p)
        {
            foreach (var b in order)
            {
                if (b.Root == null) continue;
                if ((b.Root.position - p).sqrMagnitude < 2.5f * 2.5f) { if (b.Frozen) Thaw(b); b.NoFreezeUntil = Time.time + 4f; b.StillSince = Time.time; }
            }
        }

        internal static void Suspend(bool on)
        {
            if (suspended == on) return;
            suspended = on;
            try { GutRope.SuspendAll(on); } catch { }
            foreach (var b in order)
                if (b.Frozen) foreach (var t in b.Tw) Show(t, !on);
        }

        internal static bool IsFrozen(SkinnedMeshRenderer s)
        {
            if (s == null) return false;
            var t = s.transform;
            for (int i = 0; i < t.childCount; i++) { var c = t.GetChild(i); if (c.gameObject.activeSelf && c.name.EndsWith(" (gore frozen)")) return true; }
            return false;
        }
        internal static void ThawAll() { foreach (var b in order) if (b.Frozen) Thaw(b); }

        internal static void Wake(EFT.Player p)
        {
            if (p == null || order.Count == 0) return;
            try
            {
                var pt = ((Component)p).transform;
                foreach (var b in order)
                {
                    if (b.Root == null) continue;
                    if (b.Root == pt || b.Root.IsChildOf(pt) || pt.IsChildOf(b.Root)) { if (b.Frozen) Thaw(b); b.NoFreezeUntil = Time.time + 4f; b.StillSince = Time.time; }
                }
            }
            catch { }
        }

        internal static void Tick()
        {
            if (!On) { if (Frozen > 0) ThawAll(); return; }
            float now = Atsuko.BloodFlow.Fast.Now;
            if (now >= nextList)
            {
                nextList = now + 1f;
                roots.Clear();
                try { Ragdolls.CorpseRoots(roots); } catch { }
                foreach (var r in roots)
                    if (r != null && !bodies.ContainsKey(r)) { var b = new Body { Root = r, StillSince = now, NoFreezeUntil = now + 3f }; bodies[r] = b; order.Add(b); }
                for (int i = order.Count - 1; i >= 0; i--)
                    if (!Atsuko.BloodFlow.Fast.Alive(order[i].Root)) { Drop(order[i]); bodies.Remove(order[i].Root); order.RemoveAt(i); }
            }
            if (order.Count == 0) return;
            bool check = Atsuko.BloodFlow.PerfCheck.Running;
            long tk = System.Diagnostics.Stopwatch.GetTimestamp();
            double dt = lastTick == 0 ? 0.016 : (tk - lastTick) / (double)System.Diagnostics.Stopwatch.Frequency; lastTick = tk;
            owed += order.Count * 20.0 * Math.Min(dt, 0.1);
            int n = Mathf.Min((int)owed, Mathf.Max(1, (order.Count + 2) / 3)); owed -= n; if (owed > order.Count) owed = order.Count;
            if (n <= 0) return;
            bool baked = false;
            Vector3 eye = Vector3.zero; bool eyeOk = false;
            try { var e = Atsuko.BloodFlow.Blood.Eye(); if (e != null) { eye = e.position; eyeOk = true; } } catch { }
            for (int k = 0; k < n; k++)
            {
                if (at >= order.Count) at = 0;
                var b = order[at++];
                if (!Atsuko.BloodFlow.Fast.Alive(b.Root)) continue;
                bool moved = Moved(b);
                if (b.Frozen)
                {
                    if (moved) { Thaw(b); b.StillSince = now; continue; }
                    if (!Valid(b, check)) { Thaw(b); b.StillSince = now; b.NoFreezeUntil = now + 2f; continue; }
                    if (!baked && !suspended && now >= b.NextAdd) { b.NextAdd = now + 2f; if (AddMore(b)) baked = true; }
                    continue;
                }
                if (b.Probe.Length == 0) { Probes(b); b.StillSince = now; continue; }
                if (moved) { b.StillSince = now; continue; }
                if (baked || suspended || now - b.StillSince < Quiet || now < b.NoFreezeUntil || Frozen >= MaxBodies) continue;
                if (eyeOk && (b.Root.position - eye).sqrMagnitude > 150f * 150f) continue;
                if (Freeze(b)) baked = true;
                else b.NoFreezeUntil = now + 1f;
            }
        }

        static void Probes(Body b)
        {
            var set = new HashSet<Transform>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
            b.Root.GetComponentsInChildren(false, smrTmp);
            foreach (var s in smrTmp)
            {
                if (s == null) continue;
                if (s.rootBone != null) set.Add(s.rootBone);
                var bs = s.bones;
                if (bs != null && bs.Length > 0) { set.Add(bs[0]); set.Add(bs[bs.Length / 2]); set.Add(bs[bs.Length - 1]); }
            }
            set.Remove(null);
            b.Probe = new Transform[set.Count]; set.CopyTo(b.Probe);
            b.P = new Vector3[b.Probe.Length]; b.Q = new Quaternion[b.Probe.Length];
            for (int i = 0; i < b.Probe.Length; i++) { b.P[i] = b.Probe[i].position; b.Q[i] = b.Probe[i].rotation; }
        }

        static bool Moved(Body b)
        {
            bool m = false;
            for (int i = 0; i < b.Probe.Length; i++)
            {
                var t = b.Probe[i];
                if (!Atsuko.BloodFlow.Fast.PosRot(t, out Vector3 p, out Quaternion q)) { m = true; continue; }
                if ((p - b.P[i]).sqrMagnitude > 0.0005f * 0.0005f || Mathf.Abs(Quaternion.Dot(q, b.Q[i])) < 0.99999f) { m = true; b.P[i] = p; b.Q[i] = q; }
            }
            return m;
        }

        static bool Freezable(SkinnedMeshRenderer s)
        {
            if (!Atsuko.BloodFlow.Fast.Alive(s) || !Atsuko.BloodFlow.Fast.Enabled(s) || Atsuko.BloodFlow.Fast.RenderingOff(s) || !Atsuko.BloodFlow.Fast.Visible(s) || Atsuko.BloodFlow.Fast.SkinMesh(s) == IntPtr.Zero || !Atsuko.BloodFlow.Fast.ActiveInHierarchy(s.gameObject)) return false;
            if (Live.Contains(s.Pointer)) return false;
            var sc = s.transform.lossyScale;
            if (Mathf.Abs(sc.x - 1f) > 0.01f || Mathf.Abs(sc.y - 1f) > 0.01f || Mathf.Abs(sc.z - 1f) > 0.01f) return false;
            return true;
        }

        static bool Freeze(Body b)
        {
            b.Root.GetComponentsInChildren(false, smrTmp);
            bool any = false; foreach (var s in smrTmp) if (Freezable(s)) { any = true; break; }
            if (!any) return false;
            Probes(b);
            b.Root.GetComponentsInChildren(false, smrTmp);
            int made = 0; bool rest = false;
            budget.Restart();
            foreach (var s in smrTmp)
            {
                if (budget.Elapsed.TotalMilliseconds > 1.5) { rest = true; break; }
                if (Freezable(s) && Make(b, s)) made++;
            }
            if (made == 0) return false;
            b.Frozen = true; Frozen++; b.NextAdd = Time.time + (rest ? 0.1f : 2f);
            return true;
        }

        static bool AddMore(Body b)
        {
            b.Root.GetComponentsInChildren(false, smrTmp);
            bool any = false;
            budget.Restart();
            foreach (var s in smrTmp)
            {
                if (budget.Elapsed.TotalMilliseconds > 1.5) { b.NextAdd = Time.time + 0.1f; break; }
                if (!Freezable(s)) continue;
                bool have = false; foreach (var t in b.Tw) if (t.S == s) { have = true; break; }
                if (!have && Make(b, s)) any = true;
            }
            return any;
        }

        static bool Make(Body b, SkinnedMeshRenderer s)
        {
            try
            {
                var m = new Mesh { name = s.sharedMesh.name + " (gore frozen)" };
                s.BakeMesh(m);
                m.UploadMeshData(true);
                var go = new GameObject(s.name + " (gore frozen)") { layer = s.gameObject.layer };
                go.transform.SetParent(s.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                s.GetSharedMaterials(matA); r.sharedMaterials = matA.ToArray();
                r.shadowCastingMode = s.shadowCastingMode; r.receiveShadows = s.receiveShadows;
                r.lightProbeUsage = s.lightProbeUsage; r.reflectionProbeUsage = s.reflectionProbeUsage; r.probeAnchor = s.probeAnchor;
                r.renderingLayerMask = s.renderingLayerMask; r.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                r.allowOcclusionWhenDynamic = s.allowOcclusionWhenDynamic;
                if (s.HasPropertyBlock()) { s.GetPropertyBlock(mpb); r.SetPropertyBlock(mpb); }
                var t = new Twin { S = s, Go = go, R = r, M = m, From = s.sharedMesh, FromH = Atsuko.BloodFlow.Fast.SkinMesh(s), Lod = s.GetComponentInParent<LODGroup>(), T = s.transform, G = s.gameObject };
                if (t.Lod != null) SwapLod(t.Lod, s, r);
                s.forceRenderingOff = true;
                b.Tw.Add(t); Baked++;
                return true;
            }
            catch (Exception e) { if (logs++ < 10) Plugin.Log.LogWarning("[Gore] freezing a still body: " + e.Message); return false; }
        }

        static void SwapLod(LODGroup g, Renderer from, Renderer to)
        {
            var lods = g.GetLODs(); bool ch = false;
            for (int i = 0; i < lods.Length; i++)
            {
                var rs = lods[i].renderers; if (rs == null) continue;
                for (int j = 0; j < rs.Length; j++) if (rs[j] == from) { rs[j] = to; ch = true; }
            }
            if (ch) g.SetLODs(lods);
        }

        static void Show(Twin t, bool frozen)
        {
            if (t.S != null) t.S.forceRenderingOff = frozen || HiddenGear.Has(t.S);
            if (t.Go != null) t.Go.SetActive(frozen);
        }

        static bool Valid(Body b, bool check)
        {
            foreach (var t in b.Tw)
            {
                var s = t.S;
                if (!Atsuko.BloodFlow.Fast.Alive(s) || !Atsuko.BloodFlow.Fast.Alive(t.Go) || !Atsuko.BloodFlow.Fast.Alive(t.T) || !Atsuko.BloodFlow.Fast.Alive(t.G)) return false;
                t.Check++;
                if ((check || t.Check % 5 == 0) && (!t.T.IsChildOf(b.Root) || Atsuko.BloodFlow.Fast.SkinMesh(s) != t.FromH)) return false;
                if (!suspended && !Atsuko.BloodFlow.Fast.RenderingOff(s)) return false;
                bool shown = Atsuko.BloodFlow.Fast.Enabled(s) && Atsuko.BloodFlow.Fast.ActiveInHierarchy(t.G);
                if (Atsuko.BloodFlow.Fast.ActiveSelf(t.Go) != (shown && !suspended)) t.Go.SetActive(shown && !suspended);
                if ((check || t.Check % 3 == 0) && t.R.shadowCastingMode != s.shadowCastingMode) t.R.shadowCastingMode = s.shadowCastingMode;
                if (check || t.Check % 15 == 0)
                {
                    s.GetSharedMaterials(matA); t.R.GetSharedMaterials(matB);
                    bool same = matA.Count == matB.Count;
                    for (int i = 0; same && i < matA.Count; i++) same = Atsuko.BloodFlow.Fast.N(matA[i]) == Atsuko.BloodFlow.Fast.N(matB[i]);
                    if (!same) t.R.sharedMaterials = matA.ToArray();
                    if (s.HasPropertyBlock()) { s.GetPropertyBlock(mpb); t.R.SetPropertyBlock(mpb); }
                }
            }
            return true;
        }

        internal static void BlockChanged(Renderer r)
        {
            if (Frozen == 0 || r == null) return;
            System.IntPtr rp = r.Pointer;
            foreach (var b in order)
            {
                if (!b.Frozen) continue;
                foreach (var t in b.Tw) if ((object)t.S != null && t.S.Pointer == rp && t.R != null) { var s = t.S;  s.GetPropertyBlock(mpb); t.R.SetPropertyBlock(mpb); return; }
            }
        }

        static void Thaw(Body b)
        {
            foreach (var t in b.Tw) Release(t);
            b.Tw.Clear();
            if (b.Frozen) { b.Frozen = false; Frozen--; Thaws++; }
            if (b.Root != null) Probes(b);
        }

        static void Release(Twin t)
        {
            if (t.S != null)
            {
                if (t.Lod != null && t.R != null) SwapLod(t.Lod, t.R, t.S);
                t.S.forceRenderingOff = HiddenGear.Has(t.S);
            }
            if (t.Go != null) UnityEngine.Object.Destroy(t.Go);
            if (t.M != null) UnityEngine.Object.Destroy(t.M);
        }

        static void Drop(Body b) { foreach (var t in b.Tw) Release(t); b.Tw.Clear(); if (b.Frozen) { b.Frozen = false; Frozen--; } }
    }
}
