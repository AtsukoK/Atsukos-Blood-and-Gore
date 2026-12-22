using EFT.Ballistics;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.3.0.16 (user: "can we tune the ballistics distance, to simulate longer range shots on the dummy? less velocity?"): in the
    // test range a round can arrive as if it had flown "Test range: simulated distance (m)" further. Its speed is slowed with the
    // game's own drag (TrajectoryCalculator.NextForPlayer: G1 table x the round's mass, diameter and ballistic coefficient, 0.01 s
    // steps, gravity left out), so energy, punch, wound size, head burst chance and "big round" checks all follow. Penetration is
    // left as it is (the game does not lower a round's penetration with speed either). Only blood and gore sums read it; the game's
    // own damage is not changed. Off outside the range.
    internal static class FarShot
    {
        static Shot lastShot; static int lastFrame = -1; static float lastV2;
        internal static int Slowed;

        internal static float Metres => Range.Active && Plugin.RangeFarDist != null ? Plugin.RangeFarDist.Value : 0f;

        // the round's speed squared where it hit, slowed for the simulated distance in the range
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

        // the speed after flying 'metres', the game's drag sums; also used by the hit designer's page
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
