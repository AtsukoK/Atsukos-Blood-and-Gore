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
        static readonly Dictionary<Renderer, ShadowCastingMode> bodies = new Dictionary<Renderer, ShadowCastingMode>();
        static float nextGore, nextBodies;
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
            // gore pieces are made in many places: a look over all renderers every 2 s while the switch is off (a short hitch)
            if (goreOff && now >= nextGore)
            {
                nextGore = now + 2f;
                foreach (var r in Atsuko.BloodFlow.PerfCheck.GoreRenderers()) Off(r, gore);
                if (gore.Count > 4000) { var dead = new List<Renderer>(); foreach (var k in gore.Keys) if (k == null) dead.Add(k); foreach (var k in dead) gore.Remove(k); }
            }
        }
    }
}
