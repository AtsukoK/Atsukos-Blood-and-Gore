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

        static int logs; static int bodyMask;
        static void Post(Rigidbody weaponRigidbody, GameObject playerGameObject)
        {
            long ht = Atsuko.BloodFlow.HookTime.Start();
            try
            {
                if (Plugin.WeaponsFall == null || !Plugin.WeaponsFall.Value || weaponRigidbody == null || Atsuko.BloodFlow.KillTest.Bare) return;
                foreach (var j in weaponRigidbody.GetComponents<Joint>()) UnityEngine.Object.Destroy(j);
                int n = 0;
                bool excluded = false;
                try
                {
                    if (bodyMask == 0)
                        foreach (var ln in new[] { "Deadbody", "HitCollider", "Player", "PlayerCollisionTest", "PlayerSpiritAura", "Ragdoll" })
                        { int l = LayerMask.NameToLayer(ln); if (l >= 0) bodyMask |= 1 << l; }
                    if (bodyMask != 0)
                    {
                        foreach (var c in weaponRigidbody.GetComponentsInChildren<Collider>(true))
                            if (c != null && !c.isTrigger) { c.excludeLayers = (LayerMask)(c.excludeLayers.value | bodyMask); n++; }
                        excluded = true;
                    }
                }
                catch (Exception e) { if (logs < 5) Plugin.Log.LogWarning("[Gore] weapon drop: body layers not left out (" + e.Message + "), per-collider way"); }
                if (!excluded && playerGameObject != null)
                {
                    var wl = new System.Collections.Generic.List<Collider>(8);
                    foreach (var c in weaponRigidbody.GetComponentsInChildren<Collider>(true)) if (c != null && !c.isTrigger) wl.Add(c);
                    if (wl.Count > 0)
                    {
                        IntPtr wp = weaponRigidbody.Pointer;
                        Bounds wb = wl[0].bounds; for (int i = 1; i < wl.Count; i++) wb.Encapsulate(wl[i].bounds);
                        wb.Expand(0.5f);
                        foreach (var bc in playerGameObject.GetComponentsInChildren<Collider>(false))
                        {
                            if (bc == null || bc.isTrigger) continue;
                            if (!wb.Intersects(bc.bounds)) continue;
                            var ar = bc.attachedRigidbody;
                            if (ar != null && ar.Pointer == wp) continue;
                            for (int i = 0; i < wl.Count; i++) { Physics.IgnoreCollision(wl[i], bc, true); n++; }
                        }
                    }
                }
                weaponRigidbody.isKinematic = false;
                weaponRigidbody.WakeUp();
                if (logs++ < 5) Plugin.Detail(excluded ? $"[Gore] weapon drop: weapon freed, {n} weapon colliders leave out the body layers" : $"[Gore] weapon drop: weapon freed, {n} collider pairs with its own body ignored");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] weapon drop: " + e.Message); }
            finally { Atsuko.BloodFlow.HookTime.End("weapon drop", ht); }
        }
    }
}
