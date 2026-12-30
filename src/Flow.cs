using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal sealed class Flow
    {
        const float Young = 2.5f, Turned = 20f;
        internal const float Stopped = 1e9f;
        public float Start, Cur;
        public float OldAng, OldT = -1f;
        float lastG, nextAt; bool lastClear, seen;
        internal static int Turns;

        public bool HasOld => OldT > 0.05f;

        public bool Tick(float now, Vector3 n, Vector3 fix, float until)
        {
            if (now < nextAt || now > until) return false;
            nextAt = now + 0.2f;
            Vector3 right = Vector3.Cross(n, fix), g = Vector3.ProjectOnPlane(Vector3.down, n);
            bool clear = g.sqrMagnitude > 0.2f * 0.2f;
            float ga = clear ? Mathf.Atan2(Vector3.Dot(g, right), Vector3.Dot(g, fix)) : 0f;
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

        public Vector3 Along(Vector3 n, Vector3 fix) => (fix * Mathf.Cos(Cur) + Vector3.Cross(n, fix) * Mathf.Sin(Cur)).normalized;
        public float OldFromCur => OldAng - Cur;
    }
}
