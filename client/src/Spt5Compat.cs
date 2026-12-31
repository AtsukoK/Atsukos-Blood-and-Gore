using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UV2 = UnityEngine.Vector2;
using UV3 = UnityEngine.Vector3;
using UV4 = UnityEngine.Vector4;
using UC = UnityEngine.Color;
using UM = UnityEngine.Matrix4x4;

namespace Atsuko.BloodFlow
{
    internal static class Spt5
    {
        public static T As<T>(this object o) where T : Il2CppObjectBase => o is Il2CppObjectBase b ? b.TryCast<T>() : null;
        public static bool Is<T>(this object o) where T : Il2CppObjectBase => o is Il2CppObjectBase b && b.TryCast<T>() != null;
        public static bool Same(object a, object b)
        {
            if (a is null || b is null) return a is null && b is null;
            return a is Il2CppObjectBase x && b is Il2CppObjectBase y ? x.Pointer == y.Pointer : ReferenceEquals(a, b);
        }

        public static string ShooterId(EFT.Ballistics.Shot s)
        {
            try
            {
                var id = s.Player?.iPlayer?.ProfileId;
                if (!string.IsNullOrEmpty(id)) return id;
                var gw = Comfort.Common.Singleton<EFT.GameWorld>.Instance;
                return gw != null && s.PlayerRaidId != 0 ? gw.GetEverExistedPlayerByID(s.PlayerRaidId)?.ProfileId : null;
            }
            catch { return null; }
        }
        public static string Il2Name(object o) { try { return o is Il2CppObjectBase b ? b.Cast<Il2CppSystem.Object>().GetIl2CppType().Name : null; } catch { return null; } }
        public static T[] Arr<T>(this Il2CppStructArray<T> a) where T : unmanaged { if (a == null) return null; var r = new T[a.Length]; for (int i = 0; i < r.Length; i++) r[i] = a[i]; return r; }
        public static T[] Arr<T>(this Il2CppReferenceArray<T> a) where T : Il2CppObjectBase { if (a == null) return null; var r = new T[a.Length]; for (int i = 0; i < r.Length; i++) r[i] = a[i]; return r; }
        [ThreadStatic] static bool attached; [ThreadStatic] static IntPtr mine;
        public static void Attach()
        {
            if (attached) return;
            attached = true;
            try
            {
                if (Il2CppInterop.Runtime.IL2CPP.il2cpp_thread_current() != IntPtr.Zero) return;
                mine = Il2CppInterop.Runtime.IL2CPP.il2cpp_thread_attach(Il2CppInterop.Runtime.IL2CPP.il2cpp_domain_get());
            }
            catch { }
        }
        public static void Detach()
        {
            if (mine == IntPtr.Zero) return;
            var t = mine; mine = IntPtr.Zero; attached = false;
            try { Il2CppInterop.Runtime.IL2CPP.il2cpp_thread_detach(t); } catch { }
        }
        public static float MassOf(EFT.Ballistics.Shot s)
        {
            try
            {
                var a = s?.Ammo.As<EFT.InventoryLogic.Ammo>();
                if (a != null && a.AmmoTemplate != null && a.AmmoTemplate.BulletMassGram > 0f) return a.AmmoTemplate.BulletMassGram;
                return s != null ? s.BulletMassGram : 0f;
            }
            catch { return s != null ? s.BulletMassGram : 0f; }
        }
        public static List<Transform> Kids(Component c)
        {
            var r = new List<Transform>();
            if (c == null) return r;
            var t = c.transform;
            for (int i = 0, n = t.childCount; i < n; i++) r.Add(t.GetChild(i));
            return r;
        }
        public static byte[] BonesPerVertex(Mesh m)
        {
            var bw = WeightsRead(m); int n = bw == null ? 0 : bw.Length; var r = new byte[n];
            for (int i = 0; i < n; i++) { var w = bw[i]; r[i] = (byte)((w.weight0 > 0f ? 1 : 0) + (w.weight1 > 0f ? 1 : 0) + (w.weight2 > 0f ? 1 : 0) + (w.weight3 > 0f ? 1 : 0)); }
            return r;
        }
        public static void SplitWeights(Mesh m, out byte[] cnt, out BoneWeight1[] all)
        {
            var bw = WeightsRead(m); int n = bw == null ? 0 : bw.Length;
            cnt = new byte[n]; int tot = 0;
            for (int i = 0; i < n; i++) { var w = bw[i]; int c = (w.weight0 > 0f ? 1 : 0) + (w.weight1 > 0f ? 1 : 0) + (w.weight2 > 0f ? 1 : 0) + (w.weight3 > 0f ? 1 : 0); cnt[i] = (byte)c; tot += c; }
            all = new BoneWeight1[tot]; int o = 0;
            for (int i = 0; i < n; i++)
            {
                var w = bw[i];
                if (w.weight0 > 0f) all[o++] = new BoneWeight1 { boneIndex = w.boneIndex0, weight = w.weight0 };
                if (w.weight1 > 0f) all[o++] = new BoneWeight1 { boneIndex = w.boneIndex1, weight = w.weight1 };
                if (w.weight2 > 0f) all[o++] = new BoneWeight1 { boneIndex = w.boneIndex2, weight = w.weight2 };
                if (w.weight3 > 0f) all[o++] = new BoneWeight1 { boneIndex = w.boneIndex3, weight = w.weight3 };
            }
        }
        public static BoneWeight1[] AllBoneWeights(Mesh m)
        {
            var bw = WeightsRead(m); int n = bw == null ? 0 : bw.Length; var r = new List<BoneWeight1>(n * 2);
            for (int i = 0; i < n; i++)
            {
                var w = bw[i];
                if (w.weight0 > 0f) r.Add(new BoneWeight1 { boneIndex = w.boneIndex0, weight = w.weight0 });
                if (w.weight1 > 0f) r.Add(new BoneWeight1 { boneIndex = w.boneIndex1, weight = w.weight1 });
                if (w.weight2 > 0f) r.Add(new BoneWeight1 { boneIndex = w.boneIndex2, weight = w.weight2 });
                if (w.weight3 > 0f) r.Add(new BoneWeight1 { boneIndex = w.boneIndex3, weight = w.weight3 });
            }
            return r.ToArray();
        }
        public static string[] TexNames(this Material m)
        {
            var r = new List<string>();
            var sh = m != null ? m.shader : null;
            if (sh == null) return r.ToArray();
            for (int i = 0, n = sh.GetPropertyCount(); i < n; i++) { var pn = sh.GetPropertyName(i); if (m.HasTexture(pn)) r.Add(pn); }
            return r.ToArray();
        }
        public static object[] NetOut(object[] a) { if (a != null) for (int i = 0; i < a.Length; i++) a[i] = ToUnity(a[i]); return a; }
        public static object[] NetIn(object[] a) { if (a != null) for (int i = 0; i < a.Length; i++) a[i] = FromUnity(a[i]); return a; }
        static object ToUnity(object o)
        {
            switch (o)
            {
                case Vector3 v: return (UV3)v;
                case Vector2 v: return (UV2)v;
                case Vector4 v: return (UV4)v;
                case Quaternion q: return (UnityEngine.Quaternion)q;
                case Vector3[] va: { var r = new UV3[va.Length]; for (int i = 0; i < va.Length; i++) r[i] = va[i]; return r; }
                case Quaternion[] qa: { var r = new UnityEngine.Quaternion[qa.Length]; for (int i = 0; i < qa.Length; i++) r[i] = qa[i]; return r; }
                case object[] oa: return NetOut(oa);
                default: return o;
            }
        }
        static object FromUnity(object o)
        {
            switch (o)
            {
                case UV3 v: return (Vector3)v;
                case UV2 v: return (Vector2)v;
                case UV4 v: return (Vector4)v;
                case UnityEngine.Quaternion q: return (Quaternion)q;
                case UV3[] va: { var r = new Vector3[va.Length]; for (int i = 0; i < va.Length; i++) r[i] = va[i]; return r; }
                case UnityEngine.Quaternion[] qa: { var r = new Quaternion[qa.Length]; for (int i = 0; i < qa.Length; i++) r[i] = qa[i]; return r; }
                case object[] oa: return NetIn(oa);
                default: return o;
            }
        }
        public sealed class PtrEq<T> : IEqualityComparer<T>
        {
            public static readonly PtrEq<T> I = new PtrEq<T>();
            public bool Equals(T a, T b) => Same(a, b);
            public int GetHashCode(T o) => o is Il2CppObjectBase b ? b.Pointer.GetHashCode() : (o == null ? 0 : o.GetHashCode());
        }
        public sealed class MongoEq : IEqualityComparer<EFT.MongoID>
        {
            public static readonly MongoEq I = new MongoEq();
            public bool Equals(EFT.MongoID a, EFT.MongoID b) => (a is null && b is null) || (!(a is null) && !(b is null) && a.ToString() == b.ToString());
            public int GetHashCode(EFT.MongoID o) => o is null ? 0 : o.ToString().GetHashCode();
        }

