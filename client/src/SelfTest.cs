using System;
using UnityEngine;
using UnityEngine.Rendering;
using EFT.CameraControl;

namespace Atsuko.BloodFlow
{
    internal static class SelfTest
    {
        static int step = -1; static float at; static Camera cam; static RenderTexture rt; static Texture2D tex; static GameObject go;
        static bool On => System.IO.File.Exists(System.IO.Path.Combine(Spt5.PluginDir, "bg_selftest.flag"));
        const int Layer = 31;

        internal static void Tick()
        {
            if (step == -1) { if (!On) { step = 99; return; } step = 0; at = Time.realtimeSinceStartup + 20f; return; }
            if (bigUntil > Time.realtimeSinceStartup && Airborne.TestParts(out var bm, out var bt, out var bmt))
            {
                if (bigArr == null) bigArr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Matrix4x4>(1);
                bigArr[0] = UnityEngine.Matrix4x4.TRS(bigAt, Quaternion.identity, Vector3.one * 0.35f);
                Graphics.DrawMeshInstanced(bm, 0, bmt, bigArr, 1, null, UnityEngine.Rendering.ShadowCastingMode.Off, false);
                Graphics.DrawMesh(bm, UnityEngine.Matrix4x4.TRS(bigAt + bigSide * 0.6f, Quaternion.identity, Vector3.one * 0.35f), bmt, 0);
            }
            if (step >= 99 || Time.realtimeSinceStartup < at) return;
            if (step == 0)
            {
                try { Run(); } catch (Exception e) { Plugin.Log.LogError("[SelfTest] " + e); }
                step = 1; at = Time.realtimeSinceStartup + 3f; return;
            }
            try { RangeStep(); } catch (Exception e) { Plugin.Log.LogError("[SelfTest] range: " + e); step = 99; }
        }

