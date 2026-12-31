using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static partial class Designer
    {
        internal sealed class Row_ { public string Key, Page, Group, Name, Help, Lo, Hi, Scene, Modes; public ConfigEntryBase E; public ConfigEntry<bool> Need; public string NeedName; }
        internal sealed class Page_ { public string Id, Title, Intro, Section; public int Icon; public string Scene; public readonly List<Row_> Rows = new List<Row_>(); }
        static readonly List<Page_> pages = new List<Page_>(); static readonly List<Row_> rows = new List<Row_>(); static Page_ page;

        static readonly (char id, string name, string text)[] modeDefs =
        {
            ('V', "Solid body", "Bullets dig real holes through clothes, skin, fat, muscle, bone and organs. The newest system, and the one to use."),
            ('S', "Shader holes", "Holes are left out of the skin and clothes while drawing. Lighter than the solid body, less deep."),
            ('M', "Mesh cutting", "The first cutting system: wounds are painted first, then triangles are cut out of the body."),
            ('P', "Painted wounds", "Bodies are never cut open: the wounds are only painted on, in layers."),
        };
        static bool HasMode(string modes, char m) => string.IsNullOrEmpty(modes) || modes.IndexOf(m) >= 0;
        static char Mode
        {
            get
            {
                if (Atsuko.Gore.Plugin.Wounds == null) return 'V';
                if (Atsuko.Gore.Plugin.Wounds.Value == Atsuko.Gore.Plugin.WoundMode.PaintOnly) return 'P';
                if (!Atsuko.Gore.Plugin.ShaderHoles.Value) return 'M';
                return SolidReady ? 'V' : 'S';
            }
        }
        static bool SolidReady => Atsuko.Gore.Plugin.SolidBody.Value && Atsuko.Gore.Plugin.CutAlways && Atsuko.Gore.Plugin.ShaderHoles.Value && Atsuko.Gore.Plugin.SkinPaint.Value && Atsuko.Gore.Plugin.VoxelWounds.Value && Atsuko.Gore.Plugin.VoxelNoGrow.Value;
        static string ModeName(char m) { foreach (var d in modeDefs) if (d.id == m) return d.name; return ""; }
        static void SetMode(char m)
        {
            EndCompare(); StopPeek(); FinishCal(false);
            void B(ConfigEntry<bool> e, bool v) { if (e != null && e.Value != v) Set(e, v); }
            void W(Atsuko.Gore.Plugin.WoundMode v) { if (Atsuko.Gore.Plugin.Wounds.Value != v) Set(Atsuko.Gore.Plugin.Wounds, v); }
            switch (m)
            {
                case 'V':
                    W(Atsuko.Gore.Plugin.WoundMode.CutOnly); B(Atsuko.Gore.Plugin.ShaderHoles, true); B(Atsuko.Gore.Plugin.SkinPaint, true); B(Atsuko.Gore.Plugin.VoxelWounds, true);
                    B(Atsuko.Gore.Plugin.VoxelNoGrow, true); B(Atsuko.Gore.Plugin.CutNoPaint, true); B(Atsuko.Gore.Plugin.SolidBody, true); break;
                case 'S':
                    B(Atsuko.Gore.Plugin.VoxelWounds, false); W(Atsuko.Gore.Plugin.WoundMode.CutOnly); B(Atsuko.Gore.Plugin.ShaderHoles, true); B(Atsuko.Gore.Plugin.SkinPaint, true); B(Atsuko.Gore.Plugin.CutNoPaint, true); B(Atsuko.Gore.Plugin.SolidBody, false); break;
                case 'M':
                    B(Atsuko.Gore.Plugin.VoxelWounds, false); B(Plugin.FleshWounds, true); W(Atsuko.Gore.Plugin.WoundMode.PaintThenCut); B(Atsuko.Gore.Plugin.ShaderHoles, false); B(Atsuko.Gore.Plugin.SolidBody, false); break;
                case 'P':
                    B(Atsuko.Gore.Plugin.VoxelWounds, false); B(Atsuko.Gore.Plugin.ShaderHoles, false); B(Plugin.FleshWounds, true); B(Plugin.WetWounds, true); W(Atsuko.Gore.Plugin.WoundMode.PaintOnly); B(Atsuko.Gore.Plugin.SolidBody, false); break;
            }
            say = "Damage mode: " + ModeName(m); sayUntil = Time.unscaledTime + 4f;
            if (scene == null || !scene.Body) SetScene("hole_chest"); wantAt = Time.unscaledTime + 0.3f;
        }

        static bool studioMapped;
        static void MapStudio()
        {
            if (studioMapped || Plugin.Cfg == null) return;
            studioMapped = true;
            var by = new Dictionary<string, ConfigEntryBase>();
            foreach (var kv in Plugin.Cfg) if (kv.Value != null && kv.Key.Section != QuickF12.Section && !by.ContainsKey(kv.Key.Key)) by[kv.Key.Key] = kv.Value;
            var minPunch = Atsuko.Gore.Plugin.MinPunch;
            string sec = "";
            foreach (var p in StudioRows.Pages) { if (p.section.Length > 0) sec = p.section; pages.Add(new Page_ { Id = p.id, Title = p.title, Intro = p.intro, Section = sec, Icon = p.icon, Scene = p.scene }); }
            var used = new HashSet<ConfigEntryBase>();
            foreach (var r in StudioRows.Rows)
            {
                var pg = pages.Find(x => x.Id == r.page); if (pg == null || !by.TryGetValue(r.key, out var e)) continue;
                if (r.name == "Minimum body damage" && minPunch != null) e = minPunch;
                var row = new Row_ { Key = r.key, Page = r.page, Group = r.group, Name = r.name, Help = r.help, Lo = r.lo, Hi = r.hi, Scene = r.scene, Modes = r.modes, E = e };
                pg.Rows.Add(row); if (pg.Id != "start") { rows.Add(row); used.Add(e); }
            }
            foreach (var n in StudioRows.Needs) if (by.TryGetValue(n.parent, out var pe) && pe is ConfigEntry<bool> pb) { string nm = rows.Find(x => x.E == pe)?.Name ?? n.parent; foreach (var pg in pages) foreach (var o in pg.Rows) if (o.Key == n.key) { o.Need = pb; o.NeedName = nm; } }
            var ex = pages.Find(x => x.Id == "expert"); int left = 0;
            foreach (var kv in Plugin.Cfg)
            {
                var e = kv.Value; if (e == null || used.Contains(e) || kv.Key.Section == QuickF12.Section || kv.Key.Key.Contains("made in the") || kv.Key.Section.StartsWith("0.") || e == minPunch && used.Contains(minPunch)) continue;
                var row = new Row_ { Key = kv.Key.Key, Page = "expert", Group = "Other settings", Name = kv.Key.Key, Help = Help(e), Lo = "Less", Hi = "More", Scene = "", Modes = "", E = e };
                ex?.Rows.Add(row); rows.Add(row); left++;
            }
            page = pages.Count > 0 ? pages[0] : null;
            Plugin.Log.LogInfo($"[Blood & Gore] test range menu: {rows.Count} settings on {pages.Count} pages, {left} without a place");
        }
        static void Go(string id) { var p = pages.Find(x => x.Id == id); if (p == null) return; EndCompare(); StopPeek(); page = p; mScroll = Vector2.zero; more.Clear(); find = ""; last = null; picker = 0; onlyChanged = false; picking = false; askMode = '\0'; if (shotPart != -1) { shotPart = -1; partIx = 2; } GUI.FocusControl(null); if (!string.IsNullOrEmpty(p.Scene)) SetScene(p.Scene); else if (scene == null) SetScene("hole_chest"); }

        static readonly Color cBack = new Color(0.066f, 0.063f, 0.062f), cPanel = new Color(0.105f, 0.10f, 0.098f), cRow = new Color(0.145f, 0.137f, 0.133f), cRowOn = new Color(0.19f, 0.176f, 0.17f), cLine = new Color(0.27f, 0.25f, 0.24f),
            cText = new Color(0.94f, 0.915f, 0.87f), cDim = new Color(0.76f, 0.73f, 0.70f), cBlood = new Color(0.74f, 0.12f, 0.10f), cChanged = new Color(0.95f, 0.69f, 0.28f), cDark = new Color(0.04f, 0.038f, 0.037f);
        static Texture2D white, disc; static GUIStyle gBox, gText, gBold, gBig, gMid, gSmall, gCentre, gCentreB, gRight, gField, gHead;
        static Font face; static readonly Dictionary<int, Texture2D> icons = new Dictionary<int, Texture2D>(); static readonly Dictionary<char, Texture2D> modePics = new Dictionary<char, Texture2D>();
        static void Look_()
        {
            if (gBox != null && gBox.normal.background != null && white != null) return;
            white = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave }; white.SetPixel(0, 0, Color.white); white.Apply();
            disc = Round(64, 32f); var rr = Round(32, 7f);
            try { face = Font.CreateDynamicFontFromOSFont("Bahnschrift", 16); if (face != null) face.hideFlags = HideFlags.HideAndDontSave; } catch { face = null; }
            gBox = new GUIStyle { border = new RectOffset(9, 9, 9, 9) }; gBox.normal.background = rr;
            GUIStyle T(int size, Color c, TextAnchor a = TextAnchor.UpperLeft, bool bold = false, bool wrap = false, bool head = false)
            { var s = new GUIStyle(GUI.skin.label) { fontSize = size, alignment = a, wordWrap = wrap, richText = true, padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(0, 0, 0, 0), clipping = wrap ? TextClipping.Overflow : TextClipping.Clip }; if (bold) s.fontStyle = FontStyle.Bold; if (head && face != null) s.font = face; s.normal.textColor = c; s.hover.textColor = c; return s; }
            gText = T(15, cText, wrap: true); gBold = T(18, cText, TextAnchor.MiddleLeft, true); gBig = T(28, cText, TextAnchor.MiddleLeft, true, head: true); gMid = T(18, cText, TextAnchor.MiddleLeft, true, head: true); gSmall = T(15, cDim, wrap: true);
            gCentre = T(15, cText, TextAnchor.MiddleCenter); gCentreB = T(16, cText, TextAnchor.MiddleCenter, true); gRight = T(16, cText, TextAnchor.MiddleRight, true); gHead = T(13, cDim, TextAnchor.MiddleLeft, true);
            gField = new GUIStyle(GUI.skin.textField) { fontSize = 15, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 8, 2, 2) };
        }
        static Texture2D Round(int n, float rad)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; var px = new Color32[n * n]; float half = n * 0.5f;
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            { float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - half) - (half - rad)), dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - half) - (half - rad)); px[y * n + x] = new Color32(255, 255, 255, (byte)(255f * Mathf.Clamp01(rad - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f))); }
            t.SetPixels32(px); t.Apply(); return t;
        }
        static Texture2D Pic(string name)
        {
            try
            {
                using (var s = typeof(Designer).Assembly.GetManifestResourceStream("studio." + name))
                { if (s == null) return null; var b = new byte[s.Length]; int n = 0; while (n < b.Length) { int k = s.Read(b, n, b.Length - n); if (k <= 0) break; n += k; } var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp }; ImageConversion.LoadImage(t, b); return t; }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] menu picture " + name + ": " + e.Message); return null; }
        }
        static Texture2D Icon(int i) { if (!icons.TryGetValue(i, out var t) || t == null) icons[i] = t = Pic("icon" + i + ".png"); return t; }
        static Texture2D ModePic(char m) { if (!modePics.TryGetValue(m, out var t)) modePics[m] = t = Pic("mode" + m + ".jpg"); return t; }

        static void Fill(Rect r, Color c) { var k = GUI.color; GUI.color = new Color(c.r, c.g, c.b, c.a * k.a); GUI.DrawTexture(r, white, ScaleMode.StretchToFill, true); GUI.color = k; }
        static void Box_(Rect r, Color c) { if (Event.current.type != EventType.Repaint) return; var k = GUI.color; GUI.color = new Color(c.r, c.g, c.b, c.a * k.a); GUI.Box(r, "", gBox); GUI.color = k; }
        static void Dot(Vector2 at, float d, Color c) { var k = GUI.color; GUI.color = new Color(c.r, c.g, c.b, c.a * k.a); GUI.DrawTexture(new Rect(at.x - d * 0.5f, at.y - d * 0.5f, d, d), disc, ScaleMode.StretchToFill, true); GUI.color = k; }
        static void Tint(Rect r, Texture2D t, Color c) { if (t == null) return; var k = GUI.color; GUI.color = new Color(c.r, c.g, c.b, c.a * k.a); GUI.DrawTexture(r, t, ScaleMode.ScaleToFit, true); GUI.color = k; }
        static Rect clip = new Rect(-1e5f, -1e5f, 2e5f, 2e5f);
        static bool Over(Rect r) { var m = Event.current.mousePosition; return r.Contains(m) && clip.Contains(m); }
        static bool Click(Rect r) { var e = Event.current; if (!GUI.enabled || presetList && !inPresets || e.type != EventType.MouseDown || e.button != 0 || !Over(r)) return false; e.Use(); GUI.FocusControl(null); return true; }
        static bool inPresets;
        static bool Btn(Rect r, string text, bool on = false, bool strong = false)
        {
            bool h = GUI.enabled && Over(r); Box_(r, on || strong ? (h ? cBlood * 1.2f : cBlood) : h ? cLine : cRowOn);
            GUI.Label(r, text, on || strong ? gCentreB : gCentre); return Click(r);
        }

        static Vector2 nScroll, mScroll; static string find = "", say = ""; static float sayUntil; static Row_ hover, last; static string dragKey; static readonly HashSet<string> more = new HashSet<string>(); static bool fullRange;
        static float hoverAt; static Row_ hoverNew;
        internal static void StudioGUI()
        {
            Look_(); MapStudio();
            if (page == null) return;
            if (scene == null) { Go(page.Id); }
            Cursor.visible = true; Cursor.lockState = CursorLockMode.None;
            float s = Mathf.Max(0.5f, Mathf.Min(Screen.height / 1080f, Screen.width / 1700f)); var keep = GUI.matrix; GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float W = Screen.width / s, H = Screen.height / s; const float m = 14f;
            var kc = GUI.color; GUI.color = Color.white;
            try
            {
                Fill(new Rect(0, 0, W, H), new Color(cBack.r, cBack.g, cBack.b, 0.985f));
                Top(new Rect(m, 10, W - 2 * m, 48));
                float y = 70, h = H - y - m, navW = 224, midW = Mathf.Clamp(W * 0.34f, 540f, 680f); if (page.Id == "power" || page.Id == "pictures" || page.Id == "impacts") midW = Mathf.Clamp(W * 0.48f, 680f, 940f);
                Nav(new Rect(m, y, navW, h));
                var mid = new Rect(m + navW + 12, y, midW, h); var right = new Rect(mid.xMax + 12, y, W - m - mid.xMax - 12, h);
                hoverNew = null;
                if (picker != 0) Picker(mid); else if (page.Id == "power" || page.Id == "pictures" || page.Id == "impacts") Borrowed(mid); else Middle(mid);
                if (Event.current.type == EventType.Repaint && hoverNew != null && hoverNew != hover) { if (hoverAt <= 0f) hoverAt = Time.unscaledTime; if (Time.unscaledTime - hoverAt > 0.12f) { hover = hoverNew; hoverAt = 0f; } }
                Right(right);
                if (presetList) { inPresets = true; var pr = new Rect(W - m - 640, 62, 340, Mathf.Min(H - 90, 130 + Presets.Names.Count * 38)); Box_(new Rect(pr.x - 2, pr.y - 2, pr.width + 4, pr.height + 4), cLine); Box_(pr, cPanel); PresetPanel(pr); inPresets = false; }
                if (dragKey != null && !Input.GetMouseButton(0)) { bool bar = dragKey.StartsWith("bar:"); dragKey = null; if (last != null && !bar) Preview(last.Key, false); }
                if (Event.current.type == EventType.MouseDown || Event.current.type == EventType.ScrollWheel) Event.current.Use();
            }
            finally { GUI.matrix = keep; GUI.color = kc; GUI.enabled = true; clip = new Rect(-1e5f, -1e5f, 2e5f, 2e5f); inPresets = false; }
        }

        static void Top(Rect r)
        {
            GUI.Label(new Rect(r.x + 4, r.y, 420, r.height), "<color=#d8402f>BLOOD & GORE</color>  test range", gBig);
            float x = r.x + 424;
            GUI.SetNextControlName("find"); find = GUI.TextField(new Rect(x, r.y + 7, 280, 34), find, 40, gField);
            if (find.Length == 0 && GUI.GetNameOfFocusedControl() != "find") GUI.Label(new Rect(x + 12, r.y + 7, 260, 34), "<color=#9c958c>Search, for example: pool</color>", gMidPlain);
            if (find.Length > 0 && Btn(new Rect(x + 286, r.y + 7, 62, 34), "Clear")) find = "";
            float e = r.xMax;
            if (Btn(new Rect(e -= 92, r.y + 7, 92, 34), "Close", strong: true)) { Show(false); return; }
            if (Btn(new Rect(e -= 122, r.y + 7, 112, 34), "Classic menu")) { EndCompare(); StopPeek(); FinishCal(false); picking = false; Set(Plugin.NewMenu, false); return; }
            GUI.enabled = undo.Count > 0; if (Btn(new Rect(e -= 90, r.y + 7, 80, 34), "Undo")) { var u = undo[undo.Count - 1].e; Undo(); Preview(u.Definition.Key, false); } GUI.enabled = true;
            string pn = Presets.Current; if (pn.Length > 20) pn = pn.Substring(0, 19) + "..";
            if (Btn(new Rect(e -= 280, r.y + 7, 270, 34), "Preset: <b>" + pn + "</b>  " + (presetList ? "(close)" : "(change)"))) presetList = !presetList;
            if (Time.unscaledTime < sayUntil) GUI.Label(new Rect(x + 360, r.y, e - x - 370, r.height), "<color=#8fd694>" + say + "</color>", gMidPlain);
            else if (Time.unscaledTime < savedUntil) GUI.Label(new Rect(x + 360, r.y, e - x - 370, r.height), (savedOk ? "<color=#8fd694>" : "<color=#ff8070>") + savedMsg + "</color>", gMidPlain);
        }
        static GUIStyle gMidPlain_; static GUIStyle gMidPlain { get { if (gMidPlain_ == null) gMidPlain_ = new GUIStyle(gCentre) { alignment = TextAnchor.MiddleLeft, fontSize = 16 }; return gMidPlain_; } }

        static string newPreset = "";
        static void PresetPanel(Rect r)
        {
            float x = r.x + 12, w = r.width - 24, y = r.y + 10; GUI.Label(new Rect(x, y, w, 24), "Presets", gMid); GUI.Label(new Rect(x + 90, y, w - 90, 24), "Unsaved changes are lost", gRightS); y += 30;
            var view = new Rect(x, y, w, r.yMax - y - 88); bool bar = Presets.Names.Count * 38 > view.height; float iw = w - (bar ? 18 : 0);
            presetScroll = GUI.BeginScrollView(view, presetScroll, new Rect(0, 0, iw, Presets.Names.Count * 38)); clip = new Rect(0, presetScroll.y, view.width, view.height); float yy = 0f;
            try
            {
                foreach (var n in Presets.Names.ToArray())
                {
                    bool cur = n == Presets.Current; Box_(new Rect(0, yy, iw, 34), cRow); GUI.Label(new Rect(12, yy, iw - 100, 34), n + (Presets.IsBuiltIn(n) ? "  <color=#ada69c>(defaults)</color>" : "") + (cur ? "  <color=#8fd694>in use</color>" : ""), gMidPlain);
                    if (Btn(new Rect(iw - 84, yy + 4, 78, 26), cur ? "Reload" : "Load")) { EndCompare(); StopPeek(); FinishCal(false); Presets.Pick(n); Feedback(); presetList = false; Preview("", false); }
                    yy += 38;
                }
            }
            finally { GUI.EndScrollView(); clip = new Rect(-1e5f, -1e5f, 2e5f, 2e5f); }
            y = r.yMax - 80; GUI.enabled = !Presets.IsBuiltIn(Presets.Current); if (Btn(new Rect(x, y, w, 30), GUI.enabled ? "Save changes in " + Presets.Current : "The defaults cannot be saved over")) { StopPeek(); Presets.SaveCurrent(); Feedback(); presetList = false; } GUI.enabled = true; y += 36;
            newPreset = GUI.TextField(new Rect(x, y, w - 130, 32), newPreset, 30, gField); if (newPreset.Length == 0) GUI.Label(new Rect(x + 12, y, 180, 32), "<color=#9c958c>Name of a new preset</color>", gMidPlain);
            if (Btn(new Rect(r.xMax - 134, y, 122, 32), "Save as new", strong: true) && newPreset.Trim().Length > 0) { StopPeek(); Presets.SaveAs(newPreset.Trim()); if (Feedback()) { newPreset = ""; presetList = false; } }
        }

        static void Nav(Rect r)
        {
            Box_(r, cPanel);
            float y = r.y + 8; string sec = null; float step = Mathf.Min(40f, (r.height - 16f - 5 * 26f) / Mathf.Max(1, pages.Count));
            foreach (var p in pages)
            {
                if (p.Section != sec) { sec = p.Section; if (sec.Length > 0 && p != pages[0]) { GUI.Label(new Rect(r.x + 14, y + 4, r.width - 20, 22), sec, gHead); y += 26; } }
                var b = new Rect(r.x + 6, y, r.width - 12, step - 2); bool on = p == page && find.Length == 0, h = Over(b);
                if (on) Box_(b, cBlood); else if (h) Box_(b, cRowOn);
                Tint(new Rect(b.x + 9, b.y + (b.height - 22) * 0.5f, 22, 22), Icon(p.Icon), on ? Color.white : cDim);
                GUI.Label(new Rect(b.x + 40, b.y, b.width - 44, b.height), p.Id == "new" ? "New features" : p.Title, on ? gBoldL : gMidPlain);
                if (Event.current.type == EventType.Repaint && ChangedOn(p)) Dot(new Vector2(b.xMax - 12, b.center.y), 10, calEdit != null ? cOwnHi : cChanged);
                if (Click(b)) Go(p.Id);
                y += step;
            }
        }
        static GUIStyle gBoldL_; static GUIStyle gBoldL { get { if (gBoldL_ == null) gBoldL_ = new GUIStyle(gBold) { fontSize = 16 }; return gBoldL_; } }

        static float changedAt; static string changedFor; static readonly HashSet<string> changedPages = new HashSet<string>();
        static bool ChangedOn(Page_ p)
        {
            if (Time.unscaledTime > changedAt || changedFor != calEdit) { changedFor = calEdit; changedAt = Time.unscaledTime + 0.7f; changedPages.Clear(); foreach (var q in pages) foreach (var o in q.Rows) if (Mark(o)) { changedPages.Add(q.Id); break; } }
            return changedPages.Contains(p.Id);
        }

        static void Borrowed(Rect r)
        {
            if (calEdit != null) Box_(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), cOwn);
            Box_(r, cPanel); var i = new Rect(r.x + 12, r.y + 12, r.width - 24, r.height - 24); bool per = page.Id != "power"; float sb = ScopeBar(i.x, i.y, i.width, per, 0, false); i.yMin += sb; if (picker != 0) return;
            if (calEdit != null && !per) { GUI.Label(new Rect(i.x + 4, i.y + 8, i.width - 8, 90), "Bullet strength has one list with every caliber in it already. Press Finished to use it.", gText); return; }
            Styles(); calMode = calEdit != null; calSel = calEdit; showHelp = true;
            GUILayout.BeginArea(i);
            try { if (page.Id == "power") DrawPower(i); else if (page.Id == "pictures") DrawDecals(i); else DrawImpacts(i); } finally { GUILayout.EndArea(); }
            powerPage = false; if (calMode && calEdit == null) { calQuick = false; say = "Use Set per caliber above for that"; sayUntil = Time.unscaledTime + 6f; }
            calMode = false;
        }

        const float RowH = 88f;
        static void Middle(Rect r)
        {
            if (calEdit != null) Box_(new Rect(r.x - 4, r.y - 4, r.width + 8, r.height + 8), cOwn);
            Box_(r, cPanel); float x = r.x + 16, w = r.width - 32, y = r.y + 12; char mode = Mode; string q = find.Trim().ToLowerInvariant();
            GUI.Label(new Rect(x, y, w, 34), q.Length > 0 ? "Search: " + find : page.Title, gBig); y += 38;
            string intro = q.Length > 0 ? "Settings with this word in their name or explanation." : page.Intro; float ih = gSmall.CalcHeight(new GUIContent(intro), w); GUI.Label(new Rect(x, y, w, ih), intro, gSmall); y += ih + 10;
            int marked = q.Length > 0 ? 0 : page.Rows.Count(Mark); if (marked == 0 && dragKey == null) onlyChanged = false;
            y += ScopeBar(x, y, w, page.Rows.Any(CalRow) || q.Length > 0, marked, q.Length == 0); if (picker != 0) return;
            bool body = page.Section == "BODIES" || page.Id == "old";
            if (askMode != '\0')
            {
                Box_(new Rect(x, y, w, 44), cChanged); GUI.Label(new Rect(x + 12, y, w - 300, 44), "<color=#1a1512><b>The damage mode is for all bullets.</b></color>", gMidPlain);
                if (Btn(new Rect(x + w - 286, y + 3, 170, 38), "Finish and switch")) { char to = askMode; FinishCal(false); SetMode(to); } if (Btn(new Rect(x + w - 108, y + 3, 104, 38), "Cancel")) askMode = '\0';
                y += 50;
            }
            else if (q.Length == 0 && body)
            {
                float bw = (w - 18f) / 4f; int i = 0;
                foreach (var d in modeDefs) { var b = new Rect(x + i * (bw + 6), y, bw, 40); if (Btn(b, d.name, mode == d.id) && mode != d.id) AskMode(d.id); i++; }
                y += 48;
            }
            var shared = new List<Row_>(); var show = new List<Row_>(); var groups = new List<(string name, List<Row_> rows)>();
            if (q.Length > 0) { foreach (var o in rows) if (o.Name.ToLowerInvariant().Contains(q) || o.Key.ToLowerInvariant().Contains(q) || o.Help.ToLowerInvariant().Contains(q)) (calEdit != null && !CalRow(o) ? shared : show).Add(o); }
            else if (onlyChanged) foreach (var o in page.Rows) { if (Mark(o)) show.Add(o); }
            else foreach (var o in page.Rows)
            {
                if (page.Id != "old" && !HasMode(o.Modes, mode)) continue;
                if (calEdit != null && !CalRow(o)) { shared.Add(o); continue; }
                if (string.IsNullOrEmpty(o.Group)) show.Add(o);
                else { int g = groups.FindIndex(k => k.name == o.Group); if (g < 0) { groups.Add((o.Group, new List<Row_>())); g = groups.Count - 1; } groups[g].rows.Add(o); }
            }
            float cards = q.Length == 0 && page.Id == "start" && !onlyChanged ? 330f : 0f, room = q.Length == 0 && page.Id == "room" && !onlyChanged ? RoomH : 0f; bool shOpen = more.Contains("~shared"); float sh = shared.Count == 0 ? 0f : 52f + (shOpen ? 46f + shared.Count * 40f : 0f), empty = calEdit != null && show.Count == 0 && groups.Count == 0 && cards == 0f ? 70f : 0f;
            float total = cards + room + show.Count * RowH + groups.Sum(g => 44f + (more.Contains(g.name) ? g.rows.Count * RowH : 0f)) + sh + empty + 50f;
            var view = new Rect(r.x + 8, y, r.width - 16, r.yMax - y - 10); bool bar = total > view.height; float iw = view.width - (bar ? 20 : 4);
            mScroll = GUI.BeginScrollView(view, mScroll, new Rect(0, 0, iw, total)); clip = new Rect(0, mScroll.y, view.width, view.height);
            try
            {
                float yy = 0f;
                if (cards > 0f) { ModeCards(new Rect(4, 0, iw - 8, cards - 14)); yy += cards; }
                if (room > 0f) { RoomPicks(new Rect(4, 0, iw - 8, room - 10)); yy += room; }
                foreach (var o in show) { StudioRow(new Rect(4, yy, iw - 8, RowH - 6), o, mode); yy += RowH; }
                if (empty > 0f) { GUI.Label(new Rect(12, yy + 10, iw - 20, 60), "Nothing on this page can be set per caliber: these settings are one value for the whole game.", gText); yy += empty; }
                else if (show.Count == 0 && shared.Count == 0 && q.Length > 0) GUI.Label(new Rect(12, 10, iw - 20, 60), "Nothing found. Try another word, for example: hole, head, drip, puddle.", gText);
                foreach (var g in groups)
                {
                    bool open = more.Contains(g.name); var b = new Rect(4, yy + 2, iw - 8, 40); int ch = g.rows.Count(Mark);
                    if (clip.Overlaps(b))
                    {
                        Box_(b, Over(b) ? cLine : cRow); if (ch > 0) Box_(new Rect(b.x, b.y, 6, b.height), calEdit != null ? cOwnHi : cChanged); GUI.Label(new Rect(b.x + 14, b.y, 24, b.height), open ? "-" : "+", gMid); GUI.Label(new Rect(b.x + 38, b.y, b.width - 200, b.height), g.name, gBoldL);
                        GUI.Label(new Rect(b.xMax - 170, b.y, 158, b.height), $"<color=#ada69c>{g.rows.Count} settings</color>" + (ch > 0 ? $"  <color={(calEdit != null ? Violet : Orange)}>{ch} {(calEdit != null ? "own" : "changed")}</color>" : ""), gRightS);
                        if (Click(b)) { if (open) more.Remove(g.name); else more.Add(g.name); }
                    }
                    yy += 44f; if (!open) continue;
                    foreach (var o in g.rows) { StudioRow(new Rect(14, yy, iw - 18, RowH - 6), o, mode); yy += RowH; }
                }
                if (sh > 0f) { SharedRows(new Rect(4, yy + 2, iw - 8, sh), shared, shOpen); yy += sh; }
                if (q.Length == 0 && page.Id != "start")
                {
                    if (marked > 0 && Btn(new Rect(4, yy + 8, 360, 38), calEdit != null ? $"Use the general settings again ({marked} own)" : $"Reset this page ({marked} changed)")) { foreach (var o in page.Rows) if (Mark(o)) Back_(o.E); Preview("", false); }
                }
            }
            finally { GUI.EndScrollView(); clip = new Rect(-1e5f, -1e5f, 2e5f, 2e5f); }
        }
        static GUIStyle gRightS_; static GUIStyle gRightS { get { if (gRightS_ == null) gRightS_ = new GUIStyle(gRight) { fontSize = 14, fontStyle = FontStyle.Normal }; return gRightS_; } }

        static void ModeCards(Rect r)
        {
            GUI.Label(new Rect(r.x, r.y, r.width, 26), "How bodies are damaged", gMid);
            char mode = Mode; float w = (r.width - 8) * 0.5f, h = (r.height - 32 - 8) * 0.5f; int i = 0;
            foreach (var d in modeDefs)
            {
                var c = new Rect(r.x + (i % 2) * (w + 8), r.y + 32 + (i / 2) * (h + 8), w, h); bool on = mode == d.id; i++;
                Box_(c, on ? cBlood : Over(c) ? cLine : cRow); var c2 = new Rect(c.x + 3, c.y + 3, c.width - 6, c.height - 6); Box_(c2, on ? cRowOn : cRow);
                float pw = Mathf.Min(108f, w * 0.36f); var p = new Rect(c2.x + 6, c2.y + 6, pw, c2.height - 12); var t = ModePic(d.id);
                if (t != null) GUI.DrawTexture(p, t, ScaleMode.ScaleAndCrop, false); else Fill(p, cDark);
                float tx = p.xMax + 10; GUI.Label(new Rect(tx, c2.y + 6, c2.xMax - tx - 6, 24), d.name + (on ? "  <color=#8fd694>selected</color>" : d.id == 'V' ? "" : "  <color=#ada69c>old</color>"), gBoldL);
                GUI.Label(new Rect(tx, c2.y + 31, c2.xMax - tx - 8, c2.height - 34), d.text, gTiny);
                if (Click(c) && !on) AskMode(d.id);
            }
        }
        static GUIStyle gTiny_; static GUIStyle gTiny { get { if (gTiny_ == null) gTiny_ = new GUIStyle(gSmall) { fontSize = 14, clipping = TextClipping.Clip }; return gTiny_; } }

        static void StudioRow(Rect r, Row_ o, char mode)
        {
            if (!clip.Overlaps(r)) return;
            var e = o.E; bool need_ = o.Need == null || (bool)Now_(o.Need), can = HasMode(o.Modes, mode) && need_, over = Over(r), ch = Mark(o); string hot = calEdit != null ? Violet : Orange; if (over) hoverNew = o;
            var kc = GUI.color; bool ke = GUI.enabled; if (!can) { GUI.color = new Color(1f, 1f, 1f, 0.45f); GUI.enabled = false; }
            Box_(r, last == o ? cLine : over ? cRowOn : cRow); if (ch || last == o) Box_(new Rect(r.x, r.y, 7, r.height), ch ? calEdit != null ? cOwnHi : cChanged : cBlood);
            float x = r.x + 16, w = r.width - 28; object v = Now_(e);
            float bw_ = calEdit != null ? 100f : 64f, nw = Mathf.Min(gBold.CalcSize(new GUIContent(o.Name)).x, w - (ch ? bw_ + 8f : 0f)); GUI.Label(new Rect(x, r.y + 5, nw, 26), o.Name, gBold);
            if (ch) { GUI.color = kc; GUI.enabled = ke; var b = new Rect(r.xMax - bw_ - 10, r.y + 5, bw_, 30); if (Btn(b, calEdit != null ? "Use general" : "Reset")) { Back_(e); if (can) Touched(o, false); return; } if (!can) { GUI.color = new Color(1f, 1f, 1f, 0.45f); GUI.enabled = false; } }
            void Value(string now)
            {
                var box = new Rect(x + nw + 10, r.y + 5, r.xMax - (ch ? bw_ + 18 : 14) - x - nw - 10, 28); string usual = calEdit != null ? "general " : "normally ", a = now.Length > 0 ? "   <b>" + now + "</b>" : "";
                string full = ch ? $"<color={hot}>{(calEdit != null ? "Own value" : "Changed")}, {usual}{SaidBase(e)}</color>{a}" : calEdit != null ? $"<color={Grey}>As all bullets</color>{a}" : a, shorter = ch ? $"<color={hot}>{usual}{SaidBase(e)}</color>{a}" : a;
                if (gRightS.CalcSize(new GUIContent(full)).x > box.width) full = gRightS.CalcSize(new GUIContent(shorter)).x > box.width ? ch ? $"<color={hot}>{(now.Length > 0 ? now : "Changed")}</color>" : a : shorter; GUI.Label(box, full, gRightS);
            }
            if (can) Value(v is float vf ? Unit(e, vf, acc_(e, vf)) : v is int vi ? vi + "" : ""); else if (ch) Value("");
            if (!can)
            {
                GUI.enabled = ke; GUI.color = kc; string need = string.Join(" or ", modeDefs.Where(d => o.Modes.IndexOf(d.id) >= 0).Select(d => d.name));
                bool sw = HasMode(o.Modes, mode), own = calEdit == null || o.Need != null && CalKey(o.Need); GUI.Label(new Rect(x, r.y + 36, w - 130, 24), "<color=#ada69c>" + (sw ? "Switch on first: " + o.NeedName : need.Length > 0 ? "Only used by: " + need : "Does nothing any more") + "</color>", gMidPlain);
                if (sw && own && Btn(new Rect(r.xMax - 122, r.y + 42, 110, 34), "Switch it on")) { Write_(o.Need, true); Touched(o, false); }
                return;
            }
            var line = new Rect(x, r.y + 40, w, 34);
            var acc = e.Description?.AcceptableValues;
            switch (v)
            {
                case bool on:
                    {
                        var sw = new Rect(x, line.y, 66, 32); Box_(sw, on ? cBlood : cDark); Dot(new Vector2(on ? sw.xMax - 17 : sw.x + 17, sw.center.y), 24, on ? Color.white : cDim);
                        GUI.Label(new Rect(sw.xMax + 12, line.y, 60, 32), on ? "<b>On</b>" : "Off", gMidPlain); GUI.Label(new Rect(sw.xMax + 56, line.y, w - 124, 32), "<color=#ada69c>" + First(o.Help) + "</color>", gTinyL);
                        if (Click(new Rect(r.x, r.y, r.width, r.height))) { Write_(e, !on); Touched(o, false); }
                        break;
                    }
                case float f:
                    {
                        float min = 0f, max = Mathf.Max(1f, f * 2f); if (acc is AcceptableValueRange<float> fr) { min = fr.MinValue; max = fr.MaxValue; }
                        float top = max; if (!fullRange && RangeWiden.Old.TryGetValue(e, out var om)) top = Mathf.Max(om, f);
                        float nf = Slide_(line, o, f, min, top, Convert.ToSingle(Base_(e)), Step(min, top)); if (Mathf.Abs(nf - f) > 1e-6f) { Write_(e, Mathf.Clamp(nf, min, max)); Touched(o, true); }
                        break;
                    }
                case int i:
                    {
                        int min = 0, max = Mathf.Max(10, i * 2); if (acc is AcceptableValueRange<int> ir) { min = ir.MinValue; max = ir.MaxValue; }
                        else if (acc is AcceptableValueList<int> il) { Choose(line, o, il.AcceptableValues.Cast<object>().ToArray(), v); break; }
                        int ni = Mathf.RoundToInt(Slide_(line, o, i, min, max, Convert.ToSingle(Base_(e)), 1f)); if (ni != i) { Write_(e, Mathf.Clamp(ni, min, max)); Touched(o, true); }
                        break;
                    }
                case Enum en: Choose(line, o, Enum.GetValues(en.GetType()).Cast<object>().ToArray(), v); break;
                case string str when acc is AcceptableValueList<string> sl: Choose(line, o, sl.AcceptableValues.Cast<object>().ToArray(), v); break;
                case string str: { string ns = GUI.TextField(line, str, gField); if (ns != str) Write_(e, ns); break; }
                default: GUI.Label(line, "<color=#ada69c>" + v + "   (change it in F12)</color>", gMidPlain); break;
            }
            GUI.color = kc; GUI.enabled = ke;
        }
        static float acc_(ConfigEntryBase e, float f) => e.Description?.AcceptableValues is AcceptableValueRange<float> r ? r.MaxValue : Mathf.Max(1f, f * 2f);
        static string SaidBase(ConfigEntryBase e) { var v = Base_(e); string s = v is float f ? Unit(e, f, acc_(e, f)) : Said_(v); return s.Length > 22 ? s.Substring(0, 21) + ".." : s; }
        static void AskMode(char m) { if (calEdit != null) askMode = m; else SetMode(m); }
        static void SharedRows(Rect r, List<Row_> l, bool open)
        {
            var b = new Rect(r.x, r.y, r.width, 40); if (clip.Overlaps(b)) { Box_(b, Over(b) ? cLine : cRow); GUI.Label(new Rect(b.x + 14, b.y, 24, b.height), open ? "-" : "+", gMid); GUI.Label(new Rect(b.x + 38, b.y, b.width - 50, b.height), $"{l.Count} setting{(l.Count == 1 ? " is" : "s are")} the same for all bullets", gMidPlain); if (Click(b)) { if (open) more.Remove("~shared"); else more.Add("~shared"); } }
            if (!open) return; if (Btn(new Rect(r.x + 10, r.y + 48, r.width - 20, 36), "Finish this caliber to change these")) { FinishCal(); return; }
            float y = r.y + 92; foreach (var o in l) { var q = new Rect(r.x + 10, y, r.width - 20, 36); y += 40; if (!clip.Overlaps(q)) continue; Box_(q, cRow); GUI.Label(new Rect(q.x + 12, q.y, q.width - 170, q.height), "<color=#ada69c>" + o.Name + "</color>", gMidPlain); var v = o.E.BoxedValue; GUI.Label(new Rect(q.xMax - 160, q.y, 148, q.height), "<color=#ada69c>" + (v is float f ? Unit(o.E, f, acc_(o.E, f)) : Said_(v)) + "</color>", gRightS); }
        }
        static GUIStyle gTinyL_; static GUIStyle gTinyL { get { if (gTinyL_ == null) gTinyL_ = new GUIStyle(gMidPlain) { fontSize = 14 }; return gTinyL_; } }
        static string First(string s) { int d = s.IndexOf(". ", StringComparison.Ordinal); return d > 0 ? s.Substring(0, d + 1) : s; }
        static string Nice(float f) => Mathf.Abs(f) >= 100f ? f.ToString("0") : Mathf.Abs(f) < 0.1f && f != 0f ? f.ToString("0.####") : f.ToString("0.##");
        static string Unit(ConfigEntryBase e, float f, float max)
        {
            string k = e.Definition.Key; if (k == "Shot hole size (m)") return Nice(f / 0.02f);
            if (RangeWiden.Old.TryGetValue(e, out var om)) max = om;
            if (k.Contains("(m)")) return max <= 1.01f ? Nice(f * 100f) + " cm" : Nice(f) + " m";
            if (k.Contains("(cm)")) return Nice(f) + " cm"; if (k.Contains("(mm)")) return Nice(f) + " mm"; if (k.Contains("(ms)")) return Nice(f) + " ms"; if (k.Contains("(m/s)")) return Nice(f) + " m/s";
            if (k.Contains("(s)") || k.ToLowerInvariant().Contains("seconds")) return Nice(f) + " s"; if (k.Contains("(J)")) return Nice(f) + " J"; if (k.Contains("degrees")) return Nice(f) + " deg";
            if (max <= 1.01f && (k.ToLowerInvariant().Contains("chance") || k.Contains("share"))) return Mathf.RoundToInt(f * 100f) + "%";
            return Nice(f);
        }
        static float Step(float min, float max) { float s = max - min; return s <= 0.05f ? 0.0005f : s <= 0.3f ? 0.005f : s <= 1.01f ? 0.01f : s <= 10.01f ? 0.05f : s <= 100.01f ? 0.5f : 1f; }
        static void Touched(Row_ o, bool drag) { last = o; var s = SceneOf(o.Scene); if (s != null && s != scene && o.Page != "start" || s != null && page.Id == "start" && s != scene) SetScene(o.Scene); EndCompareQuiet(); Preview(o.Key, drag); }
        static void EndCompareQuiet() { if (compare != 0) { compare = 0; queue.Clear(); if (scene != null) cDist = scene.Dist; } }

        static float Slide_(Rect r, Row_ o, float v, float min, float max, float def, float step)
        {
            const float ends = 128f; var lo = new Rect(r.x, r.y + 1, 78, 32); var hi = new Rect(r.xMax - 78, r.y + 1, 78, 32); var t = new Rect(r.x + ends + 18, r.y, r.width - 2 * ends - 36, r.height);
            if (Btn(new Rect(lo.xMax + 6, r.y + 1, 36, 32), "<b>-</b>")) return Mathf.Clamp(Mathf.Round((v - step) / step) * step, min, max); if (Btn(new Rect(hi.x - 42, r.y + 1, 36, 32), "<b>+</b>")) return Mathf.Clamp(Mathf.Round((v + step) / step) * step, min, max);
            bool world = !string.IsNullOrEmpty(o.Scene) && o.Scene != "none" && !(same && (SceneOf(o.Scene)?.Body ?? false));
            if (Word(lo, o.Lo, world)) Peek(o.E, As(o.E, min), o.Lo); if (Word(hi, o.Hi, world)) Peek(o.E, As(o.E, max), o.Hi);
            float k = max > min ? Mathf.Clamp01((v - min) / (max - min)) : 0f, cy = t.center.y;
            Box_(new Rect(t.x - 6, cy - 7, t.width + 12, 14), cDark); Fill(new Rect(t.x, cy - 4, t.width * k, 8), cBlood);
            float dk = max > min ? (def - min) / (max - min) : 0f; if (dk >= 0f && dk <= 1f) Fill(new Rect(t.x + t.width * dk - 1, cy - 10, 2, 20), new Color(0.75f, 0.72f, 0.67f, 0.7f));
            bool mine = dragKey == o.Key + o.Page; Dot(new Vector2(t.x + t.width * k, cy), mine ? 34 : 30, cText); Dot(new Vector2(t.x + t.width * k, cy), 12, cBlood);
            var ev = Event.current; var grab = new Rect(t.x - 17, t.y - 6, t.width + 34, t.height + 12);
            if (GUI.enabled && ev.type == EventType.MouseDown && ev.button == 0 && Over(grab) && !(presetList && !inPresets)) { StopPeek(); dragKey = o.Key + o.Page; mine = true; GUI.FocusControl(null); }
            if (mine && (ev.type == EventType.MouseDown || ev.type == EventType.MouseDrag))
            {
                float nv = min + Mathf.Clamp01((ev.mousePosition.x - t.x) / t.width) * (max - min); nv = Mathf.Clamp(Mathf.Round(nv / step) * step, min, max);
                if (Mathf.Abs(ev.mousePosition.x - (t.x + t.width * dk)) < 6f) nv = def;
                ev.Use(); return nv;
            }
            return v;
        }
        static object As(ConfigEntryBase e, float f) => e.BoxedValue is int ? (object)Mathf.RoundToInt(f) : f;
        static bool Word(Rect r, string s, bool can) { bool h = can && Over(r); if (can) Box_(r, h ? cLine : new Color(1f, 1f, 1f, 0.05f)); GUI.Label(r, s, gCentreS); return can && Click(r); }
        static GUIStyle gCentreS_; static GUIStyle gCentreS { get { if (gCentreS_ == null) gCentreS_ = new GUIStyle(gCentre) { fontSize = 14 }; return gCentreS_; } }
        static void Choose(Rect r, Row_ o, object[] vals, object cur)
        {
            int at = Array.FindIndex(vals, x => Equals(x, cur)), n = vals.Length;
            if (n <= 4) { float w = (r.width - 6f * (n - 1)) / n; for (int i = 0; i < n; i++) if (Btn(new Rect(r.x + i * (w + 6), r.y, w, r.height), Words(vals[i]), i == at) && i != at) { Write_(o.E, vals[i]); Touched(o, false); } return; }
            if (Btn(new Rect(r.x, r.y, 40, r.height), "<")) { Write_(o.E, vals[(Mathf.Max(0, at) + n - 1) % n]); Touched(o, false); }
            Box_(new Rect(r.x + 46, r.y, r.width - 92, r.height), cDark); GUI.Label(new Rect(r.x + 46, r.y, r.width - 92, r.height), Words(cur) + $"   <color=#ada69c>{at + 1} of {n}</color>", gCentre);
            if (Btn(new Rect(r.xMax - 40, r.y, 40, r.height), ">")) { Write_(o.E, vals[(at + 1) % n]); Touched(o, false); }
        }
        static string Words(object v)
        {
            string s = v?.ToString() ?? ""; if (!(v is Enum)) return s; var b = new System.Text.StringBuilder();
            for (int i = 0; i < s.Length; i++) { if (i > 0 && char.IsUpper(s[i]) && !char.IsUpper(s[i - 1])) { b.Append(' '); b.Append(char.ToLowerInvariant(s[i])); } else b.Append(s[i]); }
            return b.ToString();
        }

        const float RoomH = 134f;
        static void RoomPicks(Rect r)
        {
            GUI.Label(new Rect(r.x, r.y, r.width, 26), "Pick a room", gMid); int n = RoomLook.RoomNames.Length; float w = (r.width - 12) / 3f;
            for (int i = 0; i < n; i++)
            {
                var b = new Rect(r.x + (i % 3) * (w + 6), r.y + 32 + (i / 3) * 42, w, 36); string nm = RoomLook.RoomNames[i];
                if (Btn(b, nm, Plugin.RangeRoom.Value == nm)) { Set(Plugin.RangeRoom, nm); Set(Plugin.RangeWalls, "As the room"); Set(Plugin.RangeFloor, "As the room"); Set(Plugin.RangeCeiling, "As the room"); if (scene != null) wantAt = Time.unscaledTime + 0.4f; }
            }
        }

        static readonly (string cal, string name)[] bullets = { ("Caliber9x19PARA", "Pistol 9 mm"), ("Caliber545x39", "Rifle 5.45"), ("Caliber762x54R", "Big rifle"), ("Caliber86x70", "Sniper .338"), ("Caliber127x99", ".50"), ("Caliber12g", "Shotgun") };
        static void Right(Rect r)
        {
            Box_(r, cPanel); var i = new Rect(r.x + 12, r.y + 10, r.width - 24, r.height - 20);
            if (!Range.Active) { NoRange(i); return; }
            if (scene == null) return;
            bool wait = wantAt >= 0f && scene.Again <= 0f;
            GUI.Label(new Rect(i.x, i.y, i.width - 250, 28), "LIVE  <color=#ada69c>" + (last != null && last.Scene == scene.Id ? last.Name + "  on  " : "") + scene.Title + "</color>", gMid);
            GUI.Label(new Rect(i.xMax - 330, i.y, 330, 28), wait ? "<color=#f2b047>Making it with your setting...</color>" : compare > 0 ? "<color=#8fd694>Comparing</color>" : "<color=#8fd694>Showing your setting</color>", gRightS);
            float helpH = 200f, barH = 154f, ph = Mathf.Min(i.height - 34 - helpH - barH - 24, i.width * 0.66f); var pic = new Rect(i.x, i.y + 32, i.width, ph);
            if (Two) { float hw = (pic.width - 8) * 0.5f; View_(new Rect(pic.x, pic.y, hw, ph), TestRoom.Rt, 0, "ENTRY WOUND"); View_(new Rect(pic.x + hw + 8, pic.y, hw, ph), TestRoom.Rt2, 1, "EXIT WOUND"); }
            else View_(pic, TestRoom.Rt, 0, null);
            if (calEdit != null) { var b = new Rect(pic.center.x - 170, pic.yMax - 44, 340, 34); Box_(b, cOwn); GUI.Label(b, "Testing " + CalSay(calEdit) + " only", gCentreB); }
            else if (scene.Body && last != null && last.Scene == scene.Id && CalOwn.Has(CurCal, last.E))
            {
                var b = new Rect(pic.center.x - 330, pic.yMax - 52, 660, 44); Box_(b, cOwn); GUI.Label(new Rect(b.x + 12, b.y, 500, 44), "<b>" + CalSay(CurCal) + "</b> has its own value for this. It ignores the general one.", gTinyL); if (Btn(new Rect(b.xMax - 142, b.y + 4, 136, 36), "Edit this bullet")) StartCal(CurCal);
            }
            if (picking) { var b = new Rect(pic.center.x - 190, pic.y + 12, 380, 34); Box_(b, cChanged); GUI.Label(b, "<color=#1a1512><b>Click on the body where the shot should go</b></color>", gCentre); }
            else if (peekE != null && peekText.Length > 0) { var b = new Rect(pic.center.x - 190, pic.y + 12, 380, 34); Box_(b, cChanged); GUI.Label(b, $"<color=#1a1512><b>Only showing: {peekText}. Your setting comes back.</b></color>", gCentre); }
            else if (wait && scene.Body && !AnyFresh) { var b = new Rect(pic.center.x - 130, pic.y + 12, 260, 32); Box_(b, new Color(0f, 0f, 0f, 0.75f)); GUI.Label(b, "Getting a fresh dummy...", gCentre); }
            float y = pic.yMax + 8;
            Tools(new Rect(i.x, y, i.width, barH)); y += barH + 6; var low = new Rect(i.x, y, i.width, i.yMax - y); if (drawer.Length > 0) Drawer(low); else Explain(low);
        }
        static bool AnyFresh { get { for (int i = 0; i < Dummy.Count; i++) if (FreshAt(i)) return true; return false; } }
        static void Bounds_(ConfigEntryBase e, out object lo, out object hi)
        {
            lo = hi = e.BoxedValue; var acc = e.Description?.AcceptableValues;
            if (acc is AcceptableValueRange<float> f) { lo = f.MinValue; hi = RangeWiden.Old.TryGetValue(e, out var o) ? Mathf.Max(o, (float)e.BoxedValue) : f.MaxValue; }
            else if (acc is AcceptableValueRange<int> i) { lo = i.MinValue; hi = i.MaxValue; }
        }

        static void View_(Rect r, RenderTexture t, int which, string label)
        {
            Fill(r, cDark); if (t != null) GUI.DrawTexture(r, t, ScaleMode.ScaleAndCrop, false);
            var e = Event.current;
            if (r.Contains(e.mousePosition) && !(presetList && !inPresets))
            {
                if (picking && e.type == EventType.MouseDown && e.button == 0) { PickOn(which, r, e.mousePosition); e.Use(); }
                else if (e.type == EventType.MouseDrag && dragKey == null) { if (which == 1) { cYaw2 += e.delta.x * 0.35f; cPitch2 = Mathf.Clamp(cPitch2 + e.delta.y * 0.35f, -10f, 88f); } else { cYaw += e.delta.x * 0.35f; cPitch = Mathf.Clamp(cPitch + e.delta.y * 0.35f, -10f, 88f); } e.Use(); }
                else if (e.type == EventType.ScrollWheel) { if (which == 1) cDist2 = Mathf.Clamp(cDist2 + e.delta.y * 0.05f, 0.35f, 6.5f); else cDist = Mathf.Clamp(cDist + e.delta.y * 0.05f, 0.35f, 6.5f); e.Use(); }
            }
            if (label != null) { var b = new Rect(r.x + 8, r.y + 8, 176, 26); Box_(b, new Color(0f, 0f, 0f, 0.7f)); GUI.Label(b, label, gCentreS); }
            if (scene.Body && scene.Split && compare == 0 && PartWord(PartOf(scene)) != "Head")
            {
                bool b = which == 1; float d = b ? holeOut : holeIn; Vector3 w = b ? atOut : atIn;
                if (d > 0.001f && OnPicture(which, r, w, out var p, out var ppm))
                {
                    float px = Mathf.Max(8f, d * ppm * 0.5f); var tag = new Rect(p.x + px + 26, p.y - 46, 88, 26); if (tag.xMax > r.xMax - 6) tag.x = p.x - px - 26 - 88;
                    Fill(new Rect(p.x - px, p.y + px + 6, px * 2f, 2), cChanged); Fill(new Rect(p.x - px, p.y + px + 1, 2, 12), cChanged); Fill(new Rect(p.x + px - 2, p.y + px + 1, 2, 12), cChanged);
                    Box_(tag, new Color(0f, 0f, 0f, 0.75f)); GUI.Label(tag, $"<color=#f2b047><b>{d * 100f:0.0} cm</b></color>", gCentre);
                }
            }
            if (compare > 0) for (int k = 0; k < 3; k++) if (OnPicture(which, r, cmpAt[k] + (scene.Id == "pool" ? new Vector3(0f, 0f, 0.75f) : new Vector3(0f, 0.75f, 0f)), out var p, out _)) { var tag = new Rect(p.x - 90, p.y - 17, 180, 34); Box_(tag, k == 1 ? cBlood : new Color(0f, 0f, 0f, 0.78f)); GUI.Label(tag, (k == 0 ? cmpLo : k == 1 ? "Yours" : cmpHi) + "  " + cmpSay[k], gCentreB); }
            if (!scene.Body && which == 0 && lookSet && OnPicture(which, r, look, out _, out var pm) && pm > 1f)
            {
                float m = pm < r.width * 0.45f ? 1f : pm * 0.5f < r.width * 0.45f ? 0.5f : 0.1f, px = m * pm; var a = new Vector2(r.xMax - 18 - px, r.yMax - 16);
                Fill(new Rect(a.x - 1, a.y - 1, px + 2, 5), new Color(0f, 0f, 0f, 0.7f)); Fill(new Rect(a.x, a.y, px, 3), Color.white); Fill(new Rect(a.x, a.y - 7, 3, 17), Color.white); Fill(new Rect(a.x + px - 3, a.y - 7, 3, 17), Color.white);
                GUI.Label(new Rect(a.x + px * 0.5f - 60, a.y - 28, 120, 24), m == 1f ? "<b>1 metre</b>" : m == 0.5f ? "<b>50 cm</b>" : "<b>10 cm</b>", gCentreS);
            }
            if (which == 0 && calEdit == null) GUI.Label(new Rect(r.x + 10, r.yMax - 24, 330, 20), "<color=#ddd6ca>Drag to look around, wheel to zoom</color>", gTiny);
        }

        static void Explain(Rect r)
        {
            var o = dragKey != null ? last : hover ?? last; Box_(r, cRow); var i = new Rect(r.x + 14, r.y + 10, r.width - 28, r.height - 18);
            bool hole = scene.Id == "hole_chest" || scene.Id == "limb_shot" || scene.Id == "hole_repeat" || scene.Id == "hole_belly"; float gw = hole ? Mathf.Min(360f, i.width * 0.42f) : 0f; float tw = i.width - gw - (hole ? 16 : 0);
            if (o == null) { GUI.Label(new Rect(i.x, i.y, tw, 26), "What you see", gMid); GUI.Label(new Rect(i.x, i.y + 32, tw, 80), scene.Watch + "\n\nMove a slider and the picture follows. Click the word at either end of a slider to see that end for a moment.", gText); }
            else
            {
                GUI.Label(new Rect(i.x, i.y, tw, 26), o.Name, gMid); float h = gText.CalcHeight(new GUIContent(o.Help), tw); GUI.Label(new Rect(i.x, i.y + 30, tw, h), o.Help, gText);
                string d = $"Default: {Said(o.E)}.   In F12: section {o.E.Definition.Section.Split('.')[0]}, \"{o.Key}\""; float dh = gTiny.CalcHeight(new GUIContent(d), tw);
                if (i.y + 34 + h + dh < i.yMax + 6) GUI.Label(new Rect(i.x, i.y + 36 + h, tw, dh + 4), d, gTiny);
                if (unseen == null) unseen = new HashSet<string>(StudioRows.Unseen);
                if (unseen.Contains(o.Key) && scene.Id == o.Scene) GUI.Label(new Rect(i.x, i.y + 46 + h + dh, tw, 48), "<color=#f2b047>The picture above hardly changes with this one. You notice it in a raid.</color>", gText);
            }
            if (hole) HoleDrawing(new Rect(i.xMax - gw, i.y, gw, i.height));
        }
        static HashSet<string> unseen;
        static string Said(ConfigEntryBase e) { var v = e.DefaultValue; return v is float f ? Unit(e, f, e.Description?.AcceptableValues is AcceptableValueRange<float> r ? r.MaxValue : 10f) : Said_(v); }
        static string Said_(object v) => v is bool b ? (b ? "on" : "off") : v is float f ? Nice(f) : Words(v);

        static void HoleDrawing(Rect r)
        {
            GUI.Label(new Rect(r.x, r.y, r.width, 20), "SIZE OF THE HOLES, NEXT TO A COIN", gHead);
            if (Event.current.type != EventType.Repaint) return;
            if (!HolesNow(out var a, out var b)) { GUI.Label(new Rect(r.x, r.y + 30, r.width, 60), "In this damage mode the wounds are painted, not cut.", gSmall); return; }
            const float coin = 0.023f; float cy = r.y + 76f, px = Mathf.Min(1500f, 84f / Mathf.Max(b, coin)); float x1 = r.x + r.width * 0.17f, x2 = r.x + r.width * 0.5f, x3 = r.x + r.width * 0.84f;
            var flesh = new Color(0.42f, 0.10f, 0.09f); int n = 14; float ra = a * px * 0.5f, rb = b * px * 0.5f;
            for (int k = 0; k < n; k++) { float t = (k + 0.5f) / n, h = Mathf.Lerp(ra, rb, t) * 2f; Fill(new Rect(Mathf.Lerp(x1, x2, (float)k / n), cy - h * 0.5f, (x2 - x1) / n + 1, h), new Color(flesh.r, flesh.g, flesh.b, 0.35f)); }
            foreach (var (x, rad) in new[] { (x1, ra), (x2, rb) }) { Dot(new Vector2(x, cy), rad * 2f + 6f, cBlood); Dot(new Vector2(x, cy), rad * 2f, cDark); }
            Dot(new Vector2(x3, cy), coin * px, new Color(0.80f, 0.62f, 0.30f)); Dot(new Vector2(x3, cy), coin * px * 0.8f, new Color(0.88f, 0.72f, 0.40f));
            void L(float x, string s) => GUI.Label(new Rect(x - 66, r.yMax - 44, 132, 42), s, gCentre);
            L(x1, $"In\n<b>{a * 100f:0.0} cm</b>"); L(x2, $"Out\n<b>{b * 100f:0.0} cm</b>"); L(x3, "Coin\n2.3 cm");
        }

        static void NoRange(Rect i)
        {
            GUI.Label(new Rect(i.x, i.y, i.width, 34), "The live picture is in the test range", gBig);
            GUI.Label(new Rect(i.x, i.y + 46, Mathf.Min(560, i.width), 120), "Every setting works here too. To see what it does while you change it, go to the test range: main menu, BLOOD TEST RANGE (or the button below when you are in the hideout).", gText);
            if (Range.InHideout && Btn(new Rect(i.x, i.y + 140, 240, 42), "Go to the test range", strong: true)) { Show(false); Range.GoNow(); }
            var o = hover ?? last; if (o != null) { GUI.Label(new Rect(i.x, i.y + 220, i.width, 28), o.Name, gMid); GUI.Label(new Rect(i.x, i.y + 252, Mathf.Min(620, i.width), 160), o.Help, gText); }
        }

        static void OpenStudio(bool on)
        {
            if (on)
            {
                MapStudio(); hover = null; picking = false; aimWait = null; wantFire = false; freshDummy = true; partIx = shotPart == Picked ? Picked : 2;
                if (aimTrip) { aimTrip = false; Spray.SameSeed = sSeed; wantAt = -1f; AimCam(); }
                else { last = null; if (scene != null) { wantAt = Time.unscaledTime + 0.2f; if (scene.Again > 0f) Slow(true); } }
            }
            else { if (!aimTrip) FinishCal(false); picker = 0; drawer = ""; picking = false; shootNow = false; EndCompare(); StopPeek(); queue.Clear(); dragKey = null; presetList = false; Dummy.KillNext = false; slow = false; Spray.RunRush = 1f; Spray.SameSeed = 0; }
        }
    }
}
