using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.CameraControl;
using UnityEngine;

namespace Atsuko.Gore
{
    // The work on one body: its skinned renderers get their own copy of their mesh (a body wearing the same outfit as others must
    // not change theirs), triangles are taken out of the copy; flesh (bowls, cut faces) is added on the bones.
    internal sealed class GoreBody
    {
        public Player P;
        public readonly Dictionary<SkinnedMeshRenderer, Mesh> Copies = new Dictionary<SkinnedMeshRenderer, Mesh>();
        public readonly List<GameObject> Made = new List<GameObject>();
        public readonly HashSet<Transform> Cut = new HashSet<Transform>();
        public bool Halved;   // 1.0.40: cut in half as two ragdolls
        public Head.Open Head;
        public Torso.Open Torso;
        public readonly Dictionary<Transform, Limb.Ins> Limbs = new Dictionary<Transform, Limb.Ins>();   // 1.0.30: meat + bone inside hit limbs
        // holes so far: bone + local point + radius (a new hit inside one makes no new hole)
        public readonly List<(Transform bone, Vector3 local, float r)> Holes = new List<(Transform, Vector3, float)>();
        // 1.0.29: the plain holes' flesh bowls, so an opening made over / beside them takes them away (red impact holes on the cut, user)
        public readonly List<(GameObject go, float r)> Bowls = new List<(GameObject, float)>();
        public float NextGore;
        // every shot that reached this body (dead): bone + local point; chests open and limbs come off only after several in one place
        public readonly List<(Transform bone, Vector3 local)> Hits = new List<(Transform, Vector3)>();
        // 0.9.0: shots on arms and legs with their weight (punch cubed: a 5.45 = 1); a limb comes off after enough on one spot
        public readonly List<(Transform bone, Vector3 local, float w)> LimbDmg = new List<(Transform, Vector3, float)>();
        // 0.9.0: the last head hit (head bone space), for a burst owed when Visceral Combat is kept off the head
        public Vector3 HeadAt, HeadDir; public bool HasHeadHit; public float HeadStrength;
    }

    internal static partial class Cutter
    {
        static readonly Dictionary<Player, GoreBody> bodies = new Dictionary<Player, GoreBody>();
        static readonly List<BodyRenderer> brs = new List<BodyRenderer>(16);
        static Mesh bake;
        static float nextClean;
        static FieldInfo fVrCam; static bool vrLooked;

        internal static Transform Eye()
        {
            if (!vrLooked) { vrLooked = true; var g = HarmonyLib.AccessTools.TypeByName("TarkovVR.VRGlobals"); fVrCam = g != null ? HarmonyLib.AccessTools.Field(g, "VRCam") : null; }
            try { if (fVrCam?.GetValue(null) is Camera c && c != null) return c.transform; } catch { }
            Transform t = null;
            try { t = CameraManager.Instance?.Camera?.transform; } catch { }
            if (t == null && Camera.main != null) t = Camera.main.transform;
            return t;
        }

        // the bot looked at: the first body collider along the view (not your own)
        static bool Look(out Player p, out RaycastHit hit)
        {
            p = null; hit = default;
            var eye = Eye();
            if (eye == null) { Plugin.Log.LogInfo("[Gore] test: no camera"); return false; }
            return Aim(eye.position, eye.forward, out p, out hit, true);
        }

        // the first bot body collider along a ray (not your own)
        internal static bool Aim(Vector3 from, Vector3 dir, out Player p, out RaycastHit hit, bool log = false)
        {
            p = null; hit = default;
            int mask = LayerMask.GetMask("HitCollider", "Deadbody", "Player");
            var hits = Physics.RaycastAll(from, dir, 15f, mask, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                var pl = h.collider.GetComponentInParent<Player>();
                if (pl == null || pl.IsYourPlayer) continue;
                p = pl; hit = h;
                return true;
            }
            if (log) Plugin.Log.LogInfo($"[Gore] test: no bot body in view ({hits.Length} hits on body layers)");
            return false;
        }

        internal static GoreBody Find(Player p) => p != null && bodies.TryGetValue(p, out var b) ? b : null;
        internal static GoreBody Get(Player p)
        {
            if (!bodies.TryGetValue(p, out var b)) { b = new GoreBody { P = p }; bodies[p] = b; }
            return b;
        }

