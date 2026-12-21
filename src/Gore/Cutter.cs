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
        public InsideMerge.State Insides;   // 1.2.91.34: its ribs / organs drawn merged while left alone
        public readonly Dictionary<SkinnedMeshRenderer, Mesh> Copies = new Dictionary<SkinnedMeshRenderer, Mesh>();
        // 1.0.91: copies made ahead (before any hit), with the game's own mesh to give back if the body goes far away uncut
        public readonly Dictionary<SkinnedMeshRenderer, Mesh> Prepared = new Dictionary<SkinnedMeshRenderer, Mesh>();
        public readonly List<GameObject> Made = new List<GameObject>();
        public readonly HashSet<Transform> Cut = new HashSet<Transform>();
        public bool InsideShown;   // 1.2.91.19: its skins and clothes draw their inside as flesh
        public MeatMesh.Body Meat;   // 1.2.91.19: the shaped meat
        public bool Halved;   // 1.0.40: cut in half as two ragdolls
        public Transform HalfRoot;   // 1.2.87: the upper half's first ragdoll bone (a rebuilt ragdoll gets its waist joint freed again)
        public bool Through;   // 1.0.76: head shot clean through
        public Head.Open Head;
        public Torso.Open Torso;
        public readonly Dictionary<Transform, Limb.Ins> Limbs = new Dictionary<Transform, Limb.Ins>();   // 1.0.30: meat + bone inside hit limbs
        // holes so far: bone + local point + radius (a new hit inside one makes no new hole)
        public readonly List<(Transform bone, Vector3 local, float r)> Holes = new List<(Transform, Vector3, float)>();
        public readonly Dictionary<int, int> HoleRoot = new Dictionary<int, int>(), HoleExt = new Dictionary<int, int>();   // 1.1.9: extensions
        // 1.0.29: the plain holes' flesh bowls, so an opening made over / beside them takes them away (red impact holes on the cut, user)
        public readonly List<(GameObject go, float r)> Bowls = new List<(GameObject, float)>();
        public float NextGore, NextHead;   // 1.2.49: the head has its own (pellets on the chest no longer swallow those on the head)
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
        internal static IEnumerable<GoreBody> AllBodies() => bodies.Values;   // 1.2.91.34
        static readonly List<BodyRenderer> brs = new List<BodyRenderer>(16);
        static Mesh bake;
        static float nextClean;
        static FieldInfo fVrCam; static bool vrLooked;

        internal static Transform Eye()
        {
            if (!vrLooked) { vrLooked = true; var g = Atsuko.BloodFlow.ModFind.Type("TarkovVR.VRGlobals"); fVrCam = g != null ? HarmonyLib.AccessTools.Field(g, "VRCam") : null; }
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
        internal static bool IsHalved(Player p) => p != null && bodies.TryGetValue(p, out var hb) && hb.Halved;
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
                        if (r is SkinnedMeshRenderer s && s != null && !list.Contains(s) && (gear || !GearR(s))) list.Add(s);
            // 1.0.32: skinned meshes on the body the list leaves out (the hands mesh: forearms and hands were never cut)
            try
            {
                foreach (var s in ((Component)p).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (s != null && !list.Contains(s) && (gear || !GearR(s)) && !Ours(s.transform) && (Flags(s) & 2) == 0 && s.sharedMesh != null) list.Add(s);
            }
            catch { }
            return list;
        }

        // gear drawn with the body (armour AR_, chest rigs CR_, backpacks BP_ ...: two capital letters and '_') is left whole
        internal static bool Gear(string n) => n.Length > 3 && char.IsUpper(n[0]) && char.IsUpper(n[1]) && n[2] == '_';

        // 1.0.94: Unity's .name makes a new string per call; the per-frame / per-0.1 s paths ask these once per renderer.
        // bit 1 = gear, bit 2 = ours ("(gore"), bit 4 = head or helmet
        static readonly Dictionary<Renderer, byte> nameFlags = new Dictionary<Renderer, byte>();
        internal static byte Flags(Renderer r)
        {
            if (nameFlags.TryGetValue(r, out byte f)) return f;
            if (nameFlags.Count > 30000) nameFlags.Clear();
            string n = r.name;
            f = (byte)((Gear(n) ? 1 : 0) | (n.Contains("(gore") ? 2 : 0)
                | (n.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("helmet", StringComparison.OrdinalIgnoreCase) >= 0 ? 4 : 0));
            nameFlags[r] = f;
            return f;
        }
        internal static bool GearR(Renderer r) => (Flags(r) & 1) != 0;

        // 1.0.94: the prepare step looked up every nearby bot's skins (a search of its whole object tree) 10 times a second;
        // now a bot's list is kept 3 s
        static readonly Dictionary<Player, (float at, List<SkinnedMeshRenderer> l)> skinCache = new Dictionary<Player, (float, List<SkinnedMeshRenderer>)>();
        static List<SkinnedMeshRenderer> SkinsCached(Player p)
        {
            float now = Time.time;
            if (skinCache.TryGetValue(p, out var c) && now - c.at < 3f) return c.l;
            if (skinCache.Count > 200) { var dead = new List<Player>(); foreach (var k in skinCache.Keys) if (k == null || now - skinCache[k].at > 10f) dead.Add(k); foreach (var k in dead) skinCache.Remove(k); }
            var l = Skins(p, true);
            skinCache[p] = (now, l);
            return l;
        }

        static Mesh Own(GoreBody b, SkinnedMeshRenderer s, bool ahead = false)
        {
            if (b.Copies.TryGetValue(s, out var m))
            {
                // 1.0.91: a copy made ahead is used now: it gets its inside (not made ahead: an extra animated body for every bot)
                if (!ahead && b.Prepared.Remove(s) && m != null) Inside(b, s);
                return m;
            }
            var src = s.sharedMesh;
            if (src == null) return null;
            if (!src.isReadable) { Plugin.Detail($"[Gore] {s.name}: mesh '{src.name}' not readable, left whole"); b.Copies[s] = null; return null; }
            var orig = origOf.TryGetValue(src, out var o0) && o0 != null ? o0 : src;   // 1.3.0.4: a copy of our copy still knows the game's mesh
            m = UnityEngine.Object.Instantiate(src);
            origOf[m] = orig;
            m.name = src.name + " (gore)";
            s.sharedMesh = m;
            b.Copies[s] = m;
            if (ahead) b.Prepared[s] = src;
            else Inside(b, s);
            return m;
        }

        // 1.0.91 (log: the first hit on a body 40-57 ms, the next ones 6-8 ms: the first one copies each mesh it touches):
        // the drawn meshes of bots near you are copied ahead, one per frame, while no gore steps are waiting. A body that goes far
        // away without being cut gets the game's own meshes back (memory).
        static float nextPrep;
        static readonly List<Player> prepList = new List<Player>();
        internal static void TickPrepare()
        {
            float range = Plugin.PrepareRange.Value;
            if (range <= 0f || VcLink.Busy || Time.time < nextPrep) return;
            nextPrep = Time.time + 0.1f;
            // perf branch: a mesh copied ahead gets its channels read ahead too, one a step (its first hole then writes from the kept
            // copy: log of 1.1.20 had first writes up to 6.9 ms on the main thread, kept ones 1.4-2.8)
            while (preloadQ.Count > 0)
            {
                var (pb, pm) = preloadQ.Dequeue();
                if (pm == null || pb == null || pb.sharedMesh != pm) continue;
                var pw = System.Diagnostics.Stopwatch.StartNew();
                bool did;
                try { did = GoreMesh.Preload(pm); } catch (Exception ex) { Plugin.Log.LogWarning("[Gore] read ahead: " + ex.Message); did = false; }
                if (did) { Preloaded++; double pms = pw.Elapsed.TotalMilliseconds; if (pms >= 3.0 && prepLogged++ < 80) Plugin.Detail($"[Gore] read {pb.name} ahead: {pms:0.0} ms ({pm.vertexCount} vertices)"); return; }
            }
            var gw = Comfort.Common.Singleton<GameWorld>.Instance;
            var eye = Eye();
            if (gw == null || eye == null || gw.AllAlivePlayersList == null) return;
            Vector3 e = eye.position;
            // give back: far, never cut
            foreach (var kv in bodies)
            {
                var b = kv.Value;
                if (b.Prepared.Count == 0 || kv.Key == null) continue;
                if ((((Component)kv.Key).transform.position - e).sqrMagnitude < (range + 20f) * (range + 20f)) continue;
                foreach (var pr in b.Prepared)
                {
                    if (pr.Key != null && b.Copies.TryGetValue(pr.Key, out var cm))
                    {
                        if (pr.Key.sharedMesh == cm) pr.Key.sharedMesh = origOf.TryGetValue(cm, out var og) && og != null ? og : pr.Value;
                        if (cm != null) origOf.Remove(cm);
                        GoreMesh.Forget(cm);
                        if (cm != null) UnityEngine.Object.Destroy(cm);
                    }
                    b.Copies.Remove(pr.Key);
                }
                b.Prepared.Clear();
                return;   // one body a step
            }
            // copy one drawn mesh of the nearest bot in range that still has an uncopied one
            prepList.Clear(); prepList.AddRange(gw.AllAlivePlayersList);
            Player best = null; float bd = range * range; SkinnedMeshRenderer bs = null;
            foreach (var p in prepList)
            {
                if (p == null || p.IsYourPlayer) continue;
                float d = (((Component)p).transform.position - e).sqrMagnitude;
                if (d >= bd) continue;
                bodies.TryGetValue(p, out var b);
                SkinnedMeshRenderer want = null;
                foreach (var s in SkinsCached(p))
                {
                    if (s == null || s.sharedMesh == null || !Shown(s) || LaterLod(s)) continue;
                    if (b != null && b.Copies.ContainsKey(s)) continue;
                    if ((Flags(s) & 4) != 0) continue;
                    if (BodyCopy.HolesOn && BodyCopy.WouldSwap(s)) continue;   // 1.1.14: holed and cut by the shader, no copy needed
                    want = s; break;
                }
                if (want == null) continue;
                best = p; bd = d; bs = want;
            }
            if (best == null) return;
            var w = System.Diagnostics.Stopwatch.StartNew();
            Mesh own;
            try { own = Own(Get(best), bs, true); } catch (Exception ex) { Plugin.Log.LogWarning("[Gore] prepare: " + ex.Message); return; }
            if (own != null && Plugin.ReadAhead.Value) preloadQ.Enqueue((bs, own));
            double ms = w.Elapsed.TotalMilliseconds;
            if (ms >= 3.0 && prepLogged++ < 80) Plugin.Detail($"[Gore] prepared {bs.name} on {best.Profile?.Nickname} ahead: {ms:0.0} ms ({bs.sharedMesh.vertexCount} vertices)");
        }
        static int prepLogged, splitLogged, slowLogged;
        static readonly Queue<(SkinnedMeshRenderer, Mesh)> preloadQ = new Queue<(SkinnedMeshRenderer, Mesh)>();
        internal static int Preloaded;

        // 1.0.16 (user idea): the body seen from inside (through a hole) was see-through: the body's mesh is drawn again with only
        // its back faces, as flesh. Shares the cut mesh (so it has the same holes), follows the body's own shown / hidden state.
        static void Inside(GoreBody b, SkinnedMeshRenderer s)
        {
            if (!Plugin.InsidePaint.Value || Plugin.Flesh == null) return;
            // 1.2.61 (user: a blown off limb's outline stayed, red meat inside): a skin whose limb was cut by the shader still holds the
            // limb's triangles; this back-face copy has no shader cut, so it drew the whole limb again as flesh (made later, when a shot
            // measured another limb: Limb.Ensure -> LimbSkin -> Own). Such a skin gets no inside (BodyCopy.CanCut keeps the other order).
            if (BodyCopy.HasCuts(s)) { if (insideSkipped++ < 6) Plugin.Detail($"[Gore] {s.name}: no inside layer (a limb of it is cut by the shader)"); return; }
            // 1.2.91.19: drawn by the body shader itself when it can (one skinned mesh less, and limbs can still come off by the shader)
            if (!s.name.ToLowerInvariant().Contains("head") && BodyCopy.ShowInside(s, 2)) return;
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
                if (insideMat == null) { insideMat = FleshMat(2, 0.05f); OwnedMesh.FleshMade.Remove(insideMat); }   // 1.2.84: shared, never freed with one object
                int n = Mathf.Max(1, s.sharedMesh.subMeshCount);
                var mats = new Material[n];
                for (int i = 0; i < n; i++) mats[i] = insideMat;
                r.sharedMaterials = mats;
                go.AddComponent<InsideFollow>().Init(s, r);
                b.Made.Add(go);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] body inside: " + e.Message); }
        }
        // 1.2.91.19 (user: opened bodies look transparent in places): shader holes make no mesh copy, so those bodies had no inside at
        // all: past the meat you looked through the far side of the clothes. Every skin and garment of the body, not only the holed one
        // (the trousers behind a belly opening); heads keep their own way (mouth and eyes would show red)
        static void InsidesOf(Player p, GoreBody b)
        {
            if (b.InsideShown || !Plugin.InsidePaint.Value || !BodyCopy.HolesOn) return;
            b.InsideShown = true;
            int n = 0, not = 0;
            foreach (var s in Skins(p))
            {
                if (s == null || s.name.ToLowerInvariant().Contains("head")) continue;
                if (BodyCopy.ShowInside(s, 1)) n++; else not++;
            }
            Plugin.Detail($"[Gore] insides drawn on {p.Profile?.Nickname}: {n} skins / clothes by the body shader, {not} not");
        }

        static Material insideMat; static int insideSkipped;

        // 1.0.55 (users: "SkinnedMeshRenderer: Rendering stopped ... mesh data size and vertex stride" still on 1.0.54): a skinned
        // renderer that has drawn a mesh keeps its skinning buffers sized for that vertex count; when a clean cut adds vertices it
        // refuses to draw (every frame). Proven in the Unity 2022.3.43 editor with GPU skinning: re-assigning the mesh, or even a
        // fresh mesh object, still fails; switching the renderer off and on (its buffers rebuilt) draws with 0 errors. Done for the
        // renderer and its inside copy; a renderer that is off now rebuilds when it is next switched on.
        internal static void Rebind(SkinnedMeshRenderer s, Mesh m, bool whole = false)
        {
            try
            {
                Refresh(s, whole);
                foreach (Transform c in s.transform)
                    if (c.name.EndsWith("(gore inside)") && c.GetComponent<SkinnedMeshRenderer>() is SkinnedMeshRenderer r) Refresh(r);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] rebind: " + e.Message); }
        }

        static void Refresh(SkinnedMeshRenderer r, bool whole = false)
        {
            if (r == null || !r.enabled) return;
            // 1.2.91.35 (user's raids: 4,000-9,700 "SkinnedMeshRenderer: Rendering stopped" warnings, all from shot heads whose mesh was
            // rewritten, and those heads were not drawn): switching the renderer off and on fixed 14 of 49 in the in-game test,
            // switching its object off and on fixed 49 of 49. Heads only (whole = true from HeadMorph): the (gore inside) copies under it are switched along with it.
            var g = r.gameObject;
            if (whole && g.activeSelf) { g.SetActive(false); g.SetActive(true); }
            else { r.enabled = false; r.enabled = true; }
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
                    near = far <= 0f || eye == null || (src.bounds.center - eye.position).sqrMagnitude < far * far || Atsuko.BloodFlow.ScopeReach.Far(src.bounds.center);   // 1.1.3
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
        internal static List<SkinnedMeshRenderer> MeatSkins(Player p) => Skins(p);   // 1.2.91.19 (MeatMesh)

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

        // 1.2.91.15 (user: hitches when a round lands): within one hit (Shots.Apply) a skin is baked once and the vertices reused
        // (the exit search, the hole cut and the gash all baked the same skins again: a full bake and a new 40 KB array each). The pose
        // cannot change inside one call. A skin whose vertex count changed since (a clean cut in the same hit) is baked again. Nothing
        // writes into the array (GoreMesh reads it only).
        static readonly Dictionary<SkinnedMeshRenderer, Vector3[]> bakeScope = new Dictionary<SkinnedMeshRenderer, Vector3[]>();
        static int bakeDepth;
        internal static int BakesSaved, BakesMade;
        internal static void BakeScopeBegin() { bakeDepth++; }
        internal static void BakeScopeEnd() { if (--bakeDepth <= 0) { bakeDepth = 0; bakeScope.Clear(); } }
        static Vector3[] Baked(SkinnedMeshRenderer s)
        {
            if (bakeDepth > 0 && bakeScope.TryGetValue(s, out var cv) && cv != null && s.sharedMesh != null && cv.Length == s.sharedMesh.vertexCount) { BakesSaved++; return cv; }
            var fresh = BakedNow(s);
            if (bakeDepth > 0) bakeScope[s] = fresh;
            return fresh;
        }
        static Vector3[] BakedNow(SkinnedMeshRenderer s)
        {
            BakesMade++;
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
            OwnedMesh.FleshMade.Add(m);   // 1.2.84: freed with the object it goes on (OwnedMesh.OwnRenderer)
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

        static readonly Dictionary<Renderer, bool> laterLod = new Dictionary<Renderer, bool>();
        // true for a renderer in a LOD level after the first (cut in later frames)
        static bool LaterLod(Renderer s)
        {
            if (laterLod.TryGetValue(s, out bool v)) return v;
            v = false;
            var g = s.GetComponentInParent<LODGroup>();
            if (g != null)
            {
                var lods = g.GetLODs();
                for (int i = 1; i < lods.Length && !v; i++) foreach (var rr in lods[i].renderers) if (rr == s) { v = true; break; }
                if (lods.Length > 0) foreach (var rr in lods[0].renderers) if (rr == s) { v = false; break; }
            }
            else
            {
                string nm = s.name.ToLowerInvariant();
                int k = nm.LastIndexOf("lod");
                v = k >= 0 && k + 3 < nm.Length && nm[k + 3] >= '1' && nm[k + 3] <= '9';
            }
            if (laterLod.Count > 4000) laterLod.Clear();
            laterLod[s] = v;
            return v;
        }

        // 1.2.91.11: drawn skin / clothes really opened (a shader hole made, a mesh cut done or started); callers compare before / after
        internal static int Opened;
        internal static Vector3 Hole(Player p, Vector3 at, Vector3 n, Transform bone, float r, bool open = false, float wall = 0.014f, float gearDepth = 0.1f, bool wound = true, bool bowl = true, bool shader = false)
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
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var hidden = new List<SkinnedMeshRenderer>();
            var shownGear = new List<SkinnedMeshRenderer>();
            var hw = new ThreadCuts.Wait();   // 1.0.93: this hole's background cuts still running (the bowl waits for them)
            void CutOne(SkinnedMeshRenderer s, bool gear, Vector3 at, Vector3 n, bool shown, bool later = false, Action again = null)
            {
                // 1.0.72 "Cut through bulky gear": gear standing well off the body is cut too (searched further out, cut deeper and wider)
                bool bulky = gear && Plugin.GearThrough.Value;
                float reach = bulky ? Mathf.Clamp(Plugin.GearReach.Value, 0.1f, 0.5f) : 0f;
                float sDepth = gear ? Mathf.Max(0.2f, reach + 0.05f) : 0.12f;
                // 1.0.89 (user: still stutter; log: openings 30-90 ms in the skin / gear cut): a mesh the shot line does not come near
                // (head, mask, trousers on a chest hit) is skipped before its skin is baked (a bake each, every hit)
                var near = s.bounds; near.Expand(Mathf.Max(r * 3f, 0.08f));
                if (!near.IntersectRay(new Ray(at + n * sDepth, -n), out float nd) || nd > 2f * sDepth) { if (shown) report.Add($"{s.name} missed"); return; }
                Atsuko.BloodFlow.ShaderCensus.Cut(s, gear);   // 1.1.10 material census (log only)
                // 1.1.11 prototype: a renderer drawn with the own body copy gets a shader hole instead of a mesh cut
                if ((!headShot || Plugin.HeadShaderCuts.Value) && BodyCopy.TryHole(s, at, n, r, sDepth, open, shader))
                {
                    if (BodyCopy.LastMade && shown && !gear) { Opened++; if (open || r > 0.025f) InsidesOf(p, b); }   // 1.2.91.11
                    if (shown) report.Add($"{s.name} {(BodyCopy.LastMade ? "shader hole" : "shader hole out of reach")}"); return;
                }   // 1.1.24: heads not by the shader unless "Shader holes: heads too"
                // 1.0.91: baked and searched before the copy is made (a missed mesh no longer gets copied)
                double c0 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                if (s.sharedMesh == null || !s.sharedMesh.isReadable) { Own(b, s); return; }
                var wv = Baked(s);
                double c1 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                var m = s.sharedMesh;
                // 1.0.85: corners first; a coarse mesh whose corners all lie off the line: the line against its triangles.
                // 1.0.88 (user: stutter while cutting): the triangle search only for gear (skin / clothes are fine-meshed), and only
                // when the shot line passes through the mesh's box (it ran on every missed mesh: 6-10 per hit, each copying all triangles)
                if (!GoreMesh.SurfaceAlong(wv, at, n, Mathf.Max(r * 0.6f, 0.012f), sDepth, out var sp)
                    && !(gear && s.bounds.IntersectRay(new Ray(at + n * sDepth, -n), out float bd) && bd <= 2f * sDepth
                         && GoreMesh.SurfaceAlongTris(m, wv, at, n, sDepth, out sp)))
                { if (shown) report.Add($"{s.name} missed"); return; }
                if (gear && Vector3.Dot(sp - at, n) > (bulky ? reach : Mathf.Max(0.08f, gearDepth - 0.02f))) { if (shown) report.Add($"{s.name} (gear) too far"); return; }
                double c2 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                m = Own(b, s);
                if (m == null || m.vertexCount != wv.Length) return;
                int vc0 = m.vertexCount;
                double c3 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                GoreMesh.TRefine = GoreMesh.TClip = GoreMesh.TWrite = 0; int hits0 = GoreMesh.CacheHits;
                float gDepth = bulky ? Mathf.Max(gearDepth, Vector3.Dot(sp - at, n) + 0.06f) : gearDepth;
                float gR = bulky ? Mathf.Max(r * 1.4f, 0.025f) : Mathf.Max(r * 1.2f, 0.018f);
                // 1.0.31: clean cuts (triangles split along the edge) everywhere but the head (its blow's flaps read the dropped triangles)
                bool clean = Plugin.CleanCuts.Value && !headShot;
                float rough = Plugin.CutRough.Value;
                // 1.0.92 (log: refine + clip = 77% of cutting time; gear holes up to 37 ms): a drawn gear hole that already waits for
                // the next frames is refined and cut on a background thread; the mesh is written when that is done (1-2 frames later)
                // 1.0.93 (log: skin / clothes holes 2.6 ms median but 138 over 16 ms, worst 76, refine 67%): the drawn skin / clothes
                // holes too. Their surface point is known now (fit + bowl place as before); the flesh bowl stays hidden until written.
                bool bgGear = later && gear && clean && Plugin.GearThread.Value;
                bool bgSkin = !gear && shown && clean && Plugin.SkinThread.Value;
                // 1.0.94 (log: hidden lod holes 4.1 ms median, worst 58, in the frames after a hit): the lower detail levels too
                bool bgHidden = !shown && clean && Plugin.SkinThread.Value;
                if (bgGear || bgSkin || bgHidden)
                {
                    var hwk = gear || !shown ? null : hw;   // only drawn skin cuts hold the flesh bowl back
                    if (!later && shown)
                    {
                        // the bowl / fit as the old code did for a cut skin (the cut itself comes a frame or two later)
                        report.Add($"{s.name} (background)");
                        fit.AddRange(wv);
                        float o = Vector3.Dot(sp - at, n);
                        if (o > bowlOut) { bowlOut = o; bowlAt = sp; }
                    }
                    if (ThreadCuts.Busy(s))
                    {
                        // a cut on this renderer is still running: this one waits for it (it is then cut from the start)
                        if (again != null) { hwk?.Add(); ThreadCuts.After(s, () => { hwk?.Done(); again(); }); }
                        return;
                    }
                    GoreMesh.NoRefine = !shown;
                    GoreMesh.CutJob job;
                    try { job = gear ? GoreMesh.BeginTube(m, wv, sp, n, gR, gDepth, seed, rough) : GoreMesh.BeginHole(m, wv, sp, r, seed, rough); }
                    finally { GoreMesh.NoRefine = false; }
                    if (job == null) return;
                    if (shown && !gear && !later) Opened++;   // 1.2.91.11: a drawn skin / clothes cut on its way (written 1-2 frames later)
                    double mainA = GoreMesh.Clock.Elapsed.TotalMilliseconds - c0;
                    string who = p.Profile?.Nickname;
                    string kind = !shown ? "hidden lod" : gear ? "gear" : "skin";
                    hwk?.Add();
                    ThreadCuts.Start(s, job, j =>
                    {
                        try
                        {
                            double e0 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                            int gc0 = GC.CollectionCount(0);
                            if (s == null || m == null || s.sharedMesh != m) return;
                            if (j.Error != null) { Plugin.Log.LogWarning($"[Gore] background {kind} cut on {s.name}: {j.Error.Message}"); return; }
                            int g2 = GoreMesh.End(j);
                            if (g2 < 0)
                            {
                                // something else cut this mesh meanwhile (a lower-LOD job or an older path): cut it again from the start
                                ThreadCuts.Stale++;
                                if (again != null) { hwk?.Add(); VcLink.Soon($"{kind} hole again", () => { hwk?.Done(); again(); }); }
                                return;
                            }
                            if (m.vertexCount != vc0) Rebind(s, m);
                            double mainB = GoreMesh.Clock.Elapsed.TotalMilliseconds - e0;
                            bool gc = GC.CollectionCount(0) != gc0;
                            string split = $"(main {mainA + mainB:0.0} ms: bake {c1 - c0:0.0}, find {c2 - c1:0.0}, copy {c3 - c2:0.0}, start {j.MsBegin:0.0}, " +
                                $"write {j.MsWrite:0.0}{(GoreMesh.CacheHits > hits0 ? " kept" : "")}, rebind {mainB - j.MsWrite:0.0}{(gc ? ", memory cleanup ran" : "")}; " +
                                $"background refine {j.MsRefine:0.0}, clip {j.MsClip:0.0}, blend {j.MsPrep:0.0}; {ThreadCuts.FramesOf(j)} frame(s) later; {vc0} v)";
                            ThreadCuts.Note(!shown ? 2 : gear ? 0 : 1, mainA + mainB, j.MsRefine + j.MsClip + j.MsPrep, $"{s.name} {split}");
                            // 1.0.93: every cut slow on the main thread is logged (no 300 cap for those); quick ones only the first 300
                            bool slow = mainA + mainB >= 6.0;
                            if ((slow && slowLogged++ < 3000) || (!slow && mainA + mainB + j.MsRefine + j.MsClip >= 3.0 && splitLogged++ < 300))
                                Plugin.Detail($"[Gore] {kind} hole on {who}: {s.name} {g2} {split}");
                        }
                        finally { hwk?.Done(); }
                    });
                    return;
                }
                GoreMesh.NoRefine = !shown;   // 1.0.89: far LOD levels skip the edge refining
                int gone;
                try
                {
                    gone = gear ? (clean ? GoreMesh.CutTubeClean(m, wv, sp, n, gR, gDepth, seed, rough) : GoreMesh.CutTube(m, wv, sp, n, gR, gDepth, seed))
                        : clean ? GoreMesh.CutHoleClean(m, wv, sp, r, seed, rough) : GoreMesh.CutHole(m, wv, sp, r, seed);
                }
                finally { GoreMesh.NoRefine = false; }
                if (m.vertexCount != vc0) Rebind(s, m);   // 1.0.54: the renderer rebuilds its skinning for the new vertex count
                double c4 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                // 1.0.91: where this mesh's time went, when it was slow
                string split = c4 - c0 >= 3.0
                    ? $" ({c4 - c0:0.0} ms: bake {c1 - c0:0.0}, find {c2 - c1:0.0}, copy {c3 - c2:0.0}, refine {GoreMesh.TRefine:0.0}, clip {GoreMesh.TClip:0.0}, write {GoreMesh.TWrite:0.0}{(GoreMesh.CacheHits > hits0 ? " kept" : "")}, rebind {c4 - c3 - GoreMesh.TRefine - GoreMesh.TClip - GoreMesh.TWrite:0.0}; {vc0} v)"
                    : "";
                if (later && split.Length > 0 && splitLogged++ < 300) Plugin.Detail($"[Gore] gear hole on {p.Profile?.Nickname}: {s.name} {gone}{split}");
                if (!shown || later) return;
                if (gone > 0 && !gear) Opened++;   // 1.2.91.11
                report.Add($"{s.name}{(gear ? " (gear)" : "")} {gone}{split}");
                if (gone > 0 && !gear)
                {
                    fit.AddRange(wv);
                    float o = Vector3.Dot(sp - at, n);
                    if (o > bowlOut) { bowlOut = o; bowlAt = sp; }
                }
            }
            foreach (var s in Skins(p, true))
            {
                if (s.bounds.SqrDistance(at) > 0.3f * 0.3f) continue;
                bool gear = Gear(s.name);
                if (gear && headShot) continue;
                // 1.0.88 (user: stutter while cutting): LODs not drawn now (each a full bake + cut) are cut in later frames
                // 1.0.89: the game's LOD groups hide a level without switching its renderer off, so every level counted as shown and
                // was cut in the same frame: only the first level now, the others in the next frames
                if (!Shown(s) || LaterLod(s)) { hidden.Add(s); continue; }
                // 1.0.90: drawn gear (vest, rig, backpack: 20-60 ms each in the hit frame) is cut in the next frames, first in line;
                // only the skin / clothes hole (and the wound under it) is made now
                if (gear && Plugin.GearLater.Value) { shownGear.Add(s); continue; }
                if (!gear && Plugin.SkinThread.Value && Plugin.CleanCuts.Value && !headShot)
                {
                    // 1.0.93: a skin cut that has to wait or be redone is cut again here, from the bone-held hit point
                    Vector3 sa = bone.InverseTransformPoint(at), sn = bone.InverseTransformDirection(n);
                    var ss = s; Action again = null; int tries = 0;
                    again = () =>
                    {
                        if (p == null || bone == null || ss == null) return;
                        if (ThreadCuts.Busy(ss)) { hw.Add(); ThreadCuts.After(ss, () => { hw.Done(); again(); }); return; }
                        if (++tries > 3) return;
                        CutOne(ss, false, bone.TransformPoint(sa), bone.TransformDirection(sn).normalized, true, true, again);
                    };
                    CutOne(s, gear, at, n, true, false, again);
                    continue;
                }
                CutOne(s, gear, at, n, true);
            }
            if (shownGear.Count > 0)
            {
                Vector3 ga = bone.InverseTransformPoint(at), gn = bone.InverseTransformDirection(n);
                foreach (var gs in shownGear)
                {
                    // 1.0.92: a mesh with a background cut still running waits for it (two holes in one vest go in order)
                    Action run = null; int tries = 0;
                    run = () =>
                    {
                        if (p == null || bone == null || gs == null) return;
                        if (ThreadCuts.Busy(gs)) { ThreadCuts.After(gs, run); return; }
                        if (++tries > 3) return;
                        CutOne(gs, true, bone.TransformPoint(ga), bone.TransformDirection(gn).normalized, true, true, run);
                    };
                    VcLink.Soon("gear hole", run);
                }
                report.Add($"{shownGear.Count} gear next frame(s)");
            }
            if (hidden.Count > 0)
            {
                // where the hole is, held on the bone (the body may move before the later cut)
                Vector3 la = bone.InverseTransformPoint(at), ln = bone.InverseTransformDirection(n);
                foreach (var hs in hidden)
                {
                    // 1.0.94: on the background thread too; a busy renderer waits, a changed mesh is cut again (max 3)
                    Action run = null; int tries = 0;
                    run = () =>
                    {
                        if (p == null || bone == null || hs == null) return;
                        if (ThreadCuts.Busy(hs)) { ThreadCuts.After(hs, run); return; }
                        if (++tries > 3) return;
                        CutOne(hs, GearR(hs), bone.TransformPoint(la), bone.TransformDirection(ln).normalized, false, false, run);
                    };
                    VcLink.Later("hidden lod hole", run);
                }
                report.Add($"{hidden.Count} other lod(s) later");
            }
            double cutMs = watch.Elapsed.TotalMilliseconds;
            if (cutMs >= 4.0) report.Add($"{cutMs:0.0} ms");
            at = bowlAt;
            if (!bowl)
            {
                // the solid head: only the skin is opened, the head's pieces fill it
                b.Holes.Add((bone, bone.InverseTransformPoint(at), r));
                LastHole = null;
                if (wound) Blood.Wound(p, bone, at, n, r, false);
                Plugin.Detail($"[Gore] skin opened r {r:0.000} on {p.Profile?.Nickname} at {bone.name}: [{string.Join(", ", report)}]");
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
            OwnedMesh.Own(go, mesh);   // 1.0.79: freed with the hole
            var bowlR = go.AddComponent<MeshRenderer>(); bowlR.sharedMaterial = FleshMat(0, r);
            bowlR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 1.2.91.14: inside the body, whose own shadow covers it
            OwnedMesh.OwnRenderer(go);   // 1.2.84: its flesh material too
            hw.Show(bowlR);   // 1.0.93: hidden until this hole's background skin cuts are written (at most 1.5 s)
            b.Made.Add(go);
            b.Holes.Add((bone, bone.InverseTransformPoint(at), r));
            if (!open) b.Bowls.Add((go, r));
            LastHole = go;
            if (wound) Blood.Wound(p, bone, at, n, r, false);
            Plugin.Detail($"[Gore] hole r {r:0.000} on {p.Profile?.Nickname} at {bone.name}: triangles out per skin [{string.Join(", ", report)}]");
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
        internal static bool Sever(Player p, Transform hit, Vector3 at, Vector3 dir, float push = 1f, float place = -1f, Transform forceCut = null, Transform forceEnd = null, bool discard = false)
        {
            // 1.0.77 (user report: hitches on head shot kills; log: WHOLE HEAD exploded took 15-49 ms in one frame): discard = the piece is
            // thrown away at once (Head.Explode), so no falling piece is built (no piece meshes / normals / tangents, no gear copies, no cut
            // face, no physics); a head cut also skips baking the hidden lods (every vertex weighted to the head goes, no positions needed)
            if (Plugin.Flesh == null) { Plugin.Log.LogWarning("[Gore] no flesh shader: no cuts"); return false; }
            var swSever = System.Diagnostics.Stopwatch.StartNew(); double msSkins = 0, msPiece = 0;
            int gcSever = GC.CollectionCount(0);   // perf branch: was a memory cleanup inside the cut's time?
            var cut = forceCut ?? CutBone(hit);   // 1.0.39: forceCut = the spine (cut in half)
            if (cut == null) { Plugin.Detail($"[Gore] cut: '{hit.name}' is not on a limb or the head"); return false; }
            // 1.1.1: never on someone still alive (safety net for every caller)
            if (Shots.Living(p)) { Plugin.Detail($"[Gore] cut on {p.Profile?.Nickname}: skipped, still alive"); return false; }
            var b = Get(p);
            InsideMerge.Touch(b);   // 1.2.91.34: the real pieces back (some may go with the limb)
            if (AlreadyOff(b, cut)) { Plugin.Detail("[Gore] cut: already off"); return false; }
            bool head = cut.name.Contains("Head");
            bool headCut = head || cut.name.Contains("Neck");   // 1.1.24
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
            float rs = 0f; int rn = 0; var rList = new List<float>();   // 1.2.88: samples kept for the median
            // 1.0.32 (user: hands / forearms left dangling on a cut arm): the hands mesh is not in the body's renderer list, so it was
            // never cut. Every other skinned mesh on the body counts too (gloves, wrist gear; only what is weighted to the limb goes)
            var skinsAll = Skins(p); var extra = new List<string>();
            foreach (var s in ((Component)p).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (s != null && !skinsAll.Contains(s) && !Ours(s.transform) && !s.name.Contains("(gore")) { skinsAll.Add(s); extra.Add(s.name); }
            // 1.0.32: what hangs on the next joint down (hand, forearm, foot, ...) always goes with the piece, wherever it is (a forearm
            // bent back past the elbow lay on the body's side of the cut line and stayed)
            var farSet = !head && end != null ? new HashSet<Transform>(end.GetComponentsInChildren<Transform>(true)) : null;
            var farOf = new Dictionary<SkinnedMeshRenderer, bool[]>();
            // 1.0.96 (log: limb off median 4.5 ms, worst 71; upper body blast 15 ms): the game's lower detail levels (LODGroup keeps
            // their renderers enabled, so they counted as shown) were baked, copied and even given their own piece mesh on the falling
            // limb in the hit frame. Now they are cut in the next frames, one per step, along the same ragged line held on the cut bone.
            var hiddenLater = new List<SkinnedMeshRenderer>();
            // 1.1.14: renderers drawn by the own body copy are cut by the shader: no mesh copy, no rewrite, no piece mesh worked out (the
            // piece is a bake of the renderer that draws only the limb side); hidden levels just get the same cut
            var shaderWork = new List<(SkinnedMeshRenderer s, Mesh bake, Vector3[] wv, bool[] sub, bool[] far, float[] on)>();
            var shaderQuiet = new List<SkinnedMeshRenderer>();
            var rootT = ((Component)p).transform;
            var unreadable = new List<SkinnedMeshRenderer>();   // 1.3.0.3: modded clothing / gear (mesh not readable): SplitLimbByBones
            foreach (var s in skinsAll)
            {
                if (s.sharedMesh != null && !s.sharedMesh.isReadable) { if (Plugin.LimbModded != null && Plugin.LimbModded.Value) unreadable.Add(s); continue; }
                if ((!headCut || Plugin.HeadShaderCuts.Value) && BodyCopy.CanCut(s))   // 1.1.24: head / neck cuts by mesh again (setting)
                {
                    var sbones = s.bones;
                    if (sbones == null) continue;
                    var sIn = new bool[sbones.Length]; bool sAny = false;
                    for (int i = 0; i < sbones.Length; i++) if (sbones[i] != null && below.Contains(sbones[i])) { sIn[i] = true; sAny = true; }
                    if (!sAny) continue;
                    if (!Shown(s) || LaterLod(s)) { shaderQuiet.Add(s); continue; }
                    var sm = s.sharedMesh; var sbw = sm.boneWeights;
                    if (sbw == null || sbw.Length != sm.vertexCount) continue;
                    bool[] sFarB = null;
                    if (farSet != null) { sFarB = new bool[sbones.Length]; for (int i = 0; i < sbones.Length; i++) if (sbones[i] != null && farSet.Contains(sbones[i])) sFarB[i] = true; }
                    var sOn = new float[sbw.Length]; var sSub = new bool[sbw.Length]; var sFar = sFarB != null ? new bool[sbw.Length] : null; int sN = 0;
                    for (int i = 0; i < sbw.Length; i++)
                    {
                        var w = sbw[i];
                        float on = (sIn[w.boneIndex0] ? w.weight0 : 0) + (sIn[w.boneIndex1] ? w.weight1 : 0) + (sIn[w.boneIndex2] ? w.weight2 : 0) + (sIn[w.boneIndex3] ? w.weight3 : 0);
                        sOn[i] = on;
                        if (on > 0.5f) { sSub[i] = true; sN++; }
                        if (sFar != null) sFar[i] = ((sFarB[w.boneIndex0] ? w.weight0 : 0) + (sFarB[w.boneIndex1] ? w.weight1 : 0) + (sFarB[w.boneIndex2] ? w.weight2 : 0) + (sFarB[w.boneIndex3] ? w.weight3 : 0)) > 0.5f;
                    }
                    if (sN == 0) continue;
                    var bk = new Mesh { name = s.name + " (gore shader piece)" };
                    s.BakeMesh(bk, true);
                    var lvv = bk.vertices;
                    if (lvv.Length != sbw.Length) { UnityEngine.Object.Destroy(bk); continue; }
                    Vector3 tp = s.transform.position; Quaternion tr = s.transform.rotation;
                    var swv = new Vector3[lvv.Length];
                    for (int i = 0; i < lvv.Length; i++)
                    {
                        swv[i] = tp + tr * lvv[i];
                        if (!sSub[i]) continue;
                        Vector3 d = swv[i] - C; float al = Vector3.Dot(d, ax);
                        if (al > -0.025f && al < 0.025f) { float rr = (d - ax * al).magnitude; rs += rr; rn++; rList.Add(rr); }
                    }
                    shaderWork.Add((s, bk, swv, sSub, sFar, sOn));
                    continue;
                }
                if (!Shown(s) || LaterLod(s)) { hiddenLater.Add(s); continue; }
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
                bool shown = Shown(s);
                Vector3[] wv = null;
                if (shown || !head)
                {
                    try { wv = Baked(s); } catch { continue; }
                    if (wv.Length != sub.Length) continue;
                }
                if (shown)
                    for (int i = 0; i < wv.Length; i++)
                    {
                        if (!sub[i]) continue;
                        Vector3 d = wv[i] - C; float al = Vector3.Dot(d, ax);
                        if (al > -0.025f && al < 0.025f) { float rr = (d - ax * al).magnitude; rs += rr; rn++; rList.Add(rr); }
                    }
                work.Add((s, m, wv, sub, shown));
            }
            float r0 = rn > 0 ? Mathf.Clamp(LimbR(rList, rs / rn, cut, forceCut != null), 0.02f, forceCut != null ? 0.24f : 0.12f) : (forceCut != null ? 0.14f : 0.045f);
            // the ragged line: up to +-0.45 r0 along the bone, round the limb by noise (a head: at its joint, by weights only)
            float Rag(Vector3 d) => head ? -9f : RagAt(d, e1, e2, r0, seed);
            msSkins = swSever.Elapsed.TotalMilliseconds;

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
                    if (head) { limb[i] = true; nl++; continue; }   // a head goes by weights only (Rag = -9)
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
                    if (discard) { hasBounds = true; goto dropped; }
                    // the falling piece: the limb's triangles, frozen as they are now
                    var lv = new Vector3[w.wv.Length];
                    for (int i = 0; i < lv.Length; i++) lv[i] = inv.MultiplyPoint3x4(w.wv[i]);
                    // 1.0.79 (perf): the piece keeps only the vertices its triangles use (it kept the whole body mesh's, and its normals /
                    // tangents were worked out for all of them). Same triangles kept as GoreMesh.Drop(keep) did, same look.
                    var pm = SlimPiece(w.m, lv, limb);
                    var child = new GameObject(w.s.name);
                    child.transform.SetParent(piece.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = pm;
                    OwnedMesh.Own(child, pm);
                    var cr = child.AddComponent<MeshRenderer>(); cr.sharedMaterials = w.s.sharedMaterials; ShadowSwitch.Add(cr);   // 1.2.91.42
                    BodyCopy.Lend(w.s.sharedMaterials);   // 1.2.86
                    for (int i = 0; i < lv.Length; i++)
                    {
                        if (!limb[i]) continue;
                        if (!hasBounds) { bounds = new Bounds(lv[i], Vector3.zero); hasBounds = true; } else bounds.Encapsulate(lv[i]);
                    }
                }
                dropped:
                int gone = GoreMesh.Drop(w.m, limb, false);
                report.Add($"{w.s.name} {gone}{(w.shown ? "" : " (hidden lod)")}");
            }
            // 1.1.14: the shader-cut renderers (the ragged line is BodyCopy.Rag, the same as in the shader, so the stump cap meets the edge)
            foreach (var w in shaderWork)
            {
                int nl = 0;
                for (int i = 0; i < w.wv.Length; i++)
                {
                    if (!w.sub[i]) continue;
                    Vector3 d = w.wv[i] - C;
                    float al = Vector3.Dot(d, ax), rg = head ? -9f : BodyCopy.Rag(d, ax, e1, r0, seed);
                    bool lim = head || (w.far != null && w.far[i]) || al > rg;
                    if (lim)
                    {
                        nl++;
                        if (!discard) { var lp = inv.MultiplyPoint3x4(w.wv[i]); if (!hasBounds) { bounds = new Bounds(lp, Vector3.zero); hasBounds = true; } else bounds.Encapsulate(lp); }
                    }
                    // the torn edge ring for the stump cap: a head by its blend of weights at the neck, a limb by the line
                    if (head) { if (w.on[i] < 0.8f) stumpEdge.Add(w.wv[i]); }
                    else if (w.far == null || !w.far[i]) { float dd = al - rg; if (dd > -0.015f && dd < 0.015f) (dd > 0f ? pieceEdge : stumpEdge).Add(w.wv[i]); }
                }
                if (nl == 0) { UnityEngine.Object.Destroy(w.bake); continue; }
                if (discard) hasBounds = true;
                BodyCopy.AddCut(w.s, rootT, cut, below, C, ax, e1, r0, seed, head);
                if (!discard)
                {
                    var child = new GameObject(w.s.name + " (gore shader piece)");
                    child.transform.SetPositionAndRotation(w.s.transform.position, w.s.transform.rotation);
                    child.transform.SetParent(piece.transform, true);
                    child.AddComponent<MeshFilter>().sharedMesh = w.bake;
                    OwnedMesh.Own(child, w.bake);
                    var pr = child.AddComponent<MeshRenderer>();
                    pr.sharedMaterials = w.s.sharedMaterials;
                    ShadowSwitch.Add(pr);   // 1.2.91.42
                    BodyCopy.Lend(w.s.sharedMaterials);   // 1.2.86
                    pr.shadowCastingMode = w.s.shadowCastingMode;
                    BodyCopy.AddPiece(pr, w.s, rootT, below, C, ax, e1, r0, seed);
                }
                else UnityEngine.Object.Destroy(w.bake);
                report.Add($"{w.s.name} shader cut");
            }
            foreach (var qs in shaderQuiet) BodyCopy.AddCut(qs, rootT, cut, below, C, ax, e1, r0, seed, head);
            if (shaderQuiet.Count > 0) report.Add($"{shaderQuiet.Count} hidden lod(s) shader cut");
            if (!hasBounds) { UnityEngine.Object.Destroy(piece); Plugin.Detail($"[Gore] cut at {cut.name}: no skin there [{string.Join(", ", report)}]"); return false; }
            b.Cut.Add(cut);
            if (unreadable.Count > 0) { int nm = SplitLimbByBones(unreadable, piece.transform, cut, below, C, axis, tpos, head || discard); if (nm > 0) report.Add($"{nm} unreadable (modded) split by bones"); }
            MeatMesh.Mark(b.Meat);   // 1.2.91.19: that limb's meat goes
            msPiece = swSever.Elapsed.TotalMilliseconds - msSkins;
            // 1.0.96: the hidden levels, a step each in the next frames (positions held on the cut bone: the body may move meanwhile)
            if (hiddenLater.Count > 0)
            {
                Vector3 lC = cut.InverseTransformPoint(C), lAx = cut.InverseTransformDirection(ax), lE1 = cut.InverseTransformDirection(e1), lE2 = cut.InverseTransformDirection(e2);
                var cutT = cut;
                foreach (var hs in hiddenLater)
                {
                    var hs0 = hs;
                    Action job = null;
                    job = () =>
                    {
                        if (hs0 == null || cutT == null || b == null) return;
                        if (ThreadCuts.Busy(hs0)) { ThreadCuts.After(hs0, job); return; }   // a background hole on it: after that one
                        CutHiddenLimb(b, hs0, below, farSet, head, cutT.TransformPoint(lC), cutT.TransformDirection(lAx).normalized,
                            cutT.TransformDirection(lE1).normalized, cutT.TransformDirection(lE2).normalized, r0, seed);
                    };
                    VcLink.Later("limb off: hidden lod", job);
                }
            }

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
                if (discard) { HiddenGear.Hide(mr, ((Component)p).transform); rigid++; continue; }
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
            if (rigid > 0 || extra.Count > 0) Plugin.Detail($"[Gore] cut: also the skins [{string.Join(", ", extra)}], rigid pieces moved {rigid}");
            Blood.LimbOff(p, below, head ? null : cut, C, ax);

            // the torn ends: the stump hangs on the cut bone (it moves with what is left of the limb), the other on the piece
            var stump = Stump.Build("Gore stump", head ? cut.parent : cut, stumpEdge, C, ax, r0, seed, out float rad);
            b.Made.Add(stump);
            if (!discard) Stump.Build("Gore cut face", piece.transform, pieceEdge, C, -ax, r0, seed + 11f, out _);

            Blood.Wound(p, head ? cut.parent : cut, C, ax, rad, true);

            Vector3 vel = dir.normalized * 1.5f * push + Vector3.up * (0.8f + 0.4f * (push - 1f));
            // 1.0.67: the piece keeps the speed its ragdoll parts had (a limb flung back first flies on, it does not stop dead)
            {
                Vector3 sum = Vector3.zero; int nv = 0;
                foreach (var t in below) { var rb = t != null ? t.GetComponent<Rigidbody>() : null; if (rb != null && !rb.isKinematic) { sum += rb.velocity; nv++; } }
                if (nv > 0) vel += Vector3.ClampMagnitude(sum / nv, 14f);
            }
            Vector3 spin = UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(90f, 250f) * Mathf.Sqrt(push);
            if (discard) { }
            else if (Plugin.LimbPhysics.Value)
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
            // 1.1.1: a human player's hit colliders stay on (a revive mod, or a death the shooter's machine got wrong, must not leave him unhittable)
            int off = 0;
            if (p.IsAI) foreach (var c in cut.GetComponentsInChildren<Collider>(true))
                if (c.enabled && (head || !IsPartOf(c.transform, cut) || Vector3.Dot(c.bounds.center - C, ax) > 0f)) { c.enabled = false; off++; }
            double msAll = swSever.Elapsed.TotalMilliseconds;
            Plugin.Detail($"[Gore] cut {p.Profile?.Nickname} at {cut.name} {tpos * 100f:0}% along (hit {hit.name}), limb radius {rad:0.000}, edges {stumpEdge.Count}/{pieceEdge.Count}, colliders off {off}, moved to the piece {moved}, triangles out per skin [{string.Join(", ", report)}], {hiddenLater.Count} hidden lod(s) later, took {msAll:0.0} ms (skins {msSkins:0.0}, piece {msPiece:0.0}, rest {msAll - msSkins - msPiece:0.0}{(GC.CollectionCount(0) != gcSever ? ", memory cleanup ran" : "")})");
            return true;
        }

        // 1.3.0.3 (user: do the cut-in-half fix for limbs too): a limb cut kept modded clothing / gear whose mesh cannot be read whole:
        // a sleeve / glove / leg armour stayed on the body's limb bones (an empty sleeve where the arm was) and the flying limb had none.
        // Without reading the mesh:
        //  - on the body the cut bone is squashed along its length so the cloth ends at the cut, and every bone below shrinks to a point
        //    there (under the stump);
        //  - the flying limb gets a copy of the renderer on frozen copies of the limb's bones (children of the piece), the cut bone squashed
        //    the other way (the cloth starts at the cut) and the body's bones a point at the cut.
        // A head (or a discarded piece) only gets the body side: everything on it shrinks into the neck stump.
        static int SplitLimbByBones(List<SkinnedMeshRenderer> list, Transform piece, Transform cut, HashSet<Transform> below, Vector3 C, Vector3 axis, float tpos, bool noPiece)
        {
            int n = 0;
            Transform bodySquash = null, bodyPoint = null, pieceSquash = null, piecePoint = null, pieceRoot = null;
            var snap = new Dictionary<Transform, Transform>();
            Vector3 ax = axis.normalized;
            Transform Snap(Transform t)
            {
                if (snap.TryGetValue(t, out var c)) return c;
                c = new GameObject("Gore bone " + t.name).transform;
                c.SetParent(pieceRoot, false);
                c.SetPositionAndRotation(t.position, t.rotation); c.localScale = t.lossyScale;
                snap[t] = c; return c;
            }
            foreach (var s in list)
            {
                try
                {
                    if (s == null || s.sharedMesh == null) continue;
                    var bones = s.bones; if (bones == null || bones.Length == 0) continue;
                    bool any = false; foreach (var t in bones) if (t != null && below.Contains(t)) { any = true; break; }
                    if (!any) continue;
                    bool withPiece = !noPiece && piece != null && Shown(s) && !LaterLod(s);
                    if (withPiece)
                    {
                        if (pieceRoot == null)
                        {
                            pieceRoot = new GameObject("Gore limb bones").transform; pieceRoot.SetParent(piece, true);
                            pieceRoot.position = piece.position; pieceRoot.rotation = piece.rotation;
                            piecePoint = Sink("Gore limb sink", pieceRoot, C);
                            pieceSquash = Squash("Gore limb squash", pieceRoot, cut, cut.position + axis, ax, 1f - tpos);
                        }
                        var pb = new Transform[bones.Length];
                        for (int i = 0; i < bones.Length; i++) { var t = bones[i]; pb[i] = t == null ? null : t == cut ? pieceSquash : below.Contains(t) ? Snap(t) : piecePoint; }
                        var go = new GameObject(s.name + " (gore modded piece)") { layer = s.gameObject.layer };
                        go.transform.SetParent(pieceRoot, false);
                        var r = go.AddComponent<SkinnedMeshRenderer>();
                        r.sharedMesh = s.sharedMesh; r.sharedMaterials = s.sharedMaterials; BodyCopy.Lend(s.sharedMaterials);
                        r.bones = pb; r.rootBone = pieceSquash; r.quality = s.quality; r.updateWhenOffscreen = true;
                        r.shadowCastingMode = s.shadowCastingMode; r.receiveShadows = s.receiveShadows;
                        r.lightProbeUsage = s.lightProbeUsage; r.reflectionProbeUsage = s.reflectionProbeUsage;
                        r.renderingLayerMask = s.renderingLayerMask;
                        for (int i = 0; i < s.sharedMesh.blendShapeCount; i++) r.SetBlendShapeWeight(i, s.GetBlendShapeWeight(i));
                        if (s.HasPropertyBlock()) { var mpb = new MaterialPropertyBlock(); s.GetPropertyBlock(mpb); r.SetPropertyBlock(mpb); }
                        ShadowSwitch.Add(r);
                    }
                    // the body side (every detail level)
                    if (bodyPoint == null) bodyPoint = Sink("Gore limb sink", noPiece && cut.parent != null ? cut.parent : cut, C);
                    if (bodySquash == null && !noPiece) bodySquash = Squash("Gore limb squash", cut, cut, cut.position, ax, tpos);
                    var bb = new Transform[bones.Length];
                    for (int i = 0; i < bones.Length; i++)
                    {
                        var t = bones[i];
                        bb[i] = t == null ? null : !below.Contains(t) ? t : (t == cut && bodySquash != null) ? bodySquash : bodyPoint;
                    }
                    s.bones = bb;
                    s.updateWhenOffscreen = true;
                    n++;
                    if (limbBoneLogs++ < 20) Plugin.Detail($"[Gore] limb cut at {cut.name}: {s.name} (mesh '{s.sharedMesh.name}' not readable, modded?) split by bones{(withPiece ? ", copy on the piece" : "")}");
                }
                catch (Exception e) { Plugin.Log.LogWarning($"[Gore] limb cut, split by bones ({s?.name}): {e.Message}"); }
            }
            return n;
        }
        static int limbBoneLogs;

        // a bone that draws what hangs on 'bone' squashed along 'axis' toward 'pivot' by k (1 = as it is, 0 = flat at the pivot);
        // three transforms (turn, scale along x, turn back), child of 'parent' (it moves with that)
        static Transform Squash(string name, Transform parent, Transform bone, Vector3 pivot, Vector3 axis, float k)
        {
            var rw = Quaternion.FromToRotation(Vector3.right, axis);
            var a = new GameObject(name).transform; a.SetParent(parent, false);
            a.SetPositionAndRotation(pivot, rw);
            var ps = parent.lossyScale; a.localScale = new Vector3(1f / Mathf.Max(1e-4f, ps.x), 1f / Mathf.Max(1e-4f, ps.y), 1f / Mathf.Max(1e-4f, ps.z));
            var sN = new GameObject(name + " scale").transform; sN.SetParent(a, false); sN.localScale = new Vector3(Mathf.Clamp(k, 1e-3f, 1f), 1f, 1f);
            var c = new GameObject(name + " bone").transform; c.SetParent(sN, false);
            var inv = Quaternion.Inverse(rw);
            c.localPosition = inv * (bone.position - pivot); c.localRotation = inv * bone.rotation; c.localScale = bone.lossyScale;
            return c;
        }

        // 1.2.88 (user: stump caps far wider than the leg; log: thigh 0.102, upper arm 0.080, calf 0.073 m): the mean distance of the
        // skin round the cut was pulled out by loose cloth and gear weighted to the limb. The median now, held to a limb's real size.
        static float LimbR(List<float> rl, float mean, Transform cut, bool forced)
        {
            if (rl.Count < 5) return mean;
            rl.Sort();
            float med = rl[rl.Count / 2];
            if (forced) return med;
            string n = cut != null ? cut.name : "";
            float max = n.Contains("Thigh") ? 0.08f : n.Contains("Calf") ? 0.058f : n.Contains("Upperarm") ? 0.055f : n.Contains("Forearm") ? 0.045f : 0.12f;
            return Mathf.Min(med, max);
        }

        static float RagAt(Vector3 d, Vector3 e1, Vector3 e2, float r0, float seed)
        {
            float az = Mathf.Atan2(Vector3.Dot(d, e2), Vector3.Dot(d, e1));
            float n1 = Mathf.PerlinNoise(Mathf.Cos(az) * 1.4f + seed, Mathf.Sin(az) * 1.4f + seed * 0.5f) - 0.5f;
            float n2 = Mathf.PerlinNoise(Mathf.Cos(az) * 4.5f + seed * 1.3f, Mathf.Sin(az) * 4.5f) - 0.5f;
            return r0 * (n1 * 0.9f + n2 * 0.35f);
        }

        // 1.0.96: a hidden detail level of a cut limb, cut later along the same line (as Sever's own loop: weights > 0.5 on the limb's
        // bones, past the ragged line or hanging on the next joint down; a head by weights only, no bake)
        static void CutHiddenLimb(GoreBody b, SkinnedMeshRenderer s, HashSet<Transform> below, HashSet<Transform> farSet, bool head,
            Vector3 C, Vector3 ax, Vector3 e1, Vector3 e2, float r0, float seed)
        {
            var m = Own(b, s);
            if (m == null) return;
            var bones = s.bones; var bw = m.boneWeights;
            if (bones == null || bw == null || bw.Length != m.vertexCount) return;
            var inLimb = new bool[bones.Length]; var inFar = farSet != null ? new bool[bones.Length] : null; bool any = false;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                if (below.Contains(bones[i])) { inLimb[i] = true; any = true; }
                if (inFar != null && farSet.Contains(bones[i])) inFar[i] = true;
            }
            if (!any) return;
            Vector3[] wv = null;
            if (!head)
            {
                try { wv = Baked(s); } catch { return; }
                if (wv.Length != bw.Length) return;
            }
            var limb = new bool[bw.Length]; int nl = 0;
            for (int i = 0; i < bw.Length; i++)
            {
                var w = bw[i];
                float on = (inLimb[w.boneIndex0] ? w.weight0 : 0) + (inLimb[w.boneIndex1] ? w.weight1 : 0) + (inLimb[w.boneIndex2] ? w.weight2 : 0) + (inLimb[w.boneIndex3] ? w.weight3 : 0);
                if (on <= 0.5f) continue;
                if (head) { limb[i] = true; nl++; continue; }
                if (inFar != null)
                {
                    float of = (inFar[w.boneIndex0] ? w.weight0 : 0) + (inFar[w.boneIndex1] ? w.weight1 : 0) + (inFar[w.boneIndex2] ? w.weight2 : 0) + (inFar[w.boneIndex3] ? w.weight3 : 0);
                    if (of > 0.5f) { limb[i] = true; nl++; continue; }
                }
                Vector3 d = wv[i] - C;
                if (Vector3.Dot(d, ax) > RagAt(d, e1, e2, r0, seed)) { limb[i] = true; nl++; }
            }
            if (nl == 0) return;
            GoreMesh.Drop(m, limb, false);
        }

        // 1.0.79: the falling piece's mesh from the cut mesh: the triangles with any vertex on the limb (as GoreMesh.Drop keep), and only
        // the vertices those use (positions in the piece's space, uvs); normals / tangents from the same triangles = the same as before
        static Mesh SlimPiece(Mesh src, Vector3[] lv, bool[] limb)
        {
            int n = lv.Length;
            var map = new int[n];
            for (int i = 0; i < n; i++) map[i] = -1;
            var used = new List<int>(1024);
            int subs = src.subMeshCount;
            var tris = new List<int>[subs];
            for (int sm = 0; sm < subs; sm++)
            {
                var t = src.GetTriangles(sm);
                var keep = new List<int>(t.Length / 4);
                for (int k = 0; k < t.Length; k += 3)
                {
                    int a = t[k], b = t[k + 1], c = t[k + 2];
                    if (!(limb[a] || limb[b] || limb[c])) continue;
                    if (map[a] < 0) { map[a] = used.Count; used.Add(a); }
                    if (map[b] < 0) { map[b] = used.Count; used.Add(b); }
                    if (map[c] < 0) { map[c] = used.Count; used.Add(c); }
                    keep.Add(map[a]); keep.Add(map[b]); keep.Add(map[c]);
                }
                tris[sm] = keep;
            }
            var uv0 = src.uv;
            bool hasUv = uv0 != null && uv0.Length == n;
            var v = new Vector3[used.Count];
            var uv = hasUv ? new Vector2[used.Count] : null;
            for (int i = 0; i < used.Count; i++) { v[i] = lv[used[i]]; if (hasUv) uv[i] = uv0[used[i]]; }
            var pm = new Mesh
            {
                name = src.name + " piece",
                indexFormat = used.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
            };
            pm.vertices = v;
            if (hasUv) pm.uv = uv;
            pm.subMeshCount = subs;
            for (int sm = 0; sm < subs; sm++) pm.SetTriangles(tris[sm], sm, false);
            pm.RecalculateNormals(); pm.RecalculateTangents(); pm.RecalculateBounds();
            return pm;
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

        // 1.1.9: a plain bullet hole, or (a hit beside one, which made nothing before) the hole torn longer toward it: a smaller hole
        // overlapping its edge, "Plain holes: extensions per hole" times; after that a hit past its edge makes a new hole on that spot
        // (which can be torn longer again). limb = the limbs' kind of plain hole. True when something was cut.
        // 1.2.91.11: shader = a shader hole even with "Test: shader holes instead of cuts" off (the exit holes)
        internal static bool PlainHole(Player p, GoreBody b, Vector3 at, Vector3 n, Transform bone, float r, bool limb, bool shader = false)
        {
            Vector3 Cut(Vector3 x, float rr) => limb ? Hole(p, x, n, bone, rr, false, 0.014f, 0.1f, true, false, shader) : Hole(p, x, n, bone, rr, shader: shader);
            int i = -1; float best = float.MaxValue;
            for (int k = 0; k < b.Holes.Count; k++)
            {
                var h0 = b.Holes[k];
                if (h0.bone == null) continue;
                float d = (h0.bone.TransformPoint(h0.local) - at).sqrMagnitude, lim = h0.r * 1.2f;
                if (d < lim * lim && d < best) { best = d; i = k; }
            }
            if (i < 0) { Cut(at, r); return true; }
            if (!Plugin.WoundLobes.Value || Plugin.HoleExtMax.Value <= 0) return false;
            var h = b.Holes[i];
            Vector3 c = h.bone.TransformPoint(h.local), nn = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.up;
            Vector3 v = at - c; v -= nn * Vector3.Dot(v, nn);
            float off = v.magnitude;
            if (off <= Plugin.LobeEdge.Value * h.r || off < 0.003f) return false;   // in the hole itself: nothing, as before
            int root = b.HoleRoot.TryGetValue(i, out var rt) ? rt : i;
            int used = b.HoleExt.TryGetValue(root, out var u) ? u : 0;
            int idx = b.Holes.Count;
            if (used < Plugin.HoleExtMax.Value)
            {
                float er = Mathf.Clamp(r, h.r * 0.55f, h.r * 0.85f);
                Vector3 ec = c + v / off * Mathf.Min(off, h.r * 0.9f + er * 0.3f);
                Cut(ec, er);
                if (b.Holes.Count > idx) { b.HoleRoot[idx] = root; b.HoleExt[root] = used + 1; }
                Plugin.Detail($"[Gore] hole torn longer ({used + 1}/{Plugin.HoleExtMax.Value}) on {p.Profile?.Nickname}: r {er:0.000} beside r {h.r:0.000}");
                return true;
            }
            if (off > h.r * 0.8f) { Cut(at, r); Plugin.Detail($"[Gore] hole used up its extensions on {p.Profile?.Nickname}: a new hole beside it"); return true; }
            return false;
        }

        internal static bool HoleNear(GoreBody b, Vector3 at, float share)
        {
            foreach (var h in b.Holes)
                if (h.bone != null && (h.bone.TransformPoint(h.local) - at).sqrMagnitude < h.r * share * h.r * share) return true;
            return false;
        }

        static readonly Dictionary<Mesh, Mesh> origOf = new Dictionary<Mesh, Mesh>();   // 1.3.0.4: our mesh copy -> the game's mesh
        static int reusedLogs;

        internal static void Tick()
        {
            if (Time.time < nextClean) return;
            nextClean = Time.time + 10f;
            var gone = new List<Player>();
            foreach (var kv in bodies) if (kv.Key == null) gone.Add(kv.Key);
            // 1.3.0.4 (tester on 1.1.0: armour vests / armoured rigs of bots invisible up close, fine from further away; spawning groups
            // of Killa then Knights made it worse): a body whose player is gone had its mesh copies destroyed here, but the game reuses
            // gear objects (pooled item views): the same vest renderer could be on another bot by then, still drawing our copy (made
            // ahead for the nearest detail level only) -> a destroyed mesh, nothing drawn up close. Now any renderer still showing the
            // copy gets the game's mesh back first; a copy we cannot give back is kept, not destroyed.
            foreach (var p in gone)
            {
                int back = 0, kept = 0;
                foreach (var kv in bodies[p].Copies)
                {
                    var m = kv.Value; if (m == null) continue;
                    var s = kv.Key;
                    if (s != null && s.sharedMesh == m)
                    {
                        if (origOf.TryGetValue(m, out var og) && og != null) { s.sharedMesh = og; back++; try { Rebind(s, og); } catch { } }
                        else { kept++; continue; }
                    }
                    origOf.Remove(m);
                    GoreMesh.Forget(m);
                    UnityEngine.Object.Destroy(m);
                }
                if ((back > 0 || kept > 0) && reusedLogs++ < 20) Plugin.Detail($"[Gore] clean-up of a removed player: {back} reused gear renderer(s) given the game's mesh back{(kept > 0 ? $", {kept} copy(ies) kept (no original)" : "")}");
                bodies.Remove(p);
            }
            if (origOf.Count > 2000) { var dead = new List<Mesh>(); foreach (var kv in origOf) if (kv.Key == null) dead.Add(kv.Key); foreach (var d in dead) origOf.Remove(d); }
        }
    }
}
