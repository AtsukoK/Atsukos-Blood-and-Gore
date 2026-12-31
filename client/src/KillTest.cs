using System;
using BepInEx.Configuration;
using EFT;
using EFT.UI;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class KillTest
    {
        internal static bool Bare, NoBlood, NoGore, NoPieces, NoDyn, NoDrops;
        static readonly string ABMode = System.Environment.GetEnvironmentVariable("BG_KILLTEST_AB");
        internal static string OffPart; internal static bool Off(string part) => OffPart == part;
        static readonly bool AB = ABMode == "1";
        static string HeadCal = System.Environment.GetEnvironmentVariable("BG_KILLTEST_HEADCAL");
        internal static ConfigEntry<bool> RunNow, AtStart, QuitAfter, NewScav;
        internal static ConfigEntry<int> Kills;
        internal static MenuScreen Menu;
        internal static bool Running => running;
        internal static readonly bool KillLines = System.Environment.GetEnvironmentVariable("BG_KILLLINES") == "1";
        static bool running, startDone; static int done, plan; static float nextAt, menuSeen = -1f, quitAt = -1f; static int phase; static float waitSince = -1f;
        static readonly (string cal, EBodyPartColliderType part)[] shots =
        {
            ("Caliber762x51", EBodyPartColliderType.HeadCommon), ("Caliber545x39", EBodyPartColliderType.RibcageUp),
            ("Caliber86x70", EBodyPartColliderType.HeadCommon), ("Caliber9x19PARA", EBodyPartColliderType.HeadCommon),
            ("Caliber762x54R", EBodyPartColliderType.RibcageLow), ("Caliber12g", EBodyPartColliderType.HeadCommon),
            ("Caliber556x45NATO", EBodyPartColliderType.HeadCommon), ("Caliber86x70", EBodyPartColliderType.NeckFront),
        };

        static bool SkinTest = System.Environment.GetEnvironmentVariable("BG_SKINTEST") == "1";
        static int skinShot; static float skinT0;
        static readonly System.Collections.Generic.HashSet<float> shotAt = new System.Collections.Generic.HashSet<float>();
        static Camera snapCam; static int snapN;
        static readonly bool airTest = System.Environment.GetEnvironmentVariable("BG_AIRTEST") == "1"; static int airStep;
        internal static void AirTest()
        {
            if (!airTest || !running || airStep > 5 || TestRoom.Box.size == Vector3.zero) return;
            Vector3 c = TestRoom.Box.center; string say = Airborne.Drawn;
            if (airStep == 0) { for (int i = 0; i < 300; i++) Airborne.Add(c + new Vector3((i % 20 - 9.5f) * 0.05f, (i / 20 - 7f) * 0.05f, 0f), new Vector3((i % 7 - 3) * 0.8f, 0.5f, 0f), Time.time, Time.time + 60f, 0.012f, 60f); airStep = 1; return; }
            if (airStep == 2 || airStep == 4) { airStep++; return; }
            Shot(airStep == 1 ? "air_1_workers" : airStep == 3 ? "air_2_main" : "air_3_none", c, c + Vector3.back * 1.1f, 60f);
            if (airStep == 1) Airborne.MainOnly = true; else if (airStep == 3) { Airborne.MainOnly = false; Airborne.Clear(); }
            airStep++;
        }
        static void Snap(string name, Vector3 at, Vector3 from, float fov)
        {
            Shot(name, at, from, fov);
            Shader.SetGlobalFloat("_BGSrcDbg", 1f);
            try { Shot(name + "_src", at, from, fov); } finally { Shader.SetGlobalFloat("_BGSrcDbg", 0f); }
        }
        static void DrawnNear(Vector3 at)
        {
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy || (r.bounds.center - at).sqrMagnitude > 1.5f * 1.5f || r.bounds.size.magnitude > 5f) continue;
                string ms = "";
                foreach (var m in r.sharedMaterials) if (m != null) ms += $" [{m.shader.name} cull {(m.HasProperty("_GoreCull") ? m.GetFloat("_GoreCull") : -1f)} inside {(m.HasProperty("_GoreInside") ? m.GetFloat("_GoreInside") : -1f)}]";
                Plugin.Log.LogInfo($"[SkinTest] drawn: {r.name} ({r.GetType().Name}, off {r.forceRenderingOff}, visible {r.isVisible}, parent {(r.transform.parent != null ? r.transform.parent.name : "-")}){ms}{(r.Is<SkinnedMeshRenderer>() ? " " + Atsuko.Gore.BodyCopy.Describe(r) : "")}");
            }
        }
        static readonly System.Collections.Generic.List<Renderer> hid = new System.Collections.Generic.List<Renderer>();
        internal static void Look(string name, Vector3 at, Vector3 from) => Shot(name, at, from, 60f);
        static void Shot(string name, Vector3 at, Vector3 from, float fov)
        {
            try
            {
                var main = Camera.main;
                if (snapCam == null) { var go = new GameObject("B&G snap camera"); UnityEngine.Object.DontDestroyOnLoad(go); snapCam = go.AddComponent<Camera>(); snapCam.enabled = false; }
                if (main != null) snapCam.CopyFrom(main);
                snapCam.rect = new Rect(0f, 0f, 1f, 1f); snapCam.allowDynamicResolution = false;
                snapCam.enabled = false;
                snapCam.transform.position = from; snapCam.transform.LookAt(at);
                snapCam.fieldOfView = fov; snapCam.nearClipPlane = 0.02f; snapCam.farClipPlane = 200f;
                snapCam.renderingPath = RenderingPath.DeferredShading; snapCam.allowHDR = true;
                var rt = RenderTexture.GetTemporary(1600, 1000, 24, RenderTextureFormat.ARGB32);
                snapCam.targetTexture = rt;
                hid.Clear(); var me = Comfort.Common.Singleton<EFT.GameWorld>.Instance?.MainPlayer;
                if (me != null) foreach (var r in ((Component)me).GetComponentsInChildren<Renderer>()) if (r != null && !r.forceRenderingOff) { r.forceRenderingOff = true; hid.Add(r); }
                try { if (airStep == 0) Airborne.Finish(); snapCam.Render(); } finally { foreach (var r in hid) if (r != null) r.forceRenderingOff = false; }
                var old = RenderTexture.active; RenderTexture.active = rt;
                var tex = new Texture2D(1600, 1000, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, 1600, 1000), 0, 0); tex.Apply();
                if (keepPix) lastPix = tex.GetPixels32();
                RenderTexture.active = old; snapCam.targetTexture = null; RenderTexture.ReleaseTemporary(rt);
                string dir = System.IO.Path.Combine(BepInEx.Paths.BepInExRootPath, "bg_shots");
                System.IO.Directory.CreateDirectory(dir);
                string f = System.IO.Path.Combine(dir, $"{++snapN:000}_{(KillBatch.On ? KillBatch.Name + "_" : "")}{name}.png");
                System.IO.File.WriteAllBytes(f, ImageConversion.EncodeToPNG(tex));
                UnityEngine.Object.Destroy(tex);
                Plugin.Log.LogInfo("[SkinTest] picture " + f + "; " + Airborne.Drawn);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[SkinTest] picture failed: " + e.Message); }
        }
        static int SkinMore = int.TryParse(System.Environment.GetEnvironmentVariable("BG_SKINTEST_SHOTS"), out var sm) ? sm : 0;
        static int moreDone; static double frSum; static int frN; static float frMax; static float frT0 = -1f;
        static void Frames(string what) { if (frN > 0) Plugin.Log.LogInfo($"[SkinTest] frames {what}: {frSum / frN * 1000:0.00} ms average over {frN}, worst {frMax * 1000:0.0} ms"); frSum = 0; frN = 0; frMax = 0f; }
        static float ShotGap = float.TryParse(System.Environment.GetEnvironmentVariable("BG_SKINTEST_GAP"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sg) ? sg : 0.12f;
        static string ShotCal = System.Environment.GetEnvironmentVariable("BG_SKINTEST_CAL") ?? "Caliber9x19PARA";
        static string ShotAt = System.Environment.GetEnvironmentVariable("BG_SKINTEST_AT");
        static int aimed;
        static bool HalfTest = System.Environment.GetEnvironmentVariable("BG_SKINTEST_HALF") is "1" or "2"; static bool halfDone;
        static bool HalfBlast = System.Environment.GetEnvironmentVariable("BG_SKINTEST_HALF") == "2"; static bool halfAsked; static Quaternion bend0; static Vector3 up0; static float longAt, longT, longWas; static int halfN; static float halfT0 = -1f;
        static bool stumpSeen; static int stumpAims;
        static void Stumps(string when)
        {
            for (int k = 0; k < 2; k++) if (Atsuko.Gore.VoxBody.StumpAt(Dummy.Ps[0] as EFT.Player, k == 0, 0f, out var a, out var o)) { if (o.y < 0.15f) o = (o + Vector3.up * 0.35f).normalized; Snap($"stump_{(k == 0 ? "upper" : "lower")}_{when}", a, a + o * 0.55f, 45f); }
        }
        static float BlastTest = float.TryParse(System.Environment.GetEnvironmentVariable("BG_SKINTEST_BLAST"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bt) ? bt : 0f; static bool blastDone;
        static readonly bool BoomTest = System.Environment.GetEnvironmentVariable("BG_BOOMTEST") == "1"; static int boomN, boomStep; static Vector3 boomAt;
        static readonly (string what, string tpl, float d, float pw)[] boomPlan = BoomPlan();
        static (string, string, float, float)[] BoomPlan()
        {
            const string R = "675a4f1ac0ffee0000f1a103", F = "675a4f1ac0ffee0000f1a003", S = "675a4f1ac0ffee0000f1a203", B = "675a4f1ac0ffee0000f1a303";
            var l = new System.Collections.Generic.List<(string, string, float, float)>();
            foreach (var x in new[] { ("rocket", R, 0.8f), ("rocket", R, 2.3f), ("flak", F, 1.2f), ("stake grenade", S, 1.2f), ("heater bomb", B, 1f), ("core", R, 0.8f), ("hand grenade", "", 2.3f) })
                for (int i = 0; i < 4; i++) l.Add((x.Item1, x.Item2, x.Item3, i % 2 == 0 ? 1f : 0f));
            return l.ToArray();
        }
        static void BoomStep(float now)
        {
            if (boomN >= boomPlan.Length)
            {
                running = false; Plugin.Log.LogInfo($"[KillTest] done: {boomN} blasts");
                if (AtStart.Value && QuitAfter.Value) quitAt = now + 3f; return;
            }
            var t = boomPlan[boomN]; var p = Dummy.Ps[0] as EFT.Player;
            if (boomStep == 0)
            {
                Dummy.Target = 0; if (!Dummy.AliveAt(0)) { Dummy.EnsureAll(); nextAt = now + 0.3f; return; }
                boomStep = 1; nextAt = now + 0.8f; return;
            }
            if (boomStep == 1)
            {
                Atsuko.Gore.VcLink.OldOrder = boomN % 4 >= 2; Atsuko.Gore.Plugin.PackBlast.Value = t.pw; Plugin.RangeExplosive.Value = t.tpl;
                boomAt = TestRoom.StandOf(0) + new Vector3(0f, 0.3f, -t.d); Plugin.Log.LogInfo($"[BoomTest] {boomN}: {t.what} {t.d:0.0} m, power {t.pw:0}, {(Atsuko.Gore.VcLink.OldOrder ? "old" : "new")} order");
                if (t.what == "core")
                {
                    Atsuko.Gore.Ragdolls.ModBlast(boomAt, 7f);
                    var c = p.Position + Vector3.up * 1.3f; var dir = (c - boomAt).normalized;
                    var di = new EFT.Ballistics.DamageInfo { DamageType = EDamageType.Bullet, HitPoint = c, HitNormal = -dir, Direction = dir, Damage = 1000f, SourceId = t.tpl, HittedBallisticCollider = Dummy.PartCollider(EBodyPartColliderType.RibcageUp) };
                    Dummy.KillNext = true; try { p.ApplyDamageInfo(di, EBodyPart.Chest, EBodyPartColliderType.RibcageUp, 0f); } finally { Dummy.KillNext = false; }
                }
                else { Dummy.KillNext = true; string e = Dummy.Blast(boomAt); if (e != null) Plugin.Log.LogInfo("[BoomTest] FAILED: " + e); }
                boomStep = 2; nextAt = now + 0.4f; return;
            }
            if (boomStep == 2) { if (Dummy.AliveAt(0)) { Plugin.Log.LogInfo("[BoomTest] finished off"); Dummy.BlastFinish(boomAt); } Dummy.KillNext = false; boomStep = 3; nextAt = now + 2.6f; return; }
            if (p != null)
            {
                Vector3 s = p.PlayerBones.Pelvis.Original.position; if (t.pw > 0f && boomN % 4 == 0) Shot("boom_" + t.what.Replace(' ', '_') + "_" + t.d.ToString("0.0"), s, s + new Vector3(0.9f, 1.7f, -1.5f), 60f);
                Plugin.Log.LogInfo($"[BoomTest] {boomN} result: {t.what} {t.d:0.0} m power {t.pw:0}: dead {!Dummy.AliveAt(0)}, halved {Atsuko.Gore.Cutter.IsHalved(p)}");
            }
            try { Dummy.RemoveAt(0); TestRoom.ClearBlood(); } catch { }
            boomN++; boomStep = 0; nextAt = now + 0.3f;
        }
        static readonly bool RoomTest = System.Environment.GetEnvironmentVariable("BG_ROOMTEST") == "1"; static int roomN, roomStep, roomF;
        static void RoomShot(string name, Vector3 at, Vector3 from, float fov)
        {
            var main = Camera.main; var had = new System.Collections.Generic.List<UnityEngine.Rendering.CommandBuffer>();
            if (snapCam == null) Shot(name + "_first", at, from, fov);
            if (main != null) foreach (var b in main.GetCommandBuffers(UnityEngine.Rendering.CameraEvent.BeforeLighting)) if (b.name.StartsWith("Deferred decals")) had.Add(b);
            foreach (var b in had) snapCam.AddCommandBuffer(UnityEngine.Rendering.CameraEvent.BeforeLighting, b);
            try { Shot(name, at, from, fov); } finally { foreach (var b in had) snapCam.RemoveCommandBuffer(UnityEngine.Rendering.CameraEvent.BeforeLighting, b); }
        }
        static readonly bool FaceTest = System.Environment.GetEnvironmentVariable("BG_FACETEST") == "1"; static int faceN, faceStep;
        static void FaceStep(float now)
        {
            if (faceN >= 4) { BodyPaint.SkinAsCloth = false; running = false; Plugin.Log.LogInfo($"[KillTest] done: {faceN} faces"); if (AtStart.Value && QuitAfter.Value) quitAt = now + 3f; return; }
            bool old = faceN % 2 == 0, shot = faceN >= 2; string nm = $"face_{(shot ? "shot" : "spray")}_{(old ? "old" : "new")}"; BodyPaint.SkinAsCloth = old;
            Dummy.Target = 0;
            if (faceStep == 0) { if (!Dummy.AliveAt(0)) { Dummy.EnsureAll(); nextAt = now + 0.5f; return; } faceStep = 1; nextAt = now + 2.5f; return; }
            var p = Dummy.Ps[0] as EFT.Player; var head = p != null ? p.PlayerBones?.Head?.Original : null; if (head == null) { faceStep = 0; nextAt = now + 0.5f; return; }
            Vector3 c = head.position, f = p.Transform.forward; f.y = 0f; f.Normalize(); Vector3 side = Vector3.Cross(Vector3.up, f);
            if (faceStep == 1)
            {
                var pc = Dummy.PartCollider(EBodyPartColliderType.HeadCommon); var k = pc != null ? (pc.Collider != null ? pc.Collider : pc.GetComponent<Collider>()) : null; if (k != null) c = k.bounds.center;
                if (shot) { Dummy.KillNext = true; Dummy.Shoot(Dummy.IndexOf("Caliber9x19PARA"), -1, c + f * 3f + Vector3.up * 0.05f, c + Vector3.up * 0.03f + side * 0.02f); }
                else
                {
                    var b = Bodies.Get(p); var at = new[] { new Vector2(-0.05f, 0.03f), new Vector2(0.05f, -0.01f), new Vector2(0.01f, 0.07f), new Vector2(-0.03f, -0.07f), new Vector2(0.03f, -0.16f), new Vector2(-0.02f, -0.33f) };
                    for (int i = 0; i < at.Length; i++)
                    {
                        Vector3 q = c + side * at[i].x + Vector3.up * at[i].y + f * 0.09f;
                        BodyPaint.Add(new BodyPaint.Stamp { B = b, P = q, N = (f + side * at[i].x * 4f).normalized, Size = i == 4 ? 0.025f : 0.09f * (0.6f + 0.1f * i), H = 0.08f, Tex = BodyPaint.Pick(Tex.Soak) }, true);
                    }
                }
                faceStep = 2; nextAt = now + (shot ? 5f : 1.5f); return;
            }
            Dummy.KillNext = false; Vector3 fa = head.position; 
            if (shot) { Shot(nm + "_above", fa, fa + Vector3.up * 0.75f + f * 0.02f, 38f); Shot(nm + "_side", fa, fa + (Vector3.up + side).normalized * 0.7f, 38f); Shot(nm + "_other", fa, fa + (Vector3.up - side).normalized * 0.7f, 38f); }
            else { Shot(nm, fa + Vector3.up * 0.04f, fa + Vector3.up * 0.06f + f * 0.75f, 38f); Shot(nm + "_chest", fa - Vector3.up * 0.25f, fa + f * 1.1f, 50f); }
            try { Dummy.RemoveAt(0); TestRoom.ClearBlood(); } catch { }
            faceN++; faceStep = 0; nextAt = now + 1f;
        }
        internal static readonly bool ExitTest = System.Environment.GetEnvironmentVariable("BG_EXITTEST") == "1"; static int exN = int.TryParse(System.Environment.GetEnvironmentVariable("BG_EXITFROM"), out var ef) ? ef : 0, exStep; static readonly int[] exSum = new int[6];
        static void ExitStep(float now)
        {
            string[] cals = { "Caliber127x99", "Caliber545x39", "Caliber9x19PARA", "Caliber127x99" }; float[] turn = { 0f, 40f, 180f, 180f };
            if (exN >= 8)
            {
                Atsuko.Gore.Shots.OldExits = false; Dummy.KillNext = false; running = false;
                for (int o = 0; o < 2; o++) Plugin.Log.LogInfo($"[KillTest] exits {(o == 0 ? "old" : "new")}: {exSum[o * 3]} shots, {exSum[o * 3 + 1]} leave the body, {exSum[o * 3 + 2]} have a hole there");
                Plugin.Log.LogInfo("[KillTest] done: exits"); if (AtStart.Value && QuitAfter.Value) quitAt = now + 3f; return;
            }
            bool old = exN % 2 == 0; int c = exN / 2; string nm = $"exit_{c}_{cals[c].Substring(7)}_{(old ? "old" : "new")}"; Atsuko.Gore.Shots.OldExits = old; Dummy.Target = 0;
            if (exStep == 0) { if (!Dummy.AliveAt(0)) { Dummy.EnsureAll(); nextAt = now + 0.5f; return; } exStep = 1; nextAt = now + 2f; return; }
            var p = Dummy.Ps[0] as EFT.Player; var spine = p != null ? p.PlayerBones?.Spine3?.Original : null; if (spine == null) { exStep = 0; nextAt = now + 0.5f; return; }
            Vector3 f = Quaternion.AngleAxis(turn[c], Vector3.up) * Vector3.ProjectOnPlane(p.Transform.forward, Vector3.up).normalized, side = Vector3.Cross(Vector3.up, f), m = spine.position; int cal = Dummy.IndexOf(cals[c]);
            if (exStep == 1)
            {
                Atsuko.Gore.Shots.TestShots = Atsuko.Gore.Shots.TestOut = Atsuko.Gore.Shots.TestHoles = 0; Plugin.Log.LogInfo($"[ExitTest] {nm} standing"); Dummy.KillNext = true;
                foreach (var q in new[] { new Vector2(0.07f, 0.06f), new Vector2(-0.07f, -0.03f), new Vector2(0.05f, -0.14f), new Vector2(-0.04f, -0.26f) }) { Vector3 to = m + side * q.x + Vector3.up * q.y; Dummy.Shoot(cal, -1, to + f * 3f, to); }
                exStep = 2; nextAt = now + 0.45f; return;
            }
            if (exStep == 2) { Shot(nm + "_front", m, m + f * 1.5f, 50f); Shot(nm + "_back", m, m - f * 1.5f, 50f); exStep = 3; nextAt = now + 3f; return; }
            if (exStep == 3)
            {
                Dummy.KillNext = false; Plugin.Log.LogInfo($"[ExitTest] {nm} on the floor"); Vector3 up = (spine.position - p.PlayerBones.Pelvis.Original.position).normalized, across = Vector3.Cross(up, Vector3.up).normalized;
                foreach (var q in new[] { new Vector2(0.06f, 0.05f), new Vector2(-0.06f, 0f), new Vector2(0.03f, -0.12f), new Vector2(-0.03f, -0.22f) }) { Vector3 to = m + across * q.x + up * q.y; Dummy.Shoot(cal, -1, to + Vector3.up * 2f + across * 0.4f, to); }
                exStep = 4; nextAt = now + 1f; return;
            }
            Shot(nm + "_floor", m, m + Vector3.up * 1.6f, 50f); Shot(nm + "_under", m, m - Vector3.up * 1.3f, 55f);
            int i0 = old ? 0 : 3; exSum[i0] += Atsuko.Gore.Shots.TestShots; exSum[i0 + 1] += Atsuko.Gore.Shots.TestOut; exSum[i0 + 2] += Atsuko.Gore.Shots.TestHoles;
            try { Dummy.RemoveAt(0); TestRoom.ClearBlood(); } catch { }
            exN++; exStep = 0; nextAt = now + 1f;
        }
        static void RoomStep(float now)
        {
            if (roomN >= RoomLook.RoomNames.Length)
            {
                RoomLook.Test = null; running = false; Plugin.Log.LogInfo($"[KillTest] done: {roomN} rooms");
                if (AtStart.Value && QuitAfter.Value) quitAt = now + 3f; return;
            }
            Vector3 s = TestRoom.StandOf(0), a = s + Vector3.up * 1.4f; string nm = RoomLook.RoomNames[roomN].Replace(' ', '_');
            if (roomStep == 0) { RoomLook.Test = RoomLook.RoomNames[roomN]; Dummy.Target = 0; Dummy.EnsureAll(); roomStep = 1; nextAt = now + 5f; return; }
            if (roomStep == 1)
            {
                if (!Dummy.AliveAt(0)) { Dummy.EnsureAll(); nextAt = now + 0.5f; return; }
                RoomShot(nm + "_1_clean", s + Vector3.up * 1.2f, s + new Vector3(1.6f, 1.7f, -4.2f), 75f);
                int cal = Dummy.IndexOf("Caliber762x51"); Vector3 from = a + new Vector3(1.2f, 0.1f, -3f);
                foreach (var to in new[] { a + new Vector3(0.9f, 0.2f, 1f), a + new Vector3(1.2f, -0.2f, 1f), a + new Vector3(1.5f, 0.1f, 1f), s + new Vector3(1.2f, -0.05f, -0.6f), s + new Vector3(1.5f, -0.05f, -0.3f) }) Dummy.Shoot(cal, -1, from, to);
                roomStep = 2; nextAt = now + 0.12f; return;
            }
            if (roomStep == 2)
            {
                RoomShot(nm + "_2_dust", a + new Vector3(1.2f, 0f, 1f), a + new Vector3(1.6f, 0.2f, -1.6f), 60f);
                var b = Dummy.PartCollider(EBodyPartColliderType.HeadCommon); var c = b != null ? (b.Collider != null ? b.Collider : b.GetComponent<Collider>()) : null;
                Dummy.KillNext = true; if (c != null) Dummy.Shoot(Dummy.IndexOf("Caliber127x99"), -1, c.bounds.center + new Vector3(0f, 0.05f, -4f), c.bounds.center);
                roomStep = 3; nextAt = now + 4f; return;
            }
            if (roomStep == 3)
            {
                int holes = RoomLook.Holes(false);
                RoomShot(nm + "_3_after", s + Vector3.up * 1.2f, s + new Vector3(1.6f, 1.7f, -4.2f), 75f);
                RoomShot(nm + "_4_wall", a + new Vector3(1.2f, 0f, 1.4f), a + new Vector3(1.3f, 0.1f, 0.1f), 60f);
                RoomShot(nm + "_5_floor", s + new Vector3(1.3f, 0f, -0.4f), s + new Vector3(1.3f, 1.2f, -1.4f), 60f);
                Plugin.Log.LogInfo($"[RoomTest] {nm}: drawn before the clean-up: {World.LeftIn(TestRoom.Box)}");
                Dummy.KillNext = false; TestRoom.ClearBlood(); int left = RoomLook.Holes(false);
                Plugin.Log.LogInfo($"[RoomTest] {nm}: {holes} bullet holes on the room, {left} after the clean-up");
                try { Dummy.RemoveAt(0); } catch { }
                roomStep = 4; roomF = Time.frameCount + 60; return;
            }
            if (Time.frameCount < roomF) return;
            Plugin.Log.LogInfo($"[RoomTest] {nm}: still drawn after the clean-up: {World.LeftIn(new Bounds(TestRoom.Box.center, TestRoom.Box.size + Vector3.one * 8f))}");
            RoomShot(nm + "_7_cleaned_all", s + Vector3.up * 1.2f, s + new Vector3(1.6f, 1.7f, -4.2f), 75f);
            RoomShot(nm + "_6_cleaned", a + new Vector3(1.2f, 0f, 1.4f), a + new Vector3(1.3f, 0.1f, 0.1f), 60f);
            roomN++; roomStep = 0; nextAt = now + 1f;
        }
        static bool HalveNow(float now)
        {
            if (halfT0 < 0f) halfT0 = now;
            var p = Dummy.Ps[0] as EFT.Player; var head = p?.PlayerBones?.Head?.Original; if (head == null) return true;
            Transform s1 = null, s2 = null; for (var t = head; t != null; t = t.parent) { if (t.name == "Base HumanSpine1") s1 = t; else if (t.name == "Base HumanSpine2") s2 = t; }
            if (HalfBlast && s1 != null && s2 != null)
            {
                if (Atsuko.Gore.Cutter.IsHalved(p))
                {
                    if (up0 == Vector3.zero) { up0 = s2.position; bend0 = Quaternion.Inverse(s2.rotation) * head.rotation; halfT0 = now; longAt = 0f; }
                    { float lg = Atsuko.Gore.VoxBody.Longest(); halfN++; if (lg > longAt) { longAt = lg; longT = now - halfT0; } }
                    if (now < halfT0 + 1.5f) return false;
                    int rb = 0, awake = 0; foreach (var x in s2.GetComponentsInChildren<Rigidbody>()) { rb++; if (!x.isKinematic) awake++; }
                    Plugin.Log.LogInfo($"[SkinTest] split by a blast: upper half moved {Vector3.Distance(up0, s2.position):0.00} m, head turned {Quaternion.Angle(bend0, Quaternion.Inverse(s2.rotation) * head.rotation):0} deg against the chest, {awake} of {rb} rigidbodies loose, longest flesh edge {longWas * 100f:0.0} cm before, {longAt * 100f:0.0} cm at most after ({longT:0.00} s in, {halfN} looks); solid piece thrown: {Atsuko.Gore.Cutter.AlreadyOff(Atsuko.Gore.Cutter.Get(p), s1)}"); return true;
                }
                if (now > halfT0 + 20f) { Plugin.Log.LogInfo("[SkinTest] SPLIT FAILED: no blast cut it"); return true; }
                if (!halfAsked) { halfAsked = true; Snap("before_split", s1.position, s1.position + Vector3.up * 1.4f + Vector3.forward * 0.05f, 45f); }
                longWas = Mathf.Max(longWas, Atsuko.Gore.VoxBody.Longest());
                Atsuko.Gore.VcLink.Half(p, s1.position + Vector3.right * 0.75f + Vector3.up * 0.3f, true, true); return false;
            }
            Snap("before_split", s1 != null ? s1.position : head.position, (s1 != null ? s1.position : head.position) + Vector3.up * 1.4f + Vector3.forward * 0.05f, 45f);
            if (s1 == null || s2 == null || !Atsuko.Gore.Cutter.RagdollReady(p, s1)) { if (now < halfT0 + 3f) return false; Plugin.Log.LogInfo("[SkinTest] SPLIT FAILED: no ragdoll to split"); return true; }
            Plugin.Log.LogInfo("[SkinTest] split: " + Atsuko.Gore.Cutter.SplitHalf(p, s1, s2, Vector3.ProjectOnPlane(head.position - s1.position, Vector3.up).normalized, 1.5f)); return true;
        }
        static bool AimAbove(Vector3 c, out Vector3 from, out Vector3 to)
        {
            from = to = c;
            var cols = new System.Collections.Generic.List<Collider>();
            foreach (var b in ((Component)Dummy.Ps[0]).GetComponentsInChildren<BodyPartCollider>())
            {
                var k = b.Collider != null ? b.Collider : b.GetComponent<Collider>();
                if (k != null && k.enabled && (b.BodyPartType == EBodyPart.Head) == (ShotAt == "Head")) cols.Add(k);
            }
            float wide = 1f;
            if (ShotAt != null) foreach (var t in ((Component)Dummy.Ps[0]).GetComponentsInChildren<Transform>()) if (t.name == "Base Human" + ShotAt) { c = t.position; wide = 0.25f; break; }
            for (int t = 0; t < 60; t++)
            {
                var o = UnityEngine.Random.insideUnitCircle; Vector3 p = c + new Vector3(o.x, 0f, o.y) * (t < 40 ? 0.35f : 0.2f) * wide; p.y = c.y + 2f;
                foreach (var k in cols) if (k.Raycast(new Ray(p, Vector3.down), out var h, 3f)) { from = p; to = h.point + Vector3.down * 0.1f; return true; }
            }
            return false;
        }
        static void Account(Vector3 c)
        {
            var L = Atsuko.Gore.Shots.Applied; Atsuko.Gore.Shots.KeepApplied = false;
            lastPix = null; keepPix = true;
            Shader.SetGlobalFloat("_BGSrcDbg", 1f);
            try { Shot("account_src", c, c + Vector3.up * 4f + Vector3.forward * 0.001f, 16f); } finally { Shader.SetGlobalFloat("_BGSrcDbg", 0f); keepPix = false; }
            Shot("account", c, c + Vector3.up * 4f + Vector3.forward * 0.001f, 16f);
            int seen = 0, outside = 0, under = 0, gone = 0, flat = 0, idx = -1; string missed = "", flats = ""; float drift = 0f, worstOff = 0f; int offN = 0;
            if (lastPix != null) foreach (var (bone, at, part) in L)
            {
                idx++; if (bone == null) continue;
                bool off0 = false; var gb = Atsuko.Gore.Cutter.Find(Dummy.Ps[0] as EFT.Player); if (gb != null) foreach (var ct in gb.Cut) if (ct != null && bone.IsChildOf(ct)) { off0 = true; break; }
                if (off0) { gone++; continue; }
                Vector3 w = bone.TransformPoint(at); string info = "no cloth met";
                if (Atsuko.Gore.Shots.OnCloth.TryGetValue(idx, out var oc) && oc.s != null)
                {
                    if (Atsuko.Gore.Cutter.ClothPoint(oc.s, oc.a, oc.b, oc.c, oc.u, oc.v, out var cw)) { drift = Mathf.Max(drift, (cw - w).magnitude); w = cw; }
                    if (Atsuko.Gore.SkinPaint.RestPoint(oc.s, oc.a, oc.b, oc.c, oc.u, oc.v, out var rp)) { info = Atsuko.Gore.BodyCopy.NearRest(oc.s, rp, out float off); if (off < 9f) { worstOff = Mathf.Max(worstOff, off); if (off > 0.01f) offN++; } }
                }
                Vector3 s = snapCam.WorldToViewportPoint(w); int x = (int)(s.x * 1600), y = (int)(s.y * 1000);
                if (x < 12 || y < 12 || x >= 1588 || y >= 988) { outside++; continue; }
                int hole = 0, skin = 0;
                for (int j = -8; j <= 8; j++) for (int i = -8; i <= 8; i++)
                {
                    var q = lastPix[(y + j) * 1600 + x + i]; int hi = Mathf.Max(q.r, Mathf.Max(q.g, q.b)), lo = Mathf.Min(q.r, Mathf.Min(q.g, q.b));
                    if (hi > 250 && lo < 5) { hole++; if (q.g > 250 && q.b > 250) skin++; }
                }
                if (hole == 0)
                {
                    Vector3 cam = snapCam.transform.position; float far = (w - cam).magnitude;
                    Atsuko.Gore.Cutter.Crossings(Dummy.Ps[0] as EFT.Player, cam, (w - cam) / far, far, seenThrough); if (seenThrough.Count > 0 && far - seenThrough[0].k > 0.01f) { under++; continue; }
                }
                if (hole > 0) { seen++; if (skin * 2 > hole) { flat++; flats += $" {part}#{idx}@{x},{999 - y}"; } }
                else missed += $" {part}#{idx}@{x},{999 - y}({info})";
            }
            int allHole = 0, allSkin = 0; if (lastPix != null) foreach (var q in lastPix) if (Mathf.Max(q.r, Mathf.Max(q.g, q.b)) > 250 && Mathf.Min(q.r, Mathf.Min(q.g, q.b)) < 5) { allHole++; if (q.g > 250 && q.b > 250) allSkin++; }
            Plugin.Log.LogInfo($"[SkinTest] CLOTH: bone point up to {drift * 100f:0.0} cm off the cloth point; holes up to {worstOff * 100f:0.0} cm beside where the bullet crossed ({offN} over 1 cm); FLAT skin in {flat} of {seen} holes, {(allHole > 0 ? 100f * allSkin / allHole : 0f):0.0}% of all hole pixels:{flats}");
            Plugin.Log.LogInfo($"[SkinTest] ACCOUNT: {moreDone} shots, {aimed} aimed at the body, {L.Count} hits taken, {seen} with a hole to see, {gone} on a part shot off since, {outside} outside the picture, {under} under something else (not visible from above), {Atsuko.Gore.Cutter.MidHole} through the middle of a hole, {Atsuko.Gore.Shots.Limited} skipped by the rate limit, {Atsuko.Gore.Shots.Ensured} holes made by the last check, {Atsuko.Gore.Shots.NoCloth} crossed no clothes, {Atsuko.Gore.Shots.Moved} moved onto the nearest cloth; NO HOLE at:{(missed == "" ? " none" : missed)}");
        }
        static readonly System.Collections.Generic.List<(float k, SkinnedMeshRenderer s, bool enter)> seenThrough = new System.Collections.Generic.List<(float, SkinnedMeshRenderer, bool)>();
        static Color32[] lastPix; static bool keepPix;
        internal static void Take(bool skin, int shotsMore, float gap, string cal, string at, string half, float blast, int kills)
        {
            SkinTest = skin; SkinMore = shotsMore; ShotGap = gap; ShotCal = cal ?? "Caliber9x19PARA"; HeadCal = skin ? null : cal; ShotAt = at;
            HalfTest = half is "1" or "2"; HalfBlast = half == "2"; BlastTest = blast; batchKills = kills;
        }
        static int batchKills; internal static void First(string arm) => armName = arm;
        internal static void Fresh()
        {
            skinShot = moreDone = aimed = halfN = stumpAims = 0; halfDone = halfAsked = blastDone = stumpSeen = false; halfT0 = -1f; up0 = Vector3.zero; longAt = longT = longWas = 0f;
            shotAt.Clear(); frSum = 0; frN = 0; frMax = 0f; Atsuko.Gore.Shots.KeepApplied = false; phase = 0; waitSince = -1f; Dummy.KillNext = false;
            ClearRoom(); if (Dummy.AliveAt(0) || Dummy.Ps[0] != null) { if (NewScav.Value) Dummy.RandomScav(); else { try { Dummy.RemoveAt(0); } catch { } } }
        }
        static void SkinStep(float now)
        {
            if (phase == 0)
            {
                Dummy.Target = 0;
                if (!Dummy.AliveAt(0)) { Dummy.EnsureAll(); nextAt = now + 0.5f; return; }
                Plugin.Log.LogInfo("[SkinTest] " + Atsuko.Gore.SkinPaint.Stats());
                phase = 1; skinShot = 0; nextAt = now + 0.5f; return;
            }
            var bpc = Dummy.PartCollider(EBodyPartColliderType.RibcageUp);
            var col = bpc != null ? (bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>()) : null;
            Vector3 c = col != null ? (Vector3)col.bounds.center : (bpc != null ? (Vector3)bpc.transform.position : Vector3.zero);
            Vector3 fwd = Vector3.forward;
            try { var pl = Dummy.Ps[0]; if (pl != null) { fwd = (Vector3)((Component)pl).transform.forward; } } catch { }
            if (phase == 1)
            {
                if (bpc == null) { nextAt = now + 0.5f; return; }
                Vector3 side = Vector3.Cross(Vector3.up, fwd).normalized;
                Vector3[] offs = { side * 0.06f + Vector3.down * 0.25f, -side * 0.07f + Vector3.down * 0.3f, Vector3.down * 0.36f, side * 0.1f + Vector3.down * 0.4f, Vector3.down * 0.2f };
                Vector3 to = c + offs[skinShot];
                Vector3 from = to + fwd * 4f + Vector3.up * 0.02f;
                bool last = skinShot == offs.Length - 1;
                if (last)
                {
                    Vector3 mid = c + Vector3.down * 0.3f, fw = Vector3.ProjectOnPlane(fwd, Vector3.up).normalized, sd = Vector3.Cross(Vector3.up, fw);
                    Snap("alive_close", mid, mid + fw * 0.6f + Vector3.up * 0.05f, 30f);
                    Snap("alive_wide", mid + Vector3.up * 0.15f, mid + fw * 1.4f + Vector3.up * 0.2f, 40f);
                    Snap("alive_angle", mid, mid + (fw + sd * 0.9f).normalized * 0.55f + Vector3.up * 0.05f, 30f);
                }
                if (last) { Vector3 bt = c + Vector3.down * 0.3f; try { SelfTest.AimShot("skin_alive", bt, bt + fwd * 1.1f + Vector3.up * 0.1f); } catch (Exception e) { Plugin.Log.LogWarning("[SkinTest] picture: " + e.Message); } }
                Dummy.KillNext = last;
                string err = Dummy.Shoot(Dummy.IndexOf(last ? "Caliber545x39" : "Caliber9x19PARA"), -1, from, to);
                Plugin.Log.LogInfo($"[SkinTest] shot {skinShot + 1}{(err != null ? " FAILED: " + err : "")}");
                skinShot++;
                if (skinShot >= offs.Length) { phase = 2; skinT0 = now; nextAt = now + 0.15f; Dummy.KillNext = false; } else nextAt = now + 0.6f;
                return;
            }
            if (phase == 2 && moreDone == 0 && Dummy.AliveAt(0))
            {
                if (now < skinT0 + 0.6f) { nextAt = now + 0.1f; return; }
                Plugin.Log.LogInfo("[SkinTest] still alive: the killing shot again");
                Dummy.KillNext = true; Dummy.Shoot(Dummy.IndexOf("Caliber545x39"), -1, c + fwd * 3f, c); skinT0 = now; nextAt = now + 0.3f; return;
            }
            if (phase == 2 && SkinMore > 0 && moreDone < SkinMore)
            {
                if (now < skinT0 + 4f) { nextAt = now + 0.1f; return; }
                if (moreDone == 0) { Frames("before the extra shots"); Atsuko.Gore.Shots.Applied.Clear(); Atsuko.Gore.Shots.OnCloth.Clear(); Atsuko.Gore.Shots.KeepApplied = true; Atsuko.Gore.Shots.Limited = 0; Atsuko.Gore.Cutter.MidHole = 0; Atsuko.Gore.Shots.Ensured = 0; Atsuko.Gore.Shots.NoCloth = 0; aimed = 0; }
                if (HalfTest && !halfDone && moreDone >= SkinMore * 2 / 3) { if (HalveNow(now)) { halfDone = true; nextAt = now + 3f; } else nextAt = now + (HalfBlast ? 0f : 0.2f); return; }
                if (BlastTest > 0f && !blastDone && moreDone >= SkinMore / 2)
                {
                    blastDone = true; Snap("before_blast", c, c + Vector3.up * 1.4f + Vector3.forward * 0.05f, 45f);
                    Plugin.Log.LogInfo($"[SkinTest] blast {BlastTest:0.0} m beside the chest, on the dead body"); { var bp = Dummy.Ps[0] as EFT.Player; Atsuko.Gore.VcLink.BodyBlast(bp, c + Vector3.ProjectOnPlane(fwd + Vector3.right * 0.01f, Vector3.up).normalized * BlastTest + Vector3.up * 0.15f, true, true, BlastTest, 4711); } nextAt = now + 4f; return;
                }
                if (HalfTest && halfDone && moreDone % 2 == 0)
                {
                    var sp = Dummy.Ps[0] as EFT.Player; bool su = moreDone % 4 == 0; if (!stumpSeen) { stumpSeen = true; Stumps("before"); }
                    if (Atsuko.Gore.VoxBody.StumpAt(sp, su, 0.1f, out var sa, out var so)) { Dummy.KillNext = false; if (so.y < 0.05f) so = (so + Vector3.up * 0.25f).normalized; Dummy.Shoot(Dummy.IndexOf(ShotCal), -1, sa + so * 0.5f, sa); stumpAims++; }
                    moreDone++; nextAt = now + ShotGap; if (moreDone < SkinMore) return; moreDone--;
                }
                if (AimAbove(c, out var up1, out var on1))
                {
                    aimed++; Dummy.KillNext = false;
                    if (Physics.Raycast(up1, (on1 - up1).normalized, out var fh0, 4f) && fh0.collider.GetComponentInParent<BodyPartCollider>() == null)
                        Plugin.Log.LogInfo($"[SkinTest] extra shot {aimed}: '{fh0.collider.name}' (layer {LayerMask.LayerToName(fh0.collider.gameObject.layer)}) lies in front of the body");
                    string e1 = Dummy.Shoot(Dummy.IndexOf(ShotCal), -1, up1, on1);
                    if (e1 != null) Plugin.Log.LogInfo($"[SkinTest] extra shot {aimed} FAILED: {e1}");
                }
                moreDone++;
                if (moreDone == SkinMore)
                {
                    Plugin.Log.LogInfo($"[SkinTest] {moreDone} extra shots done: {Atsuko.Gore.SkinPaint.Stats()}; {Atsuko.Gore.Voxels.Stats()}");
                    Frames("during the extra shots"); skinT0 = now - 0.2f;
                }
                nextAt = now + ShotGap;
                return;
            }
            if (phase == 9)
            {
                if (moreDone == 0) Frames("before the extra shots");
                Vector3 side2 = Vector3.Cross(Vector3.up, fwd).normalized;
                Vector3 to2 = c + side2 * UnityEngine.Random.Range(-0.16f, 0.16f) + Vector3.up * UnityEngine.Random.Range(-0.45f, 0.1f);
                if (Atsuko.Gore.BodyCopy.HoleView(out var hv2, out var hn2)) to2 = hv2 + Vector3.ProjectOnPlane(UnityEngine.Random.insideUnitSphere * 0.22f, hn2);
                Vector3 dir2 = Atsuko.Gore.BodyCopy.HoleView(out _, out var hn3) ? hn3 : fwd;
                Dummy.KillNext = false;
                Dummy.Shoot(Dummy.IndexOf("Caliber9x19PARA"), -1, to2 + dir2 * 3f, to2 - dir2 * 0.2f);
                moreDone++;
                if (moreDone == SkinMore) { Plugin.Log.LogInfo($"[SkinTest] {moreDone} extra shots done: {Atsuko.Gore.SkinPaint.Stats()}; {Atsuko.Gore.Voxels.Stats()}"); Frames("during the extra shots"); skinT0 = now - 0.2f; }
                nextAt = now + 0.12f;
                return;
            }
            if (phase == 2)
            {
                float t = now - skinT0;
                Plugin.Log.LogInfo($"[SkinTest] {t:0.00} s after the kill: {Atsuko.Gore.BodyCopy.RestDrift()}");
                Vector3 target = c, face = fwd;
                if (Atsuko.Gore.BodyCopy.HoleView(out var hv, out var hn)) { target = hv; Vector3 o = hv - c; face = o.sqrMagnitude > 1e-4f ? o.normalized : hn; }
                if (ShotAt == "Head" && (Dummy.Ps[0] as EFT.Player)?.PlayerBones?.Head?.Original is Transform hd && hd != null) { target = hd.position + Vector3.up * 0.03f; face = fwd; }
                Vector3 fh = Vector3.ProjectOnPlane(face, Vector3.up);
                Vector3 from = target + Vector3.up * 0.75f + (fh.sqrMagnitude > 1e-4f ? fh.normalized * 0.35f : Vector3.zero);
                foreach (float pt in new[] { 0.1f, 0.3f, 1f, 2.5f, 6f })
                    if (!shotAt.Contains(pt) && t >= pt)
                    {
                        shotAt.Add(pt);
                        if (ShotAt != null) foreach (var tb in ((Component)Dummy.Ps[0]).GetComponentsInChildren<Transform>()) if (tb.name == "Base Human" + ShotAt) { c = tb.position; break; }
                        if (pt > 5f) { DrawnNear(target); if (moreDone > 0) Account(c); }
                        Snap($"dead_t{pt:0.0}s_close", target, target + (from - target).normalized * 0.5f, 32f);
                        Snap($"dead_t{pt:0.0}s_wide", target, target + (from - target).normalized * 1.2f, 45f); if (pt < 0.2f) Snap("dead_air_side", target, target + new Vector3(1.6f, 0.5f, 1.6f), 60f);
                        if (pt > 5f && HalfTest) { Stumps("after"); Plugin.Log.LogInfo($"[SkinTest] stumps: {stumpAims} shots aimed at the torn faces, {Atsuko.Gore.VoxBody.StumpShots} wounds in them, {Atsuko.Gore.VoxBody.WaistsCut} waists cut, {Atsuko.Gore.VoxBody.CapHoles} holes torn in the stumps"); }
                        if (pt > 5f && HalfTest)
                            foreach (var tb in ((Component)Dummy.Ps[0]).GetComponentsInChildren<Transform>()) if (tb.name == "Base HumanPelvis" || tb.name == "Base HumanSpine2")
                                for (int k = 0; k < 2; k++) Snap($"half_{tb.name.Substring(10)}_{k}", tb.position, tb.position + Vector3.up * 0.7f + Quaternion.Euler(0f, 180f * k, 0f) * Vector3.forward * 0.6f, 50f);
                        if (pt > 5f)
                            for (int k = 0; k < 3; k++) Snap($"dead_side{k}", c, c + Vector3.up * 0.75f + Quaternion.Euler(0f, 120f * k, 0f) * Vector3.forward * 0.6f, 48f);
                    }
                if (t > 6.5f)
                {
                    Frames("after (looking at the body)");
                    Plugin.Log.LogInfo("[SkinTest] " + Atsuko.Gore.VoxBody.HolesOver()); try { Plugin.Log.LogInfo("[SkinTest] flesh seen through the holes:" + Atsuko.Gore.VoxBody.Seen()); } catch (System.Exception e) { Plugin.Log.LogWarning("[SkinTest] seen: " + e); }
                    if (Atsuko.Gore.Prof.On) Plugin.Log.LogInfo(Atsuko.Gore.Prof.Say()); Plugin.Log.LogInfo("[SkinTest] " + Atsuko.Gore.SkinPaint.Stats() + "; " + Atsuko.Gore.Voxels.Stats() + "; " + Atsuko.Gore.VoxBody.Stats() + "; " + Atsuko.Gore.BodyCopy.HoleSummary() + $"; {Atsuko.Gore.HeadVox.Stats()}; halves burst {Atsuko.Gore.Cutter.HalvesBurst}, rib / organ pieces out {Atsuko.Gore.VoxBody.ChipsOut}, gut bunches {Atsuko.Gore.GutRope.Live}");
                    running = false; done = plan;
                    Plugin.Log.LogInfo($"[KillTest] done: skin test");
                    if (KillBatch.On) { KillBatch.Done(); nextAt = now + 1f; } else
                    if (AtStart.Value && QuitAfter.Value) quitAt = now + 3f;
                    return;
                }
                nextAt = now + 0.25f;
            }
        }

        internal static void Bind(ConfigFile c, string section)
        {
            RunNow = c.Bind(section, "Test range kill test: run now", false, "In the test range, kills the dummy again and again with real rounds (head, chest, belly; several calibres) and writes each kill's timing to the log ([KillTest] and [Hitch] lines). Turns itself off.");
            NewScav = c.Bind(section, "Test range kill test: another scav each kill", true, "Each kill on a new random scav from the server (a new head and clothes each time, as in a raid; the first hit on a head costs more than later ones).");
            Kills = c.Bind(section, "Test range kill test: kills", 20, new ConfigDescription("How many kills one kill test makes.", new AcceptableValueRange<int>(1, 200)));
            AtStart = c.Bind(section, "Test range kill test: at game start", false, "For testing with nobody at the keyboard: when the main menu comes up, go to the test range and run the kill test.");
            QuitAfter = c.Bind(section, "Test range kill test: close the game when done", false, "With 'at game start': the game closes itself after the kill test.");
            if (AtStart.Value)
                try
                {
                    var h = new HarmonyLib.Harmony("atsuko.bloodandgore.killtest");
                    h.Patch(HarmonyLib.AccessTools.Method(typeof(CharacterSelectionScreen), nameof(CharacterSelectionScreen.ShowSlot)),
                        postfix: new HarmonyLib.HarmonyMethod(typeof(KillTest), nameof(SlotPost)));
                }
                catch (Exception e) { Plugin.Log.LogWarning("[KillTest] character selection hook: " + e.Message); }
        }

        static CharacterSelectionScreen.CharacterSelectionScreenController pveCtl; static CharacterSelectionProfileData pveData;
        static float slotAt = -1f; static bool picked;
        static void SlotPost(EGameMode gameMode, CharacterSelectionProfileData profileData, CharacterSelectionScreen.CharacterSelectionScreenController controller)
        {
            if (gameMode != EGameMode.Pve || profileData == null || controller == null) return;
            pveCtl = controller; pveData = profileData; slotAt = Time.unscaledTime;
        }

        static void ClearRoom()
        {
            try { Spray.Reset(); Artery.Reset(); NeckSoak.Clear(); Footprints.Clear(); } catch { }
            try { World.ClearIn(TestRoom.Box); } catch { }
            try { Atsuko.Gore.GoreApi.ClearIn(TestRoom.Box); } catch { }
            RoomLook.Holes(true); try { TestRoom.Clear(); } catch { }
        }

        internal static void Tick()
        {
            try { Inner(); } catch (Exception e) { Plugin.Log.LogWarning("[KillTest] " + e.Message); running = false; }
        }

        static void Inner()
        {
            float now = Time.unscaledTime;
            if (quitAt > 0f && now >= quitAt) { quitAt = -1f; Plugin.Log.LogInfo("[KillTest] closing the game"); Application.Quit(); return; }
            if (AtStart != null && AtStart.Value && !picked && pveCtl != null && now - slotAt > 4f)
            {
                picked = true;
                Plugin.Log.LogInfo("[KillTest] character selection: picking PVE");
                try { pveCtl.Submit(EGameMode.Pve, pveData); } catch (Exception e) { Plugin.Log.LogWarning("[KillTest] PVE pick: " + e.Message); }
                return;
            }
            if (AtStart != null && AtStart.Value && !startDone && !Range.InHideout)
            {
                bool up = Menu != null && Menu.isActiveAndEnabled;
                if (!up) { menuSeen = -1f; return; }
                if (menuSeen < 0f) { menuSeen = now; return; }
                if (now - menuSeen < 6f) return;
                startDone = true;
                Plugin.Log.LogInfo("[KillTest] main menu up: going to the test range");
                Range.Press(); Menu.Click(EMenuType.Hideout);
                return;
            }
            if (KillBatch.On && startDone && quitAt < 0f && !Range.Active)
            {
                if (running) { running = false; KillBatch.Again(); Plugin.Log.LogWarning("[Batch] the range was left in the middle of a test: it runs again"); }
                if (outAt < 0f) { outAt = now; return; }
                if (now - outAt < (backs == 0 && firstAt < 0f && !wasIn ? 60f : 5f)) return;
                outAt = -1f;
                if (++backs > 6) { Plugin.Log.LogWarning("[KillTest] done: batch STOPPED, the range can not be kept open"); quitAt = now + 1f; return; }
                Plugin.Log.LogInfo($"[Batch] not in the range: going back in (try {backs})"); firstAt = -1f; Range.Press();
                if (!Range.InHideout && Menu != null && Menu.isActiveAndEnabled) Menu.Click(EMenuType.Hideout);
                return;
            }
            if (Range.Active) { outAt = -1f; wasIn = true; }
            if (!running && KillBatch.On && startDone && Range.Active)
            {
                if (firstAt < 0f) firstAt = now + 8f; if (now < firstAt || quitAt > 0f) return;
                if (KillBatch.Next(now, out bool fin)) { running = true; done = 0; plan = batchKills; phase = 0; nextAt = now + 4f; Range.Say("Automatic Blood & Gore test: " + KillBatch.Name + ". Runs and closes by itself.", 60f); }
                else if (fin && QuitAfter.Value) { Plugin.Log.LogInfo("[KillTest] done: batch"); quitAt = now + 3f; }
                return;
            }
            if (!running)
            {
                bool want = RunNow != null && RunNow.Value;
                bool auto = AtStart != null && AtStart.Value && startDone && plan == 0 && Range.Active;
                if (!want && !auto) return;
                if (RunNow.Value) RunNow.Value = false;
                if (!Range.Active) { Plugin.Log.LogInfo("[KillTest] not in the test range"); return; }
                running = true; done = 0; plan = Mathf.Max(1, Kills.Value); phase = 0; nextAt = now + (auto ? 8f : 2f);
                Plugin.Log.LogInfo($"[KillTest] start: {plan} kills");
                return;
            }
            if (!Range.Active) { running = false; Plugin.Log.LogInfo("[KillTest] stopped (left the range)"); return; }
            if (SkinTest && phase >= 2) { float dt = Time.unscaledDeltaTime; frSum += dt; frN++; if (dt > frMax) frMax = dt; }
            if (KillBatch.On && !SkinTest) KillBatch.Frame(now, Time.unscaledDeltaTime);
            if (now < nextAt) return;
            if (SkinTest) { SkinStep(now); return; }
            if (RoomTest) { RoomStep(now); return; }
            if (Designer.MenuTest) { if (Designer.MenuTestStep(now)) { running = false; Plugin.Log.LogInfo("[KillTest] done: menu"); if (AtStart.Value && QuitAfter.Value) quitAt = now + 3f; } return; }
            if (FaceTest) { FaceStep(now); return; }
            if (ExitTest) { ExitStep(now); return; }
            if (BoomTest) { BoomStep(now); return; }
            if (phase == 0)
            {
                Dummy.Target = 0;
                if (!Dummy.AliveAt(0))
                {
                    if (waitSince < 0f) waitSince = now;
                    else if (now - waitSince > 15f) { waitSince = -1f; Plugin.Log.LogInfo("[KillTest] no new scav came: a fresh dummy"); try { Dummy.RemoveAt(0); } catch { } }
                    Dummy.EnsureAll(); nextAt = now + 0.5f; return;
                }
                waitSince = -1f;
                var s = shots[(KillBatch.On ? done / Mathf.Max(1, KillBatch.Arms) : done) % shots.Length];
                if (HeadCal != null) s = (HeadCal, KillBatch.On && Enum.TryParse<EBodyPartColliderType>(ShotAt ?? "", out var at1) ? at1 : EBodyPartColliderType.HeadCommon);
                var bpc = Dummy.PartCollider(s.part);
                if (bpc == null) { nextAt = now + 0.5f; return; }
                var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                Vector3 to = col != null ? col.bounds.center : bpc.transform.position;
                Vector3 from = to + new Vector3(UnityEngine.Random.Range(-0.3f, 0.3f), 0.05f, -4f);
                Bare = AB && done >= 1 && ((done - 1) / 8) % 2 == 1;
                NoBlood = NoGore = false;
                NoPieces = false;
                NoDyn = false;
                if (ABMode == "4" && done >= 1) { int g = ((done - 1) / 6) % 3; NoDyn = g == 1; NoGore = g == 2; }
                if (ABMode == "3" && done >= 1) { int g = ((done - 1) / 6) % 3; NoPieces = g == 1; NoGore = g == 2; }
                if (ABMode == "2" && done >= 1) { int g = ((done - 1) / 6) % 4; NoBlood = g == 1 || g == 3; NoGore = g == 2 || g == 3; Bare = g == 3; }
                NoDrops = false;
                if (ABMode == "5" && done >= 1) { int g = (done - 1) % 5; NoGore = g == 1 || g == 2; NoBlood = Bare = g == 2; NoPieces = g == 3; NoDrops = g == 4; }
                OffPart = null; if (ABMode == "6" && done >= 1) OffPart = new[] { null, "OPEN", "SOLID", "GEAR", "BURST" }[(done - 1) % 5];
                string way = ABMode == "7" && done >= 1 ? new[] { "FULL", "BARE", "AIR-SHOT", "NO-ROUND", "NOTHING" }[(done - 1) % 5] : null;
                if (ABMode == "8" && done >= 1) way = new[] { "BARE", "MUTED", "NO-STREAMED", "ONLY-STREAMED" }[(done - 1) % 4];
                if (way != null && way != "FULL") Bare = NoBlood = NoGore = true;
                if (KillBatch.On && KillBatch.IsBare(armName)) Bare = NoBlood = NoGore = true;
                KillPhases.Shot(way != null ? way : done == 0 ? "WARM-UP" : Bare ? "BARE" : NoBlood ? "NO-BLOOD" : NoGore ? "NO-GORE" : NoPieces ? "NO-PIECES" : NoDrops ? "NO-DROPS" : OffPart != null ? "NO-" + OffPart : "FULL");
                Dummy.KillNext = true;
                string err = way == "NOTHING" ? null : way == "NO-ROUND" ? Dummy.KillPlain() : Dummy.Shoot(Dummy.IndexOf(s.cal), -1, from, way == "AIR-SHOT" ? from + Vector3.up * 0.5f + Vector3.right : to);
                if (KillBatch.On) KillBatch.Shot(armName, done < KillBatch.Arms);
                done++;
                Plugin.Log.LogInfo($"[KillTest] kill {done}/{plan}: {s.cal} at {s.part}{(err != null ? " FAILED: " + err : "")}");
                phase = 1; nextAt = now + 4f;
                return;
            }
            Dummy.KillNext = false; Bare = false; NoBlood = false; NoGore = false; NoPieces = false; NoDyn = false; NoDrops = false; OffPart = null;
            if (KillBatch.On && done < plan) armName = KillBatch.UseArm(done);
            if (NewScav.Value) { ClearRoom(); Dummy.RandomScav(); phase = 0; nextAt = now + 4f; }
            else
            {
                try { Dummy.RemoveAt(0); } catch { }
                Range.Clean(false);
                phase = 0; nextAt = now + 2.5f;
            }
            if (done >= plan)
            {
                running = false;
                KillPhases.Report(); Plugin.Log.LogInfo($"[KillTest] done: {done} kills");
                if (KillBatch.On) KillBatch.Done(); else
                if (AtStart.Value && QuitAfter.Value) quitAt = now + 3f;
            }
        }
        static float firstAt = -1f, outAt = -1f; static int backs; static bool wasIn; static string armName;
    }
}
