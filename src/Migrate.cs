using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;

namespace Atsuko.BloodFlow
{
    // 1.0.0: Atsuko's Blood Flow + Atsuko's Gore became one plugin (atsuko.bloodandgore.cfg). Once, the values the user had in the two
    // old files are copied over: section "Blood X" <- atsuko.bloodflow.cfg [X], section "Gore X" <- atsuko.gore.cfg [X], same key.
    internal static class Migrate
    {
        internal static void FromOldFiles(ConfigFile cfg)
        {
            try
            {
                var bf = Read(Path.Combine(BepInEx.Paths.ConfigPath, "atsuko.bloodflow.cfg"));
                var gore = Read(Path.Combine(BepInEx.Paths.ConfigPath, "atsuko.gore.cfg"));
                if (bf == null && gore == null) { Plugin.Log.LogInfo("[Blood & Gore] no old settings files to copy from"); return; }
                int done = 0, missing = 0;
                var entries = new List<KeyValuePair<ConfigDefinition, ConfigEntryBase>>(cfg);
                foreach (var kv in entries)
                {
                    string sec = Layout.OldSection(kv.Key) ?? kv.Key.Section;   // 1.0.99: the section it had in the old files' time
                    Dictionary<string, string> src = null; string old = null;
                    if (sec.StartsWith("Blood ")) { src = bf; old = sec.Substring(6); }
                    else if (sec.StartsWith("Gore ")) { src = gore; old = sec.Substring(5); }
                    if (src == null) continue;
                    if (src.TryGetValue(old + "\n" + kv.Key.Key, out var val))
                    {
                        try { kv.Value.SetSerializedValue(val); done++; }
                        catch (Exception e) { Plugin.Log.LogWarning($"[Blood & Gore] could not copy [{sec}] {kv.Key.Key} = {val}: {e.Message}"); }
                    }
                    else missing++;
                }
                cfg.Save();
                Plugin.Log.LogInfo($"[Blood & Gore] copied {done} settings from the old Blood Flow / Gore files ({missing} new or renamed ones keep their defaults)");
            }
            catch (Exception e) { Plugin.Log.LogError("[Blood & Gore] copying old settings: " + e); }
        }

        // section + "\n" + key -> value, as written in a BepInEx config file
        static Dictionary<string, string> Read(string path)
        {
            if (!File.Exists(path)) return null;
            var d = new Dictionary<string, string>();
            string sec = "";
            foreach (var raw in File.ReadAllLines(path))
            {
                var l = raw.Trim();
                if (l.Length == 0 || l.StartsWith("#")) continue;
                if (l.StartsWith("[") && l.EndsWith("]")) { sec = l.Substring(1, l.Length - 2).Trim(); continue; }
                int eq = l.IndexOf('=');
                if (eq <= 0) continue;
                d[sec + "\n" + l.Substring(0, eq).Trim()] = l.Substring(eq + 1).Trim();
            }
            return d;
        }
    }
}
