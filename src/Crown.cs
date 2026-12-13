using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    // 0.14.6: the splash where a heavy drop lands (user 2026-12-06: "a splashing effect when things hit the ground", reference: a
    // crown splash in a pool). A thin ring wall rising round the hit point, leaning out, its rim torn into points (Shaders/BloodCrown.shader),
    // sinking back in ~0.25 s; an angled drop throws it forward (taller in front, the centre slides on). Beads leave the points as
    // satellite drops (Spray.Satellites). On one of our own pools it is a ripple ring instead of a wall where it hits the pool.
    // One mesh rebuilt each frame, world space, drawn in the G-buffer like the wound bursts.
    internal static class Crown
    {
        internal static Shader Shader;
        struct C { public Vector3 P, N, X, Y, A; public float T0, Life, R, H, Seed, Lean, Pts; public bool Ripple; }
        static readonly List<C> list = new List<C>(48);
        static Material mat;
        static Mesh mesh;
        static readonly List<Vector3> vs = new List<Vector3>(2048), ns = new List<Vector3>(2048), rads = new List<Vector3>(2048);
        static readonly List<Vector2> uvs = new List<Vector2>(2048);
        static readonly List<Vector4> infos = new List<Vector4>(2048);
        static readonly List<int> tris = new List<int>(4096);
        internal static int Made, Ripples, Peak;
        const int Max = 40, Seg = 22;

        static bool Ready()
        {
            if (mat != null) return true;
            if (Shader == null) return false;
            mat = new Material(Shader) { name = "BloodFlow crown" };
            mesh = new Mesh { name = "BloodFlow crowns" };
            mesh.MarkDynamic();
            return true;
        }

        static float R(float a, float b) => Random.Range(a, b);

        // a drop of radius 'size' (m) landed at p (surface normal n) at 'vel'; onPool: it fell into one of our pools (a ripple)
        internal static void Splash(Vector3 p, Vector3 n, Vector3 vel, float size, bool onPool)
        {
            if (!Plugin.Splashes.Value || !Ready()) return;
            float speed = vel.magnitude;
            if (speed < 1.2f) return;
            float k = Plugin.SplashSize.Value * Plugin.AllSize.Value * Mathf.Clamp(size / 0.02f, 0.35f, 2.2f) * Mathf.Clamp(Mathf.Sqrt(speed / 3f), 0.6f, 1.5f);
            Vector3 tang = Vector3.ProjectOnPlane(vel, n);
            float lean = Mathf.Clamp01(tang.magnitude / Mathf.Max(0.01f, speed) * 1.3f - 0.25f);
            Vector3 a = tang.sqrMagnitude > 1e-6f ? tang.normalized : Vector3.zero;
            World.Axes(n, R(0f, 360f), out var x, out var y);
            float now = Time.time;
            if (onPool)
            {
                Add(new C { P = p + n * 0.004f, N = n, X = x, Y = y, A = a, T0 = now, Life = R(0.5f, 0.8f), R = 0.09f * k + 0.04f, H = 0.012f * k + 0.006f, Seed = R(0f, 50f), Lean = lean * 0.5f, Ripple = true });
                Ripples++;
                // a small crown in the middle all the same (a drop into liquid throws one too, smaller)
                k *= 0.6f;
            }
            Add(new C { P = p + n * 0.002f, N = n, X = x, Y = y, A = a, T0 = now, Life = R(0.2f, 0.3f) * Mathf.Lerp(0.85f, 1.25f, Mathf.InverseLerp(0.5f, 2f, k)), R = 0.022f * k, H = 0.028f * k, Seed = R(0f, 50f), Lean = lean, Pts = Mathf.Round(R(9f, 15f)) });
            Made++;
            // the beads off the points: satellite drops, thrown out low (forward for an angled drop)
            int beads = Mathf.Clamp(Mathf.RoundToInt(R(3f, 6f) * Mathf.Sqrt(k)), 2, 9);
            for (int i = 0; i < beads; i++)
            {
                float ang = R(0f, 360f);
                Vector3 d = Quaternion.AngleAxis(ang, n) * x;
                if (lean > 0.05f) d = Vector3.Slerp(d, a, lean * R(0.4f, 0.9f)).normalized;
                Vector3 v = d * R(0.4f, 0.95f) * Mathf.Sqrt(k) * (1f + lean) + n * R(0.6f, 1.1f) * Mathf.Sqrt(k);
                Spray.Satellite(p + n * 0.01f + d * 0.02f * k, v, R(0.0025f, 0.0045f) * Mathf.Clamp(k, 0.6f, 1.5f), now + R(0.02f, 0.07f));
            }
        }

        static void Add(C c)
        {
            if (list.Count >= Max) list.RemoveAt(0);
            list.Add(c);
            if (list.Count > Peak) Peak = list.Count;
        }

        internal static void Clear() => list.Clear();

        internal static void Draw(Vector3 cam)
        {
            if (list.Count == 0 || mat == null) return;
            float now = Time.time;
            vs.Clear(); ns.Clear(); uvs.Clear(); infos.Clear(); tris.Clear(); rads.Clear();
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var c = list[i];
                float k = (now - c.T0) / c.Life;
                if (k >= 1f) { list.RemoveAt(i); continue; }
                if (k < 0f || ((c.P - cam).sqrMagnitude > 40f * 40f && !TestRoom.In(c.P))) continue;
                var inf = new Vector4(k, c.Seed, c.Pts, c.Ripple ? 1f : 0f);
                int b = vs.Count;
                if (c.Ripple)
                {
                    // a flat band spreading out: inner edge 'r0', outer 'r1'
                    float e = 1f - (1f - k) * (1f - k);
                    float r1 = c.R * (0.15f + 0.85f * e), r0 = Mathf.Max(0f, r1 - c.R * 0.22f * (1f - 0.4f * k));
                    for (int s = 0; s <= Seg; s++)
                    {
                        float ang = s / (float)Seg * Mathf.PI * 2f;
                        Vector3 d = c.X * Mathf.Cos(ang) + c.Y * Mathf.Sin(ang);
                        vs.Add(c.P + d * r0); vs.Add(c.P + d * r1);
                        for (int j = 0; j < 2; j++) { ns.Add(c.N); rads.Add(d); infos.Add(inf); }
                        uvs.Add(new Vector2(s / (float)Seg, 0f)); uvs.Add(new Vector2(s / (float)Seg, 1f));
                    }
                    for (int s = 0; s < Seg; s++)
                    {
                        int q = b + s * 2;
                        tris.Add(q); tris.Add(q + 1); tris.Add(q + 3); tris.Add(q); tris.Add(q + 3); tris.Add(q + 2);
                    }
                    continue;
                }
                // the wall: rises fast (peak at ~30% of its life), sinks slower; the ring widens all the time
                float h = c.H * Mathf.Sin(Mathf.PI * Mathf.Pow(k, 0.6f));
                float rb = c.R * (0.4f + 0.6f * (1f - (1f - k) * (1f - k)));
                Vector3 ctr = c.P + c.A * c.Lean * c.R * 0.8f * k;
                const int rows = 3;
                for (int s = 0; s <= Seg; s++)
                {
                    float ang = s / (float)Seg * Mathf.PI * 2f;
                    Vector3 d = c.X * Mathf.Cos(ang) + c.Y * Mathf.Sin(ang);
                    float front = Vector3.Dot(d, c.A) * c.Lean;
                    float hs = Mathf.Max(0.15f, 1f + 0.9f * front);
                    for (int r = 0; r < rows; r++)
                    {
                        float v = r / (float)(rows - 1);
                        // flares out towards the top, leans forward with the drop's way
                        float rad = rb + h * hs * (0.25f * v + 0.45f * v * v);
                        Vector3 pos = ctr + d * rad + c.N * (h * hs * v) + c.A * (c.Lean * h * hs * v * 0.5f);
                        vs.Add(pos);
                        ns.Add((d * (1f - 0.5f * v) - c.N * (0.35f * v)).normalized);
                        rads.Add(d);
                        uvs.Add(new Vector2(s / (float)Seg, v));
                        infos.Add(inf);
                    }
                }
                for (int s = 0; s < Seg; s++)
                    for (int r = 0; r < rows - 1; r++)
                    {
                        int q = b + s * rows + r;
                        tris.Add(q); tris.Add(q + rows); tris.Add(q + rows + 1); tris.Add(q); tris.Add(q + rows + 1); tris.Add(q + 1);
                    }
            }
            if (vs.Count == 0) return;
            mesh.Clear();
            mesh.SetVertices(vs); mesh.SetNormals(ns);
            mesh.SetUVs(0, uvs); mesh.SetUVs(1, infos); mesh.SetUVs(2, rads);
            mesh.SetTriangles(tris, 0, false);
            mesh.bounds = new Bounds(cam, Vector3.one * 200f);
            Graphics.DrawMesh(mesh, Matrix4x4.identity, mat, 0, null, 0, null, ShadowCastingMode.Off, false);
        }

        internal static string Summary() => $"landing splashes {Made}, pool ripples {Ripples} (most at once {Peak})";
    }
}
