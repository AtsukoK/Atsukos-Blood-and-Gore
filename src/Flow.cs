using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.91.18 (user: blood still streaks the wrong way after a body dropped; turning the whole wound turned the hole with it): which way
    // the blood runs from a wound or an opening, apart from the wound itself. Angles are in the wound's own frame (fixed to the body), so
    // the hole, its rim and its soak never turn; only the streaks do.
    //  - a streak that has hardly run yet is simply aimed down again (a body that fell right after the hit);
    //  - a longer one stays where it ran, and a new one starts down from the wound, as the body lies now;
    //  - on a face looking up there is no way down: it stops where it is.
    internal sealed class Flow
    {
        const float Young = 2.5f, Turned = 20f;
        internal const float Stopped = 1e9f;
        public float Start, Cur;               // when the running streaks began (Time.time; Stopped = not running), their way (radians)
        public float OldAng, OldT = -1f;       // the kept old streaks: their way, how long they ran (s; < 0 = none)
        float lastG, nextAt; bool lastClear, seen;
        internal static int Turns;

        public bool HasOld => OldT > 0.05f;

        // n = outward normal, fix = the wound's own way down when made (world, along the surface), until = it runs no more after this
        public bool Tick(float now, Vector3 n, Vector3 fix, float until)
        {
            if (now < nextAt || now > until) return false;
            nextAt = now + 0.2f;
            Vector3 right = Vector3.Cross(n, fix), g = Vector3.ProjectOnPlane(Vector3.down, n);
            bool clear = g.sqrMagnitude > 0.2f * 0.2f;
            float ga = clear ? Mathf.Atan2(Vector3.Dot(g, right), Vector3.Dot(g, fix)) : 0f;
            // only once the body has (nearly) come to rest: not while it tumbles
            bool calm = seen && clear == lastClear && (!clear || Mathf.Abs(Mathf.DeltaAngle(ga * Mathf.Rad2Deg, lastG * Mathf.Rad2Deg)) < 6f);
            seen = true; lastClear = clear; lastG = ga;
            if (!calm) return false;
            bool running = Start < Stopped * 0.5f;
            float ran = running ? now - Start : 0f;
            if (!clear)
            {
                if (!running) return false;
                Keep(ran); Start = Stopped;
                return true;
            }
            if (!running) { Cur = ga; Start = now; Turns++; return true; }
            if (Mathf.Abs(Mathf.DeltaAngle(ga * Mathf.Rad2Deg, Cur * Mathf.Rad2Deg)) < Turned) return false;
            if (ran > Young) Keep(ran);
            Cur = ga; Start = now; Turns++;
            return true;
        }
        void Keep(float ran) { if (ran > OldT) { OldT = ran; OldAng = Cur; } }

        // the running streaks' way in the world
        public Vector3 Along(Vector3 n, Vector3 fix) => (fix * Mathf.Cos(Cur) + Vector3.Cross(n, fix) * Mathf.Sin(Cur)).normalized;
        // the old streaks' way seen from the running ones (x = right, y = along)
        public float OldFromCur => OldAng - Cur;
    }
}
