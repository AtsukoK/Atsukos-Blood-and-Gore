using System;
using System.Collections.Generic;
using EFT.InputSystem;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    // 1.1.25 PROOF (user: a hit designer where users see their changes live; "can we force the player to an empty map with walls and
    // enough lighting, like a small Unity testing ground"). A small lit room is built far under the map while a raid runs (nobody sees
    // it, the player does not move); a camera in it is shown in a window (key in F12, default F7). Test hits are thrown in it with the
    // same calls a real body hit uses (Blood.OnShot's spray part), so every blood setting shows there. Things that need a body (wounds,
    // gore, pools under bodies, killing blow) are not in this proof.
    // The game's decal renderer only draws into the main camera and scope cameras (DeferredDecalRenderer.CanBeRendered), so the room
    // camera gets its own command buffer drawing the same decal meshes (World.AllMeshes) the same way (BeforeLighting into the GBuffer).
    internal static class TestRoom
    {
        internal static bool Open;
        static GameObject root;
        static Camera cam;
        static RenderTexture rt;
        static Transform target;   // the stand-in body (passed as 'ignore': the room itself must stay hittable)
        static CommandBuffer cb;
        static Bounds box;
        static Vector3 O;                                  // floor centre
        static readonly int normalsId = Shader.PropertyToID("_NormalsCopy");
        static int view, seed = 1, shots, roundIx = 1;
        static float lastFire = -99f;
        static string info = "", matNote = "";
        static Rect win = new Rect(40, 40, 860, 640);
        static readonly string[] roundNames = { "9x19", "5.45", "7.62x39", "7.62x54R", ".338" };
        static readonly float[] roundPunch = { 0.7f, 1f, 1.15f, 1.35f, 1.7f };
        static readonly string[] viewNames = { "Front", "Side", "From above", "Close" };
        const float Depth = 1500f;                          // metres under the map
        static Vector3 Hit => O + new Vector3(0f, 1.3f, -0.12f);
        static Vector3 Dir => Vector3.forward;

        internal static bool In(Vector3 p) => root != null && box.Contains(p);
        // where a billboard in the room is looked at from (the room camera, not the player)
        internal static Vector3 Eye(Vector3 p, Vector3 mainCam) => cam != null && cam.enabled && In(p) ? cam.transform.position : mainCam;

        internal static void Tick()
        {
            var key = Plugin.HitDesignerKey;
            if (key != null && key.Value.MainKey != KeyCode.None && key.Value.IsDown())
            {
                KeyGate.Hook();
                if (Open || !KeyGate.Swallow("hit designer")) Show(!Open);
            }
            if (!Open || cam == null) return;
            if (!World.Ready) { Show(false); return; }
            Draw();
        }

        static void Show(bool on)
        {
            Open = on;
            if (on)
            {
                try { if (root == null) Build(); }
                catch (Exception e) { Plugin.Log.LogError("[Blood & Gore] test room could not be built: " + e); Open = false; return; }
                cam.enabled = true;
                Plugin.Log.LogInfo("[Blood & Gore] hit designer open (test room under the map)");
            }
            else if (cam != null) cam.enabled = false;
        }

        internal static void Reset()
        {
            Open = false;
            if (root != null) UnityEngine.Object.Destroy(root);
            root = null; cam = null;
            if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); rt = null; }
            cb = null;
        }

        // ---------------- the room ----------------
        static void Build()
        {
            O = new Vector3(0f, -Depth, 0f);
            root = new GameObject("Blood & Gore test room");
            UnityEngine.Object.DontDestroyOnLoad(root);   // destroyed by Reset at raid end
            root.transform.position = O;
            int layer = PickLayer();
            var floorMat = MakeMat(new Color(0.55f, 0.55f, 0.53f));
            var wallMat = MakeMat(new Color(0.68f, 0.67f, 0.64f));
            Box("floor", new Vector3(0f, -0.1f, 0f), new Vector3(7f, 0.2f, 7f), floorMat, layer);
            Box("back wall", new Vector3(0f, 1.75f, 2.6f), new Vector3(7f, 3.5f, 0.2f), wallMat, layer);
            Box("left wall", new Vector3(-3f, 1.75f, 0f), new Vector3(0.2f, 3.5f, 7f), wallMat, layer);
            Box("right wall", new Vector3(3f, 1.75f, 0f), new Vector3(0.2f, 3.5f, 7f), wallMat, layer);
            // the target: a plain shape where the body stands (no collider: the blood flies through it like out of a body)
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "target";
            UnityEngine.Object.Destroy(body.GetComponent<Collider>());
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.45f, 0.9f, 0.3f);
            body.GetComponent<Renderer>().sharedMaterial = MakeMat(new Color(0.25f, 0.28f, 0.3f));
            body.layer = layer;
            target = body.transform;
            Light("light front", new Vector3(-1.2f, 3.2f, -2.2f), 2.2f);
            Light("light back", new Vector3(1.5f, 3.2f, 1.2f), 1.6f);
            box = new Bounds(O + new Vector3(0f, 2f, 0f), new Vector3(12f, 8f, 12f));

            rt = new RenderTexture(1280, 800, 24, RenderTextureFormat.ARGB32) { name = "B&G test room", antiAliasing = 1 };
            rt.Create();
            var cgo = new GameObject("Blood & Gore test room camera");
            cgo.transform.SetParent(root.transform, false);
            cam = cgo.AddComponent<Camera>();
            cam.targetTexture = rt;
            cam.renderingPath = RenderingPath.DeferredShading;
            cam.allowHDR = false; cam.allowMSAA = false; cam.useOcclusionCulling = false;
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 40f; cam.fieldOfView = 55f;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.08f, 0.09f, 0.1f);
            cam.enabled = false;
            cb = new CommandBuffer { name = "Blood & Gore test room decals" };
            cam.AddCommandBuffer(CameraEvent.BeforeLighting, cb);
            SetView(view);
            Plugin.Log.LogInfo($"[Blood & Gore] test room built at {O} (layer {LayerMask.LayerToName(layer)} {layer}; materials: {matNote})");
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
            matNote = "Standard";
            if (sh == null) { sh = Shader.Find("Legacy Shaders/Diffuse"); matNote = "Legacy Diffuse"; }
            if (sh == null) { sh = Shader.Find("Diffuse"); matNote = "Diffuse"; }
            if (sh == null) { matNote = "none found"; return null; }
            var m = new Material(sh) { color = c };
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.15f);
            return m;
        }

        static void Box(string name, Vector3 at, Vector3 size, Material m, int layer)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            if (m != null) go.GetComponent<Renderer>().sharedMaterial = m;
            go.layer = layer;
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

        static void SetView(int v)
        {
            view = v;
            if (cam == null) return;
            Vector3 at, look;
            switch (v)
            {
                case 1: at = new Vector3(-2.7f, 1.3f, 0.3f); look = new Vector3(0f, 0.7f, 0.9f); break;
                case 2: at = new Vector3(0f, 5.2f, 0.4f); look = new Vector3(0f, 0f, 0.6f); break;
                case 3: at = new Vector3(-0.9f, 1.5f, -1.0f); look = new Vector3(0f, 1.1f, 0.4f); break;
                default: at = new Vector3(-1.6f, 2.1f, -3.2f); look = new Vector3(0.2f, 0.6f, 1.2f); break;
            }
            cam.transform.position = O + at;
            cam.transform.rotation = Quaternion.LookRotation((O + look) - (O + at), v == 2 ? Vector3.forward : Vector3.up);
        }

        // our decals into the room camera's GBuffer, as the game does it for the main camera
        static void Draw()
        {
            cb.Clear();
            cb.GetTemporaryRT(normalsId, -1, -1);
            cb.Blit(BuiltinRenderTextureType.GBuffer2, normalsId);
            cb.SetRenderTarget(new RenderTargetIdentifier[] { BuiltinRenderTextureType.GBuffer0, BuiltinRenderTextureType.GBuffer1, BuiltinRenderTextureType.GBuffer2, BuiltinRenderTextureType.GBuffer3 }, BuiltinRenderTextureType.CameraTarget);
            int n = 0;
            foreach (var kv in World.AllMeshes())
                if (kv.Key != null && kv.Value != null && kv.Value.Mesh != null) { cb.DrawMesh(kv.Value.Mesh, Matrix4x4.identity, kv.Key); n++; }
            cb.ReleaseTemporaryRT(normalsId);
        }

        // ---------------- test hits ----------------
        static void Fire(bool same)
        {
            if (!same) seed++;
            int cleared = World.ClearIn(box);
            UnityEngine.Random.InitState(seed);
            float punch = roundPunch[roundIx];
            float energy = Mathf.Clamp01(0.8f * punch), sz = Plugin.SizeByPower.Value ? 0.715f * punch : 1f;
            Vector3 hp = Hit, dir = Dir, ep = hp + dir * 0.24f;
            var ign = target;
            var w = System.Diagnostics.Stopwatch.StartNew();
            try { Spray.Squirt(hp, -dir, dir, energy, sz, ign); } catch (Exception e) { Note("entry squirt", e); }
            try { Squib.Burst(hp, -dir * 0.88f, punch * 0.6f, false); } catch (Exception e) { Note("entry burst", e); }
            try { Spray.AllRound(hp, -dir, energy, sz, ign); } catch (Exception e) { Note("all-round drops", e); }
            try { Spray.Under(hp, dir, energy, sz, ign); } catch (Exception e) { Note("splat under", e); }
            if (Plugin.Spray.Value || Plugin.Behind.Value) try { Spray.Burst(ep, dir, Mathf.Max(energy, 0.45f), sz, ign); } catch (Exception e) { Note("burst", e); }
            if (Plugin.OpenPlumeExits.Value > 0f) try { Spray.OpenPlume(ep, dir, punch, ign, false); } catch (Exception e) { Note("open plume", e); }
            try { Spray.OwnExitSpray(ep, dir, energy, sz, null, ign); } catch (Exception e) { Note("exit spray", e); }
            try { Squib.Burst(ep, dir, punch, true); } catch (Exception e) { Note("exit burst", e); }
            w.Stop();
            shots++; lastFire = Time.time;
            info = $"Test hit {shots}: {roundNames[roundIx]}, seed {seed}{(same ? " (same hit again)" : "")}, thrown in {w.Elapsed.TotalMilliseconds:0.0} ms, {cleared} old marks cleared";
            Plugin.Log.LogInfo("[Blood & Gore] " + info);
        }

        static void Note(string what, Exception e) => Plugin.Log.LogWarning($"[Blood & Gore] test hit {what}: {e.Message}");

        // ---------------- the window ----------------
        internal static void OnGUI()
        {
            if (!Open || cam == null) return;
            Cursor.visible = true; Cursor.lockState = CursorLockMode.None;
            win = GUI.Window(0x6B6F7231, win, DrawWindow, "Blood & Gore · hit designer (test room)");
        }

        static void DrawWindow(int id)
        {
            GUILayout.BeginVertical();
            var r = GUILayoutUtility.GetRect(840, 525);
            if (rt != null) GUI.DrawTexture(r, rt, ScaleMode.ScaleToFit, false);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Fire test hit (new)", GUILayout.Height(34))) Fire(false);
            if (GUILayout.Button("Same hit again", GUILayout.Height(34))) Fire(true);
            if (GUILayout.Button("Clear", GUILayout.Height(34))) { int n = World.ClearIn(box); info = $"{n} marks cleared"; }
            if (GUILayout.Button("Close", GUILayout.Height(34))) Show(false);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Round", GUILayout.Width(50));
            int ri = GUILayout.Toolbar(roundIx, roundNames, GUILayout.Height(28));
            if (ri != roundIx) roundIx = ri;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Camera", GUILayout.Width(50));
            int vi = GUILayout.Toolbar(view, viewNames, GUILayout.Height(28));
            if (vi != view) SetView(vi);
            GUILayout.EndHorizontal();
            GUILayout.Label(info.Length > 0 ? info : "Fire a test hit. Change settings in F12, then 'Same hit again' to compare.");
            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }

        // ---------------- game input off while it is open (no shooting / looking when clicking the window) ----------------
        static readonly List<ECommand> noCommands = new List<ECommand>();
        static float[] noAxes;
        internal static void InputPre(ref List<ECommand> commandsList, ref float[] axesList)
        {
            if (!Open) return;
            commandsList = noCommands; noCommands.Clear();
            if (axesList != null) { if (noAxes == null || noAxes.Length != axesList.Length) noAxes = new float[axesList.Length]; Array.Clear(noAxes, 0, noAxes.Length); axesList = noAxes; }
        }
    }
}
