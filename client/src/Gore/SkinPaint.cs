using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.Gore
{
    internal static class SkinPaint
    {
        internal static bool On => Plugin.SkinPaint != null && Plugin.SkinPaint.Value && Plugin.BodyShader != null;
        internal const int Channel = 6;

        sealed class MeshData { public Mesh M; public int N; public Vector3[] V; public BoneWeight[] W; public Matrix4x4[] BP; public bool Ok; public string Why; public Matrix4x4 C, CI; }
        static readonly Dictionary<IntPtr, MeshData> meshes = new Dictionary<IntPtr, MeshData>();
        internal static int Prepared, NotPrepared, Converted, NotConverted; internal static double PrepMs, ConvMs;
        static int logged;

        static MeshData DataOf(Mesh m)
        {
            if (m == null) return null;
            if (meshes.TryGetValue(m.Pointer, out var d) && d != null && ReferenceEquals(d.M, m) && d.N == m.vertexCount) return d;
            return null;
        }

        internal static int Ready(SkinnedMeshRenderer s)
        {
            if (!On || s == null) return 0;
            var m = s.sharedMesh;
            if (m == null) return 0;
            var d = DataOf(m);
            if (d != null) return d.Ok ? 1 : -1;
            if (!m.isReadable)
            {
                if (!GpuMesh.Usable(s)) return 0;
                m = s.sharedMesh;
                if (m == null || !m.isReadable) return 0;
                d = DataOf(m);
                if (d != null) return d.Ok ? 1 : -1;
            }
            long pr = Prof.Now; var t0 = Time.realtimeSinceStartupAsDouble;
            d = new MeshData { M = m, N = m.vertexCount };
            try
            {
                d.V = Mem.Read<UnityEngine.Vector3, Vector3>(m.vertices);
                d.W = m.WeightRead();
                d.BP = Mem.Read<UnityEngine.Matrix4x4, Matrix4x4>(m.bindposes);
                if (d.V == null || d.V.Length == 0 || d.V.Length != d.N) d.Why = "no vertices";
                else if (d.W == null || d.W.Length != d.N) d.Why = "no bone weights";
                else if (d.BP == null || d.BP.Length == 0) d.Why = "no bind poses";
                else if (m.HasVertexAttribute(VertexAttribute.TexCoord6) && !Ours.Contains(m.Pointer) && !m.name.Contains("(readable)")) d.Why = "uv channel 6 already used";
                else
                {
                    d.C = BodyFrame(s, d.BP, out float dev); d.CI = d.C.inverse;
                    var bv = new Vector3[d.N]; for (int i = 0; i < d.N; i++) { bv[i] = d.C.MultiplyPoint3x4(d.V[i]); Grow(bv[i]); }
                    if (logged < 24 && dev > 1e-3f) Plugin.Log.LogInfo($"[Gore] skin paint: '{m.name}' mesh space differs from the body frame by {dev:0.000} (moved into it)");
                    m.SetUVs(Channel, bv);
                    Ours.Add(m.Pointer);
                    d.Ok = true;
                }
            }
            catch (Exception e) { d.Ok = false; d.Why = e.Message; }
            meshes[m.Pointer] = d;
            Prof.Add("skin paint mesh", pr);
            double ms = (Time.realtimeSinceStartupAsDouble - t0) * 1000;
            PrepMs += ms;
            if (d.Ok) Prepared++; else NotPrepared++;
            if (logged < 24) { logged++; Plugin.Log.LogInfo($"[Gore] skin paint: '{m.name}' {(d.Ok ? "ready" : "NOT ready (" + d.Why + ")")}, {d.N} verts, {ms:0.0} ms ({Prepared} ready, {NotPrepared} not)"); }
            return d.Ok ? 1 : -1;
        }
        static readonly HashSet<IntPtr> Ours = new HashSet<IntPtr>();
        internal static bool ConvertAt(SkinnedMeshRenderer s, Vector3 a, Vector3 b, Vector3 u, Vector3 at, Vector3 line, out Vector3 ra, out Vector3 rb, out Vector3 ru, out Vector3 rd, out float scale, out float big, out float small, out Vector3 across)
        {
            ra = rb = ru = rd = across = Vector3.zero; scale = 0f; big = small = 1f;
            try
            {
                if (s == null || Ready(s) <= 0) return false; var d = DataOf(s.sharedMesh); var bones = s.bones; if (d == null || !d.Ok || bones == null || bones.Length == 0) return false;
                if (!Atsuko.Gore.Cutter.Surf(s, at, line, out int i0, out int i1, out int i2, out float fu, out float fv, out var on, out var wv) || wv.Length != d.N) return false;
                skinTmp.Clear(); var M = new Matrix4x4(); AddW(ref M, Blend(bones, d, i0), 1f - fu - fv); if (fu > 0f) AddW(ref M, Blend(bones, d, i1), fu); if (fv > 0f) AddW(ref M, Blend(bones, d, i2), fv); M.m33 = 1f;
                if (!(Mathf.Abs(M.determinant) > 1e-9f)) return false;
                var inv = d.C * M.inverse; Vector3 rp = d.C.MultiplyPoint3x4(d.V[i0] + (d.V[i1] - d.V[i0]) * fu + (d.V[i2] - d.V[i0]) * fv);
                ra = rp + inv.MultiplyVector(a - on); rb = rp + inv.MultiplyVector(b - on); ru = inv.MultiplyVector(u).normalized; rd = inv.MultiplyVector(Vector3.down).normalized;
                var MB = M * d.CI; scale = (new Vector3(MB.m00, MB.m10, MB.m20).magnitude + new Vector3(MB.m01, MB.m11, MB.m21).magnitude + new Vector3(MB.m02, MB.m12, MB.m22).magnitude) / 3f;
                if (!(scale > 1e-4f) || float.IsNaN(ra.x) || float.IsNaN(rb.x)) return false;
                if (i0 != i1)
                {
                    Vector3 r1 = d.C.MultiplyVector(d.V[i1] - d.V[i0]) * scale, r2 = d.C.MultiplyVector(d.V[i2] - d.V[i0]) * scale, w1 = wv[i1] - wv[i0], w2 = wv[i2] - wv[i0], x = r1.normalized, n = Vector3.Cross(r1, r2);
                    if (n.sqrMagnitude > 1e-14f)
                    {
                        Vector3 y = Vector3.Cross(n.normalized, x); float a1 = Vector3.Dot(r1, x), a2 = Vector3.Dot(r2, x), b2 = Vector3.Dot(r2, y);
                        Vector3 fx = w1 / a1, fy = (w2 - fx * a2) / b2;
                        float p = fx.sqrMagnitude, q = fy.sqrMagnitude, o = Vector3.Dot(fx, fy), mid = (p + q) * 0.5f, dif = Mathf.Sqrt((p - q) * (p - q) * 0.25f + o * o), ang = 0.5f * Mathf.Atan2(2f * o, p - q);
                        big = Mathf.Sqrt(mid + dif); small = Mathf.Sqrt(Mathf.Max(mid - dif, 0.01f)); across = (y * Mathf.Cos(ang) - x * Mathf.Sin(ang)).normalized;
                        if (float.IsNaN(big) || float.IsNaN(small)) { big = small = 1f; }
                    }
                }
                Converted++; return true;
            }
            catch (Exception e) { if (logged < 24) { logged++; Plugin.Log.LogWarning("[Gore] skin paint: exact place: " + e.Message); } return false; }
        }
        internal static bool RestPoint(SkinnedMeshRenderer s, int a, int b, int c, float u, float v, out Vector3 r)
        {
            r = Vector3.zero; if (s == null || Ready(s) <= 0) return false; var d = DataOf(s.sharedMesh); if (d == null || !d.Ok || a >= d.N || b >= d.N || c >= d.N) return false;
            r = d.C.MultiplyPoint3x4(d.V[a] + (d.V[b] - d.V[a]) * u + (d.V[c] - d.V[a]) * v); return true;
        }
        internal static void Reweigh(Mesh m, BoneWeight[] w) { var d = DataOf(m); if (d != null && d.Ok && w != null && w.Length == d.N) d.W = w; }
        internal static bool RestOf(SkinnedMeshRenderer s, out Vector3[] v, out BoneWeight[] w, out string[] names, out Matrix4x4[] bind, out int[] tris)
        {
            v = null; w = null; names = null; bind = null; tris = null;
            if (Ready(s) <= 0) return false;
            var d = DataOf(s.sharedMesh); var bones = s.bones; if (d == null || !d.Ok || bones == null) return false;
            var sv = d.V; w = d.W; var whole = Atsuko.Gore.Cutter.Whole(s.sharedMesh);
            if (whole != s.sharedMesh) { var ov = whole.VertRead(); var ow = whole.WeightRead(); if (ov.Length > 0 && ow.Length == ov.Length) { sv = ov; w = ow; } else whole = s.sharedMesh; }
            tris = whole.TriAll(); v = new Vector3[sv.Length]; for (int i = 0; i < v.Length; i++) v[i] = d.C.MultiplyPoint3x4(sv[i]);
            int n = Mathf.Min(bones.Length, d.BP.Length); names = new string[n]; bind = new Matrix4x4[n];
            for (int i = 0; i < n; i++) { names[i] = bones[i] != null ? bones[i].name : null; bind[i] = d.BP[i] * d.CI; }
            return true;
        }

        static readonly Dictionary<string, Matrix4x4> refBind = new Dictionary<string, Matrix4x4>();
        internal static Vector3 BMin = new Vector3(1e9f, 1e9f, 1e9f), BMax = new Vector3(-1e9f, -1e9f, -1e9f);
        static void Grow(Vector3 p) { BMin = Vector3.Min(BMin, p); BMax = Vector3.Max(BMax, p); }
        static readonly HashSet<IntPtr> grown = new HashSet<IntPtr>();
        internal static void GrowFromBody(Transform root)
        {
            foreach (var s in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = s != null ? s.sharedMesh : null;
                if (m == null || !grown.Add(m.Pointer)) continue;
                try
                {
                    var bp = Mem.Read<UnityEngine.Matrix4x4, Matrix4x4>(m.bindposes);
                    if (bp == null || bp.Length == 0) continue;
                    var C = BodyFrame(s, bp, out _);
                    var b = m.bounds; Vector3 c = b.center, e = b.extents;
                    for (int k = 0; k < 8; k++) Grow(C.MultiplyPoint3x4(c + new Vector3((k & 1) != 0 ? e.x : -e.x, (k & 2) != 0 ? e.y : -e.y, (k & 4) != 0 ? e.z : -e.z)));
                }
                catch { }
            }
        }
        static Matrix4x4 BodyFrame(SkinnedMeshRenderer s, Matrix4x4[] bp, out float dev)
        {
            dev = 0f;
            var C = Ident;
            var bones = s.bones;
            int n = bones != null ? Mathf.Min(bones.Length, bp.Length) : 0;
            string[] names = new string[n];
            for (int i = 0; i < n; i++) { var t = bones[i]; names[i] = t != null ? t.name : null; }
            for (int i = 0; i < n; i++)
            {
                if (names[i] == null || !refBind.TryGetValue(names[i], out var rb)) continue;
                C = rb.inverse * bp[i];
                break;
            }
            var CI = C.inverse;
            for (int i = 0; i < n; i++) if (names[i] != null && !refBind.ContainsKey(names[i])) refBind[names[i]] = bp[i] * CI;
            dev = Mathf.Max(Mathf.Max(Mathf.Abs(C.m00 - 1f), Mathf.Abs(C.m11 - 1f)), Mathf.Max(Mathf.Abs(C.m22 - 1f), Mathf.Max(Mathf.Abs(C.m03), Mathf.Max(Mathf.Abs(C.m13), Mathf.Abs(C.m23)))));
            return C;
        }

        static void AddW(ref Matrix4x4 m, in Matrix4x4 a, float w)
        {
            m.m00 += a.m00 * w; m.m01 += a.m01 * w; m.m02 += a.m02 * w; m.m03 += a.m03 * w;
            m.m10 += a.m10 * w; m.m11 += a.m11 * w; m.m12 += a.m12 * w; m.m13 += a.m13 * w;
            m.m20 += a.m20 * w; m.m21 += a.m21 * w; m.m22 += a.m22 * w; m.m23 += a.m23 * w;
        }

        static readonly Dictionary<int, Matrix4x4> skinTmp = new Dictionary<int, Matrix4x4>();
        static Matrix4x4 Skin(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Transform> bones, MeshData d, int bi)
        {
            if (skinTmp.TryGetValue(bi, out var m)) return m;
            var t = bi >= 0 && bi < bones.Length ? bones[bi] : null;
            m = t != null && bi < d.BP.Length ? (Matrix4x4)t.localToWorldMatrix * d.BP[bi] : Ident;
            skinTmp[bi] = m;
            return m;
        }
        static Matrix4x4 Ident => new Matrix4x4 { m00 = 1f, m11 = 1f, m22 = 1f, m33 = 1f };
        static Matrix4x4 Blend(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Transform> bones, MeshData d, int k)
        {
            var w = d.W[k];
            var m = new Matrix4x4(); float tot = 0f;
            if (w.weight0 > 0f) { AddW(ref m, Skin(bones, d, w.boneIndex0), w.weight0); tot += w.weight0; }
            if (w.weight1 > 0f) { AddW(ref m, Skin(bones, d, w.boneIndex1), w.weight1); tot += w.weight1; }
            if (w.weight2 > 0f) { AddW(ref m, Skin(bones, d, w.boneIndex2), w.weight2); tot += w.weight2; }
            if (w.weight3 > 0f) { AddW(ref m, Skin(bones, d, w.boneIndex3), w.weight3); tot += w.weight3; }
            if (tot < 1e-4f) return Skin(bones, d, Mathf.Max(w.boneIndex0, 0));
            if (Mathf.Abs(tot - 1f) > 1e-3f) { var s = new Matrix4x4(); AddW(ref s, m, 1f / tot); m = s; }
            m.m33 = 1f;
            return m;
        }
        static int Nearest(Vector3[] v, Vector3 p)
        {
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < v.Length; i++) { float dx = v[i].x - p.x, dy = v[i].y - p.y, dz = v[i].z - p.z, q = dx * dx + dy * dy + dz * dz; if (q < bd) { bd = q; best = i; } }
            return best;
        }

        internal static bool Convert(SkinnedMeshRenderer s, Transform hint, Vector3 a, Vector3 b, Vector3 u, Vector3 at,
            out Vector3 ra, out Vector3 rb, out Vector3 ru, out Vector3 rd, out float scale)
        {
            ra = rb = ru = rd = Vector3.zero; scale = 0f;
            var t0 = Time.realtimeSinceStartupAsDouble;
            try
            {
                if (s == null) return false;
                var d = DataOf(s.sharedMesh);
                if (d == null && Ready(s) > 0) d = DataOf(s.sharedMesh);
                if (d == null || !d.Ok) { NotConverted++; if (whyLogged < 8) { whyLogged++; var mm = s.sharedMesh; Plugin.Log.LogInfo($"[Gore] skin paint: hole on {s.name} stays in world space: its mesh '{(mm != null ? mm.name : "none")}' has no rest data"); } return false; }
                var bones = s.bones;
                if (bones == null || bones.Length == 0) { NotConverted++; return false; }
                skinTmp.Clear();
                int hb = -1;
                if (hint != null) { IntPtr hp = hint.Pointer; for (int i = 0; i < bones.Length; i++) { var t = bones[i]; if (!(t is null) && t.Pointer == hp) { hb = i; break; } } }
                if (hb < 0)
                {
                    float bd = float.MaxValue;
                    for (int i = 0; i < bones.Length; i++) { var t = bones[i]; if (t == null) continue; float q = ((Vector3)t.position - at).sqrMagnitude; if (q < bd) { bd = q; hb = i; } }
                }
                if (hb < 0) { NotConverted++; return false; }
                Matrix4x4 M = Skin(bones, d, hb);
                Vector3 p = M.inverse.MultiplyPoint3x4(at);
                for (int it = 0; it < 2; it++)
                {
                    int k = Nearest(d.V, p);
                    M = Blend(bones, d, k);
                    p = M.inverse.MultiplyPoint3x4(at);
                }
                float det = M.m00 * (M.m11 * M.m22 - M.m12 * M.m21) - M.m01 * (M.m10 * M.m22 - M.m12 * M.m20) + M.m02 * (M.m10 * M.m21 - M.m11 * M.m20);
                if (!(Mathf.Abs(det) > 1e-9f)) { NotConverted++; return false; }
                var inv = d.C * M.inverse;
                ra = inv.MultiplyPoint3x4(a); rb = inv.MultiplyPoint3x4(b);
                ru = inv.MultiplyVector(u).normalized; rd = inv.MultiplyVector(Vector3.down).normalized;
                var MB = M * d.CI;
                float sx = new Vector3(MB.m00, MB.m10, MB.m20).magnitude, sy = new Vector3(MB.m01, MB.m11, MB.m21).magnitude, sz = new Vector3(MB.m02, MB.m12, MB.m22).magnitude;
                float world = (sx + sy + sz) / 3f;
                if (!(world > 1e-4f) || float.IsNaN(ra.x) || float.IsNaN(rb.x)) { NotConverted++; return false; }
                scale = world;
                Converted++;
                return true;
            }
            catch (Exception e)
            {
                NotConverted++;
                if (logged < 24) { logged++; Plugin.Log.LogWarning("[Gore] skin paint: a hole could not be turned into rest space: " + e.Message); }
                return false;
            }
            finally { ConvMs += (Time.realtimeSinceStartupAsDouble - t0) * 1000; }
        }

        internal static bool Skinned(SkinnedMeshRenderer s, Vector3 rp, out Vector3 world)
        {
            world = Vector3.zero;
            if (s == null) return false;
            var d = DataOf(s.sharedMesh);
            if (d == null || !d.Ok) return false;
            var bones = s.bones; if (bones == null) return false;
            skinTmp.Clear();
            var mp = d.CI.MultiplyPoint3x4(rp);
            world = Blend(bones, d, Nearest(d.V, mp)).MultiplyPoint3x4(mp);
            return true;
        }
        internal static int ReadyLogged; static int whyLogged;

        static readonly int _BGSkinPaint = Shader.PropertyToID("_BGSkinPaint"), _BGRimPhoto = Shader.PropertyToID("_BGRimPhoto"),
            _BGRimPhotoOn = Shader.PropertyToID("_BGRimPhotoOn"), _BGRimPhotoBig = Shader.PropertyToID("_BGRimPhotoBig"),
            _BGRunFresh = Shader.PropertyToID("_BGRunFresh"), _BGRunDark = Shader.PropertyToID("_BGRunDark"),
            _BGRimBright = Shader.PropertyToID("_BGRimBright"), _BGEdge = Shader.PropertyToID("_BGEdge"),
            _BGSmallLook = Shader.PropertyToID("_BGSmallLook"), _BGRunScale = Shader.PropertyToID("_BGRunScale"),
            _BGFleshTint = Shader.PropertyToID("_BGFleshTint"), _BGSoakDim = Shader.PropertyToID("_BGSoakDim");
        internal static Texture2D WoundCol, WoundMask, FleshTex, FleshN, BloodMaps;
        static readonly int _BGWoundCol = Shader.PropertyToID("_BGWoundCol"), _BGWoundMask = Shader.PropertyToID("_BGWoundMask"),
            _BGFleshTex = Shader.PropertyToID("_BGFleshTex"), _BGFleshN = Shader.PropertyToID("_BGFleshN"), _BGBloodMaps = Shader.PropertyToID("_BGBloodMaps"),
            _BGReal = Shader.PropertyToID("_BGReal"), _BGTunnel = Shader.PropertyToID("_BGTunnel"), _BGVoxWall = Shader.PropertyToID("_BGVoxWall"), _BGWallDepth = Shader.PropertyToID("_BGWallDepth");
        internal static void LoadTex(AssetBundle b)
        {
            if (b == null) return;
            const string D = "Assets/Gore/Textures/";
            WoundCol = b.LoadAs<Texture2D>(D + "BGWoundCol.png"); WoundMask = b.LoadAs<Texture2D>(D + "BGWoundMask.png");
            FleshTex = b.LoadAs<Texture2D>(D + "BGFlesh.png"); FleshN = b.LoadAs<Texture2D>(D + "BGFleshN.png"); BloodMaps = b.LoadAs<Texture2D>(D + "BGBloodMaps.png");
            Plugin.Log.LogInfo($"[Gore] realistic hole textures: wounds {(WoundCol != null && WoundMask != null ? "loaded" : "MISSING")}, flesh {(FleshTex != null && FleshN != null ? "loaded" : "MISSING")}, blood maps {(BloodMaps != null ? "loaded" : "MISSING")}");
        }
        internal static void Look(Texture2D sheet, bool big, Color fresh, Color dark, float dim, Vector4 tint)
        {
            bool real = On && Plugin.New && Plugin.RealHoles != null && Plugin.RealHoles.Value && WoundCol != null && WoundMask != null && FleshTex != null && FleshN != null && BloodMaps != null;
            if (real) { Shader.SetGlobalTexture(_BGWoundCol, WoundCol); Shader.SetGlobalTexture(_BGWoundMask, WoundMask); Shader.SetGlobalTexture(_BGFleshTex, FleshTex); Shader.SetGlobalTexture(_BGFleshN, FleshN); Shader.SetGlobalTexture(_BGBloodMaps, BloodMaps); }
            Shader.SetGlobalFloat(_BGReal, real ? 1f : 0f);
            bool meatTex = FleshTex != null && (Plugin.MeatFleshTex == null || Plugin.MeatFleshTex.Value);
            if (meatTex) Shader.SetGlobalTexture(_BGFleshTex, FleshTex);
            Shader.SetGlobalFloat("_BGMeatTex", meatTex ? 1f : 0f);
            Shader.SetGlobalFloat(_BGTunnel, real && Plugin.HoleTunnel != null && Plugin.HoleTunnel.Value ? 1f : 0f);
            Shader.SetGlobalFloat(_BGVoxWall, On && Plugin.New && Plugin.VoxWalls != null && Plugin.VoxWalls.Value && !Layered.On ? 1f : 0f);
            Shader.SetGlobalFloat(_BGWallDepth, (Plugin.VoxWallDepth != null ? Plugin.VoxWallDepth.Value : 4.5f) / 100f);
            Shader.SetGlobalFloat("_BGLayerInset", (Plugin.LayerDepth != null ? Plugin.LayerDepth.Value : 2f) / 100f);
            Shader.SetGlobalFloat("_BGOpen", Plugin.New && Plugin.RepeatOpen != null && Plugin.RepeatOpen.Value && Plugin.VoxelNoGrow != null && Plugin.VoxelNoGrow.Value ? 1f : 0f);
            Shader.SetGlobalFloat("_BGOpenHits", Plugin.RepeatHits != null ? Plugin.RepeatHits.Value : 3f);
            Shader.SetGlobalFloat("_BGSolidRim", Plugin.SolidRim != null ? Plugin.SolidRim.Value : 1f);
            Shader.SetGlobalFloat("_BGSolidDark", Plugin.SolidDark != null ? Plugin.SolidDark.Value : 0.7f);
            Shader.SetGlobalFloat("_BGSolidBody", VoxBody.Wanted ? 1f : 0f);
            Shader.SetGlobalFloat("_BGOld", Plugin.New ? 0f : 1f);
            Shader.SetGlobalFloat("_BGCutScale", Plugin.CutHoleScale != null ? Plugin.CutHoleScale.Value : 0.8f);
            Shader.SetGlobalFloat("_BGHoleDbg", Plugin.New && Plugin.HoleDebug != null && Plugin.HoleDebug.Value ? 1f : 0f);
            Shader.SetGlobalFloat(_BGSkinPaint, On ? 1f : 0f);
            if (sheet != null) Shader.SetGlobalTexture(_BGRimPhoto, sheet);
            Shader.SetGlobalFloat(_BGRimPhotoOn, sheet != null ? 1f : 0f);
            Shader.SetGlobalFloat(_BGRimPhotoBig, big ? 1f : 0f);
            Shader.SetGlobalVector(_BGRunFresh, new Vector4(fresh.r, fresh.g, fresh.b, 1f)); Shader.SetGlobalVector(_BGRunDark, new Vector4(dark.r, dark.g, dark.b, 1f));
            Shader.SetGlobalFloat(_BGSoakDim, dim);
            Shader.SetGlobalVector(_BGFleshTint, tint);
            Shader.SetGlobalFloat(_BGRimBright, Plugin.RimBright != null ? Plugin.RimBright.Value : 1f);
            Shader.SetGlobalFloat(_BGEdge, Plugin.CutEdgeWidth != null ? Plugin.CutEdgeWidth.Value : 1.3f);
            Shader.SetGlobalFloat(_BGSmallLook, Plugin.RimSmall == null || Plugin.RimSmall.Value ? 1f : 0f);
            Shader.SetGlobalFloat(_BGRunScale, Plugin.CutRunLength != null ? Plugin.CutRunLength.Value : 1f);
        }

        internal static string Stats() => $"skin paint {(On ? "ON" : "off")}: meshes ready {Prepared} (not {NotPrepared}, {PrepMs:0} ms), holes in rest space {Converted} (not {NotConverted}, {ConvMs:0.0} ms)";
    }
}
