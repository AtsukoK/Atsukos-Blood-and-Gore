using System;
using UnityEngine;
using UV3 = UnityEngine.Vector3;
using UQ = UnityEngine.Quaternion;

namespace Atsuko.BloodFlow
{
    internal static unsafe class Fast
    {
        static bool tried;
        static delegate* unmanaged<IntPtr, byte> rEnabled, rVisible, rForceOff, goSelf, goHier;
        static delegate* unmanaged<IntPtr, IntPtr> smrMesh;
        static delegate* unmanaged<IntPtr, UV3*, UQ*, void> tPosRot;
        static delegate* unmanaged<IntPtr, UV3*, void> tPos;
        static delegate* unmanaged<IntPtr, UV3*, UV3*, void> tPoint, tDir;
        static delegate* unmanaged<float> tTime;
        static delegate* unmanaged<int> tFrame;
        static delegate* unmanaged<IntPtr, UnityEngine.Bounds*, void> rBounds;
        static delegate* unmanaged<IntPtr, int> rShadow;
        static int boundsChecks, shadowChecks;
        static int timeChecks;
        static readonly int[] checks = new int[10];
        const int Checks = 6;
        static int fails;

        static IntPtr Icall(string n)
        {
            try { return (IntPtr)Il2CppInterop.Runtime.IL2CPP.il2cpp_resolve_icall(n); } catch { return IntPtr.Zero; }
        }
        static void Init()
        {
            tried = true;
            rEnabled = (delegate* unmanaged<IntPtr, byte>)Icall("UnityEngine.Renderer::get_enabled_Injected");
            rVisible = (delegate* unmanaged<IntPtr, byte>)Icall("UnityEngine.Renderer::get_isVisible_Injected");
            rForceOff = (delegate* unmanaged<IntPtr, byte>)Icall("UnityEngine.Renderer::get_forceRenderingOff_Injected");
            goSelf = (delegate* unmanaged<IntPtr, byte>)Icall("UnityEngine.GameObject::get_activeSelf_Injected");
            goHier = (delegate* unmanaged<IntPtr, byte>)Icall("UnityEngine.GameObject::get_activeInHierarchy_Injected");
            smrMesh = (delegate* unmanaged<IntPtr, IntPtr>)Icall("UnityEngine.SkinnedMeshRenderer::get_sharedMesh_Injected");
            tPosRot = (delegate* unmanaged<IntPtr, UV3*, UQ*, void>)Icall("UnityEngine.Transform::GetPositionAndRotation_Injected");
            tPos = (delegate* unmanaged<IntPtr, UV3*, void>)Icall("UnityEngine.Transform::get_position_Injected");
            tTime = (delegate* unmanaged<float>)Icall("UnityEngine.Time::get_time");
            tFrame = (delegate* unmanaged<int>)Icall("UnityEngine.Time::get_frameCount");
            rBounds = (delegate* unmanaged<IntPtr, UnityEngine.Bounds*, void>)Icall("UnityEngine.Renderer::get_bounds_Injected");
            rShadow = (delegate* unmanaged<IntPtr, int>)Icall("UnityEngine.Renderer::get_shadowCastingMode_Injected");
            tPoint = (delegate* unmanaged<IntPtr, UV3*, UV3*, void>)Icall("UnityEngine.Transform::TransformPoint_Injected");
            tDir = (delegate* unmanaged<IntPtr, UV3*, UV3*, void>)Icall("UnityEngine.Transform::TransformDirection_Injected");
            Plugin.Log.LogInfo($"[Fast] direct reads: renderer enabled {rEnabled != null}, visible {rVisible != null}, rendering off {rForceOff != null}, active {goSelf != null}/{goHier != null}, skin mesh {smrMesh != null}, transform {tPosRot != null}/{tPos != null}, time {tTime != null}, bounds {rBounds != null}, shadows {rShadow != null}, transform point/direction {tPoint != null}/{tDir != null}");
        }
        static void Off(int k, string what)
        {
            switch (k)
            {
                case 0: rEnabled = null; break; case 1: rVisible = null; break; case 2: rForceOff = null; break; case 3: goSelf = null; break;
                case 4: goHier = null; break; case 5: smrMesh = null; break; case 6: tPosRot = null; break; case 7: tPos = null; break;
                case 8: tPoint = null; break; case 9: tDir = null; break;
            }
            if (fails++ < 10) Plugin.Log.LogWarning("[Fast] direct read of " + what + " differed from the normal one: that read uses the normal way now");
        }

