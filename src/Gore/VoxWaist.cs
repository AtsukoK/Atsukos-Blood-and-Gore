using System.Collections.Generic;
using UnityEngine;
using EFT;

namespace Atsuko.Gore
{
    internal static partial class VoxBody
    {
        const float Plug = 0.036f, Gap = 0.011f, Back = 0.058f;
        internal static int StumpShots, WaistsCut;

        internal static void BeforeSplit(Player p, GoreBody g)
        {
            if (!On || p == null || g == null) return;
            try { var root = ((Component)p).transform; if (!all.ContainsKey(root)) { var b = Make(p, g, root); if (b != null) all[root] = b; } }
            catch (System.Exception e) { if (logs++ < 20) Plugin.Log.LogWarning("[Gore] solid body, before the split: " + e); }
        }

        static bool FindWaist(Inst b)
        {
            var t = b.T; float n = 0, sx = 0, sz = 0, sh = 0, xx = 0, zz = 0, xz = 0, xh = 0, zh = 0; var at = new List<Vector3>();
            for (int i = 0; i < t.P.Count; i++)
            {
                var w = t.W[i]; float all4 = w.weight0 + w.weight1 + w.weight2 + w.weight3, u = all4 > 1e-5f ? Share(b.Up, w) / all4 : 0f; if (u < 0.25f || u > 0.75f) continue;
                Vector3 o = t.P[i] - t.Pel; float x = Vector3.Dot(o, t.Rt), z = Vector3.Dot(o, t.Fw), h = Vector3.Dot(o, t.Up); if (Mathf.Abs(x) > 0.3f || Mathf.Abs(z) > 0.3f || h < -0.1f || h > t.HNeck * 0.7f) continue;
                n++; sx += x; sz += z; sh += h; xx += x * x; zz += z * z; xz += x * z; xh += x * h; zh += z * h; at.Add(t.P[i]);
            }
            if (n < 20) return SharpWaist(b, (int)n);
            float mx = sx / n, mz = sz / n, mh = sh / n, a = xx / n - mx * mx, c = zz / n - mz * mz, d = xz / n - mx * mz, e = xh / n - mx * mh, f = zh / n - mz * mh, det = a * c - d * d, kx = 0f, kz = 0f;
            if (det > 1e-10f) { kx = Mathf.Clamp((e * c - f * d) / det, -0.35f, 0.35f); kz = Mathf.Clamp((f * a - e * d) / det, -0.35f, 0.35f); }
            b.WN = (t.Up - t.Rt * kx - t.Fw * kz).normalized; b.WC = t.Pel + t.Rt * mx + t.Fw * mz + t.Up * mh; b.WO = Vector3.Dot(b.WC, b.WN);
            float far = 0f, off = 0f; foreach (var p in at) { far = Mathf.Max(far, FromMid(b, p)); off += Mathf.Abs(Side(b, p)); }
            b.WR = Mathf.Clamp(far + 0.02f, 0.17f, 0.3f);
            if (logs++ < 40) Plugin.Log.LogInfo($"[Gore] solid body: waist {mh * 100f:0.0} cm above the pelvis, tilt {kx:0.00} {kz:0.00}, {b.WR * 100f:0} cm round, clothes part {off / n * 100f:0.0} cm off it on average");
            return true;
        }
        static bool SharpWaist(Inst b, int between)
        {
            var t = b.T; var l = new List<(float h, bool up, Vector3 p)>(); int ups = 0;
            for (int i = 0; i < t.P.Count; i++)
            {
                Vector3 o = t.P[i] - t.Pel; float h = Vector3.Dot(o, t.Up); if (Mathf.Abs(Vector3.Dot(o, t.Rt)) > 0.2f || Mathf.Abs(Vector3.Dot(o, t.Fw)) > 0.25f || h < -0.1f || h > t.HNeck * 0.8f) continue;
                bool up = Upper(b, t.W[i]); if (up) ups++; l.Add((h, up, t.P[i]));
            }
            if (ups < 10 || l.Count - ups < 10) { if (logs++ < 40) Plugin.Log.LogInfo($"[Gore] solid body: waist: {between} corners between the halves, {ups} above, {l.Count - ups} below"); return false; }
            l.Sort((x, y) => x.h.CompareTo(y.h)); int wrong = l.Count - ups, best = wrong, at = 0;
            for (int i = 0; i < l.Count; i++) { wrong += l[i].up ? 1 : -1; if (wrong < best) { best = wrong; at = i + 1; } }
            float hc = at == 0 ? l[0].h : at >= l.Count ? l[l.Count - 1].h : (l[at - 1].h + l[at].h) * 0.5f; Vector3 sum = Vector3.zero; int n = 0;
            foreach (var q in l) if (Mathf.Abs(q.h - hc) < 0.04f) { sum += q.p - t.Up * (q.h - hc); n++; }
            b.WN = t.Up; b.WC = n > 0 ? sum / n : t.Pel + t.Up * hc; b.WO = Vector3.Dot(b.WC, b.WN); float far = 0f; foreach (var q in l) if (Mathf.Abs(q.h - hc) < 0.04f) far = Mathf.Max(far, FromMid(b, q.p)); b.WR = Mathf.Clamp(far + 0.02f, 0.17f, 0.3f);
            if (logs++ < 40) Plugin.Log.LogInfo($"[Gore] solid body: sharp waist {hc * 100f:0.0} cm above the pelvis ({between} corners between the halves), {b.WR * 100f:0} cm round, {best} of {l.Count} corners on the wrong side");
            return true;
        }
        static float Side(Inst b, Vector3 p) => Vector3.Dot(p, b.WN) - b.WO;
        static float FromMid(Inst b, Vector3 p) { var o = p - b.WC; return (o - b.WN * Vector3.Dot(o, b.WN)).magnitude; }
        static bool UpperAt(Inst b, Vector3 p, in BoneWeight w)
        {
            if (b.Slab) { float s = Side(b, p); if (Mathf.Abs(s) < 0.12f && FromMid(b, p) < b.WR) return s > 0f; }
            return Upper(b, w);
        }
        static float Room(Inst b, Vector3 p, float dep)
        {
            float h = Hollow(b.T, p, dep); if (!b.Slab) return h;
            float s = Mathf.Abs(Side(b, p)) - Behind(dep); return s < Plug + 0.03f && FromMid(b, p) < b.WR ? Mathf.Max(h, Plug - s + (Noise(p / 0.02f) - 0.5f) * 0.012f) : h;
        }
        static float Behind(float dep) => Mathf.Lerp(-0.006f, Back, Mathf.Clamp01((dep - 0.022f) / 0.035f));
        static bool CutWaist(Inst b)
        {
            b.SlabTried = true; if (!FindWaist(b)) { if (logs++ < 40) Plugin.Log.LogInfo("[Gore] solid body: no waist found in the clothes, the old stump stays"); return false; }
            Fresh(); var t = b.T; b.Slab = true; const float Deep = 0.13f; int bx = (t.X + B - 1) / B, by = (t.Y + B - 1) / B;
            float box = b.WR + Deep; Vector3 lo = (b.WC - Vector3.one * box - t.Min) / t.C, hi = (b.WC + Vector3.one * box - t.Min) / t.C;
            int x0 = Mathf.Max(0, (int)lo.x), y0 = Mathf.Max(0, (int)lo.y), z0 = Mathf.Max(0, (int)lo.z), x1 = Mathf.Min(t.X - 1, (int)hi.x), y1 = Mathf.Min(t.Y - 1, (int)hi.y), z1 = Mathf.Min(t.Z - 1, (int)hi.z);
            for (int z = z0; z <= z1; z++) for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
            {
                Vector3 p = t.Min + new Vector3(x, y, z) * t.C; float s = Mathf.Abs(Side(b, p)); if (s > Deep || t.Base(x, y, z) > 0.03f || FromMid(b, p) > b.WR) continue;
                float gap = Behind(-t.Base(x, y, z)), d = s - gap - (Noise(p / 0.032f) - 0.4f) * 0.022f - Mathf.Max(0f, Noise(p / 0.06f + Vector3.one * 7f) - 0.62f) * 0.05f;
                int key = x / B + bx * (y / B + by * (z / B)); if (!b.Blocks.TryGetValue(key, out var k)) b.Blocks[key] = k = new Block(); k.Dirty = true;
                if (k.Carve == null) { k.Carve = new float[B * B * B]; for (int i = 0; i < k.Carve.Length; i++) k.Carve[i] = Far; }
                int q = x % B + B * (y % B + B * (z % B)); if (d < k.Carve[q]) { k.Carve[q] = d; k.Stamp = works; }
            }
            Fresh(); foreach (var kv in b.Blocks) kv.Value.Dirty = true;
            if (t.Model && !b.Hollowed) OpenTorso(b);
            b.InCuts = -1; WaistsCut++; return true;
        }

