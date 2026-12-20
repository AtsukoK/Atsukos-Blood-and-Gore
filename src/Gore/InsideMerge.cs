using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.91.34 (user's raid: 54 bodies blown open by explosions, 95 -> 30 fps and it stayed there; testers: half the frame rate).
    // Every opened chest holds ~13 rib and ~32 organ pieces, each a renderer of its own with its own property block (so never drawn
    // together) and a shadow: 54 bodies = 2300 more objects to cull, draw and shadow. Nothing showed it: the pieces carry the model's
    // own names, so the "drawn" line counted them as the game's and the performance check never switched them off.
    // Once an opened body has been left alone for a moment its pieces are drawn as one mesh per spine bone and material, without
    // shadows; the real pieces stay where they are, switched off. A hit, a blast, a cut or a wobble switches them back on first (Touch).
    // Same look: the pattern follows each piece's own points (uv1, the bone shader's _Rest).
    internal static class InsideMerge
    {
        internal sealed class State
        {
            public float Quiet;                     // last time something happened to the insides
            public int Version;                     // counts up with every touch: a job started before it is thrown away
            public bool Busy;
            public List<GameObject> Made;           // the merged meshes shown now (null = the real pieces are shown)
            public readonly List<Renderer> Off = new List<Renderer>();
        }
        sealed class Src { public Vector3[] V, N; public Vector4[] T; public Vector2[] U; public int[][] Tri; }
        sealed class Part { public Src S; public int Sub; public Matrix4x4 M; }
        sealed class Out { public Transform Bone; public Material Mat; public int Layer; public List<Part> Parts = new List<Part>(); public Vector3[] V, N, R; public Vector4[] T; public Vector2[] U; public int[] I; }
        sealed class Job { public GoreBody B; public int Version; public List<Out> Outs; public List<Renderer> From; public volatile bool Done; public Exception Error; }

        static readonly Dictionary<Mesh, Src> sources = new Dictionary<Mesh, Src>();
        static readonly Dictionary<Material, Material> mats = new Dictionary<Material, Material>();
        static readonly List<Job> jobs = new List<Job>();
        static float nextLook; static int logs;
        internal static int Merges, Splits;
        internal static bool On => Plugin.MergeInsides == null || Plugin.MergeInsides.Value;

        // something happens to the insides: the real pieces are drawn again
        internal static void Touch(GoreBody b)
        {
            if (b == null) return;
            var s = b.Insides ?? (b.Insides = new State());
            s.Quiet = Time.time; s.Version++;
            if (s.Made == null) return;
            foreach (var r in s.Off) if (r != null) r.enabled = true;
            s.Off.Clear();
            foreach (var g in s.Made) if (g != null) { g.SetActive(false); b.Made.Remove(g); UnityEngine.Object.Destroy(g); }
            s.Made = null; Splits++;
        }

        // is the merged inside drawn by a camera now? (the switched-off pieces cannot tell)
        internal static bool Merged(GoreBody b, out bool seen)
        {
            seen = false;
            var made = b?.Insides?.Made;
            if (made == null) return false;
            foreach (var g in made) { var r = g != null ? g.GetComponent<Renderer>() : null; if (r != null && r.isVisible) { seen = true; break; } }
            return true;
        }

        internal static void Tick()
        {
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                var j = jobs[i];
                if (!j.Done) continue;
                jobs.RemoveAt(i); j.B.Insides.Busy = false;
                if (j.Error != null) { if (logs++ < 20) Plugin.Log.LogWarning("[Gore] merging insides: " + j.Error.Message); j.B.Insides.Quiet = Time.time + 60f; continue; }
                if (j.B.P == null || j.B.Insides.Version != j.Version || j.B.Torso == null) continue;
                Show(j);
                return;   // one body a frame
            }
            if (Time.time < nextLook || jobs.Count >= 2) return;
            nextLook = Time.time + 0.05f;
            if (Atsuko.BloodFlow.PerfCheck.Running) return;
            float wait = 1.5f + Wobble.Lasts;
            foreach (var b in Cutter.AllBodies())
            {
                if (b.Torso == null || b.P == null) continue;
                var s = b.Insides ?? (b.Insides = new State { Quiet = Time.time });
                if (!On) { if (s.Made != null) { Touch(b); return; } continue; }
                if (s.Made != null || s.Busy || Time.time - s.Quiet < wait) continue;
                if (Begin(b, s)) return;
                s.Quiet = Time.time + 30f;   // nothing to merge: looked at again later
            }
        }

        static Src Source(Mesh m)
        {
            if (sources.TryGetValue(m, out var s)) return s;
            if (!m.isReadable) return sources[m] = null;
            int n = m.vertexCount;
            s = new Src { V = m.vertices, N = m.normals, T = m.tangents, U = m.uv, Tri = new int[m.subMeshCount][] };
            if (s.N.Length != n || n == 0) return sources[m] = null;
            for (int i = 0; i < s.Tri.Length; i++) s.Tri[i] = m.GetTriangles(i);
            return sources[m] = s;
        }

        static bool Begin(GoreBody b, State s)
        {
            var outs = new Dictionary<(Transform, Material), Out>(); var from = new List<Renderer>();
            foreach (var t in b.Torso.Ribs.Concat(b.Torso.Organs))
            {
                if (t == null || t.parent == null || !t.gameObject.activeInHierarchy) continue;
                var r = t.GetComponent<MeshRenderer>(); var mf = t.GetComponent<MeshFilter>();
                if (r == null || !r.enabled || mf == null || mf.sharedMesh == null) continue;
                var src = Source(mf.sharedMesh); if (src == null) continue;
                var ms = r.sharedMaterials; if (ms.Length == 0 || ms.Any(x => x == null)) continue;
                var M = t.parent.worldToLocalMatrix * t.localToWorldMatrix;
                for (int i = 0; i < src.Tri.Length; i++)
                {
                    var key = (t.parent, ms[Mathf.Min(i, ms.Length - 1)]);
                    if (!outs.TryGetValue(key, out var o)) outs[key] = o = new Out { Bone = key.Item1, Mat = key.Item2, Layer = t.gameObject.layer };
                    o.Parts.Add(new Part { S = src, Sub = i, M = M });
                }
                from.Add(r);
            }
            if (from.Count < 4) return false;
            s.Busy = true;
            var j = new Job { B = b, Version = s.Version, Outs = outs.Values.ToList(), From = from };
            jobs.Add(j);
            ThreadPool.QueueUserWorkItem(_ => { try { foreach (var o in j.Outs) Build(o); } catch (Exception e) { j.Error = e; } j.Done = true; });
            return true;
        }

        // any thread: only arrays
        static void Build(Out o)
        {
            var V = new List<Vector3>(); var N = new List<Vector3>(); var R = new List<Vector3>(); var T = new List<Vector4>(); var U = new List<Vector2>(); var I = new List<int>();
            foreach (var p in o.Parts)
            {
                var s = p.S; var M = p.M; var nm = M.inverse.transpose;
                float flip = M.determinant < 0f ? -1f : 1f;
                var map = new int[s.V.Length]; for (int i = 0; i < map.Length; i++) map[i] = -1;
                var tri = s.Tri[p.Sub];
                for (int k = 0; k < tri.Length; k++)
                {
                    int v = tri[flip < 0f ? k - k % 3 + (2 - k % 3) : k];
                    if (map[v] < 0)
                    {
                        map[v] = V.Count;
                        V.Add(M.MultiplyPoint3x4(s.V[v])); N.Add(nm.MultiplyVector(s.N[v]).normalized); R.Add(s.V[v]);
                        if (s.T.Length == s.V.Length) { var t = s.T[v]; var d = M.MultiplyVector(new Vector3(t.x, t.y, t.z)).normalized; T.Add(new Vector4(d.x, d.y, d.z, t.w * flip)); }
                        else T.Add(new Vector4(1f, 0f, 0f, 1f));
                        U.Add(s.U.Length == s.V.Length ? s.U[v] : Vector2.zero);
                    }
                    I.Add(map[v]);
                }
            }
            o.V = V.ToArray(); o.N = N.ToArray(); o.R = R.ToArray(); o.T = T.ToArray(); o.U = U.ToArray(); o.I = I.ToArray();
        }

        static Material Rest(Material m)
        {
            if (!mats.TryGetValue(m, out var c) || c == null) mats[m] = c = new Material(m) { name = m.name + " (merged)" };
            else c.CopyPropertiesFromMaterial(m);   // its settings may have changed since
            c.SetFloat("_Rest", 1f);
            return c;
        }

        static void Show(Job j)
        {
            var w = System.Diagnostics.Stopwatch.StartNew();
            var s = j.B.Insides; var made = new List<GameObject>(); int verts = 0;
            foreach (var o in j.Outs)
            {
                if (o.Bone == null || o.V.Length == 0) continue;
                var m = new Mesh { name = "Gore insides" };
                if (o.V.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.vertices = o.V; m.normals = o.N; m.tangents = o.T; m.uv = o.U; m.SetUVs(1, o.R); m.triangles = o.I;
                m.RecalculateBounds(); m.UploadMeshData(true);
                var g = new GameObject("Gore insides (merged)") { layer = o.Layer };
                g.transform.SetParent(o.Bone, false);
                g.AddComponent<MeshFilter>().sharedMesh = m; OwnedMesh.Own(g, m);
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = Rest(o.Mat); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                made.Add(g); j.B.Made.Add(g); verts += o.V.Length;
            }
            foreach (var r in j.From) if (r != null && r.enabled) { r.enabled = false; s.Off.Add(r); }
            s.Made = made; Merges++;
            if (logs++ < 60) Plugin.Detail($"[Gore] insides merged on {j.B.P?.Profile?.Nickname}: {j.From.Count} pieces -> {made.Count} ({verts} points), {w.Elapsed.TotalMilliseconds:0.0} ms");
        }
    }
}