        static float t0; static int shots; static UnityEngine.Rendering.CommandBuffer grab; static Camera grabCam; static RenderTexture grabRt; static string grabName;
        static void RangeStep()
        {
            float now = Time.realtimeSinceStartup;
            if (step == 1)
            {
                var menu = UnityEngine.Object.FindObjectOfType<EFT.UI.MenuScreen>();
                if (menu == null) { PressSelect(); at = now + 3f; return; }
                Range.Press(); menu.Click(EFT.UI.EMenuType.Hideout);
                Plugin.Log.LogInfo("[SelfTest] hideout asked for"); step = 2; t0 = now; at = now + 2f; return;
            }
            if (step == 2)
            {
                if (now - t0 > 240f) { Plugin.Log.LogWarning("[SelfTest] range never came up"); step = 99; return; }
                if (!Range.Active) { at = now + 1f; return; }
                Plugin.Log.LogInfo("[SelfTest] in the range"); step = 60; at = now + 6f; return;
            }
            if (step == 60) { Grab("gpu_before"); step = 61; at = now + 0.5f; return; }
            if (step == 61)
            {
                Save();
                try
                {
                    var d = Dummy.Ps[0];
                    if (d == null) Plugin.Log.LogWarning("[SelfTest] gpu: no dummy");
                    else
                        foreach (var smr in d.gameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        {
                            var m = smr.sharedMesh; if (m == null) continue;
                            Plugin.Log.LogInfo("[SelfTest] gpu probe " + smr.name + ": " + Atsuko.Gore.GpuMesh.Probe(m));
                            var c = Atsuko.Gore.GpuMesh.Readable(m);
                            if (c == null) { Plugin.Log.LogWarning("[SelfTest] gpu copy failed for " + smr.name); continue; }
                            Plugin.Log.LogInfo("[SelfTest] gpu " + smr.name + ": " + Atsuko.Gore.GpuMesh.Check(m, c));
                            if (c != m) smr.sharedMesh = c;
                        }
                    foreach (var smr in d.gameObject.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        var m = smr.sharedMesh; if (m == null || !m.isReadable) continue;
                        var sw = System.Diagnostics.Stopwatch.StartNew();
                        var cp = UnityEngine.Object.Instantiate(m); bool ok = Atsuko.Gore.GoreMesh.Preload(cp);
                        Plugin.Log.LogInfo($"[SelfTest] read channels {m.name} ({m.vertexCount} verts): {ok} in {sw.Elapsed.TotalMilliseconds:0.0} ms");
                        Atsuko.Gore.GoreMesh.Forget(cp); UnityEngine.Object.Destroy(cp);
                    }
                    Atsuko.Gore.GpuMesh.On = Atsuko.Gore.GpuMesh.ReadOk;
                    Plugin.Log.LogInfo($"[SelfTest] gpu copies made {Atsuko.Gore.GpuMesh.Made}, failed {Atsuko.Gore.GpuMesh.Failed}, {Atsuko.Gore.GpuMesh.Ms:0.0} ms");
                }
                catch (Exception e) { Plugin.Log.LogWarning("[SelfTest] gpu: " + e); }
                step = 62; at = now + 1f; return;
            }
            if (step == 62) { Grab("gpu_after"); step = 63; at = now + 0.5f; return; }
            if (step == 63)
            {
                Save();
                try { Dummy.Ps[0].ActiveHealthController.Kill(EFT.EDamageType.Bullet); Plugin.Log.LogInfo("[SelfTest] dummy killed for the cut test"); }
                catch (Exception e) { Plugin.Log.LogWarning("[SelfTest] kill: " + e.Message); }
                step = 64; at = now + 3f; return;
            }
            if (step == 64)
            {
                Plugin.ForceDetail = true;
                try
                {
                    var d = Dummy.Ps[0];
                    foreach (var bn in new[] { "Base HumanLForearm1", "Base HumanRThigh1" })
                    {
                        Transform b = null;
                        foreach (var t in d.gameObject.GetComponentsInChildren<Transform>(true)) if (t.name == bn) { b = t; break; }
                        if (b == null) { Plugin.Log.LogWarning("[SelfTest] cut: no bone " + bn); continue; }
                        var dir = (b.position - Camera.main.transform.position).normalized;
                        bool ok = Atsuko.Gore.Cutter.Sever(d, b, b.position, dir, 1f);
                        Plugin.Log.LogInfo($"[SelfTest] cut {bn}: {ok}");
                    }
                }
                catch (Exception e) { Plugin.Log.LogWarning("[SelfTest] cut: " + e); }
                try
                {
                    var d = Dummy.Ps[0]; Transform s1 = null, s2 = null;
                    foreach (var t in d.gameObject.GetComponentsInChildren<Transform>(true)) { if (t.name == "Base HumanSpine1") s1 = t; if (t.name == "Base HumanSpine2") s2 = t; }
                    bool ok = s1 != null && s2 != null && Atsuko.Gore.Cutter.SplitHalf(d, s1, s2, Vector3.up, 1f);
                    Plugin.Log.LogInfo($"[SelfTest] cut in half: {ok}");
                    var bw = new BoneWeight[] { new BoneWeight { boneIndex0 = 0, weight0 = 1f } };
                    var tm = new Mesh(); tm.vertices = new UnityEngine.Vector3[] { UnityEngine.Vector3.zero }; tm.boneWeights = Atsuko.FastMath.Mem.W(bw);
                    Plugin.Log.LogInfo($"[SelfTest] boneWeights setter: {tm.boneWeights.Length} back"); UnityEngine.Object.Destroy(tm);
                }
                catch (Exception e) { Plugin.Log.LogWarning("[SelfTest] cut in half: " + e); }
                step = 65; at = now + 4f; return;
            }
            if (step == 65) { Grab("gpu_cut"); step = 66; at = now + 0.5f; return; }
            if (step == 66) { Save(); Plugin.ForceDetail = false; step = 20; at = now + 0.5f; return; }
            if (step == 20) { PlaceTestDecals(); step = 21; at = now + 1f; return; }
            if (step == 21) { Grab("fps_decals"); step = 22; at = now + 0.5f; return; }
            if (step == 22) { Save(); Plugin.Log.LogInfo("[SelfTest] stencil Always on " + World.SetStencil(0f, 3f, 8f)); step = 23; at = now + 0.5f; return; }
            if (step == 23) { Grab("fps_decals_always"); step = 24; at = now + 0.5f; return; }
            if (step == 24) { Save(); World.SetStencil(0f, 3f, 3f); World.GameDraw = true; World.MarkDirty(); step = 25; at = now + 0.5f; return; }
            if (step == 25) { Grab("fps_decals_gamedraw"); step = 26; at = now + 0.5f; return; }
            if (step == 26) { Save(); Plugin.Log.LogInfo("[SelfTest] decals (game draw): " + World.Diag()); World.GameDraw = false; World.MarkDirty(); Cube(UnityEngine.Rendering.CameraEvent.BeforeLighting); step = 27; at = now + 0.5f; return; }
            if (step == 27) { Grab("cube_beforelighting"); step = 28; at = now + 0.5f; return; }
            if (step == 28) { Save(); Cube(UnityEngine.Rendering.CameraEvent.AfterLighting); step = 29; at = now + 0.5f; return; }
            if (step == 29) { Grab("cube_afterlighting"); step = 30; at = now + 0.5f; return; }
            if (step == 30) { Save(); Cube(UnityEngine.Rendering.CameraEvent.AfterGBuffer); step = 31; at = now + 0.5f; return; }
            if (step == 31) { Grab("cube_aftergbuffer"); step = 32; at = now + 0.5f; return; }
            if (step == 32) { Save(); Cube(null); Shader.SetGlobalFloat("_BloodFlowDebug", 1f); World.SetStencil(0f, 3f, 8f); World.MarkDirty(); step = 33; at = now + 0.5f; return; }
            if (step == 33) { Grab("magenta_debug"); step = 34; at = now + 0.5f; return; }
            if (step == 34) { Save(); Shader.SetGlobalFloat("_BloodFlowDebug", Plugin.DebugBoxes.Value ? 1f : 0f); World.SetStencil(0f, 3f, 3f); World.MarkDirty(); step = 3; at = now + 0.5f; return; }
            if (step == 3) { Cams(); AimShot("aim_before"); Grab("range_before"); step = 4; at = now + 1f; return; }
            if (step == 4) { Save(); Designer.ClickFire(); shots++; shotAt = now; Plugin.Log.LogInfo("[SelfTest] test shot fired"); step = 40; at = now; return; }
            if (step == 40)
            {
                if (Airborne.Live < 15 && now - shotAt < 3f) { at = now; return; }
                Grab("air_drops"); Plugin.Log.LogInfo($"[SelfTest] {now - shotAt:0.00} s after the shot: " + Airborne.Summary()); step = 41; at = now + 0.3f; return;
            }
            if (step == 41) { Save(); BigDrop(); step = 42; at = now + 0.4f; return; }
            if (step == 42) { Grab("big_drop"); step = 43; at = now + 0.3f; return; }
            if (step == 43) { Save(); bigUntil = 0f; step = 5; at = now + 0.1f; return; }
            if (step == 5) { Grab("range_after_0.5s"); step = 6; at = now + 0.5f; return; }
            if (step == 6) { Save(); AimShot("aim_after_1s"); step = 7; at = now + 3f; return; }
            if (step == 7) { Grab("range_after_4s"); step = 8; at = now + 0.5f; return; }
            if (step == 8) { Save(); AimShot("aim_after_4s"); Plugin.Log.LogInfo("[SelfTest] game decals: " + World.GameDecalInfo()); Plugin.Log.LogInfo("[SelfTest] stencil Always on " + World.SetStencil(0f, 3f, 8f) + " materials"); step = 9; at = now + 1f; return; }
            if (step == 9) { AimShot("aim_stencil_always"); World.SetStencil(0f, 3f, 3f); Plugin.Log.LogInfo("[SelfTest] decals: " + World.Diag()); Plugin.Log.LogInfo("[SelfTest] chunks: " + World.ChunkInfo()); Plugin.Log.LogInfo("[SelfTest] world: " + World.Summary() + "; drops in the air made " + Airborne.Made); Cams(); Plugin.Log.LogInfo("[SelfTest] range done"); step = 99; }
        }

        static int selects; static float shotAt, bigUntil; static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Matrix4x4> bigArr; static Vector3 bigAt, bigSide;
        static void BigDrop()
        {
            Camera c = null; try { c = CameraManager.Instance?.Camera; } catch { }
            if (c == null) return;
            var r = c.ViewportPointToRay(new Vector3(0.25f, 0.3f, 0f));
            bigAt = r.origin + r.direction * 2.5f; bigSide = c.transform.right; bigUntil = Time.realtimeSinceStartup + 1.5f;
            Plugin.Log.LogInfo($"[SelfTest] big test drops at {bigAt} (instanced left, DrawMesh right); parts {Airborne.TestParts(out _, out _, out var mt)} shader '{mt?.shader?.name}' supported {mt?.shader?.isSupported}");
        }
        static void PressSelect()
        {
            foreach (var b in UnityEngine.Object.FindObjectsOfType<EFT.UI.DefaultUIButton>())
            {
                if (b == null || !b.isActiveAndEnabled) continue;
                string t = null; try { t = b._headerLabel != null ? b._headerLabel.text : null; } catch { }
                if (t == null || t.Trim().ToUpperInvariant() != "SELECT") continue;
                if (selects++ > 5) return;
                Plugin.Log.LogInfo("[SelfTest] pressing SELECT on '" + b.name + "'");
                b.OnClick.Invoke();
                return;
            }
        }

        static void PlaceTestDecals()
        {
            Camera c = null; try { c = CameraManager.Instance?.Camera; } catch { }
            if (c == null) { Plugin.Log.LogWarning("[SelfTest] no camera for test decals"); return; }
            var ray = c.ViewportPointToRay(new Vector3(0.25f, 0.25f, 0f));
            RaycastHit best = default; float bd = 1e9f; bool got = false;
            foreach (var h in Physics.RaycastAll(ray, 30f)) if (h.distance > 0.6f && h.distance < bd) { bd = h.distance; best = h; got = true; }
            if (!got) { Plugin.Log.LogWarning("[SelfTest] camera ray hit nothing"); return; }
            Vector3 n = best.normal, p = best.point;
            TestSpot = p; haveSpot = true;
            Vector3 side = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            for (int i = 0; i < 6; i++) World.PutSplat(p + side * (-0.6f + 0.25f * i), n, Vector3.Cross(side, n), 0.08f, 1f);
            string st = "no stains kind";
            if (World.Stains != null) { int slot = World.Alloc(World.Stains, World.NewId()); World.PutRound(World.Stains, slot, p - side * 0.9f + Vector3.Cross(side, n) * 0.3f, n, 0.35f, 0.15f, 0, 0f); st = "stain slot " + slot; }
            try
            {
                var r = Comfort.Common.Singleton<Il2CppSystems.Effects.Effects>.Instance?.DeferredDecals;
                var bc = best.collider != null ? best.collider.GetComponent<EFT.Ballistics.BallisticCollider>() : null;
                if (r != null) { r.DrawDecal(p + side * 1.2f, n, bc, false); r.DrawDecal(p + side * 1.4f, n, bc, true); }
                Plugin.Log.LogInfo($"[SelfTest] game's own decals asked for (renderer {(r != null)}, ballistic collider {(bc != null)})");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[SelfTest] game decal: " + e.Message); }
            Plugin.Log.LogInfo($"[SelfTest] test decals at {p} normal {n} on '{best.collider?.name}' dist {bd:0.00}: 6 own splats + game-material {st}; camera fwd {c.transform.forward}");
        }

        static UnityEngine.Rendering.CommandBuffer cubeCb; static Camera cubeCam; static UnityEngine.Rendering.CameraEvent cubeEv; static Material cubeMat; static Mesh cubeMesh;
        internal static Vector3 TestSpot; static bool haveSpot;
        static void Cube(UnityEngine.Rendering.CameraEvent? ev)
        {
            if (cubeCb != null && cubeCam != null) { try { cubeCam.RemoveCommandBuffer(cubeEv, cubeCb); } catch { } }
            cubeCb = null;
            if (ev == null || !haveSpot) return;
            Camera c = null; try { c = CameraManager.Instance?.Camera; } catch { }
            if (c == null) return;
            if (cubeMat == null)
            {
                cubeMat = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                cubeMat.SetColor("_Color", new Color(1f, 0f, 1f, 1f));
                cubeMat.SetInt("_ZTest", 8); cubeMat.SetInt("_ZWrite", 0); cubeMat.SetInt("_Cull", 0);
                cubeMat.SetInt("_SrcBlend", 1); cubeMat.SetInt("_DstBlend", 0);
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube); cubeMesh = g.GetComponent<MeshFilter>().sharedMesh; UnityEngine.Object.Destroy(g);
            }
            cubeCb = new UnityEngine.Rendering.CommandBuffer { name = "B&G self test cube" };
            cubeCb.SetViewport(c.pixelRect);
            cubeCb.DrawMesh(cubeMesh, Matrix4x4.TRS(TestSpot, Quaternion.identity, Vector3.one * 0.6f), cubeMat, 0, 0);
            cubeCam = c; cubeEv = ev.Value;
            c.AddCommandBuffer(cubeEv, cubeCb);
            Plugin.Log.LogInfo($"[SelfTest] magenta cube at {TestSpot} on '{c.name}' {cubeEv}; screen {c.WorldToScreenPoint(TestSpot)} of {c.pixelWidth}x{c.pixelHeight}");
        }

        static void Cams()
        {
            foreach (var c in Camera.allCameras)
                Plugin.Log.LogInfo($"[SelfTest] camera '{c.name}' depth {c.depth} enabled {c.enabled} path {c.renderingPath}/{c.actualRenderingPath} hdr {c.allowHDR} mask 0x{c.cullingMask:X8} target {(c.targetTexture != null ? c.targetTexture.name + " " + c.targetTexture.width : "screen")} pos {c.transform.position}");
            try { var mc = CameraManager.Instance?.Camera; Plugin.Log.LogInfo($"[SelfTest] game camera: '{mc?.name}'"); } catch (Exception e) { Plugin.Log.LogInfo("[SelfTest] game camera: " + e.Message); }
        }

        static void Grab(string name)
        {
            Camera c = null;
            try { c = CameraManager.Instance?.Camera; } catch { }
            if (c == null) c = Camera.main;
            if (c == null) { Plugin.Log.LogWarning("[SelfTest] no camera to grab"); return; }
            grabCam = c; grabName = name;
            if (grabRt == null) grabRt = new RenderTexture(960, 540, 0, RenderTextureFormat.ARGB32);
            grab = new UnityEngine.Rendering.CommandBuffer { name = "B&G self test grab" };
            grab.Blit(new UnityEngine.Rendering.RenderTargetIdentifier(UnityEngine.Rendering.BuiltinRenderTextureType.CameraTarget), new UnityEngine.Rendering.RenderTargetIdentifier(grabRt));
            c.AddCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterEverything, grab);
        }