        public static T LoadAs<T>(this AssetBundle b, string name) where T : UnityEngine.Object
        {
            var o = b.LoadAsset(name, Il2CppType.Of<T>());
            return o == null ? null : o.TryCast<T>();
        }
        public static T[] LoadAllAs<T>(this AssetBundle b) where T : UnityEngine.Object
        {
            var all = b.LoadAllAssets(Il2CppType.Of<T>());
            var res = new List<T>();
            if (all != null) foreach (var o in all) { var t = o?.TryCast<T>(); if (t != null) res.Add(t); }
            return res.ToArray();
        }

        static class CL<T> where T : Component { internal static Il2CppSystem.Collections.Generic.List<T> L; }
        static Il2CppSystem.Collections.Generic.List<T> CBuf<T>() where T : Component { var l = CL<T>.L ??= new Il2CppSystem.Collections.Generic.List<T>(); l.Clear(); return l; }
        static void CInto<T>(Il2CppSystem.Collections.Generic.List<T> l, List<T> result) where T : Il2CppObjectBase
        { result.Clear(); int n = l.Count; for (int i = 0; i < n; i++) result.Add(l[i]); l.Clear(); }
        public static void GetComponentsInChildren<T>(this Component c, bool includeInactive, List<T> result) where T : Component
        { result.Clear(); if (c == null) return; var l = CBuf<T>(); c.GetComponentsInChildren<T>(includeInactive, l); CInto(l, result); }
        public static void GetComponentsInChildren<T>(this Component c, List<T> result) where T : Component
        { result.Clear(); if (c == null) return; var l = CBuf<T>(); c.GetComponentsInChildren<T>(false, l); CInto(l, result); }
        public static void GetComponentsInChildren<T>(this GameObject g, bool includeInactive, List<T> result) where T : Component
        { result.Clear(); if (g == null) return; var l = CBuf<T>(); g.GetComponentsInChildren<T>(includeInactive, l); CInto(l, result); }
        public static void GetComponentsInChildren<T>(this GameObject g, List<T> result) where T : Component
        { result.Clear(); if (g == null) return; var l = CBuf<T>(); g.GetComponentsInChildren<T>(false, l); CInto(l, result); }
        public static void GetComponents<T>(this Component c, List<T> result) where T : Component
        { result.Clear(); if (c == null) return; var l = CBuf<T>(); c.GetComponents<T>(l); CInto(l, result); }
        public static void GetComponents<T>(this GameObject g, List<T> result) where T : Component
        { result.Clear(); if (g == null) return; var l = CBuf<T>(); g.GetComponents<T>(l); CInto(l, result); }
        public static void GetComponentsInParent<T>(this Component c, bool includeInactive, List<T> result) where T : Component
        { result.Clear(); if (c == null) return; var l = CBuf<T>(); c.GetComponentsInParent<T>(includeInactive, l); CInto(l, result); }
        static Il2CppSystem.Collections.Generic.List<Material> matBuf;
        public static void GetSharedMaterials(this Renderer r, List<Material> result)
        { result.Clear(); if (r == null) return; var l = matBuf ??= new Il2CppSystem.Collections.Generic.List<Material>(); l.Clear(); r.GetSharedMaterials(l); for (int i = 0; i < l.Count; i++) result.Add(l[i]); l.Clear(); }
        public static void GetMaterials(this Renderer r, List<Material> result)
        { result.Clear(); if (r == null) return; var m = r.materials; if (m != null) foreach (var x in m) result.Add(x); }
        public static void SetSharedMaterials(this Renderer r, List<Material> mats) { r.sharedMaterials = new Il2CppReferenceArray<Material>(mats.ToArray()); }
        public static void SetMaterials(this Renderer r, List<Material> mats) { r.materials = new Il2CppReferenceArray<Material>(mats.ToArray()); }

