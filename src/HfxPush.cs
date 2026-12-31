using System;
using BepInEx.Configuration;
using HarmonyLib;

namespace Atsuko.BloodFlow
{
    internal static class HfxPush
    {
        internal static ConfigEntry<bool> Off;
        static bool Blocked => Off != null && Off.Value && Plugin.Enabled != null && Plugin.Enabled.Value;

        internal static void Install()
        {
            try
            {
                if (!BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.janky.hollywoodfx")) return;
                var t = ModFind.Type("HollywoodFX.Gore.GoreController");
                var hit = t != null ? AccessTools.DeclaredMethod(t, "ApplyRagdollImpulse") : null;
                var sum = t != null ? AccessTools.DeclaredMethod(t, "CalculateImpactImpulse") : null;
                var h = new Harmony("atsuko.bloodandgore.hfxpush");
                if (hit != null) h.Patch(hit, prefix: new HarmonyMethod(typeof(HfxPush), nameof(Hit)));
                if (sum != null && sum.ReturnType == typeof(float)) h.Patch(sum, prefix: new HarmonyMethod(typeof(HfxPush), nameof(Sum)));
                if (hit == null || sum == null) Plugin.Log.LogWarning("[Blood & Gore] HollywoodFX body push: this HollywoodFX version is different, not (all) turned off");
                else Plugin.Log.LogInfo($"[Blood & Gore] HollywoodFX body push: {(Blocked ? "off" : "on")}");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] HollywoodFX body push: " + e.Message); }
        }
        static bool Hit() => !Blocked;
        static bool Sum(ref float __result) { if (!Blocked) return true; __result = 0f; return false; }
    }
}
