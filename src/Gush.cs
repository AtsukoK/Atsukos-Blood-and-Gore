using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // A gush (2026-12-05, user: like the Bannerlord squirt): a head blown open (Atsuko's Gore) or a limb / head taken off (Visceral
    // Combat) pumps a real stream of blood: a dense line of drops every frame (drawn stretched, they join into one ribbon in the air),
    // stronger with every heartbeat, slowing and fading out; it comes out of the stump, so it swings with the body as the ragdoll falls
    // (the stump's own speed is added: momentum), wanders a little, and pools where it lands (one pool growing, a new one when the
    // stream swings away), splashes and runs on walls.
    internal sealed class Gush
    {
        public Transform Bone, Ign;
        public Vector3 LP, LD, LastPos, Vel;
        public float Start, Until, Period, NextBeat, LastBeat, Power, Emit, Seed;
        public bool HasLast, Short;   // Short: one of the quick spurts of a head bursting (Spurt), no pour after it
        sealed class GPool { public Spray.PoolItem P; public Vector3 At; public float R; }
        readonly List<GPool> pools = new List<GPool>(4);
        struct AirDrop { public Vector3 P0, V0; public float T0, T1, W; }
        readonly List<AirDrop> air = new List<AirDrop>(256);
        public int Drops, Landed;
        internal static int ShownDrops, Oozes, Spurts;

        // (0.12.3, user: "the slow molten chocolate like stream from the head towards the floor") once the body lies still near the
        // floor the pumping stops and the wound pours: a thick slow strand from the wound over the head's edge straight down to the
        // floor, lumps sliding down it, a pool under it growing for the whole pour; at the end it thins and breaks into drips.
        public float OozeStart = -1f, OozeUntil, Still, NextGround, OozeR, NextBlob, NextDrip, OozeFlow, OozeHead;
        public Vector3 OozeFrom, OozeDrip, Floor, FloorN;
        public bool HasBowl; public Vector3 BowlC, BowlA; public float BowlR, BowlTh;   // 0.14.37 (Bowl)
        Vector3 bowlBottom, bowlLip, rimDir;
        Spray.PoolItem oozePool; float nextGrow;

        static readonly List<Gush> list = new List<Gush>();
        internal static int Made, Pools;
        static float Rand(float a, float b) => Random.Range(a, b);

        internal static void Reset() => list.Clear();

        // 0.14.37 Atsuko's Gore (by reflection), right after Begin on a blown head: the real bowl, so the slow pour runs from inside the
        // bowl over the rim's lowest point and down the outside of the head (was a guessed ball round the stream start: floated in the air)
        // centre: the skull's middle; axis: out of the opening; headR: the head's radius there; holeR: the opening's radius (all world)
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

        // bone: what the stump is on; at: where the stream comes out (world); dir: out of it (world); power ~1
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

        // (0.12.4, user) a short spurt as part of a head bursting: a quick hard stream another way than the main one, gone in a moment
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
                Start = now, Until = now + Mathf.Clamp(time * Plugin.SpurtTime.Value, 0.06f, 2f),   // 0.14.35/36 (user: way shorter, much faster): 'Head burst spurt length'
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
                // lying still near the floor: the slow pour takes over from the pumping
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
                    // pumping stopped: the drops already flying finish their way; it waits a little for the body to come to rest (the pour)
                    if ((g.air.Count == 0 && (!Plugin.Ooze.Value || g.Short || now > g.Until + 4f)) || now > g.Until + 6f) list.RemoveAt(i);
                    continue;
                }
                if (!ScopeReach.Allowed(pos, cam, max2)) continue;
                float life = Mathf.Clamp01((now - g.Start) / Mathf.Max(0.1f, g.Until - g.Start));
                float fade = 1f - life * life;
                // the heart: a hard push every beat, slower as it goes
                if (now >= g.NextBeat) { g.LastBeat = now; g.NextBeat = now + g.Period * Rand(0.92f, 1.08f); g.Period *= 1.05f; }
                float pulse = 0.35f + 0.65f * Mathf.Exp(-(now - g.LastBeat) * 6f);
                float speed = g.Power * Mathf.Lerp(1.1f, 4.4f, pulse) * Mathf.Lerp(0.35f, 1f, fade) * Plugin.ArterialPower.Value;
                if (g.Short) speed *= Plugin.SpurtSpeed.Value;   // 0.14.36 (user: a lot faster): 'Head burst spurt speed'
                // it wanders a little (the torn vessel twitches)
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
                    Spray.Stream(pos + d * 0.01f, v, now - back, Rand(0.016f, 0.022f) * g.Power * Mathf.Lerp(0.75f, 1f, pulse) * (g.Short ? 0.5f : 1f), g.Ign, g);   // 0.14.35: spurts half as thick
                    g.Drops++;
                }
                if (Plugin.Mist.Value && k > 0 && Random.value < 0.08f * pulse) Airborne.Mist(pos, d, 25f, 4, speed * 0.6f);
            }
        }

        // (0.12.5, user: the strand started at an odd place above the head, fell dead straight, looked stiff) the pour now wells up from
        // deep in the opening, runs out over the rim and down the outside of the head to its low side, and leaves from there as a
        // stream of slow, heavy drops that keep the head's own motion and fall under gravity: joined into one ribbon they make a strand
        // that swings and curves with the body, thins as it speeds up, carries its lumps down with it, and breaks into drips at the end.
        struct OozeDrop { public Vector3 P, V; public float T0, W; }
        readonly List<OozeDrop> oozeDrops = new List<OozeDrop>(256);
        float oozeEmit;
        Vector3 hc, lowDir, wDir;
        float headR;

        bool IsHead => Bone != null && Bone.name.IndexOf("head", System.StringComparison.OrdinalIgnoreCase) >= 0;
        bool NeckPour => IsHead && Plugin.HeadPourNeck.Value;
        bool OnePoint => HasBowl || NeckPour;   // the pour leaves from one point (no run drawn over the head)

        // the head's middle (from the wound, which is a little inside it), and the low side the blood runs to
        Vector3 DripPoint(Vector3 pos, Vector3 dir)
        {
            // 1.0.6 (user clip: the head's slow pour still hung in the air in front of the face): a head pours from the neck, from deep
            // inside it (the head bone's root, a little down the neck), straight down: the strand comes out of the neck's underside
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
                // the lowest point of the rim: the rim is a circle at BowlTh round the opening's axis
                Vector3 lp = Vector3.ProjectOnPlane(Vector3.down, A);
                if (lp.sqrMagnitude < 1e-3f) lp = Vector3.ProjectOnPlane(Bone.forward, A);   // opening straight up: it spills anywhere
                lp.Normalize();
                rimDir = (A * Mathf.Cos(BowlTh) + lp * Mathf.Sin(BowlTh)).normalized;
                if (Vector3.Dot(A, Vector3.down) > Mathf.Cos(BowlTh)) rimDir = A;               // opening faces the floor: straight out of it
                bowlBottom = C - A * BowlR * 0.2f;
                bowlLip = C + rimDir * (BowlR + 0.003f);
                // 0.14.39 (user: still off - one point, just flowing out): it pours from the rim's lowest point only, out over the edge
                lowDir = rimDir;
                return bowlLip;
            }
            headR = IsHead ? 0.085f : 0.035f;
            // a head stream starts just out from the skull's middle (Gore 0.8.5+); a stump's at the cut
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

        // the way over the head: from deep in the opening, out over the rim, down the outside to the drip point
        int RunSteps => HasBowl ? 14 : 8;   // the bowl path goes a long way round the head
        Vector3 RunPoint(float u)
        {
            if (HasBowl)
            {
                // first quarter: up out of the hollow to the lip (bulging out a little); then over the head's outside to its bottom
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
            // swelling in over the first second, steady, thinning over the last third
            OozeFlow = Mathf.Clamp01((now - OozeStart) / 1f) * (life < 0.65f ? 1f : Mathf.Lerp(1f, 0.15f, (life - 0.65f) / 0.35f));
            OozeFrom = pos;
            Vector3 dp = DripPoint(pos, dir);
            // the body may still settle a little: the floor again when it moved (a new pool if it moved far)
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
            // new drops leave the drip point with the head's motion and a slow push along the surface; at the thin end only now and then
            bool on = OozeFlow > 0.35f || Mathf.PerlinNoise(Seed + 9f, now * 1.6f) > 0.62f;
            if (on) oozeEmit += 55f * dt; else oozeEmit = 0f;
            while (oozeEmit >= 1f && oozeDrops.Count < 240)
            {
                oozeEmit -= 1f;
                float lump = 0.8f + 0.45f * Mathf.PerlinNoise(Seed + 4f, now * 1.8f);   // lumps go down with the drops
                oozeDrops.Add(new OozeDrop { P = dp, V = Vel * 0.9f + lowDir * 0.12f, T0 = now, W = Mathf.Max(OozeFlow, 0.35f) * lump });
            }
            // they fall: gravity, a little drag (thick); gone at the floor
            Vector3 gr = Physics.gravity;
            for (int k = oozeDrops.Count - 1; k >= 0; k--)
            {
                var d = oozeDrops[k];
                d.V += gr * dt; d.V *= 1f - 0.6f * dt;
                d.P += d.V * dt;
                if (d.P.y <= Floor.y + 0.002f || now - d.T0 > 3f) { oozeDrops.RemoveAt(k); continue; }
                oozeDrops[k] = d;
            }
            // the pool keeps spreading while it pours (a body's pool, as under a body that was moved)
            if (now >= nextGrow) { nextGrow = now + 0.5f; Spray.GrowPool(oozePool, OozePoolR() * Mathf.Lerp(0.8f, 1.15f, life)); }
        }

        float OozePoolR() => Mathf.Clamp(0.32f + 0.12f * Power, 0.3f, 0.55f) * Plugin.PoolSize.Value;

        void DrawOoze(float now, float sz)
        {
            float w0 = 0.012f * Mathf.Clamp(Power, 0.8f, 1.3f) * sz;
            // over the head
            if (OozeFlow > 0.05f && !OnePoint)
            {
                Vector3 prevR = RunPoint(0f);
                for (int k = 1; k <= RunSteps; k++) { Vector3 q = RunPoint(k / (float)RunSteps); Airborne.Seg(prevR, q, w0 * Mathf.Lerp(0.6f, 1.1f, OozeFlow)); prevR = q; }
            }
            // the strand: newest first, from the drip point down; it thins as it speeds up
            bool have = OozeFlow > 0.35f; Vector3 prev = OozeDrip; float prevW = w0;
            for (int k = oozeDrops.Count - 1; k >= 0; k--)
            {
                var d = oozeDrops[k];
                float sp = d.V.magnitude;
                float w = w0 * d.W * Mathf.Clamp(Mathf.Sqrt(0.35f / Mathf.Max(sp, 0.35f)), 0.4f, 1f);
                if (have && (d.P - prev).sqrMagnitude < 0.09f * 0.09f) Airborne.Seg(prev, d.P, Mathf.Min(w, prevW));
                else Airborne.Seg(d.P + Vector3.up * w * 1.2f, d.P, w);            // a loose drip
                prev = d.P; prevW = w; have = true;
            }
        }

        // a drop's flight is known (Spray traced it): kept to be drawn as part of the ribbon, w thick
        internal void Shown(Vector3 p0, Vector3 v0, float t0, float t1, float w)
        {
            if (t1 <= t0 || air.Count >= 600) return;
            air.Add(new AirDrop { P0 = p0, V0 = v0, T0 = t0, T1 = t1, W = w });
            ShownDrops++;
        }

        // every frame: each gush's flying drops, in the order they left, joined into one ribbon (a gap too wide breaks it: loose drops)
        internal static void Draw(Vector3 cam)
        {
            if (list.Count == 0) return;
            float now = Time.time, sz = Plugin.DropSize.Value;
            Vector3 gr = Physics.gravity;
            // 1.0.58 (perf): a gush out of view (the Off-screen angle cone) or past 45 m is not drawn this frame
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
                    float w = a.W * sz * Mathf.Lerp(1f, 0.5f, Mathf.Clamp01(t / 0.8f));   // thins out as it goes (breaks into drops)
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

        // ---- 0.13.0: the stream as one smooth tube (StreamTube): from the source out, in the order the drops left; a solid column that
        // ripples more and more (the ripple travels with the blood), necks and breaks into drops of its own further out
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
            float tBreak = Mathf.Lerp(0.24f, 0.42f, H(Seed)) * (Short ? 0.35f : 1f);   // 0.14.36: fast spurts break into drops sooner (short ribbon)
            bool have = false; Vector3 prev = Vector3.zero; int runLen = 0; float lastW = 0f;
            // 1.3.0.13 (user: long streams still look like strands of sausage): the look follows the distance along the stream from the
            // wound (it was timed per drop, then smoothed away): a short solid part, then waves that grow, and pieces of uneven length and
            // thickness that taper at both ends with gaps between (a jet of liquid breaking up)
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
                    // broken off: a drop of its own, rounder the older it is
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
                float solid = w0 * Mathf.Lerp(5f, 9f, H(Seed * 1.7f));   // the solid column out of the wound
                float grow = Smooth01(solid * 0.5f, solid * 3f, along);   // 0 at the wound, 1 further out
                // waves along the stream (beads), wavelength a few widths, growing out
                float lam = w0 * Mathf.Lerp(4.5f, 7f, H(Seed * 2.3f));
                float wave = 1f + (0.12f + 0.4f * grow) * Mathf.Sin(along / lam * Mathf.PI * 2f + Seed * 5f)
                                + 0.15f * grow * Mathf.Sin(along / (lam * 0.43f) * Mathf.PI * 2f + Seed * 9f);
                float neck = Mathf.Lerp(1f, 0.55f, Smooth01(0.7f, 1f, q));
                float r = 0.5f * w * Mathf.Max(0.35f, wave) * neck;
                // pieces past the solid part
                if (along > solid)
                {
                    if (pieceLen <= 0f || along - pieceStart > pieceLen)
                    {
                        if (along - pieceStart > pieceLen && pieceLen > 0f)
                        {   // a gap, then the next piece
                            if (runLen == 1) Airborne.Seg(prev + Vector3.up * lastW * 0.5f, prev, lastW);
                            tube.Break(); runLen = 0; piece++;
                            pieceStart = along + w0 * Mathf.Lerp(0.6f, 2.2f, H(Seed + piece * 3.1f));
                        }
                        else pieceStart = along;
                        pieceLen = w0 * Mathf.Lerp(3f, 11f, H(Seed * 0.7f + piece * 1.37f)) * Mathf.Lerp(1f, 0.55f, grow);
                    }
                    if (along < pieceStart) { prev = p; have = true; continue; }   // in the gap
                    float fp = Mathf.Clamp01((along - pieceStart) / Mathf.Max(pieceLen, 1e-4f));
                    float thick = Mathf.Lerp(0.6f, 1.3f, H(Seed * 4.1f + piece * 2.71f));
                    r *= thick * Mathf.Lerp(0.35f, 1f, Mathf.Sqrt(Mathf.Sin(fp * Mathf.PI)));   // tapered at both ends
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

        // the pour as a tube: up out of the opening, over the rim, down the head, then the falling strand (its lumps ride with it)
        void TubeOoze(float now, float sz)
        {
            if (otube == null) otube = new StreamTube();
            otube.Clear();
            float w0 = 0.012f * Mathf.Clamp(Power, 0.8f, 1.3f) * sz;
            if (OnePoint) { if (OozeFlow > 0.05f) otube.Add(OozeDrip, 0.5f * w0 * Mathf.Lerp(0.6f, 1.1f, OozeFlow), 0f); else otube.Break(); }   // 0.14.39: from the one point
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

        // a drop of this gush landed: into the nearest of its few pools (they grow), a new one only well away from them
        internal void Land(Vector3 p, Vector3 n, Vector3 v)
        {
            Landed++;
            // (0.14.11, user: the small squirts and arteries on bullet wounds left growing pools) a short spurt leaves only marks along its
            // way: a teardrop splat pointing the way it flew (or a few drops when it came down steep), no pool, no round splats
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
                    // (0.12.2, user: the stream's landing wanted a bigger effect) the pool under it grows quickly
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
            // 0.14.6: now and then a crown splash where it hammers down (a ripple when it lands in its pool)
            if (Landed % 4 == 1) Crown.Splash(p, n, v, 0.016f, Spray.OnPool(p));
            if (Landed % 2 == 0) Spray.StreamMark(p, n, v);
            // 0.14.0: every 5th landing a medium splat from the sheets where it hits (a stream hammering one spot: heavy, round)
            if (Landed % 5 == 0 && World.Stamps) World.Stamp(p + Random.insideUnitSphere * 0.03f, n, v, Random.Range(0.06f, 0.11f), World.StampMedium);
        }

        // where the stream lands: drops jump back up and out (a splash you can see), the faster it comes the more and higher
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
                // in the air till it comes back down to the surface (on a floor), a short hop off a wall
                float up = Vector3.Dot(dv, Vector3.up);
                float t = n.y > 0.6f ? Mathf.Clamp(2f * up / 9.81f, 0.08f, 0.35f) : Rand(0.1f, 0.25f);
                Airborne.Add(p + n * 0.01f, dv, now, now + t, Rand(0.004f, 0.008f) * Mathf.Clamp(Power, 0.7f, 1.3f));
            }
        }

        // 1.0.2: gushes on bones that went with a cut-off piece stop (they pumped from a hidden bone in the air)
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
