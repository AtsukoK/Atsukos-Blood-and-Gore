using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // Shot-away spheres (GoreCut.cginc in both gore shaders): every renderer given gets the spheres near it in its own space, up to 4.
    // Nothing of it is drawn inside them (a ragged edge); its inside shows as broken bone / torn tissue.
    internal static class Clip
    {
        static MaterialPropertyBlock mpb;
        internal const int Slots = 32;   // 1.0.75: GoreCut.cginc arrays (1.0.10: 8)
        static readonly Vector4[] A = new Vector4[Slots], B = new Vector4[Slots];

        internal static void Apply(List<Renderer> rs, List<(Vector3 c, float r)> spheres)
        {
            caps.Clear(); foreach (var s in spheres) caps.Add((s.c, s.c, s.r));
            Apply(rs, caps);
        }
        static readonly List<(Vector3 a, Vector3 b, float r)> caps = new List<(Vector3, Vector3, float)>();

        // 1.0.9: tunnels (capsules a -> b, radius r): a torso wound shot deeper and deeper until it comes out the back
        internal static void Apply(List<Renderer> rs, List<(Vector3 a, Vector3 b, float r)> tunnels)
        {
            if (mpb == null) mpb = new MaterialPropertyBlock();
            foreach (var rr in rs)
            {
                if (rr == null) continue;
                var t = rr.transform;
                float sc = Mathf.Max(1e-5f, t.lossyScale.x);
                int n = 0;
                foreach (var s in tunnels)
                {
                    if (n >= Slots || s.r <= 0f) continue;
                    var bb = rr.bounds; bb.Expand(s.r * 2.6f);
                    if (!bb.Contains(s.a) && !bb.Contains(s.b) && !bb.IntersectRay(new Ray(s.a, s.b - s.a), out _)) continue;
                    Vector3 l = t.InverseTransformPoint(s.a), e = t.InverseTransformPoint(s.b);
                    A[n] = new Vector4(l.x, l.y, l.z, s.r / sc);
                    B[n] = new Vector4(e.x, e.y, e.z, 0f);
                    n++;
                }
                for (int i = n; i < Slots; i++) { A[i] = Vector4.zero; B[i] = Vector4.zero; }
                rr.GetPropertyBlock(mpb);
                mpb.SetVectorArray("_CutA", A);
                mpb.SetVectorArray("_CutB", B);
                mpb.SetFloat("_CutCount", n);
                rr.SetPropertyBlock(mpb);
            }
        }

        // 1.2.91: the solid meat renderers and their own wound tunnels; the body's skin holes (BodyCopy) are added to them each time
        static readonly Dictionary<Renderer, (Transform root, List<(Vector3 a, Vector3 b, float r)> own)> fills = new Dictionary<Renderer, (Transform, List<(Vector3, Vector3, float)>)>();
        static readonly List<(Vector3 a, Vector3 b, float r)> fillAll = new List<(Vector3, Vector3, float)>();
        static readonly List<Renderer> fillOne = new List<Renderer>();
        internal static void ApplyFill(Renderer rr, List<(Vector3 a, Vector3 b, float r)> own)
        {
            if (rr == null) return;
            var pl = rr.GetComponentInParent<EFT.Player>();
            Transform root = pl != null ? ((Component)pl).transform : null;
            // 1.2.91.19: kept in the meat's own space (they were world points: after the body moved, the next skin hole anywhere on it cut
            // the old wounds out of the meat in the wrong place)
            var t = rr.transform; var keep = new List<(Vector3, Vector3, float)>(own.Count);
            foreach (var o in own) keep.Add((t.InverseTransformPoint(o.a), t.InverseTransformPoint(o.b), o.r));
            fills[rr] = (root, keep);
            Push(rr, root, keep);
        }
        static void Push(Renderer rr, Transform root, List<(Vector3 a, Vector3 b, float r)> own)
        {
            fillAll.Clear(); var t = rr.transform;
            foreach (var o in own) fillAll.Add((t.TransformPoint(o.a), t.TransformPoint(o.b), o.r));
            BodyCopy.HoleTunnels(root, fillAll);
            fillOne.Clear(); fillOne.Add(rr);
            Apply(fillOne, fillAll);
        }
        // 1.2.91.13 performance check step "no solid insides": the solid meat renderers drawn now
        internal static void FillRenderers(List<Renderer> into)
        {
            foreach (var kv in fills) if (kv.Key != null && kv.Key.enabled) into.Add(kv.Key);
            MeatMesh.Renderers(into);
        }
        internal static void RefreshFills(Transform root)
        {
            MeatMesh.Refresh(root);   // 1.2.91.19
            if (root == null || fills.Count == 0) return;
            List<Renderer> dead = null;
            foreach (var kv in fills)
            {
                if (kv.Key == null) { (dead ??= new List<Renderer>()).Add(kv.Key); continue; }
                if (kv.Value.root == root) Push(kv.Key, root, kv.Value.own);
            }
            if (dead != null) foreach (var d in dead) fills.Remove(d);
        }

        // 1.2.77 Solid insides (experimental): the meat material draws its closed mesh as solid meat minus the tunnels (GoreFlesh
        // GORE_FILL). shape 1: an egg of radii r at the object's middle; 2: a tube a -> b of radius r.x (object space)
        internal static void Fill(Material m, float shape, Vector3 r, Vector3 a, Vector3 b)
        {
            m.EnableKeyword("GORE_FILL");
            m.SetFloat("_InnerOnly", 0f);
            m.SetFloat("_FillShape", shape);
            m.SetVector("_FillR", r); m.SetVector("_FillA", a); m.SetVector("_FillB", b);
            m.SetFloat("_FillRing", 1.6f);
            if (fillLogs++ < 6)
            {
                bool has = false; try { has = m.shader.keywordSpace.FindKeyword("GORE_FILL").isValid; } catch { }
                Plugin.Log.LogInfo($"[Gore] solid insides: shape {shape}, keyword on {m.IsKeywordEnabled("GORE_FILL")}, shader has it {has}, shader {m.shader.name} supported {m.shader.isSupported}, r {r.x:0.000}/{r.y:0.000}/{r.z:0.000}, a {a}, b {b}");
            }
        }
        static int fillLogs;

        // an egg (ellipsoid) of radii x, y (up), z (forward), drawn both sides; uv.x deep (dark flesh, blood)
        // 1.0.29: a thick egg shell: the outer egg (faces out) + the inner egg (faces in). Drawn with inside faces only, it shows only where an
        // opening cuts it, and there it looks solid: the hole's walls are the inner egg seen from inside the shell (meat round the ribcage)
        internal static Mesh Shell(Vector3 outer, Vector3 inner)
        {
            var a = Egg(outer.x, outer.y, outer.z); var b = Egg(inner.x, inner.y, inner.z);
            var v = new List<Vector3>(a.vertices); var n = new List<Vector3>(a.normals); var uv = new List<Vector2>(); a.GetUVs(0, uv);
            var tri = new List<int>(a.triangles);
            int o = v.Count;
            v.AddRange(b.vertices); foreach (var nn in b.normals) n.Add(-nn);
            var uvb = new List<Vector2>(); b.GetUVs(0, uvb); uv.AddRange(uvb);
            var tb = b.triangles;
            for (int i = 0; i < tb.Length; i += 3) { tri.Add(tb[i] + o); tri.Add(tb[i + 2] + o); tri.Add(tb[i + 1] + o); }
            var m = new Mesh { name = "Gore torso muscle" };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds();
            Object.Destroy(a); Object.Destroy(b);
            return m;
        }

        internal static Mesh Egg(float rx, float ry, float rz)
        {
            const int segs = 24, rings = 16;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int k = 0; k <= rings; k++)
                for (int s = 0; s <= segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f, e = (float)k / rings * Mathf.PI;
                    v.Add(new Vector3(Mathf.Sin(e) * Mathf.Cos(a) * rx, Mathf.Cos(e) * ry, Mathf.Sin(e) * Mathf.Sin(a) * rz));
                    uv.Add(new Vector2(0.85f, (float)s / segs));
                }
            int row = segs + 1;
            for (int k = 0; k < rings; k++)
                for (int s = 0; s < segs; s++)
                {
                    int a = k * row + s, b2 = a + 1, c = a + row, d = c + 1;
                    tri.Add(a); tri.Add(b2); tri.Add(c); tri.Add(b2); tri.Add(d); tri.Add(c);
                }
            var m = new Mesh { name = "Gore lining" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }
    }
}
