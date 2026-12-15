// Atsuko's Gore: mesh work shared by the plugin (src/, compiled in) and the Unity preview (this project).
// Plain UnityEngine only.
using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    public static partial class GoreMesh
    {
        static float Hash(Vector3 p, float seed)
        {
            float h = Mathf.Sin(Vector3.Dot(p, new Vector3(127.1f, 311.7f, 74.7f)) + seed * 17.13f) * 43758.5453f;
            return h - Mathf.Floor(h);
        }

        // smooth noise 0..1 over space (cell size 1)
        public static float Noise(Vector3 p, float seed)
        {
            Vector3 i = new Vector3(Mathf.Floor(p.x), Mathf.Floor(p.y), Mathf.Floor(p.z));
            Vector3 f = p - i;
            f = new Vector3(f.x * f.x * (3 - 2 * f.x), f.y * f.y * (3 - 2 * f.y), f.z * f.z * (3 - 2 * f.z));
            float n000 = Hash(i, seed), n100 = Hash(i + Vector3.right, seed), n010 = Hash(i + Vector3.up, seed), n110 = Hash(i + new Vector3(1, 1, 0), seed);
            float n001 = Hash(i + Vector3.forward, seed), n101 = Hash(i + new Vector3(1, 0, 1), seed), n011 = Hash(i + new Vector3(0, 1, 1), seed), n111 = Hash(i + Vector3.one, seed);
            float x00 = Mathf.Lerp(n000, n100, f.x), x10 = Mathf.Lerp(n010, n110, f.x), x01 = Mathf.Lerp(n001, n101, f.x), x11 = Mathf.Lerp(n011, n111, f.x);
            return Mathf.Lerp(Mathf.Lerp(x00, x10, f.y), Mathf.Lerp(x01, x11, f.y), f.z);
        }

        // 1.0.31 (user: cuts were very jagged): a CLEAN hole. The old CutHole dropped every triangle that touched the ragged ball, so
        // the edge was a saw of whole triangles. Here every triangle across the edge is split where the edge crosses it (new vertices
        // on its sides, all of their data blended: uvs, normals, tangents, colours, bone weights, blend shapes), so the edge is a
        // smooth line through the mesh. The ball: radius r with a gentle wobble ('rough' = +- share of r, low frequency).
        public static int CutHoleClean(Mesh mesh, Vector3[] worldVerts, Vector3 p, float r, float seed, float rough)
        {
            float sc = Mathf.Max(r * 1.1f, 1e-3f);
            // 1.0.85: big triangles round the edge are split first, so the hole is round where the mesh is coarse
            // 1.0.88 (user: stutter while cutting): refine + cut in memory, ONE mesh write (was two), none when nothing is cut
            return RefineAndCut(mesh, worldVerts, w => Mathf.Abs((w - p).magnitude - r) - r * rough, RefineEdge(r),
                w => (w - p).magnitude - r * (1f + rough * 2f * (Noise(w / sc, seed) - 0.5f)), r * (1.5f + rough), p);
        }

        // a clean tube through something thick (gear): within 'inward' behind p to 2 cm in front, round the line along n
        public static int CutTubeClean(Mesh mesh, Vector3[] worldVerts, Vector3 p, Vector3 n, float r, float inward, float seed, float rough)
        {
            float sc = Mathf.Max(r * 1.1f, 1e-3f);
            // 1.0.85 (user: gear showed the wound's outline but the hole came out ragged / partly or not at all): gear is coarse (a
            // vest panel can be one 15 cm triangle), and a cut only reaches triangles with a corner inside the circle. Big
            // triangles round the tube's edge are split first (shared edges, so no cracks), so the hole is cut round every time.
            return RefineAndCut(mesh, worldVerts, w =>
            {
                Vector3 d = w - p; float along = Vector3.Dot(d, n);
                float band = Mathf.Abs((d - n * along).magnitude - r) - r * rough;
                return Mathf.Max(band, Mathf.Max(along - 0.02f, -inward - along));
            }, RefineEdge(r), w =>
            {
                Vector3 d = w - p; float along = Vector3.Dot(d, n);
                if (along < -inward || along > 0.02f) return 1f;
                return (d - n * along).magnitude - r * (1f + rough * 2f * (Noise(w / sc, seed) - 0.5f));
            }, -1f, p);
        }

        // 1.0.89: set round cuts of far LOD levels (seen only from afar): the edge is not refined first
        public static bool NoRefine;
        // 1.0.91: where a cut's time goes (added up; the caller reads and resets them)
        public static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        public static double TRefine, TClip, TWrite;
        public static int CacheHits;
        // 1.0.91: every vertex channel of a cut mesh, kept after its write, so the next cut on it appends to these instead of reading
        // the whole mesh back out of Unity. Dropped when the vertex count no longer matches (something else changed the mesh) or by Forget.
        public static bool KeepData = true;
        internal sealed class Chan
        {
            public int N;
            public List<Vector3> pos, nrm; public List<Vector4> tan; public List<Color> col;
            public List<Vector4>[] uvs = new List<Vector4>[8]; public int[] dims = new int[8];
            public bool hasN, hasT, hasC, hasW; public int maxB;
            public List<byte> cnt; public List<BoneWeight1> all; public List<int> st;
            public Matrix4x4[] bind; public UnityEngine.Rendering.VertexAttributeDescriptor[] layout;
            public string[] bsNames; public List<(float w, Vector3[] dv, Vector3[] dn, Vector3[] dt)>[] bsFrames;
        }
        static readonly Dictionary<Mesh, Chan> chans = new Dictionary<Mesh, Chan>();
        static readonly List<Mesh> chanOrder = new List<Mesh>();
        const int ChanMax = 32;
        public static void Forget(Mesh m) { if (m != null && chans.Remove(m)) chanOrder.Remove(m); }
        static void Keep(Mesh m, Chan c)
        {
            if (!chans.ContainsKey(m)) chanOrder.Add(m); else { chanOrder.Remove(m); chanOrder.Add(m); }
            chans[m] = c;
            // drop meshes that are gone, then the oldest past the cap
            for (int i = chanOrder.Count - 1; i >= 0; i--) if (chanOrder[i] == null) { chans.Remove(chanOrder[i]); chanOrder.RemoveAt(i); }
            while (chanOrder.Count > ChanMax) { chans.Remove(chanOrder[0]); chanOrder.RemoveAt(0); }
        }
        static Chan Read(Mesh mesh, int n0, int nn)
        {
            var c = new Chan { N = n0 };
            c.pos = new List<Vector3>(nn); mesh.GetVertices(c.pos);
            c.nrm = new List<Vector3>(nn); mesh.GetNormals(c.nrm); c.hasN = c.nrm.Count == n0;
            c.tan = new List<Vector4>(nn); mesh.GetTangents(c.tan); c.hasT = c.tan.Count == n0;
            c.col = new List<Color>(nn); mesh.GetColors(c.col); c.hasC = c.col.Count == n0;
            for (int ch = 0; ch < 8; ch++)
            {
                var attr = (UnityEngine.Rendering.VertexAttribute)((int)UnityEngine.Rendering.VertexAttribute.TexCoord0 + ch);
                if (!mesh.HasVertexAttribute(attr)) continue;
                var l = new List<Vector4>(nn); mesh.GetUVs(ch, l);
                if (l.Count == n0) { c.uvs[ch] = l; c.dims[ch] = mesh.GetVertexAttributeDimension(attr); }
            }
            c.layout = mesh.GetVertexAttributes();
            {
                var nb = mesh.GetBonesPerVertex();
                if (nb.Length == n0)
                {
                    var bpv = nb.ToArray(); var allW = mesh.GetAllBoneWeights().ToArray();
                    c.st = new List<int>(nn); c.cnt = new List<byte>(bpv); c.all = new List<BoneWeight1>(allW);
                    int o = 0; for (int i = 0; i < n0; i++) { c.st.Add(o); o += bpv[i]; if (bpv[i] > c.maxB) c.maxB = bpv[i]; }
                    if (o != allW.Length) c.cnt = null;
                }
            }
            c.hasW = c.cnt != null && c.maxB > 0;
            c.bind = mesh.bindposes;
            int bsc = mesh.blendShapeCount;
            c.bsNames = new string[bsc]; c.bsFrames = new List<(float, Vector3[], Vector3[], Vector3[])>[bsc];
            for (int k = 0; k < bsc; k++)
            {
                c.bsNames[k] = mesh.GetBlendShapeName(k);
                c.bsFrames[k] = new List<(float, Vector3[], Vector3[], Vector3[])>();
                for (int f = 0; f < mesh.GetBlendShapeFrameCount(k); f++)
                {
                    var dv = new Vector3[n0]; var dn = new Vector3[n0]; var dt = new Vector3[n0];
                    mesh.GetBlendShapeFrameVertices(k, f, dv, dn, dt);
                    c.bsFrames[k].Add((mesh.GetBlendShapeFrameWeight(k, f), dv, dn, dt));
                }
            }
            return c;
        }

        static int RefineAndCut(Mesh mesh, Vector3[] wv, System.Func<Vector3, float> band, float maxEdge,
            System.Func<Vector3, float> sd, float reach, Vector3 near)
        {
            int n0 = wv.Length;
            if (mesh == null || mesh.vertexCount != n0) return 0;
            int subs = mesh.subMeshCount;
            var tris = new List<int>[subs];
            for (int s = 0; s < subs; s++) tris[s] = new List<int>(mesh.GetTriangles(s));
            var P = new List<Vector3>(wv);
            var newFrom = new List<(int a, int b, float t)>();
            double t0 = Clock.Elapsed.TotalMilliseconds;
            if (!NoRefine) RefineCore(P, tris, newFrom, band, maxEdge);
            double t1 = Clock.Elapsed.TotalMilliseconds; TRefine += t1 - t0;
            int changed = ClipCore(P, tris, newFrom, sd, reach, near);
            double t2 = Clock.Elapsed.TotalMilliseconds; TClip += t2 - t1;
            if (changed == 0) return 0;       // the refining is thrown away: the mesh is not touched
            if (newFrom.Count == 0) { for (int s = 0; s < subs; s++) mesh.SetTriangles(tris[s], s, false); TWrite += Clock.Elapsed.TotalMilliseconds - t2; return changed; }
            Write(mesh, n0, newFrom, tris);
            TWrite += Clock.Elapsed.TotalMilliseconds - t2;
            return changed;
        }

        // 1.0.92 (log: refine 61% + clip 16% of all cutting time, gear holes up to 37 ms in one frame): a cut in three parts.
        // Begin (main thread): copies the triangle lists and the baked points. Run (ANY thread): refine + clip on those copies only
        // (plain math, no Unity objects). End (main thread): checks the mesh is still the one the copies came from, then writes it.
        // Same result as CutTubeClean / CutHoleClean (RefineTest checks it).
        public sealed class CutJob
        {
            public Mesh Mesh; public int N0; public int[] IndexCounts;
            public List<Vector3> P; public List<int>[] Tris; public List<(int a, int b, float t)> NewFrom;
            public System.Func<Vector3, float> Band, Sd; public float MaxEdge, Reach; public Vector3 Near; public bool NoRefine;
            public int Changed, Frame; public double MsBegin, MsRefine, MsClip, MsWrite;
            public System.Exception Error;
            // perf branch: the mesh's kept channels taken at Begin (null = none kept); the new vertices are blended on the thread (Pr)
            internal Chan C; internal Prep Pr; public double MsPrep; public bool Kept => C != null;
            volatile bool done; public bool Done => done; internal void MarkDone() { done = true; }
        }

        public static CutJob BeginTube(Mesh mesh, Vector3[] wv, Vector3 p, Vector3 n, float r, float inward, float seed, float rough)
        {
            float sc = Mathf.Max(r * 1.1f, 1e-3f);
            return Begin(mesh, wv, w =>
            {
                Vector3 d = w - p; float along = Vector3.Dot(d, n);
                float band = Mathf.Abs((d - n * along).magnitude - r) - r * rough;
                return Mathf.Max(band, Mathf.Max(along - 0.02f, -inward - along));
            }, RefineEdge(r), w =>
            {
                Vector3 d = w - p; float along = Vector3.Dot(d, n);
                if (along < -inward || along > 0.02f) return 1f;
                return (d - n * along).magnitude - r * (1f + rough * 2f * (Noise(w / sc, seed) - 0.5f));
            }, -1f, p);
        }

        public static CutJob BeginHole(Mesh mesh, Vector3[] wv, Vector3 p, float r, float seed, float rough)
        {
            float sc = Mathf.Max(r * 1.1f, 1e-3f);
            return Begin(mesh, wv, w => Mathf.Abs((w - p).magnitude - r) - r * rough, RefineEdge(r),
                w => (w - p).magnitude - r * (1f + rough * 2f * (Noise(w / sc, seed) - 0.5f)), r * (1.5f + rough), p);
        }

        static CutJob Begin(Mesh mesh, Vector3[] wv, System.Func<Vector3, float> band, float maxEdge, System.Func<Vector3, float> sd, float reach, Vector3 near)
        {
            double t0 = Clock.Elapsed.TotalMilliseconds;
            int n0 = wv.Length;
            if (mesh == null || mesh.vertexCount != n0) return null;
            int subs = mesh.subMeshCount;
            var j = new CutJob { Mesh = mesh, N0 = n0, Tris = new List<int>[subs], IndexCounts = new int[subs], P = new List<Vector3>(wv),
                NewFrom = new List<(int a, int b, float t)>(), Band = band, MaxEdge = maxEdge, Sd = sd, Reach = reach, Near = near, NoRefine = NoRefine };
            for (int s = 0; s < subs; s++) { j.Tris[s] = new List<int>(mesh.GetTriangles(s)); j.IndexCounts[s] = j.Tris[s].Count; }
            // perf branch: the kept channels go with the job (out of the cache while it runs: a cut on the main thread meanwhile reads
            // the mesh afresh, and this job then sees the mesh changed and is dropped)
            if (KeepData && chans.TryGetValue(mesh, out var kc) && kc.N == n0) { j.C = kc; chans.Remove(mesh); chanOrder.Remove(mesh); }
            j.MsBegin = Clock.Elapsed.TotalMilliseconds - t0;
            return j;
        }

        // any thread; never throws (the error is kept on the job)
        public static void Run(CutJob j)
        {
            try
            {
                var w = System.Diagnostics.Stopwatch.StartNew();
                if (!j.NoRefine) RefineCore(j.P, j.Tris, j.NewFrom, j.Band, j.MaxEdge);
                j.MsRefine = w.Elapsed.TotalMilliseconds;
                j.Changed = ClipCore(j.P, j.Tris, j.NewFrom, j.Sd, j.Reach, j.Near);
                j.MsClip = w.Elapsed.TotalMilliseconds - j.MsRefine;
                // perf branch: new vertices blended here too (plain lists), so End only hands the result to Unity
                if (j.C != null && j.Changed > 0 && j.NewFrom.Count > 0)
                {
                    j.Pr = Blend(j.C, j.N0, j.NewFrom);
                    j.MsPrep = w.Elapsed.TotalMilliseconds - j.MsRefine - j.MsClip;
                }
            }
            catch (System.Exception e) { j.Error = e; j.Changed = 0; }
            finally { j.MarkDone(); }
        }

        // main thread. Returns the triangles cut, 0 = nothing cut, -1 = the mesh changed meanwhile (nothing written: cut it again)
        public static int End(CutJob j)
        {
            var mesh = j.Mesh;
            // perf branch: kept channels not blended into (nothing cut, or no new vertices) go back to the cache when the mesh is unchanged
            bool same = mesh != null && mesh.vertexCount == j.N0 && mesh.subMeshCount == j.IndexCounts.Length;
            if (same) for (int s = 0; s < j.IndexCounts.Length; s++) if (mesh.GetIndexCount(s) != (uint)j.IndexCounts[s]) { same = false; break; }
            void GiveBack() { if (j.C != null && j.Pr == null && j.Error == null && same && j.C.N == j.N0 && !chans.ContainsKey(mesh)) Keep(mesh, j.C); j.C = null; }
            if (j.Error != null || j.Changed == 0) { GiveBack(); return 0; }
            if (mesh == null) return 0;
            if (!same) { j.C = null; return -1; }
            double t0 = Clock.Elapsed.TotalMilliseconds;
            if (j.NewFrom.Count == 0) { for (int s = 0; s < j.Tris.Length; s++) mesh.SetTriangles(j.Tris[s], s, false); GiveBack(); }
            else if (j.Pr != null) { chans.Remove(mesh); chanOrder.Remove(mesh); CacheHits++; Upload(mesh, j.C, j.Pr, j.Tris); j.C = null; j.Pr = null; }
            else { j.C = null; Write(mesh, j.N0, j.NewFrom, j.Tris); }
            j.MsWrite = Clock.Elapsed.TotalMilliseconds - t0;
            return j.Changed;
        }

        // cuts away where sd(world) < 0. reach > 0: only vertices within reach of 'near' are looked at (others count as outside).
        // Returns the triangles that went or were split.
        public static int ClipCut(Mesh mesh, Vector3[] wv, System.Func<Vector3, float> sd, float reach, Vector3 near)
            => RefineAndCut(mesh, wv, null, 0f, sd, reach, near);

        // the cut on lists in memory: P = world points (new ones appended), tris = per-submesh index lists (replaced), newFrom =
        // how each vertex past the mesh's own came about (appended)
        internal static int ClipCore(List<Vector3> P, List<int>[] tris, List<(int a, int b, float t)> newFrom, System.Func<Vector3, float> sd, float reach, Vector3 near)
        {
            int nv = P.Count;
            var d = new float[nv]; bool anyIn = false; float reach2 = reach * reach;
            for (int i = 0; i < nv; i++)
            {
                if (reach > 0f && (P[i] - near).sqrMagnitude > reach2) { d[i] = 1f; continue; }
                d[i] = sd(P[i]);
                if (d[i] < 0f) anyIn = true;
            }
            if (!anyIn) return 0;
            int subs = tris.Length;
            var outTris = new List<int>[subs];
            var edgeIdx = new Dictionary<long, int>();
            int changed = 0;
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (edgeIdx.TryGetValue(key, out int idx)) return idx;
                float t = d[a] / (d[a] - d[b]);     // a outside (>= 0), b inside (< 0): where the edge crosses 0
                t = Mathf.Clamp(t, 0.02f, 0.98f);
                newFrom.Add((a, b, t));
                int ni = P.Count; P.Add(Vector3.LerpUnclamped(P[a], P[b], t));
                edgeIdx[key] = ni;
                return ni;
            }
            for (int s = 0; s < subs; s++)
            {
                var T = tris[s];
                var o = new List<int>(T.Count);
                for (int t = 0; t < T.Count; t += 3)
                {
                    int i0 = T[t], i1 = T[t + 1], i2 = T[t + 2];
                    bool a = d[i0] < 0f, b = d[i1] < 0f, c = d[i2] < 0f;
                    int cin = (a ? 1 : 0) + (b ? 1 : 0) + (c ? 1 : 0);
                    if (cin == 0) { o.Add(i0); o.Add(i1); o.Add(i2); continue; }
                    changed++;
                    if (cin == 3) continue;
                    // turn the triangle so the odd one out is first (winding kept)
                    int x, y, z;
                    if (cin == 1) { if (a) { x = i0; y = i1; z = i2; } else if (b) { x = i1; y = i2; z = i0; } else { x = i2; y = i0; z = i1; } }
                    else { if (!a) { x = i0; y = i1; z = i2; } else if (!b) { x = i1; y = i2; z = i0; } else { x = i2; y = i0; z = i1; } }
                    if (cin == 1)
                    {
                        // x inside, y and z outside: the quad xy-y-z-xz stays
                        int xy = Mid(y, x), xz = Mid(z, x);
                        o.Add(xy); o.Add(y); o.Add(z);
                        o.Add(xy); o.Add(z); o.Add(xz);
                    }
                    else
                    {
                        // x outside, y and z inside: the corner x-xy-xz stays
                        int xy = Mid(x, y), xz = Mid(x, z);
                        o.Add(x); o.Add(xy); o.Add(xz);
                    }
                }
                outTris[s] = o;
            }
            if (changed == 0) return 0;
            for (int s = 0; s < subs; s++) tris[s] = outTris[s];
            return changed;
        }

        // the mesh with new vertices (each between two others, in order: a later one may lie between earlier new ones) and new
        // triangle lists; every vertex channel is blended (positions, normals, tangents, colours, uvs, bone weights, blend shapes)
        static void Write(Mesh mesh, int n0, List<(int a, int b, float t)> newFrom, List<int>[] outTris)
        {
            int subs = outTris.Length;
            int nn = n0 + newFrom.Count;
            // new vertices: every channel blended between the two ends of its edge
            // 1.0.54 (a user: "SkinnedMeshRenderer: Rendering stopped ... vertex stride" on modded clothes): each vertex keeps its own
            // bone count, and the vertex layout (formats, streams) is put back exactly as it was at the end.
            // 1.0.91: the channels come from the kept copy when this mesh was written by us last (same vertex count)
            Chan c = null;
            if (KeepData && chans.TryGetValue(mesh, out var kept) && kept.N == n0) { c = kept; CacheHits++; }
            chans.Remove(mesh); chanOrder.Remove(mesh);   // taken out while being changed: a throw below leaves nothing half-done kept
            if (c == null) c = Read(mesh, n0, nn);
            Upload(mesh, c, Blend(c, n0, newFrom), outTris);
        }

        // perf branch: what Write hands to Unity, made from plain lists only (any thread). The kept lists grow by the new vertices.
        internal sealed class Prep
        {
            public int Nn;
            public List<Vector2>[] Uv2 = new List<Vector2>[8]; public List<Vector3>[] Uv3 = new List<Vector3>[8];
            public byte[] Cnt; public BoneWeight1[] Ws;
            public List<(float w, Vector3[] dv, Vector3[] dn, Vector3[] dt)>[] BsOut;
        }

        internal static Prep Blend(Chan c, int n0, List<(int a, int b, float t)> newFrom)
        {
            int nn = n0 + newFrom.Count;
            var pos = c.pos; var nrm = c.nrm; var tan = c.tan; var col = c.col; var uvs = c.uvs; var dims = c.dims;
            bool hasN = c.hasN, hasT = c.hasT, hasC = c.hasC, hasW = c.hasW; int maxB = c.maxB;
            var cntL = c.cnt; var allL = c.all; var stL = c.st;
            int bsc = c.bsNames.Length; var bsFrames = c.bsFrames;
            foreach (var e in newFrom)
            {
                int a = e.a, b = e.b; float t = e.t;
                pos.Add(Vector3.Lerp(pos[a], pos[b], t));
                if (hasN) nrm.Add(Vector3.Lerp(nrm[a], nrm[b], t).normalized);
                if (hasT) { var tv = Vector4.Lerp(tan[a], tan[b], t); var t3 = new Vector3(tv.x, tv.y, tv.z).normalized; tan.Add(new Vector4(t3.x, t3.y, t3.z, tan[a].w)); }
                if (hasC) col.Add(Color.Lerp(col[a], col[b], t));
                for (int ch = 0; ch < 8; ch++) if (uvs[ch] != null) uvs[ch].Add(Vector4.Lerp(uvs[ch][a], uvs[ch][b], t));
                if (hasW) BlendInto(allL, stL, cntL, a, b, t, maxB);
            }
            var pr = new Prep { Nn = nn };
            var bsOut = new List<(float w, Vector3[] dv, Vector3[] dn, Vector3[] dt)>[bsc];
            for (int k = 0; k < bsc; k++)
            {
                bsOut[k] = new List<(float, Vector3[], Vector3[], Vector3[])>();
                foreach (var fr in bsFrames[k])
                {
                    var dv = new Vector3[nn]; var dn = new Vector3[nn]; var dt = new Vector3[nn];
                    System.Array.Copy(fr.dv, dv, n0); System.Array.Copy(fr.dn, dn, n0); System.Array.Copy(fr.dt, dt, n0);
                    for (int j = 0; j < newFrom.Count; j++)
                    {
                        var e = newFrom[j];
                        dv[n0 + j] = Vector3.Lerp(dv[e.a], dv[e.b], e.t);   // 1.0.85: from the new arrays (a new vertex may sit between new ones)
                        dn[n0 + j] = Vector3.Lerp(dn[e.a], dn[e.b], e.t);
                        dt[n0 + j] = Vector3.Lerp(dt[e.a], dt[e.b], e.t);
                    }
                    bsOut[k].Add((fr.w, dv, dn, dt));
                }
            }
            pr.BsOut = bsOut;
            for (int ch = 0; ch < 8; ch++)
            {
                if (uvs[ch] == null) continue;
                if (dims[ch] <= 2) { var l2 = new List<Vector2>(nn); foreach (var u in uvs[ch]) l2.Add(u); pr.Uv2[ch] = l2; }
                else if (dims[ch] == 3) { var l3 = new List<Vector3>(nn); foreach (var u in uvs[ch]) l3.Add(u); pr.Uv3[ch] = l3; }
            }
            if (hasW) { pr.Cnt = cntL.ToArray(); pr.Ws = allL.ToArray(); }
            return pr;
        }

        // main thread: the blended channels into the mesh, then kept for its next cut
        static void Upload(Mesh mesh, Chan c, Prep pr, List<int>[] outTris)
        {
            int subs = outTris.Length, nn = pr.Nn;
            var uvs = c.uvs; var dims = c.dims; var bsNames = c.bsNames; var bsOut = pr.BsOut; int bsc = bsNames.Length;
            var bounds = mesh.bounds;
            mesh.Clear(false);
            if (nn > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(c.pos);
            if (c.hasN) mesh.SetNormals(c.nrm);
            if (c.hasT) mesh.SetTangents(c.tan);
            if (c.hasC) mesh.SetColors(c.col);
            for (int ch = 0; ch < 8; ch++)
            {
                if (uvs[ch] == null) continue;
                if (dims[ch] <= 2) mesh.SetUVs(ch, pr.Uv2[ch]);
                else if (dims[ch] == 3) mesh.SetUVs(ch, pr.Uv3[ch]);
                else mesh.SetUVs(ch, uvs[ch]);
            }
            if (c.hasW)
            {
                var cnt = new Unity.Collections.NativeArray<byte>(pr.Cnt, Unity.Collections.Allocator.Temp);
                var ws = new Unity.Collections.NativeArray<BoneWeight1>(pr.Ws, Unity.Collections.Allocator.Temp);
                mesh.SetBoneWeights(cnt, ws);
                cnt.Dispose(); ws.Dispose();
            }
            if (c.bind != null && c.bind.Length > 0) mesh.bindposes = c.bind;
            KeepLayout(mesh, c.layout);
            for (int k = 0; k < bsc; k++) foreach (var fr in bsOut[k]) mesh.AddBlendShapeFrame(bsNames[k], fr.w, fr.dv, fr.dn, fr.dt);
            mesh.subMeshCount = subs;
            for (int s = 0; s < subs; s++) mesh.SetTriangles(outTris[s], s, false);
            mesh.bounds = bounds;
            c.N = nn; c.bsFrames = bsOut;
            if (KeepData) Keep(mesh, c);
        }

        // perf branch: a copied mesh's channels read ahead (copy-ahead step, before any hit), so its first cut appends to them
        // instead of reading the whole mesh back in the hit frames. Leaves room in the cache for meshes being cut.
        public static bool Preload(Mesh m)
        {
            if (!KeepData || m == null || !m.isReadable || chans.ContainsKey(m) || chans.Count >= ChanMax - 8) return false;
            int n = m.vertexCount;
            Keep(m, Read(m, n, n + n / 8));
            return true;
        }

        // the bone weights of a new vertex between a and b: both ends' weights mixed, the heaviest 'max' kept (the mesh's own most
        // bones per vertex), heaviest first, summing to 1
        [System.ThreadStatic] static List<BoneWeight1> mixT;   // perf branch: one per thread (blends run on worker threads now)
        static void BlendInto(List<BoneWeight1> all, List<int> start, List<byte> count, int a, int b, float t, int max)
        {
            var mix = mixT ?? (mixT = new List<BoneWeight1>(16));
            mix.Clear();
            void Put(BoneWeight1 x, float k)
            {
                float w = x.weight * k;
                if (w <= 0f) return;
                for (int i = 0; i < mix.Count; i++) if (mix[i].boneIndex == x.boneIndex) { var m = mix[i]; m.weight += w; mix[i] = m; return; }
                mix.Add(new BoneWeight1 { boneIndex = x.boneIndex, weight = w });
            }
            for (int i = 0; i < count[a]; i++) Put(all[start[a] + i], 1f - t);
            for (int i = 0; i < count[b]; i++) Put(all[start[b] + i], t);
            int s0 = all.Count;
            if (mix.Count == 0)
            {
                // neither end weighted: copy a as it is
                start.Add(s0); count.Add(count[a]);
                for (int i = 0; i < count[a]; i++) all.Add(all[start[a] + i]);
                return;
            }
            mix.Sort((x, y) => y.weight.CompareTo(x.weight));
            int n = Mathf.Min(mix.Count, Mathf.Max(1, max));
            float sum = 0f; for (int i = 0; i < n; i++) sum += mix[i].weight;
            start.Add(s0); count.Add((byte)n);
            for (int i = 0; i < n; i++) all.Add(new BoneWeight1 { boneIndex = mix[i].boneIndex, weight = mix[i].weight / sum });
        }

        // 1.0.54: puts the mesh's vertex layout (formats, dimensions, streams) back as it was; Unity's simple setters (SetVertices,
        // SetNormals, SetUVs, ...) always write 32-bit floats, and a skinned renderer stops drawing a mesh whose vertex size changed
        static readonly HashSet<string> layoutWarned = new HashSet<string>();
        public static void KeepLayout(Mesh mesh, UnityEngine.Rendering.VertexAttributeDescriptor[] layout)
        {
            if (mesh == null || layout == null || layout.Length == 0) return;
            try
            {
                if (!SameLayout(mesh.GetVertexAttributes(), layout)) mesh.SetVertexBufferParams(mesh.vertexCount, layout);
                if (!SameLayout(mesh.GetVertexAttributes(), layout) && layoutWarned.Add(mesh.name))
                    Debug.LogWarning($"[Gore] mesh '{mesh.name}': its vertex layout could not be kept after a cut");
            }
            catch (System.Exception e) { if (layoutWarned.Add(mesh.name)) Debug.LogWarning($"[Gore] mesh '{mesh.name}': keeping the vertex layout failed: {e.Message}"); }
        }

        static bool SameLayout(UnityEngine.Rendering.VertexAttributeDescriptor[] a, UnityEngine.Rendering.VertexAttributeDescriptor[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i].attribute != b[i].attribute || a[i].format != b[i].format || a[i].dimension != b[i].dimension || a[i].stream != b[i].stream) return false;
            return true;
        }

        // 1.0.54: writes changed 4-slot bone weights (BoneWeight[]) back without changing the skin's layout: each vertex keeps no more
        // bones than it had (mesh.boneWeights = ... always made it 4)
        public static void SetWeights(Mesh mesh, BoneWeight[] bw)
        {
            Forget(mesh);   // 1.0.91: its kept channels are stale now
            var layout = mesh.GetVertexAttributes();
            var had = mesh.GetBonesPerVertex().ToArray();
            int n = bw.Length;
            var cnt = new Unity.Collections.NativeArray<byte>(n, Unity.Collections.Allocator.Temp);
            var list = new List<BoneWeight1>(n * 4);
            var one = new BoneWeight1[4];
            for (int i = 0; i < n; i++)
            {
                var w = bw[i];
                one[0] = new BoneWeight1 { boneIndex = w.boneIndex0, weight = w.weight0 }; one[1] = new BoneWeight1 { boneIndex = w.boneIndex1, weight = w.weight1 };
                one[2] = new BoneWeight1 { boneIndex = w.boneIndex2, weight = w.weight2 }; one[3] = new BoneWeight1 { boneIndex = w.boneIndex3, weight = w.weight3 };
                System.Array.Sort(one, (x, y) => y.weight.CompareTo(x.weight));
                int lim = had.Length == n ? Mathf.Clamp(had[i], 1, 4) : 4, k = 0; float sum = 0f;
                for (int j = 0; j < lim; j++) if (one[j].weight > 0f) { k++; sum += one[j].weight; }
                if (k == 0) { one[0] = new BoneWeight1 { boneIndex = w.boneIndex0, weight = 1f }; k = 1; sum = 1f; }
                cnt[i] = (byte)k;
                for (int j = 0; j < k; j++) list.Add(new BoneWeight1 { boneIndex = one[j].boneIndex, weight = one[j].weight / sum });
            }
            var ws = new Unity.Collections.NativeArray<BoneWeight1>(list.ToArray(), Unity.Collections.Allocator.Temp);
            mesh.SetBoneWeights(cnt, ws);
            cnt.Dispose(); ws.Dispose();
            KeepLayout(mesh, layout);
        }

        // Takes out the triangles that touch the ragged ball (centre p, radius r, world) from 'mesh' (a copy owned by the caller).
        // worldVerts: the mesh's vertices where they are drawn now (skinned: baked). Returns how many triangles went.
        public static int CutHole(Mesh mesh, Vector3[] worldVerts, Vector3 p, float r, float seed)
        {
            int n = worldVerts.Length;
            var gone = new bool[n];
            float reach = r * 1.4f, reach2 = reach * reach;
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = worldVerts[i] - p;
                float d2 = d.sqrMagnitude;
                if (d2 > reach2) continue;
                // a torn edge, not a circle
                float ragged = r * (0.75f + 0.35f * Noise(worldVerts[i] / Mathf.Max(r * 0.45f, 1e-3f), seed));
                if (d2 < ragged * ragged) { gone[i] = true; any = true; }
            }
            if (!any) return 0;
            return Drop(mesh, gone, false);
        }

        // A hole through something thick (a vest, a rig, a plate carrier): every vertex within the ragged radius of the line through p
        // along n (out of the body), from 'inward' behind p to a little in front, goes. Returns triangles dropped.
        public static int CutTube(Mesh mesh, Vector3[] worldVerts, Vector3 p, Vector3 n, float r, float inward, float seed)
        {
            int cnt = worldVerts.Length;
            var gone = new bool[cnt];
            bool any = false;
            float reach2 = r * 1.4f * r * 1.4f;
            for (int i = 0; i < cnt; i++)
            {
                Vector3 d = worldVerts[i] - p; float along = Vector3.Dot(d, n);
                if (along < -inward || along > 0.02f) continue;
                float d2 = (d - n * along).sqrMagnitude;
                if (d2 > reach2) continue;
                float ragged = r * (0.75f + 0.35f * Noise(worldVerts[i] / Mathf.Max(r * 0.45f, 1e-3f), seed));
                if (d2 < ragged * ragged) { gone[i] = true; any = true; }
            }
            return any ? Drop(mesh, gone, false) : 0;
        }

        static float RefineEdge(float r) => Mathf.Max(r * 0.45f, 0.004f);

        // 1.0.85: splits the triangles near the cut's edge ('band' = about the distance to the edge, < 0 on it) until no edge there is
        // longer than maxEdge. An edge is split for both triangles that share it (no cracks). Works on the lists only (no mesh write).
        // 1.0.88: band is worked out once per vertex (was 3 times per triangle per pass), and a submesh's list is only rebuilt when
        // one of its edges was split.
        internal static void RefineCore(List<Vector3> P, List<int>[] tris, List<(int a, int b, float t)> newFrom, System.Func<Vector3, float> band, float maxEdge, int passes = 5, int maxNew = 20000)
        {
            if (band == null || maxEdge <= 1e-4f) return;
            int subs = tris.Length;
            float me2 = maxEdge * maxEdge;
            var bandV = new List<float>(P.Count + 256);
            for (int i = 0; i < P.Count; i++) bandV.Add(band(P[i]));
            var mark = new Dictionary<long, int>();
            var order = new List<long>();
            long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
            for (int pass = 0; pass < passes; pass++)
            {
                mark.Clear(); order.Clear();
                for (int s = 0; s < subs; s++)
                {
                    var T = tris[s];
                    for (int t = 0; t < T.Count; t += 3)
                    {
                        int a = T[t], b = T[t + 1], c = T[t + 2];
                        float bm = Mathf.Min(bandV[a], Mathf.Min(bandV[b], bandV[c]));
                        Vector3 A = P[a], B = P[b], C = P[c];
                        float l0 = (A - B).sqrMagnitude, l1 = (B - C).sqrMagnitude, l2 = (C - A).sqrMagnitude;
                        float lm = Mathf.Max(l0, Mathf.Max(l1, l2));
                        if (lm <= me2) continue;
                        // every point of the triangle is within its longest edge of a corner: farther than that = cannot reach the edge
                        if (bm > 0f && bm * bm > lm) continue;
                        if (l0 > me2) { long k = Key(a, b); if (!mark.ContainsKey(k)) { mark[k] = -1; order.Add(k); } }
                        if (l1 > me2) { long k = Key(b, c); if (!mark.ContainsKey(k)) { mark[k] = -1; order.Add(k); } }
                        if (l2 > me2) { long k = Key(c, a); if (!mark.ContainsKey(k)) { mark[k] = -1; order.Add(k); } }
                    }
                }
                if (order.Count == 0 || newFrom.Count + order.Count > maxNew) break;
                foreach (var k in order)
                {
                    int lo = (int)(k >> 32), hi = (int)(k & 0xffffffffL);
                    mark[k] = P.Count;
                    Vector3 m = (P[lo] + P[hi]) * 0.5f;
                    P.Add(m); bandV.Add(band(m));
                    newFrom.Add((lo, hi, 0.5f));
                }
                for (int s = 0; s < subs; s++)
                {
                    // a split edge can be shared with another submesh's triangle: every submesh is checked, but a list is only
                    // copied once it holds a split edge
                    var T = tris[s]; List<int> o = null;
                    for (int t = 0; t < T.Count; t += 3)
                    {
                        int i0 = T[t], i1 = T[t + 1], i2 = T[t + 2];
                        int m0 = mark.TryGetValue(Key(i0, i1), out var v0) ? v0 : -1;
                        int m1 = mark.TryGetValue(Key(i1, i2), out var v1) ? v1 : -1;
                        int m2 = mark.TryGetValue(Key(i2, i0), out var v2) ? v2 : -1;
                        int cnt = (m0 >= 0 ? 1 : 0) + (m1 >= 0 ? 1 : 0) + (m2 >= 0 ? 1 : 0);
                        if (cnt == 0) { if (o != null) { o.Add(i0); o.Add(i1); o.Add(i2); } continue; }
                        if (o == null) { o = new List<int>(T.Count + 64); for (int u = 0; u < t; u++) o.Add(T[u]); }
                        if (cnt == 3)
                        {
                            o.Add(i0); o.Add(m0); o.Add(m2);
                            o.Add(m0); o.Add(i1); o.Add(m1);
                            o.Add(m2); o.Add(m1); o.Add(i2);
                            o.Add(m0); o.Add(m1); o.Add(m2);
                            continue;
                        }
                        // turn the triangle (winding kept): cnt 1 -> split edge is x-y; cnt 2 -> the edge NOT split is z-x
                        int x, y, z, mxy, myz;
                        if (cnt == 1)
                        {
                            if (m0 >= 0) { x = i0; y = i1; z = i2; mxy = m0; }
                            else if (m1 >= 0) { x = i1; y = i2; z = i0; mxy = m1; }
                            else { x = i2; y = i0; z = i1; mxy = m2; }
                            o.Add(x); o.Add(mxy); o.Add(z);
                            o.Add(mxy); o.Add(y); o.Add(z);
                            continue;
                        }
                        if (m2 < 0) { x = i0; y = i1; z = i2; mxy = m0; myz = m1; }
                        else if (m0 < 0) { x = i1; y = i2; z = i0; mxy = m1; myz = m2; }
                        else { x = i2; y = i0; z = i1; mxy = m2; myz = m0; }
                        o.Add(mxy); o.Add(y); o.Add(myz);
                        o.Add(x); o.Add(mxy); o.Add(myz);
                        o.Add(x); o.Add(myz); o.Add(z);
                    }
                    if (o != null) tris[s] = o;
                }
            }
        }

        // 1.0.85: where the line through p along n (out of the body) crosses the mesh's triangles, the outermost crossing within
        // 'depth' of p. For coarse meshes (gear) whose corners all lie off the line (SurfaceAlong looks at corners only).
        public static bool SurfaceAlongTris(Mesh mesh, Vector3[] wv, Vector3 p, Vector3 n, float depth, out Vector3 surf)
        {
            surf = p;
            if (mesh == null || mesh.vertexCount != wv.Length) return false;
            Vector3 o = p + n * depth, d = -n;
            float best = float.MaxValue;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var T = mesh.GetTriangles(s);
                for (int t = 0; t < T.Length; t += 3)
                {
                    Vector3 A = wv[T[t]], B = wv[T[t + 1]], C = wv[T[t + 2]];
                    Vector3 e1 = B - A, e2 = C - A, h = Vector3.Cross(d, e2);
                    float det = Vector3.Dot(e1, h);
                    if (det > -1e-9f && det < 1e-9f) continue;
                    float inv = 1f / det; Vector3 q = o - A;
                    float u = Vector3.Dot(q, h) * inv; if (u < 0f || u > 1f) continue;
                    Vector3 qe = Vector3.Cross(q, e1);
                    float v = Vector3.Dot(d, qe) * inv; if (v < 0f || u + v > 1f) continue;
                    float k = Vector3.Dot(e2, qe) * inv;
                    if (k >= 0f && k <= 2f * depth && k < best) best = k;
                }
            }
            if (best == float.MaxValue) return false;
            surf = o + d * best;
            return true;
        }

        // Where a mesh's surface is on the line through p along n (n = out of the body): of the vertices within 'rad' of the line and
        // 'depth' of p along it, the outermost. Colliders are not where the drawn skin / clothes / gear are (often cm off), so each
        // mesh is cut where its own surface crosses the shot. False if the line misses the mesh.
        public static bool SurfaceAlong(Vector3[] worldVerts, Vector3 p, Vector3 n, float rad, float depth, out Vector3 surf)
        {
            surf = p;
            for (int pass = 0; pass < 2; pass++, rad *= 2f)
            {
                float best = float.MinValue; float rad2 = rad * rad;
                foreach (var w in worldVerts)
                {
                    Vector3 d = w - p; float along = Vector3.Dot(d, n);
                    if (along > depth || along < -depth) continue;
                    if ((d - n * along).sqrMagnitude > rad2) continue;
                    if (along > best) { best = along; surf = p + n * along; }
                }
                if (best > float.MinValue) return true;
            }
            return false;
        }

        // Takes out every triangle with a vertex marked (keep = false) or keeps only those (keep = true). Returns triangles dropped.
        public static int Drop(Mesh mesh, bool[] marked, bool keep)
        {
            int dropped = 0;
            var list = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s);
                list.Clear();
                for (int t = 0; t < tris.Length; t += 3)
                {
                    bool m = marked[tris[t]] || marked[tris[t + 1]] || marked[tris[t + 2]];
                    if (m == keep) { list.Add(tris[t]); list.Add(tris[t + 1]); list.Add(tris[t + 2]); }
                    else dropped++;
                }
                mesh.SetTriangles(list, s, false);
            }
            return dropped;
        }

        // A torn bowl of flesh, seen from the opening: local +z = out of the body. Rings 0-2 lie on the skin over the jagged cut:
        // 0 = torn edge (1.6 r; the soak round it is Blood Flow's wet wound), 1 = the lip outside (1.45 r), 2 = the lip inside (0.66 r); then the bowl goes in, then down to the bottom 'depth' in.
        // uv.x = 0 at the outer edge .. 1 at the bottom, uv.y = round (0..1). Rings 0-1 are meant to be fitted onto the body (FitLip).
        public const int LipRings = 3;
        // open: no bottom - after the lip a short wall goes 'depth' in, nearly straight (a torn scalp over an opened skull)
        // lip: 1 = the full torn lip out over the skin / clothes (to 1.5 r), 0 = only just over the cut edge (1.0.15, user: the rings looked wrong)
        public static Mesh Bowl(float r, float depth, float seed, int segs = 32, int rings = 9, bool open = false, float lip = 1f)
        {
            var v = new List<Vector3>(); var nm = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int k = 0; k <= rings; k++)
            {
                for (int s = 0; s <= segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    float rim = r * (0.95f + 0.3f * Noise(dir * 2.2f + Vector3.one * 3.1f, seed));
                    float rad, z, t;
                    if (k == 0) { rad = rim * Mathf.Lerp(1.1f, 1.42f + 0.12f * Noise(dir * 6f, seed + 9f), lip); z = 0f; t = 0f; }
                    else if (k == 1) { rad = rim * Mathf.Lerp(1.02f, 1.28f, lip); z = 0f; t = 0.1f; }
                    else if (k == 2) { rad = rim * 0.72f; z = 0f; t = 0.2f; }
                    else if (open)
                    {
                        float q = (float)(k - 2) / (rings - 2);
                        rad = rim * 0.72f * (1f - 0.1f * q) + (Noise(dir * 5f + new Vector3(0, 0, q), seed + 7f) - 0.5f) * r * 0.12f;
                        z = -r * 0.04f - depth * q;
                        t = 0.2f + 0.12f * q;
                    }
                    else
                    {
                        float q = (float)(k - 2) / (rings - 2);                           // 0 just inside .. 1 the bottom
                        rad = rim * 0.72f * Mathf.Cos(q * Mathf.PI * 0.5f);
                        z = -r * 0.04f - depth * Mathf.Sin(q * Mathf.PI * 0.5f);
                        float lump = (Noise(dir * 4f + new Vector3(0, 0, q * 3f), seed + 5f) - 0.5f) * r * 0.22f;
                        rad = Mathf.Max(0f, rad + lump); z += lump * 0.6f;
                        t = 0.2f + 0.8f * q;
                    }
                    var p = dir * rad + new Vector3(0, 0, z);
                    v.Add(p);
                    nm.Add(k < LipRings ? Vector3.forward : (new Vector3(0, 0, depth * 0.6f) - p).normalized);
                    uv.Add(new Vector2(t, (float)s / segs));
                }
            }
            int row = segs + 1;
            for (int k = 0; k < rings; k++)
                for (int s = 0; s < segs; s++)
                {
                    int a = k * row + s, b = a + 1, c = a + row, d = c + 1;
                    tri.Add(a); tri.Add(c); tri.Add(b);
                    tri.Add(b); tri.Add(c); tri.Add(d);
                }
            var m = new Mesh { name = "Gore bowl" };
            m.SetVertices(v); m.SetNormals(nm); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        // The wall of a shot-through tunnel: an open ragged tube from z = 0 to z = -depth (local -z = into the body), radius about
        // r (matching an open bowl's inner wall), seen from inside. uv.x = how deep (0.2 at either skin .. 1 in the middle: darker, bloodier deeper in).
        public static Mesh Tunnel(float r, float depth, float seed, int segs = 28)
        {
            int rings = Mathf.Clamp(Mathf.CeilToInt(depth / Mathf.Max(r * 0.5f, 0.01f)), 2, 40);
            var v = new List<Vector3>(); var nm = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            for (int k = 0; k <= rings; k++)
            {
                float q = (float)k / rings, z = -depth * q;
                for (int s = 0; s <= segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    float rim = r * (0.95f + 0.3f * Noise(dir * 2.2f + Vector3.one * 3.1f, seed));
                    float rad = rim * 0.72f + (Noise(dir * 5f + new Vector3(0, 0, z / Mathf.Max(r, 0.01f)), seed + 7f) - 0.5f) * r * 0.25f;
                    v.Add(dir * rad + new Vector3(0, 0, z));
                    nm.Add(-dir);
                    uv.Add(new Vector2(0.2f + 0.8f * Mathf.Sin(q * Mathf.PI), (float)s / segs));
                }
            }
            int row = segs + 1;
            for (int k = 0; k < rings; k++)
                for (int s = 0; s < segs; s++)
                {
                    int a = k * row + s, b = a + 1, c = a + row, d = c + 1;
                    tri.Add(a); tri.Add(c); tri.Add(b);
                    tri.Add(b); tri.Add(c); tri.Add(d);
                }
            var m = new Mesh { name = "Gore tunnel" };
            m.SetVertices(v); m.SetNormals(nm); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        // Lays the bowl's outer rings (edge + lip) onto the body: each is moved along the bowl's axis to the height of the nearest body
        // vertex (+ a hair), so the lip hugs a curved body and covers the jagged cut. bowlToWorld: the bowl's transform now.
        public static void FitLip(Mesh bowl, Matrix4x4 bowlToWorld, Vector3[] worldVerts, Vector3 centre, float r, int segs = 32)
        {
            var near = new List<Vector3>();
            float reach2 = r * 3.5f * r * 3.5f;
            foreach (var w in worldVerts) if ((w - centre).sqrMagnitude < reach2) near.Add(w);
            if (near.Count == 0) return;
            var toLocal = bowlToWorld.inverse;
            var v = bowl.vertices;
            int count = (LipRings) * (segs + 1);
            for (int i = 0; i < count && i < v.Length; i++)
            {
                Vector3 pw = bowlToWorld.MultiplyPoint3x4(v[i]);
                // the nearest few body vertices, sideways (across the axis), averaged by closeness
                Vector3 axis = bowlToWorld.MultiplyVector(Vector3.forward).normalized;
                // only body vertices near the lip's own height count (a far side of the body, or an arm lying across it, behind or
                // in front of the hole, pulled lip points out into long stretched flaps); the closeness scores the height too
                float best = float.MaxValue, best2 = float.MaxValue; Vector3 a = pw, b = pw;
                float maxH = r * 1.2f;
                foreach (var w in near)
                {
                    Vector3 d = w - pw; float ax = Vector3.Dot(d, axis); d -= axis * ax;
                    if (Mathf.Abs(ax) > maxH) continue;
                    float dd = d.sqrMagnitude + ax * ax * 0.5f;
                    if (dd < best) { best2 = best; b = a; best = dd; a = w; }
                    else if (dd < best2) { best2 = dd; b = w; }
                }
                if (best == float.MaxValue) continue;                 // nothing near: the lip stays flat
                if (best2 == float.MaxValue) { b = a; best2 = best; }
                float ha = Vector3.Dot(a - pw, axis), hb = Vector3.Dot(b - pw, axis);
                float wa = 1f / (Mathf.Sqrt(best) + 1e-4f), wb = 1f / (Mathf.Sqrt(best2) + 1e-4f);
                float h = Mathf.Clamp((ha * wa + hb * wb) / (wa + wb), -r * 0.8f, r * 0.8f);
                int ring = i / (segs + 1);
                v[i] = toLocal.MultiplyPoint3x4(pw + axis * (h + 0.0015f + 0.0012f * ring));
            }
            bowl.vertices = v;
            bowl.RecalculateBounds();
        }

        // The cut face of a limb: a ragged, slightly domed disc facing local +z, radius r. uv.x = 0 in the middle .. 1 at the edge.
        public static Mesh Cap(float r, float seed, int segs = 28, int rings = 6)
        {
            var v = new List<Vector3>(); var nm = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            v.Add(new Vector3(0, 0, r * 0.1f)); nm.Add(Vector3.forward); uv.Add(new Vector2(0, 0));
            for (int k = 1; k <= rings; k++)
            {
                float t = (float)k / rings;
                for (int s = 0; s <= segs; s++)
                {
                    float a = (float)s / segs * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    float edge = r * (1.0f + 0.18f * (Noise(dir * 3f, seed) - 0.5f) * 2f);
                    float rad = edge * t * (k == rings ? 1.08f : 1f);
                    float z = r * 0.1f * (1f - t * t) + (Noise(dir * 5f + Vector3.one * t * 4f, seed + 2f) - 0.5f) * r * 0.08f * (k < rings ? 1 : 0);
                    if (k == rings) z = -r * 0.05f;                                     // the skin edge turns back in
                    v.Add(dir * rad + new Vector3(0, 0, z));
                    nm.Add((Vector3.forward + dir * t * 0.35f).normalized);
                    uv.Add(new Vector2(t, (float)s / segs));
                }
            }
            int row = segs + 1;
            for (int s = 0; s < segs; s++) { tri.Add(0); tri.Add(1 + s + 1); tri.Add(1 + s); }
            for (int k = 0; k < rings - 1; k++)
                for (int s = 0; s < segs; s++)
                {
                    int a = 1 + k * row + s, b = a + 1, c = a + row, d = c + 1;
                    tri.Add(a); tri.Add(b); tri.Add(c);
                    tri.Add(b); tri.Add(d); tri.Add(c);
                }
            var m = new Mesh { name = "Gore cap" };
            m.SetVertices(v); m.SetNormals(nm); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
