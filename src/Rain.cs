using System;
using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.91.4 (JJ feature request): rain washes blood away. Off by default ("Rain washes blood away").
    // Blood out in the open (open sky above it; not under a roof, not on ceilings) slowly shrinks while it rains and is taken away
    // at the end: pools, splats, wall runs, stamps (this mod's own-shader decals). The blood layer on bodies out in the rain fades
    // down to "Rain: body blood washes down to". No shader change: the decal's box and its size data are scaled in place
    // (World.Wash), so the picture shrinks round its middle. Local only (cosmetic, no Fika sync; the weather is the same for all).
    internal static class Rain
    {
        sealed class State
        {
            public Kind K;
            public int[] Own;        // the owner id the state below belongs to (a new decal in the slot = fresh state)
            public sbyte[] Out;      // 0 not checked yet, 1 open sky, 2 covered / ceiling
            public float[] F, Applied, Last;   // F: how much is left (1 .. 0); Applied: the scale the decal has now
            public int Next;
        }

        static readonly List<State> states = new List<State>();
        internal static float Now;            // rain strength used (0..1), for the summary
        internal static int Washed, Shrunk;
        const float Step = 0.06f;             // rescale a decal only when it has shrunk this much more (fewer mesh uploads)
        const float Gone = 0.15f;             // taken away below this

        internal static float Strength()
        {
            if (Plugin.RainTest.Value) return 1f;
            try
            {
                var wc = EFT.Weather.WeatherController.Instance;
                return wc == null || wc.WeatherCurve == null ? 0f : Mathf.Clamp01(wc.WeatherCurve.Rain);
            }
            catch { return 0f; }
        }

        internal static void Clear() { states.Clear(); Now = 0f; }

        internal static void Tick()
        {
            if (!Plugin.RainWash.Value) { Now = 0f; return; }
            float r = Strength();
            Now = r;
            if (r < Plugin.RainMin.Value || r <= 0f) return;
            float perSec = r * (1f - Gone) / Mathf.Max(6f, Plugin.RainWashMin.Value * 60f);
            int rays = 24;
            Sweep(World.Puddles, perSec, ref rays);
            Sweep(World.Splats, perSec, ref rays);
            Sweep(World.Streaks, perSec, ref rays);
            Sweep(World.Stamped, perSec, ref rays);
            Sweep(World.Drags, perSec, ref rays);
            try { BodyPaint.Wash(perSec / (1f - Gone), Plugin.RainBodyFloor.Value, Open); } catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] rain on bodies: " + e.Message); }
        }

        static State For(Kind k)
        {
            for (int i = 0; i < states.Count; i++) if (states[i].K == k) return states[i];
            var s = new State { K = k, Own = new int[k.Cap], Out = new sbyte[k.Cap], F = new float[k.Cap], Applied = new float[k.Cap], Last = new float[k.Cap] };
            states.Add(s);
            return s;
        }

        static void Sweep(Kind k, float perSec, ref int rays)
        {
            if (k == null) return;
            var st = For(k);
            float t = Time.time;
            int n = Mathf.Min(384, k.Cap);   // each kind its own share per frame (a full pass of the biggest in ~27 frames)
            for (int i = 0; i < n; i++)
            {
                int s = st.Next;
                st.Next = (st.Next + 1) % k.Cap;
                int id = k.Owner[s];
                if (id == 0) { st.Own[s] = 0; continue; }
                if (st.Own[s] != id) { st.Own[s] = id; st.Out[s] = 0; st.F[s] = 1f; st.Applied[s] = 1f; st.Last[s] = t; }
                if (st.Out[s] == 0)
                {
                    if (rays <= 0) continue;   // checked on a later pass
                    rays--;
                    if (!World.Where(k, s, out var c, out var nrm)) { st.Out[s] = 2; continue; }
                    st.Out[s] = (sbyte)(nrm.y > -0.5f && Open(c + nrm * 0.04f) ? 1 : 2);
                    st.Last[s] = t;
                }
                if (st.Out[s] != 1) continue;
                float dt = Mathf.Min(t - st.Last[s], 5f);
                st.Last[s] = t;
                st.F[s] -= dt * perSec;
                if (st.F[s] <= Gone) { World.Free(k, s, id); st.Own[s] = 0; Washed++; continue; }
                if (st.Applied[s] - st.F[s] >= Step)
                {
                    if (World.Wash(k, s, st.F[s] / st.Applied[s])) { st.Applied[s] = st.F[s]; Shrunk++; }
                    else { st.Out[s] = 2; }   // hidden / crowded out: leave it
                }
            }
        }

        // open sky above this point (nothing of the world in the 60 m above it)
        internal static bool Open(Vector3 p)
        {
            int mask = Spray.WorldMask;
            if (mask == 0) return false;
            return !Physics.Raycast(p + Vector3.up * 0.05f, Vector3.up, 60f, mask, QueryTriggerInteraction.Ignore);
        }

        internal static string Summary() => Plugin.RainWash.Value ? $"rain {Now:0.00}: {Shrunk} shrinks, {Washed} washed away" : "rain wash off";
    }
}
