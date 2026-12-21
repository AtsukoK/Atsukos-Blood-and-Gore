using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    // Drops you can see in the air (2026-12-05). Every drop Spray throws already has its whole flight worked out (start, speed, when it
    // lands), so it is drawn where that flight puts it each frame: no extra physics. Also a fine mist (drag, no landing) at hits and
    // squirts, and the drips falling off edges. Drawn instanced with Shaders/BloodDrop.shader, stretched along their speed.
    internal static class Airborne
    {
        struct D { public Vector3 P0, V0; public float T0, T1, W, K, S; }
        static readonly List<D> list = new List<D>(4096);
        static readonly Matrix4x4[] mats = new Matrix4x4[1023];
        static Mesh mesh, tear;
        static Material mat;
        internal static int Made, Peak;
        internal static Shader DropShader;

        static bool Ready()
        {
            if (mat != null) return true;
            if (DropShader == null) return false;
            mat = new Material(DropShader) { enableInstancing = true };
            mat.SetColor("_Color", new Color(0.17f, 0.007f, 0.005f));   // 0.14.2: the same dark blood as the splat / pool / run shaders mat.SetFloat("_AmbientFloor", 0.07f);   // 0.13.0: redder, not black in the dark
            mesh = Ball();
            tear = Tear();   // 1.3.0.10
            return true;
        }

        // a drop from p0 with speed v0 from time t0 to t1 (it lands then), w across (m); drag k (1/s, 0 = none: it follows its flight exactly)
        internal static void Add(Vector3 p0, Vector3 v0, float t0, float t1, float w, float k = 0f, float stretch = 0f)
        {
            if (!Plugin.VisibleDrops.Value || t1 <= t0 || list.Count >= 6000 || !Ready()) return;
            list.Add(new D { P0 = p0, V0 = v0, T0 = t0, T1 = t1, W = w, K = k, S = stretch });
            Made++;
            if (list.Count > Peak) Peak = list.Count;
        }

        // a puff of fine mist from p along dir (a cone of 'deg'), n drops, gone in a fraction of a second
        internal static void Mist(Vector3 p, Vector3 dir, float deg, int n, float speed)
        {
            if (!Plugin.VisibleDrops.Value || n <= 0 || !Ready()) return;
            float now = Time.time;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = Quaternion.AngleAxis(Random.Range(0f, 360f), dir) * (Quaternion.AngleAxis(Random.Range(0f, deg) * Mathf.Sqrt(Random.value), side) * dir);
                Add(p + Random.insideUnitSphere * 0.01f, d * speed * Random.Range(0.4f, 1.2f), now, now + Random.Range(0.18f, 0.45f), Random.Range(0.0012f, 0.003f), Random.Range(4f, 8f));
            }
        }

        // a piece of a gush's ribbon from a to b, w thick (drawn with the drops this frame)
        static readonly List<Matrix4x4> segs = new List<Matrix4x4>(1024);
        internal static int SegPeak;
        internal static void Seg(Vector3 a, Vector3 b, float w)
        {
            if (!Plugin.VisibleDrops.Value || segs.Count >= 4000 || !Ready()) return;
            Vector3 d = b - a; float l = d.magnitude;
            var r = l > 1e-4f ? Quaternion.LookRotation(d / l) : Quaternion.identity;
            segs.Add(Matrix4x4.TRS((a + b) * 0.5f, r, new Vector3(w, w, l * 1.5f + w)));   // overlapping: no beads between drops
        }

        internal static void Clear() { list.Clear(); segs.Clear(); }

        internal static void Draw(Vector3 cam)
        {
            if ((list.Count == 0 && segs.Count == 0) || mat == null) return;
            float now = Time.time, sz = Plugin.DropSize.Value;
            Vector3 g = Physics.gravity;
            int n = 0;
            if (segs.Count > SegPeak) SegPeak = segs.Count;
            for (int i = 0; i < segs.Count; i++)
            {
                mats[n++] = segs[i];
                if (n == mats.Length) { if (!PerfCheck.NoAir) Graphics.DrawMeshInstanced(mesh, 0, mat, mats, n, null, ShadowCastingMode.Off, false); n = 0; }
            }
            segs.Clear();
            if (n > 0) { if (!PerfCheck.NoAir) Graphics.DrawMeshInstanced(mesh, 0, mat, mats, n, null, ShadowCastingMode.Off, false); n = 0; }   // 1.3.0.10: ribbon pieces stay balls
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var d = list[i];
                if (now >= d.T1) { list[i] = list[list.Count - 1]; list.RemoveAt(list.Count - 1); continue; }
                if (now < d.T0) continue;
                float t = now - d.T0;
                Vector3 p, v;
                if (d.K > 0f)
                {
                    float e = Mathf.Exp(-d.K * t);
                    p = d.P0 + d.V0 * ((1f - e) / d.K) + 0.2f * g * t * t;
                    v = d.V0 * e + 0.4f * g * t;
                }
                else { p = d.P0 + d.V0 * t + 0.5f * g * t * t; v = d.V0 + g * t; }
                if ((p - cam).sqrMagnitude > 45f * 45f && !TestRoom.In(p)) continue;
                float w = d.W * sz, sp = v.magnitude;
                float len = d.S > 0f ? Mathf.Min(w + sp * d.S, w * 40f) : Mathf.Min(w + sp * 0.004f, w * 6f);   // stretched by its speed (a gush's drops: long)
                var r = sp > 0.01f ? Quaternion.LookRotation(v / sp) : Quaternion.identity;
                // 1.3.0.10 (user: the drops look like long strands of liquid sausage): a teardrop (round head, thin tail) that wobbles;
                // a long one breaks up into a short chain of smaller drops (as a real stream does) instead of one even rod
                float ph = Mathf.Repeat(d.T0 * 137.13f + d.P0.x * 53.7f + d.P0.z * 31.3f, 1f) * 6.2832f;
                float wob = 0.13f * Mathf.Sin(t * 38f + ph);
                // user: variations in thickness: each drop its own (0.6-1.35x), and the pieces of a broken stream uneven
                float h1 = Mathf.Repeat(ph * 7.31f, 1f);
                w *= Mathf.Lerp(0.6f, 1.35f, h1 * h1);
                Vector3 dirv = sp > 0.01f ? v / sp : Vector3.forward;
                float aspect = len / Mathf.Max(w, 1e-5f);
                int k = aspect <= 4.5f ? 1 : Mathf.Min(4, Mathf.CeilToInt(aspect / 4.5f));
                float seg = len / k;
                for (int j = 0; j < k; j++)
                {
                    float hj = Mathf.Repeat(ph * 3.7f + j * 0.618f, 1f);
                    float shrink = (1f - 0.17f * j) * Mathf.Lerp(0.55f, 1.25f, hj);   // uneven pieces, thinner further back
                    float wj = w * shrink, lj = j == 0 ? seg * 0.95f : seg * 0.7f;
                    lj = Mathf.Max(lj, wj * 1.05f);
                    float wb = j % 2 == 0 ? wob : -wob;
                    Vector3 at = p - dirv * (seg * j + (seg - lj) * 0.5f * (j > 0 ? 1f : 0f));
                    mats[n++] = Matrix4x4.TRS(at, r, new Vector3(wj * (1f + wb), wj * (1f - wb), lj));
                    if (n == mats.Length) { if (!PerfCheck.NoAir) Graphics.DrawMeshInstanced(tear, 0, mat, mats, n, null, ShadowCastingMode.Off, false); n = 0; }
                }
            }
            if (n > 0) if (!PerfCheck.NoAir) Graphics.DrawMeshInstanced(tear, 0, mat, mats, n, null, ShadowCastingMode.Off, false);
        }

        // 1.3.0.10: a teardrop 1 across and 1 long along +z: a round head at the front (+z), tapering to a thin round tail behind
        static Mesh Tear()
        {
            const int rings = 14, seg = 12;
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tris = new List<int>();
            // profile: u 0 (tail tip) .. 1 (head tip); radius r(u), z(u)
            float R(float u) { float head = Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((u - 0.62f) / 0.38f, 2f))); float tail = Mathf.Pow(Mathf.Clamp01(u / 0.62f), 1.6f); return 0.5f * (u >= 0.62f ? head : tail * 0.98f + 0.02f); }
            verts.Add(new Vector3(0f, 0f, -0.5f)); norms.Add(Vector3.back);
            for (int i = 1; i < rings; i++)
            {
                float u = i / (float)rings, z = u - 0.5f, rr = R(u);
                float du = 0.002f, dr = (R(Mathf.Min(1f, u + du)) - R(Mathf.Max(0f, u - du))) / (2f * du);
                for (int j = 0; j < seg; j++)
                {
                    float a = j * Mathf.PI * 2f / seg; Vector3 rad = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    verts.Add(rad * rr + new Vector3(0f, 0f, z));
                    norms.Add((rad - Vector3.forward * dr).normalized);
                }
            }
            verts.Add(new Vector3(0f, 0f, 0.5f)); norms.Add(Vector3.forward);
            int top = verts.Count - 1;
            for (int j = 0; j < seg; j++) { int a = 1 + j, b = 1 + (j + 1) % seg; tris.AddRange(new[] { 0, b, a }); }
            for (int i = 0; i < rings - 2; i++)
                for (int j = 0; j < seg; j++)
                {
                    int a = 1 + i * seg + j, b = 1 + i * seg + (j + 1) % seg, c = a + seg, e = b + seg;
                    tris.AddRange(new[] { a, b, c, b, e, c });
                }
            int last = 1 + (rings - 2) * seg;
            for (int j = 0; j < seg; j++) { int a = last + j, b = last + (j + 1) % seg; tris.AddRange(new[] { a, b, top }); }
            var tri = tris.ToArray();
            // wound outward (as Ball)
            Vector3 n0 = Vector3.Cross(verts[tri[4]] - verts[tri[3]], verts[tri[5]] - verts[tri[3]]);
            Vector3 c0 = (verts[tri[3]] + verts[tri[4]] + verts[tri[5]]) / 3f; c0.z = 0f;
            if (Vector3.Dot(n0, c0) < 0f) for (int i = 0; i < tri.Length; i += 3) { int k = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = k; }
            var m = new Mesh { name = "blood teardrop" };
            m.SetVertices(verts); m.SetNormals(norms); m.triangles = tri;
            m.bounds = new Bounds(Vector3.zero, Vector3.one);
            return m;
        }

        internal static string Summary() => $"drops in the air {list.Count} (made {Made}, most at once {Peak}, gush pieces most at once {SegPeak})";

        // a low ball (octahedron split twice: 128 triangles), 1 across
        static Mesh Ball()
        {
            var v = new List<Vector3> { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            var t = new List<int> { 0, 2, 4, 2, 1, 4, 1, 3, 4, 3, 0, 4, 2, 0, 5, 1, 2, 5, 3, 1, 5, 0, 3, 5 };
            for (int s = 0; s < 2; s++)
            {
                var nt = new List<int>();
                var mid = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (mid.TryGetValue(key, out int m)) return m;
                    v.Add(((v[a] + v[b]) * 0.5f).normalized);
                    mid[key] = v.Count - 1;
                    return v.Count - 1;
                }
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                }
                t = nt;
            }
            var norms = new Vector3[v.Count];
            var verts = new Vector3[v.Count];
            for (int i = 0; i < v.Count; i++) { norms[i] = v[i]; verts[i] = v[i] * 0.5f; }
            // wind them outward (the octahedron above is wound one way; check the first and flip all if needed)
            var tri = t.ToArray();
            Vector3 n0 = Vector3.Cross(verts[tri[1]] - verts[tri[0]], verts[tri[2]] - verts[tri[0]]);
            if (Vector3.Dot(n0, verts[tri[0]] + verts[tri[1]] + verts[tri[2]]) < 0f)
                for (int i = 0; i < tri.Length; i += 3) { int k = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = k; }
            var m = new Mesh { name = "blood drop" };
            m.vertices = verts; m.normals = norms; m.triangles = tri;
            m.bounds = new Bounds(Vector3.zero, Vector3.one);
            return m;
        }
    }
}
