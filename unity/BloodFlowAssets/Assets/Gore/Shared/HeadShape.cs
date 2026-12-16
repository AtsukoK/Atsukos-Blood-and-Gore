// 1.2.49 dynamic head damage: the math, shared by the plugin and the Unity preview. Plain lists only, runs on any thread.
// Head space: metres, y up, the face looks to -z, 0 = 5.8 cm under the head bone (the place the preview was made in).
// A head is ~200 plates (cells round seed points on the skin). A hit takes the plates round it, pushes the face in, opens the skin a
// bit wider than the bone; the skull, the brain and the flesh under it are real models fitted inside that head.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    public static class HeadShape
    {
        // P where it goes in, D the way it flies, Bone how far plates break, Hole the bullet hole, R / Depth / Sag the dent, Crater how
        // deep the brain is dug out, Blood 0..1, Exit > 0: plates broken where it comes out
        public struct Hit { public Vector3 P, D; public float Bone, Hole, R, Depth, Sag, Crater, Blood, Exit; public bool Out; public Vector3 Down;
            public float Tunnel; public Vector3 To; }   // Down: not packed (1.2.60 blowout marker only). 1.2.69: Tunnel > 0 = a clean channel through the head (entry hole radius); To (not packed) = the other end, set by Expand
        public const int Floats = 15;
        public static void Pack(Hit h, List<float> f)
        {
            f.Add(h.P.x); f.Add(h.P.y); f.Add(h.P.z); f.Add(h.D.x); f.Add(h.D.y); f.Add(h.D.z);
            f.Add(h.Bone); f.Add(h.Hole); f.Add(h.R); f.Add(h.Depth); f.Add(h.Sag); f.Add(h.Crater); f.Add(h.Blood); f.Add(h.Exit); f.Add(h.Tunnel);
        }
        public static Hit Unpack(float[] f, int o) => new Hit
        {
            P = new Vector3(f[o], f[o + 1], f[o + 2]), D = new Vector3(f[o + 3], f[o + 4], f[o + 5]), Bone = f[o + 6], Hole = f[o + 7],
            R = f[o + 8], Depth = f[o + 9], Sag = f[o + 10], Crater = f[o + 11], Blood = f[o + 12], Exit = f[o + 13], Tunnel = f[o + 14]
        };

        public sealed class Look { public float Plate = 0.021f, SkinExtra = 0.0045f, Loose = 0.3f, Blood = 1f, Most = 0.6f, MaxDig = 0f; }   // 1.2.60: MaxDig > 0 = the most all craters together move a point (blowouts: many craters would push it out through the head)

        // the hit of a round of this power (1 = a 5.45 rifle round): measured on the preview's pistol / rifle / big rifle
        public static Hit Round(Vector3 p, Vector3 d, float x, float size)
        {
            float b = 0.027f * Mathf.Pow(x, x < 1f ? 2.4f : 1.35f);
            return new Hit
            {
                P = p, D = d, Bone = Mathf.Min(0.085f, b * size), Hole = Mathf.Min(0.03f, 0.007f * Mathf.Pow(x, 0.9f) * Mathf.Sqrt(size)),
                R = Mathf.Min(0.13f, 0.072f * Mathf.Pow(x, 0.75f) * Mathf.Sqrt(size)), Depth = Mathf.Min(0.045f, 0.018f * Mathf.Pow(x, 1.4f) * size),
                Sag = 0.003f * x, Crater = Mathf.Min(0.055f, 0.024f * Mathf.Pow(x, 1.3f) * size), Blood = Mathf.Clamp01(0.6f + 0.12f * x)
            };
        }

        // 1.2.60 PROTOTYPE (user: big rounds should blow out a dynamic share of the head, some of it left): a small entry and a cone of
        // breaks round the exit, until about 'share' of the plates above the neck are gone. Pair with Look.Most = share (+ a little).
        // Seeded, so every machine makes the same blowout.
        // 1.2.60: what is sent and kept for a blowout: one hit that every machine turns into the same blowout (Expand, with the head's fit).
        // P / D the shot, Bone the round's power, Blood the share, Hole the seed, R / Depth / Sag the way down (head space) for hanging flaps
        public const float Request = -100f;
        public static Hit BlowRequest(Vector3 p, Vector3 d, float x, float share, int seed, Vector3 down) =>
            new Hit { P = p, D = d, Bone = x, Blood = share, Hole = seed & 0x7fffff, R = down.x, Depth = down.y, Sag = down.z, Exit = Request };
        public static List<Hit> Blowout(Fit f, Vector3 p, Vector3 d, float x, float share, int seed, Vector3 down = default)
        {
            var rnd = new System.Random(seed); float U(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            d = d.sqrMagnitude > 1e-6f ? d.normalized : Vector3.forward;
            var o = new List<Hit>();
            var entry = Round(p, d, Mathf.Min(x, 1.2f), 0.9f); entry.Exit = 0f; entry.Depth *= 0.4f; entry.Sag = 0f; entry.R *= 0.6f; o.Add(entry);
            // the middle of the head
            Vector3 c = Vector3.zero; int n = 0; foreach (var q in f.P) if (q.y > 0.03f) { c += q; n++; }
            c = n > 0 ? c / n : new Vector3(0, 0.11f, 0);
            // the cone round the way out; wider for a bigger share
            float half = 30f + 85f * share;
            int k = Mathf.RoundToInt(3 + 7 * share);
            var t1 = Vector3.Cross(d, Mathf.Abs(d.y) > 0.9f ? Vector3.right : Vector3.up).normalized; var t2 = Vector3.Cross(d, t1);
            var cl = new List<(float ang, Hit h)>();
            for (int i = 0; i < k * 3 && cl.Count < k; i++)
            {
                float ang = i == 0 ? 0f : half * Mathf.Sqrt(U(0f, 1f)), az = U(0f, Mathf.PI * 2f);
                var dir = Quaternion.AngleAxis(ang, t1 * Mathf.Cos(az) + t2 * Mathf.Sin(az)) * d;
                float t = Ray(f, c + dir * 0.35f, -dir); if (t <= 0f) continue;
                var q = c + dir * 0.35f - dir * t; if (q.y < 0.01f) continue;   // the neck stays
                float edge = ang / Mathf.Max(1f, half);
                cl.Add((ang, new Hit
                {
                    P = q, D = -dir, Bone = (0.055f + 0.03f * share) * U(0.85f, 1.15f) * (1f - 0.25f * edge), Hole = 0.012f,
                    R = 0.02f, Depth = 0f, Sag = 0f, Crater = 0.095f * (1f - 0.4f * edge), Blood = 1f, Out = true
                }));
            }
            cl.Sort((a, b) => a.ang.CompareTo(b.ang));   // the middle of the cone first: the cap trims the edge
            foreach (var h in cl) o.Add(h.h);
            // the gone volume: a cut across the head, 'share' of the way back from the exit side (head ~0.1 m from the middle)
            // the kept end of a ball of radius R holds h^2 (3R - h) / 4R^3 of it: find the h that keeps 1 - share
            const float Rh = 0.095f; float lo = 0f, hi = 2f * Rh;
            for (int it = 0; it < 30; it++) { float h = (lo + hi) * 0.5f, kept = h * h * (3f * Rh - h) / (4f * Rh * Rh * Rh); if (kept < 1f - share) lo = h; else hi = h; }
            float cut = -Rh + (lo + hi) * 0.5f;
            o.Add(new Hit { P = c, D = d, R = 1e-5f, Blood = share, Exit = -(1f + cut), Down = down });
            return o;
        }

        // ---------------- 1.2.60: what still holds after a blowout (user choice b: torn off, or hanging flaps) ----------------
        // The kept plates as a graph (neighbours = plates closer than about two plates); the plates at the bottom of the head never break and
        // hold everything. Parts not linked to them are torn off. Parts linked only through a thin strip: eroding the kept plates once (a
        // strip 1-2 plates wide goes) or twice (3-4 wide) shows them. Strip 1-2: heavy parts tear off, lighter ones hang as flaps;
        // strip 3-4: only heavy parts hang. A flap swings round its strip until it hangs down (the skin over the strip stretches).
        public sealed class Piece { public bool Flap; public List<int> Plates = new List<int>(); public Vector3 Centre, Hinge, Axis; public float Angle; public Vector3 Away; }
        public static int TearAbove = 14, HeavyFlap = 26; public static float MaxPiece = 0.4f; public static bool ThinHangs = false; public static float BowlPart = 0.2f; public static bool Trace;
        public static List<Piece> Pieces(Damage d, Look l, Vector3 down)
        {
            var o = new List<Piece>(); var sd = d.Seeds; int ns = sd.Length; var gone = d.Gone;
            float rr = l.Plate * 1.95f; rr *= rr;
            var nb = new List<int>[ns];
            for (int i = 0; i < ns; i++) { nb[i] = new List<int>(); for (int j = 0; j < ns; j++) if (j != i && (sd[j] - sd[i]).sqrMagnitude < rr) nb[i].Add(j); }
            // held: the neck plates, and the solid side of the head (the plate least in the blowout's way: bone holds the big part)
            int solid = -1; if (d.Blow) { float lo = 9; for (int i = 0; i < ns; i++) if (!gone[i]) { float f = BlowF(d, sd[i]); if (f < lo) { lo = f; solid = i; } } }
            bool Anchor(int i) => sd[i].y < 0.012f || i == solid;
            bool[] Reach(bool[] set)
            {
                var r = new bool[ns]; var q = new Queue<int>();
                for (int i = 0; i < ns; i++) if (set[i] && Anchor(i)) { r[i] = true; q.Enqueue(i); }
                while (q.Count > 0) { int i = q.Dequeue(); foreach (int j in nb[i]) if (set[j] && !r[j]) { r[j] = true; q.Enqueue(j); } }
                return r;
            }
            List<List<int>> Comps(bool[] set)
            {
                var seen = new bool[ns]; var cs = new List<List<int>>();
                for (int i = 0; i < ns; i++)
                {
                    if (!set[i] || seen[i]) continue; var c = new List<int>(); var q = new Queue<int>(); q.Enqueue(i); seen[i] = true;
                    while (q.Count > 0) { int x = q.Dequeue(); c.Add(x); foreach (int j in nb[x]) if (set[j] && !seen[j]) { seen[j] = true; q.Enqueue(j); } }
                    cs.Add(c);
                }
                return cs;
            }
            bool[] Erode(bool[] set)
            {
                var e = new bool[ns];
                for (int i = 0; i < ns; i++) { if (!set[i]) continue; bool all = true; foreach (int j in nb[i]) if (!set[j]) { all = false; break; } e[i] = all || Anchor(i); }
                return e;
            }
            var kept = new bool[ns]; int keptN = 0; for (int i = 0; i < ns; i++) { kept[i] = !gone[i]; if (kept[i]) keptN++; }
            var held = Reach(kept);
            // 1.2.62: with a real bowl on the neck the 'solid side' is no anchor (it held a floating skull top over the jaw)
            if (solid >= 0) { int s0 = solid; solid = -1; var h0 = Reach(kept); int hn = 0; for (int i = 0; i < ns; i++) if (h0[i]) hn++; if (hn >= BowlPart * keptN) held = h0; else solid = s0; }
            var taken = new bool[ns];
            void Add(List<int> plates, bool flap)
            {
                var pc = new Piece { Flap = flap }; foreach (int i in plates) { if (taken[i]) continue; taken[i] = true; pc.Plates.Add(i); pc.Centre += sd[i]; }
                if (pc.Plates.Count == 0) return; pc.Centre /= pc.Plates.Count;
                // the strip: its plates that touch the plates that stay
                var strip = Vector3.zero; int sn = 0;
                foreach (int i in pc.Plates) foreach (int j in nb[i]) if (kept[j] && !taken[j]) { strip += sd[i]; sn++; break; }
                pc.Hinge = sn > 0 ? strip / sn : pc.Centre;
                var v = pc.Centre - pc.Hinge;
                pc.Axis = Vector3.Cross(v, down); float al = pc.Axis.magnitude;
                pc.Axis = al > 1e-5f ? pc.Axis / al : Vector3.right;
                pc.Angle = v.sqrMagnitude > 1e-6f ? Mathf.Min(115f, Vector3.Angle(v, down) * 0.8f) : 0f;
                pc.Away = (pc.Centre - new Vector3(0, 0.11f, 0)).normalized;
                o.Add(pc);
            }
            // 1. not held at all: torn off
            var loose = new bool[ns]; for (int i = 0; i < ns; i++) loose[i] = kept[i] && !held[i];
            // 1.2.62 (user: the skull top floated over the kept jaw): a big part not linked to the neck tears off too when the bowl that stays
            // is a real part of the head (before, it counted as 'the rest' and stayed in the air)
            int heldN = 0; for (int i = 0; i < ns; i++) if (held[i]) heldN++;
            bool bowl = solid < 0 && heldN >= BowlPart * keptN;
            if (Trace) { var cs = Comps(loose); var kc = Comps(kept); string ks = ""; foreach (var c in kc) { float lo = 9, hi = -9; foreach (int i in c) { lo = Mathf.Min(lo, sd[i].y); hi = Mathf.Max(hi, sd[i].y); } ks += $" [{c.Count} y {lo:F3}..{hi:F3}]"; } UnityEngine.Debug.Log($"[HM] pieces: kept {keptN}, held {heldN}, solid {solid}, bowl {bowl}, loose comps {cs.Count}, kept comps{ks}"); }
            foreach (var c in Comps(loose)) if (bowl || c.Count <= MaxPiece * keptN) Add(c, false); else foreach (int i in c) held[i] = true;
            // 2. / 3. held by a strip: erode once, then twice
            var main = new bool[ns]; for (int i = 0; i < ns; i++) main[i] = held[i];
            for (int pass = 1; pass <= 2; pass++)
            {
                var e = main; for (int k = 0; k < pass; k++) e = Erode(e);
                var r = Reach(e); var cut = new bool[ns]; for (int i = 0; i < ns; i++) cut[i] = e[i] && !r[i];
                foreach (var c in Comps(cut))
                {
                    // the part = the cut-off core + the plates eroded away round it (closer to it than to what stays held)
                    var part = new List<int>(c); var inC = new HashSet<int>(c);
                    for (int i = 0; i < ns; i++)
                    {
                        if (!main[i] || e[i] || taken[i]) continue;
                        float bc = 9, bm = 9; for (int j = 0; j < ns; j++) { if (!e[j]) continue; float q = (sd[j] - sd[i]).sqrMagnitude; if (inC.Contains(j)) bc = Mathf.Min(bc, q); else if (r[j]) bm = Mathf.Min(bm, q); }
                        if (bc < bm) part.Add(i);
                    }
                    if (part.Count > MaxPiece * keptN) continue;   // too big to hang off the rest: it IS the rest
                    if (pass == 1) Add(part, ThinHangs && part.Count <= TearAbove);   // 1.2.62 (user: too thin to hang on): a 1-2 plate strip tears
                    else if (part.Count > HeavyFlap) Add(part, true);
                }
                for (int i = 0; i < ns; i++) if (taken[i]) main[i] = false;
            }
            return o;
        }

        // which piece a point belongs to (-1 = stays): the plate seen in the same direction from the head's middle
        public static int[] PieceOf(Damage d, List<Piece> pcs, IList<Vector3> pts)
        {
            var c = new Vector3(0, 0.11f, 0); var sd = d.Seeds; var own = new int[sd.Length]; for (int i = 0; i < own.Length; i++) own[i] = -1;
            for (int k = 0; k < pcs.Count; k++) foreach (int i in pcs[k].Plates) own[i] = k;
            var dirs = new Vector3[sd.Length]; for (int i = 0; i < sd.Length; i++) dirs[i] = (sd[i] - c).normalized;
            var o = new int[pts.Count];
            System.Threading.Tasks.Parallel.For(0, pts.Count, v =>
            {
                var p = pts[v]; var dr = (p - c).normalized; float best = -2; int b = -1;
                for (int i = 0; i < dirs.Length; i++) { float q = Vector3.Dot(dr, dirs[i]); if (q > best) { best = q; b = i; } }
                o[v] = b >= 0 ? own[b] : -1;
            });
            return o;
        }

        // a flap point swung down round its strip (the skin right at the strip moves less: it stretches)
        public static Vector3 Swing(Piece pc, Vector3 p)
        {
            var v = pc.Centre - pc.Hinge; float vl = v.magnitude; if (vl < 1e-4f) return p;
            float t = Vector3.Dot(p - pc.Hinge, v / vl), w = Smooth(-0.004f, 0.022f, t);
            return pc.Hinge + Quaternion.AngleAxis(pc.Angle * w, pc.Axis) * (p - pc.Hinge);
        }

        // a triangle whose edge the swing stretched far past its length tore (skin stretches a little, not across the head)
        public static bool Torn(IList<Vector3> a, IList<Vector3> b, int i, int j, int k)
        {
            bool E(int x, int y) { float l0 = (a[x] - a[y]).magnitude, l1 = (b[x] - b[y]).magnitude; return l1 > l0 * 2.5f + 0.006f; }
            return E(i, j) || E(j, k) || E(k, i);
        }

        // ---------------- noise ----------------
        static float H(int x, int y, int z)
        {
            unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177); h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffffff) / 16777215f; }
        }
        static float N(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z);
            float a = p.x - x, b = p.y - y, c = p.z - z;
            a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b); c = c * c * (3 - 2 * c);
            float x0 = H(x, y, z), x1 = H(x, y + 1, z), x2 = H(x, y, z + 1), x3 = H(x, y + 1, z + 1);
            x0 += (H(x + 1, y, z) - x0) * a; x1 += (H(x + 1, y + 1, z) - x1) * a;
            x2 += (H(x + 1, y, z + 1) - x2) * a; x3 += (H(x + 1, y + 1, z + 1) - x3) * a;
            x0 += (x1 - x0) * b; x2 += (x3 - x2) * b;
            return x0 + (x2 - x0) * c;
        }
        static float Fb(Vector3 p) => (N(p) * 0.6f + N(p * 2.1f) * 0.4f) * 2 - 1;
        static float Smooth(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3 - 2 * x); }
        // 0 on the neck .. 1 on the head: the neck's skin bends with the neck, it is never cut or pushed
        static float Gate(Vector3 p) => Smooth(-0.012f, 0.022f, p.y);

        // ---------------- a mesh in lists ----------------
        public sealed class Part
        {
            public List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
            public List<Vector2> uv = new List<Vector2>(); public List<Vector4> tan = new List<Vector4>(); public List<int>[] t;
            public Part Copy()
            {
                var o = new Part { v = new List<Vector3>(v), n = new List<Vector3>(n), uv = new List<Vector2>(uv), tan = new List<Vector4>(tan), t = new List<int>[t.Length] };
                for (int i = 0; i < t.Length; i++) o.t[i] = new List<int>(t[i]);
                return o;
            }
            internal void Blend(List<(int a, int b, float t)> from)
            {
                foreach (var e in from)
                {
                    n.Add(Vector3.Lerp(n[e.a], n[e.b], e.t).normalized); uv.Add(Vector2.Lerp(uv[e.a], uv[e.b], e.t)); tan.Add(Vector4.Lerp(tan[e.a], tan[e.b], e.t));
                }
            }
        }

        // main thread: a model's meshes joined into one, in head space (subs = how many of its materials are kept apart)
        public static Part From(GameObject model, Matrix4x4 w, int subs)
        {
            var o = new Part { t = new List<int>[subs] };
            for (int i = 0; i < subs; i++) o.t[i] = new List<int>();
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = mf.sharedMesh; if (m == null) continue;
                var x = w * mf.transform.localToWorldMatrix; int b0 = o.v.Count; bool flip = x.determinant < 0f;
                var vs = m.vertices; var ns = m.normals; var us = m.uv; var ts = m.tangents;
                for (int i = 0; i < vs.Length; i++)
                {
                    o.v.Add(x.MultiplyPoint3x4(vs[i]));
                    o.n.Add(ns.Length == vs.Length ? x.MultiplyVector(ns[i]).normalized : Vector3.up);
                    o.uv.Add(us.Length == vs.Length ? us[i] : Vector2.zero);
                    if (ts.Length == vs.Length) { var d = x.MultiplyVector(ts[i]).normalized; o.tan.Add(new Vector4(d.x, d.y, d.z, ts[i].w)); }
                    else o.tan.Add(new Vector4(1, 0, 0, 1));
                }
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var q = m.GetTriangles(s); var l = o.t[Mathf.Min(s, subs - 1)];
                    for (int i = 0; i < q.Length; i += 3) { l.Add(b0 + q[i]); l.Add(b0 + q[flip ? i + 2 : i + 1]); l.Add(b0 + q[flip ? i + 1 : i + 2]); }
                }
            }
            return o;
        }

        // area normals shared over texture seams (key = the points that decide who shares), faces turned away from each other kept apart
        static Vector3[] Normals(List<Vector3> v, List<Vector3> key, List<int>[] tris, List<Vector3> old)
        {
            int nv = v.Count; var raw = new Vector3[nv];
            foreach (var t in tris)
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2];
                    var q = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
                    raw[a] += q; raw[b] += q; raw[c] += q;
                }
            var first = new Dictionary<Vector3Int, int>(nv); var next = new int[nv];
            for (int i = 0; i < nv; i++)
            {
                next[i] = -1;
                if (raw[i] == Vector3.zero) continue;
                var k = Key(key[i]);
                if (first.TryGetValue(k, out int j)) next[i] = j;
                first[k] = i;
            }
            var n = new Vector3[nv];
            for (int i = 0; i < nv; i++)
            {
                if (raw[i] == Vector3.zero) { n[i] = old != null && i < old.Count ? old[i] : Vector3.up; continue; }
                var me = raw[i]; float mm = me.magnitude; var sum = Vector3.zero;
                for (int j = first[Key(key[i])]; j >= 0; j = next[j]) if (Vector3.Dot(me, raw[j]) > 0.3f * mm * raw[j].magnitude) sum += raw[j];
                if (sum == Vector3.zero) sum = me;
                n[i] = sum / Mathf.Max(sum.magnitude, 1e-15f);
            }
            return n;
        }
        static Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 20000), Mathf.RoundToInt(p.y * 20000), Mathf.RoundToInt(p.z * 20000));

        // ---------------- the inside of one head, fitted once ----------------
        public sealed class Fit { public Part Skull, Brain, Core; public Vector3[] P, N; public int[] T; public double Ms; }
        // where the skull and brain models sit in a head
        public static Matrix4x4 SkullAt => Matrix4x4.TRS(new Vector3(0, 0.152f, 0f), Quaternion.Euler(0, 180, 0), new Vector3(1.12f, 1f, 1f));
        public static Matrix4x4 BrainAt => Matrix4x4.TRS(new Vector3(0, 0.168f, 0.004f), Quaternion.Euler(0, 90, 0), Vector3.one * 0.98f);

        public static Fit MakeFit(Vector3[] P, Vector3[] N0, int[] T, Part skull, Part brain)
        {
            var w = System.Diagnostics.Stopwatch.StartNew();
            var f = new Fit { P = P, N = N0, T = T };
            // the head's own points only (not the ears or the bottom of the neck)
            var sp = new List<Vector3>(); var sn = new List<Vector3>();
            for (int i = 0; i < P.Length; i++) if (Mathf.Abs(P[i].x) < 0.083f && P[i].y > -0.09f) { sp.Add(P[i]); sn.Add(N0[i]); }
            var pa = sp.ToArray(); var na = sn.ToArray();
            void Press(Part m, Func<Vector3, float> need)
            {
                for (int i = 0; i < m.v.Count; i++)
                {
                    var p = m.v[i]; float best = 9; int b = -1;
                    for (int k = 0; k < pa.Length; k++)
                    {
                        float dx = pa[k].x - p.x, dy = pa[k].y - p.y, dz = pa[k].z - p.z, d = dx * dx + dy * dy + dz * dz;
                        if (d < best) { best = d; b = k; }
                    }
                    if (b < 0) continue;
                    float h = Vector3.Dot(p - pa[b], na[b]) + need(p);
                    if (h > 0) m.v[i] = p - na[b] * h;
                }
                m.n = new List<Vector3>(Normals(m.v, m.v, m.t, m.n));
            }
            // 1.2.60 (user: the skull was smaller than the head in places): the cranium (top, back, sides; not the face bones) is also pulled
            // OUT to sit just under the skin; points facing inwards move with the nearest outward one, so the bone keeps its thickness
            void Grow(Part m, float gap)
            {
                var c = new Vector3(0, 0.13f, 0.01f); int nv = m.v.Count; var disp = new Vector3[nv]; var outer = new bool[nv];
                for (int i = 0; i < nv; i++)
                {
                    var p = m.v[i]; outer[i] = Vector3.Dot(m.n[i], p - c) > 0f;
                    float wy = Mathf.Clamp01((p.y - 0.06f) / 0.035f); if (!outer[i] || wy <= 0f) continue;
                    float best = 9; int b = -1;
                    for (int k = 0; k < pa.Length; k++) { float dx = pa[k].x - p.x, dy = pa[k].y - p.y, dz = pa[k].z - p.z, d = dx * dx + dy * dy + dz * dz; if (d < best) { best = d; b = k; } }
                    if (b < 0) continue;
                    float h = Vector3.Dot(p - pa[b], na[b]);   // < 0 = under the skin
                    if (h < -gap) disp[i] = na[b] * Mathf.Min(0.03f, -h - gap) * wy;
                }
                // inward-facing points: the move of the nearest outward point
                var ov = new List<int>(); for (int i = 0; i < nv; i++) if (outer[i]) ov.Add(i);
                System.Threading.Tasks.Parallel.For(0, nv, i =>
                {
                    if (outer[i]) return; var p = m.v[i]; float best = 9; int b = -1;
                    foreach (int k in ov) { float d = (m.v[k] - p).sqrMagnitude; if (d < best) { best = d; b = k; } }
                    if (b >= 0 && best < 0.02f * 0.02f) disp[i] = disp[b];
                });
                for (int i = 0; i < nv; i++) m.v[i] += disp[i];
            }
            f.Skull = InnerWall(skull.Copy()); Grow(f.Skull, 0.0055f); Press(f.Skull, p => 0.0055f);
            f.Brain = brain.Copy(); Grow(f.Brain, 0.013f); Press(f.Brain, p => 0.013f);
            f.Core = Core(P, T); Press(f.Core, p => p.y < 0.03f ? 0.011f : 0.005f);
            f.Ms = w.Elapsed.TotalMilliseconds;
            return f;
        }

        // a skull model in one piece: the triangles that look inwards get the inner wall's material
        static Part InnerWall(Part a)
        {
            if (a.t.Length < 2 || a.t[1].Count > 0) return a;
            var c = new Vector3(0, 0.13f, 0.01f); var o = new List<int>(); var i1 = a.t[1];
            for (int i = 0; i < a.t[0].Count; i += 3)
            {
                int x = a.t[0][i], y = a.t[0][i + 1], z = a.t[0][i + 2]; var m = (a.v[x] + a.v[y] + a.v[z]) / 3f;
                var l = m.y > 0.09f && Vector3.Dot(a.n[x] + a.n[y] + a.n[z], m - c) < 0f ? i1 : o; l.Add(x); l.Add(y); l.Add(z);
            }
            a.t[0] = o; return a;
        }

        // the flesh inside: the head's outline seen from its middle, smoothed, pulled in
        static Part Core(Vector3[] P, int[] T)
        {
            const int W = 56, Hh = 40;
            var ctr = new Vector3(0, 0.07f, 0f); var rad = new float[W, Hh + 1]; var dirs = new Vector3[W, Hh + 1];
            for (int y = 0; y <= Hh; y++)
                for (int x = 0; x < W; x++)
                {
                    float th = Mathf.PI * y / Hh, ph = 2 * Mathf.PI * x / W;
                    dirs[x, y] = new Vector3(Mathf.Sin(th) * Mathf.Sin(ph), Mathf.Cos(th), -Mathf.Sin(th) * Mathf.Cos(ph)); rad[x, y] = -1;
                }
            // every triangle only against the directions near it (the farthest surface counts)
            for (int i = 0; i < T.Length; i += 3)
            {
                Vector3 a = P[T[i]] - ctr, b = P[T[i + 1]] - ctr, c = P[T[i + 2]] - ctr, m = (a + b + c) / 3f;
                float ml = m.magnitude; if (ml < 0.02f || ml > 0.3f) continue;
                float ang = Mathf.Max(Vector3.Angle(m, a), Mathf.Max(Vector3.Angle(m, b), Vector3.Angle(m, c))) * Mathf.Deg2Rad + 0.02f;
                if (ang > 1.2f) continue;
                float thm = Mathf.Acos(Mathf.Clamp(m.y / ml, -1, 1)), phm = Mathf.Atan2(m.x, -m.z);
                int y0 = Mathf.Max(0, Mathf.FloorToInt((thm - ang) / Mathf.PI * Hh)), y1 = Mathf.Min(Hh, Mathf.CeilToInt((thm + ang) / Mathf.PI * Hh));
                // how many columns round it: all of them near the poles
                int wx = W / 2;
                if (thm - ang > 0.05f && thm + ang < Mathf.PI - 0.05f)
                {
                    float s = Mathf.Sin(ang) / Mathf.Max(1e-3f, Mathf.Sin(thm));
                    if (s < 1f) wx = Mathf.Min(W / 2, Mathf.CeilToInt(Mathf.Asin(s) / (2 * Mathf.PI) * W) + 1);
                }
                int xm = Mathf.RoundToInt(phm / (2 * Mathf.PI) * W);
                Vector3 e1 = b - a, e2 = c - a;
                for (int y = y0; y <= y1; y++)
                    for (int dx = -wx; dx <= wx; dx++)
                    {
                        int x = ((xm + dx) % W + W) % W; var d = dirs[x, y];
                        var q = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, q); if (Mathf.Abs(det) < 1e-12f) continue;
                        float u = -Vector3.Dot(a, q) / det; if (u < -0.001f || u > 1.001f) continue;
                        var r = Vector3.Cross(-a, e1); float v = Vector3.Dot(d, r) / det; if (v < -0.001f || u + v > 1.001f) continue;
                        float h = Vector3.Dot(e2, r) / det; if (h > rad[x, y]) rad[x, y] = h;
                    }
            }
            for (int y = 0; y <= Hh; y++)
                for (int x = 0; x < W; x++)
                {
                    var d = dirs[x, y]; float q = rad[x, y];
                    if (q > 0 && Mathf.Abs(d.x) > 0.01f) q = Mathf.Min(q, 0.079f / Mathf.Abs(d.x));
                    if (q > 0 && (ctr + d * q).y < -0.058f) q = -1;
                    rad[x, y] = q;
                }
            for (int x = 0; x < W; x++) if (rad[x, 0] < 0) rad[x, 0] = 0.13f;
            for (int y = 1; y <= Hh; y++) for (int x = 0; x < W; x++) if (rad[x, y] < 0) rad[x, y] = Mathf.Min(rad[x, y - 1], 0.135f);
            for (int it = 0; it < 5; it++)
            {
                var c = (float[,])rad.Clone();
                for (int y = 1; y < Hh; y++) for (int x = 0; x < W; x++) rad[x, y] = Mathf.Min(c[x, y], (c[(x + 1) % W, y] + c[(x + W - 1) % W, y] + c[x, y - 1] + c[x, y + 1]) / 4);
            }
            var o = new Part { t = new[] { new List<int>() } }; var l = o.t[0];
            for (int y = 0; y <= Hh; y++)
                for (int x = 0; x <= W; x++)
                {
                    var d = dirs[x % W, y]; float rr = rad[x % W, y], py = (ctr + d * rr).y;
                    float up = Mathf.SmoothStep(0, 1, (py - 0.085f) / 0.04f), low = Mathf.Clamp01((0.02f - py) / 0.04f);
                    var z = ctr + d * (rr - Mathf.Lerp(Mathf.Lerp(0.006f, 0.022f, low), 0.033f, up)); z.y = Mathf.Max(z.y, -0.02f);
                    o.v.Add(z); o.n.Add(d); o.uv.Add(new Vector2(x * 2f / W, y * 2f / Hh)); o.tan.Add(new Vector4(d.z, 0, -d.x, 1));
                    if (x < W && y < Hh) { int i = y * (W + 1) + x; l.AddRange(new[] { i, i + 1, i + W + 1, i + 1, i + W + 2, i + W + 1 }); }
                }
            float sg = 0;
            for (int i = 0; i < l.Count; i += 3) sg += Vector3.Dot(Vector3.Cross(o.v[l[i + 1]] - o.v[l[i]], o.v[l[i + 2]] - o.v[l[i]]), o.v[l[i]] - ctr);
            if (sg < 0) for (int i = 0; i < l.Count; i += 3) { var z = l[i]; l[i] = l[i + 1]; l[i + 1] = z; }
            return o;
        }

        // ---------------- the damage of one head so far ----------------
        public sealed class Damage { public Vector3[] Seeds; public bool[] Gone; public Hit[] Hits; public Look L; public int GoneCount; internal Vector3[] NS; internal bool[] NG;
            public bool Blow; public Vector3 BC, BA, Down; public float BCut, Share; public List<Piece> Flaps, Torn; internal Vector3[] TD, KD;
            public List<(Vector3 A, Vector3 B, float RA, float RB)> Tun = new List<(Vector3, Vector3, float, float)>(); }   // 1.2.69: the clean channels (entry, exit, their radii)   // 1.2.60: a blowout's gone volume (see Blowout)

        // 1.2.60: > 0 = inside the volume a blowout took (beyond a curved, ragged cut across the head on the way out); the neck stays
        // 1.2.62: > 0 = behind a torn off piece (seen from the head's middle): its brain / flesh goes with it, not left in the air
        static float TornF(Damage d, Vector3 p)
        {
            if (d.TD == null || d.TD.Length == 0) return -1f;
            var dr = (p - new Vector3(0, 0.11f, 0)).normalized; float t = -2, k = -2;
            foreach (var x in d.TD) t = Mathf.Max(t, Vector3.Dot(dr, x));
            foreach (var x in d.KD) k = Mathf.Max(k, Vector3.Dot(dr, x));
            return (t - k) * 0.12f;
        }
        public static float BowlY = 0.125f, BowlHold = 3.5f;   // 1.2.62: below BowlY (head space, eye level) the blowout dies off fast
        static float BlowF(Damage d, Vector3 p)
        {
            if (!d.Blow) return -1f;
            var q = p - d.BC; float al = Vector3.Dot(q, d.BA), perp = q.sqrMagnitude - al * al;
            float f = al - d.BCut - 1.4f * perp + 0.024f * Fb(p * 17) + 0.011f * Fb(p * 43) + 0.004f * Fb(p * 110);   // lumpy, no flat sawn faces
            if (p.y < 0.03f) f -= (0.03f - p.y) * 2.5f;   // fades out towards the neck (a hard stop there made stretched slivers)
            // 1.2.62 (user: keep more of the lower bowl if it does not completely explode): jaw, lower face and the skull's base hold
            if (BowlY > 0f && p.y < BowlY) f -= (BowlY - p.y) * BowlHold;
            return f;   // deepest in the middle of the exit, the rim stays longer
        }

        // first point of the skin along o + d*t, < 0 = none
        public static float Ray(Fit f, Vector3 o, Vector3 d)
        {
            float best = -1; var t = f.T; var P = f.P;
            for (int i = 0; i < t.Length; i += 3)
            {
                var a = P[t[i]]; var e1 = P[t[i + 1]] - a; var e2 = P[t[i + 2]] - a;
                var p = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, p); if (Mathf.Abs(det) < 1e-12f) continue;
                var s = o - a; float u = Vector3.Dot(s, p) / det; if (u < 0 || u > 1) continue;
                var q = Vector3.Cross(s, e1); float w = Vector3.Dot(d, q) / det; if (w < 0 || u + w > 1) continue;
                float h = Vector3.Dot(e2, q) / det; if (h > 0 && (best < 0 || h < best)) best = h;
            }
            return best;
        }

        // the raw hits laid on the skin, exits added
        public static Hit[] Expand(Fit f, IList<Hit> raw)
        {
            var o = new List<Hit>();
            foreach (var h0 in raw)
            {
                if (h0.Exit <= Request * 0.5f)   // 1.2.60 blowout request: laid on the skin, then the blowout itself
                {
                    var rd = h0.D.sqrMagnitude > 1e-6f ? h0.D.normalized : Vector3.forward; var rp = h0.P; float rt = Ray(f, rp - rd * 0.25f, rd);
                    if (rt > 0f && ((rp - rd * 0.25f + rd * rt) - rp).sqrMagnitude < 0.14f * 0.14f) rp = rp - rd * 0.25f + rd * rt;
                    o.AddRange(Blowout(f, rp, rd, h0.Bone, Mathf.Clamp(h0.Blood, 0.05f, 0.92f), (int)h0.Hole, new Vector3(h0.R, h0.Depth, h0.Sag)));
                    continue;
                }
                if (h0.Exit < 0f) { o.Add(h0); continue; }   // 1.2.60 blowout marker: not a place on the skin
                var h = h0; h.D = h.D.sqrMagnitude > 1e-6f ? h.D.normalized : Vector3.forward;
                var from = h.P - h.D * 0.25f; float t = Ray(f, from, h.D); bool on = t > 0f;
                if (on) { var q = from + h.D * t; if ((q - h.P).sqrMagnitude > 0.14f * 0.14f) on = false; else h.P = q; }
                if (!on)
                {
                    float b = 9; int bi = -1;
                    for (int i = 0; i < f.P.Length; i++) { float d = (f.P[i] - h.P).sqrMagnitude; if (d < b) { b = d; bi = i; } }
                    if (bi < 0 || b > 0.08f * 0.08f) continue;
                    h.P = f.P[bi];
                }
                if (h.Tunnel > 0f && on)
                {   // 1.2.69 (user: a clean tunnel with the new system): a small clean hole in, a bit bigger one out, a channel between (Tube)
                    var tf = h.P + h.D * 0.4f; float tt = Ray(f, tf, -h.D);
                    var tx = tf - h.D * tt;
                    if (tt > 0f && (tx - h.P).sqrMagnitude > 0.06f * 0.06f && tx.y > 0.0f)
                    {
                        float ri = Mathf.Clamp(h.Tunnel, 0.003f, 0.016f), ro = Mathf.Min(0.024f, ri * 1.55f);
                        o.Add(new Hit { P = h.P, D = h.D, Hole = ri, R = ri * 4f, Depth = 0.0015f, Blood = h.Blood, Tunnel = ri, To = tx });
                        o.Add(new Hit { P = tx, D = -h.D, Hole = ro, R = ro * 4.5f, Depth = -0.0018f, Blood = 0.85f, Out = true, Tunnel = ro, To = h.P });
                        continue;
                    }
                    h.Tunnel = 0f;   // grazing: an ordinary hit
                }
                o.Add(h);
                if (h.Exit <= 0f || !on) continue;
                var far = h.P + h.D * 0.4f; float te = Ray(f, far, -h.D); if (te <= 0f) continue;
                var e = far - h.D * te; if ((e - h.P).sqrMagnitude < 0.035f * 0.035f || e.y < 0.015f) continue;
                o.Add(new Hit { P = e, D = -h.D, Bone = h.Exit, Hole = Mathf.Min(0.02f, 0.35f * h.Exit), R = Mathf.Max(0.05f, h.Exit * 2f), Depth = 0.003f, Crater = h.Exit * 0.85f, Blood = 0.8f, Out = true });
            }
            return o.ToArray();
        }

        public static Vector3[] Seeds(Fit f, float gap, int seed)
        {
            var o = new List<Vector3>(); var rnd = new System.Random(seed); int nv = f.P.Length; var idx = new int[nv];
            for (int i = 0; i < nv; i++) idx[i] = i;
            for (int i = nv - 1; i > 0; i--) { int j = rnd.Next(i + 1); var q = idx[i]; idx[i] = idx[j]; idx[j] = q; }
            foreach (var i in idx)
            {
                var p = f.P[i] - f.N[i] * 0.008f; if (p.y < -0.08f) continue;
                bool ok = true; foreach (var s in o) if ((s - p).sqrMagnitude < gap * gap) { ok = false; break; }
                if (ok) o.Add(p);
            }
            return o.ToArray();
        }

        public static Damage LastDamage;   // PREVIEW convenience (not thread safe): the last Break
        public static Damage Break(Vector3[] seeds, Hit[] hits, Look l)
        {
            int ns = seeds.Length; var d = new Damage { Seeds = seeds, Hits = hits, L = l, Gone = new bool[ns] }; var g = d.Gone;
            int most = 0, n = 0; foreach (var s in seeds) if (s.y > 0.005f) most++;
            most = Mathf.RoundToInt(most * l.Most);
            foreach (var h in hits) if (h.Exit < 0f) { d.Blow = true; d.BC = h.P; d.BA = h.D.normalized; d.BCut = -h.Exit - 1f; d.Share = h.Blood; d.Down = h.Down; }
            if (d.Blow) { int all = 0; foreach (var s in seeds) if (s.y > 0.005f) all++; most = Mathf.RoundToInt(all * Mathf.Min(0.92f, d.Share + 0.05f)); }   // a blowout: its own share, not 'most of a head'
            if (d.Blow)
            {   // every plate in the blown volume goes (not capped), the rest of the hits as before
                for (int i = 0; i < ns; i++) if (seeds[i].y > 0.005f && BlowF(d, seeds[i]) > 0f) { g[i] = true; n++; }
                most = Mathf.Max(most, n);
            }
            var near = new List<(float d, int i)>();
            // 1.2.62 (user: chip away what a blowout left): hits after the blowout (after its marker) take bone up to 'most of a head
            // that can go' or the blowout's share, whichever is more, and are not held to the blown volume
            int all2 = 0; foreach (var s in seeds) if (s.y > 0.005f) all2++;
            int later = Mathf.Max(most, Mathf.RoundToInt(all2 * Mathf.Min(0.92f, Mathf.Max(l.Most, d.Share + 0.05f) + 0.25f)));
            bool after = false;
            foreach (var h in hits)
            {
                if (h.Exit < 0f) { after = true; continue; }
                if (after && BowlY > 0f) most = later;
                near.Clear();
                for (int i = 0; i < ns; i++)
                {
                    if (g[i] || seeds[i].y < 0.005f) continue;
                    if (d.Blow && !after && h.Out && BowlY > 0f && BlowF(d, seeds[i]) < -0.02f) continue;   // 1.2.62: the exit cone only breaks round the blown part (the bowl stays)
                    float q = Vector3.Distance(seeds[i], h.P), r = h.Bone * (0.85f + 0.3f * H(i, 3, 7));
                    if (q < r) near.Add((q, i));
                }
                near.Sort((a, b) => a.d.CompareTo(b.d));
                foreach (var x in near) { if (n >= most) break; g[x.i] = true; n++; }
            }
            // plates left alone between holes fall too (thin strips of face hung in the air there)
            float rr = l.Plate * 1.95f; rr *= rr;
            for (int pass = 0; n > 2 && pass < 2; pass++)
            {
                var fall = new List<int>(); var away = new List<Vector3>();
                for (int i = 0; i < ns; i++)
                {
                    if (g[i] || seeds[i].y < 0.01f) continue;
                    if (d.Blow && BlowF(d, seeds[i]) < -0.006f) continue;   // 1.2.60: what a blowout leaves stays (no strips eaten away ring by ring)
                    int all = 0, off = 0; bool across = false; away.Clear();
                    for (int j = 0; j < ns; j++)
                    {
                        if (j == i) continue;
                        var q = seeds[j] - seeds[i]; if (q.sqrMagnitude > rr) continue;
                        all++; if (!g[j]) continue;
                        off++; q.Normalize(); foreach (var a in away) if (Vector3.Dot(a, q) < -0.72f) across = true;
                        away.Add(q);
                    }
                    if (all > 0 && (off >= 0.62f * all || pass == 0 && across && off >= 0.34f * all)) fall.Add(i);
                }
                if (fall.Count == 0) break;
                foreach (var i in fall) { if (n >= most) break; g[i] = true; n++; }
            }
            // 1.2.60: what a blowout left weakly held tears off (gone here, thrown by the game side) or hangs (swung in Skin / All)
            if (d.Blow && d.Down.sqrMagnitude > 0.25f)
            {
                var pcs = Pieces(d, l, d.Down.normalized); d.Flaps = new List<Piece>(); d.Torn = new List<Piece>();
                var td = new List<Vector3>(); var c0 = new Vector3(0, 0.11f, 0);
                foreach (var pc in pcs) if (pc.Flap) d.Flaps.Add(pc); else { d.Torn.Add(pc); foreach (int i in pc.Plates) { if (!g[i]) { g[i] = true; n++; } td.Add((seeds[i] - c0).normalized); } }
                if (td.Count > 0) { var kd = new List<Vector3>(); for (int i = 0; i < ns; i++) if (!g[i]) kd.Add((seeds[i] - c0).normalized); d.TD = td.ToArray(); d.KD = kd.ToArray(); }
            }
            d.GoneCount = n;
            foreach (var h in hits) if (h.Tunnel > 0f && !h.Out && h.To != Vector3.zero) { float ro = h.Tunnel * 1.55f; foreach (var x in hits) if (x.Out && x.Tunnel > 0f && (x.P - h.To).sqrMagnitude < 1e-8f) ro = x.Tunnel; d.Tun.Add((h.P, h.To, h.Tunnel, ro)); }
            // only the plates near a hit can be the nearest one where it matters
            var ns2 = new List<Vector3>(); var ng = new List<bool>();
            for (int i = 0; i < ns; i++) if (d.Blow) { ns2.Add(seeds[i]); ng.Add(g[i]); } else foreach (var h in hits) { float q = h.Bone * 1.2f + h.Hole * 2f + 0.035f + 0.05f; if ((seeds[i] - h.P).sqrMagnitude < q * q) { ns2.Add(seeds[i]); ng.Add(g[i]); break; } }
            d.NS = ns2.ToArray(); d.NG = ng.ToArray();
            LastDamage = d;
            return d;
        }

        // > 0 = shot away: the broken plates and the bullet holes
        static float Field(Damage d, Vector3 p) => Field0(d, p);   // 1.2.60: a blowout's skin and bone break along the plates too (its smooth cut made flat, sawn edges)
        static float Field0(Damage d, Vector3 p)
        {
            bool close = d.Blow;
            if (!close) foreach (var h in d.Hits) { float r = h.Bone * 1.2f + h.Hole * 2f + 0.035f; if ((p - h.P).sqrMagnitude < r * r) { close = true; break; } }
            if (!close) return -1f;
            float f = -1f;
            if (d.GoneCount > 0)
            {
                float k = 9, g = 9; var s = d.NS; var gone = d.NG;
                for (int i = 0; i < s.Length; i++)
                {
                    float dx = s[i].x - p.x, dy = s[i].y - p.y, dz = s[i].z - p.z, q = dx * dx + dy * dy + dz * dz;
                    if (gone[i]) { if (q < g) g = q; } else if (q < k) k = q;
                }
                f = Mathf.Sqrt(k) - Mathf.Sqrt(g);
            }
            foreach (var h in d.Hits) { float q = Vector3.Distance(p, h.P); if (q < h.Hole * 1.6f + 0.02f) f = Mathf.Max(f, h.Hole * (1 + 0.5f * Fb(p * 140)) - q); }
            return f;
        }
        static float SkinField(Damage d, Vector3 p, float more)
        {
            float f = Field(d, p); if (f <= -0.5f) return -1f;
            float e = d.L.SkinExtra;
            if (d.GoneCount > 0) f += e + e * Fb(p * 130) + e * 0.9f * Fb(p * 45) + more;
            foreach (var h in d.Hits) { float q = Vector3.Distance(p, h.P); if (q < h.Hole + 0.012f) f = Mathf.Max(f, h.Hole + 0.003f * Fb(p * 200) - q); }
            float g = Gate(p); return g >= 1f ? f : f - (1f - g) * 0.06f;
        }
        static Vector3 Push(Damage d, Vector3 p)
        {
            var o = Vector3.zero;
            foreach (var h in d.Hits)
            {
                float w = 1 - Vector3.Distance(p, h.P) / h.R; if (w <= 0) continue;
                w = w * w * (3 - 2 * w);
                o += h.D * h.Depth * w * (1 + 0.35f * Fb(p * 45)) + Vector3.down * h.Sag * w
                    + new Vector3(Fb(p * 38 + Vector3.one * 7), Fb(p * 38 + Vector3.one * 17), Fb(p * 38 + Vector3.one * 29)) * Mathf.Abs(h.Depth) * 0.22f * w;
            }
            float m = o.magnitude; if (m > 0.05f) o *= (0.05f + 0.3f * (m - 0.05f)) / m;   // many hits on one spot: no head turned inside out
            return o * Gate(p);
        }
        static Vector3 Crater(Damage d, Vector3 p, float k)
        {
            var p0 = p; float most = d.L != null ? d.L.MaxDig : 0f; if (d.Blow && most <= 0f) most = BowlY > 0f ? 0.016f : 0.035f;   // 1.2.60; 1.2.62 (user: clipping parts): less in the new blowouts
            foreach (var h in d.Hits)
            {
                if (h.Crater <= 0) continue;
                var c = h.P + h.D * h.Crater * 0.15f; float r = h.Crater * k; var q = p - c; if (q.sqrMagnitude > r * r * 1.6f) continue;
                r *= 1 + 0.22f * Fb(p * 60); float al = Vector3.Dot(q, h.D); float s = (q - h.D * al).sqrMagnitude; if (s >= r * r) continue;
                float far = Mathf.Sqrt(r * r - s); if (al < far) p += h.D * (far - al) * (1 + 0.1f * Fb(p * 170));
            }
            if (most > 0f) { var m = p - p0; float l = m.magnitude; if (l > most) p = p0 + m * (most / l); }
            return p;
        }

        // RefineCore asks every point once, in order, then ClipCore asks them again in the same order: worked out once
        sealed class Once
        {
            public readonly List<float> V = new List<float>(); readonly Func<Vector3, float> f; int i;
            public Once(Func<Vector3, float> f) { this.f = f; }
            public float Band(Vector3 p) { float x = f(p); V.Add(x); return Mathf.Abs(x) * 0.5f; }
            public float Sd(Vector3 p) => i < V.Count ? -V[i++] : -f(p);
        }

        // ---------------- the skin ----------------
        // what one skin of the head becomes (all worked out here, GoreMesh.Write hands it to Unity)
        public sealed class SkinOut { internal GoreMesh.Chan C; internal GoreMesh.Prep Pr; public List<int>[] T; public int Cut, Verts, Islands; }

        public static SkinOut Skin(GoreMesh.SkinBase b, Damage d, bool hair, Inner over)
        {
            int n0 = b.P.Length, subs = b.Tris.Length; var P = new List<Vector3>(b.P); var T = new List<int>[subs];
            for (int s = 0; s < subs; s++) T[s] = new List<int>(b.Tris[s]);
            var from = new List<(int a, int b, float t)>(); float more = hair ? 0.003f : 0f;
            var once = new Once(p => SkinField(d, p, more));
            GoreMesh.RefineCore(P, T, from, once.Band, hair ? 0.009f : 0.0042f, 4, 9000);
            int clip0 = P.Count;
            int cut = GoreMesh.ClipCore(P, T, from, once.Sd, -1f, Vector3.zero);
            var o = new SkinOut { T = T, Cut = cut };
            o.Islands = cut > 0 ? Islands(b, P, T, from) : 0;
            var c = GoreMesh.Clone(b.C, from.Count); o.Pr = GoreMesh.Blend(c, n0, from); o.C = c; int nv = P.Count; o.Verts = nv;
            var used = new bool[nv]; foreach (var t in T) foreach (int i in t) used[i] = true;
            var D = new List<Vector3>(nv); var ff = new float[nv]; var mv = new bool[nv]; bool any = false; var cn = new Vector3[nv];
            for (int i = 0; i < nv; i++)
            {
                var p = P[i]; cn[i] = c.hasN ? b.ToHead.MultiplyVector(c.nrm[i]).normalized : Vector3.up;
                if (!used[i]) { D.Add(p); ff[i] = -1; continue; }
                ff[i] = i >= clip0 ? 0f : Mathf.Min(0f, once.V[i]);
                var q = Push(d, p);
                if (!hair && ff[i] > -0.014f)
                {
                    float cu = Mathf.Clamp01(1 + ff[i] / 0.014f) * Mathf.Clamp01(0.55f + Fb(p * 55));
                    q += (cn[i] * 0.004f + Vector3.down * 0.004f) * cu * cu;
                }
                D.Add(p + q); if (q.sqrMagnitude > 1e-12f) { mv[i] = true; any = true; }
            }
            if (d.Flaps != null && d.Flaps.Count > 0 && Hang(d, D, T, used, mv)) any = true;   // 1.2.60
            Vector3[] nn = null;
            if (any && c.hasN)
            {
                // the game's own normals, turned by as much as the surface turned
                var g0 = Normals(P, P, T, null); var g1 = Normals(D, P, T, null); nn = new Vector3[nv];
                for (int i = 0; i < nv; i++)
                {
                    nn[i] = cn[i]; if (!used[i] || (g1[i] - g0[i]).sqrMagnitude < 1e-6f) continue;
                    nn[i] = (Quaternion.FromToRotation(g0[i], g1[i]) * cn[i]).normalized;
                    c.nrm[i] = b.FromHead.MultiplyVector(nn[i]).normalized;
                }
            }
            for (int i = 0; i < nv; i++) if (mv[i]) c.pos[i] += b.FromHead.MultiplyVector(D[i] - P[i]);
            if (over == null || hair) return o;

            // the wet layer over the skin near the wounds: patchy blood, raw flesh at the torn edge, the skin's thickness
            var map = new int[nv]; var bl = new float[nv]; var raw = new float[nv];
            for (int i = 0; i < nv; i++)
            {
                map[i] = -1; if (!used[i]) continue;
                var p = P[i]; float x = Mathf.Clamp01(1 + ff[i] / 0.016f) * 0.62f; raw[i] = Mathf.Clamp01(1 + ff[i] / 0.005f);
                foreach (var h in d.Hits)
                {
                    float q = Vector3.Distance(p, h.P); x = Mathf.Max(x, h.Blood * Mathf.Clamp01(1.1f - q / (h.R * 1.3f)) * 0.62f);
                    var hz = p - h.P; if (hz.y >= 0) continue;
                    float dn = -hz.y; hz.y = 0;   // runs down from the wound
                    x = Mathf.Max(x, h.Blood * 0.60f * Mathf.Clamp01(1.25f - hz.magnitude / (h.R * 0.75f)) * Mathf.Clamp01(1.3f - dn / 0.16f));
                }
                bl[i] = Mathf.Clamp(x * d.L.Blood, 0f, 0.9f) * Mathf.Clamp01((p.y + 0.015f) / 0.03f);
            }
            var N1 = nn ?? cn; var tn = new Vector4(1, 0, 0, 1);
            int Put(int i) => map[i] >= 0 ? map[i] : map[i] = over.Add(D[i] + N1[i] * 0.0005f, N1[i], Vector2.zero, tn, P[i], new Color(bl[i], raw[i], 0, 1));
            var ot = over.T[0];
            foreach (var t in T)
                for (int i = 0; i < t.Count; i += 3)
                {
                    int x = t[i], y = t[i + 1], z = t[i + 2];
                    if (Mathf.Max(bl[x], Mathf.Max(bl[y], bl[z])) < 0.12f && Mathf.Max(raw[x], Mathf.Max(raw[y], raw[z])) <= 0f) continue;
                    ot.Add(Put(x)); ot.Add(Put(y)); ot.Add(Put(z));
                }
            foreach (var t in T)
                for (int i = 0; i < t.Count; i += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int x = t[i + k], y = t[i + (k + 1) % 3]; if (x < clip0 || y < clip0) continue;
                        float tx = 0.0035f * (1 + 0.4f * Fb(P[x] * 90)), ty = 0.0035f * (1 + 0.4f * Fb(P[y] * 90));
                        var sn = Vector3.Cross(D[x] - D[y], N1[x]).normalized; var co = new Color(0.25f, 1, 0, 1); var ci = new Color(0.8f, 1, 0, 1);
                        int a = over.Add(D[x] + N1[x] * 0.0005f, sn, Vector2.zero, tn, P[x], co); over.Add(D[y] + N1[y] * 0.0005f, sn, Vector2.zero, tn, P[y], co);
                        over.Add(D[x] - N1[x] * tx, sn, Vector2.zero, tn, P[x] - N1[x] * tx, ci); over.Add(D[y] - N1[y] * ty, sn, Vector2.zero, tn, P[y] - N1[y] * ty, ci);
                        ot.Add(a); ot.Add(a + 2); ot.Add(a + 1); ot.Add(a + 1); ot.Add(a + 2); ot.Add(a + 3);
                    }
            return o;
        }

        // bits of skin cut loose from the rest (and what is left of an eye / tooth that was mostly shot away) go
        static int Islands(GoreMesh.SkinBase b, List<Vector3> P, List<int>[] T, List<(int a, int b, float t)> from)
        {
            int n0 = b.P.Length, nv = P.Count;
            if (b.Comp == null) { var bc = Comps(b.P, n0, b.Tris); b.CompArea = Areas(b.P, b.Tris, bc); b.Comp = bc; }
            var org = new int[nv];
            for (int i = 0; i < n0; i++) org[i] = i;
            for (int i = n0; i < nv; i++) org[i] = org[from[i - n0].a];
            var co = Comps(P, nv, T); var ar = Areas(P, T, co);
            float main = 0; foreach (var x in b.CompArea.Values) main = Mathf.Max(main, x);
            var of = new Dictionary<int, int>(); var big = new Dictionary<int, float>();
            foreach (var t in T) for (int i = 0; i < t.Count; i += 3) of[co[t[i]]] = b.Comp[org[t[i]]];
            foreach (var kv in ar) if (of.TryGetValue(kv.Key, out int q)) { big.TryGetValue(q, out var m); big[q] = Mathf.Max(m, kv.Value); }
            var drop = new HashSet<int>();
            foreach (var kv in ar)
            {
                if (!of.TryGetValue(kv.Key, out int q)) continue;
                float was = b.CompArea.TryGetValue(q, out var wa) ? wa : 0f;
                if (kv.Value < 0.3f * big[q] || was < 0.3f * main && kv.Value < 0.55f * was) drop.Add(kv.Key);
            }
            if (drop.Count == 0) return 0;
            for (int s = 0; s < T.Length; s++)
            {
                var t = T[s]; var k = new List<int>(t.Count);
                for (int i = 0; i < t.Count; i += 3) if (!drop.Contains(co[t[i]])) { k.Add(t[i]); k.Add(t[i + 1]); k.Add(t[i + 2]); }
                T[s] = k;
            }
            return drop.Count;
        }
        static int[] Comps(IList<Vector3> P, int nv, List<int>[] T)
        {
            var up = new int[nv]; for (int i = 0; i < nv; i++) up[i] = i;
            int F(int i) { while (up[i] != i) { up[i] = up[up[i]]; i = up[i]; } return i; }
            var first = new Dictionary<Vector3Int, int>(nv);
            for (int i = 0; i < nv; i++) { var k = Key(P[i]); if (first.TryGetValue(k, out int j)) up[F(i)] = F(j); else first[k] = i; }
            foreach (var t in T) for (int i = 0; i < t.Count; i += 3) { up[F(t[i + 1])] = F(t[i]); up[F(t[i + 2])] = F(t[i]); }
            var o = new int[nv]; for (int i = 0; i < nv; i++) o[i] = F(i);
            return o;
        }
        static Dictionary<int, float> Areas(IList<Vector3> P, List<int>[] T, int[] co)
        {
            var o = new Dictionary<int, float>();
            foreach (var t in T)
                for (int i = 0; i < t.Count; i += 3)
                {
                    float a = Vector3.Cross(P[t[i + 1]] - P[t[i]], P[t[i + 2]] - P[t[i]]).magnitude; int c = co[t[i]];
                    o.TryGetValue(c, out var q); o[c] = q + a;
                }
            return o;
        }

        // ---------------- what is under it ----------------
        // one mesh: 0 the wet layer on the skin, 1 skull outside, 2 skull inside, 3 broken bone, 4 brain, 5 flesh
        public sealed class Inner
        {
            public const int Subs = 6;
            public List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(), Rest = new List<Vector3>(); public List<Vector2> UV = new List<Vector2>();
            public List<Vector4> Tan = new List<Vector4>(); public List<Color> Col = new List<Color>(); public List<int>[] T = new List<int>[Subs];
            public Inner() { for (int i = 0; i < Subs; i++) T[i] = new List<int>(); }
            internal int Add(Vector3 v, Vector3 n, Vector2 uv, Vector4 tan, Vector3 rest, Color c) { V.Add(v); N.Add(n); UV.Add(uv); Tan.Add(tan); Rest.Add(rest); Col.Add(c); return V.Count - 1; }
            internal void Add(Part a, params int[] into)
            {
                var map = new int[a.v.Count]; for (int i = 0; i < map.Length; i++) map[i] = -1;
                for (int s = 0; s < a.t.Length; s++)
                {
                    var o = T[into[Mathf.Min(s, into.Length - 1)]];
                    foreach (int i in a.t[s]) { if (map[i] < 0) map[i] = Add(a.v[i], a.n[i], a.uv[i], a.tan[i], a.v[i], Color.clear); o.Add(map[i]); }
                }
            }
            // main thread
            public void Fill(Mesh m)
            {
                m.Clear(); m.indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                m.SetVertices(V); m.SetNormals(N); m.SetTangents(Tan); m.SetUVs(0, UV); m.SetUVs(1, Rest); m.SetColors(Col);
                m.subMeshCount = Subs; for (int i = 0; i < Subs; i++) m.SetTriangles(T[i], i, false);
                m.RecalculateBounds();
            }
        }

        // the part with f > 0 cut away; the new rim gets a wall 'thick' deep (its own part: flat normals)
        static Part CutPart(Part a, Func<Vector3, float> f, float edge, float thick, out Part wall)
        {
            var o = a.Copy(); var from = new List<(int a, int b, float t)>();
            var once = new Once(f);
            GoreMesh.RefineCore(o.v, o.t, from, once.Band, edge, 3, 12000); int c0 = o.v.Count;
            int cut = GoreMesh.ClipCore(o.v, o.t, from, once.Sd, -1f, Vector3.zero); o.Blend(from);
            var wp = wall = new Part { t = new[] { new List<int>() } }; if (cut == 0) return o;
            var wt = wp.t[0];
            foreach (var t in o.t)
                for (int i = 0; i < t.Count; i += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int x = t[i + k], y = t[i + (k + 1) % 3]; if (x < c0 || y < c0) continue;
                        int b = wp.v.Count; var n = Vector3.Cross(o.v[x] - o.v[y], o.n[x]).normalized; if (n == Vector3.zero) n = o.n[x];
                        void W(int j, float down) { wp.v.Add(o.v[j] - o.n[j] * down); wp.n.Add(n); wp.uv.Add(o.uv[j]); wp.tan.Add(o.tan[j]); }
                        W(x, 0); W(y, 0); W(x, thick * (1 + 0.4f * Fb(o.v[x] * 90))); W(y, thick * (1 + 0.4f * Fb(o.v[y] * 90)));
                        wt.Add(b); wt.Add(b + 2); wt.Add(b + 1); wt.Add(b + 1); wt.Add(b + 2); wt.Add(b + 3);
                    }
            return o;
        }

        // the skin with its wet layer and everything under it, worked out side by side
        public static void All(Fit fit, Damage d, GoreMesh.SkinBase main, out SkinOut skin, out Inner inner)
        {
            var pm = new double[4]; void Tm(int i, Action run) { var w = System.Diagnostics.Stopwatch.StartNew(); run(); pm[i] = w.Elapsed.TotalMilliseconds; }
            SkinOut so = null; var a = new[] { new Inner(), new Inner(), new Inner(), new Inner() };
            System.Threading.Tasks.Parallel.Invoke(() => Tm(0, () => { if (main != null) so = Skin(main, d, false, a[0]); }), () => Tm(1, () => Bones(fit, d, a[1])),
                () => Tm(2, () => Soft(fit.Brain, d, 0.7f, 1f, false, a[2], 4)), () => Tm(3, () => Soft(fit.Core, d, 0.85f, 0.75f, true, a[3], 5)));
            Prof = $"skin {pm[0]:0} bone {pm[1]:0} brain {pm[2]:0} flesh {pm[3]:0} ms";
            var o = a[0];
            for (int i = 1; i < a.Length; i++)
            {
                int b = o.V.Count; o.V.AddRange(a[i].V); o.N.AddRange(a[i].N); o.Rest.AddRange(a[i].Rest); o.UV.AddRange(a[i].UV); o.Tan.AddRange(a[i].Tan); o.Col.AddRange(a[i].Col);
                for (int s = 0; s < Inner.Subs; s++) foreach (int x in a[i].T[s]) o.T[s].Add(b + x);
            }
            if (d.Flaps != null && d.Flaps.Count > 0)
            {   // the wet layer (a[0]) was made from the hung skin already
                var used = new bool[o.V.Count]; var sub = new List<int>[Inner.Subs - 1];
                for (int q = 1; q < Inner.Subs; q++) { sub[q - 1] = o.T[q]; foreach (int x in o.T[q]) used[x] = true; }
                for (int i = 0; i < a[0].V.Count && i < used.Length; i++) used[i] = false;
                Hang(d, o.V, sub, used, null, o.N);
                for (int q = 1; q < Inner.Subs; q++) o.T[q] = sub[q - 1];
            }
            if (d.Tun.Count > 0 && !TubeOff) Tube(fit, d, o);   // 1.2.69
            skin = so; inner = o;
        }

        // 1.2.69: > 0 = inside a clean channel (k: its radius times this, plus 'more')
        static float TunF(Damage d, Vector3 p, float k, float more)
        {
            float f = -1f;
            foreach (var u in d.Tun)
            {
                var ab = u.B - u.A; float l2 = ab.sqrMagnitude; if (l2 < 1e-8f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(p - u.A, ab) / l2); float r = Mathf.Lerp(u.RA, u.RB, t * t) * k + more;
                f = Mathf.Max(f, r - Vector3.Distance(p, u.A + ab * t));
            }
            return f;
        }
        static bool Opened(Damage d, Vector3 c)
        {
            if (d.Blow && (BlowF(d, c) > -0.01f || TornF(d, c) > -0.01f)) return true;
            if (d.GoneCount > 0)   // near broken plates the skin and bone are open round it
                for (int i = 0; i < d.Seeds.Length; i++) if (d.Gone[i] && (d.Seeds[i] - c).sqrMagnitude < 0.03f * 0.03f) return true;
            foreach (var h in d.Hits) { if (h.Tunnel > 0f || h.Exit < 0f) continue; float r = Mathf.Max(h.Crater * 1.4f, h.Bone * 0.9f); if ((c - h.P).sqrMagnitude < r * r) return true; }
            return false;
        }
        // 1.2.69: the channel's wall, facing in: torn bone at both ends, brain (inside the brain) or flesh between
        static void Tube(Fit fit, Damage d, Inner o)
        {
            Vector3 bmin = Vector3.one * 9, bmax = -Vector3.one * 9; foreach (var v in fit.Brain.v) { bmin = Vector3.Min(bmin, v); bmax = Vector3.Max(bmax, v); }
            Vector3 bc = (bmin + bmax) * 0.5f, be = (bmax - bmin) * 0.5f * 0.92f;
            bool InBrain(Vector3 p) { var q = p - bc; return be.x > 0 && (q.x * q.x / (be.x * be.x) + q.y * q.y / (be.y * be.y) + q.z * q.z / (be.z * be.z)) < 1f; }
            const int sides = 14;
            foreach (var u in d.Tun)
            {
                var ab = u.B - u.A; float len = ab.magnitude; if (len < 0.02f) continue; var ax = ab / len;
                var s0 = Vector3.Cross(ax, Mathf.Abs(ax.y) < 0.9f ? Vector3.up : Vector3.right).normalized; var s1 = Vector3.Cross(ax, s0);
                float from = 0.0022f, to = len - 0.0022f; int rings = Mathf.Max(4, Mathf.CeilToInt((to - from) / 0.0035f));
                int[] subOf = new int[rings + 1]; int b0 = o.V.Count;
                for (int k = 0; k <= rings; k++)
                {
                    float t = Mathf.Lerp(from, to, k / (float)rings), tn = t / len; var c = u.A + ax * t;
                    float bone = Mathf.Min(t, len - t);
                    subOf[k] = bone < 0.009f ? 3 : InBrain(c) ? 4 : 5;
                    if (Opened(d, c)) subOf[k] = -1;   // other damage opened the head here: no pipe standing in the open
                    var wob = (s0 * Fb(c * 60 + Vector3.one * 3) + s1 * Fb(c * 60 + Vector3.one * 11)) * 0.0008f;   // a channel is never ruler straight
                    float r0 = Mathf.Lerp(u.RA, u.RB, tn * tn) * 0.9f;
                    for (int j = 0; j <= sides; j++)
                    {
                        float a = j / (float)sides * Mathf.PI * 2f; var rd = s0 * Mathf.Cos(a) + s1 * Mathf.Sin(a);
                        var pn = c + rd * r0; float r = r0 * (1 + 0.22f * Fb(pn * 160) + 0.12f * Fb(pn * 55));
                        var p = c + wob + rd * r;
                        float bl = subOf[k] == 3 ? 1f : 0.85f;
                        o.Add(p, -rd, new Vector2(j / (float)sides, t * 12f), new Vector4(ax.x, ax.y, ax.z, 1), p, new Color(bl, 1, 0, 1));
                    }
                }
                for (int k = 0; k < rings; k++)
                {
                    if (subOf[k] < 0 || subOf[k + 1] < 0) continue;
                    var tl = o.T[Mathf.Max(subOf[k], subOf[k + 1]) == 3 ? 3 : subOf[k]];
                    for (int j = 0; j < sides; j++)
                    {
                        int a = b0 + k * (sides + 1) + j, b = a + 1, c = a + sides + 1, e = c + 1;
                        // the side seen from inside the channel is the front
                        bool flip = Vector3.Dot(Vector3.Cross(o.V[b] - o.V[a], o.V[c] - o.V[a]), o.N[a]) < 0f;
                        if (!flip) { tl.Add(a); tl.Add(b); tl.Add(c); tl.Add(b); tl.Add(e); tl.Add(c); }
                        else { tl.Add(a); tl.Add(c); tl.Add(b); tl.Add(b); tl.Add(c); tl.Add(e); }
                    }
                }
            }
        }
        // 1.2.60: the points on a flap swung down round its strip; triangles torn wide by it go
        static bool Hang(Damage d, List<Vector3> V, List<int>[] T, bool[] used, bool[] mv, List<Vector3> N = null)
        {
            var own = PieceOf(d, d.Flaps, V); var before = new Vector3[V.Count]; bool any = false;
            for (int i = 0; i < V.Count; i++)
            {
                before[i] = V[i]; if (!used[i] || own[i] < 0) continue;
                var pc = d.Flaps[own[i]]; var v = pc.Centre - pc.Hinge; float vl = v.magnitude; if (vl < 1e-4f) continue;
                var rot = Quaternion.AngleAxis(pc.Angle * Smooth(-0.004f, 0.022f, Vector3.Dot(V[i] - pc.Hinge, v / vl)), pc.Axis);
                V[i] = pc.Hinge + rot * (V[i] - pc.Hinge); if (N != null) N[i] = rot * N[i];
                if (mv != null) mv[i] = true; any = true;
            }
            if (!any) return false;
            for (int s = 0; s < T.Length; s++)
            {
                var t = T[s]; var k = new List<int>(t.Count);
                for (int i = 0; i < t.Count; i += 3) if (!Torn(before, V, t[i], t[i + 1], t[i + 2])) { k.Add(t[i]); k.Add(t[i + 1]); k.Add(t[i + 2]); }
                T[s] = k;
            }
            return true;
        }

        public static bool TubeOff;   // PREVIEW: the channel without its lining
        public static string Prof = "";   // the last head's times, for the log

        static void Bones(Fit fit, Damage d, Inner o)
        {
            var sk = CutPart(fit.Skull, p => { float f = Field(d, p); if (f <= -0.5f) return -1f; if (d.Blow) f -= 0.012f + 0.013f * Fb(p * 23) + 0.004f * Fb(p * 70); return f + 0.0012f * Fb(p * 260); }, 0.005f, 0.005f, out var wall);   // 1.2.60: a blowout's bone breaks less far than the scalp: a ragged shelf of skull past the torn skin
            for (int i = 0; i < sk.v.Count; i++) sk.v[i] += Push(d, sk.v[i]);
            sk.n = new List<Vector3>(Normals(sk.v, sk.v, sk.t, sk.n));
            for (int i = 0; i < wall.v.Count; i++) wall.v[i] += Push(d, wall.v[i]);
            o.Add(sk, 1, 2, 3); o.Add(wall, 3);
            // some broken plates stay, loose and tilted
            var bits = new (Part pl, Part pw)[d.Seeds.Length];
            System.Threading.Tasks.Parallel.For(0, d.Seeds.Length, g => { if (d.Gone[g] && H(g, 11, 5) <= d.L.Loose) bits[g] = Plate(fit, d, g); });
            foreach (var x in bits) if (x.pl != null) { o.Add(x.pl, 1, 2, 3); o.Add(x.pw, 3); }
        }

        static (Part, Part) Plate(Fit fit, Damage d, int g)
        {
            var sd = d.Seeds[g];
            if (d.Blow) { float bf = BlowF(d, sd); if (bf > 0.03f || TornF(d, sd) > 0f) return (null, null); }   // 1.2.62: none where a piece tore off (it flew)   // 1.2.60: no loose plate deep where the head is gone; near the rim cracked bone hangs on
            foreach (var h in d.Hits) { float r = h.Hole + 0.012f; if ((h.P - sd).sqrMagnitude < r * r) return (null, null); }
            var nb = new List<Vector3>(); for (int j = 0; j < d.Seeds.Length; j++) if (j != g && (d.Seeds[j] - sd).sqrMagnitude < 0.075f * 0.075f) nb.Add(d.Seeds[j]);
            var bit = Near(fit.Skull, sd, 0.036f); if (bit == null) return (null, null);
            var pl = CutPart(bit, p =>
            {
                float a = (p - sd).magnitude, q = 9; if (a > 0.034f) return 1f;
                foreach (var s in nb) q = Mathf.Min(q, (s - p).sqrMagnitude);
                return a - Mathf.Sqrt(q) + 0.002f;
            }, 0.006f, 0.005f, out var pw);
            int left = 0; foreach (var t in pl.t) left += t.Count;
            if (left < 9) return (null, null);
            var ax = new Vector3(H(g, 1, 1) - 0.5f, H(g, 2, 1) - 0.5f, H(g, 3, 1) - 0.5f).normalized;
            // 1.2.62 (user: clipping parts): in a blowout a loose plate tilts less and sits a bit further in (25-65 degrees about its middle
            // stuck its edges out through the skin and past the head)
            var rot = Quaternion.AngleAxis(d.Blow && BowlY > 0f ? 8 + 14 * H(g, 4, 1) : 25 + 40 * H(g, 4, 1), ax);
            var pu = Push(d, sd) + (new Vector3(0, Mathf.Min(sd.y, 0.14f), 0) - sd).normalized * (d.Blow && BowlY > 0f ? 0.011f : 0.006f);
            foreach (var m in new[] { pl, pw }) for (int i = 0; i < m.v.Count; i++) { m.v[i] = sd + rot * (m.v[i] - sd) + pu; m.n[i] = rot * m.n[i]; }
            return (pl, pw);
        }

        // brain / flesh: split finer round the hits, pushed along, dug out
        // 1.2.60: in a blowout the brain hangs a little past the bone rim, torn
        static void Soft(Part a, Damage d, float push, float crater, bool core, Inner o, int sub)
        {
            var b = d.Blow ? CutPart(a, p => Mathf.Max(BlowF(d, p) - (core ? 0.008f : 0.03f), TornF(d, p)) + (core ? 0.008f : 0.016f) * Fb(p * 38), 0.005f, 0.004f, out _) : a.Copy(); var from = new List<(int a, int b, float t)>();
            if (d.Tun.Count > 0) b = CutPart(b, p => TunF(d, p, 1.12f, 0.0015f), 0.0035f, 0f, out _);   // 1.2.69: the channel's room (the Tube lines it)
            GoreMesh.RefineCore(b.v, b.t, from, p => { float m = 9; foreach (var h in d.Hits) m = Mathf.Min(m, Vector3.Distance(p, h.P) - Mathf.Max(h.Crater * 1.2f, h.Bone * 0.9f)); return Mathf.Max(0f, m); }, 0.0065f, 3, 6000);
            b.Blend(from);
            for (int i = 0; i < b.v.Count; i++)
            {
                var p = b.v[i]; var q = p + Push(d, p) * push; var r = Crater(d, q, crater);
                if (core)
                {
                    float near = 0; foreach (var h in d.Hits) near = Mathf.Max(near, Mathf.Clamp01(1.4f - Vector3.Distance(p, h.P) / Mathf.Max(0.02f, h.R)));
                    r += (q - new Vector3(0, q.y, 0)).normalized * (0.004f * Fb(q * 120) + 0.006f * Fb(q * 50)) * near;
                }
                b.v[i] = r;
            }
            b.n = new List<Vector3>(Normals(b.v, b.v, b.t, b.n)); o.Add(b, sub);
        }

        static Part Near(Part a, Vector3 c, float r)
        {
            var o = new Part { t = new List<int>[a.t.Length] }; var map = new Dictionary<int, int>(); bool any = false;
            for (int s = 0; s < a.t.Length; s++)
            {
                var t = a.t[s]; var l = o.t[s] = new List<int>();
                for (int i = 0; i < t.Count; i += 3)
                {
                    if ((a.v[t[i]] - c).sqrMagnitude > r * r) continue;
                    any = true;
                    for (int k = 0; k < 3; k++)
                    {
                        int x = t[i + k];
                        if (!map.TryGetValue(x, out int y)) { map[x] = y = o.v.Count; o.v.Add(a.v[x]); o.n.Add(a.n[x]); o.uv.Add(a.uv[x]); o.tan.Add(a.tan[x]); }
                        l.Add(y);
                    }
                }
            }
            return any ? o : null;
        }
    }

    // reading and writing a head's skin
    public static partial class GoreMesh
    {
        // a skin as it was before the first hit. P = its points in head space
        public sealed class SkinBase
        {
            internal Chan C; public List<int>[] Tris; public Vector3[] P; public Matrix4x4 ToHead, FromHead;
            internal int[] Comp; internal Dictionary<int, float> CompArea;
            public Vector3[] HeadNormals() { var n = new Vector3[P.Length]; for (int i = 0; i < n.Length; i++) n[i] = C.hasN ? ToHead.MultiplyVector(C.nrm[i]).normalized : Vector3.up; return n; }
            public int[] AllTris() { var l = new List<int>(); foreach (var t in Tris) l.AddRange(t); return l.ToArray(); }
        }
        // main thread. toHead: mesh space -> head space
        public static SkinBase Capture(Mesh m, Matrix4x4 toHead)
        {
            int n = m.vertexCount; Forget(m); var c = Read(m, n, n);
            var b = new SkinBase { C = c, ToHead = toHead, FromHead = toHead.inverse, P = new Vector3[n], Tris = new List<int>[m.subMeshCount] };
            for (int i = 0; i < n; i++) b.P[i] = toHead.MultiplyPoint3x4(c.pos[i]);
            for (int s = 0; s < b.Tris.Length; s++) b.Tris[s] = new List<int>(m.GetTriangles(s));
            return b;
        }
        internal static Chan Clone(Chan c, int more)
        {
            List<T> L<T>(List<T> a) { if (a == null) return null; var o = new List<T>(a.Count + more); o.AddRange(a); return o; }
            var r = new Chan { N = c.N, pos = L(c.pos), nrm = L(c.nrm), tan = L(c.tan), col = L(c.col), dims = c.dims, hasN = c.hasN, hasT = c.hasT, hasC = c.hasC, hasW = c.hasW,
                maxB = c.maxB, cnt = L(c.cnt), all = L(c.all), st = L(c.st), bind = c.bind, layout = c.layout, bsNames = c.bsNames, bsFrames = c.bsFrames };
            for (int i = 0; i < 8; i++) r.uvs[i] = L(c.uvs[i]);
            return r;
        }
        // main thread: the finished skin into its mesh
        public static void Write(Mesh m, HeadShape.SkinOut o) { Forget(m); Upload(m, o.C, o.Pr, o.T); }
    }
}
