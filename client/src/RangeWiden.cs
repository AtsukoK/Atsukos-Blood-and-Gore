using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;

namespace Atsuko.BloodFlow
{
    internal static class RangeWiden
    {
        static readonly int[] sections = { 2, 3, 4, 5, 6, 7, 8, 9, 10, 12, 13, 14, 15, 16, 17, 18 };
        static readonly string[] skip = { "chance", "share", "odds", "how often", "(0-1)", "opacity", "brightness", "angle", "degree", "squareness", "square on", "tilt", "turn", "skull", "ribcage size", "inside meat", "outer shell", "chip depth", "bulky gear" };
        static readonly string[] want = { "size", "width", "thick", "length", "long", "amount", "how many", "speed", "reach", "strength", "spread", "(m)", "(x)", " x ",
            "radius", "far", "big", "more", "scale", "stretch", "pieces", "drops", "mist", "flow", "pool", "run", "drip", "spray", "splat", "streak", "blood", "push", "fling", "force" };
        static bool done;
        internal static readonly Dictionary<ConfigEntryBase, float> Old = new Dictionary<ConfigEntryBase, float>();

        internal static void Apply()
        {
            if (done || Plugin.Cfg == null || Plugin.RangeStretch == null) return;
            done = true;
            float k = Plugin.RangeStretch.Value;
            if (k <= 1.001f) return;
            FieldInfo accField = typeof(ConfigDescription).GetFields(BindingFlags.Instance | BindingFlags.NonPublic).FirstOrDefault(f => f.FieldType == typeof(AcceptableValueBase));
            if (accField == null) { Plugin.Log.LogWarning("[Blood & Gore] setting ranges: cannot widen (BepInEx field not found)"); return; }
            var widened = new Dictionary<ConfigEntryBase, float>();
            foreach (var kv in Plugin.Cfg)
            {
                var e = kv.Value;
                if (!(e is ConfigEntry<float>) || !(e.Description?.AcceptableValues is AcceptableValueRange<float> r)) continue;
                string sec = kv.Key.Section; int dot = sec.IndexOf('.');
                if (dot <= 0 || !int.TryParse(sec.Substring(0, dot), out int n) || Array.IndexOf(sections, n) < 0) continue;
                string key = kv.Key.Key.ToLowerInvariant();
                if (skip.Any(key.Contains) || !want.Any(key.Contains)) continue;
                if (r.MinValue < 0f || r.MaxValue <= 0f) continue;
                try { accField.SetValue(e.Description, new AcceptableValueRange<float>(r.MinValue, r.MaxValue * k)); widened[e] = r.MaxValue; Old[e] = r.MaxValue; }
                catch { }
            }
            int back = 0;
            try
            {
                var file = Plugin.Cfg.ConfigFilePath;
                if (File.Exists(file))
                {
                    var byKey = widened.Keys.ToDictionary(x => x.Definition.Section + "\n" + x.Definition.Key);
                    string section = "";
                    bool save = Plugin.Cfg.SaveOnConfigSet; Plugin.Cfg.SaveOnConfigSet = false;
                    try
                    {
                        foreach (var raw in File.ReadAllLines(file))
                        {
                            var line = raw.Trim();
                            if (line.StartsWith("[") && line.EndsWith("]")) { section = line.Substring(1, line.Length - 2); continue; }
                            if (line.Length == 0 || line[0] == '#') continue;
                            int eq = line.IndexOf(" = ", StringComparison.Ordinal); if (eq <= 0) continue;
                            if (!byKey.TryGetValue(section + "\n" + line.Substring(0, eq).Trim(), out var e)) continue;
                            if (float.TryParse(line.Substring(eq + 3), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && v > widened[e] + 1e-5f)
                            { e.SetSerializedValue(line.Substring(eq + 3)); back++; }
                        }
                    }
                    finally { Plugin.Cfg.SaveOnConfigSet = save; }
                }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[Blood & Gore] setting ranges: reading values back: " + ex.Message); }
            Plugin.Log.LogInfo($"[Blood & Gore] setting ranges: {widened.Count} size / amount / length settings go up to x{k:0.#} their old top; {back} values above the old top read back from the file");
        }
    }
}
