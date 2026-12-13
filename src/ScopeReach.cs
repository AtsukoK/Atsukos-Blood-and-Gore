using System;
using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.1.3 (user: sniped kills got no blood past 60 m): while a magnified scope shows its picture, hits and bodies inside that
    // picture get the longer "Distance in scopes". A place that got it keeps it for a while after the scope is lowered, so a
    // pool or gush started there does not freeze halfway. Everything outside the scope picture stays at "Distance".
    internal static class ScopeReach
    {
        const float MaxFov = 30f;        // optic camera vertical FOV (deg) up to which the scope counts as magnified
        const float Margin = 1.5f;       // metres around the picture edge still counted (a body is not a point)
        const float KeepRadius = 4f;     // metres: a place kept after scoping covers a falling / sliding body
        const int KeepMost = 32;

        struct Kept { public Vector3 P; public float Until; }
        static readonly List<Kept> kept = new List<Kept>();
        static int frame = -1;
        static bool active;
        static Vector3 eye, fwd;
        static float cos, reach2;
        static bool failed;
        internal static int Used;        // far places let through (log)

        static void Refresh()
        {
            if (frame == Time.frameCount) return;
            frame = Time.frameCount;
            active = false;
            float now = Time.time;
            for (int i = kept.Count - 1; i >= 0; i--) if (now > kept[i].Until) kept.RemoveAt(i);
            if (failed || !Plugin.ScopeOn.Value) return;
            try
            {
                if (!EFT.CameraControl.CameraManager.Exist) return;
                var m = EFT.CameraControl.CameraManager.Instance.OpticCameraManager;
                if (m == null || m.CurrentOpticSight == null) return;
                var c = m.Camera;
                if (c == null || !c.isActiveAndEnabled || c.fieldOfView > MaxFov) return;
                var t = c.transform;
                eye = t.position; fwd = t.forward;
                // the scope picture is round: half the vertical FOV, a little extra for the aspect
                cos = Mathf.Cos(Mathf.Min(c.fieldOfView * 0.6f, 89f) * Mathf.Deg2Rad);
                float r = Plugin.ScopeDistance.Value;
                reach2 = r * r;
                active = true;
            }
            catch (Exception e) { failed = true; Plugin.Log.LogError("[Blood & Gore] scope distance switched off: " + e); }
        }

        // true if p is beyond the normal distance but should still get blood because of the scope
        internal static bool Far(Vector3 p)
        {
            Refresh();
            float now = Time.time;
            if (active)
            {
                Vector3 to = p - eye;
                float d2 = to.sqrMagnitude;
                if (d2 < reach2 && Vector3.Dot(to, fwd) >= cos * Mathf.Sqrt(d2) - Margin) { Keep(p, now); Used++; return true; }
            }
            float k2 = KeepRadius * KeepRadius;
            for (int i = 0; i < kept.Count; i++) if ((kept[i].P - p).sqrMagnitude < k2) return true;
            return false;
        }

        // normal distance or the scope's
        internal static bool Allowed(Vector3 p, Vector3 cam, float max2) => (p - cam).sqrMagnitude < max2 || Far(p) || TestRoom.In(p);   // 1.1.25 + the test room

        static void Keep(Vector3 p, float now)
        {
            float until = now + Plugin.ScopeKeep.Value, k2 = KeepRadius * KeepRadius;
            for (int i = 0; i < kept.Count; i++)
                if ((kept[i].P - p).sqrMagnitude < k2) { kept[i] = new Kept { P = p, Until = until }; return; }
            if (kept.Count >= KeepMost) kept.RemoveAt(0);
            kept.Add(new Kept { P = p, Until = until });
        }
    }
}