        static Camera aim;
        internal static void AimShot(string name, Vector3? tgt = null, Vector3? frm = null)
        {
            Camera g = null; try { g = CameraManager.Instance?.Camera; } catch { }
            if (g == null) return;
            if (aim == null) { var o = new GameObject("B&G self test aim camera"); aim = o.AddComponent<Camera>(); aim.enabled = false; }
            aim.CopyFrom(g);
            Vector3 target = TestRoom.O + new Vector3(0f, 1.2f, 2f);
            try { var d = Dummy.Ps[0]; if (d != null) target = d.Position + Vector3.up * 1.1f; } catch { }
            if (tgt.HasValue) target = tgt.Value;
            Vector3 from = frm.HasValue ? frm.Value : target + new Vector3(0.6f, 0.4f, -2.6f);
            aim.transform.position = from; aim.transform.rotation = Quaternion.LookRotation(target - from);
            if (tgt.HasValue) { aim.fieldOfView = 40f; aim.nearClipPlane = 0.05f; }
            try { aim.usePhysicalProperties = false; aim.lensShift = Vector2.zero; aim.rect = new Rect(0f, 0f, 1f, 1f); aim.aspect = 960f / 540f; } catch { }
            try { aim.ResetWorldToCameraMatrix(); aim.ResetProjectionMatrix(); aim.ResetCullingMatrix(); } catch { }
            if (grabRt == null) grabRt = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
            var big = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGBHalf);
            aim.targetTexture = big;
            var added = new System.Collections.Generic.List<(UnityEngine.Rendering.CameraEvent, UnityEngine.Rendering.CommandBuffer)>();
            var names = new System.Text.StringBuilder();
            foreach (UnityEngine.Rendering.CameraEvent ev in Enum.GetValues(typeof(UnityEngine.Rendering.CameraEvent)))
            {
                Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.Rendering.CommandBuffer> bufs = null;
                try { bufs = g.GetCommandBuffers(ev); } catch { }
                if (bufs == null) continue;
                foreach (var b in bufs) { if (b == null || b.name == "B&G self test grab") continue; aim.AddCommandBuffer(ev, b); added.Add((ev, b)); if (names.Length < 900) names.Append($"{ev}:{b.name}; "); }
            }
            if (name.EndsWith("before")) Plugin.Log.LogInfo("[SelfTest] game camera buffers: " + names);
            aim.Render();
            foreach (var (ev, b) in added) try { aim.RemoveCommandBuffer(ev, b); } catch { }
            aim.targetTexture = null;
            Graphics.Blit(big, grabRt);
            big.Release();
            grabName = name; grab = new UnityEngine.Rendering.CommandBuffer(); grabCam = null;
            SaveRt();
            Plugin.Log.LogInfo($"[SelfTest] aim shot from {from} at {target}");
        }