        // the body's own skin renderers (head, body, legs, hands; not the gear)
        static List<SkinnedMeshRenderer> Skins(Player p, bool gear = false)
        {
            var list = new List<SkinnedMeshRenderer>();
            brs.Clear();
            try { p.PlayerBody?.GetBodyRenderersNonAlloc(brs); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] body renderers: " + e.Message); }
            foreach (var br in brs)
                if (br.Renderers != null)
                    foreach (var r in br.Renderers)
                        if (r is SkinnedMeshRenderer s && s != null && !list.Contains(s) && (gear || !Gear(s.name))) list.Add(s);
            // 1.0.32: skinned meshes on the body the list leaves out (the hands mesh: forearms and hands were never cut)
            try
            {
                foreach (var s in ((Component)p).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (s != null && !list.Contains(s) && (gear || !Gear(s.name)) && !Ours(s.transform) && !s.name.Contains("(gore") && s.sharedMesh != null) list.Add(s);
            }
            catch { }
            return list;
        }

        // gear drawn with the body (armour AR_, chest rigs CR_, backpacks BP_ ...: two capital letters and '_') is left whole
        internal static bool Gear(string n) => n.Length > 3 && char.IsUpper(n[0]) && char.IsUpper(n[1]) && n[2] == '_';

        static Mesh Own(GoreBody b, SkinnedMeshRenderer s)
        {
            if (b.Copies.TryGetValue(s, out var m)) return m;
            var src = s.sharedMesh;
            if (src == null) return null;
            if (!src.isReadable) { Plugin.Log.LogInfo($"[Gore] {s.name}: mesh '{src.name}' not readable, left whole"); b.Copies[s] = null; return null; }
            m = UnityEngine.Object.Instantiate(src);
            m.name = src.name + " (gore)";
            s.sharedMesh = m;
            b.Copies[s] = m;
            Inside(b, s);
            return m;
        }

        // 1.0.16 (user idea): the body seen from inside (through a hole) was see-through: the body's mesh is drawn again with only
        // its back faces, as flesh. Shares the cut mesh (so it has the same holes), follows the body's own shown / hidden state.
        static void Inside(GoreBody b, SkinnedMeshRenderer s)
        {
            if (!Plugin.InsidePaint.Value || Plugin.Flesh == null) return;
            try
            {
                var go = new GameObject(s.name + " (gore inside)");
                go.transform.SetParent(s.transform, false);
                var r = go.AddComponent<SkinnedMeshRenderer>();
                r.sharedMesh = s.sharedMesh;
                r.bones = s.bones;
                r.rootBone = s.rootBone;
                r.localBounds = s.localBounds;
                r.updateWhenOffscreen = s.updateWhenOffscreen;
                r.quality = s.quality;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = true;
                if (insideMat == null) { insideMat = FleshMat(2, 0.05f); }
                int n = Mathf.Max(1, s.sharedMesh.subMeshCount);
                var mats = new Material[n];
                for (int i = 0; i < n; i++) mats[i] = insideMat;
                r.sharedMaterials = mats;
                go.AddComponent<InsideFollow>().Init(s, r);
                b.Made.Add(go);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] body inside: " + e.Message); }
        }
        static Material insideMat;

        // 1.0.55 (users: "SkinnedMeshRenderer: Rendering stopped ... mesh data size and vertex stride" still on 1.0.54): a skinned
        // renderer that has drawn a mesh keeps its skinning buffers sized for that vertex count; when a clean cut adds vertices it
        // refuses to draw (every frame). Proven in the Unity 2022.3.43 editor with GPU skinning: re-assigning the mesh, or even a
        // fresh mesh object, still fails; switching the renderer off and on (its buffers rebuilt) draws with 0 errors. Done for the
        // renderer and its inside copy; a renderer that is off now rebuilds when it is next switched on.
        internal static void Rebind(SkinnedMeshRenderer s, Mesh m)
        {
            try
            {
                Refresh(s);
                foreach (Transform c in s.transform)
                    if (c.name.EndsWith("(gore inside)") && c.GetComponent<SkinnedMeshRenderer>() is SkinnedMeshRenderer r) Refresh(r);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] rebind: " + e.Message); }
        }

        static void Refresh(SkinnedMeshRenderer r)
        {
            if (r == null || !r.enabled) return;
            r.enabled = false; r.enabled = true;
        }

        sealed class InsideFollow : MonoBehaviour
        {
            SkinnedMeshRenderer src, me;
            float nextNear; bool near = true; Transform body;
            internal void Init(SkinnedMeshRenderer s, SkinnedMeshRenderer r)
            {
                src = s; me = r; nextNear = Time.time + UnityEngine.Random.value * 0.25f;
                var pl = s != null ? s.GetComponentInParent<EFT.Player>() : null; body = pl != null ? ((Component)pl).transform : null;
                LateUpdate();
            }
            void LateUpdate()
            {
                if (src == null || me == null) { if (me != null) me.enabled = false; return; }
                // 1.0.58 (perf): the copy is animated every frame like the piece itself; far away it is switched off (4 checks a second)
                if (Time.time >= nextNear)
                {
                    nextNear = Time.time + 0.25f;
                    float far = Plugin.InsideFar != null ? Plugin.InsideFar.Value : 0f;
                    var eye = Eye();
                    near = far <= 0f || eye == null || (src.bounds.center - eye.position).sqrMagnitude < far * far;
                    // 1.0.60: not behind a wall either (walls don't stop Unity drawing it)
                    if (near && body != null && Atsuko.BloodFlow.Sight.Hidden(body, body.position)) near = false;
                }
                bool on = near && src.enabled && !src.forceRenderingOff && Plugin.InsidePaint.Value;
                if (me.enabled != on) me.enabled = on;
                if (me.sharedMesh != src.sharedMesh) me.sharedMesh = src.sharedMesh;
            }
        }

        // the renderer's vertices where they are drawn now (world)
        // 1.0.22: how deep (front to back) the body is at c, along fwd: the body / clothes meshes (no gear) in a thin strip down the middle
        // 1.0.30: the drawn skin of one limb (the cut bone and everything below it, by bone weights > 0.5), world points
        internal static List<Vector3> LimbSkin(Player p, Transform cut)
        {
            var outv = new List<Vector3>();
            var b = Get(p);
            var below = new HashSet<Transform>(cut.GetComponentsInChildren<Transform>(true));
            foreach (var s in Skins(p))
            {
                if (!Shown(s)) continue;
                var m = Own(b, s);
                if (m == null) continue;
                var bones = s.bones; var bw = m.boneWeights;
                if (bones == null || bw == null || bw.Length != m.vertexCount) continue;
                var inLimb = new bool[bones.Length]; bool any = false;
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null && below.Contains(bones[i])) { inLimb[i] = true; any = true; }
                if (!any) continue;
                Vector3[] wv;
                try { wv = Baked(s); } catch { continue; }
                if (wv.Length != bw.Length) continue;
                for (int i = 0; i < bw.Length; i++)
                {
                    var w = bw[i];
                    float on = (inLimb[w.boneIndex0] ? w.weight0 : 0) + (inLimb[w.boneIndex1] ? w.weight1 : 0) + (inLimb[w.boneIndex2] ? w.weight2 : 0) + (inLimb[w.boneIndex3] ? w.weight3 : 0);
                    if (on > 0.5f) outv.Add(wv[i]);
                }
            }
            return outv;
        }

