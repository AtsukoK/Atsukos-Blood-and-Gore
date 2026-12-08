using System;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;

namespace Atsuko.Gore
{
    // Atsuko mode (F12 "0. Atsuko mode"): a testing cheat for your own player only.
    // - can't die: no damage, no lost limbs, no death, no health / energy / water drain (ActiveHealthController)
    // - endless ammo and no malfunctions: before each shot the magazine's top round stack gets one more, so the shot takes nothing
    //   (Player.FirearmController.FireOperationBase.ProcessInventoryOperationsForSingleShot pops the next round from the magazine)
    internal static class AtsukoMode
    {
        static bool On => Plugin.AtsukoMode != null && Plugin.AtsukoMode.Value;
        static bool Mine(ActiveHealthController h) => h != null && h.Player != null && h.Player.IsYourPlayer;

        internal static void Patch(Harmony h)
        {
            var t = typeof(AtsukoMode);
            void P(Type type, string name, string prefix, Type[] args = null)
            {
                try
                {
                    var m = args != null ? AccessTools.Method(type, name, args) : AccessTools.Method(type, name);
                    if (m == null) { Plugin.Log.LogWarning($"[Gore] Atsuko mode: {type.Name}.{name} not found"); return; }
                    h.Patch(m, prefix: new HarmonyMethod(t, prefix));
                }
                catch (Exception e) { Plugin.Log.LogError($"[Gore] Atsuko mode patch {name}: {e.Message}"); }
            }
            var ahc = typeof(ActiveHealthController);
            P(ahc, nameof(ActiveHealthController.ApplyDamage), nameof(NoDamage));
            P(ahc, nameof(ActiveHealthController.Kill), nameof(NoKill));
            P(ahc, nameof(ActiveHealthController.DestroyBodyPart), nameof(NoDestroy));
            P(ahc, nameof(ActiveHealthController.ChangeHealth), nameof(NoLoss));
            P(ahc, "ChangeEnergy", nameof(NoDrain));
            P(ahc, "ChangeHydration", nameof(NoDrain));
            P(typeof(Player.FirearmController.FireOperationBase), nameof(Player.FirearmController.FireOperationBase.ProcessInventoryOperationsForSingleShot), nameof(EndlessAmmo));
        }

        static bool NoDamage(ActiveHealthController __instance, ref float __result)
        {
            if (!On || !Mine(__instance)) return true;
            __result = 0f;
            return false;
        }

        static bool NoKill(ActiveHealthController __instance) => !(On && Mine(__instance));
        static bool NoDestroy(ActiveHealthController __instance) => !(On && Mine(__instance));
        static bool NoLoss(ActiveHealthController __instance, float value) => !(On && Mine(__instance) && value < 0f);
        static bool NoDrain(ActiveHealthController __instance, float value) => !(On && Mine(__instance) && value < 0f);

        static void EndlessAmmo(Player.FirearmController.FireOperationBase __instance, ref Weapon.EMalfunctionState malfState)
        {
            try
            {
                if (!On) return;
                var p = __instance.Player;
                if (p == null || !p.IsYourPlayer) return;
                malfState = Weapon.EMalfunctionState.None;
                var w = __instance.Weapon;
                var mag = w?.GetCurrentMagazine();
                if (mag == null || mag.Cartridges == null) return;
                var top = mag.Cartridges.Last;
                // one round more on top: the shot (or chambering the next one) takes it, the magazine stays as it was
                if (top != null && mag.Count > 0) top.StackObjectsCount += 1;
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] Atsuko mode ammo: " + e.Message); }
        }
    }
}
