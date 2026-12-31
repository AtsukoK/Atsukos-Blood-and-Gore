using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using EFT.CameraControl;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static partial class Designer
    {
        static bool aimTrip, aimUp; static float aimFrom, aimKillEnd = -1f; static Vector3 aimHand, aimAt; static int aimWho = -1; static string aimPart = "";
        static (int who, Vector3 from, Vector3 to, float until)? aimWait;
        static Mesh beam, dot, ring_, body_; static Material aimMat;
        internal static bool AimOn => HandOn && !TestClick;
        static bool TestClick => Plugin.RangeClickWhat != null && Plugin.RangeClickWhat.Value == "Run a test";
        internal static bool HandOn => !Open && Range.Active && Plugin.NewMenu != null && Plugin.NewMenu.Value && Plugin.RangeClickFire != null && Plugin.RangeClickFire.Value && !Range.WeaponOut && !FlightPaths.Drawing && Cursor.lockState == CursorLockMode.Locked && !Guns.Vr;

        static void StartAim()
        {
            if (Guns.Vr) { say = "This one is for the flat screen. In VR, use your own gun."; sayUntil = Time.unscaledTime + 5f; return; }
            if (!Plugin.RangeClickFire.Value) Set(Plugin.RangeClickFire, true); if (TestClick) Set(Plugin.RangeClickWhat, "Aim with the laser");
            aimTrip = true; Show(false); aimTrip = true; aimFrom = Time.unscaledTime + 0.35f; aimUp = false; if (Range.WeaponOut) Range.Weapon(false);
        }
        static Mesh Shape(Vector3[] v, int[] t, Color32[] c, string n) { var m = new Mesh { name = n, hideFlags = HideFlags.HideAndDontSave }; m.SetVertices(new List<Vector3>(v)); m.colors32 = c; m.triangles = t; m.RecalculateBounds(); return m; }
        static Mesh Disc(float r0, float r1, Color32 col, string n)
        {
            const int s = 24; var v = new Vector3[s * 2]; var c = new Color32[s * 2]; var t = new int[s * 6];
            for (int i = 0; i < s; i++)
            {
                float a = i * Mathf.PI * 2f / s; var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f); v[i * 2] = d * r0; v[i * 2 + 1] = d * r1; c[i * 2] = c[i * 2 + 1] = col; int j = (i + 1) % s;
                t[i * 6] = i * 2; t[i * 6 + 1] = i * 2 + 1; t[i * 6 + 2] = j * 2 + 1; t[i * 6 + 3] = i * 2; t[i * 6 + 4] = j * 2 + 1; t[i * 6 + 5] = j * 2;
            }
            return Shape(v, t, c, n);
        }
        static bool AimShapes()
        {
            if (beam != null && aimMat != null) return true;
            var sh = Shader.Find("Hidden/Internal-Colored"); if (sh == null) return false;
            aimMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave }; aimMat.SetInt("_SrcBlend", 5); aimMat.SetInt("_DstBlend", 10); aimMat.SetInt("_Cull", 0); aimMat.SetInt("_ZWrite", 1); aimMat.SetInt("_ZTest", 4);
            Color32 a = new Color32(255, 45, 30, 210), b = new Color32(255, 45, 30, 120);
            beam = Shape(new[] { new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0), new Vector3(.5f, 0, 1), new Vector3(-.5f, 0, 1), new Vector3(0, -.5f, 0), new Vector3(0, .5f, 0), new Vector3(0, .5f, 1), new Vector3(0, -.5f, 1) },
                new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }, new[] { a, a, b, b, a, a, b, b }, "B&G aim beam");
            dot = Disc(0f, 1f, new Color32(255, 235, 60, 255), "B&G aim dot"); ring_ = Disc(1f, 1.5f, new Color32(20, 10, 10, 235), "B&G aim ring");
            var v = new Vector3[8]; for (int i = 0; i < 8; i++) v[i] = new Vector3((i & 1) - .5f, (i >> 1 & 1) - .5f, (i >> 2 & 1) - 1f); var k = new Color32[8]; for (int i = 0; i < 8; i++) k[i] = i < 4 ? new Color32(28, 28, 30, 255) : new Color32(70, 70, 74, 255);
            body_ = Shape(v, new[] { 0, 1, 3, 0, 3, 2, 4, 5, 7, 4, 7, 6, 0, 1, 5, 0, 5, 4, 2, 3, 7, 2, 7, 6, 0, 2, 6, 0, 6, 4, 1, 3, 7, 1, 7, 5 }, k, "B&G aim pointer");
            return true;
        }
        static Camera EyeCam() { try { var c = CameraManager.Instance?.Camera; if (c != null) return c; } catch { } return Camera.main; }

        static void AimTick()
        {
            if (aimKillEnd > 0f && Time.unscaledTime > aimKillEnd) { aimKillEnd = -1f; Dummy.KillNext = false; }
            if (!HandOn) { aimWho = -1; return; }
            if (Input.GetKeyDown(KeyCode.B)) { aimWait = null; wantFire = false; Set(Plugin.RangeClickWhat, TestClick ? "Aim with the laser" : "Run a test"); Range.Tell(TestClick ? "Left click runs a test: " + events[HandIx].Name : "Left click shoots where the laser points"); }
            HandKeys(); if (TestClick) { aimWho = -1; return; }
            var cam = EyeCam(); if (cam == null || !AimShapes()) return;
            if (!Input.GetMouseButton(0)) aimUp = true;
            var ct = cam.transform; Vector3 p = ct.position, f = ct.forward; aimHand = p + ct.right * 0.22f - ct.up * 0.19f + f * 0.6f; aimAt = p + f * 25f; aimWho = -1; aimPart = ""; float bd = 25f; int walls = TestRoom.RoomMask | Spray.WorldMask;
            foreach (var h in Physics.RaycastAll(new Ray(p, f), 25f, ~0, QueryTriggerInteraction.Collide))
            {
                if (h.collider == null || h.distance >= bd) continue;
                var bp = h.collider.GetComponent<BodyPartCollider>(); if (bp == null) bp = h.collider.GetComponentInParent<BodyPartCollider>();
                if (bp != null)
                {
                    var pl = bp.GetComponentInParent<Player>(); int who = -1; for (int i = 0; i < 2; i++) if (pl != null && Dummy.Ps[i] != null && pl.gameObject == Dummy.Ps[i].gameObject) who = i; if (who < 0) continue;
                    bd = h.distance; aimAt = h.point; aimWho = who; aimPart = PartWord(bp.BodyPartColliderType);
                }
                else if (!h.collider.isTrigger && (walls & 1 << h.collider.gameObject.layer) != 0) { bd = h.distance; aimAt = h.point; aimWho = -1; aimPart = ""; }
            }
            var d = aimAt - aimHand; float len = d.magnitude; if (len < 0.05f) return; var q = Quaternion.LookRotation(d / len);
            Graphics.DrawMesh(beam, Matrix4x4.TRS(aimHand, q, new Vector3(0.005f, 0.005f, len)), aimMat, 0, cam); Graphics.DrawMesh(body_, Matrix4x4.TRS(aimHand, q, new Vector3(0.015f, 0.02f, 0.11f)), aimMat, 0, cam);
            float s = Mathf.Max(0.008f, Vector3.Distance(p, aimAt) * 0.0045f); var face = Matrix4x4.TRS(aimAt - f * 0.02f, ct.rotation, Vector3.one * s); Graphics.DrawMesh(ring_, face, aimMat, 0, cam); Graphics.DrawMesh(dot, face, aimMat, 0, cam);
            if (aimWait.HasValue) { var a = aimWait.Value; if (FreshAt(a.who)) { aimWait = null; AimShot(a.who, a.from, a.to); } else if (Time.unscaledTime > a.until) aimWait = null; }
        }
        static void HandKeys()
        {
            float wh = Input.mouseScrollDelta.y; if (Mathf.Abs(wh) > 0.05f) { int by = wh > 0f ? 1 : -1; if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) StepLoad(HandCal, by); else if (TestClick) StepTest(by); else AimWheel(by); }
            if (Input.GetKeyDown(KeyCode.R)) { aimWait = null; queue.Clear(); Dummy.KillNext = false; TestRoom.ClearBlood(); for (int i = 0; i < 2; i++) if (Dummy.Ps[i] != null && (Dummy.DirtyA[i] || !Dummy.AliveAt(i))) Dummy.RemoveAt(i); Range.Tell("Fresh dummy"); }
            if (Input.GetKeyDown(KeyCode.T)) { same = !same; Range.Tell(same ? "Shots add up on the same dummy" : "A fresh dummy for every shot"); }
        }
        static void AimWheel(int by)
        {
            if (calEdit != null) { StepLoad(calEdit, by); return; }
            var l = WheelCals(); int n = l.Count; if (n == 0) return; int i = l.IndexOf(CurCal); sBullet = l[i < 0 ? (by > 0 ? 0 : n - 1) : (i + by + n) % n];
        }
        static readonly List<string> wheelCals = new List<string>();
        static List<string> WheelCals()
        {
            Dummy.LoadRounds(); if (wheelCals.Count > 0 || Dummy.Rounds.Count == 0) return wheelCals;
            foreach (char k in "PRHG") foreach (var d in Dummy.Rounds) if (KindOf(d.Cal) == k && RealCal(d.Cal)) wheelCals.Add(d.Cal);
            return wheelCals;
        }
        static bool RealCal(string c) => !c.Contains("20x1") && !c.Contains("26x75");

        static int HandIx => Mathf.Clamp(evIx, 0, events.Length - 1);
        static void StepTest(int by) { int n = events.Length; evIx = ((HandIx + by) % n + n) % n; }
        static bool UsesBullet(Ev e) => e.T != Test.Blast && e.T != Test.Knife;
        static string HandCal => !TestClick || calEdit != null || sBullet != null ? CurCal : Dummy.Legacy[Mathf.Clamp(events[HandIx].Round, 0, Dummy.Legacy.Length - 1)];
        internal static int handTests;
        static void HandTest()
        {
            if (!aimUp && Time.unscaledTime < aimFrom) return; Dummy.LoadRounds(); var ev = events[HandIx]; aimWait = null; Spray.SameSeed = 0;
            if (Dummy.Rounds.Count > 0) { roundIx = Dummy.IndexOf(HandCal); roundsMapped = true; }
            bool own = ev.Id == "body" || ev.Id == "kill" || ev.Id == "dead"; partIx = own && shotPart == Picked && hasPick ? Picked : own && shotPart >= 0 && shotPart != Picked ? shotPart : ev.Part;
            freshDummy = !same; handTests++;
            if (same && Dummy.P != null && Dummy.Ready) { queue.Clear(); Dummy.KillNext = false; seed++; Fire(false, true); } else Press(false);
            Range.Tell(wantFire ? "Getting a fresh dummy, then: " + ev.Name : "Test: " + ev.Name);
        }
        internal static void AimFire()
        {
            if (!aimUp || Time.unscaledTime < aimFrom || aimWait.HasValue) return;
            if (aimWho >= 0 && !same && (Dummy.DirtyA[aimWho] || !Dummy.AliveAt(aimWho)))
            {
                aimWait = (aimWho, aimHand, aimAt, Time.unscaledTime + 20f); TestRoom.ClearBlood(); Dummy.RemoveAt(aimWho); Range.Tell("Getting a fresh dummy..."); return;
            }
            AimShot(aimWho, aimHand, aimAt);
        }
        static void AimShot(int who, Vector3 from, Vector3 to)
        {
            Dummy.LoadRounds(); if (who >= 0) { Dummy.Target = who; Dummy.Dirty = true; }
            Spray.SameSeed = 0; TestRoom.Clear(); TestRoom.StartHit(); if (life == 3 && who >= 0) { Dummy.KillNext = true; aimKillEnd = Time.unscaledTime + 0.8f; }
            var e = Dummy.Shoot(Dummy.IndexOf(CurCal), LoadOf(CurCal), from, to); if (e != null) Range.Tell(e); aimShots++;
        }
        internal static int aimShots;

        internal static bool AimHud()
        {
            if (!HandOn) return false; Look_();
            float s = Mathf.Max(0.5f, Screen.height / 1080f); var keep = GUI.matrix; var kc = GUI.color; GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f)); GUI.color = Color.white;
            try
            {
                float W = Screen.width / s, H = Screen.height / s; const float w = 1060f; bool t = TestClick; var ev = events[HandIx]; string cal = HandCal; bool bul = !t || UsesBullet(ev); var b = new Rect((W - w) * 0.5f, H - 214f, w, 156f); Box_(b, new Color(cBack.r, cBack.g, cBack.b, 0.92f));
                if (calEdit != null) { var c = new Rect(b.x, b.y - 42f, w, 36f); Box_(c, cOwn); GUI.Label(c, "Testing the settings of <b>" + CalSay(calEdit) + "</b> only", gCentre); }
                string L(string h, string v) => $"<color={Grey}>{h}</color> <b>{v}</b>";
                float g = w / 4f; void Cell(int i, string h, string v) => GUI.Label(new Rect(b.x + i * g + 8, b.y + 10, g - 16, 30), L(h, v), gCentre);
                Cell(0, "Bullet", bul ? Cut(Dummy.Pretty(cal) + " " + AmmoSay(cal), 24) : "not used"); if (t) Cell(1, "Test", ev.Name); else Cell(1, "Aiming at", aimWho >= 0 ? aimPart : "nothing"); Cell(2, "Same dummy", same ? "On" : "Off"); if (t) Cell(3, "Laser", "Off"); else Cell(3, "Dummy", life == 3 ? "every shot kills" : life == 2 ? "can die" : "cannot die");
                var wl = WheelCals(); int at = wl.IndexOf(cal); GUI.Label(new Rect(b.x, b.y + 40, w, 26), t ? $"<color={Grey}>Test {HandIx + 1} of {events.Length}: {ev.Sub}</color>" : $"<color={Grey}>{(calEdit == null && at >= 0 ? $"Caliber {at + 1} of {wl.Count}.  " : "")}Used in: {GunSay(cal)}</color>", gCentre);
                Fill(new Rect(b.x + 20, b.y + 74, w - 40, 1), cLine); string K(string k, string t) => $"<color=#ff9a6b><b>{k}</b></color> {t}";
                const string sp = "        "; GUI.Label(new Rect(b.x, b.y + 80, w, 34), K("Left click", t ? "run the test" : "shoot") + sp + K("Wheel", t ? "other test" : calEdit != null ? "other ammo" : "other caliber") + (bul && (t || calEdit == null) ? sp + K("Shift + wheel", "other ammo") : "") + sp + K("B", t ? "laser instead" : "run tests instead"), gCentre);
                GUI.Label(new Rect(b.x, b.y + 114, w, 34), K("T", same ? "fresh dummy every time" : "keep the same dummy") + sp + K("R", "fresh dummy now") + sp + K("Right click", "back to the menu"), gCentre);
            }
            finally { GUI.matrix = keep; GUI.color = kc; }
            return true;
        }
    }
}
