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
        const int MaxHoles = 16, MaxSegs = 32, MaxCuts = 6;

        struct Hole { public Transform Bone; public Vector3 A, B, U; public float R, Stretch, Seed; }   // 1.1.12: U (bone space), stretch, seed
        // 1.1.14: a bone segment, its ends held on transforms (a body: the bones; a piece: the piece itself)
        sealed class Seg { public Transform TA, TB; public Vector3 LA, LB; public float R; public Transform Bone; }
        sealed class LimbCut { public Transform T; public Vector3 C, Ax, E1; public float R0, Seed; public bool All; }
        sealed class State
        {
            public readonly List<Hole> Holes = new List<Hole>();
            public readonly List<LimbCut> Cuts = new List<LimbCut>();
            public List<Seg> Segs;
            public readonly float[] Mask = new float[MaxSegs];
            public int Mode;   // 1 the body (limb side left out), 2 a falling piece (only the limb side drawn)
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
            _CutCount = Shader.PropertyToID("_CutCount"), _CutMode = Shader.PropertyToID("_CutMode");
        internal static int Swapped => original.Count;
        internal static int HoleCount, SwappedOnHit, LimbCuts;

        // 1.1.12: the shader holes switch alone is enough (the look check only for comparing the look: holes off, look check on/off)
        static bool Wanted => Plugin.BodyShader != null && (Plugin.BodyCopyTest != null && Plugin.BodyCopyTest.Value || Plugin.ShaderHoles != null && Plugin.ShaderHoles.Value);
        internal static bool HolesOn => Plugin.BodyShader != null && Plugin.ShaderHoles != null && Plugin.ShaderHoles.Value;

        internal static void Tick()
        {
            if (Plugin.BodyShader == null) return;
            if (!Wanted) { if (original.Count > 0) RestoreAll(); return; }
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
                if (states.TryGetValue(r, out var st) && (st.Holes.Count > 0 || st.Cuts.Count > 0)) { kept++; continue; }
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

        static State StateOf(Renderer r, int mode = 1)
        {
            if (!states.TryGetValue(r, out var st)) states[r] = st = new State { Mode = mode };
            return st;
        }

        internal static int HolesOf(Renderer r) => r != null && states.TryGetValue(r, out var st) ? st.Holes.Count : 0;

        // instead of a mesh cut: a capsule from just outside the surface (at + n * outside) to a little under it
        internal static bool TryHole(SkinnedMeshRenderer s, Vector3 at, Vector3 n, float r, float outside)
        {
            if (!HolesOn || s == null) return false;
            // 1.1.13: swapped right now if it is not yet (or the game gave it a material of its own again)
            if (!EnsureSwapped(s)) return false;   // not the copied shader: the mesh cut as before
            // 1.1.12: a mesh the hole does not reach (the head on a chest hit came in by its box) gets nothing (and no mesh cut either)
            float reachR = r * 1.25f + 0.02f;
            if (s.bounds.SqrDistance(at) > reachR * reachR && s.bounds.SqrDistance(at - n * 0.03f) > reachR * reachR) return true;
            Transform bone = null; float best = float.MaxValue;
            var bones = s.bones;
            if (bones != null) foreach (var t in bones) { if (t == null) continue; float d = (t.position - at).sqrMagnitude; if (d < best) { best = d; bone = t; } }
            if (bone == null) bone = s.rootBone != null ? s.rootBone : s.transform;
            var list = StateOf(s).Holes;
            Vector3 a = at + n * outside, b = at - n * Mathf.Max(0.03f, r * 0.8f);
            if (list.Count >= MaxHoles)
            {
                // full: the nearest hole grows a little instead
                int k = 0; float kd = float.MaxValue;
                for (int i = 0; i < list.Count; i++) { if (list[i].Bone == null) continue; float d = (list[i].Bone.TransformPoint(list[i].B) - at).sqrMagnitude; if (d < kd) { kd = d; k = i; } }
                var h = list[k]; h.R = Mathf.Min(h.R * 1.15f, 0.12f); list[k] = h;
                return true;
            }
            // 1.1.12: a random oval turn and length, and its own edge pattern
            Vector3 side = Vector3.Cross(n, Random.onUnitSphere);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(n, Vector3.up);
            list.Add(new Hole { Bone = bone, A = bone.InverseTransformPoint(a), B = bone.InverseTransformPoint(b), R = r,
                                U = bone.InverseTransformDirection(side.normalized), Stretch = Random.Range(1f, 1.8f), Seed = Random.Range(0f, 100f) });
            HoleCount++;
            return true;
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
            if (states.TryGetValue(from, out var fs))
                foreach (var h in fs.Holes)
                {
                    if (h.Bone == null || st.Holes.Count >= MaxHoles) continue;
                    st.Holes.Add(new Hole { Bone = t, A = t.InverseTransformPoint(h.Bone.TransformPoint(h.A)), B = t.InverseTransformPoint(h.Bone.TransformPoint(h.B)),
                                            U = t.InverseTransformDirection(h.Bone.TransformDirection(h.U)), R = h.R, Stretch = h.Stretch, Seed = h.Seed });
                }
        }

        // a block copied from a body renderer onto something that must be drawn whole (scalp flaps): no holes, no cuts
        internal static void Clean(MaterialPropertyBlock p)
        {
            if (p == null) return;
            p.SetFloat(_HoleCount, 0f); p.SetFloat(_CutCount, 0f);
        }

        // every frame: holes and cuts to world space for the renderers drawn (also in shadows: isVisible counts shadow casting)
        internal static void Late()
        {
            if (states.Count == 0) return;
            List<Renderer> gone = null;
            foreach (var kv in states)
            {
                var r = kv.Key; var st = kv.Value;
                if (r == null) { (gone ?? (gone = new List<Renderer>())).Add(r); continue; }
                if (!r.isVisible) continue;
                r.GetPropertyBlock(Mpb);
                int n = 0;
                foreach (var h in st.Holes)
                {
                    if (h.Bone == null || n >= MaxHoles) continue;
                    Vector3 a = h.Bone.TransformPoint(h.A), b = h.Bone.TransformPoint(h.B);
                    Vector3 u = h.Bone.TransformDirection(h.U);
                    A[n] = new Vector4(a.x, a.y, a.z, h.R); B[n] = new Vector4(b.x, b.y, b.z, h.Stretch); C[n] = new Vector4(u.x, u.y, u.z, h.Seed); n++;
                }
                Mpb.SetVectorArray(_HoleA, A);
                Mpb.SetVectorArray(_HoleB, B);
                Mpb.SetVectorArray(_HoleC, C);
                Mpb.SetFloat(_HoleCount, n);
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
                    Mpb.SetVectorArray(_CutP, CP); Mpb.SetVectorArray(_CutX, CX); Mpb.SetVectorArray(_CutE, CE);
                    Mpb.SetVectorArray(_SegA, SA); Mpb.SetVectorArray(_SegB, SB);
                }
                Mpb.SetFloat(_CutCount, nc);
                Mpb.SetFloat(_SegCount, ns);
                Mpb.SetFloat(_CutMode, st.Mode);
                r.SetPropertyBlock(Mpb);
            }
            if (gone != null) foreach (var r in gone) { states.Remove(r); original.Remove(r); }
            if (bodySegs.Count > 64)
            {
                var dead = new List<Transform>();
                foreach (var kv in bodySegs) if (kv.Key == null) dead.Add(kv.Key);
                foreach (var d in dead) bodySegs.Remove(d);
            }
        }
    }
}
