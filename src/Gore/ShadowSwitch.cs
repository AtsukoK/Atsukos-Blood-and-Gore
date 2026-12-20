using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.Gore
{
    // 1.2.91.41 (user: "add the optional shadow casting disable to see the gains of that and the visual impact"): two switches in
    // 19. Performance. Off: gore pieces (hanging guts, heads, head chunks, flying pieces, severed limbs and their clothes) and / or
    // the bodies on the hole shader cast no shadow. Each renderer's own shadow setting is kept and put back when switched on again.
    internal static class ShadowSwitch
    {
        static readonly Dictionary<Renderer, ShadowCastingMode> gore = new Dictionary<Renderer, ShadowCastingMode>();
        // 1.2.91.42 (user: stutter with the switch off; log: the look over the whole scene took 150-480 ms every 2 s): gore pieces
        // are noted where they are made (guts, heads, chunks, flying pieces, severed limbs) and only those are switched
        static readonly HashSet<Renderer> made = new HashSet<Renderer>();
        static readonly List<Renderer> fresh = new List<Renderer>();
        internal static void Add(Renderer r)
        {
            if (r == null || !made.Add(r)) return;
            fresh.Add(r);
        }
        static readonly Dictionary<Renderer, ShadowCastingMode> bodies = new Dictionary<Renderer, ShadowCastingMode>();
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
            if (Atsuko.BloodFlow.PerfCheck.Running) return;   // the check switches shadows itself and puts them back
            float now = Time.unscaledTime;
            bool goreOff = Plugin.GoreShadows != null && !Plugin.GoreShadows.Value;
            bool bodiesOff = Plugin.HoledBodyShadows != null && !Plugin.HoledBodyShadows.Value;
            if (!goreOff && gore.Count > 0) Back(gore);
            if (!bodiesOff && bodies.Count > 0) Back(bodies);
            // the holed bodies: our own list, cheap (every 0.5 s)
            if (bodiesOff && now >= nextBodies)
            {
                nextBodies = now + 0.5f;
                foreach (var r in BodyCopy.SwappedRenderers()) Off(r, bodies);
            }
            // the gore pieces noted so far: all of them when switched off, then only new ones (every 0.25 s)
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