        internal static class Scratch<T> where T : unmanaged
        {
            static Il2CppStructArray<T> a; static int cap;
            internal static Il2CppStructArray<T> Fill<TS>(ReadOnlySpan<TS> s) where TS : unmanaged
            {
                if (a == null || cap < s.Length) { cap = Math.Max(s.Length, Math.Max(256, cap * 2)); a = new Il2CppStructArray<T>(cap); }
                Atsuko.FastMath.Mem.Put(a, 0, s);
                return a;
            }
            internal static void Reserve(int n) { if (a == null || cap < n) { cap = n; a = new Il2CppStructArray<T>(cap); } }
        }
        internal static void ReserveMeshScratch(int verts, int indices)
        {
            Scratch<UV3>.Reserve(verts); Scratch<UV2>.Reserve(verts); Scratch<UV4>.Reserve(verts); Scratch<UC>.Reserve(verts); Scratch<int>.Reserve(indices);
        }
        static ReadOnlySpan<T> Sp<T>(List<T> l) => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(l);
        static Il2CppStructArray<UV3> P3(ReadOnlySpan<Vector3> s) => Scratch<UV3>.Fill(s);
        static Il2CppStructArray<UV2> P2(ReadOnlySpan<Vector2> s) => Scratch<UV2>.Fill(s);
        static Il2CppStructArray<UV4> P4(ReadOnlySpan<Vector4> s) => Scratch<UV4>.Fill(s);
        static Il2CppStructArray<UC> PC(ReadOnlySpan<Color> s) => Scratch<UC>.Fill(s);
        static Il2CppStructArray<int> PI(ReadOnlySpan<int> s) => Scratch<int>.Fill(s);

