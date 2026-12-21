using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.91.44 (user): photo rim sheets. Every picture in plugins/BloodAndGoreRims (png / jpg) is a 4 x 4 grid of bullet holes on a
    // plain light background; picked in F12 (Torn flesh rim: photo sheet), it is unwrapped here into the rim texture the cut edge
    // shader reads: 16 strips of 64 rows, x = turn round the hole, y inside a strip = from the hole's edge (row 2) out to the end
    // of its rim (row 61), strip 0 at the bottom (v = 0). Same steps as tools/rim_atlas.py: the paper colour taken back out of
    // half-covered pixels, the pale haze faded, each turn's own hole edge found, stopped where clean paper starts.
    // A file name ending in "_bigrow2" keeps row 2 for big openings (strips 12-15), else all 16 are used for every opening.
    internal static class RimSheets
    {
        internal static string Folder => Path.Combine(Path.GetDirectoryName(typeof(RimSheets).Assembly.Location), "BloodAndGoreRims");
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();
        internal static bool BigRow2;

        internal static string[] Names()
        {
            var l = new List<string>();
            try
            {
                if (Directory.Exists(Folder))
                    foreach (var f in Directory.GetFiles(Folder))
                    {
                        string e = Path.GetExtension(f).ToLowerInvariant();
                        if (e == ".png" || e == ".jpg" || e == ".jpeg") l.Add(Path.GetFileNameWithoutExtension(f));
                    }
            }
            catch { }
            l.Sort(StringComparer.OrdinalIgnoreCase);
            return l.ToArray();
        }

        internal static Texture2D Get(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            BigRow2 = name.EndsWith("_bigrow2", StringComparison.OrdinalIgnoreCase);
            if (cache.TryGetValue(name, out var t) && t != null) return t;
            string path = null;
            foreach (var e in new[] { ".png", ".jpg", ".jpeg" })
                if (File.Exists(Path.Combine(Folder, name + e))) { path = Path.Combine(Folder, name + e); break; }
            if (path == null) { Plugin.Log.LogWarning($"[BloodFlow] rim sheet '{name}' not found in {Folder}"); return null; }
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!src.LoadImage(File.ReadAllBytes(path))) throw new Exception("not a picture");
                t = Build(src, BigRow2);
                UnityEngine.Object.Destroy(src);
                t.name = "BloodAndGore rim sheet " + name;
                cache[name] = t;
                Plugin.Log.LogInfo($"[BloodFlow] rim sheet '{name}' made in {sw.ElapsedMilliseconds} ms");
                return t;
            }
            catch (Exception ex) { Plugin.Log.LogWarning($"[BloodFlow] rim sheet '{name}' could not be read: {ex.Message}"); return null; }
        }

        const int NA = 512, NS = 64, NR = 256;

        static Texture2D Build(Texture2D srcTex, bool bigRow2)
        {
            int W = srcTex.width, H = srcTex.height;
            var px = srcTex.GetPixels32();
            // picture rows top down (as drawn), 0..1
            Vector3 At(int x, int y) { var c = px[(H - 1 - y) * W + x]; return new Vector3(c.r / 255f, c.g / 255f, c.b / 255f); }
            // background: median of the top left corner
            int cs = Mathf.Max(4, Mathf.Min(W, H) / 40);
            var rs = new List<float>(); var gs = new List<float>(); var bs = new List<float>();
            for (int y = 0; y < cs; y++) for (int x = 0; x < cs; x++) { var c = At(x, y); rs.Add(c.x); gs.Add(c.y); bs.Add(c.z); }
            rs.Sort(); gs.Sort(); bs.Sort();
            var bg = new Vector3(rs[rs.Count / 2], gs[gs.Count / 2], bs[bs.Count / 2]);

            float cellW = W / 4f, cellH = H / 4f, rmax = Mathf.Min(cellW, cellH) * 0.58f;
            var order = new List<(int j, int i)>();
            if (bigRow2) { foreach (int j in new[] { 0, 2, 3, 1 }) for (int i = 0; i < 4; i++) order.Add((j, i)); }
            else for (int j = 0; j < 4; j++) for (int i = 0; i < 4; i++) order.Add((j, i));

            var outPx = new Color32[NA * NS * 16];
            var c3 = new Vector3[NR, NA]; var al = new float[NR, NA];
            var cosA = new float[NA]; var sinA = new float[NA];
            for (int k = 0; k < NA; k++) { float a = k * 2 * Mathf.PI / NA; cosA[k] = Mathf.Cos(a); sinA[k] = Mathf.Sin(a); }
            for (int s = 0; s < 16; s++)
            {
                var (j, i) = order[s];
                float x0 = cellW * (i + 0.5f), y0 = cellH * (j + 0.5f);
                // the hole's middle: the darkest pixels near the cell's middle
                int q = (int)(Mathf.Min(cellW, cellH) * 0.32f);
                var dark = new List<(float v, int x, int y)>();
                for (int y = -q; y < q; y += 2) for (int x = -q; x < q; x += 2)
                {
                    int xx = Mathf.Clamp((int)x0 + x, 0, W - 1), yy = Mathf.Clamp((int)y0 + y, 0, H - 1);
                    var c = At(xx, yy); dark.Add((c.x + c.y + c.z, xx, yy));
                }
                dark.Sort((a, b) => a.v.CompareTo(b.v));
                int nd = Mathf.Max(1, dark.Count * 6 / 100); float mx0 = 0, my0 = 0;
                for (int n = 0; n < nd; n++) { mx0 += dark[n].x; my0 += dark[n].y; }
                x0 = mx0 / nd; y0 = my0 / nd;

                for (int r = 0; r < NR; r++)
                {
                    float rad = rmax * r / (NR - 1);
                    for (int k = 0; k < NA; k++)
                    {
                        int xx = Mathf.Clamp((int)(x0 + cosA[k] * rad), 0, W - 1), yy = Mathf.Clamp((int)(y0 + sinA[k] * rad), 0, H - 1);
                        var c = At(xx, yy);
                        float d = (c - bg).magnitude;
                        float a = Mathf.Pow(Mathf.Clamp01((d - 0.10f) / 0.30f), 1.3f);
                        var u = (c - bg * (1 - a)) / Mathf.Max(a, 0.05f);
                        u = new Vector3(Mathf.Clamp01(u.x), Mathf.Clamp01(u.y), Mathf.Clamp01(u.z));
                        float mx = Mathf.Max(u.x, Mathf.Max(u.y, u.z)), mn = Mathf.Min(u.x, Mathf.Min(u.y, u.z));
                        float sat = (mx - mn) / Mathf.Max(mx, 1e-3f);
                        c3[r, k] = u; al[r, k] = a * Mathf.Pow(Mathf.Clamp01((sat - 0.25f) / 0.25f), 0.7f);
                    }
                }
                var rin = new float[NA]; var span = new float[NA];
                for (int k = 0; k < NA; k++)
                {
                    // stop at the first stretch of clean paper going out (past the inner third)
                    int run = 0, cut = NR;
                    for (int r = 0; r < NR; r++)
                    {
                        run = al[r, k] < 0.02f ? run + 1 : 0;
                        if (run >= 8 && r > NR / 3) { cut = r - 8; break; }
                    }
                    for (int r = cut; r < NR; r++) al[r, k] = 0;
                    int ri = -1, ro = -1;
                    for (int r = 0; r < NR; r++)
                    {
                        var c = c3[r, k];
                        if (ri < 0 && al[r, k] > 0.3f && Mathf.Max(c.x, Mathf.Max(c.y, c.z)) > 0.42f) ri = r;
                        if (al[r, k] > 0.05f) ro = r;
                    }
                    rin[k] = ri < 0 ? NR / 4 : ri;
                    span[k] = ro < 0 ? 20 : ro;
                }
                // smooth the hole edge round the turn
                var rs2 = new float[NA];
                for (int k = 0; k < NA; k++) { float sum = 0; for (int o = -4; o <= 4; o++) sum += rin[(k + o + NA) % NA]; rs2[k] = sum / 9; }
                var spans = new float[NA];
                for (int k = 0; k < NA; k++) spans[k] = span[k] - rs2[k];
                Array.Sort(spans);
                float sp = Mathf.Max(8, spans[(int)(NA * 0.9f)]);

                for (int v = 0; v < NS; v++)
                {
                    float t = Mathf.Clamp01((v - 2f) / (NS - 5));
                    for (int k = 0; k < NA; k++)
                    {
                        float rf = Mathf.Clamp(rs2[k] - 2 + t * (sp + 2), 0, NR - 1);
                        int r0 = (int)rf, r1 = Mathf.Min(r0 + 1, NR - 1); float f = rf - r0;
                        var c = c3[r0, k] * (1 - f) + c3[r1, k] * f;
                        float a = al[r0, k] * (1 - f) + al[r1, k] * f;
                        if (v >= NS - 3) a = 0;
                        outPx[(s * NS + v) * NA + k] = new Color32((byte)(c.x * 255 + 0.5f), (byte)(c.y * 255 + 0.5f), (byte)(c.z * 255 + 0.5f), (byte)(a * 255 + 0.5f));
                    }
                }
                // rows 0-1 cover like row 2 (the cut)
                for (int k = 0; k < NA; k++)
                    for (int v = 0; v < 2; v++)
                    {
                        var p2 = outPx[(s * NS + 2) * NA + k]; var pv = outPx[(s * NS + v) * NA + k];
                        pv.a = (byte)Mathf.Max(pv.a, p2.a); outPx[(s * NS + v) * NA + k] = pv;
                    }
            }
            var tex = new Texture2D(NA, NS * 16, TextureFormat.RGBA32, true, false);
            tex.wrapModeU = TextureWrapMode.Repeat; tex.wrapModeV = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear; tex.anisoLevel = 8;
            tex.SetPixels32(outPx);
            tex.Apply(true, true);
            return tex;
        }
    }
}
