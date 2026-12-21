using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    // 0.14.0: the burst of liquid blood at a wound in its first half second, in place of HollywoodFX's squibs (baked liquid flipbooks).
    // Each burst is a few quads with a splat from the stamp atlas (World.StampAtlas): one facing you at the wound, growing, and a few
    // long splashes lying along the way the blood flies. Shaders/BloodSquib.shader tears each apart as it ages (thin parts first), so it
    // reads as liquid breaking into strands and drops. One mesh rebuilt each frame, world space, drawn in the G-buffer like the drops.
    internal static class Squib
    {
        internal static Shader Shader;
        struct S { public Vector3 P, V, Dir; public float T0, Life, Size, Grow, Ang, Seed, W; public int Cell; public bool Along; }
        static readonly List<S> list = new List<S>(64);
        static Material mat;
        static Mesh mesh;
        static readonly List<Vector3> vs = new List<Vector3>(256), ns = new List<Vector3>(256);
        static readonly List<Vector2> uvs = new List<Vector2>(256), cells = new List<Vector2>(256);
        static readonly List<Vector4> infos = new List<Vector4>(256);
        static readonly List<int> tris = new List<int>(384);
        internal static int Made, Peak;
        const int Max = 60;

        internal static bool Ready()
        {
            if (mat != null) return true;
            if (Shader == null || World.StampAtlas == null) return false;
            mat = new Material(Shader) { name = "BloodFlow squib" };
            mat.SetTexture("_StampAtlas", World.StampAtlas);
            mesh = new Mesh { name = "BloodFlow squibs" };
            mesh.MarkDynamic();
            return true;
        }

        static float R(float a, float b) => Random.Range(a, b);

        // a burst at p, the blood going 'dir'; punch = the round's energy (1 = 5.45 rifle round); exit: out of the far side (bigger)
        internal static void Burst(Vector3 p, Vector3 dir, float punch, bool exit)
        {
            try { Mist.Puff(p, dir, punch, exit); } catch { }     // 0.14.2: the red mist cloud with every burst (its own setting)
            if (!Plugin.Squibs.Value || !Ready() || dir.sqrMagnitude < 1e-6f) return;
            dir.Normalize();
            float k = Plugin.SquibSize.Value * Plugin.AllSize.Value * Mathf.Clamp(0.55f + 0.45f * punch, 0.6f, 1.8f);
            float now = Time.time;
            // (0.14.3, user: too round, and they went every which way) every piece is a pointed, directional splat (a sheet6 wall splat
            // or a directional spray fan) lying along the round's way, stretched 2:1 along it, its tail pointing the way the blood goes;
            // all in a narrow cone round the shot (exit: on along the round; entry: straight back towards the shooter)
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            float cone = exit ? 10f : 14f;
            int n = exit ? Random.Range(2, 4) : Random.Range(1, 3);
            for (int i = 0; i < n; i++)
            {
                Vector3 d = i == 0 ? dir : Quaternion.AngleAxis(R(0f, 360f), dir) * (Quaternion.AngleAxis(R(3f, cone), side) * dir);
                bool core = i == 0;
                Add(new S
                {
                    P = p + d * 0.01f, V = d * (core ? R(0.9f, 1.4f) : R(1.6f, 3.0f)) * (exit ? 1f : 0.7f), Dir = d, T0 = now + (core ? 0f : R(0f, 0.025f)),
                    Life = core ? R(0.3f, 0.45f) : R(0.22f, 0.36f), Size = (core ? (exit ? 0.2f : 0.13f) : R(0.17f, 0.27f) * (exit ? 1f : 0.7f)) * k,
                    Grow = 0.2f, Seed = R(0f, 50f), Cell = PointyCell(), Along = true, W = core ? R(0.5f, 0.65f) : R(0.38f, 0.5f)
                });
            }
        }

        // a pointed splat: a sheet6 wall splat with a tail (cell 2 has none) or one of the 8 directional spray fans
        static int PointyCell()
        {
            if (Random.value < 0.5f) return World.StampSpray * 16 + Random.Range(0, 8);
            int c = Random.Range(0, 15); if (c >= 2) c++;
            return World.StampLarge * 16 + c;
        }

        static void Add(S s)
        {
            if (list.Count >= Max) list.RemoveAt(0);
            list.Add(s); Made++;
            if (list.Count > Peak) Peak = list.Count;
        }

        internal static void Clear() => list.Clear();

        internal static void Draw(Vector3 cam)
        {
            if (list.Count == 0 || mat == null) return;
            float now = Time.time;
            vs.Clear(); ns.Clear(); uvs.Clear(); cells.Clear(); infos.Clear(); tris.Clear();
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var s = list[i];
                float t = (now - s.T0) / s.Life;
                if (t >= 1f) { list.RemoveAt(i); continue; }
                if (t < 0f) continue;
                float sec = now - s.T0;
                // flies out and slows (drag), sags a little
                Vector3 pos = s.P + s.V * ((1f - Mathf.Exp(-5f * sec)) / 5f) + 0.25f * Physics.gravity * sec * sec;
                float e = 1f - (1f - t) * (1f - t) * (1f - t);
                float half = s.Size * Mathf.Lerp(s.Grow, 1f, Mathf.Min(1f, e * 1.4f));
                Vector3 view = pos - TestRoom.Eye(pos, cam); float dist = view.magnitude;
                if (dist < 0.05f || dist > 60f) continue;
                view /= dist;
                Vector3 r, u;
                if (s.Along && Mathf.Abs(Vector3.Dot(s.Dir, view)) < 0.92f)
                {
                    // lying along its way: v (the splat's tail) outward, turned to show you as much of it as it can
                    u = s.Dir;
                    r = Vector3.Cross(u, view).normalized * Mathf.Max(0.2f, s.W > 0f ? s.W : 1f);   // narrow across: pointed along its way
                    pos += u * half * 0.6f;             // its core sits near the wound, the tail reaches out
                }
                else
                {
                    r = Vector3.Cross(view, Mathf.Abs(view.y) > 0.98f ? Vector3.forward : Vector3.up).normalized;
                    u = Vector3.Cross(r, view);
                    var q = Quaternion.AngleAxis(s.Ang, view);
                    r = q * r; u = q * u;
                }
                Vector3 nrm = -view;
                int b = vs.Count;
                vs.Add(pos - r * half - u * half); vs.Add(pos + r * half - u * half); vs.Add(pos + r * half + u * half); vs.Add(pos - r * half + u * half);
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
                var c = new Vector2((s.Cell % 8) / 8f, (s.Cell / 8) / 8f);
                var inf = new Vector4(t, s.Seed, 1f / 8f, 0f);
                for (int j = 0; j < 4; j++) { ns.Add(nrm); cells.Add(c); infos.Add(inf); }
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1); tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
            }
            if (vs.Count == 0) return;
            mesh.Clear();
            mesh.SetVertices(vs); mesh.SetNormals(ns);
            mesh.SetUVs(0, uvs); mesh.SetUVs(1, cells); mesh.SetUVs(2, infos);
            mesh.SetTriangles(tris, 0, false);
            mesh.bounds = new Bounds(cam, Vector3.one * 200f);
            if (!PerfCheck.NoAir) Graphics.DrawMesh(mesh, Matrix4x4.identity, mat, 0, null, 0, null, ShadowCastingMode.Off, false);
        }

        internal static string Summary() => $"wound bursts {Made} (most at once {Peak})";
    }
}