        public static void SetVertices(this Mesh m, List<Vector3> v) => m.SetVertices(P3(Sp(v)), 0, v.Count);
        public static void SetVertices(this Mesh m, Vector3[] v) => m.SetVertices(P3(v), 0, v.Length);
        public static void SetNormals(this Mesh m, List<Vector3> v) => m.SetNormals(P3(Sp(v)), 0, v.Count);
        public static void SetNormals(this Mesh m, Vector3[] v) => m.SetNormals(P3(v), 0, v.Length);
        public static void SetTangents(this Mesh m, List<Vector4> v) => m.SetTangents(P4(Sp(v)), 0, v.Count);
        public static void SetTangents(this Mesh m, Vector4[] v) => m.SetTangents(P4(v), 0, v.Length);
        public static void SetColors(this Mesh m, List<Color> v) => m.SetColors(PC(Sp(v)), 0, v.Count);
        public static void SetColors(this Mesh m, Color[] v) => m.SetColors(PC(v), 0, v.Length);
        public static void SetUVs(this Mesh m, int ch, List<Vector2> v) => m.SetUVs(ch, P2(Sp(v)), 0, v.Count);
        public static void SetUVs(this Mesh m, int ch, List<Vector3> v) => m.SetUVs(ch, P3(Sp(v)), 0, v.Count);
        public static void SetUVs(this Mesh m, int ch, List<Vector4> v) => m.SetUVs(ch, P4(Sp(v)), 0, v.Count);
        public static void SetUVs(this Mesh m, int ch, Vector2[] v) => m.SetUVs(ch, P2(v), 0, v.Length);
        public static void SetUVs(this Mesh m, int ch, Vector3[] v) => m.SetUVs(ch, P3(v), 0, v.Length);
        public static void SetUVs(this Mesh m, int ch, Vector4[] v) => m.SetUVs(ch, P4(v), 0, v.Length);
        public static void SetTriangles(this Mesh m, List<int> t, int sub) => m.SetTriangles(PI(Sp(t)), 0, t.Count, sub, true, 0);
        public static void SetTriangles(this Mesh m, List<int> t, int sub, bool calculateBounds) => m.SetTriangles(PI(Sp(t)), 0, t.Count, sub, calculateBounds, 0);
        public static void SetTriangles(this Mesh m, List<int> t, int sub, bool calculateBounds, int baseVertex) => m.SetTriangles(PI(Sp(t)), 0, t.Count, sub, calculateBounds, baseVertex);
        public static void SetIndices(this Mesh m, List<int> t, MeshTopology top, int sub) => m.SetIndices(PI(Sp(t)), 0, t.Count, top, sub, true, 0);
        public static void SetIndices(this Mesh m, List<int> t, MeshTopology top, int sub, bool calc) => m.SetIndices(PI(Sp(t)), 0, t.Count, top, sub, calc, 0);
        public static void SetIndices(this Mesh m, List<int> t, MeshTopology top, int sub, bool calc, int baseVertex) => m.SetIndices(PI(Sp(t)), 0, t.Count, top, sub, calc, baseVertex);
        public static void Tris(this Mesh m, int[] t, int sub, bool calculateBounds = true, int baseVertex = 0) => m.SetTriangles(PI(t), 0, t.Length, sub, calculateBounds, baseVertex);
        public static void Tris(this Mesh m, List<int> t, int sub, bool calculateBounds = true, int baseVertex = 0) => m.SetTriangles(PI(Sp(t)), 0, t.Count, sub, calculateBounds, baseVertex);
        public static void Idx(this Mesh m, int[] t, MeshTopology top, int sub, bool calc = true, int baseVertex = 0) => m.SetIndices(PI(t), 0, t.Length, top, sub, calc, baseVertex);
        public static void Idx(this Mesh m, List<int> t, MeshTopology top, int sub, bool calc = true, int baseVertex = 0) => m.SetIndices(PI(Sp(t)), 0, t.Count, top, sub, calc, baseVertex);

