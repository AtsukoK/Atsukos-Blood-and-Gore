using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal sealed class Gush
    {
        public Transform Bone, Ign;
        public Vector3 LP, LD, LastPos, Vel;
        public float Start, Until, Period, NextBeat, LastBeat, Power, Emit, Seed;
        public bool HasLast, Short;
        sealed class GPool { public Spray.PoolItem P; public Vector3 At; public float R; }
        readonly List<GPool> pools = new List<GPool>(4);
        struct AirDrop { public Vector3 P0, V0; public float T0, T1, W; }
        readonly List<AirDrop> air = new List<AirDrop>(256);
        public int Drops, Landed;
        internal static int ShownDrops, Oozes, Spurts;

        public float OozeStart = -1f, OozeUntil, Still, NextGround, OozeR, NextBlob, NextDrip, OozeFlow, OozeHead;
        public Vector3 OozeFrom, OozeDrip, Floor, FloorN;
        public bool HasBowl; public Vector3 BowlC, BowlA; public float BowlR, BowlTh;
        Vector3 bowlBottom, bowlLip, rimDir;
        Spray.PoolItem oozePool; float nextGrow;

        static readonly List<Gush> list = new List<Gush>();
        internal static int Made, Pools;
        static float Rand(float a, float b) => Random.Range(a, b);

        internal static void Reset() => list.Clear();

        public static void Bowl(Transform bone, Vector3 centre, Vector3 axis, float headR, float holeR)
        {
            if (bone == null) return;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var g = list[i];
                if (g.Bone != bone || g.Short) continue;
                g.HasBowl = true;
                g.BowlC = bone.InverseTransformPoint(centre);
                g.BowlA = bone.InverseTransformDirection(axis.normalized);
                g.BowlR = Mathf.Clamp(headR, 0.06f, 0.15f);
                g.BowlTh = 2f * Mathf.Asin(Mathf.Min(0.95f, holeR / (2f * g.BowlR)));
                Bowls++;
                Plugin.Detail($"[BloodFlow] gush bowl on {bone.name}: head radius {g.BowlR:0.000}, opening {holeR:0.000} ({g.BowlTh * Mathf.Rad2Deg:0} deg)");
                return;
            }
        }
        internal static int Bowls;

        public static void Begin(Transform bone, Vector3 at, Vector3 dir, float power)
        {
            if (!Plugin.Gushes.Value || bone == null || !World.Ready) return;
            foreach (var g in list) if (g.Bone == bone && !g.Short) return;
            if (list.Count >= 24) { int k = list.FindIndex(x => x.Short); list.RemoveAt(k >= 0 ? k : 0); }
            float now = Time.time;
            var pl = bone.GetComponentInParent<Player>();
            var gu = new Gush
            {
                Bone = bone, Ign = pl != null ? ((Component)pl).transform : bone.root,
                LP = bone.InverseTransformPoint(at), LD = bone.InverseTransformDirection(dir.normalized),
                Start = now, Until = now + Plugin.GushTime.Value * Rand(0.8f, 1.2f),
                Period = Rand(0.48f, 0.6f), NextBeat = now, Power = Mathf.Clamp(power, 0.5f, 1.6f), Seed = Rand(0f, 100f)
            };
            list.Add(gu);
            Made++;
            Plugin.Detail($"[BloodFlow] gush from {bone.name} ({gu.Until - now:0.0} s)");
        }

        public static void Spurt(Transform bone, Vector3 at, Vector3 dir, float power, float time)
        {
            if (!Plugin.Gushes.Value || bone == null || !World.Ready) return;
            if (list.Count >= 24) { int k = list.FindIndex(x => x.Short); list.RemoveAt(k >= 0 ? k : 0); }
            float now = Time.time;
            var pl = bone.GetComponentInParent<Player>();
            list.Add(new Gush
            {
                Bone = bone, Ign = pl != null ? ((Component)pl).transform : bone.root, Short = true,
                LP = bone.InverseTransformPoint(at), LD = bone.InverseTransformDirection(dir.normalized),
                Start = now, Until = now + Mathf.Clamp(time * Plugin.SpurtTime.Value, 0.06f, 2f),
                Period = Rand(0.18f, 0.28f), NextBeat = now, Power = Mathf.Clamp(power, 0.5f, 1.8f), Seed = Rand(0f, 100f)
            });
            Spurts++;
        }

        internal static void Tick(Vector3 cam, float dt)
        {
            if (list.Count == 0) return;
            float now = Time.time, max2 = Plugin.MaxDistance.Value * Plugin.MaxDistance.Value;
            dt = Mathf.Clamp(dt, 0.001f, 0.05f);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var g = list[i];
                if (g.Bone == null || !Plugin.Gushes.Value)
                {
                    if (g.air.Count == 0 || now > g.Until + 3f) list.RemoveAt(i);
                    continue;
                }
                Vector3 pos = g.Bone.TransformPoint(g.LP);
                Vector3 dir = g.Bone.TransformDirection(g.LD).normalized;
                if (g.HasLast) g.Vel = Vector3.Lerp(g.Vel, Vector3.ClampMagnitude((pos - g.LastPos) / dt, 6f), 0.3f);
                g.LastPos = pos; g.HasLast = true;
                g.Still = g.Vel.magnitude < 0.25f ? g.Still + dt : 0f;
                if (g.OozeStart < 0f && !g.Short && Plugin.Ooze.Value && g.Still > 0.4f && now > g.Start + 0.8f && now >= g.NextGround && now < g.Until + 4f)
                {
                    g.NextGround = now + 0.3f;
                    Vector3 dp = g.DripPoint(pos, dir);
                    if (Spray.Ground(dp + Vector3.up * 0.03f, 0.9f, g.Ign, out var h) && h.normal.y > 0.5f)
                    {
                        g.OozeStart = now; g.OozeUntil = now + Plugin.OozeTime.Value * Rand(0.85f, 1.15f);
                        g.Until = Mathf.Min(g.Until, now + 0.3f);
                        g.Floor = h.point; g.FloorN = h.normal; g.OozeFrom = pos; g.OozeDrip = dp;
                        g.oozePool = Spray.Pool(h.point, h.normal, g.OozePoolR() * 0.8f, true, g.Ign);
                        Oozes++;
                        Plugin.Detail($"[BloodFlow] slow pour from {g.Bone.name}: {dp.y - h.point.y:0.00} m to the floor, {g.OozeUntil - now:0} s");
                    }
                }
                if (g.OozeStart >= 0f)
                {
                    if (now > g.OozeUntil) { if (g.air.Count == 0) list.RemoveAt(i); continue; }
                    g.TickOoze(pos, dir, now, dt);
                    if (now > g.Until) continue;
                }
                else if (now > g.Until)
                {
                    if ((g.air.Count == 0 && (!Plugin.Ooze.Value || g.Short || now > g.Until + 4f)) || now > g.Until + 6f) list.RemoveAt(i);
                    continue;
                }
                if (!ScopeReach.Allowed(pos, cam, max2)) continue;
                float life = Mathf.Clamp01((now - g.Start) / Mathf.Max(0.1f, g.Until - g.Start));
                float fade = 1f - life * life;
                if (now >= g.NextBeat) { g.LastBeat = now; g.NextBeat = now + g.Period * Rand(0.92f, 1.08f); g.Period *= 1.05f; }
                float pulse = 0.35f + 0.65f * Mathf.Exp(-(now - g.LastBeat) * 6f);
                float speed = g.Power * Mathf.Lerp(1.1f, 4.4f, pulse) * Mathf.Lerp(0.35f, 1f, fade) * Plugin.ArterialPower.Value;
                if (g.Short) speed *= Plugin.SpurtSpeed.Value;
                Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
                Vector3 up2 = Vector3.Cross(side, dir);
                float a1 = (Mathf.PerlinNoise(g.Seed, now * 1.3f) - 0.5f) * 30f, a2 = (Mathf.PerlinNoise(g.Seed + 7f, now * 1.1f) - 0.5f) * 30f;
                Vector3 d = Quaternion.AngleAxis(a1, up2) * (Quaternion.AngleAxis(a2, side) * dir);
                float rate = 120f * Mathf.Lerp(0.3f, 1f, pulse) * Mathf.Lerp(0.25f, 1f, fade);
                g.Emit += rate * dt;
                int k = 0;
                while (g.Emit >= 1f && k < 12)
                {
                    g.Emit -= 1f; k++;
                    float back = Rand(0f, dt);
                    Vector3 v = (d + Random.insideUnitSphere * 0.01f).normalized * speed * Rand(0.96f, 1.04f) + g.Vel * 0.8f;
                    Spray.Stream(pos + d * 0.01f, v, now - back, Rand(0.016f, 0.022f) * g.Power * Mathf.Lerp(0.75f, 1f, pulse) * (g.Short ? 0.5f : 1f), g.Ign, g);
                    g.Drops++;
                }
                if (Plugin.Mist.Value && k > 0 && Random.value < 0.08f * pulse) Airborne.Mist(pos, d, 25f, 4, speed * 0.6f);
            }
        }

        struct OozeDrop { public Vector3 P, V; public float T0, W; }
        readonly List<OozeDrop> oozeDrops = new List<OozeDrop>(256);
        float oozeEmit;
        Vector3 hc, lowDir, wDir;
        float headR;

        bool IsHead => Bone != null && Bone.name.IndexOf("head", System.StringComparison.OrdinalIgnoreCase) >= 0;
        bool NeckPour => IsHead && Plugin.HeadPourNeck.Value;
        bool OnePoint => HasBowl || NeckPour;

        Vector3 DripPoint(Vector3 pos, Vector3 dir)
        {
            if (NeckPour)
            {
                Vector3 root = Bone.parent != null ? Vector3.Lerp(Bone.position, Bone.parent.position, 0.35f) : Bone.position;
                headR = 0.02f; hc = root; wDir = Vector3.down; lowDir = Vector3.down;
                return root + Vector3.down * 0.015f;
            }
            if (HasBowl && Bone != null)
            {
                Vector3 C = Bone.TransformPoint(BowlC), A = Bone.TransformDirection(BowlA).normalized;
                headR = BowlR; hc = C; wDir = A;
                Vector3 lp = Vector3.ProjectOnPlane(Vector3.down, A);
                if (lp.sqrMagnitude < 1e-3f) lp = Vector3.ProjectOnPlane(Bone.forward, A);
                lp.Normalize();
                rimDir = (A * Mathf.Cos(BowlTh) + lp * Mathf.Sin(BowlTh)).normalized;
                if (Vector3.Dot(A, Vector3.down) > Mathf.Cos(BowlTh)) rimDir = A;
                bowlBottom = C - A * BowlR * 0.2f;
                bowlLip = C + rimDir * (BowlR + 0.003f);
                lowDir = rimDir;
                return bowlLip;
            }
            headR = IsHead ? 0.085f : 0.035f;
            hc = IsHead ? pos - dir * 0.01f : pos + dir * 0.03f - dir * headR;
            wDir = dir;
            Vector3 down = Vector3.down;
            if (dir.y < -0.3f) lowDir = (dir * 0.5f + down).normalized;
            else
            {
                Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
                if (flat.sqrMagnitude < 0.01f) flat = Vector3.ProjectOnPlane(Bone != null ? Bone.forward : Vector3.forward, Vector3.up);
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
                lowDir = (flat.normalized * 0.6f + down).normalized;
            }
            return hc + lowDir * (headR + 0.004f);
        }

        int RunSteps => HasBowl ? 14 : 8;
        Vector3 RunPoint(float u)
        {
            if (HasBowl)
            {
                if (u < 0.25f) { float t = u / 0.25f; return Vector3.Lerp(bowlBottom, bowlLip, t) + wDir * Mathf.Sin(t * Mathf.PI) * 0.012f; }
                return hc + Vector3.Slerp(rimDir, Vector3.down, (u - 0.25f) / 0.75f) * (headR + 0.004f);
            }
            Vector3 d = Vector3.Slerp(wDir, lowDir, u);
            float rad = Mathf.Lerp(headR * 0.25f, headR + 0.004f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.3f)));
            return hc + d * rad;
        }

        void TickOoze(Vector3 pos, Vector3 dir, float now, float dt)
        {
            float life = Mathf.Clamp01((now - OozeStart) / Mathf.Max(1f, OozeUntil - OozeStart));
            OozeFlow = Mathf.Clamp01((now - OozeStart) / 1f) * (life < 0.65f ? 1f : Mathf.Lerp(1f, 0.15f, (life - 0.65f) / 0.35f));
            OozeFrom = pos;
            Vector3 dp = DripPoint(pos, dir);
            if ((dp - OozeDrip).sqrMagnitude > 0.03f * 0.03f && now >= NextGround)
            {
                NextGround = now + 0.5f;
                if (Spray.Ground(dp + Vector3.up * 0.03f, 0.9f, Ign, out var h) && h.normal.y > 0.5f)
                {
                    if ((h.point - Floor).sqrMagnitude > 0.25f * 0.25f) { oozePool = Spray.Pool(h.point, h.normal, OozePoolR() * 0.8f, true, Ign); Pools++; }
                    Floor = h.point; FloorN = h.normal;
                }
            }
            OozeDrip = dp;
            bool on = OozeFlow > 0.35f || Mathf.PerlinNoise(Seed + 9f, now * 1.6f) > 0.62f;
            if (on) oozeEmit += 55f * dt; else oozeEmit = 0f;
            while (oozeEmit >= 1f && oozeDrops.Count < 240)
            {
                oozeEmit -= 1f;
                float lump = 0.8f + 0.45f * Mathf.PerlinNoise(Seed + 4f, now * 1.8f);
                oozeDrops.Add(new OozeDrop { P = dp, V = Vel * 0.9f + lowDir * 0.12f, T0 = now, W = Mathf.Max(OozeFlow, 0.35f) * lump });
            }
            Vector3 gr = Physics.gravity;
            for (int k = oozeDrops.Count - 1; k >= 0; k--)
            {
                var d = oozeDrops[k];
                d.V += gr * dt; d.V *= 1f - 0.6f * dt;
                d.P += d.V * dt;
                if (d.P.y <= Floor.y + 0.002f || now - d.T0 > 3f) { oozeDrops.RemoveAt(k); continue; }
                oozeDrops[k] = d;
            }
            if (now >= nextGrow) { nextGrow = now + 0.5f; Spray.GrowPool(oozePool, OozePoolR() * Mathf.Lerp(0.8f, 1.15f, life)); }
        }

        float OozePoolR() => Mathf.Clamp(0.32f + 0.12f * Power, 0.3f, 0.55f) * Plugin.PoolSize.Value;

        void DrawOoze(float now, float sz)
        {
            float w0 = 0.012f * Mathf.Clamp(Power, 0.8f, 1.3f) * sz;
            if (OozeFlow > 0.05f && !OnePoint)
            {
                Vector3 prevR = RunPoint(0f);
                for (int k = 1; k <= RunSteps; k++) { Vector3 q = RunPoint(k / (float)RunSteps); Airborne.Seg(prevR, q, w0 * Mathf.Lerp(0.6f, 1.1f, OozeFlow)); prevR = q; }
            }
            bool have = OozeFlow > 0.35f; Vector3 prev = OozeDrip; float prevW = w0;
            for (int k = oozeDrops.Count - 1; k >= 0; k--)
            {
                var d = oozeDrops[k];
                float sp = d.V.magnitude;
                float w = w0 * d.W * Mathf.Clamp(Mathf.Sqrt(0.35f / Mathf.Max(sp, 0.35f)), 0.4f, 1f);
                if (have && (d.P - prev).sqrMagnitude < 0.09f * 0.09f) Airborne.Seg(prev, d.P, Mathf.Min(w, prevW));
                else Airborne.Seg(d.P + Vector3.up * w * 1.2f, d.P, w);
                prev = d.P; prevW = w; have = true;
            }
        }

        internal void Shown(Vector3 p0, Vector3 v0, float t0, float t1, float w)
        {
            if (t1 <= t0 || air.Count >= 600) return;
            air.Add(new AirDrop { P0 = p0, V0 = v0, T0 = t0, T1 = t1, W = w });
            ShownDrops++;
        }

        internal static void Draw(Vector3 cam)
        {
            if (list.Count == 0) return;
            float now = Time.time, sz = Plugin.DropSize.Value;
            Vector3 gr = Physics.gravity;
            Transform eye = null; try { eye = Blood.Eye(); } catch { }
            bool offOn = Plugin.OffScreenSlow.Value && eye != null;
            Vector3 fwd = offOn ? eye.forward : Vector3.forward, ep = offOn ? eye.position : cam;
            float cosA = Mathf.Cos(Plugin.OffScreenAngle.Value * Mathf.Deg2Rad);
            foreach (var g in list)
            {
                var air = g.air;
                int keep = 0;
                for (int i = 0; i < air.Count; i++) if (now < air[i].T1) air[keep++] = air[i];
                if (keep < air.Count) air.RemoveRange(keep, air.Count - keep);
                Vector3 to = g.LastPos - ep; float dist = to.magnitude;
                if (dist > 45f) continue;
                if (offOn && dist > 3f && Vector3.Dot(to, fwd) < dist * cosA - 1.2f) continue;
                bool smooth = Plugin.SmoothStreams.Value && StreamTube.Ready;
                if (g.OozeStart >= 0f && now <= g.OozeUntil && (g.OozeDrip - cam).sqrMagnitude < 45f * 45f) { if (smooth) g.TubeOoze(now, sz); else g.DrawOoze(now, sz); }
                if (smooth) { g.TubeGush(now, sz, cam); continue; }
                bool have = false; Vector3 prev = Vector3.zero; float prevW = 0f;
                for (int i = 0; i < g.air.Count; i++)
                {
                    var a = g.air[i];
                    if (now < a.T0) continue;
                    float t = now - a.T0;
                    Vector3 p = a.P0 + a.V0 * t + 0.5f * gr * t * t;
                    if ((p - cam).sqrMagnitude > 45f * 45f) { have = false; continue; }
                    float w = a.W * sz * Mathf.Lerp(1f, 0.5f, Mathf.Clamp01(t / 0.8f));
                    if (have && (p - prev).sqrMagnitude < 0.25f * 0.25f) Airborne.Seg(prev, p, Mathf.Min(w, prevW));
                    else
                    {
                        Vector3 v = a.V0 + gr * t;
                        Airborne.Seg(p - v * 0.01f, p, w * 0.8f);
                    }
                    prev = p; prevW = w; have = true;
                }
            }
        }

        StreamTube tube, otube;
        static readonly System.Comparison<AirDrop> byT0 = (x, y) => x.T0.CompareTo(y.T0);
        static float H(float x) { float s = Mathf.Sin(x * 12.9898f) * 43758.5453f; return s - Mathf.Floor(s); }
        static float Smooth01(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }

        void TubeGush(float now, float sz, Vector3 cam)
        {
            if (air.Count == 0) return;
            air.Sort(byT0);
            if (tube == null) tube = new StreamTube();
            tube.Clear();
            Vector3 gr = Physics.gravity;
            float tBreak = Mathf.Lerp(0.24f, 0.42f, H(Seed)) * (Short ? 0.35f : 1f);
            bool have = false; Vector3 prev = Vector3.zero; int runLen = 0; float lastW = 0f;
            float along = 0f, pieceStart = 0f, pieceLen = 0f; int piece = 0; float w0 = 0f;
            for (int i = air.Count - 1; i >= 0; i--)
            {
                var a = air[i];
                if (now < a.T0) continue;
                float t = now - a.T0;
                Vector3 p = a.P0 + a.V0 * t + 0.5f * gr * t * t;
                float w = a.W * sz;
                if (w0 <= 0f) w0 = w;
                float tb = tBreak * (0.85f + 0.3f * H(a.T0 * 7.3f));
                if ((p - cam).sqrMagnitude > 45f * 45f || t > tb)
                {
                    if (runLen == 1) Airborne.Seg(prev + Vector3.up * lastW * 0.5f, prev, lastW);
                    tube.Break(); have = false; runLen = 0;
                    if (t > tb && (p - cam).sqrMagnitude < 45f * 45f)
                    {
                        Vector3 vel = a.V0 + gr * t;
                        float wd = w * Mathf.Lerp(0.45f, 0.75f, H(a.T0 * 3.1f));
                        Airborne.Seg(p - vel * Mathf.Lerp(0.012f, 0.004f, Mathf.Clamp01((t - tb) / 0.3f)), p, wd);
                    }
                    continue;
                }
                float q = t / tb;
                if (have) along += (p - prev).magnitude;
                float solid = w0 * Mathf.Lerp(5f, 9f, H(Seed * 1.7f));
                float grow = Smooth01(solid * 0.5f, solid * 3f, along);
                float lam = w0 * Mathf.Lerp(4.5f, 7f, H(Seed * 2.3f));
                float wave = 1f + (0.12f + 0.4f * grow) * Mathf.Sin(along / lam * Mathf.PI * 2f + Seed * 5f)
                                + 0.15f * grow * Mathf.Sin(along / (lam * 0.43f) * Mathf.PI * 2f + Seed * 9f);
                float neck = Mathf.Lerp(1f, 0.55f, Smooth01(0.7f, 1f, q));
                float r = 0.5f * w * Mathf.Max(0.35f, wave) * neck;
                if (along > solid)
                {
                    if (pieceLen <= 0f || along - pieceStart > pieceLen)
                    {
                        if (along - pieceStart > pieceLen && pieceLen > 0f)
                        {
                            if (runLen == 1) Airborne.Seg(prev + Vector3.up * lastW * 0.5f, prev, lastW);
                            tube.Break(); runLen = 0; piece++;
                            pieceStart = along + w0 * Mathf.Lerp(0.6f, 2.2f, H(Seed + piece * 3.1f));
                        }
                        else pieceStart = along;
                        pieceLen = w0 * Mathf.Lerp(3f, 11f, H(Seed * 0.7f + piece * 1.37f)) * Mathf.Lerp(1f, 0.55f, grow);
                    }
                    if (along < pieceStart) { prev = p; have = true; continue; }
                    float fp = Mathf.Clamp01((along - pieceStart) / Mathf.Max(pieceLen, 1e-4f));
                    float thick = Mathf.Lerp(0.6f, 1.3f, H(Seed * 4.1f + piece * 2.71f));
                    r *= thick * Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(Mathf.Sin(fp * Mathf.PI)));
                }
                else if (have && (p - prev).sqrMagnitude > 0.12f * 0.12f)
                {
                    if (runLen == 1) Airborne.Seg(prev + Vector3.up * lastW * 0.5f, prev, lastW);
                    tube.Break(); runLen = 0;
                }
                tube.Add(p, r, t); prev = p; have = true; runLen++; lastW = r * 2f;
            }
            if (runLen == 1) Airborne.Seg(prev + Vector3.up * lastW * 0.5f, prev, lastW);
            tube.Draw();
        }

        void TubeOoze(float now, float sz)
        {
            if (otube == null) otube = new StreamTube();
            otube.Clear();
            float w0 = 0.012f * Mathf.Clamp(Power, 0.8f, 1.3f) * sz;
            if (OnePoint) { if (OozeFlow > 0.05f) otube.Add(OozeDrip, 0.5f * w0 * Mathf.Lerp(0.6f, 1.1f, OozeFlow), 0f); else otube.Break(); }
            else if (OozeFlow > 0.05f)
                for (int k = 0; k <= RunSteps; k++) otube.Add(RunPoint(k / (float)RunSteps), 0.5f * w0 * Mathf.Lerp(0.6f, 1.1f, OozeFlow) * (k == 0 ? 0.6f : 1f), 0f);
            else otube.Break();
            bool have = OozeFlow > 0.35f && otube.Count > 0; Vector3 prev = have ? otube.Last : Vector3.zero; int runLen = have ? 2 : 0; float lastW = w0;
            for (int k = oozeDrops.Count - 1; k >= 0; k--)
            {
                var d = oozeDrops[k];
                float sp = d.V.magnitude;
                float w = w0 * d.W * Mathf.Clamp(Mathf.Sqrt(0.35f / Mathf.Max(sp, 0.35f)), 0.4f, 1f);
                if (!have || (d.P - prev).sqrMagnitude > 0.09f * 0.09f)
                {
                    if (runLen == 1) Airborne.Seg(prev + Vector3.up * lastW, prev, lastW);
                    otube.Break(); runLen = 0;
                }
                otube.Add(d.P, 0.5f * w, now - d.T0); prev = d.P; have = true; runLen++; lastW = w;
            }
            if (runLen == 1) Airborne.Seg(prev + Vector3.up * lastW, prev, lastW);
            otube.Draw();
        }

        internal void Land(Vector3 p, Vector3 n, Vector3 v)
        {
            Landed++;
            if (Short)
            {
                Splash(p, n, v);
                if (Landed % 2 == 0 && World.Stamps)
                {
                    Vector3 tang = Vector3.ProjectOnPlane(v, n);
                    bool glancing = tang.magnitude > v.magnitude * 0.35f;
                    World.Stamp(p, n, tang, glancing ? Random.Range(0.025f, 0.045f) : Random.Range(0.02f, 0.035f), glancing ? World.ImpactAngled : World.StampDrops);
                }
                return;
            }
            if (n.y > 0.6f)
            {
                GPool best = null; float bd = float.MaxValue;
                foreach (var q in pools) { float d = (p - q.At).magnitude - q.R; if (d < bd) { bd = d; best = q; } }
                if (best != null && (bd < 0.3f || pools.Count >= 4))
                {
                    if (best.R < 0.5f)
                    {
                        best.R = Mathf.Min(best.R + (bd < 0.3f ? 0.004f : 0.0015f), 0.5f);
                        if (Landed % 2 == 0) Spray.GrowPool(best.P, best.R);
                    }
                }
                else
                {
                    var q = new GPool { At = p, R = 0.1f };
                    q.P = Spray.Pool(p + n * 0.005f, n, q.R, false, null);
                    pools.Add(q); Pools++;
                }
            }
            Splash(p, n, v);
            if (Landed % 4 == 1) Crown.Splash(p, n, v, 0.016f, Spray.OnPool(p));
            if (Landed % 2 == 0) Spray.StreamMark(p, n, v);
            if (Landed % 5 == 0 && World.Stamps) World.Stamp(p + Random.insideUnitSphere * 0.03f, n, v, Random.Range(0.06f, 0.11f), World.StampMedium);
        }

        void Splash(Vector3 p, Vector3 n, Vector3 v)
        {
            float sp = v.magnitude;
            int count = Mathf.Clamp(Mathf.RoundToInt(2f + sp * 0.8f), 2, 6);
            Vector3 along = Vector3.ProjectOnPlane(v, n);
            along = along.sqrMagnitude > 1e-4f ? along.normalized : Vector3.zero;
            float now = Time.time;
            for (int i = 0; i < count; i++)
            {
                Vector3 side = Vector3.ProjectOnPlane(Random.onUnitSphere, n).normalized;
                Vector3 dv = n * Rand(0.6f, 1.5f) * Mathf.Clamp(sp * 0.25f, 0.6f, 1.4f) + side * Rand(0.3f, 1.1f) + along * Rand(0.2f, 0.9f);
                float up = Vector3.Dot(dv, Vector3.up);
                float t = n.y > 0.6f ? Mathf.Clamp(2f * up / 9.81f, 0.08f, 0.35f) : Rand(0.1f, 0.25f);
                Airborne.Add(p + n * 0.01f, dv, now, now + t, Rand(0.004f, 0.008f) * Mathf.Clamp(Power, 0.7f, 1.3f));
            }
        }

        internal static int DropBones(System.Collections.Generic.HashSet<Transform> bones, Transform cutBone, Vector3 C, Vector3 ax)
        {
            int n = 0;
            foreach (var g in list)
            {
                if (g.Bone == null) continue;
                bool off = bones.Contains(g.Bone) && g.Bone != cutBone || g.Bone == cutBone && Vector3.Dot(g.Bone.TransformPoint(g.LP) - C, ax) > 0.005f;
                if (!off) continue;
                g.Bone = null; g.Until = Mathf.Min(g.Until, Time.time); n++;
            }
            return n;
        }

        internal static string Summary() => $"gushes {Made} ({list.Count} running), gush pools {Pools}, gush drops {ShownDrops}, slow pours {Oozes} (bowl shaped {Bowls}), burst spurts {Spurts}, stream tube rings drawn {StreamTube.Rings}";
    }
}
