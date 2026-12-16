using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;

namespace Atsuko.BloodFlow
{
    // 1.2.79 (user: a quick access menu in F12 too, the most used switches, at the top): section "0. Quick access" holds a copy of
    // every QUICK SETTINGS row of the hit designer (Designer.QuickRows: the same list). Each copy is tied to its real setting both
    // ways (change either, both change; presets and the designer move the copy too). The real setting is the one that counts and is
    // saved in presets; the copies are left out of presets and the designer's lists.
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
