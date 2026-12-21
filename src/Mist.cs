using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    // 0.14.2: the red cloud of blood mist a hit leaves hanging in the air (HollywoodFX's "Puff_Blood": red-tinted smoke flipbooks).
    // A few soft billboards per hit, thrown out along the blood's way, slowing fast, spreading, sinking a little, gone in 1-2 s.
    // Shaders/BloodMist.shader draws each as churning soft cloud (transparent, after lighting). One mesh rebuilt each frame.
    internal static class Mist
    {
        internal static Shader Shader;
        struct M { public Vector3 P, V, Dir; public float T0, Life, S0, S1, Ang, Seed, Dens, W; }
        static readonly List<M> list = new List<M>(64);
        static Material mat;
        static Mesh mesh;
        static readonly List<Vector3> vs = new List<Vector3>(256);
        static readonly List<Vector2> uvs = new List<Vector2>(256);
        static readonly List<Vector4> infos = new List<Vector4>(256);
        static readonly List<int> tris = new List<int>(384);
        static readonly List<float> order = new List<float>(64);
        static readonly int lightId = Shader.PropertyToID("_MistLight");
        internal static int Made, Peak;
        const int Max = 48;

        static bool Ready()
        {
            if (mat != null) return true;
            if (Shader == null) return false;
            mat = new Material(Shader) { name = "BloodFlow mist" };
            mesh = new Mesh { name = "BloodFlow mist" };
            mesh.MarkDynamic();
            return true;
        }

        static float R(float a, float b) => Random.Range(a, b);

        // a cloud at p, the blood going 'dir'; punch 1 = a 5.45 rifle round; exit: out of the far side (bigger, thicker)
        internal static void Puff(Vector3 p, Vector3 dir, float punch, bool exit, bool force = false)
        {
            if ((!Plugin.MistClouds.Value && !force) || !Ready() || dir.sqrMagnitude < 1e-6f) return;   // 1.0.97: force = the open-area plume
            dir.Normalize();
            float k = Plugin.MistSize.Value * Plugin.AllSize.Value * Mathf.Clamp(0.6f + 0.4f * punch, 0.6f, 1.8f) * (exit ? 1f : 0.65f);
            // 0.14.4 (user's HFX clip): a plume out along the blood's way, not puffs all round: a row of stretched clouds from the
            // wound outward (exit up to ~0.5 m, entry shorter, back towards the shooter), each thrown on a little further along it;
            // dense red at first, then a lighter haze that hangs 2.5-3.5 s and drifts up
            int n = exit ? Random.Range(3, 5) : 2;
            float reach = (exit ? 0.45f : 0.25f) * Mathf.Clamp(0.7f + 0.3f * punch, 0.7f, 1.4f);
            float now = Time.time;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            for (int i = 0; i < n; i++)
            {
                float f = (i + R(0.1f, 0.6f)) / n;                                 // 0 at the wound .. 1 at the far end of the plume
                Vector3 d = Quaternion.AngleAxis(R(0f, 360f), dir) * (Quaternion.AngleAxis(R(0f, 8f), side) * dir);
                Add(new M
                {
                    P = p + d * (0.03f + reach * f * 0.35f), V = d * reach * R(2.2f, 3.2f) * (0.5f + f), Dir = d, T0 = now + f * 0.03f,
                    Life = R(2.5f, 3.5f) * Mathf.Lerp(0.85f, 1.15f, Mathf.Clamp01(punch - 0.5f)),
                    S0 = R(0.05f, 0.08f) * k, S1 = R(0.28f, 0.45f) * k * (0.8f + 0.4f * f), Ang = R(0f, 360f), Seed = R(0f, 60f),
                    Dens = R(0.85f, 1.15f) * (exit ? 1.1f : 0.8f) * Mathf.Lerp(1.1f, 0.75f, f), W = R(0.45f, 0.6f)
                });
            }
        }

        static void Add(M m)
        {
            if (list.Count >= Max) list.RemoveAt(0);
            list.Add(m); Made++;
            if (list.Count > Peak) Peak = list.Count;
        }

        internal static void Clear() => list.Clear();

        internal static void Draw(Vector3 cam)
        {
            if (list.Count == 0 || mat == null) return;
            float now = Time.time;
            // light on the mist: the scene's ambient, kept between dim and full (it cannot be lit by each light)
            Color amb = RenderSettings.ambientLight;
            float lum = Mathf.Clamp(0.25f + 2.2f * (0.3f * amb.r + 0.59f * amb.g + 0.11f * amb.b), 0.3f, 1f) * Plugin.MistBrightness.Value;
            mat.SetVector(lightId, new Vector4(lum, lum, lum, 0f));
            vs.Clear(); uvs.Clear(); infos.Clear(); tris.Clear();
            // far ones first (no depth writes: drawn back to front)
            list.Sort((a, b) => (b.P - cam).sqrMagnitude.CompareTo((a.P - cam).sqrMagnitude));
            for (int i = list.Count - 1; i >= 0; i--)
                if ((now - list[i].T0) / list[i].Life >= 1f) list.RemoveAt(i);
            foreach (var m in list)
            {
                float sec = now - m.T0, t = sec / m.Life;
                if (t < 0f) continue;
                // thrown out, stops within half a second (air drag on a fine mist), then drifts slowly up (0.14.4)
                Vector3 pos = m.P + m.V * ((1f - Mathf.Exp(-6f * sec)) / 6f) + Vector3.up * 0.035f * sec;
                float half = Mathf.Lerp(m.S0, m.S1, 1f - Mathf.Pow(1f - Mathf.Min(1f, t * 1.6f), 2.2f));
                Vector3 view = pos - TestRoom.Eye(pos, cam); float dist = view.magnitude;
                if (dist < 0.1f || dist > 70f) continue;
                view /= dist;
                Vector3 r, u;
                if (m.W > 0f && Mathf.Abs(Vector3.Dot(m.Dir, view)) < 0.9f)
                {
                    // stretched along its way (the plume), rounder as it spreads out
                    u = Vector3.ProjectOnPlane(m.Dir, view).normalized;
                    r = Vector3.Cross(u, view).normalized * Mathf.Lerp(m.W, 0.9f, Mathf.Clamp01(t * 1.5f));
                }
                else
                {
                    r = Vector3.Cross(view, Mathf.Abs(view.y) > 0.98f ? Vector3.forward : Vector3.up).normalized;
                    u = Vector3.Cross(r, view);
                    var q = Quaternion.AngleAxis(m.Ang + t * 25f, view);
                    r = q * r; u = q * u;
                }
                int b = vs.Count;
                vs.Add(pos - r * half - u * half); vs.Add(pos + r * half - u * half); vs.Add(pos + r * half + u * half); vs.Add(pos - r * half + u * half);
                uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(1, 1)); uvs.Add(new Vector2(0, 1));
                var inf = new Vector4(t, m.Seed, m.Dens, 0f);
                for (int j = 0; j < 4; j++) infos.Add(inf);
                tris.Add(b); tris.Add(b + 2); tris.Add(b + 1); tris.Add(b); tris.Add(b + 3); tris.Add(b + 2);
            }
            if (vs.Count == 0) return;
            mesh.Clear();
            mesh.SetVertices(vs); mesh.SetUVs(0, uvs); mesh.SetUVs(1, infos);
            mesh.SetTriangles(tris, 0, false);
            mesh.bounds = new Bounds(cam, Vector3.one * 200f);
            if (!PerfCheck.NoAir) Graphics.DrawMesh(mesh, Matrix4x4.identity, mat, 0, null, 0, null, ShadowCastingMode.Off, false);
        }

        internal static string Summary() => $"mist clouds {Made} (most at once {Peak})";
    }
}
