using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.91.19 (user: a cheaply shaped mesh of meat as a third option; the middle of the chest open; fitted to arms, legs and groin):
    // the meat is the body's OWN surface (a lighter LOD of each garment / skin), shrunk a few mm inward and on the same bones, so it
    // bends with knees, hips and ragdolls and has no gap at the groin or shoulders.
    //   torso: a wall of meat (thinner over the ribs, thick round the belly and hips), hollow inside: an opening goes through it and
    //          shows the ribs and guts, with the far wall behind them
    //   arms, legs: the surface alone; each wound presses a bowl into it (down to the bone for a gash)
    // Worked out once per wound (finer triangles only round wounds) on a background thread (25-55 ms for a body with 8 wounds in the
    // editor test: a hitch on the main one), nothing per pixel or per frame. Drawn by GoreMeat.shader.
    internal static class MeatMesh
    {
        // a wound, kept on a bone: skin point, way in, long axis
        internal struct Wound { public Transform Bone; public Vector3 A, D, L; public float R, Depth, Long; public bool Hole; }
        internal static Wound At(Transform bone, Vector3 a, Vector3 dir, float r, float depth, bool hole, Vector3 longAxis = default, float longHalf = 0f)
            => new Wound { Bone = bone, A = bone.InverseTransformPoint(a), D = bone.InverseTransformDirection(dir).normalized,
                           L = longHalf > 0f ? bone.InverseTransformDirection(longAxis).normalized : Vector3.zero, R = r, Depth = depth, Long = longHalf, Hole = hole };

        // one garment's shrunk surface in its rest pose (metres), shared by every body that wears it
        sealed class Shape
        {
            public Vector3[] P, N, O, I;        // skin point, smooth normal, meat outside, meat inside (torso wall)
            public BoneWeight[] W; public int[] T; public float[] Torso; public float K;   // K: metres per mesh unit
            public bool Ready, Bad;
            // read from the mesh on the main thread, worked out on the other one (Build)
            public Vector3[] RawV; public int[] RawT; public BoneWeight[] RawW; public int[] Part; public float[] WallOf; public Vector3[] At; public bool[,] Line;
        }
        // a piece worked out: lists kept for the next one
        sealed class Result
        {
            public Piece Q; public bool[] Off, Up; public Matrix4x4[] Mats; public bool Half;
            public readonly List<Vector3> V = new List<Vector3>(), Nn = new List<Vector3>(); public readonly List<Vector4> Uv = new List<Vector4>(); public readonly List<BoneWeight> Bw = new List<BoneWeight>(); public readonly List<int> Ti = new List<int>();
        }
        sealed class Piece { public SkinnedMeshRenderer Src, R; public Mesh M; public Shape S; public Transform[] Bones; public Matrix4x4[] Bind; }
        internal sealed class Body
        {
            internal GoreBody B; internal Transform Root;
            internal readonly Dictionary<object, List<Wound>> Own = new Dictionary<object, List<Wound>>();
            internal bool Dirty;
        }
        static readonly Dictionary<Body, List<Piece>> all = new Dictionary<Body, List<Piece>>();
        static readonly Dictionary<Mesh, Shape> shapes = new Dictionary<Mesh, Shape>();
        static readonly List<Body> queue = new List<Body>();
        static int logs;
        internal static Shader Shader;

        internal static bool OnTorso => Plugin.ShapedMeat != null && Plugin.ShapedMeat.Value && Shader != null;
        internal static bool OnLimbs => OnTorso && Plugin.ShapedLimbs.Value;

        // the body's meat, made on first use; null: none can be made (its meshes cannot be read): the other ways are used
        internal static Body Ensure(EFT.Player p, GoreBody b)
        {
            if (b.Meat != null) return all.ContainsKey(b.Meat) ? b.Meat : null;
            var m = b.Meat = new Body { B = b, Root = ((Component)p).transform };
            var w = System.Diagnostics.Stopwatch.StartNew();
            var made = new List<Piece>();
            try
            {
                foreach (var s in Pick(Cutter.MeatSkins(p)))
                {
                    var sh = ShapeOf(s);
                    if (sh == null) continue;
                    var go = new GameObject("body meat (gore meat)");
                    go.transform.SetParent(s.transform, false);
                    go.layer = s.gameObject.layer;
                    var r = go.AddComponent<SkinnedMeshRenderer>();
                    var mesh = new Mesh { name = "Gore body meat" }; mesh.MarkDynamic();
                    r.bones = s.bones; r.rootBone = s.rootBone; r.localBounds = s.localBounds;
                    r.updateWhenOffscreen = s.updateWhenOffscreen; r.quality = s.quality;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var mat = new Material(Shader); mat.SetFloat("_Seed", Random.Range(1f, 90f));
                    r.sharedMaterial = mat; r.enabled = false;
                    OwnedMesh.Own(go, mesh); OwnedMesh.Own(go, mat);
                    b.Made.Add(go);
                    go.AddComponent<Follow>().Init(s, r, m.Root);
                    made.Add(new Piece { Src = s, R = r, M = mesh, S = sh, Bones = s.bones, Bind = s.sharedMesh.bindposes });
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] shaped meat: " + e); }
            if (made.Count == 0)
            {
                Plugin.Log.LogInfo($"[Gore] shaped meat: no readable body mesh on {p.Profile?.Nickname}, the other meat is used");
                return null;
            }
            all[m] = made;
            int tri = 0; string names = ""; foreach (var q in made) { tri += (q.S.Ready ? q.S.T.Length : q.S.RawT.Length) / 3; names += " " + q.Src.name; }
            Plugin.Detail($"[Gore] shaped meat on {p.Profile?.Nickname}: from{names}, {tri} triangles in the garments, {w.Elapsed.TotalMilliseconds:0.0} ms");
            return m;
        }

        internal static void Set(Body m, object owner, List<Wound> ws)
        {
            if (m == null) return;
            if (ws == null || ws.Count == 0) m.Own.Remove(owner); else m.Own[owner] = new List<Wound>(ws);
            Mark(m);
        }
        internal static void Mark(Body m) { if (m == null || m.Dirty || !all.ContainsKey(m)) return; m.Dirty = true; queue.Add(m); }
        internal static void Refresh(Transform root)
        {
            if (root == null) return;
            foreach (var kv in all) if (kv.Key.Root == root) { Mark(kv.Key); return; }
        }
        internal static void Renderers(List<Renderer> into) { foreach (var kv in all) foreach (var q in kv.Value) if (q.R != null && q.R.enabled) into.Add(q.R); }

        // each frame: hand one changed body to the thread, or put one finished piece on screen
        static readonly List<Result> results = new List<Result>();
        static int jobs, put; static volatile int stage;   // stage 0 idle, 1 at work, 2 done
        static Body at; static double workMs, mainMs; static System.Exception failed;
        internal static void Tick()
        {
            if (stage == 1) return;
            if (stage == 2) { Put(); return; }
            if (queue.Count == 0) return;
            var m = queue[0]; queue.RemoveAt(0); m.Dirty = false;
            if (!all.TryGetValue(m, out var ps)) return;
            if (m.Root == null) { Clean(); return; }
            var w = System.Diagnostics.Stopwatch.StartNew();
            Gather(m); jobs = 0; put = 0; at = m; failed = null;
            foreach (var q in ps)
            {
                if (q.R == null || q.S.Bad) continue;
                if (jobs == results.Count) results.Add(new Result());
                var o = results[jobs++]; o.Q = q; Where(m, q, o);
            }
            if (jobs == 0) { bool gone = true; foreach (var q in ps) if (q.R != null) gone = false; if (gone) all.Remove(m); return; }
            mainMs = w.Elapsed.TotalMilliseconds; stage = 1;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                var tw = System.Diagnostics.Stopwatch.StartNew();
                try { for (int i = 0; i < jobs; i++) { Build(results[i].Q.S); Press(results[i]); } } catch (System.Exception e) { failed = e; }
                workMs = tw.Elapsed.TotalMilliseconds; stage = 2;
            });
        }
        static void Put()
        {
            if (failed != null) { if (logs++ < 20) Plugin.Log.LogWarning("[Gore] shaped meat: " + failed); stage = 0; return; }
            var w = System.Diagnostics.Stopwatch.StartNew(); var o = results[put++]; var q = o.Q;
            try
            {
                if (q.R != null && q.M != null)
                {
                    var M = q.M;
                    if (o.Ti.Count == 0) Show(q, false);
                    else
                    {
                        M.Clear();
                        M.indexFormat = o.V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
                        M.SetVertices(o.V); M.SetNormals(o.Nn); M.SetUVs(0, o.Uv); M.SetTriangles(o.Ti, 0); M.boneWeights = o.Bw.ToArray(); M.bindposes = q.Bind;
                        if (o.Half) q.R.updateWhenOffscreen = true;
                        Show(q, true);
                    }
                }
            }
            catch (System.Exception e) { if (logs++ < 20) Plugin.Log.LogWarning("[Gore] shaped meat: " + e); }
            mainMs += w.Elapsed.TotalMilliseconds;
            if (put < jobs) return;
            stage = 0;
            int tris = 0; for (int i = 0; i < jobs; i++) { tris += results[i].Ti.Count / 3; results[i].Q = null; }
            if (logs++ < 60 || mainMs > 8.0) Plugin.Detail($"[Gore] shaped meat worked: {world.Count} wounds, {tris} triangles, {mainMs:0.0} ms (+ {workMs:0.0} ms on another thread)");
        }
        static void Clean()
        {
            var dead = new List<Body>(); foreach (var kv in all) if (kv.Key.Root == null) dead.Add(kv.Key);
            foreach (var d in dead) all.Remove(d);
            var gone = new List<Mesh>(); foreach (var kv in shapes) if (kv.Key == null) gone.Add(kv.Key);
            foreach (var g in gone) shapes.Remove(g);
        }

        // ---------------- the source: one LOD of each garment ----------------
        static string Stem(string n)
        {
            n = n.ToLowerInvariant(); int k = n.LastIndexOf("lod");
            if (k < 0) return n;
            int e = k + 3; while (e < n.Length && (char.IsDigit(n[e]) || n[e] == '_')) e++;
            return n.Substring(0, k) + n.Substring(e);
        }
        static int Tris(Mesh m) { long c = 0; for (int i = 0; i < m.subMeshCount; i++) c += m.GetIndexCount(i); return (int)(c / 3); }
        static List<SkinnedMeshRenderer> Pick(List<SkinnedMeshRenderer> skins)
        {
            const int Most = 6500;
            var best = new Dictionary<string, (SkinnedMeshRenderer s, int t)>();
            foreach (var s in skins)
            {
                if (s == null || s.sharedMesh == null || !s.sharedMesh.isReadable || !s.gameObject.activeInHierarchy) continue;
                string n = s.name.ToLowerInvariant();
                if (n.Contains("head") || n.Contains("hand") || n.Contains("feet") || n.Contains("boot") || n.Contains("shoe") || n.Contains("hair") || n.Contains("watch")) continue;
                int t = Tris(s.sharedMesh);
                if (t < 150) continue;   // a small thing
                var g = s.GetComponentInParent<LODGroup>();
                string key = (g != null ? g.GetInstanceID().ToString() : "") + Stem(s.name);
                // the finest one within the limit, else the coarsest
                if (!best.TryGetValue(key, out var h) || (t <= Most ? h.t > Most || t > h.t : t < h.t)) best[key] = (s, t);
            }
            var o = new List<SkinnedMeshRenderer>(); foreach (var kv in best) o.Add(kv.Value.s);
            return o;
        }

        static string BoneName(Transform t) { while (t != null && !t.name.StartsWith("Base Human")) t = t.parent; return t != null ? t.name : ""; }
        // 0 torso, 1 limb, 2 left out (head, hands, feet)
        static int Part(string n)
        {
            if (n.Contains("Upperarm") || n.Contains("Forearm") || n.Contains("Thigh") || n.Contains("Calf")) return 1;
            if (n.Contains("Head") || n.Contains("Palm") || n.Contains("Hand") || n.Contains("Digit") || n.Contains("Finger") || n.Contains("Foot") || n.Contains("Toe")) return 2;
            return 0;
        }
        static float Wall(string n) => n.Contains("Pelvis") || n == "" ? 0.045f : n.Contains("Spine1") ? 0.035f : n.Contains("Spine2") ? 0.025f : n.Contains("Neck") ? 0.015f : 0.02f;

        static Shape ShapeOf(SkinnedMeshRenderer s)
        {
            var src = s.sharedMesh;
            if (shapes.TryGetValue(src, out var have)) return have;
            var bones = s.bones; var bind = src.bindposes; var bw = src.boneWeights; var v = src.vertices;
            if (bones == null || bind.Length == 0 || bind.Length > bones.Length || bw.Length != v.Length) return null;
            int nb = bind.Length; var part = new int[nb]; var wall = new float[nb]; var at = new Vector3[nb]; float k = 0f;
            for (int i = 0; i < nb; i++)
            {
                string n = BoneName(bones[i]);
                part[i] = Part(n); wall[i] = Wall(n); at[i] = bind[i].inverse.MultiplyPoint3x4(Vector3.zero);
                if (k == 0f && bones[i] != null) k = ((Vector3)(bones[i].localToWorldMatrix * bind[i]).GetColumn(0)).magnitude;
            }
            if (k < 1e-6f) return null;
            var line = new bool[nb, nb];   // bones in one chain of the same part
            for (int b = 0; b < nb; b++) for (int x = 0; x < nb; x++)
                line[b, x] = x != b && part[x] == part[b] && bones[x] != null && bones[b] != null && (bones[x].IsChildOf(bones[b]) || bones[b].IsChildOf(bones[x]));
            var sh = new Shape { K = k, RawV = v, RawT = src.triangles, RawW = bw, Part = part, WallOf = wall, At = at, Line = line };
            // a mesh of ours (cut already, one body only) is not kept
            if (!src.name.Contains("(gore)")) shapes[src] = sh;
            return sh;
        }
        internal static bool KeepLayers;   // tests only: as before 1.2.91.20
        static void Build(Shape sh)
        {
            if (sh.Ready || sh.Bad) return;
            float k = sh.K; var v = sh.RawV; var bw = sh.RawW; var part = sh.Part; var wall = sh.WallOf; var at = sh.At; int nb = part.Length;
            // corners split along texture seams are one again
            var map = new Dictionary<Vector3Int, int>(v.Length); var to = new int[v.Length];
            var P0 = new List<Vector3>(); var W0 = new List<BoneWeight>();
            for (int i = 0; i < v.Length; i++)
            {
                Vector3 q = v[i] * (k * 5000f); var key = new Vector3Int(Mathf.RoundToInt(q.x), Mathf.RoundToInt(q.y), Mathf.RoundToInt(q.z));
                if (!map.TryGetValue(key, out int j)) { j = P0.Count; map[key] = j; P0.Add(v[i] * k); W0.Add(bw[i]); }
                to[i] = j;
            }
            int c = P0.Count;
            var torso = new float[c]; var outw = new float[c]; var thick = new float[c];
            for (int i = 0; i < c; i++)
            {
                void Add(int b, float f)
                {
                    if (f <= 0f || b >= nb) return;
                    if (part[b] == 0) torso[i] += f; else if (part[b] == 2) outw[i] += f;
                    thick[i] += (part[b] == 0 ? wall[b] : 0.02f) * f;
                }
                var w = W0[i]; Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
            }
            var T = new List<int>(); var tri = sh.RawT;
            for (int i = 0; i + 2 < tri.Length; i += 3)
            {
                int a = to[tri[i]], b = to[tri[i + 1]], d = to[tri[i + 2]];
                if (a == b || b == d || a == d || outw[a] > 0.5f || outw[b] > 0.5f || outw[d] > 0.5f) continue;
                T.Add(a); T.Add(b); T.Add(d);
            }
            if (T.Count < 150) { sh.Bad = true; return; }
            // smooth normals (over the cloth's folds), then the shrunk outside
            var N0 = new Vector3[c];
            for (int i = 0; i < T.Count; i += 3)
            {
                Vector3 f = Vector3.Cross(P0[T[i + 1]] - P0[T[i]], P0[T[i + 2]] - P0[T[i]]);
                N0[T[i]] += f; N0[T[i + 1]] += f; N0[T[i + 2]] += f;
            }
            for (int i = 0; i < c; i++) N0[i] = (N0[i] * 1e4f).normalized;
            for (int it = 0; it < 3; it++) N0 = Blur(N0, T, 0.6f, true);
            // 1.2.91.20 (user picture: flat red pieces through a vest and an open shirt): thin cloth with two sides (flaps, collars, hems,
            // straps) is not a body: no meat from it. Found by the other side of the cloth lying within 2 cm behind a corner
            var thin = new bool[c]; var cell = new Dictionary<Vector3Int, List<int>>(); const float G = 0.02f;
            Vector3Int CellOf(Vector3 p) => new Vector3Int(Mathf.FloorToInt(p.x / G), Mathf.FloorToInt(p.y / G), Mathf.FloorToInt(p.z / G));
            var used = new bool[c]; foreach (int i in T) used[i] = true;
            for (int i = 0; i < c; i++) { if (!used[i]) continue; var ck = CellOf(P0[i]); if (!cell.TryGetValue(ck, out var cl)) cell[ck] = cl = new List<int>(); cl.Add(i); }
            for (int i = 0; i < c; i++)
            {
                if (!used[i]) continue;
                var ck = CellOf(P0[i]);
                for (int x = -1; x <= 1 && !thin[i]; x++) for (int y = -1; y <= 1 && !thin[i]; y++) for (int z = -1; z <= 1 && !thin[i]; z++)
                {
                    if (!cell.TryGetValue(new Vector3Int(ck.x + x, ck.y + y, ck.z + z), out var cl)) continue;
                    foreach (int j in cl)
                    {
                        if (j == i || Vector3.Dot(N0[i], N0[j]) > -0.5f) continue;
                        Vector3 e = P0[j] - P0[i]; float into = -Vector3.Dot(e, N0[i]);
                        if (into < -0.002f || into > 0.02f || (e + N0[i] * into).sqrMagnitude > 0.015f * 0.015f) continue;
                        thin[i] = true; break;
                    }
                }
            }
            // 1.2.91.20: only under the innermost layer: meat made from a jacket over a shirt came out through the shirt. A layer facing the
            // same way 1.5 - 7 cm further in = this one is clothing over it. Points: corners, edge middles, triangle middles
            var pp = new List<Vector3>(); var pn = new List<Vector3>(); var pc = new Dictionary<Vector3Int, List<int>>();
            void Point(Vector3 p, Vector3 n) { var ck = CellOf(p); if (!pc.TryGetValue(ck, out var cl)) pc[ck] = cl = new List<int>(); cl.Add(pp.Count); pp.Add(p); pn.Add(n); }
            for (int i = 0; i < c; i++) if (used[i]) Point(P0[i], N0[i]);
            for (int i = 0; i < T.Count; i += 3)
            {
                int a = T[i], b = T[i + 1], d = T[i + 2]; Vector3 fn = Vector3.Cross((P0[b] - P0[a]) * 100f, (P0[d] - P0[a]) * 100f).normalized;
                Point((P0[a] + P0[b]) * 0.5f, fn); Point((P0[b] + P0[d]) * 0.5f, fn); Point((P0[d] + P0[a]) * 0.5f, fn); Point((P0[a] + P0[b] + P0[d]) / 3f, fn);
            }
            for (int i = 0; i < c && !KeepLayers; i++)
            {
                if (!used[i] || thin[i]) continue;
                for (float s = 0.02f; s < 0.07f && !thin[i]; s += 0.015f)
                {
                    Vector3 at0 = P0[i] - N0[i] * s; var ck = CellOf(at0);
                    for (int x = -1; x <= 1 && !thin[i]; x++) for (int y = -1; y <= 1 && !thin[i]; y++) for (int z = -1; z <= 1 && !thin[i]; z++)
                    {
                        if (!pc.TryGetValue(new Vector3Int(ck.x + x, ck.y + y, ck.z + z), out var cl)) continue;
                        foreach (int j in cl)
                        {
                            if (Vector3.Dot(N0[i], pn[j]) < 0.6f) continue;
                            Vector3 e = pp[j] - P0[i]; float into = -Vector3.Dot(e, N0[i]);
                            if (into < 0.012f || (e + N0[i] * into).sqrMagnitude > 0.011f * 0.011f) continue;
                            thin[i] = true; break;
                        }
                    }
                }
            }
            int kept = 0;
            for (int i = 0; i < T.Count; i += 3)
            {
                if ((thin[T[i]] ? 1 : 0) + (thin[T[i + 1]] ? 1 : 0) + (thin[T[i + 2]] ? 1 : 0) >= 2) continue;
                T[kept] = T[i]; T[kept + 1] = T[i + 1]; T[kept + 2] = T[i + 2]; kept += 3;
            }
            T.RemoveRange(kept, T.Count - kept);
            if (T.Count < 150) { sh.Bad = true; return; }
            // the middle line of the part a corner belongs to: the wall never reaches past it
            Vector3 Middle(int i)
            {
                int b = W0[i].boneIndex0; Vector3 p = P0[i];
                if (b >= nb) return p;
                Vector3 best = at[b] * k; float bd = (p - best).sqrMagnitude;
                for (int x = 0; x < nb; x++)
                {
                    if (!sh.Line[b, x]) continue;
                    Vector3 a0 = at[b] * k, ab = at[x] * k - a0; if (ab.sqrMagnitude < 1e-6f) continue;
                    Vector3 q = a0 + ab * Mathf.Clamp01(Vector3.Dot(p - a0, ab) / ab.sqrMagnitude); float d = (p - q).sqrMagnitude;
                    if (d < bd) { bd = d; best = q; }
                }
                return best;
            }
            var O0 = new Vector3[c]; var I0 = new Vector3[c];
            for (int i = 0; i < c; i++)
            {
                Vector3 mid = Middle(i) - P0[i]; float room = mid.magnitude;
                Vector3 inw = -N0[i]; if (room > 0.01f && !KeepLayers) inw = (inw + mid / room * (Vector3.Dot(inw, mid) > 0f ? 0.8f : 0f)).normalized;
                O0[i] = P0[i] - N0[i] * Mathf.Min(0.004f, room * 0.25f);
                I0[i] = P0[i] + inw * Mathf.Max(0.007f, Mathf.Min(thick[i], room * 0.5f));
            }
            for (int it = 0; it < 3; it++) I0 = Blur(I0, T, 0.5f, false);   // the inside wall: soft, no cloth folds
            sh.P = P0.ToArray(); sh.N = N0; sh.O = O0; sh.I = I0; sh.W = W0.ToArray(); sh.T = T.ToArray(); sh.Torso = torso;
            sh.RawV = null; sh.RawT = null; sh.RawW = null; sh.Line = null; sh.Ready = true;
        }
        static Vector3[] Blur(Vector3[] x, List<int> T, float f, bool unit)
        {
            var s = new Vector3[x.Length]; var n = new int[x.Length];
            for (int i = 0; i < T.Count; i += 3)
            {
                int a = T[i], b = T[i + 1], c = T[i + 2];
                s[a] += x[b] + x[c]; s[b] += x[a] + x[c]; s[c] += x[a] + x[b]; n[a] += 2; n[b] += 2; n[c] += 2;
            }
            for (int i = 0; i < s.Length; i++)
            {
                s[i] = n[i] > 0 ? Vector3.Lerp(x[i], s[i] / n[i], f) : x[i];
                if (unit && s[i].sqrMagnitude > 1e-8f) s[i] = s[i].normalized;
            }
            return s;
        }

        // ---------------- the wounds ----------------
        struct Dent { public Vector3 A, D, L; public float R, Depth, Long, Seed; public bool Hole; }   // rest pose
        static readonly List<Wound> world = new List<Wound>();   // here: world points (Bone unused)
        static readonly List<(Vector3 a, Vector3 b, float r)> skinHoles = new List<(Vector3, Vector3, float)>();
        static readonly List<Dent> dents = new List<Dent>();
        static void Gather(Body m)
        {
            world.Clear();
            foreach (var kv in m.Own) foreach (var w in kv.Value)
                if (w.Bone != null) world.Add(new Wound { A = w.Bone.TransformPoint(w.A), D = w.Bone.TransformDirection(w.D).normalized, L = w.Bone.TransformDirection(w.L), R = w.R, Depth = w.Depth, Long = w.Long, Hole = w.Hole });
            // the skin's own holes (each layer of clothes and each LOD has its own copy of the same one)
            skinHoles.Clear(); BodyCopy.HoleTunnels(m.Root, skinHoles);
            int own = world.Count;
            foreach (var h in skinHoles)
            {
                if (world.Count >= 64) break;
                Vector3 d = (h.b - h.a).normalized, at = h.b - d * Mathf.Clamp(h.r * 1.8f, 0.03f, 0.08f);   // BodyCopy.TryHole: the hole's end is that far under the skin
                bool dup = false;
                for (int i = 0; i < world.Count && !dup; i++)
                {
                    var o = world[i]; float gap = (o.A - at).sqrMagnitude;
                    if (i < own) dup = o.Hole && gap < o.R * o.R;
                    else if (gap < 0.006f * 0.006f) { dup = true; if (h.r > o.R) { o.R = h.r; o.Depth = 0.015f + h.r * 0.5f; world[i] = o; } }
                }
                if (!dup) world.Add(new Wound { A = at, D = d, R = h.r, Depth = 0.015f + h.r * 0.5f });
            }
        }

        static readonly List<Vector3> P = new List<Vector3>(), O = new List<Vector3>(), I = new List<Vector3>(), N = new List<Vector3>();
        static readonly List<BoneWeight> W = new List<BoneWeight>();
        static readonly List<float> To = new List<float>(), deepAt = new List<float>();
        static readonly List<int> tA = new List<int>(), tB = new List<int>(), still = new List<int>();
        static readonly Dictionary<long, int> mids = new Dictionary<long, int>(), edges = new Dictionary<long, int>();
        static readonly HashSet<long> torn = new HashSet<long>();
        static Vector3[] posed = new Vector3[0]; static Matrix4x4[] mats = new Matrix4x4[0];
        static int[] outAt = new int[0], inAt = new int[0];

        static long Key(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
        static void Tri(List<int> l, int a, int b, int c) { l.Add(a); l.Add(b); l.Add(c); }

        // main thread: where the bones are, and what is gone
        static void Where(Body m, Piece q, Result r)
        {
            int nb = q.Bind.Length; var gb = m.B; bool half = gb.Halved && gb.HalfRoot != null;
            if (r.Mats == null || r.Mats.Length < nb) r.Mats = new Matrix4x4[nb];
            r.Off = new bool[nb]; r.Up = new bool[nb]; r.Half = half;
            for (int i = 0; i < nb; i++)
            {
                var b = i < q.Bones.Length ? q.Bones[i] : null;
                if (b == null) { r.Mats[i] = Matrix4x4.zero; continue; }
                r.Mats[i] = b.localToWorldMatrix * q.Bind[i];
                foreach (var ct in gb.Cut) if (ct != null && b.IsChildOf(ct)) { r.Off[i] = true; break; }
                r.Up[i] = half && b.IsChildOf(gb.HalfRoot);
            }
        }

        static void Press(Result r)
        {
            r.V.Clear(); r.Nn.Clear(); r.Uv.Clear(); r.Bw.Clear(); r.Ti.Clear();
            var s = r.Q.S; if (!s.Ready) return;
            int c = s.P.Length, nb = r.Q.Bind.Length; mats = r.Mats; var offB = r.Off; var upB = r.Up; bool half = r.Half;
            var ov = r.V; var ouv = r.Uv; var ow = r.Bw; var ot = r.Ti;
            // where each corner is now (to find the wounds on this surface, whatever the pose)
            if (posed.Length < c) posed = new Vector3[c];
            float inv = 1f / s.K;
            for (int i = 0; i < c; i++)
            {
                var w = s.W[i]; Vector3 p = s.P[i] * inv, o = mats[w.boneIndex0].MultiplyPoint3x4(p) * w.weight0;
                if (w.weight1 > 0f) o += mats[w.boneIndex1].MultiplyPoint3x4(p) * w.weight1;
                if (w.weight2 > 0f) o += mats[w.boneIndex2].MultiplyPoint3x4(p) * w.weight2;
                if (w.weight3 > 0f) o += mats[w.boneIndex3].MultiplyPoint3x4(p) * w.weight3;
                posed[i] = o;
            }
            dents.Clear(); bool open = false;
            foreach (var w in world) if (Land(s, w, out var d)) { dents.Add(d); open |= d.Hole; }
            // an opening in the jacket also shows the trousers' inside wall (and the other way round)
            foreach (var w in world) open |= w.Hole;
            if (dents.Count == 0 && !open) return;

            // the triangles still on this body: not those of a limb that came off, nor across the cut of a halved body
            P.Clear(); O.Clear(); I.Clear(); N.Clear(); W.Clear(); To.Clear(); tA.Clear(); still.Clear();
            P.AddRange(s.P); O.AddRange(s.O); I.AddRange(s.I); N.AddRange(s.N); To.AddRange(s.Torso);
            var side = new byte[c];
            for (int i = 0; i < c; i++)
            {
                var w = s.W[i]; float off = 0f, up = 0f;
                void Add(int b, float f) { if (f <= 0f || b >= nb) return; if (offB[b]) off += f; if (upB[b]) up += f; }
                Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                side[i] = (byte)(off > 0.5f ? 2 : half && up > 0.5f ? 1 : 0);
                if (half) w = Only(w, upB, up > 0.5f);
                W.Add(w);
            }
            for (int i = 0; i < s.T.Length; i += 3)
            {
                int a = s.T[i], b = s.T[i + 1], d = s.T[i + 2];
                if (side[a] == 2 || side[a] != side[b] || side[b] != side[d]) continue;
                Tri(Near(a, b) || Near(b, d) || Near(d, a) ? tA : still, a, b, d);
            }
            // finer triangles round the wounds (edges are split the same way on both sides: no gaps)
            for (int pass = 0; pass < 5 && P.Count < 14000; pass++)
            {
                mids.Clear(); tB.Clear(); int before = P.Count;
                for (int i = 0; i < tA.Count; i += 3)
                {
                    int a = tA[i], b = tA[i + 1], d = tA[i + 2];
                    int ab = Mid(a, b), bd = Mid(b, d), da = Mid(d, a); int n = (ab >= 0 ? 1 : 0) + (bd >= 0 ? 1 : 0) + (da >= 0 ? 1 : 0);
                    if (n == 0) { Tri(tB, a, b, d); continue; }
                    if (n == 3) { Tri(tB, a, ab, da); Tri(tB, ab, b, bd); Tri(tB, da, bd, d); Tri(tB, ab, bd, da); continue; }
                    // turned so that the first edge is split (with two: the first and the second)
                    while (!(ab >= 0 && (n == 1 || bd >= 0))) { int x = a; a = b; b = d; d = x; x = ab; ab = bd; bd = da; da = x; }
                    if (n == 1) { Tri(tB, a, ab, d); Tri(tB, ab, b, d); }
                    else { Tri(tB, ab, b, bd); Tri(tB, a, ab, bd); Tri(tB, a, bd, d); }
                }
                tA.Clear(); tA.AddRange(tB);
                if (P.Count == before) break;
            }
            int total = P.Count;
            // bowls and lumps
            deepAt.Clear();
            for (int i = 0; i < total; i++)
            {
                Vector3 p = O[i], n = N[i], way = Vector3.zero; float best = 0f, deep = 0f;
                foreach (var d in dents)
                {
                    if (d.Hole || Vector3.Dot(n, d.D) > 0.35f) continue;
                    Vector3 o = p - d.A; float t = Vector3.Dot(o, d.D);
                    if (t < -0.03f - d.R || t >= d.Depth) continue;
                    Vector3 e = o - d.D * t; if (d.Long > 0f) e -= d.L * Mathf.Clamp(Vector3.Dot(e, d.L), -d.Long, d.Long);
                    if (e.sqrMagnitude > d.R * d.R * 2f) continue;
                    float R = d.R * (1.05f + 0.35f * Noise(p * 110f + Vector3.one * d.Seed)), x = e.sqrMagnitude / Mathf.Max(R * R, 1e-8f);
                    if (x >= 1f) continue;
                    float push = d.Depth * Mathf.Pow(1f - x, 0.55f) - t;
                    if (push > best) { best = push; way = d.D; }
                }
                if (best > 0f)
                {
                    if (To[i] > 0.5f) best = Mathf.Min(best, (I[i] - p).magnitude * 0.8f);   // not through the torso's wall
                    deep = Mathf.Clamp01(best / 0.08f);
                }
                deepAt.Add(deep);
                O[i] = p + way * best - n * (0.002f * Noise(p * 70f));
                I[i] -= n * (0.008f * Noise(p * 45f + new Vector3(9f, 3f, 5f)));   // further into the hollow, never toward the skin
            }
            // put together: the outside near wounds; the torso's inside wall when it is open; torn walls round the openings
            ov.Clear(); ouv.Clear(); ow.Clear(); ot.Clear(); edges.Clear(); torn.Clear();
            if (outAt.Length < total) { outAt = new int[total + 2000]; inAt = new int[total + 2000]; }
            for (int i = 0; i < total; i++) outAt[i] = inAt[i] = -1;
            int Out(int i) { if (outAt[i] < 0) { outAt[i] = ov.Count; ov.Add(O[i] * inv); ouv.Add(new Vector4(O[i].x, O[i].y, O[i].z, deepAt[i])); ow.Add(W[i]); } return outAt[i]; }
            int In(int i) { if (inAt[i] < 0) { inAt[i] = ov.Count; ov.Add(I[i] * inv); ouv.Add(new Vector4(I[i].x, I[i].y, I[i].z, 0.7f)); ow.Add(W[i]); } return inAt[i]; }
            void Edge(int a, int b) { long k = Key(a, b); edges[k] = edges.ContainsKey(k) ? 0 : a < b ? 1 : 2; }
            for (int i = 0; i < tA.Count; i += 3)
            {
                int a = tA[i], b = tA[i + 1], d = tA[i + 2];
                bool tor = To[a] + To[b] + To[d] > 1.5f;
                if (open && tor && Opened((P[a] + P[b] + P[d]) / 3f, (N[a] + N[b] + N[d]) / 3f)) { torn.Add(Key(a, b)); torn.Add(Key(b, d)); torn.Add(Key(d, a)); continue; }
                if (Band((P[a] + P[b] + P[d]) / 3f)) Tri(ot, Out(a), Out(b), Out(d));   // 1.2.91.20: only close round a wound (big triangles reached far out under the clothes)
                if (!open || !tor) continue;
                Tri(ot, In(a), In(d), In(b));
                Edge(a, b); Edge(b, d); Edge(d, a);
            }
            if (open)
            {
                for (int i = 0; i < still.Count; i += 3)
                {
                    int a = still[i], b = still[i + 1], d = still[i + 2];
                    if (To[a] + To[b] + To[d] > 1.5f) Tri(ot, In(a), In(d), In(b));
                }
                // only where an opening tore it (not at a collar or hem: a red ring there would show)
                foreach (var kv in edges)
                {
                    if (kv.Value == 0 || !torn.Contains(kv.Key)) continue;
                    int lo = (int)(kv.Key >> 32), hi = (int)(kv.Key & 0xffffffffL), a = kv.Value == 1 ? lo : hi, b = kv.Value == 1 ? hi : lo;
                    Tri(ot, Out(b), Out(a), In(a)); Tri(ot, Out(b), In(a), In(b));
                }
            }
            for (int i = 0; i < ov.Count; i++) r.Nn.Add(Vector3.zero);
            for (int i = 0; i < ot.Count; i += 3)
            {
                int a = ot[i], b = ot[i + 1], d = ot[i + 2]; Vector3 f = Vector3.Cross((ov[b] - ov[a]) * (s.K * 100f), (ov[d] - ov[a]) * (s.K * 100f));
                r.Nn[a] += f; r.Nn[b] += f; r.Nn[d] += f;
            }
            for (int i = 0; i < ov.Count; i++) { var n = r.Nn[i]; float l = n.magnitude; r.Nn[i] = l > 1e-9f ? n / l : Vector3.up; }
        }

        static void Show(Piece q, bool any)
        {
            // a skinned renderer keeps buffers sized for the mesh it drew first: off, the mesh given again, on (Cutter.Rebind)
            bool was = q.R.enabled; q.R.enabled = false; q.R.sharedMesh = any ? q.M : null;
            var f = q.R.GetComponent<Follow>(); if (f != null) f.Set(any, was);
        }

        static BoneWeight Only(BoneWeight w, bool[] up, bool want)
        {
            bool Ok(int b) => b < up.Length && up[b] == want;
            if (!Ok(w.boneIndex0)) w.weight0 = 0f;
            if (!Ok(w.boneIndex1)) w.weight1 = 0f;
            if (!Ok(w.boneIndex2)) w.weight2 = 0f;
            if (!Ok(w.boneIndex3)) w.weight3 = 0f;
            return Whole(w);
        }
        static BoneWeight Whole(BoneWeight w)
        {
            float t = w.weight0 + w.weight1 + w.weight2 + w.weight3;
            if (t < 1e-6f) { w.weight0 = 1f; return w; }
            w.weight0 /= t; w.weight1 /= t; w.weight2 /= t; w.weight3 /= t; return w;
        }

        // the wound on this surface: the triangle its line goes in through, and from there back to the rest pose
        static bool Land(Shape s, Wound w, out Dent d)
        {
            d = default; float best = w.Hole ? 0.09f : 0.05f; int bi = -1; float bu = 0f, bv = 0f;
            for (int i = 0; i < s.T.Length; i += 3)
            {
                int a = s.T[i], b = s.T[i + 1], c = s.T[i + 2];
                if (w.Hole && s.Torso[a] + s.Torso[b] + s.Torso[c] < 1.2f) continue;
                Vector3 pa = posed[a], e1 = posed[b] - pa, e2 = posed[c] - pa;
                Vector3 h = Vector3.Cross(w.D, e2); float det = Vector3.Dot(e1, h);
                if (det < 1e-12f) continue;   // from outside only
                Vector3 o = w.A - pa; float u = Vector3.Dot(o, h) / det; if (u < 0f || u > 1f) continue;
                Vector3 x = Vector3.Cross(o, e1); float v = Vector3.Dot(w.D, x) / det; if (v < 0f || u + v > 1f) continue;
                float t = Mathf.Abs(Vector3.Dot(e2, x) / det);
                if (t < best) { best = t; bi = i; bu = u; bv = v; }
            }
            if (bi < 0) return false;
            int A = s.T[bi], B = s.T[bi + 1], C = s.T[bi + 2]; float bw = 1f - bu - bv;
            var wt = s.W[bw >= bu && bw >= bv ? A : bu >= bv ? B : C];
            Matrix4x4 m = Matrix4x4.zero;
            for (int k = 0; k < 16; k++) m[k] = mats[wt.boneIndex0][k] * wt.weight0 + mats[wt.boneIndex1][k] * wt.weight1 + mats[wt.boneIndex2][k] * wt.weight2 + mats[wt.boneIndex3][k] * wt.weight3;
            m[15] = 1f; var back = m.inverse;
            d.A = s.P[A] * bw + s.P[B] * bu + s.P[C] * bv; d.D = back.MultiplyVector(w.D).normalized;
            d.L = w.Long > 0f ? back.MultiplyVector(w.L).normalized : Vector3.zero;
            d.R = w.R; d.Depth = w.Depth; d.Long = w.Long; d.Hole = w.Hole; d.Seed = bi * 0.37f;
            return d.D.sqrMagnitude > 0.5f;
        }

        static float Gap(in Dent d, Vector3 p)
        {
            Vector3 o = p - d.A; o -= d.D * Mathf.Clamp(Vector3.Dot(o, d.D), -0.02f, d.Hole ? 0.02f : Mathf.Min(d.Depth, 0.03f));
            if (d.Long > 0f) o -= d.L * Mathf.Clamp(Vector3.Dot(o, d.L), -d.Long, d.Long);
            return o.magnitude;
        }
        static bool Within(float band, float wide, Vector3 c, float len, bool split)
        {
            foreach (var d in dents)
            {
                if (split && len <= Mathf.Clamp(d.R * 0.4f, 0.005f, d.Hole ? 0.014f : 0.011f)) continue;
                float lim = d.R * wide + band + len * 0.6f, far = lim + d.Long + 0.03f; Vector3 o = c - d.A;
                if (Mathf.Abs(o.x) > far || Mathf.Abs(o.y) > far || Mathf.Abs(o.z) > far) continue;
                float g = Gap(d, c);
                if (split && d.Hole && g + len * 0.6f < d.R * 0.8f) continue;   // the middle of an opening is taken out: no finer triangles
                if (g < lim) return true;
            }
            return false;
        }
        // the outside is drawn there: the wound and a band round it (elsewhere it stays under the clothes)
        static bool Near(int a, int b) => Within(0.03f, 1.5f, (P[a] + P[b]) * 0.5f, (P[a] - P[b]).magnitude, false);
        static bool Band(Vector3 p)
        {
            foreach (var d in dents) if (Gap(d, p) < d.R * 1.35f + 0.012f) return true;
            return false;
        }
        static int Mid(int a, int b)
        {
            long k = Key(a, b);
            if (mids.TryGetValue(k, out int m)) return m;
            m = -1; Vector3 c = (P[a] + P[b]) * 0.5f; float len = (P[a] - P[b]).magnitude;
            if (len > 0.005f && Within(0.004f, 1.35f, c, len, true))
            {
                m = P.Count;
                P.Add(c); O.Add((O[a] + O[b]) * 0.5f); I.Add((I[a] + I[b]) * 0.5f); N.Add((N[a] + N[b]).normalized); To.Add((To[a] + To[b]) * 0.5f); W.Add(Mix(W[a], W[b]));
            }
            mids[k] = m; return m;
        }
        static bool Opened(Vector3 p, Vector3 n)
        {
            foreach (var d in dents)
            {
                if (!d.Hole || Vector3.Dot(n, d.D) > 0.35f) continue;
                Vector3 o = p - d.A; float t = Vector3.Dot(o, d.D);
                if (t < -0.05f - d.R * 0.5f || t > 0.04f + d.R * 0.7f) continue;
                float R = d.R * (0.9f + 0.4f * Noise(p * 60f + Vector3.one * d.Seed));
                if ((o - d.D * t).sqrMagnitude < R * R) return true;
            }
            return false;
        }
        static readonly int[] mi = new int[8]; static readonly float[] mw = new float[8];
        static BoneWeight Mix(BoneWeight a, BoneWeight b)
        {
            int n = 0;
            void Add(int i, float f)
            {
                if (f <= 0f) return;
                for (int k = 0; k < n; k++) if (mi[k] == i) { mw[k] += f; return; }
                mi[n] = i; mw[n++] = f;
            }
            Add(a.boneIndex0, a.weight0); Add(a.boneIndex1, a.weight1); Add(a.boneIndex2, a.weight2); Add(a.boneIndex3, a.weight3);
            Add(b.boneIndex0, b.weight0); Add(b.boneIndex1, b.weight1); Add(b.boneIndex2, b.weight2); Add(b.boneIndex3, b.weight3);
            for (int i = 0; i < n && i < 4; i++)
            {
                int k = i; for (int j = i + 1; j < n; j++) if (mw[j] > mw[k]) k = j;
                int ti = mi[i]; mi[i] = mi[k]; mi[k] = ti; float tw = mw[i]; mw[i] = mw[k]; mw[k] = tw;
            }
            var o = new BoneWeight();
            if (n > 0) { o.boneIndex0 = mi[0]; o.weight0 = mw[0]; }
            if (n > 1) { o.boneIndex1 = mi[1]; o.weight1 = mw[1]; }
            if (n > 2) { o.boneIndex2 = mi[2]; o.weight2 = mw[2]; }
            if (n > 3) { o.boneIndex3 = mi[3]; o.weight3 = mw[3]; }
            return Whole(o);
        }
        static float Noise(Vector3 p) => Mathf.Clamp01((Mathf.PerlinNoise(p.x + 100f, p.y + 100f) + Mathf.PerlinNoise(p.y + 137f, p.z + 100f) + Mathf.PerlinNoise(p.z + 171f, p.x + 119f)) / 3f);

        // shown with its garment; not far away or behind a wall
        sealed class Follow : MonoBehaviour
        {
            SkinnedMeshRenderer src, me; Transform body; bool any, last, near = true; float next;
            internal void Init(SkinnedMeshRenderer s, SkinnedMeshRenderer r, Transform b) { src = s; me = r; body = b; }
            internal void Set(bool a, bool was) { any = a; last = a && was; me.enabled = last; next = 0f; }
            void LateUpdate()
            {
                if (me == null || src == null) return;
                if (any && Time.time >= next)
                {
                    next = Time.time + 0.25f;
                    float far = Plugin.InsideFar != null ? Plugin.InsideFar.Value : 0f; var eye = Cutter.Eye();
                    near = far <= 0f || eye == null || (src.bounds.center - eye.position).sqrMagnitude < far * far || Atsuko.BloodFlow.ScopeReach.Far(src.bounds.center);
                    if (near && body != null && Atsuko.BloodFlow.Sight.Hidden(body, body.position)) near = false;
                }
                bool on = any && near && src.enabled && !src.forceRenderingOff;
                if (on == last) return;   // only on a change (the performance check switches it off by itself)
                last = on; me.enabled = on;
            }
        }
    }
}
