using System;
using System.IO;
using BepInEx.Configuration;

namespace Atsuko.BloodFlow
{
    internal static class NewDefaults
    {
        static int moved;
        static void Move<T>(ConfigEntry<T> e, T old)
        {
            if (e == null || !Equals(e.Value, old)) return;
            e.Value = (T)e.DefaultValue; moved++;
        }

        internal static void Apply(ConfigFile cfg)
        {
            Run(cfg, "Atsuko.BloodAndGore.defaults-1.3.done", "1.2.91.24", All);
            Run(cfg, "Atsuko.BloodAndGore.defaults-1.3.0.done", "1.3.0", Release130);
            Run(cfg, "Atsuko.BloodAndGore.defaults-1.3.9.6.done", "1.3.9.6", Release1396);
        }

        static void Release1396()
        {
            Move(Atsuko.Gore.Plugin.Wounds, Atsuko.Gore.Plugin.WoundMode.PaintThenCut);
            Move(Atsuko.Gore.Plugin.FullInsides, false);
            Move(Atsuko.Gore.Plugin.RimPhoto, false);
            Move(Atsuko.Gore.Plugin.RimSheet, "Sheet 1 torn and fat_bigrow2");
            Move(Atsuko.Gore.Plugin.SkinPaint, false);
            Move(Atsuko.Gore.Plugin.VoxelWounds, false);
            Move(Atsuko.Gore.Plugin.NewWounds, true);
            Move(Atsuko.Gore.Plugin.CutHoleScale, 0.8f);
            Move(Atsuko.Gore.Plugin.SolidBody, false);
            Move(Atsuko.Gore.Plugin.LayerBody, false);
        }

        static void Release130()
        {
            Move(Atsuko.Gore.Plugin.ShaderHoles, false);
            Move(Atsuko.Gore.Plugin.RimDark, false);
            Move(Atsuko.Gore.Plugin.GoreShadows, true);
        }

        static void Run(ConfigFile cfg, string file, string ver, Action set)
        {
            moved = 0;
            string mark = Path.Combine(BepInEx.Paths.ConfigPath, file);
            if (File.Exists(mark)) return;
            bool save = cfg.SaveOnConfigSet; cfg.SaveOnConfigSet = false;
            try
            {
                set();
                cfg.Save();
                File.WriteAllText(mark, "Blood & Gore " + ver + ": settings still on their old default moved to the new defaults once (" + moved + " moved). Delete this file to run it again.");
                Plugin.Log.LogInfo($"[Blood & Gore] new defaults {ver}: {moved} settings moved from their old default, your own values kept");
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[Blood & Gore] new defaults: " + ex.Message); }
            finally { cfg.SaveOnConfigSet = save; }
        }

        static void All()
        {
            Move(Plugin.BloodDries, true);
            Move(Plugin.Footprints, false);
            Move(Plugin.SlashHead, true);
            Move(Plugin.SlashFrom, 3f);
            Move(Plugin.SlashBend, 1f);
            Move(Plugin.SlashShare, 0.97f);
            Move(Atsuko.Gore.Plugin.MaxHoles, 40);
            Move(Atsuko.Gore.Plugin.SyncRate, 20f);
            Move(Atsuko.Gore.Plugin.SyncDelay, 0.1f);
            Move(Atsuko.Gore.Plugin.PaintCutLevel, 1.7f);
            Move(Atsuko.Gore.Plugin.ShapedMeat, false);
            Move(Atsuko.Gore.Plugin.RimBurst, 0f);
            Move(Atsuko.Gore.Plugin.HeadThrough, true);
            Move(Atsuko.Gore.Plugin.HeadShell, 0.01f);
            Move(Plugin.CrowdLimit, 12);
            Move(Plugin.BodyResolution, 1024);
            Move(Plugin.DarkFleshAmount, 0.7f);
            Move(Plugin.ExitAlways, true);
            Move(Plugin.FleshAmount, 1f);
            Move(Plugin.Squibs, true);
            Move(Plugin.WoundSize, 1f);
            Move(Plugin.ImpactLib, "");
        }
    }
}