        internal static float TorsoDepth(Player p, Vector3 c, Vector3 up, Vector3 fwd)
        {
            Vector3 right = Vector3.Cross(up, fwd).normalized;
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var s in Skins(p))
            {
                if (!Shown(s) || s.bounds.SqrDistance(c) > 0.3f * 0.3f) continue;
                foreach (var v in Baked(s))
                {
                    Vector3 d = v - c;
                    if (Mathf.Abs(Vector3.Dot(d, up)) > 0.04f || Mathf.Abs(Vector3.Dot(d, right)) > 0.04f) continue;
                    float f = Vector3.Dot(d, fwd);
                    if (Mathf.Abs(f) > 0.3f) continue;
                    if (f < lo) lo = f; if (f > hi) hi = f;
                }
            }
            TorsoMid = hi > lo ? (hi + lo) * 0.5f : 0f;
            return hi > lo ? hi - lo : 0f;
        }
        internal static float TorsoMid;   // the middle between front and back, along fwd from c (last TorsoDepth)

        static Vector3[] Baked(SkinnedMeshRenderer s)
        {
            if (bake == null) bake = new Mesh();
            s.BakeMesh(bake, true);
            var v = bake.vertices;
            var t = s.transform;
            Vector3 pos = t.position; Quaternion rot = t.rotation;
            for (int i = 0; i < v.Length; i++) v[i] = pos + rot * v[i];
            return v;
        }

        static bool Shown(Renderer r) => r.enabled && r.gameObject.activeInHierarchy;

        internal static Material FleshMat(float kind, float scale)
        {
            var m = new Material(Plugin.Flesh);
            m.SetFloat("_Kind", kind); m.SetFloat("_Scale", scale); m.SetFloat("_Seed", UnityEngine.Random.Range(1f, 90f));
            return m;
        }

        // ---------------- holes ----------------

        internal static void TestHole()
        {
            if (!Look(out var p, out var h)) return;
            Hole(p, h.point, h.normal, h.collider.transform, Plugin.HoleSize.Value);
        }

        // open: the head's torn scalp (a lip and a short wall, no bottom: the skull shows through)
        internal static GameObject LastHole;     // the lip of the hole Hole made last (Head replaces it when an opening grows)