        static class RB<T> where T : unmanaged { internal static readonly Il2CppSystem.Collections.Generic.List<T> L = new Il2CppSystem.Collections.Generic.List<T>(); }
        static void Into<TS, TD>(Il2CppSystem.Collections.Generic.List<TS> l, List<TD> res) where TS : unmanaged where TD : unmanaged
        {
            res.Clear(); int n = l._size; if (n <= 0) return;
            System.Runtime.InteropServices.CollectionsMarshal.SetCount(res, n);
            Atsuko.FastMath.Mem.Get<TS, TD>(l._items, 0, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(res));
        }
        static Il2CppSystem.Collections.Generic.List<T> Buf<T>() where T : unmanaged { var l = RB<T>.L; l.Clear(); return l; }
        public static void GetVertices(this Mesh m, List<Vector3> res) { var l = Buf<UV3>(); m.GetVertices(l); Into(l, res); }
        public static void GetNormals(this Mesh m, List<Vector3> res) { var l = Buf<UV3>(); m.GetNormals(l); Into(l, res); }
        public static void GetTangents(this Mesh m, List<Vector4> res) { var l = Buf<UV4>(); m.GetTangents(l); Into(l, res); }
        public static void GetColors(this Mesh m, List<Color> res) { var l = Buf<UC>(); m.GetColors(l); Into(l, res); }
        public static void GetUVs(this Mesh m, int ch, List<Vector2> res) { var l = Buf<UV2>(); m.GetUVs(ch, l); Into(l, res); }
        public static void GetUVs(this Mesh m, int ch, List<Vector3> res) { var l = Buf<UV3>(); m.GetUVs(ch, l); Into(l, res); }
        public static void GetUVs(this Mesh m, int ch, List<Vector4> res) { var l = Buf<UV4>(); m.GetUVs(ch, l); Into(l, res); }
        public static void GetTriangles(this Mesh m, List<int> res, int sub) { var l = Buf<int>(); m.GetTriangles(l, sub); Into(l, res); }
        public static void GetTriangles(this Mesh m, List<int> res, int sub, bool applyBaseVertex) { var l = Buf<int>(); m.GetTriangles(l, sub, applyBaseVertex); Into(l, res); }
        public static void GetIndices(this Mesh m, List<int> res, int sub) { var l = Buf<int>(); m.GetIndices(l, sub); Into(l, res); }
        public static void GetBindposes(this Mesh m, List<Matrix4x4> res) { var l = Buf<UM>(); m.GetBindposes(l); Into(l, res); }
        public static void GetBoneWeights(this Mesh m, List<BoneWeight> res) { res.Clear(); res.AddRange(WeightsRead(m)); }
        public static int[] TriRead(this Mesh m, int sub) { var l = Buf<int>(); m.GetTriangles(l, sub); return Atsuko.FastMath.Mem.Read<int, int>(l); }
        public static Vector3[] VertRead(this Mesh m) { var l = Buf<UV3>(); m.GetVertices(l); return Atsuko.FastMath.Mem.Read<UV3, Vector3>(l); }
        public static Vector3[] NormRead(this Mesh m) { var l = Buf<UV3>(); m.GetNormals(l); return Atsuko.FastMath.Mem.Read<UV3, Vector3>(l); }
        public static Vector4[] TanRead(this Mesh m) { var l = Buf<UV4>(); m.GetTangents(l); return Atsuko.FastMath.Mem.Read<UV4, Vector4>(l); }
        public static Matrix4x4[] BindRead(this Mesh m) { var l = Buf<UM>(); m.GetBindposes(l); return Atsuko.FastMath.Mem.Read<UM, Matrix4x4>(l); }
        static readonly Dictionary<int, BoneWeight[]> wCache = new Dictionary<int, BoneWeight[]>();
        static BoneWeight[] WeightsRead(Mesh m)
        {
            int id = m.GetInstanceID(), n = m.vertexCount;
            if (wCache.TryGetValue(id, out var c) && c != null && c.Length == n) return c;
            var r = Atsuko.FastMath.Mem.Read<UnityEngine.BoneWeight, BoneWeight>(m.boneWeights);
            if (r != null && r.Length == n) { if (wCache.Count > 400) wCache.Clear(); wCache[id] = r; }
            return r;
        }
        public static void WeightsChanged(Mesh m) { if (m != null) wCache.Remove(m.GetInstanceID()); }
        public static void WeightsSame(Mesh from, Mesh to) { if (from != null && to != null && wCache.TryGetValue(from.GetInstanceID(), out var c) && c != null && c.Length == to.vertexCount) wCache[to.GetInstanceID()] = c; }
        public static void WeightsAhead(Mesh m) { if (m != null && m.isReadable) WeightsRead(m); }
        public static BoneWeight[] WeightRead(this Mesh m) { var w = WeightsRead(m); return w != null ? (BoneWeight[])w.Clone() : null; }
        public static Vector2[] UvRead(this Mesh m, int ch = 0) { var l = Buf<UV2>(); m.GetUVs(ch, l); return Atsuko.FastMath.Mem.Read<UV2, Vector2>(l); }
        public static int[] TriAll(this Mesh m)
        {
            int subs = m.subMeshCount; long total = 0;
            for (int k = 0; k < subs; k++) if (m.GetTopology(k) == MeshTopology.Triangles) total += m.GetIndexCount(k);
            var res = new int[total]; int at = 0; var l = Buf<int>();
            for (int k = 0; k < subs; k++)
            {
                if (m.GetTopology(k) != MeshTopology.Triangles) continue;
                m.GetTriangles(l, k); int n = l._size; if (n <= 0) continue;
                if (at + n > res.Length) n = res.Length - at;
                Atsuko.FastMath.Mem.Get<int, int>(l._items, 0, new System.Span<int>(res, at, n)); at += n;
            }
            return at == res.Length ? res : res.AsSpan(0, at).ToArray();
        }
        public static int[] Ints(this Il2CppStructArray<int> a) => Atsuko.FastMath.Mem.Read<int, int>(a);

