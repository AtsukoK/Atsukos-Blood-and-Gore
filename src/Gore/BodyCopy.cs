using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.1.11 PROTOTYPE (2026-12-13): holes by shader instead of mesh cuts. The 1.1.10 census showed 98 % of cut tries land on one game
    // shader, "p0/Reflective/Bumped Specular SMap_Decal". Atsuko/Gore/BodyCopy SMap_Decal is an exact copy of its deferred pass (made from
    // the compiled game shader) that can also leave things out (world space, set per renderer every frame in Late):
    //  - holes: capsules (_HoleA/_HoleB/_HoleC), held by the nearest bone
    //  - 1.1.14 limb cuts: a ragged line across a limb; what lies past it AND belongs to the limb is not drawn. "Belongs" is decided per
    //    pixel by the body's bone segments (_SegA/_SegB, distance over the segment's thickness, so an arm lying on the chest does not take
    //    the chest with it): the nearest one carries a bit per cut. A head (or what a neck cut takes) goes whole by its segments.
    //    The falling piece is a frozen bake of the same renderer that keeps only the limb side (_CutMode 2).
    // "Test: own body shader (look check)": every body's materials with that shader are swapped to copies (same textures and values).
    // "Test: shader holes instead of cuts": cuts on swapped renderers become shader holes / shader limb cuts.
    internal static class BodyCopy
    {
        const string GameShader = "p0/Reflective/Bumped Specular SMap_Decal";
        const int MaxHoles = 32, MaxSegs = 32, MaxCuts = 6;

        struct Hole
        {
            public Transform Bone; public Vector3 A, B, U; public float R, Stretch, Seed;   // 1.1.12: U (bone space), stretch, seed
            // 1.2.64 (user: clothes slid back over the holes on ragdolls): near a joint the hole is also held on the bone across it
            // (Bone2, its own A2/B2/U2) and drawn between the two by W (0..0.5), as the skin there is weighted
            public Transform Bone2; public Vector3 A2, B2, U2; public float W;
            bool Two => W > 0f && Bone2 != null;
            public Vector3 PA => Two ? Vector3.Lerp(Bone.TransformPoint(A), Bone2.TransformPoint(A2), W) : Bone.TransformPoint(A);
            public Vector3 PB => Two ? Vector3.Lerp(Bone.TransformPoint(B), Bone2.TransformPoint(B2), W) : Bone.TransformPoint(B);
            public Vector3 DU => Two ? Vector3.Lerp(Bone.TransformDirection(U), Bone2.TransformDirection(U2), W) : Bone.TransformDirection(U);
            public static Hole At(Transform b1, Transform b2, float w, Vector3 a, Vector3 b, Vector3 u)
            {
                var h = new Hole { Bone = b1, A = b1.InverseTransformPoint(a), B = b1.InverseTransformPoint(b), U = b1.InverseTransformDirection(u) };
                if (b2 != null && w > 0f) { h.Bone2 = b2; h.W = w; h.A2 = b2.InverseTransformPoint(a); h.B2 = b2.InverseTransformPoint(b); h.U2 = b2.InverseTransformDirection(u); }
                return h;
            }
        }
        // 1.1.14: a bone segment, its ends held on transforms (a body: the bones; a piece: the piece itself)
        sealed class Seg { public Transform TA, TB; public Vector3 LA, LB; public float R; public Transform Bone; }
        sealed class LimbCut { public Transform T; public Vector3 C, Ax, E1; public float R0, Seed; public bool All; }
        sealed class State
        {
            public readonly List<Hole> Holes = new List<Hole>();
            public readonly List<LimbCut> Cuts = new List<LimbCut>();
            public List<Seg> Segs;
            public readonly float[] Mask = new float[MaxSegs];
            public int Inside;  // 1.2.91.19: its inside faces drawn: 1 flesh near the holes, 2 flesh everywhere
            public int Mode;   // 1 the body (limb side left out), 2 a falling piece (only the limb side drawn)
            public Material[] Own;   // 1.1.21: this renderer's own material instances (the holes are written into them too)
            public int LastHoles = -1;
            public double Sig = double.NaN;   // 1.2.91.14: what was written last (a still body is not written again)
            // 1.2.91.35 (user's 53 blown bodies: this late update 3.5 ms and the hole field 7 ms a frame, every hole's world place
            // worked out again each frame): the bones the holes / cuts hang on, checked once a frame; nothing moved and the hole data
            // the same: nothing is worked out. The world values last written are kept for the hole field (PushField).
            public Transform[] Bones = new Transform[0];
            public double LocalSig = double.NaN;
            public int Computed = -1, Id, SeenVer = -1;
            public BodyBones BB;   // 1.2.91.39: the bones of its whole body, checked once a frame for all its renderers
            public readonly Vector4[] WA = new Vector4[MaxHoles], WB = new Vector4[MaxHoles], WC = new Vector4[MaxHoles];
            public int WN;
        }

        static readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
        static readonly HashSet<Material> ours = new HashSet<Material>();
        static readonly Dictionary<Renderer, Material[]> original = new Dictionary<Renderer, Material[]>();
        static readonly Dictionary<Renderer, State> states = new Dictionary<Renderer, State>();
        static readonly Dictionary<Transform, List<Seg>> bodySegs = new Dictionary<Transform, List<Seg>>();
        static readonly Vector4[] A = new Vector4[MaxHoles], B = new Vector4[MaxHoles], C = new Vector4[MaxHoles];
        static readonly Vector4[] SA = new Vector4[MaxSegs], SB = new Vector4[MaxSegs], CP = new Vector4[MaxCuts], CX = new Vector4[MaxCuts], CE = new Vector4[MaxCuts];
        static MaterialPropertyBlock mpb;
        static float nextScan;
        static readonly HashSet<int> swept = new HashSet<int>();   // 1.1.13: bodies the look check has gone over
        static readonly int _DecalsTex = Shader.PropertyToID("_DecalsTex"), _DecalPower = Shader.PropertyToID("_DecalPower"),
            _HoleA = Shader.PropertyToID("_HoleA"), _HoleB = Shader.PropertyToID("_HoleB"), _HoleC = Shader.PropertyToID("_HoleC"), _HoleCount = Shader.PropertyToID("_HoleCount"),
            _SegA = Shader.PropertyToID("_SegA"), _SegB = Shader.PropertyToID("_SegB"), _SegCount = Shader.PropertyToID("_SegCount"),
            _CutP = Shader.PropertyToID("_CutP"), _CutX = Shader.PropertyToID("_CutX"), _CutE = Shader.PropertyToID("_CutE"),
            _CutCount = Shader.PropertyToID("_CutCount"), _CutMode = Shader.PropertyToID("_CutMode"),
            _GoreCull = Shader.PropertyToID("_GoreCull"), _GoreInside = Shader.PropertyToID("_GoreInside");
        internal static int Swapped => original.Count;
        internal static List<Renderer> SwappedRenderers() { var l = new List<Renderer>(); foreach (var r in original.Keys) if (r != null) l.Add(r); return l; }   // 1.2.91.35 performance check
        internal static int HoleCount, SwappedOnHit, LimbCuts, MergedHoles, AbsorbedHoles;

        // 1.1.12: the shader holes switch alone is enough (the look check only for comparing the look: holes off, look check on/off)
        static bool Wanted => Plugin.BodyShader != null && (Plugin.BodyCopyTest != null && Plugin.BodyCopyTest.Value || Plugin.ShaderHoles != null && Plugin.ShaderHoles.Value || forcedAny);
        internal static bool HolesOn => Plugin.BodyShader != null && Plugin.ShaderHoles != null && Plugin.ShaderHoles.Value;
        // 1.2.91.11 (user: "Exit wounds always cut a hole should be a shader hole anyway"): the exit hole asks for a shader hole even
        // with "Test: shader holes instead of cuts" off; once one is made, holed renderers are kept on our shader and the wound paint
        // is kept out of the holes, as with the switch on
        static bool forcedAny;
        static bool Active => HolesOn || Plugin.BodyShader != null && forcedAny;

        // 1.2.85 performance check: every swapped renderer on its game materials for a moment (paused meanwhile), then exactly back
        internal static bool Paused;
        // 1.2.91.13: the body blood paint stays (it lives in our materials' _DecalsTex): the game material gets a short-lived instance
        // with the same blood layer, so this step measures only the hole shader, not the paint as well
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
            if (!Wanted) { if (original.Count > 0) RestoreAll(); return; }
            KeepSwapped();
            // 1.1.13 (log: the 2 s sweep over every body cost 2.6-4 ms, and bodies are only known from their first hit, so every first
            // hit was still a mesh cut): shader holes swap the renderer the moment it is cut (TryHole). The sweep is only for the look
            // check, and looks at each body once, one body a frame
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

        // 1.1.20 (user: clothes no longer become see-through although the log says "shader hole"): something (the game on death,
        // Fika, another mod) can give a holed renderer its own materials back after the hit; the holes then draw nowhere until the
        // next hit re-swaps it. Every 0.25 s each renderer with holes or cuts is checked and swapped back; the first few are logged
        // with what had replaced our copy, so the culprit shows in the log.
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
                Plugin.Log.LogInfo($"[Gore] shader holes check: {keepTmp.Count} renderers with holes, {sw} still on our shader, {en} enabled, {vis} visible; swapped back {ReSwapped} in all; own materials {OwnMade} (freed {OwnFreed}, kept {OwnKept}), insides freed with their objects {OwnedMesh.Freed}, property blocks found replaced {MpbLost}; writes skipped on still bodies {StillSkipped} (not worked out at all {FastSkipped}, bone checks {BoneChecks}, hole field reused {FieldReused})");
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

        // 1.1.21: a falling piece (not in original) drawn by our shader is fine as it is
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
                if (m == null || m.shader == null || m.shader.name != GameShader) continue;
                if (!copies.TryGetValue(m, out var c) || c == null)
                {
                    c = new Material(Plugin.BodyShader) { name = m.name + " (gore copy)" };
                    c.CopyPropertiesFromMaterial(m);
                    c.renderQueue = m.renderQueue;
                    copies[m] = c; ours.Add(c);
                }
                if (now == null) now = (Material[])mats.Clone();
                now[i] = c;
            }
            if (now == null) return false;
            original[r] = mats;
            r.sharedMaterials = now;
            return true;
        }

        // 1.1.14: would every material of it be our copy (the game's body shader, or ours already)? Such a renderer is holed / cut by
        // the shader, so it needs no mesh copy made ahead
        internal static bool WouldSwap(Renderer r)
        {
            if (r == null || Plugin.BodyShader == null) return false;
            var mats = r.sharedMaterials; if (mats.Length == 0) return false;
            foreach (var m in mats) if (m == null || m.shader == null || m.shader != Plugin.BodyShader && m.shader.name != GameShader) return false;
            return true;
        }

        // every material of it is our copy (a renderer with one game material left would keep drawing that part whole)
        static bool AllOurs(Renderer r)
        {
            foreach (var m in r.sharedMaterials) if (m == null || m.shader != Plugin.BodyShader) return false;
            return true;
        }

        static void RestoreAll()
        {
            int n = 0, kept = 0;
            var done = new List<Renderer>();
            foreach (var kv in original)
            {
                var r = kv.Key;
                if (r == null) { done.Add(r); continue; }
                // 1.1.14: what has holes or cuts stays drawn by the copy (switching the look check off must not bring a cut limb back)
                if (states.TryGetValue(r, out var st) && (st.Holes.Count > 0 || st.Cuts.Count > 0 || st.Inside > 0)) { kept++; continue; }
                var cur = r.sharedMaterials;
                var back = (Material[])kv.Value.Clone();
                for (int i = 0; i < back.Length && i < cur.Length; i++)
                {
                    // blood paint made its own instance of our copy meanwhile: give the original an instance with that blood layer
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

        static bool EnsureSwapped(Renderer r)
        {
            if (IsSwapped(r)) return true;
            original.Remove(r);
            if (!Swap(r)) return false;
            SwappedOnHit++;
            return true;
        }

        // 1.2.91.19 (user: a widely opened body looks transparent in places): draw this skin's / garment's inside faces as flesh, in the
        // same pass (no second skinned mesh; holes and limb cuts count for them too). false = not on our shader, the caller's old way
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

        internal static int HolesOf(Renderer r) => r != null && states.TryGetValue(r, out var st) ? st.Holes.Count : 0;

        // instead of a mesh cut: a capsule from just outside the surface (at + n * outside) to a little under it
        internal static bool LastMade;   // 1.2.91.11: the last TryHole made / grew a hole (false: out of reach, nothing drawn)
        internal static bool TryHole(SkinnedMeshRenderer s, Vector3 at, Vector3 n, float r, float outside, bool opening = false, bool force = false)
        {
            dataVer++;
            LastMade = false;
            if (s == null || !(HolesOn || force && Plugin.BodyShader != null)) return false;
            // 1.1.13: swapped right now if it is not yet (or the game gave it a material of its own again)
            if (!EnsureSwapped(s)) return false;   // not the copied shader: the mesh cut as before
            if (force) forcedAny = true;
            // 1.1.12: a mesh the hole does not reach (the head on a chest hit came in by its box) gets nothing (and no mesh cut either)
            float reachR = Mathf.Min(r * 1.25f + 0.02f, 0.1f);   // 1.2.88: a big opening on the chest no longer reaches the head / trousers
            if (s.bounds.SqrDistance(at) > reachR * reachR && s.bounds.SqrDistance(at - n * 0.03f) > reachR * reachR) return true;
            Transform bone = null; float best = float.MaxValue;
            var bones = s.bones;
            if (bones != null) foreach (var t in bones) { if (t == null) continue; float d = (t.position - at).sqrMagnitude; if (d < best) { best = d; bone = t; } }
            if (bone == null) bone = s.rootBone != null ? s.rootBone : s.transform;
            // 1.2.64: the bone the skin there follows (nearest bone segment, not nearest joint) + the one across a joint
            var pl = s.GetComponentInParent<EFT.Player>();
            Transform bone2 = null; float w2 = 0f;
            if (pl != null && Anchor(((Component)pl).transform, at, out var ab1, out bone2, out w2)) bone = ab1;
            var list = StateOf(s).Holes;
            // 1.2.88: flat bottom (the shader's hole stops there): as deep as a shot hole's round end used to reach (r * 1.8, so an inner
            // shirt layer under a jacket is opened too), but at most 8 cm: only the near side opens, never the back of the body
            // 1.2.91 (user: the big chest hole cut the sleeve of the arm beside / over the chest, see-through): a chest / belly opening
            // reaches at most 4 cm out of the body (the clothes on it), not 12 cm (an arm lying there); bulky gear keeps its reach
            if (opening && outside < 0.15f) outside = Mathf.Min(outside, 0.04f);
            Vector3 a = at + n * outside, b = at - n * Mathf.Clamp(r * 1.8f, 0.03f, 0.08f);
            // 1.2.91.18 (user: cloth left inside an opening's ring): the same hit gives every layer (jacket, shirt, skin, LODs) the same
            // outline, and an opening is nearly round and a bit bigger than its painted ring, so its cloth really goes
            var shape = ShapeOf(pl != null ? ((Component)pl).transform : bone, bone, at, n, opening);
            if (opening) Prune(list, at, n, r);
            // 1.2.91.18: before the "full" check (a full list grew the nearest hole even when the shot lay inside an opening)
            if (Absorb(list, at, n, r, opening, a, b, bone, bone2, w2, shape)) { LastMade = true; Touched(s); return true; }
            if (list.Count >= MaxHoles && opening)
            {
                // full, and a real opening: it takes the place of the smallest plain hole
                int k = -1; float kr = float.MaxValue;
                for (int i = 0; i < list.Count; i++) { float q = list[i].Bone == null ? -1f : list[i].R; if (q < kr) { kr = q; k = i; } }
                if (k >= 0) list.RemoveAt(k);
            }
            if (list.Count >= MaxHoles)
            {
                FullMissed++;
                // full: the nearest hole grows a little instead
                int k = 0; float kd = float.MaxValue;
                for (int i = 0; i < list.Count; i++) { if (list[i].Bone == null) continue; float d = (list[i].PB - at).sqrMagnitude; if (d < kd) { kd = d; k = i; } }
                if (kd > 0.05f * 0.05f + h2(list[k].R)) return true;   // 1.2.91.18: nothing near to grow: no hole here, and not reported as one
                var h = list[k]; h.R = Mathf.Min(h.R * 1.15f, Cap(opening)); list[k] = h;
                LastMade = true;
                Touched(s);
                return true;
            }
            // 1.1.12: an oval turn and length, and its own edge pattern (1.2.91.18: shared by the layers of one hit, ShapeOf)
            Vector3 side = shape.Side;
            float R = opening ? r * OpenGrow : r, stretch = shape.Stretch;
            // 1.1.15 (user: a hit between two holes should join them into one outline): a hit near holes already there stretches its
            // oval toward them (and grows if it must) until it reaches well into each; the shader clips the union, so the outlines merge
            Vector3 shift = Merge(list, at, n, r, ref R, ref stretch, ref side, opening);
            a += shift; b += shift;
            var nh = Hole.At(bone, bone2, w2, a, b, side.normalized);
            nh.R = R; nh.Stretch = stretch; nh.Seed = shape.Seed;
            list.Add(nh);
            HoleCount++;
            LastMade = true;
            Touched(s);
            return true;
        }

        static float h2(float r) => r * r;
        internal static int FullMissed;
        const float OpenGrow = 1.12f;

        // 1.2.91.18: one hit's outline, the same for every layer it goes through and for the LODs cut some frames later
        struct Shape { public Transform Root, Bone; public Vector3 LP, LN, LSide; public float Stretch, Seed, At; public bool Opening; public Vector3 Side => Bone.TransformDirection(LSide).normalized; }
        static readonly List<Shape> shapes = new List<Shape>();
        static Shape ShapeOf(Transform root, Transform bone, Vector3 at, Vector3 n, bool opening)
        {
            float now = Time.time;
            for (int i = shapes.Count - 1; i >= 0; i--)
            {
                var q = shapes[i];
                if (q.Bone == null || now - q.At > 60f) { shapes.RemoveAt(i); continue; }
                if (q.Root != root || q.Opening != opening) continue;
                // openings are cut again as they grow: their outline stays for as long as it is kept; plain holes only within the same hit
                float lim = opening ? 0.02f : 0.012f;
                if (!opening && now - q.At > 1.5f) continue;
                if ((q.Bone.TransformPoint(q.LP) - at).sqrMagnitude < lim * lim && Vector3.Dot(q.Bone.TransformDirection(q.LN), n) > 0.8f) return q;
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

        // 1.2.91.18: plain holes lying wholly inside a new opening go (they only used up places)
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

        // ---- 1.2.91.18: the holes as they are drawn, for the decal shaders (BloodCommon.cginc bfHoleField) ----
        // Wound paint and the torn rims used to know the openings only as circles; the real holes are ovals with a torn edge, so cloth
        // between the two was left clean (a round clean disc, or cloth standing inside a ring). Now they get the same holes and the same
        // edge noise. The nearest 40 near the camera; the same hole on several layers once.
        internal const int FieldSlots = 40;
        static readonly Vector4[] FA = new Vector4[FieldSlots], FB = new Vector4[FieldSlots], FC = new Vector4[FieldSlots];
        static readonly List<(float d, Vector4 a, Vector4 b, Vector4 c)> field = new List<(float, Vector4, Vector4, Vector4)>();
        static readonly int _BFHoleA = Shader.PropertyToID("_BFHoleA"), _BFHoleB = Shader.PropertyToID("_BFHoleB"), _BFHoleC = Shader.PropertyToID("_BFHoleC"),
            _BFHoleCount = Shader.PropertyToID("_BFHoleCount"), _BFHolePaint = Shader.PropertyToID("_BFHolePaint");
        static int lastField = -1, fieldN;
        internal static int FieldCount => fieldN;
        static readonly Dictionary<(float, int, int, int), int> fieldIdx = new Dictionary<(float, int, int, int), int>();
        // 1.2.91.39: the field is built again only when a body's holes were worked out this frame, a hole was made, or the camera moved
        // 25 cm / turned 5 degrees (which renderers are seen and which are nearest); else last frame's stays set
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
                // 1.2.91.35: the world values Late wrote last (no engine calls), and the same hit's layers found by a 6 cm cell instead
                // of against every hole so far (that was hole count squared: 7 ms a frame with 53 blown bodies)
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
            Shader.SetGlobalVectorArray(_BFHoleA, FA);
            Shader.SetGlobalVectorArray(_BFHoleB, FB);
            Shader.SetGlobalVectorArray(_BFHoleC, FC);
            Shader.SetGlobalFloat(_BFHoleCount, n);
            Shader.SetGlobalFloat(_BFHolePaint, Plugin.PaintOutOfShaderHoles != null && Plugin.PaintOutOfShaderHoles.Value ? 1f : 0f);
            lastField = n;
        }

        // is there a drawn hole in the middle of this opening (outward normal n, radius r)? (only the ones pushed this frame)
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

        // 1.2.91 (user clip: the solid meat showed only with debug colours on): the meat is drawn only round its own wound tunnels; the
        // skin's shader holes were not among them, so a hole showed the meat thrown away (hollow). The body's holes are tunnels too now.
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

        // how far the oval (R, stretch along u, as the shader draws it) reaches in direction dir (in the plane across n)
        static float Reach(float R, float s, Vector3 u, Vector3 v, Vector3 dir)
        {
            float c = Vector3.Dot(dir, u), sn = Vector3.Dot(dir, v);
            return R / Mathf.Sqrt(c * c / s + sn * sn * s);
        }

        // 1.2.66 (user: the coat covered a band round a big chest opening): plain bullet holes stay at most 12 cm across the middle; the
        // opening of a chest / belly wound (its skin cut widens to 20 cm as it is carved) may reach 22 cm, and grows in one step
        static float Cap(bool opening) => opening ? 0.22f : 0.12f;

        static bool Absorb(List<Hole> list, Vector3 at, Vector3 n, float r, bool opening, Vector3 a, Vector3 b, Transform bone, Transform bone2, float w2, Shape shape)
        {
            // 1.1.17: its own switch (1.1.16 turned it off together with the joining)
            if (Plugin.GrowShaderHoles != null && !Plugin.GrowShaderHoles.Value) return false;
            int k = -1; float kIn = 0f; Vector3 kDir = Vector3.zero; float kDist = 0f, kReach = 0f;
            for (int i = 0; i < list.Count; i++)
            {
                var h = list[i];
                if (h.Bone == null) continue;
                Vector3 ha = h.PA, hb = h.PB, ab = hb - ha;
                if (ab.sqrMagnitude < 1e-8f || Vector3.Dot(ab.normalized, n) > -0.5f) continue;   // shot from quite another side: its own hole
                float t = Mathf.Clamp01(Vector3.Dot(at - ha, ab) / ab.sqrMagnitude);
                Vector3 off = Vector3.ProjectOnPlane(at - (ha + ab * t), n);
                float dist = off.magnitude;
                Vector3 w = ab.normalized, u = h.DU; u = (u - w * Vector3.Dot(u, w)).normalized; Vector3 v = Vector3.Cross(w, u);
                Vector3 dir = dist > 1e-5f ? off / dist : u;
                float reach = Reach(h.R, Mathf.Max(h.Stretch, 1f), u, v, dir);
                float inside = dist / Mathf.Max(reach, 1e-4f);   // 0 = middle, 1 = on the edge
                if (inside < 0.7f && (k < 0 || inside < kIn)) { k = i; kIn = inside; kDir = dir; kDist = dist; kReach = reach; }
            }
            if (k < 0) return false;
            var hk = list[k];
            // 1.2.91.18: an opening over a smaller hole (often a long oval, its middle elsewhere) takes its place, round and centred
            if (opening && hk.R < r * OpenGrow)
            {
                var nh = Hole.At(bone, bone2, w2, a, b, shape.Side);
                nh.R = r * OpenGrow; nh.Stretch = shape.Stretch; nh.Seed = shape.Seed;
                list[k] = nh;
                AbsorbedHoles++;
                return true;
            }
            // cover the new bullet's own tear (its far side from the middle), with room for the torn edge noise
            float need = (kDist + r * 0.9f) / 0.85f;
            if (kReach < need) hk.R = Mathf.Min(hk.R * Mathf.Min(need / kReach, opening ? 9f : 1.4f), Cap(opening));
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
                if (dist < 1e-4f) continue;                                    // the same spot: the oval already covers it
                if (dist > r + h.R + 0.012f) continue;                         // edges more than ~1 cm apart: the strip of cloth stays
                if (ab.sqrMagnitude < 1e-8f || Vector3.Dot(ab.normalized, n) > -0.5f) continue;   // a hole from another side (an exit wound)
                // reach past the neighbour's middle edge by a good margin (the torn edge noise can pull either rim in to 0.7)
                float need = (dist - 0.35f * h.R) / 0.8f;
                mergeNb.Add((off / dist, need));
                if (need > bestNeed) { bestNeed = need; best = mergeNb.Count - 1; }
            }
            if (best < 0) return Vector3.zero;
            // the long axis toward the neighbour that needs most reach (two neighbours either side: the line through them)
            Vector3 u = mergeNb[best].dir, v = Vector3.Cross(n, u).normalized;
            side = u;
            // the shader's oval reaches R*sqrt(s) along u and R/sqrt(s) across: length L = the need, width W = about the bullet's own
            float W = Mathf.Max(0.85f * r, 0.008f), L = Mathf.Max(bestNeed, W);
            // every neighbour on one side: the oval runs from the bullet's own edge (behind it) to them, its middle moved that way
            bool oneSide = true; foreach (var nb in mergeNb) if (Vector3.Dot(nb.dir, u) < 0.2f) { oneSide = false; break; }
            Vector3 shift = Vector3.zero;
            if (oneSide) { shift = u * ((L - W) * 0.5f); L = (L + W) * 0.5f; }
            float s = Mathf.Min(L / W, 6f);
            float Rn = L / Mathf.Sqrt(s);
            // grow until every neighbour is reached (neighbours off the long axis), capped
            foreach (var nb in mergeNb)
            {
                float need = nb.need - Vector3.Dot(nb.dir, shift);   // from the moved middle
                float reach = Reach(Rn, s, u, v, nb.dir);
                if (reach < need) Rn *= need / reach;
            }
            R = Mathf.Min(Rn, Mathf.Max(Cap(opening), r));   // 1.2.66: never smaller than its own cut (a big opening was cut back to 12 cm)
            stretch = s;
            MergedHoles++;
            Plugin.Detail($"[Gore] shader hole joined to {mergeNb.Count} near hole(s): radius {r:0.000} -> {R:0.000}, stretch {stretch:0.0}{(oneSide ? ", moved toward them" : "")}");
            return shift;
        }

        // ---- 1.1.14 limb / neck / head cuts ----

        // the ragged cut line (the same in BodyCopy SMap_Decal): how far past C along ax the line lies at this side of the limb
        internal static float Rag(Vector3 d, Vector3 ax, Vector3 e1, float r0, float seed)
        {
            Vector3 e2 = Vector3.Cross(ax, e1);
            float az = Mathf.Atan2(Vector3.Dot(d, e2), Vector3.Dot(d, e1));
            return r0 * (0.25f * Mathf.Sin(2f * az + seed) + 0.15f * Mathf.Sin(3f * az + 1.7f * seed) + 0.1f * Mathf.Sin(5f * az + 2.3f * seed) + 0.06f * Mathf.Sin(9f * az + 3.1f * seed));
        }

        // can this renderer be cut by the shader? (holes on, our copy on every material of it, its mesh readable for the weights, and no
        // mesh-cut inside layer of an earlier cut on it: that one would keep drawing the limb's inside)
        // 1.2.61: a limb / head of it was cut by the shader (Cutter.Inside must not draw its inside again)
        internal static bool HasCuts(Renderer s) => s != null && states.TryGetValue(s, out var st) && st != null && st.Cuts.Count > 0;

        internal static bool CanCut(SkinnedMeshRenderer s)
        {
            if (!HolesOn || s == null || s.sharedMesh == null || !s.sharedMesh.isReadable) return false;
            if (s.transform.Find(s.name + " (gore inside)") != null) return false;
            if (states.TryGetValue(s, out var st) && st.Cuts.Count >= MaxCuts) return false;
            return EnsureSwapped(s) && AllOurs(s);
        }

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

        // 1.2.64: where a point on the body is held: the key bone whose segment (joint to child joint) is nearest; within a few cm of
        // either end of it also the bone across that joint, sharing up to half (skin at a joint is weighted to both bones). Holes and
        // painted wounds held this way stay on the clothes when the ragdoll bends (held on the nearest JOINT, a thigh hole near the knee
        // went with the calf, a chest hole near the shoulder with the arm).
        internal static bool Anchor(Transform root, Vector3 p, out Transform b1, out Transform b2, out float w2)
        {
            b1 = null; b2 = null; w2 = 0f;
            if (root == null) return false;
            List<Seg> segs;
            try { segs = Segments(root); } catch { return false; }
            Seg bestS = null; float bestD = float.MaxValue, bestT = 0f, bestL = 0f;
            foreach (var g in segs)
            {
                if (g.TA == null || g.TB == null) continue;
                Vector3 a = g.TA.TransformPoint(g.LA), b = g.TB.TransformPoint(g.LB), ab = b - a;
                float L2 = ab.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / L2) : 0f;
                // measured from the segment's surface (its thickness), so a thick spine wins over a thin arm passing near the chest
                float d = (p - (a + ab * t)).magnitude - g.R;
                if (d < bestD) { bestD = d; bestS = g; bestT = t; bestL = Mathf.Sqrt(L2); }
            }
            if (bestS == null || bestS.Bone == null) return false;
            b1 = bestS.Bone;
            float blend = Mathf.Clamp(bestL * 0.35f, 0.03f, 0.08f), dStart = bestT * bestL, dEnd = (1f - bestT) * bestL;
            if (dStart < blend)
            {
                Transform par = b1.parent; while (par != null && !KeyBone(par)) par = par.parent;
                if (par != null) { b2 = par; w2 = 0.5f * (1f - dStart / blend); }
            }
            else if (dEnd < blend && bestS.TB != null && bestS.TB != bestS.TA) { b2 = bestS.TB; w2 = 0.5f * (1f - dEnd / blend); }
            return true;
        }

        static bool KeyBone(Transform t) => t != null && t.name.StartsWith("Base Human") && !t.name.Contains("Twist") && !t.name.Contains("Finger") && !t.name.Contains("Digit") && Thick(t.name) > 0f;

        static void KeyChildren(Transform t, List<Transform> into)
        {
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i);
                if (KeyBone(c)) into.Add(c); else if (c.name.StartsWith("Base Human")) KeyChildren(c, into);
            }
        }

        // the body's bone segments, once per body: every key bone to its key children; an end bone (head, hand, toe) gets a stub along its
        // parent's direction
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
                if (kids.Count > 0)
                {
                    foreach (var k in kids) if (list.Count < MaxSegs) list.Add(new Seg { TA = t, TB = k, R = R, Bone = t });
                    continue;
                }
                Transform par = t.parent; while (par != null && !KeyBone(par)) par = par.parent;
                Vector3 dir = par != null ? (t.position - par.position) : t.up;
                if (dir.sqrMagnitude < 1e-6f) dir = t.up;
                float len = t.name.Contains("Head") ? 0.17f : t.name.Contains("Palm") ? 0.09f : t.name.Contains("Toe") ? 0.05f : 0.08f;
                Vector3 end = t.position + dir.normalized * len;
                list.Add(new Seg { TA = t, TB = t, LB = t.InverseTransformPoint(end), R = R, Bone = t });
            }
            bodySegs[root] = list;
            return list;
        }

        // the body renderer: leave out what lies past the line and belongs to the limb (below = the cut bone and all under it)
        internal static void AddCut(SkinnedMeshRenderer s, Transform root, Transform cut, HashSet<Transform> below, Vector3 Cw, Vector3 ax, Vector3 e1, float r0, float seed, bool all)
        {
            dataVer++;
            var st = StateOf(s);
            if (st.Cuts.Count >= MaxCuts) return;
            st.Segs = Segments(root);
            int bit = 1 << st.Cuts.Count;
            for (int k = 0; k < st.Segs.Count; k++) if (below.Contains(st.Segs[k].Bone)) st.Mask[k] += bit;
            st.Cuts.Add(new LimbCut { T = cut, C = cut.InverseTransformPoint(Cw), Ax = cut.InverseTransformDirection(ax), E1 = cut.InverseTransformDirection(e1), R0 = r0, Seed = seed, All = all });
            LimbCuts++;
        }

        // the falling piece: a frozen bake of the body renderer (child of the piece), drawn only on the limb side; it takes the holes too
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
                st.Segs.Add(new Seg { TA = t, TB = t, LA = t.InverseTransformPoint(g.TA.TransformPoint(g.LA)), LB = t.InverseTransformPoint(g.TB.TransformPoint(g.LB)), R = g.R, Bone = null });
            }
            st.Cuts.Add(new LimbCut { T = t, C = t.InverseTransformPoint(Cw), Ax = t.InverseTransformDirection(ax), E1 = t.InverseTransformDirection(e1), R0 = r0, Seed = seed, All = false });
            if (states.TryGetValue(from, out var fs)) st.Inside = fs.Inside;
            if (fs != null)
                foreach (var h in fs.Holes)
                {
                    if (h.Bone == null || st.Holes.Count >= MaxHoles) continue;
                    st.Holes.Add(new Hole { Bone = t, A = t.InverseTransformPoint(h.PA), B = t.InverseTransformPoint(h.PB),
                                            U = t.InverseTransformDirection(h.DU), R = h.R, Stretch = h.Stretch, Seed = h.Seed });
                }
        }

        // a block copied from a body renderer onto something that must be drawn whole (scalp flaps): no holes, no cuts
        internal static void Clean(MaterialPropertyBlock p)
        {
            if (p == null) return;
            p.SetFloat(_HoleCount, 0f); p.SetFloat(_CutCount, 0f);
        }

        // every frame: holes and cuts to world space for the renderers drawn (also in shadows: isVisible counts shadow casting)
        internal static int MpbLost, OwnMade;
        static int mpbLostLogged;
        // 1.1.21: a holed renderer gets material instances of its own (the copies were shared by every renderer with the same game
        // material, so holes could only live in the property block)
        static bool OwnMaterials(Renderer r, State st)
        {
            // 1.2.91.27: read into one reused list (r.sharedMaterials makes a new array every time: garbage, every frame, every body)
            r.GetSharedMaterials(matTmp);
            bool same = st.Own != null && st.Own.Length > 0 && matTmp.Count == st.Own.Length;
            if (same && ReferenceEquals(matTmp[0], st.Own[0])) return false;
            // 1.2.91.27 (user's log: 1,240 sets made in 30 s, one every frame): something reads r.material on a holed body; Unity then
            // gives the renderer an instance of our material, we saw a strange one and made new ones, and so on every frame. Such an
            // instance is a copy of ours that only this renderer has: kept, as its own from now on (r.material then returns it as it is)
            if (same)
            {
                bool all = true;
                for (int i = 0; i < matTmp.Count && all; i++)
                {
                    var m = matTmp[i];
                    if (ReferenceEquals(m, st.Own[i])) continue;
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
            FreeOwn(st, own);   // 1.2.84: the set it had before (copied into the new one) goes

            st.Own = own;
            OwnMade++;
            return true;
        }

        // 1.2.84 (user's PC: 10,267 own materials made in one session, none ever freed): a renderer's old own materials are
        // destroyed when it gets a new set, and all of them when the renderer is gone
        internal static int OwnFreed, OwnKept;
        static readonly List<Material> matTmp = new List<Material>();
        // 1.2.91.27: a material we look after (freed here, or never when a flying piece wears it): nobody else may destroy it
        internal static bool Keeps(Material m) => m != null && ours.Contains(m);
        // 1.2.86 (user screenshot: a pink flying piece): cut pieces and flying gear copies are given the body's materials as they
        // are at that moment; a material handed out like that is never freed (the piece would draw pink)
        static readonly HashSet<Material> lent = new HashSet<Material>();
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

        internal static long StillSkipped;   // 1.2.91.14
        // 1.2.91.35: each bone's place as last seen, and the frame it last moved (each bone read once a frame at most)
        sealed class Snap { public Vector3 P; public Quaternion Q; public int Seen, Moved; }
        static readonly Dictionary<Transform, Snap> snaps = new Dictionary<Transform, Snap>();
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
        static readonly HashSet<Transform> boneTmp = new HashSet<Transform>();
        // 1.2.91.39 (82 bodies: 30,000 bone checks a frame, every holed cloth piece checking the same bones of its body): the bones of
        // all a body's holed renderers together, read once a frame; each renderer only asks when its body last moved
        internal sealed class BodyBones { public readonly HashSet<Transform> Set = new HashSet<Transform>(); public Transform[] Arr = new Transform[0]; public bool Dirty; public int Checked = -1, LastMoved = -1; }
        static readonly Dictionary<Transform, BodyBones> bodyBones = new Dictionary<Transform, BodyBones>();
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
        // the hole / cut data in bone space (no engine calls): changes when a hole or cut is added, merged or changed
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
            }
            foreach (var t in st.Bones) if (st.BB.Set.Add(t)) st.BB.Dirty = true;
        }
        internal static int BoneChecks, FastSkipped, SigsWorked;
        // 1.2.91.37 (80 bodies: this late update still 3 ms): the hole / cut data is only read again when something that changes it
        // ran (dataVer) or every 20th frame of a renderer
        static int dataVer;
        static double Sig4(Vector4 v, int k) => (v.x * 1.000003 + v.y * 3.000017 + v.z * 7.000041 + v.w * 13.000077) * (k * 0.618034 + 1.0);
        internal static void Late()
        {
            if (states.Count == 0 || Paused) return;
            int frame = Time.frameCount;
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
                // 1.2.91.35: a still body with unchanged holes: nothing to work out. The property block (a copy of every array) is read
                // only every 20th frame of a renderer then; the holes are in its own materials as well, so a replaced block shows none
                // the less meanwhile.
                if (st.Id == 0) st.Id = ++nextId;
                bool checkBlock = st.Computed < 0 || (frame + st.Id) % 20 == 0;
                double local;
                if (st.SeenVer != dataVer || checkBlock) { local = LocalSigOf(st); st.SeenVer = dataVer; SigsWorked++; }
                else local = st.LocalSig;
                if (local != st.LocalSig || st.BB == null) CollectBones(st, r);
                bool moved = false;
                moved = BodyMoved(st.BB, frame) > st.Computed;
                // 1.2.91.40: its materials are looked at only when it is worked out or every 20th frame (was every frame for every renderer)
                if (!moved && !checkBlock && local == st.LocalSig) { FastSkipped++; StillSkipped++; continue; }
                bool fresh = OwnMaterials(r, st);
                r.GetPropertyBlock(Mpb);
                // 1.1.21 (user: shots and even blast openings no longer cut clothes; log: the renderers keep our shader): is the
                // property block we set last frame still there? Someone replacing it wipes every hole.
                if (st.LastHoles > 0 && Mpb.GetFloat(_HoleCount) < 0.5f)
                {
                    MpbLost++;
                    if (mpbLostLogged < 6) { mpbLostLogged++; Plugin.Log.LogWarning($"[Gore] shader holes: the property block on {r.name} was replaced since last frame ({st.LastHoles} holes gone from it); holes now also go into its own material"); }
                }
                int n = 0;
                foreach (var h in st.Holes)
                {
                    if (h.Bone == null || n >= MaxHoles) continue;
                    Vector3 a = h.PA, b = h.PB;
                    Vector3 u = h.DU;
                    A[n] = new Vector4(a.x, a.y, a.z, h.R); B[n] = new Vector4(b.x, b.y, b.z, h.Stretch); C[n] = new Vector4(u.x, u.y, u.z, h.Seed); n++;
                }
                int nc = 0, ns = 0;
                if (st.Cuts.Count > 0 && st.Segs != null)
                {
                    foreach (var c in st.Cuts)
                    {
                        if (nc >= MaxCuts) break;
                        if (c.T == null) { CP[nc] = Vector4.zero; CX[nc] = new Vector4(0, 1, 0, 0); CE[nc] = new Vector4(1, 0, 0, 0); nc++; continue; }
                        Vector3 p = c.T.TransformPoint(c.C), x = c.T.TransformDirection(c.Ax).normalized, e = c.T.TransformDirection(c.E1).normalized;
                        CP[nc] = new Vector4(p.x, p.y, p.z, c.R0); CX[nc] = new Vector4(x.x, x.y, x.z, c.Seed); CE[nc] = new Vector4(e.x, e.y, e.z, c.All ? 1f : 0f); nc++;
                    }
                    for (int k = 0; k < st.Segs.Count && ns < MaxSegs; k++)
                    {
                        var g = st.Segs[k];
                        if (g.TA == null || g.TB == null) { SA[ns] = new Vector4(0, -999f, 0, 0.001f); SB[ns] = new Vector4(0, -999f, 0, 0f); ns++; continue; }
                        Vector3 a = g.TA.TransformPoint(g.LA), b = g.TB.TransformPoint(g.LB);
                        SA[ns] = new Vector4(a.x, a.y, a.z, g.R); SB[ns] = new Vector4(b.x, b.y, b.z, st.Mask[k]); ns++;
                    }
                }
                // 1.2.91.14 (CPU): a body lying still gives the same values every frame; then nothing is written (the property block
                // and the own materials keep last frame's). Written again when anything moved, the block was replaced, or new materials
                int inside = Plugin.InsidePaint != null && Plugin.InsidePaint.Value ? st.Inside : 0;   // 1.2.91.19
                double sig = inside * 50021.0 + n * 7.0 + nc * 131.0 + ns * 1031.0 + st.Mode * 9973.0;
                for (int i = 0; i < n; i++) sig += Sig4(A[i], i * 3 + 1) + Sig4(B[i], i * 3 + 2) + Sig4(C[i], i * 3 + 3);
                for (int i = 0; i < nc; i++) sig += Sig4(CP[i], 101 + i) + Sig4(CX[i], 131 + i) + Sig4(CE[i], 161 + i);
                for (int i = 0; i < ns; i++) sig += Sig4(SA[i], 211 + i) + Sig4(SB[i], 271 + i);
                bool blockOurs = Mathf.Approximately(Mpb.GetFloat(_HoleCount), n) && Mathf.Approximately(Mpb.GetFloat(_CutCount), nc);
                st.Computed = frame; st.LocalSig = local; anyComputed = frame;
                st.WN = n; for (int i = 0; i < n; i++) { st.WA[i] = A[i]; st.WB[i] = B[i]; st.WC[i] = C[i]; }
                if (!fresh && blockOurs && sig == st.Sig) { StillSkipped++; continue; }
                st.Sig = sig;
                Mpb.SetVectorArray(_HoleA, A);
                Mpb.SetVectorArray(_HoleB, B);
                Mpb.SetVectorArray(_HoleC, C);
                Mpb.SetFloat(_HoleCount, n);
                if (nc > 0) { Mpb.SetVectorArray(_CutP, CP); Mpb.SetVectorArray(_CutX, CX); Mpb.SetVectorArray(_CutE, CE); Mpb.SetVectorArray(_SegA, SA); Mpb.SetVectorArray(_SegB, SB); }
                Mpb.SetFloat(_CutCount, nc);
                Mpb.SetFloat(_SegCount, ns);
                Mpb.SetFloat(_CutMode, st.Mode);
                r.SetPropertyBlock(Mpb);
                BodyFreeze.BlockChanged(r);   // 1.2.91.45
                st.LastHoles = n;
                // 1.1.21: the same into the renderer's own materials (a property block set by anything else no longer wipes the holes)
                if (st.Own != null)
                    foreach (var m in st.Own)
                    {
                        if (m == null || m.shader != Plugin.BodyShader) continue;
                        m.SetFloat(_GoreCull, inside > 0 ? 0f : 2f); m.SetFloat(_GoreInside, inside);   // 1.2.91.19
                        m.SetVectorArray(_HoleA, A); m.SetVectorArray(_HoleB, B); m.SetVectorArray(_HoleC, C); m.SetFloat(_HoleCount, n);
                        if (nc > 0) { m.SetVectorArray(_CutP, CP); m.SetVectorArray(_CutX, CX); m.SetVectorArray(_CutE, CE); m.SetVectorArray(_SegA, SA); m.SetVectorArray(_SegB, SB); }
                        m.SetFloat(_CutCount, nc); m.SetFloat(_SegCount, ns); m.SetFloat(_CutMode, st.Mode);
                    }
            }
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
