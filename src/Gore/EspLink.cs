using System;
using System.Reflection;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.99: only with "Euphoria Style Physics support" on (off by default: our own systems).
    // 1.0.59: Euphoria Style Physics (amos.euphoriastylephysics) works on the corpse's own ragdoll: muscles while it dies,
    // corpses near the player kept physical. When it is installed our own ragdoll physics stay off (it does pushes, blasts,
    // settling). A body we cut in half gets its waist joints rewired, which its muscles would fight, so we take that body over
    // through its public CorpseLeaseV1 API (stops the dying motion, and it never wakes that corpse again). Reflection only:
    // nothing here needs ESP to be installed.
    internal static class EspLink
    {
        const string Guid = "amos.euphoriastylephysics", Owner = "atsuko.bloodandgore";
        static int state = -1;   // -1 not looked yet, 0 absent, 1 present
        static MethodInfo acquire;

        internal static bool Present
        {
            get
            {
                if (state < 0)
                {
                    state = 0;
                    try
                    {
                        bool there = BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue(Guid, out var info) && info.Instance != null;
                        // 1.0.99 (user): our own ragdoll systems by default; ESP is only worked with when its support is turned on
                        if (there && !Plugin.EspSupport.Value) Plugin.Log.LogInfo("[Gore] Euphoria Style Physics installed, its support is off: our own ragdoll physics run (turn \"Euphoria Style Physics support\" on to hand bodies to it)");
                        if (there && Plugin.EspSupport.Value)
                        {
                            state = 1;
                            var t = info.Instance.GetType().Assembly.GetType("EuphoriaStylePhysics.Api.CorpseLeaseV1");
                            acquire = t?.GetMethod("TryAcquire", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Corpse), typeof(string) }, null);
                            Plugin.Log.LogInfo("[Gore] Euphoria Style Physics found: our ragdoll physics stay off" + (acquire != null ? ", bodies cut in half are taken over through its CorpseLeaseV1" : " (no CorpseLeaseV1 in this version)"));
                        }
                    }
                    catch (Exception e) { Plugin.Log.LogWarning("[Gore] Euphoria Style Physics check: " + e.Message); }
                }
                return state == 1;
            }
        }

        // stop its motion on this body for good (cut in half). True when it let go or never had it.
        internal static bool Take(Player p)
        {
            if (!Present || acquire == null || p == null) return true;
            try
            {
                var c = ((Component)p).GetComponentInChildren<Corpse>(true) ?? ((Component)p).GetComponentInParent<Corpse>();
                if (c == null) return true;
                bool ok = (bool)acquire.Invoke(null, new object[] { c, Owner });
                if (ok) { Ragdolls.Track(c); Plugin.Detail("[Gore] cut in half: body taken over from Euphoria Style Physics"); }
                return true;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] Euphoria Style Physics lease: " + e.Message); return true; }
        }
    }
}
