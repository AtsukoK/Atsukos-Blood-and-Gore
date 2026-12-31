using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static partial class Spray
    {
        internal static bool FlowOn => Plugin.NewFlow != null && Plugin.NewFlow.Value && World.Rills != null;
        internal static bool SpillOn => Plugin.NewSpill != null && Plugin.NewSpill.Value && World.Rills != null;
        internal static int RillsMade, SpillsMade, FlowJoins, FlowPools;
        internal static double FlowMs, FlowMsMax;

        const int EDry = 0, EFloor = 1, EObstacle = 2, ETurn = 3, EAir = 4, EJoin = 5, ELip = 6;
        sealed class Stream_ { public float Left, W; public int Pieces; public float Time; }
        sealed class Piece { public Vector3 P, N, Down; public float Len, End; public int Kind; public RaycastHit Hit; public Vector3 To; public Stream_ S, Other; }
        static readonly List<Piece> pieces = new List<Piece>();
        struct Line { public Vector3 P, N, Down; public float Len, Start, End; public Stream_ S; }
        static readonly List<Line> lines = new List<Line>();
        static int lineNext;

        static float March(Vector3 p, Vector3 n, Vector3 down, float want, float step, float tan0, float kb, Stream_ me, out int kind, out RaycastHit hit, out Vector3 to, out Stream_ other)
        {
            kind = EDry; hit = default; to = default; other = null;
            Vector3 right = Vector3.Cross(n, down).normalized;
            float cap = want, ok = 0f;
            Raycasts++;
            if (Physics.Raycast(p + n * 0.012f, down, out var ob, want + 0.01f, mask, QueryTriggerInteraction.Ignore)) { cap = Mathf.Max(0f, ob.distance - 0.002f); kind = EObstacle; hit = ob; }
            float near = Plugin.FlowJoin.Value * 0.01f, joinAt = float.MaxValue;
            if (near > 0f && Mathf.Abs(n.y) < 0.7f)
            {
                float now = Time.time;
                for (int i = 0; i < lines.Count; i++)
                {
                    var l = lines[i];
                    if (l.S == me || now > l.End + 45f || Vector3.Dot(l.N, n) < 0.97f || Vector3.Dot(l.Down, down) < 0.97f) continue;
                    Vector3 d = l.P - p; float side = Vector3.Dot(d, right);
                    if (Mathf.Abs(side) > near || Mathf.Abs(side) < 0.002f || Mathf.Abs(Vector3.Dot(d, n)) > 0.015f) continue;
                    float top = Vector3.Dot(d, down), leave = Mathf.Max(0.02f, top + 0.02f), meet = leave + Mathf.Abs(side) * 2.2f + 0.004f;
                    if (meet > cap || meet > top + l.Len - 0.01f || leave >= joinAt) continue;
                    joinAt = leave; to = l.P + l.Down * (meet - top); other = l.S;
                }
                if (other != null) { cap = joinAt; kind = EJoin; }
            }
            for (float s = Mathf.Min(step, cap); ; s = Mathf.Min(s + step, cap))
            {
                if (cap <= 0f) break;
                Raycasts++;
                bool on = Physics.Raycast(p + down * s + right * BendAt(s, tan0, kb) + n * 0.05f, -n, out var wh, 0.1f, mask, QueryTriggerInteraction.Ignore);
                if (on && Vector3.Dot(wh.normal, n) < 0.96f) { kind = ETurn; hit = wh; break; }
                if (!on || Mathf.Abs(wh.distance - 0.05f) > 0.012f)
                {
                    float lo = ok, hi = s;
                    for (int k = 0; k < 3; k++)
                    {
                        float m = (lo + hi) * 0.5f; Raycasts++;
                        if (Physics.Raycast(p + down * m + right * BendAt(m, tan0, kb) + n * 0.05f, -n, out var wm, 0.1f, mask, QueryTriggerInteraction.Ignore) && Mathf.Abs(wm.distance - 0.05f) <= 0.012f) lo = m; else hi = m;
                    }
                    ok = lo; kind = EAir; break;
                }
                ok = s;
                if (s >= cap - 1e-4f) break;
            }
            if (kind == EObstacle && ok < cap - 1e-3f) kind = EDry;
            return ok;
        }

        static void AddLine(Vector3 p, Vector3 n, Vector3 down, float len, float start, float end, Stream_ s)
        {
            if (Mathf.Abs(n.y) >= 0.7f) return;
            var l = new Line { P = p, N = n, Down = down, Len = len, Start = start, End = end, S = s };
            if (lines.Count < 160) lines.Add(l); else { lines[lineNext] = l; lineNext = (lineNext + 1) % 160; }
        }

        static float FlowTime(float len, Vector3 n) => len / Mathf.Max(0.004f, Rand(0.2f, 0.36f) * RunRush * Plugin.FlowSpeed.Value * Mathf.Max(0.02f, Plugin.WallRunSpeed.Value) * (n.y > 0.7f ? 0.35f : 1f));

        static void Flow_(Stream_ s, Vector3 p, Vector3 n, Vector3 down)
        {
            if (s.Left < 0.012f || s.Pieces >= 14 || pieces.Count > 260) return;
            float len = March(p, n, down, s.Left, s.Left < 0.12f ? 0.012f : 0.03f, 0f, 1f, s, out int kind, out var hit, out var to, out var other);
            if (len < 0.006f && kind == EDry) return;
            PutPiece(s, p, n, down, len, kind, hit, to, other);
        }
        static void PutPiece(Stream_ s, Vector3 p, Vector3 n, Vector3 down, float len, int kind, RaycastHit hit, Vector3 to, Stream_ other)
        {
            float t0 = Time.time, dur = FlowTime(len, n), wa = s.W, wb = s.W * Mathf.Lerp(1f, 0.72f, Mathf.Clamp01(len / Mathf.Max(0.05f, s.Left)));
            if (len > 0.004f) { World.PutRill(p, n, down, len, wa, wb, t0, dur, kind == EDry); RillsMade++; AddLine(p, n, down, len, t0, t0 + dur, s); }
            s.W = wb; s.Left -= len; s.Pieces++;
            if (kind != EDry) pieces.Add(new Piece { P = p, N = n, Down = down, Len = len, End = t0 + dur, Kind = kind, Hit = hit, To = to, S = s, Other = other });
        }

        static void Next(Piece c)
        {
            var s = c.S; Vector3 end = c.P + c.Down * c.Len;
            switch (c.Kind)
            {
                case EJoin:
                    {
                        Vector3 d = Vector3.ProjectOnPlane(c.To - end, c.N); float l = d.magnitude;
                        if (l > 0.002f) World.PutRill(end, c.N, d / l, l, s.W, s.W * 0.9f, Time.time, FlowTime(l, c.N), false);
                        if (c.Other != null) { c.Other.Left += s.Left * 0.6f; c.Other.W = Mathf.Min(Mathf.Sqrt(c.Other.W * c.Other.W + s.W * s.W * 0.6f), 0.012f * Plugin.RunWidth.Value); }
                        FlowJoins++; break;
                    }
                case EAir:
                    Raycasts++;
                    if (s.Left > 0.03f && Mathf.Abs(c.N.y) < 0.5f && Physics.Raycast(end + c.Down * 0.014f + c.N * 0.01f, -c.N, out var back, 0.065f, mask, QueryTriggerInteraction.Ignore) && Vector3.Dot(back.normal, c.N) > 0.9f)
                    {
                        if (Random.value < 0.3f) StartDrip(end + c.N * 0.004f, Rand(0.008f, 0.014f), Random.Range(1, 3), 0.1f);
                        s.Left -= back.distance; Flow_(s, back.point - c.Down * 0.012f, back.normal, Vector3.ProjectOnPlane(Vector3.down, back.normal).normalized); break;
                    }
                    if (s.Left > 0.01f) StartDrip(end + c.N * 0.004f, Rand(0.008f, 0.014f), Mathf.Clamp(Mathf.RoundToInt(s.Left * 14f), 2, 14), 0.1f);
                    break;
                case ETurn:
                    {
                        Vector3 n = c.Hit.normal, down = Vector3.ProjectOnPlane(Vector3.down, n);
                        if (down.sqrMagnitude < 0.004f) { Feed(c.Hit.point, n, PuddleOf(s)); break; }
                        Flow_(s, c.Hit.point, n, down.normalized); break;
                    }
                case ELip:
                    {
                        if (Face(end + c.Down * 0.006f, c.Down, out var h))
                        {
                            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, h.normal).normalized;
                            Flow_(s, new Vector3(h.point.x, end.y, h.point.z), h.normal, down);
                        }
                        else StartDrip(end + c.Down * 0.006f, Rand(0.008f, 0.014f), Mathf.Clamp(Mathf.RoundToInt(s.Left * 14f), 2, 14), 0.1f);
                        break;
                    }
                case EObstacle:
                    {
                        Vector3 n = c.Hit.normal, q = c.Hit.point;
                        if (n.y < 0.75f)
                        {
                            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, n);
                            if (down.sqrMagnitude > 0.05f && n.y > -0.05f) Flow_(s, q, n, down.normalized);
                            break;
                        }
                        Vector3 o = Vector3.ProjectOnPlane(c.N, n).normalized; float edge = -1f, lo = 0f;
                        for (float d = 0.02f; d < 0.4f; d += 0.03f)
                        {
                            Raycasts++;
                            if (Physics.Raycast(q + o * d + n * 0.03f, -n, 0.05f, mask, QueryTriggerInteraction.Ignore)) { lo = d; continue; }
                            float hi = d;
                            for (int k = 0; k < 4; k++) { float m = (lo + hi) * 0.5f; Raycasts++; if (Physics.Raycast(q + o * m + n * 0.03f, -n, 0.05f, mask, QueryTriggerInteraction.Ignore)) lo = m; else hi = m; }
                            edge = lo; break;
                        }
                        if (edge < 0f || edge > LedgeMost || edge * 3f > s.Left) { Feed(q + o * 0.008f, n, PuddleOf(s)); break; }
                        float r = Mathf.Min(edge * 0.5f, s.W * Rand(1.6f, 2.6f));
                        Feed(q + o * Mathf.Min(r * 0.5f, edge * 0.4f), n, r); s.Left -= edge * 2f;
                        PutPiece(s, q, n, o, edge, ELip, default, default, null); break;
                    }
            }
        }
        const float LedgeMost = 0.10f;
        static float PuddleOf(Stream_ s) => Mathf.Clamp(s.W * Rand(2f, 3.2f) + s.Left * 0.03f, 0.015f, 0.09f);

        sealed class Fed { public PoolItem P; public float Want; }
        static readonly List<Fed> feds = new List<Fed>();
        static void Feed(Vector3 p, Vector3 n, float r)
        {
            Fed best = null; float bd = 1e9f;
            foreach (var f in feds)
            {
                if (Mathf.Abs(f.P.C.y - p.y) > 0.03f || !World.Owns(World.Puddles, f.P.Slot, f.P.Id)) continue;
                float d = (f.P.C - p).magnitude - f.Want; if (d < r + 0.015f && d < bd) { bd = d; best = f; }
            }
            if (best != null) { best.Want = Mathf.Min(0.3f, Mathf.Sqrt(best.Want * best.Want + r * r)); return; }
            var pl = Pool(p, n, r, false, null); if (pl == null || !pl.Shader) return;
            pl.C = p; pl.Ref = Mathf.Max(r, 0.05f); pl.Tau = Mathf.Min(pl.Tau, 2f); WritePool(pl, 1e9f);
            feds.Add(new Fed { P = pl, Want = r }); FlowPools++; if (feds.Count > 80) feds.RemoveAt(0);
        }

        sealed class Spill
        {
            public PoolItem P, Below;
            public Vector3 Out, T, Lip;
            public Vector3 N, Down;
            public float D, X0, X1, H, R, A, B, C, QMin, XMin, V, Seed, GroundY, OpenAt, NextDrip;
            public bool Air, HasGround, Opened, Fed, Poured; public int Slot = -1, Id, Gen, DripsLeft;
            public Vector3 GroundN; public List<Spot> Spots;
            public float Q(float x) => Mathf.Max((A * x + B) * x + C, 0.01f);
        }
        sealed class Spot { public float X, From, At; public bool Laid; }
        static float ReachedAt(Spill e, float q) => e.P.Start - e.P.Tau * Mathf.Log(1f - Mathf.Clamp(q * 1.12f, 0.01f, 0.97f));
        static float Lay(Spill e, float x, float w, float now)
        {
            float dur = e.H / Mathf.Max(0.01f, e.V);
            if (e.H > 0.004f) { World.PutRill(e.Lip + e.T * x, e.N, e.Down, e.H, w * 1.25f, w, now, dur, false); RillsMade++; }
            return now + dur;
        }
        static readonly List<Spill> spills = new List<Spill>();
        static readonly Queue<(PoolItem p, int gen)> spillScans = new Queue<(PoolItem, int)>();
        static float nextFlow;

        static bool Top(Vector3 q, Vector3 n) { Raycasts++; return Physics.Raycast(q + n * 0.03f, -n, 0.06f, mask, QueryTriggerInteraction.Ignore); }

        static bool Side(Vector3 o, Vector3 outDir, out RaycastHit h, out float low)
        {
            low = 0f; if (Face(o, outDir, out h)) return true;
            RaycastHit slant = default; bool any = false; float above = 0.012f;
            foreach (float dy in SideAt)
            {
                Raycasts++; float back = 0.04f + dy * 2.6f;
                if (!Physics.Raycast(o + outDir * back - Vector3.up * dy, -outDir, out var w, back + 0.14f, mask, QueryTriggerInteraction.Ignore) || Vector3.Dot(w.normal, outDir) < 0.3f || w.normal.y < -0.5f) continue;
                if (w.normal.y < 0.5f)
                {
                    float lo = above, hi = dy;
                    for (int k = 0; k < 4; k++)
                    {
                        float m = (lo + hi) * 0.5f; Raycasts++;
                        if (Physics.Raycast(o + outDir * back - Vector3.up * m, -outDir, out var v, back + 0.14f, mask, QueryTriggerInteraction.Ignore) && Vector3.Dot(v.normal, w.normal) > 0.97f) hi = m; else lo = m;
                    }
                    h = w; low = hi; return true;
                }
                if (!any && w.normal.y < 0.88f) { any = true; slant = w; }
                above = dy;
            }
            if (!any) return false;
            h = slant; return true;
        }
        static readonly float[] SideAt = { 0.012f, 0.03f, 0.05f, 0.075f, 0.1f };

        static void ScanEdges(PoolItem p, int gen)
        {
            if (p.N.y < 0.8f || !World.Owns(World.Puddles, p.Slot, p.Id)) return;
            World.Axes(p.N, p.Angle, out var ex, out var ey);
            float R = p.MaxR * Plugin.AllSize.Value, Ry = R * p.Aspect; const float ahead = 1.2f;
            int before = spills.Count; float turn = Rand(0f, 30f);
            for (int i = 0; i < 12; i++)
            {
                Vector3 d = Quaternion.AngleAxis(turn + i * 30f, p.N) * ex;
                float dx = Vector3.Dot(d, ex) / R, dy = Vector3.Dot(d, ey) / Ry, reach = ahead / Mathf.Sqrt(dx * dx + dy * dy);
                Raycasts++;
                if (Physics.Raycast(p.C + p.N * 0.03f, d, out var wall, reach, mask, QueryTriggerInteraction.Ignore)) reach = wall.distance - 0.01f;
                float step = Mathf.Max(0.04f, reach / 8f), lo = 0f, hi = -1f;
                for (float s = step; s <= reach + 1e-4f; s += step) if (Top(p.C + d * s, p.N)) lo = s; else { hi = s; break; }
                if (hi < 0f) continue;
                for (int k = 0; k < 4; k++) { float m = (lo + hi) * 0.5f; if (Top(p.C + d * m, p.N)) lo = m; else hi = m; }
                Vector3 rim = p.C + d * (lo + 0.006f), od = Vector3.ProjectOnPlane(d, Vector3.up).normalized;
                if (!Side(rim, od, out var h, out float low)) { EdgesMissed++; continue; }
                Vector3 o = Vector3.ProjectOnPlane(h.normal, Vector3.up).normalized;
                if (h.normal.y >= 0.5f) { low = 0f; h.point = rim; }
                float D = Vector3.Dot(h.point - p.C, o);
                if (D < 0.01f) continue;
                bool same = false; for (int k = before; k < spills.Count; k++) if (Vector3.Dot(spills[k].Out, o) > 0.95f && Mathf.Abs(spills[k].D - D) < 0.04f) { same = true; break; }
                if (!same) AddSpill(p, gen, h, o, Mathf.Max(D, 0.02f), low, rim.y, R, Ry, ex, ey, ahead);
            }
            if (spills.Count > before) { p.Shallow = true; WritePool(p, p.Frozen ? Time.time : 1e9f); }
        }

        internal static int EdgesMissed, EdgesSlanted;
        static void AddSpill(PoolItem p, int gen, RaycastHit h, Vector3 o, float D, float low, float rimY, float R, float Ry, Vector3 ex, Vector3 ey, float ahead)
        {
            if (spills.Count > 120) return;
            Vector3 t = Vector3.Cross(o, Vector3.down).normalized;
            var e = new Spill { P = p, Gen = gen, Out = o, T = t, D = D, R = R, Lip = p.C + o * D, Seed = Rand(1f, 60f), V = Rand(0.10f, 0.16f) * Plugin.SpillSpeed.Value * Plugin.FlowSpeed.Value };
            bool slant = h.normal.y >= 0.5f; if (slant || low > 0.012f) EdgesSlanted++;
            e.N = h.normal.y > 0.12f || h.normal.y < -0.12f ? h.normal : o; e.Down = Vector3.Cross(t, e.N).normalized; if (e.Down.y > 0f) e.Down = -e.Down;
            e.Lip.y = rimY - low;
            float ox = Vector3.Dot(o, ex) / R, oy = Vector3.Dot(o, ey) / Ry, tx = Vector3.Dot(t, ex) / R, ty = Vector3.Dot(t, ey) / Ry;
            e.A = tx * tx + ty * ty; e.B = 2f * D * (ox * tx + oy * ty); e.C = D * D * (ox * ox + oy * oy);
            float x0 = Vector3.Dot(h.point - p.C, t); e.X0 = e.X1 = x0;
            for (int side = -1; side <= 1; side += 2)
                for (float x = x0 + side * 0.06f; Mathf.Abs(x - x0) < 2.5f && e.Q(x) < ahead * ahead; x += side * 0.06f)
                {
                    Vector3 q = p.C + o * D + t * x;
                    bool goes;
                    if (slant || low > 0f) { Raycasts++; q.y = e.Lip.y; goes = Physics.Raycast(q + e.Down * 0.02f + e.N * 0.03f, -e.N, out var g2, 0.05f, mask, QueryTriggerInteraction.Ignore) && Vector3.Dot(g2.normal, e.N) > 0.95f && Mathf.Abs(g2.distance - 0.03f) < 0.014f; }
                    else goes = Top(q - o * 0.015f, p.N) && Face(q + o * 0.006f, o, out var f) && Vector3.Dot(f.normal, o) >= 0.96f && Mathf.Abs(Vector3.Dot(f.point - p.C, o) - D) <= 0.012f;
                    if (!goes) { float half = x - side * 0.03f; if (side < 0) e.X0 = half; else e.X1 = half; break; }
                    if (side < 0) e.X0 = x; else e.X1 = x;
                }
            if (e.X1 - e.X0 < 0.02f) { e.X0 -= 0.015f; e.X1 += 0.015f; }
            e.XMin = Mathf.Clamp(-e.B / (2f * Mathf.Max(e.A, 1e-5f)), e.X0, e.X1); e.QMin = e.Q(e.XMin);
            Vector3 top = e.Lip + t * e.XMin;
            if (slant || low > 0f || e.N != o) { if (Slanted(e, top)) { e.Id = World.NewId(); p.MinDrop = p.MinDrop > 0f ? Mathf.Min(p.MinDrop, low + 0.05f) : low + 0.05f; spills.Add(e); } return; }
            Raycasts++;
            e.HasGround = Physics.Raycast(top + o * 0.012f + Vector3.up * 0.005f, Vector3.down, out var g, 3f, mask, QueryTriggerInteraction.Ignore) && g.normal.y > 0.5f;
            float drop = e.HasGround ? top.y - g.point.y : 3f; e.GroundY = e.HasGround ? g.point.y : top.y - 3f; e.GroundN = e.HasGround ? g.normal : Vector3.up;
            if (drop < 0.02f) return;
            bool On(float y) { Raycasts++; return Physics.Raycast(top + o * 0.04f + Vector3.down * y, -o, out var w, 0.06f, mask, QueryTriggerInteraction.Ignore) && Mathf.Abs(w.distance - 0.04f) < 0.014f; }
            float most = Mathf.Min(drop - 0.004f, 2.4f), okY = 0.012f; bool all = true;
            for (float y = 0.03f; y < most; y += 0.04f) if (On(y)) okY = y; else { all = false; float a = okY, b = y; for (int k = 0; k < 3; k++) { float m = (a + b) * 0.5f; if (On(m)) a = m; else b = m; } okY = a; break; }
            e.Air = !all; e.H = all ? most + 0.004f : okY; e.Id = World.NewId();
            p.MinDrop = p.MinDrop > 0f ? Mathf.Min(p.MinDrop, drop) : drop;
            spills.Add(e);
        }
        static bool Slanted(Spill e, Vector3 top)
        {
            bool On(float s) { Raycasts++; return Physics.Raycast(top + e.Down * s + e.N * 0.03f, -e.N, out var w, 0.06f, mask, QueryTriggerInteraction.Ignore) && Mathf.Abs(w.distance - 0.03f) < 0.014f && Vector3.Dot(w.normal, e.N) > 0.9f; }
            float ok = -1f; const float most = 2.4f;
            for (float s = 0.02f; s < most; s += 0.03f)
            {
                if (On(s)) { ok = s; continue; }
                if (ok < 0f) return false;
                float a = ok, b = s; for (int k = 0; k < 4; k++) { float m = (a + b) * 0.5f; if (On(m)) a = m; else b = m; }
                ok = a; break;
            }
            if (ok < 0.02f) return false;
            Vector3 end = top + e.Down * ok; Raycasts++;
            e.HasGround = Physics.Raycast(end + e.Out * 0.02f + Vector3.up * 0.02f, Vector3.down, out var g, 3f, mask, QueryTriggerInteraction.Ignore) && g.normal.y > 0.5f;
            e.GroundY = e.HasGround ? g.point.y : end.y - 3f; e.GroundN = e.HasGround ? g.normal : Vector3.up;
            e.Air = !e.HasGround || end.y - g.point.y > 0.035f; e.H = e.Air ? ok : ok + 0.004f;
            return true;
        }

        static void PutSpill(Spill e) =>
            e.Slot = World.PutSpill(e.Slot, e.Id, e.Lip, e.N, e.Down, e.X0, e.X1, e.H, e.P.Start, e.P.Tau, e.Seed, new Vector3(e.A, e.B, e.C), e.D, e.V, Plugin.SpillAmount.Value, Plugin.SpillWidth.Value, e.Air, e.P.Frozen ? Time.time : 1e9f);

        static float Over(Spill e, out float width, out float mid)
        {
            float sum = 0f, wx = 0f; width = 0f; const int K = 24; float dx = (e.X1 - e.X0) / K;
            for (int i = 0; i < K; i++) { float x = e.X0 + (i + 0.5f) * dx, q = e.Q(x); if (q >= 1f) continue; float a = e.D * (1f / Mathf.Sqrt(q) - 1f) * dx; sum += a; wx += a * x; width += dx; }
            mid = sum > 1e-6f ? wx / sum : e.XMin; return sum;
        }

        static bool TickSpill(Spill e, float now)
        {
            var p = e.P; if (!World.Owns(World.Puddles, p.Slot, p.Id)) return false;
            float R = p.MaxR * Plugin.AllSize.Value;
            if (R > e.R * 1.015f)
            {
                float k = e.R / R; k *= k; e.A *= k; e.B *= k; e.C *= k; e.QMin *= k; e.R = R;
                if (e.Slot >= 0) PutSpill(e); if (e.Fed) Below(e, now);
            }
            float g = 1f - Mathf.Exp(-Mathf.Max(0f, now - p.Start) / p.Tau);
            if (!e.Opened)
            {
                if (e.QMin >= 0.98f) return !p.Frozen && now - p.Start < p.Tau * 4f;
                if (g < e.QMin) return !p.Frozen;
                e.Opened = true; e.OpenAt = p.Start - p.Tau * Mathf.Log(1f - e.QMin); PutSpill(e); SpillsMade++;
                if (e.Slot < 0) return false;
            }
            if (!World.Owns(World.Rills, e.Slot, e.Id)) return false;
            float downAt = e.OpenAt + e.H / Mathf.Max(0.01f, e.V) + 0.4f + 0.18f * e.P.Tau;
            if (!e.Fed && now >= downAt) { e.Fed = true; Below(e, now); }
            if (e.Spots != null)
            {
                for (int i = e.Spots.Count - 1; i >= 0; i--)
                {
                    var o = e.Spots[i]; if (o.Laid || now < o.From) continue;
                    if (p.Frozen) { e.Spots.RemoveAt(i); continue; }
                    o.Laid = true; o.At = Lay(e, o.X, Rand(0.004f, 0.007f) * Plugin.SpillWidth.Value, now);
                }
                if (e.DripsLeft > 0 && now >= e.NextDrip && now - downAt < p.Tau * 3f && e.Spots.Count > 0)
                {
                    var o = e.Spots[Random.Range(0, e.Spots.Count)]; float age = (now - downAt) / Mathf.Max(1f, p.Tau);
                    if (o.Laid && now >= o.At)
                    {
                        Vector3 a = e.Lip + e.T * o.X + e.Out * 0.004f + e.Down * e.H; var j = Random.insideUnitCircle * 0.012f;
                        if (e.HasGround) DropFrom(a, new Vector3(a.x + j.x, e.GroundY, a.z + j.y), e.GroundN, Rand(0.01f, 0.02f), 0f);
                        e.DripsLeft--;
                    }
                    e.NextDrip = now + Rand(0.05f, 0.12f) * (1f + age * 5f) / Mathf.Clamp((e.X1 - e.X0) * 3f, 0.6f, 2.5f);
                }
            }
            return now - p.Start < p.Tau * 4f || now < downAt + 1f;
        }

        static void Below(Spill e, float now)
        {
            if (!e.HasGround) return;
            if (e.Air) { if (!e.Poured) { e.Poured = true; MakePours(e, now); } return; }
            float area = Over(e, out float width, out float mid) * 1.6f * Plugin.SpillAmount.Value - width * Mathf.Min(e.H, 0.6f) * 0.05f;
            if (area < 0.0012f || e.Gen >= 14) return;
            const float share = 0.5f; float asp = Mathf.Clamp(width * width * share * 0.8f / area, 1f, 3.2f), r = Mathf.Sqrt(area / (Mathf.PI * share * asp)) / Mathf.Max(0.05f, Plugin.AllSize.Value);
            if (e.Below != null) { if (World.Owns(World.Puddles, e.Below.Slot, e.Below.Id)) GrowPool(e.Below, r); return; }
            Vector3 c = e.Lip + e.T * mid + e.Down * e.H + e.Out * 0.012f; c.y = e.GroundY;
            var b = Pool(c, e.GroundN, r, false, null); if (b == null || !b.Shader) return;
            World.Axes(e.GroundN, 0f, out _, out var f0);
            b.C = c; b.Aspect = asp; b.Angle = Vector3.SignedAngle(f0, e.T, e.GroundN); b.Ref = r; b.Tau = e.P.Tau; b.Shallow = true;
            b.Start = Mathf.Min(now, e.OpenAt + e.H / Mathf.Max(0.01f, e.V) + 0.4f + 0.18f * e.P.Tau);
            WritePool(b, 1e9f); e.Below = b; FlowPools++; spillScans.Enqueue((b, e.Gen + 1));
        }

        sealed class Pour
        {
            public Vector3 From, To, N; public float T0, Dur, W, R, Seed, Grown, NextGrow; public PoolItem P; public bool Dripped;
            public StreamTube Tube; public Spill E; public float X, LayAt;
        }
        static readonly List<Pour> pours = new List<Pour>();
        static readonly Stack<StreamTube> tubes = new Stack<StreamTube>();
        internal static int PoursMade;
        const float Swell = 0.55f;

        static void MakePours(Spill e, float now)
        {
            float area = Over(e, out float width, out _) * Plugin.SpillAmount.Value;
            e.DripsLeft = Mathf.Clamp(Mathf.RoundToInt(3f + width * 22f), 3, 22);
            float rim = Mathf.Max(0.72f, Mathf.Lerp(e.QMin, 1f, 0.4f));
            e.Spots = new List<Spot>(); int spots = Mathf.Clamp(Mathf.RoundToInt(2f + width * 6f), 2, 7);
            for (int i = 0, tries = 0; i < spots && tries < 40; tries++)
            {
                float x = Rand(e.X0, e.X1), qx = e.Q(x); if (qx >= rim) continue;
                e.Spots.Add(new Spot { X = x, From = Mathf.Max(now, ReachedAt(e, qx)) + Rand(0f, 0.5f) * e.P.Tau }); i++;
            }
            float h = e.Lip.y + e.Down.y * e.H - e.GroundY; if (h < 0.08f || width <= 0f || Plugin.SpillLines.Value <= 0.05f) return;
            int n = Random.Range(1, 2 + Mathf.Clamp(Mathf.RoundToInt(width / 0.16f), 1, 4)); float left = 1f; const int K = 32;
            var at = new List<float>(n);
            for (int i = 0; i < n && pours.Count < 24; i++)
            {
                float x = 0f, over = 0f; bool ok = false;
                for (int tries = 0; tries < 6 && !ok; tries++)
                {
                    float sum = 0f; float O(int k, out float xx) { xx = Mathf.Lerp(e.X0, e.X1, (k + 0.5f) / K); float qq = e.Q(xx); return qq >= rim ? 0f : Mathf.Max(0f, e.D * (1f / Mathf.Sqrt(qq) - 1f) - 0.02f); }
                    for (int k = 0; k < K; k++) sum += O(k, out _);
                    if (sum <= 0f) return;
                    float pick = Rand(0f, sum);
                    for (int k = 0; k < K; k++) { float o = O(k, out x); pick -= o; if (pick <= 0f && o > 0f) { over = o + 0.02f; break; } }
                    x += Rand(-0.5f, 0.5f) * (e.X1 - e.X0) / K; ok = over > 0.03f && e.Q(x) < rim + 0.03f;
                    foreach (var y in at) if (Mathf.Abs(y - x) < 0.03f) ok = false;
                }
                if (!ok) continue;
                at.Add(x);
                float share = i == n - 1 && i == 0 ? 0.8f : left * (i == 0 ? Rand(0.45f, 0.75f) : Rand(0.25f, 0.7f)); left -= share;
                float q = Mathf.Clamp(e.Q(x), 0.01f, 0.94f), str = Mathf.Sqrt(share) * Mathf.Lerp(0.75f, 1.15f, Mathf.Clamp01(over * Plugin.SpillAmount.Value / 0.22f));
                Vector3 from = e.Lip + e.T * x + e.Out * 0.003f + e.Down * e.H;
                pours.Add(new Pour
                {
                    From = from, To = new Vector3(from.x, e.GroundY, from.z), N = e.GroundN, Seed = Rand(0f, 90f), W = Mathf.Clamp(str * 1.35f * Rand(0.8f, 1.2f), 0.4f, 1.5f) * Plugin.AllSize.Value * Plugin.SpillLines.Value,
                    E = e, X = x, T0 = float.MaxValue, LayAt = Mathf.Max(now, ReachedAt(e, q)) + Rand(0f, i == 0 ? 0.1f : 0.8f) * e.P.Tau,
                    Dur = Mathf.Clamp(e.P.Tau * str * Rand(1.2f, 2.2f), 0.8f, 16f), R = Mathf.Clamp(Mathf.Sqrt(area * 0.3f * share / Mathf.PI) * Rand(0.85f, 1.15f), 0.02f, 0.17f),
                    Tube = tubes.Count > 0 ? tubes.Pop() : new StreamTube(),
                });
                PoursMade++;
            }
        }

        static bool TickPour(Pour p, float now)
        {
            if (p.E != null)
            {
                if (now < p.LayAt) return true;
                if (p.E.P.Frozen || !World.Owns(World.Puddles, p.E.P.Slot, p.E.P.Id)) return false;
                p.T0 = Lay(p.E, p.X, Mathf.Clamp(0.008f * p.W, 0.005f, 0.013f) * Plugin.SpillWidth.Value, now); p.E = null;
            }
            float t = now - p.T0; if (t < 0f) return true;
            float h = p.From.y - p.To.y, fall = Mathf.Sqrt(2f * h / 9.81f), landed = Swell + fall, stop = landed + p.Dur;
            float f = Mathf.Clamp01(1f - (t - landed) / p.Dur); f = 0.25f + 0.75f * Mathf.Sqrt(f);
            float tip = t < Swell ? 0.012f * (t / Swell) : Mathf.Min(h, 0.012f + 4.905f * (t - Swell) * (t - Swell));
            float top = t > stop ? 4.905f * (t - stop) * (t - stop) : 0f;
            if (t >= landed && now >= p.NextGrow)
            {
                p.NextGrow = now + 0.12f;
                float r = Mathf.Max(0.014f, p.R * Mathf.Sqrt(Mathf.Clamp01((t - landed) / p.Dur * 1.35f) / (0.35f + 0.65f * Mathf.Clamp01((t - landed) / p.Dur * 1.35f))));
                if (p.P == null)
                {
                    var pl = Pool(p.To, p.N, r, false, null);
                    if (pl != null && pl.Shader) { pl.C = p.To; pl.Ref = Mathf.Max(0.05f, p.R); pl.Tau = 0.25f; pl.Aspect = Rand(0.85f, 1f); WritePool(pl, 1e9f); p.P = pl; p.Grown = r; FlowPools++; }
                }
                else if (r > p.Grown + 0.0008f) { p.Grown = r; GrowPool(p.P, r); }
            }
            if (t > stop && !p.Dripped) { p.Dripped = true; StartDrip(p.From, Rand(0.01f, 0.016f), Random.Range(4, 9), Rand(0.3f, 0.7f)); }
            if (top >= h) return false;
            if (!StreamTube.Ready || (p.From - camNow).sqrMagnitude > 35f * 35f) return true;
            var tube = p.Tube; tube.Clear();
            float thin = Mathf.Min(0.004f, (p.From - camNow).magnitude * 0.0005f);
            float w = p.W * Mathf.Sqrt(f); bool air = tip < h - 0.002f; const int K = 18;
            for (int i = 0; i <= K; i++)
            {
                float u = i / (float)K, y = Mathf.Lerp(top, tip, u);
                float r = 0.0042f * w * Mathf.Lerp(1f, 0.42f, Mathf.Sqrt(y / Mathf.Max(h, 0.05f)));
                if (top <= 0f) r += 0.0065f * w * Mathf.Exp(-y / 0.012f);
                r *= 0.86f + 0.28f * Mathf.PerlinNoise(p.Seed, y * 9f - now * 5f);
                if (air) { float d = (tip - y) / 0.02f; r += 0.0045f * p.W * Mathf.Clamp01(t / Swell) * Mathf.Exp(-d * d); }
                else if (top <= 0f || y > top + 0.03f) r += 0.004f * w * Mathf.Exp(-(h - y) / 0.008f);
                r = Mathf.Max(r, thin);
                float sway = 0.0025f * y / Mathf.Max(h, 0.05f);
                tube.Add(p.From + new Vector3((Mathf.PerlinNoise(p.Seed + 7f, y * 3f - now * 1.2f) - 0.5f) * sway * 2f, -y, (Mathf.PerlinNoise(p.Seed + 23f, y * 3f - now * 1.2f) - 0.5f) * sway * 2f), r, t);
            }
            tube.Draw();
            return true;
        }

        static void FlowTick(float now)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp(); bool poured = pours.Count > 0;
            for (int i = pours.Count - 1; i >= 0; i--) if (!TickPour(pours[i], now)) { tubes.Push(pours[i].Tube); pours.RemoveAt(i); }
            if (!poured && pieces.Count == 0 && spills.Count == 0 && feds.Count == 0 && spillScans.Count == 0) return;
            if (spillScans.Count > 0) { var (p, gen) = spillScans.Dequeue(); ScanEdges(p, gen); }
            else if (now >= nextFlow)
            {
                nextFlow = now + 0.05f;
                int left = 12;
                for (int i = pieces.Count - 1; i >= 0 && left > 0; i--) if (now >= pieces[i].End) { var c = pieces[i]; pieces.RemoveAt(i); Next(c); left--; }
                for (int i = spills.Count - 1; i >= 0; i--) if (!TickSpill(spills[i], now)) spills.RemoveAt(i);
                for (int i = feds.Count - 1; i >= 0; i--)
                {
                    var f = feds[i]; if (!World.Owns(World.Puddles, f.P.Slot, f.P.Id)) { feds.RemoveAt(i); continue; }
                    if (f.P.MaxR < f.Want - 1e-4f) GrowPool(f.P, Mathf.Min(f.Want, f.P.MaxR + Mathf.Max(0.0006f, (f.Want - f.P.MaxR) * 0.08f)));
                }
            }
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; FlowMs += ms; if (ms > FlowMsMax) FlowMsMax = ms;
        }

        internal static void Quicken(PoolItem p, float tau) { if (tau < p.Tau) { p.Tau = tau; WritePool(p, 1e9f); } }

        static void FlowReset() { pieces.Clear(); lines.Clear(); lineNext = 0; feds.Clear(); spills.Clear(); spillScans.Clear(); foreach (var p in pours) tubes.Push(p.Tube); pours.Clear(); nextFlow = 0f; }
    }
}
