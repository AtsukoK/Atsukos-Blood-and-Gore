using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static partial class VoxBody
    {
        internal static Shader Shader;
        static readonly bool forced = Environment.GetEnvironmentVariable("BG_SOLID") == "1";
        static readonly bool keep = Environment.GetEnvironmentVariable("BG_SOLID_KEEP") == "1";
        internal static bool Test => forced;
        internal static bool Wanted => forced || Plugin.SolidBody != null && Plugin.SolidBody.Value;
        internal static bool On => Shader != null && Plugin.BodyShader != null && SkinPaint.On && (forced || Plugin.SolidBody != null && Plugin.SolidBody.Value);
        internal static bool Solid => On && Voxels.OwnHoles;
        const float Fifty = 13000f;
        static float Pow(int round, bool limb) => Mathf.Clamp01(Plugin.SolidPower.Value) * (round > 1 ? 0.5f : 1f) * (limb ? 0.6f : 1f);
        internal static float Boost(float e, int round, bool limb) => e >= Fifty ? e : Mathf.Lerp(e, Fifty, Pow(round, limb));
        internal static float Wide(float e, int round, bool limb) => Mathf.Lerp(1f, Plugin.SolidWide.Value, Pow(round, limb) * (1f - Mathf.InverseLerp(4500f, Fifty, e)));
        internal static float WeightOf(float e) => 1f + Mathf.Clamp((e - 4500f) / 2500f, 0f, 5f);
        internal static bool Bite(Player p, GoreBody b, Transform bone, Vector3 w, Vector3 outw, float r, float open, bool limb)
        {
            if (p == null || bone == null || !Cutter.EntrySide(p, w, -outw, out var on)) return false;
            var s = Cutter.EntryOn; Bullets++; Cutter.PlainHole(p, b, on, outw, bone, r * 0.85f, limb && Plugin.LimbInsides.Value);
            Hit(p, b, s, bone, on, -outw, r / 2.8f, Fifty, limb, 2f, open); return true;
        }
        internal static bool Crater(Player p, GoreBody b, Transform bone, Vector3 at, Vector3 outw, float size, int frags)
        {
            if (!Bite(p, b, bone, at, outw, 0.052f * size, 8f, false)) return false;
            Vector3 e1 = Vector3.Cross(outw, Mathf.Abs(outw.y) > 0.9f ? Vector3.right : Vector3.up).normalized, e2 = Vector3.Cross(outw, e1);
            Vector3 lA = bone.InverseTransformPoint(at), lO = bone.InverseTransformDirection(outw), l1 = bone.InverseTransformDirection(e1), l2 = bone.InverseTransformDirection(e2);
            int edge = Mathf.Clamp(Mathf.RoundToInt(3f * size), 1, 6); float a0 = UnityEngine.Random.Range(0f, 6.28f);
            for (int i = 0; i < edge + frags; i++)
            {
                bool big = i < edge; float a = a0 + i * 2.4f + UnityEngine.Random.Range(-0.4f, 0.4f);
                float far = big ? 0.055f * size * UnityEngine.Random.Range(0.8f, 1.3f) : UnityEngine.Random.Range(0.06f, 0.17f) * Mathf.Max(1f, size), r = big ? 0.034f * size * UnityEngine.Random.Range(0.7f, 1.15f) : UnityEngine.Random.Range(0.015f, 0.024f);
                VcLink.Later("solid blast: crater", () =>
                {
                    if (p == null || bone == null || Cutter.HalfGone(b, bone)) return;
                    Vector3 o = bone.TransformDirection(lO), u = bone.TransformDirection(l1) * Mathf.Cos(a) + bone.TransformDirection(l2) * Mathf.Sin(a);
                    Bite(p, b, bone, bone.TransformPoint(lA) + u * far, o, r, big ? 8f : 0f, false);
                });
            }
            return true;
        }
        static float Cell => Mathf.Clamp(Plugin.SolidCell != null ? Plugin.SolidCell.Value : 1f, 0.6f, 2f) / 100f;

        const int B = 12;
        const float Band = 0.1f;
        const float Far = 9f;

        sealed class Tpl
        {
            public string Key; public volatile bool Ready, Bad; public string Why;
            public List<Vector3> P = new List<Vector3>(); public List<BoneWeight> W = new List<BoneWeight>(); public List<int> T = new List<int>();
            public List<string> Names = new List<string>(); public List<Matrix4x4> Bind = new List<Matrix4x4>();
            public Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Matrix4x4> BindU;
            public Dictionary<string, Vector3> Joint = new Dictionary<string, Vector3>();
            public Vector3 Min; public float C; public int X, Y, Z; public sbyte[] F; public double Ms; public float LastUse;
            public Dictionary<long, List<int>> Hash = new Dictionary<long, List<int>>();
            public Dictionary<int, int> Near = new Dictionary<int, int>();
            public Vector3 Pel, Up, Rt, Fw; public float HNeck; public bool Model; public Inside In; public bool[] PUp; public int PUpI = -1, PLowI = -1; public HalfData HalfIn; public Dictionary<int, List<int>> InBlocks;
            public List<Bone> Bones = new List<Bone>(); public List<Bone> Flesh = new List<Bone>();
            public int At(int x, int y, int z) => x + X * (y + Y * z);
            public float Base(int x, int y, int z) => x < 0 || y < 0 || z < 0 || x >= X || y >= Y || z >= Z ? Band : F[At(x, y, z)] * (Band / 127f);
        }
        struct Bone { public Vector3 A, B; public float R0, R1; public bool Torso; }

        sealed class Block { public float[] Carve; public int Stamp; public BoneWeight[] FW; public int[] FI; public int State = -1; public bool Dirty; public List<Vector3> V, N; public List<Vector4> U0, U1, U2; public List<int> C; public List<int> I; }
        struct Shot { public Vector3 A, D; public float R, Depth; public Transform LimbBone; public Vector3 WAt, WDir; public string J0, J1; public float Push, Weight, Limit; public int Bullet; public bool Stump, Limb, Thru; public Vector3 WEnd; public Vector3[] Way; public Matrix4x4[] Pose; }
        sealed class Inst
        {
            public List<(Vector3 a, Vector3 b, float r)> Bored; public int BoredAt; public HashSet<int> BoredV;
            public Player P; public GoreBody G; public Transform Root; public Tpl T; public List<SkinnedMeshRenderer> Src;
            public Transform[] Bones; public GameObject Go; public SkinnedMeshRenderer R; public Mesh M;
            public readonly Dictionary<int, Block> Blocks = new Dictionary<int, Block>(); public readonly List<Shot> Queue = new List<Shot>();
            public SkinnedMeshRenderer In; public Mesh InM; public bool Hollowed; public readonly List<(Vector3 p, float w, int id)> Past = new List<(Vector3, float, int)>();
            public bool Shown, Remesh; public int Cuts; public bool[] Off;
            public bool Half; public int InCuts = -1, InAt; public bool[] InLost; public bool[] Up; public int UpI, LowI; public HalfData InNew; public BoneWeight[] CW; public int[] CI; public List<Vector4> OC; public volatile bool Slab; public bool SlabTried; public Vector3 WN, WC; public float WO, WR;
        }
        static readonly Dictionary<Transform, Inst> all = new Dictionary<Transform, Inst>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
        static readonly Dictionary<string, Tpl> tpls = new Dictionary<string, Tpl>();

        internal static bool Shows(Transform root) => all.Count > 0 && root != null && all.TryGetValue(root, out var i) && i.Shown;
        internal static int Shots, Meshed, LimbsOff; static double mainMs, mainMax, workSum, workMax; static int logs;
        internal static string Stats() => $"solid body {(On ? "ON" : "off")}: {all.Count} bodies, {tpls.Count} outfits, {Shots} shots, {Meshed} meshes ({(Meshed > 0 ? workSum / Meshed : 0):0.0} ms in the background on average, {workMax:0.0} worst; main thread {(Meshed > 0 ? mainMs / Meshed : 0):0.00} ms, {mainMax:0.00} worst), {LimbsOff} limbs shot off, {Missed} wounds met no flesh, {Grazed} grazed, {Beside} also under the cloth, {Ahead} outfits filled ahead; parts per update: carving {tCarve / Math.Max(1, Meshed):0}, limb check {tLeft / Math.Max(1, Meshed):0}, surface {tMesh / Math.Max(1, Meshed):0} ms (weights {tCorner / Math.Max(1, Meshed):0}, {nets / Math.Max(1, Meshed)} blocks, {corners} corners)";

        internal static void Hit(Player p, GoreBody g, SkinnedMeshRenderer src, Transform bone, Vector3 at, Vector3 dir, float r, float energy, bool limb, float push, float open = 0f)
        {
            if (!On || p == null || g == null) return;
            try
            {
                var root = ((Component)p).transform;
                if (!all.TryGetValue(root, out var b)) { long pm = Prof.Now; b = Make(p, g, root); Prof.Add("solid body make", pm); if (b != null) all[root] = b; }
                if (b == null) return;
                if (src == null || src.sharedMesh == null) src = b.Src.Count > 0 ? b.Src[0] : null;
                if (src == null) return;
                float big = Mathf.InverseLerp(1500f, 12000f, energy);
                float depth = Mathf.Clamp(0.035f + energy / 300f * 0.01f, 0.04f, 0.14f), fr = Mathf.Max(r * Mathf.Lerp(1.6f, 2.8f, big), b.T.C * 1.4f);
                if (!SkinPaint.ConvertAt(src, at, at + dir.normalized * 0.1f, Vector3.right, at, -dir, out var ra, out var rb, out _, out _, out float sc, out _, out _, out _)
                    && !SkinPaint.Convert(src, bone, at, at + dir.normalized * 0.1f, Vector3.Cross(dir, Vector3.up) + Vector3.right * 0.01f, at, out ra, out rb, out _, out _, out sc)) return;
                sc = Mathf.Max(sc, 1e-3f);
                var s = new Shot { A = ra, D = (rb - ra).normalized, R = fr / sc, Depth = depth / sc, WAt = at, WDir = dir, Push = push, Weight = WeightOf(energy) + open, Limit = Far, Bullet = Bullets };
                if (limb)
                {
                    var cut = Cutter.CutBone(bone); var next = cut != null ? Cutter.NextJoint(cut) : null;
                    if (cut != null && next != null) { s.LimbBone = cut; s.Limb = true; s.J0 = cut.name; s.J1 = next.name; }
                }
                b.Queue.Add(s); Shots++; if (Test) Made.Add((src, ra));
            }
            catch (Exception e) { if (logs++ < 20) Plugin.Log.LogWarning("[Gore] solid body: " + e); }
        }

        internal static bool Through(Player p, SkinnedMeshRenderer sa, Vector3 a, SkinnedMeshRenderer sb, Vector3 c, float r)
        {
            if (!On || p == null || !all.TryGetValue(((Component)p).transform, out var b)) return false; Vector3 way = c - a; float len = way.magnitude; if (len < 0.01f || len > 0.8f) return false; way /= len;
            bool Rest(SkinnedMeshRenderer s, Vector3 at, Vector3 to, out Vector3 x, out Vector3 y, out float k) { x = y = Vector3.zero; k = 1f; return s != null && SkinPaint.ConvertAt(s, at, at + to * 0.1f, Vector3.Cross(to, Vector3.up) + Vector3.right * 0.01f, at, -to, out x, out y, out _, out _, out k, out _, out _, out _); }
            if (!Rest(sa, a, way, out var a0, out var a1, out float ka) || !Rest(sb, c, -way, out var c0, out var c1, out float kc)) return false;
            float sc = Mathf.Max((ka + kc) * 0.5f, 1e-3f), R = Mathf.Max(r / sc, b.T.C * 0.75f), span = (c0 - a0).magnitude; Vector3 da = (a1 - a0).normalized * span, dc = (c1 - c0).normalized * span; const int N = 12; var q = new Vector3[N + 1];
            for (int i = 0; i <= N; i++) { float t = i / (float)N, m = t * t * (3f - 2f * t); q[i] = Vector3.Lerp(a0 + da * t, c0 + dc * (1f - t), m); }
            var pose = new Matrix4x4[b.Bones.Length]; for (int i = 0; i < pose.Length; i++) pose[i] = (b.Bones[i] != null ? b.Bones[i] : b.Root).localToWorldMatrix * b.T.Bind[i];
            b.Queue.Add(new Shot { A = a0, D = da.normalized, R = R, WAt = a, WDir = way, WEnd = c, Way = q, Pose = pose, Limit = Far, Bullet = Bullets, Weight = 1f, Thru = true });
            Shots++; Throughs++; return true;
        }
        internal static int Throughs;
        static void BoreInside(Inst b)
        {
            if (b.Bored == null || b.Bored.Count == 0) return; var d = b.T.In; if (d == null) return;
            if (b.BoredAt < b.Bored.Count)
            {
                if (b.BoredV == null) b.BoredV = new HashSet<int>();
                for (int n = b.BoredAt; n < b.Bored.Count; n++)
                {
                    var (x, y, r) = b.Bored[n]; Vector3 lo = Vector3.Min(x, y) - Vector3.one * r, hi = Vector3.Max(x, y) + Vector3.one * r;
                    foreach (var I in new[] { d.IRib, d.IGut }) for (int i = 0; i + 2 < I.Length; i += 3)
                    {
                        Vector3 A = d.P[I[i]], C = d.P[I[i + 1]], E = d.P[I[i + 2]];
                        if (A.x < lo.x && C.x < lo.x && E.x < lo.x || A.y < lo.y && C.y < lo.y && E.y < lo.y || A.z < lo.z && C.z < lo.z && E.z < lo.z || A.x > hi.x && C.x > hi.x && E.x > hi.x || A.y > hi.y && C.y > hi.y && E.y > hi.y || A.z > hi.z && C.z > hi.z && E.z > hi.z) continue;
                        bool hit = false; for (int u = 0; u <= 4 && !hit; u++) for (int v = 0; v <= 4 - u && !hit; v++) { Vector3 p = A + (C - A) * (u * 0.25f) + (E - A) * (v * 0.25f), s = y - x; p -= x + s * Mathf.Clamp01(Vector3.Dot(p - x, s) / Mathf.Max(s.sqrMagnitude, 1e-8f)); hit = p.sqrMagnitude < r * r; }
                        if (hit) { b.BoredV.Add(I[i]); b.BoredV.Add(I[i + 1]); b.BoredV.Add(I[i + 2]); }
                    }
                }
                b.BoredAt = b.Bored.Count;
            }
            foreach (int i in b.BoredV) { var q = oC[i]; if (q.w > -0.03f) { q.w = -0.03f; oC[i] = q; } if (!b.InLost[i]) { b.InLost[i] = true; lost.Add(i); } }
        }
        static void Bore(Inst b, Shot s)
        {
            var t = b.T; var q = s.Way; int N = q.Length - 1; float worst = 0f;
            for (int i = 0; i <= N; i++)
            {
                Vector3 want = Vector3.Lerp(s.WAt, s.WEnd, i / (float)N), r = q[i], best = r; float bd = float.MaxValue;
                for (int k = 0; k < 6; k++)
                {
                    Vector3 g = (r - t.Min) / t.C; int cell = t.At(Mathf.Clamp((int)g.x, 0, t.X - 1), Mathf.Clamp((int)g.y, 0, t.Y - 1), Mathf.Clamp((int)g.z, 0, t.Z - 1)), c = Corner(t, cell, r); BoneWeight w; lock (t.Near) w = t.W[c];
                    var M = new Matrix4x4(); void Add(int bone, float x) { if (x > 0f && bone >= 0 && bone < s.Pose.Length) { var p = s.Pose[bone]; for (int e = 0; e < 16; e++) M[e] += p[e] * x; } }
                    Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3); if (!(M.m33 > 0.01f)) break; float m33 = M.m33; for (int e = 0; e < 16; e++) M[e] /= m33;
                    Vector3 off = want - M.MultiplyPoint3x4(r); float d = off.magnitude; if (d < bd) { bd = d; best = r; } if (d < 0.0015f || !(Mathf.Abs(M.determinant) > 1e-9f)) break; r += M.inverse.MultiplyVector(off) * (k < 3 ? 1f : 0.6f);
                }
                if (bd < 0.12f) q[i] = best; worst = Mathf.Max(worst, bd);
            }
            if (forced || Atsuko.BloodFlow.Designer.MenuTest) Plugin.Log.LogInfo($"[Gore] solid body: a clean hole, {(s.WEnd - s.WAt).magnitude * 100f:0} cm long, {s.R * 200f:0.0} cm wide, at most {worst * 1000f:0} mm beside the bullet's line");
            for (int i = 0; i < N; i++)
            {
                Vector3 x = q[i], y = q[i + 1]; if (i == 0) x -= (y - x).normalized * 0.03f; if (i == N - 1) y += (y - x).normalized * 0.03f; Dig(b, x, y, s.R, s.R, Far, true); (b.Bored ?? (b.Bored = new List<(Vector3, Vector3, float)>())).Add((x, y, s.R * 0.95f));
            }
        }

        static float CellFor(Player p)
        {
            float c = Cell, far = Plugin.SolidFar != null ? Plugin.SolidFar.Value : 0f; if (far <= 0f || p == null) return c; var eye = Cutter.Eye();
            return eye != null && (((Component)p).transform.position - eye.position).sqrMagnitude > far * far ? Mathf.Min(c * 1.6f, 0.02f) : c;
        }
        static string KeyOf(List<SkinnedMeshRenderer> src, float cell) { string key = cell.ToString("0.0000"); foreach (var s in src) { string n = s.sharedMesh.name; int k = n.IndexOf(" ("); key += "|" + (k > 0 ? n.Substring(0, k) : n); } return key; }
        static void AddTo(Tpl tp, SkinnedMeshRenderer s)
        {
            if (!SkinPaint.RestOf(s, out var v, out var w, out var names, out var bind, out var tris)) return;
            var map = new int[names.Length];
            for (int i = 0; i < map.Length; i++)
            {
                string n = names[i] ?? "?"; int j = tp.Names.IndexOf(n);
                if (j < 0) { j = tp.Names.Count; tp.Names.Add(n); tp.Bind.Add(bind[i]); tp.Joint[n] = bind[i].inverse.MultiplyPoint3x4(Vector3.zero); }
                map[i] = j;
            }
            int at = tp.P.Count; tp.P.AddRange(v);
            int M(int i) => i >= 0 && i < map.Length ? map[i] : 0;
            foreach (var q in w) tp.W.Add(new BoneWeight { boneIndex0 = M(q.boneIndex0), boneIndex1 = M(q.boneIndex1), boneIndex2 = M(q.boneIndex2), boneIndex3 = M(q.boneIndex3), weight0 = q.weight0, weight1 = q.weight1, weight2 = q.weight2, weight3 = q.weight3 });
            foreach (int t in tris) tp.T.Add(at + t);
        }
        static void Keep(Tpl tp, Player p, GoreBody g, Dictionary<string, Transform> bones)
        {
            if (tpls.Count > 24) { string old = null; float ot = float.MaxValue; foreach (var kv in tpls) if (kv.Value.LastUse < ot && kv.Value != filling) { ot = kv.Value.LastUse; old = kv.Key; } if (old != null) tpls.Remove(old); }
            tpls[tp.Key] = tp; tp.LastUse = Time.time;
            var r = Cutter.WaistOf(p); if (r == null) return; tp.PUp = new bool[tp.Names.Count];
            for (int i = 0; i < tp.PUp.Length; i++) if (bones.TryGetValue(tp.Names[i], out var t) && t != null) { tp.PUp[i] = t.IsChildOf(r); if (t == r) tp.PUpI = i; else if (t == r.parent) tp.PLowI = i; }
        }
        static Tpl filling; static volatile bool fillDone; static Exception fillErr; static readonly HashSet<int> aheadSeen = new HashSet<int>(); static float nextAhead; internal static int Ahead;
        static List<SkinnedMeshRenderer> hitSrc; static int hitAt; static Player hitP; static List<SkinnedMeshRenderer> aSrc; static int aAt; static Tpl aTpl; static Player aP;
        static void FillFirst(Tpl t)
        {
            if (filling != null || t.Ready || t.Bad) return; filling = t; fillDone = false; fillErr = null; t.LastUse = Time.time;
            Crew.Queue(_ => { try { FillAll(t); } catch (Exception e) { fillErr = e; } fillDone = true; });
        }
        static void FillTick()
        {
            if (filling != null)
            {
                if (!fillDone) return; var t = filling; filling = null;
                if (fillErr != null || t.Bad) { t.Bad = true; if (logs++ < 20) Plugin.Log.LogWarning("[Gore] solid body: " + (fillErr != null ? fillErr.ToString() : t.Why)); }
            }
            if (!On || Time.unscaledTime < nextAhead) return; nextAhead = Time.unscaledTime + 0.1f; var w = System.Diagnostics.Stopwatch.StartNew();
            if (aSrc != null)
            {
                if (aP == null || aAt < aSrc.Count && (aSrc[aAt] == null || aSrc[aAt].sharedMesh == null)) { aSrc = null; return; }
                if (aAt < aSrc.Count) AddTo(aTpl, aSrc[aAt++]);
                else
                {
                    var s0 = aSrc; aSrc = null; if (aTpl.P.Count == 0 || tpls.ContainsKey(aTpl.Key)) return;
                    var bones = new Dictionary<string, Transform>(); foreach (var s in s0) if (s != null) foreach (var x in s.bones) if (x != null && !bones.ContainsKey(x.name)) bones[x.name] = x;
                    Keep(aTpl, aP, null, bones); Ahead++; FillFirst(aTpl);
                }
                if (w.Elapsed.TotalMilliseconds > 2.0 && logs++ < 60) Plugin.Detail($"[Gore] solid body: outfit ahead, a step took {w.Elapsed.TotalMilliseconds:0.0} ms"); return;
            }
            if (hitSrc != null) { if (!Cutter.PrepareHit(hitP, hitSrc, ref hitAt)) hitSrc = null; if (w.Elapsed.TotalMilliseconds > 2.0 && logs++ < 60) Plugin.Detail($"[Gore] first hit ahead, a step took {w.Elapsed.TotalMilliseconds:0.0} ms"); return; }
            var gw = Comfort.Common.Singleton<GameWorld>.Instance; var eye = Cutter.Eye(); if (gw == null || eye == null || gw.AllAlivePlayersList == null) { nextAhead = Time.unscaledTime + 1f; return; }
            Player best = null; float bd = 80f * 80f;
            foreach (var p in gw.AllAlivePlayersList) { if (p == null || p.IsYourPlayer || aheadSeen.Contains(p.GetInstanceID())) continue; float d = (((Component)p).transform.position - eye.position).sqrMagnitude; if (d < bd) { bd = d; best = p; } }
            if (best == null) { nextAhead = Time.unscaledTime + 0.5f; return; }
            var src = MeatMesh.Sources(best); if (src.Count == 0) { nextAhead = Time.unscaledTime + 0.5f; return; }
            if (aheadSeen.Count > 2000) aheadSeen.Clear(); aheadSeen.Add(best.GetInstanceID()); hitP = best; hitSrc = Cutter.MeatSkins(best); hitAt = 0; float ac = CellFor(best); string key = KeyOf(src, ac); if (tpls.TryGetValue(key, out var have)) { have.LastUse = Time.time; if (!have.Ready) FillFirst(have); return; }
            aSrc = src; aAt = 0; aP = best; aTpl = new Tpl { Key = key, C = ac, Model = Models() };
        }
        static Inst Make(Player p, GoreBody g, Transform root)
        {
            var src = MeatMesh.Sources(p);
            if (src.Count == 0) return null;
            var bones = new Dictionary<string, Transform>();
            foreach (var s in src) foreach (var t in s.bones) if (t != null && !bones.ContainsKey(t.name)) bones[t.name] = t;
            float cell = Cell; string key = KeyOf(src, cell); if (!tpls.ContainsKey(key)) { cell = CellFor(p); key = KeyOf(src, cell); }
            if (!tpls.TryGetValue(key, out var tp))
            {
                tp = new Tpl { Key = key, C = cell, Model = Models() };
                foreach (var s in src) AddTo(tp, s);
                if (tp.P.Count == 0) return null;
                Keep(tp, p, g, bones);
            }
            tp.LastUse = Time.time;
            var b = new Inst { P = p, G = g, Root = root, T = tp, Src = src };
            b.Bones = new Transform[tp.Names.Count];
            for (int i = 0; i < b.Bones.Length; i++) b.Bones[i] = bones.TryGetValue(tp.Names[i], out var t) ? t : root;
            return b;
        }

        static volatile int stage; static bool workHalf;
        static Inst at; static readonly List<Shot> take = new List<Shot>(); static Exception failed; static double workMs;
        static readonly List<Vector3> oV = new List<Vector3>(), oN = new List<Vector3>(); static readonly List<Vector4> o0 = new List<Vector4>(), o1 = new List<Vector4>(), o2 = new List<Vector4>();
        static BoneWeight[] oW = new BoneWeight[0]; static readonly List<BoneWeight> oWL = new List<BoneWeight>(); static readonly List<int> oI = new List<int>();
        static readonly List<(Shot s, float left)> limbLeft = new List<(Shot, float)>();
        static float nextClean;
        internal static void Tick()
        {
            foreach (var b in all.Values) if (b.G.Halved && !b.Half && Atsuko.BloodFlow.Fast.Alive(b.Root) && !b.T.Bad) { Halve(b); PartNow(b); }
            CapTick();
            if (stage == 1) { if (limbReady) try { LimbsNow(at); } catch (Exception e) { if (logs++ < 20) Plugin.Log.LogWarning("[Gore] solid body, limb: " + e); } return; }
            if (inLater != null)
            {
                var il = inLater; inLater = null; var iw = System.Diagnostics.Stopwatch.StartNew();
                if (Atsuko.BloodFlow.Fast.Alive(il.Root) && il.Go != null) try { Insides(il); } catch (Exception e) { if (logs++ < 20) Plugin.Log.LogWarning("[Gore] solid body, insides: " + e); }
                oCarved = false; mainMs += iw.Elapsed.TotalMilliseconds; return;
            }
            if (stage == 2) Put(); if (inLater != null) return;
            FillTick(); if (all.Count == 0) return;
            if (Time.unscaledTime > nextClean)
            {
                nextClean = Time.unscaledTime + 5f;
                List<Transform> dead = null; foreach (var kv in all) if (!Atsuko.BloodFlow.Fast.Alive(kv.Key)) (dead ?? (dead = new List<Transform>())).Add(kv.Key);
                if (dead != null) foreach (var d in dead) all.Remove(d);
            }
            foreach (var kv in all)
            {
                var b = kv.Value; if (!Atsuko.BloodFlow.Fast.Alive(kv.Key) || b.T.Bad) { b.Queue.Clear(); continue; }
                int cuts = b.G.Cut.Count + (b.G.LowHid ? 1000 : 0) + (b.G.UpHid ? 2000 : 0); if (cuts != b.Cuts) { b.Cuts = cuts; b.Remesh = b.Blocks.Count > 0; }
                if (Atsuko.BloodFlow.Fast.Alive(b.R))
                {
                    bool see = false; foreach (var s in b.Src) if (Atsuko.BloodFlow.Fast.Alive(s) && Atsuko.BloodFlow.Fast.Enabled(s) && (!Atsuko.BloodFlow.Fast.RenderingOff(s) || BodyFreeze.IsFrozen(s))) { see = true; break; }
                    see &= On; if (Atsuko.BloodFlow.Fast.Alive(b.In) && Atsuko.BloodFlow.Fast.Enabled(b.In) != see) b.In.enabled = see; if (Atsuko.BloodFlow.Fast.Enabled(b.R) != see) { b.R.enabled = see; b.Shown = see; BodyCopy.Touch(); }
                }
                if (b.Queue.Count == 0 && !b.Remesh) continue;
                if (!b.T.Ready) { FillFirst(b.T); continue; }
                b.Remesh = false; take.Clear(); take.AddRange(b.Queue); b.Queue.Clear();
                b.Off = new bool[b.Bones.Length];
                for (int i = 0; i < b.Bones.Length; i++) foreach (var ct in b.G.Cut) if (ct != null && b.Bones[i] != null && b.Bones[i].IsChildOf(ct)) { b.Off[i] = true; break; }
                if (b.Half && b.G.HalfRoot != null) for (int i = 0; i < b.Bones.Length; i++) if (b.Up[i] ? b.G.UpHid : b.G.LowHid) b.Off[i] = true;
                at = b; workHalf = b.Half; failed = null; limbReady = false; limbLeft.Clear(); stage = 1;
                Crew.Queue(_ =>
                {
                    var w = System.Diagnostics.Stopwatch.StartNew();
                    try { Work(at); } catch (Exception e) { failed = e; }
                    workMs = w.Elapsed.TotalMilliseconds; stage = 2;
                });
                return;
            }
        }

        static Inst inLater;
        static void Insides(Inst b)
        {
            long pq;
            pq = Prof.Now; PutInside(b); Prof.Add("put: insides", pq); pq = Prof.Now; if (b.InNew != null && b.In != null) { SetInside(b, b.InNew); b.InNew = null; } else if (b.Half && b.In != null && b.InCuts != b.Cuts) HalveInside(b); Prof.Add("put: insides halved", pq); pq = Prof.Now; Chips(b); Prof.Add("put: chips", pq);
        }
        static void Put()
        {
            var b = at; stage = 0;
            if (failed != null) { b.T.Bad = !b.T.Ready; if (logs++ < 20) Plugin.Log.LogWarning("[Gore] solid body: " + failed); return; }
            if (b.T.Bad) { if (logs++ < 20) Plugin.Log.LogWarning("[Gore] solid body: " + b.T.Why); return; }
            if (b.Root == null) return;
            var w = System.Diagnostics.Stopwatch.StartNew();
            if (b.Go == null)
            {
                var s0 = b.Src.Find(x => x != null); if (s0 == null) return;
                b.Go = new GameObject("solid body (gore meat)"); b.Go.transform.SetParent(s0.transform.parent != null ? s0.transform.parent : b.Root, false); b.Go.layer = s0.gameObject.layer;
                b.R = b.Go.AddComponent<SkinnedMeshRenderer>(); b.M = new Mesh { name = "Gore solid body", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; b.M.MarkDynamic();
                b.R.bones = b.Bones; b.R.rootBone = s0.rootBone; b.R.localBounds = s0.localBounds; b.R.updateWhenOffscreen = true; b.R.quality = SkinQuality.Bone4;
                b.R.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var mat = new Material(Shader); mat.SetFloat("_Seed", UnityEngine.Random.Range(1f, 90f)); b.R.sharedMaterial = mat;
                OwnedMesh.Own(b.Go, b.M); OwnedMesh.Own(b.Go, mat); b.G.Made.Add(b.Go); BodyFreeze.Live.Add(b.R.Pointer);
                if (logs++ < 30) Plugin.Log.LogInfo($"[Gore] solid body for {b.P.Profile?.Nickname}: {b.T.X}x{b.T.Y}x{b.T.Z} cells of {b.T.C * 100f:0.0} cm, outfit filled in {b.T.Ms:0} ms (background)");
            }
            long pq = Prof.Now; b.CW = oW; b.CI = oI.ToArray(); if (b.Half && !workHalf) PartLists(b, oW, oI);
            var M = b.M; M.Clear();
            if (oI.Count > 0)
            {
                M.SetVertices(oV); M.SetNormals(oN); M.SetUVs(0, o0); M.SetUVs(1, o1); M.SetUVs(2, o2); M.Tris(oI, 0, false); Prof.Add("put: corners", pq); pq = Prof.Now;
                Atsuko.BloodFlow.Spt5.WeightsChanged(M); M.boneWeights = Mem.W(oW); M.bindposes = b.T.BindU ??= b.T.Bind.ToArray().U(); b.R.sharedMesh = M; Prof.Add("put: weights", pq);
                if (!b.Shown) { b.Shown = true; b.R.enabled = true; BodyCopy.Touch(); }
            }
            if (oCarved && b.In == null) inLater = b; else Insides(b);
            double ms = w.Elapsed.TotalMilliseconds; mainMs += ms; mainMax = Math.Max(mainMax, ms); workSum += workMs; workMax = Math.Max(workMax, workMs); Meshed++;
            if (Meshed <= 12) Plugin.Detail($"[Gore] solid body: {take.Count} shots, {oI.Count / 3} triangles, {ms:0.00} ms (+ {workMs:0.0} ms in the background)");
            LimbsNow(b);
        }
        static volatile bool limbReady;
        static void LimbsNow(Inst b)
        {
            if (!limbReady) return; limbReady = false;
            if (!keep && (Plugin.SolidLimbs == null || Plugin.SolidLimbs.Value))
                foreach (var (s, left) in limbLeft)
                {
                    if (forced && left < 0.7f) Plugin.Log.LogInfo($"[Gore] solid body: {left * 100f:0}% left across {s.LimbBone?.name}");
                    if (left > 0.3f || s.LimbBone == null || b.G.Cut.Contains(s.LimbBone) || Atsuko.Gore.Shots.IsLiving(b.P) || !Plugin.Dismember.Value || GoreApi.Spared(b.P)) continue;
                    if (Cutter.Sever(b.P, s.LimbBone, s.WAt, s.WDir, s.Push)) { LimbsOff++; Plugin.Detail($"[Gore] solid body: {s.LimbBone.name} shot off, {left * 100f:0}% was left across it"); }
                    break;
                }
        }

        static void FillAll(Tpl t)
        {
            var w = System.Diagnostics.Stopwatch.StartNew(); Fill(t); if (t.Bad) return; t.Ms = w.Elapsed.TotalMilliseconds; if (t.Model) { Fit(t); tFit = w.Elapsed.TotalMilliseconds - t.Ms; }
            if (t.In != null && t.PUp != null) t.HalfIn = Halves(t, t.PUp, t.PUpI, t.PLowI);
            t.Ready = true;
        }
        static readonly List<KeyValuePair<int, Block>> jobs = new List<KeyValuePair<int, Block>>();
        static readonly System.Threading.Tasks.ParallelOptions some = Crew.Few;
        static void Many(int n, Action<int> f) { if (n < 3 || some.MaxDegreeOfParallelism < 2) for (int i = 0; i < n; i++) f(i); else System.Threading.Tasks.Parallel.For(0, n, some, f); }
        static void Work(Inst b)
        {
            var t = b.T;
            if (!t.Ready) { FillAll(t); if (t.Bad) return; }
            oCarved = false; works++; Fresh();
            var sw = System.Diagnostics.Stopwatch.StartNew(); double q0;
            bool cut = workHalf && !b.SlabTried && b.UpI >= 0 && b.LowI >= 0 && CutWaist(b);
            for (int i = 0; i < take.Count; i++) { var s = take[i]; if (s.Stump || s.Thru) continue; s.Limit = Limit(b, s, out bool seen); take[i] = s; if (seen && !b.Hollowed) OpenTorso(b); }
            foreach (var s in take) Carve(b, s); q0 = sw.Elapsed.TotalMilliseconds; tCarve += q0;
            foreach (var s in take) if (s.Limb) limbLeft.Add((s, Left(b, s))); tLeft += sw.Elapsed.TotalMilliseconds - q0; q0 = sw.Elapsed.TotalMilliseconds;
            if (limbLeft.Count > 0) limbReady = true;
            var want = new List<int>(); int bx = (t.X + B - 1) / B, by = (t.Y + B - 1) / B, bz = (t.Z + B - 1) / B;
            foreach (var kv in b.Blocks) if (kv.Value.Carve != null) want.Add(kv.Key);
            foreach (int k in want.ToArray())
            {
                int x = k % bx, y = k / bx % by, z = k / (bx * by);
                for (int c = -1; c <= 1; c++) for (int d = -1; d <= 1; d++) for (int e = -1; e <= 1; e++)
                {
                    int X = x + e, Y = y + d, Z = z + c; if (X < 0 || Y < 0 || Z < 0 || X >= bx || Y >= by || Z >= bz) continue;
                    int q = X + bx * (Y + by * Z); if (!b.Blocks.ContainsKey(q)) b.Blocks[q] = new Block { Dirty = true };
                }
            }
            oV.Clear(); oN.Clear(); o0.Clear(); o1.Clear(); o2.Clear(); oI.Clear(); oWL.Clear(); int state = b.Cuts * 4 + (workHalf ? 1 : 0) + (b.Slab ? 2 : 0);
            jobs.Clear(); foreach (var kv in b.Blocks) { var k = kv.Value; if (k.Dirty || k.V == null || k.State != state && k.V.Count > 0) jobs.Add(kv); }
            System.Threading.Tasks.Task organs = null; if (b.Hollowed && (take.Count > 0 || cut)) organs = Crew.Run(() => { var q1 = System.Diagnostics.Stopwatch.StartNew(); CarveInside(b); tIn += q1.Elapsed.TotalMilliseconds; });
            Many(jobs.Count, i0 =>
            {
                int key = jobs[i0].Key; var k = jobs[i0].Value;
                if (k.Dirty || k.V == null) { Net(b, key % bx, key / bx % by, key / (bx * by), k); k.Dirty = false; k.State = -1; System.Threading.Interlocked.Increment(ref nets); }
                if (k.V.Count == 0) return;
                if (k.State != state)
                {
                    k.State = state; int nv = k.C.Count; var cwOf = new BoneWeight[nv]; lock (t.Near) for (int v = 0; v < nv; v++) cwOf[v] = t.W[k.C[v]]; var fw = k.FW = new BoneWeight[nv]; bool[] up = workHalf ? new bool[nv] : null, gone = b.Cuts > 0 ? new bool[nv] : null;
                    for (int v = 0; v < nv; v++) { BoneWeight cw = cwOf[v]; if (workHalf) { up[v] = UpperAt(b, k.V[v], cw); Fold(b, ref cw, up[v]); up[v] = Upper(b, cw); } if (gone != null) gone[v] = Gone(b, cw); fw[v] = cw; }
                    if (up == null && gone == null) k.FI = k.I.ToArray();
                    else
                    {
                        var l = new List<int>(k.I.Count);
                        for (int i = 0; i < k.I.Count; i += 3) { int p0 = k.I[i], p1 = k.I[i + 1], p2 = k.I[i + 2]; if (gone != null && (gone[p0] || gone[p1] || gone[p2]) || up != null && (up[p0] != up[p1] || up[p0] != up[p2])) continue; l.Add(p0); l.Add(p1); l.Add(p2); }
                        k.FI = l.ToArray();
                    }
                }
            });
            foreach (var kv in b.Blocks)
            {
                var k = kv.Value; if (k.V.Count == 0) continue;
                int off = oV.Count; oV.AddRange(k.V); oN.AddRange(k.N); o0.AddRange(k.U0); o1.AddRange(k.U1); o2.AddRange(k.U2); oWL.AddRange(k.FW); var fi = k.FI; for (int i = 0; i < fi.Length; i++) oI.Add(off + fi[i]);
            }
            organs?.Wait();
            if (t.HalfIn != null && workHalf && (cut || b.InCuts != b.Cuts)) b.InNew = HalfInside(b);
            oW = oWL.ToArray(); tMesh += sw.Elapsed.TotalMilliseconds - q0;
        }
        static void Halve(Inst b)
        {
            var r = b.G.HalfRoot; b.Up = new bool[b.Bones.Length]; b.UpI = b.LowI = -1;
            for (int i = 0; i < b.Bones.Length; i++)
            {
                var t = b.Bones[i]; if (t == null || r == null) continue;
                b.Up[i] = t.IsChildOf(r); if (t == r) b.UpI = i; else if (t == r.parent) b.LowI = i;
            }
            b.Half = true; b.Remesh |= b.Blocks.Count > 0 || b.UpI >= 0 && b.LowI >= 0;
        }
        static void PartLists(Inst b, BoneWeight[] w, List<int> I)
        {
            var up = new bool[w.Length]; for (int i = 0; i < w.Length; i++) { up[i] = Upper(b, w[i]); Fold(b, ref w[i]); }
            int n = 0; for (int i = 0; i + 2 < I.Count; i += 3) { int x = I[i], y = I[i + 1], z = I[i + 2]; if (up[x] != up[y] || up[y] != up[z]) continue; I[n] = x; I[n + 1] = y; I[n + 2] = z; n += 3; }
            I.RemoveRange(n, I.Count - n);
        }
        internal static double PartMs;
        static void PartNow(Inst b)
        {
            if (b.M == null || b.R == null || b.R.sharedMesh != b.M || b.M.vertexCount == 0) return;
            var t = System.Diagnostics.Stopwatch.StartNew(); var w = b.CW != null && b.CW.Length == b.M.vertexCount ? (BoneWeight[])b.CW.Clone() : b.M.WeightRead(); var I = b.CI != null ? new List<int>(b.CI) : new List<int>(b.M.TriRead(0)); PartLists(b, w, I);
            Atsuko.BloodFlow.Spt5.WeightsChanged(b.M); b.M.boneWeights = Mem.W(w); b.M.Tris(I, 0, false); b.R.sharedMesh = null; b.R.sharedMesh = b.M;
            if (b.In != null) { var hi = b.T.HalfIn; if (hi != null && b.Cuts == 0 && hi.Same(b.Up)) SetInside(b, hi); else HalveInside(b); }
            PartMs = t.Elapsed.TotalMilliseconds; if (logs++ < 40) Plugin.Detail($"[Gore] solid body: parted with the split in {PartMs:0.0} ms");
        }
        internal static float Longest()
        {
            float most = 0f; var m = new Mesh();
            foreach (var b in all.Values) foreach (var r in new[] { b.R, b.In })
            {
                if (r == null || !r.enabled || r.sharedMesh == null) continue; r.BakeMesh(m, true); var v = m.VertRead();
                for (int sm = 0; sm < r.sharedMesh.subMeshCount; sm++) { var T = r.sharedMesh.TriRead(sm); for (int i = 0; i + 2 < T.Length; i += 3) for (int k = 0; k < 3; k++) most = Mathf.Max(most, (v[T[i + k]] - v[T[i + (k + 1) % 3]]).sqrMagnitude); }
            }
            UnityEngine.Object.Destroy(m); return Mathf.Sqrt(most);
        }
        static float Share(bool[] f, in BoneWeight w) => (f[w.boneIndex0] ? w.weight0 : 0f) + (f[w.boneIndex1] ? w.weight1 : 0f) + (f[w.boneIndex2] ? w.weight2 : 0f) + (f[w.boneIndex3] ? w.weight3 : 0f);
        static bool Upper(Inst b, in BoneWeight w) => Share(b.Up, w) > 0.5f * (w.weight0 + w.weight1 + w.weight2 + w.weight3);
        static void Fold(Inst b, ref BoneWeight w) => Fold(b, ref w, Upper(b, w));
        static void Fold(Inst b, ref BoneWeight w, bool up)
        {
            var f = b.Up;
            float k0 = f[w.boneIndex0] == up ? w.weight0 : 0f, k1 = f[w.boneIndex1] == up ? w.weight1 : 0f, k2 = f[w.boneIndex2] == up ? w.weight2 : 0f, k3 = f[w.boneIndex3] == up ? w.weight3 : 0f, s = k0 + k1 + k2 + k3;
            if (s > 1e-5f) { w.weight0 = k0 / s; w.weight1 = k1 / s; w.weight2 = k2 / s; w.weight3 = k3 / s; return; }
            int to = up ? b.UpI : b.LowI; if (to >= 0) { w.boneIndex0 = to; w.weight0 = 1f; w.weight1 = w.weight2 = w.weight3 = 0f; }
        }
        static bool Gone(Inst b, in BoneWeight w)
        {
            float o = 0f; var f = b.Off;
            if (f[w.boneIndex0]) o += w.weight0; if (f[w.boneIndex1]) o += w.weight1; if (f[w.boneIndex2]) o += w.weight2; if (f[w.boneIndex3]) o += w.weight3;
            return o > 0.5f;
        }

        static float SMin(float a, float b, float k) { float h = Mathf.Max(k - Mathf.Abs(a - b), 0f) / k; return Mathf.Min(a, b) - h * h * k * 0.25f; }
        static float Cone(Vector3 p, in Bone b) { Vector3 ab = b.B - b.A; float h = Mathf.Clamp01(Vector3.Dot(p - b.A, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f)); return (p - b.A - ab * h).magnitude - Mathf.Lerp(b.R0, b.R1, h); }
        static bool J(Tpl t, out Vector3 at, params string[] names)
        {
            foreach (var n in names) if (t.Joint.TryGetValue("Base Human" + n, out at)) return true;
            at = Vector3.zero; return false;
        }
        static void Anatomy(Tpl t)
        {
            if (!J(t, out t.Pel, "Pelvis") || !J(t, out var neck, "Neck", "Head", "Spine3")) { t.Bad = true; t.Why = "no pelvis / neck bone in the clothes"; return; }
            t.Up = (neck - t.Pel).normalized; t.HNeck = (neck - t.Pel).magnitude;
            if (!J(t, out var la, "LUpperarm", "LThigh1") || !J(t, out var ra, "RUpperarm", "RThigh1")) { t.Bad = true; t.Why = "no arm / leg bones in the clothes"; return; }
            t.Rt = (ra - la); t.Rt = (t.Rt - t.Up * Vector3.Dot(t.Rt, t.Up)).normalized; t.Fw = Vector3.Cross(t.Rt, t.Up).normalized;
            if (J(t, out var foot, "LFoot") && J(t, out var toe, "LToe")) { if (Vector3.Dot(toe - foot, t.Fw) < 0f) t.Fw = -t.Fw; }
            void F(Vector3 a, Vector3 b, float r0, float r1) => t.Flesh.Add(new Bone { A = a, B = b, R0 = r0, R1 = r1 });
            void K(Vector3 a, Vector3 b, float r0, float r1, bool torso = false) => t.Bones.Add(new Bone { A = a, B = b, R0 = r0, R1 = r1, Torso = torso });
            void Long(Vector3 a, Vector3 b, float r) { Vector3 d = b - a; K(a, a + d * 0.12f, r * 1.7f, r); K(a, b, r, r); K(b - d * 0.12f, b, r, r * 1.6f); }
            foreach (string s in new[] { "L", "R" })
            {
                float sg = s == "L" ? -1f : 1f;
                if (J(t, out var ua, s + "Upperarm"))
                {
                    Vector3 mid = t.Pel + t.Up * Vector3.Dot(ua - t.Pel, t.Up);
                    F(mid, ua, 0.095f, 0.08f); K(mid + t.Fw * 0.05f + t.Rt * sg * 0.02f + t.Up * 0.02f, ua + t.Up * 0.015f, 0.008f, 0.009f, true);
                    if (J(t, out var fa, s + "Forearm1"))
                    {
                        F(ua, fa, 0.075f, 0.058f); Long(ua, fa, 0.013f);
                        if (J(t, out var pa, s + "Palm", s + "Forearm3", s + "Forearm2"))
                        {
                            F(fa, pa, 0.06f, 0.04f); Vector3 off = Vector3.Cross(pa - fa, t.Fw).normalized * 0.011f;
                            Long(fa + off, pa + off, 0.0075f); Long(fa - off, pa - off, 0.0075f);
                        }
                    }
                }
                if (J(t, out var th, s + "Thigh1"))
                {
                    F(Vector3.Lerp(t.Pel, th, 0.5f), th, 0.13f, 0.125f); K(t.Pel, th, 0.024f, 0.026f, true);
                    if (J(t, out var ca, s + "Calf"))
                    {
                        F(th, ca, 0.115f, 0.075f); Long(th, ca, 0.0155f);
                        if (J(t, out var fo, s + "Foot"))
                        {
                            F(ca, fo, 0.078f, 0.05f); Vector3 so = t.Rt * sg * 0.02f;
                            Long(ca + t.Fw * 0.012f, fo + t.Fw * 0.004f, 0.0135f); Long(ca + so - t.Fw * 0.012f, fo + so, 0.006f);
                        }
                    }
                }
            }
            K(t.Pel - t.Fw * 0.035f, t.Pel - t.Fw * 0.035f + t.Up * t.HNeck, 0.024f, 0.017f, true);
        }
        static float Torso(Tpl t, Vector3 p)
        {
            Vector3 q = p - t.Pel; float h = Vector3.Dot(q, t.Up), u = h / t.HNeck, x = Vector3.Dot(q, t.Rt), z = Vector3.Dot(q, t.Fw) - 0.015f;
            float hw = u < 0.4f ? Mathf.Lerp(0.185f, 0.165f, Mathf.Clamp01(u / 0.4f)) : Mathf.Lerp(0.165f, 0.195f, Mathf.Clamp01((u - 0.4f) / 0.35f)), hd = Mathf.Lerp(0.14f, 0.15f, Mathf.Clamp01(u));
            if (u > 0.85f) { float k = Mathf.Clamp01((u - 0.85f) / 0.2f); hw = Mathf.Lerp(hw, 0.065f, k); hd = Mathf.Lerp(hd, 0.065f, k); }
            float d = (Mathf.Sqrt(x * x / (hw * hw) + z * z / (hd * hd)) - 1f) * Mathf.Min(hw, hd);
            return Mathf.Max(d, Mathf.Max(-h - 0.07f, h - t.HNeck - 0.03f));
        }
        static long HK(Vector3 p) => HK(Mathf.FloorToInt(p.x / 0.05f), Mathf.FloorToInt(p.y / 0.05f), Mathf.FloorToInt(p.z / 0.05f));
        static long HK(int x, int y, int z) => (long)(x + 4096) | (long)(y + 4096) << 16 | (long)(z + 4096) << 32;

        static void Fill(Tpl t)
        {
            Anatomy(t); if (t.Bad) return;
            float c = t.C; Vector3 mn = t.P[0], mx = t.P[0]; foreach (var p in t.P) { mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
            mn -= Vector3.one * c * 3.37f; mx += Vector3.one * c * 3f; t.Min = mn;
            t.X = Mathf.CeilToInt((mx.x - mn.x) / c); t.Y = Mathf.CeilToInt((mx.y - mn.y) / c); t.Z = Mathf.CeilToInt((mx.z - mn.z) / c);
            if ((long)t.X * t.Y * t.Z > 14000000L) { t.Bad = true; t.Why = $"too many cells ({t.X}x{t.Y}x{t.Z})"; return; }
            int n = t.X * t.Y * t.Z; var dOut = Distance(t.P, t.T, mn, c, new[] { t.X, t.Y, t.Z }, 2);
            t.F = new sbyte[n]; long solid = 0;
            Many(t.Z, z =>
            {
              long here = 0;
              for (int y = 0; y < t.Y; y++) for (int x = 0; x < t.X; x++)
              {
                int i = t.At(x, y, z); float f = dOut[i] + 0.008f;
                if (f < 0.02f)
                {
                    Vector3 p = mn + new Vector3(x, y, z) * c; float m = Torso(t, p);
                    foreach (var q in t.Flesh) m = SMin(m, Cone(p, q), 0.03f);
                    f = Mathf.Max(f, m);
                }
                if (f < 0f) here++;
                t.F[i] = (sbyte)Mathf.Clamp(Mathf.RoundToInt(f / Band * 127f), -127, 127);
              }
              System.Threading.Interlocked.Add(ref solid, here);
            });
            for (int i = 0; i < t.P.Count; i++) { long k = HK(t.P[i]); if (!t.Hash.TryGetValue(k, out var l)) t.Hash[k] = l = new List<int>(); l.Add(i); }
            t.T = null;
            float litres = solid * c * c * c * 1000f; t.Why = $"{litres:0} litres";
            if (litres < 8f) { t.Bad = true; t.Why = $"the clothes could not be filled ({litres:0.0} litres)"; }
        }
        internal static float[] Distance(IList<Vector3> P, IList<int> T, Vector3 mn, float c, int[] dim, int soft)
        {
            int n = dim[0] * dim[1] * dim[2]; var votes = new byte[n]; var cross = new sbyte[n]; int[] step = { 1, dim[0], dim[0] * dim[1] };
            for (int ax = 0; ax < 3; ax++)
            {
                Array.Clear(cross, 0, n); int u = (ax + 1) % 3, v = (ax + 2) % 3;
                for (int i = 0; i < T.Count; i += 3)
                {
                    Vector3 a = (P[T[i]] - mn) / c, b = (P[T[i + 1]] - mn) / c, d = (P[T[i + 2]] - mn) / c;
                    float nz = Vector3.Cross(b - a, d - a)[ax]; if (Mathf.Abs(nz) < 1e-9f) continue;
                    int u0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a[u], Mathf.Min(b[u], d[u])))), u1 = Mathf.Min(dim[u] - 1, Mathf.FloorToInt(Mathf.Max(a[u], Mathf.Max(b[u], d[u]))));
                    int v0 = Mathf.Max(0, Mathf.CeilToInt(Mathf.Min(a[v], Mathf.Min(b[v], d[v])))), v1 = Mathf.Min(dim[v] - 1, Mathf.FloorToInt(Mathf.Max(a[v], Mathf.Max(b[v], d[v]))));
                    if (u1 < u0 || v1 < v0) continue;
                    float den = (b[v] - d[v]) * (a[u] - d[u]) + (d[u] - b[u]) * (a[v] - d[v]); if (Mathf.Abs(den) < 1e-9f) continue;
                    for (int q = v0; q <= v1; q++) for (int p = u0; p <= u1; p++)
                    {
                        float w0 = ((b[v] - d[v]) * (p - d[u]) + (d[u] - b[u]) * (q - d[v])) / den, w1 = ((d[v] - a[v]) * (p - d[u]) + (a[u] - d[u]) * (q - d[v])) / den, w2 = 1f - w0 - w1;
                        if (w0 < 0f || w1 < 0f || w2 < 0f) continue;
                        int k = Mathf.Clamp(Mathf.CeilToInt(w0 * a[ax] + w1 * b[ax] + w2 * d[ax]), 0, dim[ax] - 1);
                        cross[p * step[u] + q * step[v] + k * step[ax]] += (sbyte)(nz > 0f ? 1 : -1);
                    }
                }
                int ax0 = ax; Many(dim[v], q =>
                {
                  for (int p = 0; p < dim[u]; p++)
                  {
                    int at0 = p * step[u] + q * step[v], total = 0, run = 0; for (int k = 0; k < dim[ax0]; k++) total += cross[at0 + k * step[ax0]];
                    for (int k = 0; k < dim[ax0]; k++) { int i = at0 + k * step[ax0]; run += cross[i]; if (-run > 0) votes[i]++; if (total - run > 0) votes[i]++; }
                  }
                });
            }
            const float Big = 1e6f; var dOut = new float[n]; var dIn = new float[n];
            for (int i = 0; i < n; i++) { bool ins = votes[i] >= 4; dOut[i] = ins ? Big : 0f; dIn[i] = ins ? 0f : Big; }
            Edt(dOut, dim, step); Edt(dIn, dim, step);
            for (int i = 0; i < n; i++) dOut[i] = (Mathf.Sqrt(dIn[i]) - Mathf.Sqrt(dOut[i]) + (votes[i] >= 4 ? 0.5f : -0.5f)) * c;
            for (int it = 0; it < soft; it++) for (int ax = 0; ax < 3; ax++) Blur(dOut, dIn, dim, step, ax);
            return dOut;
        }
        static void Edt(float[] g, int[] dim, int[] step)
        {
            int m = Mathf.Max(dim[0], Mathf.Max(dim[1], dim[2]));
            for (int ax = 0; ax < 3; ax++)
            {
                int u = (ax + 1) % 3, w = (ax + 2) % 3, n = dim[ax], s = step[ax];
                Many(dim[w], q =>
                {
                  var f = new float[m]; var v = new int[m]; var z = new float[m + 1];
                  for (int p = 0; p < dim[u]; p++)
                  {
                    int o = p * step[u] + q * step[w], k = 0; bool any = false;
                    for (int i = 0; i < n; i++) { f[i] = g[o + i * s]; if (f[i] != 0f) any = true; }
                    if (!any) continue;
                    v[0] = 0; z[0] = -1e20f; z[1] = 1e20f;
                    for (int i = 1; i < n; i++)
                    {
                        float x = (f[i] + (float)i * i - (f[v[k]] + (float)v[k] * v[k])) / (2 * i - 2 * v[k]);
                        while (x <= z[k]) { k--; x = (f[i] + (float)i * i - (f[v[k]] + (float)v[k] * v[k])) / (2 * i - 2 * v[k]); }
                        k++; v[k] = i; z[k] = x; z[k + 1] = 1e20f;
                    }
                    k = 0; for (int i = 0; i < n; i++) { while (z[k + 1] < i) k++; int d = i - v[k]; g[o + i * s] = d * d + f[v[k]]; }
                  }
                });
            }
        }
        static void Blur(float[] a, float[] tmp, int[] dim, int[] step, int ax)
        {
            int s = step[ax], n = dim[ax], u = (ax + 1) % 3, w = (ax + 2) % 3;
            Many(dim[w], q =>
            {
              for (int p = 0; p < dim[u]; p++)
              {
                int o = p * step[u] + q * step[w]; float prev = a[o];
                for (int i = 0; i < n; i++) { int k = o + i * s; float me = a[k], nx = i + 1 < n ? a[k + s] : me; a[k] = (prev + 2f * me + nx) * 0.25f; prev = me; }
              }
            });
        }

        static readonly List<Bone> nearB = new List<Bone>();
        static List<Bone> NearBones(Tpl t, Vector3 c, float h, List<Bone> into = null)
        {
            var nearB = into ?? VoxBody.nearB; nearB.Clear(); float best = Far; foreach (var b in t.Bones) if (!(t.Model && b.Torso)) best = Mathf.Min(best, Cone(c, b));
            foreach (var b in t.Bones) if (!(t.Model && b.Torso) && Cone(c, b) <= best + h * 2.6f) nearB.Add(b);
            return nearB;
        }
        static float BoneAt(Tpl t, Vector3 p, float depth, List<Bone> of = null)
        {
            float d = Far; if (of != null) { for (int i = 0; i < of.Count; i++) d = Mathf.Min(d, Cone(p, of[i])); } else foreach (var b in t.Bones) if (!(t.Model && b.Torso)) d = Mathf.Min(d, Cone(p, b));
            if (t.Model) return d;
            Vector3 q = p - t.Pel; float h = Vector3.Dot(q, t.Up), u = h / t.HNeck, x = Vector3.Dot(q, t.Rt), z = Vector3.Dot(q, t.Fw);
            if (u > 0.36f && u < 0.98f && Mathf.Abs(x) < 0.17f)
            {
                float shell = Mathf.Abs(depth - 0.023f) - 0.0055f, hh = h + z * 0.35f, per = 0.033f, band = Mathf.Abs(hh - per * Mathf.Round(hh / per)) - 0.0075f;
                float rib = Mathf.Max(shell, Mathf.Max(band, Mathf.Max(0.4f - u, u - 0.94f) * t.HNeck));
                if (z > 0f) rib = Mathf.Min(rib, Mathf.Max(shell, Mathf.Max(Mathf.Abs(x) - 0.018f, Mathf.Max(0.5f - u, u - 0.92f) * t.HNeck)));
                d = Mathf.Min(d, rib);
            }
            if (h > -0.03f && h < 0.13f && Mathf.Abs(x) > 0.05f && Mathf.Abs(x) < 0.17f && z < 0.09f)
                d = Mathf.Min(d, Mathf.Max(Mathf.Abs(depth - 0.032f) - 0.007f, Mathf.Max(Mathf.Max(-h - 0.02f, h - 0.11f), 0.055f - Mathf.Abs(x))));
            return d;
        }

        static float Hash1(int x, int y, int z) { unchecked { uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }
        static float Noise(Vector3 p)
        {
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y), z = Mathf.FloorToInt(p.z); float a = p.x - x, b = p.y - y, c = p.z - z; a = a * a * (3 - 2 * a); b = b * b * (3 - 2 * b); c = c * c * (3 - 2 * c);
            float L(int j, int k) => Mathf.Lerp(Hash1(x, y + j, z + k), Hash1(x + 1, y + j, z + k), a);
            return Mathf.Lerp(Mathf.Lerp(L(0, 0), L(1, 0), b), Mathf.Lerp(L(0, 1), L(1, 1), b), c);
        }
        static int lastKey = -1; static float[] lastCarve;
        static void Fresh() { lastKey = -1; lastCarve = null; }
        static float CarveOf(Inst b, int x, int y, int z)
        {
            var t = b.T; if (x < 0 || y < 0 || z < 0 || x >= t.X || y >= t.Y || z >= t.Z) return Far;
            int bx = (t.X + B - 1) / B, by = (t.Y + B - 1) / B;
            int key = x / B + bx * (y / B + by * (z / B)); if (key != lastKey) { lastKey = key; lastCarve = b.Blocks.TryGetValue(key, out var k) ? k.Carve : null; }
            return lastCarve != null ? lastCarve[x % B + B * (y % B + B * (z % B))] : Far;
        }
        static float Now(Inst b, Vector3 p, bool carved = true)
        {
            var t = b.T; Vector3 g = (p - t.Min) / t.C; int x = Mathf.FloorToInt(g.x), y = Mathf.FloorToInt(g.y), z = Mathf.FloorToInt(g.z); float fx = g.x - x, fy = g.y - y, fz = g.z - z, s = 0f;
            for (int i = 0; i < 8; i++)
            {
                int X = x + (i & 1), Y = y + (i >> 1 & 1), Z = z + (i >> 2); float f = t.Base(X, Y, Z); if (carved) f = Mathf.Max(f, -CarveOf(b, X, Y, Z));
                s += f * ((i & 1) != 0 ? fx : 1 - fx) * ((i & 2) != 0 ? fy : 1 - fy) * ((i & 4) != 0 ? fz : 1 - fz);
            }
            return s;
        }
        internal static int Missed;
        internal static readonly List<(SkinnedMeshRenderer s, Vector3 a)> Made = new List<(SkinnedMeshRenderer, Vector3)>();
        internal static string Seen()
        {
            var o = new System.Text.StringBuilder(); int n = 0;
            foreach (var b in all.Values)
            {
                if (b.R == null || b.R.sharedMesh == null) continue; var m = new Mesh(); b.R.BakeMesh(m, true); var v = m.VertRead(); var T = b.R.sharedMesh.TriAll(); UnityEngine.Object.Destroy(m);
                var u0 = new List<Vector4>(); var u1 = new List<Vector4>(); b.R.sharedMesh.GetUVs(0, u0); b.R.sharedMesh.GetUVs(1, u1); var M = b.R.transform.localToWorldMatrix; for (int i = 0; i < v.Length; i++) v[i] = M.MultiplyPoint3x4(v[i]);
                var w8 = b.R.sharedMesh.WeightRead();
                foreach (var (s, a) in Made)
                {
                    if (s == null || !SkinPaint.Skinned(s, a, out var w)) continue; Vector3 from = w + Vector3.up * 0.02f; float best = 0.3f; int hit = -1; float hu = 0f, hv = 0f;
                    for (int t = 0; t + 2 < T.Length; t += 3)
                    {
                        Vector3 A = v[T[t]]; if ((A - w).sqrMagnitude > 0.16f) continue; Vector3 e1 = v[T[t + 1]] - A, e2 = v[T[t + 2]] - A, h = Vector3.Cross(Vector3.down, e2); float det = Vector3.Dot(e1, h); if (det < 1e-10f) continue;
                        Vector3 q = from - A; float x = Vector3.Dot(q, h) / det; if (x < 0f || x > 1f) continue; Vector3 qe = Vector3.Cross(q, e1); float y = Vector3.Dot(Vector3.down, qe) / det; if (y < 0f || x + y > 1f) continue;
                        float k = Vector3.Dot(e2, qe) / det; if (k >= 0f && k < best) { best = k; hit = t; hu = x; hv = y; }
                    }
                    if (hit < 0) continue; int i0 = T[hit], i1 = T[hit + 1], i2 = T[hit + 2]; Vector4 r = u0[i0] + (u0[i1] - u0[i0]) * hu + (u0[i2] - u0[i0]) * hv, c = u1[i0] + (u1[i1] - u1[i0]) * hu + (u1[i2] - u1[i0]) * hv; Vector3 d = (Vector3)r - a; var bw = w8[i0];
                    if (n++ < 60) o.Append($"\n   {s.name} {(c.w > 0.03f ? "FLAT" : "ok")}: flesh {(best - 0.02f) * 100f:0.0} cm under the cloth; at rest {Vector3.Dot(d, b.T.Rt) * 100f:0.0} right {Vector3.Dot(d, b.T.Up) * 100f:0.0} up {Vector3.Dot(d, b.T.Fw) * 100f:0.0} front of the wound; {c.w * 100f:0.0} cm from a wound, depth {r.w * 100f:0.0}, cav {c.y * 100f:0.0}; wound at {Vector3.Dot(a - b.T.Pel, b.T.Rt) * 100f:0.0} right {Vector3.Dot(a - b.T.Pel, b.T.Up) * 100f:0.0} up; field there {Now(b, a, false) * 100f:0.0}; bone {b.Bones[bw.boneIndex0]?.name} {bw.weight0:0.00}");
                }
            }
            return o.ToString();
        }
        internal static string HolesOver()
        {
            float sum = 0f, worst = 0f; int n = 0, far = 0; var say = new System.Text.StringBuilder();
            foreach (var (s, a) in Made) { string t = BodyCopy.NearRest(s, a, out float off); n++; if (off < 8f) { sum += off; worst = Mathf.Max(worst, off); } if (off > 0.01f) { far++; if (far <= 12) say.Append("; ").Append(s != null ? s.name : "?").Append(' ').Append(t); } }
            return $"cloth hole over each wound: {n} wounds, {(n > 0 ? sum / n * 100f : 0f):0.00} cm beside on average, {worst * 100f:0.0} cm at most, {far} over 1 cm{say}";
        }
        static string Near0(Inst b, Shot s) { float m = 9f, at = 0f; for (float k = -0.03f; k < 0.3f; k += 0.004f) { float f = Now(b, s.A + s.D * k, false); if (f < m) { m = f; at = k; } } return $"{m * 100f:0.0} cm at {at * 100f:0.0} cm along"; }
        static void Carve(Inst b, Shot s)
        {
            if (s.Thru) { Bore(b, s); return; }
            var t = b.T; const float St = 0.004f; float e = -1f, x1 = -1f;
            for (float k = -0.03f; k < 0.3f; k += St) if (Now(b, s.A + s.D * k) < 0f) { e = k; break; }
            Vector3 uq = s.A, un = Vector3.up; bool under = !s.Stump && Under(b, s.A, out uq, out un);
            if (e == -1f && under)
            {
                bool shotAway = false; for (float k = -0.03f; k < 0.3f; k += St) if (Now(b, s.A + s.D * k, false) < 0f) { shotAway = true; break; }
                if (!shotAway)
                {
                    Grazed++; s.A = uq + un * 0.01f; s.D = (s.D * 0.5f - un).normalized; under = false;
                    for (float k = -0.03f; k < 0.3f; k += St) if (Now(b, s.A + s.D * k) < 0f) { e = k; break; }
                }
            }
            if (e != -1f && under && (s.A + s.D * e - uq).magnitude > s.R * 0.6f) { Beside++; Dig(b, uq + un * s.R * 0.4f, uq - un * s.R * 0.5f, s.R, s.R * 0.6f, s.Limit); }
            if (e == -1f) { Missed++; if (forced) Plugin.Log.LogInfo($"[Gore] solid body: a wound met no flesh, nearest {Near0(b, s)}"); return; }
            for (float k = e + St; k < e + 0.5f; k += St) if (Now(b, s.A + s.D * k) >= 0f) { x1 = k; break; }
            float thick = x1 > e ? x1 - e : 0.5f, deep = thick < 0.018f ? thick + 0.02f : Mathf.Min(Mathf.Min(s.Depth, thick * 0.42f), s.Limit + 0.004f);
            Vector3 a = s.A + s.D * (e - s.R * 0.4f), c = s.A + s.D * (e + Mathf.Max(deep - s.R * 0.5f, 0.004f)); float r0 = s.R, r1 = s.R * 0.5f;
            Dig(b, a, c, r0, r1, s.Limit);
        }
        static int works = 1; static double tCarve, tLeft, tMesh, tCorner; static int nets, corners;
        internal static int Grazed, Beside;
        static bool Under(Inst b, Vector3 p, out Vector3 q, out Vector3 n)
        {
            q = p; n = Vector3.up; float h = b.T.C;
            for (int i = 0; i < 8; i++)
            {
                float f = Now(b, q, false); var g = new Vector3(Now(b, q + Vector3.right * h, false) - Now(b, q - Vector3.right * h, false), Now(b, q + Vector3.up * h, false) - Now(b, q - Vector3.up * h, false), Now(b, q + Vector3.forward * h, false) - Now(b, q - Vector3.forward * h, false));
                if (g.sqrMagnitude < 1e-10f) return false; n = g.normalized; if (Mathf.Abs(f) < 0.0015f) return true; q -= n * f * 0.9f;
            }
            return Now(b, q, false) < 0.006f && (q - p).magnitude < 0.09f;
        }
        static readonly object digLock = new object();
        static void Dig(Inst b, Vector3 a, Vector3 c, float r0, float r1, float limit = Far, bool clean = false)
        {
            var t = b.T; float reach = r0 * 1.4f + t.C * 3f; Vector3 lo = Vector3.Min(a, c) - Vector3.one * reach, hi = Vector3.Max(a, c) + Vector3.one * reach;
            Vector3 l0 = (lo - t.Min) / t.C, h0 = (hi - t.Min) / t.C; int bx = (t.X + B - 1) / B, by = (t.Y + B - 1) / B, bz = (t.Z + B - 1) / B;
            int gx0 = Mathf.Max(0, (int)l0.x), gy0 = Mathf.Max(0, (int)l0.y), gz0 = Mathf.Max(0, (int)l0.z), gx1 = Mathf.Min(t.X - 1, (int)h0.x), gy1 = Mathf.Min(t.Y - 1, (int)h0.y), gz1 = Mathf.Min(t.Z - 1, (int)h0.z);
            var cone = new Bone { A = a, B = c, R0 = r0, R1 = r1 }; var near = NearBones(t, (a + c) * 0.5f, reach + (c - a).magnitude * 0.5f + t.C); int cx0 = int.MaxValue, cy0 = cx0, cz0 = cx0, cx1 = -1, cy1 = -1, cz1 = -1; Fresh();
            int kx0 = gx0 / B, ky0 = gy0 / B, kz0 = gz0 / B, nx = gx1 / B - kx0 + 1, ny = gy1 / B - ky0 + 1, nz = gz1 / B - kz0 + 1; if (gx1 < gx0 || gy1 < gy0 || gz1 < gz0) return;
            Many(nx * ny * nz, i0 =>
            {
                int X = kx0 + i0 % nx, Y = ky0 + i0 / nx % ny, Z = kz0 + i0 / (nx * ny), key = X + bx * (Y + by * Z); int mx0 = int.MaxValue, my0 = mx0, mz0 = mx0, mx1 = -1, my1 = -1, mz1 = -1;
                Block k; lock (digLock) b.Blocks.TryGetValue(key, out k); float[] cr = k?.Carve; bool made = false;
                for (int z = Math.Max(gz0, Z * B); z <= gz1 && z < Z * B + B; z++) for (int y = Math.Max(gy0, Y * B); y <= gy1 && y < Y * B + B; y++) for (int x = Math.Max(gx0, X * B); x <= gx1 && x < X * B + B; x++)
                {
                    Vector3 p = t.Min + new Vector3(x, y, z) * t.C; float d = Cone(p, cone); if (d > reach) continue;
                    int q = x % B + B * (y % B + B * (z % B)); if (cr == null) { cr = new float[B * B * B]; for (int i = 0; i < cr.Length; i++) cr[i] = Far; made = true; }
                    if (d - 0.2476f * r0 >= cr[q]) continue;
                    float dep = -t.Base(x, y, z); if (limit < 1f && dep - limit - 0.0036f >= cr[q]) continue;
                    if (!clean)
                    {
                    d += (Noise(p / (r0 * 0.75f)) - 0.45f) * r0 * 0.55f;
                    float bs = d > t.C * 2f || d < -r0 * 0.8f ? 1f : BoneAt(t, p, dep, near); if (bs < 0.004f) d += r0 * 0.55f * Mathf.Clamp01((0.004f - bs) / 0.006f);
                    if (limit < 1f) d = Mathf.Max(d, dep - limit - (Noise(p / 0.011f) - 0.5f) * 0.007f);
                    }
                    if (d >= cr[q]) continue; bool shows = d < Band; cr[q] = d; if (!shows) continue;
                    if (x < mx0) mx0 = x; if (x > mx1) mx1 = x; if (y < my0) my0 = y; if (y > my1) my1 = y; if (z < mz0) mz0 = z; if (z > mz1) mz1 = z;
                }
                if (!made && mx1 < 0) return;
                lock (digLock)
                {
                    if (k == null) b.Blocks[key] = k = new Block(); k.Carve = cr; if (mx1 < 0) return; k.Stamp = works;
                    cx0 = Math.Min(cx0, mx0); cy0 = Math.Min(cy0, my0); cz0 = Math.Min(cz0, mz0); cx1 = Math.Max(cx1, mx1); cy1 = Math.Max(cy1, my1); cz1 = Math.Max(cz1, mz1);
                }
            });
            Fresh(); if (cx1 < 0) return; gx0 = cx0; gx1 = cx1; gy0 = cy0; gy1 = cy1; gz0 = cz0; gz1 = cz1;
            for (int z = Mathf.Max(0, gz0 - 1) / B; z <= Mathf.Min(bz - 1, (gz1 + 1) / B); z++) for (int y = Mathf.Max(0, gy0 - 1) / B; y <= Mathf.Min(by - 1, (gy1 + 1) / B); y++) for (int x = Mathf.Max(0, gx0 - 1) / B; x <= Mathf.Min(bx - 1, (gx1 + 1) / B); x++)
            { int key = x + bx * (y + by * z); if (!b.Blocks.TryGetValue(key, out var k)) b.Blocks[key] = k = new Block(); k.Dirty = true; }
        }
        static float Left(Inst b, Shot s)
        {
            var t = b.T; if (!t.Joint.TryGetValue(s.J0, out var a) || !t.Joint.TryGetValue(s.J1, out var c)) return 1f;
            Vector3 ax = c - a; float len = ax.magnitude; if (len < 0.05f) return 1f; ax /= len;
            Vector3 u = Vector3.Cross(ax, Mathf.Abs(ax.y) < 0.9f ? Vector3.up : Vector3.right).normalized, v = Vector3.Cross(ax, u);
            float at0 = Vector3.Dot(s.A - a, ax), worst = 1f;
            for (float o = -0.03f; o <= 0.031f; o += 0.01f)
            {
                float k = at0 + o; if (k < len * (s.J0.Contains("Upperarm") || s.J0.Contains("Thigh") ? 0.12f : -0.1f) || k > len * 1.1f) continue;
                Vector3 m = a + ax * k; int was = 0, now = 0;
                for (float x = -0.12f; x <= 0.12f; x += 0.01f) for (float y = -0.12f; y <= 0.12f; y += 0.01f)
                {
                    if (x * x + y * y > 0.12f * 0.12f) continue; Vector3 p = m + u * x + v * y;
                    if (Now(b, p, false) >= 0f) continue; was++; if (Now(b, p) < 0f) now++;
                }
                if (was > 8) worst = Mathf.Min(worst, (float)now / was);
            }
            return worst;
        }

        const int S = B + 2; sealed class Buf { public readonly float[] net = new float[S * S * S], own = new float[S * S * S], cv = new float[S * S * S]; public readonly int[] vid = new int[S * S * S]; public readonly float[][] near27 = new float[27][]; public readonly List<Bone> bones = new List<Bone>(); }
        [ThreadStatic] static Buf bufT;
        static int I3(int x, int y, int z) => x + S * (y + S * z);
        static void Net(Inst b, int bx, int by, int bz, Block k)
        {
            var t = b.T; var u = bufT ?? (bufT = new Buf()); float[] net = u.net, own = u.own, cv = u.cv; var vid = u.vid; var near27 = u.near27; int ox = bx * B, oy = by * B, oz = bz * B; k.V = new List<Vector3>(); k.N = new List<Vector3>(); k.U0 = new List<Vector4>(); k.U1 = new List<Vector4>(); k.U2 = new List<Vector4>(); k.C = new List<int>(); k.I = new List<int>();
            int nbx = (t.X + B - 1) / B, nby = (t.Y + B - 1) / B, nbz = (t.Z + B - 1) / B; bool carved = false;
            for (int c = 0; c < 3; c++) for (int d = 0; d < 3; d++) for (int e = 0; e < 3; e++)
            {
                int X = bx + e - 1, Y = by + d - 1, Z = bz + c - 1; float[] a = null;
                if (X >= 0 && Y >= 0 && Z >= 0 && X < nbx && Y < nby && Z < nbz && b.Blocks.TryGetValue(X + nbx * (Y + nby * Z), out var kb)) a = kb.Carve;
                near27[e + 3 * (d + 3 * c)] = a; if (a != null) carved = true;
            }
            bool neg = false, pos = false; float dmin = 9f, dmax = -9f; const float Q = Band / 127f;
            for (int z = 0; z < S; z++) for (int y = 0; y < S; y++)
            {
                int Y = oy + y - 1, Z = oz + z - 1, i = I3(0, y, z);
                if (Y < 0 || Z < 0 || Y >= t.Y || Z >= t.Z) { for (int x = 0; x < S; x++) own[i + x] = Band; dmax = Mathf.Max(dmax, Band); dmin = Mathf.Min(dmin, Band); continue; }
                int o = t.X * (Y + t.Y * Z) + ox - 1;
                for (int x = 0; x < S; x++) { int X = ox + x - 1; float f = X < 0 || X >= t.X ? Band : t.F[o + x] * Q; own[i + x] = f; if (f < dmin) dmin = f; if (f > dmax) dmax = f; }
            }
            if (dmin >= 0f) return;
            if (!carved && dmax < 0f && (!t.Model || -dmin <= Wall * 0.5f)) return;
            for (int z = 0; z < S; z++)
            {
                int cz = z == 0 ? 0 : z == S - 1 ? 2 : 1, lz = z == 0 ? B - 1 : z == S - 1 ? 0 : z - 1;
                for (int y = 0; y < S; y++)
                {
                    int cy = y == 0 ? 0 : y == S - 1 ? 2 : 1, ly = y == 0 ? B - 1 : y == S - 1 ? 0 : y - 1, i = I3(0, y, z), lo = B * (ly + B * lz), nb = 3 * (cy + 3 * cz);
                    float[] a0 = near27[nb], a1 = near27[nb + 1], a2 = near27[nb + 2];
                    for (int x = 0; x < S; x++, i++)
                    {
                        float f = own[i], c = Band; float[] a = x == 0 ? a0 : x == S - 1 ? a2 : a1; if (a != null) { c = a[lo + (x == 0 ? B - 1 : x == S - 1 ? 0 : x - 1)]; if (c > Band) c = Band; }
                        cv[i] = c; float h; if (a != null) { h = -c; if (h > f) f = h; } else if (f < -Far) f = -Far;
                        if (t.Model) { h = -own[i]; h = h - Wall < Core - h ? h - Wall : Core - h; if (h > f) { h = -Room(b, t.Min + new Vector3(ox + x - 1, oy + y - 1, oz + z - 1) * t.C, -own[i]); if (h > f) f = h; } }
                        net[i] = f; if (f < 0f) neg = true; else pos = true;
                    }
                }
            }
            if (!neg || !pos) return;
            var near = NearBones(t, t.Min + new Vector3(ox + B * 0.5f - 0.5f, oy + B * 0.5f - 0.5f, oz + B * 0.5f - 0.5f) * t.C, (B * 0.5f + 1.5f) * 1.7321f * t.C, u.bones);
            for (int z = 0; z < S - 1; z++) for (int y = 0; y < S - 1; y++) for (int x = 0; x < S - 1; x++)
            {
                int i0 = I3(x, y, z), m = 0; for (int c = 0; c < 8; c++) if (net[I3(x + (c & 1), y + (c >> 1 & 1), z + (c >> 2))] < 0f) m |= 1 << c;
                vid[i0] = -1; if (m == 0 || m == 255) continue;
                Vector3 sum = Vector3.zero; int n = 0;
                for (int c = 0; c < 8; c++) for (int a = 0; a < 3; a++)
                {
                    if ((c >> a & 1) != 0) continue; int d = c | 1 << a; if ((m >> c & 1) == (m >> d & 1)) continue;
                    float f0 = net[I3(x + (c & 1), y + (c >> 1 & 1), z + (c >> 2))], f1 = net[I3(x + (d & 1), y + (d >> 1 & 1), z + (d >> 2))]; var p = new Vector3(c & 1, c >> 1 & 1, c >> 2); p[a] = f0 / (f0 - f1); sum += p; n++;
                }
                Vector3 l = sum / n; Vector3 g = Vector3.zero; float dep = 0f, cd = 0f;
                for (int c = 0; c < 8; c++)
                {
                    int q = I3(x + (c & 1), y + (c >> 1 & 1), z + (c >> 2)); float wx = (c & 1) != 0 ? l.x : 1 - l.x, wy = (c & 2) != 0 ? l.y : 1 - l.y, wz = (c & 4) != 0 ? l.z : 1 - l.z, f = net[q];
                    g.x += ((c & 1) != 0 ? f : -f) * wy * wz; g.y += ((c & 2) != 0 ? f : -f) * wx * wz; g.z += ((c & 4) != 0 ? f : -f) * wx * wy; dep -= own[q] * wx * wy * wz; cd += cv[q] * wx * wy * wz;
                }
                Vector3 r = t.Min + new Vector3(ox + x - 1 + l.x, oy + y - 1 + l.y, oz + z - 1 + l.z) * t.C;
                vid[i0] = k.V.Count; k.V.Add(r); k.N.Add(g.sqrMagnitude > 1e-12f ? g.normalized : t.Up); k.C.Add(Corner(t, t.At(Mathf.Clamp(ox + x - 1, 0, t.X - 1), Mathf.Clamp(oy + y - 1, 0, t.Y - 1), Mathf.Clamp(oz + z - 1, 0, t.Z - 1)), r));
                Vector3 o = r - t.Pel; float h = Vector3.Dot(o, t.Up), xx = Vector3.Dot(o, t.Rt), zz = Vector3.Dot(o, t.Fw), H = t.HNeck;
                float El(float cx, float ch, float cz, float rx, float rh, float rz) { float ex = (xx - cx) / rx, eh = (h - ch * H) / rh, ez = (zz - cz) / rz; return (Mathf.Sqrt(ex * ex + eh * eh + ez * ez) - 1f) * Mathf.Min(rx, Mathf.Min(rh, rz)); }
                float cav = Mathf.Max(Mathf.Max(0.032f - dep, Mathf.Abs(xx) - 0.15f), Mathf.Max(-h - 0.02f, h - H * 0.93f));
                if (t.Model) cav = Room(b, r, dep);
                k.U0.Add(new Vector4(r.x, r.y, r.z, dep)); k.U1.Add(new Vector4(BoneAt(t, r, dep, near), cav, h - H * (0.47f - Mathf.Abs(xx) * 0.4f), cd));
                k.U2.Add(new Vector4(El(-0.02f, 0.62f, 0.04f, 0.05f, 0.06f, 0.045f), El(0.055f, 0.4f, 0.03f, 0.1f, 0.06f, 0.08f), h, xx));
            }
            for (int z = 1; z <= B; z++) for (int y = 1; y <= B; y++) for (int x = 1; x <= B; x++)
            {
                bool a = net[I3(x, y, z)] < 0f;
                for (int ax = 0; ax < 3; ax++)
                {
                    int dx = ax == 0 ? 1 : 0, dy = ax == 1 ? 1 : 0, dz = ax == 2 ? 1 : 0; if (net[I3(x + dx, y + dy, z + dz)] < 0f == a) continue;
                    int ux = ax == 1 ? 0 : ax == 2 ? 1 : 0, uy = ax == 0 ? 1 : 0, uz = ax == 1 ? 1 : 0, wx = ax == 1 ? 1 : 0, wy = ax == 2 ? 1 : 0, wz = ax == 0 ? 1 : 0;
                    int p0 = vid[I3(x, y, z)], p1 = vid[I3(x - ux, y - uy, z - uz)], p2 = vid[I3(x - ux - wx, y - uy - wy, z - uz - wz)], p3 = vid[I3(x - wx, y - wy, z - wz)];
                    if (p0 < 0 || p1 < 0 || p2 < 0 || p3 < 0) continue;
                    if (a) { k.I.Add(p0); k.I.Add(p1); k.I.Add(p2); k.I.Add(p0); k.I.Add(p2); k.I.Add(p3); }
                    else { k.I.Add(p0); k.I.Add(p2); k.I.Add(p1); k.I.Add(p0); k.I.Add(p3); k.I.Add(p2); }
                }
            }
        }
        [ThreadStatic] static Dictionary<int, float> mixT; static Dictionary<int, float> mix => mixT ?? (mixT = new Dictionary<int, float>());
        static void Mix(int b, float w) { if (w <= 0f) return; mix.TryGetValue(b, out float o); mix[b] = o + w; }
        static int Corner(Tpl t, int cell, Vector3 p)
        {
            int c; lock (t.Near) if (t.Near.TryGetValue(cell, out c)) return c;
            int x = Mathf.FloorToInt(p.x / 0.05f), y = Mathf.FloorToInt(p.y / 0.05f), z = Mathf.FloorToInt(p.z / 0.05f), best = 0; float bd = float.MaxValue;
            for (int r = 0; r < 9; r++)
            {
                if (bd < (r - 1) * 0.05f * ((r - 1) * 0.05f) && r > 1) break;
                for (int k = -r; k <= r; k++) for (int j = -r; j <= r; j++) for (int i = -r; i <= r; i++)
                {
                    if (Math.Abs(i) != r && Math.Abs(j) != r && Math.Abs(k) != r) continue;
                    if (!t.Hash.TryGetValue(HK(x + i, y + j, z + k), out var l)) continue;
                    foreach (int q in l) { float d = (t.P[q] - p).sqrMagnitude; if (d < bd) { bd = d; best = q; } }
                }
            }
            float reach = Mathf.Sqrt(bd) + 0.03f; int g = Mathf.CeilToInt(reach / 0.05f), skip = bd > 0.05f * 0.05f ? 8 : bd > 0.025f * 0.025f ? 4 : 1; mix.Clear();
            for (int k = -g; k <= g; k++) for (int j = -g; j <= g; j++) for (int i = -g; i <= g; i++)
            {
                if (!t.Hash.TryGetValue(HK(x + i, y + j, z + k), out var l)) continue;
                for (int li = 0; li < l.Count; li += skip)
                {
                    int q = l[li]; float d = (t.P[q] - p).magnitude; if (d >= reach) continue; float s = 1f - d / reach; s *= s; var w = t.W[q];
                    Mix(w.boneIndex0, w.weight0 * s); Mix(w.boneIndex1, w.weight1 * s); Mix(w.boneIndex2, w.weight2 * s); Mix(w.boneIndex3, w.weight3 * s);
                }
            }
            if (mix.Count > 0)
            {
                var o = new BoneWeight(); float sum = 0f; var top = new (int b, float w)[4];
                for (int i = 0; i < 4; i++) { int bi = -1; float bw = 0f; foreach (var kv in mix) if (kv.Value > bw) { bw = kv.Value; bi = kv.Key; } if (bi < 0) break; top[i] = (bi, bw); sum += bw; mix.Remove(bi); }
                if (sum > 0f)
                {
                    o.boneIndex0 = top[0].b; o.weight0 = top[0].w / sum; o.boneIndex1 = top[1].b; o.weight1 = top[1].w / sum; o.boneIndex2 = top[2].b; o.weight2 = top[2].w / sum; o.boneIndex3 = top[3].b; o.weight3 = top[3].w / sum;
                    lock (t.Near) { if (t.Near.TryGetValue(cell, out c)) return c; best = t.W.Count; t.W.Add(o); t.Near[cell] = best; corners++; return best; }
                }
            }
            lock (t.Near) t.Near[cell] = best; return best;
        }
    }
}
