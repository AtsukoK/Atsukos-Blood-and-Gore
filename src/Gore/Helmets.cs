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
        static int off;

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
                if (!GoreSync.OwnsBots()) return;
                if (Random.value > Plugin.HelmetOffChance.Value) return;
                if (__instance.HealthController == null || !__instance.HealthController.IsAlive) return;
                // 1.0.100 (community: "boss head shot, still standing, can't loot him"): the helmet was thrown out of the inventory right
                // here, inside the game's damage call, also on the shot that kills: the inventory then changed while the game was turning
                // the bot into a corpse, and the body could be left standing and unlootable. Now the throw waits a moment and only
                // happens if he is still alive then (a helmet is never taken off a dying or dead body).
                if (runner == null) { var go = new GameObject("Gore helmet throws"); Object.DontDestroyOnLoad(go); runner = go.AddComponent<Runner>(); }
                if (queued.Count < 16) queued.Add((__instance, Time.time + 0.3f));
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] helmet shoot-off: " + e.Message); }
        }

        static Runner runner;
        static readonly System.Collections.Generic.List<(Player P, float At)> queued = new System.Collections.Generic.List<(Player, float)>();
        sealed class Runner : MonoBehaviour
        {
            void Update()
            {
                for (int i = queued.Count - 1; i >= 0; i--)
                {
                    var (p, at) = queued[i];
                    if (Time.time < at) continue;
                    queued.RemoveAt(i);
                    try
                    {
                        if (p == null || p.HealthController == null || !p.HealthController.IsAlive) { if (off++ < 10) Plugin.Detail("[Gore] helmet shoot-off skipped: the bot died (helmet stays on the body)"); continue; }
                        var item = p.Inventory?.Equipment?.GetSlot(EquipmentSlot.Headwear)?.ContainedItem;
                        if (item == null) continue;
                        ((ItemController)p.InventoryController).ThrowItem(item, false, null);
                        if (off++ < 10) Plugin.Detail($"[Gore] helmet shot off {p.Profile?.Nickname}: {item.ShortName.Localized()}");
                    }
                    catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] helmet shoot-off: " + e.Message); }
                }
            }
        }
    }
}
