using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.91.37 (perf check, 53 blown-open bodies: 262 stumps + 258 cut faces + 520 bones in them, each its own renderer and the
    // stumps / faces each their own material: about 1,000 separate draws). Stumps, cut faces and their bones that have lain still
    // for a moment are drawn as a few merged meshes per 4 m cell and look (same look: each piece keeps its own place, seed, size and
    // normal in the merged mesh, the flesh / bone shaders' _Rest); the real pieces stay where they are, switched off. Every frame
    // each merged piece is checked: moved, gone, or switched on by anything else, and its cell's merge is undone at once.
    internal static class PieceMerge
    {
        sealed class Piece
        {
            public Renderer R; public Transform T; public MeshFilter F;
            public Matrix4x4 M;            // localToWorld when last looked at
            public float StillSince;
            public Group G;                 // merged into (null = drawn itself)
            public bool Child;              // a bone in a stump / face: moves only with it (1.2.91.39: not checked itself)
        }
        sealed class Group { public readonly List<Piece> Pieces = new List<Piece>(); public readonly List<GameObject> Made = new List<GameObject>(); public bool Dead; public int Id; }
        sealed class Src { public Vector3[] V, N; public Vector4[] T; public Vector2[] U; public int[][] Tri; }
        sealed class Part { public Src S; public int Sub; public Matrix4x4 M; public float Seed, Scale; }
        sealed class Out { public Material Mat; public int Layer; public readonly List<Part> Parts = new List<Part>(); public Vector3[] V, N; public Vector4[] T, U1, U2; public Vector2[] U; public int[] I; }
        sealed class Job { public Group G; public Vector3 Origin; public List<Out> Outs; public volatile bool Done; public Exception Error; }

        static readonly List<Piece> pieces = new List<Piece>();
        static readonly Dictionary<Renderer, Piece> byR = new Dictionary<Renderer, Piece>();
        static readonly List<Group> groups = new List<Group>();
        static readonly List<Job> jobs = new List<Job>();
        static readonly Dictionary<Mesh, Src> shared = new Dictionary<Mesh, Src>();   // the bone model's mesh (one for all)
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static float nextScan, nextClean; static int logs, groupIds;
        internal static int Merges, Splits, PiecesMerged;
        const float Cell = 4f, Quiet = 2f;

        internal static bool On => Plugin.MergePieces == null || Plugin.MergePieces.Value;

        // a stump, cut face or bone was made (Stump.cs)
        internal static void Add(GameObject g)
        {
            if (g == null) return;
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r == null || byR.ContainsKey(r)) continue;
                var p = new Piece { R = r, T = r.transform, F = r.GetComponent<MeshFilter>(), StillSince = Time.time };
                for (var up = p.T.parent; up != null && !p.Child; up = up.parent) if (up.name.StartsWith("Gore stump") || up.name.StartsWith("Gore cut face")) p.Child = true;
                p.M = p.T.localToWorldMatrix; p.T.hasChanged = false;
                pieces.Add(p); byR[r] = p;
            }
        }

        // 1.2.91.37 (80 bodies: this check 1.25 ms a frame reading every piece's matrix): only a transform Unity marks as changed
        // (itself or a parent) is read; these are our own objects, nobody else clears the mark
        static bool Moved(Piece p)
        {
            if (!p.T.hasChanged) return false;
            p.T.hasChanged = false;
            var m = p.T.localToWorldMatrix;
            if (Same(m, p.M)) return false;
            p.M = m; return true;
        }
        static bool Same(Matrix4x4 a, Matrix4x4 b)
        {
            const float e = 1e-5f;
            return Mathf.Abs(a.m03 - b.m03) < e && Mathf.Abs(a.m13 - b.m13) < e && Mathf.Abs(a.m23 - b.m23) < e
                && Mathf.Abs(a.m00 - b.m00) < e && Mathf.Abs(a.m10 - b.m10) < e && Mathf.Abs(a.m20 - b.m20) < e
                && Mathf.Abs(a.m01 - b.m01) < e && Mathf.Abs(a.m11 - b.m11) < e && Mathf.Abs(a.m21 - b.m21) < e;
        }

        static void Split(Group g)
        {
            if (g.Dead) return;
            g.Dead = true; Splits++;
            foreach (var p in g.Pieces)
            {
                p.G = null; p.StillSince = Time.time;
                if (p.R != null) { p.R.enabled = true; p.M = p.T.localToWorldMatrix; p.T.hasChanged = false; }
            }
            foreach (var o in g.Made) if (o != null) { o.SetActive(false); UnityEngine.Object.Destroy(o); }
            g.Made.Clear();
            groups.Remove(g);
        }

        internal static void SplitAll() { for (int i = groups.Count - 1; i >= 0; i--) Split(groups[i]); }

        internal static void Tick()
        {
            // the merged pieces: one moved, went, or was switched on by someone else -> its cell's merge is undone
            // 1.2.91.39 (82 bodies: 0.7 ms): each frame only the stumps / faces themselves (their bones move with them); whether a
            // piece was switched on again by something else or removed, every 8th frame of a cell
            int fc = Time.frameCount;
            for (int i = groups.Count - 1; i >= 0; i--)
            {
                var g = groups[i];
                bool full = (fc + g.Id) % 8 == 0;
                if (!full && (fc + g.Id) % 2 != 0) continue;   // 1.2.91.45: the stumps / faces every 2nd frame (0.6 ms a frame with 73 bodies)
                foreach (var p in g.Pieces)
                {
                    if (p.Child && !full) continue;
                    if (p.T == null || p.R == null || full && p.R.enabled || Moved(p)) { Split(g); break; }
                }
            }
            if (!On) { if (groups.Count > 0) SplitAll(); return; }
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                var j = jobs[i];
                if (!j.Done) continue;
                jobs.RemoveAt(i);
                if (j.Error != null) { if (logs++ < 20) Plugin.Log.LogWarning("[Gore] merging stumps: " + j.Error.Message); foreach (var p in j.G.Pieces) { p.G = null; p.StillSince = Time.time + 60f; } continue; }
                Show(j);
                return;   // one a frame
            }
            if (Time.time < nextScan || jobs.Count > 0 || Atsuko.BloodFlow.PerfCheck.Running) return;
            nextScan = Time.time + 0.25f;
            if (Time.time >= nextClean)
            {
                nextClean = Time.time + 10f;
                for (int i = pieces.Count - 1; i >= 0; i--) if (pieces[i].R == null && pieces[i].G == null) { byR.Remove(pieces[i].R); pieces.RemoveAt(i); }
                var dead = new List<Renderer>(); foreach (var k in byR.Keys) if (k == null) dead.Add(k); foreach (var k in dead) byR.Remove(k);
            }
            // still pieces by cell
            float now = Time.time;
            Dictionary<(int, int, int), List<Piece>> cells = null;
            foreach (var p in pieces)
            {
                if (p.G != null || p.R == null || !p.R.enabled || !p.R.gameObject.activeInHierarchy) continue;
                if (p.F == null || p.F.sharedMesh == null) continue;   // a torn stump still being made
                if (Moved(p)) { p.StillSince = now; continue; }
                var m = p.M;
                if (now - p.StillSince < Quiet) continue;
                if (p.R.HasPropertyBlock()) continue;   // something of its own on it (holes, wobble): left alone
                var c = ((int)Mathf.Floor(m.m03 / Cell), (int)Mathf.Floor(m.m13 / Cell), (int)Mathf.Floor(m.m23 / Cell));
                if (cells == null) cells = new Dictionary<(int, int, int), List<Piece>>();
                if (!cells.TryGetValue(c, out var l)) cells[c] = l = new List<Piece>();
                l.Add(p);
            }
            if (cells == null) return;
            foreach (var kv in cells)
            {
                if (kv.Value.Count < 6) continue;   // not worth it
                if (Begin(kv.Value, new Vector3((kv.Key.Item1 + 0.5f) * Cell, (kv.Key.Item2 + 0.5f) * Cell, (kv.Key.Item3 + 0.5f) * Cell))) return;   // one a scan
            }
        }

        // what a material is drawn with, as the merged one needs it (flesh: everything but the seed and size, which go per point)
        static string Key(Material m, out bool flesh)
        {
            flesh = Plugin.Flesh != null && m.shader == Plugin.Flesh;
            if (!flesh) return "m" + m.GetInstanceID();
            var t = m.HasProperty("_MusTex") ? m.GetTexture("_MusTex") : null;
            return $"f{m.GetFloat("_Kind")}|{m.GetFloat("_BoneR")}|{m.GetFloat("_Torn")}|{m.GetFloat("_MusOn")}|{(t != null ? t.GetInstanceID() : 0)}|{m.GetVector("_MusGain")}|{m.GetVector("_LookTint")}|{m.GetFloat("_Bump")}|{m.GetFloat("_InnerOnly")}|{m.IsKeywordEnabled("GORE_FILL")}";
        }

        static Material Merged(string key, Material m)
        {
            if (!mats.TryGetValue(key, out var c) || c == null) mats[key] = c = new Material(m) { name = m.name.Replace(" (merged)", "") + " (merged)" };
            c.SetFloat("_Rest", 1f);
            return c;
        }

        static Src Read(Mesh m, bool keep)
        {
            if (keep && shared.TryGetValue(m, out var s)) return s;
            if (!m.isReadable) { if (keep) shared[m] = null; return null; }
            int n = m.vertexCount;
            s = new Src { V = m.vertices, N = m.normals, T = m.tangents, U = m.uv, Tri = new int[m.subMeshCount][] };
            if (s.N.Length != n || n == 0) s = null;
            else for (int i = 0; i < s.Tri.Length; i++) s.Tri[i] = m.GetTriangles(i);
            if (keep) shared[m] = s;
            return s;
        }

        static bool Begin(List<Piece> list, Vector3 origin)
        {
            var outs = new Dictionary<string, Out>();
            var g = new Group { Id = ++groupIds };
            foreach (var p in list)
            {
                var mesh = p.F.sharedMesh;
                var ms = p.R.sharedMaterials; if (ms.Length == 0) continue;
                bool ok = true; foreach (var x in ms) if (x == null || !x.HasProperty("_Rest")) { ok = false; break; }
                if (!ok) continue;
                // the bone model's mesh is the same for every bone: read once; a stump's own mesh each time
                var src = Read(mesh, !OwnedMesh.Owns(p.R.gameObject, mesh)); if (src == null) continue;
                var M = Matrix4x4.Translate(-origin) * p.M;
                for (int i = 0; i < src.Tri.Length; i++)
                {
                    var mat = ms[Mathf.Min(i, ms.Length - 1)];
                    string key = Key(mat, out bool flesh) + "|" + p.R.gameObject.layer;
                    if (!outs.TryGetValue(key, out var o)) outs[key] = o = new Out { Mat = Merged(key, mat), Layer = p.R.gameObject.layer };
                    o.Parts.Add(new Part { S = src, Sub = i, M = M, Seed = flesh ? mat.GetFloat("_Seed") : 0f, Scale = flesh ? mat.GetFloat("_Scale") : 0f });
                }
                g.Pieces.Add(p);
            }
            if (g.Pieces.Count < 6) return false;
            foreach (var p in g.Pieces) p.G = g;   // taken: not scanned again until this is shown or thrown away
            var j = new Job { G = g, Origin = origin, Outs = new List<Out>(outs.Values) };
            jobs.Add(j);
            ThreadPool.QueueUserWorkItem(_ => { try { foreach (var o in j.Outs) Build(o); } catch (Exception e) { j.Error = e; } j.Done = true; });
            return true;
        }

        // any thread: only arrays. uv1 = the piece's own point + seed, uv2 = its own normal + size (the shaders' _Rest)
        static void Build(Out o)
        {
            var V = new List<Vector3>(); var N = new List<Vector3>(); var T = new List<Vector4>(); var U = new List<Vector2>();
            var U1 = new List<Vector4>(); var U2 = new List<Vector4>(); var I = new List<int>();
            foreach (var p in o.Parts)
            {
                var s = p.S; var M = p.M; var nm = M.inverse.transpose;
                bool flip = M.determinant < 0f;
                var map = new int[s.V.Length]; for (int i = 0; i < map.Length; i++) map[i] = -1;
                var tri = s.Tri[p.Sub];
                for (int k = 0; k < tri.Length; k++)
                {
                    int v = tri[flip ? k - k % 3 + (2 - k % 3) : k];
                    if (map[v] < 0)
                    {
                        map[v] = V.Count;
                        var lv = s.V[v]; var ln = s.N[v];
                        V.Add(M.MultiplyPoint3x4(lv)); N.Add(nm.MultiplyVector(ln).normalized);
                        if (s.T != null && s.T.Length == s.V.Length) { var t = s.T[v]; var d = M.MultiplyVector(new Vector3(t.x, t.y, t.z)).normalized; T.Add(new Vector4(d.x, d.y, d.z, flip ? -t.w : t.w)); }
                        else T.Add(new Vector4(1f, 0f, 0f, 1f));
                        U.Add(s.U != null && s.U.Length == s.V.Length ? s.U[v] : Vector2.zero);
                        U1.Add(new Vector4(lv.x, lv.y, lv.z, p.Seed));
                        U2.Add(new Vector4(ln.x, ln.y, ln.z, p.Scale));
                    }
                    I.Add(map[v]);
                }
            }
            o.V = V.ToArray(); o.N = N.ToArray(); o.T = T.ToArray(); o.U = U.ToArray(); o.U1 = U1.ToArray(); o.U2 = U2.ToArray(); o.I = I.ToArray();
        }

        static void Show(Job j)
        {
            var g = j.G;
            // anything changed while it was built: nothing shown, looked at again
            foreach (var p in g.Pieces)
                if (p.R == null || p.T == null || !p.R.enabled || Moved(p)) { foreach (var q in g.Pieces) { q.G = null; q.StillSince = Time.time; } return; }
            int verts = 0;
            foreach (var o in j.Outs)
            {
                if (o.V == null || o.V.Length == 0) continue;
                var m = new Mesh { name = "Gore merged pieces" };
                if (o.V.Length > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.vertices = o.V; m.normals = o.N; m.tangents = o.T; m.uv = o.U;
                m.SetUVs(1, new List<Vector4>(o.U1)); m.SetUVs(2, new List<Vector4>(o.U2));
                m.triangles = o.I;
                m.RecalculateBounds(); m.UploadMeshData(true);
                var go = new GameObject("Gore merged pieces") { layer = o.Layer };
                go.transform.position = j.Origin;
                go.AddComponent<MeshFilter>().sharedMesh = m; OwnedMesh.Own(go, m);
                var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = o.Mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                g.Made.Add(go); verts += o.V.Length;
            }
            foreach (var p in g.Pieces) p.R.enabled = false;
            groups.Add(g); Merges++; PiecesMerged += g.Pieces.Count;
            if (logs++ < 40) Plugin.Detail($"[Gore] stumps merged: {g.Pieces.Count} pieces -> {g.Made.Count} meshes ({verts} points)");
        }

        internal static string Summary() => $"stumps merged: {groups.Count} cells now, {Merges} merges, {Splits} undone, pieces merged so far {PiecesMerged}";
    }
}