        static int frameChecks;
        internal static int FrameCount
        {
            get
            {
                if (!tried) Init();
                if (tFrame == null) return Time.frameCount;
                int v = tFrame();
                if (frameChecks < Checks) { frameChecks++; int s = Time.frameCount; if (s != v) { tFrame = null; if (fails++ < 10) Plugin.Log.LogWarning("[Fast] direct frame count differed: normal way now"); return s; } }
                return v;
            }
        }

        internal static float Now
        {
            get
            {
                if (!tried) Init();
                if (tTime == null) return Time.time;
                float v = tTime();
                if (timeChecks < Checks) { timeChecks++; float s = Time.time; if (Math.Abs(s - v) > 0.0001f) { tTime = null; if (fails++ < 10) Plugin.Log.LogWarning("[Fast] direct time differed: normal way now"); return s; } }
                return v;
            }
        }

        internal static bool Bounds(Renderer r, out Vector3 centre, out Vector3 extents)
        {
            if (!tried) Init(); var p = N(r);
            if (p == IntPtr.Zero) { centre = default; extents = default; return false; }
            UnityEngine.Bounds b;
            if (rBounds == null) b = r.bounds;
            else
            {
                rBounds(p, &b);
                if (boundsChecks < Checks)
                {
                    boundsChecks++; var s = r.bounds;
                    if (((Vector3)s.m_Center - (Vector3)b.m_Center).sqrMagnitude > 1e-6f || ((Vector3)s.m_Extents - (Vector3)b.m_Extents).sqrMagnitude > 1e-6f)
                    { rBounds = null; if (fails++ < 10) Plugin.Log.LogWarning("[Fast] direct bounds differed: normal way now"); b = s; }
                }
            }
            centre = b.m_Center; extents = b.m_Extents; return true;
        }
        internal static UnityEngine.Rendering.ShadowCastingMode Shadow(Renderer r)
        {
            if (!tried) Init(); var p = N(r);
            if (p == IntPtr.Zero || rShadow == null) return r.shadowCastingMode;
            var v = (UnityEngine.Rendering.ShadowCastingMode)rShadow(p);
            if (shadowChecks < Checks) { shadowChecks++; var s = r.shadowCastingMode; if (s != v) { rShadow = null; if (fails++ < 10) Plugin.Log.LogWarning("[Fast] direct shadow mode differed: normal way now"); return s; } }
            return v;
        }

        internal static IntPtr N(UnityEngine.Object o)
        {
            if (o is null) return IntPtr.Zero;
            try { return o.m_CachedPtr; } catch { return IntPtr.Zero; }
        }
        internal static bool Alive(UnityEngine.Object o) => N(o) != IntPtr.Zero;

