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

        static int logs;
        static void Post(Rigidbody weaponRigidbody, GameObject playerGameObject)
        {
            try
            {
                if (Plugin.WeaponsFall == null || !Plugin.WeaponsFall.Value || weaponRigidbody == null) return;
                foreach (var j in weaponRigidbody.GetComponents<Joint>()) UnityEngine.Object.Destroy(j);
                // 1.2.65 (user: the dropped weapon got stuck in the body and shook the ragdoll, worst with the Fika ragdoll sync): the game
                // puts the weapon in the dead man's right palm, inside his hand / forearm colliders. Freed, it was pushed out of them every
                // step (the ragdoll shoved back), and on a synced ragdoll the streamed pose drove the arm into it again and again. The
                // weapon no longer touches its own body; it still lands on the floor, walls and other bodies.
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
