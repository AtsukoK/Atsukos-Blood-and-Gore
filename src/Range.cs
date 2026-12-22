using System;
using System.Reflection;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Hideout;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.0 test range: the hit designer's room lives under the HIDEOUT. Main menu "BLOOD TEST RANGE" opens the hideout and walks you
    // into the room; the hideout keeps working as it is (inventory, stash, gear). The weapon comes out the way the hideout shooting
    // range does it (HideoutPlayerOwner.EnterShootingRange: a copy of your gear, ammo not used up). A dummy (Dummy.cs) stands at the
    // far end and does not die unless "next hit kills" is on; after the last hit the room cleans itself.
    internal static class Range
    {
        internal static bool Wanted;            // the menu button was pressed: go to the range when the hideout is up
        internal static bool Active;            // the player is in the range
        internal static float LastHit = -1f;    // unscaled time of the last hit on the dummy / blood in the room
        internal static bool KillArmed;         // the next hit on the dummy kills
        internal static string Note = "";
        static float wantedAt, nextTry, fpSince = -1f, weaponAt = -1f, outsideSince = -1f, noteUntil;
        static Vector3 backPos; static bool hasBack;
        // 1.2.51 (tester: could not leave the range / hideout, "the weapon is still coming / going"): leaving waits until the
        // range weapon is really put away, and a watchdog frees the game's own "hands busy" flag when it gets stuck.
        static bool leaving; static float leaveAt = -1f, busySince = -1f; static int busyStep;
        static float overviewSince = -1f;
        static HideoutPlayerOwner owner;

        internal static bool InHideout => Singleton<GameWorld>.Instantiated && Singleton<GameWorld>.Instance is HideoutGameWorld;
        internal static HideoutPlayer HP => InHideout ? Singleton<GameWorld>.Instance.MainPlayer as HideoutPlayer : null;
        internal static HideoutPlayerOwner Owner
        {
            get
            {
                if (owner == null && InHideout) try { owner = UnityEngine.Object.FindObjectOfType<HideoutPlayerOwner>(); } catch { }
                return owner;
            }
        }
        internal static Vector3 Arrive => TestRoom.O + new Vector3(0f, 0.15f, -4.6f);
        internal static bool WeaponOut { get { try { var o = Owner; return o != null && o.InShootingRange; } catch { return false; } } }

        internal static void Say(string s, float secs = 4f) { Note = s; noteUntil = Time.unscaledTime + secs; }
        internal static void Tell(string s) => Say(s, 2.5f);

        // ---------------- every frame ----------------
        internal static void Tick()
        {
            if (Active) HitchCheck();
            Blood.AllocMark(19);
            if (Wanted && Time.unscaledTime - wantedAt > 180f) Wanted = false;   // the hideout never came up
            if (!InHideout)
            {
                if (Active) { Active = false; Plugin.Log.LogInfo("[Blood & Gore] test range: left with the hideout"); }
                owner = null; hasBack = false; leaving = false; busySince = -1f; busyStep = 0; overviewSince = -1f;
                return;
            }
            var hp = HP; var ow = Owner;
            if (hp == null || ow == null) return;
            BusyWatch(hp, ow);
            Blood.AllocMark(14);
            if (leaving) { LeaveTick(hp, ow); if (!Active) return; }

            if (Wanted && !Active)
            {
                if (!ow.FirstPersonMode)
                {
                    fpSince = -1f;
                    if (Time.unscaledTime >= nextTry)
                    {
                        nextTry = Time.unscaledTime + 3f;
                        try
                        {
                            var ov = UnityEngine.Object.FindObjectOfType<HideoutScreenOverlay>();
                            if (ov != null && ov.isActiveAndEnabled) ov.EnterHideoutMode();
                        }
                        catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range: walk mode: " + e.Message); }
                    }
                    return;
                }
                if (fpSince < 0f) fpSince = Time.unscaledTime;
                if (Time.unscaledTime - fpSince < 1.2f) return;
                Enter();
            }
            if (!Active) return;

            // 1.2.52: left first person (hideout overview: the way to the main menu) while in the range = leave the range properly
            if (!ow.FirstPersonMode)
            {
                if (overviewSince < 0f) overviewSince = Time.unscaledTime;
                else if (Time.unscaledTime - overviewSince > 0.3f) { LeaveByOverview(ow); return; }
            }
            else overviewSince = -1f;

            Blood.AllocMark(19);
            TestRoom.Ensure();
            Blood.AllocMark(15);
            Dummy.Tick();
            Dummy.EnsureAll();
            Blood.AllocMark(16);
            FlightPaths.Tick();   // 1.2.5
            Blood.AllocMark(17);
            TestRoom.Tick();
            Blood.AllocMark(15);

            // fell out or was put back into the hideout by the game
            Vector3 pos = hp.Position;
            if (pos.y < TestRoom.O.y - 4f && TestRoom.In(new Vector3(pos.x, TestRoom.O.y + 1f, pos.z))) { try { hp.Teleport(Arrive, true); } catch { } }
            if (ow.FirstPersonMode && !TestRoom.In(pos))
            {
                if (outsideSince < 0f) outsideSince = Time.unscaledTime;
                else if (Time.unscaledTime - outsideSince > 2f) { Plugin.Log.LogInfo("[Blood & Gore] test range: the player is back in the hideout"); Gone(); return; }
            }
            else outsideSince = -1f;

            if (weaponAt > 0f && Time.unscaledTime >= weaponAt) { weaponAt = -1f; Weapon(true); }
            Blood.AllocMark(19);
            try { if (ow.InShootingRange && !hp.IsUpdateHideoutPlayerInventoryInProgress) ow.DecidePatrolStatus(); } catch { }
            Blood.AllocMark(18);

            Keys();

            float ac = Plugin.RangeAutoClean.Value;
            if (Plugin.RangeAutoCleanOn.Value && ac > 0f && LastHit > 0f && !Designer.Open && Time.unscaledTime - LastHit > ac) { LastHit = -1f; Clean(false); }
        }

        static bool Pressed(BepInEx.Configuration.ConfigEntry<BepInEx.Configuration.KeyboardShortcut> k, string what)
        {
            if (k == null || k.Value.MainKey == KeyCode.None || !k.Value.IsDown()) return false;
            KeyGate.Hook();
            return !KeyGate.Swallow(what);
        }

        static void Keys()
        {
            if (Designer.Open) return;
            if (Pressed(Plugin.RangeWeaponKey, "test range weapon")) Weapon(!WeaponOut);
            if (Pressed(Plugin.RangeCleanKey, "test range clean up")) Clean(true);
            if (Pressed(Plugin.RangeDummyKey, "test range new dummy")) NewDummy();
            if (Pressed(Plugin.RangeScavKey, "test range random scav")) Dummy.RandomScav();
            if (Pressed(Plugin.PathDrawKey, "test range path drawing")) FlightPaths.Toggle();
            if (Pressed(Plugin.RangeTurnLeftKey, "test range turn left")) Turn(-15f);
            if (Pressed(Plugin.RangeTurnRightKey, "test range turn right")) Turn(15f);
            if (Pressed(Plugin.RangeWallCloserKey, "test range wall closer")) MoveWall(-0.25f);
            if (Pressed(Plugin.RangeWallFurtherKey, "test range wall further")) MoveWall(0.25f);
            // 1.2.30 (user: without a weapon in hand, left click = clean up + fire the test, no need to open the window)
            if (Plugin.RangeClickFire != null && Plugin.RangeClickFire.Value && Input.GetMouseButtonDown(0) && !WeaponOut && !FlightPaths.Drawing
                && Cursor.lockState == CursorLockMode.Locked && !KeyGate.Blocked) Designer.ClickFire();
            if (Pressed(Plugin.RangeKillKey, "test range next hit kills")) { KillArmed = !KillArmed; Say(KillArmed ? "Next hit on the dummy kills" : "Dummy does not die again"); }
        }

        // ---------------- going in and out ----------------
        internal static void Press()
        {
            Wanted = true; wantedAt = Time.unscaledTime; nextTry = 0f; fpSince = -1f;
            Plugin.Log.LogInfo("[Blood & Gore] test range: asked for (main menu)");
        }

        // from the designer window while in the hideout
        internal static void GoNow()
        {
            if (!InHideout) { Say("The test range is under the hideout: use BLOOD TEST RANGE in the main menu"); return; }
            if (Active) return;
            Press();
        }

        static void Enter()
        {
            var hp = HP;
            Wanted = false; fpSince = -1f;
            try { TestRoom.Ensure(); }
            catch (Exception e) { Plugin.Log.LogError("[Blood & Gore] test range: room could not be built: " + e); return; }
            backPos = hp.Position; hasBack = true;
            try
            {
                hp.Teleport(Arrive, true);
                hp.MovementContext.Rotation = new Vector2(0f, 0f);
            }
            catch (Exception e) { Plugin.Log.LogError("[Blood & Gore] test range: could not move you there: " + e); return; }
            Active = true; outsideSince = -1f; LastHit = -1f; KillArmed = false;
            TestRoom.ClearBlood();
            Dummy.EnsureAll();
            if (Plugin.RangeWeaponOnArrive.Value) weaponAt = Time.unscaledTime + 1.2f;
            Say("Blood test range", 3f);
            Plugin.Log.LogInfo($"[Blood & Gore] test range: in (room at {TestRoom.O})");
        }

        // back to where you were in the hideout. 1.2.51: the range weapon is put away FIRST (the game's put-away is async); the move
        // back happens in LeaveTick once the hands are free, so you never stand in the hideout half in shooting-range mode.
        internal static void Leave()
        {
            if (!Active || leaving) return;
            leaving = true; leaveAt = Time.unscaledTime; weaponAt = -1f;
            Say("Putting the weapon away, then back to the hideout", 3f);
            Plugin.Log.LogInfo("[Blood & Gore] test range: leaving (weapon out " + WeaponOut + ", hands busy " + Busy() + ")");
        }

        // 1.2.52 (user: after going to the main menu without "Back to the hideout", every normal hideout visit put you in the range
        // again). The main menu only HIDES the hideout (TarkovApplication.HideHideout), it stays loaded: Active stayed true, and on the
        // way out the game saved your first-person spot (HideoutPlayerOwner._backupPlayerPosition) = the room. Next first person put
        // you back there. Now leaving first person while in the range ends the range and puts that saved spot back where you came from.
        static void LeaveByOverview(HideoutPlayerOwner ow)
        {
            overviewSince = -1f;
            try { if (ow.InShootingRange && !Busy()) Watch(ow.ExitShootingRange(), "putting the weapon away"); } catch { }
            leaving = false;
            Gone();
            bool reset = false;
            if (hasBack)
            {
                try { Traverse.Create(ow).Field("_backupPlayerPosition").SetValue(backPos); reset = true; }
                catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range: hideout spot not reset: " + e.Message); }
            }
            Plugin.Log.LogInfo($"[Blood & Gore] test range: left by the hideout overview / main menu (first person spot put back: {reset})");
        }

        static bool Busy() { try { var hp = HP; return hp != null && hp.IsUpdateHideoutPlayerInventoryInProgress; } catch { return false; } }

        static void LeaveTick(HideoutPlayer hp, HideoutPlayerOwner ow)
        {
            bool busy = hp.IsUpdateHideoutPlayerInventoryInProgress;
            // a weapon still coming out is let finish first (the game's ExitShootingRange waits for that too), then put away
            if (ow.InShootingRange && !busy) { try { Watch(ow.ExitShootingRange(), "putting the weapon away"); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range put away: " + e.Message); } }
            bool done = !ow.InShootingRange && !hp.IsUpdateHideoutPlayerInventoryInProgress;
            bool late = Time.unscaledTime - leaveAt > 30f;   // the watchdog had its chance; do not keep the player in the room forever
            if (!done && !late) return;
            leaving = false;
            Gone();
            if (hasBack) try { hp.Teleport(backPos, true); } catch { }
            Plugin.Log.LogInfo(done ? "[Blood & Gore] test range: back to the hideout"
                : $"[Blood & Gore] test range: back to the hideout WITHOUT a clean put-away (shooting range {ow.InShootingRange}, hands busy {hp.IsUpdateHideoutPlayerInventoryInProgress})");
        }

        // 1.2.51: the game's own weapon in / out (UpdateHideoutPlayerInventory / ReleaseShootingRangeInventory) sets
        // IsUpdateHideoutPlayerInventoryInProgress and clears it only from a hands-change callback. In first person the put-away
        // never fast-forwards, so one stuck hands change (seen with HandsAreNotBusy clearing it) leaves the flag on for good: the weapon
        // key says "wait", Escape queues a put-away that never runs, and the hideout cannot be left. Only while the range is in use
        // (or being left): after 6 s busy fast-forward the hands operations, after 20 s clear the flag ourselves (the first weapon out
        // can load bundles for some seconds; that is why the waits are long).
        static void BusyWatch(HideoutPlayer hp, HideoutPlayerOwner ow)
        {
            bool ours = Active || leaving;   // the hideout's own shooting range is left to the game
            bool busy = false; try { busy = hp.IsUpdateHideoutPlayerInventoryInProgress; } catch { }
            if (!ours || !busy) { busySince = -1f; busyStep = 0; return; }
            if (busySince < 0f) { busySince = Time.unscaledTime; return; }
            float t = Time.unscaledTime - busySince;
            if (busyStep == 0 && t > 6f)
            {
                busyStep = 1;
                try { hp.FastForwardCurrentOperations(); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range fast forward: " + e.Message); }
                Plugin.Log.LogInfo($"[Blood & Gore] test range: weapon in / out stuck 6 s (hands {hp.HandsController?.GetType().Name}, shooting range {ow.InShootingRange}): hands operations fast-forwarded");
            }
            else if (busyStep == 1 && t > 20f)
            {
                busyStep = 2;
                try { hp.IsUpdateHideoutPlayerInventoryInProgress = false; } catch { }
                Plugin.Log.LogWarning($"[Blood & Gore] test range: weapon in / out still stuck after 20 s (hands {hp.HandsController?.GetType().Name}, shooting range {ow.InShootingRange}): busy flag cleared");
                Say("The weapon change was stuck: freed (press the weapon key or Escape again if needed)", 5f);
            }
        }

        static void Gone()
        {
            Active = false; weaponAt = -1f; KillArmed = false; LastHit = -1f;
            try { TestRoom.ClearBlood(); } catch { }
            try { Dummy.Remove(); } catch { }
            try { PlantedTest.Clear(); } catch { }   // 1.2.56
        }

        // the hideout is closing: our dummy is not the game's, so it is taken away here
        internal static void SessionEndPre()
        {
            try { Dummy.Remove(); } catch { }
            try { PlantedTest.Clear(); } catch { }   // 1.2.56
            Active = false; Wanted = false; owner = null; hasBack = false; leaving = false; busySince = -1f; busyStep = 0;
        }

        // ---------------- actions ----------------
        internal static void Weapon(bool on)
        {
            var ow = Owner; var hp = HP;
            if (ow == null || hp == null) return;
            try
            {
                if (leaving) return;
                if (hp.IsUpdateHideoutPlayerInventoryInProgress) { Say("Wait: the weapon is still coming / going"); return; }
                if (on && !ow.InShootingRange) { ow.EnterShootingRange(); Say("Weapon out (a copy of your gear: ammo is not used up)"); }
                else if (!on && ow.InShootingRange) { Watch(ow.ExitShootingRange(), "putting the weapon away"); Say("Weapon away: change gear in the inventory, then take it out again"); }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range weapon: " + e.Message); }
        }

        static void Watch(Task t, string what)
        {
            if (t == null) return;
            t.ContinueWith(x => { if (x.IsFaulted) Plugin.Log.LogWarning($"[Blood & Gore] test range {what}: {x.Exception?.GetBaseException().Message}"); });
        }

        internal static void Clean(bool byHand)
        {
            int n = TestRoom.ClearBlood();
            bool fresh = false;
            for (int i = 0; i < 2; i++) if (Dummy.Ps[i] != null && Dummy.DirtyA[i]) { Dummy.RemoveAt(i); fresh = true; }
            Dummy.EnsureAll();
            KillArmed = false; LastHit = -1f;
            Say(byHand ? $"Cleaned up ({n} marks and pieces){(fresh ? ", fresh dummy" : "")}" : "The room cleaned itself");
        }

        internal static void NewDummy()
        {
            try { Dummy.Remove(); } catch { }
            Dummy.EnsureAll();
        }

        // 1.2.17: weapon stays up in any direction in the range (only while the range weapon is out)
        internal static bool PatrolPre(EFT.HideoutPlayerOwner __instance)
        {
            if (!Active) return true;
            try
            {
                if (!__instance.InShootingRange) return true;
                var hp = __instance.HideoutPlayer;
                if (hp != null && hp.IsInPatrol && !hp.IsUpdateHideoutPlayerInventoryInProgress) hp.SetPatrol(false);
                return false;
            }
            catch { return true; }
        }

        internal static void Hit() { LastHit = Time.unscaledTime; Did("a hit on a dummy"); }

        // 1.2.16: the user had freezes in the range: every frame over 50 ms is written down with what happened just before it
        static string lastWhat = "nothing yet"; static float lastWhatAt; static int hitches;
        internal static void Did(string what) { lastWhat = what; lastWhatAt = Time.unscaledTime; }
        static void HitchCheck()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt < 0.05f || hitches >= 40) return;
            hitches++;
            Plugin.Log.LogInfo($"[Blood & Gore] test range hitch: {dt * 1000f:0} ms frame; last thing: {lastWhat} {Time.unscaledTime - lastWhatAt:0.00} s before; designer open {Designer.Open}{(hitches == 40 ? " (no more hitch lines this session)" : "")}");
        }

        // 1.2.4: the dummies turned in 15 degree steps (wraps round)
        internal static void Turn(float by)
        {
            float t = Mathf.Repeat(Plugin.RangeDummyTurn.Value + by + 180f, 360f) - 180f;
            Plugin.RangeDummyTurn.Value = Mathf.Round(t / 15f) * 15f;
            Say($"Dummies turned {Plugin.RangeDummyTurn.Value:0} degrees", 2f);
        }

        // 1.2.2: 0 = no movable wall; steps of 25 cm, 0.25 .. 6 m
        internal static void MoveWall(float by)
        {
            float d = Plugin.RangeWallDist.Value;
            d = d <= 0.05f ? (by > 0f ? 0.25f : 0f) : Mathf.Round((d + by) * 4f) / 4f;
            Plugin.RangeWallDist.Value = Mathf.Clamp(d, 0f, 6f);
        }

        // ---------------- on screen while walking (the window closed) ----------------
        static GUIStyle box, small;
        internal static void OnGUI()
        {
            if (!Active || Designer.Open) return;
            FlightPaths.OnGUI();
            if (Event.current.type != EventType.Repaint) return;   // 1.2.25: labels only (they were built for every GUI event)
            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = 13, richText = true, padding = new RectOffset(10, 10, 6, 6) };
                box.normal.textColor = new Color(0.92f, 0.92f, 0.9f);
                small = new GUIStyle(box) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
            }
            if (Time.unscaledTime >= nextText || hudText == null) { nextText = Time.unscaledTime + 0.25f; hudText = HudText(); }   // 1.2.25: the text 4 times a second (was every event)
            // 1.3.0.5 (user: Shift+F11 was cut off): box sized to its text, wraps instead of cutting
            if (hudSize.x <= 0f || hudFor != hudText)
            {
                hudFor = hudText;
                box.wordWrap = false; var sz = box.CalcSize(new GUIContent(hudText));
                float w = Mathf.Min(sz.x + 4f, Mathf.Max(400f, Screen.width - 320f));
                box.wordWrap = true; hudSize = new Vector2(w, box.CalcHeight(new GUIContent(hudText), w));
            }
            box.wordWrap = true;
            GUI.Label(new Rect(12, 12, hudSize.x, hudSize.y), hudText, box);
            DrawLegend(new Rect(Screen.width - 292, 12, 280, 0), true);
            if (Time.unscaledTime < noteUntil && Note.Length > 0)
                GUI.Label(new Rect(Screen.width / 2f - 300f, Screen.height * 0.18f, 600, 34), Note, small);
            DrawHint();
        }

        // 1.3.0.20 (user: a larger text showing how to open the editor in the test range, the right mouse button to open/close it):
        // a big line at the bottom of the screen; switch: "Test range: big hit designer hint"
        static GUIStyle hint, hintKey;
        static void DrawHint()
        {
            if (Plugin.RangeHint != null && !Plugin.RangeHint.Value) return;
            if (hint == null)
            {
                hint = new GUIStyle(GUI.skin.box) { fontSize = 24, alignment = TextAnchor.MiddleCenter, richText = true, wordWrap = false, padding = new RectOffset(22, 22, 10, 10) };
                hint.normal.textColor = new Color(0.95f, 0.95f, 0.92f);
            }
            var k = Plugin.HitDesignerKey;
            string key = k == null || k.Value.MainKey == KeyCode.None ? null : k.Value.ToString();
            bool rc = Plugin.RangeRightClick != null && Plugin.RangeRightClick.Value;
            string txt;
            if (rc && !WeaponOut) txt = $"<color=#ff9a6b><b>RIGHT CLICK</b></color>  opens / closes the hit designer{(key != null ? $"   <size=18>(or {key})</size>" : "")}";
            else if (rc) txt = key != null ? $"<color=#ff9a6b><b>{key}</b></color>  opens the hit designer   <size=18>(right click works with the weapon away)</size>" : "Put the weapon away, then <color=#ff9a6b><b>RIGHT CLICK</b></color> opens the hit designer";
            else if (key != null) txt = $"<color=#ff9a6b><b>{key}</b></color>  opens / closes the hit designer";
            else return;
            var c = new GUIContent(txt);
            var sz = hint.CalcSize(c);
            float w = Mathf.Min(sz.x, Screen.width - 40f);
            var bg = GUI.backgroundColor; GUI.backgroundColor = new Color(0f, 0f, 0f, 0.85f);
            GUI.Label(new Rect((Screen.width - w) / 2f, Screen.height - sz.y - Screen.height * 0.06f, w, sz.y), c, hint);
            GUI.backgroundColor = bg;
        }
        static string hudText, hudFor; static float nextText; static Vector2 hudSize;
        static string HudText()
        {
            string K(BepInEx.Configuration.ConfigEntry<BepInEx.Configuration.KeyboardShortcut> k) => k == null || k.Value.MainKey == KeyCode.None ? "-" : k.Value.ToString();
            string D(int i) => Dummy.Ps[i] == null ? Dummy.States[i] : !Dummy.AliveAt(i) ? "down" : Dummy.Mortal(i) ? "<color=#ffb347>dies from hits</color>" : KillArmed ? "<color=#ff6b6b>next hit kills</color>" : "does not die";
            string ds = Dummy.Count > 1 ? $"left (plain): {D(0)}   right (lines): {D(1)}" : $"dummy: {D(0)}";
            int floor = 0, wall = 0; foreach (var kv in TestRoom.Count) { floor += kv.Value[0]; wall += kv.Value[1]; }
            string clean = Plugin.RangeAutoCleanOn.Value && Plugin.RangeAutoClean.Value > 0f && LastHit > 0f ? $"  ·  cleans itself in {Mathf.Max(0f, Plugin.RangeAutoClean.Value - (Time.unscaledTime - LastHit)):0}s" : "";
            string txt = $"<b>BLOOD TEST RANGE</b>   {ds}   ·   {floor + wall} marks{clean}\n" +
                         $"{K(Plugin.HitDesignerKey)}{(Plugin.RangeRightClick.Value && !WeaponOut ? " / right click" : "")} designer   {K(Plugin.RangeWeaponKey)} weapon {(WeaponOut ? "away" : "out")}   {K(Plugin.RangeCleanKey)} clean up   {K(Plugin.RangeDummyKey)} new dummy   {K(Plugin.RangeScavKey)} other scav   {K(Plugin.RangeKillKey)} next hit kills\n{K(Plugin.PathDrawKey)} draw paths   {K(Plugin.RangeTurnLeftKey)}/{K(Plugin.RangeTurnRightKey)} turn ({Plugin.RangeDummyTurn.Value:0}°)   {K(Plugin.RangeWallCloserKey)}/{K(Plugin.RangeWallFurtherKey)} wall closer/further ({(TestRoom.WallDist > 0.05f ? $"{TestRoom.WallDist:0.00} m" : "off")})";
            return txt;
        }

        // what the line colours mean (1.2.1), with counts; also used by the designer window
        static GUIStyle legHead, legSt;
        internal static void DrawLegend(Rect at, bool onlyLines)
        {
            var leg = TestRoom.Legend(onlyLines);
            if (leg.Count == 0) return;
            float h = 26 + leg.Count * 18;
            GUI.Box(new Rect(at.x, at.y, at.width, h), "");
            if (legHead == null) { legHead = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 12 }; legSt = new GUIStyle(GUI.skin.label) { fontSize = 12 }; }   // 1.2.25: made once (were 2 new styles per call)
            GUI.Label(new Rect(at.x + 8, at.y + 4, at.width - 16, 18), TestRoom.BySource ? "<b>Lines: where the drop came from</b>" : "<b>Lines: what the drop leaves</b>", legHead);
            var st = legSt;
            for (int i = 0; i < leg.Count; i++)
            {
                var e = leg[i]; float y = at.y + 22 + i * 18;
                bool hid = TestRoom.Hidden.Contains(e.key);   // 1.2.30
                var c0 = GUI.color; GUI.color = hid ? new Color(e.col.r, e.col.g, e.col.b, 0.3f) : e.col; GUI.Label(new Rect(at.x + 8, y, 16, 18), "■", st); GUI.color = c0;
                GUI.Label(new Rect(at.x + 24, y, at.width - 32, 18), $"{e.key}   {e.n}{(e.missed > 0 ? $" ({e.missed} did not land)" : "")}{(hid ? "  (lines hidden)" : "")}", st);
            }
        }

        // ---------------- main menu button ----------------
        internal static void MenuAwakePost(MenuScreen __instance)
        {
            try
            {
                if (Plugin.RangeMenuButton == null || !Plugin.RangeMenuButton.Value) return;
                var hb = __instance._hideoutButton;
                if (hb == null) return;
                var go = UnityEngine.Object.Instantiate(hb.gameObject, hb.transform.parent);
                go.name = "Blood & Gore test range button";
                go.transform.SetSiblingIndex(hb.transform.GetSiblingIndex() + 1);
                // 1.2.5: not in the menu's layout (it lay on top of HIDEOUT): placed left of it by Mirror every frame
                var le = go.GetComponent<UnityEngine.UI.LayoutElement>() ?? go.AddComponent<UnityEngine.UI.LayoutElement>();
                le.ignoreLayout = true;
                var b = go.GetComponent<DefaultUIButton>();
                int fs = 0;
                try
                {
                    var hl = AccessTools.Field(typeof(DefaultUIButton), "_headerLabel")?.GetValue(b);
                    var fp = hl?.GetType().GetProperty("fontSize", BindingFlags.Public | BindingFlags.Instance);
                    if (fp != null) fs = Mathf.RoundToInt(Convert.ToSingle(fp.GetValue(hl)));
                }
                catch { }
                b.SetRawText("BLOOD TEST RANGE", fs > 0 ? fs : 26);
                var menu = __instance;
                b.OnClick.AddListener(() => { Press(); menu.Click(EMenuType.Hideout); });
                hb.gameObject.AddComponent<Mirror>().Target = go;
                go.SetActive(hb.gameObject.activeSelf);
                Plugin.Log.LogInfo("[Blood & Gore] test range button added to the main menu");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range menu button: " + e.Message); }
        }

        // on the game's hideout button: our button is shown exactly when it is
        internal sealed class Mirror : MonoBehaviour
        {
            internal GameObject Target;
            void OnEnable() { if (Target != null) Target.SetActive(Plugin.RangeMenuButton.Value); }
            void LateUpdate()
            {
                if (Target == null || !Target.activeSelf) return;
                var hr = transform as RectTransform; var tr = Target.transform as RectTransform;
                if (hr == null || tr == null) return;
                tr.anchorMin = hr.anchorMin; tr.anchorMax = hr.anchorMax; tr.pivot = hr.pivot;
                tr.sizeDelta = hr.sizeDelta; tr.localScale = hr.localScale;
                float w = hr.rect.width > 1f ? hr.rect.width : 200f;
                tr.anchoredPosition = hr.anchoredPosition - new Vector2(w + 14f, 0f);
            }
            void OnDisable() { if (Target != null) Target.SetActive(false); }
        }
    }
}
