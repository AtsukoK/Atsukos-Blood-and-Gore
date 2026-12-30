using EFT.Ballistics;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class FarShot
    {
        static Shot lastShot; static int lastFrame = -1; static float lastV2;
        internal static int Slowed;

        internal static float Metres => Range.Active && Plugin.RangeFarDist != null ? Plugin.RangeFarDist.Value : 0f;

        internal static float V2(Shot s)
        {
            if (s == null) return 0f;
            float v2 = s.VelocitySqrMagnitude, d = Metres;
            if (d < 1f || v2 < 1f) return v2;
            if (ReferenceEquals(s, lastShot) && Time.frameCount == lastFrame) return lastV2;
            float v = Mathf.Sqrt(v2), to = Slow(v, s.BulletMassGram, s.BulletDiameterMilimeters, s.BallisticCoefficient, d);
            lastShot = s; lastFrame = Time.frameCount; lastV2 = to * to;
            if (Slowed++ < 10) Plugin.Detail($"[BloodFlow] test range: round as if from {d:0} m further: {v:0} -> {to:0} m/s ({to * to / v2 * 100f:0}% of its energy left)");
            return lastV2;
        }

        internal static float Slow(float v, float massG, float diaMm, float bc, float metres)
        {
            if (massG <= 0f || diaMm <= 0f || bc <= 0f || metres <= 0f) return v;
            float m = massG / 1000f, dm = diaMm / 1000f;
            float k = m * 0.0014223f / (dm * dm * bc);
            float slowdown = 1.2f * (dm * dm * Mathf.PI / 4f);
            float gone = 0f;
            for (int i = 0; i < 2000 && gone < metres && v > 30f; i++)
            {
                float dt = 0.01f, step = v * dt;
                if (gone + step > metres) dt *= (metres - gone) / step;
                float decel = slowdown * Shot.CalculateG1DragCoefficient(v) * k * v * v / (2f * m);
                gone += v * dt;
                v = Mathf.Max(0f, v - decel * dt);
            }
            return v;
        }
    }
}