        static void Save()
        {
            if (grab == null || grabCam == null) return;
            try { grabCam.RemoveCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterEverything, grab); } catch { }
            SaveRt();
        }
        static void SaveRt()
        {
            var old = RenderTexture.active; RenderTexture.active = grabRt;
            var t = new Texture2D(960, 540, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); t.Apply();
            RenderTexture.active = old;
            var px = t.GetPixels32(); var fl = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(px.Length);
            for (int y = 0; y < 540; y++) for (int x = 0; x < 960; x++) fl[y * 960 + x] = px[(539 - y) * 960 + x];
            t.SetPixels32(fl); t.Apply();
            var png = ImageConversion.EncodeToPNG(t);
            var f = System.IO.Path.Combine(Spt5.PluginDir, "bg_selftest_" + grabName + ".png");
            System.IO.File.WriteAllBytes(f, png);
            Plugin.Log.LogInfo("[SelfTest] saved " + f);
            grab = null;
        }

        static void Setup(RenderingPath path)
        {
            if (cam == null)
            {
                var cgo = new GameObject("B&G self test camera");
                UnityEngine.Object.DontDestroyOnLoad(cgo);
                cam = cgo.AddComponent<Camera>();
                cam.enabled = false;
                rt = new RenderTexture(128, 128, 24, RenderTextureFormat.ARGBHalf);
                tex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            }
            cam.transform.position = new Vector3(0f, -3000f, 0f);
            cam.transform.rotation = Quaternion.identity;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            cam.cullingMask = 1 << Layer; cam.nearClipPlane = 0.05f; cam.farClipPlane = 50f; cam.fieldOfView = 40f;
            cam.renderingPath = path; cam.allowHDR = true; cam.allowMSAA = false;
            cam.targetTexture = rt;
        }

        static string Count()
        {
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, 128, 128), 0, 0);
            tex.Apply();
            RenderTexture.active = old;
            var px = tex.GetPixels32();
            int red = 0, any = 0; int mr = 0, mg = 0, mb = 0;
            for (int i = 0; i < px.Length; i++)
            {
                var c = px[i];
                if (c.r > 4 || c.g > 4 || c.b > 4) any++;
                if (c.r > 4 && c.r > c.g * 2) red++;
                if (c.r > mr) mr = c.r; if (c.g > mg) mg = c.g; if (c.b > mb) mb = c.b;
            }
            return $"red {red}, lit {any} of {px.Length} (max rgb {mr},{mg},{mb})";
        }

        static Matrix4x4 InFront(float size) => Matrix4x4.TRS(cam.transform.position + cam.transform.forward * 1.5f, Quaternion.identity, Vector3.one * size);

        static void Run()
        {
            if (!Airborne.TestParts(out var ball, out var tear, out var mat)) { Plugin.Log.LogWarning("[SelfTest] drop shader / material not ready"); return; }
            Plugin.Log.LogInfo($"[SelfTest] drop shader '{mat.shader.name}' supported {mat.shader.isSupported}, passes {mat.passCount}, queue {mat.renderQueue}, instancing {mat.enableInstancing}; ball {ball.vertexCount} verts bounds {ball.bounds}, tear {tear.vertexCount}");
            var ctrl = Shader.Find("Hidden/Internal-Colored");
            Material plain = ctrl != null ? new Material(ctrl) : null;
            if (plain != null) plain.SetColor("_Color", new Color(1f, 0f, 0f, 1f));
            foreach (var path in new[] { RenderingPath.Forward, RenderingPath.DeferredShading })
            {
                Setup(path);
                cam.Render(); Plugin.Log.LogInfo($"[SelfTest] {path} empty: {Count()}");

                go = new GameObject("B&G self test drop"); go.layer = Layer;
                go.transform.position = cam.transform.position + cam.transform.forward * 1.5f; go.transform.localScale = Vector3.one * 0.5f;
                go.AddComponent<MeshFilter>().sharedMesh = ball;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                cam.Render(); Plugin.Log.LogInfo($"[SelfTest] {path} object + drop shader: {Count()}");
                if (plain != null) { mr.sharedMaterial = plain; cam.Render(); Plugin.Log.LogInfo($"[SelfTest] {path} object + Unity plain colour (control): {Count()}"); }
                UnityEngine.Object.DestroyImmediate(go);

                Graphics.DrawMesh(ball, InFront(0.5f), mat, Layer, cam, 0, null, ShadowCastingMode.Off, false);
                cam.Render(); Plugin.Log.LogInfo($"[SelfTest] {path} DrawMesh + drop shader: {Count()}");
                if (plain != null) { Graphics.DrawMesh(ball, InFront(0.5f), plain, Layer, cam, 0, null, ShadowCastingMode.Off, false); cam.Render(); Plugin.Log.LogInfo($"[SelfTest] {path} DrawMesh + plain (control): {Count()}"); }

                var arr = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Matrix4x4>(1);
                arr[0] = InFront(0.5f);
                Graphics.DrawMeshInstanced(ball, 0, mat, arr, 1, null, ShadowCastingMode.Off, false, Layer, cam);
                cam.Render(); Plugin.Log.LogInfo($"[SelfTest] {path} DrawMeshInstanced + drop shader: {Count()}");
                Graphics.DrawMeshInstanced(tear, 0, mat, arr, 1, null, ShadowCastingMode.Off, false, Layer, cam);
                cam.Render(); Plugin.Log.LogInfo($"[SelfTest] {path} DrawMeshInstanced tear + drop shader: {Count()}");
            }
            Plugin.Log.LogInfo("[SelfTest] done");
        }
    }
}
