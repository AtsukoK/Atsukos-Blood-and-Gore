using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class HeadVox
    {
        internal static Shader Shader;
        internal static bool On => Shader != null && Plugin.VoxHead != null && Plugin.VoxHead.Value && VoxBody.Solid;
        internal static int Built, Carved; internal static double GridMs, WorkMs, WorkMax;
        internal static string Stats() => $"voxel heads {(On ? "ON" : "off")}: {Built} heads filled (last {GridMs:0} ms), {Carved} carvings ({(Carved > 0 ? WorkMs / Carved : 0):0} ms on average, {WorkMax:0} worst, in the background)";

        const float Under = 0.0028f;
        const float Near = -0.018f;
        internal sealed class Grid { public Vector3 Min; public float C; public int X, Y, Z; public float[] Skin, Bone, Brain; public int At(int x, int y, int z) => x + X * (y + Y * z); }
        static readonly ConditionalWeakTable<HeadShape.Fit, Grid> grids = new ConditionalWeakTable<HeadShape.Fit, Grid>();

        internal static float CellMm = 3f;
        static float CellNow => Mathf.Clamp(CellMm, 3f, 6f) / 1000f;
        internal static Grid GridOf(HeadShape.Fit f)
        {
            if (f == null) return null;
            lock (f)
            {
                float c = CellNow; if (grids.TryGetValue(f, out var g)) { if (g == null || g.C == c) return g; grids.Remove(f); }
                var w = System.Diagnostics.Stopwatch.StartNew();
                Vector3 mn = new Vector3(9, 9, 9), mx = -mn;
                foreach (var p in f.P) { if (p.y < -0.10f || Mathf.Abs(p.x) > 0.13f) continue; mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
                mn -= Vector3.one * c * 3.3f; mx += Vector3.one * c * 3f;
                g = new Grid { Min = mn, C = c, X = Mathf.CeilToInt((mx.x - mn.x) / c), Y = Mathf.CeilToInt((mx.y - mn.y) / c), Z = Mathf.CeilToInt((mx.z - mn.z) / c) };
                if ((long)g.X * g.Y * g.Z > 3000000L || g.X < 8 || g.Y < 8 || g.Z < 8) { grids.Add(f, null); return null; }
                int[] dim = { g.X, g.Y, g.Z }; float[] skin = null, bone = null, brain = null;
                List<int> All(HeadShape.Part a) { var l = new List<int>(); foreach (var t in a.t) l.AddRange(t); return l; }
                Parallel.Invoke(Crew.Few, () => skin = VoxBody.Distance(f.P, f.T, mn, c, dim, 1), () => bone = VoxBody.Distance(f.Skull.v, All(f.Skull), mn, c, dim, 0), () => brain = VoxBody.Distance(f.Brain.v, All(f.Brain), mn, c, dim, 1));
                for (int z = 0; z < g.Z; z++) for (int y = 0; y < g.Y; y++) for (int x = 0; x < g.X; x++)
                {
                    int i = g.At(x, y, z); float Y = mn.y + y * c, shell = Mathf.Abs(skin[i] + 0.0095f) - 0.0033f; shell = Mathf.Max(shell, (0.085f - Y) * 0.7f);
                    bone[i] = Mathf.Max(Mathf.Min(bone[i], shell), skin[i] + 0.0055f);
                }
                g.Skin = skin; g.Bone = bone; g.Brain = brain; grids.Add(f, g); Built++; GridMs = w.Elapsed.TotalMilliseconds;
                return g;
            }
        }

        static float H(int x, int y, int z) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffffff) / 16777215f; } }
        static float N(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z); float a = p.x - x, b = p.y - y, c = p.z - z;
            a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b); c = c * c * (3 - 2 * c);
            float x0 = H(x, y, z), x1 = H(x, y + 1, z), x2 = H(x, y, z + 1), x3 = H(x, y + 1, z + 1);
            x0 += (H(x + 1, y, z) - x0) * a; x1 += (H(x + 1, y + 1, z) - x1) * a; x2 += (H(x + 1, y, z + 1) - x2) * a; x3 += (H(x + 1, y + 1, z + 1) - x3) * a;
            x0 += (x1 - x0) * b; x2 += (x3 - x2) * b; return x0 + (x2 - x0) * c;
        }
        static float Fb(Vector3 p) => (N(p) * 0.6f + N(p * 2.1f) * 0.4f) * 2 - 1;

        static float Gone(HeadShape.Damage d, Vector3 p, List<int> hits, List<int> tuns, bool blow, float least)
        {
            float f = Near, n46 = 9f, n150 = 9f;
            if (blow)
            {
                var q = p - d.BC; float al = Vector3.Dot(q, d.BA), e = al - d.BCut - 1.4f * (q.sqrMagnitude - al * al);
                if (p.y < 0.03f) e -= (0.03f - p.y) * 2.5f; if (HeadShape.BowlY > 0f && p.y < HeadShape.BowlY) e -= (HeadShape.BowlY - p.y) * HeadShape.BowlHold;
                if (e > 0.08f) return e;
                if (e > Mathf.Max(Near - 0.045f, least - 0.04f)) f = Mathf.Max(f, e + 0.024f * Fb(p * 17) + 0.011f * Fb(p * 43) + 0.004f * Fb(p * 110));
                if (d.TD != null && d.TD.Length > 0)
                {
                    var dr = (p - new Vector3(0, 0.11f, 0)).normalized; float t = -2, k = -2; foreach (var x in d.TD) t = Mathf.Max(t, Vector3.Dot(dr, x)); foreach (var x in d.KD) k = Mathf.Max(k, Vector3.Dot(dr, x));
                    f = Mathf.Max(f, (t - k) * 0.12f);
                }
            }
            foreach (int hi in hits)
            {
                var h = d.Hits[hi];
                float r = Mathf.Max(Mathf.Max(h.Hole * 1.15f, h.Bone * 0.72f), 0.0048f), dep = Mathf.Max(h.Crater * 1.15f, h.Hole * 2.2f), reach = Mathf.Max(r, dep) + 0.026f;
                var q = p - h.P; if (q.sqrMagnitude > reach * reach * 1.6f) continue;
                float al = Vector3.Dot(q, h.D), rr = Mathf.Sqrt(Mathf.Max(0f, q.sqrMagnitude - al * al)); al = Mathf.Max(al, 0f);
                float bowl = (1f - Mathf.Sqrt(rr * rr / (r * r) + al * al / (dep * dep))) * Mathf.Min(r, dep);
                float len = 0.022f + h.Crater, chan = Mathf.Max(h.Hole * 0.8f, 0.0036f) * Mathf.Lerp(1f, 0.6f, al / len) - rr; if (al > len) chan = Mathf.Min(chan, len - al);
                float s = Mathf.Max(bowl, chan); if (s + Mathf.Min(r, 0.03f) * 0.26f > Mathf.Max(f, least) - 0.0015f) { if (n46 > 8f) { n46 = Fb(p * 46); n150 = 0.0014f * Fb(p * 150); } f = Mathf.Max(f, s + Mathf.Min(r, 0.03f) * 0.26f * n46 + n150); }
            }
            foreach (int ui in tuns)
            {
                var u = d.Tun[ui]; var ab = u.B - u.A; float l2 = ab.sqrMagnitude; if (l2 < 1e-8f) continue; float t = Vector3.Dot(p - u.A, ab) / l2; t = Mathf.Clamp(t, -0.2f, 1.2f);
                f = Mathf.Max(f, Mathf.Max(Mathf.Lerp(u.RA, u.RB, Mathf.Clamp01(t) * Mathf.Clamp01(t)), 0.0042f) + 0.001f * Fb(p * 120) - Vector3.Distance(p, u.A + ab * t));
            }
            return f;
        }

        internal sealed class Cut { public bool Flooded; public Grid G; public float[] C; public int[] Lo, Hi; public int[] Hit; public int BX, BY, Now, WayAt; public float[] Way; }
        const int B = 6;
        static bool Blown(HeadShape.Damage d, Vector3 mid, float half)
        {
            if (!d.Blow) return false;
            var q = mid - d.BC; float al = Vector3.Dot(q, d.BA), side = Mathf.Max(0f, Mathf.Sqrt(Mathf.Max(0f, q.sqrMagnitude - al * al)) - half);
            if (al + half - d.BCut - 1.4f * side * side > Near - 0.045f) return true;
            if (d.TD == null || d.TD.Length == 0) return false;
            var o = mid - new Vector3(0, 0.11f, 0); float m = o.magnitude; if (m < half * 2f) return true;
            var dr = o / m; float t = -2, k = -2; foreach (var x in d.TD) t = Mathf.Max(t, Vector3.Dot(dr, x)); foreach (var x in d.KD) k = Mathf.Max(k, Vector3.Dot(dr, x));
            return (t - k + 4f * half / m) * 0.12f > Near;
        }
        static void Reach(HeadShape.Damage d, Vector3 mid, float half, List<int> from, List<int> fromTun, List<int> hits, List<int> tuns)
        {
            hits.Clear(); tuns.Clear();
            foreach (int i in from)
            {
                var h = d.Hits[i]; if (h.Exit < 0f || h.Tunnel > 0f) continue;
                if (d.Blow && h.Out && h.Depth == 0f && h.Crater > 0.05f) continue;
                float r = Mathf.Max(Mathf.Max(h.Hole * 1.15f, h.Bone * 0.72f), 0.0048f), dep = Mathf.Max(h.Crater * 1.15f, h.Hole * 2.2f), reach = (Mathf.Max(r, dep) + 0.026f) * 1.27f + half;
                if ((mid - h.P).sqrMagnitude <= reach * reach) hits.Add(i);
            }
            foreach (int i in fromTun)
            {
                var u = d.Tun[i]; var ab = u.B - u.A; float l2 = ab.sqrMagnitude; if (l2 < 1e-8f) continue; float t = Mathf.Clamp(Vector3.Dot(mid - u.A, ab) / l2, -0.2f, 1.2f), reach = Mathf.Max(Mathf.Max(u.RA, u.RB), 0.0042f) + 0.001f - Near + half;
                if ((mid - u.A - ab * t).sqrMagnitude <= reach * reach) tuns.Add(i);
            }
        }
        internal sealed class Memory
        {
            public Cut Cut; public Vector3[] Seeds; public float Plate; public HeadShape.Fit Fit; public readonly HashSet<HeadShape.Hit> Done = new HashSet<HeadShape.Hit>(new Same());
            public readonly Dictionary<GoreMesh.SkinBase, SkinMemory> Skins = new Dictionary<GoreMesh.SkinBase, SkinMemory>();
            public bool Blow; public Vector3 BC, BA; public float BCut; public int Torn; readonly Dictionary<HeadShape.Hit, HeadShape.Hit[]> laid = new Dictionary<HeadShape.Hit, HeadShape.Hit[]>(new Same());
            public Vector3[] SeedsOf(HeadShape.Fit f, float plate, int seed) { if (Seeds == null || Plate != plate || !ReferenceEquals(Fit, f)) { Seeds = HeadShape.Seeds(f, plate, seed); Plate = plate; Fit = f; laid.Clear(); } return Seeds; }
            public HeadShape.Hit[] Expand(HeadShape.Fit f, HeadShape.Hit[] raw)
            {
                var o = new List<HeadShape.Hit>(); if (laid.Count > 200) laid.Clear();
                foreach (var h in raw) { if (!laid.TryGetValue(h, out var e)) laid[h] = e = HeadShape.Expand(f, new[] { h }); o.AddRange(e); }
                return o.ToArray();
            }
        }
        sealed class Same : IEqualityComparer<HeadShape.Hit>
        {
            public bool Equals(HeadShape.Hit a, HeadShape.Hit b) => a.P.Equals(b.P) && a.D.Equals(b.D) && a.Bone == b.Bone && a.Hole == b.Hole && a.R == b.R && a.Depth == b.Depth && a.Sag == b.Sag && a.Crater == b.Crater && a.Blood == b.Blood && a.Exit == b.Exit && a.Out == b.Out && a.Tunnel == b.Tunnel && a.To.Equals(b.To);
            public int GetHashCode(HeadShape.Hit a) => a.P.GetHashCode() ^ a.D.GetHashCode() * 31 ^ a.Bone.GetHashCode() * 17 ^ a.Tunnel.GetHashCode();
        }
        static readonly Stack<bool[]> freeB = new Stack<bool[]>(); static readonly Stack<int[]> freeI = new Stack<int[]>(); static readonly Stack<float[]> freeF = new Stack<float[]>();
        static T[] Take<T>(Stack<T[]> s, int n) { lock (s) if (s.Count > 0) { var a = s.Pop(); if (a.Length >= n) return a; } return new T[n]; }
        static void Give<T>(Stack<T[]> s, T[] a) { lock (s) if (s.Count < 3) s.Push(a); }
        static readonly ParallelOptions few = Crew.Few;

        internal static double TCarve, TFlood;
        internal static Cut Carve(Grid g, HeadShape.Damage d, Memory mem)
        {
            var cut = mem?.Cut; if (cut != null && !ReferenceEquals(cut.G, g)) { cut = null; mem.Done.Clear(); mem.Blow = false; }
            if (cut == null)
            {
                cut = new Cut { G = g, C = new float[g.Skin.Length], Lo = new[] { g.X, g.Y, g.Z }, Hi = new[] { -1, -1, -1 }, BX = (g.X + B - 1) / B, BY = (g.Y + B - 1) / B };
                for (int i = 0; i < cut.C.Length; i++) cut.C[i] = Near;
                cut.Hit = new int[cut.BX * cut.BY * ((g.Z + B - 1) / B)]; if (mem != null) mem.Cut = cut;
            }
            var c = cut.C; var fresh = new List<int>(); for (int i = 0; i < d.Hits.Length; i++) if (mem == null || !mem.Done.Contains(d.Hits[i])) fresh.Add(i);
            var newTun = new List<int>(); for (int i = 0; i < d.Tun.Count; i++) foreach (int f in fresh) if (d.Hits[f].Tunnel > 0f && (d.Hits[f].P == d.Tun[i].A || d.Hits[f].P == d.Tun[i].B)) { newTun.Add(i); break; }
            int torn = d.TD != null ? d.TD.Length : 0; bool newBlow = d.Blow && (mem == null || !mem.Blow || mem.BC != d.BC || mem.BA != d.BA || mem.BCut != d.BCut || mem.Torn != torn);
            if (mem != null) { foreach (int f in fresh) mem.Done.Add(d.Hits[f]); mem.Blow = d.Blow; mem.BC = d.BC; mem.BA = d.BA; mem.BCut = d.BCut; mem.Torn = torn; }
            if (fresh.Count == 0 && !newBlow) return cut;
            var clock = System.Diagnostics.Stopwatch.StartNew(); cut.Now++;
            int opened = 0; void Row(int row)
            {
                int bz = row / cut.BY, y0 = row % cut.BY * B; var hits = new List<int>(); var tuns = new List<int>(); float half = g.C * B * 0.5f * 1.7321f; int z1 = Mathf.Min(g.Z, bz * B + B);
                int l0 = g.X, l1 = g.Y, l2 = g.Z, h0 = -1, h1 = -1, h2 = -1;
                for (int x0 = 0; x0 < g.X; x0 += B)
                {
                    var mid = g.Min + new Vector3(x0 + (B - 1) * 0.5f, y0 + (B - 1) * 0.5f, bz * B + (B - 1) * 0.5f) * g.C;
                    Reach(d, mid, half, fresh, newTun, hits, tuns); bool blow = newBlow && Blown(d, mid, half); if (!blow && hits.Count == 0 && tuns.Count == 0) continue;
                    int y1 = Mathf.Min(g.Y, y0 + B), x1 = Mathf.Min(g.X, x0 + B); bool any = false, broke = false;
                    for (int z = bz * B; z < z1; z++) for (int y = y0; y < y1; y++) for (int x = x0; x < x1; x++)
                    {
                        int i = g.At(x, y, z); if (g.Skin[i] > 0.008f || c[i] > 0.05f) continue;
                        var p = new Vector3(g.Min.x + x * g.C, g.Min.y + y * g.C, g.Min.z + z * g.C); float f = Gone(d, p, hits, tuns, blow, Mathf.Max(Near, c[i] - 0.0021f)); if (f <= Near) continue;
                        float dep = -g.Skin[i], b = g.Bone[i];
                        if (b < 0.0015f) f -= 0.0022f + 0.0028f * Mathf.Round(Fb(p * 55) * 1.6f);
                        else if (dep < 0.006f) f += 0.0014f; else if (g.Brain[i] < 0f) f += 0.002f;
                        float gate = HeadGate(p); if (gate < 1f) f -= (1f - gate) * 0.06f;
                        if (f <= c[i]) continue; if (f > 0f && c[i] <= 0f && dep > Under) broke = true; c[i] = f; any = true; if (f <= -0.016f) continue;
                        if (x < l0) l0 = x; if (x > h0) h0 = x; if (y < l1) l1 = y; if (y > h1) h1 = y; if (z < l2) l2 = z; if (z > h2) h2 = z;
                    }
                    if (broke) System.Threading.Interlocked.Exchange(ref opened, 1); if (any) cut.Hit[x0 / B + cut.BX * (y0 / B + cut.BY * bz)] = cut.Now;
                }
                if (h0 >= 0) lock (cut) { var lo = cut.Lo; var hi = cut.Hi; lo[0] = Mathf.Min(lo[0], l0); lo[1] = Mathf.Min(lo[1], l1); lo[2] = Mathf.Min(lo[2], l2); hi[0] = Mathf.Max(hi[0], h0); hi[1] = Mathf.Max(hi[1], h1); hi[2] = Mathf.Max(hi[2], h2); }
            }
            Parallel.For(0, cut.BY * ((g.Z + B - 1) / B), few, Row);
            TCarve = clock.Elapsed.TotalMilliseconds;
            if (cut.Flooded && opened == 0) { TFlood = 0; return cut; }
            cut.Flooded = true;
            int n = c.Length, sy = g.X, sz = g.X * g.Y; var open = Take(freeB, n); var st = Take(freeI, n); int top = 0;
            var sk = g.Skin; Array.Clear(open, 0, n);
            for (int z = 1; z < g.Z - 1; z++) for (int y = 1; y < g.Y - 1; y++) for (int i = g.At(1, y, z), e = i + g.X - 2; i < e; i++) if (c[i] <= 0f && sk[i] < -Under) open[i] = true;
            int low = Mathf.Clamp(Mathf.CeilToInt((-0.03f - g.Min.y) / g.C), 3, g.Y - 1);
            for (int z = 1; z < g.Z - 1; z++) for (int y = 1; y < low; y++) for (int i = g.At(1, y, z), e = i + g.X - 2; i < e; i++)
            {
                if (!open[i]) continue; open[i] = false; st[top++] = i;
                while (top > 0)
                {
                    int k = st[--top];
                    int a = k, b = k; while (open[a - 1]) open[--a] = false; while (open[b + 1]) open[++b] = false;
                    for (int side = 0; side < 4; side++)
                    {
                        int o = side == 0 ? -sy : side == 1 ? sy : side == 2 ? -sz : sz; bool run = false;
                        for (int q = a + o, q1 = b + o; q <= q1; q++) if (open[q]) { if (!run) { open[q] = false; st[top++] = q; run = true; } } else run = false;
                    }
                }
            }
            for (int i = 0; i < n; i++) if (open[i])
            {
                c[i] = 0.004f; int x = i % g.X, y = i / g.X % g.Y, z = i / sz; cut.Hit[x / B + cut.BX * (y / B + cut.BY * (z / B))] = cut.Now;
                for (int a = 0; a < 3; a++) { int q = a == 0 ? x : a == 1 ? y : z; if (q < cut.Lo[a]) cut.Lo[a] = q; if (q > cut.Hi[a]) cut.Hi[a] = q; }
            }
            Give(freeB, open); Give(freeI, st); TFlood = clock.Elapsed.TotalMilliseconds - TCarve; return cut;
        }
        static float HeadGate(Vector3 p) { float x = Mathf.Clamp01((p.y + 0.012f) / 0.034f); return x * x * (3 - 2 * x); }
        static float Sample(Cut cut, Vector3 p)
        {
            var g = cut.G; float qx = (p.x - g.Min.x) / g.C, qy = (p.y - g.Min.y) / g.C, qz = (p.z - g.Min.z) / g.C; int x = Mathf.FloorToInt(qx), y = Mathf.FloorToInt(qy), z = Mathf.FloorToInt(qz);
            if (x < 0 || y < 0 || z < 0 || x >= g.X - 1 || y >= g.Y - 1 || z >= g.Z - 1) return Near;
            int a0 = x / B, a1 = (x + 1) / B, b0 = y / B, b1 = (y + 1) / B, c0 = z / B, c1 = (z + 1) / B, X = cut.BX, Y = cut.BY; var h = cut.Hit; bool any = false;
            for (int k = c0; k <= c1 && !any; k++) for (int j = b0; j <= b1 && !any; j++) for (int i = a0; i <= a1; i++) if (h[i + X * (j + Y * k)] != 0) { any = true; break; }
            if (!any) return Near;
            float fx = qx - x, fy = qy - y, fz = qz - z; var c = cut.C; int o = x + g.X * (y + g.Y * z), u = g.X, w = g.X * g.Y;
            float l0 = c[o] + (c[o + 1] - c[o]) * fx, l1 = c[o + u] + (c[o + u + 1] - c[o + u]) * fx, l2 = c[o + w] + (c[o + w + 1] - c[o + w]) * fx, l3 = c[o + w + u] + (c[o + w + u + 1] - c[o + w + u]) * fx;
            l0 += (l1 - l0) * fy; l2 += (l3 - l2) * fy; return l0 + (l2 - l0) * fz;
        }

        static void Ways(Cut cut)
        {
            if (cut.Way != null && cut.WayAt == cut.Now) return; int X = cut.BX, Y = cut.BY, Z = cut.Hit.Length / (X * Y); var w = cut.Way ?? (cut.Way = new float[cut.Hit.Length]);
            for (int i = 0; i < w.Length; i++) w[i] = 3 * B * cut.G.C;
            for (int z = 0; z < Z; z++) for (int y = 0; y < Y; y++) for (int x = 0; x < X; x++)
            {
                if (cut.Hit[x + X * (y + Y * z)] == 0) continue;
                for (int k = Mathf.Max(0, z - 3); k <= Mathf.Min(Z - 1, z + 3); k++) for (int j = Mathf.Max(0, y - 3); j <= Mathf.Min(Y - 1, y + 3); j++) for (int i = Mathf.Max(0, x - 3); i <= Mathf.Min(X - 1, x + 3); i++)
                {
                    int q = i + X * (j + Y * k); float d = Mathf.Max(0, Mathf.Max(Mathf.Abs(i - x), Mathf.Max(Mathf.Abs(j - y), Mathf.Abs(k - z))) - 1) * B * cut.G.C; if (d < w[q]) w[q] = d;
                }
            }
            cut.WayAt = cut.Now;
        }
        static float Way(Cut cut, Vector3 p)
        {
            var g = cut.G; float s = 1f / (g.C * B); int x = Mathf.Clamp((int)((p.x - g.Min.x) * s), 0, cut.BX - 1), y = Mathf.Clamp((int)((p.y - g.Min.y) * s), 0, cut.BY - 1), z = Mathf.Clamp((int)((p.z - g.Min.z) * s), 0, cut.Hit.Length / (cut.BX * cut.BY) - 1);
            return cut.Way[x + cut.BX * (y + cut.BY * z)];
        }
        static bool Changed(Cut cut, Vector3 p, int since)
        {
            var g = cut.G; int x = Mathf.FloorToInt((p.x - g.Min.x) / g.C), y = Mathf.FloorToInt((p.y - g.Min.y) / g.C), z = Mathf.FloorToInt((p.z - g.Min.z) / g.C); if (x < 0 || y < 0 || z < 0 || x >= g.X - 1 || y >= g.Y - 1 || z >= g.Z - 1) return false;
            int a1 = (x + 1) / B, b1 = (y + 1) / B, c1 = (z + 1) / B; var h = cut.Hit;
            for (int k = z / B; k <= c1; k++) for (int j = y / B; j <= b1; j++) for (int i = x / B; i <= a1; i++) if (h[i + cut.BX * (j + cut.BY * k)] > since) return true;
            return false;
        }
        internal sealed class SkinMemory { public List<Vector3> P; public List<int>[] T; public List<(int a, int b, float t)> From; public List<float> F, Wet; public Cut Cut; public int At; public readonly HashSet<HeadShape.Hit> Seen = new HashSet<HeadShape.Hit>(new Same()); }

        internal static HeadShape.SkinOut Skin(GoreMesh.SkinBase b, HeadShape.Damage d, Cut cut, bool hair, HeadShape.Inner over, Memory mem)
        {
            int n0 = b.P.Length, subs = b.Tris.Length; float more = hair ? 0.003f : 0f;
            if (!mem.Skins.TryGetValue(b, out var m) || !ReferenceEquals(m.Cut, cut))
            {
                if (mem.Skins.Count > 12) mem.Skins.Clear();
                m = mem.Skins[b] = new SkinMemory { P = new List<Vector3>(b.P), T = new List<int>[subs], From = new List<(int a, int b, float t)>(), F = new List<float>(n0 + 2000), Wet = new List<float>(n0 + 2000), Cut = cut };
                for (int s = 0; s < subs; s++) m.T[s] = b.Tris[s];
                for (int i = 0; i < n0; i++) m.F.Add(Near);
            }
            float F(Vector3 p) { float f = Sample(cut, p); return f <= Near + 0.0001f ? Near : f + 0.0006f + 0.0014f * Fb(p * 130) + 0.0012f * Fb(p * 45) + more; }
            if (m.At != cut.Now)
            {
                int np = m.P.Count, since = m.At; var fs = m.F.ToArray(); var ps = m.P; Parallel.For(0, (np + 255) / 256, few, q => { for (int i = q * 256, e = Mathf.Min(np, i + 256); i < e; i++) { var p = ps[i]; if (Changed(cut, p, since)) fs[i] = F(p); } });
                m.F.Clear(); m.F.AddRange(fs);
                m.At = cut.Now; int next = 0; Ways(cut);
                GoreMesh.RefineCore(m.P, m.T, m.From, p => { float x; if (next < m.F.Count) x = m.F[next]; else m.F.Add(x = F(p)); next++; return x <= Near ? Mathf.Max(-Near * 0.5f, Way(cut, p)) : Mathf.Abs(x) * 0.5f; }, hair ? 0.009f : 0.0038f, 4, 9000);
            }
            var once = m.F; var P = new List<Vector3>(m.P.Count + 4000); P.AddRange(m.P); var T = (List<int>[])m.T.Clone(); var from = new List<(int a, int b, float t)>(m.From.Count + 4000); from.AddRange(m.From);
            int clip0 = P.Count, at = 0, gone = GoreMesh.ClipCore(P, T, from, p => -once[at++], -1f, Vector3.zero);
            var o = new HeadShape.SkinOut { T = T, Cut = gone }; var c = GoreMesh.Clone(b.C, from.Count); o.Pr = GoreMesh.Blend(c, n0, from); o.C = c; int nv = P.Count; o.Verts = nv;
            if (over == null || hair) return o;
            var add = new List<HeadShape.Hit>(); foreach (var h in d.Hits) if (h.Exit >= 0f && h.R > 0f && !m.Seen.Contains(h)) add.Add(h);
            float Wet(Vector3 p, float x, List<HeadShape.Hit> hits)
            {
                for (int q = 0; q < hits.Count; q++)
                {
                    var h = hits[q]; float dx = p.x - h.P.x, dy = p.y - h.P.y, dz = p.z - h.P.z, flat = dx * dx + dz * dz, near = h.R * 1.21f, wide = h.R * 0.875f;
                    if (flat + dy * dy < near * near) x = Mathf.Max(x, h.Blood * Mathf.Clamp01(1.1f - Mathf.Sqrt(flat + dy * dy) / (h.R * 1.1f)) * 0.62f);
                    if (dy < 0f && flat < wide * wide) x = Mathf.Max(x, h.Blood * 0.60f * Mathf.Clamp01(1.25f - Mathf.Sqrt(flat) / (h.R * 0.7f)) * Mathf.Clamp01(1.3f + dy / 0.16f));
                }
                return x;
            }
            if (add.Count > 0) for (int i = 0; i < m.Wet.Count; i++) m.Wet[i] = Wet(m.P[i], m.Wet[i], add);
            foreach (var h in add) m.Seen.Add(h);
            if (m.Wet.Count < clip0) { var all = new List<HeadShape.Hit>(m.Seen); while (m.Wet.Count < clip0) m.Wet.Add(Wet(m.P[m.Wet.Count], 0f, all)); }
            var used = new bool[nv]; foreach (var t in T) for (int i = 0; i < t.Count; i++) used[t[i]] = true;
            var nn = new Vector3[nv]; var map = new int[nv]; var bl = new float[nv]; var raw = new float[nv]; var th0 = b.ToHead;
            Parallel.For(0, (nv + 511) / 512, few, q0 => { for (int i = q0 * 512, e0 = Mathf.Min(nv, i + 512); i < e0; i++)
            {
                map[i] = -1; if (!used[i]) continue; nn[i] = c.hasN ? th0.MultiplyVector(c.nrm[i]).normalized : Vector3.up;
                float ff, wet; if (i >= clip0) { var e = from[i - n0]; ff = 0f; wet = m.Wet[e.a] + (m.Wet[e.b] - m.Wet[e.a]) * e.t; } else { ff = Mathf.Min(0f, once[i]); wet = m.Wet[i]; }
                raw[i] = Mathf.Clamp01(1 + ff / 0.0022f); bl[i] = Mathf.Clamp(Mathf.Max(wet, Mathf.Clamp01(1 + ff / 0.008f) * 0.5f) * d.L.Blood, 0f, 0.9f) * Mathf.Clamp01((P[i].y + 0.015f) / 0.03f);
            } });
            var tn = new Vector4(1, 0, 0, 1); int Put(int i) => map[i] >= 0 ? map[i] : map[i] = over.Add(P[i] + nn[i] * 0.0005f, nn[i], Vector2.zero, tn, P[i], new Color(bl[i], raw[i], 1, 1)); var ot = over.T[0];
            foreach (var t in T)
                for (int i = 0; i < t.Count; i += 3)
                {
                    int x = t[i], y = t[i + 1], z = t[i + 2]; if (Mathf.Max(bl[x], Mathf.Max(bl[y], bl[z])) < 0.12f && Mathf.Max(raw[x], Mathf.Max(raw[y], raw[z])) <= 0f) continue;
                    ot.Add(Put(x)); ot.Add(Put(y)); ot.Add(Put(z));
                }
            foreach (var t in T)
                for (int i = 0; i < t.Count; i += 3) for (int k = 0; k < 3; k++)
                {
                    int x = t[i + k], y = t[i + (k + 1) % 3]; if (x < clip0 || y < clip0) continue; float th = Under + 0.0016f;
                    var sn = Vector3.Cross(P[x] - P[y], nn[x]).normalized; var co = new Color(0.12f, 1, 1, 1); var ci = new Color(0.3f, 1, 1, 1);
                    int a = over.Add(P[x] + nn[x] * 0.0005f, sn, Vector2.zero, tn, P[x], co); over.Add(P[y] + nn[y] * 0.0005f, sn, Vector2.zero, tn, P[y], co);
                    over.Add(P[x] - nn[x] * th, sn, Vector2.zero, tn, P[x] - nn[x] * th, ci); over.Add(P[y] - nn[y] * th, sn, Vector2.zero, tn, P[y] - nn[y] * th, ci);
                    ot.Add(a); ot.Add(a + 2); ot.Add(a + 1); ot.Add(a + 1); ot.Add(a + 2); ot.Add(a + 3);
                }
            return o;
        }

        internal static void Join(HeadShape.Inner a, HeadShape.Inner b)
        {
            int off = a.V.Count; a.V.AddRange(b.V); a.N.AddRange(b.N); a.UV.AddRange(b.UV); a.Tan.AddRange(b.Tan); a.Rest.AddRange(b.Rest); a.Col.AddRange(b.Col);
            for (int t = 0; t < b.T.Length; t++) { var to = a.T[t]; foreach (int i in b.T[t]) to.Add(off + i); }
        }
        internal static void Surface(Cut cut, HeadShape.Inner o)
        {
            var g = cut.G; var c = cut.C; int X = g.X, Y = g.Y, Z = g.Z, sz = X * Y; int[] lo = cut.Lo, hi = cut.Hi; if (hi[0] < 0) return;
            int ax0 = Mathf.Max(0, lo[0] - 1), ay0 = Mathf.Max(0, lo[1] - 1), az0 = Mathf.Max(0, lo[2] - 1), ax1 = Mathf.Min(X - 2, hi[0] + 1), ay1 = Mathf.Min(Y - 2, hi[1] + 1), az1 = Mathf.Min(Z - 2, hi[2] + 1);
            var net = Take(freeF, c.Length); var vid = Take(freeI, c.Length);
            for (int z = Mathf.Max(0, az0 - 1); z <= az1 + 1; z++) for (int y = Mathf.Max(0, ay0 - 1); y <= ay1 + 1; y++)
            { int i = g.At(Mathf.Max(0, ax0 - 1), y, z); for (int x = Mathf.Max(0, ax0 - 1); x <= ax1 + 1; x++, i++) { float a = g.Skin[i] + Under, b = c[i]; net[i] = a > b ? a : b; vid[i] = -1; } }
            var tn = new Vector4(1, 0, 0, 1); var of = new int[8]; for (int k = 0; k < 8; k++) of[k] = (k & 1) + (k >> 1 & 1) * X + (k >> 2) * sz;
            for (int z = az0; z <= az1; z++) for (int y = ay0; y <= ay1; y++) for (int x = ax0; x <= ax1; x++)
            {
                int i0 = g.At(x, y, z), m = 0; bool s0 = net[i0] < 0f;
                if (net[i0 + 1] < 0f == s0 && net[i0 + X] < 0f == s0 && net[i0 + X + 1] < 0f == s0 && net[i0 + sz] < 0f == s0 && net[i0 + sz + 1] < 0f == s0 && net[i0 + sz + X] < 0f == s0 && net[i0 + sz + X + 1] < 0f == s0) continue;
                bool near = false; for (int k = 0; k < 8; k++) { int q = i0 + of[k]; if (net[q] < 0f) m |= 1 << k; if (c[q] > -0.016f) near = true; }
                if (!near) continue; Vector3 sum = Vector3.zero; int n = 0;
                for (int k = 0; k < 8; k++) for (int a = 0; a < 3; a++)
                {
                    if ((k >> a & 1) != 0) continue; int e = k | 1 << a; if ((m >> k & 1) == (m >> e & 1)) continue;
                    float f0 = net[i0 + of[k]], f1 = net[i0 + of[e]]; var p = new Vector3(k & 1, k >> 1 & 1, k >> 2); p[a] = f0 / (f0 - f1); sum += p; n++;
                }
                Vector3 l = sum / n, gr = Vector3.zero; float dep = 0f, bo = 0f, br = 0f, ed = 0f;
                for (int k = 0; k < 8; k++)
                {
                    int q = i0 + of[k]; float wx = (k & 1) != 0 ? l.x : 1 - l.x, wy = (k & 2) != 0 ? l.y : 1 - l.y, wz = (k & 4) != 0 ? l.z : 1 - l.z, f = net[q], w = wx * wy * wz;
                    gr.x += ((k & 1) != 0 ? f : -f) * wy * wz; gr.y += ((k & 2) != 0 ? f : -f) * wx * wz; gr.z += ((k & 4) != 0 ? f : -f) * wx * wy; dep -= g.Skin[q] * w; bo += g.Bone[q] * w; br += g.Brain[q] * w; ed -= c[q] * w;
                }
                var r = g.Min + new Vector3(x + l.x, y + l.y, z + l.z) * g.C; vid[i0] = o.Add(r, gr.sqrMagnitude > 1e-12f ? gr.normalized : Vector3.up, Vector2.zero, tn, r, new Color(dep, bo, br, ed));
            }
            var T = o.T[5];
            for (int z = Mathf.Max(1, az0); z <= az1; z++) for (int y = Mathf.Max(1, ay0); y <= ay1; y++) for (int x = Mathf.Max(1, ax0); x <= ax1; x++)
            {
                int i = g.At(x, y, z); if (vid[i] < 0) continue; bool a = net[i] < 0f;
                for (int ax = 0; ax < 3; ax++)
                {
                    int s = ax == 0 ? 1 : ax == 1 ? X : sz, u = ax == 0 ? X : ax == 1 ? sz : 1, w = ax == 0 ? sz : ax == 1 ? 1 : X; if (net[i + s] < 0f == a) continue;
                    int p0 = vid[i], p1 = vid[i - u], p2 = vid[i - u - w], p3 = vid[i - w]; if (p1 < 0 || p2 < 0 || p3 < 0) continue;
                    if (a) { T.Add(p0); T.Add(p1); T.Add(p2); T.Add(p0); T.Add(p2); T.Add(p3); } else { T.Add(p0); T.Add(p2); T.Add(p1); T.Add(p0); T.Add(p3); T.Add(p2); }
                }
            }
            Give(freeF, net); Give(freeI, vid);
        }
    }
}
