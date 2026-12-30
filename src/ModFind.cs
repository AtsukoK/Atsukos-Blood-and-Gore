using System;
using System.Collections.Generic;

namespace Atsuko.BloodFlow
{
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
