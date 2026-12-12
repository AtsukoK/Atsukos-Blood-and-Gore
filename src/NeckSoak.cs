using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.0.103 (user: after a whole head explode the clothes round the blown-out neck stayed clean when nothing fell on them): the collar
    // soaks. Right away a ring of soak stamps round the neck stump (front, back, shoulders), then for a few seconds the soak keeps
    // spreading and heavy runs leave the collar and flow down with gravity over the body as it falls and lies (same steps as a wound's
    // trickle: down, back onto the body's shapes; off the body they drip, on a face looking up they gather).
    internal static class NeckSoak
    {
        sealed class Job
        {
            public Body B; public Transform Bone; public Vector3 LTop, LUp;
            public float Start, NextSoak, NextRun, Amount; public int Runs;
        }
        sealed class Run
        {
            public Body B; public Vector3 Pos, N; public int Steps, Max; public float Next, Size;
        }

        static readonly List<Job> jobs = new List<Job>();
        static readonly List<Run> runs = new List<Run>();
        const float Lasts = 5f;
        const int MaxRuns = 40;
        static float R(float a, float b) => Random.Range(a, b);

        internal static void Clear() { jobs.Clear(); runs.Clear(); }

        // top: where the head sat on the neck (the stump); up: the body's up through the neck; neck: the bone it rides on
        internal static void Begin(Body b, Transform neck, Vector3 top, Vector3 up, float power)
        {
            if (b == null || neck == null || !Plugin.CollarSoak.Value) return;
            float amount = Plugin.NeckSoakAmount.Value * Mathf.Clamp(power, 0.9f, 1.4f);
            if (amount <= 0f) return;
            if (jobs.Count >= 6) jobs.RemoveAt(0);
            up = up.sqrMagnitude > 1e-6f ? up.normalized : Vector3.up;
            var j = new Job { B = b, Bone = neck, LTop = neck.InverseTransformPoint(top), LUp = neck.InverseTransformDirection(up), Start = Time.time, Amount = amount };
            jobs.Add(j);
            // the first ring: six round the collar
            float a0 = R(0f, 360f);
            int made = 0;
            for (int i = 0; i < 6; i++) if (Soak(j, a0 + i * 60f + R(-15f, 15f), R(0.02f, 0.06f), R(0.11f, 0.16f))) made++;
            for (int i = 0; i < 4; i++) StartRun(j);
            j.NextSoak = Time.time + 0.35f; j.NextRun = Time.time + 0.5f;
            Plugin.Detail($"[BloodFlow] neck soak: {made}/6 collar stamps, {j.Runs} runs started");
        }

        internal static void Tick()
        {
            if (jobs.Count == 0 && runs.Count == 0) return;
            float now = Time.time;
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                var j = jobs[i];
                if (j.Bone == null || j.B == null || now - j.Start > Lasts) { jobs.RemoveAt(i); continue; }
                float t = (now - j.Start) / Lasts;
                if (now >= j.NextSoak)
                {
                    j.NextSoak = now + R(0.3f, 0.5f);
                    // the soak spreads: lower and bigger as time goes on
                    Soak(j, R(0f, 360f), Mathf.Lerp(0.04f, 0.14f, t) * R(0.8f, 1.2f), Mathf.Lerp(0.13f, 0.2f, t));
                }
                if (now >= j.NextRun && j.Runs < 10) { j.NextRun = now + R(0.4f, 0.8f); StartRun(j); }
            }
            for (int i = runs.Count - 1; i >= 0; i--)
            {
                var r = runs[i];
                if (now < r.Next) continue;
                if (r.B == null || r.B.Root == null || !Step(r)) { runs.RemoveAt(i); continue; }
                r.Next = now + R(0.06f, 0.11f) / Plugin.FlowSpeed.Value;
            }
        }

        // a point on the body round the collar: deg round the neck's up, down from the top (m); cast in from outside onto the body
        static bool Collar(Job j, float deg, float down, out Vector3 hp, out Vector3 hn)
        {
            hp = default; hn = default;
            Vector3 top = j.Bone.TransformPoint(j.LTop), up = j.Bone.TransformDirection(j.LUp).normalized;
            Vector3 side = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.forward).normalized;
            Vector3 radial = Quaternion.AngleAxis(deg, up) * side;
            Vector3 centre = top - up * down;
            var ray = new Ray(centre + radial * 0.35f, -radial);
            float best = float.MaxValue;
            var cols = j.B.Colliders();
            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (c == null) continue;
                if (c.Raycast(ray, out var h, 0.4f) && h.distance < best) { best = h.distance; hp = h.point; hn = h.normal; }
            }
            if (best == float.MaxValue) return false;
            if ((hp - centre).sqrMagnitude > 0.3f * 0.3f) return false;   // something far off (an arm reaching out)
            return true;
        }

        static bool Soak(Job j, float deg, float down, float size)
        {
            if (!Collar(j, deg, down, out var hp, out var hn)) return false;
            BodyPaint.Add(new BodyPaint.Stamp { B = j.B, P = hp, N = hn, Size = size * j.Amount * Plugin.WoundSize.Value, H = 0.15f, Tex = BodyPaint.Pick(Tex.Soak) }, true);
            return true;
        }

        static void StartRun(Job j)
        {
            if (runs.Count >= MaxRuns) return;
            if (!Collar(j, R(0f, 360f), R(0.02f, 0.07f), out var hp, out var hn)) return;
            j.Runs++;
            runs.Add(new Run
            {
                B = j.B, Pos = hp, N = hn,
                Max = Random.Range(18, 34) + (int)(j.Amount * 6f),
                Next = Time.time + R(0.02f, 0.1f),
                Size = R(0.022f, 0.034f) * Mathf.Sqrt(j.Amount) * Plugin.WoundSize.Value,
            });
        }

        // like a wound's trickle step (Bodies.Step), heavier: false = it has ended
        static bool Step(Run r)
        {
            Vector3 next = r.Pos + Vector3.down * R(0.015f, 0.028f) + Vector3.ProjectOnPlane(Random.insideUnitSphere * 0.006f, r.N);
            if (!Bodies.Surface(r.B, next, r.N, out var hp, out var hn)) { Bodies.DripDown(r.B, r.Pos, 1f); return false; }
            Vector3 seg = hp - r.Pos;
            float sl = seg.magnitude;
            if (sl > 0.002f)
                BodyPaint.Add(new BodyPaint.Stamp { B = r.B, P = (hp + r.Pos) * 0.5f, N = (hn + r.N).normalized, Up = seg / sl, Size = r.Size * 0.6f, Len = sl * 0.75f + r.Size * 0.4f, H = 0.07f, Tex = BodyPaint.Pick(Tex.Dot) }, false);
            r.Pos = hp; r.N = hn; r.Steps++;
            r.Size *= 0.985f;
            if (hn.y > 0.75f && r.Steps > 2)
            {
                // lying down: it gathers on the face looking up
                BodyPaint.Add(new BodyPaint.Stamp { B = r.B, P = hp, N = hn, Size = r.Size * 3f, H = 0.08f, Tex = BodyPaint.Pick(Tex.Soak) }, false);
                return false;
            }
            if (hn.y < -0.55f) { Bodies.DripDown(r.B, hp, 1f); return false; }
            return r.Steps < r.Max;
        }
    }
}
