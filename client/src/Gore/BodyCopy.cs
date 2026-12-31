using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class BodyCopy
    {
        const string GameShader = "p0/Reflective/Bumped Specular SMap_Decal";
        const string GameShader2 = "p0/Reflective/Bumped Specular SMap";
        static bool IsGame(string n) => n == GameShader || (n == GameShader2 && Plugin.New && Plugin.GearShader != null && Plugin.GearShader.Value);
        const int MaxHoles = 32, MaxSegs = 32, MaxCuts = 6;

        internal struct Hole
        {
            public Transform Bone; public Vector3 A, B, U; public float R, Stretch, Seed;
            public int Tag;
            public Transform Bone2; public Vector3 A2, B2, U2; public float W;
            public float SF, Born, RS; public Vector3 RA, RB, RU, RD; public int RestTry;
            public float VoxR;
            public bool Thru;
            public bool Exit;
            public bool Open;
            bool Two => W > 0f && Bone2 != null;
            public Vector3 PA => Two ? Vector3.Lerp(Fast.TPoint(Bone, A), Fast.TPoint(Bone2, A2), W) : Fast.TPoint(Bone, A);
            public Vector3 PB => Two ? Vector3.Lerp(Fast.TPoint(Bone, B), Fast.TPoint(Bone2, B2), W) : Fast.TPoint(Bone, B);
            public Vector3 DU => Two ? Vector3.Lerp(Fast.TDir(Bone, U), Fast.TDir(Bone2, U2), W) : Fast.TDir(Bone, U);
            public static Hole At(Transform b1, Transform b2, float w, Vector3 a, Vector3 b, Vector3 u)
            {
                var h = new Hole { Bone = b1, A = b1.InverseTransformPoint(a), B = b1.InverseTransformPoint(b), U = b1.InverseTransformDirection(u) };
                if (b2 != null && w > 0f) { h.Bone2 = b2; h.W = w; h.A2 = b2.InverseTransformPoint(a); h.B2 = b2.InverseTransformPoint(b); h.U2 = b2.InverseTransformDirection(u); }
                return h;
            }
        }
        sealed class Seg { public Transform TA, TB; public Vector3 LA, LB; public float R; public Transform Bone, KeyPar; }
        sealed class LimbCut { public Transform T; public Vector3 C, Ax, E1; public float R0, Seed; public bool All; }
        sealed class State
        {
            public int Waited;
            public readonly List<Hole> Holes = new List<Hole>();
            public readonly List<LimbCut> Cuts = new List<LimbCut>();
            public List<Seg> Segs;
            public readonly float[] Mask = new float[MaxSegs];
            public int Inside;
            public int Mode;
            public Material[] Own;
            public int LastHoles = -1;
            public double Sig = double.NaN;
            public Transform[] Bones = new Transform[0];
            public double LocalSig = double.NaN;
            public int Computed = -1, Id, SeenVer = -1;
            public BodyBones BB;
            public readonly Vector4[] WA = new Vector4[MaxHoles], WB = new Vector4[MaxHoles], WC = new Vector4[MaxHoles];
            public int WN;
            public int RestOk;
            public Transform Root;
        }

        static readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>(Atsuko.BloodFlow.Spt5.PtrEq<Material>.I);
        static readonly HashSet<Material> ours = new HashSet<Material>(Atsuko.BloodFlow.Spt5.PtrEq<Material>.I);
        static readonly Dictionary<Renderer, Material[]> original = new Dictionary<Renderer, Material[]>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static readonly Dictionary<Renderer, State> states = new Dictionary<Renderer, State>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static readonly Dictionary<Transform, List<Seg>> bodySegs = new Dictionary<Transform, List<Seg>>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
        static readonly Vector4[] A = new Vector4[MaxHoles], B = new Vector4[MaxHoles], C = new Vector4[MaxHoles];
        static readonly Vector4[] RA = new Vector4[MaxHoles], RB = new Vector4[MaxHoles], RU = new Vector4[MaxHoles], RD = new Vector4[MaxHoles];
        static readonly Vector4[] SA = new Vector4[MaxSegs], SB = new Vector4[MaxSegs], CP = new Vector4[MaxCuts], CX = new Vector4[MaxCuts], CE = new Vector4[MaxCuts];
        static MaterialPropertyBlock mpb;
        static float nextScan;
        static readonly HashSet<int> swept = new HashSet<int>();
        static readonly int _DecalsTex = Shader.PropertyToID("_DecalsTex"), _DecalPower = Shader.PropertyToID("_DecalPower"),
            _HoleA = Shader.PropertyToID("_HoleA"), _HoleB = Shader.PropertyToID("_HoleB"), _HoleC = Shader.PropertyToID("_HoleC"), _HoleCount = Shader.PropertyToID("_HoleCount"),
            _SegA = Shader.PropertyToID("_SegA"), _SegB = Shader.PropertyToID("_SegB"), _SegCount = Shader.PropertyToID("_SegCount"),
            _CutP = Shader.PropertyToID("_CutP"), _CutX = Shader.PropertyToID("_CutX"), _CutE = Shader.PropertyToID("_CutE"),
            _CutCount = Shader.PropertyToID("_CutCount"), _CutMode = Shader.PropertyToID("_CutMode"),
            _GoreCull = Shader.PropertyToID("_GoreCull"), _GoreInside = Shader.PropertyToID("_GoreInside"),
            _RHoleA = Shader.PropertyToID("_RHoleA"), _RHoleB = Shader.PropertyToID("_RHoleB"), _RHoleU = Shader.PropertyToID("_RHoleU"), _RHoleD = Shader.PropertyToID("_RHoleD"),
            _SkinPaint = Shader.PropertyToID("_SkinPaint"),
            _VoxTex = Shader.PropertyToID("_VoxTex"), _VoxMin = Shader.PropertyToID("_VoxMin"), _VoxInv = Shader.PropertyToID("_VoxInv"), _VoxOn = Shader.PropertyToID("_VoxOn");
        internal static int Swapped => original.Count;
        internal static List<Renderer> SwappedRenderers() { var l = new List<Renderer>(); foreach (var r in original.Keys) if (r != null) l.Add(r); return l; }
        internal static int HoleCount, SwappedOnHit, LimbCuts, MergedHoles, AbsorbedHoles;

        static bool Wanted => Plugin.BodyShader != null && (Plugin.BodyCopyTest != null && Plugin.BodyCopyTest.Value || Plugin.ShaderHoles != null && Plugin.ShaderHoles.Value || forcedAny);
        static readonly int _BGSkinMesh = Shader.PropertyToID("_BGSkinMesh"), _BGSolid = Shader.PropertyToID("_BGSolid");
        static readonly Dictionary<Renderer, bool> skinMesh = new Dictionary<Renderer, bool>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        internal static bool SkinMesh(Renderer r)
        {
            if (r == null) return false;
            if (skinMesh.TryGetValue(r, out var v)) return v;
            string n = r.name.ToLowerInvariant();
            v = n.Contains("hand") || n.Contains("head") || n.Contains("skin") || n.Contains("naked");
            if (skinMesh.Count > 4000) skinMesh.Clear();
            skinMesh[r] = v; return v;
        }
        internal static bool HolesOn => Plugin.BodyShader != null && Plugin.ShaderHoles != null && Plugin.ShaderHoles.Value;
        static bool forcedAny;
        static bool Active => HolesOn || Plugin.BodyShader != null && forcedAny;

        internal static bool Paused;
        static readonly List<Material> checkTemps = new List<Material>();
        internal static List<(Renderer, Material[])> ToGameShader()
        {
            var saved = new List<(Renderer, Material[])>();
            foreach (var kv in original)
            {
                var r = kv.Key;
                if (r == null || kv.Value == null) continue;
                var cur = r.sharedMaterials;
                saved.Add((r, cur));
                var back = (Material[])kv.Value.Clone();
                for (int i = 0; i < back.Length && i < cur.Length; i++)
                {
                    var c = cur[i];
                    if (c == null || back[i] == null || !c.HasProperty(_DecalsTex) || !back[i].HasProperty(_DecalsTex)) continue;
                    var layer = c.GetTexture(_DecalsTex);
                    if (layer == null || layer == back[i].GetTexture(_DecalsTex)) continue;
                    var t = new Material(back[i]) { name = back[i].name + " (check)" };
                    t.SetTexture(_DecalsTex, layer);
                    t.SetFloat(_DecalPower, c.GetFloat(_DecalPower));
                    checkTemps.Add(t);
                    back[i] = t;
                }
                r.sharedMaterials = back;
            }
            Paused = true;
            return saved;
        }
        internal static void BackFromGameShader(List<(Renderer, Material[])> saved)
        {
            foreach (var (r, m) in saved) if (r != null) r.sharedMaterials = m;
            foreach (var t in checkTemps) if (t != null) UnityEngine.Object.Destroy(t);
            checkTemps.Clear();
            Paused = false;
        }

        internal static void Tick()
        {
            if (Plugin.BodyShader == null || Paused) return;
            try { Voxels.Tick(); } catch { }
            if (!Wanted) { if (original.Count > 0) RestoreAll(); return; }
            KeepSwapped();
            if (Plugin.BodyCopyTest == null || !Plugin.BodyCopyTest.Value) return;
            if (Time.time < nextScan) return;
            nextScan = Time.time + 0.05f;
            foreach (var b in Atsuko.BloodFlow.Bodies.All)
            {
                if (b == null || b.Gone || !swept.Add(b.Root.GetInstanceID())) continue;
                int n = 0;
                foreach (var r in b.Root.GetComponentsInChildren<Renderer>(true))
                    if (r != null && !original.ContainsKey(r) && Swap(r)) n++;
                if (n > 0) Plugin.Detail($"[Gore] body copy: {n} renderer(s) swapped for the look check ({original.Count} in all, {copies.Count} materials)");
                break;
            }
        }

        internal static int ReSwapped;
        static float nextKeep, nextKeepLog;
        static int keepLogged;
        static readonly List<Renderer> keepTmp = new List<Renderer>();
        static void KeepSwapped()
        {
            if (!Active || states.Count == 0 || Time.time < nextKeep) return;
            nextKeep = Time.time + 0.25f;
            keepTmp.Clear();
            foreach (var kv in states) if (kv.Key != null && (kv.Value.Holes.Count > 0 || kv.Value.Cuts.Count > 0 || kv.Value.Inside > 0)) keepTmp.Add(kv.Key);
            if (Time.time >= nextKeepLog && keepTmp.Count > 0)
            {
                nextKeepLog = Time.time + 30f;
                int vis = 0, sw = 0, en = 0; foreach (var r in keepTmp) { if (r.isVisible) vis++; if (IsSwapped(r)) sw++; if (r.enabled && r.gameObject.activeInHierarchy) en++; }
                Plugin.Log.LogInfo($"[Gore] shader holes check: {Deferred} waits for the frame budget so far, {keepTmp.Count} renderers with holes, {sw} still on our shader, {en} enabled, {vis} visible; swapped back {ReSwapped} in all; own materials {OwnMade} (freed {OwnFreed}, kept {OwnKept}), insides freed with their objects {OwnedMesh.Freed}, property blocks found replaced {MpbLost}; writes skipped on still bodies {StillSkipped} (not worked out at all {FastSkipped}, bone checks {BoneChecks}, hole field reused {FieldReused}); {SkinPaint.Stats()}; {Voxels.Stats()}");
            }
            foreach (var r in keepTmp)
            {
                if (IsSwapped(r) || AllOursOrNone(r)) continue;
                string had = "";
                if (keepLogged < 12) { var ms = r.sharedMaterials; foreach (var m in ms) had += (m == null ? "null" : m.name + " [" + (m.shader != null ? m.shader.name : "no shader") + "]") + "; "; }
                original.Remove(r);
                bool ok = Swap(r);
                if (ok) ReSwapped++;
                if (keepLogged < 12) { keepLogged++; Plugin.Log.LogWarning($"[Gore] shader holes on {r.name} were undone (its materials now: {had}) -> {(ok ? "swapped back" : "could NOT swap back (not the game body shader)")}, {ReSwapped} so far"); }
            }
        }

        static bool AllOursOrNone(Renderer r)
        {
            foreach (var m in r.sharedMaterials) if (m != null && m.shader == Plugin.BodyShader) return true;
            return false;
        }

        static bool Swap(Renderer r)
        {
            var mats = r.sharedMaterials;
            Material[] now = null;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || m.shader == null || !IsGame(m.shader.name)) continue;
                if (!copies.TryGetValue(m, out var c) || c == null)
                {
                    c = new Material(Plugin.BodyShader) { name = m.name + " (gore copy)" };
                    c.CopyPropertiesFromMaterial(m);
                    c.renderQueue = m.renderQueue;
                    copies[m] = c; ours.Add(c);
                }
                if (now == null) now = mats.Arr();
                now[i] = c;
            }
            if (now == null) return false;
            original[r] = mats;
            r.sharedMaterials = now;
            return true;
        }

        internal static bool WouldSwap(Renderer r)
        {
            if (r == null || Plugin.BodyShader == null) return false;
            var mats = r.sharedMaterials; if (mats.Length == 0) return false;
            foreach (var m in mats) if (m == null || m.shader == null || m.shader != Plugin.BodyShader && !IsGame(m.shader.name)) return false;
            return true;
        }

        static readonly int sT_body_copy_all_ours = Atsuko.Gore.Steps.Id("body copy all ours");
        static bool AllOurs(Renderer r)
        { long __st2 = Atsuko.Gore.Steps.T0(); try {
            foreach (var m in r.sharedMaterials) if (m == null || m.shader != Plugin.BodyShader) return false;
            return true;
        } finally { Atsuko.Gore.Steps.Add(sT_body_copy_all_ours, __st2); } }

        static void RestoreAll()
        {
            int n = 0, kept = 0;
            var done = new List<Renderer>();
            foreach (var kv in original)
            {
                var r = kv.Key;
                if (r == null) { done.Add(r); continue; }
                if (states.TryGetValue(r, out var st) && (st.Holes.Count > 0 || st.Cuts.Count > 0 || st.Inside > 0)) { kept++; continue; }
                var cur = r.sharedMaterials;
                var back = (Material[])kv.Value.Clone();
                for (int i = 0; i < back.Length && i < cur.Length; i++)
                {
                    var c = cur[i];
                    if (c == null || ours.Contains(c) || back[i] == null || !c.HasProperty(_DecalsTex)) continue;
                    var layer = c.GetTexture(_DecalsTex);
                    if (layer == null || layer == back[i].GetTexture(_DecalsTex)) continue;
                    var inst = new Material(back[i]) { name = back[i].name + " (Instance)" };
                    inst.SetTexture(_DecalsTex, layer);
                    inst.SetFloat(_DecalPower, c.GetFloat(_DecalPower));
                    back[i] = inst;
                }
                r.sharedMaterials = back;
                done.Add(r);
                n++;
            }
            foreach (var r in done) original.Remove(r);
            swept.Clear();
            Plugin.Log.LogInfo($"[Gore] body copy: {n} renderer(s) given their game material back ({kept} with holes / cuts kept on the copy)");
        }

        static MaterialPropertyBlock Mpb => mpb ?? (mpb = new MaterialPropertyBlock());

        static bool IsSwapped(Renderer r)
        {
            if (!original.ContainsKey(r)) return false;
            foreach (var m in r.sharedMaterials) if (m != null && m.shader == Plugin.BodyShader) return true;
            return false;
        }

        static readonly int sT_body_copy_swap = Atsuko.Gore.Steps.Id("body copy swap");
        static bool EnsureSwapped(Renderer r)
        { long __st1 = Atsuko.Gore.Steps.T0(); try {
            if (IsSwapped(r)) return true;
            original.Remove(r);
            if (!Swap(r)) return false;
            SwappedOnHit++;
            return true;
        } finally { Atsuko.Gore.Steps.Add(sT_body_copy_swap, __st1); } }

        internal static int InsidesOn;
        internal static bool ShowInside(SkinnedMeshRenderer s, int how)
        {
            dataVer++;
            if (!Active || s == null || s.transform.Find(s.name + " (gore inside)") != null) return false;
            if (!EnsureSwapped(s) || !AllOurs(s)) return false;
            var st = StateOf(s);
            if (st.Inside == 0) InsidesOn++;
            if (how > st.Inside) st.Inside = how;
            return true;
        }

        static State StateOf(Renderer r, int mode = 1)
        {
            dataVer++;
            if (!states.TryGetValue(r, out var st)) states[r] = st = new State { Mode = mode };
            return st;
        }

        internal static void Touch() => dataVer++;
        internal static string Describe(Renderer r)
        {
            if (r == null || !states.TryGetValue(r, out var st)) return "no state";
            int rest = 0, failed = 0, wait = 0, vox = 0; float off = 0f; int nn = 0;
            foreach (var h in st.Holes)
            {
                if (h.RestTry > 0) rest++; else if (h.RestTry < 0) failed++; else wait++;
                if (h.VoxR > 0f && h.VoxR < h.R * 5f) vox++;
                if (h.RestTry > 0 && r.As<SkinnedMeshRenderer>() is SkinnedMeshRenderer s && SkinPaint.Skinned(s, Vector3.Lerp(h.RA, h.RB, h.SF), out var on)) { off += (on - Vector3.Lerp(h.PA, h.PB, h.SF)).magnitude; nn++; }
            }
            var m = r.As<SkinnedMeshRenderer>() is SkinnedMeshRenderer q ? q.sharedMesh : null;
            return $"holes {st.Holes.Count} (rest {rest}, failed {failed}, waiting {wait}, in the grid {vox}, {(nn > 0 ? off / nn * 100f : -1f):0.0} cm off), mode {st.Mode}, rest ok {st.RestOk}, sent {st.LastHoles}, own {(st.Own != null ? st.Own.Length : -1)}, inside {st.Inside}, mesh {(m != null ? m.name + " " + m.vertexCount : "-")}";
        }
        internal static string HoleSay(Transform root)
        {
            var o = new System.Text.StringBuilder(); foreach (var kv in states) if (kv.Key != null && kv.Value.Holes.Count > 0 && kv.Key.transform.IsChildOf(root)) { o.Append($"\n   {kv.Key.name} inside {kv.Value.Inside}:"); foreach (var h in kv.Value.Holes) o.Append($" [r {h.R * 100f:0.0} x{h.Stretch:0.0}{(h.Thru ? " through" : "")}{(h.Open ? " open" : "")} rest {h.RestTry} sf {h.SF:0.00} deep {(h.PB - h.PA).magnitude * 100f:0}]"); } return o.ToString();
        }
        internal static int HolesOf(Renderer r) => r != null && states.TryGetValue(r, out var st) ? st.Holes.Count : 0;

        static readonly List<(Transform root, Transform bone, Vector3 at, float r, float until)> through = new List<(Transform, Transform, Vector3, float, float)>();
        internal static void MarkThrough(Transform root, Transform bone, Vector3 w, float r)
        {
            if (root == null || bone == null) return; float now = Time.time; for (int i = through.Count - 1; i >= 0; i--) if (through[i].until < now || through[i].root == null) through.RemoveAt(i);
            r = Mathf.Max(r * 0.6f, 0.012f); through.Add((root, bone, bone.InverseTransformPoint(w), r, now + 4f));
            foreach (var kv in states)
            {
                if (kv.Key == null || kv.Value.Holes.Count == 0 || !kv.Key.transform.IsChildOf(root)) continue; var l = kv.Value.Holes;
                for (int i = 0; i < l.Count; i++) { var h = l[i]; if (h.Thru || h.Bone == null || (Vector3.Lerp(h.PA, h.PB, h.SF) - w).sqrMagnitude > r * r) continue; h.Thru = true; l[i] = h; dataVer++; }
            }
        }
        static bool IsThrough(SkinnedMeshRenderer s, Vector3 w)
        {
            if (through.Count == 0 || s == null) return false; float now = Time.time;
            foreach (var m in through) if (m.until >= now && m.root != null && m.bone != null && s.transform.IsChildOf(m.root) && (m.bone.TransformPoint(m.at) - w).sqrMagnitude < m.r * m.r) return true; return false;
        }
        internal static bool MakingExit;
        internal static bool LastMade;
        internal static string NearRest(SkinnedMeshRenderer s, Vector3 rp, out float off)
        {
            off = 9f; if (s == null || !states.TryGetValue(s, out var st)) return "no holes on it"; int at = -1;
            for (int i = 0; i < st.Holes.Count; i++) { var h = st.Holes[i]; if (h.RestTry <= 0) continue; Vector3 ab = h.RB - h.RA; float k = Mathf.Clamp01(Vector3.Dot(rp - h.RA, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f)), d = (rp - h.RA - ab * k).magnitude; if (d < off) { off = d; at = i; } }
            return at < 0 ? "none in rest space" : $"{off * 100f:0.0} cm off, r {st.Holes[at].R * 100f:0.0}, {st.Holes.Count - 1 - at} newer";
        }
        internal static void PrepareAnchor(Transform root) { if (root != null) try { Segments(root); } catch { } }
        internal static bool TryHole(SkinnedMeshRenderer s, Vector3 at, Vector3 n, float r, float outside, bool opening = false, bool force = false)
        {
            dataVer++;
            LastMade = false;
            if (s == null || !(HolesOn || force && Plugin.BodyShader != null)) return false;
            long ps = Prof.Now; bool sw0 = EnsureSwapped(s); Prof.Add("TryHole swap", ps); if (!sw0) return false;
            if (force) forcedAny = true;
            float reachR = Mathf.Min(r * 1.25f + 0.02f, 0.1f);
            if (s.bounds.SqrDistance(at) > reachR * reachR && s.bounds.SqrDistance(at - n * 0.03f) > reachR * reachR) return true;
            Transform bone = null;
            if (SkinPaint.On)
            {
                var stp = StateOf(s);
                if (stp.RestOk == 0)
                {
                    stp.RestOk = SkinPaint.Ready(s);
                    if (SkinPaint.ReadyLogged < 12) { SkinPaint.ReadyLogged++; Plugin.Log.LogInfo($"[Gore] skin paint: {s.name} -> {(stp.RestOk > 0 ? "rest data" : stp.RestOk < 0 ? "never (world holes)" : "not now (asked again on the next hit)")}"); }
                }
            }
            var pl = s.GetComponentInParent<EFT.Player>();
            Transform bone2 = null; float w2 = 0f;
            ps = Prof.Now; if (pl != null && Anchor(((Component)pl).transform, at, out var ab1, out bone2, out w2)) bone = ab1; Prof.Add("TryHole anchor", ps);
            if (bone == null)
            {
                float best = float.MaxValue; var bones = s.bones; if (bones != null) foreach (var t in bones) { if (t == null) continue; float d = (t.position - at).sqrMagnitude; if (d < best) { best = d; bone = t; } }
                if (bone == null) bone = s.rootBone != null ? s.rootBone : s.transform;
            }
            var list = StateOf(s).Holes;
            if (opening && outside < 0.15f) outside = Mathf.Min(outside, 0.04f);
            Vector3 a = at + n * outside, b = at - n * Mathf.Clamp(r * 1.8f, 0.03f, 0.08f);
            var shape = ShapeOf(pl != null ? ((Component)pl).transform : bone, bone, at, n, opening);
            if (opening) Prune(list, at, n, r);
            if (Absorb(list, at, n, r, opening, a, b, bone, bone2, w2, shape)) { LastMade = true; Touched(s); return true; }
            int cap = Voxels.On ? 160 : MaxHoles;
            if (list.Count >= cap && Voxels.On && Plugin.VoxelNoGrow != null    && Plugin.VoxelNoGrow.Value)
            {
                int k = -1; float kb = float.MaxValue;
                for (int i = 0; i < list.Count; i++) { var o = list[i]; if (o.Open || o.Bone == null || o.VoxR <= 0f || o.VoxR > o.R * 5f) continue; if (o.Born < kb) { kb = o.Born; k = i; } }
                if (k >= 0) { list.RemoveAt(k); dataVer++; }
            }
            if (list.Count >= cap && opening)
            {
                int k = -1; float kr = float.MaxValue;
                for (int i = 0; i < list.Count; i++) { float q = list[i].Bone == null ? -1f : list[i].R; if (q < kr) { kr = q; k = i; } }
                if (k >= 0) list.RemoveAt(k);
            }
            if (list.Count >= cap)
            {
                FullMissed++;
                int k = 0; float kd = float.MaxValue;
                for (int i = 0; i < list.Count; i++) { if (list[i].Bone == null) continue; float d = (list[i].PB - at).sqrMagnitude; if (d < kd) { kd = d; k = i; } }
                if (Voxels.On && !opening && Plugin.VoxelNoGrow != null && Plugin.VoxelNoGrow.Value) return true;
                if (kd > 0.05f * 0.05f + h2(list[k].R)) return true;
                var h = list[k]; h.R = Mathf.Min(h.R * 1.15f, Cap(opening)); list[k] = h;
                LastMade = true;
                Touched(s);
                return true;
            }
            Vector3 side = shape.Side;
            float R = opening ? r * OpenGrow : r, stretch = shape.Stretch;
            bool noJoin = Voxels.OwnHoles;
            Vector3 shift = noJoin ? Vector3.zero : Merge(list, at, n, r, ref R, ref stretch, ref side, opening);
            a += shift; b += shift;
            var nh = Hole.At(bone, bone2, w2, a, b, side.normalized);
            nh.R = R; nh.Stretch = stretch; nh.Seed = shape.Seed;
            nh.SF = SFOf(a, b, at + shift); nh.Born = Time.time;
            nh.Thru = IsThrough(s, at + shift);
            nh.Exit = MakingExit;
            nh.Open = opening;
            var stn = StateOf(s);
            if (SkinPaint.On && stn.Mode == 1 && stn.RestOk > 0 && SkinPaint.ConvertAt(s, a, b, side.normalized, at + shift, n, out var xa, out var xb, out var xu, out var xd, out float xs, out float big, out float small, out var across))
            {
                nh.RA = xa; nh.RB = xb; nh.RU = xu; nh.RD = xd; nh.RS = xs; nh.RestTry = 1;
                if (!opening && big > 1.3f && big > small * 1.3f)
                {
                    big = Mathf.Min(big, 6f); small = Mathf.Clamp(small, 0.5f, big); nh.R = Mathf.Max(R / Mathf.Sqrt(big * small), R * 0.3f); nh.Stretch = Mathf.Min(big / small, 4f); nh.RU = across; Unstretched++;
                }
            }
            list.Add(nh);
            HoleCount++;
            LastMade = true;
            Touched(s);
            return true;
        }

        static int tempTags;
        internal static int TempMade, TempDropped;
        internal static int TempHole(SkinnedMeshRenderer s, Transform bone, Vector3 a, Vector3 b, Vector3 side, float r, float seed)
        {
            if (s == null || bone == null || Plugin.BodyShader == null || Paused) return 0;
            bool was = IsSwapped(s);
            if (!EnsureSwapped(s)) return 0;
            var st = StateOf(s);
            if (st.Holes.Count >= MaxHoles) return 0;
            forcedAny = true;
            if (side.sqrMagnitude < 1e-6f) side = Vector3.Cross(b - a, Vector3.up);
            if (side.sqrMagnitude < 1e-6f) side = Vector3.right;
            var h = Hole.At(bone, null, 0f, a, b, side.normalized);
            h.R = r; h.Stretch = 1f; h.Seed = seed; h.SF = 0.3f; h.Born = Time.time; h.RestTry = -1; h.Tag = ++tempTags; if (tempTags > 1 << 28) tempTags = 0;
            st.Holes.Add(h);
            int before = st.Inside; if (st.Inside < 1) st.Inside = 1;
            SkinnedMeshRenderer back = null;
            var bt = s.transform.Find(s.name + " (gore inside)");
            if (bt != null) { back = bt.GetComponent<SkinnedMeshRenderer>(); if (back != null) { if (back.forceRenderingOff) back = null; else back.forceRenderingOff = true; } }
            temps.Add((s, h.Tag, before, back, !was, Time.time));
            TempMade++;
            return h.Tag;
        }
        static readonly List<(Renderer R, int Tag, int Inside, SkinnedMeshRenderer Back, bool GiveBack, float At)> temps = new List<(Renderer, int, int, SkinnedMeshRenderer, bool, float)>();
        internal static bool HasTemp(Renderer r) { if (temps.Count == 0 || r is null) return false; System.IntPtr rp = r.Pointer; foreach (var t in temps) if (!(t.R is null) && t.R.Pointer == rp) return true; return false; }
        internal static float LastTempAge;

        static void GiveBack(Renderer r, State st)
        {
            if (r == null || st == null || st.Holes.Count > 0 || st.Cuts.Count > 0 || st.Inside > 0 || !original.TryGetValue(r, out var orig)) return;
            var cur = r.sharedMaterials; var back = (Material[])orig.Clone();
            for (int i = 0; i < back.Length && i < cur.Length; i++)
            {
                var c = cur[i];
                if (c == null || back[i] == null || !c.HasProperty(_DecalsTex)) continue;
                var layer = c.GetTexture(_DecalsTex);
                if (layer == null || layer == back[i].GetTexture(_DecalsTex)) continue;
                var inst = new Material(back[i]) { name = back[i].name + " (Instance)" };
                inst.SetTexture(_DecalsTex, layer); inst.SetFloat(_DecalPower, c.GetFloat(_DecalPower));
                back[i] = inst;
            }
            r.sharedMaterials = back;

            original.Remove(r);
            FreeOwn(st, null);
            states.Remove(r);
            dataVer++;
            GivenBack++;
        }
        internal static int GivenBack;
        internal static void DropTemp(int tag)
        {
            if (tag <= 0) return;
            for (int i = temps.Count - 1; i >= 0; i--)
            {
                var t = temps[i]; if (t.Tag != tag) continue;
                temps.RemoveAt(i);
                if (t.Back != null) t.Back.forceRenderingOff = false;
                LastTempAge = Time.time - t.At;
                if (t.R == null || !states.TryGetValue(t.R, out var st)) continue;
                dataVer++;
                for (int k = st.Holes.Count - 1; k >= 0; k--) if (st.Holes[k].Tag == tag) st.Holes.RemoveAt(k);
                if (st.Inside == 1 && t.Inside < 1) st.Inside = t.Inside;
                TempDropped++;
                if (t.GiveBack) { bool other = false; foreach (var o in temps) if (o.R == t.R) other = true; if (!other) GiveBack(t.R, st); }
            }
        }

        static float h2(float r) => r * r;
        internal static string HoleSummary()
        {
            int r = 0, tot = 0, most = 0;
            foreach (var kv in states) { if (kv.Key == null) continue; int c = kv.Value.Holes.Count; if (c > 0) { r++; tot += c; if (c > most) most = c; } }
            return $"{r} renderers with {tot} holes (most on one: {most})";
        }
        internal static bool HoleView(out Vector3 at, out Vector3 n)
        {
            at = Vector3.zero; n = Vector3.zero; float born = -1f; bool got = false;
            foreach (var kv in states)
            {
                if (!(kv.Key is SkinnedMeshRenderer s) || s == null || kv.Value.Mode != 1) continue;
                foreach (var h in kv.Value.Holes) { if (h.Bone == null || h.Tag != 0 || h.Born < born) continue; born = h.Born; at = Vector3.Lerp(h.PA, h.PB, h.SF); n = (h.PA - h.PB).normalized; got = true; }
            }
            return got;
        }
        internal static string RestDrift()
        {
            int n = 0, nw = 0; float max = 0f, sum = 0f;
            foreach (var kv in states)
            {
                if (!(kv.Key is SkinnedMeshRenderer s) || s == null) continue;
                foreach (var h in kv.Value.Holes)
                {
                    if (h.Bone == null) continue;
                    if (h.RestTry <= 0) { nw++; continue; }
                    if (!SkinPaint.Skinned(s, Vector3.Lerp(h.RA, h.RB, h.SF), out var onSkin)) continue;
                    float d = (onSkin - Vector3.Lerp(h.PA, h.PB, h.SF)).magnitude * 100f;
                    n++; sum += d; if (d > max) max = d;
                }
            }
            return n == 0 ? $"no rest holes ({nw} world holes)" : $"{n} rest holes: old way off the skin by {sum / n:0.00} cm on average, {max:0.00} cm at most ({nw} world holes)";
        }
        static float SFOf(Vector3 a, Vector3 b, Vector3 at) { Vector3 ab = b - a; float L2 = ab.sqrMagnitude; return L2 > 1e-8f ? Mathf.Clamp01(Vector3.Dot(at - a, ab) / L2) : 0.5f; }
        internal static int FullMissed, Unstretched;
        const float OpenGrow = 1.12f;

        struct Shape { public Transform Root, Bone; public Vector3 LP, LN, LSide; public float Stretch, Seed, At; public bool Opening; public Vector3 Side => Fast.TDir(Bone, LSide).normalized; }
        static readonly List<Shape> shapes = new List<Shape>();
        static Shape ShapeOf(Transform root, Transform bone, Vector3 at, Vector3 n, bool opening)
        {
            float now = Time.time;
            for (int i = shapes.Count - 1; i >= 0; i--)
            {
                var q = shapes[i];
                if (q.Bone == null || now - q.At > 60f) { shapes.RemoveAt(i); continue; }
                if (q.Root != root || q.Opening != opening) continue;
                float lim = opening ? 0.02f : 0.012f;
                if (!opening && now - q.At > 1.5f) continue;
                if ((Fast.TPoint(q.Bone, q.LP) - at).sqrMagnitude < lim * lim && Vector3.Dot(Fast.TDir(q.Bone, q.LN), n) > 0.8f) return q;
            }
            Vector3 side = Vector3.Cross(n, Random.onUnitSphere);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(n, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(n, Vector3.right);
            side.Normalize();
            var s = new Shape { Root = root, Bone = bone, LP = bone.InverseTransformPoint(at), LN = bone.InverseTransformDirection(n), LSide = bone.InverseTransformDirection(side),
                                Stretch = opening ? Random.Range(1f, 1.2f) : Random.Range(1f, 1.8f), Seed = Random.Range(0f, 100f), At = now, Opening = opening };
            shapes.Add(s);
            if (shapes.Count > 64) shapes.RemoveAt(0);
            return s;
        }

        static void Prune(List<Hole> list, Vector3 at, Vector3 n, float r)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var h = list[i];
                if (h.Bone == null) { list.RemoveAt(i); continue; }
                if (h.R > r * 0.5f) continue;
                Vector3 ab = h.PB - h.PA;
                if (ab.sqrMagnitude < 1e-8f || Vector3.Dot(ab.normalized, n) > -0.6f) continue;
                Vector3 d = h.PB - at;
                if (Mathf.Abs(Vector3.Dot(d, n)) > 0.12f) continue;
                if (Vector3.ProjectOnPlane(d, n).magnitude + h.R * Mathf.Sqrt(Mathf.Max(h.Stretch, 1f)) * 1.3f < r * 0.75f) list.RemoveAt(i);
            }
        }

        internal const int FieldSlots = 40;
        static readonly Vector4[] FA = new Vector4[FieldSlots], FB = new Vector4[FieldSlots], FC = new Vector4[FieldSlots];
        static readonly List<(float d, Vector4 a, Vector4 b, Vector4 c)> field = new List<(float, Vector4, Vector4, Vector4)>();
        static readonly int _BFHoleA = Shader.PropertyToID("_BFHoleA"), _BFHoleB = Shader.PropertyToID("_BFHoleB"), _BFHoleC = Shader.PropertyToID("_BFHoleC"),
            _BFHoleCount = Shader.PropertyToID("_BFHoleCount"), _BFHolePaint = Shader.PropertyToID("_BFHolePaint");
        static int lastField = -1, fieldN;
        internal static int FieldCount => fieldN;
        static readonly Dictionary<(float, int, int, int), int> fieldIdx = new Dictionary<(float, int, int, int), int>();
        static int anyComputed = -1, fieldVer = -1; static Vector3 fieldCamP, fieldCamF; static bool fieldPaused;
        internal static int FieldReused;
        internal static void PushField()
        {
            var cam0 = Camera.main;
            if (cam0 != null)
            {
                var ct = cam0.transform; Vector3 cpos = ct.position, cfwd = ct.forward;
                bool same = anyComputed != Time.frameCount && fieldVer == dataVer && fieldPaused == Paused
                    && (cpos - fieldCamP).sqrMagnitude < 0.25f * 0.25f && Vector3.Dot(cfwd, fieldCamF) > 0.9962f;
                if (same) { FieldReused++; return; }
                fieldCamP = cpos; fieldCamF = cfwd; fieldVer = dataVer; fieldPaused = Paused;
            }
            field.Clear();
            if (states.Count > 0 && Plugin.BodyShader != null && !Paused)
            {
                var cam = Camera.main;
                Vector3 cp = cam != null ? cam.transform.position : Vector3.zero;
                fieldIdx.Clear();
                foreach (var kv in states)
                {
                    var r = kv.Key; var st = kv.Value;
                    if (r == null || st.Computed < 0 || !r.isVisible) continue;
                    for (int j = 0; j < st.WN; j++)
                    {
                        Vector4 fa = st.WA[j], fb = st.WB[j], fc = st.WC[j];
                        var key = (fc.w, Mathf.FloorToInt(fa.x / 0.06f), Mathf.FloorToInt(fa.y / 0.06f), Mathf.FloorToInt(fa.z / 0.06f));
                        if (fieldIdx.TryGetValue(key, out int i))
                        {
                            if (fa.w > field[i].a.w) field[i] = (field[i].d, fa, fb, fc);
                            continue;
                        }
                        fieldIdx[key] = field.Count;
                        float dx = fb.x - cp.x, dy = fb.y - cp.y, dz = fb.z - cp.z;
                        field.Add((dx * dx + dy * dy + dz * dz, fa, fb, fc));
                    }
                }
            }
            if (field.Count > FieldSlots) field.Sort((x, y) => x.d.CompareTo(y.d));
            int n = fieldN = Mathf.Min(field.Count, FieldSlots);
            if (n == 0 && lastField == 0) return;
            for (int i = 0; i < n; i++) { FA[i] = field[i].a; FB[i] = field[i].b; FC[i] = field[i].c; }
            Spt5.SetGlobalVectorArray(_BFHoleA, FA);
            Spt5.SetGlobalVectorArray(_BFHoleB, FB);
            Spt5.SetGlobalVectorArray(_BFHoleC, FC);
            Shader.SetGlobalFloat(_BFHoleCount, n);
            Shader.SetGlobalFloat(_BFHolePaint, Plugin.PaintOutOfShaderHoles != null && Plugin.PaintOutOfShaderHoles.Value ? 1f : 0f);
            lastField = n;
        }

        internal static bool FieldAt(Vector3 c, Vector3 n, float r)
        {
            for (int i = 0; i < fieldN; i++)
            {
                Vector3 a = FA[i], b = FB[i], ab = b - a;
                if (ab.sqrMagnitude < 1e-8f || Vector3.Dot(ab.normalized, n) > -0.3f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(c - a, ab) / ab.sqrMagnitude);
                if ((c - (a + ab * t)).magnitude < r * 0.6f + 0.01f && FA[i].w > r * 0.4f) return true;
            }
            return false;
        }

        static void Touched(Renderer s)
        {
            try { var pl = s != null ? s.GetComponentInParent<EFT.Player>() : null; if (pl != null) Clip.RefreshFills(((Component)pl).transform); } catch { }
        }
        internal static void HoleTunnels(Transform root, List<(Vector3 a, Vector3 b, float r)> into)
        {
            if (root == null) return;
            foreach (var kv in states)
            {
                if (kv.Key == null || kv.Value.Mode == 2 || !kv.Key.transform.IsChildOf(root)) continue;
                foreach (var h in kv.Value.Holes) if (h.Bone != null) into.Add((h.PA, h.PB, h.R * 0.8f));
            }
        }

        static float Reach(float R, float s, Vector3 u, Vector3 v, Vector3 dir)
        {
            float c = Vector3.Dot(dir, u), sn = Vector3.Dot(dir, v);
            return R / Mathf.Sqrt(c * c / s + sn * sn * s);
        }

        static float Cap(bool opening) => opening ? 0.22f : 0.12f;

        static bool Absorb(List<Hole> list, Vector3 at, Vector3 n, float r, bool opening, Vector3 a, Vector3 b, Transform bone, Transform bone2, float w2, Shape shape)
        {
            if (Plugin.GrowShaderHoles != null && !Plugin.GrowShaderHoles.Value) return false;
            if (!opening && Voxels.On && Plugin.VoxelNoGrow != null && Plugin.VoxelNoGrow.Value) return false;
            int k = -1; float kIn = 0f; Vector3 kDir = Vector3.zero; float kDist = 0f, kReach = 0f;
            for (int i = 0; i < list.Count; i++)
            {
                var h = list[i];
                if (h.Bone == null) continue;
                Vector3 ha = h.PA, hb = h.PB, ab = hb - ha;
                if (ab.sqrMagnitude < 1e-8f || Vector3.Dot(ab.normalized, n) > -0.5f) continue;
                float t = Mathf.Clamp01(Vector3.Dot(at - ha, ab) / ab.sqrMagnitude);
                Vector3 off = Vector3.ProjectOnPlane(at - (ha + ab * t), n);
                float dist = off.magnitude;
                Vector3 w = ab.normalized, u = h.DU; u = (u - w * Vector3.Dot(u, w)).normalized; Vector3 v = Vector3.Cross(w, u);
                Vector3 dir = dist > 1e-5f ? off / dist : u;
                float reach = Reach(h.R, Mathf.Max(h.Stretch, 1f), u, v, dir);
                float inside = dist / Mathf.Max(reach, 1e-4f);
                if (inside < 0.7f && (k < 0 || inside < kIn)) { k = i; kIn = inside; kDir = dir; kDist = dist; kReach = reach; }
            }
            if (k < 0) return false;
            var hk = list[k];
            if (opening && hk.R < r * OpenGrow)
            {
                var nh = Hole.At(bone, bone2, w2, a, b, shape.Side);
                nh.R = r * OpenGrow; nh.Stretch = shape.Stretch; nh.Seed = shape.Seed;
                nh.SF = SFOf(a, b, at); nh.Born = hk.Born > 0f ? hk.Born : Time.time;
                nh.Open = true;
                list[k] = nh;
                AbsorbedHoles++;
                return true;
            }
            float need = (kDist + r * 0.9f) / 0.85f;
            if (kReach < need) hk.R = Mathf.Min(hk.R * Mathf.Min(need / kReach, opening ? 9f : 1.4f), Cap(opening));
            if (opening) hk.Open = true;
            list[k] = hk;
            AbsorbedHoles++;
            return true;
        }

        static readonly List<(Vector3 dir, float need)> mergeNb = new List<(Vector3, float)>();
        static Vector3 Merge(List<Hole> list, Vector3 at, Vector3 n, float r, ref float R, ref float stretch, ref Vector3 side, bool opening = false)
        {
            if (Plugin.MergeShaderHoles != null && !Plugin.MergeShaderHoles.Value) return Vector3.zero;
            mergeNb.Clear();
            int best = -1; float bestNeed = 0f;
            foreach (var h in list)
            {
                if (h.Bone == null) continue;
                Vector3 ha = h.PA, hb = h.PB, ab = hb - ha;
                float t = Mathf.Clamp01(Vector3.Dot(at - ha, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
                Vector3 off = Vector3.ProjectOnPlane(ha + ab * t - at, n);
                float dist = off.magnitude;
                if (dist < 1e-4f) continue;
                if (dist > r + h.R + 0.012f) continue;
                if (ab.sqrMagnitude < 1e-8f || Vector3.Dot(ab.normalized, n) > -0.5f) continue;
                float need = (dist - 0.35f * h.R) / 0.8f;
                mergeNb.Add((off / dist, need));
                if (need > bestNeed) { bestNeed = need; best = mergeNb.Count - 1; }
            }
            if (best < 0) return Vector3.zero;
            Vector3 u = mergeNb[best].dir, v = Vector3.Cross(n, u).normalized;
            side = u;
            float W = Mathf.Max(0.85f * r, 0.008f), L = Mathf.Max(bestNeed, W);
            bool oneSide = true; foreach (var nb in mergeNb) if (Vector3.Dot(nb.dir, u) < 0.2f) { oneSide = false; break; }
            Vector3 shift = Vector3.zero;
            if (oneSide) { shift = u * ((L - W) * 0.5f); L = (L + W) * 0.5f; }
            float s = Mathf.Min(L / W, 6f);
            float Rn = L / Mathf.Sqrt(s);
            foreach (var nb in mergeNb)
            {
                float need = nb.need - Vector3.Dot(nb.dir, shift);
                float reach = Reach(Rn, s, u, v, nb.dir);
                if (reach < need) Rn *= need / reach;
            }
            R = Mathf.Min(Rn, Mathf.Max(Cap(opening), r));
            stretch = s;
            MergedHoles++;
            Plugin.Detail($"[Gore] shader hole joined to {mergeNb.Count} near hole(s): radius {r:0.000} -> {R:0.000}, stretch {stretch:0.0}{(oneSide ? ", moved toward them" : "")}");
            return shift;
        }


        internal static float Rag(Vector3 d, Vector3 ax, Vector3 e1, float r0, float seed)
        {
            Vector3 e2 = Vector3.Cross(ax, e1);
            float az = Mathf.Atan2(Vector3.Dot(d, e2), Vector3.Dot(d, e1));
            return r0 * (0.25f * Mathf.Sin(2f * az + seed) + 0.15f * Mathf.Sin(3f * az + 1.7f * seed) + 0.1f * Mathf.Sin(5f * az + 2.3f * seed) + 0.06f * Mathf.Sin(9f * az + 3.1f * seed));
        }

        internal static bool HasCuts(Renderer s) => s != null && states.TryGetValue(s, out var st) && st != null && st.Cuts.Count > 0;

        static readonly int sT_body_copy_can_cut = Atsuko.Gore.Steps.Id("body copy can cut");
        internal static bool CanCut(SkinnedMeshRenderer s, bool needMesh = true)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (!HolesOn || s == null || s.sharedMesh == null || (needMesh && !GpuMesh.Usable(s))) return false;
            if (s.transform.Find(s.name + " (gore inside)") != null) return false;
            if (states.TryGetValue(s, out var st) && st.Cuts.Count >= MaxCuts) return false;
            return EnsureSwapped(s) && AllOurs(s);
        } finally { Atsuko.Gore.Steps.Add(sT_body_copy_can_cut, __st0); } }

        static float Thick(string n)
        {
            if (n.Contains("Pelvis")) return 0.14f;
            if (n.Contains("Spine")) return 0.14f;
            if (n.Contains("Neck")) return 0.055f;
            if (n.Contains("Head")) return 0.095f;
            if (n.Contains("Collarbone")) return 0.07f;
            if (n.Contains("Upperarm")) return 0.055f;
            if (n.Contains("Forearm")) return 0.045f;
            if (n.Contains("Palm")) return 0.04f;
            if (n.Contains("Thigh")) return 0.085f;
            if (n.Contains("Calf")) return 0.06f;
            if (n.Contains("Foot")) return 0.05f;
            if (n.Contains("Toe")) return 0.04f;
            return -1f;
        }

        internal static bool Anchor(Transform root, Vector3 p, out Transform b1, out Transform b2, out float w2)
        {
            b1 = null; b2 = null; w2 = 0f;
            if (root == null) return false;
            System.IntPtr rp = root.Pointer; int fr = Time.frameCount;
            for (int i = 0; i < anchorMemo.Length; i++)
            {
                var mm = anchorMemo[i];
                if (mm.Frame == fr && mm.Root == rp && mm.P == p) { b1 = mm.B1; b2 = mm.B2; w2 = mm.W2; return mm.Ok; }
            }
            bool ok = AnchorNow(root, p, out b1, out b2, out w2);
            anchorMemo[anchorNext] = new AnchorMemo { Frame = fr, Root = rp, P = p, B1 = b1, B2 = b2, W2 = w2, Ok = ok };
            anchorNext = (anchorNext + 1) % anchorMemo.Length;
            return ok;
        }
        struct AnchorMemo { public int Frame; public System.IntPtr Root; public Vector3 P; public Transform B1, B2; public float W2; public bool Ok; }
        static readonly AnchorMemo[] anchorMemo = Init4();
        static AnchorMemo[] Init4() { var a = new AnchorMemo[4]; for (int i = 0; i < a.Length; i++) a[i].Frame = -1; return a; }
        static int anchorNext;

        static bool AnchorNow(Transform root, Vector3 p, out Transform b1, out Transform b2, out float w2)
        {
            b1 = null; b2 = null; w2 = 0f;
            List<Seg> segs;
            try { segs = Segments(root); } catch { return false; }
            Seg bestS = null; float bestD = float.MaxValue, bestT = 0f, bestL = 0f;
            foreach (var g in segs)
            {
                if ((object)g.TA == null || (object)g.TB == null) continue;
                Vector3 a, b;
                try { a = Fast.TPoint(g.TA, g.LA); b = Fast.TPoint(g.TB, g.LB); } catch { continue; }
                Vector3 ab = b - a;
                float L2 = ab.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / L2) : 0f;
                float d = (p - (a + ab * t)).magnitude - g.R;
                if (d < bestD) { bestD = d; bestS = g; bestT = t; bestL = Mathf.Sqrt(L2); }
            }
            if (bestS == null || (object)bestS.Bone == null) return false;
            b1 = bestS.Bone;
            float blend = Mathf.Clamp(bestL * 0.35f, 0.03f, 0.08f), dStart = bestT * bestL, dEnd = (1f - bestT) * bestL;
            if (dStart < blend)
            {
                Transform par = bestS.KeyPar;
                if (par != null) { b2 = par; w2 = 0.5f * (1f - dStart / blend); }
            }
            else if (dEnd < blend && !ReferenceEquals(bestS.TB, bestS.TA)) { b2 = bestS.TB; w2 = 0.5f * (1f - dEnd / blend); }
            return true;
        }

        static bool KeyBone(Transform t) { if (t == null) return false; string n = t.name; return n.StartsWith("Base Human") && !n.Contains("Twist") && !n.Contains("Finger") && !n.Contains("Digit") && Thick(n) > 0f; }

        static void KeyChildren(Transform t, List<Transform> into)
        {
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i);
                if (KeyBone(c)) into.Add(c); else if (c.name.StartsWith("Base Human")) KeyChildren(c, into);
            }
        }

        static List<Seg> Segments(Transform root)
        {
            if (bodySegs.TryGetValue(root, out var list) && list != null) return list;
            list = new List<Seg>();
            var kids = new List<Transform>();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!KeyBone(t) || list.Count >= MaxSegs) continue;
                kids.Clear(); KeyChildren(t, kids);
                float R = Thick(t.name);
                Transform par = t.parent; while (par != null && !KeyBone(par)) par = par.parent;
                if (kids.Count > 0)
                {
                    foreach (var k in kids) if (list.Count < MaxSegs) list.Add(new Seg { TA = t, TB = k, R = R, Bone = t, KeyPar = par });
                    continue;
                }
                Vector3 dir = par != null ? (t.position - par.position) : t.up;
                if (dir.sqrMagnitude < 1e-6f) dir = t.up;
                float len = t.name.Contains("Head") ? 0.17f : t.name.Contains("Palm") ? 0.09f : t.name.Contains("Toe") ? 0.05f : 0.08f;
                Vector3 end = t.position + dir.normalized * len;
                list.Add(new Seg { TA = t, TB = t, LB = t.InverseTransformPoint(end), R = R, Bone = t, KeyPar = par });
            }
            bodySegs[root] = list;
            return list;
        }

        static readonly int sT_shader_cut_add = Atsuko.Gore.Steps.Id("shader cut add");
        internal static void AddCut(SkinnedMeshRenderer s, Transform root, Transform cut, HashSet<Transform> below, Vector3 Cw, Vector3 ax, Vector3 e1, float r0, float seed, bool all)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            dataVer++;
            var st = StateOf(s);
            if (st.Cuts.Count >= MaxCuts) return;
            st.Segs = Segments(root);
            int bit = 1 << st.Cuts.Count;
            for (int k = 0; k < st.Segs.Count; k++) if (below.Contains(st.Segs[k].Bone)) st.Mask[k] += bit;
            st.Cuts.Add(new LimbCut { T = cut, C = cut.InverseTransformPoint(Cw), Ax = cut.InverseTransformDirection(ax), E1 = cut.InverseTransformDirection(e1), R0 = r0, Seed = seed, All = all });
            LimbCuts++;
        } finally { Atsuko.Gore.Steps.Add(sT_shader_cut_add, __st0); } }

        internal static void AddPiece(Renderer pr, SkinnedMeshRenderer from, Transform root, HashSet<Transform> below, Vector3 Cw, Vector3 ax, Vector3 e1, float r0, float seed)
        {
            dataVer++;
            var t = pr.transform;
            var st = StateOf(pr, 2);
            st.Mode = 2;
            st.Segs = new List<Seg>();
            foreach (var g in Segments(root))
            {
                if (st.Segs.Count >= MaxSegs || g.TA == null || g.TB == null) continue;
                st.Mask[st.Segs.Count] = below.Contains(g.Bone) ? 1f : 0f;
                st.Segs.Add(new Seg { TA = t, TB = t, LA = t.InverseTransformPoint(Fast.TPoint(g.TA, g.LA)), LB = t.InverseTransformPoint(Fast.TPoint(g.TB, g.LB)), R = g.R, Bone = null });
            }
            st.Cuts.Add(new LimbCut { T = t, C = t.InverseTransformPoint(Cw), Ax = t.InverseTransformDirection(ax), E1 = t.InverseTransformDirection(e1), R0 = r0, Seed = seed, All = false });
            if (states.TryGetValue(from, out var fs)) st.Inside = fs.Inside;
            if (fs != null)
                foreach (var h in fs.Holes)
                {
                    if (h.Bone == null || st.Holes.Count >= MaxHoles) continue;
                    st.Holes.Add(new Hole { Bone = t, A = t.InverseTransformPoint(h.PA), B = t.InverseTransformPoint(h.PB),
                                            U = t.InverseTransformDirection(h.DU), R = h.R, Stretch = h.Stretch, Seed = h.Seed, SF = h.SF, Born = h.Born, RestTry = -1, Thru = h.Thru, Exit = h.Exit, Open = h.Open });
                }
        }

        internal static void Clean(MaterialPropertyBlock p)
        {
            if (p == null) return;
            p.SetFloat(_HoleCount, 0f); p.SetFloat(_CutCount, 0f); p.SetFloat(_SkinPaint, 0f); p.SetFloat(_VoxOn, 0f);
        }

        internal static int MpbLost, OwnMade;
        static int mpbLostLogged;
        static bool OwnMaterials(Renderer r, State st)
        {
            r.GetSharedMaterials(matTmp);
            bool same = st.Own != null && st.Own.Length > 0 && matTmp.Count == st.Own.Length;
            if (same && Spt5.Same(matTmp[0], st.Own[0])) return false;
            if (same)
            {
                bool all = true;
                for (int i = 0; i < matTmp.Count && all; i++)
                {
                    var m = matTmp[i];
                    if (Spt5.Same(m, st.Own[i])) continue;
                    all = m != null && m.shader == Plugin.BodyShader && !ours.Contains(m) && m.name.EndsWith("(gore own) (Instance)");
                }
                if (all)
                {
                    var kept = matTmp.ToArray();
                    foreach (var m in kept) if (m != null && m.shader == Plugin.BodyShader) ours.Add(m);
                    FreeOwn(st, kept);
                    st.Own = kept;
                    OwnKept++;
                    return true;
                }
            }
            var mats = matTmp.ToArray();
            var own = new Material[mats.Length];
            bool any = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m != null && m.shader == Plugin.BodyShader) { own[i] = new Material(m) { name = m.name.Replace(" (gore copy)", "").Replace(" (gore own)", "").Replace(" (Instance)", "") + " (gore own)" }; ours.Add(own[i]); any = true; }
                else own[i] = m;
            }
            if (!any) { st.Own = null; return true; }
            r.sharedMaterials = own;
            FreeOwn(st, own);

            st.Own = own;
            OwnMade++;
            return true;
        }

        internal static int OwnFreed, OwnKept;
        static readonly List<Material> matTmp = new List<Material>();
        internal static bool Keeps(Material m) => m != null && ours.Contains(m);
        static readonly HashSet<Material> lent = new HashSet<Material>(Atsuko.BloodFlow.Spt5.PtrEq<Material>.I);
        internal static void Lend(Material[] mats) { if (mats != null) foreach (var m in mats) if (m != null && ours.Contains(m)) lent.Add(m); }
        static void FreeOwn(State st, Material[] keep)
        {
            if (st?.Own == null) return;
            foreach (var m in st.Own)
            {
                if (m == null || !ours.Contains(m) || lent.Contains(m)) continue;
                if (keep != null && System.Array.IndexOf(keep, m) >= 0) continue;
                ours.Remove(m);
                UnityEngine.Object.Destroy(m);
                OwnFreed++;
            }
            if (keep == null) st.Own = null;
        }

        internal static long StillSkipped;
        sealed class Snap { public Vector3 P; public Quaternion Q; public int Seen, Moved; }
        static readonly Dictionary<Transform, Snap> snaps = new Dictionary<Transform, Snap>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
        static float nextSnapClean;
        static int nextId;
        static bool MovedSince(Transform t, int since, int frame)
        {
            if (t == null) return false;
            if (!snaps.TryGetValue(t, out var s)) { snaps[t] = new Snap { P = t.position, Q = t.rotation, Seen = frame, Moved = frame }; return true; }
            if (s.Seen != frame)
            {
                s.Seen = frame;
                Vector3 p = t.position; Quaternion q = t.rotation;
                if (p != s.P || q != s.Q) { s.P = p; s.Q = q; s.Moved = frame; }
            }
            return s.Moved > since;
        }
        static readonly HashSet<Transform> boneTmp = new HashSet<Transform>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
        internal sealed class BodyBones { public readonly HashSet<Transform> Set = new HashSet<Transform>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I); public Transform[] Arr = new Transform[0]; public bool Dirty; public int Checked = -1, LastMoved = -1; }
        static readonly Dictionary<Transform, BodyBones> bodyBones = new Dictionary<Transform, BodyBones>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
        static int LastMove(Transform t, int frame)
        {
            if (t == null) return -1;
            if (!snaps.TryGetValue(t, out var s)) { snaps[t] = s = new Snap { P = t.position, Q = t.rotation, Seen = frame, Moved = frame }; return frame; }
            if (s.Seen != frame)
            {
                s.Seen = frame;
                Vector3 p = t.position; Quaternion q = t.rotation;
                if (p != s.P || q != s.Q) { s.P = p; s.Q = q; s.Moved = frame; }
            }
            return s.Moved;
        }
        static int BodyMoved(BodyBones bb, int frame)
        {
            if (bb.Checked == frame) return bb.LastMoved;
            bb.Checked = frame;
            if (bb.Dirty) { bb.Dirty = false; bb.Set.RemoveWhere(t => t == null); bb.Arr = new Transform[bb.Set.Count]; bb.Set.CopyTo(bb.Arr); }
            int last = bb.LastMoved;
            for (int i = 0; i < bb.Arr.Length; i++) { BoneChecks++; int m = LastMove(bb.Arr[i], frame); if (m > last) last = m; }
            return bb.LastMoved = last;
        }
        static double V3(Vector3 v, double k) => (v.x * 1.000003 + v.y * 3.000017 + v.z * 7.000041) * k;
        static double LocalSigOf(State st)
        {
            double sig = st.Holes.Count * 17.0 + st.Cuts.Count * 131.0 + st.Inside * 50021.0 + st.Mode * 9973.0 + (st.Segs != null ? st.Segs.Count * 1031.0 + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(st.Segs) * 0.001 : 0);
            for (int i = 0; i < st.Holes.Count; i++)
            {
                var h = st.Holes[i]; double k = i * 0.618034 + 1.0;
                sig += (V3(h.A, 1.1) + V3(h.B, 1.3) + V3(h.U, 1.7) + h.R * 2.3 + h.Stretch * 2.9 + h.Seed * 3.1 + h.W * 3.7 + V3(h.A2, 4.1) + V3(h.B2, 4.3) + V3(h.U2, 4.7)) * k
                    + (h.Bone != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(h.Bone) * 1e-3 : 0) + (h.Bone2 != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(h.Bone2) * 1e-4 : 0);
            }
            for (int i = 0; i < st.Cuts.Count; i++)
            {
                var c = st.Cuts[i]; double k = i * 0.618034 + 101.0;
                sig += (V3(c.C, 1.1) + V3(c.Ax, 1.3) + V3(c.E1, 1.7) + c.R0 * 2.3 + c.Seed * 2.9 + (c.All ? 3.1 : 0)) * k + (c.T != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(c.T) * 1e-3 : 0);
            }
            if (st.Segs != null)
                for (int k = 0; k < st.Segs.Count && k < MaxSegs; k++)
                {
                    var g = st.Segs[k]; double kk = k * 0.618034 + 211.0;
                    sig += (V3(g.LA, 1.1) + V3(g.LB, 1.3) + g.R * 2.3 + st.Mask[k] * 2.9) * kk;
                }
            return sig;
        }
        static void CollectBones(State st, Renderer r)
        {
            boneTmp.Clear();
            foreach (var h in st.Holes) { if (h.Bone != null) boneTmp.Add(h.Bone); if (h.Bone2 != null && h.W > 0f) boneTmp.Add(h.Bone2); }
            foreach (var c in st.Cuts) if (c.T != null) boneTmp.Add(c.T);
            if (st.Cuts.Count > 0 && st.Segs != null) foreach (var g in st.Segs) { if (g.TA != null) boneTmp.Add(g.TA); if (g.TB != null) boneTmp.Add(g.TB); }
            st.Bones = new Transform[boneTmp.Count]; boneTmp.CopyTo(st.Bones);
            if (st.BB == null)
            {
                Transform root = null;
                try { var pl = r.GetComponentInParent<EFT.Player>(); root = pl != null ? ((Component)pl).transform : r.transform.root; } catch { root = r.transform.root; }
                if (!bodyBones.TryGetValue(root, out st.BB)) bodyBones[root] = st.BB = new BodyBones();
                st.Root = root;
            }
            foreach (var t in st.Bones) if (st.BB.Set.Add(t)) st.BB.Dirty = true;
        }
        internal static int BoneChecks, FastSkipped, SigsWorked;
        static int dataVer;
        internal static void Changed() { dataVer++; }
        static double Sig4(Vector4 v, int k) => (v.x * 1.000003 + v.y * 3.000017 + v.z * 7.000041 + v.w * 13.000077) * (k * 0.618034 + 1.0);
        static readonly System.Diagnostics.Stopwatch lateWatch = new System.Diagnostics.Stopwatch(); internal static int Deferred;
        internal static void Late()
        {
            if (states.Count == 0 || Paused) return;
            int frame = Time.frameCount;
            lateWatch.Restart();
            if (Time.unscaledTime >= nextSnapClean)
            {
                nextSnapClean = Time.unscaledTime + 10f;
                List<Transform> dead = null;
                foreach (var k in snaps.Keys) if (k == null) (dead ?? (dead = new List<Transform>())).Add(k);
                if (dead != null) foreach (var k in dead) snaps.Remove(k);
                List<Transform> deadB = null;
                foreach (var k in bodyBones.Keys) if (k == null) (deadB ?? (deadB = new List<Transform>())).Add(k);
                if (deadB != null) foreach (var k in deadB) bodyBones.Remove(k);
            }
            List<Renderer> gone = null;
            foreach (var kv in states)
            {
                var r = kv.Key; var st = kv.Value;
                if (r == null) { (gone ?? (gone = new List<Renderer>())).Add(r); continue; }
                if (!r.isVisible) continue;
                if (st.Id == 0) st.Id = ++nextId;
                if (st.Computed >= 0 && frame - st.Computed > 1 && lateWatch.Elapsed.TotalMilliseconds > 2.5 && st.Waited < 8) { st.Waited++; Deferred++; continue; }
                st.Waited = 0;
                bool checkBlock = st.Computed < 0 || (frame + st.Id) % 20 == 0;
                double local;
                if (st.SeenVer != dataVer || checkBlock) { local = LocalSigOf(st); st.SeenVer = dataVer; SigsWorked++; }
                else local = st.LocalSig;
                if (local != st.LocalSig || st.BB == null) CollectBones(st, r);
                bool moved = false;
                moved = BodyMoved(st.BB, frame) > st.Computed;
                if (!moved && !checkBlock && local == st.LocalSig) { FastSkipped++; StillSkipped++; continue; }
                bool fresh = OwnMaterials(r, st);
                r.GetPropertyBlock(Mpb);
                if (st.LastHoles > 0 && Mpb.GetFloat(_HoleCount) < 0.5f)
                {
                    MpbLost++;
                    if (mpbLostLogged < 6) { mpbLostLogged++; Plugin.Log.LogWarning($"[Gore] shader holes: the property block on {r.name} was replaced since last frame ({st.LastHoles} holes gone from it); holes now also go into its own material"); }
                }
                int n = 0;
                bool paint = SkinPaint.On;
                bool vox = paint && Voxels.On && st.Mode == 1;
                int first = vox ? Mathf.Max(0, st.Holes.Count - MaxHoles) : 0;
                for (int hi = 0; hi < st.Holes.Count; hi++)
                {
                    var h0 = st.Holes[hi];
                    if (h0.Bone == null) continue;
                    bool arr = hi >= first && n < MaxHoles;
                    bool conv = paint && h0.RestTry == 0 && h0.Tag == 0 && st.Mode == 1 && st.RestOk > 0;
                    bool carve = vox && h0.Tag == 0 && h0.RestTry > 0 && h0.R > h0.VoxR * 1.02f + 0.0005f;
                    if (!arr && !conv && !carve) continue;
                    var h = h0;
                    Vector3 a = h.PA, b = h.PB;
                    Vector3 u = h.DU;
                    if (arr) { A[n] = new Vector4(a.x, a.y, a.z, h.R); B[n] = new Vector4(b.x, b.y, b.z, h.Stretch); C[n] = new Vector4(u.x, u.y, u.z, h.Seed); }
                    if (paint)
                    {
                        if (h.RestTry == 0 && h.Tag == 0 && st.Mode == 1 && st.RestOk > 0 && r is SkinnedMeshRenderer smr)
                        {
                            if (SkinPaint.Convert(smr, h.Bone, a, b, u, Vector3.Lerp(a, b, h.SF), out var ra, out var rb, out var ru, out var rd, out float sc))
                            { h.RA = ra; h.RB = rb; h.RU = ru; h.RD = rd; h.RS = sc; h.RestTry = 1; }
                            else h.RestTry = -1;
                            st.Holes[hi] = h;
                            dataVer++;
                        }
                        if (vox && h.Tag == 0 && h.RestTry > 0 && h.R > h.VoxR * 1.02f + 0.0005f && h.RS > 1e-4f)
                        {
                            if (Voxels.Carve(st.Root, h.RA, h.RB, h.RU, h.R / h.RS, h.Stretch, h.Born, !h.Open)) { h.VoxR = h.R; st.Holes[hi] = h; dataVer++; }
                            else { h.VoxR = h.R * 10f; st.Holes[hi] = h; }
                        }
                        if (!arr) continue;
                        float born = h.Born > 0f ? h.Born : Time.time - 60f;
                        if (h.RestTry > 0) { RA[n] = new Vector4(h.RA.x, h.RA.y, h.RA.z, h.RS); RB[n] = new Vector4(h.RB.x, h.RB.y, h.RB.z, born); RU[n] = new Vector4(h.RU.x, h.RU.y, h.RU.z, h.SF); RD[n] = new Vector4(h.RD.x, h.RD.y, h.RD.z, (h.Thru ? 0.25f : 0f) + (h.Exit ? 1f : 0f) + (h.Open ? 2f : 0f)); }
                        else { RA[n] = Vector4.zero; RB[n] = new Vector4(0f, 0f, 0f, born); RU[n] = new Vector4(0f, 0f, 0f, h.SF); RD[n] = new Vector4(0f, -1f, 0f, (h.Thru ? 0.25f : 0f) + (h.Exit ? 1f : 0f) + (h.Open ? 2f : 0f)); }
                    }
                    n++;
                }
                int nc = 0, ns = 0;
                if (st.Cuts.Count > 0 && st.Segs != null)
                {
                    foreach (var c in st.Cuts)
                    {
                        if (nc >= MaxCuts) break;
                        if (c.T == null) { CP[nc] = Vector4.zero; CX[nc] = new Vector4(0, 1, 0, 0); CE[nc] = new Vector4(1, 0, 0, 0); nc++; continue; }
                        Vector3 p = Fast.TPoint(c.T, c.C), x = Fast.TDir(c.T, c.Ax).normalized, e = Fast.TDir(c.T, c.E1).normalized;
                        CP[nc] = new Vector4(p.x, p.y, p.z, c.R0); CX[nc] = new Vector4(x.x, x.y, x.z, c.Seed); CE[nc] = new Vector4(e.x, e.y, e.z, c.All ? 1f : 0f); nc++;
                    }
                    for (int k = 0; k < st.Segs.Count && ns < MaxSegs; k++)
                    {
                        var g = st.Segs[k];
                        if (g.TA == null || g.TB == null) { SA[ns] = new Vector4(0, -999f, 0, 0.001f); SB[ns] = new Vector4(0, -999f, 0, 0f); ns++; continue; }
                        Vector3 a = Fast.TPoint(g.TA, g.LA), b = Fast.TPoint(g.TB, g.LB);
                        SA[ns] = new Vector4(a.x, a.y, a.z, g.R); SB[ns] = new Vector4(b.x, b.y, b.z, st.Mask[k]); ns++;
                    }
                }
                int inside = Plugin.InsidePaint != null && Plugin.InsidePaint.Value ? st.Inside : 0;
                bool voxBound = vox && Voxels.Has(st.Root);
                float solid = VoxBody.Shows(st.Root) && !SkinMesh(r) ? 1f : 0f;
                double sig = solid * 61511.0 + inside * 50021.0 + n * 7.0 + nc * 131.0 + ns * 1031.0 + st.Mode * 9973.0 + (paint ? 77777.0 : 0.0) + (voxBound ? 33333.0 : 0.0);
                if (paint) for (int i = 0; i < n; i++) sig += Sig4(RA[i], 401 + i) + Sig4(RB[i], 451 + i) + Sig4(RU[i], 501 + i);
                for (int i = 0; i < n; i++) sig += Sig4(A[i], i * 3 + 1) + Sig4(B[i], i * 3 + 2) + Sig4(C[i], i * 3 + 3);
                for (int i = 0; i < nc; i++) sig += Sig4(CP[i], 101 + i) + Sig4(CX[i], 131 + i) + Sig4(CE[i], 161 + i);
                for (int i = 0; i < ns; i++) sig += Sig4(SA[i], 211 + i) + Sig4(SB[i], 271 + i);
                bool blockOurs = Mathf.Approximately(Mpb.GetFloat(_HoleCount), n) && Mathf.Approximately(Mpb.GetFloat(_CutCount), nc);
                st.Computed = frame; st.LocalSig = local; anyComputed = frame;
                st.WN = n; for (int i = 0; i < n; i++) { st.WA[i] = A[i]; st.WB[i] = B[i]; st.WC[i] = C[i]; }
                if (!fresh && blockOurs && sig == st.Sig) { StillSkipped++; continue; }
                st.Sig = sig;
                var iA = A.U(0); var iB = B.U(1); var iC = C.U(2);
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector4> iRA = null, iRB = null, iRU = null, iRD = null;
                if (paint) { iRA = RA.U(8); iRB = RB.U(9); iRU = RU.U(10); iRD = RD.U(11); }
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector4> iCP = null, iCX = null, iCE = null, iSA = null, iSB = null;
                if (nc > 0) { iCP = CP.U(3); iCX = CX.U(4); iCE = CE.U(5); iSA = SA.U(6); iSB = SB.U(7); }
                Mpb.SetVectorArray(_HoleA, iA);
                Mpb.SetVectorArray(_HoleB, iB);
                Mpb.SetVectorArray(_HoleC, iC);
                Mpb.SetFloat(_HoleCount, n);
                if (nc > 0) { Mpb.SetVectorArray(_CutP, iCP); Mpb.SetVectorArray(_CutX, iCX); Mpb.SetVectorArray(_CutE, iCE); Mpb.SetVectorArray(_SegA, iSA); Mpb.SetVectorArray(_SegB, iSB); }
                Mpb.SetFloat(_CutCount, nc);
                Mpb.SetFloat(_SegCount, ns);
                Mpb.SetFloat(_CutMode, st.Mode);
                Mpb.SetFloat(_SkinPaint, paint ? 1f : 0f);
                Mpb.SetFloat(_BGSolid, solid);
                Mpb.SetFloat(_BGSkinMesh, SkinMesh(r) ? 1f : 0f);
                if (paint) { Mpb.SetVectorArray(_RHoleA, iRA); Mpb.SetVectorArray(_RHoleB, iRB); Mpb.SetVectorArray(_RHoleU, iRU); Mpb.SetVectorArray(_RHoleD, iRD); }
                RenderTexture vrt = null; Vector4 vmin = Vector4.zero, vinv = Vector4.zero;
                bool vb = voxBound && Voxels.Bind(st.Root, out vrt, out vmin, out vinv);
                if (vb) { Mpb.SetTexture(_VoxTex, vrt); Mpb.SetVector(_VoxMin, vmin); Mpb.SetVector(_VoxInv, vinv); }
                Mpb.SetFloat(_VoxOn, vb ? 1f : 0f);
                r.SetPropertyBlock(Mpb);
                BodyFreeze.BlockChanged(r);
                if (Layered.On) Layered.Push(r, Mpb, n, st.Mode, st.RestOk);
                st.LastHoles = n;
                if (st.Own != null)
                    foreach (var m in st.Own)
                    {
                        if (m == null || m.shader != Plugin.BodyShader) continue;
                        m.SetFloat(_GoreCull, inside > 0 ? 0f : 2f); m.SetFloat(_GoreInside, inside);
                        m.SetVectorArray(_HoleA, iA); m.SetVectorArray(_HoleB, iB); m.SetVectorArray(_HoleC, iC); m.SetFloat(_HoleCount, n);
                        if (nc > 0) { m.SetVectorArray(_CutP, iCP); m.SetVectorArray(_CutX, iCX); m.SetVectorArray(_CutE, iCE); m.SetVectorArray(_SegA, iSA); m.SetVectorArray(_SegB, iSB); }
                        m.SetFloat(_CutCount, nc); m.SetFloat(_SegCount, ns); m.SetFloat(_CutMode, st.Mode);
                        m.SetFloat(_SkinPaint, paint ? 1f : 0f);
                        m.SetFloat(_BGSolid, solid);
                        m.SetFloat(_BGSkinMesh, SkinMesh(r) ? 1f : 0f);
                        if (paint) { m.SetVectorArray(_RHoleA, iRA); m.SetVectorArray(_RHoleB, iRB); m.SetVectorArray(_RHoleU, iRU); m.SetVectorArray(_RHoleD, iRD); }
                        if (vb) { m.SetTexture(_VoxTex, vrt); m.SetVector(_VoxMin, vmin); m.SetVector(_VoxInv, vinv); }
                        m.SetFloat(_VoxOn, vb ? 1f : 0f);
                    }
            }
            Layered.Prune();
            if (gone != null) foreach (var r in gone) { if (states.TryGetValue(r, out var gst)) FreeOwn(gst, null); states.Remove(r); original.Remove(r); }
            if (bodySegs.Count > 64)
            {
                var dead = new List<Transform>();
                foreach (var kv in bodySegs) if (kv.Key == null) dead.Add(kv.Key);
                foreach (var d in dead) bodySegs.Remove(d);
            }
        }
    }
}
