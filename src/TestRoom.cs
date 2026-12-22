using System;
using System.Collections.Generic;
using EFT.InputSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    // 1.1.25-1.2.0 hit designer: a lit, walled range built far under the hideout (1.2.0; before: under the raid map); the player walks
    // in it (Range.cs) and a camera in it is shown in the designer window (Designer.cs). The dummy (Dummy.cs) stands in it; test hits are real.
    // The game's decal renderer only draws into the main camera and scope cameras (DeferredDecalRenderer.CanBeRendered), so the room
    // camera has its own command buffer drawing the same decal meshes (World.AllMeshes) the same way (BeforeLighting into the GBuffer).
    // Overlays (drawn only into the room camera): every landing in the room as a dot coloured by what threw it, the flight paths
    // (thrown from -> landed, bent the way it came down), and rings for the reach settings of the event being looked at.
    internal static class TestRoom
    {
        static GameObject root;
        internal static GameObject Root => root;
        internal static Camera Cam;
        internal static RenderTexture Rt;
        static CommandBuffer cb;
        static Transform standIn;
        internal static Bounds Box;
        internal static Vector3 O;                           // floor centre
        static readonly int normalsId = Shader.PropertyToID("_NormalsCopy");
        internal static string MatNote = "";
        const float Depth = 1500f;
        internal static Vector3 D => O + new Vector3(0f, 0f, 3f);                   // 1.2.0: the dummy's spot (far end of the range)
        // 1.2.1: two spots (plain dummy left, lines dummy right); one dummy stands in the middle
        internal static float HalfApart => Plugin.RangeSpacing != null ? Mathf.Clamp(Plugin.RangeSpacing.Value, 1f, 6f) * 0.5f : 1.3f;   // 1.2.39
        internal static Vector3 StandOf(int i) => D + new Vector3(Dummy.Count > 1 ? (i == 0 ? -HalfApart : HalfApart) : 0f, 0.05f, 0f);
        internal static Vector3 Stand => StandOf(Dummy.Target);                     // where the dummy the tests go to stands
        internal static Vector3 Muzzle => MuzzleFor(Stand + new Vector3(0f, 1.4f, 0f));   // where test rounds come from

        // 1.2.4: the test round's start for an aim point, from the shot angle settings; stops short of a wall / the floor in the way
        internal static int RoomMask;
        internal static Vector3 MuzzleFor(Vector3 aim)
        {
            float side = Plugin.ShotSide != null ? Plugin.ShotSide.Value : 0f, up = Plugin.ShotAbove != null ? Plugin.ShotAbove.Value : 0f;
            float dist = Plugin.ShotDist != null ? Plugin.ShotDist.Value : 2.6f;
            Vector3 dir = Quaternion.Euler(up, side, 0f) * Vector3.back;   // from the aim point towards the shooter
            if (RoomMask != 0 && Physics.Raycast(aim, dir, out var h, dist, RoomMask, QueryTriggerInteraction.Ignore))
                return h.point - dir * 0.12f;
            return aim + dir * dist;
        }

        // the test shot drawn in the picture (from where it starts, through the aim point)
        internal static bool HasShot; internal static Vector3 ShotA, ShotB;
        internal static bool Built => root != null;
        internal static bool Live;                         // the window is open: draw, record
        internal static bool Recording => root != null && (Live || Range.Active);

        internal static bool In(Vector3 p) => root != null && Box.Contains(p);
        internal static Vector3 Eye(Vector3 p, Vector3 mainCam) => Cam != null && Live && In(p) ? Cam.transform.position : mainCam;

        // ---------------- camera (orbit round the dummy) ----------------
        internal static float Yaw = -25f, Pitch = 18f, Dist = 4.2f;
        internal static Vector3 Focus = new Vector3(0f, 1.0f, 0.4f);
        internal static void View(int v)
        {
            switch (v)
            {
                case 1: Yaw = -90f; Pitch = 8f; Dist = 3.0f; Focus = new Vector3(0f, 0.9f, 0.6f); break;          // side
                case 2: Yaw = 0f; Pitch = 80f; Dist = 4.8f; Focus = new Vector3(0f, 0f, 0.6f); break;              // from above
                case 3: Yaw = -30f; Pitch = 12f; Dist = 1.6f; Focus = new Vector3(0f, 1.25f, 0.1f); break;          // close
                case 4: Yaw = 150f; Pitch = 15f; Dist = 3.0f; Focus = new Vector3(0f, 1.0f, 0.6f); break;           // from behind
                default: Yaw = -25f; Pitch = 18f; Dist = 4.2f; Focus = new Vector3(0f, 1.0f, 0.4f); break;          // front
            }
            PlaceCam();
        }
        internal static void PlaceCam()
        {
            if (Cam == null) return;
            Pitch = Mathf.Clamp(Pitch, -10f, 88f); Dist = Mathf.Clamp(Dist, 0.6f, 6.5f);
            var rot = Quaternion.Euler(Pitch, Yaw, 0f);
            Vector3 f = Stand - new Vector3(0f, 0.05f, 0f) + Focus;
            Vector3 pos = f - rot * Vector3.forward * Dist;
            // stay inside the room
            pos.x = Mathf.Clamp(pos.x, O.x - 3.35f, O.x + 3.35f); pos.z = Mathf.Clamp(pos.z, O.z - 7.1f, O.z + 9.35f); pos.y = Mathf.Clamp(pos.y, O.y + 0.1f, O.y + 3.35f);
            Cam.transform.position = pos;
            Cam.transform.rotation = Quaternion.LookRotation(f - pos, Vector3.up);
        }

        internal static void Ensure()
        {
            if (root != null) return;
            Build();
        }

        static bool bpGrown;
        static void Broadphase(bool grow)
        {
            try
            {
                var lps = UnityEngine.Object.FindObjectOfType<LevelPhysicsSettings>();
                if (grow)
                {
                    Bounds b; int sub;
                    if (lps != null) { b = lps.GetGlobalBounds(); sub = lps._mbpSubdivisions; }
                    else { b = new Bounds(Vector3.zero, new Vector3(2000f, 400f, 2000f)); sub = 4; }
                    if (lps != null && AppEnvironment.Config != null && AppEnvironment.Config.Physics != null && AppEnvironment.Config.Physics.OverrideMBPSettings)
                    { b = AppEnvironment.Config.Physics.OverrideMBPBounds; sub = AppEnvironment.Config.Physics.OverrideMBPSubdivisions; }
                    var before = b;
                    b.Encapsulate(new Bounds(O + new Vector3(0f, 1.8f, 1.05f), new Vector3(40f, 30f, 50f)));
                    Physics.RebuildBroadphaseRegions(b, Mathf.Clamp(sub, 1, 16));
                    bpGrown = true;
                    Plugin.Log.LogInfo($"[Blood & Gore] test room: physics world bounds {before} grown to {b} (level settings {(lps != null ? "found" : "not found")}), so bodies land on the room");
                }
                else if (bpGrown)
                {
                    bpGrown = false;
                    if (lps != null) lps.ApplySettings();
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test room physics bounds: " + e.Message); }
        }

        internal static void Reset()
        {
            Live = false;
            Broadphase(false);
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null; Cam = null; cb = null; standIn = null; movVis = movWalk = null; wallKey = "";
            for (int i = 0; i < sideVis.Length; i++) { sideVis[i] = null; sideWalk[i] = null; } sideKey = "";
            if (Rt != null) { Rt.Release(); UnityEngine.Object.Destroy(Rt); Rt = null; }
            Clear();
        }

        static void Build()
        {
            O = new Vector3(0f, -Depth, 0f);
            root = new GameObject("Blood & Gore test room");
            root.transform.position = O;
            int ballistic = PickLayer(), walk = LayerMask.NameToLayer("LowPolyCollider");
            RoomMask = (1 << ballistic) | (walk >= 0 ? 1 << walk : 0);
            // 1.2.4: bodies fell through the floor: a ragdoll is on the Deadbody layer; when that layer ignores both our layers the room
            // gets a third set of colliders on a layer it does hit
            extraLayer = -1;
            int dead = LayerMask.NameToLayer("Deadbody");
            string ragNote = "no Deadbody layer";
            if (dead >= 0)
            {
                bool hb = !Physics.GetIgnoreLayerCollision(dead, ballistic), hw = walk >= 0 && !Physics.GetIgnoreLayerCollision(dead, walk);
                if (!hb && !hw)
                {
                    foreach (var nm in new[] { "Terrain", "Default", "HighPolyCollider", "LowPolyCollider", "TransparentCollider" })
                    { int l = LayerMask.NameToLayer(nm); if (l >= 0 && l != dead && !Physics.GetIgnoreLayerCollision(dead, l)) { extraLayer = l; break; } }
                    if (extraLayer < 0)
                        for (int l = 0; l < 32; l++)
                        {
                            string ln = LayerMask.LayerToName(l);
                            if (l == dead || string.IsNullOrEmpty(ln) || ln.Contains("Player") || ln.Contains("Trigger") || Physics.GetIgnoreLayerCollision(dead, l)) continue;
                            extraLayer = l; break;
                        }
                }
                var hits = new List<string>();
                for (int l = 0; l < 32; l++) { string ln = LayerMask.LayerToName(l); if (!string.IsNullOrEmpty(ln) && !Physics.GetIgnoreLayerCollision(dead, l)) hits.Add(ln); }
                ragNote = $"Deadbody hits the bullet layer {hb}, the walk layer {hw}, extra layer {(extraLayer >= 0 ? LayerMask.LayerToName(extraLayer) : "none")}; Deadbody collides with: {string.Join(", ", hits)}";
            }
            Plugin.Log.LogInfo("[Blood & Gore] test room bodies: " + ragNote);
            var floorMat = MakeMat(new Color(0.55f, 0.55f, 0.53f));
            var wallMat = MakeMat(new Color(0.68f, 0.67f, 0.64f));
            // 1.2.0: a walkable range (the player arrives at z -4.6, the dummy stands at z 3): 7 m wide, 13 m long, 3.6 m high
            // 1.2.2: 4 m longer behind the dummies (far wall 6.6 m behind them) for the movable wall
            // 1.2.9: every side grown outward (same inner faces): a ragdoll thrown by a killing hit went through the 1 m floor / 0.2 m walls
            // in one physics step (user video: bounce, then through the floor to the wall)
            Box3("floor", new Vector3(0f, -3f, 1.05f), new Vector3(13.2f, 6f, 23.1f), floorMat, ballistic, walk);
            Box3("ceiling", new Vector3(0f, 6.6f, 1.05f), new Vector3(13.2f, 6f, 23.1f), wallMat, ballistic, walk);
            Box3("back wall", new Vector3(0f, 1.8f, 12.5f), new Vector3(13.2f, 3.8f, 6f), wallMat, ballistic, walk);
            Box3("front wall", new Vector3(0f, 1.8f, -10.4f), new Vector3(13.2f, 3.8f, 6f), wallMat, ballistic, walk);
            Box3("left wall", new Vector3(-6.5f, 1.8f, 1.05f), new Vector3(6f, 3.8f, 23.1f), wallMat, ballistic, walk);
            Box3("right wall", new Vector3(6.5f, 1.8f, 1.05f), new Vector3(6f, 3.8f, 23.1f), wallMat, ballistic, walk);
            // the movable wall behind the dummies (TestRoom.PlaceWall: distance and which dummy from the settings)
            movVis = Box3("movable wall", Vector3.zero, Vector3.one, MakeMat(new Color(0.62f, 0.64f, 0.66f)), ballistic, walk, out movWalk);
            wallKey = "";
            // 1.2.39: hallway side walls (2 per dummy) + the wall between the dummies, placed by PlaceSides
            var sideMat = MakeMat(new Color(0.64f, 0.63f, 0.61f));
            for (int i = 0; i < sideVis.Length; i++) sideVis[i] = Box3("side wall " + i, Vector3.zero, Vector3.one, sideMat, ballistic, walk, out sideWalk[i]);
            sideKey = "";
            HookCam();
            // a stand-in where the dummy stands (no collider; hidden while a real dummy is there)
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "stand-in";
            UnityEngine.Object.Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 3f);
            body.transform.localScale = new Vector3(0.45f, 0.9f, 0.3f);
            body.GetComponent<Renderer>().sharedMaterial = MakeMat(new Color(0.25f, 0.28f, 0.3f));
            standIn = body.transform;
            Light("light front", new Vector3(-1.2f, 3.3f, 0.8f), 2.2f);
            Light("light back", new Vector3(1.5f, 3.3f, 4.2f), 1.6f);
            Light("light low", new Vector3(1.8f, 0.8f, 1.2f), 0.8f);
            Light("light shooter", new Vector3(0f, 3.3f, -4.6f), 1.4f);
            Light("light far", new Vector3(0f, 3.3f, 7.5f), 1.0f);
            // 1.2.78: "Test range: light every corner": the corners, the middle of each side wall, and low round the dummies (on / off live)
            evenRoot = new GameObject("even lights"); evenRoot.transform.SetParent(root.transform, false);
            foreach (var x in new[] { -3.0f, 3.0f })
            {
                foreach (var z in new[] { -6.9f, -2.5f, 1.5f, 5.5f, 9.0f }) Light("even wall", new Vector3(x, 3.2f, z), 0.9f, evenRoot.transform, 7f);
                foreach (var z in new[] { 1.6f, 4.4f }) Light("even body", new Vector3(x * 0.8f, 1.0f, z), 0.7f, evenRoot.transform, 5f);
            }
            Light("even body behind", new Vector3(0f, 1.2f, 5.8f), 0.7f, evenRoot.transform, 5f);
            Light("even front", new Vector3(0f, 1.4f, -1.0f), 0.6f, evenRoot.transform, 6f);
            EvenLight();
            // 1.2.15: THE floor fix: EFT uses the multi-box-prune broadphase with world bounds per level (LevelPhysicsSettings); the
            // room 1500 m under the hideout was outside them, and moving bodies outside the bounds get no contacts at all (raycasts,
            // the player's walk and decals still worked). The bounds are grown to take the room in, and put back when it goes.
            Broadphase(true);
            Physics.SyncTransforms();
            Box = new Bounds(O + new Vector3(0f, 1.8f, 1.05f), new Vector3(9f, 6f, 20f));

            Rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32) { name = "B&G test room", antiAliasing = 1 };
            Rt.Create();
            var cgo = new GameObject("Blood & Gore test room camera");
            cgo.transform.SetParent(root.transform, false);
            Cam = cgo.AddComponent<Camera>();
            Cam.targetTexture = Rt;
            Cam.renderingPath = RenderingPath.DeferredShading;
            Cam.allowHDR = false; Cam.allowMSAA = false; Cam.useOcclusionCulling = false;
            Cam.nearClipPlane = 0.03f; Cam.farClipPlane = 40f; Cam.fieldOfView = 55f;
            Cam.clearFlags = CameraClearFlags.SolidColor; Cam.backgroundColor = new Color(0.08f, 0.09f, 0.1f);
            Cam.enabled = false;
            cb = new CommandBuffer { name = "Blood & Gore test room decals" };
            Cam.AddCommandBuffer(CameraEvent.BeforeLighting, cb);
            PlaceCam();
            Plugin.Log.LogInfo($"[Blood & Gore] test room built at {O} (layers {LayerMask.LayerToName(ballistic)} + {LayerMask.LayerToName(walk)}; materials: {MatNote})");
        }

        static int PickLayer()
        {
            int mask;
            try { mask = EFTHardSettings.Instance.ENVIRONMENT_HIT_MASK; } catch { mask = Physics.DefaultRaycastLayers; }
            foreach (var n in new[] { "HighPolyCollider", "LowPolyCollider", "Terrain", "Default" })
            {
                int l = LayerMask.NameToLayer(n);
                if (l >= 0 && (mask & (1 << l)) != 0) return l;
            }
            for (int l = 0; l < 32; l++) if ((mask & (1 << l)) != 0) return l;
            return 0;
        }

        static Material MakeMat(Color c)
        {
            var sh = Shader.Find("Standard");
            MatNote = "Standard";
            if (sh == null) { sh = Shader.Find("Legacy Shaders/Diffuse"); MatNote = "Legacy Diffuse"; }
            if (sh == null) { sh = Shader.Find("Diffuse"); MatNote = "Diffuse"; }
            if (sh == null) { MatNote = "none found"; return null; }
            var m = new Material(sh) { color = c };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.15f);
            return m;
        }

        // a drawn box on the bullet layer + the same box on the walking layer (bodies stand and fall on it)
        static void Box3(string name, Vector3 at, Vector3 size, Material m, int layer, int walkLayer) => Box3(name, at, size, m, layer, walkLayer, out _);
        static GameObject Box3(string name, Vector3 at, Vector3 size, Material m, int layer, int walkLayer, out GameObject walkGo)
        {
            walkGo = null;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at; go.transform.localScale = size;
            if (m != null) go.GetComponent<Renderer>().sharedMaterial = m;
            go.layer = layer;
            if (walkLayer >= 0 && walkLayer != layer)
            {
                var w = new GameObject(name + " (walk)");
                w.transform.SetParent(root.transform, false);
                w.transform.localPosition = at; w.transform.localScale = size;
                w.AddComponent<BoxCollider>();
                w.layer = walkLayer;
                walkGo = w;
            }
            if (extraLayer >= 0 && extraLayer != layer && extraLayer != walkLayer)
            {
                var x = new GameObject(name + " (bodies)");
                x.transform.SetParent(walkGo != null ? walkGo.transform : go.transform, false);   // moves with it (the movable wall)
                x.transform.localPosition = Vector3.zero; x.transform.localRotation = Quaternion.identity; x.transform.localScale = Vector3.one;
                x.AddComponent<BoxCollider>();
                x.layer = extraLayer;
            }
            return go;
        }

        // ---------------- 1.2.2: the movable wall ----------------
        static GameObject movVis, movWalk;
        static int extraLayer = -1;
        static string wallKey = "";
        internal static float WallDist => Plugin.RangeWallDist != null ? Plugin.RangeWallDist.Value : 0f;

        // put the wall where the settings say; moved = the blood in the room is wiped (marks on it would hang in the air)
        static void PlaceWall()
        {
            if (movVis == null) return;
            float d = WallDist;
            string which = Plugin.RangeWallBehind != null ? Plugin.RangeWallBehind.Value : "Both dummies";
            int n = Dummy.Count;
            string key = $"{d:0.00}|{which}|{n}";
            if (key == wallKey) return;
            bool first = wallKey.Length == 0;
            wallKey = key;
            bool on = d > 0.05f;
            movVis.SetActive(on); if (movWalk != null) movWalk.SetActive(on);
            if (on)
            {
                float cx = 0f, w = 7.2f;
                float hx = HalfApart, ow = Mathf.Min(2.4f, hx * 2f - 0.2f);   // 1.2.39: follows the dummies' spacing
                if (n > 1 && which == "Left dummy only") { cx = -hx; w = ow; }
                else if (n > 1 && which == "Right dummy only") { cx = hx; w = ow; }
                var at = new Vector3(cx, 1.8f, 3f + d + 0.1f); var size = new Vector3(w, 3.6f, 0.2f);
                movVis.transform.localPosition = at; movVis.transform.localScale = size;
                if (movWalk != null) { movWalk.transform.localPosition = at; movWalk.transform.localScale = size; }
            }
            if (!first && Range.Active) { ClearBlood(); Range.Tell(on ? $"Wall {d:0.0} m behind {(n > 1 && which != "Both dummies" ? which.Replace(" only", "").ToLower() : "the dummies")}" : "No movable wall (the far wall is 6.6 m behind)"); }
        }

        // ---------------- 1.2.39: hallway walls and the wall between the dummies ----------------
        static readonly GameObject[] sideVis = new GameObject[5], sideWalk = new GameObject[5];
        static string sideKey = "";
        // the window picture orbits outside the hallway: a side wall between its camera and the dummy is not drawn in the picture
        static readonly Renderer[] sideHidden = new Renderer[5];
        static bool camHooked;
        static void HookCam() { if (camHooked) return; camHooked = true; Camera.onPreCull += SidePre; Camera.onPostRender += SidePost; }
        static void SidePre(Camera c)
        {
            if (c == null || c != Cam || sideVis[0] == null) return;
            float cx = c.transform.position.x - O.x, dx = Stand.x - O.x;
            for (int i = 0; i < sideVis.Length; i++)
            {
                sideHidden[i] = null;
                var g = sideVis[i]; if (g == null || !g.activeSelf) continue;
                float wx = g.transform.localPosition.x;
                if (Mathf.Sign(cx - wx) != Mathf.Sign(dx - wx)) { var r = g.GetComponent<Renderer>(); if (r != null && r.enabled) { r.enabled = false; sideHidden[i] = r; } }
            }
        }
        static void SidePost(Camera c)
        {
            if (c == null || c != Cam) return;
            for (int i = 0; i < sideHidden.Length; i++) if (sideHidden[i] != null) { sideHidden[i].enabled = true; sideHidden[i] = null; }
        }
        static void PlaceSides()
        {
            if (sideVis[0] == null) return;
            float hall = Plugin.RangeHall != null ? Plugin.RangeHall.Value : 0f;
            bool div = Plugin.RangeDivider != null && Plugin.RangeDivider.Value;
            int n = Dummy.Count; float half = HalfApart;
            string key = $"{hall:0.00}|{div}|{n}|{half:0.00}";
            if (key == sideKey) return;
            bool first = sideKey.Length == 0;
            sideKey = key;
            var xs = new List<float>();
            if (hall > 0.05f)
            {
                float hw = hall * 0.5f;
                if (n > 1 && hw < half - 0.15f) { xs.Add(-half - hw); xs.Add(-half + hw); xs.Add(half - hw); xs.Add(half + hw); }   // a hallway each
                else if (n > 1) { xs.Add(-half - hw); xs.Add(half + hw); }                                                         // one shared
                else { xs.Add(-hw); xs.Add(hw); }
            }
            if (div && n > 1) xs.Add(0f);
            // from 4 m in front of the dummies (z 3) to the back wall's face (z 9.5)
            const float z0 = -1f, z1 = 9.5f;
            for (int i = 0; i < sideVis.Length; i++)
            {
                bool on = i < xs.Count && Mathf.Abs(xs[i]) < 3.45f;
                sideVis[i].SetActive(on); if (sideWalk[i] != null) sideWalk[i].SetActive(on);
                if (!on) continue;
                var at = new Vector3(xs[i], 1.8f, (z0 + z1) * 0.5f); var size = new Vector3(0.2f, 3.6f, z1 - z0);
                sideVis[i].transform.localPosition = at; sideVis[i].transform.localScale = size;
                if (sideWalk[i] != null) { sideWalk[i].transform.localPosition = at; sideWalk[i].transform.localScale = size; }
            }
            wallKey = "";   // the movable wall's width follows the dummies' spots
            if (!first && Range.Active) { ClearBlood(); Range.Tell(xs.Count == 0 ? "No hallway walls" : (hall > 0.05f ? $"Hallway {hall:0.0} m wide" : "") + (div && n > 1 ? (hall > 0.05f ? ", " : "") + "wall between the dummies" : "")); }
        }

        static GameObject evenRoot;
        internal static void EvenLight() { if (evenRoot != null) evenRoot.SetActive(Plugin.RangeEvenLight.Value); }

        static void Light(string name, Vector3 at, float intensity, Transform parent = null, float range = 12f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent != null ? parent : root.transform, false);
            go.transform.localPosition = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.range = range; l.intensity = intensity; l.color = new Color(1f, 0.97f, 0.92f);
            l.shadows = LightShadows.None;
        }

        internal static void SetLive(bool on)
        {
            Live = on;
            if (Cam != null) Cam.enabled = on;
        }

        // every frame while open: decals into the room camera, overlays, the stand-in shown only without a dummy
        internal static void Tick()
        {
            if (root == null) return;
            PlaceWall();
            PlaceSides();   // 1.2.39
            if (standIn != null)
            {
                standIn.gameObject.SetActive(Dummy.Ps[0] == null);
                standIn.position = StandOf(0) + new Vector3(0f, 0.85f, 0f);
            }
            // 1.2.16: the picture at most 30 times a second (it drew the whole room again every frame)
            if (Live && Cam != null)
            {
                // 1.2.81: "Hit designer picture: pictures per second" (each one draws the whole room and its blood again)
                float fps = Plugin.RangePictureFps.Value;
                bool draw = fps > 0.5f && Time.unscaledTime >= nextPicture;
                Cam.enabled = draw;
                if (draw) nextPicture = Time.unscaledTime + 1f / Mathf.Max(1f, fps);
            }
            if (Cam != null && Cam.allowHDR != RealColours) Cam.allowHDR = RealColours;   // 1.2.30
            if (Live && Cam != null && Cam.enabled)
            {
                cb.Clear();
                cb.GetTemporaryRT(normalsId, -1, -1);
                cb.Blit(BuiltinRenderTextureType.GBuffer2, normalsId);
                cb.SetRenderTarget(gbufs, BuiltinRenderTextureType.CameraTarget);   // 1.2.25: one array (was a new one every picture)
                foreach (var kv in World.AllMeshes())
                    if (kv.Key != null && kv.Value != null && kv.Value.Mesh != null) cb.DrawMesh(kv.Value.Mesh, Matrix4x4.identity, kv.Key);
                cb.ReleaseTemporaryRT(normalsId);
            }
            // 1.2.0: the marks also in the room itself (every camera) when asked for
            DrawOverlays();
            Stats();
        }

        // ---------------- what a hit made ----------------
        internal sealed class Mark { public Vector3 P, N, From; public string Src; public bool Floor; }
        internal static readonly List<Mark> Marks = new List<Mark>();
        internal static readonly Dictionary<string, int[]> Count = new Dictionary<string, int[]>();   // src -> floor, wall
        internal static float HitAt = -99f;
        internal static double MsSum, MsPeak; internal static int MsFrames;
        internal static bool ShowMarks = true, ShowPaths = true, ShowRings = true;
        // 1.2.30 (user: blood in the picture is white, make it red): the game's blood decals are made for its HDR picture; drawn into
        // the room camera without HDR their dark red comes out white. On = the room camera draws in HDR (real colours).
        internal const bool RealColours = true;   // 1.3.0.6: always (off only hid the blood)
        // 1.2.30 (user: once drawn, tick which effects get lines; all overlapping is messy): line kinds hidden in the picture / room
        internal static readonly HashSet<string> Hidden = new HashSet<string>();
        internal static void HideKind(string k, bool hide) { if (hide ? Hidden.Add(k) : Hidden.Remove(k)) dirty = true; }
        internal static void ShowAllKinds() { if (Hidden.Count > 0) { Hidden.Clear(); dirty = true; } }
        internal static readonly List<(Vector3 c, float r, Color col)> Rings = new List<(Vector3, float, Color)>();

        internal static void Clear() { Marks.Clear(); Count.Clear(); Lines.Clear(); MsSum = MsPeak = 0; MsFrames = 0; dirty = true; }

        // ---------------- 1.2.1: every drop's real flight ----------------
        internal sealed class Line { public Vector3 P0, V0; public float T; public string Src, Mark; public bool Landed, OnLines; }
        internal static readonly List<Line> Lines = new List<Line>();
        internal static bool BySource => Plugin.RangeLineColours != null && Plugin.RangeLineColours.Value == "Where it came from";

        // from Spray.Fly: thrown at p0 with v0, landed (or gave up) after t s, from a wound at origin
        internal static void Flew(Vector3 p0, Vector3 v0, float t, Vector3 origin, string src, string mark, bool landed)
        {
            if (Lines.Count >= 4000 || t <= 0f) return;
            bool on = Dummy.Count > 1 && Dummy.Ps[1] != null && Flat(origin, StandOf(1)) < 0.9f;
            Lines.Add(new Line { P0 = p0, V0 = v0, T = t, Src = src, Mark = mark, Landed = landed, OnLines = on });
            dirty = true;
            Range.Hit();
        }
        static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return (a - b).magnitude; }

        internal static string KeyOf(Line l) => BySource ? l.Src : l.Mark;
        internal static Color LineColor(Line l) => BySource ? ColorOf(l.Src) : MarkColor(l.Mark);
        internal static Color MarkColor(string m)
        {
            switch (m)
            {
                case "Spatter": return new Color(1f, 0.85f, 0.2f);
                case "Spatter with runs": return new Color(0.45f, 0.95f, 0.4f);
                case "Small drop": return new Color(0.35f, 0.85f, 1f);
                case "Heavy drop": return new Color(0.35f, 0.45f, 1f);
                case "Big splat": return new Color(1f, 0.35f, 0.9f);
                case "Gush stream": return new Color(1f, 0.3f, 0.3f);
                default: return new Color(0.7f, 0.7f, 0.7f);
            }
        }

        // what the colours mean, with how many lines of each (only the lines dummy's, or all)
        internal static List<(string key, Color col, int n, int missed)> Legend(bool onlyLines)
        {
            var d = new Dictionary<string, (int n, int miss)>();
            foreach (var l in Lines)
            {
                if (onlyLines && !l.OnLines) continue;
                var k = KeyOf(l);
                d.TryGetValue(k, out var c);
                d[k] = (c.n + 1, c.miss + (l.Landed ? 0 : 1));
            }
            var r = new List<(string, Color, int, int)>();
            foreach (var kv in d) r.Add((kv.Key, BySource ? ColorOf(kv.Key) : MarkColor(kv.Key), kv.Value.n, kv.Value.miss));
            r.Sort((a, b) => b.Item3.CompareTo(a.Item3));
            return r;
        }
        internal static void StartHit() { HitAt = Time.time; MsSum = MsPeak = 0; MsFrames = 0; }

        internal static void Landed(Vector3 p, Vector3 n, Vector3 from, string src)
        {
            if (Marks.Count >= 3000) return;
            bool floor = n.y > 0.6f;
            Marks.Add(new Mark { P = p, N = n, From = from, Src = src, Floor = floor });
            if (!Count.TryGetValue(src, out var c)) Count[src] = c = new int[2];
            c[floor ? 0 : 1]++;
            dirty = true;
            Range.Hit();
        }

        static void Stats()
        {
            if (Time.time - HitAt > 4f) return;
            double ms = Blood.LastMs; MsSum += ms; MsFrames++; if (ms > MsPeak) MsPeak = ms;
        }

        internal static Color ColorOf(string src)
        {
            switch (src)
            {
                case "Entry squirt": return new Color(1f, 1f, 1f);
                case "Exit spray": return new Color(0.42f, 0.71f, 1f);
                case "Exit burst": return new Color(0.95f, 0.70f, 0.24f);
                case "Under the hit": return new Color(1f, 0.35f, 0.37f);
                case "Open area plume": return new Color(1f, 0.55f, 0.75f);
                case "All-round drops": return new Color(0.37f, 0.88f, 0.82f);
                case "Head blowout": return new Color(0.70f, 0.55f, 1f);
                case "Gush": return new Color(1f, 0.45f, 0.62f);
                case "Gibs": return new Color(0.6f, 0.9f, 0.4f);
                default: return new Color(0.7f, 0.7f, 0.7f);
            }
        }

        // ---------------- overlays ----------------
        static Material lineMat;
        static Mesh dotMesh, pathMesh, worldMesh, ringMesh, previewMesh;
        // 1.2.5 flight path editor: arcs drawn this frame (FlightPaths fills it every frame), in the room and the picture
        internal static readonly List<(List<Vector3> pts, Color col)> Preview = new List<(List<Vector3>, Color)>();
        static bool dirty = true;
        static float nextBuild, nextPicture;
        static readonly RenderTargetIdentifier[] gbufs = { BuiltinRenderTextureType.GBuffer0, BuiltinRenderTextureType.GBuffer1, BuiltinRenderTextureType.GBuffer2, BuiltinRenderTextureType.GBuffer3 };
        static int ringsHash;

        static int pathN, worldN;
        static string lastMode; static bool lastWorldAll;

        static void DrawOverlays()
        {
            if (lineMat == null)
            {
                var sh = Shader.Find("Hidden/Internal-Colored");
                if (sh == null) return;
                lineMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                lineMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); lineMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                lineMat.SetInt("_Cull", (int)CullMode.Off); lineMat.SetInt("_ZWrite", 0); lineMat.SetInt("_ZTest", (int)CompareFunction.LessEqual);
                dotMesh = new Mesh { name = "B&G room dots" }; dotMesh.MarkDynamic();
                pathMesh = new Mesh { name = "B&G room paths" }; pathMesh.MarkDynamic();
                worldMesh = new Mesh { name = "B&G lines dummy paths" }; worldMesh.MarkDynamic();
                ringMesh = new Mesh { name = "B&G room rings" }; ringMesh.MarkDynamic();
            }
            bool worldAll = Range.Active && Plugin.RangeWorldMarks.Value;
            string mode = Plugin.RangeLineColours != null ? Plugin.RangeLineColours.Value : "";
            if (mode != lastMode || worldAll != lastWorldAll) { lastMode = mode; lastWorldAll = worldAll; dirty = true; }
            // 1.2.16: at most 4 rebuilds a second (each landing flagged a rebuild of up to 4000 flights x 24 segments)
            if (dirty && Time.unscaledTime >= nextBuild) { BuildDots(); BuildPaths(worldAll); dirty = false; nextBuild = Time.unscaledTime + 0.25f; }
            int h = Rings.Count; foreach (var r in Rings) h = h * 31 + r.r.GetHashCode() + r.c.GetHashCode();
            if (HasShot) h = h * 31 + ShotA.GetHashCode() * 7 + ShotB.GetHashCode();
            if (h != ringsHash) { BuildRings(); ringsHash = h; }
            var big = new Bounds(O, Vector3.one * 100f);
            if (ShowMarks && Marks.Count > 0 && (Live || worldAll)) { dotMesh.bounds = big; Graphics.DrawMesh(dotMesh, Matrix4x4.identity, lineMat, 0, worldAll ? null : Cam); }
            if (Live && ShowPaths && pathN > 0) { pathMesh.bounds = big; Graphics.DrawMesh(pathMesh, Matrix4x4.identity, lineMat, 0, Cam); }
            if (Range.Active && worldN > 0) { worldMesh.bounds = big; Graphics.DrawMesh(worldMesh, Matrix4x4.identity, lineMat, 0, null); }
            if (Preview.Count > 0 && Range.Active)
            {
                if (previewMesh == null) { previewMesh = new Mesh { name = "B&G path preview" }; previewMesh.MarkDynamic(); }
                var pv = bufV; var pc = bufC; var pi = bufI; pv.Clear(); pc.Clear(); pi.Clear();   // 1.2.91.9: reused (was new every frame)
                foreach (var (pts, col) in Preview)
                    for (int k = 1; k < pts.Count; k++) { pi.Add(pv.Count); pv.Add(pts[k - 1]); pc.Add(col); pi.Add(pv.Count); pv.Add(pts[k]); pc.Add(col); }
                previewMesh.Clear(); previewMesh.indexFormat = IndexFormat.UInt32; previewMesh.SetVertices(pv); previewMesh.SetColors(pc); previewMesh.SetIndices(pi, MeshTopology.Lines, 0);
                previewMesh.bounds = big;
                Graphics.DrawMesh(previewMesh, Matrix4x4.identity, lineMat, 0, null);
            }
            if (Live && (ShowRings && Rings.Count > 0 || HasShot)) { ringMesh.bounds = big; Graphics.DrawMesh(ringMesh, Matrix4x4.identity, lineMat, 0, Cam); }
        }

        // 1.2.91.9 (user: memory in the test range; the log put 400-650 MB / 30 s of garbage on "upload+range+designer"): the line and
        // dot meshes are built in these lists, kept and reused (they were new lists every rebuild: up to ~13 MB a rebuild with 4000
        // flights, 4 rebuilds a second while shooting), and indices go in as lists (no ToArray copy)
        static readonly List<Vector3> bufV = new List<Vector3>(), bufV2 = new List<Vector3>();
        static readonly List<Color> bufC = new List<Color>(), bufC2 = new List<Color>();
        static readonly List<int> bufI = new List<int>(), bufI2 = new List<int>();
        static readonly Vector3[] crossAxes = { Vector3.right, Vector3.up, Vector3.forward };

        static void BuildDots()
        {
            var v = bufV; var c = bufC; var t = bufI; v.Clear(); c.Clear(); t.Clear();
            foreach (var m in Marks)
            {
                if (Hidden.Count > 0 && BySource && Hidden.Contains(m.Src)) continue;   // 1.2.30
                Vector3 n = m.N.sqrMagnitude > 0.1f ? m.N.normalized : Vector3.up;
                Vector3 a = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized, b = Vector3.Cross(n, a);
                Vector3 p = m.P + n * 0.006f; float s = 0.018f;
                int i0 = v.Count; var col = ColorOf(m.Src);
                v.Add(p + a * s); v.Add(p + b * s); v.Add(p - a * s); v.Add(p - b * s);
                for (int k = 0; k < 4; k++) c.Add(col);
                t.Add(i0); t.Add(i0 + 1); t.Add(i0 + 2); t.Add(i0); t.Add(i0 + 2); t.Add(i0 + 3);
            }
            dotMesh.Clear(); dotMesh.indexFormat = IndexFormat.UInt32; dotMesh.SetVertices(v); dotMesh.SetColors(c); dotMesh.SetTriangles(t, 0);
        }

        // the real flights (no drag in Spray.Fly: p0 + v0 t + g t^2 / 2), a small cross where each landed; the lines dummy's lines (or
        // all with "marks in the world") go into the mesh drawn in the room itself, the rest only into the window picture
        static void BuildPaths(bool worldAll)
        {
            var pv = bufV; var pc = bufC; var pi = bufI; var wv = bufV2; var wc = bufC2; var wi = bufI2;
            pv.Clear(); pc.Clear(); pi.Clear(); wv.Clear(); wc.Clear(); wi.Clear();
            Vector3 g = Physics.gravity;
            foreach (var l in Lines)
            {
                if (Hidden.Count > 0 && Hidden.Contains(KeyOf(l))) continue;   // 1.2.30
                bool w = worldAll || l.OnLines;
                var v = w ? wv : pv; var c = w ? wc : pc; var idx = w ? wi : pi;
                var col = LineColor(l); col.a = l.Landed ? 0.9f : 0.35f;
                int segs = Mathf.Clamp(Mathf.CeilToInt(l.T / 0.04f), 2, 24);
                Vector3 prev = l.P0;
                for (int k = 1; k <= segs; k++)
                {
                    float t = l.T * k / segs;
                    Vector3 q = l.P0 + l.V0 * t + 0.5f * t * t * g;
                    idx.Add(v.Count); v.Add(prev); c.Add(col); idx.Add(v.Count); v.Add(q); c.Add(col);
                    prev = q;
                }
                if (l.Landed)
                {
                    const float s = 0.015f;
                    foreach (var a in crossAxes)
                    { idx.Add(v.Count); v.Add(prev - a * s); c.Add(col); idx.Add(v.Count); v.Add(prev + a * s); c.Add(col); }
                }
            }
            pathMesh.Clear(); pathMesh.indexFormat = IndexFormat.UInt32; pathMesh.SetVertices(pv); pathMesh.SetColors(pc); pathMesh.SetIndices(pi, MeshTopology.Lines, 0);
            worldMesh.Clear(); worldMesh.indexFormat = IndexFormat.UInt32; worldMesh.SetVertices(wv); worldMesh.SetColors(wc); worldMesh.SetIndices(wi, MeshTopology.Lines, 0);
            pathN = pi.Count; worldN = wi.Count;
        }

        static void BuildRings()
        {
            var v = bufV; var c = bufC; var idx = bufI; v.Clear(); c.Clear(); idx.Clear();
            foreach (var r in Rings)
            {
                Vector3 prev = r.c + new Vector3(r.r, 0.01f, 0f);
                for (int k = 1; k <= 72; k++)
                {
                    float a = k / 72f * Mathf.PI * 2f;
                    Vector3 q = r.c + new Vector3(Mathf.Cos(a) * r.r, 0.01f, Mathf.Sin(a) * r.r);
                    if (k % 2 == 1) { idx.Add(v.Count); v.Add(prev); c.Add(r.col); idx.Add(v.Count); v.Add(q); c.Add(r.col); }
                    prev = q;
                }
            }
            if (HasShot)
            {
                // the test shot: dashed from its start, solid through the aim point and 1 m on
                var sc = new Color(1f, 1f, 0.55f, 0.95f);
                Vector3 d = (ShotB - ShotA); float len = d.magnitude; if (len > 0.01f) d /= len;
                for (float t = 0f; t < len; t += 0.16f) { idx.Add(v.Count); v.Add(ShotA + d * t); c.Add(sc); idx.Add(v.Count); v.Add(ShotA + d * Mathf.Min(len, t + 0.08f)); c.Add(sc); }
                idx.Add(v.Count); v.Add(ShotB); c.Add(sc); idx.Add(v.Count); v.Add(ShotB + d * 1f); c.Add(sc);
                idx.Add(v.Count); v.Add(ShotA - Vector3.up * 0.05f); c.Add(sc); idx.Add(v.Count); v.Add(ShotA + Vector3.up * 0.05f); c.Add(sc);
            }
            ringMesh.Clear(); ringMesh.SetVertices(v); ringMesh.SetColors(c); ringMesh.SetIndices(idx, MeshTopology.Lines, 0);
        }

        // the room's blood, gore pieces and marks gone (the raid's stay)
        internal static int ClearBlood()
        {
            int n = 0;
            // 1.3.0.15 (user: blood pools were not always cleaned up): only the marks already made went; pools still spreading, drops
            // in the air, runs, drips, gushes and jets painted new ones right after. Now those stop first (as Body Cleanup's ClearBlood).
            try { Spray.Reset(); Artery.Reset(); NeckSoak.Clear(); Footprints.Clear(); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] room clear: under way " + e.Message); }
            try { n += World.ClearIn(Box); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] room clear: " + e.Message); }
            try { n += Atsuko.Gore.GoreApi.ClearIn(Box); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] room gore clear: " + e.Message); }
            Clear();
            return n;
        }

        // ---------------- game input off while the window is open ----------------
        static readonly List<ECommand> noCommands = new List<ECommand>();
        static float[] noAxes;
        internal static void InputPre(ref List<ECommand> commandsList, ref float[] axesList)
        {
            if (!Designer.Open) return;
            commandsList = noCommands; noCommands.Clear();
            if (axesList != null) { if (noAxes == null || noAxes.Length != axesList.Length) noAxes = new float[axesList.Length]; Array.Clear(noAxes, 0, noAxes.Length); axesList = noAxes; }
        }
    }
}