        internal static Vector3 Hole(Player p, Vector3 at, Vector3 n, Transform bone, float r, bool open = false, float wall = 0.014f, float gearDepth = 0.1f, bool wound = true, bool bowl = true)
        {
            if (Plugin.Flesh == null) { Plugin.Log.LogWarning("[Gore] no flesh shader: no holes"); return at; }
            var b = Get(p);
            float seed = UnityEngine.Random.Range(1f, 90f);
            var fit = new List<Vector3>();
            var report = new List<string>();
            n = n.normalized;
            // each mesh (skin, clothes, and gear: vests, rigs, backpacks) is cut where its own surface crosses the shot line; gear a bit
            // wider, so the wound shows through it. The flesh bowl sits on the outermost body (not gear) surface.
            Vector3 bowlAt = at; float bowlOut = float.MinValue;
            // gear only where it lies on the hit (a vest over the chest, not a backpack 20 cm behind a head); none on the head / neck
            bool headShot = bone.name.Contains("Head") || bone.name.Contains("Neck");
            foreach (var s in Skins(p, true))
            {
                if (s.bounds.SqrDistance(at) > 0.3f * 0.3f) continue;
                bool gear = Gear(s.name);
                if (gear && headShot) continue;
                var m = Own(b, s);
                if (m == null) continue;
                var wv = Baked(s);
                int vc0 = m.vertexCount;
                if (!GoreMesh.SurfaceAlong(wv, at, n, Mathf.Max(r * 0.6f, 0.012f), gear ? 0.2f : 0.12f, out var sp)) { report.Add($"{s.name} missed"); continue; }
                if (gear && Vector3.Dot(sp - at, n) > Mathf.Max(0.08f, gearDepth - 0.02f)) { report.Add($"{s.name} (gear) too far"); continue; }
                // 1.0.31: clean cuts (triangles split along the edge) everywhere but the head (its blow's flaps read the dropped triangles)
                bool clean = Plugin.CleanCuts.Value && !headShot;
                float rough = Plugin.CutRough.Value;
                int gone = gear ? (clean ? GoreMesh.CutTubeClean(m, wv, sp, n, Mathf.Max(r * 1.2f, 0.018f), gearDepth, seed, rough) : GoreMesh.CutTube(m, wv, sp, n, Mathf.Max(r * 1.2f, 0.018f), gearDepth, seed))
                    : clean ? GoreMesh.CutHoleClean(m, wv, sp, r, seed, rough) : GoreMesh.CutHole(m, wv, sp, r, seed);
                if (m.vertexCount != vc0) Rebind(s, m);   // 1.0.54: the renderer rebuilds its skinning for the new vertex count
                bool shown = Shown(s);
                report.Add($"{s.name}{(gear ? " (gear)" : "")} {gone}{(shown ? "" : " (hidden lod)")}");
                if (gone > 0 && shown && !gear)
                {
                    fit.AddRange(wv);
                    float o = Vector3.Dot(sp - at, n);
                    if (o > bowlOut) { bowlOut = o; bowlAt = sp; }
                }
            }
            at = bowlAt;
            if (!bowl)
            {
                // the solid head: only the skin is opened, the head's pieces fill it
                b.Holes.Add((bone, bone.InverseTransformPoint(at), r));
                LastHole = null;
                if (wound) Blood.Wound(p, bone, at, n, r, false);
                Plugin.Log.LogInfo($"[Gore] skin opened r {r:0.000} on {p.Profile?.Nickname} at {bone.name}: [{string.Join(", ", report)}]");
                return at;
            }
            // the surface where the hole is: average the normal of the body around it (the collider's is rough)
            var go = new GameObject("Gore hole");
            go.transform.SetParent(bone, false);
            go.transform.position = at;
            go.transform.rotation = Quaternion.LookRotation(n);
            float lip = Plugin.HoleRim.Value ? 1f : 0f;
            var mesh = open ? GoreMesh.Bowl(r, wall, seed, 32, 5, true, lip) : GoreMesh.Bowl(r, r * Plugin.BowlDepth.Value, seed, 32, 9, false, lip);
            if (fit.Count > 0) GoreMesh.FitLip(mesh, go.transform.localToWorldMatrix, fit.ToArray(), at, r);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = FleshMat(0, r);
            b.Made.Add(go);
            b.Holes.Add((bone, bone.InverseTransformPoint(at), r));
            if (!open) b.Bowls.Add((go, r));
            LastHole = go;
            if (wound) Blood.Wound(p, bone, at, n, r, false);
            Plugin.Log.LogInfo($"[Gore] hole r {r:0.000} on {p.Profile?.Nickname} at {bone.name}: triangles out per skin [{string.Join(", ", report)}]");
            return at;
        }

        // where the body's skin (not gear) is on the far side: going from 'from' along 'dir', the last skin surface within 0.6 m
        internal static bool FarSide(Player p, Vector3 from, Vector3 dir, float r, out Vector3 back)
        {
            back = from; float best = float.MinValue;
            dir = dir.normalized;
            foreach (var s in Skins(p))
            {
                if (!Shown(s) || s.bounds.SqrDistance(from) > 0.6f * 0.6f) continue;
                var wv = Baked(s);
                if (!GoreMesh.SurfaceAlong(wv, from + dir * 0.3f, dir, Mathf.Max(r * 0.5f, 0.015f), 0.3f, out var sp)) continue;
                float o = Vector3.Dot(sp - from, dir);
                if (o > best) { best = o; back = sp; }
            }
            return best > 0.05f;
        }

        // ---------------- limbs ----------------

        internal static void TestCut()
        {
            if (!Look(out var p, out var h)) return;
            var eye = Eye();
            Sever(p, h.collider.transform, h.point, eye != null ? eye.forward : Vector3.forward);
        }

        // the bone to cut at: the body bone the collider hangs on; a hand counts as the forearm, a foot as the calf, the neck as the head
        internal static Transform CutBone(Transform t)
        {
            while (t != null && !t.name.StartsWith("Base Human")) t = t.parent;
            if (t == null) return null;
            string n = t.name;
            if (n.Contains("Spine") || n.Contains("Pelvis") || n.Contains("Ribcage") || n == "Base HumanRoot") return null;
            if (n.Contains("Palm") || n.Contains("Hand") || n.Contains("Finger") || n.Contains("Digit")) { while (t.parent != null && !t.parent.name.Contains("Forearm")) t = t.parent; t = t.parent ?? t; }
            if (n.Contains("Foot") || n.Contains("Toe")) t = t.parent ?? t;
            if (n.Contains("Neck")) { foreach (Transform c in t) if (c.name.Contains("Head")) { t = c; break; } }
            // a forearm has two bones in a row: cut at the first
            while (t.parent != null && t.parent.name.StartsWith("Base Human") && SameLimb(t.parent.name, t.name)) t = t.parent;
            return t;
        }

