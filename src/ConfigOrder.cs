using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Configuration;

namespace Atsuko.BloodFlow
{
    // 1.0.97 (user: the F12 menu is an unstructured mess: presets at the bottom, section numbers all over the place):
    // SPT's ConfigurationManager lists a mod's sections in the order its settings were first made (not by name). Ours are made
    // Blood first, then the Gore part, then "Blood 0. About" and "0. Presets" last, and Gore's sections in code order (3, 1, 7, 6, 4...).
    // So the config's own entry list is put in order once everything is bound: "0. Presets" first, then Blood 0, 1, 2..., then
    // Gore 1, 2, 3... (numbers compared as numbers). The entry objects stay the same; only the list order changes. Settings inside a
    // section are still sorted by name by ConfigurationManager itself. The .cfg file is written in this order too.
    internal static class ConfigOrder
    {
        static readonly Regex Num = new Regex(@"\d+");

        static string Key(string section)
        {
            string s = section ?? "";
            if (s == QuickF12.Section) return "";   // 1.2.79: quick access at the very top
            if (s.StartsWith("0.", StringComparison.Ordinal)) s = " " + s;   // the presets first
            return Num.Replace(s, m => m.Value.PadLeft(6, '0'));
        }

        internal static void Sort(ConfigFile cfg)
        {
            Layout.Move(cfg);   // 1.0.99: values from the old sections first
            try
            {
                var prop = typeof(ConfigFile).GetProperty("Entries", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (!(prop?.GetValue(cfg, null) is Dictionary<ConfigDefinition, ConfigEntryBase> entries)) { Plugin.Log.LogWarning("[Blood & Gore] F12 order: config entry list not found"); return; }
                object ioLock = typeof(ConfigFile).GetField("_ioLock", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(cfg) ?? new object();
                lock (ioLock)
                {
                    var sorted = entries.Select((kv, i) => (kv, i))
                        .OrderBy(x => Key(x.kv.Key.Section), StringComparer.Ordinal)
                        .ThenBy(x => x.i)   // inside a section: as made (ConfigurationManager sorts those by name anyway)
                        .Select(x => x.kv).ToList();
                    bool same = true; int j = 0;
                    foreach (var kv in entries) { if (!ReferenceEquals(kv.Value, sorted[j++].Value)) { same = false; break; } }
                    if (same) return;
                    entries.Clear();
                    foreach (var kv in sorted) entries.Add(kv.Key, kv.Value);
                }
                Plugin.Log.LogInfo("[Blood & Gore] F12 sections put in order: " + string.Join(" | ", entries.Keys.Select(k => k.Section).Distinct()));
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] F12 order: " + e.Message); }
        }
    }
}
