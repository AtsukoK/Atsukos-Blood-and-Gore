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

        public static int CutHoleClean(Mesh mesh, Vector3[] worldVerts, Vector3 p, float r, float seed, float rough)
        {
            float sc = Mathf.Max(r * 1.1f, 1e-3f);
            return RefineAndCut(mesh, worldVerts, w => Mathf.Abs((w - p).magnitude - r) - r * rough, RefineEdge(r),
                w => (w - p).magnitude - r * (1f + rough * 2f * (Noise(w / sc, seed) - 0.5f)), r * (1.5f + rough), p);
        }

        public static int CutTubeClean(Mesh mesh, Vector3[] worldVerts, Vector3 p, Vector3 n, float r, float inward, float seed, float rough)
        {
            float sc = Mathf.Max(r * 1.1f, 1e-3f);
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

        public static bool NoRefine;
        public static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
        public static double TRefine, TClip, TWrite;
        public static int CacheHits;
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
        static readonly Dictionary<Mesh, Chan> chans = new Dictionary<Mesh, Chan>(Atsuko.BloodFlow.Spt5.PtrEq<Mesh>.I);
        static readonly List<Mesh> chanOrder = new List<Mesh>();
        const int ChanMax = 32;
        public static void Forget(Mesh m) { if (m != null && chans.Remove(m)) chanOrder.Remove(m); }
        static void Keep(Mesh m, Chan c)
        {
            if (!chans.ContainsKey(m)) chanOrder.Add(m); else { chanOrder.Remove(m); chanOrder.Add(m); }
            chans[m] = c;
            for (int i = chanOrder.Count - 1; i >= 0; i--) if (chanOrder[i] == null) { chans.Remove(chanOrder[i]); chanOrder.RemoveAt(i); }
            while (chanOrder.Count > ChanMax) { chans.Remove(chanOrder[0]); chanOrder.RemoveAt(0); }
        }
        static readonly int sRch = Atsuko.Gore.Steps.Id("mesh read: channels"), sRw = Atsuko.Gore.Steps.Id("mesh read: weights"), sRbs = Atsuko.Gore.Steps.Id("mesh read: blend shapes");
        static Chan Read(Mesh mesh, int n0, int nn)
        {
            long tr = Atsuko.Gore.Steps.T0();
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
            Atsuko.Gore.Steps.Add(sRch, tr); tr = Atsuko.Gore.Steps.T0();
            {
                Atsuko.BloodFlow.Spt5.SplitWeights(mesh, out var bpv, out var allW);
                if (bpv.Length == n0)
                {
                    c.st = new List<int>(nn); c.cnt = new List<byte>(bpv); c.all = new List<BoneWeight1>(allW);
                    int o = 0; for (int i = 0; i < n0; i++) { c.st.Add(o); o += bpv[i]; if (bpv[i] > c.maxB) c.maxB = bpv[i]; }
                    if (o != allW.Length) c.cnt = null;
                }
            }
            c.hasW = c.cnt != null && c.maxB > 0;
            c.bind = mesh.BindRead();
            Atsuko.Gore.Steps.Add(sRw, tr); tr = Atsuko.Gore.Steps.T0();
            int bsc = mesh.blendShapeCount;
            c.bsNames = new string[bsc]; c.bsFrames = new List<(float, Vector3[], Vector3[], Vector3[])>[bsc];
            for (int k = 0; k < bsc; k++)
            {
                c.bsNames[k] = mesh.GetBlendShapeName(k);
                c.bsFrames[k] = new List<(float, Vector3[], Vector3[], Vector3[])>();
                for (int f = 0; f < mesh.GetBlendShapeFrameCount(k); f++)
                {
                    Vector3[] dv, dn, dt;
                    { var udv = Atsuko.FastMath.FastArrays.Slot3(n0, 0); var udn = Atsuko.FastMath.FastArrays.Slot3(n0, 1); var udt = Atsuko.FastMath.FastArrays.Slot3(n0, 2); mesh.GetBlendShapeFrameVertices(k, f, udv, udn, udt); dv = udv.F(); dn = udn.F(); dt = udt.F(); }
                    c.bsFrames[k].Add((mesh.GetBlendShapeFrameWeight(k, f), dv, dn, dt));
                }
            }
            Atsuko.Gore.Steps.Add(sRbs, tr);
            return c;
        }

        static int RefineAndCut(Mesh mesh, Vector3[] wv, System.Func<Vector3, float> band, float maxEdge,
            System.Func<Vector3, float> sd, float reach, Vector3 near)
        {
            int n0 = wv.Length;
            if (mesh == null || mesh.vertexCount != n0) return 0;
            int subs = mesh.subMeshCount;
            var tris = new List<int>[subs];
            for (int s = 0; s < subs; s++) tris[s] = new List<int>(mesh.TriRead(s));
            var P = new List<Vector3>(wv);
            var newFrom = new List<(int a, int b, float t)>();
            double t0 = Clock.Elapsed.TotalMilliseconds;
            if (!NoRefine) RefineCore(P, tris, newFrom, band, maxEdge);
            double t1 = Clock.Elapsed.TotalMilliseconds; TRefine += t1 - t0;
            int changed = ClipCore(P, tris, newFrom, sd, reach, near);
            double t2 = Clock.Elapsed.TotalMilliseconds; TClip += t2 - t1;
            if (changed == 0) return 0;
            if (newFrom.Count == 0) { for (int s = 0; s < subs; s++) mesh.Tris(tris[s], s, false); TWrite += Clock.Elapsed.TotalMilliseconds - t2; return changed; }
            Write(mesh, n0, newFrom, tris);
            TWrite += Clock.Elapsed.TotalMilliseconds - t2;
            return changed;
        }

        public sealed class CutJob
        {
            public Mesh Mesh; public int N0; public int[] IndexCounts;
            public List<Vector3> P; public List<int>[] Tris; public List<(int a, int b, float t)> NewFrom;
            public System.Func<Vector3, float> Band, Sd; public float MaxEdge, Reach; public Vector3 Near; public bool NoRefine;
            public int Changed, Frame; public double MsBegin, MsRefine, MsClip, MsWrite;
            public System.Exception Error;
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
            for (int s = 0; s < subs; s++) { j.Tris[s] = new List<int>(mesh.TriRead(s)); j.IndexCounts[s] = j.Tris[s].Count; }
            if (KeepData && chans.TryGetValue(mesh, out var kc) && kc.N == n0) { j.C = kc; chans.Remove(mesh); chanOrder.Remove(mesh); }
            j.MsBegin = Clock.Elapsed.TotalMilliseconds - t0;
            return j;
        }

        public static void Run(CutJob j)
        { Atsuko.BloodFlow.Spt5.Attach(); 
            try
            {
                var w = System.Diagnostics.Stopwatch.StartNew();
                if (!j.NoRefine) RefineCore(j.P, j.Tris, j.NewFrom, j.Band, j.MaxEdge);
                j.MsRefine = w.Elapsed.TotalMilliseconds;
                j.Changed = ClipCore(j.P, j.Tris, j.NewFrom, j.Sd, j.Reach, j.Near);
                j.MsClip = w.Elapsed.TotalMilliseconds - j.MsRefine;
                if (j.C != null && j.Changed > 0 && j.NewFrom.Count > 0)
                {
                    j.Pr = Blend(j.C, j.N0, j.NewFrom);
                    j.MsPrep = w.Elapsed.TotalMilliseconds - j.MsRefine - j.MsClip;
                }
            }
            catch (System.Exception e) { j.Error = e; j.Changed = 0; }
            finally { j.MarkDone(); }
        }

        public static int End(CutJob j)
        {
            var mesh = j.Mesh;
            bool same = mesh != null && mesh.vertexCount == j.N0 && mesh.subMeshCount == j.IndexCounts.Length;
            if (same) for (int s = 0; s < j.IndexCounts.Length; s++) if (mesh.GetIndexCount(s) != (uint)j.IndexCounts[s]) { same = false; break; }
            void GiveBack() { if (j.C != null && j.Pr == null && j.Error == null && same && j.C.N == j.N0 && !chans.ContainsKey(mesh)) Keep(mesh, j.C); j.C = null; }
            if (j.Error != null || j.Changed == 0) { GiveBack(); return 0; }
            if (mesh == null) return 0;
            if (!same) { j.C = null; return -1; }
            double t0 = Clock.Elapsed.TotalMilliseconds;
            if (j.NewFrom.Count == 0) { for (int s = 0; s < j.Tris.Length; s++) mesh.Tris(j.Tris[s], s, false); GiveBack(); }
            else if (j.Pr != null) { chans.Remove(mesh); chanOrder.Remove(mesh); CacheHits++; Upload(mesh, j.C, j.Pr, j.Tris); j.C = null; j.Pr = null; }
            else { j.C = null; Write(mesh, j.N0, j.NewFrom, j.Tris); }
            j.MsWrite = Clock.Elapsed.TotalMilliseconds - t0;
            return j.Changed;
        }

        public static int ClipCut(Mesh mesh, Vector3[] wv, System.Func<Vector3, float> sd, float reach, Vector3 near)
            => RefineAndCut(mesh, wv, null, 0f, sd, reach, near);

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
                float t = d[a] / (d[a] - d[b]);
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
                    int x, y, z;
                    if (cin == 1) { if (a) { x = i0; y = i1; z = i2; } else if (b) { x = i1; y = i2; z = i0; } else { x = i2; y = i0; z = i1; } }
                    else { if (!a) { x = i0; y = i1; z = i2; } else if (!b) { x = i1; y = i2; z = i0; } else { x = i2; y = i0; z = i1; } }
                    if (cin == 1)
                    {
                        int xy = Mid(y, x), xz = Mid(z, x);
                        o.Add(xy); o.Add(y); o.Add(z);
                        o.Add(xy); o.Add(z); o.Add(xz);
                    }
                    else
                    {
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

        static void Write(Mesh mesh, int n0, List<(int a, int b, float t)> newFrom, List<int>[] outTris)
        {
            int subs = outTris.Length;
            int nn = n0 + newFrom.Count;
            Chan c = null;
            if (KeepData && chans.TryGetValue(mesh, out var kept) && kept.N == n0) { c = kept; CacheHits++; }
            chans.Remove(mesh); chanOrder.Remove(mesh);
            if (c == null) c = Read(mesh, n0, nn);
            Upload(mesh, c, Blend(c, n0, newFrom), outTris);
        }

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
                        dv[n0 + j] = Vector3.Lerp(dv[e.a], dv[e.b], e.t);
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
                PutWeights(mesh, pr.Cnt, pr.Ws);
            }
            if (c.bind != null && c.bind.Length > 0) mesh.bindposes = c.bind.UReuse();
            KeepLayout(mesh, c.layout);
            for (int k = 0; k < bsc; k++) foreach (var fr in bsOut[k]) mesh.AddBlendShapeFrame(bsNames[k], fr.w, fr.dv.U(0), fr.dn.U(1), fr.dt.U(2));
            mesh.subMeshCount = subs;
            for (int s = 0; s < subs; s++) mesh.Tris(outTris[s], s, false);
            mesh.bounds = bounds;
            c.N = nn; c.bsFrames = bsOut;
            if (KeepData) Keep(mesh, c);
        }

        public static bool Preload(Mesh m)
        {
            if (!KeepData || m == null || !m.isReadable || chans.ContainsKey(m) || chans.Count >= ChanMax - 8) return false;
            int n = m.vertexCount;
            Keep(m, Read(m, n, n + n / 8));
            return true;
        }

        [System.ThreadStatic] static List<BoneWeight1> mixT;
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

        public static void PutWeights(Mesh mesh, byte[] cnt, BoneWeight1[] ws)
        {
            int n = cnt.Length, o = 0;
            var bw = new BoneWeight[n];
            var one = new BoneWeight1[8];
            for (int i = 0; i < n; i++)
            {
                int k = cnt[i];
                for (int j = 0; j < k; j++) { var x = o + j < ws.Length ? ws[o + j] : default; if (j < 8) one[j] = x; }
                o += k;
                int m = Mathf.Min(k, 8);
                if (m > 4) System.Array.Sort(one, 0, m, Comparer<BoneWeight1>.Create((x, y) => y.weight.CompareTo(x.weight)));
                int u = Mathf.Min(m, 4); float sum = 0f;
                for (int j = 0; j < u; j++) sum += one[j].weight;
                if (sum <= 0f) sum = 1f;
                var w = new BoneWeight();
                if (u > 0) { w.boneIndex0 = one[0].boneIndex; w.weight0 = one[0].weight / sum; }
                if (u > 1) { w.boneIndex1 = one[1].boneIndex; w.weight1 = one[1].weight / sum; }
                if (u > 2) { w.boneIndex2 = one[2].boneIndex; w.weight2 = one[2].weight / sum; }
                if (u > 3) { w.boneIndex3 = one[3].boneIndex; w.weight3 = one[3].weight / sum; }
                if (u == 0) w.weight0 = 1f;
                bw[i] = w;
            }
            Atsuko.BloodFlow.Spt5.WeightsChanged(mesh); mesh.boneWeights = Atsuko.FastMath.FastArrays.WReuse(bw);
        }

        public static void SetWeights(Mesh mesh, BoneWeight[] bw)
        {
            Forget(mesh);
            var layout = mesh.GetVertexAttributes();
            var had = Atsuko.BloodFlow.Spt5.BonesPerVertex(mesh); Atsuko.BloodFlow.Spt5.WeightsChanged(mesh);
            int n = bw.Length;
            var cntA = new byte[n];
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
                cntA[i] = (byte)k;
                for (int j = 0; j < k; j++) list.Add(new BoneWeight1 { boneIndex = one[j].boneIndex, weight = one[j].weight / sum });
            }
            PutWeights(mesh, cntA, list.ToArray());
            KeepLayout(mesh, layout);
        }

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
                float ragged = r * (0.75f + 0.35f * Noise(worldVerts[i] / Mathf.Max(r * 0.45f, 1e-3f), seed));
                if (d2 < ragged * ragged) { gone[i] = true; any = true; }
            }
            if (!any) return 0;
            return Drop(mesh, gone, false);
        }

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

        public static bool SurfaceAlongTris(Mesh mesh, Vector3[] wv, Vector3 p, Vector3 n, float depth, out Vector3 surf)
        {
            surf = p;
            if (mesh == null || mesh.vertexCount != wv.Length) return false;
            Vector3 o = p + n * depth, d = -n;
            float best = float.MaxValue;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var T = mesh.TriRead(s);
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

        static readonly int sT_mesh_drop__cut_write_ = Atsuko.Gore.Steps.Id("mesh drop (cut write)");
        public static int Drop(Mesh mesh, bool[] marked, bool keep)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            int dropped = 0;
            var list = new List<int>();
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.TriRead(s);
                list.Clear();
                for (int t = 0; t < tris.Length; t += 3)
                {
                    bool m = marked[tris[t]] || marked[tris[t + 1]] || marked[tris[t + 2]];
                    if (m == keep) { list.Add(tris[t]); list.Add(tris[t + 1]); list.Add(tris[t + 2]); }
                    else dropped++;
                }
                mesh.Tris(list, s, false);
            }
            return dropped;
        } finally { Atsuko.Gore.Steps.Add(sT_mesh_drop__cut_write_, __st0); } }

        public const int LipRings = 3;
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
                        float q = (float)(k - 2) / (rings - 2);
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
            m.SetVertices(v); m.SetNormals(nm); m.SetUVs(0, uv); m.Tris(tri, 0);
            m.RecalculateBounds();
            return m;
        }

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
            m.SetVertices(v); m.SetNormals(nm); m.SetUVs(0, uv); m.Tris(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        public static void FitLip(Mesh bowl, Matrix4x4 bowlToWorld, Vector3[] worldVerts, Vector3 centre, float r, int segs = 32)
        {
            var near = new List<Vector3>();
            float reach2 = r * 3.5f * r * 3.5f;
            foreach (var w in worldVerts) if ((w - centre).sqrMagnitude < reach2) near.Add(w);
            if (near.Count == 0) return;
            var toLocal = bowlToWorld.inverse;
            var v = bowl.VertRead();
            int count = (LipRings) * (segs + 1);
            for (int i = 0; i < count && i < v.Length; i++)
            {
                Vector3 pw = bowlToWorld.MultiplyPoint3x4(v[i]);
                Vector3 axis = bowlToWorld.MultiplyVector(Vector3.forward).normalized;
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
                if (best == float.MaxValue) continue;
                if (best2 == float.MaxValue) { b = a; best2 = best; }
                float ha = Vector3.Dot(a - pw, axis), hb = Vector3.Dot(b - pw, axis);
                float wa = 1f / (Mathf.Sqrt(best) + 1e-4f), wb = 1f / (Mathf.Sqrt(best2) + 1e-4f);
                float h = Mathf.Clamp((ha * wa + hb * wb) / (wa + wb), -r * 0.8f, r * 0.8f);
                int ring = i / (segs + 1);
                v[i] = toLocal.MultiplyPoint3x4(pw + axis * (h + 0.0015f + 0.0012f * ring));
            }
            bowl.SetVertices(v);
            bowl.RecalculateBounds();
        }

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
                    if (k == rings) z = -r * 0.05f;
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
            m.SetVertices(v); m.SetNormals(nm); m.SetUVs(0, uv); m.Tris(tri, 0);
            m.RecalculateBounds();
            return m;
        }
    }
}
