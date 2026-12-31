using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static partial class Designer
    {
        static readonly Color cOwn = new Color(0.40f, 0.24f, 0.68f), cOwnHi = new Color(0.72f, 0.57f, 1f);
        const string Orange = "#f2b047", Violet = "#c9a6ff", Grey = "#ada69c";

        static string calEdit;
        static string CurCal => calEdit ?? sBullet ?? scene?.Cal ?? "Caliber545x39";
        static int LoadOf(string cal) => cal != null && loadFor.TryGetValue(cal, out var l) ? l : -1;
        static string CalSay(string cal) { string s = Dummy.Pretty(cal); return s.Length > 0 && char.IsDigit(s[s.Length - 1]) && s.IndexOf('x') > 0 ? s + " mm" : s; }
        static string AmmoSay(string cal)
        {
            Dummy.LoadRounds(); if (Dummy.Rounds.Count == 0) return "";
            var a = Dummy.Load(Dummy.IndexOf(cal), LoadOf(cal)); return a == null ? "" : Guns.Short(a._id.ToString(), a.ShortName ?? a.Name);
        }
        static void StepLoad(string cal, int by)
        {
            Dummy.LoadRounds(); if (Dummy.Rounds.Count == 0) return; var r = Dummy.Rounds[Dummy.IndexOf(cal)]; int n = r.Loads.Count; if (n == 0) return;
            int cur = LoadOf(cal) < 0 ? r.Default : LoadOf(cal); loadFor[cal] = ((cur + by) % n + n) % n;
        }
        static readonly Dictionary<string, string> known = new Dictionary<string, string>
        {
            { "Caliber9x18PM", "PM Makarov, PP-91 Kedr" }, { "Caliber9x18PMM", "PM Makarov, PP-91 Kedr" }, { "Caliber9x19PARA", "Glock 17, MP5, MPX, Vector 9x19" }, { "Caliber762x25TT", "TT pistol, PPSh-41" }, { "Caliber9x21", "SR-1MP Gyurza, SR-2M Veresk" },
            { "Caliber9x33R", "Rhino revolver .357" }, { "Caliber1143x23ACP", "M1911A1, UMP 45, Vector .45" }, { "Caliber46x30", "MP7A1, MP7A2" }, { "Caliber57x28", "P90, Five-seveN" }, { "Caliber127x33", "Desert Eagle .50" },
            { "Caliber545x39", "AK-74M, AKS-74U, RPK-16" }, { "Caliber556x45NATO", "M4A1, HK 416A5, SCAR-L" }, { "Caliber762x39", "AKM, SKS, RPD" }, { "Caliber762x35", "SIG MCX .300, M4 in .300" }, { "Caliber762x51", "M1A, SR-25, SCAR-H, M700" }, { "Caliber762x54R", "Mosin, SVDS, PKM" },
            { "Caliber9x39", "AS VAL, VSS Vintorez" }, { "Caliber366TKM", "VPO-209, VPO-215" }, { "Caliber68x51", "SIG MCX Spear" }, { "Caliber127x55", "ASh-12, RSh-12" }, { "Caliber86x70", "AXMC, Mk-18 Mjolnir" },
            { "Caliber12g", "MP-133, MP-153, M870, Saiga-12" }, { "Caliber20g", "TOZ-106" }, { "Caliber23x75", "KS-23M" },
        };
        static string GunSay(string cal)
        {
            string c = CalMods.ShellOf(cal) ?? cal; if (known.TryGetValue(c, out var k)) return k;
            var l = Guns.Of(c); return l.Count == 0 ? "no gun in the game's list" : string.Join(", ", l.Take(3)) + (l.Count > 3 ? " ..." : "");
        }
        static char KindOf(string cal)
        {
            string c = CalMods.ShellOf(cal) ?? cal;
            if (c == "Caliber12g" || c == "Caliber20g" || c == "Caliber23x75" || c.EndsWith("g")) return 'G';
            if (c.StartsWith("Caliber9x18") || c == "Caliber9x19PARA" || c == "Caliber762x25TT" || c == "Caliber9x21" || c == "Caliber9x33R" || c == "Caliber1143x23ACP" || c == "Caliber46x30" || c == "Caliber57x28" || c == "Caliber127x33") return 'P';
            if (c.StartsWith("Caliber127") || c.StartsWith("Caliber86") || c.StartsWith("Caliber93") || c.StartsWith("Caliber145")) return 'H';
            return 'R';
        }

        static readonly HashSet<string> solidCal = new HashSet<string> { "Solid voxel body: exit hole size", "Solid voxel body: clean hole through, chance", "Solid voxel body: clean hole through, width", "Solid voxel body: small caliber wound size", "Solid voxel body: small caliber power", "Solid voxel body: belly hits until the guts spill", "Shot hole size (m)" };
        static bool CalKey(ConfigEntryBase e) { Map(); return e != null && (CalOk(e) || solidCal.Contains(e.Definition.Key)) && CalOwn.Knows(e); }
        static bool CalPage(string id) => id != "old" && id != "expert" && id != "room" && id != "online" && id != "speed" && id != "power";
        static bool CalRow(Row_ o) => CalPage(o.Page) && CalKey(o.E);
        static object Now_(ConfigEntryBase e) => peekE == e ? peekOld : calEdit != null ? CalOwn.Value(calEdit, e) : e.BoxedValue;
        static object Base_(ConfigEntryBase e) => calEdit != null ? e.BoxedValue : e.DefaultValue;
        static bool Alike(object a, object b) => a is float f && b is float g ? Mathf.Abs(f - g) <= 1e-5f : Equals(a, b);
        static bool Mark(Row_ o) => calEdit != null ? CalRow(o) && CalOwn.Has(calEdit, o.E) : peekE == o.E ? !Alike(peekOld, o.E.DefaultValue) : Changed(o.E);
        static void Write_(ConfigEntryBase e, object v)
        {
            if (calEdit == null) { Set(e, v); return; }
            PeekOff(); if (!CalKey(e)) return;
            if (Alike(v, e.BoxedValue)) { if (CalOwn.Has(calEdit, e)) CalOwn.Clear(calEdit, e); if (!Alike(CalOwn.Value(calEdit, e), v)) CalOwn.Set(calEdit, e, v); }
            else CalOwn.Set(calEdit, e, v);
        }
        static void Back_(ConfigEntryBase e) { if (calEdit == null) Set(e, e.DefaultValue); else { PeekOff(); CalOwn.Clear(calEdit, e); } }
        static void Try_(ConfigEntryBase e, object v) { if (calEdit != null) CalOwn.Lend(calEdit, e, v); else Temp(e, v); }
        static void Untry_(ConfigEntryBase e, object old) { if (calEdit != null) CalOwn.LendBack(); else Temp(e, old); }
        static void InCal(Action a) { if (calEdit == null) { a(); return; } CalMods.Enter(calEdit); try { a(); } finally { CalMods.Done(); } }

        static char askMode;
        static void StartCal(string cal)
        {
            EndCompare(); StopPeek(); calEdit = cal; picker = 0; drawer = ""; onlyChanged = false; mScroll = Vector2.zero; askMode = '\0'; wantAt = Time.unscaledTime;
            say = "Now only for " + CalSay(cal); sayUntil = Time.unscaledTime + 4f;
        }
        static void FinishCal(bool tell = true)
        {
            askMode = '\0'; if (calEdit == null) return; EndCompare(); StopPeek(); string c = calEdit; calEdit = null; onlyChanged = false; picker = 0; if (scene != null && Open) wantAt = Time.unscaledTime;
            if (tell) { say = CalSay(c) + " finished. Changing all bullets again."; sayUntil = Time.unscaledTime + 5f; }
        }

        static bool onlyChanged;
        static float ScopeBar(float x, float y, float w, bool can, int changes, bool show = true)
        {
            float h = 0f;
            if (calEdit != null)
            {
                var b = new Rect(x, y, w, 64); Box_(b, cOwn); float tw = w - 262;
                GUI.Label(new Rect(x + 14, y + 6, tw, 28), "ONLY EDITING  " + CalSay(calEdit), gMid); GUI.Label(new Rect(x + 14, y + 35, tw, 22), "<color=#e6dcf7>" + GunSay(calEdit) + "</color>", gTinyL);
                if (Btn(new Rect(b.xMax - 246, y + 10, 126, 44), "Change caliber")) OpenPicker(2);
                var f = new Rect(b.xMax - 112, y + 10, 104, 44); Box_(f, Over(f) ? Color.white : cText); GUI.Label(f, "<color=#1a1512><b>Finished</b></color>", gCentre); if (Click(f)) { FinishCal(); return 70f; }
                h = 72f;
            }
            string what = calEdit != null ? "own value" : "change", t = onlyChanged ? "Show everything" : changes == 0 ? calEdit != null ? "No own values on this page yet" : "No changes here" : $"Show {changes} {what}{(changes == 1 ? "" : "s")}";
            Rect cb; if (calEdit != null) { cb = new Rect(x, y + h, w, 34); h += 40f; }
            else
            {
                Box_(new Rect(x, y, w, 44), cRow); GUI.Label(new Rect(x + 14, y, 170, 44), "Editing <b>all bullets</b>", gMidPlain); h = 50f;
                if (can && Btn(new Rect(x + w - 172, y + 3, 168, 38), "Set per caliber...")) OpenPicker(2); cb = new Rect(x + w - 172 - 168, y + 3, 160, 38);
            }
            if (show) { bool ke = GUI.enabled; var kc = GUI.color; if (changes == 0 && !onlyChanged) { GUI.enabled = false; GUI.color = new Color(1f, 1f, 1f, 0.5f); } if (Btn(cb, t, onlyChanged)) { onlyChanged = !onlyChanged; mScroll = Vector2.zero; } GUI.enabled = ke; GUI.color = kc; }
            return h;
        }

        static int picker;
        static string pickInfo, pickFind = "", askRemove; static char pickKind = 'A'; static Vector2 pScroll, aScroll;
        static void OpenPicker(int what, string info = null) { EndCompare(); StopPeek(); picker = what; pickInfo = info; pickFind = ""; pickKind = 'A'; askRemove = null; pScroll = aScroll = Vector2.zero; GUI.FocusControl(null); }
        static void Take(string cal) { if (picker == 2) StartCal(cal); else { sBullet = cal; picker = 0; wantAt = Time.unscaledTime; } }
        static void Picker(Rect r)
        {
            Dummy.LoadRounds(); bool edit = picker == 2; if (edit) Box_(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), cOwn); Box_(r, cPanel); float x = r.x + 16, w = r.width - 32, y = r.y + 12;
            if (pickInfo != null) { Ammo_(r, pickInfo); return; }
            GUI.Label(new Rect(x, y, w - 120, 36), edit ? "Which caliber do you want to change?" : "Which bullet do you want to fire?", gBigS); if (Btn(new Rect(x + w - 108, y, 108, 40), "Cancel")) { picker = 0; return; }
            y += 46; GUI.Label(new Rect(x, y, w, 22), edit ? "Its settings are kept apart. All other calibers stay as they are." : "Only for the test. This changes no setting.", gSmall); y += 30;
            GUI.SetNextControlName("pfind"); pickFind = GUI.TextField(new Rect(x, y, w, 40), pickFind, 30, gField); if (pickFind.Length == 0 && GUI.GetNameOfFocusedControl() != "pfind") GUI.Label(new Rect(x + 12, y, w - 20, 40), "<color=#9c958c>Find a caliber, gun or ammo, for example: AK-74</color>", gMidPlain); y += 48;
            int mine = CalOwn.Calibres().Count(); var kinds = new List<(char k, string t)> { ('A', "All"), ('P', "Pistol"), ('R', "Rifle"), ('H', "Heavy"), ('G', "Shotgun") }; if (edit) kinds.Add(('M', $"My changes ({mine})"));
            float bw = (w - (kinds.Count - 1) * 6f - (edit ? 60f : 0f)) / kinds.Count, bx = x; foreach (var k in kinds) { float one = bw + (k.k == 'M' ? 60f : 0f); if (Btn(new Rect(bx, y, one, 40), k.t, pickKind == k.k)) { pickKind = k.k; pScroll = Vector2.zero; } bx += one + 6; }
            y += 50; string q = pickFind.Trim().ToLowerInvariant().Replace(" ", ""); var list = new List<string>();
            foreach (var d in Dummy.Rounds) if (RealCal(d.Cal) && (pickKind == 'A' || pickKind == 'M' && CalOwn.HasOwn(d.Cal) || pickKind == KindOf(d.Cal)) && (q.Length == 0 || Match(d.Cal, q))) list.Add(d.Cal);
            const float rh = 70f; var view = new Rect(r.x + 8, y, r.width - 16, r.yMax - y - 10); float iw = view.width - (list.Count * rh > view.height ? 20 : 4);
            pScroll = GUI.BeginScrollView(view, pScroll, new Rect(0, 0, iw, list.Count * rh + 6)); clip = new Rect(0, pScroll.y, view.width, view.height);
            try
            {
                if (list.Count == 0) GUI.Label(new Rect(12, 10, iw - 20, 60), pickKind == 'M' ? "No caliber has settings of its own yet." : "Nothing found.", gText);
                float yy = 0f;
                foreach (var c in list)
                {
                    var b = new Rect(4, yy, iw - 8, rh - 6); yy += rh; if (!clip.Overlaps(b)) continue;
                    bool on = edit ? c == calEdit : c == CurCal; int own = CalOwn.Count(c); Box_(b, Over(b) ? cLine : on ? cRowOn : cRow); if (on) Box_(new Rect(b.x, b.y, 6, b.height), edit ? cOwnHi : cBlood);
                    GUI.Label(new Rect(b.x + 16, b.y + 6, b.width - 170, 28), CalSay(c) + (own > 0 ? $"   <size=14><color={Violet}>{own} own setting{(own == 1 ? "" : "s")}</color></size>" : ""), gBold); GUI.Label(new Rect(b.x + 16, b.y + 34, b.width - 170, 24), "<color=" + Grey + ">" + GunSay(c) + "</color>", gMidPlain);
                    var ib = new Rect(b.xMax - 138, b.y + 11, 128, 42);
                    if (pickKind == 'M')
                    {
                        if (askRemove == c) { if (Btn(ib, "Yes, remove", strong: true)) { int n = own; CalOwn.ResetCalibre(c); askRemove = null; say = $"{n} own settings of {CalSay(c)} removed (Undo brings them back)"; sayUntil = Time.unscaledTime + 6f; wantAt = Time.unscaledTime; } }
                        else if (Btn(ib, "Remove...")) askRemove = c;
                    }
                    else if (Btn(ib, "Ammo & guns")) { pickInfo = c; aScroll = Vector2.zero; }
                    if (Click(b)) { Take(c); break; }
                }
            }
            finally { GUI.EndScrollView(); clip = new Rect(-1e5f, -1e5f, 2e5f, 2e5f); }
        }
        static bool Match(string cal, string q)
        {
            bool H(string s) => s != null && s.ToLowerInvariant().Replace(" ", "").Contains(q);
            if (H(cal) || H(CalSay(cal)) || H(GunSay(cal))) return true; foreach (var g in Guns.Of(CalMods.ShellOf(cal) ?? cal)) if (H(g)) return true;
            foreach (var a in Dummy.Rounds[Dummy.IndexOf(cal)].Loads) if (H(Guns.Short(a._id.ToString(), a.ShortName ?? a.Name))) return true; return false;
        }
        static string Grade(float v, float a, float b, float c) => v < a ? "Low" : v < b ? "Medium" : v < c ? "High" : "Very high";
        static GUIStyle gBigS_; static GUIStyle gBigS { get { if (gBigS_ == null) gBigS_ = new GUIStyle(gBig) { fontSize = 23 }; return gBigS_; } }
        static void Ammo_(Rect r, string cal)
        {
            float x = r.x + 16, w = r.width - 32, y = r.y + 12; bool locked = calEdit != null && picker == 1, edit = picker == 2;
            GUI.Label(new Rect(x, y, w - 250, 36), CalSay(cal), gBigS);
            if (Btn(new Rect(x + w - 238, y, 104, 40), locked ? "Done" : "Back")) { if (locked) picker = 0; pickInfo = null; return; }
            if (!locked && Btn(new Rect(x + w - 126, y, 126, 40), edit ? "Edit this one" : "Use this one", strong: true)) { pickInfo = null; Take(cal); return; }
            y += 50; GUI.Label(new Rect(x, y, w, 22), "GUNS THAT FIRE IT", gHead); y += 24;
            var guns = Guns.Of(CalMods.ShellOf(cal) ?? cal); string g = guns.Count > 0 ? string.Join(", ", guns) : GunSay(cal); float gh = Mathf.Min(150f, gText.CalcHeight(new GUIContent(g), w)); GUI.BeginGroup(new Rect(x, y, w, gh)); GUI.Label(new Rect(0, 0, w, gh + 40), g, gText); GUI.EndGroup(); y += gh + 16;
            var rd = Dummy.Rounds[Dummy.IndexOf(cal)]; int cur = LoadOf(cal) < 0 ? rd.Default : LoadOf(cal);
            GUI.Label(new Rect(x, y, w, 22), "AMMO: PICK THE ONE TO TEST WITH", gHead); y += 26; const float rh = 58f; var view = new Rect(r.x + 8, y, r.width - 16, r.yMax - y - 10); float iw = view.width - (rd.Loads.Count * rh > view.height ? 20 : 4);
            aScroll = GUI.BeginScrollView(view, aScroll, new Rect(0, 0, iw, rd.Loads.Count * rh + 6)); clip = new Rect(0, aScroll.y, view.width, view.height);
            try
            {
                for (int i = 0; i < rd.Loads.Count; i++)
                {
                    var b = new Rect(4, i * rh, iw - 8, rh - 6); if (!clip.Overlaps(b)) continue; var a = rd.Loads[i]; int n = Mathf.Max(1, a.ProjectileCount); float dmg = a.Damage * n;
                    Box_(b, i == cur ? cBlood : Over(b) ? cLine : cRow); GUI.Label(new Rect(b.x + 14, b.y, b.width * 0.42f, b.height), "<b>" + Guns.Short(a._id.ToString(), a.ShortName ?? a.Name) + "</b>", gMidPlain);
                    GUI.Label(new Rect(b.x + b.width * 0.42f, b.y, b.width * 0.58f - 14, b.height), $"Damage <b>{Grade(dmg, 45f, 65f, 100f)}</b> ({a.Damage:0}{(n > 1 ? " x " + n : "")})\nPenetration <b>{Grade(a.PenetrationPower, 20f, 35f, 50f)}</b> ({a.PenetrationPower:0})", gRightS);
                    if (Click(b)) { loadFor[cal] = i; if (picker == 1 && calEdit == null) sBullet = cal; if (!edit) wantAt = Time.unscaledTime; }
                }
            }
            finally { GUI.EndScrollView(); clip = new Rect(-1e5f, -1e5f, 2e5f, 2e5f); }
        }

        static string drawer = "";
        static bool same, shootNow;
        static int life;
        static int shotPart = -1;
        static readonly string[] lifeNames = { "Automatic", "Cannot die", "Can die", "Every shot kills" };
        static bool PartFree(Scene s) => s != null && s.Body && s.Id != "limb_off" && s.Id != "blast";
        static EBodyPartColliderType PartOf(Scene s)
        {
            if (!PartFree(s) || shotPart < 0) return s.Part; if (shotPart == Picked) return hasPick ? pickPart : s.Part; return parts[Mathf.Clamp(shotPart, 0, parts.Length - 1)];
        }
        static bool Kills(Scene s) => life == 3 || s.Kill && life != 2;
        internal static bool RealHits(int i) => Simple || HandOn ? life == 2 : Dummy.Mortal(i);
        static void SetPart(int p) { shotPart = p; partIx = p == Picked ? Picked : 2; picking = false; if (p != Picked) SideCam(); wantAt = Time.unscaledTime; }
        static void SetSide(float side, float above) { if (shotPart == Picked) { shotPart = -1; partIx = 2; } Set(Plugin.ShotSide, side); Set(Plugin.ShotAbove, above); SideCam(); wantAt = Time.unscaledTime; }
        static void SideCam()
        {
            if (scene == null || !scene.Split) return; float s = Plugin.ShotSide.Value, a = Plugin.ShotAbove.Value;
            cYaw = scene.Yaw + s; cPitch = Mathf.Clamp(scene.Pitch + a, -10f, 88f); cYaw2 = scene.Yaw2 + s; cPitch2 = Mathf.Clamp(scene.Pitch2 - a, -10f, 88f);
        }
        static void PickOn(int which, Rect r, Vector2 m)
        {
            const float aspect = 1280f / 800f; float half = Mathf.Max(r.height * 0.5f, r.width * 0.5f / aspect);
            var d = camR[which] * new Vector3((m.x - r.center.x) / half * camT[which], -(m.y - r.center.y) / half * camT[which], 1f); hasPick = false; PickRay(new Ray(camP[which], d.normalized));
            if (!hasPick) { say = "That is not on the dummy. Click on the body."; sayUntil = Time.unscaledTime + 4f; picking = true; return; }
            float y = which == 1 ? cYaw2 : cYaw, p = which == 1 ? cPitch2 : cPitch; if (scene.Split) { cYaw = y; cPitch = p; cYaw2 = y + 180f; cPitch2 = Mathf.Clamp(-p, -10f, 88f); }
            shotPart = Picked; wantAt = Time.unscaledTime;
        }
        static string SideSay() { float s = Mathf.Repeat(Plugin.ShotSide.Value + 180f, 360f) - 180f, a = Plugin.ShotAbove.Value; return a > 35f ? "above" : Mathf.Abs(s) < 20f ? "front" : Mathf.Abs(s) > 160f ? "behind" : s > 0f ? "left" : "right"; }
        static string PartSay() => shotPart == Picked ? "your spot" : shotPart >= 0 ? partNames[shotPart] : PartWord(PartOf(scene));
        static string PartWord(EBodyPartColliderType t) { int i = Array.IndexOf(parts, t); if (i >= 0) return partNames[i]; string n = t.ToString(); return n.Contains("Head") || n.Contains("Eye") || n.Contains("Ear") || n.Contains("Jaw") || n.Contains("Parietal") ? "Head" : n.Contains("Neck") ? "Neck" : n.Contains("Arm") || n.Contains("Hand") ? "Arm" : n.Contains("Thigh") || n.Contains("Calf") ? "Leg" : n.Contains("Pelvis") || n.Contains("Low") ? "Belly" : "Chest"; }
        static void Fresh_()
        {
            queue.Clear(); Dummy.KillNext = false; TestRoom.ClearBlood(); int t = Dummy.Target; if (Dummy.Ps[t] != null) Dummy.RemoveAt(t); wantAt = Time.unscaledTime + 0.1f;
        }

        static void Chip(Rect r, string id, string head, string val, bool can)
        {
            bool on = drawer == id, ke = GUI.enabled; var kc = GUI.color; if (!can) { GUI.enabled = false; GUI.color = new Color(1f, 1f, 1f, 0.6f); }
            if (on) Box_(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), cText); Box_(r, GUI.enabled && Over(r) ? cLine : cRowOn);
            GUI.Label(new Rect(r.x + 12, r.y + 4, r.width - 40, 20), head, gHead); GUI.Label(new Rect(r.x + 12, r.y + 23, r.width - 20, 24), "<b>" + val + "</b>", gMidPlain); GUI.Label(new Rect(r.xMax - 30, r.y + 2, 20, 24), on ? "-" : "+", gCentreB);
            if (Click(r)) { drawer = on ? "" : id; picking = false; } GUI.enabled = ke; GUI.color = kc;
        }
        static string Cut(string s, int n) => s.Length > n ? s.Substring(0, n - 1) + ".." : s;
        static void Tools(Rect r)
        {
            const float g = 8f; float w = (r.width - 4 * g) / 5f; int c = 0; float y = r.y; bool body = scene.Body;
            bool B(string t, bool on = false, bool strong = false, bool can = true)
            {
                var b = new Rect(r.x + c++ * (w + g), y, w, 46); bool ke = GUI.enabled; var kc = GUI.color; if (!can) { GUI.enabled = false; GUI.color = new Color(1f, 1f, 1f, 0.4f); }
                if (on) Box_(new Rect(b.x - 2, b.y - 2, b.width + 4, b.height + 4), cText); bool hit = Btn(b, t, false, strong); GUI.enabled = ke; GUI.color = kc; return hit;
            }
            if (body)
            {
                if (B("Shoot again", strong: true)) { EndCompare(); shootNow = true; wantAt = Time.unscaledTime; }
                if (B(same ? "Same dummy: <b>On</b>" : "Same dummy: Off", same)) { same = !same; wantAt = same ? -1f : Time.unscaledTime; say = same ? "Shots now add up. Only Shoot again fires." : "A fresh dummy for every shot"; sayUntil = Time.unscaledTime + 5f; }
                if (B("Aim yourself")) StartAim();
            }
            else
            {
                if (B("Do it again", strong: true)) { EndCompare(); wantAt = Time.unscaledTime; }
                if (B("Another example")) { sSeed++; EndCompare(); wantAt = Time.unscaledTime; }
                var o = last ?? hover; bool num = o != null && (o.E.BoxedValue is float || o.E.BoxedValue is int) && o.E.Description?.AcceptableValues != null && o.Scene == scene.Id;
                if (B(compare > 0 ? "Back to one" : "Small next to big", compare > 0, can: CanCompare && num)) { if (compare > 0) EndCompare(); else { Bounds_(o.E, out var a, out var z); Compare(o.E, a, z, o.Lo, o.Hi); } }
            }
            if (scene.Id == "pool") { if (B(growPool ? "Full size" : "Watch it grow", growPool)) { EndCompare(); growPool = !growPool; wantAt = Time.unscaledTime; } }
            else if (B(slow ? "Slow motion: <b>On</b>" : "Slow motion: Off", slow)) Slow(!slow);
            if (B(autoPreview ? "Live preview: <b>On</b>" : "Live preview: Off", autoPreview)) autoPreview = !autoPreview;
            y += 54f; c = 0; Rect N() => new Rect(r.x + c++ * (w + g), y, w, 50);
            bool blast = scene.Id == "blast"; string bul = blast ? BoomSay() : Dummy.Pretty(CurCal) + "  " + AmmoSay(CurCal);
            Chip(N(), "bullet", blast ? "GRENADE" : "BULLET", body ? Cut(bul, 21) : "not used here", body);
            Chip(N(), "shot", "SHOT", body && !blast ? PartSay() + ", " + SideSay() : "not used here", body && !blast);
            Chip(N(), "dummy", "DUMMY", body ? life == 0 ? scene.Kill || scene.Id == "limb_off" ? "Dies (this page)" : "Cannot die" : lifeNames[life] : "not used here", body);
            float wd = Plugin.RangeWallDist.Value; Chip(N(), "room", "ROOM", Cut(Plugin.RangeRoom.Value, 11) + (wd > 0.05f ? $", wall {wd:0.0#} m" : ", no wall"), true);
            Chip(N(), "view", "VIEW", scene.Split ? wide ? "Whole body" : "Close up" : showLines ? "Flight lines" : "Normal", true);
            y += 58f; HandRow(new Rect(r.x, y, r.width, 42));
        }
        static void HandRow(Rect r)
        {
            float ew = 330f, x = r.x; Box_(new Rect(r.x, r.y, r.width - ew - 8, r.height), cRow); GUI.Label(new Rect(x + 12, r.y, 196, r.height), "Left click, menu closed", gMidPlain); x += 206;
            bool t = TestClick, off = Plugin.RangeClickFire == null || !Plugin.RangeClickFire.Value; float end = r.xMax - ew - 12, bw = (end - x - 12) / 3.4f;
            void Pick(bool test) { if (off) Set(Plugin.RangeClickFire, true); Set(Plugin.RangeClickWhat, Plugin.RangeClickWhat.Description.AcceptableValues is AcceptableValueList<string> l ? l.AcceptableValues[test ? 1 : 0] : ""); }
            if (Btn(new Rect(x, r.y + 3, bw, 36), "Laser", !off && !t)) Pick(false); x += bw + 6;
            if (Btn(new Rect(x, r.y + 3, bw, 36), "Test", !off && t)) Pick(true); x += bw + 6;
            if (t && !off) { if (Btn(new Rect(x, r.y + 3, end - x, 36), Cut(events[HandIx].Name, 14) + "  >")) StepTest(1); } else GUI.Label(new Rect(x + 6, r.y, end - x - 6, r.height), off ? "does nothing" : "shoots there", gMidPlain);
            var b = new Rect(r.xMax - ew, r.y, ew, r.height); int own = CalOwn.Count(CurCal);
            if (calEdit != null) { Box_(b, cRow); GUI.Label(b, $"<color={Violet}>Editing {CalSay(calEdit)} now</color>", gCentre); return; }
            Box_(b, Over(b) ? cOwnHi : cOwn); GUI.Label(b, "<b>Edit for " + CalSay(CurCal) + "</b>" + (own > 0 ? $"  ({own} own)" : ""), gCentre);
            if (Click(b)) { string c = CurCal; bool here = page != null && page.Rows.Any(CalRow); StartCal(c); if (!here) Go("holes"); }
        }
        static string BoomSay(string s = null) => Said_(s ?? Dummy.CurBoom?.Name ?? "none").Replace("weapon_grenade_", "").Replace("weapon_", "").Replace("_", " ");

        static float Bar(Rect r, string id, string label, string val, float v, float min, float max, float step)
        {
            const float lw = 132f, vw = 74f; GUI.Label(new Rect(r.x, r.y, lw, r.height), label, gMidPlain); GUI.Label(new Rect(r.xMax - vw, r.y, vw, r.height), "<b>" + val + "</b>", gRightS);
            var a = new Rect(r.x + lw, r.y + 1, 38, r.height - 2); var z = new Rect(r.xMax - vw - 42, r.y + 1, 38, r.height - 2); if (Btn(a, "<b>-</b>")) return Mathf.Max(min, v - step); if (Btn(z, "<b>+</b>")) return Mathf.Min(max, v + step);
            var t = new Rect(a.xMax + 22, r.y, z.x - a.xMax - 44, r.height); float k = Mathf.Clamp01((v - min) / (max - min)), cy = t.center.y; id = "bar:" + id; bool mine = dragKey == id;
            Box_(new Rect(t.x - 6, cy - 7, t.width + 12, 14), cDark); Fill(new Rect(t.x, cy - 4, t.width * k, 8), cBlood); Dot(new Vector2(t.x + t.width * k, cy), mine ? 32 : 28, cText); Dot(new Vector2(t.x + t.width * k, cy), 11, cBlood);
            var ev = Event.current; if (ev.type == EventType.MouseDown && ev.button == 0 && GUI.enabled && !(presetList && !inPresets) && Over(new Rect(t.x - 17, t.y - 4, t.width + 34, t.height + 8))) { dragKey = id; mine = true; GUI.FocusControl(null); }
            if (mine && (ev.type == EventType.MouseDown || ev.type == EventType.MouseDrag)) { float nv = min + Mathf.Clamp01((ev.mousePosition.x - t.x) / t.width) * (max - min); ev.Use(); return Mathf.Clamp(Mathf.Round(nv / step) * step, min, max); }
            return v;
        }
        static bool BarSet(Rect r, ConfigEntry<float> e, string label, string val, float min, float max, float step)
        {
            float v = e.Value, n = Bar(r, e.Definition.Key, label, val, v, min, max, step); if (Mathf.Abs(n - v) < 1e-4f) return false; Set(e, n); if (scene != null) wantAt = Time.unscaledTime + 0.5f; return true;
        }
        static bool[] Row(float x, float y, float w, float h, (string t, bool on)[] b, bool[] off = null)
        {
            var hit = new bool[b.Length]; float bw = (w - 6f * (b.Length - 1)) / b.Length;
            for (int i = 0; i < b.Length; i++) { bool ke = GUI.enabled; var kc = GUI.color; if (off != null && off[i]) { GUI.enabled = false; GUI.color = new Color(1f, 1f, 1f, 0.4f); } hit[i] = Btn(new Rect(x + i * (bw + 6), y, bw, h), b[i].t, b[i].on); GUI.enabled = ke; GUI.color = kc; }
            return hit;
        }
        static void Drawer(Rect r)
        {
            Box_(r, cRow); float x = r.x + 14, w = r.width - 28, y = r.y + 8; const float h = 44f, s = 50f; string title = "", more_ = ""; float hw = (w - 24) * 0.5f;
            if (Btn(new Rect(r.xMax - 114, y, 100, 36), "Done", strong: true)) { drawer = ""; picking = false; return; }
            float top = y; y += 44;
            switch (drawer)
            {
                case "bullet" when scene.Id == "blast":
                    {
                        title = "Which grenade goes off"; int n = Dummy.Booms.Count, bi = Dummy.BoomIx; if (n == 0) break;
                        var hit = Row(x, y, w, h, new[] { ("< Previous", false), ("<b>" + BoomSay() + "</b>", false), ("Next >", false) }); int by = hit[0] ? n - 1 : hit[2] ? 1 : 0; if (by != 0) { Set(Plugin.RangeExplosive, Dummy.Booms[(bi + by) % n].Tpl); wantAt = Time.unscaledTime + 0.3f; }
                        var bb = Dummy.CurBoom; if (bb != null) GUI.Label(new Rect(x, y + s, w, 24), $"{bi + 1} of {n}.  Full damage up to {bb.Min:0.#} m, reaches {bb.Max:0.#} m.", gSmall); break;
                    }
                case "bullet":
                    {
                        title = calEdit != null ? $"Locked to {CalSay(calEdit)} while you edit it" : "Which bullet is fired"; more_ = "";
                        var a = new (string, bool)[bullets.Length + 1]; a[0] = ("Automatic", sBullet == null); var off = new bool[a.Length]; for (int i = 0; i < bullets.Length; i++) a[i + 1] = (bullets[i].name, sBullet != null && sBullet == bullets[i].cal); if (calEdit != null) for (int i = 0; i < off.Length; i++) { off[i] = true; a[i].Item2 = false; }
                        var hit = Row(x, y, w, h, a, off); for (int i = 0; i < hit.Length; i++) if (hit[i]) { sBullet = i == 0 ? null : bullets[i - 1].cal; wantAt = Time.unscaledTime; }
                        y += s; if (Btn(new Rect(x, y, 48, h), "<")) { StepLoad(CurCal, -1); wantAt = Time.unscaledTime; } Box_(new Rect(x + 54, y, hw - 108, h), cDark); GUI.Label(new Rect(x + 54, y, hw - 108, h), Dummy.Pretty(CurCal) + "  <b>" + AmmoSay(CurCal) + "</b>", gCentre); if (Btn(new Rect(x + hw - 48, y, 48, h), ">")) { StepLoad(CurCal, 1); wantAt = Time.unscaledTime; }
                        var h2 = Row(x + hw + 24, y, hw, h, new[] { ("All calibers...", false), ("Ammo & guns", false) }, new[] { calEdit != null, false }); if (h2[0]) OpenPicker(1); if (h2[1]) OpenPicker(1, CurCal);
                        GUI.Label(new Rect(x, y + s, w, 22), "Used in: " + GunSay(CurCal), gSmall); break;
                    }
                case "shot":
                    {
                        title = picking ? "Click on the body in the picture" : "Where the shot goes and where it comes from"; bool free = PartFree(scene);
                        var a = new (string, bool)[8]; a[0] = ("Automatic", shotPart < 0 && !picking); for (int i = 0; i < 6; i++) a[i + 1] = (partNames[i], shotPart == i && !picking); a[7] = (picking ? "Click now" : "My own spot", shotPart == Picked || picking);
                        var hit = Row(x, y, w, h, a, free ? null : new[] { true, true, true, true, true, true, true, true }); if (hit[0]) SetPart(-1); for (int i = 0; i < 6; i++) if (hit[i + 1]) SetPart(i); if (hit[7]) { picking = !picking; if (picking && !scene.Split) wide = false; }
                        y += s; string sd = shotPart == Picked ? "" : SideSay(); var d = Row(x, y, w, h, new[] { ("From the front", sd == "front"), ("From the left", sd == "left"), ("From the right", sd == "right"), ("From behind", sd == "behind"), ("From above", sd == "above") });
                        if (d[0]) SetSide(0, 0); if (d[1]) SetSide(90, 0); if (d[2]) SetSide(-90, 0); if (d[3]) SetSide(180, 0); if (d[4]) SetSide(0, 50);
                        y += s; BarSet(new Rect(x, y, hw, 38), Plugin.ShotDist, "Shooter stands", $"{Plugin.ShotDist.Value:0.0} m", 0.5f, 8f, 0.5f); float far = Plugin.RangeFarDist.Value; BarSet(new Rect(x + hw + 24, y, hw, 38), Plugin.RangeFarDist, "Act as if from", far < 1f ? "off" : $"{far:0} m", 0f, 1000f, 25f); break;
                    }
                case "dummy":
                    {
                        title = "The dummy"; bool dies = scene.Kill || scene.Id == "limb_off"; var hit = Row(x, y, w, h, new[] { (lifeNames[0], life == 0), (lifeNames[1], life == 1), (lifeNames[2], life == 2), (lifeNames[3], life == 3) });
                        for (int i = 0; i < 4; i++) if (hit[i]) { life = i; if (i == 1 || i == 2) { Set(Plugin.RangeLeftMortal, i == 2); Set(Plugin.RangeRightMortal, i == 2); } if (i == 1 && dies) { say = "This page shows a death, so the dummy still dies here"; sayUntil = Time.unscaledTime + 5f; } wantAt = Time.unscaledTime; }
                        y += s; var c = Row(x, y, hw, h, new[] { ("Fresh dummy", false), ("Another scav", false) }); if (c[0]) Fresh_(); if (c[1]) { Dummy.RandomScav(); wantAt = Time.unscaledTime + 1.5f; }
                        BarSet(new Rect(x + hw + 24, y + 3, hw, 38), Plugin.RangeDummyTurn, "Turned", $"{Plugin.RangeDummyTurn.Value:0} deg", -180f, 180f, 15f);
                        y += s; Clothes(new Rect(x, y, hw, 38), true); Clothes(new Rect(x + hw + 24, y, hw, 38), false); break;
                    }
                case "room":
                    {
                        title = "The room around the dummy"; var nm = RoomLook.RoomNames; var hit = Row(x, y, w, h, nm.Select(q => (q, Plugin.RangeRoom.Value == q)).ToArray());
                        for (int i = 0; i < hit.Length; i++) if (hit[i]) { Set(Plugin.RangeRoom, nm[i]); Set(Plugin.RangeWalls, "As the room"); Set(Plugin.RangeFloor, "As the room"); Set(Plugin.RangeCeiling, "As the room"); wantAt = Time.unscaledTime + 0.4f; }
                        y += s; float wd = Plugin.RangeWallDist.Value, hl = Plugin.RangeHall.Value; BarSet(new Rect(x, y, hw, 38), Plugin.RangeWallDist, "Wall behind", wd < 0.05f ? "none" : $"{wd:0.0#} m", 0f, 6f, 0.25f); BarSet(new Rect(x + hw + 24, y, hw, 38), Plugin.RangeHall, "Walls at the side", hl < 0.05f ? "none" : $"{hl:0.0#} m", 0f, 6f, 0.25f);
                        y += s; var m = Row(x, y, hw, 40, new[] { (Plugin.RangeDivider.Value ? "Wall between dummies: <b>On</b>" : "Wall between dummies: Off", false) }, new[] { Dummy.Count < 2 }); if (m[0]) { Set(Plugin.RangeDivider, !Plugin.RangeDivider.Value); wantAt = Time.unscaledTime + 0.4f; }
                        if (Btn(new Rect(x + hw + 24, y, hw, 40), "More room settings (page Test range)")) { drawer = ""; Go("room"); } break;
                    }
                case "view":
                    {
                        title = "What the picture shows"; var hit = Row(x, y, w, h, new[] { ("Close up", scene.Split && !wide), ("Whole body", scene.Split && wide), (showLines ? "Flight lines: <b>On</b>" : "Flight lines: Off", showLines), ("Another example", false), ("Reset the view", false) }, new[] { !scene.Split, !scene.Split, false, false, false });
                        if (hit[0]) wide = false; if (hit[1]) wide = true; if (hit[2]) showLines = !showLines; if (hit[3]) { sSeed++; EndCompare(); shootNow = true; wantAt = Time.unscaledTime; }
                        if (hit[4]) { wide = false; EndCompareQuiet(); cYaw = scene.Yaw; cPitch = scene.Pitch; cDist = scene.Dist; cYaw2 = scene.Yaw2; cPitch2 = scene.Pitch2; cDist2 = scene.Dist2; SideCam(); }
                        GUI.Label(new Rect(x, y + s, w, 48), "Drag in the picture to look around, use the wheel to zoom. Flight lines show where every drop of blood went.", gSmall); break;
                    }
                default: drawer = ""; return;
            }
            GUI.Label(new Rect(x, top, w - 120, 36), title, gMid); if (more_.Length > 0) GUI.Label(new Rect(x + 300, top, w - 430, 36), more_, gTinyL);
        }
        static void Clothes(Rect r, bool top)
        {
            GUI.Label(new Rect(r.x, r.y, 80, r.height), top ? "Jacket" : "Trousers", gMidPlain); if (Btn(new Rect(r.x + 82, r.y, 42, r.height), "<")) { Dummy.StepClothes(top, -1); wantAt = Time.unscaledTime + 0.8f; }
            Box_(new Rect(r.x + 130, r.y, r.width - 178, r.height), cDark); GUI.BeginGroup(new Rect(r.x + 136, r.y, r.width - 190, r.height)); GUI.Label(new Rect(0, 0, r.width - 190, r.height), Dummy.ClothesSay(top), gCentreS); GUI.EndGroup();
            if (Btn(new Rect(r.xMax - 42, r.y, 42, r.height), ">")) { Dummy.StepClothes(top, 1); wantAt = Time.unscaledTime + 0.8f; }
        }
    }
}
