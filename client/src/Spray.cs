using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static partial class Spray
    {
        internal const int KStain = 0, KDrop = 1, KSpatter = 2, KStream = 3;

        struct Landing
        {
            public float At;
            public Vector3 P, N, Dir;
            public float Size, Travel, Speed;
            public int Kind;
            public bool Main;
            public bool Head;
            public bool Keep;
            public float Big;
            public bool Drips;
            public Gush G;
            public Collider Hit;
            public int Burst;
            public Vector3 From;
        }

        struct Flight
        {
            public Vector3 P, V, Origin;
            public float Size, T0;
            public int Kind;
            public bool Main, Head, Keep;
            public float Big;
            public bool Drips;
            public Transform Ign;
            public Gush G;
            public int Burst;
        }

        sealed class Run
        {
            public Vector3 P, N, Down;
            public float Len, W, Start, Dur;
            public bool DripAtEnd;
            public int Id, Tile, Segs;
            public int[] Slots = new int[8];
            public bool Shader;
            public bool FloorEnd;
            public Vector3 FloorP, FloorN;
            public Vector3 Side;
            public Stream_ Flow; public int EndKind; public RaycastHit EndHit; public Vector3 EndTo; public Stream_ EndOther;
            public int DripCount;
        }

        internal sealed class Finger
        {
            public readonly List<Vector3> Pts = new List<Vector3>();
            public readonly List<Vector3> Ns = new List<Vector3>();
            public readonly List<float> At = new List<float>();
            public float Len, W, Delay, LastG;
            public int[] Slots;
            public int Id;
            public bool Edge, EdgeDone;
            public Vector3 EdgeFrom;
        }

        internal sealed class PoolItem
        {
            public Vector3 C, N;
            public float MaxR, Start, Angle, Aspect, LastR, LastF;
            public Vector3 FlowN;
            public int Slot, Id, Tile;
            public bool Frozen;
            public readonly List<Finger> Fingers = new List<Finger>();
            public bool Shader;
            public float Tau, Seed, ArmSpeed, Ref;
            public bool Shallow;
            public float Off, MinDrop;
            public Vector4 Arms01, Arms23;
        }

        static readonly List<Landing> landings = new List<Landing>();
        static readonly Queue<Flight> flights = new Queue<Flight>();
        static readonly List<Run> runs = new List<Run>();
        static readonly List<PoolItem> pools = new List<PoolItem>();
        static readonly Queue<(Vector3 o, Vector3 d, float e, float c, Transform ign, bool head, Body hb, int hn, string cal)> bursts = new Queue<(Vector3, Vector3, float, float, Transform, bool, Body, int, string)>();
        static float nextRuns, nextPools;
        internal static int Bursts, Stains, Drops, RunsMade, Raycasts, Spatters, Smears, Fingers;
        static int mask, bodyMask;
        internal static int WorldMask => mask;

        internal static void Reset()
        {
            landings.Clear(); flights.Clear(); Gush.Reset(); runs.Clear(); pools.Clear(); bursts.Clear(); drippers.Clear(); edgeChecks.Clear(); curtainsDue.Clear(); FlowReset();
            Airborne.Clear();
            killWait.Clear(); System.Array.Clear(bBody, 0, BurstRing); System.Array.Clear(bId, 0, BurstRing); HitBody = null;
            Squib.Clear();
            Atsuko.BloodFlow.Crown.Clear();
            Atsuko.BloodFlow.Mist.Clear();
            try { mask = EFTHardSettings.Instance.ENVIRONMENT_HIT_MASK; } catch { mask = Physics.DefaultRaycastLayers; }
            if (mask == 0) mask = Physics.DefaultRaycastLayers;
            int body = 0;
            foreach (var n in new[] { "Player", "HitCollider", "Deadbody" }) { int l = LayerMask.NameToLayer(n); if (l >= 0) body |= 1 << l; }
            mask &= ~body;
            bodyMask = body;
        }

        static float Rand(float a, float b) => Random.Range(a, b);
        static float AirW(float size) => Mathf.Clamp(size * 0.35f, 0.0018f, 0.011f) * Plugin.AllSize.Value;
        static float Rand2(int id, float a, float b) => Mathf.Lerp(a, b, ((id * 2654435761u) >> 8 & 0xFFFF) / 65535f);

        static readonly int sT_blood__game_wall_blood = Atsuko.Gore.Steps.Id("blood: game wall blood");
        internal static void GameBehind(Vector3 from, Vector3 dir, float energy)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (!Plugin.GameWall.Value || !World.Ready) return;
            Raycasts++;
            float reach = Mathf.Lerp(2f, 4f, energy);
            if (Physics.Raycast(from, dir, out var h, reach, mask, QueryTriggerInteraction.Ignore))
            {
                World.GameWallBlood(h.point, h.normal);
                World.Axes(h.normal, Rand(0f, 360f), out var r1, out var f1);
                int extra = energy > 0.6f ? 2 : 1;
                for (int i = 0; i < extra; i++)
                {
                    var off = Random.insideUnitCircle * 0.18f;
                    Vector3 p = h.point + r1 * off.x + f1 * off.y;
                    Raycasts++;
                    if (Physics.Raycast(p + h.normal * 0.1f, -h.normal, out var h2, 0.2f, mask, QueryTriggerInteraction.Ignore)) World.GameWallBlood(h2.point, h2.normal);
                }
            }
            else if (Ground(from + dir * 0.6f, 2.5f, null, out var g)) World.GameWallBlood(g.point, g.normal);
        } finally { Atsuko.Gore.Steps.Add(sT_blood__game_wall_blood, __st0); } }

        internal static bool Ground(Vector3 from, float dist, Transform ignore, out RaycastHit hit)
        {
            Raycasts++;
            if (!Physics.Raycast(from, Vector3.down, out hit, dist, mask, QueryTriggerInteraction.Ignore)) return false;
            if (ignore != null && hit.collider != null && hit.collider.transform.IsChildOf(ignore))
            {
                Raycasts++;
                return Physics.Raycast(hit.point + Vector3.down * 0.01f, Vector3.down, out hit, dist, mask, QueryTriggerInteraction.Ignore);
            }
            return true;
        }

        internal static void Drop(Vector3 p, Vector3 n, float size, float delay)
        {
            landings.Add(new Landing { At = Time.time + delay, P = p, N = n, Dir = Vector3.down, Size = size, Kind = KDrop });
        }

        internal static void DropFrom(Vector3 from, Vector3 p, Vector3 n, float size, float delay)
        {
            float h = Mathf.Max(0.01f, from.y - p.y);
            float t0 = Time.time + delay, fall = Mathf.Sqrt(2f * h / 9.81f);
            landings.Add(new Landing { At = t0 + fall, P = p, N = n, Dir = Vector3.down, Size = size, Kind = KDrop });
            Airborne.Add(from, Vector3.zero, t0, t0 + fall, Mathf.Clamp(size * 0.4f, 0.0025f, 0.008f));
        }

        sealed class Dripper { public Vector3 From, To, ToN; public int Left, Done; public float Next, Size, Gap; }
        static readonly List<Dripper> drippers = new List<Dripper>();
        static readonly Queue<(Vector3 p, Vector3 n, float r)> edgeChecks = new Queue<(Vector3, Vector3, float)>();
        internal static int DripsStarted, EdgesFound;

        internal static void StartDrip(Vector3 from, float size, int count, float firstDelay)
        {
            if (!Plugin.EdgeDrips.Value || drippers.Count >= 60) return;
            if (!Ground(from + Vector3.down * 0.005f, 3f, null, out var h)) return;
            if (from.y - h.point.y < 0.06f) return;
            drippers.Add(new Dripper { From = from, To = h.point, ToN = h.normal, Left = count, Next = Time.time + firstDelay, Size = size, Gap = Rand(0.35f, 0.8f) });
            DripsStarted++;
        }

        static void TickDrips(float now)
        {
            for (int i = drippers.Count - 1; i >= 0; i--)
            {
                var d = drippers[i];
                if (now < d.Next) continue;
                var j = Random.insideUnitCircle;
                DropFrom(d.From + new Vector3(j.x, 0f, j.y) * 0.004f, d.To + new Vector3(j.x, 0f, j.y) * 0.012f, d.ToN, d.Size * Rand(0.8f, 1.25f), 0f);
                d.Done++; d.Left--;
                if (d.Done == 4) { var pl = Pool(d.To, d.ToN, Mathf.Clamp(d.Size * 4f, 0.03f, 0.09f), false, null); if (pl != null) pl.Start += 1f; }
                d.Next = now + d.Gap * Rand(0.7f, 1.4f);
                d.Gap *= 1.3f;
                if (d.Left <= 0) drippers.RemoveAt(i);
            }
        }

        static void EdgeCheck(Vector3 p, Vector3 n, float r)
        {
            Vector3 a = Vector3.Cross(n, Mathf.Abs(n.x) < 0.9f ? Vector3.right : Vector3.forward).normalized, b = Vector3.Cross(n, a);
            float best = 9f; Vector3 bd = Vector3.zero;
            float a0 = Rand(0f, 0.8f);
            for (int i = 0; i < 8; i++)
            {
                float ang = a0 + i * Mathf.PI * 0.25f;
                Vector3 d = a * Mathf.Cos(ang) + b * Mathf.Sin(ang);
                for (int k = 1; k <= 3; k++)
                {
                    float s = r * (0.35f + 0.4f * k);
                    if (s >= best) break;
                    Raycasts++;
                    if (!Physics.Raycast(p + d * s + n * 0.03f, -n, 0.06f, mask, QueryTriggerInteraction.Ignore)) { best = s; bd = d; break; }
                }
            }
            if (best > 8f) return;
            float lo = 0f, hi = best;
            for (int k = 0; k < 3; k++)
            {
                float m = (lo + hi) * 0.5f;
                Raycasts++;
                if (Physics.Raycast(p + bd * m + n * 0.03f, -n, 0.06f, mask, QueryTriggerInteraction.Ignore)) lo = m; else hi = m;
            }
            EdgesFound++;
            Vector3 e = p + bd * (lo + 0.006f) - n * 0.004f;
            StartDrip(e, Mathf.Clamp(r * 0.2f, 0.008f, 0.02f), Mathf.Clamp(Mathf.RoundToInt(r * 50f), 2, 9), Rand(0.5f, 2f));
            SideRuns(e + n * 0.004f, bd, Mathf.Clamp(r * 0.4f, 0.015f, 0.05f), Random.Range(1, 3), Mathf.Clamp(r * 0.12f, 0.006f, 0.014f));
        }


        static int nextBodyPool, nextSmallPool;
        internal static float PreviewBack;
        internal static float RunRush = 1f;
        internal static int SameSeed;
        static void Same(int salt, Vector3 v)
        {
            if (SameSeed == 0 || !Designer.Simple) return;
            unchecked { Random.InitState(((SameSeed * 397 + salt) * 397 + Mathf.RoundToInt(v.x * 2000f)) * 397 + Mathf.RoundToInt(v.y * 2000f) * 7919 + Mathf.RoundToInt(v.z * 2000f) * 104729); }
        }
        internal static void ForgetRuns() => recentRuns.Clear();

        internal static PoolItem Pool(Vector3 c, Vector3 n, float maxR, bool flow, Transform ignore)
        {
            if (!World.Ready) return null;
            if (flow && Plugin.PoolVary.Value > 0f) maxR *= Rand(1f - Plugin.PoolVary.Value, 1f + Plugin.PoolVary.Value);
            int id = World.NewId();
            Vector3 flowN = SlopeAround(c, n, maxR, ignore);
            float off = 0f; if (maxR > 0.1f) FitGround(ref c, ref n, maxR * Plugin.AllSize.Value, ignore, out off);
            {
                Vector3 dh0 = Downhill(flowN, out float sl0);
                if (sl0 > 0.03f) c += dh0 * maxR * 0.35f * Mathf.Min(sl0 * 5f, 0.8f) / 0.8f;
            }
            var p = new PoolItem { C = c, N = n, FlowN = flowN, MaxR = maxR, Off = off, Start = Time.time - PreviewBack, Angle = Rand(0f, 360f), Aspect = Rand(0.75f, 1f), Id = id, Tile = World.RandomTile(World.Pools) };
            {
                Vector3 dh = Downhill(flowN, out float sl);
                if (sl > 0.03f)
                {
                    World.Axes(n, 0f, out _, out var f0);
                    p.Angle = Vector3.SignedAngle(f0, dh, n);
                    p.Aspect = 1f + Mathf.Min(sl * 5f, 0.8f);
                }
            }
            if (World.Puddles != null)
            {
                p.Shader = true;
                p.Slot = flow ? World.AllocIn(World.Puddles, id, 0, 96, ref nextBodyPool) : World.AllocIn(World.Puddles, id, 96, World.Puddles.Cap, ref nextSmallPool);
                p.Tau = Mathf.Max(1f, Plugin.PoolTime.Value) / 3f / Plugin.FlowSpeed.Value;
                p.Seed = Rand(1f, 90f);
                p.ArmSpeed = Rand(0.7f, 1.4f) * Plugin.FlowSpeed.Value;
                if (flow) MakeFingers(p, ignore);
                p.Fingers.Sort((a, b) => b.Len.CompareTo(a.Len));
                World.Axes(n, p.Angle, out var right, out var fwd);
                fwd = -fwd;
                var arms = new float[8];
                for (int i = 0; i < 4 && i < p.Fingers.Count; i++)
                {
                    var f = p.Fingers[i];
                    Vector3 d = Vector3.ProjectOnPlane(f.Pts[f.Pts.Count - 1] - c, n);
                    arms[i * 2] = Mathf.Atan2(Vector3.Dot(d, fwd), Vector3.Dot(d, right));
                    arms[i * 2 + 1] = Mathf.Min(f.Len, d.magnitude + 0.02f);
                }
                p.Arms01 = new Vector4(arms[0], arms[1], arms[2], arms[3]);
                p.Arms23 = new Vector4(arms[4], arms[5], arms[6], arms[7]);
                WritePool(p, 1e9f);
                if (flow) { if (SpillOn) spillScans.Enqueue((p, 0)); else PoolEdges(p); }
                pools.Add(p);
                UpdatePool(p, Time.time);
                return p;
            }
            p.Slot = World.Alloc(World.Pools, id);
            if (flow) MakeFingers(p, ignore);
            pools.Add(p);
            UpdatePool(p, Time.time);
            return p;
        }

        static void WritePool(PoolItem p, float stopAt) =>
            World.PutPool(p.Slot, p.C, p.N, p.Angle, p.MaxR, p.Tau, p.Seed, p.Aspect, p.ArmSpeed, p.Arms01, p.Arms23, p.Start, stopAt, p.Ref, p.Shallow, p.Off, p.MinDrop);

        internal static int PoolsFitted;
        static void FitGround(ref Vector3 c, ref Vector3 n, float R, Transform ign, out float off)
        {
            off = 0f;
            try
            {
                double sx = 0, sz = 0, sy = 0, xx = 0, zz = 0, xz = 0, xy = 0, zy = 0; int m = 0; var pts = fitPts; pts.Clear();
                void Add(Vector3 q) { double x = q.x, y = q.y, z = q.z; sx += x; sy += y; sz += z; xx += x * x; zz += z * z; xz += x * z; xy += x * y; zy += z * y; m++; pts.Add(q); }
                Add(Vector3.zero); float step = R * 1.15f / 3f;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 d = Quaternion.AngleAxis(i * 45f + 11f, Vector3.up) * Vector3.forward; float py = 0f; Vector3 pn = n;
                    for (int k = 1; k <= 3; k++)
                    {
                        if (!Ground(c + d * (step * k) + Vector3.up * (py + 0.3f), 0.7f, ign, out var h) || h.normal.y < 0.6f) break;
                        float y = h.point.y - c.y; float G(Vector3 v) => -Vector3.Dot(v, d) / Mathf.Max(v.y, 0.3f);
                        if (Mathf.Abs(y - (py + (G(pn) + G(h.normal)) * 0.5f * step)) > 0.025f + 0.15f * step) break;
                        Add(new Vector3(h.point.x - c.x, y, h.point.z - c.z)); py = y; pn = h.normal;
                    }
                }
                if (m < 7) return;
                double mx = sx / m, mz = sz / m, my = sy / m, A = xx - m * mx * mx, B = xz - m * mx * mz, C2 = zz - m * mz * mz, U = xy - m * mx * my, V = zy - m * mz * my, det = A * C2 - B * B;
                if (det < 1e-7) return;
                float a = (float)((U * C2 - V * B) / det), b = (float)((V * A - U * B) / det), e = (float)(my - a * mx - b * mz);
                var fn = new Vector3(-a, 1f, -b).normalized; if (fn.y < 0.6f) return;
                foreach (var q in pts) off = Mathf.Max(off, Mathf.Abs(q.y - (a * q.x + b * q.z + e)) * fn.y);
                if (off < 0.004f && Vector3.Dot(fn, n) > 0.9998f) { off = 0f; return; }
                c.y += e; n = fn; PoolsFitted++;
            }
            catch { off = 0f; }
        }
        static readonly List<Vector3> fitPts = new List<Vector3>(25);

        internal static void Freeze(PoolItem p)
        {
            if (p == null || p.Frozen) return;
            p.Frozen = true;
            if (p.Shader && World.Owns(World.Puddles, p.Slot, p.Id)) WritePool(p, Time.time);
        }

        static Vector3 Downhill(Vector3 n, out float slope)
        {
            Vector3 d = Vector3.ProjectOnPlane(Vector3.down, n);
            slope = d.magnitude;
            return slope > 1e-4f ? d / slope : Vector3.zero;
        }

        static Vector3 SlopeAround(Vector3 c, Vector3 n, float r, Transform ign)
        {
            try
            {
                float s = Mathf.Clamp(r * 0.6f, 0.1f, 0.25f);
                float H(Vector3 d, out bool ok)
                {
                    ok = Ground(c + d * s + Vector3.up * 0.3f, 0.6f, ign, out var h) && h.normal.y > 0.5f;
                    return ok ? h.point.y : c.y;
                }
                float xp = H(Vector3.right, out bool a), xm = H(Vector3.left, out bool b), zp = H(Vector3.forward, out bool e), zm = H(Vector3.back, out bool g);
                float Grad(float hp, bool okp, float hm, bool okm)
                {
                    float gr;
                    if (okp && okm) gr = (hp - hm) / (2f * s);
                    else if (okp) gr = (hp - c.y) / s;
                    else if (okm) gr = (c.y - hm) / s;
                    else return float.NaN;
                    return Mathf.Abs(gr) > (SpillOn ? 0.36f : 0.7f) ? float.NaN : gr;
                }
                float gx = Grad(xp, a, xm, b), gz = Grad(zp, e, zm, g);
                if (float.IsNaN(gx) && float.IsNaN(gz)) return n;
                if (float.IsNaN(gx)) gx = n.y > 0.1f ? -n.x / n.y : 0f;
                if (float.IsNaN(gz)) gz = n.y > 0.1f ? -n.z / n.y : 0f;
                var m = new Vector3(-gx, 1f, -gz).normalized;
                SlopesMeasured++;
                if (Vector3.Angle(m, n) > 3f) SlopesCorrected++;
                return m;
            }
            catch { return n; }
        }
        internal static int SlopesMeasured, SlopesCorrected, ArmsStoppedUphill;

        static void MakeFingers(PoolItem p, Transform ign)
        {
            Vector3 down = Downhill(p.FlowN.sqrMagnitude > 0.5f ? p.FlowN : p.N, out float slope);
            bool sloped = slope > 0.03f;
            int n = Mathf.Clamp(Mathf.RoundToInt(Plugin.PoolArms.Value * Rand(0.7f, 1.3f)), 0, 10);
            if (n == 0) return;
            float baseAng = Rand(0f, 360f);
            World.Axes(p.N, 0f, out var ax, out _);
            for (int i = 0; i < n; i++)
            {
                Vector3 dir;
                if (sloped) dir = Quaternion.AngleAxis(Rand(-70f, 70f) * (i == 0 ? 0.3f : 1f), p.N) * down;
                else dir = Quaternion.AngleAxis(baseAng + i * 360f / n + Rand(-25f, 25f), p.N) * ax;
                float maxLen = p.MaxR * Rand(0.7f, 1.7f) * Mathf.Clamp(1f + slope * 10f, 1f, 3.5f) * Plugin.PoolArmLen.Value;
                if (sloped && i == 0) maxLen *= 1.4f;
                var f = BuildFinger(p.C, p.N, dir, maxLen, Mathf.Max(0.02f, p.MaxR * Rand(0.13f, 0.24f) * Plugin.PoolArmWidth.Value), ign);
                if (f == null) continue;
                f.Delay = Rand(0.1f, 0.7f);
                f.Id = World.NewId();
                f.Slots = new int[f.Pts.Count];
                if (!p.Shader) for (int k = 0; k < f.Slots.Length; k++) f.Slots[k] = World.Alloc(World.Flows, f.Id);
                p.Fingers.Add(f);
                Fingers++;
            }
        }

        static Finger BuildFinger(Vector3 c, Vector3 n, Vector3 dir, float maxLen, float w, Transform ign)
        {
            var f = new Finger { W = w };
            Vector3 p = c, nn = n;
            f.Pts.Add(p); f.Ns.Add(nn); f.At.Add(0f);
            float len = 0f;
            int maxPts = Mathf.Clamp(Mathf.CeilToInt(maxLen / 0.08f) + 2, 10, 40);
            while (len < maxLen && f.Pts.Count < maxPts)
            {
                float step = Mathf.Min(0.08f, maxLen - len + 0.01f);
                Vector3 down = Downhill(nn, out float slope);
                float k = Mathf.Clamp01(slope * 12f) * 0.75f;
                Vector3 wander = Quaternion.AngleAxis(Rand(-30f, 30f), nn) * dir;
                dir = Vector3.ProjectOnPlane(Vector3.Lerp(wander, down, k), nn).normalized;
                if (slope > 0.03f) { float up = Vector3.Dot(dir, down); if (up < 0f) dir = (dir - down * up).normalized; }
                if (dir.sqrMagnitude < 0.5f) break;
                Vector3 q = p + dir * step;
                if (!Ground(q + nn * 0.12f, 0.3f, ign, out var h) || h.normal.y < 0.5f || p.y - h.point.y > 0.05f || h.point.y - p.y > 0.04f)
                {
                    if (Ground(q + nn * 0.12f, 0.3f, ign, out var h2) && h2.point.y - p.y > 0.006f) { ArmsStoppedUphill++; break; }
                    f.Edge = true; f.EdgeFrom = q;
                    break;
                }
                if (h.point.y - p.y > 0.006f) { ArmsStoppedUphill++; break; }
                p = h.point; nn = h.normal; len += step;
                f.Pts.Add(p); f.Ns.Add(nn); f.At.Add(len);
            }
            f.Len = len;
            return f.Pts.Count >= 2 ? f : null;
        }

        static bool UpdatePool(PoolItem p, float now)
        {
            if (p.Shader)
            {
                if (!World.Owns(World.Puddles, p.Slot, p.Id)) return false;
                float ts = now - p.Start;
                float gs = p.Frozen ? p.LastF : 1f - Mathf.Exp(-Mathf.Max(0f, ts) / p.Tau);
                p.LastR = Mathf.Max(0.012f, p.MaxR * Mathf.Sqrt(gs)); p.LastF = gs;
                float armG = Mathf.Sqrt(1f - Mathf.Exp(-Mathf.Max(0f, ts - 0.3f) * p.ArmSpeed));
                for (int i = 0; i < p.Fingers.Count && i < 4; i++)
                {
                    var f = p.Fingers[i];
                    if (f.Edge && !f.EdgeDone && !p.Frozen && armG > 0.8f) { f.EdgeDone = true; if (!SpillOn) EdgeDrip(f); }
                }
                return !p.Frozen && (ts < p.Tau * 3.6f || ts < 8f);
            }
            if (!World.Owns(World.Pools, p.Slot, p.Id)) return false;
            float tau = Mathf.Max(1f, Plugin.PoolTime.Value) / 3f / Plugin.FlowSpeed.Value;
            float t = now - p.Start;
            float g = p.Frozen ? p.LastF : 1f - Mathf.Exp(-Mathf.Max(0f, t) / tau);
            float r = Mathf.Max(0.03f, p.MaxR * Mathf.Sqrt(g));
            p.LastR = r; p.LastF = g;
            World.Axes(p.N, p.Angle, out var right, out var fwd);
            World.Put(World.Pools, p.Slot, p.C, p.N, right, fwd, r, r * p.Aspect, 0.12f, p.Tile);
            foreach (var f in p.Fingers) UpdateFinger(p, f, t, tau);
            return !p.Frozen && (t < tau * 3.6f || t < 8f);
        }

        static void UpdateFinger(PoolItem p, Finger f, float t, float tau)
        {
            float ft = Mathf.Max(0f, t - f.Delay) * Plugin.FlowSpeed.Value;
            float g = p.Frozen ? f.LastG : 1f - Mathf.Exp(-ft / Rand2(f.Id, 0.7f, 1.4f));
            f.LastG = g;
            float shown = Mathf.Sqrt(g) * f.Len;
            int segs = f.Pts.Count - 1;
            for (int i = 0; i < segs; i++)
            {
                int slot = f.Slots[i];
                if (!World.Owns(World.Flows, slot, f.Id)) continue;
                float s0 = f.At[i], s1 = f.At[i + 1];
                if (shown <= s0 + 1e-3f) { World.Hide(World.Flows, slot, f.Pts[i]); continue; }
                float e = Mathf.Min(s1, shown);
                Vector3 a = f.Pts[i], b = Vector3.Lerp(f.Pts[i], f.Pts[i + 1], (e - s0) / Mathf.Max(1e-4f, s1 - s0));
                Vector3 n = (f.Ns[i] + f.Ns[i + 1]).normalized;
                Vector3 along = Vector3.ProjectOnPlane(b - a, n);
                float l = along.magnitude;
                if (l < 1e-4f) { World.Hide(World.Flows, slot, a); continue; }
                along /= l;
                float w = f.W * (1f - 0.45f * (s0 + e) * 0.5f / Mathf.Max(0.05f, f.Len)) * Mathf.Lerp(0.7f, 1f, g);
                Vector3 right = Vector3.Cross(n, along).normalized;
                World.Put(World.Flows, slot, (a + b) * 0.5f, n, right, along, w, l * 0.5f + w * 0.9f, 0.08f, 0);
            }
            int tip = f.Slots[segs];
            if (World.Owns(World.Flows, tip, f.Id))
            {
                if (true) World.Hide(World.Flows, tip, f.Pts[0]);
                else
                {
                    int i = 0;
                    while (i < segs - 1 && f.At[i + 1] < shown) i++;
                    float s0 = f.At[i], s1 = f.At[i + 1];
                    Vector3 c = Vector3.Lerp(f.Pts[i], f.Pts[i + 1], Mathf.Clamp01((shown - s0) / Mathf.Max(1e-4f, s1 - s0)));
                    float r = f.W * Mathf.Lerp(0.9f, 1.4f, g);
                    World.PutRound(World.Flows, tip, c, f.Ns[i], r, 0.08f, 0, (f.Id * 37) % 360);
                }
            }
            if (f.Edge && !f.EdgeDone && !p.Frozen && g > 0.6f)
            {
                f.EdgeDone = true;
                EdgeDrip(f);
            }
        }

        static void EdgeDrip(Finger f)
        {
            if (f.Pts.Count > 0 && Curtain(f.EdgeFrom, f.EdgeFrom - f.Pts[f.Pts.Count - 1], Mathf.Clamp(f.W * 3f, 0.05f, 0.25f))) return;
            {
                if (Ground(f.EdgeFrom + Vector3.up * 0.02f, 2.5f, null, out var h) && h.normal.y > 0.5f)
                {
                    int k = Random.Range(2, 5);
                    for (int j = 0; j < k; j++)
                    {
                        var off = Random.insideUnitCircle * 0.03f;
                        DropFrom(f.EdgeFrom + new Vector3(off.x, 0f, off.y) * 0.2f, h.point + new Vector3(off.x, 0f, off.y), h.normal, Rand(0.012f, 0.022f), Rand(0.2f, 3f));
                    }
                    var below = Pool(h.point, h.normal, Mathf.Clamp(f.W * 2.5f, 0.06f, 0.18f), false, null);
                    if (below != null) below.Start += Rand(1f, 3f);
                }
            }
        }

        static void SideRuns(Vector3 lip, Vector3 outDir, float spread, int count, float w)
        {
            if (!Plugin.EdgeRuns.Value || !Plugin.Runs.Value) return;
            outDir = Vector3.ProjectOnPlane(outDir, Vector3.up);
            if (outDir.sqrMagnitude < 1e-4f) return;
            outDir.Normalize();
            Vector3 t = Vector3.Cross(Vector3.up, outDir);
            int made = 0;
            for (int i = 0; i < count; i++)
            {
                Vector3 o = lip + t * Rand(-spread, spread);
                Raycasts++;
                if (!Physics.Raycast(o + outDir * 0.04f - Vector3.up * 0.012f, -outDir, out var h, 0.16f, mask, QueryTriggerInteraction.Ignore)) continue;
                if (Mathf.Abs(h.normal.y) > 0.5f || Vector3.Dot(h.normal, outDir) < 0.3f) continue;
                StartRun(h.point + Vector3.up * 0.01f, h.normal, 0.06f, w * Rand(0.6f, 1.3f), Vector3.zero, Rand(0.6f, 1.2f), 0.012f);
                made++;
            }
            if (made > 0) EdgeRuns++;
        }
        internal static int EdgeRuns, Curtains;

        static readonly List<(PoolItem p, float dist, Vector3 lip, Vector3 dir, float span)> curtainsDue = new List<(PoolItem, float, Vector3, Vector3, float)>();
        static void PoolEdges(PoolItem p)
        {
            if (!Plugin.EdgeRuns.Value || !Plugin.Runs.Value || p.N.y < 0.6f) return;
            World.Axes(p.N, Rand(0f, 45f), out var ax, out _);
            var found = new List<Vector3>();
            float reach = p.MaxR * 1.05f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 d = Quaternion.AngleAxis(i * 45f, p.N) * ax;
                float edge = -1f;
                for (int k = 1; k <= 5; k++)
                {
                    float sk = reach * k / 5f;
                    Raycasts++;
                    if (!Physics.Raycast(p.C + d * sk + p.N * 0.03f, -p.N, 0.06f, mask, QueryTriggerInteraction.Ignore))
                    {
                        float lo = reach * (k - 1) / 5f, hi = sk;
                        for (int j = 0; j < 3; j++)
                        {
                            float m = (lo + hi) * 0.5f;
                            Raycasts++;
                            if (Physics.Raycast(p.C + d * m + p.N * 0.03f, -p.N, 0.06f, mask, QueryTriggerInteraction.Ignore)) lo = m; else hi = m;
                        }
                        edge = lo;
                        break;
                    }
                }
                if (edge < 0.03f) continue;
                Vector3 lip = p.C + d * (edge + 0.006f);
                bool near = false;
                foreach (var f in found) if ((f - lip).magnitude < p.MaxR * 0.5f) { near = true; break; }
                if (near) continue;
                found.Add(lip);
                curtainsDue.Add((p, edge + 0.03f, lip, d, Mathf.Clamp(p.MaxR * 0.6f, 0.06f, 0.3f)));
            }
        }

        static void TickCurtains(float now)
        {
            for (int i = curtainsDue.Count - 1; i >= 0; i--)
            {
                var c = curtainsDue[i];
                var p = c.p;
                float r = p.Shader ? p.MaxR * (1f - Mathf.Exp(-Mathf.Max(0f, now - p.Start) / Mathf.Max(p.Tau, 0.1f))) : p.LastR;
                if (r >= c.dist) { curtainsDue.RemoveAt(i); Curtain(c.lip, c.dir, c.span); }
                else if (p.Frozen || !pools.Contains(p)) curtainsDue.RemoveAt(i);
            }
        }

        static bool Face(Vector3 o, Vector3 outDir, out RaycastHit h)
        {
            Raycasts++;
            return Physics.Raycast(o + outDir * 0.04f - Vector3.up * 0.012f, -outDir, out h, 0.16f, mask, QueryTriggerInteraction.Ignore)
                && Mathf.Abs(h.normal.y) < 0.5f && Vector3.Dot(h.normal, outDir) > 0.3f;
        }

        static bool Curtain(Vector3 lip, Vector3 outDir, float span)
        {
            if (!Plugin.EdgeRuns.Value || !Plugin.Runs.Value) return false;
            outDir = Vector3.ProjectOnPlane(outDir, Vector3.up);
            if (outDir.sqrMagnitude < 1e-4f) return false;
            outDir.Normalize();
            if (!Face(lip, outDir, out _)) return false;
            bool air = false;
            Vector3 t = Vector3.Cross(Vector3.up, outDir);
            int sheet = Mathf.Clamp(Mathf.RoundToInt(span / 0.014f), 3, 12);
            for (int i = 0; i < sheet; i++)
            {
                float x = ((i + 0.5f) / sheet - 0.5f) * span + Rand(-0.004f, 0.004f);
                if (Face(lip + t * x, outDir, out var h))
                    StartRun(h.point + Vector3.up * 0.01f, h.normal, 0.06f, Rand(0.014f, 0.024f), Vector3.zero, 1f, 0.008f, Rand(0.012f, 0.035f));
            }
            int drips = Mathf.Clamp(Mathf.RoundToInt(span / 0.03f) + Random.Range(1, 3), 2, 7);
            int longOne = Random.Range(0, drips);
            for (int i = 0; i < drips; i++)
            {
                float x = Rand(-0.45f, 0.45f) * span;
                if (!Face(lip + t * x, outDir, out var h)) continue;
                var r = StartRun(h.point + Vector3.up * 0.01f, h.normal, 0.06f, Rand(0.006f, 0.012f), Vector3.zero, i == longOne ? Rand(1.6f, 2.4f) : Rand(0.4f, 1.3f), 0.012f);
                if (r != null && r.DripAtEnd)
                {
                    air = true;
                    if (i == longOne) r.DripCount = Random.Range(6, 11);
                }
            }
            Curtains++;
            return air;
        }

        internal static void Smear(Vector3 a, Vector3 b, Vector3 n, float w)
        {
            if (!World.Ready) return;
            Vector3 along = Vector3.ProjectOnPlane(b - a, n);
            float l = along.magnitude;
            if (l < 0.02f) return;
            along /= l;
            Vector3 right = Vector3.Cross(n, along).normalized;
            World.Put(World.Smears, World.Alloc(World.Smears, World.NewId()), (a + b) * 0.5f, n, right, along, w, l * 0.5f + w * 0.6f, 0.1f, 0);
            Smears++;
        }

        static readonly System.Random dragRnd = new System.Random();
        static float DR(float a, float b) => a + (float)dragRnd.NextDouble() * (b - a);
        internal static void DragMark(Vector3 a, Vector3 b, Vector3 n, float width, float wet, float wetB = -1f, float trailAt = 0f, float seed = 1f)
        {
            if (!World.Ready) return;
            if (World.Drags != null)
            {
                float w = Mathf.Clamp(width * 1.2f, 0.2f, 0.45f) * Plugin.DragWidth.Value;
                World.PutDrag(a, b, n, w, wet, wetB < 0f ? wet : wetB, trailAt, seed, Plugin.DragStrength.Value);
                Smears++;
                return;
            }
            Vector3 along = Vector3.ProjectOnPlane(b - a, n);
            float l = along.magnitude;
            if (l < 0.05f) return;
            along /= l;
            Vector3 right = Vector3.Cross(n, along).normalized;
            int strips = 2 + Mathf.RoundToInt(Mathf.Clamp01(wet) * 4f);
            for (int i = 0; i < strips; i++)
            {
                float across = (strips == 1 ? 0f : (i / (float)(strips - 1) - 0.5f)) * width + DR(-0.15f, 0.15f) * width / strips;
                float hw = width / strips * DR(0.18f, 0.45f);
                float start = DR(-0.06f, 0.04f), end = DR(-0.04f, 0.06f);
                Vector3 p0 = a + right * across + along * start, p1 = b + right * across + along * end;
                Vector3 mid = (p0 + p1) * 0.5f; float half = (l + end - start) * 0.5f;
                World.Put(World.Smears, World.Alloc(World.Smears, World.NewId()), mid, n, right, along, hw, half, 0.1f, 0);
                Smears++;
            }
        }


        static readonly int sT_blood__spray_burst = Atsuko.Gore.Steps.Id("blood: spray burst");
        internal static void Burst(Vector3 origin, Vector3 dir, float energy, float cal, Transform ignore, bool head = false)
        { long __st1 = Atsuko.Gore.Steps.T0(); try {
            if (bursts.Count < 16) bursts.Enqueue((origin, dir, energy, cal, ignore, head, HitBody, HitNo, CalMods.CurrentCal));
        } finally { Atsuko.Gore.Steps.Add(sT_blood__spray_burst, __st1); } }

        internal static void Stream(Vector3 p, Vector3 v, float t0, float size, Transform ignore, Gush g)
        {
            if (flights.Count > 2500) return;
            flights.Enqueue(new Flight { Head = burstHead, P = p, V = v, Origin = p, Size = size, Kind = KStream, Ign = ignore, T0 = t0, G = g });
        }

        internal static void StreamMark(Vector3 p, Vector3 n, Vector3 v)
        {
            if (World.Splats == null) return;
            float sp = v.magnitude;
            Vector3 along = Vector3.ProjectOnPlane(v, n);
            if (along.sqrMagnitude < 1e-4f) World.Axes(n, Rand(0f, 360f), out _, out along);
            along.Normalize();
            float cosHit = sp > 0.01f ? Mathf.Abs(Vector3.Dot(v / sp, n)) : 1f;
            if (World.Stamps) World.Stamp(p, n, along, Rand(0.035f, 0.065f), Random.value < 0.6f ? World.StampDrops : World.StampMedium);
            else World.PutSplat(p, n, along, Rand(0.016f, 0.032f), DropStretch(cosHit, sp, 0.02f));
            if (Mathf.Abs(n.y) < 0.4f) OnStain(p, n, 0.02f, 0.06f, Vector3.ProjectOnPlane(v, n));
        }

        internal static void GrowPool(PoolItem p, float r)
        {
            if (p == null) return;
            p.MaxR = Mathf.Max(p.MaxR, r);
            if (p.Shader && World.Owns(World.Puddles, p.Slot, p.Id)) WritePool(p, 1e9f);
        }

        internal static int OwnSprays;
        static readonly int sT_blood__exit_spray = Atsuko.Gore.Steps.Id("blood: exit spray");
        internal static void OwnExitSpray(Vector3 ep, Vector3 dir, float energy, float cal, Transform bone, Transform ignore)
        { long __st2 = Atsuko.Gore.Steps.T0(); try {
            if (!World.Ready) return;
            OwnSprays++;
            float e = Mathf.Clamp01(energy);
            Jet(ep, dir, Mathf.Lerp(3f, 7f, e), Mathf.RoundToInt(Mathf.Lerp(8f, 22f, e) * Mathf.Sqrt(Mathf.Clamp(cal, 0.6f, 1.6f))), ignore);
            if (Plugin.Mist.Value) Airborne.Mist(ep, dir, 30f, Mathf.RoundToInt(Mathf.Lerp(14f, 32f, e)), Mathf.Lerp(3f, 7f, e));
            if (bone != null && Random.value < Mathf.Lerp(0.2f, 0.45f, e))
            {
                Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
                int k = e > 0.55f && Random.value < 0.5f ? 2 : 1;
                for (int i = 0; i < k; i++) Gush.Spurt(bone, ep, Cone(dir, side, Rand(5f, 20f)), Mathf.Lerp(0.8f, 1.3f, e), Rand(0.08f, 0.16f));
            }
        } finally { Atsuko.Gore.Steps.Add(sT_blood__exit_spray, __st2); } }

        internal static void Jet(Vector3 origin, Vector3 dir, float speed, int n, Transform ignore)
        {
            burstNow = NewBurst("Exit spray");
            if (!World.Ready || n <= 0) return;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            for (int i = 0; i < n; i++)
            {
                float big = Random.value; big *= big;
                Vector3 d = Cone(dir, side, Rand(0f, 9f));
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = origin, V = d * speed * Rand(0.8f, 1.15f), Origin = origin, Size = Mathf.Lerp(0.004f, 0.013f, big), Kind = KStain, Ign = ignore, T0 = Time.time + i * 0.012f });
            }
        }

        static readonly int sT_blood__all_round_drops = Atsuko.Gore.Steps.Id("blood: all-round drops");
        internal static void AllRound(Vector3 at, Vector3 n, float energy, float cal, Transform ignore)
        { long __st3 = Atsuko.Gore.Steps.T0(); try {
            burstNow = NewBurst("All-round drops");
            float amt = Plugin.AroundAmount.Value;
            if (amt <= 0f || !World.Ready) return;
            int k = Mathf.RoundToInt(Rand(4f, 9f) * amt * Mathf.Sqrt(cal) * Mathf.Lerp(0.8f, 1.2f, energy));
            Vector3 o = at + n * 0.03f;
            for (int i = 0; i < k; i++)
            {
                Vector3 d = (Random.onUnitSphere + Vector3.up * 0.35f).normalized;
                float big = Random.value; big *= big;
                float size = Mathf.Lerp(0.005f, 0.016f, big) * cal;
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = o, V = d * Rand(1.5f, 5f), Origin = at, Size = size, Kind = KStain, Ign = ignore, T0 = Time.time });
            }
        } finally { Atsuko.Gore.Steps.Add(sT_blood__all_round_drops, __st3); } }

        internal static void Satellite(Vector3 p, Vector3 v, float size, float t0)
        {
            if (!World.Ready) return;
            flights.Enqueue(new Flight { Head = burstHead, P = p, V = v, Origin = p, Size = size, Kind = KStain, Ign = null, T0 = t0 });
            Satellites++;
        }
        internal static int Satellites;

        internal static bool OnPool(Vector3 p)
        {
            float now = Time.time;
            foreach (var q in pools)
            {
                float r = q.Shader ? q.MaxR * (1f - Mathf.Exp(-Mathf.Max(0f, now - q.Start) / Mathf.Max(q.Tau, 0.1f))) : q.LastR;
                Vector3 d = p - q.C;
                if (Mathf.Abs(Vector3.Dot(d, q.N)) < 0.12f && Vector3.ProjectOnPlane(d, q.N).magnitude < r * 0.8f) return true;
            }
            return false;
        }

        internal static void HeadBlood(Vector3 at, Vector3 dir, float power, Transform ignore)
        {
            bool was = burstHead; burstHead = true;
            try { HeadBloodInner(at, dir, power, ignore); } finally { burstHead = was; }
        }
        static void HeadBloodInner(Vector3 at, Vector3 dir, float power, Transform ignore)
        {
            burstNow = NewBurst("Head blowout");
            if (!World.Ready) return;
            power = Mathf.Clamp(power, 0.6f, 1.6f);
            float now = Time.time;
            Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
            bool aimed = flat.sqrMagnitude > 1e-4f;
            if (aimed) flat.Normalize();
            float fa = Plugin.HeadFountain.Value;
            if (fa > 0f)
            {
                int small = Mathf.RoundToInt(Rand(20f, 30f) * power * fa), heavy = Mathf.RoundToInt(Rand(5f, 8f) * fa);
                float bb = Plugin.HeadBigSplats.Value;
                int straight = Mathf.RoundToInt(Rand(3f, 5f) * bb);
                for (int i = 0; i < straight; i++)
                {
                    Vector2 c = Random.insideUnitCircle * Rand(0f, 0.35f);
                    Vector3 v = new Vector3(c.x, Rand(1.6f, 2.6f) * Mathf.Sqrt(power), c.y);
                    if (aimed && Random.value < 0.5f) v += flat * Rand(0.1f, 0.4f);
                    flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = at + Random.insideUnitSphere * 0.04f, V = v, Origin = at, Size = Rand(0.025f, 0.04f), Kind = KStain, Ign = ignore, T0 = now + Rand(0f, 0.15f), Main = true,
                        Big = Rand(0.14f, 0.28f) * Mathf.Sqrt(power) * Plugin.SpatterSize.Value });
                }
                BigDrops += straight;
                for (int i = 0; i < small + heavy; i++)
                {
                    bool big = i >= small;
                    Vector2 c = Random.insideUnitCircle.normalized * Mathf.Sqrt(Random.value);
                    Vector3 h = new Vector3(c.x, 0f, c.y) * (big ? Rand(0.15f, 0.7f) : Rand(0.3f, 1.4f));
                    if (aimed && Random.value < 0.6f) h += flat * (big ? Rand(0.1f, 0.5f) : Rand(0.2f, 0.9f));
                    Vector3 v = h + Vector3.up * (big ? Rand(1.2f, 2.4f) : Rand(1.4f, 3.0f)) * Mathf.Sqrt(power);
                    flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = at + Random.insideUnitSphere * 0.04f, V = v, Origin = at, Size = big ? Rand(0.02f, 0.035f) : Rand(0.006f, 0.015f), Kind = KStain, Ign = ignore, T0 = now + Rand(0f, 0.1f), Main = big });
                }
                Fountains++;
            }
            float sa = Plugin.HeadSpray.Value;
            burstNow = NewBurst("Head blowout");
            if (sa > 0f)
            {
                Vector3 d0 = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.up;
                Vector3 side = Vector3.Cross(d0, Mathf.Abs(d0.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
                int n = Mathf.RoundToInt(Rand(18f, 28f) * power * sa);
                for (int i = 0; i < n; i++)
                {
                    bool cone = Random.value < 0.6f;
                    Vector3 d = cone ? (Cone(d0, side, Rand(10f, 45f)) + Vector3.up * Rand(-0.35f, 0.15f)).normalized
                                     : (Random.onUnitSphere + d0 * 0.6f + Vector3.up * 0.4f).normalized;
                    float speed = (cone ? Rand(3.5f, 8f) : Rand(2.5f, 5.5f)) * Mathf.Lerp(0.85f, 1.15f, (power - 0.6f));
                    float big = Random.value; big *= big;
                    flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = at + d * 0.04f, V = d * speed, Origin = at, Size = Mathf.Lerp(0.004f, 0.016f, big), Kind = KStain, Ign = ignore, T0 = now + Rand(0f, 0.05f) });
                }
                HeadSprays++;
            }
            HeadWallSplat(at, dir, power, ignore);
            OpenPlume(at, dir, power, ignore, true);
        }

        internal static int HeadWallSplats;
        static void HeadWallSplat(Vector3 at, Vector3 dir, float power, Transform ignore)
        {
            if (dir.sqrMagnitude < 1e-4f) return;
            Vector3 d0 = dir.normalized;
            burstNow = NewBurst("Head blowout");
            float reach = Mathf.Max(Plugin.BigSplatReach.Value, Plugin.HeadWallReach.Value);
            if (Plugin.HeadWallSplat.Value) WallBlob(at, d0, reach, Rand(1.4f, 1.7f), power, ignore);
            if (!Plugin.HeadSideSplats.Value) return;
            Vector3 flat = Vector3.ProjectOnPlane(d0, Vector3.up);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;
            Vector3 side = Vector3.Cross(Vector3.up, flat);
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 w = (side * s + flat * Rand(0.2f, 0.5f) + Vector3.up * Rand(0.05f, 0.25f)).normalized;
                WallBlob(at, Quaternion.AngleAxis(Rand(-12f, 12f), Vector3.up) * w, reach, Rand(1.25f, 1.55f), power, ignore);
                if (Random.value < 0.6f)
                {
                    Vector3 w2 = (side * s + flat * Rand(0.6f, 1.1f) + Vector3.up * Rand(-0.05f, 0.3f)).normalized;
                    WallBlob(at, w2, reach, Rand(0.9f, 1.2f), power, ignore);
                }
            }
        }

        static void WallBlob(Vector3 at, Vector3 d, float reach, float size, float power, Transform ignore)
        {
            Raycasts++;
            if (!Physics.Raycast(at + d * 0.15f, d, out var wh, reach, mask, QueryTriggerInteraction.Ignore) || Mathf.Abs(wh.normal.y) > 0.6f) return;
            if (wh.collider != null && ((1 << wh.collider.gameObject.layer) & bodyMask) != 0) return;
            float speed = Rand(9f, 12f);
            float k = Mathf.Lerp(1f, 0.8f, Mathf.InverseLerp(2f, 8f, wh.distance));
            flights.Enqueue(new Flight { Head = burstHead, Keep = true, Burst = burstNow, P = at + d * 0.05f, V = d * speed + Vector3.up * (0.5f * 9.81f * wh.distance / speed), Origin = at,
                Size = size * k * Mathf.Sqrt(Mathf.Clamp(power, 0.6f, 1.8f)), Kind = KSpatter, Ign = ignore, T0 = Time.time + Rand(0f, 0.04f), Main = true });
            HeadWallSplats++;
        }
        internal static int HeadSprays;

        internal static void OpenPlume(Vector3 at, Vector3 dir, float power, Transform ignore, bool head)
        {
            float share = head ? 1f : Plugin.OpenPlumeExits.Value;
            float amt = Plugin.OpenPlume.Value * share, fan = Plugin.OpenFan.Value * share;
            if ((amt <= 0f && fan <= 0f) || !World.Ready || dir.sqrMagnitude < 1e-6f) return;
            dir.Normalize();
            Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
            if (flat.sqrMagnitude < 0.04f) return;
            flat.Normalize();
            Raycasts++;
            float open = Physics.Raycast(at + dir * 0.05f, dir, out var wh, 2.5f, mask, QueryTriggerInteraction.Ignore) ? Mathf.InverseLerp(0.8f, 2.5f, wh.distance) : 1f;
            if (open < 0.1f) return;
            if (Plugin.LightMode.Value) amt *= 0.5f;
            power = Mathf.Clamp(power, 0.6f, 1.8f);
            burstNow = NewBurst("Open area plume");
            float now = Time.time;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            int n = Mathf.RoundToInt(Rand(60f, 100f) * amt * open * Mathf.Sqrt(power));
            for (int i = 0; i < n; i++)
            {
                Vector3 d = (Cone(dir, side, Rand(0f, 22f)) + Vector3.up * Rand(-0.08f, 0.22f)).normalized;
                float speed = Rand(3f, 8.5f) * Mathf.Lerp(0.9f, 1.15f, power - 0.6f);
                float big = Random.value; big = big * big * big;
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = at + d * 0.03f, V = d * speed, Origin = at, Size = Mathf.Lerp(0.003f, 0.014f, big), Kind = KStain, Ign = ignore, T0 = now + Rand(0f, 0.08f) });
            }
            if (n > 0)
            {
                if (Plugin.Mist.Value) Airborne.Mist(at + dir * 0.05f, dir, 20f, Mathf.RoundToInt(40f * amt * open), 7f);
                if (Plugin.OpenPlumeMist.Value) { try { Mist.Puff(at, dir, power * (head ? 1.4f : 1f), true, true); } catch { } }
                Plumes++;
            }
            int nf = Mathf.RoundToInt(Rand(6f, 10f) * Mathf.Min(fan, 1.5f) * open);
            Vector3 fside = Vector3.Cross(Vector3.up, flat);
            for (int i = 0; i < nf; i++)
            {
                float t = (i + Rand(0f, 1f)) / nf;
                Vector3 v = flat * Mathf.Lerp(2f, 5f, t) * Mathf.Lerp(0.9f, 1.1f, power - 0.6f) + fside * Rand(-0.9f, 0.9f) * Mathf.Lerp(0.3f, 1f, t) + Vector3.up * Rand(0f, 0.8f);
                float half = Mathf.Lerp(0.16f, 0.09f, t) * Rand(0.8f, 1.2f) * Mathf.Sqrt(power) * fan * Plugin.SpatterSize.Value;
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = at + Random.insideUnitSphere * 0.03f, V = v, Origin = at, Size = 0.03f, Kind = KStain, Ign = ignore, T0 = now + Rand(0f, 0.06f), Main = true, Big = half });
            }
            FanBlobs += nf;
            if (fan > 0f && Plugin.OpenBigSplat.Value)
            {
                Vector3 v = flat * Rand(2.2f, 3f) * Mathf.Lerp(0.9f, 1.1f, power - 0.6f) + fside * Rand(-0.15f, 0.15f) + Vector3.up * Rand(0f, 0.3f);
                float half = Rand(0.32f, 0.42f) * Mathf.Sqrt(power) * Mathf.Min(fan, 1.5f) * open * Plugin.SpatterSize.Value;
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = at + Random.insideUnitSphere * 0.02f, V = v, Origin = at, Size = 0.03f, Kind = KStain, Ign = ignore, T0 = now + Rand(0f, 0.03f), Main = true, Big = half });
                FanBlobs++;
            }
        }
        internal static int Plumes, FanBlobs, RoseSplats;

        internal static void FeetRose(Vector3 at, Vector3 dir, float power, Transform ignore)
        {
            burstNow = NewBurst("Head blowout");
            if (!Plugin.FeetRose.Value || !World.Ready) return;
            Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.forward;
            Vector3 fside = Vector3.Cross(Vector3.up, flat);
            power = Mathf.Clamp(power, 0.6f, 1.8f);
            float sz = Mathf.Sqrt(power) * Plugin.SpatterSize.Value, now = Time.time;
            for (int i = 0; i < 5; i++)
            {
                Vector3 way; float dist, half;
                switch (i)
                {
                    case 0: way = Vector3.zero; dist = 0f; half = Rand(0.2f, 0.26f); break;
                    case 1: way = -flat; dist = Rand(0.45f, 0.6f); half = Rand(0.15f, 0.19f); break;
                    case 2: way = fside; dist = Rand(0.45f, 0.6f); half = Rand(0.13f, 0.17f); break;
                    case 3: way = -fside; dist = Rand(0.45f, 0.6f); half = Rand(0.13f, 0.17f); break;
                    default: way = flat; dist = Rand(0.55f, 0.75f); half = Rand(0.16f, 0.2f); break;
                }
                if (i > 0) way = Quaternion.AngleAxis(Rand(-12f, 12f), Vector3.up) * way;
                Vector2 r = Random.insideUnitCircle * 0.06f;
                Vector3 v = way * (dist / 0.6f) + new Vector3(r.x, Rand(0f, 0.3f), r.y);
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = at + way * 0.05f + Random.insideUnitSphere * 0.02f, V = v, Origin = at, Size = 0.03f, Kind = KStain, Ign = ignore, T0 = now + Rand(0.02f, 0.12f), Main = true, Big = half * sz });
            }
            RoseSplats += 5;
        }

        static readonly int sT_blood__splat_under = Atsuko.Gore.Steps.Id("blood: splat under");
        internal static void Under(Vector3 hp, Vector3 dir, float energy, float cal, Transform ignore)
        { long __st4 = Atsuko.Gore.Steps.T0(); try {
            burstNow = NewBurst("Under the hit");
            float k = Plugin.UnderSplat.Value;
            if (k <= 0f || !World.Ready) return;
            Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
            flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.zero;
            Vector2 r = Random.insideUnitCircle * 0.25f;
            Vector3 v = flat * Rand(0.3f, 0.9f) * Mathf.Lerp(0.8f, 1.3f, energy) + new Vector3(r.x, -0.3f, r.y);
            float half = Rand(0.08f, 0.15f) * Mathf.Sqrt(cal) * Mathf.Lerp(0.85f, 1.2f, energy) * k * Plugin.SpatterSize.Value;
            flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = hp, V = v, Origin = hp, Size = 0.03f, Kind = KStain, Ign = ignore, T0 = Time.time + Rand(0f, 0.05f), Main = true, Big = half });
            UnderDrops++;
        } finally { Atsuko.Gore.Steps.Add(sT_blood__splat_under, __st4); } }
        internal static int UnderDrops, BigDrops, BigSplats, HeadFloors, OpenSplats, WallBlobs, LowerSprays;

        internal static void HeadFloor(Vector3 p, Vector3 n, Vector3 vel, float half)
        {
            burstNow = NewBurst("Head blowout");
            if (!World.Ready) return;
            HeadFloors++;
            half *= Plugin.FloorSplatSize.Value;
            Vector3 along = Vector3.ProjectOnPlane(vel, n);
            World.Stamp(p, n, along, half, World.StampLarge);
            Spatters++;
            if (n.y > 0.6f && edgeChecks.Count < 24) edgeChecks.Enqueue((p, n, half));
            int k = Random.Range(5, 10);
            float now = Time.time;
            for (int i = 0; i < k; i++)
            {
                Vector2 c = Random.insideUnitCircle.normalized;
                Vector3 d = new Vector3(c.x, 0f, c.y) * Rand(1f, 2.4f) + Vector3.up * Rand(0.6f, 1.4f) + Vector3.ProjectOnPlane(vel, Vector3.up) * 0.3f;
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = p + n * 0.06f + new Vector3(c.x, 0f, c.y) * half * 0.4f, V = d, Origin = p, Size = Rand(0.006f, 0.016f), Kind = KStain, Ign = null, T0 = now + Rand(0f, 0.04f) });
            }
        }

        static void BigLand(Landing l)
        {
            Vector3 p = l.P, n = l.N;
            if (l.Hit != null && ((1 << l.Hit.gameObject.layer) & bodyMask) != 0)
            {
                if (!Physics.Raycast(l.P + Vector3.up * 0.02f, Vector3.down, out var g, 2.5f, mask, QueryTriggerInteraction.Ignore)) return;
                Raycasts++;
                p = g.point; n = g.normal;
            }
            if (n.y < 0.6f)
            {
                Vector3 wa = Vector3.ProjectOnPlane(l.Dir, n);
                if (World.Drips && Mathf.Abs(n.y) < 0.35f && Plugin.DripChance.Value > 0f) World.Stamp(p, n, wa, Rand(0.07f, 0.12f), World.WallDrips);
                else
                {
                    float ssz = Rand(0.035f, 0.065f);
                    World.Stamp(p, n, wa, ssz, World.Impacts ? (Vector3.Dot(-l.Dir, n) > Plugin.RoundAt.Value ? World.ImpactRound : World.ImpactAngled) : World.StampDrops);
                    if (Plugin.Runs.Value && Mathf.Abs(n.y) < 0.4f) { if (RunsFrom(ssz)) StartRun(p, n, 0.07f, 0f, default, 1f); else SmallStreak(p, n, ssz); }
                }
                WallBlobs++;
                Raycasts++;
                if (!Physics.Raycast(p + n * 0.07f, Vector3.down, out var fl, 4f, mask, QueryTriggerInteraction.Ignore) || fl.normal.y < 0.6f) return;
                Vector3 away = Vector3.ProjectOnPlane(n, Vector3.up);
                p = fl.point + (away.sqrMagnitude > 1e-4f ? away.normalized * Rand(0.05f, 0.2f) : Vector3.zero);
                n = fl.normal;
                l.Dir = away.sqrMagnitude > 1e-4f ? (away.normalized + Vector3.down).normalized : Vector3.down;
            }
            if (!FloorKeep(n)) return;
            float half = l.Big * Plugin.FloorSplatSize.Value;
            Vector3 along = Vector3.ProjectOnPlane(l.Dir, n);
            bool sideways = along.magnitude > 0.12f && DirOk(n, l);
            if (World.Stamps) World.Stamp(p, n, along, sideways && Plugin.FloorImpacts.Value ? half * 1.15f : half, sideways && Plugin.FloorImpacts.Value ? World.FloorHeavy : World.StampLarge);
            else if (World.Splats != null) { World.Axes(n, Rand(0f, 360f), out _, out var ad); World.PutSplat(p, n, ad, half * 0.6f, 1.2f); }
            BigSplats++; Spatters++;
            if (n.y > 0.6f && edgeChecks.Count < 24) edgeChecks.Enqueue((p, n, half));
            OnStain(p, n, 0.03f, 0.5f);
        }

        internal static void Fountain(Vector3 at, float power, Transform ignore)
        {
            burstNow = NewBurst("Head blowout");
            if (!World.Ready) return;
            power = Mathf.Clamp(power, 0.6f, 1.6f);
            float now = Time.time;
            int small = Mathf.RoundToInt(Rand(10f, 16f) * power), heavy = Random.Range(3, 6);
            for (int i = 0; i < small + heavy; i++)
            {
                bool big = i >= small;
                Vector2 h = Random.insideUnitCircle * (big ? Rand(0.1f, 0.45f) : Rand(0.2f, 0.75f));
                Vector3 v = new Vector3(h.x, (big ? Rand(1.2f, 2.4f) : Rand(1.6f, 3.2f)) * Mathf.Sqrt(power), h.y);
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = at + Random.insideUnitSphere * 0.03f, V = v, Origin = at, Size = big ? Rand(0.02f, 0.035f) : Rand(0.006f, 0.014f), Kind = KStain, Ign = ignore, T0 = now + Rand(0f, 0.08f), Main = big });
            }
            Fountains++;
        }
        internal static int Fountains;

        internal static void GibHit(Vector3 p, Vector3 n, Vector3 v, float size)
        {
            burstNow = NewBurst("Gibs");
            if (!World.Ready) return;
            n = n.normalized; float sp = v.magnitude;
            Vector3 along = Vector3.ProjectOnPlane(v, n);
            if (along.sqrMagnitude < 1e-4f) along = Vector3.ProjectOnPlane(Random.onUnitSphere, n);
            if (along.sqrMagnitude < 1e-6f) return;
            along.Normalize();
            float cosHit = sp > 0.01f ? Mathf.Clamp01(-Vector3.Dot(v / sp, n)) : 1f;
            float r = Mathf.Clamp(size * (0.45f + 0.12f * Mathf.Min(sp, 6f)), 0.012f, 0.08f);
            World.PutSplat(p, n, along, r, Mathf.Lerp(3f, 1f, cosHit));
            if (r > 0.02f) World.Stamp(p + along * r * 0.3f, n, along, r * 1.6f, World.StampMedium);
            int k = Mathf.RoundToInt(Rand(2f, 5f) * Mathf.Clamp01(sp / 3f));
            for (int i = 0; i < k; i++)
            {
                Vector3 off = Vector3.ProjectOnPlane(Random.insideUnitSphere, n) * r * 1.5f + along * r * Rand(0.6f, 2.2f);
                World.PutSplat(p + off, n, along, Rand(0.003f, 0.008f), Rand(1f, 2.5f));
            }
            if (sp > 2.5f)
            {
                int d = Random.Range(2, 5);
                for (int i = 0; i < d; i++)
                    flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = p + n * 0.02f, V = Vector3.Reflect(v, n) * 0.35f + Random.insideUnitSphere * 1.2f, Origin = p, Size = Rand(0.004f, 0.01f), Kind = KStain, Ign = null, T0 = Time.time });
            }
            Stains++;
            OnStain(p, n, r, 0.2f, v * 0.1f);
        }

        static readonly int sT_blood__entry_squirt = Atsuko.Gore.Steps.Id("blood: entry squirt");
        internal static void Squirt(Vector3 at, Vector3 n, Vector3 shotDir, float energy, float cal, Transform ignore)
        { long __st5 = Atsuko.Gore.Steps.T0(); try {
            burstNow = NewBurst("Entry squirt");
            if (!World.Ready || !Plugin.Spray.Value) return;
            Vector3 back = (n.sqrMagnitude > 0.5f ? n.normalized * 0.6f : Vector3.zero) - shotDir.normalized * 0.4f;
            if (back.sqrMagnitude < 1e-4f) back = -shotDir;
            back = (back.normalized + Vector3.up * 0.15f).normalized;
            Vector3 side = Vector3.Cross(back, Mathf.Abs(back.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            bool own = Plugin.EntrySquirtOwn.Value;
            float amt = own ? Plugin.EntrySquirtAmount.Value : Plugin.SprayAmount.Value, reach = own ? Plugin.EntrySquirtReach.Value : 1f;
            if (amt <= 0f) return;
            int k = Mathf.Clamp(Mathf.RoundToInt((5f + 8f * energy) * Mathf.Sqrt(cal) * amt), own ? 1 : 3, own ? 40 : 20);
            if (Plugin.Mist.Value) Airborne.Mist(at + back * 0.02f, back, 40f, Mathf.RoundToInt(12f + 14f * energy), Mathf.Lerp(2.5f, 5f, energy));
            for (int i = 0; i < k; i++)
            {
                float big = Random.value; big *= big;
                Vector3 d = Cone(back, side, Rand(0f, 35f));
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = at + back * 0.02f, V = d * Rand(1.5f, 4.5f) * Mathf.Lerp(0.8f, 1.2f, energy) * reach, Origin = at, Size = Mathf.Lerp(0.006f, 0.02f, big) * cal, Kind = KStain, Ign = ignore, T0 = Time.time + Rand(0f, 0.08f) });
            }
        } finally { Atsuko.Gore.Steps.Add(sT_blood__entry_squirt, __st5); } }

        static bool DirOk(Vector3 n, in Landing l) => n.y <= 0.6f || (KillOk(l.Burst, l.Head) && (Plugin.FloorDirectional.Value >= 1f || Random.value < Plugin.FloorDirectional.Value));
        static bool FloorKeep(Vector3 n) => n.y <= 0.6f || Plugin.FloorAmount.Value >= 1f || Random.value < Plugin.FloorAmount.Value;

        static Vector3 Cone(Vector3 dir, Vector3 side, float deg) =>
            Quaternion.AngleAxis(Rand(0f, 360f), dir) * (Quaternion.AngleAxis(Rand(0f, deg), side) * dir);

        static bool burstHead;
        static void DoBurst(Vector3 origin, Vector3 dir, float energy, float cal, Transform ignore)
        {
            burstNow = NewBurst("Exit burst");
            Bursts++;
            dir.Normalize();
            if (Plugin.Mist.Value) Airborne.Mist(origin + dir * 0.03f, dir, 35f, Mathf.RoundToInt(Mathf.Lerp(20f, 45f, energy) * cal), Mathf.Lerp(4f, 9f, energy));
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            dir = Cone(dir, side, Rand(0f, 9f));
            side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            Raycasts++;
            float near = Physics.Raycast(origin, dir, out var wh, 2.5f, mask, QueryTriggerInteraction.Ignore) ? 1f - Mathf.InverseLerp(0.3f, 2f, wh.distance) : 0f;
            float widen = 1f + 0.7f * near;
            float amt = Plugin.SprayAmount.Value, reach = Plugin.SprayReach.Value;
            Vector3 o = origin + dir * 0.03f;
            if (Plugin.Behind.Value)
            {
                int nc = Mathf.Clamp(Mathf.RoundToInt((1.6f + 2f * energy + near) * Mathf.Sqrt(amt) * Mathf.Sqrt(cal)), 1, 7);
                for (int i = 0; i < nc; i++)
                {
                    Vector3 d = Cone(dir, side, i == 0 ? 3f : Rand(6f, 18f + 16f * near));
                    float speed = Mathf.Lerp(6f, 13f, energy) * Rand(0.8f, 1.15f) * reach;
                    float scale = cal * Mathf.Lerp(0.8f, 1.2f, energy) * (i == 0 ? 1f : Rand(0.55f, 0.85f));
                    flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = o, V = d * speed, Origin = origin, Size = scale, Kind = KSpatter, Ign = ignore, T0 = Time.time, Main = i == 0 });
                }
            }
            float open = Plugin.OpenFloorSplats.Value * (1f - near);
            if (open > 0.05f)
            {
                Vector3 flat = Vector3.ProjectOnPlane(dir, Vector3.up);
                flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Vector3.ProjectOnPlane(Random.onUnitSphere, Vector3.up).normalized;
                Vector3 fside = Vector3.Cross(Vector3.up, flat);
                int nb = Mathf.Clamp(Mathf.RoundToInt((2f + 2f * energy) * Mathf.Min(open, 1.5f)), 1, 6);
                for (int i = 0; i < nb; i++)
                {
                    Vector3 v = flat * Rand(1.2f, 3f) * Mathf.Lerp(0.85f, 1.15f, energy) + fside * Rand(-0.7f, 0.7f) + Vector3.up * Rand(0f, 0.6f);
                    float half = (i == 0 ? Rand(0.16f, 0.24f) : Rand(0.09f, 0.17f)) * Mathf.Sqrt(cal) * Mathf.Lerp(0.85f, 1.15f, energy) * Mathf.Sqrt(open) * Plugin.SpatterSize.Value;
                    flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = o, V = v, Origin = origin, Size = 0.03f, Kind = KStain, Ign = ignore, T0 = Time.time + Rand(0f, 0.06f), Main = true, Big = half });
                }
                OpenSplats += nb;
            }
            float low = Plugin.LowerWall.Value * near;
            if (low > 0.05f && Plugin.Behind.Value)
            {
                Vector3 axis = Vector3.Cross(dir, Vector3.down);
                if (axis.sqrMagnitude > 1e-4f)
                {
                    axis.Normalize();
                    int nl = Mathf.Clamp(Mathf.RoundToInt((2f + 2f * energy) * Mathf.Min(low, 1.5f)), 1, 6);
                    for (int i = 0; i < nl; i++)
                    {
                        Vector3 d = Cone(Quaternion.AngleAxis(Rand(12f, 40f), axis) * dir, side, Rand(0f, 14f));
                        float speed = Mathf.Lerp(5f, 10f, energy) * Rand(0.8f, 1.15f) * reach;
                        float scale = cal * Mathf.Lerp(0.8f, 1.2f, energy) * Rand(0.5f, 0.8f);
                        flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = o, V = d * speed, Origin = origin, Size = scale, Kind = KSpatter, Ign = ignore, T0 = Time.time + Rand(0f, 0.03f), Drips = true });
                    }
                    int nd = Mathf.RoundToInt(Rand(10f, 18f) * low * cal * amt);
                    for (int i = 0; i < nd; i++)
                    {
                        float big = Random.value; big = big * big;
                        Vector3 d = Cone(Quaternion.AngleAxis(Rand(8f, 45f), axis) * dir, side, Rand(0f, 25f));
                        flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = o, V = d * Mathf.Lerp(6f, 13f, energy) * Rand(0.6f, 1.1f) * reach, Origin = origin, Size = Mathf.Lerp(0.01f, 0.035f, big) * cal, Kind = KStain, Ign = ignore, T0 = Time.time });
                    }
                    LowerSprays++;
                }
            }
            int n = Plugin.Spray.Value ? Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(30f, 60f, energy) * cal * amt), 10, 150) : 0;
            if (n > 0 && LightFarAt(origin)) n = Mathf.Max(5, n / 2);
            for (int i = 0; i < n; i++)
            {
                float big = Random.value; big = big * big * big;
                float size = Mathf.Lerp(0.012f, 0.045f, big) * cal;
                Vector3 d = Cone(dir, side, Mathf.Min(80f, Mathf.Lerp(60f, 18f, big) * widen) * Mathf.Sqrt(Random.value));
                float speed = Mathf.Lerp(7f, 16f, energy) * Rand(0.5f, 1.15f) * reach;
                flights.Enqueue(new Flight { Head = burstHead, Burst = burstNow, P = o, V = d * speed, Origin = origin, Size = size, Kind = KStain, Ign = ignore, T0 = Time.time });
            }
        }

        static void Fly(Flight f)
        {
            if (f.Burst != 0 && f.Kind != KStream && CalMods.IsExit(SrcOf(f.Burst)))
            {
                float sp = Plugin.ExitSpread.Value;
                var cms = CalOf(f.Burst);
                if (cms != null) sp *= cms[CalMods.K("outspread")];
                int k = f.Burst & (BurstRing - 1);
                Vector3 fwd = bId[k] == f.Burst ? bDir[k] : Vector3.zero;
                if (Mathf.Abs(sp - 1f) > 1e-3f && fwd.sqrMagnitude > 0.01f && f.V.sqrMagnitude > 1e-4f)
                {
                    fwd.Normalize();
                    float ang = Vector3.Angle(fwd, f.V);
                    Vector3 ax = Vector3.Cross(fwd, f.V);
                    if (ax.sqrMagnitude < 1e-8f) ax = Vector3.Cross(fwd, Random.onUnitSphere);
                    f.V = Quaternion.AngleAxis(Mathf.Min(ang * sp, 170f), ax.normalized) * fwd * f.V.magnitude;
                }
            }
            if (f.Burst != 0 && f.Kind != KStream)
            {
                var cm = CalOf(f.Burst);
                if (cm != null)
                {
                    var (ka, ks, kv) = CalMods.ForSource(SrcOf(f.Burst));
                    if (ks >= 0) f.Size *= cm[ks];
                    if (kv >= 0) f.V *= cm[kv];
                    if (ka >= 0 && Mathf.Abs(cm[ka] - 1f) > 1e-3f)
                    {
                        float m = cm[ka];
                        int n = Mathf.FloorToInt(m) + (Random.value < m - Mathf.Floor(m) ? 1 : 0);
                        for (int c = 0; c < n; c++)
                        {
                            var g = f;
                            if (c > 0) { g.Main = false; g.V = Quaternion.AngleAxis(Random.Range(-7f, 7f), Random.onUnitSphere) * g.V * Random.Range(0.88f, 1.1f); }
                            FlyPaths(g);
                        }
                        return;
                    }
                }
            }
            FlyPaths(f);
        }

        static void FlyPaths(Flight f)
        {
            if (FlightPaths.Active > 0 && f.Kind != KStream && f.Burst != 0)
            {
                var set = FlightPaths.For(SrcOf(f.Burst));
                if (set != null)
                {
                    int k = f.Burst & (BurstRing - 1);
                    Vector3 fwd = bId[k] == f.Burst ? bDir[k] : Vector3.zero;
                    if (fwd.sqrMagnitude < 0.01f) fwd = f.V;
                    float m = Mathf.Clamp(set.Count, 0f, 4f);
                    int n = Mathf.FloorToInt(m) + (Random.value < m - Mathf.Floor(m) ? 1 : 0);
                    for (int c = 0; c < n; c++)
                    {
                        var g = f;
                        g.V = Vector3.Lerp(f.V, FlightPaths.Launch(set, fwd), Mathf.Clamp01(set.Mix));
                        if (c > 0) g.Main = false;
                        FlyOne(g);
                    }
                    return;
                }
            }
            FlyOne(f);
        }

        static void FlyOne(Flight f)
        {
            if (!flyResolving && !flyBroken && Plugin.BatchFlights.Value && cmdN < FlyCmdMax) { QueueFly(f); return; }
            FlyFrom(f, f.P, f.V, 0f, 0);
        }

        static void FlySteps(out float dt, out int steps)
        {
            bool light = Plugin.LightMode.Value;
            dt = light ? 0.08f : 0.05f;
            steps = light ? 19 : 30;
        }

        static void FlyFrom(Flight f, Vector3 p, Vector3 v, float t, int k0)
        {
            FlySteps(out float dt, out int steps);
            Vector3 g = Physics.gravity;
            int layers = mask | bodyMask;
            for (int k = k0; k < steps; k++)
            {
                Vector3 np = p + v * dt + 0.5f * dt * dt * g;
                Vector3 seg = np - p;
                float len = seg.magnitude;
                Raycasts++;
                if (len > 1e-4f && Physics.Raycast(p, seg / len, out var h, len, layers, QueryTriggerInteraction.Ignore))
                {
                    if (f.Ign != null && h.collider.transform.IsChildOf(f.Ign)) { p = h.point + seg / len * 0.02f; v += g * dt; t += dt; continue; }
                    Landed(f, h, v, t, dt, len);
                    return;
                }
                p = np; v += g * dt; t += dt;
            }
            Flown(f, t);
        }

        static void Landed(in Flight f, RaycastHit h, Vector3 v, float t, float dt, float len)
        {
            float at = f.T0 + t + dt * h.distance / len;
            landings.Add(new Landing { Head = f.Head, Keep = f.Keep, At = at, P = h.point, N = h.normal, Dir = v.normalized, Size = f.Size, Kind = f.Kind, Hit = h.collider, Travel = (h.point - f.Origin).magnitude, Speed = v.magnitude, Main = f.Main, Big = f.Big, Drips = f.Drips, G = f.G, Burst = f.Burst, From = f.Origin });
            Show(f, at);
            if (TestRoom.Recording && TestRoom.In(f.Origin)) TestRoom.Flew(f.P, f.V, at - f.T0, f.Origin, f.Kind == KStream ? "Gush" : SrcOf(f.Burst), MarkOf(f), true);
        }

        static void Flown(in Flight f, float t)
        {
            Show(f, f.T0 + t);
            if (TestRoom.Recording && TestRoom.In(f.Origin)) TestRoom.Flew(f.P, f.V, t, f.Origin, f.Kind == KStream ? "Gush" : SrcOf(f.Burst), MarkOf(f), false);
        }

        struct FlyAsk { public Flight F; public int Start, Steps; public float Dt; }
        static readonly List<FlyAsk> flyAsks = new List<FlyAsk>();
        static RaycastCommand[] cmdBuf = new RaycastCommand[2048]; static int cmdN;
        static NativeArray<RaycastCommand> cmdNA; static NativeArray<RaycastHit> hitNA; static int naCap;
        static unsafe void* cmdPtr, hitPtr;
        static bool fastBroken, usingFast; static int fastLogs;
        static int qpFrame = -1; static QueryParameters qpCache; static PhysicsScene sceneCache;
        static unsafe void EnsureNA(int n)
        {
            if (naCap >= n && !(cmdNA is null)) return;
            int cap = System.Math.Max(2048, naCap); while (cap < n) cap *= 2;
            if (!(cmdNA is null)) { try { cmdNA.m_Length = naCap; hitNA.m_Length = naCap; cmdNA.Dispose(); hitNA.Dispose(); } catch { } }
            cmdNA = new NativeArray<RaycastCommand>(cap, Allocator.Persistent);
            hitNA = new NativeArray<RaycastHit>(cap, Allocator.Persistent);
            cmdPtr = cmdNA.m_Buffer; hitPtr = hitNA.m_Buffer; naCap = cap;
        }
        static NativeArray<RaycastCommand> flyCmds;
        static NativeArray<RaycastHit> flyHits;
        static JobHandle flyHandle;
        static bool flyPending, flyBroken, flyResolving;
        static readonly List<FlyAsk> inflight = new List<FlyAsk>(); static int inflightN, flySent;
        const int FlyCmdMax = 12000;
        internal static int FlightsBatched, BatchRays, BatchesSent;

        static readonly int sT_drops__rays_queued = Atsuko.Gore.Steps.Id("drops: rays queued");
        static void QueueFly(Flight f)
        { long __q0 = Atsuko.Gore.Steps.T0(); try {
            FlySteps(out float dt, out int steps);
            Vector3 g = Physics.gravity, p = f.P, v = f.V;
            if (qpFrame != Time.frameCount || qpCache.layerMask != (mask | bodyMask))
            {
                qpFrame = Time.frameCount;
                qpCache = new QueryParameters(); qpCache.layerMask = mask | bodyMask; qpCache.hitMultipleFaces = false; qpCache.hitTriggers = QueryTriggerInteraction.Ignore; qpCache.hitBackfaces = Physics.queriesHitBackfaces;
                sceneCache = Physics.defaultPhysicsScene;
            }
            int start = cmdN;
            if (cmdBuf.Length < cmdN + steps) System.Array.Resize(ref cmdBuf, System.Math.Max(cmdBuf.Length * 2, cmdN + steps));
            for (int k = 0; k < steps; k++)
            {
                Vector3 np = p + v * dt + 0.5f * dt * dt * g;
                Vector3 seg = np - p;
                float len = seg.magnitude;
                ref var c = ref cmdBuf[cmdN++];
                c._from_k__BackingField = p; c._physicsScene_k__BackingField = sceneCache; c.queryParameters = qpCache;
                if (len > 1e-4f) { c._direction_k__BackingField = seg / len; c._distance_k__BackingField = len; }
                else { c._direction_k__BackingField = Vector3.down; c._distance_k__BackingField = 0f; }
                p = np; v += g * dt;
            }
            flyAsks.Add(new FlyAsk { F = f, Start = start, Steps = steps, Dt = dt });
            FlightsBatched++;
        } finally { Atsuko.Gore.Steps.Add(sT_drops__rays_queued, __q0); } }

        static readonly int sT_drops__ray_batch_sent = Atsuko.Gore.Steps.Id("drops: ray batch sent");
        static void FlySend()
        { long __q1 = Atsuko.Gore.Steps.T0(); try {
            if (flyPending || flyAsks.Count == 0) return;
            try
            {
                int n = cmdN;
                usingFast = false;
                if (!fastBroken)
                {
                    try
                    {
                        EnsureNA(n);
                        unsafe { fixed (RaycastCommand* src = cmdBuf) System.Buffer.MemoryCopy(src, cmdPtr, (long)naCap * sizeof(RaycastCommand), (long)n * sizeof(RaycastCommand)); }
                        cmdNA.m_Length = n; hitNA.m_Length = n;
                        flyHandle = RaycastCommand.ScheduleBatch(cmdNA, hitNA, 32, 1, default);
                        usingFast = true;
                    }
                    catch (System.Exception e) { fastBroken = true; Plugin.Log.LogWarning("[BloodFlow] fast drop ray batch not usable, the old way: " + e); }
                }
                if (!usingFast)
                {
                    flyCmds = new NativeArray<RaycastCommand>(n, Allocator.TempJob);
                    flyHits = new NativeArray<RaycastHit>(n, Allocator.TempJob);
                    for (int i = 0; i < n; i++) flyCmds[i] = cmdBuf[i];
                    flyHandle = RaycastCommand.ScheduleBatch(flyCmds, flyHits, 32, 1, default);
                }
                JobHandle.ScheduleBatchedJobs();
                flyPending = true; flySent = Fast.FrameCount;
                BatchRays += n; BatchesSent++;
                inflight.Clear(); inflight.AddRange(flyAsks); flyAsks.Clear(); inflightN = n; cmdN = 0;
            }
            catch (System.Exception e)
            {
                flyBroken = true;
                Plugin.Log.LogWarning("[BloodFlow] drop ray batch not usable, back to single rays: " + e.Message);
                if (!usingFast && !(flyCmds is null) && flyCmds.IsCreated) flyCmds.Dispose();
                if (!usingFast && !(flyHits is null) && flyHits.IsCreated) flyHits.Dispose();
                var left = new List<FlyAsk>(flyAsks); flyAsks.Clear(); cmdN = 0;
                flyResolving = true;
                try { foreach (var a in left) { CalMods.Enter(CalNameOf(a.F.Burst)); FlyFrom(a.F, a.F.P, a.F.V, 0f, 0); } }
                finally { flyResolving = false; CalMods.Done(); }
            }
        } finally { Atsuko.Gore.Steps.Add(sT_drops__ray_batch_sent, __q1); } }

        static readonly int sT_drops__ray_batch_read = Atsuko.Gore.Steps.Id("drops: ray batch read");
        static RaycastHit[] hitBuf = new RaycastHit[2048];
        static readonly List<FlyAsk> resolveQ = new List<FlyAsk>(); static int resolveAt, hitUsed;
        const double ResolveMs = 0.35;
        internal static void Late()
        { long __q2 = Atsuko.Gore.Steps.T0(); try {
            bool notYet = false;
            if (flyPending && Fast.FrameCount - flySent < 3) { try { notYet = !flyHandle.IsCompleted; } catch { } }
            if (notYet) { }
            else if (flyPending)
            {
                flyPending = false;
                if (usingFast)
                {
                    try
                    {
                        flyHandle.Complete();
                        if (resolveAt >= resolveQ.Count) { resolveQ.Clear(); resolveAt = 0; hitUsed = 0; }
                        int cmdN = inflightN; var flyAsks = inflight;
                        if (hitUsed + cmdN > 60000) Compact();
                        int bas = hitUsed;
                        if (hitBuf.Length < bas + cmdN) System.Array.Resize(ref hitBuf, System.Math.Max(hitBuf.Length * 2, bas + cmdN));
                        unsafe { fixed (RaycastHit* dst = &hitBuf[bas]) System.Buffer.MemoryCopy(hitPtr, dst, (long)(hitBuf.Length - bas) * sizeof(RaycastHit), (long)cmdN * sizeof(RaycastHit)); }
                        foreach (var a0 in flyAsks) { var a1 = a0; a1.Start += bas; resolveQ.Add(a1); }
                        hitUsed = bas + cmdN;
                        if (fastLogs < 3) { fastLogs++; int hits = 0; for (int i = bas; i < bas + cmdN; i++) if (hitBuf[i].m_Collider.m_rawData != 0) hits++; Plugin.Log.LogInfo($"[BloodFlow] fast drop rays: batch of {cmdN} rays read, {hits} hits"); }
                    }
                    finally { inflight.Clear(); inflightN = 0; }
                }
                else
                {
                    flyResolving = true;
                    try
                    {
                        flyHandle.Complete();
                        foreach (var a in inflight) ResolveAsk(a, flyHits);
                    }
                    finally
                    {
                        if (!(flyCmds is null) && flyCmds.IsCreated) flyCmds.Dispose();
                        if (!(flyHits is null) && flyHits.IsCreated) flyHits.Dispose();
                        inflight.Clear(); inflightN = 0;
                        flyResolving = false;
                        CalMods.Done();
                    }
                }
            }
            if (resolveAt < resolveQ.Count)
            {
                int behind = hitUsed - resolveQ[resolveAt].Start;
                if (behind > 8000 && behindLogs < 12 && Time.time >= nextBehindLog) { behindLogs++; nextBehindLog = Time.time + 2f; Plugin.Log.LogInfo($"[BloodFlow] drop landings waiting: {behind} rays ({resolveQ.Count - resolveAt} drops), {Dropped} let go so far"); }
                ResolveSome(ResolveMs + System.Math.Min(1.0, behind / 20000.0) * 1.15);
            }
        } finally { Atsuko.Gore.Steps.Add(sT_drops__ray_batch_read, __q2); } }

        static void Compact()
        {
            if (resolveAt >= resolveQ.Count) { resolveQ.Clear(); resolveAt = 0; hitUsed = 0; return; }
            int from = resolveQ[resolveAt].Start, keep = hitUsed - from;
            if (from > 0) System.Array.Copy(hitBuf, from, hitBuf, 0, keep);
            if (resolveAt > 0) resolveQ.RemoveRange(0, resolveAt);
            resolveAt = 0;
            for (int i = 0; i < resolveQ.Count; i++) { var a = resolveQ[i]; a.Start -= from; resolveQ[i] = a; }
            hitUsed = keep;
            if (hitUsed > 40000)
            {
                int drop = 0, upto = hitUsed - 40000;
                while (drop < resolveQ.Count && resolveQ[drop].Start + resolveQ[drop].Steps <= upto) drop++;
                if (drop > 0) { Dropped += drop; resolveAt = drop; Compact(); }
            }
        }
        internal static int Dropped; static int behindLogs; static float nextBehindLog;

        static readonly System.Diagnostics.Stopwatch resolveWatch = new System.Diagnostics.Stopwatch();
        static void ResolveSome(double ms)
        {
            resolveWatch.Restart(); int n = 0;
            flyResolving = true;
            try
            {
                while (resolveAt < resolveQ.Count && (n < 8 || resolveWatch.Elapsed.TotalMilliseconds < ms)) { ResolveAsk(resolveQ[resolveAt++], null); n++; }
            }
            finally { flyResolving = false; CalMods.Done(); }
            if (resolveAt >= resolveQ.Count) { resolveQ.Clear(); resolveAt = 0; hitUsed = 0; }
        }

        static void ResolveAsk(FlyAsk a, NativeArray<RaycastHit> old)
        {
            try
            {
                Vector3 g = Physics.gravity;
                CalMods.Enter(CalNameOf(a.F.Burst));
                var f = a.F; float dt = a.Dt;
                Vector3 p = f.P, v = f.V; float t = 0f; bool done = false;
                for (int k = 0; k < a.Steps; k++)
                {
                    Vector3 np = p + v * dt + 0.5f * dt * dt * g;
                    Vector3 seg = np - p;
                    float len = seg.magnitude;
                    Raycasts++;
                    RaycastHit h; bool any;
                    if (old is null) { h = hitBuf[a.Start + k]; any = h.m_Collider.m_rawData != 0; }
                    else { h = old[a.Start + k]; any = h.colliderInstanceID != 0; }
                    if (len > 1e-4f && any && h.collider != null)
                    {
                        if (f.Ign != null && h.collider.transform.IsChildOf(f.Ign)) FlyFrom(f, h.point + seg / len * 0.02f, v + g * dt, t + dt, k + 1);
                        else Landed(f, h, v, t, dt, len);
                        done = true; break;
                    }
                    p = np; v += g * dt; t += dt;
                }
                if (!done) Flown(f, t);
            }
            catch (System.Exception e) { Blood.Fault("drop ray batch", e); }
        }

        static string MarkOf(in Flight f)
        {
            if (f.Kind == KStream) return "Gush stream";
            if (f.Main || f.Big > 0f) return "Big splat";
            if (f.Kind == KSpatter) return f.Drips ? "Spatter with runs" : "Spatter";
            return f.Size >= 0.012f ? "Heavy drop" : "Small drop";
        }

        static void Show(Flight f, float until)
        {
            if (f.Kind == KSpatter)
            {
                int k = Random.Range(4, 8);
                for (int i = 0; i < k; i++)
                    Airborne.Add(f.P + Random.insideUnitSphere * 0.01f, f.V * Rand(0.93f, 1.04f) + Random.insideUnitSphere * 0.25f, f.T0, until, Rand(0.005f, 0.011f) * Mathf.Sqrt(Mathf.Max(0.3f, f.Size)));
            }
            else if (f.Kind == KStream) f.G?.Shown(f.P, f.V, f.T0, until, f.Size);
            else Airborne.Add(f.P, f.V, f.T0, until, AirW(f.Size));
        }

        static bool extraLanding;
        static void Land(Landing l)
        {
            if (!World.Ready) return;
            if (TestRoom.Recording && TestRoom.In(l.P)) TestRoom.Landed(l.P, l.N, l.From, l.Kind == KStream ? "Gush" : SrcOf(l.Burst));
            if (l.Kind == KStream)
            {
                if (l.Hit != null && ((1 << l.Hit.gameObject.layer) & bodyMask) != 0) return;
                l.G?.Land(l.P, l.N, l.Dir * l.Speed);
                return;
            }
            if (HoldForKill(ref l)) return;
            NoteCentre(l.Burst, l.P, l.N, l.Main || l.Big > 0f);
            if (l.From.sqrMagnitude > 1e-6f && Mathf.Abs(l.N.y) < 0.4f) { runCentre = l.From - l.N * Vector3.Dot(l.From - l.P, l.N); runCentreN = l.N; runCentreOn = true; }
            else runCentreOn = CentreOf(l.Burst, out runCentre, out runCentreN);
            if (Mathf.Abs(l.N.y) < 0.4f && !extraLanding && Plugin.SlashShare != null) TrySlash(l);
            if (l.Burst != 0 && !extraLanding && ImpactBuilder.OnLand(l.P, l.N, l.Dir, l.Big > 0f || l.Main || l.Keep)) return;
            if (l.N.y < -0.6f && Mathf.Abs(Plugin.CeilSize.Value - 1f) > 1e-3f) { l.Size *= Plugin.CeilSize.Value; if (l.Big > 0f) l.Big *= Plugin.CeilSize.Value; }
            if (l.Burst != 0 && !extraLanding)
            {
                var cm = CalOf(l.Burst);
                if (cm != null)
                {
                    bool floor = l.N.y > 0.6f;
                    float ka = cm[CalMods.K(floor ? "flooramt" : "wallamt")], ks = cm[CalMods.K(floor ? "floorsize" : "wallsize")];
                    l.Size *= ks; if (l.Big > 0f) l.Big *= ks;
                    if (ka < 1f && Random.value > ka) return;
                    if (ka > 1f)
                    {
                        float extra = ka - 1f;
                        int nx = Mathf.FloorToInt(extra) + (Random.value < extra - Mathf.Floor(extra) ? 1 : 0);
                        Vector3 t1 = Vector3.Cross(l.N, Mathf.Abs(l.N.y) > 0.9f ? Vector3.right : Vector3.up).normalized, t2 = Vector3.Cross(l.N, t1);
                        extraLanding = true;
                        try
                        {
                            for (int c = 0; c < nx; c++)
                            {
                                var e = l; e.Main = false; e.Keep = false;
                                float a = Random.value * Mathf.PI * 2f, r = Random.Range(0.04f, 0.22f);
                                e.P = l.P + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r;
                                e.Size *= Random.Range(0.5f, 0.9f); if (e.Big > 0f) e.Big *= 0.6f;
                                Land(e);
                            }
                        }
                        finally { extraLanding = false; }
                    }
                }
            }
            if (l.Big > 0f) { BigLand(l); return; }
            bool lf = LightFarAt(l.P);
            if (l.Hit != null && ((1 << l.Hit.gameObject.layer) & bodyMask) != 0)
            {
                var bpc = l.Hit.GetComponent<BodyPartCollider>();
                var b = bpc != null ? Bodies.Get(bpc.Player) : null;
                if (b != null && Plugin.Wounds.Value)
                {
                    bool sp = l.Kind == KSpatter;
                    BodyPaint.Add(new BodyPaint.Stamp { B = b, P = l.P, N = l.N, Size = sp ? 0.09f * l.Size : l.Size * 1.6f, H = 0.08f, Tex = BodyPaint.Pick(sp ? Tex.Soak : Tex.Dot) }, false);
                }
                return;
            }
            if (l.Burst != 0 && (l.Kind == KStain || l.Kind == KSpatter) && !FloorKeep(l.N)) return;
            if (l.Burst != 0 && !lf && (l.Kind == KStain || l.Kind == KSpatter))
            {
                if (Absorb(l)) return;
                Strand(l);
            }
            float far = l.Travel > 0f && !(l.Keep || (l.Head && Plugin.HeadKeepSize.Value)) ? Mathf.Lerp(1f, Plugin.DropFarSize.Value, Mathf.Clamp01((l.Travel - 0.7f) / 3.5f)) : 1f;
            if (!lf && l.Kind == KDrop && l.Size >= 0.012f && l.Speed > 2.5f && l.N.y > 0.5f && Random.value < 0.5f)
                Atsuko.BloodFlow.Crown.Splash(l.P, l.N, l.Dir * l.Speed, l.Size * 0.6f, OnPool(l.P));
            if (l.Kind == KDrop && World.Splats != null)
            {
                World.Axes(l.N, Rand(0f, 360f), out _, out var ad);
                World.PutSplat(l.P, l.N, ad, l.Size * 0.5f * far, 1f);
                Drops++;
                return;
            }
            if (l.Kind == KDrop)
            {
                World.PutRound(World.Drops, World.Alloc(World.Drops, World.NewId()), l.P, l.N, l.Size, 0.05f, World.RandomTile(World.Drops), Rand(0f, 360f));
                Drops++;
                return;
            }
            Vector3 n = l.N;
            Vector3 along = Vector3.ProjectOnPlane(l.Dir, n);
            if (along.sqrMagnitude < 1e-4f) World.Axes(n, Rand(0f, 360f), out _, out along);
            along.Normalize();
            Vector3 right = Vector3.Cross(n, along).normalized;
            float cosHit = Mathf.Abs(Vector3.Dot(l.Dir, n));
            if (l.Kind == KSpatter)
            {
                float floorK = n.y > 0.6f ? 0.45f : 1f;
                float farK = Mathf.Lerp(1f, 0.4f, Mathf.Clamp01((l.Travel - 1f) / 2.5f));
                float grow = 0.2f + 0.11f * Mathf.Min(l.Travel, 1.5f);
                bool keep = l.Keep || (l.Head && Plugin.HeadKeepSize.Value);
                float tr = keep ? Mathf.Min(l.Travel, 0.3f) : l.Travel;
                float shrink = 0.3f * Mathf.Lerp(1f, Plugin.SpatterFarSize.Value, Mathf.Clamp01((tr - 0.3f) / Mathf.Max(0.5f, Plugin.SpatterFarAt.Value - 0.3f)));
                float sk = Plugin.SpatterShrink.Value;
                if (keep) farK = 1f;
                float baseK = sk > 0f ? Mathf.Lerp(grow * farK, shrink, sk) : grow * farK;
                float sz = Mathf.Clamp(baseK * l.Size, 0.08f * Mathf.Lerp(1f, 0.6f, sk), 0.6f) * Plugin.SpatterSize.Value * floorK;
                bool dOk = DirOk(n, l);
                float stretch = dOk ? Mathf.Clamp(1f / Mathf.Max(0.4f, cosHit), 1f, 2.3f) : 1f;
                Vector3 c = l.P + along * sz * (stretch - 1f) * 0.5f;
                int tile = World.RandomTile(World.Spatter);
                if (World.Stamps)
                {
                    float reach = Plugin.BigSplatReach.Value;
                    int grp = l.Main && (l.Travel < reach || keep) ? World.StampLarge : l.Travel > reach + 0.6f && !keep ? World.StampDrops : Random.value < 0.55f || !Plugin.MediumSplats.Value ? World.StampSpray : World.StampMedium;
                    if (grp == World.StampLarge) sz *= 1.25f; else if (grp == World.StampDrops) sz *= 0.8f;
                    tile = World.StampTile(grp);
                }
                bool drip = World.Drips && Mathf.Abs(n.y) < 0.35f && Plugin.DripChance.Value > 0f && l.Drips;
                if (drip)
                {
                    World.Stamp(l.P, n, along, Mathf.Clamp(sz * 1.35f, 0.1f, 0.7f), World.WallDrips);
                    Spatters++;
                    if (l.Main && World.Splats != null) World.PutSplat(l.P, n, along, sz * 0.5f, 1f, 2);
                    return;
                }
                if (World.Drips && Plugin.FloorImpacts.Value && n.y > 0.6f && l.Main && l.Travel < 1.6f && dOk)
                    World.Stamp(l.P, n, along, sz * stretch * 1.15f, World.FloorHeavy);
                else if (World.Stamped != null)
                {
                    int g = tile / 16;
                    if (dOk && cosHit < Plugin.SlantAt.Value && (g == World.StampDrops || g == World.StampSpray || g == World.StampLarge)) g = World.SprayDirectional;
                    World.Stamp(c, n, along, sz * stretch, g);
                }
                else World.Put(World.Spatter, World.Alloc(World.Spatter, World.NewId()), c, n, right, along, sz, sz * stretch, 0.05f + sz * 0.12f, tile);
                Spatters++;
                if (l.Main && World.Splats != null)
                {
                    World.PutSplat(c, n, along, sz * 0.75f, Mathf.Min(stretch, 2f), 2);
                    World.PutSplat(c, n, along, sz * 0.22f, Mathf.Min(stretch, 2f), 1);
                }
                if (lf) return;
                if (l.Main || Random.value < 0.35f) Crown(c, n, along, sz, stretch, l.Travel, l.Main ? l.Size : l.Size * 0.5f);
                if (n.y > 0.6f && edgeChecks.Count < 24) edgeChecks.Enqueue((c, n, sz));
                if (Plugin.Runs.Value && Mathf.Abs(n.y) < 0.4f && RunsFrom(sz))
                {
                    float kf = Random.Range(4, 7 + 2 * Mathf.RoundToInt(l.Size)) * Plugin.RunsPerSplat.Value;
                    kf *= Mathf.Lerp(1.3f, 0.85f, Vector3.ProjectOnPlane(l.Dir, n).magnitude);
                    int k = Mathf.FloorToInt(kf) + (Random.value < kf - Mathf.Floor(kf) ? 1 : 0);
                    bool co0 = runCentreOn; Vector3 rc0 = runCentre, rn0 = runCentreN;
                    runCentreOn = true; runCentre = c; runCentreN = n;
                    for (int i = 0; i < k; i++)
                    {
                        float ox = Rand(-0.65f, 0.65f), oy = Rand(-0.45f, 0.45f);
                        Vector3 q = c + right * ox * sz + along * oy * sz * stretch;
                        float dr = Mathf.Clamp01(Mathf.Sqrt(ox * ox + oy * oy) / 0.7f);
                        StartRun(q, n, Rand(0.08f, 0.14f) * Mathf.Sqrt(l.Size), 0f, Vector3.ProjectOnPlane(l.Dir, n) * l.Speed * Rand(0.4f, 0.9f), Mathf.Lerp(1.7f, 0.35f, dr) * Rand(0.8f, 1.2f));
                    }
                    runCentreOn = co0; runCentre = rc0; runCentreN = rn0;
                }
                else OnStain(l.P, n, 0.03f, 0.6f);
                return;
            }
            if (l.Main && l.Burst != 0 && !lf && n.y > 0.6f && Plugin.SplashPools.Value && World.Puddles != null)
            {
                SplashPool(l.P, n, along, l.Size * Rand(3f, 4.5f) * far, l.Burst, l.Speed);
                Stains++;
                return;
            }
            bool impact = World.Impacts && (l.Main || l.Size >= 0.01f);
            if (impact)
                World.Stamp(l.P, n, along, l.Size * (l.Main ? Rand(2.6f, 3.4f) : Rand(1.9f, 2.6f)) * far, cosHit > Plugin.RoundAt.Value || !DirOk(n, l) ? World.ImpactRound : World.ImpactAngled);
            else if (l.Main && World.Stamps) World.Stamp(l.P, n, along, l.Size * Rand(2.2f, 3.2f), World.StampMedium);
            if (!lf && (l.Main || l.Size >= 0.009f) && n.y > 0.5f && l.Speed > 1.5f)
                Atsuko.BloodFlow.Crown.Splash(l.P, n, l.Dir * l.Speed, l.Size, OnPool(l.P));
            float st = Mathf.Clamp(1f + 7f * Mathf.Pow(1f - cosHit, 0.7f), 1f, 8f);
            Vector3 cc = l.P + along * l.Size * (st - 1f) * 0.7f;
            if (impact) { }
            else if (World.Splats != null)
                World.PutSplat(l.P, n, along, l.Size * 0.5f * far, DirOk(n, l) ? DropStretch(cosHit, l.Speed, l.Size) : 1f);
            else if (st < 1.7f)
                World.Put(World.Stains, World.Alloc(World.Stains, World.NewId()), cc, n, right, along, l.Size, l.Size * st, 0.04f + l.Size, World.RandomTile(World.Stains));
            else
                World.Put(World.Needles, World.Alloc(World.Needles, World.NewId()), cc, n, right, along, l.Size * 0.8f / Mathf.Pow(st, 0.2f), l.Size * st, 0.04f + l.Size, World.RandomTile(World.Needles));
            Stains++;
            if (lf) return;
            if (n.y > 0.6f && l.Size > 0.02f && edgeChecks.Count < 24 && Random.value < 0.3f) edgeChecks.Enqueue((l.P, n, Mathf.Max(0.05f, l.Size * 1.5f)));
            OnStain(l.P, n, l.Size, l.Size > 0.018f ? 0.4f : 0f, Vector3.ProjectOnPlane(l.Dir, n) * l.Speed);
        }

        static int burstNow, burstSeq;

        internal static Body HitBody; internal static int HitNo;
        const int BurstRing = 4096;
        static readonly int[] bId = new int[BurstRing], bHit = new int[BurstRing];
        static readonly Body[] bBody = new Body[BurstRing];
        static readonly float[] bAt = new float[BurstRing];
        static readonly string[] bSrc = new string[BurstRing];
        static readonly Vector3[] bDir = new Vector3[BurstRing];
        static readonly string[] bCal = new string[BurstRing];
        static readonly Vector3[] bCentre = new Vector3[BurstRing], bCentreN = new Vector3[BurstRing];
        static readonly int[] bCentreId = new int[BurstRing];
        static readonly bool[] bCentreMain = new bool[BurstRing];
        static void NoteCentre(int id, Vector3 p, Vector3 n, bool main)
        {
            if (id == 0 || Mathf.Abs(n.y) >= 0.4f) return;
            int k = id & (BurstRing - 1); if (bId[k] != id) return;
            if (bCentreId[k] == id && (bCentreMain[k] || !main)) return;
            bCentreId[k] = id; bCentre[k] = p; bCentreN[k] = n; bCentreMain[k] = main;
        }
        static bool CentreOf(int id, out Vector3 c, out Vector3 n)
        {
            c = n = default; if (id == 0) return false;
            int k = id & (BurstRing - 1); if (bId[k] != id || bCentreId[k] != id) return false;
            c = bCentre[k]; n = bCentreN[k]; return true;
        }
        static bool runCentreOn; static Vector3 runCentre, runCentreN;
        static string CalNameOf(int id) { if (id == 0) return null; int k = id & (BurstRing - 1); return bId[k] == id ? bCal[k] : null; }
        static float[] CalOf(int id) => CalMods.Arr(CalNameOf(id));
        internal static Vector3 ShotDir;
        internal static Vector3 LastRoomHit, LastRoomDir;
        static int NewBurst(string src)
        {
            int id = ++burstSeq, k = id & (BurstRing - 1);
            bId[k] = id; bBody[k] = HitBody; bHit[k] = HitNo; bAt[k] = Time.time; bSrc[k] = src; bDir[k] = ShotDir; bCal[k] = CalMods.ForBurst(src);
            return id;
        }
        internal static string SrcOf(int id) { if (id == 0) return "Other"; int k = id & (BurstRing - 1); return bId[k] == id ? bSrc[k] ?? "Other" : "Other"; }
        static int KillState(int id)
        {
            if (id == 0) return 0;
            int k = id & (BurstRing - 1);
            if (bId[k] != id || bBody[k] == null) return 0;
            var b = bBody[k];
            if (!b.Dead) return b.Gone ? 3 : 1;
            return b.KillHit == bHit[k] ? 2 : 3;
        }
        static float KillWaitFor() => Atsuko.Gore.GoreSync.OwnsBots() ? 0.35f : 1.3f;
        static readonly List<Landing> killWait = new List<Landing>();
        internal static int KillWaits;
        static bool HoldForKill(ref Landing l)
        {
            if (!Plugin.KillDirOnly.Value || l.Head || l.Burst == 0) return false;
            if (l.N.y <= 0.6f && l.Big <= 0f) return false;
            if (KillState(l.Burst) != 1) return false;
            if (Time.time - bAt[l.Burst & (BurstRing - 1)] > KillWaitFor()) return false;
            if (killWait.Count >= 600) return false;
            killWait.Add(l); KillWaits++;
            return true;
        }
        static void TickKillWait()
        {
            if (killWait.Count == 0) return;
            float now = Time.time, wait = KillWaitFor();
            for (int i = killWait.Count - 1; i >= 0; i--)
            {
                var l = killWait[i];
                if (Plugin.KillDirOnly.Value && KillState(l.Burst) == 1 && now - bAt[l.Burst & (BurstRing - 1)] <= wait) continue;
                killWait.RemoveAt(i);
                try { CalMods.Enter(CalNameOf(l.Burst)); Same(3, l.Dir * l.Speed); Land(l); } catch (System.Exception e) { Plugin.Log.LogWarning("[BloodFlow] kill wait landing: " + e.Message); } finally { CalMods.Done(); }
            }
        }
        static bool KillOk(int burst, bool head) => !Plugin.KillDirOnly.Value || head || KillState(burst) == 2;
        struct Mark { public int B; public Vector3 P, N; public float T, S; }
        static readonly Mark[] marks = new Mark[128];
        static int markNext;
        struct SplashRec { public int B; public PoolItem P; public float T; }
        static readonly SplashRec[] splashes = new SplashRec[24];
        static int splashNext;
        static readonly int[] strandCount = new int[64];
        static readonly int[] strandBurst = new int[64];
        internal static int StrandsMade, SplashPoolsMade, Absorbed;

        static bool Absorb(Landing l)
        {
            if (!Plugin.SplashPools.Value) return false;
            float now = Time.time;
            for (int i = 0; i < splashes.Length; i++)
            {
                var r = splashes[i];
                if (r.P == null || r.B != l.Burst || now - r.T > 6f) continue;
                Vector3 d = l.P - r.P.C;
                if (Mathf.Abs(Vector3.Dot(d, r.P.N)) > 0.03f) continue;
                float dist = Vector3.ProjectOnPlane(d, r.P.N).magnitude;
                if (dist < r.P.MaxR * 0.9f)
                {
                    GrowPool(r.P, Mathf.Min(r.P.MaxR + l.Size * 0.4f, 0.6f));
                    Absorbed++;
                    return true;
                }
            }
            return false;
        }

        static void Strand(Landing l)
        {
            float now = Time.time;
            float k = Plugin.Strands.Value;
            int best = -1; float bestD = 1e9f;
            if (k > 0f && World.Streaks != null)
                for (int i = 0; i < marks.Length; i++)
                {
                    var m = marks[i];
                    if (m.B != l.Burst || now - m.T > 4f) continue;
                    if (Vector3.Dot(m.N, l.N) < 0.9f) continue;
                    Vector3 d = l.P - m.P;
                    if (Mathf.Abs(Vector3.Dot(d, l.N)) > 0.03f) continue;
                    float dist = d.magnitude;
                    if (dist < 0.04f || dist > 0.55f) continue;
                    if (dist < bestD) { bestD = dist; best = i; }
                }
            var mk = new Mark { B = l.Burst, P = l.P, N = l.N, T = now, S = l.Size };
            if (best >= 0)
            {
                int bi = l.Burst & 63;
                if (strandBurst[bi] != l.Burst) { strandBurst[bi] = l.Burst; strandCount[bi] = 0; }
                if (strandCount[bi] < 14 && Random.value < Mathf.Clamp01(0.55f * k))
                {
                    var m = marks[best];
                    Vector3 a = m.P + m.N * 0.002f;
                    Vector3 dir = Vector3.ProjectOnPlane(l.P - m.P, l.N);
                    float len = dir.magnitude;
                    if (len > 0.03f)
                    {
                        dir /= len;
                        float w = Mathf.Clamp(Mathf.Min(m.S, l.Size) * Rand(0.25f, 0.45f), 0.0018f, 0.006f);
                        int id = World.NewId();
                        int slot = World.Alloc(World.Streaks, id);
                        World.PutStreak(slot, a, l.N, dir, w, len, now - 0.01f, len / Rand(4f, 9f), false);
                        strandCount[bi]++;
                        StrandsMade++;
                    }
                }
            }
            marks[markNext] = mk; markNext = (markNext + 1) % marks.Length;
        }

        static void SplashPool(Vector3 c, Vector3 n, Vector3 along, float r, int burst, float speed)
        {
            float now = Time.time;
            r = Mathf.Clamp(r * Plugin.AllSize.Value, 0.04f, 0.25f);
            for (int i = 0; i < splashes.Length; i++)
            {
                var rec = splashes[i];
                if (rec.P == null || rec.B != burst || now - rec.T > 6f) continue;
                Vector3 d = c - rec.P.C;
                if (Mathf.Abs(Vector3.Dot(d, rec.P.N)) > 0.03f) continue;
                float dist = Vector3.ProjectOnPlane(d, rec.P.N).magnitude;
                if (dist < rec.P.MaxR + r * 1.2f)
                {
                    GrowPool(rec.P, Mathf.Min(Mathf.Max(rec.P.MaxR, dist * 0.7f + r * 0.8f), 0.5f));
                    return;
                }
            }
            var p = Pool(c, n, r, false, null);
            if (p == null || !p.Shader) return;
            p.Tau = Rand(0.12f, 0.3f) / Plugin.FlowSpeed.Value;
            p.ArmSpeed = Rand(6f, 12f);
            World.Axes(n, 0f, out _, out var f0);
            p.Angle = Vector3.SignedAngle(f0, along, n);
            p.Aspect = 1f + Mathf.Clamp01((speed - 1.5f) / 4f) * Rand(0.2f, 0.6f);
            World.Axes(n, p.Angle, out var right, out var fwd);
            fwd = -fwd;
            var arms = new float[8];
            float sa = Plugin.SplashArms.Value;
            int na = Mathf.Clamp(Mathf.RoundToInt(Random.Range(2, 5) * sa), 0, 4);
            for (int i = 0; i < 4; i++)
            {
                if (i >= na) { arms[i * 2] = 0f; arms[i * 2 + 1] = 0f; continue; }
                Vector3 ad = Quaternion.AngleAxis(Rand(-75f, 75f) + (Random.value < 0.25f ? 180f : 0f), n) * along;
                arms[i * 2] = Mathf.Atan2(Vector3.Dot(ad, fwd), Vector3.Dot(ad, right));
                arms[i * 2 + 1] = r * Rand(1.0f, 1.5f) * Mathf.Max(0.3f, sa);
            }
            p.Arms01 = new Vector4(arms[0], arms[1], arms[2], arms[3]);
            p.Arms23 = new Vector4(arms[4], arms[5], arms[6], arms[7]);
            WritePool(p, 1e9f);
            splashes[splashNext] = new SplashRec { B = burst, P = p, T = now }; splashNext = (splashNext + 1) % splashes.Length;
            SplashPoolsMade++;
            if (World.Splats != null)
            {
                int k = Random.Range(2, 6);
                for (int i = 0; i < k; i++)
                {
                    Vector3 o = Quaternion.AngleAxis(Rand(-90f, 90f), n) * along * r * Rand(1.3f, 2.6f);
                    World.PutSplat(c + o, n, along, Rand(0.003f, 0.008f), Rand(1f, 2f));
                }
            }
        }

        static float DropStretch(float cosHit, float speed, float size)
        {
            float ang = 1f / Mathf.Max(0.125f, cosHit);
            float fast = Mathf.InverseLerp(3.5f, 12f, speed) * Mathf.Lerp(1f, 0.5f, Mathf.InverseLerp(0.012f, 0.04f, size));
            float st = ang * (1f + 2.2f * fast * fast);
            if (Random.value < 0.07f) st = Mathf.Min(st, 1.4f);
            return Mathf.Clamp(st, 1f, 8f);
        }

        static void Crown(Vector3 c, Vector3 n, Vector3 along, float sz, float stretch, float travel, float size)
        {
            if (World.Splats == null) return;
            float close = 1f - Mathf.InverseLerp(0.4f, 2.5f, travel);
            int spokes = Mathf.RoundToInt(Mathf.Lerp(6f, 16f, close) * Mathf.Clamp(size, 0.5f, 1.3f) * Rand(0.8f, 1.2f));
            float lean = Mathf.Clamp01((stretch - 1f) / 1.3f);
            for (int i = 0; i < spokes; i++)
            {
                float a = Rand(0f, 360f);
                Vector3 d = Quaternion.AngleAxis(a, n) * along;
                d = Vector3.Slerp(d, along, lean * Rand(0.3f, 0.8f)).normalized;
                float r0 = sz * Rand(0.35f, 0.7f);
                float w = Rand(0.004f, 0.011f) * Mathf.Sqrt(size);
                World.PutSplat(c + d * r0, n, d, w, Rand(3f, 5.5f + 3f * close));
            }
            int rays = Mathf.RoundToInt(Mathf.Lerp(5f, 14f, close) * Mathf.Clamp(size, 0.5f, 1.3f) * Rand(0.8f, 1.2f));
            for (int i = 0; i < rays; i++)
            {
                Vector3 d = Quaternion.AngleAxis(Rand(0f, 360f), n) * along;
                d = Vector3.Slerp(d, along, lean * Rand(0.2f, 0.6f)).normalized;
                float far = Rand(0.8f, 1.9f);
                float w = Rand(0.0025f, 0.007f) * Mathf.Sqrt(size);
                World.PutSplat(c + d * sz * far, n, d, w, Mathf.Clamp(Rand(3f, 5f) * far * (0.8f + 0.6f * close), 2.5f, 8f));
            }
            int sats = Mathf.RoundToInt(Mathf.Lerp(2f, 6f, close) * Mathf.Clamp(size, 0.5f, 1.3f) * Rand(0.7f, 1.2f));
            for (int i = 0; i < sats; i++)
            {
                Vector3 d = Quaternion.AngleAxis(Rand(0f, 360f), n) * along;
                d = Vector3.Slerp(d, along, lean * 0.5f).normalized;
                World.PutSplat(c + d * sz * Rand(0.75f, 1.5f), n, d, Rand(0.002f, 0.006f), Rand(1f, 2.5f));
            }
        }

        static readonly List<(Vector3 p, Vector3 n, float t)> recentRuns = new List<(Vector3, Vector3, float)>();

        static bool Crowded(Vector3 p, Vector3 n, Vector3 down)
        {
            float now = Time.time, gap = FlowOn && Plugin.FlowJoin.Value > 0f ? 0.014f : 0.03f;
            for (int i = recentRuns.Count - 1; i >= 0; i--)
            {
                var r = recentRuns[i];
                if (now - r.t > 6f) { recentRuns.RemoveAt(i); continue; }
                if (Vector3.Dot(r.n, n) < 0.9f) continue;
                Vector3 d = p - r.p;
                float v = Vector3.Dot(d, down);
                Vector3 sideways = d - down * v - n * Vector3.Dot(d, n);
                if (sideways.sqrMagnitude < gap * gap && Mathf.Abs(v) < 0.3f) return true;
            }
            return false;
        }

        internal static bool RunsFrom(float sizeM) => sizeM * 100f >= Plugin.RunMinSize.Value;

        static void SmallStreak(Vector3 p, Vector3 n, float size)
        {
            if (Plugin.StreakChance.Value <= 0f || Random.value >= Plugin.StreakChance.Value) return;
            float w = Rand(0.0035f, 0.008f) * Mathf.Clamp(size / 0.05f, 0.7f, 1.5f) * Plugin.StreakWidth.Value;
            float len = Plugin.StreakLen.Value * 0.01f * Rand(0.5f, 1.5f);
            StartRun(p, n, size, w, default, 1f, Mathf.Min(0.01f, len), len);
        }

        internal static void OnStain(Vector3 p, Vector3 n, float size, float chance, Vector3 momentum = default)
        {
            if (!Plugin.Runs.Value || !World.Ready || chance <= 0f) return;
            if (Mathf.Abs(n.y) < 0.4f)
            {
                if (noRunFrame == Time.frameCount && (p - noRunAt).sqrMagnitude < 0.05f * 0.05f) return;
                if (!RunsFrom(size)) SmallStreak(p, n, size);
                else if (Random.value < chance * Plugin.RunChance.Value) StartRun(p, n, size, 0f, momentum);
            }
            else if (n.y < -0.6f && Plugin.CeilDrips.Value > 0f && Random.value < chance + 0.3f)
            {
                if (!Ground(p + Vector3.down * 0.03f, 4f, null, out var h)) return;
                float kf = Random.Range(1, 4) * Plugin.CeilDrips.Value;
                int k = Mathf.Clamp(Mathf.FloorToInt(kf) + (Random.value < kf - Mathf.Floor(kf) ? 1 : 0), 0, 16);
                float until = Mathf.Max(1f, Plugin.CeilDripTime.Value);
                for (int i = 0; i < k; i++)
                {
                    var off = Random.insideUnitCircle * 0.03f;
                    DropFrom(p + new Vector3(off.x, 0f, off.y) - n * 0.004f, h.point + new Vector3(off.x, 0f, off.y), h.normal, Rand(0.01f, 0.02f) * Plugin.CeilDripSize.Value, Rand(0.8f, until));
                }
            }
        }

        internal static void TestRun(Vector3 p, Vector3 n, float w) => StartRun(p, n, 0.08f, w);

        internal static void TestDrop(Vector3 p, Vector3 n, Vector3 dir, float size) =>
            landings.Add(new Landing { At = Time.time + Rand(0.1f, 1.2f), P = p, N = n, Dir = dir, Size = size, Kind = Vector3.Dot(dir, Vector3.down) > 0.99f ? KDrop : KStain });

        static void Bend(Vector3 momentum, Vector3 right, Vector3 down, out float tan0, out float k)
        {
            tan0 = 0f; k = 0.03f;
            if (forceBendOn) { tan0 = forceTan; k = forceK; return; }
            if (momentum.sqrMagnitude < 1e-6f) return;
            float vr = Plugin.CurveVariety != null ? Plugin.CurveVariety.Value : 0f;
            if (Plugin.CurveStraight != null && Random.value < Plugin.CurveStraight.Value) return;
            float keep = Mathf.Lerp(0.32f, Random.Range(0.18f, 0.48f), vr);
            float lat = Vector3.Dot(momentum, right) * keep, dn = Vector3.Dot(momentum, down) * keep;
            if (dn < 0f) lat *= Mathf.Exp(dn * 1.6f);
            if (Mathf.Abs(lat) < 0.2f) return;
            const float g0 = 0.35f;
            float cap = Mathf.Lerp(70f, Random.Range(45f, 75f), vr) * Mathf.Deg2Rad;
            float th = Mathf.Clamp(Mathf.Atan2(lat, Mathf.Max(dn, 0f) + g0) + Random.Range(-12f, 12f) * Mathf.Deg2Rad * vr, -cap, cap);
            tan0 = Mathf.Tan(th);
            if (Mathf.Abs(tan0) < 0.05f) { tan0 = 0f; return; }
            float decel = Mathf.Lerp(14f, Random.Range(8f, 22f), vr);
            float X = Mathf.Min(lat * lat / (2f * decel), 0.18f);
            k = Mathf.Clamp(X / Mathf.Abs(tan0), 0.008f, 0.25f);
        }

        static bool forceBendOn, forking; static float forceTan, forceK, startDelay;
        static bool forceDirOn; static Vector3 forceDir; static float forceDur;

        internal static int Slashes;
        static Vector3 noRunAt; static int noRunFrame = -1;
        static void TrySlash(Landing l)
        {
            Vector3 n = l.N;
            Vector3 tv = Vector3.ProjectOnPlane(l.Dir, n) * l.Speed; float vt = tv.magnitude;
            if (vt < 0.3f) return;
            Vector3 upW0 = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
            bool up = Plugin.SlashUpShare.Value > 0f && Vector3.Dot(tv, upW0) >= Plugin.SlashUpFrom.Value && Random.value < Plugin.SlashUpShare.Value;
            if (!up && (Plugin.SlashShare.Value <= 0f || vt < Plugin.SlashFrom.Value || Random.value >= Plugin.SlashShare.Value)) return;
            Vector3 dir = tv / vt;
            if (runCentreOn && Plugin.SlashFromSource.Value > 0f)
            {
                Vector3 rad = Vector3.ProjectOnPlane(l.P - runCentre, n);
                if (rad.sqrMagnitude > 1e-4f) dir = Vector3.Lerp(dir, rad.normalized, Plugin.SlashFromSource.Value).normalized;
            }
            Vector3 upW = Vector3.ProjectOnPlane(Vector3.up, n).normalized;
            float v0 = vt * Rand(0.45f, 0.7f);
            float decel = 18f + 9.81f * 0.5f * Mathf.Max(0f, Vector3.Dot(dir, upW));
            float len = Mathf.Clamp(v0 * v0 / (2f * decel), 0.025f, up ? 0.22f : 0.4f) * (up ? Plugin.SlashUpLen.Value : Plugin.SlashLen.Value) * Rand(0.7f, 1.2f);
            float w = Rand(0.006f, 0.013f) * Mathf.Clamp(l.Size / 0.02f, 0.6f, 1.6f) * Plugin.SlashWidth.Value;
            if (Plugin.SlashHead.Value) World.Stamp(l.P + n * 0.002f, n, dir, Mathf.Clamp(l.Size * 1.1f, 0.012f, 0.045f) * Mathf.Max(0.5f, Plugin.SlashWidth.Value), World.ImpactAngled);
            float dur = len / Mathf.Max(0.3f, v0) * 2f;
            float sinOff = Vector3.Cross(dir, upW).magnitude;
            float bendDeg = Mathf.Atan(9.81f * sinOff / decel) * Mathf.Rad2Deg * 1.6f * Plugin.SlashBend.Value * Rand(0.7f, 1.3f);
            var r = MakeSlash(l.P, n, dir, w, len, dur, 0f, bendDeg);
            if (r == null) return;
            Slashes++;
            if (up) { noRunAt = l.P; noRunFrame = Time.frameCount; }
            if (Random.value < (up ? Plugin.SlashUpSplit.Value : Plugin.SlashSplit.Value))
            {
                int k = Random.Range(1, 3);
                for (int i = 0; i < k; i++)
                {
                    float a = (i % 2 == 0 ? 1f : -1f) * Rand(7f, 22f);
                    MakeSlash(l.P, n, Quaternion.AngleAxis(a, n) * dir, w * Rand(0.45f, 0.8f), len * Rand(0.4f, 0.85f), dur, 0f, bendDeg * Rand(0.6f, 1.4f));
                }
            }
            if (Random.value < (up ? Plugin.SlashUpDrip.Value : Plugin.SlashDrip.Value))
            {
                Vector3 end = l.P + r.Down * r.Len + r.Side;
                startDelay = r.Dur * 0.8f;
                try { StartRun(end, n, 0.06f, 0f, default, up ? Rand(0.25f, 0.7f) * Plugin.SlashUpDripLen.Value : Rand(0.4f, 1.1f)); } finally { startDelay = 0f; }
            }
        }
        static Run MakeSlash(Vector3 p, Vector3 n, Vector3 dir, float w, float len, float dur, float delay, float bendDeg = 0f)
        {
            Vector3 axis = dir; float tan = Rand(-0.04f, 0.04f), k = 0.3f;
            Vector3 downW = Vector3.ProjectOnPlane(Vector3.down, n).normalized;
            Vector3 toDown = Vector3.ProjectOnPlane(downW, dir); toDown = Vector3.ProjectOnPlane(toDown, n);
            if (bendDeg > 0.5f && toDown.sqrMagnitude > 1e-4f)
            {
                float b = Mathf.Min(bendDeg, 75f) * Mathf.Deg2Rad;
                axis = (dir * Mathf.Cos(b) + toDown.normalized * Mathf.Sin(b)).normalized;
                Vector3 rb = Vector3.Cross(n, axis).normalized;
                float along = Vector3.Dot(dir, axis);
                if (along > 0.2f) { tan = Vector3.Dot(dir, rb) / along; k = Mathf.Max(0.01f, len * 0.45f); }
                else axis = dir;
            }
            forking = true; forceDirOn = true; forceDir = axis; forceDur = dur; forceBendOn = true; forceTan = tan; forceK = k; startDelay = delay;
            try { return StartRun(p, n, 0.06f, w / Mathf.Max(0.01f, Plugin.RunWidth.Value), default, 1f, 0.02f, len); }
            finally { forking = false; forceDirOn = false; forceBendOn = false; startDelay = 0f; }
        }
        static float BendAt(float s, float tan0, float k) => tan0 * k * (1f - Mathf.Exp(-Mathf.Max(0f, s) / k));

        static float RunPick()
        {
            if (!Plugin.ShortRuns.Value) return Rand(0.25f, 0.9f);
            float r = Random.value;
            return r < 0.45f ? Rand(0.025f, 0.08f) : r < 0.75f ? Rand(0.08f, 0.2f) : r < 0.93f ? Rand(0.2f, 0.45f) : Rand(0.45f, 0.9f);
        }
        internal static int ShortRunsMade, Forks;
        static float VaryRun(float pick)
        {
            float v = Plugin.RunVary.Value;
            if (Mathf.Abs(v - 1f) < 1e-3f) return pick;
            const float med = 0.1f;
            return Mathf.Clamp(med * Mathf.Pow(pick / med, v), 0.02f, 1.6f);
        }

        static void Branch(Vector3 at, Vector3 n, float size, float w, float tan, float k, float len, float delay)
        {
            forking = true; forceBendOn = true; forceTan = Mathf.Clamp(tan, -4f, 4f); forceK = k; startDelay = delay;
            try { if (StartRun(at, n, size, w / Mathf.Max(0.01f, Plugin.RunWidth.Value), default, 1f, 0.012f, len) != null) Forks++; }
            finally { forking = false; forceBendOn = false; startDelay = 0f; }
        }
        static Run StartRun(Vector3 p, Vector3 n, float size, float width = 0f, Vector3 momentum = default, float lenMul = 1f, float minLen = 0.05f, float wantLen = -1f)
        {
            Vector3 down = Vector3.ProjectOnPlane(forceDirOn ? forceDir : Vector3.down, n).normalized;
            if (down.sqrMagnitude < 0.5f) return null;
            Vector3 rightB = Vector3.Cross(n, down).normalized;
            if (runCentreOn && Plugin.CurvedRuns.Value && momentum.sqrMagnitude > 1e-6f && Plugin.CurveOutward != null && Plugin.CurveOutward.Value > 0f
                && Vector3.Dot(runCentreN, n) > 0.9f && Mathf.Abs(Vector3.Dot(p - runCentre, n)) < 0.1f)
            {
                Vector3 rad = Vector3.ProjectOnPlane(p - runCentre, n);
                float rl = rad.magnitude;
                if (rl > 0.015f && rl < 8f)
                {
                    Vector3 md = Vector3.ProjectOnPlane(momentum, n); float msp = md.magnitude;
                    if (msp > 1e-3f)
                    {
                        Vector3 dir = Vector3.Lerp(md / msp, rad / rl, Plugin.CurveOutward.Value);
                        if (dir.sqrMagnitude < 1e-4f) dir = rad / rl;
                        momentum = dir.normalized * msp;
                    }
                }
            }
            Bend(World.Streaks != null && Plugin.CurvedRuns.Value ? momentum : Vector3.zero, rightB, down, out float tan0, out float kb);
            if (width <= 0f && Crowded(p, n, down)) return null;
            recentRuns.Add((p, n, Time.time));
            if (recentRuns.Count > 200) recentRuns.RemoveAt(0);
            float want = wantLen > 0f ? wantLen : VaryRun(RunPick()) * Plugin.RunLength.Value * Mathf.Clamp(size / 0.06f, 0.5f, 1.6f) * lenMul;
            if (Plugin.ShortRuns.Value && wantLen <= 0f) { want = Mathf.Max(want, 0.025f); minLen = Mathf.Min(minLen, 0.02f); }
            if (wantLen <= 0f && !forceBendOn && tan0 != 0f && Plugin.CurveLen != null)
                want *= Plugin.CurveLen.Value * Mathf.Max(0.2f, 1f + (Random.value < 0.5f ? Rand(-0.8f, 0f) : Rand(0f, 1f)) * Plugin.CurveLenVary.Value);
            float ok = 0f;
            bool wallEnded = false;
            bool floor = false;
            RaycastHit fh = default;
            Stream_ st = null; int endKind = EDry; RaycastHit endHit = default; Vector3 endTo = default; Stream_ endOther = null;
            if (wantLen <= 0f && !forceDirOn && !forking && FlowOn && World.Streaks != null)
            {
                want *= Plugin.FlowFar.Value; st = new Stream_ { Left = want };
                ok = March(p, n, down, want, want < 0.09f ? 0.01f : 0.03f, tan0, kb, st, out endKind, out endHit, out endTo, out endOther);
                minLen = Mathf.Min(minLen, 0.012f);
            }
            float step = want < 0.09f ? 0.01f : 0.03f;
            for (float s = step; st == null && s <= want + 1e-4f; s += step)
            {
                Raycasts++;
                bool on = Physics.Raycast(p + down * s + rightB * BendAt(s, tan0, kb) + n * 0.05f, -n, out var wh, 0.1f, mask, QueryTriggerInteraction.Ignore);
                if (on && (Vector3.Dot(wh.normal, n) < 0.96f || Mathf.Abs(wh.distance - 0.05f) > 0.012f)) break;
                if (!on && forceDirOn) break;
                if (!on)
                {
                    Raycasts++;
                    if (Physics.Raycast(p + down * ok + rightB * BendAt(ok, tan0, kb) + n * 0.025f, Vector3.down, out fh, 0.12f, mask, QueryTriggerInteraction.Ignore) && fh.normal.y > 0.6f)
                    { floor = true; ok += Mathf.Max(0f, fh.distance - 0.01f); }
                    else wallEnded = true;
                    break;
                }
                ok = s;
            }
            if (ok < minLen || ok <= 0f) return null;
            if (ok < 0.08f) ShortRunsMade++;
            int id = World.NewId();
            var r = new Run
            {
                P = p, N = n, Down = down, Len = ok,
                W = (width > 0f ? width : Rand(0.0035f, 0.008f) * Mathf.Clamp(size / 0.05f, 0.7f, 1.5f)) * Plugin.RunWidth.Value,
                Start = Time.time + startDelay, Dur = forceDirOn ? Mathf.Max(0.02f, forceDur) : ok / (Rand(0.18f, 0.45f) * RunRush * Plugin.FlowSpeed.Value * (Mathf.Abs(n.y) < 0.7f ? Plugin.WallRunSpeed.Value : 1f)),
                DripAtEnd = wallEnded, Id = id, Tile = World.RandomTile(World.Runs),
            };
            if (st != null)
            {
                st.Left = Mathf.Max(0f, want - ok); st.W = Mathf.Max(0.003f, r.W * 0.55f); st.Pieces = 1;
                if (endKind != EDry) { r.Flow = st; r.EndKind = endKind; r.EndHit = endHit; r.EndTo = endTo; r.EndOther = endOther; }
                AddLine(p, n, down, ok, r.Start, r.Start + r.Dur, st);
            }
            if (floor) { r.FloorEnd = true; r.FloorP = fh.point; r.FloorN = fh.normal; }
            if (World.Streaks != null)
            {
                r.Shader = true;
                r.Slots[0] = World.Alloc(World.Streaks, id);
                r.Segs = 1;
                r.Side = rightB * BendAt(r.Len, tan0, kb);
                World.PutStreak(r.Slots[0], p, n, down, r.W, r.Len, r.Start, r.Dur, wallEnded, tan0, kb, r.Flow != null);
            }
            runs.Add(r);
            RunsMade++;
            UpdateRun(r, Time.time);
            if (!forking && ok > 0.07f && Plugin.RunFork != null && Plugin.RunFork.Value > 0f)
            {
                int most = Mathf.Max(1, Mathf.RoundToInt(Plugin.ForkMax.Value));
                for (int f = 0; f < most; f++)
                {
                    if (Random.value >= Plugin.RunFork.Value) { if (f == 0) break; continue; }
                    float where = Mathf.Clamp(Plugin.ForkAt.Value + Rand(-0.5f, 0.5f) * Plugin.ForkAtVary.Value, 0.05f, 0.95f);
                    float sAt = ok * where;
                    float slope = tan0 * Mathf.Exp(-sAt / Mathf.Max(kb, 1e-3f));
                    float side = Random.value < 0.5f ? -1f : 1f;
                    float ang = Plugin.ForkAngle.Value * (1f + Rand(-0.6f, 0.6f) * Plugin.ForkAngleVary.Value);
                    float len = (ok - sAt) * Plugin.ForkLen.Value * (1f + Rand(-0.7f, 0.7f) * Plugin.ForkLenVary.Value);
                    if (len < 0.012f) continue;
                    Branch(p + down * sAt + rightB * BendAt(sAt, tan0, kb), n, size, r.W * Plugin.ForkWidth.Value * Rand(0.85f, 1.15f), slope + side * Mathf.Max(0.05f, ang), Rand(0.015f, 0.06f), len, r.Dur * sAt / ok);
                }
            }
            if (!forking && Plugin.SplitContact != null && Plugin.SplitContact.Value > 0f && ok > 0.05f && Random.value < Plugin.SplitContact.Value)
            {
                int strands = Mathf.Clamp(Mathf.RoundToInt(Rand(2f, Mathf.Max(2f, Plugin.SplitStrands.Value))), 2, 6) - 1;
                for (int i = 0; i < strands; i++)
                {
                    float side = (i % 2 == 0 ? 1f : -1f) * (1 + i / 2);
                    float ang = tan0 + side * Plugin.SplitSpread.Value * Rand(0.5f, 1.2f) / Mathf.Max(1f, strands * 0.6f);
                    float len = ok * Plugin.SplitLen.Value * (1f + Rand(-0.7f, 0.7f) * Plugin.SplitLenVary.Value);
                    if (len < 0.012f) continue;
                    Branch(p, n, size, r.W * Rand(0.55f, 0.9f), ang, Rand(0.02f, 0.08f), len, 0f);
                }
            }
            return r;
        }

        static bool UpdateRun(Run r, float now)
        {
            if (r.Shader)
            {
                if (!World.Owns(World.Streaks, r.Slots[0], r.Id)) return false;
                if (now < r.Start + r.Dur) return true;
                if (r.Flow != null) { Next(new Piece { P = r.P + r.Side, N = r.N, Down = r.Down, Len = r.Len, Kind = r.EndKind, Hit = r.EndHit, To = r.EndTo, S = r.Flow, Other = r.EndOther }); return false; }
                if (r.DripAtEnd) StartDrip(r.P + r.Down * r.Len + r.Side + r.N * 0.006f, Rand(0.008f, 0.014f), r.DripCount > 0 ? r.DripCount : Random.Range(2, 5), 0.2f);
                if (r.FloorEnd) Pool(r.FloorP + r.N * Mathf.Max(0.012f, r.W), r.FloorN, Mathf.Clamp(r.W * Rand(2f, 3.5f), 0.02f, 0.07f), false, null);
                return false;
            }
            for (int i = 0; i < r.Segs; i++) if (!World.Owns(World.Runs, r.Slots[i], r.Id)) return false;
            float f = Mathf.Clamp01((now - r.Start) / r.Dur);
            f = 1f - (1f - f) * (1f - f);
            float len = Mathf.Max(r.W * 2f, r.Len * f);
            Vector3 right = Vector3.Cross(r.N, r.Down).normalized;
            int segs = Mathf.Clamp(Mathf.CeilToInt(len / (r.W * 14f)), 1, r.Slots.Length);
            while (r.Segs < segs) r.Slots[r.Segs++] = World.Alloc(World.Runs, r.Id);
            float seg = len / segs;
            for (int i = 0; i < segs; i++)
            {
                Vector3 c = r.P + r.Down * (seg * (i + 0.5f));
                World.Put(World.Runs, r.Slots[i], c, r.N, right, r.Down, r.W, seg * 0.5f + r.W * 0.6f, 0.03f, r.Tile);
            }
            if (f >= 1f)
            {
                Vector3 end = r.P + r.Down * r.Len;
                if (r.DripAtEnd)
                {
                    StartDrip(end + r.N * 0.006f, Rand(0.012f, 0.02f), Random.Range(2, 5), 0.2f);
                }
                else World.PutRound(World.Drops, World.Alloc(World.Drops, World.NewId()), end, r.N, r.W * 1.5f, 0.03f, World.RandomTile(World.Drops), 0f);
                return false;
            }
            return true;
        }

        static Vector3 camNow;
        static readonly System.Diagnostics.Stopwatch sprayWatch = new System.Diagnostics.Stopwatch();
        internal static int Spread;
        static bool LightFarAt(Vector3 p) => Plugin.LightMode.Value && (p - camNow).sqrMagnitude > Plugin.LightFar.Value * Plugin.LightFar.Value && !TestRoom.In(p);

        static readonly string[] gNames = { "bursts", "flights", "curtains", "landings: stains", "landings: drops", "landings: spatter", "landings: streams", "edge checks", "drips", "runs", "pools", "ray batch" };
        static readonly long[] gSum = new long[12];
        static bool gBroken; static float gNext = -1f;
        static long GNow() { if (gBroken) return 0; try { return System.GC.GetAllocatedBytesForCurrentThread(); } catch (System.Exception e) { gBroken = true; Plugin.Log.LogInfo("[BloodFlow] spray garbage meter not available here: " + e.GetType().Name); return 0; } }
        static long gAt;
        static void G(int part) { long n = GNow(); if (n == 0) return; if (part >= 0 && gAt != 0 && n > gAt) gSum[part] += n - gAt; gAt = n; }
        static void GReport()
        {
            float t = Time.realtimeSinceStartup;
            if (gNext < 0f) { gNext = t + 30f; return; }
            if (t < gNext) return;
            gNext = t + 30f;
            long all = 0; foreach (var x in gSum) all += x;
            if (all <= 0) return;
            var sb = new System.Text.StringBuilder("[BloodFlow] spray garbage last 30 s (main thread only): ").Append((all / 1048576.0).ToString("0.00")).Append(" MB");
            for (int i = 0; i < gSum.Length; i++) if (gSum[i] >= 1024) sb.Append(", ").Append(gNames[i]).Append(' ').Append((gSum[i] / 1024.0).ToString("0")).Append(" KB");
            Plugin.Log.LogInfo(sb.ToString());
            System.Array.Clear(gSum, 0, gSum.Length);
        }

        internal static void Tick(Vector3 cam)
        {
            GReport(); G(-1);
            if (flyPending && Fast.FrameCount - flySent >= 3) Late();
            camNow = cam;
            bool light = Plugin.LightMode.Value;
            float now = Time.time, max2 = Plugin.MaxDistance.Value * Plugin.MaxDistance.Value;
            for (int i = 0, nb = FrameShare.Busy ? 1 : 2; i < nb && bursts.Count > 0; i++)
            {
                var b = bursts.Dequeue();
                if (ScopeReach.Allowed(b.o, cam, max2)) { burstHead = b.head; var hb0 = HitBody; int hn0 = HitNo; HitBody = b.hb; HitNo = b.hn; try { CalMods.Enter(b.cal); Same(1, b.d); DoBurst(b.o, b.d, b.e, b.c, b.ign); } finally { burstHead = false; HitBody = hb0; HitNo = hn0; CalMods.Done(); } }
            }
            TickKillWait();
            G(0);
            double half = FrameShare.Of(Plugin.SprayFrameMs.Value) * 0.5; int least = FrameShare.BusyForBlood ? 6 : 20;
            bool timed = half > 0.0;
            sprayWatch.Restart();
            int flown = 0;
            for (int i = 0, nf = light ? 70 : 200; i < nf && flights.Count > 0; i++)
            {
                if (timed && i >= least && sprayWatch.Elapsed.TotalMilliseconds > half) { Spread++; break; }
                var fl = flights.Dequeue();
                try { CalMods.Enter(CalNameOf(fl.Burst)); Same(2, fl.V); Fly(fl); } catch { CalMods.Done(); throw; }
                flown++;
            }
            CalMods.Done();
            G(1);
            if (curtainsDue.Count > 0) TickCurtains(now);
            FlowTick(now);
            if (flights.Count > 3000) flights.Clear();
            G(2);
            int done = 0;
            sprayWatch.Restart();
            for (int i = landings.Count - 1, nl = light ? 150 : 300; i >= 0 && done < nl; i--)
            {
                var l = landings[i];
                if (now < l.At) continue;
                if (timed && done >= least && sprayWatch.Elapsed.TotalMilliseconds > half) { Spread++; break; }
                landings.RemoveAt(i);
                done++;
                if (ScopeReach.Allowed(l.P, cam, max2)) try { CalMods.Enter(CalNameOf(l.Burst)); Same(3, l.Dir * l.Speed); Land(l); } catch { CalMods.Done(); throw; }
                G(3 + Mathf.Clamp(l.Kind, 0, 3));
            }
            CalMods.Done();
            if (landings.Count > 3000) landings.RemoveRange(0, landings.Count - 3000);
            G(3);
            for (int i = 0; i < 2 && edgeChecks.Count > 0; i++) { var ec = edgeChecks.Dequeue(); if (ScopeReach.Allowed(ec.p, cam, max2)) EdgeCheck(ec.p, ec.n, ec.r); }
            G(7);
            TickDrips(now);
            G(8);
            if (now >= nextRuns)
            {
                nextRuns = now + 0.04f;
                for (int i = runs.Count - 1; i >= 0; i--) if (!UpdateRun(runs[i], now)) runs.RemoveAt(i);
            }
            G(9);
            if (now >= nextPools)
            {
                nextPools = now + 0.07f;
                for (int i = pools.Count - 1; i >= 0; i--) if (!UpdatePool(pools[i], now)) pools.RemoveAt(i);
            }
            G(10);
            FlySend();
            G(11);
        }

        internal static string Summary() => $"sprays {Bursts}, edge drips {DripsStarted} ({EdgesFound} edges, side runs at {EdgeRuns}, edge curtains {Curtains}, {drippers.Count} dripping), stains {Stains}, spatters {Spatters}, drops {Drops}, runs {RunsMade} ({ShortRunsMade} short, {Forks} forks, {Slashes} slashes, {runs.Count} running), leftover stains {World.LeftoversMade}, blood left out on soaked spots {World.CrowdSkipped} (combined into older layers {World.CrowdCombined}, slots given back {World.GivenBack}, small drops instead {World.SmallDropsLeft}) so far, smears {Smears}, pool arms {Fingers} (stopped uphill {ArmsStoppedUphill}), slopes measured {SlopesMeasured} (corrected {SlopesCorrected}), pools growing {pools.Count}, raycasts {Raycasts}, head fountains {Fountains}, head sprays {HeadSprays}, splash satellites {Satellites}, big floor splats {BigSplats} (under hits {UnderDrops}, open floor behind {OpenSplats}, head straight drops {BigDrops}, hit a wall first {WallBlobs}), lower wall sprays {LowerSprays}, head hit floor {HeadFloors}, strands {StrandsMade}, splash pools {SplashPoolsMade} (drops taken in {Absorbed}), spread to next frame {Spread}, drops traced in batches {FlightsBatched} ({BatchesSent} batches, {BatchRays} rays){(flyBroken ? " BATCH OFF (error)" : "")}, held for the killing blow {KillWaits}";
    }
}
