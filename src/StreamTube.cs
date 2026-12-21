using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // Blood Flow 0.13.0 (user video: the streams were thin black jagged branching lines): a stream of blood drawn as one smooth tube.
    // Points are given in order along the stream (from its source outward) with a radius and an age; a run breaks where the next point
    // is far away (Break). Each run is smoothed (the drops' own jitter made the zig-zag), thinned out to at most MaxPts points, rounded
    // with a Catmull-Rom curve, and swept with a ring of Sides vertices (parallel-transport frame: no twisting), with round ends.
    // One mesh per stream, in world space, rebuilt every frame and drawn with BloodStream.shader.
    internal sealed class StreamTube
    {
        internal static Shader Shader;
        static Material mat;
        internal static bool Ready
        {
            get
            {
                if (mat != null) return true;
                if (Shader == null || !Shader.isSupported) return false;
                mat = new Material(Shader);
                return true;
            }
        }
        internal static int Rings, Peak;

        const int Sides = 7, MaxPts = 44;
        readonly Mesh mesh = new Mesh { name = "Blood stream" };
        readonly List<Vector3> P = new List<Vector3>(256);
        readonly List<float> R = new List<float>(256), A = new List<float>(256);
        readonly List<int> breaks = new List<int>(8);
        readonly List<Vector3> v = new List<Vector3>(2048), nm = new List<Vector3>(2048);
        readonly List<Vector2> uv = new List<Vector2>(2048), uv2 = new List<Vector2>(2048);
        readonly List<int> tri = new List<int>(8192);
        // work lists for one run
        readonly List<Vector3> rp = new List<Vector3>(128), cp = new List<Vector3>(128);
        readonly List<float> rr = new List<float>(128), ra = new List<float>(128), cr = new List<float>(128), ca = new List<float>(128);

        internal StreamTube() { mesh.MarkDynamic(); }

        internal void Clear() { P.Clear(); R.Clear(); A.Clear(); breaks.Clear(); }
        internal int Count => P.Count;
        internal Vector3 Last => P[P.Count - 1];
        internal void Add(Vector3 p, float r, float age) { P.Add(p); R.Add(r); A.Add(age); }
        internal void Break() { if (P.Count > 0 && (breaks.Count == 0 || breaks[breaks.Count - 1] != P.Count)) breaks.Add(P.Count); }

        internal void Draw()
        {
            v.Clear(); nm.Clear(); uv.Clear(); uv2.Clear(); tri.Clear();
            int start = 0;
            for (int b = 0; b <= breaks.Count; b++)
            {
                int end = b < breaks.Count ? breaks[b] : P.Count;
                if (end - start >= 2) Run(start, end);
                start = end;
            }
            if (v.Count == 0 || !Ready) return;
            mesh.Clear();
            mesh.SetVertices(v); mesh.SetNormals(nm); mesh.SetUVs(0, uv); mesh.SetUVs(1, uv2);
            mesh.SetTriangles(tri, 0, true);
            if (!PerfCheck.NoAir) Graphics.DrawMesh(mesh, Matrix4x4.identity, mat, 0, null, 0, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
        }

        void Run(int s, int e)
        {
            rp.Clear(); rr.Clear(); ra.Clear();
            int n = e - s, step = Mathf.Max(1, Mathf.CeilToInt(n / (float)MaxPts));
            for (int i = s; i < e; i += step) { rp.Add(P[i]); rr.Add(R[i]); ra.Add(A[i]); }
            if ((e - 1 - s) % step != 0) { rp.Add(P[e - 1]); rr.Add(R[e - 1]); ra.Add(A[e - 1]); }
            n = rp.Count;
            if (n < 2) return;
            // smoothing (ends kept): the jitter of the single drops goes, the stream's own curve stays
            for (int pass = 0; pass < 2 && n >= 3; pass++)
            {
                Vector3 prev = rp[0];
                for (int i = 1; i < n - 1; i++) { Vector3 cur = rp[i]; rp[i] = prev * 0.25f + cur * 0.5f + rp[i + 1] * 0.25f; prev = cur; }
            }
            // rounder: a Catmull-Rom point between every two
            cp.Clear(); cr.Clear(); ca.Clear();
            for (int i = 0; i < n; i++)
            {
                cp.Add(rp[i]); cr.Add(rr[i]); ca.Add(ra[i]);
                if (i == n - 1) break;
                Vector3 p0 = rp[Mathf.Max(0, i - 1)], p1 = rp[i], p2 = rp[i + 1], p3 = rp[Mathf.Min(n - 1, i + 2)];
                cp.Add((-p0 + 9f * p1 + 9f * p2 - p3) / 16f);   // the curve's middle between p1 and p2
                cr.Add((rr[i] + rr[i + 1]) * 0.5f); ca.Add((ra[i] + ra[i + 1]) * 0.5f);
            }
            n = cp.Count;
            // the frame
            Vector3 t0 = (cp[1] - cp[0]); if (t0.sqrMagnitude < 1e-10f) t0 = Vector3.down; t0.Normalize();
            Vector3 nrm = Vector3.Cross(t0, Mathf.Abs(t0.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            int first = v.Count;
            float dist = 0f;
            // round start: a point a little before the first ring
            AddCap(cp[0] - t0 * cr[0] * 0.8f, t0, ca[0], -cr[0] * 0.8f);
            for (int i = 0; i < n; i++)
            {
                Vector3 t = cp[Mathf.Min(n - 1, i + 1)] - cp[Mathf.Max(0, i - 1)];
                if (t.sqrMagnitude < 1e-12f) t = t0; t.Normalize();
                nrm = (nrm - t * Vector3.Dot(nrm, t)); if (nrm.sqrMagnitude < 1e-8f) nrm = Vector3.Cross(t, Vector3.up); nrm.Normalize();
                Vector3 bin = Vector3.Cross(t, nrm);
                if (i > 0) dist += (cp[i] - cp[i - 1]).magnitude;
                float r = Mathf.Max(cr[i], 0.0004f);
                for (int k = 0; k < Sides; k++)
                {
                    float a = k * (Mathf.PI * 2f / Sides);
                    Vector3 d = nrm * Mathf.Cos(a) + bin * Mathf.Sin(a);
                    v.Add(cp[i] + d * r); nm.Add(d); uv.Add(new Vector2((float)k / Sides, dist)); uv2.Add(new Vector2(ca[i], r));
                }
                t0 = t;
            }
            AddCap(cp[n - 1] + t0 * cr[n - 1] * 0.8f, t0, ca[n - 1], dist + cr[n - 1] * 0.8f);
            // triangles: start cap, the rings, end cap (vertex layout: cap0, n rings of Sides, cap1)
            int c0 = first, ring0 = first + 1, c1 = ring0 + n * Sides;
            for (int k = 0; k < Sides; k++) { int k2 = (k + 1) % Sides; tri.Add(c0); tri.Add(ring0 + k2); tri.Add(ring0 + k); }
            for (int i = 0; i < n - 1; i++)
                for (int k = 0; k < Sides; k++)
                {
                    int k2 = (k + 1) % Sides;
                    int a = ring0 + i * Sides + k, b = ring0 + i * Sides + k2, c = a + Sides, d = b + Sides;
                    tri.Add(a); tri.Add(b); tri.Add(c);
                    tri.Add(b); tri.Add(d); tri.Add(c);
                }
            int last = ring0 + (n - 1) * Sides;
            for (int k = 0; k < Sides; k++) { int k2 = (k + 1) % Sides; tri.Add(c1); tri.Add(last + k); tri.Add(last + k2); }
            Rings += n;
        }

        void AddCap(Vector3 p, Vector3 t, float age, float d) { v.Add(p); nm.Add(t * Mathf.Sign(d == 0 ? 1 : d)); uv.Add(new Vector2(0.5f, d)); uv2.Add(new Vector2(age, 0.0005f)); }
    }
}
