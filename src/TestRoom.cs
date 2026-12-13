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
        internal static Vector3 Stand => D + new Vector3(0f, 0.05f, 0f);           // where the dummy stands
        internal static Vector3 Muzzle => D + new Vector3(0f, 1.45f, -2.6f);        // where test rounds come from
        internal static bool Built => root != null;
        internal static bool Live;                         // the window is open: draw, record
        internal static bool Recording => root != null && (Live || Range.Active);

        internal static bool In(Vector3 p) => root != null && Box.Contains(p);
        internal static Vector3 Eye(Vector3 p, Vector3 mainCam) => Cam != null && Cam.enabled && In(p) ? Cam.transform.position : mainCam;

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
            Vector3 f = D + Focus;
            Vector3 pos = f - rot * Vector3.forward * Dist;
            // stay inside the room
            pos.x = Mathf.Clamp(pos.x, O.x - 3.35f, O.x + 3.35f); pos.z = Mathf.Clamp(pos.z, O.z - 7.1f, O.z + 5.35f); pos.y = Mathf.Clamp(pos.y, O.y + 0.1f, O.y + 3.35f);
            Cam.transform.position = pos;
            Cam.transform.rotation = Quaternion.LookRotation(f - pos, Vector3.up);
        }

        internal static void Ensure()
        {
            if (root != null) return;
            Build();
        }

        internal static void Reset()
        {
            Live = false;
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null; Cam = null; cb = null; standIn = null;
            if (Rt != null) { Rt.Release(); UnityEngine.Object.Destroy(Rt); Rt = null; }
            Clear();
        }

        static void Build()
        {
            O = new Vector3(0f, -Depth, 0f);
            root = new GameObject("Blood & Gore test room");
            root.transform.position = O;
            int ballistic = PickLayer(), walk = LayerMask.NameToLayer("LowPolyCollider");
            var floorMat = MakeMat(new Color(0.55f, 0.55f, 0.53f));
            var wallMat = MakeMat(new Color(0.68f, 0.67f, 0.64f));
            // 1.2.0: a walkable range (the player arrives at z -4.6, the dummy stands at z 3): 7 m wide, 13 m long, 3.6 m high
            Box3("floor", new Vector3(0f, -0.1f, -0.9f), new Vector3(7.4f, 0.2f, 13.4f), floorMat, ballistic, walk);
            Box3("ceiling", new Vector3(0f, 3.7f, -0.9f), new Vector3(7.4f, 0.2f, 13.4f), wallMat, ballistic, walk);
            Box3("back wall", new Vector3(0f, 1.8f, 5.6f), new Vector3(7.4f, 3.8f, 0.2f), wallMat, ballistic, walk);
            Box3("front wall", new Vector3(0f, 1.8f, -7.5f), new Vector3(7.4f, 3.8f, 0.2f), wallMat, ballistic, walk);
            Box3("left wall", new Vector3(-3.6f, 1.8f, -0.9f), new Vector3(0.2f, 3.8f, 13.4f), wallMat, ballistic, walk);
            Box3("right wall", new Vector3(3.6f, 1.8f, -0.9f), new Vector3(0.2f, 3.8f, 13.4f), wallMat, ballistic, walk);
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
            Box = new Bounds(O + new Vector3(0f, 1.8f, -0.9f), new Vector3(9f, 6f, 16f));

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
        static void Box3(string name, Vector3 at, Vector3 size, Material m, int layer, int walkLayer)
        {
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
            }
        }

        static void Light(string name, Vector3 at, float intensity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.range = 12f; l.intensity = intensity; l.color = new Color(1f, 0.97f, 0.92f);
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
            if (standIn != null) standIn.gameObject.SetActive(Dummy.P == null);
            if (Live && Cam != null)
            {
                cb.Clear();
                cb.GetTemporaryRT(normalsId, -1, -1);
                cb.Blit(BuiltinRenderTextureType.GBuffer2, normalsId);
                cb.SetRenderTarget(new RenderTargetIdentifier[] { BuiltinRenderTextureType.GBuffer0, BuiltinRenderTextureType.GBuffer1, BuiltinRenderTextureType.GBuffer2, BuiltinRenderTextureType.GBuffer3 }, BuiltinRenderTextureType.CameraTarget);
                foreach (var kv in World.AllMeshes())
                    if (kv.Key != null && kv.Value != null && kv.Value.Mesh != null) cb.DrawMesh(kv.Value.Mesh, Matrix4x4.identity, kv.Key);
                cb.ReleaseTemporaryRT(normalsId);
            }
            // 1.2.0: the marks also in the room itself (every camera) when asked for
            bool world = Range.Active && Plugin.RangeWorldMarks.Value;
            if (Live || world) DrawOverlays(world ? null : Cam);
            Stats();
        }

        // ---------------- what a hit made ----------------
        internal sealed class Mark { public Vector3 P, N, From; public string Src; public bool Floor; }
        internal static readonly List<Mark> Marks = new List<Mark>();
        internal static readonly Dictionary<string, int[]> Count = new Dictionary<string, int[]>();   // src -> floor, wall
        internal static float HitAt = -99f;
        internal static double MsSum, MsPeak; internal static int MsFrames;
        internal static bool ShowMarks = true, ShowPaths = true, ShowRings = true;
        internal static readonly List<(Vector3 c, float r, Color col)> Rings = new List<(Vector3, float, Color)>();

        internal static void Clear() { Marks.Clear(); Count.Clear(); MsSum = MsPeak = 0; MsFrames = 0; dirty = true; }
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
        static Mesh dotMesh, pathMesh, ringMesh;
        static bool dirty = true;
        static int ringsHash;

        static void DrawOverlays(Camera to)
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
                ringMesh = new Mesh { name = "B&G room rings" }; ringMesh.MarkDynamic();
            }
            if (dirty) { BuildDots(); BuildPaths(); dirty = false; }
            int h = Rings.Count; foreach (var r in Rings) h = h * 31 + r.r.GetHashCode() + r.c.GetHashCode();
            if (h != ringsHash) { BuildRings(); ringsHash = h; }
            var big = new Bounds(O, Vector3.one * 100f);
            if (ShowMarks && Marks.Count > 0) { dotMesh.bounds = big; Graphics.DrawMesh(dotMesh, Matrix4x4.identity, lineMat, 0, to); }
            if (ShowPaths && Marks.Count > 0) { pathMesh.bounds = big; Graphics.DrawMesh(pathMesh, Matrix4x4.identity, lineMat, 0, to); }
            if (ShowRings && Rings.Count > 0) { ringMesh.bounds = big; Graphics.DrawMesh(ringMesh, Matrix4x4.identity, lineMat, 0, to); }
        }

        static void BuildDots()
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            foreach (var m in Marks)
            {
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

        static void BuildPaths()
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var idx = new List<int>();
            int step = Marks.Count > 600 ? Marks.Count / 600 + 1 : 1;
            for (int i = 0; i < Marks.Count; i += step)
            {
                var m = Marks[i];
                if (m.From == Vector3.zero || (m.From - m.P).sqrMagnitude < 0.0025f) continue;
                var col = ColorOf(m.Src); col.a = 0.55f;
                // a parabola-like arc: up a little and down onto the mark
                Vector3 a = m.From, b = m.P; float len = (b - a).magnitude;
                Vector3 ctrl = (a + b) * 0.5f + Vector3.up * Mathf.Clamp(len * 0.18f, 0.02f, 0.6f);
                Vector3 prev = a;
                for (int k = 1; k <= 10; k++)
                {
                    float u = k / 10f;
                    Vector3 q = (1 - u) * (1 - u) * a + 2 * (1 - u) * u * ctrl + u * u * b;
                    idx.Add(v.Count); v.Add(prev); c.Add(col); idx.Add(v.Count); v.Add(q); c.Add(col);
                    prev = q;
                }
            }
            pathMesh.Clear(); pathMesh.indexFormat = IndexFormat.UInt32; pathMesh.SetVertices(v); pathMesh.SetColors(c); pathMesh.SetIndices(idx.ToArray(), MeshTopology.Lines, 0);
        }

        static void BuildRings()
        {
            var v = new List<Vector3>(); var c = new List<Color>(); var idx = new List<int>();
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
            ringMesh.Clear(); ringMesh.SetVertices(v); ringMesh.SetColors(c); ringMesh.SetIndices(idx.ToArray(), MeshTopology.Lines, 0);
        }

        // the room's blood, gore pieces and marks gone (the raid's stay)
        internal static int ClearBlood()
        {
            int n = 0;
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
