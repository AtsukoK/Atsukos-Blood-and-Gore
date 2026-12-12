using System;
using System.Collections.Generic;

namespace Atsuko.BloodFlow
{
    // 1.0.99 (community report: "the mod trying to find Visceral Combat the first time a helmet got shot off caused a 1198 ms stutter",
    // the same for TarkovVR on the first dismemberment, 1189 ms): HarmonyLib's AccessTools.TypeByName walks EVERY type of EVERY loaded
    // assembly when the name is not found at once, over a second with a big modded game. Here each assembly is only asked for the
    // full name (a lookup, not a walk), and the answer is kept. Warm() runs the lookups we need at start-up and again 10 s in,
    // so no raid ever pays for one.
    internal static class ModFind
    {
        static readonly Dictionary<string, Type> cache = new Dictionary<string, Type>();
        static bool final;

        internal static Type Type(string fullName)
        {
            lock (cache) { if (cache.TryGetValue(fullName, out var c)) return c; }
            Type found = null;
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try { if (a.IsDynamic) continue; found = a.GetType(fullName, false); } catch { }
                if (found != null) break;
            }
            // before the final warm-up a miss is not kept (a mod may still be loading); after it, misses are kept too
            lock (cache) { if (found != null || final) cache[fullName] = found; }
            return found;
        }

        internal static readonly string[] Wanted = { "TarkovVR.VRGlobals", "TarkovVR.Source.Controls.Handedness", "HollywoodFX.Plugin" };

        internal static void Warm(bool last)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (last) { final = true; lock (cache) { var miss = new List<string>(); foreach (var kv in cache) if (kv.Value == null) miss.Add(kv.Key); foreach (var k in miss) cache.Remove(k); } }
            var have = new List<string>();
            foreach (var n in Wanted) if (Type(n) != null) have.Add(n.Split('.')[0]);
            if (last) Plugin.Log.LogInfo($"[Blood & Gore] other mods looked up once ({sw.Elapsed.TotalMilliseconds:0.0} ms): {(have.Count > 0 ? string.Join(", ", have) : "none")} found");
        }
    }
}