        static bool SameLimb(string a, string b)
        {
            string Strip(string s) => s.TrimEnd('1', '2', '3');
            return Strip(a) == Strip(b);
        }

        // the next joint down the limb (another part: thigh -> calf, upper arm -> forearm, calf -> foot, forearm -> palm)
        // 1.0.32 (user: an arm was sometimes cut along its length, a long disc): the first other child bone could be a helper / twist
        // bone beside the joint, so the limb's axis pointed sideways. Now the real next joint by name (upper arm -> forearm, forearm ->
        // palm, thigh -> calf, calf -> foot), else the old way, and never a bone closer than 8 cm (then the farthest bone below).
        internal static Transform NextJoint(Transform cut)
        {
            if (cut == null) return null;
            string n = cut.name, want = n.Contains("Upperarm") ? "Forearm" : n.Contains("Forearm") ? "Palm" : n.Contains("Thigh") ? "Calf" : n.Contains("Calf") ? "Foot" : null;
            string side = n.Contains("HumanL") ? "HumanL" : n.Contains("HumanR") ? "HumanR" : "";
            Transform best = null;
            if (want != null)
                foreach (var t in cut.GetComponentsInChildren<Transform>(true))
                {
                    if (t == cut || !t.name.StartsWith("Base Human") || !t.name.Contains(want) || (side != "" && !t.name.Contains(side))) continue;
                    if (best == null || Depth(t, cut) < Depth(best, cut)) best = t;   // the first one down the chain (Forearm1, not 2 / 3)
                }
            if (best == null) best = OldNextJoint(cut);
            if (best != null && (best.position - cut.position).sqrMagnitude >= 0.08f * 0.08f) return best;
            Transform far = null; float fd = 0.08f * 0.08f;
            foreach (var t in cut.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Base Human")) continue;
                float d = (t.position - cut.position).sqrMagnitude;
                if (d > fd && d < 0.6f * 0.6f) { fd = d; far = t; }
            }
            return far ?? best;
        }

        static int Depth(Transform t, Transform root) { int d = 0; for (var x = t; x != null && x != root; x = x.parent) d++; return d; }

        static Transform OldNextJoint(Transform cut)
        {
            Transform t = cut;
            for (int guard = 0; guard < 6; guard++)
            {
                Transform same = null, other = null;
                foreach (Transform c in t)
                {
                    if (!c.name.StartsWith("Base Human")) continue;
                    if (SameLimb(c.name, cut.name)) same = c; else if (other == null) other = c;
                }
                if (same != null) { t = same; continue; }
                return other;
            }
            return null;
        }

        internal static bool AlreadyOff(GoreBody b, Transform cut)
        {
            for (var t = cut; t != null; t = t.parent) if (b.Cut.Contains(t)) return true;
            return false;
        }

