using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.33 (user: VC's physics features): a hit on a helmet can knock it off - the helmet is thrown out of the equipment as a real item
    // (it lands next to him and can be looted). Bots only (a player losing their helmet to a dice roll is not fun), on the machine that
    // owns the bots (offline, or the Fika host), and not when Visceral Combat is installed (it does the same: it would happen twice).
    internal static class Helmets
    {
        static bool vc, checkedVc; static int off;

        internal static void Patch(HarmonyLib.Harmony h)
        {
            var m = HarmonyLib.AccessTools.Method(typeof(Player), nameof(Player.ReceiveDamage));
            if (m == null) { Plugin.Log.LogWarning("[Gore] Player.ReceiveDamage not found: no helmet shoot-off"); return; }
            h.Patch(m, postfix: new HarmonyLib.HarmonyMethod(typeof(Helmets), nameof(Post)));
        }

        static void Post(Player __instance, EBodyPart part, MaterialType special)
        {
            try
            {
                if (!Plugin.HelmetShootOff.Value || __instance == null || !__instance.IsAI || part != EBodyPart.Head) return;
                if (special != MaterialType.Helmet && special != MaterialType.HelmetRicochet) return;
                if (!checkedVc) { checkedVc = true; vc = HarmonyLib.AccessTools.TypeByName("VisceralCombat.VisceralEntry") != null; if (vc) Plugin.Log.LogInfo("[Gore] Visceral Combat found: it shoots helmets off, ours stays off"); }
                if (vc || !GoreSync.OwnsBots()) return;
                if (Random.value > Plugin.HelmetOffChance.Value) return;
                var slot = __instance.Inventory?.Equipment?.GetSlot(EquipmentSlot.Headwear);
                var item = slot?.ContainedItem;
                if (item == null) return;
                ((ItemController)__instance.InventoryController).ThrowItem(item, false, null);
                if (off++ < 10) Plugin.Log.LogInfo($"[Gore] helmet shot off {__instance.Profile?.Nickname}: {item.ShortName.Localized()}");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] helmet shoot-off: " + e.Message); }
        }
    }
}
