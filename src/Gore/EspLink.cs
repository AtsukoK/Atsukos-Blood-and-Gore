using System;
using System.Reflection;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class EspLink
    {
        const string Guid = "amos.euphoriastylephysics", Owner = "atsuko.bloodandgore";
        static int state = -1;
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

        sealed class Ask { public Corpse C; public string Who; public float Until, Next; }
        static readonly System.Collections.Generic.List<Ask> asks = new System.Collections.Generic.List<Ask>();

        static bool TryLease(Corpse c) => (bool)acquire.Invoke(null, new object[] { c, Owner });

        internal static bool Take(Player p)
        {
            if (!Present || acquire == null || p == null) return true;
            try
            {
                var c = ((Component)p).GetComponentInChildren<Corpse>(true) ?? ((Component)p).GetComponentInParent<Corpse>();
                if (c == null) return true;
                if (TryLease(c)) { Ragdolls.Track(c); Plugin.Detail("[Gore] cut in half: body taken over from Euphoria Style Physics"); return true; }
                foreach (var a in asks) if (a.C == c) return true;
                asks.Add(new Ask { C = c, Who = p.Profile?.Nickname, Until = Time.time + 6f, Next = Time.time + 0.25f });
                return true;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] Euphoria Style Physics lease: " + e.Message); return true; }
        }

        internal static void Tick()
        {
            if (asks.Count == 0) return;
            float now = Time.time;
            for (int i = asks.Count - 1; i >= 0; i--)
            {
                var a = asks[i];
                if (a.C == null) { asks.RemoveAt(i); continue; }
                if (now < a.Next) continue;
                a.Next = now + 0.25f;
                bool ok = false;
                try { ok = TryLease(a.C); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] Euphoria Style Physics lease: " + e.Message); asks.RemoveAt(i); continue; }
                if (ok) { Ragdolls.Track(a.C); Plugin.Log.LogInfo($"[Gore] cut in half: {a.Who} taken over from Euphoria Style Physics (on a later try)"); asks.RemoveAt(i); }
                else if (now >= a.Until)
                {
                    Plugin.Log.LogWarning($"[Gore] cut in half: Euphoria Style Physics would not give up the body of {a.Who} (another mod holds it?): it may pull the halves together");
                    asks.RemoveAt(i);
                }
            }
        }
    }
}