        static void CapHole(Inst b, bool up, Vector3 at, Vector3 dir, float r)
        {
            GameObject g = null; foreach (var c in b.G.WaistCaps) if (c != null && c.name == (up ? "Gore cut face" : "Gore stump")) g = c;
            if (g == null) return; var tr = g.transform; Vector3 a = tr.InverseTransformPoint(at), d = tr.InverseTransformDirection(dir).normalized; float sc = Mathf.Max(tr.lossyScale.x, 1e-3f); r /= sc;
            Vector3 wp = at, o = -dir; for (int i = Random.Range(1, 4); i > 0; i--) Gibs.Spawn(Gibs.Kind.Meat, wp + o * 0.03f, (o + Random.insideUnitSphere * 0.6f + Vector3.up * 0.4f) * Random.Range(1f, 3f), Random.Range(0.15f, 0.35f));
            try { Blood.Burst(wp, o, 0.6f, 0.9f); } catch { }
            capHits.Add(new CapHit { G = g, A = a, D = d, R = r, Far = 0.11f / sc, Edge = 0.006f / sc, Seed = Random.insideUnitSphere * 50f, Until = Time.time + 5f });
        }
        sealed class CapHit { public GameObject G; public Vector3 A, D, Seed; public float R, Far, Edge, Until; }
        sealed class CapJob { public GameObject G; public Mesh M; public MeshRenderer Rd; public List<CapHit> Hits; public List<Vector3> P = new List<Vector3>(), N = new List<Vector3>(); public List<Vector2> U = new List<Vector2>(); public List<int> T = new List<int>(); public int Gone, N0; public double Ms; public System.Exception Err; public volatile bool Done; }
        static readonly List<CapHit> capHits = new List<CapHit>(); static CapJob capJob;
        static void CapTick()
        {
            if (capJob != null)
            {
                if (!capJob.Done) return; var j = capJob; capJob = null;
                if (j.Err != null) { if (logs++ < 40) Plugin.Log.LogWarning("[Gore] stump hole: " + j.Err); return; }
                if (j.G == null || j.M == null || j.Gone == 0 || j.M.vertexCount != j.N0) return;
                var w = System.Diagnostics.Stopwatch.StartNew(); var bo = j.M.bounds; PieceMerge.Changed(j.Rd); j.M.Clear(); if (j.P.Count > 65000) j.M.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                j.M.SetVertices(j.P); j.M.SetNormals(j.N); j.M.SetUVs(0, j.U); j.M.SetTriangles(j.T, 0, false); j.M.bounds = bo; CapHoles += j.Hits.Count;
                if (logs++ < 60) Plugin.Detail($"[Gore] stump: {j.Hits.Count} holes, {j.Gone} triangles cut, {j.P.Count} points, {w.Elapsed.TotalMilliseconds:0.00} ms (+ {j.Ms:0.0} ms in the background)");
                return;
            }
            if (capHits.Count == 0) return;
            for (int i = 0; i < capHits.Count; i++)
            {
                var h = capHits[i]; if (h.G == null || Time.time > h.Until) { capHits.RemoveAt(i--); continue; }
                var f = h.G.GetComponent<MeshFilter>(); var m = f != null ? f.sharedMesh : null; if (m == null) continue;
                var j = new CapJob { G = h.G, M = m, Rd = h.G.GetComponent<MeshRenderer>(), Hits = capHits.FindAll(x => x.G == h.G), N0 = m.vertexCount }; capHits.RemoveAll(x => x.G == h.G);
                m.GetVertices(j.P); m.GetNormals(j.N); m.GetUVs(0, j.U); m.GetTriangles(j.T, 0); if (j.N.Count != j.P.Count || j.U.Count != j.P.Count) return;
                capJob = j; Crew.Queue(_ => { var w = System.Diagnostics.Stopwatch.StartNew(); try { CapCut(j); } catch (System.Exception e) { j.Err = e; } j.Ms = w.Elapsed.TotalMilliseconds; j.Done = true; });
                return;
            }
        }
        static void CapCut(CapJob j)
        {
            foreach (var h in j.Hits)
            {
                float cell = Mathf.Max(h.R * 0.55f, 0.008f);
                float Sd(Vector3 p)
                {
                    var q = p - h.A; float k = Vector3.Dot(q, h.D), out1 = (q - h.D * k).magnitude - h.R * 1.35f; if (out1 > 0.01f) return Mathf.Max(out1, Mathf.Abs(k) - h.Far);
                    return Mathf.Max(out1 + h.R * (0.65f - 0.65f * Noise(p / cell + h.Seed)), Mathf.Abs(k) - h.Far);
                }
                var T = new[] { j.T }; var from = new List<(int a, int b, float t)>();
                GoreMesh.RefineCore(j.P, T, from, p => Mathf.Abs(Sd(p)), h.Edge, 3, 4000); int gone = GoreMesh.ClipCore(j.P, T, from, Sd, -1f, Vector3.zero); j.T = T[0]; j.Gone += gone;
                foreach (var e in from) { j.N.Add(Vector3.Lerp(j.N[e.a], j.N[e.b], e.t).normalized); j.U.Add(Vector2.Lerp(j.U[e.a], j.U[e.b], e.t)); }
            }
            var map = new int[j.P.Count]; int n = 0; foreach (int i in j.T) map[i] = 1;
            for (int i = 0; i < map.Length; i++) { if (map[i] == 0) { map[i] = -1; continue; } j.P[n] = j.P[i]; j.N[n] = j.N[i]; j.U[n] = j.U[i]; map[i] = n++; }
            j.P.RemoveRange(n, j.P.Count - n); j.N.RemoveRange(n, j.N.Count - n); j.U.RemoveRange(n, j.U.Count - n); for (int i = 0; i < j.T.Count; i++) j.T[i] = map[j.T[i]];
        }
        internal static int CapHoles;
        static bool Frame(Inst b, bool up, out Matrix4x4 m)
        {
            int i = up ? b.UpI : b.LowI; m = Matrix4x4.identity; if (i < 0 || b.Bones[i] == null) return false;
            m = b.Bones[i].localToWorldMatrix * b.T.Bind[i]; return true;
        }
        static Inst Cut(Player p) => p != null && all.TryGetValue(((Component)p).transform, out var b) && b.Slab && b.Half ? b : null;
        internal static bool Stump(Player p, bool up, Vector3 o, Vector3 dir, float end, bool exits, float r, float energy, float exitMul, ref int wounds)
        {
            var b = Cut(p); if (b == null || !Frame(b, up, out var m)) return false;
            var inv = m.inverse; Vector3 a = inv.MultiplyPoint3x4(o), d = inv.MultiplyVector(dir.normalized); float sp = d.magnitude, face = up ? Gap : -Gap, v = Vector3.Dot(d, b.WN); if (Mathf.Abs(v) < 1e-4f || sp < 1e-4f) return false;
            float k = (b.WO + face - Vector3.Dot(a, b.WN)) / v; if (k < 0f || k > end) return false; Vector3 q = a + d * k;
            if (FromMid(b, q) > b.WR || Now(b, q, false) > -0.004f) return false;
            bool enter = up ? v > 0f : v < 0f; if (!enter && !exits) return false;
            float big = Mathf.InverseLerp(1500f, 12000f, energy), depth = Mathf.Clamp(0.035f + energy / 300f * 0.01f, 0.04f, 0.14f), fr = Mathf.Max(r * (enter ? 1f : exitMul) * Mathf.Lerp(1.6f, 2.8f, big), b.T.C * 1.4f);
            Queue(b, q, enter ? d / sp : -d / sp, fr * sp, depth * sp); CapHole(b, up, m.MultiplyPoint3x4(q), enter ? dir.normalized : -dir.normalized, fr * 1.1f); wounds++; return enter;
        }
        static void Queue(Inst b, Vector3 a, Vector3 d, float r, float depth) { b.Queue.Add(new Shot { A = a, D = d, R = r, Depth = depth, Limit = Far, Bullet = Bullets, Weight = 1f, Stump = true }); Shots++; StumpShots++; }
        internal static int StumpBlast(Player p, Vector3 src, float power)
        {
            var b = Cut(p); if (b == null || power <= 0f) return 0; int n = 0;
            for (int h = 0; h < 2; h++)
            {
                bool up = h == 0; if ((up ? b.G.UpHid : b.G.LowHid) || !Frame(b, up, out var m)) continue; Vector3 at = m.MultiplyPoint3x4(b.WC), outw = m.MultiplyVector(up ? -b.WN : b.WN).normalized; float dist = Vector3.Distance(at, src);
                if (dist > 1.5f || Vector3.Dot(src - at, outw) < -0.05f) continue; float near = 1f - dist / 1.5f, sp = m.inverse.MultiplyVector(outw).magnitude; int bites = Mathf.Clamp(Mathf.RoundToInt((2f + 5f * near) * power), 1, 10);
                for (int i = 0; i < bites; i++)
                {
                    Vector3 q = b.WC + Vector3.ProjectOnPlane(Random.insideUnitSphere, b.WN) * b.WR * 0.75f + b.WN * (up ? Gap : -Gap); if (Now(b, q, false) > -0.01f) continue;
                    float br = Mathf.Lerp(0.018f, 0.038f, near * Random.value + 0.15f) * Mathf.Sqrt(power); Vector3 bd = ((up ? b.WN : -b.WN) + Random.insideUnitSphere * 0.4f).normalized;
                    Queue(b, q, bd, br * sp, 0.09f * sp); CapHole(b, up, m.MultiplyPoint3x4(q), m.MultiplyVector(bd).normalized, br * 1.1f); n++;
                }
            }
            return n;
        }
        internal static bool StumpAt(Player p, bool up, float spread, out Vector3 at, out Vector3 outw)
        {
            at = outw = Vector3.zero; var b = Cut(p); if (b == null || !Frame(b, up, out var m)) return false; Vector3 q = b.WC;
            for (int i = 0; i < 20 && spread > 0f; i++) { q = b.WC + Vector3.ProjectOnPlane(Random.insideUnitSphere, b.WN) * spread; if (Now(b, q, false) < -0.015f) break; q = b.WC; }
            at = m.MultiplyPoint3x4(q); outw = m.MultiplyVector(up ? -b.WN : b.WN).normalized; return true;
        }
    }
}
