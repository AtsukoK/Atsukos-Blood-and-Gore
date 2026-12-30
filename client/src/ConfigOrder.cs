using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Configuration;

namespace Atsuko.BloodFlow
{
    internal static class ConfigOrder
    {
        static readonly Regex Num = new Regex(@"\d+");

        static string Key(string section)
        {
            string s = section ?? "";
            if (s == QuickF12.Section) return "";
            if (s.StartsWith("0.", StringComparison.Ordinal)) s = " " + s;
            return Num.Replace(s, m => m.Value.PadLeft(6, '0'));
        }

        internal static void Sort(ConfigFile cfg)
        {
            Layout.Move(cfg);
            try
            {
                var prop = typeof(ConfigFile).GetProperty("Entries", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (!(prop?.GetValue(cfg, null) is Dictionary<ConfigDefinition, ConfigEntryBase> entries)) { Plugin.Log.LogWarning("[Blood & Gore] F12 order: config entry list not found"); return; }
                object ioLock = typeof(ConfigFile).GetField("_ioLock", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(cfg) ?? new object();
                lock (ioLock)
                {
                    var sorted = entries.Select((kv, i) => (kv, i))
                        .OrderBy(x => Key(x.kv.Key.Section), StringComparer.Ordinal)
                        .ThenBy(x => x.i)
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