        // 0.9.0 (user, 2026-12-06): a limb is cut where it was hit, along a ragged line across the bone (it was cut at the joint above
        // with a flat disc on the stump); both ends get a torn stump fitted to the real edge of the skin (Stump.Build).
        // place: where along the bone (0 joint .. 1 next joint), < 0 = at the hit (kept 0.3-0.72, off the joints); push: how hard the
        // piece is thrown (1 = a rifle round)
        internal static GameObject LastPiece;   // 1.0.31: the piece Sever made last (Head.Explode takes it away at once)
        internal static bool Sever(Player p, Transform hit, Vector3 at, Vector3 dir, float push = 1f, float place = -1f, Transform forceCut = null, Transform forceEnd = null)
        {
            if (Plugin.Flesh == null) { Plugin.Log.LogWarning("[Gore] no flesh shader: no cuts"); return false; }
            var cut = forceCut ?? CutBone(hit);   // 1.0.39: forceCut = the spine (cut in half)
            if (cut == null) { Plugin.Log.LogInfo($"[Gore] cut: '{hit.name}' is not on a limb or the head"); return false; }
            var b = Get(p);
            if (AlreadyOff(b, cut)) { Plugin.Log.LogInfo("[Gore] cut: already off"); return false; }
            bool head = cut.name.Contains("Head");
            if (head && VcLink.HeadGone(p)) return false;
            var below = new HashSet<Transform>(cut.GetComponentsInChildren<Transform>(true));
            // the bone: from the cut joint to the next joint (the head, or no next joint: its farthest child bone, else its up)
            var end = head ? null : forceEnd ?? NextJoint(cut);
            Vector3 axis = end != null ? end.position - cut.position : Vector3.zero;
            if (axis.sqrMagnitude < 1e-4f)
                foreach (var t in below) if (t.name.StartsWith("Base Human")) { var d = t.position - cut.position; if (d.sqrMagnitude > axis.sqrMagnitude) axis = d; }
            if (axis.sqrMagnitude < 1e-4f) axis = cut.up * 0.2f;
            float len = axis.magnitude; Vector3 ax = axis / len;
            float tpos = head ? 0f : place >= 0f ? Mathf.Clamp(place, 0.2f, 0.85f) : Mathf.Clamp(Vector3.Dot(at - cut.position, ax) / len, 0.3f, 0.72f);
            Vector3 C = cut.position + ax * len * tpos;
            float seed = UnityEngine.Random.Range(1f, 90f);
            Vector3 e1 = Vector3.Cross(ax, Mathf.Abs(ax.y) > 0.9f ? Vector3.right : Vector3.up).normalized, e2 = Vector3.Cross(ax, e1);

            // pass 1: every skin (hidden lods too, so they match when they switch): what hangs on the limb, where it is drawn now; the
            // limb's radius at the cut
            var work = new List<(SkinnedMeshRenderer s, Mesh m, Vector3[] wv, bool[] sub, bool shown)>();
            float rs = 0f; int rn = 0;
            // 1.0.32 (user: hands / forearms left dangling on a cut arm): the hands mesh is not in the body's renderer list, so it was
            // never cut. Every other skinned mesh on the body counts too (gloves, wrist gear; only what is weighted to the limb goes)
            var skinsAll = Skins(p); var extra = new List<string>();
            foreach (var s in ((Component)p).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (s != null && !skinsAll.Contains(s) && !Ours(s.transform) && !s.name.Contains("(gore")) { skinsAll.Add(s); extra.Add(s.name); }
            // 1.0.32: what hangs on the next joint down (hand, forearm, foot, ...) always goes with the piece, wherever it is (a forearm
            // bent back past the elbow lay on the body's side of the cut line and stayed)
            var farSet = !head && end != null ? new HashSet<Transform>(end.GetComponentsInChildren<Transform>(true)) : null;
            var farOf = new Dictionary<SkinnedMeshRenderer, bool[]>();
            foreach (var s in skinsAll)
            {
                var m = Own(b, s);
                if (m == null) continue;
                var bones = s.bones; var bw = m.boneWeights;
                if (bones == null || bw == null || bw.Length != m.vertexCount) continue;
                var inLimb = new bool[bones.Length]; bool any = false;
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null && below.Contains(bones[i])) { inLimb[i] = true; any = true; }
                if (!any) continue;
                var sub = new bool[bw.Length]; int ns = 0;
                for (int i = 0; i < bw.Length; i++)
                {
                    var w = bw[i];
                    float on = (inLimb[w.boneIndex0] ? w.weight0 : 0) + (inLimb[w.boneIndex1] ? w.weight1 : 0) + (inLimb[w.boneIndex2] ? w.weight2 : 0) + (inLimb[w.boneIndex3] ? w.weight3 : 0);
                    if (on > 0.5f) { sub[i] = true; ns++; }
                }
                if (ns == 0) continue;
                if (farSet != null)
                {
                    var inFar = new bool[bones.Length];
                    for (int i = 0; i < bones.Length; i++) if (bones[i] != null && farSet.Contains(bones[i])) inFar[i] = true;
                    var far = new bool[bw.Length];
                    for (int i = 0; i < bw.Length; i++)
                    {
                        var w = bw[i];
                        float on = (inFar[w.boneIndex0] ? w.weight0 : 0) + (inFar[w.boneIndex1] ? w.weight1 : 0) + (inFar[w.boneIndex2] ? w.weight2 : 0) + (inFar[w.boneIndex3] ? w.weight3 : 0);
                        far[i] = on > 0.5f;
                    }
                    farOf[s] = far;
                }
                Vector3[] wv;
                try { wv = Baked(s); } catch { continue; }
                if (wv.Length != sub.Length) continue;
                bool shown = Shown(s);
                if (shown)
                    for (int i = 0; i < wv.Length; i++)
                    {
                        if (!sub[i]) continue;
                        Vector3 d = wv[i] - C; float al = Vector3.Dot(d, ax);
                        if (al > -0.025f && al < 0.025f) { rs += (d - ax * al).magnitude; rn++; }
                    }
                work.Add((s, m, wv, sub, shown));
            }
            float r0 = rn > 0 ? Mathf.Clamp(rs / rn, 0.02f, forceCut != null ? 0.24f : 0.12f) : (forceCut != null ? 0.14f : 0.045f);
            // the ragged line: up to +-0.45 r0 along the bone, round the limb by noise (a head: at its joint, by weights only)
            float Rag(Vector3 d)
            {
                if (head) return -9f;
                float az = Mathf.Atan2(Vector3.Dot(d, e2), Vector3.Dot(d, e1));
                float n1 = Mathf.PerlinNoise(Mathf.Cos(az) * 1.4f + seed, Mathf.Sin(az) * 1.4f + seed * 0.5f) - 0.5f;
                float n2 = Mathf.PerlinNoise(Mathf.Cos(az) * 4.5f + seed * 1.3f, Mathf.Sin(az) * 4.5f) - 0.5f;
                return r0 * (n1 * 0.9f + n2 * 0.35f);
            }

            var piece = new GameObject("Gore limb " + cut.name);
            LastPiece = piece;
            piece.transform.SetPositionAndRotation(C, cut.rotation);
            var inv = piece.transform.worldToLocalMatrix;
            var bounds = new Bounds(); bool hasBounds = false;
            var stumpEdge = new List<Vector3>(); var pieceEdge = new List<Vector3>();
            var report = new List<string>();
            foreach (var w in work)
            {
                var limb = new bool[w.sub.Length]; int nl = 0;
                farOf.TryGetValue(w.s, out var farV);
                for (int i = 0; i < limb.Length; i++)
                {
                    if (!w.sub[i]) continue;
                    Vector3 d = w.wv[i] - C;
                    if ((farV != null && farV[i]) || Vector3.Dot(d, ax) > Rag(d)) { limb[i] = true; nl++; }
                }
                if (nl == 0) continue;
                if (w.shown)
                {
                    // the torn edges: what is left either side of the triangles that go across the line
                    for (int sm = 0; sm < w.m.subMeshCount; sm++)
                    {
                        var t = w.m.GetTriangles(sm);
                        for (int k = 0; k < t.Length; k += 3)
                        {
                            bool a = limb[t[k]], bb = limb[t[k + 1]], c = limb[t[k + 2]];
                            if (a == bb && bb == c) continue;
                            for (int j = 0; j < 3; j++) (limb[t[k + j]] ? pieceEdge : stumpEdge).Add(w.wv[t[k + j]]);
                        }
                    }
                    // the falling piece: the limb's triangles, frozen as they are now
                    var lv = new Vector3[w.wv.Length];
                    for (int i = 0; i < lv.Length; i++) lv[i] = inv.MultiplyPoint3x4(w.wv[i]);
                    var pm = new Mesh { name = w.m.name + " piece", indexFormat = w.m.indexFormat };
                    pm.vertices = lv; pm.uv = w.m.uv;
                    pm.subMeshCount = w.m.subMeshCount;
                    for (int sm = 0; sm < w.m.subMeshCount; sm++) pm.SetTriangles(w.m.GetTriangles(sm), sm, false);
                    GoreMesh.Drop(pm, limb, true);
                    pm.RecalculateNormals(); pm.RecalculateTangents(); pm.RecalculateBounds();
                    var child = new GameObject(w.s.name);
                    child.transform.SetParent(piece.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = pm;
                    child.AddComponent<MeshRenderer>().sharedMaterials = w.s.sharedMaterials;
                    for (int i = 0; i < lv.Length; i++)
                    {
                        if (!limb[i]) continue;
                        if (!hasBounds) { bounds = new Bounds(lv[i], Vector3.zero); hasBounds = true; } else bounds.Encapsulate(lv[i]);
                    }
                }
                int gone = GoreMesh.Drop(w.m, limb, false);
                report.Add($"{w.s.name} {gone}{(w.shown ? "" : " (hidden lod)")}");
            }
            if (!hasBounds) { UnityEngine.Object.Destroy(piece); Plugin.Log.LogInfo($"[Gore] cut at {cut.name}: no skin there [{string.Join(", ", report)}]"); return false; }
            b.Cut.Add(cut);

            // 1.0.2 (user: an old stump floated in the air after a second cut higher up the limb): what hung on the bones below the cut
            // (earlier stumps / cut faces of this mod, wounds / gushes of the blood side) goes with the piece
            int moved = 0;
            foreach (var m in b.Made)
            {
                if (m == null) continue;
                var par = m.transform.parent;
                if (par == null || !below.Contains(par)) continue;
                if (par == cut && !head && Vector3.Dot(m.transform.position - C, ax) <= 0f) continue;
                m.transform.SetParent(piece.transform, true); moved++;
            }
            // 1.0.32: rigid things on the bones below (a watch, wrist / hand gear) go with the piece too.
            // 1.0.35 (user: after a whole head explode the body could not be hit any more, looting the helmet glitched): those are the
            // GAME's objects (item views the player / loot pool keep lists of). 1.0.32 moved them onto the piece and the head explode
            // destroyed it, so every later hit threw in EFT's ShotReactions (destroyed renderer) and the loot pool broke. Now the piece
            // gets a copy of the mesh and the original is only hidden (forceRenderingOff), never moved or destroyed.
            int rigid = 0;
            var mpbR = new MaterialPropertyBlock();
            foreach (var mr in cut.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || Ours(mr.transform) || mr.transform.IsChildOf(piece.transform)) continue;
                if (mr.forceRenderingOff || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;   // already hidden (knocked-off gear copies)
                if (!head && mr.transform.parent == cut && Vector3.Dot(mr.bounds.center - C, ax) <= 0f) continue;
                if (mr.transform.name.StartsWith("Base Human")) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                var cp = new GameObject(mr.name + " (gore copy)");
                cp.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation);
                cp.transform.localScale = mr.transform.lossyScale;
                cp.transform.SetParent(piece.transform, true);
                cp.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var cr = cp.AddComponent<MeshRenderer>();
                cr.sharedMaterials = mr.sharedMaterials;
                mr.GetPropertyBlock(mpbR); if (!mpbR.isEmpty) cr.SetPropertyBlock(mpbR);
                HiddenGear.Hide(mr, ((Component)p).transform);
                rigid++;
            }
            if (rigid > 0 || extra.Count > 0) Plugin.Log.LogInfo($"[Gore] cut: also the skins [{string.Join(", ", extra)}], rigid pieces moved {rigid}");
            Blood.LimbOff(p, below, head ? null : cut, C, ax);

            // the torn ends: the stump hangs on the cut bone (it moves with what is left of the limb), the other on the piece
            var stump = Stump.Build("Gore stump", head ? cut.parent : cut, stumpEdge, C, ax, r0, seed, out float rad);
            b.Made.Add(stump);
            Stump.Build("Gore cut face", piece.transform, pieceEdge, C, -ax, r0, seed + 11f, out _);

            Blood.Wound(p, head ? cut.parent : cut, C, ax, rad, true);

            Vector3 vel = dir.normalized * 1.5f * push + Vector3.up * (0.8f + 0.4f * (push - 1f));
            // 1.0.67: the piece keeps the speed its ragdoll parts had (a limb flung back first flies on, it does not stop dead)
            {
                Vector3 sum = Vector3.zero; int nv = 0;
                foreach (var t in below) { var rb = t != null ? t.GetComponent<Rigidbody>() : null; if (rb != null && !rb.isKinematic) { sum += rb.velocity; nv++; } }
                if (nv > 0) vel += Vector3.ClampMagnitude(sum / nv, 14f);
            }
            Vector3 spin = UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(90f, 250f) * Mathf.Sqrt(push);
            if (Plugin.LimbPhysics.Value)
            {
                // 1.0.2: real physics (a capsule along the limb that ignores its own body: the snag that made 0.9.0 drop physics)
                LimbBody.Make(piece, p, bounds, piece.transform.InverseTransformDirection(ax), rad, vel, spin);
            }
            else
            {
                // the piece falls without physics (a collider snagged on the ragdoll and left it hanging in the air)
                var fall = piece.AddComponent<Fall>();
                fall.Middle = bounds.center;
                fall.Along = piece.transform.InverseTransformDirection(ax);
                fall.Rest = rad * 0.9f;
                fall.Velocity = vel;
                fall.Spin = spin;
            }
            UnityEngine.Object.Destroy(piece, 600f);

            Limb.Drop(b, below);   // 1.0.30: the meat + bone inside go with the limb (the stump has its own)
            // shots go through where the limb was (the stump's own part of the bone keeps its collider)
            int off = 0;
            foreach (var c in cut.GetComponentsInChildren<Collider>(true))
                if (c.enabled && (head || !IsPartOf(c.transform, cut) || Vector3.Dot(c.bounds.center - C, ax) > 0f)) { c.enabled = false; off++; }
            Plugin.Log.LogInfo($"[Gore] cut {p.Profile?.Nickname} at {cut.name} {tpos * 100f:0}% along (hit {hit.name}), limb radius {rad:0.000}, edges {stumpEdge.Count}/{pieceEdge.Count}, colliders off {off}, moved to the piece {moved}, triangles out per skin [{string.Join(", ", report)}]");
            return true;
        }

