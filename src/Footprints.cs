using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.91.4 (JJ feature request): bloody footprints. Off by default ("Bloody footprints").
    // Anyone alive (you, bots, other players) within "Footprints: range (m)" of you who walks through a wet blood pool leaves a
    // short trail of prints: "Footprints: steps after a pool" steps, left and right, each fainter (smaller, the last ones only part
    // of the sole) than the one before. 1.2.91.18: a print is a real boot print (Textures/BootPrints.png: two treads, wet to nearly dry), one tread per person.
    // Wet = younger than the pools' drying time (5 min x "Drying time (x)"). Local only (cosmetic, no Fika sync).
    internal static class Footprints
    {
        struct Pool { public Vector3 C; public float R; }
        sealed class Walker { public Vector3 Last; public int Charge; public bool Left; public float Seen; public int Tread; }

        static readonly List<Pool> pools = new List<Pool>();
        static readonly Dictionary<int, Walker> walkers = new Dictionary<int, Walker>();
        static readonly List<int> gone = new List<int>();
        static float nextPools, nextCheck;
        internal static int Prints;

        internal static void Clear() { pools.Clear(); walkers.Clear(); nextPools = nextCheck = 0f; }

        internal static void Tick(Vector3 cam)
        {
            if (!Plugin.Footprints.Value || World.Splats == null) return;
            float t = Time.time;
            if (t < nextCheck) return;
            nextCheck = t + 0.1f;
            if (t >= nextPools) { nextPools = t + 0.5f; FindPools(t); }
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null || gw.AllAlivePlayersList == null) return;
            float range = Plugin.FootRange.Value;
            int steps = Mathf.Max(1, Mathf.RoundToInt(Plugin.FootSteps.Value));
            var list = gw.AllAlivePlayersList;
            for (int i = 0; i < list.Count; i++)
            {
                var p = list[i];
                if (p == null || p.Transform == null) continue;
                Vector3 pos = p.Transform.position;
                if ((pos - cam).sqrMagnitude > range * range) continue;
                int key = p.Id;
                if (!walkers.TryGetValue(key, out var w)) { w = new Walker { Last = pos, Tread = (key & 0x7fffffff) % 2 }; walkers[key] = w; }
                w.Seen = t;
                if (InPool(pos)) { w.Charge = steps; w.Last = pos; continue; }   // in the pool: no prints yet, it fills up
                if (w.Charge <= 0) { w.Last = pos; continue; }
                Vector3 mv = pos - w.Last; mv.y = 0f;
                float stride = 0.38f * Mathf.Max(0.6f, Plugin.FootSize.Value);
                if (mv.sqrMagnitude < stride * stride) continue;
                if (mv.sqrMagnitude > 4f) { w.Charge = 0; w.Last = pos; continue; }   // a jump / teleport: lose it
                Vector3 dir = mv.normalized;
                float k = w.Charge / (float)steps;   // 1 = just out of the pool .. 1/steps = the last print
                try { Print(pos, dir, w.Left, k, w.Tread); } catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] footprint: " + e.Message); w.Charge = 0; }
                w.Left = !w.Left;
                w.Charge--;
                w.Last = pos;
            }
            if (walkers.Count > 64)
            {
                gone.Clear();
                foreach (var kv in walkers) if (t - kv.Value.Seen > 30f) gone.Add(kv.Key);
                foreach (var g in gone) walkers.Remove(g);
            }
        }

        // the wet pools on floors: middle and how far they have grown (BloodPool.shader: radius = maxR (1 - e^(-age / tau)))
        static void FindPools(float t)
        {
            pools.Clear();
            var k = World.Puddles;
            if (k == null) return;
            float wet = 300f * Mathf.Max(0.1f, Plugin.DryTime.Value);
            for (int s = 0; s < k.Cap; s++)
            {
                if (k.Owner[s] == 0) continue;
                if (!World.Where(k, s, out var c, out var n) || n.y < 0.7f) continue;
                Vector4 d = World.Data(k, s);
                float age = t - d.x;   // pools start on Time.time
                if (age < 0f || age > wet) continue;
                float r = d.w * (1f - Mathf.Exp(-age / Mathf.Max(d.y, 0.1f)));
                if (r < 0.06f) continue;
                pools.Add(new Pool { C = c, R = r });
            }
        }

        static bool InPool(Vector3 pos)
        {
            for (int i = 0; i < pools.Count; i++)
            {
                var q = pools[i];
                Vector3 d = pos - q.C;
                if (Mathf.Abs(d.y) > 0.35f) continue;
                d.y = 0f;
                float r = q.R * 0.85f + 0.05f;
                if (d.sqrMagnitude < r * r) return true;
            }
            return false;
        }

        static void Print(Vector3 pos, Vector3 dir, bool left, float k, int tread)
        {
            int mask = Spray.WorldMask;
            if (mask == 0) return;
            float sz = Plugin.FootSize.Value * Mathf.Lerp(0.6f, 1f, k);
            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
            Vector3 at = pos + side * (left ? -0.09f : 0.09f) * Plugin.FootSize.Value + dir * UnityEngine.Random.Range(-0.03f, 0.03f);
            if (!Physics.Raycast(at + Vector3.up * 0.4f, Vector3.down, out var h, 1.2f, mask, QueryTriggerInteraction.Ignore) || h.normal.y < 0.7f) return;
            Vector3 n = h.normal;
            Vector3 along = Vector3.ProjectOnPlane(Quaternion.AngleAxis(UnityEngine.Random.Range(-8f, 8f), Vector3.up) * dir, n).normalized;
            // wet, half dry, nearly dry: 2 + 3 + 3 pictures of each tread
            int cell = tread * 8 + (k > 0.7f ? UnityEngine.Random.Range(0, 2) : k > 0.35f ? UnityEngine.Random.Range(2, 5) : UnityEngine.Random.Range(5, 8));
            if (World.PutPrint(h.point, n, along, 0.145f * Plugin.FootSize.Value, cell, left)) { Prints++; return; }
            // no boot pictures (old bundle): the two splats of before
            // the last, faint prints: only the sole or only the heel now and then
            bool sole = k > 0.35f || UnityEngine.Random.value < 0.6f;
            bool heel = k > 0.35f || !sole || UnityEngine.Random.value < 0.4f;
            if (sole) World.PutSplat(h.point + along * 0.06f * sz, n, along, 0.042f * sz, 1.6f);
            if (heel) World.PutSplat(h.point - along * 0.085f * sz, n, along, 0.032f * sz, 1.1f);
            Prints++;
        }
    }
}
