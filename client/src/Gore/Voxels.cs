using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.Gore
{
    internal static class Voxels
    {
        internal static ComputeShader CS;
        static int kClear = -1, kCarve = -1;
        static bool computeOk;
        internal static bool Supported => CS != null && kCarve >= 0 && computeOk;
        static Texture2D capTex; static readonly Color[] capPx = new Color[MaxCaps * 3];
        internal static bool On => SkinPaint.On && Plugin.VoxelWounds != null && Plugin.VoxelWounds.Value && Supported;
        internal const int MaxCaps = 512;
        internal static bool OwnHoles => On && Plugin.VoxelNoGrow != null && Plugin.VoxelNoGrow.Value;
        internal static bool Walls => On && Plugin.New && Plugin.VoxWalls != null && Plugin.VoxWalls.Value || Layered.On;
        const float Band = 0.08f;

        sealed class Vol
        {
            public RenderTexture RT; public Vector3 Min; public float Cell; public int X, Y, Z;
            public readonly List<Vector4> A = new List<Vector4>(), B = new List<Vector4>(), U = new List<Vector4>();
            public readonly List<float> T = new List<float>();
            public float Made;
        }
        static readonly Dictionary<Transform, Vol> vols = new Dictionary<Transform, Vol>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
        internal static int Grids, Carves, Skipped, Full; internal static long Bytes; static int logged;

        internal static void Load(AssetBundle b)
        {
            try
            {
                CS = b?.LoadAs<ComputeShader>("Assets/Gore/GoreVoxel.compute");
                computeOk = SystemInfo.supportsComputeShaders;
                if (CS != null) { kClear = CS.FindKernel("Clear"); kCarve = CS.FindKernel("Carve"); }
                Plugin.Log.LogInfo($"[Gore] voxel wounds: compute shader {(CS == null ? "NOT loaded" : "loaded")}, compute {(SystemInfo.supportsComputeShaders ? "supported" : "NOT supported")}");
            }
            catch (Exception e) { CS = null; Plugin.Log.LogWarning("[Gore] voxel wounds: " + e.Message); }
        }

        static float CellSize => Mathf.Clamp(Plugin.VoxelCell != null ? Plugin.VoxelCell.Value : 1.5f, 0.6f, 4f) / 100f;

        static Vol Of(Transform root, bool make)
        {
            if (root == null) return null;
            if (vols.TryGetValue(root, out var v) && v != null && v.RT != null) return v;
            if (!make) return null;
            try { SkinPaint.GrowFromBody(root); } catch { }
            Vector3 mn = SkinPaint.BMin, mx = SkinPaint.BMax;
            if (mn.x > mx.x) return null;
            mn -= new Vector3(0.12f, 0.12f, 0.12f); mx += new Vector3(0.12f, 0.12f, 0.12f);
            float c = CellSize;
            Vector3 size = mx - mn;
            int X = Mathf.Clamp(Mathf.CeilToInt(size.x / c), 4, 256), Y = Mathf.Clamp(Mathf.CeilToInt(size.y / c), 4, 256), Z = Mathf.Clamp(Mathf.CeilToInt(size.z / c), 4, 256);
            c = Mathf.Max(c, Mathf.Max(size.x / X, Mathf.Max(size.y / Y, size.z / Z)));
            try
            {
                var rt = new RenderTexture(X, Y, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                { dimension = TextureDimension.Tex3D, volumeDepth = Z, enableRandomWrite = true, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, name = "B&G voxel wounds" };
                if (!rt.Create()) { rt.Release(); UnityEngine.Object.Destroy(rt); if (logged++ < 6) Plugin.Log.LogWarning("[Gore] voxel wounds: the grid could not be made"); return null; }
                try
                {
                    CS.SetTexture(kClear, "_Vol", rt);
                    CS.SetVector("_Dims", new Vector4(X, Y, Z, 0));
                    CS.SetVector("_Off", new Vector4(0, 0, 0, Band));
                    CS.Dispatch(kClear, (X + 3) / 4, (Y + 3) / 4, (Z + 3) / 4);
                }
                catch { rt.Release(); UnityEngine.Object.Destroy(rt); throw; }
                v = new Vol { RT = rt, Min = mn, Cell = c, X = X, Y = Y, Z = Z, Made = Time.time };
                vols[root] = v;
                Grids++; Bytes += (long)X * Y * Z * 4;
                if (logged++ < 6) Plugin.Log.LogInfo($"[Gore] voxel wounds: grid {X}x{Y}x{Z} ({c * 100f:0.0} cm cells, {X * Y * Z * 4 / 1024} KB) for {root.name}");
                return v;
            }
            catch (Exception e) { if (logged++ < 6) Plugin.Log.LogWarning("[Gore] voxel wounds: grid: " + e.Message); return null; }
        }

        internal static bool Carve(Transform root, Vector3 a, Vector3 b, Vector3 u, float r, float stretch, float born = -1f, bool counts = true)
        {
            if (!On) return false;
            var v = Of(root, true);
            if (v == null) return false;
            for (int i = 0; i < v.A.Count; i++)
            {
                Vector4 oa = v.A[i], ob = v.B[i];
                if (((Vector3)oa - a).sqrMagnitude < 0.006f * 0.006f && ((Vector3)ob - b).sqrMagnitude < 0.006f * 0.006f && oa.w >= r * 0.97f && Mathf.Abs(ob.w - stretch) < 0.15f && (born < 0f || Mathf.Abs(v.T[i] - born) < 0.08f || !counts)) { Skipped++; return true; }
            }
            float w = counts ? 1f : 0f;
            if (counts && born >= 0f)
            {
                Vector3 dirN = (b - a).normalized;
                for (int i = v.A.Count - 1; i >= 0; i--)
                {
                    if (v.U[i].w <= 0f || Mathf.Abs(v.T[i] - born) > 0.08f) continue;
                    Vector3 oa = v.A[i], ob = v.B[i];
                    Vector3 od = (ob - oa).normalized;
                    if (Vector3.Dot(od, dirN) < 0.9f) continue;
                    Vector3 off = a - oa; off -= od * Vector3.Dot(off, od);
                    if (off.magnitude < Mathf.Max(r, v.A[i].w) * 0.6f + 0.003f) { w = 0f; break; }
                }
            }
            v.A.Add(new Vector4(a.x, a.y, a.z, r)); v.B.Add(new Vector4(b.x, b.y, b.z, stretch)); v.U.Add(new Vector4(u.x, u.y, u.z, w)); v.T.Add(born);
            float reach = r * Mathf.Sqrt(Mathf.Max(stretch, 1f)) * 2.6f + Band * Mathf.Max(stretch, 1f) + v.Cell;
            Vector3 lo = Vector3.Min(a, b) - new Vector3(reach, reach, reach), hi = Vector3.Max(a, b) + new Vector3(reach, reach, reach);
            int x0 = Mathf.Clamp(Mathf.FloorToInt((lo.x - v.Min.x) / v.Cell), 0, v.X - 1), y0 = Mathf.Clamp(Mathf.FloorToInt((lo.y - v.Min.y) / v.Cell), 0, v.Y - 1), z0 = Mathf.Clamp(Mathf.FloorToInt((lo.z - v.Min.z) / v.Cell), 0, v.Z - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((hi.x - v.Min.x) / v.Cell), 0, v.X - 1), y1 = Mathf.Clamp(Mathf.CeilToInt((hi.y - v.Min.y) / v.Cell), 0, v.Y - 1), z1 = Mathf.Clamp(Mathf.CeilToInt((hi.z - v.Min.z) / v.Cell), 0, v.Z - 1);
            int n = 0;
            for (int i = v.A.Count - 1; i >= 0 && n < MaxCaps; i--)
            {
                Vector4 A4 = v.A[i], B4 = v.B[i];
                float rr = A4.w * Mathf.Sqrt(Mathf.Max(B4.w, 1f)) * 2.6f + Band * Mathf.Max(B4.w, 1f) + v.Cell;
                Vector3 ca = A4, cb = B4;
                Vector3 cl = Vector3.Min(ca, cb) - new Vector3(rr, rr, rr), ch = Vector3.Max(ca, cb) + new Vector3(rr, rr, rr);
                if (cl.x > hi.x || cl.y > hi.y || cl.z > hi.z || ch.x < lo.x || ch.y < lo.y || ch.z < lo.z) continue;
                capPx[n] = V2C(A4); capPx[MaxCaps + n] = V2C(B4); capPx[2 * MaxCaps + n] = V2C(v.U[i]); n++;
            }
            if (n >= MaxCaps) Full++;
            try
            {
                if (capTex == null) capTex = new Texture2D(MaxCaps, 3, TextureFormat.RGBAFloat, false, true) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "B&G voxel holes" };
                capTex.SetPixels(capPx.U());
                capTex.Apply(false, false);
                CS.SetTexture(kCarve, "_Caps", capTex);
                CS.SetTexture(kCarve, "_Vol", v.RT);
                CS.SetVector("_Dims", new Vector4(v.X, v.Y, v.Z, 0));
                CS.SetVector("_Min", new Vector4(v.Min.x, v.Min.y, v.Min.z, v.Cell));
                CS.SetVector("_Off", new Vector4(x0, y0, z0, Band));
                CS.SetVector("_Cnt", new Vector4(n, 0, 0, 0));
                CS.Dispatch(kCarve, (x1 - x0 + 4) / 4, (y1 - y0 + 4) / 4, (z1 - z0 + 4) / 4);
                Carves++;
                return true;
            }
            catch (Exception e)
            {
                v.A.RemoveAt(v.A.Count - 1); v.B.RemoveAt(v.B.Count - 1); v.U.RemoveAt(v.U.Count - 1); v.T.RemoveAt(v.T.Count - 1);
                if (logged++ < 6) Plugin.Log.LogWarning("[Gore] voxel wounds: carve: " + e.Message);
                return false;
            }
        }
        static Color V2C(Vector4 v) => new Color(v.x, v.y, v.z, v.w);

        internal static bool Bind(Transform root, out RenderTexture rt, out Vector4 min, out Vector4 inv)
        {
            rt = null; min = Vector4.zero; inv = Vector4.zero;
            if (!On) return false;
            var v = Of(root, false);
            if (v == null) return false;
            rt = v.RT;
            min = new Vector4(v.Min.x, v.Min.y, v.Min.z, 1f);
            inv = new Vector4(1f / (v.X * v.Cell), 1f / (v.Y * v.Cell), 1f / (v.Z * v.Cell), v.Cell);
            return true;
        }
        internal static bool Has(Transform root) => root != null && vols.ContainsKey(root);

        static float nextClean;
        internal static void Tick()
        {
            if (vols.Count == 0 || Time.unscaledTime < nextClean) return;
            nextClean = Time.unscaledTime + 5f;
            List<Transform> dead = null;
            foreach (var kv in vols) if (kv.Key == null || kv.Value == null || kv.Value.RT == null) (dead ?? (dead = new List<Transform>())).Add(kv.Key);
            if (dead == null) return;
            foreach (var k in dead) { if (vols.TryGetValue(k, out var v) && v != null) Free(v); vols.Remove(k); }
        }
        static void Free(Vol v)
        {
            if (v?.RT == null) return;
            Bytes -= (long)v.X * v.Y * v.Z * 4;
            try { v.RT.Release(); UnityEngine.Object.Destroy(v.RT); } catch { }
            v.RT = null;
        }
        internal static void FreeAll() { foreach (var kv in vols) Free(kv.Value); vols.Clear(); }

        internal static string Stats() => $"voxel wounds {(On ? "ON" : Supported ? "off" : "not supported")}: grids {vols.Count} ({Bytes / (1024 * 1024)} MB), carves {Carves} (same hole on another layer {Skipped}, carves with more than {MaxCaps} holes near {Full})";
    }
}