        public static void SetVectorArray(this MaterialPropertyBlock b, int id, Vector4[] v) => b.SetVectorArray(id, v.U(8));
        public static void SetVectorArray(this MaterialPropertyBlock b, int id, List<Vector4> v) => b.SetVectorArray(id, Atsuko.FastMath.FastArrays.U(v.ToArray(), 8));
        public static void SetVectorArray(this Material m, int id, Vector4[] v) => m.SetVectorArray(id, v.U(8));
        public static void SetVectorArray(this Material m, int id, List<Vector4> v) => m.SetVectorArray(id, Atsuko.FastMath.FastArrays.U(v.ToArray(), 8));
        public static void SetFloatArray(this MaterialPropertyBlock b, int id, float[] v) => b.SetFloatArray(id, (Il2CppStructArray<float>)v);
        public static void SetFloatArray(this Material m, int id, float[] v) => m.SetFloatArray(id, (Il2CppStructArray<float>)v);
        public static void SetMatrixArray(this Material m, int id, Matrix4x4[] v) => m.SetMatrixArray(id, v.U());
        public static void SetMatrixArray(this MaterialPropertyBlock b, int id, Matrix4x4[] v) => b.SetMatrixArray(id, v.U());
        public static void SetVectorArray(this MaterialPropertyBlock b, string n, Vector4[] v) => b.SetVectorArray(n, v.U());
        public static void SetVectorArray(this MaterialPropertyBlock b, string n, List<Vector4> v) => b.SetVectorArray(n, Atsuko.FastMath.FastArrays.U(v.ToArray(), 8));
        public static void SetVectorArray(this Material m, string n, Vector4[] v) => m.SetVectorArray(n, v.U());
        public static void SetVectorArray(this Material m, string n, List<Vector4> v) => m.SetVectorArray(n, Atsuko.FastMath.FastArrays.U(v.ToArray(), 8));
        public static void SetGlobalVectorArray(string n, Vector4[] v) => SetGlobalVectorArray(Shader.PropertyToID(n), v);
        static UnityEngine.Rendering.CommandBuffer globals;
        public static void SetGlobalVectorArray(int id, Vector4[] v)
        {
            if (globals == null) globals = new UnityEngine.Rendering.CommandBuffer { name = "Blood and Gore globals" };
            globals.Clear();
            globals.SetGlobalVectorArray(id, v.U());
            Graphics.ExecuteCommandBuffer(globals);
        }
        public static void SetGlobalFloatArray(int id, float[] v) => Shader.SetGlobalFloatArray(id, (Il2CppStructArray<float>)v);

