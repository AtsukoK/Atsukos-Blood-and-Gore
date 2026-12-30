using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.Gore
{
    internal static class ShadowSwitch
    {
        static readonly Dictionary<Renderer, ShadowCastingMode> gore = new Dictionary<Renderer, ShadowCastingMode>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static readonly HashSet<Renderer> made = new HashSet<Renderer>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static readonly List<Renderer> fresh = new List<Renderer>();
        internal static void Add(Renderer r)
        {
            if (r == null || !made.Add(r)) return;
            fresh.Add(r);
        }
        static readonly Dictionary<Renderer, ShadowCastingMode> bodies = new Dictionary<Renderer, ShadowCastingMode>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static float nextGore, nextBodies, nextClean; static bool goreApplied;
        internal static int GoreOff => gore.Count;
        internal static int BodiesOff => bodies.Count;

        static void Off(Renderer r, Dictionary<Renderer, ShadowCastingMode> into)
        {
            if (r == null || into.ContainsKey(r)) return;
            var m = r.shadowCastingMode;
            if (m == ShadowCastingMode.Off || m == ShadowCastingMode.ShadowsOnly) return;
            into[r] = m; r.shadowCastingMode = ShadowCastingMode.Off;
        }
        static void Back(Dictionary<Renderer, ShadowCastingMode> from)
        {
            foreach (var kv in from) if (kv.Key != null && kv.Key.shadowCastingMode == ShadowCastingMode.Off) kv.Key.shadowCastingMode = kv.Value;
            from.Clear();
        }

        internal static void Tick()
        {
            if (Atsuko.BloodFlow.PerfCheck.Running) return;
            float now = Time.unscaledTime;
            bool goreOff = Plugin.GoreShadows != null && !Plugin.GoreShadows.Value;
            bool bodiesOff = Plugin.HoledBodyShadows != null && !Plugin.HoledBodyShadows.Value;
            if (!goreOff && gore.Count > 0) Back(gore);
            if (!bodiesOff && bodies.Count > 0) Back(bodies);
            if (bodiesOff && now >= nextBodies)
            {
                nextBodies = now + 0.5f;
                foreach (var r in BodyCopy.SwappedRenderers()) Off(r, bodies);
            }
            if (!goreOff) { goreApplied = false; fresh.Clear(); }
            else if (now >= nextGore)
            {
                nextGore = now + 0.25f;
                if (!goreApplied) { goreApplied = true; foreach (var r in made) Off(r, gore); }
                else foreach (var r in fresh) Off(r, gore);
                fresh.Clear();
            }
            if (made.Count > 6000 && now >= nextClean)
            {
                nextClean = now + 10f;
                made.RemoveWhere(r => r == null);
                var dead = new List<Renderer>(); foreach (var k in gore.Keys) if (k == null) dead.Add(k); foreach (var k in dead) gore.Remove(k);
            }
        }
    }
}
