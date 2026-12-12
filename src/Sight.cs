using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.0.60 (user 2026-12-09: fps dropped looking toward ~20 bodies behind walls): Unity only skips drawing what is outside the view
    // cone, walls hide nothing. This tells whether a body is behind a wall from the eye: a few rays from the eye to the body (feet, middle,
    // head height), each body asked again every 0.3 s (staggered). Behind = every ray stopped by the world (not bodies, glass or foliage)
    // and more than 4 m away. Our own extras on such a body (inside copies, wound moves, new trickles) then rest.
    internal static class Sight
    {
        sealed class E { public float Next; public bool Hidden; }
        static readonly Dictionary<int, E> seen = new Dictionary<int, E>();
        static int mask = -1;
        static float nextPrune;
        internal static int Checks, HiddenNow;

        static int Mask()
        {
            if (mask != -1) return mask;
            int m;
            try { m = EFTHardSettings.Instance.ENVIRONMENT_HIT_MASK; } catch { m = Physics.DefaultRaycastLayers; }
            if (m == 0) m = Physics.DefaultRaycastLayers;
            foreach (var n in new[] { "Player", "HitCollider", "Deadbody", "Glass", "Foliage", "Grass", "Water", "TransparentFX", "Ignore Raycast", "Interactive", "Loot" })
            { int l = LayerMask.NameToLayer(n); if (l >= 0) m &= ~(1 << l); }
            mask = m;
            return m;
        }

        // bodies found behind a wall in the last second
        internal static int HiddenCount()
        {
            int n = 0; float now = Time.time;
            foreach (var e in seen.Values) if (e.Hidden && e.Next > now - 1f) n++;
            return n;
        }

        internal static int WallMask() => Mask();   // 1.0.78: CorpseLod's hiding

        internal static void Reset() { seen.Clear(); mask = -1; }

        // is the body whose root (feet) is at root behind a wall? key = any object that stands for the body
        internal static bool Hidden(Object key, Vector3 root)
        {
            if (key == null || Plugin.BehindWalls == null || !Plugin.BehindWalls.Value) return false;
            float now = Time.time;
            int id = key.GetInstanceID();
            if (!seen.TryGetValue(id, out var e)) { e = new E { Next = now + Random.value * 0.3f }; seen[id] = e; }
            if (now < e.Next) return e.Hidden;
            e.Next = now + 0.3f;
            if (now > nextPrune) { nextPrune = now + 60f; if (seen.Count > 2000) seen.Clear(); }
            Transform eye = null; try { eye = Blood.Eye(); } catch { }
            if (eye == null) return e.Hidden = false;
            Vector3 ep = eye.position;
            if ((root - ep).sqrMagnitude < 16f) return e.Hidden = false;
            int m = Mask();
            Checks++;
            e.Hidden = true;
            for (int i = 0; i < 3; i++)
            {
                Vector3 to = root + Vector3.up * (0.25f + 0.65f * i) - ep;
                float d = to.magnitude;
                if (!Physics.Raycast(ep, to / d, d - 0.3f, m, QueryTriggerInteraction.Ignore)) { e.Hidden = false; break; }
            }
            return e.Hidden;
        }
    }
}
