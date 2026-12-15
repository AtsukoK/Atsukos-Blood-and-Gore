using System;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.59 (user: weapons get stuck to the enemies and do not drop to the floor any more): the game ties a dead body's weapon to it
    // (CorpseRagdoll.AttachWeapon: a SpringJoint "strap" to the body, or a FixedJoint to the right forearm). Visceral Combat cut that
    // strap; it was removed on 2026-12-09, so the weapons stayed hanging on the bodies again. Now the joint goes and the weapon falls
    // by itself. Each machine drops it with its own physics (in Fika it may land a little differently for each player; the loot
    // item is the same).
    internal static class WeaponDrop
    {
        internal static void Patch(Harmony h)
        {
            var m = AccessTools.Method(typeof(CorpseRagdoll), "AttachWeapon");
            if (m == null) { Plugin.Log.LogWarning("[Gore] weapon drop: CorpseRagdoll.AttachWeapon not found, weapons stay on the bodies"); return; }
            h.Patch(m, postfix: new HarmonyMethod(typeof(WeaponDrop), nameof(Post)));
            Plugin.Log.LogInfo("[Gore] weapon drop: weapons fall off dead bodies");
        }

        static void Post(Rigidbody weaponRigidbody)
        {
            try
            {
                if (Plugin.WeaponsFall == null || !Plugin.WeaponsFall.Value || weaponRigidbody == null) return;
                foreach (var j in weaponRigidbody.GetComponents<Joint>()) UnityEngine.Object.Destroy(j);
                weaponRigidbody.isKinematic = false;
                weaponRigidbody.WakeUp();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] weapon drop: " + e.Message); }
        }
    }
}