        public static bool TryPlugin(string guid, out BepInEx.PluginInfo info)
        {
            info = null;
            try
            {
                var all = BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance?.Plugins;
                if (all != null && all.TryGetValue(guid, out info)) return true;
            }
            catch { }
            return LoadedGuids().Contains(guid);
        }
        static HashSet<string> guids; static int guidAsmCount;
        static HashSet<string> LoadedGuids()
        {
            var asms = AppDomain.CurrentDomain.GetAssemblies();
            if (guids != null && guidAsmCount == asms.Length) return guids;
            var r = new HashSet<string>();
            foreach (var a in asms)
            {
                try
                {
                    if (a.IsDynamic) continue;
                    foreach (var t in a.GetTypes())
                        foreach (var at in t.GetCustomAttributes(typeof(BepInEx.BepInPlugin), false)) r.Add(((BepInEx.BepInPlugin)at).GUID);
                }
                catch (System.Reflection.ReflectionTypeLoadException e) { foreach (var t in e.Types) if (t != null) try { foreach (var at in t.GetCustomAttributes(typeof(BepInEx.BepInPlugin), false)) r.Add(((BepInEx.BepInPlugin)at).GUID); } catch { } }
                catch { }
            }
            guids = r; guidAsmCount = asms.Length;
            return r;
        }
        public static bool HasPlugin(string guid) => TryPlugin(guid, out _);
        public static IEnumerable<BepInEx.PluginInfo> AllPlugins()
        {
            var all = BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance?.Plugins;
            return all == null ? Enumerable.Empty<BepInEx.PluginInfo>() : all.Values;
        }
        public static BepInEx.Configuration.ConfigFile ConfigOf(BepInEx.PluginInfo info) =>
            info?.Instance is BepInEx.Unity.IL2CPP.BasePlugin bp ? bp.Config : null;

        public static void AddPreCull(Action<Camera> a)
        {
            Camera.CameraCallback cb = a;
            Camera.onPreCull = Camera.onPreCull == null ? cb : Il2CppSystem.Delegate.Combine(Camera.onPreCull, cb).Cast<Camera.CameraCallback>();
        }
        public static void AddPostRender(Action<Camera> a)
        {
            Camera.CameraCallback cb = a;
            Camera.onPostRender = Camera.onPostRender == null ? cb : Il2CppSystem.Delegate.Combine(Camera.onPostRender, cb).Cast<Camera.CameraCallback>();
        }
        public static void AddPreRender(Action<Camera> a)
        {
            Camera.CameraCallback cb = a;
            Camera.onPreRender = Camera.onPreRender == null ? cb : Il2CppSystem.Delegate.Combine(Camera.onPreRender, cb).Cast<Camera.CameraCallback>();
        }

        public static string PluginDir => System.IO.Path.GetDirectoryName(typeof(Spt5).Assembly.Location);
    }
}
