using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.0.66: presets. A preset is a plain text file in BepInEx/config/Atsuko.BloodAndGore presets/<name>.cfg with one
    // "[Section] Key = value" line per setting (BepInEx's own text form of each value), so presets can be shared and edited.
    // "Default" is built in: loading it is the same as Reset all to defaults.
    // The controls are buttons drawn by this mod (F12 and Atsuko's VR Mod Settings both show them). In VR nothing can be typed,
    // so a new preset is named "Preset N" unless a name was typed into "New preset name" in F12 first.
    // Left out of presets and of the reset: this section, the internal "Settings copied from the old files" flag, the Atsuko mode
    // cheat (presets never switch it on) and the one-shot Test switches.
    internal static class Presets
    {
        const string Section = "0. Presets";
        const string BuiltIn = "Default";
        static ConfigFile cfg;
        static string dir;
        static ConfigEntry<string> selected, newName;
        static List<string> names = new List<string>();
        static string status = "";
        static float confirmUntil; static string confirming;

        internal sealed class ConfigurationManagerAttributes
        {
            public Action<ConfigEntryBase> CustomDrawer;
            public int? Order;
            public bool? HideDefaultButton;
            public bool? HideSettingName;
            public bool? Browsable;
            public bool? ReadOnly;
        }

        internal static void Init(ConfigFile config)
        {
            cfg = config;
            dir = Path.Combine(BepInEx.Paths.ConfigPath, "Atsuko.BloodAndGore presets");
            selected = cfg.Bind(Section, "Preset", BuiltIn, new ConfigDescription(
                "The preset picked with < and >. Load (press twice) puts its settings in place of yours: save yours as a preset first if you want to keep them. " +
                "Presets are text files in BepInEx/config/Atsuko.BloodAndGore presets.",
                null, new ConfigurationManagerAttributes { CustomDrawer = DrawPick, Order = 100, HideDefaultButton = true }));
            cfg.Bind(Section, "Save", "", new ConfigDescription(
                "Save as new preset: your current settings become a new preset (named from New preset name, else Preset 1, 2...). " +
                "Save over: writes your current settings into the picked preset. Delete: removes the picked preset (press twice).",
                null, new ConfigurationManagerAttributes { CustomDrawer = DrawSave, Order = 90, HideDefaultButton = true }));
            cfg.Bind(Section, "Reset", "", new ConfigDescription(
                "Every setting of this mod back to its default (press twice). Same as loading the Default preset.",
                null, new ConfigurationManagerAttributes { CustomDrawer = DrawReset, Order = 80, HideDefaultButton = true }));
            newName = cfg.Bind(Section, "New preset name", "", new ConfigDescription(
                "Optional, type it in F12: the name the next Save as new preset uses. Empty = Preset 1, Preset 2...",
                null, new ConfigurationManagerAttributes { Order = 70 }));
            Rescan();
            if (!names.Contains(selected.Value)) selected.Value = BuiltIn;
        }

        // ---------- drawers (only GUILayout Button / Label: the VR panel copies those) ----------
        // 1.1.26 hit designer panel
        internal static List<string> Names { get { Rescan(); return names; } }
        internal static string Current => selected != null ? selected.Value : BuiltIn;
        internal static string Status => status;
        internal static void Pick(string name) { if (selected == null) return; selected.Value = name; confirming = null; Load(name); }
        internal static void SaveAs(string name) { if (newName == null) return; newName.Value = name ?? ""; SaveNew(); }
        internal static void SaveCurrent() => SaveOver();
        internal static bool IsBuiltIn(string name) => name == BuiltIn;

        static void DrawPick(ConfigEntryBase _)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("<", GUILayout.ExpandWidth(false))) Step(-1);
            GUILayout.Label(selected.Value, GUILayout.ExpandWidth(true));
            if (GUILayout.Button(">", GUILayout.ExpandWidth(false))) Step(1);
            if (GUILayout.Button(Asking("load") ? "Sure? Load" : "Load", GUILayout.ExpandWidth(false)) && Confirm("load")) Load(selected.Value);
            GUILayout.EndHorizontal();
        }

        static void DrawSave(ConfigEntryBase _)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Save as new preset", GUILayout.ExpandWidth(true))) SaveNew();
            if (GUILayout.Button("Save over this one", GUILayout.ExpandWidth(true))) SaveOver();
            if (GUILayout.Button(Asking("delete") ? "Sure? Delete" : "Delete", GUILayout.ExpandWidth(true))) Delete();
            GUILayout.EndHorizontal();
        }

        static void DrawReset(ConfigEntryBase _)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Asking("reset") ? "Sure? Reset" : "Reset all to defaults", GUILayout.ExpandWidth(true))) Reset();
            GUILayout.Label(status, GUILayout.ExpandWidth(true));
            GUILayout.EndHorizontal();
        }

        static bool Asking(string what) => confirming == what && Time.realtimeSinceStartup < confirmUntil;
        static bool Confirm(string what)
        {
            if (Asking(what)) { confirming = null; return true; }
            confirming = what; confirmUntil = Time.realtimeSinceStartup + 4f;
            Say("Press again to " + what);
            return false;
        }

        static void Say(string s) { status = s; Plugin.Log.LogInfo("[Presets] " + s); }

        // ---------- actions ----------
        static void Step(int by)
        {
            Rescan();
            int i = names.IndexOf(selected.Value);
            selected.Value = names[((i < 0 ? 0 : i + by) % names.Count + names.Count) % names.Count];
            status = ""; confirming = null;
        }

        static void Rescan()
        {
            var list = new List<string>();
            try { if (Directory.Exists(dir)) list.AddRange(Directory.GetFiles(dir, "*.cfg").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n, StringComparer.OrdinalIgnoreCase)); }
            catch (Exception e) { Plugin.Log.LogWarning("[Presets] reading the folder: " + e.Message); }
            list.RemoveAll(n => n.Equals(BuiltIn, StringComparison.OrdinalIgnoreCase));
            list.Insert(0, BuiltIn);
            names = list;
        }

        static bool InPreset(ConfigDefinition d) =>
            d.Section != Section
            && d.Section != QuickF12.Section   // 1.2.79: copies of real settings
            && d.Key != "Settings copied from the old files"
            && d.Key != "Atsuko mode"
            && !d.Key.StartsWith("Test", StringComparison.OrdinalIgnoreCase);

        static IEnumerable<KeyValuePair<ConfigDefinition, ConfigEntryBase>> Entries() =>
            cfg.Where(kv => kv.Value != null && InPreset(kv.Key)).ToList();

        static string PathOf(string name) => Path.Combine(dir, name + ".cfg");

        static void Write(string name)
        {
            Directory.CreateDirectory(dir);
            var lines = new List<string> { "# Atsuko's Blood & Gore preset '" + name + "', saved " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"), "# [Section] Key = value" };
            foreach (var kv in Entries().OrderBy(k => k.Key.Section).ThenBy(k => k.Key.Key))
                lines.Add($"[{kv.Key.Section}] {kv.Key.Key} = {kv.Value.GetSerializedValue()}");
            File.WriteAllLines(PathOf(name), lines);
        }

        static void SaveNew()
        {
            try
            {
                Rescan();
                string name = Clean(newName.Value);
                if (name.Length == 0) { int n = 1; while (names.Any(x => x.Equals("Preset " + n, StringComparison.OrdinalIgnoreCase))) n++; name = "Preset " + n; }
                if (names.Any(x => x.Equals(name, StringComparison.OrdinalIgnoreCase))) { Say($"'{name}' exists: pick it and use Save over this one"); return; }
                Write(name);
                newName.Value = "";
                Rescan();
                selected.Value = name;
                Say($"Saved '{name}'");
            }
            catch (Exception e) { Say("Save failed: " + e.Message); }
        }

        static void SaveOver()
        {
            string name = selected.Value;
            if (name == BuiltIn) { Say("Default can't be changed: use Save as new preset"); return; }
            try { Write(name); Say($"Saved over '{name}'"); }
            catch (Exception e) { Say("Save failed: " + e.Message); }
        }

        static void Delete()
        {
            string name = selected.Value;
            if (name == BuiltIn) { Say("Default can't be deleted"); return; }
            if (!Confirm("delete")) return;
            try { File.Delete(PathOf(name)); Rescan(); selected.Value = BuiltIn; Say($"Deleted '{name}'"); }
            catch (Exception e) { Say("Delete failed: " + e.Message); }
        }

        static void Reset()
        {
            if (!Confirm("reset")) return;
            Apply(e => e.DefaultValue, "defaults");
        }

        static void Load(string name)
        {
            if (name == BuiltIn) { Apply(e => e.DefaultValue, "defaults"); return; }
            var values = new Dictionary<string, string>();
            try
            {
                foreach (var raw in File.ReadAllLines(PathOf(name)))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line[0] != '[') continue;
                    int close = line.IndexOf(']'), eq = line.IndexOf(" = ", StringComparison.Ordinal);
                    if (close < 0 || eq < close) continue;
                    values[line.Substring(1, close - 1) + "\n" + line.Substring(close + 1, eq - close - 1).Trim()] = line.Substring(eq + 3);
                }
            }
            catch (Exception e) { Say($"Load failed: {e.Message}"); return; }
            int set = 0, kept = 0, bad = 0;
            bool save = cfg.SaveOnConfigSet; cfg.SaveOnConfigSet = false;
            try
            {
                foreach (var kv in Entries())
                {
                    // 1.0.99: presets saved before the new F12 layout name the setting's old section
                    if (!values.TryGetValue(kv.Key.Section + "\n" + kv.Key.Key, out var v)
                        && !(Layout.OldSection(kv.Key) is string os && values.TryGetValue(os + "\n" + kv.Key.Key, out v))) { kept++; continue; }   // setting newer than the preset
                    try { kv.Value.SetSerializedValue(v); set++; } catch { bad++; }
                }
            }
            finally { cfg.SaveOnConfigSet = save; cfg.Save(); }
            Say($"Loaded '{name}': {set} settings" + (kept > 0 ? $", {kept} not in it kept as they were" : "") + (bad > 0 ? $", {bad} unreadable" : ""));
        }

        static void Apply(Func<ConfigEntryBase, object> value, string what)
        {
            int n = 0;
            bool save = cfg.SaveOnConfigSet; cfg.SaveOnConfigSet = false;
            try { foreach (var kv in Entries()) { if (kv.Value == Plugin.ImpactLib) continue; kv.Value.BoxedValue = value(kv.Value); n++; } }   // 1.2.26: your impact library stays (it is a library, like the presets)
            finally { cfg.SaveOnConfigSet = save; cfg.Save(); }
            selected.Value = BuiltIn;
            Say($"All {n} settings back to {what}");
        }

        static string Clean(string s)
        {
            s = (s ?? "").Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) s = s.Replace(c.ToString(), "");
            return s.Length > 40 ? s.Substring(0, 40) : s;
        }
    }
}