        static bool Slow(int k, UnityEngine.Object o)
        {
            switch (k)
            {
                case 0: return ((Renderer)o).enabled;
                case 1: return ((Renderer)o).isVisible;
                case 2: return ((Renderer)o).forceRenderingOff;
                case 3: return ((GameObject)o).activeSelf;
                default: return ((GameObject)o).activeInHierarchy;
            }
        }
        static readonly string[] what = { "renderer enabled", "renderer visible", "rendering off", "active", "active in hierarchy" };
        static bool Bool(delegate* unmanaged<IntPtr, byte> f, int k, UnityEngine.Object o)
        {
            if (!tried) Init();
            var p = N(o); if (p == IntPtr.Zero) return false;
            if (f == null) return Slow(k, o);
            bool v = f(p) != 0;
            if (checks[k] < Checks) { checks[k]++; bool s = Slow(k, o); if (s != v) { Off(k, what[k]); return s; } }
            return v;
        }
        internal static bool Enabled(Renderer r) { if (!tried) Init(); return Bool(rEnabled, 0, r); }
        internal static bool Visible(Renderer r) { if (!tried) Init(); return Bool(rVisible, 1, r); }
        internal static bool RenderingOff(Renderer r) { if (!tried) Init(); return Bool(rForceOff, 2, r); }
        internal static bool ActiveSelf(GameObject g) { if (!tried) Init(); return Bool(goSelf, 3, g); }
        internal static bool ActiveInHierarchy(GameObject g) { if (!tried) Init(); return Bool(goHier, 4, g); }
        internal static IntPtr SkinMesh(SkinnedMeshRenderer s)
        {
            if (!tried) Init(); var p = N(s); if (p == IntPtr.Zero) return IntPtr.Zero;
            if (smrMesh == null) return N(s.sharedMesh);
            IntPtr v = smrMesh(p);
            if (checks[5] < Checks)
            {
                checks[5]++; IntPtr again = smrMesh(p); bool none = N(s.sharedMesh) == IntPtr.Zero;
                if (again != v || (v == IntPtr.Zero) != none) { Off(5, "skin mesh"); return N(s.sharedMesh); }
            }
            return v;
        }
        internal static bool PosRot(Transform t, out Vector3 pos, out Quaternion rot)
        {
            if (!tried) Init(); var p = N(t);
            if (p == IntPtr.Zero) { pos = default; rot = default; return false; }
            if (tPosRot == null) { pos = t.position; rot = t.rotation; return true; }
            UV3 a; UQ b; tPosRot(p, &a, &b); pos = a; rot = b;
            if (checks[6] < Checks)
            {
                checks[6]++; Vector3 sp = t.position; Quaternion sq = t.rotation;
                if ((sp - pos).sqrMagnitude > 1e-8f || Mathf.Abs(Quaternion.Dot(sq, rot)) < 0.99999f) { Off(6, "transform position and rotation"); pos = sp; rot = sq; }
            }
            return true;
        }
        internal static Vector3 Pos(Transform t)
        {
            if (!tried) Init(); var p = N(t);
            if (p == IntPtr.Zero) return t.position;
            if (tPos == null) return t.position;
            UV3 a; tPos(p, &a); Vector3 v = a;
            if (checks[7] < Checks) { checks[7]++; Vector3 s = t.position; if ((s - v).sqrMagnitude > 1e-8f) { Off(7, "transform position"); return s; } }
            return v;
        }
        internal static Vector3 TPoint(Transform t, Vector3 lp)
        {
            if (!tried) Init(); var p = N(t);
            if (p == IntPtr.Zero || tPoint == null) return t.TransformPoint(lp);
            UV3 a = lp, r; tPoint(p, &a, &r); Vector3 v = r;
            if (checks[8] < Checks) { checks[8]++; Vector3 s = t.TransformPoint(lp); if ((s - v).sqrMagnitude > 1e-8f) { Off(8, "transform point"); return s; } }
            return v;
        }
        internal static Vector3 TDir(Transform t, Vector3 ld)
        {
            if (!tried) Init(); var p = N(t);
            if (p == IntPtr.Zero || tDir == null) return t.TransformDirection(ld);
            UV3 a = ld, r; tDir(p, &a, &r); Vector3 v = r;
            if (checks[9] < Checks) { checks[9]++; Vector3 s = t.TransformDirection(ld); if ((s - v).sqrMagnitude > 1e-8f) { Off(9, "transform direction"); return s; } }
            return v;
        }
    }
}
