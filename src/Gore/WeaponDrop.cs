using System;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class WeaponDrop
    {
        internal static void Patch(Harmony h)
        {
            var m = AccessTools.Method(typeof(CorpseRagdoll), "AttachWeapon");
            if (m == null) { Plugin.Log.LogWarning("[Gore] weapon drop: CorpseRagdoll.AttachWeapon not found, weapons stay on the bodies"); return; }
            h.Patch(m, postfix: new HarmonyMethod(typeof(WeaponDrop), nameof(Post)));
            Plugin.Log.LogInfo("[Gore] weapon drop: weapons fall off dead bodies");
        }

        static int logs;
        static void Post(Rigidbody weaponRigidbody, GameObject playerGameObject)
        {
            try
            {
                if (Plugin.WeaponsFall == null || !Plugin.WeaponsFall.Value || weaponRigidbody == null) return;
                foreach (var j in weaponRigidbody.GetComponents<Joint>()) UnityEngine.Object.Destroy(j);
                int n = 0;
                if (playerGameObject != null)
                {
                    var wc = weaponRigidbody.GetComponentsInChildren<Collider>(true);
                    foreach (var bc in playerGameObject.GetComponentsInChildren<Collider>(true))
                    {
                        if (bc == null || bc.isTrigger || bc.attachedRigidbody == weaponRigidbody) continue;
                        foreach (var c in wc) if (c != null && !c.isTrigger) { Physics.IgnoreCollision(c, bc, true); n++; }
                    }
                }
                weaponRigidbody.isKinematic = false;
                weaponRigidbody.WakeUp();
                if (logs++ < 5) Plugin.Detail($"[Gore] weapon drop: weapon freed, {n} collider pairs with its own body ignored");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] weapon drop: " + e.Message); }
        }
    }
}
