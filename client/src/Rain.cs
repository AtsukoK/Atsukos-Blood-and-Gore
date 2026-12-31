using System;
using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class Rain
    {
        sealed class State
        {
            public Kind K;
            public int[] Own;
            public sbyte[] Out;
            public float[] F, Applied, Last;
            public int Next;
        }

        static readonly List<State> states = new List<State>();
        internal static float Now;
        internal static int Washed, Shrunk;
        const float Step = 0.06f;
        const float Gone = 0.15f;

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
            Sweep(World.Rills, perSec, ref rays);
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
            int n = Mathf.Min(384, k.Cap);
            for (int i = 0; i < n; i++)
            {
                int s = st.Next;
                st.Next = (st.Next + 1) % k.Cap;
                int id = k.Owner[s];
                if (id == 0) { st.Own[s] = 0; continue; }
                if (st.Own[s] != id) { st.Own[s] = id; st.Out[s] = 0; st.F[s] = 1f; st.Applied[s] = 1f; st.Last[s] = t; }
                if (st.Out[s] == 0)
                {
                    if (rays <= 0) continue;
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
                if (k == World.Rills) { if (st.F[s] < 0.55f) { World.Free(k, s, id); st.Own[s] = 0; Washed++; } continue; }
                if (st.Applied[s] - st.F[s] >= Step)
                {
                    if (World.Wash(k, s, st.F[s] / st.Applied[s])) { st.Applied[s] = st.F[s]; Shrunk++; }
                    else { st.Out[s] = 2; }
                }
            }
        }

        internal static bool Open(Vector3 p)
        {
            int mask = Spray.WorldMask;
            if (mask == 0) return false;
            return !Physics.Raycast(p + Vector3.up * 0.05f, Vector3.up, 60f, mask, QueryTriggerInteraction.Ignore);
        }

        internal static string Summary() => Plugin.RainWash.Value ? $"rain {Now:0.00}: {Shrunk} shrinks, {Washed} washed away" : "rain wash off";
    }
}
