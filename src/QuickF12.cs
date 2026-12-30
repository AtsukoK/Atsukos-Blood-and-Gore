using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;

namespace Atsuko.BloodFlow
{
    internal static class QuickF12
    {
        internal const string Section = "0. Quick access";
        static readonly HashSet<ConfigEntryBase> done = new HashSet<ConfigEntryBase>();
        static bool busy;

        internal static void Make(ConfigFile cfg)
        {
            int made = 0;
            try
            {
                var rows = Designer.QuickRows();
                int gi = 0, order = 1000;
                var mk = typeof(QuickF12).GetMethod(nameof(Mirror), BindingFlags.Static | BindingFlags.NonPublic);
                foreach (var (group, list) in rows)
                {
                    gi++;
                    foreach (var (e, note) in list)
                    {
                        order--;
                        if (e == null || done.Contains(e)) continue;
                        string key = $"{gi}. {group}: {e.Definition.Key}";
                        mk.MakeGenericMethod(e.SettingType).Invoke(null, new object[] { cfg, e, key, note, order });
                        done.Add(e); made++;
                    }
                }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[Blood & Gore] F12 quick access: " + ex.Message); }
            if (made > 0) Plugin.Log.LogInfo($"[Blood & Gore] F12 quick access: {made} settings ({done.Count} in all)");
        }

        static void Mirror<T>(ConfigFile cfg, ConfigEntryBase realB, string key, string note, int order)
        {
            var real = (ConfigEntry<T>)realB;
            string text = $"{note}.\nThe same setting as \"{real.Definition.Key}\" in [{real.Definition.Section}]: changing one changes the other.";
            string first = real.Description?.Description ?? "";
            if (first.Length > 0) text += "\n\n" + first;
            var copy = cfg.Bind(new ConfigDefinition(Section, key), (T)real.DefaultValue,
                new ConfigDescription(text, real.Description?.AcceptableValues, new Presets.ConfigurationManagerAttributes { Order = order }));
            busy = true; try { copy.Value = real.Value; } finally { busy = false; }
            copy.SettingChanged += (_, __) => { if (busy) return; busy = true; try { real.Value = copy.Value; } finally { busy = false; } };
            real.SettingChanged += (_, __) => { if (busy) return; busy = true; try { copy.Value = real.Value; } finally { busy = false; } };
        }
    }
}
