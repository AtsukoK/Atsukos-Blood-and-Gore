using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class Helmets
    {
        static int off;

        internal static void Patch(HarmonyLib.Harmony h)
        {
            var m = HarmonyLib.AccessTools.Method(typeof(Player), nameof(Player.ApplyShot));
            if (m == null) { Plugin.Log.LogWarning("[Gore] Player.ApplyShot not found: no helmet shoot-off"); return; }
            h.Patch(m, postfix: new HarmonyLib.HarmonyMethod(typeof(Helmets), nameof(ShotPost)));
        }

        static void ShotPost(Player __instance, DamageInfo damageInfo, EBodyPart bodyPartType)
        { if (Atsuko.BloodFlow.KillTest.Bare) return;
            try
            {
                var c = damageInfo.HittedBallisticCollider;
                if (c == null) return;
                Post(__instance, bodyPartType, c.TypeOfMaterial);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] helmet shoot-off: " + e.Message); }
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
                if (runner == null) { var go = new GameObject("Gore helmet throws"); Object.DontDestroyOnLoad(go); runner = go.AddComponent<Runner>(); }
                if (queued.Count < 16) queued.Add((__instance, Time.time + 0.3f));
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] helmet shoot-off: " + e.Message); }
        }

        static Runner runner;
        static readonly System.Collections.Generic.List<(Player P, float At)> queued = new System.Collections.Generic.List<(Player, float)>();
        sealed class Runner : MonoBehaviour
        {
            public Runner(System.IntPtr p) : base(p) { }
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