        // a collider object that belongs to the bone itself (on it, or a child that is not another bone)
        static bool IsPartOf(Transform c, Transform bone)
        {
            for (var t = c; t != null; t = t.parent)
            {
                if (t == bone) return true;
                if (t.name.StartsWith("Base Human")) return false;
            }
            return false;
        }

        // ---------------- upkeep ----------------

        // is there a hole already at 'at' (within its radius x share)?
        // how many shots so far landed within 'reach' of 'at' (bone: only those on that bone)
        internal static int HitsNear(GoreBody b, Vector3 at, float reach, Transform bone = null)
        {
            int n = 0;
            foreach (var h in b.Hits)
                if (h.bone != null && (bone == null || h.bone == bone) && (h.bone.TransformPoint(h.local) - at).sqrMagnitude < reach * reach) n++;
            return n;
        }

        // 1.0.29: plain hole bowls inside an opening or touching its edge (within r + margin) go
        internal static int ClearBowls(GoreBody b, Vector3 at, float r, float margin = 0.04f)
        {
            if (b == null) return 0;
            int n = 0;
            for (int i = b.Bowls.Count - 1; i >= 0; i--)
            {
                var (go, hr) = b.Bowls[i];
                if (go == null) { b.Bowls.RemoveAt(i); continue; }
                float lim = r + hr + margin;
                if ((go.transform.position - at).sqrMagnitude > lim * lim) continue;
                b.Made.Remove(go); UnityEngine.Object.Destroy(go); b.Bowls.RemoveAt(i); n++;
            }
            return n;
        }

        internal static bool HoleNear(GoreBody b, Vector3 at, float share)
        {
            foreach (var h in b.Holes)
                if (h.bone != null && (h.bone.TransformPoint(h.local) - at).sqrMagnitude < h.r * share * h.r * share) return true;
            return false;
        }

        internal static void Tick()
        {
            if (Time.time < nextClean) return;
            nextClean = Time.time + 10f;
            var gone = new List<Player>();
            foreach (var kv in bodies) if (kv.Key == null) gone.Add(kv.Key);
            foreach (var p in gone)
            {
                foreach (var m in bodies[p].Copies.Values) if (m != null) UnityEngine.Object.Destroy(m);
                bodies.Remove(p);
            }
        }
    }
}
