using System;
using System.Collections.Generic;
using EFT.InputSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    internal static class TestRoom
    {
        static GameObject root;
        internal static GameObject Root => root;
        internal static Camera Cam;
        internal static RenderTexture Rt, Rt2;
        static bool second;
        internal static bool ForceLow; internal static void TestEvent(CameraEvent e) { Cam.RemoveAllCommandBuffers(); Cam.AddCommandBuffer(e, cb); }
        static CommandBuffer cb;
        static Transform standIn;
        internal static Bounds Box;
        internal static Vector3 O;
        static readonly int normalsId = Shader.PropertyToID("_NormalsCopy");
        internal static string MatNote = "";
        const float Depth = 1500f;
        internal static Vector3 D => O + new Vector3(0f, 0f, 3f);
        internal static float HalfApart => Plugin.RangeSpacing != null ? Mathf.Clamp(Plugin.RangeSpacing.Value, 1f, 6f) * 0.5f : 1.3f;
        internal static Vector3 StandOf(int i) => D + new Vector3(Dummy.Count > 1 ? (i == 0 ? -HalfApart : HalfApart) : 0f, 0.05f, 0f);
        internal static Vector3 Stand => StandOf(Dummy.Target);
        internal static Vector3 Muzzle => MuzzleFor(Stand + new Vector3(0f, 1.4f, 0f));

        internal static int RoomMask;
        internal static Vector3 MuzzleFor(Vector3 aim)
        {
            float side = Plugin.ShotSide != null ? Plugin.ShotSide.Value : 0f, up = Plugin.ShotAbove != null ? Plugin.ShotAbove.Value : 0f;
            float dist = Plugin.ShotDist != null ? Plugin.ShotDist.Value : 2.6f;
            Vector3 dir = Quaternion.Euler(up, side, 0f) * Vector3.back;
            if (RoomMask != 0 && Physics.Raycast(aim, dir, out var h, dist, RoomMask, QueryTriggerInteraction.Ignore))
                return h.point - dir * 0.12f;
            return aim + dir * dist;
        }

        internal static bool HasShot; internal static Vector3 ShotA, ShotB;
        internal static bool Built => root != null;
        internal static bool Live;
        internal static bool Recording => root != null && (Live || Range.Active);

        internal static bool In(Vector3 p) => root != null && Box.Contains(p);
        internal static bool Space(out Vector3 min, out Vector3 max) { bool on = root != null; min = on ? Box.min : default; max = on ? Box.max : default; return on; }
        internal static Vector3 Eye(Vector3 p, Vector3 mainCam) => Cam != null && Live && In(p) ? Cam.transform.position : mainCam;

        internal static float Yaw = -25f, Pitch = 18f, Dist = 4.2f;
        internal static Vector3 Focus = new Vector3(0f, 1.0f, 0.4f);
        internal static void View(int v)
        {
            switch (v)
            {
                case 1: Yaw = -90f; Pitch = 8f; Dist = 3.0f; Focus = new Vector3(0f, 0.9f, 0.6f); break;
                case 2: Yaw = 0f; Pitch = 80f; Dist = 4.8f; Focus = new Vector3(0f, 0f, 0.6f); break;
                case 3: Yaw = -30f; Pitch = 12f; Dist = 1.6f; Focus = new Vector3(0f, 1.25f, 0.1f); break;
                case 4: Yaw = 150f; Pitch = 15f; Dist = 3.0f; Focus = new Vector3(0f, 1.0f, 0.6f); break;
                default: Yaw = -25f; Pitch = 18f; Dist = 4.2f; Focus = new Vector3(0f, 1.0f, 0.4f); break;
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
            RoomLook.Reset();
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null; Cam = null; cb = null; standIn = null; movVis = movWalk = null; wallKey = "";
            for (int i = 0; i < sideVis.Length; i++) { sideVis[i] = null; sideWalk[i] = null; } sideKey = "";
            if (Rt != null) { Rt.Release(); UnityEngine.Object.Destroy(Rt); Rt = null; }
            if (Rt2 != null) { Rt2.Release(); UnityEngine.Object.Destroy(Rt2); Rt2 = null; }
            Clear();
        }

        static void Build()
        {
            O = new Vector3(0f, -Depth, 0f);
            root = new GameObject("Blood & Gore test room");
            root.transform.position = O;
            int ballistic = PickLayer(), walk = LayerMask.NameToLayer("LowPolyCollider");
            propHit = ballistic; propWalk = walk;
            RoomMask = (1 << ballistic) | (walk >= 0 ? 1 << walk : 0);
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
            Box3("floor", new Vector3(0f, -3f, 1.05f), new Vector3(13.2f, 6f, 23.1f), floorMat, ballistic, walk);
            Box3("ceiling", new Vector3(0f, 6.6f, 1.05f), new Vector3(13.2f, 6f, 23.1f), wallMat, ballistic, walk);
            Box3("back wall", new Vector3(0f, 1.8f, 12.5f), new Vector3(13.2f, 3.8f, 6f), wallMat, ballistic, walk);
            Box3("front wall", new Vector3(0f, 1.8f, -10.4f), new Vector3(13.2f, 3.8f, 6f), wallMat, ballistic, walk);
            Box3("left wall", new Vector3(-6.5f, 1.8f, 1.05f), new Vector3(6f, 3.8f, 23.1f), wallMat, ballistic, walk);
            Box3("right wall", new Vector3(6.5f, 1.8f, 1.05f), new Vector3(6f, 3.8f, 23.1f), wallMat, ballistic, walk);
            movVis = Box3("movable wall", Vector3.zero, Vector3.one, MakeMat(new Color(0.62f, 0.64f, 0.66f)), ballistic, walk, out movWalk);
            wallKey = "";
            var sideMat = MakeMat(new Color(0.64f, 0.63f, 0.61f));
            for (int i = 0; i < sideVis.Length; i++) sideVis[i] = Box3("side wall " + i, Vector3.zero, Vector3.one, sideMat, ballistic, walk, out sideWalk[i]);
            sideKey = "";
            HookCam();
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
            evenRoot = new GameObject("even lights"); evenRoot.transform.SetParent(root.transform, false);
            foreach (var x in new[] { -3.0f, 3.0f })
            {
                foreach (var z in new[] { -6.9f, -2.5f, 1.5f, 5.5f, 9.0f }) Light("even wall", new Vector3(x, 3.2f, z), 0.9f, evenRoot.transform, 7f);
                foreach (var z in new[] { 1.6f, 4.4f }) Light("even body", new Vector3(x * 0.8f, 1.0f, z), 0.7f, evenRoot.transform, 5f);
            }
            Light("even body behind", new Vector3(0f, 1.2f, 5.8f), 0.7f, evenRoot.transform, 5f);
            Light("even front", new Vector3(0f, 1.4f, -1.0f), 0.6f, evenRoot.transform, 6f);
            EvenLight();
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
            var sh = Shader.Find("p0/Reflective/Bumped Specular SMap");
            MatNote = "p0 Bumped Specular SMap";
            if (sh == null) { sh = Shader.Find("Standard"); MatNote = "Standard"; }
            if (sh == null) { sh = Shader.Find("Legacy Shaders/Diffuse"); MatNote = "Legacy Diffuse"; }
            if (sh == null) { sh = Shader.Find("Diffuse"); MatNote = "Diffuse"; }
            if (sh == null) { MatNote = "none found"; return null; }
            var m = new Material(sh) { color = c };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.15f);
            if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", new Color(0.08f, 0.08f, 0.08f));
            Plugin.Log.LogInfo($"[Blood & Gore] test room material {MatNote}: queue {m.renderQueue}, passes {m.passCount}, deferred tag '{m.GetTag("LightMode", true)}'");
            return m;
        }

        static void Box3(string name, Vector3 at, Vector3 size, Material m, int layer, int walkLayer) => Box3(name, at, size, m, layer, walkLayer, out _);
        static GameObject Box3(string name, Vector3 at, Vector3 size, Material m, int layer, int walkLayer, out GameObject walkGo)
        {
            walkGo = null;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at; go.transform.localScale = size;
            if (m != null) go.GetComponent<Renderer>().sharedMaterial = m;
            RoomLook.Add(go, m);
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
                x.transform.SetParent(walkGo != null ? walkGo.transform : go.transform, false);
                x.transform.localPosition = Vector3.zero; x.transform.localRotation = Quaternion.identity; x.transform.localScale = Vector3.one;
                x.AddComponent<BoxCollider>();
                x.layer = extraLayer;
            }
            return go;
        }

        static readonly List<Vector3> s2 = new List<Vector3>();
        static void M(string name, List<Vector3> v, List<int> tr, Vector3 at, Material m)
        {
            var mesh = new Mesh { name = name }; var uv3 = new UnityEngine.Vector3[v.Count]; for (int i = 0; i < uv3.Length; i++) uv3[i] = v[i]; mesh.vertices = uv3; mesh.triangles = tr.ToArray(); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var g = new GameObject(name); g.transform.SetParent(root.transform, false); g.transform.localPosition = at; g.layer = propHit;
            g.AddComponent<MeshFilter>().sharedMesh = mesh; var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = m; g.AddComponent<MeshCollider>().sharedMesh = mesh; props.Add(g);
        }
        static int propHit, propWalk; static string propSet = ""; static readonly List<GameObject> props = new List<GameObject>();
        internal static void Props(string set)
        {
            if (set == propSet && (set == "" || props.Count > 0 && props[0] != null)) return;
            foreach (var g in props) if (g != null) { g.SetActive(false); UnityEngine.Object.Destroy(g); }
            props.Clear(); propSet = set;
            if (set == "" || root == null) return;
            var stone = MakeMat(new Color(0.60f, 0.59f, 0.56f)); var wood = MakeMat(new Color(0.52f, 0.44f, 0.34f));
            void B(Vector3 at, Vector3 size, Material m) { var v = Box3("prop", at, size, m, propHit, propWalk, out var w); props.Add(v); if (w != null) props.Add(w); }
            switch (set)
            {
                case "flow_stairs":
                    B(new Vector3(0f, 0.425f, -0.35f), new Vector3(1.5f, 0.85f, 1.1f), stone);
                    for (int i = 0; i < 4; i++) { float h = 0.68f - 0.17f * i; B(new Vector3(0f, h * 0.5f, -1.05f - 0.30f * i), new Vector3(1.5f, h, 0.30f), stone); }
                    break;
                case "flow_bench":
                    B(new Vector3(0f, 0.43f, -0.9f), new Vector3(1.5f, 0.05f, 0.42f), wood);
                    B(new Vector3(-0.55f, 0.2025f, -0.9f), new Vector3(0.07f, 0.405f, 0.36f), wood); B(new Vector3(0.55f, 0.2025f, -0.9f), new Vector3(0.07f, 0.405f, 0.36f), wood);
                    break;
                case "flow_rail":
                    {
                        const int G = 25; var v = new List<Vector3>(); var tr = new List<int>(); const float W = 2.6f;
                        for (int z = 0; z < G; z++) for (int x = 0; x < G; x++)
                            { float fx = (x / (G - 1f) - 0.5f) * W, fz = (z / (G - 1f) - 0.5f) * W; v.Add(new Vector3(fx, 0.22f - 0.16f * (fx / W + 0.5f) - 0.05f * (fz / W + 0.5f) + (Mathf.PerlinNoise(fx * 2.3f + 5f, fz * 2.3f + 9f) - 0.5f) * 0.14f, fz)); }
                        for (int z = 0; z < G - 1; z++) for (int x = 0; x < G - 1; x++) { int a = z * G + x; tr.AddRange(new[] { a, a + G, a + 1, a + 1, a + G, a + G + 1 }); }
                        M("gravel", v, tr, new Vector3(0f, 0f, -0.9f), stone);
                        var s = new List<Vector3>(); var st = new List<int>();
                        void Ring(float hx, float hz, float y) { s.Add(new Vector3(-hx, y, -hz)); s.Add(new Vector3(hx, y, -hz)); s.Add(new Vector3(hx, y, hz)); s.Add(new Vector3(-hx, y, hz)); }
                        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 e) { int k = s2.Count; s2.Add(a); s2.Add(b); s2.Add(c); s2.Add(e); st.AddRange(new[] { k, k + 2, k + 1, k, k + 3, k + 2 }); }
                        Ring(0.65f, 0.22f, -0.05f); Ring(0.52f, 0.145f, 0.13f); Ring(0.50f, 0.125f, 0.15f);
                        s2.Clear(); for (int r = 0; r < 2; r++) for (int i = 0; i < 4; i++) { int j = (i + 1) % 4; Quad(s[r * 4 + i], s[r * 4 + j], s[r * 4 + 4 + j], s[r * 4 + 4 + i]); }
                        Quad(s[8], s[9], s[10], s[11]);
                        M("sleeper", s2, st, new Vector3(0f, 0.17f, -0.9f), MakeMat(new Color(0.72f, 0.71f, 0.68f)));
                        break;
                    }
                case "flow_crate":
                    B(new Vector3(-3.15f, 0.55f, 0.7f), new Vector3(0.7f, 1.1f, 1.1f), wood);
                    B(new Vector3(-2.785f, 0.62f, 0.7f), new Vector3(0.03f, 0.09f, 1.1f), wood); B(new Vector3(-2.785f, 0.05f, 0.7f), new Vector3(0.03f, 0.10f, 1.1f), wood);
                    break;
            }
            var lamp = new GameObject("prop lamp"); lamp.transform.SetParent(root.transform, false); lamp.transform.localPosition = set == "flow_crate" ? new Vector3(-1.2f, 1.5f, -0.2f) : new Vector3(-1.0f, 1.5f, -3.0f);
            var li = lamp.AddComponent<Light>(); li.type = LightType.Point; li.range = 7f; li.intensity = 1.5f; li.color = new Color(1f, 0.97f, 0.92f); li.shadows = LightShadows.None; props.Add(lamp);
            Physics.SyncTransforms();
        }

        static GameObject movVis, movWalk;
        static int extraLayer = -1;
        static string wallKey = "";
        internal static float WallDist => Plugin.RangeWallDist != null ? Plugin.RangeWallDist.Value : 0f;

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
                float hx = HalfApart, ow = Mathf.Min(2.4f, hx * 2f - 0.2f);
                if (n > 1 && which == "Left dummy only") { cx = -hx; w = ow; }
                else if (n > 1 && which == "Right dummy only") { cx = hx; w = ow; }
                var at = new Vector3(cx, 1.8f, 3f + d + 0.1f); var size = new Vector3(w, 3.6f, 0.2f);
                movVis.transform.localPosition = at; movVis.transform.localScale = size;
                if (movWalk != null) { movWalk.transform.localPosition = at; movWalk.transform.localScale = size; }
            }
            if (!first && Range.Active) { ClearBlood(); Range.Tell(on ? $"Wall {d:0.0} m behind {(n > 1 && which != "Both dummies" ? which.Replace(" only", "").ToLower() : "the dummies")}" : "No movable wall (the far wall is 6.6 m behind)"); }
        }

        static readonly GameObject[] sideVis = new GameObject[5], sideWalk = new GameObject[5];
        static string sideKey = "";
        static readonly Renderer[] sideHidden = new Renderer[5];
        static bool camHooked;
        static void HookCam() { if (camHooked) return; camHooked = true; Atsuko.BloodFlow.Spt5.AddPreCull(SidePre); Atsuko.BloodFlow.Spt5.AddPostRender(SidePost); }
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
                if (n > 1 && hw < half - 0.15f) { xs.Add(-half - hw); xs.Add(-half + hw); xs.Add(half - hw); xs.Add(half + hw); }
                else if (n > 1) { xs.Add(-half - hw); xs.Add(half + hw); }
                else { xs.Add(-hw); xs.Add(hw); }
            }
            if (div && n > 1) xs.Add(0f);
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
            wallKey = "";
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
            RoomLook.Add(l);
        }

        internal static void SetLive(bool on)
        {
            Live = on;
            if (Cam != null) Cam.enabled = on;
        }

        internal static void Tick()
        {
            if (root == null) return;
            PlaceWall();
            PlaceSides();
            RoomLook.Tick();
            if (standIn != null)
            {
                standIn.gameObject.SetActive(Dummy.Ps[0] == null);
                standIn.position = StandOf(0) + new Vector3(0f, 0.85f, 0f);
            }
            if (Live && Cam != null)
            {
                float fps = Plugin.RangePictureFps.Value;
                if (Designer.Simple) fps = Mathf.Max(fps, Designer.Two ? 40f : 24f);
                bool draw = fps > 0.5f && Time.unscaledTime >= nextPicture;
                Cam.enabled = draw;
                if (draw) nextPicture = Time.unscaledTime + 1f / Mathf.Max(1f, fps);
                if (draw)
                {
                    second = Designer.Two && !second;
                    if (second && Rt2 == null) { Rt2 = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32) { name = "B&G test room 2", antiAliasing = 1 }; Rt2.Create(); }
                    var to = second ? Rt2 : Rt; if (Cam.targetTexture != to) Cam.targetTexture = to;
                    Designer.Pose(second ? 1 : 0);
                }
            }
            if (Cam != null && Cam.allowHDR != (RealColours && !ForceLow)) Cam.allowHDR = RealColours && !ForceLow;
            if (Live && Cam != null && Cam.enabled)
            {
                cb.Clear();
                cb.GetTemporaryRT(normalsId, -1, -1);
                cb.Blit(BuiltinRenderTextureType.GBuffer2, normalsId);
                gbufs[3] = Cam.allowHDR ? BuiltinRenderTextureType.CameraTarget : BuiltinRenderTextureType.GBuffer3;
                cb.SetRenderTarget(gbufs, BuiltinRenderTextureType.CameraTarget);
                foreach (var kv in World.AllMeshes())
                    if (kv.Key != null && kv.Value != null && kv.Value.Mesh != null) cb.DrawMesh(kv.Value.Mesh, Matrix4x4.identity, kv.Key);
                cb.ReleaseTemporaryRT(normalsId);
            }
            DrawOverlays();
            Stats();
        }

        internal sealed class Mark { public Vector3 P, N, From; public string Src; public bool Floor; }
        internal static readonly List<Mark> Marks = new List<Mark>();
        internal static readonly Dictionary<string, int[]> Count = new Dictionary<string, int[]>();
        internal static float HitAt = -99f;
        internal static double MsSum, MsPeak; internal static int MsFrames;
        internal static bool ShowMarks = true, ShowPaths = true, ShowRings = true;
        internal const bool RealColours = true;
        internal static readonly HashSet<string> Hidden = new HashSet<string>();
        internal static void HideKind(string k, bool hide) { if (hide ? Hidden.Add(k) : Hidden.Remove(k)) dirty = true; }
        internal static void ShowAllKinds() { if (Hidden.Count > 0) { Hidden.Clear(); dirty = true; } }
        internal static readonly List<(Vector3 c, float r, Color col)> Rings = new List<(Vector3, float, Color)>();

        internal static void Clear() { Marks.Clear(); Count.Clear(); Lines.Clear(); MsSum = MsPeak = 0; MsFrames = 0; dirty = true; }

        internal sealed class Line { public Vector3 P0, V0; public float T; public string Src, Mark; public bool Landed, OnLines; }
        internal static readonly List<Line> Lines = new List<Line>();
        internal static bool BySource => Plugin.RangeLineColours != null && Plugin.RangeLineColours.Value == "Where it came from";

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

        static Material lineMat;
        static Mesh dotMesh, pathMesh, worldMesh, ringMesh, previewMesh;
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
            if (dirty && Time.unscaledTime >= nextBuild) { BuildDots(); BuildPaths(worldAll); dirty = false; nextBuild = Time.unscaledTime + 0.25f; }
            int h = Rings.Count; foreach (var r in Rings) h = h * 31 + r.r.GetHashCode() + r.c.GetHashCode();
            if (HasShot) h = h * 31 + ShotA.GetHashCode() * 7 + ShotB.GetHashCode();
            if (h != ringsHash) { BuildRings(); ringsHash = h; }
            var big = new Bounds(O, Vector3.one * 100f);
            if (Designer.HideLines) return;
            if (ShowMarks && Marks.Count > 0 && (Live || worldAll)) { dotMesh.bounds = big; Graphics.DrawMesh(dotMesh, Matrix4x4.identity, lineMat, 0, worldAll ? null : Cam); }
            if (Live && ShowPaths && pathN > 0) { pathMesh.bounds = big; Graphics.DrawMesh(pathMesh, Matrix4x4.identity, lineMat, 0, Cam); }
            if (Range.Active && worldN > 0) { worldMesh.bounds = big; Graphics.DrawMesh(worldMesh, Matrix4x4.identity, lineMat, 0, null); }
            if (Preview.Count > 0 && Range.Active)
            {
                if (previewMesh == null) { previewMesh = new Mesh { name = "B&G path preview" }; previewMesh.MarkDynamic(); }
                var pv = bufV; var pc = bufC; var pi = bufI; pv.Clear(); pc.Clear(); pi.Clear();
                foreach (var (pts, col) in Preview)
                    for (int k = 1; k < pts.Count; k++) { pi.Add(pv.Count); pv.Add(pts[k - 1]); pc.Add(col); pi.Add(pv.Count); pv.Add(pts[k]); pc.Add(col); }
                previewMesh.Clear(); previewMesh.indexFormat = IndexFormat.UInt32; previewMesh.SetVertices(pv); previewMesh.SetColors(pc); previewMesh.Idx(pi, MeshTopology.Lines, 0);
                previewMesh.bounds = big;
                Graphics.DrawMesh(previewMesh, Matrix4x4.identity, lineMat, 0, null);
            }
            if (Live && (ShowRings && Rings.Count > 0 || HasShot)) { ringMesh.bounds = big; Graphics.DrawMesh(ringMesh, Matrix4x4.identity, lineMat, 0, Cam); }
        }

        static readonly List<Vector3> bufV = new List<Vector3>(), bufV2 = new List<Vector3>();
        static readonly List<Color> bufC = new List<Color>(), bufC2 = new List<Color>();
        static readonly List<int> bufI = new List<int>(), bufI2 = new List<int>();
        static readonly Vector3[] crossAxes = { Vector3.right, Vector3.up, Vector3.forward };

        static void BuildDots()
        {
            var v = bufV; var c = bufC; var t = bufI; v.Clear(); c.Clear(); t.Clear();
            foreach (var m in Marks)
            {
                if (Hidden.Count > 0 && BySource && Hidden.Contains(m.Src)) continue;
                Vector3 n = m.N.sqrMagnitude > 0.1f ? m.N.normalized : Vector3.up;
                Vector3 a = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized, b = Vector3.Cross(n, a);
                Vector3 p = m.P + n * 0.006f; float s = 0.018f;
                int i0 = v.Count; var col = ColorOf(m.Src);
                v.Add(p + a * s); v.Add(p + b * s); v.Add(p - a * s); v.Add(p - b * s);
                for (int k = 0; k < 4; k++) c.Add(col);
                t.Add(i0); t.Add(i0 + 1); t.Add(i0 + 2); t.Add(i0); t.Add(i0 + 2); t.Add(i0 + 3);
            }
            dotMesh.Clear(); dotMesh.indexFormat = IndexFormat.UInt32; dotMesh.SetVertices(v); dotMesh.SetColors(c); dotMesh.Tris(t, 0);
        }

        static void BuildPaths(bool worldAll)
        {
            var pv = bufV; var pc = bufC; var pi = bufI; var wv = bufV2; var wc = bufC2; var wi = bufI2;
            pv.Clear(); pc.Clear(); pi.Clear(); wv.Clear(); wc.Clear(); wi.Clear();
            Vector3 g = Physics.gravity;
            foreach (var l in Lines)
            {
                if (Hidden.Count > 0 && Hidden.Contains(KeyOf(l))) continue;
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
            pathMesh.Clear(); pathMesh.indexFormat = IndexFormat.UInt32; pathMesh.SetVertices(pv); pathMesh.SetColors(pc); pathMesh.Idx(pi, MeshTopology.Lines, 0);
            worldMesh.Clear(); worldMesh.indexFormat = IndexFormat.UInt32; worldMesh.SetVertices(wv); worldMesh.SetColors(wc); worldMesh.Idx(wi, MeshTopology.Lines, 0);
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
                var sc = new Color(1f, 1f, 0.55f, 0.95f);
                Vector3 d = (ShotB - ShotA); float len = d.magnitude; if (len > 0.01f) d /= len;
                for (float t = 0f; t < len; t += 0.16f) { idx.Add(v.Count); v.Add(ShotA + d * t); c.Add(sc); idx.Add(v.Count); v.Add(ShotA + d * Mathf.Min(len, t + 0.08f)); c.Add(sc); }
                idx.Add(v.Count); v.Add(ShotB); c.Add(sc); idx.Add(v.Count); v.Add(ShotB + d * 1f); c.Add(sc);
                idx.Add(v.Count); v.Add(ShotA - Vector3.up * 0.05f); c.Add(sc); idx.Add(v.Count); v.Add(ShotA + Vector3.up * 0.05f); c.Add(sc);
            }
            ringMesh.Clear(); ringMesh.SetVertices(v); ringMesh.SetColors(c); ringMesh.Idx(idx, MeshTopology.Lines, 0);
        }

        internal static int ClearBlood()
        {
            int n = 0;
            try { Spray.Reset(); Artery.Reset(); NeckSoak.Clear(); Footprints.Clear(); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] room clear: under way " + e.Message); }
            try { n += World.ClearIn(Box); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] room clear: " + e.Message); }
            try { n += Atsuko.Gore.GoreApi.ClearIn(Box); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] room gore clear: " + e.Message); }
            n += RoomLook.Holes(true);
            Clear();
            return n;
        }

        static readonly Il2CppSystem.Collections.Generic.List<ECommand> noCommands = new Il2CppSystem.Collections.Generic.List<ECommand>();
        static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float> noAxes;
        internal static bool DeliverPre() => !Designer.Open;
        internal static void InputPre(ref Il2CppSystem.Collections.Generic.List<ECommand> commandsList, ref Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float> axesList)
        {
            if (!Designer.Open) return;
            commandsList = noCommands; noCommands.Clear();
            if (axesList != null) { if (noAxes == null || noAxes.Length != axesList.Length) noAxes = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>(axesList.Length); for (int ai = 0; ai < noAxes.Length; ai++) noAxes[ai] = 0f; axesList = noAxes; }
        }
    }
}
