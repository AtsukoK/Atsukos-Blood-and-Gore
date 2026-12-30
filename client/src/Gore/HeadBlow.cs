using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static partial class Head
    {
        internal static float Punch = 1f;
        internal static float BlowShare = -1f;
        internal static bool Blowouts => HeadMorph.On && Plugin.HeadBlowouts.Value;
        internal static float MaxShare => Mathf.Clamp(1f - Plugin.HeadBlowLeast.Value, 0.1f, 0.92f);
        internal static float ShareOf(float punch) => Mathf.Clamp((0.2f + 0.45f * (punch - 1f)) * Plugin.HeadBlowAmt.Value, 0.12f, MaxShare);
        internal static Vector3 BlowCentre, BlowAxis; internal static float BlowR, BlowHoleR;
        static readonly int sT_head_blow = Atsuko.Gore.Steps.Id("head blow");
        internal static bool Blow(Player p, GoreBody b, Transform head, Vector3 at, Vector3 dir, Vector3 outN, float power, out Vector3 hole, out Vector3 n)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            hole = at; n = outN;
            if (!Plugin.HeadBlowOff.Value) return false;
            var sw = System.Diagnostics.Stopwatch.StartNew(); double tA = 0, tB = 0, tC = 0;
            Axes(head, out var fwd, out var up);
            Vector3 centre = head.position + up * Plugin.SkullUp.Value + fwd * Plugin.SkullForward.Value;
            Vector3 side = Vector3.ProjectOnPlane(outN, up);
            n = (side.normalized * 0.75f + up * 0.85f).normalized;
            if (side.sqrMagnitude < 1e-4f) n = up;
            float r = Plugin.HeadBlowSize.Value * Mathf.Lerp(0.92f, 1.1f, Mathf.InverseLerp(0.8f, 1.6f, power)) * Mathf.Clamp(0.75f + 0.25f * Punch, 0.85f, 1.25f);
            bool morph = false; int cut = 0;
            if (Blowouts)
            {
                float share = BlowShare >= 0f ? BlowShare : ShareOf(Punch);
                HeadShape.BowlY = Plugin.HeadBlowBowl.Value ? 0.125f : 0f; HeadShape.BowlPart = Plugin.HeadBlowBowl.Value ? 0.2f : 2f; HeadShape.ThinHangs = !Plugin.HeadBlowBowl.Value;
                var req = HeadShape.BlowRequest(HeadMorph.PointIn(head, at - dir.normalized * 0.12f), HeadMorph.DirIn(head, dir), Mathf.Clamp(Punch, 1f, 2.5f), share, Random.Range(1, 1 << 23), HeadMorph.DirIn(head, Vector3.down));
                long pq = Prof.Now; morph = HeadMorph.Add(p, b, head, new[] { req }); Prof.Add("blow: head job", pq); pq = Prof.Now;
                if (morph) { n = (dir.normalized * 0.8f + up * 0.2f).normalized; r = 0.06f + 0.07f * share; }
                if (morph) Plugin.Detail($"[Gore] head BLOWOUT on {p.Profile?.Nickname}: {share * 100f:0}% of the head, power {Punch:0.00}");
                if (morph) OpenNow(p, b, head, centre, dir, up, share); Prof.Add("blow: open now", pq);
            }
            else if (HeadMorph.On)
            {
                float sz = r * Random.Range(0.9f, 1.1f);
                var big = new HeadShape.Hit { P = HeadMorph.PointIn(head, centre + n * 0.09f), D = HeadMorph.DirIn(head, -n), Bone = Mathf.Min(0.09f, sz * 0.62f), Hole = 0.018f, R = Mathf.Min(0.13f, sz), Depth = 0.004f * Plugin.HeadCave.Value, Crater = Mathf.Min(0.055f, sz * 0.36f * Plugin.HeadBrain.Value), Blood = 0.95f };
                morph = HeadMorph.Add(p, b, head, new[] { big });
            }
            if (morph) hole = centre + n * 0.09f;
            else
            {
                tA = sw.Elapsed.TotalMilliseconds;
                if (!Cutter.BlowSkin(p, b, head, centre + n * 0.09f, n, r, out hole, out cut)) return false;
                tB = sw.Elapsed.TotalMilliseconds;
                Cutter.BlowBowl(b, head, hole, n, r, CoreMatrix(b, head, fwd, up), centre);
                tC = sw.Elapsed.TotalMilliseconds;
            }
            BlowHoleR = r;
            BlowCentre = centre; BlowR = Mathf.Max(0.04f, (hole - centre).magnitude); BlowAxis = BlowR > 0.04f ? (hole - centre).normalized : n;
            double tF0 = sw.Elapsed.TotalMilliseconds;
            int flaps = !morph && Plugin.HeadFlaps.Value > 0 ? Cutter.LastFlaps(b, head, hole, n, r, Plugin.HeadFlaps.Value) : 0;
            double tF1 = sw.Elapsed.TotalMilliseconds;
            int gear = Plugin.HeadGearOff.Value && !Atsuko.BloodFlow.KillTest.Off("GEAR") ? Cutter.KnockGear(p, b, head, dir, n, power) : 0;
            double tG = sw.Elapsed.TotalMilliseconds;
            if (Plugin.HeadSnap.Value > 0f) Snap(head, ((dir.normalized * 0.8f + n * 0.3f).normalized * 4f * Plugin.HeadSnap.Value * Mathf.Clamp(power, 0.8f, 1.5f)));
            BackSpray(hole, dir.normalized, n, power, ((Component)p).transform);
            double tE = sw.Elapsed.TotalMilliseconds;
            Plugin.Detail($"[Gore] head BLOWN on {p.Profile?.Nickname}: r {r:0.000}, triangles out {cut}, flaps {flaps}, gear off {gear}, took {tE:0.0} ms" +
                (morph ? "" : $" (setup {tA:0.0}, skin {tB - tA:0.0} [{Cutter.BlowTimes}], bowl {tC - tB:0.0}, flaps {tF1 - tF0:0.0}, gear {tG - tF1:0.0}, spray {tE - tG:0.0})"));
            return true;
        } finally { Atsuko.Gore.Steps.Add(sT_head_blow, __st0); } }

        static Matrix4x4 CoreMatrix(GoreBody b, Transform head, Vector3 fwd, Vector3 up)
        {
            if (b.Head != null && b.Head.Core != null) return Gibs.HeadToCore * b.Head.Core.worldToLocalMatrix;
            Vector3 rootPos = head.position + up * Plugin.SkullUp.Value + fwd * Plugin.SkullForward.Value;
            var root = Matrix4x4.TRS(rootPos, Quaternion.LookRotation(fwd, up), Vector3.one * Plugin.SkullScale.Value);
            return Gibs.HeadToCore * root.inverse;
        }

        static void BackSpray(Vector3 from, Vector3 dir, Vector3 n, float power, Transform ignore = null)
        {
            Vector3 main = (dir + n * 0.35f).normalized;
            Vector3 s1 = Vector3.Cross(main, Mathf.Abs(main.y) > 0.9f ? Vector3.right : Vector3.up).normalized, s2 = Vector3.Cross(main, s1);
            for (int i = 0; i < 4; i++)
            {
                float a = Random.Range(0f, Mathf.PI * 2f), t = Random.Range(0.1f, 0.45f);
                Blood.Burst(from, (main + (s1 * Mathf.Cos(a) + s2 * Mathf.Sin(a)) * t).normalized, 1f, 1.5f, ignore, true);
            }
            Blood.Mist(from, main, 35f, 40, 5.5f * Mathf.Clamp(power, 0.8f, 1.4f));
            Blood.Mist(from, n, 50f, 20, 3f);
            for (int i = 0; i < 6; i++)
            {
                var kind = i < 2 ? Gibs.Kind.Brain : i < 4 ? Gibs.Kind.Bone : Gibs.Kind.Meat;
                Vector3 v = (main + Random.insideUnitSphere * 0.35f).normalized * Random.Range(5f, 8.5f) * Mathf.Clamp(power, 0.8f, 1.4f);
                Vector3 at = from + Random.insideUnitSphere * 0.03f;
                if (kind == Gibs.Kind.Bone) { Head.SkullBit(at, v); continue; }
                Gibs.Spawn(kind, at, v, kind == Gibs.Kind.Brain ? Random.Range(0.3f, 0.5f) : Random.Range(0.25f, 0.4f));
            }
        }

        sealed class SnapJob { public Transform Head; public Vector3 V; public float Due; public int Tries; }
        static readonly List<SnapJob> snaps = new List<SnapJob>();
        static int snapLogs;

        static void Snap(Transform head, Vector3 v) { if (head != null && snaps.Count < 16) snaps.Add(new SnapJob { Head = head, V = v, Due = Time.time }); }

        sealed class ShoveJob { public Transform Neck; public Vector3 LocalAt, V; public float Due; public int Tries; }
        static readonly List<ShoveJob> shoves = new List<ShoveJob>();
        static void Shove(Transform neck, Vector3 at, Vector3 v) { if (neck != null && shoves.Count < 16) shoves.Add(new ShoveJob { Neck = neck, LocalAt = neck.InverseTransformPoint(at), V = v, Due = Time.time }); }
        static int shoveLogs;

        static void TickShoves(float now)
        {
            for (int i = shoves.Count - 1; i >= 0; i--)
            {
                var s = shoves[i];
                if (now < s.Due) continue;
                if (s.Neck == null) { shoves.RemoveAt(i); continue; }
                var rb = s.Neck.GetComponent<Rigidbody>() ?? s.Neck.GetComponentInParent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    rb.AddForceAtPosition(s.V * rb.mass, Fast.TPoint(s.Neck, s.LocalAt), ForceMode.Impulse);
                    var below = rb.transform.parent != null ? rb.transform.parent.GetComponentInParent<Rigidbody>() : null;
                    if (below != null && !below.isKinematic) below.AddForce(s.V * 0.35f, ForceMode.VelocityChange);
                    Ragdolls.Pushed(rb.GetComponentInParent<EFT.Interactive.Corpse>());
                    if (shoveLogs++ < 6) Plugin.Detail($"[Gore] head explode shove: {rb.name} {s.V.magnitude:0.0} m/s{(below != null ? ", " + below.name + " too" : "")}");
                    shoves.RemoveAt(i);
                }
                else if (++s.Tries < 10) s.Due = now + 0.08f;
                else { if (shoveLogs++ < 6) Plugin.Detail($"[Gore] head explode shove: no loose ragdoll ({(rb == null ? "no rigidbody" : "kinematic")})"); shoves.RemoveAt(i); }
            }
        }

        internal static void TickBlow()
        {
            if (shoves.Count > 0) TickShoves(Time.time);
            if (snaps.Count == 0) return;
            float now = Time.time;
            for (int i = snaps.Count - 1; i >= 0; i--)
            {
                var s = snaps[i];
                if (now < s.Due) continue;
                if (s.Head == null) { snaps.RemoveAt(i); continue; }
                var rb = s.Head.GetComponent<Rigidbody>() ?? s.Head.GetComponentInParent<Rigidbody>();
                if (rb != null && !rb.isKinematic)
                {
                    rb.AddForce(s.V, ForceMode.VelocityChange);
                    var below = rb.transform.parent != null ? rb.transform.parent.GetComponentInParent<Rigidbody>() : null;
                    if (below != null && !below.isKinematic) below.AddForce(s.V * 0.35f, ForceMode.VelocityChange);
                    if (snapLogs++ < 6) Plugin.Detail($"[Gore] head snapped back ({rb.name}, {s.V.magnitude:0.0} m/s{(below != null ? ", " + below.name + " too" : "")})");
                    snaps.RemoveAt(i);
                }
                else if (++s.Tries < 8) s.Due = now + 0.08f;
                else { if (snapLogs++ < 6) Plugin.Detail($"[Gore] head snap: no ragdoll on the head ({(rb == null ? "no rigidbody" : "kinematic")})"); snaps.RemoveAt(i); }
            }
        }
    }

    internal static partial class Cutter
    {
        static SkinnedMeshRenderer blowSkin; static Mesh blowMesh; static List<int[]> blowBefore;
        static readonly List<Vector3> blowFit = new List<Vector3>(), blowEdge = new List<Vector3>();
        internal static string BlowTimes = "";
        static HashSet<long> blowGone;

        internal static bool BlowSkin(Player p, GoreBody b, Transform head, Vector3 aim, Vector3 n, float r, out Vector3 sp, out int cut)
        {
            SkinsMemo(true);
            try { return BlowSkinInner(p, b, head, aim, n, r, out sp, out cut); }
            finally { SkinsMemo(false); }
        }
        static bool BlowSkinInner(Player p, GoreBody b, Transform head, Vector3 aim, Vector3 n, float r, out Vector3 sp, out int cut)
        {
            sp = aim; cut = 0; blowSkin = null; blowMesh = null; blowBefore = null; blowGone = null; blowFit.Clear(); blowEdge.Clear();
            var bt = System.Diagnostics.Stopwatch.StartNew(); int nSk = 0;
            var before = new Dictionary<SkinnedMeshRenderer, (Mesh m, List<int[]> t, int count)>(Atsuko.BloodFlow.Spt5.PtrEq<SkinnedMeshRenderer>.I);
            var shaderSkins = new Dictionary<SkinnedMeshRenderer, int>(Atsuko.BloodFlow.Spt5.PtrEq<SkinnedMeshRenderer>.I);
            foreach (var s in Skins(p, false))
            {
                nSk++;
                if (!Shown(s) || LaterLod(s)) continue;
                if (s.bounds.SqrDistance(aim) > 0.3f * 0.3f) continue;
                if (Plugin.HeadShaderCuts.Value && BodyCopy.HolesOn && BodyCopy.WouldSwap(s) && s.sharedMesh != null && GpuMesh.Usable(s)) { shaderSkins[s] = BodyCopy.HolesOf(s); continue; }
                var m = Own(b, s);
                if (m == null) continue;
                var tl = new List<int[]>(); int c = 0;
                for (int k = 0; k < m.subMeshCount; k++) { var t = m.TriRead(k); tl.Add(t); c += t.Length / 3; }
                before[s] = (m, tl, c);
            }
            if (before.Count == 0 && shaderSkins.Count == 0) { BlowTimes = $"no skins, {bt.Elapsed.TotalMilliseconds:0.0}"; return false; }
            double b1 = bt.Elapsed.TotalMilliseconds;
            sp = Hole(p, aim, n, head, r, false, 0.014f, 0.1f, true, false);
            double b2 = bt.Elapsed.TotalMilliseconds;
            if (shaderSkins.Count > 0) ShaderBlow(aim, n, r, shaderSkins, ref sp, ref cut);
            double b3 = bt.Elapsed.TotalMilliseconds;
            int most = 0;
            foreach (var kv in before)
            {
                int now = 0;
                for (int k = 0; k < kv.Value.m.subMeshCount; k++) now += (int)(kv.Value.m.GetIndexCount(k) / 3);
                int gone = kv.Value.count - now;
                cut += gone;
                if (gone > 0)
                {
                    var bw = Baked(kv.Key);
                    float reach2 = (2.6f * r) * (2.6f * r);
                    foreach (var w in bw) if ((w - sp).sqrMagnitude < reach2) blowFit.Add(w);
                    for (int k = 0; k < kv.Value.m.subMeshCount; k++)
                    {
                        var t = kv.Value.m.TriRead(k);
                        foreach (int vi in t) if (vi < bw.Length && (bw[vi] - sp).sqrMagnitude < reach2) blowEdge.Add(bw[vi]);
                    }
                }
                if (gone > most) { most = gone; blowSkin = kv.Key; blowMesh = kv.Value.m; blowBefore = kv.Value.t; blowGone = null; }
            }
            BlowTimes = $"skins {nSk} shader {shaderSkins.Count} own {before.Count}: list+copies {b1:0.0}, hole {b2 - b1:0.0}, shader hole maths {b3 - b2:0.0}, edges {bt.Elapsed.TotalMilliseconds - b3:0.0}";
            return cut > 0;
        }

        static void ShaderBlow(Vector3 aim, Vector3 n, float r, Dictionary<SkinnedMeshRenderer, int> skins, ref Vector3 sp, ref int cut)
        {
            int most = 0; float spOut = float.MinValue; bool spSet = false;
            Vector3 a = aim, bEnd = aim - n * Mathf.Max(0.03f, r * 0.8f);
            float hr = r * 0.95f, reach2 = (2.6f * r) * (2.6f * r), line2 = Mathf.Max(r * 0.6f, 0.012f); line2 *= line2;
            foreach (var kv in skins)
            {
                var s = kv.Key;
                if (BodyCopy.HolesOf(s) <= kv.Value) continue;
                var bw = Baked(s);
                var m = s.sharedMesh;
                if (bw == null || m == null || bw.Length != m.vertexCount) continue;
                var inside = new bool[bw.Length];
                for (int i = 0; i < bw.Length; i++)
                {
                    Vector3 v = bw[i];
                    float t = Mathf.Clamp01(Vector3.Dot(v - a, bEnd - a) / Mathf.Max(1e-6f, (bEnd - a).sqrMagnitude));
                    inside[i] = (v - (a + (bEnd - a) * t)).sqrMagnitude < hr * hr;
                    if ((v - aim).sqrMagnitude < reach2 * 4f)
                    {
                        Vector3 d = v - aim; float al = Vector3.Dot(d, n);
                        if ((d - n * al).sqrMagnitude < line2 && al > spOut) { spOut = al; sp = v; spSet = true; }
                    }
                }
                var tl = new List<int[]>(); var goneSet = new HashSet<long>(); int gone = 0;
                for (int k = 0; k < m.subMeshCount; k++)
                {
                    var t = m.TriRead(k); tl.Add(t);
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        int i0 = t[i], i1 = t[i + 1], i2 = t[i + 2];
                        if (i0 >= bw.Length || i1 >= bw.Length || i2 >= bw.Length) continue;
                        if (inside[i0] && inside[i1] && inside[i2] || (inside[i0] || inside[i1] || inside[i2]) && InHole((bw[i0] + bw[i1] + bw[i2]) / 3f, a, bEnd, hr))
                        { goneSet.Add(Key(i0, i1, i2)); gone++; }
                    }
                }
                if (gone == 0) continue;
                cut += gone;
                for (int i = 0; i < bw.Length; i++)
                {
                    if ((bw[i] - aim).sqrMagnitude >= reach2 * 4f) continue;
                    blowFit.Add(bw[i]);
                    if (!inside[i]) blowEdge.Add(bw[i]);
                }
                if (gone > most) { most = gone; blowSkin = s; blowMesh = m; blowBefore = tl; blowGone = goneSet; }
            }
            if (spSet && blowFit.Count > 0)
            {
                float rr = (2.6f * r) * (2.6f * r); var sv = sp;
                blowFit.RemoveAll(w => (w - sv).sqrMagnitude >= rr);
                blowEdge.RemoveAll(w => (w - sv).sqrMagnitude >= rr);
            }
        }

        static bool InHole(Vector3 v, Vector3 a, Vector3 b, float hr)
        {
            float t = Mathf.Clamp01(Vector3.Dot(v - a, b - a) / Mathf.Max(1e-6f, (b - a).sqrMagnitude));
            return (v - (a + (b - a) * t)).sqrMagnitude < hr * hr;
        }

        internal static void BlowBowl(GoreBody b, Transform head, Vector3 sp, Vector3 n, float r, Matrix4x4 core, Vector3 c)
        {
            float seed = UnityEngine.Random.Range(1f, 90f);
            var go = new GameObject("Gore blown head");
            go.transform.SetParent(head, false);
            go.transform.position = sp;
            go.transform.rotation = Quaternion.LookRotation(n);
            const int segs = 40, rings = 10;
            var mesh = GoreMesh.Bowl(r, r * 0.5f, seed, segs, rings);
            var w2l = go.transform.worldToLocalMatrix;
            var v = mesh.VertRead();
            int row = segs + 1;
            Vector3 a = sp - c; float headR = a.magnitude;
            if (headR < 0.03f) { a = n; headR = 0.09f; } else a /= headR;
            Vector3 e1 = Vector3.Cross(a, Mathf.Abs(a.y) > 0.9f ? Vector3.right : Vector3.up).normalized, e2 = Vector3.Cross(a, e1);

            var fd = new List<Vector3>(blowFit.Count); var fr = new List<float>(blowFit.Count);
            foreach (var w in blowFit) { Vector3 d = w - c; float m = d.magnitude; if (m < 0.03f || m > 0.2f) continue; fd.Add(d / m); fr.Add(m); }
            float Surf(Vector3 d)
            {
                float b1 = -2, b2 = -2, b3 = -2, r1 = headR, r2 = headR, r3 = headR;
                for (int i = 0; i < fd.Count; i++)
                {
                    float dt = Vector3.Dot(fd[i], d);
                    if (dt > b1) { b3 = b2; r3 = r2; b2 = b1; r2 = r1; b1 = dt; r1 = fr[i]; }
                    else if (dt > b2) { b3 = b2; r3 = r2; b2 = dt; r2 = fr[i]; }
                    else if (dt > b3) { b3 = dt; r3 = fr[i]; }
                }
                if (b1 < 0.97f) return headR;
                return (r1 * 3f + r2 * 2f + r3) / 6f;
            }

            float th0 = 2f * Mathf.Asin(Mathf.Min(0.95f, r / (2f * headR)));
            var edge = new float[segs];
            for (int s = 0; s < segs; s++) edge[s] = 9f;
            foreach (var w in blowEdge)
            {
                Vector3 d = w - c; float m = d.magnitude; if (m < 0.03f) continue; d /= m;
                float th = Mathf.Acos(Mathf.Clamp(Vector3.Dot(d, a), -1f, 1f));
                if (th < 0.1f * th0) continue;
                float az = Mathf.Atan2(Vector3.Dot(d, e2), Vector3.Dot(d, e1));
                int s = ((int)Mathf.Floor((az / (2f * Mathf.PI) + 1f) * segs)) % segs;
                if (th < edge[s]) edge[s] = th;
            }
            int found = 0;
            for (int s = 0; s < segs; s++) { if (edge[s] < 9f) found++; else edge[s] = th0; edge[s] = Mathf.Clamp(edge[s], th0 * 0.4f, Mathf.Min(th0 * 1.6f, 2.2f)); }
            var sm = new float[segs]; var hi = new float[segs];
            for (int s = 0; s < segs; s++)
            {
                float l = edge[(s + segs - 1) % segs], m0 = edge[s], rr = edge[(s + 1) % segs];
                sm[s] = (l + m0 * 2f + rr) / 4f;
                hi[s] = Mathf.Max(l, Mathf.Max(m0, rr));
            }

            Vector3 B = c - a * headR * 0.25f;
            var ring2 = new Vector3[row];
            for (int k = 0; k <= rings; k++)
                for (int s = 0; s <= segs; s++)
                {
                    int si = s % segs, i = k * row + s;
                    if (i >= v.Length) continue;
                    float az = (float)si / segs * Mathf.PI * 2f;
                    Vector3 side = e1 * Mathf.Cos(az) + e2 * Mathf.Sin(az);
                    Vector3 P;
                    if (k < 3)
                    {
                        float th = k == 0 ? hi[si] + 0.014f / headR : k == 1 ? hi[si] + 0.003f / headR : sm[si] * 0.94f;
                        Vector3 d = (a * Mathf.Cos(th) + side * Mathf.Sin(th)).normalized;
                        float off = k == 0 ? 0.0018f : k == 1 ? 0.0022f : -0.014f;
                        P = c + d * (Surf(d) + off);
                        if (k == 2) ring2[s] = P;
                    }
                    else
                    {
                        float q = (float)(k - 2) / (rings - 2);
                        Vector3 hv = ring2[s] - B;
                        Vector3 h = Vector3.ProjectOnPlane(hv, a); float vh = Vector3.Dot(hv, a);
                        float lump = (Mathf.PerlinNoise(si * 0.37f + seed, q * 2.7f + seed * 0.5f) - 0.5f) * 0.35f * Mathf.Sin(q * Mathf.PI);
                        P = B + h * (Mathf.Cos(q * Mathf.PI * 0.5f) * (1f + lump)) + a * (vh * (1f - Mathf.Sin(q * Mathf.PI * 0.5f)) + lump * 0.01f);
                    }
                    v[i] = w2l.MultiplyPoint3x4(P);
                }
            mesh.SetVertices(v);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            Plugin.Detail($"[Gore] blown head bowl: head radius {headR:0.000}, edge found in {found}/{segs} sectors, edge angle {th0 * Mathf.Rad2Deg:0}° expected, skin points {fd.Count}");
            Material mat;
            if (Gibs.HeadReady)
            {
                var u0 = new List<Vector2>(v.Length); var u1 = new List<Vector2>(v.Length);
                var l2w = go.transform.localToWorldMatrix;
                foreach (var p in v) { Vector3 cc = core.MultiplyPoint3x4(l2w.MultiplyPoint3x4(p)); u0.Add(new Vector2(cc.x, cc.y)); u1.Add(new Vector2(cc.z, 0f)); }
                mesh.SetUVs(0, u0); mesh.SetUVs(1, u1);
                mat = Gibs.HeadMat(true);
            }
            else mat = FleshMat(0, r);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            OwnedMesh.OwnRenderer(go);
            b.Made.Add(go);
        }

        internal static int LastFlaps(GoreBody b, Transform head, Vector3 sp, Vector3 n, float r, int count)
        {
            var s = blowSkin; var m = blowMesh;
            if (s == null || m == null || blowBefore == null) return 0;
            if (bake == null) bake = new Mesh();
            s.BakeMesh(bake, true);
            var bv = bake.VertRead(); var bn = bake.NormRead(); var bt = bake.TanRead();
            var tr = s.transform; Vector3 tp = tr.position; Quaternion rot = tr.rotation;
            for (int i = 0; i < bv.Length; i++) bv[i] = tp + rot * bv[i];
            for (int i = 0; i < bn.Length; i++) bn[i] = rot * bn[i];
            var uv = new List<Vector2>(); m.GetUVs(0, uv);
            var cand = new List<(int sub, int a, int b, int c, Vector3 mid)>();
            for (int k = 0; k < m.subMeshCount && k < blowBefore.Count; k++)
            {
                var after = new HashSet<long>();
                if (blowGone == null)
                {
                    var at = m.TriRead(k);
                    for (int i = 0; i + 2 < at.Length; i += 3) after.Add(Key(at[i], at[i + 1], at[i + 2]));
                }
                var bf = blowBefore[k];
                for (int i = 0; i + 2 < bf.Length; i += 3)
                {
                    if (blowGone != null ? !blowGone.Contains(Key(bf[i], bf[i + 1], bf[i + 2])) : after.Contains(Key(bf[i], bf[i + 1], bf[i + 2]))) continue;
                    if (bf[i] >= bv.Length || bf[i + 1] >= bv.Length || bf[i + 2] >= bv.Length) continue;
                    Vector3 mid = (bv[bf[i]] + bv[bf[i + 1]] + bv[bf[i + 2]]) / 3f;
                    float d = (mid - sp).magnitude;
                    if (d > 0.55f * r && d < 1.15f * r) cand.Add((k, bf[i], bf[i + 1], bf[i + 2], mid));
                }
            }
            int made = 0;
            var mats = s.sharedMaterials;
            var mpb = new MaterialPropertyBlock();
            s.GetPropertyBlock(mpb);
            BodyCopy.Clean(mpb);
            for (int tries = 0; tries < count * 5 && made < count && cand.Count > 6; tries++)
            {
                var seedT = cand[UnityEngine.Random.Range(0, cand.Count)];
                float reach = UnityEngine.Random.Range(0.025f, 0.04f);
                var tris = new List<(int a, int b, int c)>();
                for (int i = cand.Count - 1; i >= 0; i--)
                    if (cand[i].sub == seedT.sub && (cand[i].mid - seedT.mid).sqrMagnitude < reach * reach) { tris.Add((cand[i].a, cand[i].b, cand[i].c)); cand.RemoveAt(i); }
                if (tris.Count < 6) continue;
                Vector3 hp = sp; float hd = -1f;
                foreach (var t in tris) foreach (int vi in new[] { t.a, t.b, t.c }) { float d = (bv[vi] - sp).sqrMagnitude; if (d > hd) { hd = d; hp = bv[vi]; } }
                Vector3 radial = Vector3.ProjectOnPlane(hp - sp, n);
                if (radial.sqrMagnitude < 1e-6f) continue;
                Vector3 axisW = Vector3.Cross(n, radial.normalized).normalized;
                var go = new GameObject("Gore scalp flap");
                go.transform.SetParent(head, false);
                go.transform.position = hp;
                go.transform.rotation = head.rotation;
                var fw2l = go.transform.worldToLocalMatrix; var finv = Quaternion.Inverse(go.transform.rotation);
                var map = new Dictionary<int, int>();
                var lv = new List<Vector3>(); var ln = new List<Vector3>(); var lt = new List<Vector4>(); var lu = new List<Vector2>();
                var front = new List<int>();
                foreach (var t in tris)
                    foreach (int vi in new[] { t.a, t.b, t.c })
                    {
                        if (!map.TryGetValue(vi, out int ni))
                        {
                            ni = lv.Count; map[vi] = ni;
                            lv.Add(fw2l.MultiplyPoint3x4(bv[vi]));
                            ln.Add(vi < bn.Length ? (finv * bn[vi]).normalized : Vector3.up);
                            if (vi < bt.Length) { Vector3 tw = (finv * (rot * (Vector3)bt[vi])).normalized; lt.Add(new Vector4(tw.x, tw.y, tw.z, bt[vi].w)); } else lt.Add(new Vector4(1, 0, 0, 1));
                            lu.Add(vi < uv.Count ? uv[vi] : Vector2.zero);
                        }
                        front.Add(ni);
                    }
                int nf = lv.Count;
                var back = new List<int>();
                for (int i = 0; i < nf; i++) { lv.Add(lv[i] - ln[i] * 0.0015f); ln.Add(-ln[i]); lt.Add(lt[i]); lu.Add(new Vector2(0.3f, UnityEngine.Random.value)); }
                for (int i = 0; i < front.Count; i += 3) { back.Add(front[i] + nf); back.Add(front[i + 2] + nf); back.Add(front[i + 1] + nf); }
                var fm = new Mesh { name = "Gore scalp flap" };
                fm.SetVertices(lv); fm.SetNormals(ln); fm.SetTangents(lt); fm.SetUVs(0, lu);
                fm.subMeshCount = 2; fm.Tris(front, 0); fm.Tris(back, 1);
                fm.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh = fm;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { mats.Length > 0 ? mats[Mathf.Min(seedT.sub, mats.Length - 1)] : FleshMat(0, 0.03f), FleshMat(0, 0.03f) };
                OwnedMesh.OwnRenderer(go);
                if (!mpb.isEmpty) mr.SetPropertyBlock(mpb, 0);
                Vector3 com = Vector3.zero; for (int i = 0; i < nf; i++) com += lv[i]; com /= Mathf.Max(1, nf);
                var sw = go.AddComponent<FlapSwing>();
                sw.Axis = go.transform.InverseTransformDirection(axisW).normalized;
                sw.Com = com;
                sw.A = UnityEngine.Random.Range(1.7f, 2.4f); sw.W = UnityEngine.Random.Range(0.5f, 2f);
                b.Made.Add(go);
                made++;
            }
            return made;
        }

        static long Key(int a, int b, int c) => ((long)a << 42) | ((long)b << 21) | (long)c;

        internal static int KnockGear(Player p, GoreBody b, Transform head, Vector3 dir, Vector3 n, float power)
        {
            var skins = new HashSet<Renderer>(Skins(p, false), Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
            var groups = new Dictionary<Transform, List<Renderer>>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
            var names = new List<string>();
            Vector3 hc = head.position + n * 0.06f;
            foreach (var r in ((Component)p).GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r.forceRenderingOff || skins.Contains(r)) continue;
                if (!(r.Is<MeshRenderer>()) && !(r.Is<SkinnedMeshRenderer>())) continue;
                if (Ours(r.transform)) continue;
                string ln = r.name.ToLowerInvariant();
                if (ln.Contains("eye") || ln.Contains("teeth") || ln.Contains("tongue") || ln.Contains("jaw")) continue;
                Transform key = null;
                if (r.transform.IsChildOf(head) && r.transform != head)
                {
                    key = r.transform;
                    while (key.parent != null && key.parent != head) key = key.parent;
                }
                else if (r.As<SkinnedMeshRenderer>() is SkinnedMeshRenderer sk && Gear(sk.name) && (sk.bounds.center - hc).magnitude < 0.16f && sk.bounds.extents.magnitude < 0.22f) key = sk.transform;
                if (key == null) continue;
                if (!groups.TryGetValue(key, out var l)) groups[key] = l = new List<Renderer>();
                l.Add(r);
            }
            int flew = 0;
            var mpb = new MaterialPropertyBlock();
            foreach (var kv in groups)
            {
                var skip = new HashSet<Renderer>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
                foreach (var lg in kv.Key.GetComponentsInChildren<LODGroup>(true))
                {
                    var lods = lg.GetLODs();
                    for (int i = 1; i < lods.Length; i++) foreach (var lr in lods[i].renderers) if (lr != null) skip.Add(lr);
                }
                var go = new GameObject("Gore flying gear");
                go.transform.SetPositionAndRotation(head.position, head.rotation);
                var w2l = go.transform.worldToLocalMatrix;
                bool any = false; Bounds bb = new Bounds();
                foreach (var r in kv.Value)
                {
                    if (skip.Contains(r) || !r.enabled || !r.gameObject.activeInHierarchy) { HiddenGear.Hide(r, ((Component)p).transform); continue; }
                    Mesh mesh; Matrix4x4 world;
                    bool baked = false;
                    if (r.As<SkinnedMeshRenderer>() is SkinnedMeshRenderer s) { mesh = new Mesh(); s.BakeMesh(mesh, true); baked = true; world = Matrix4x4.TRS(s.transform.position, s.transform.rotation, Vector3.one); }
                    else { var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; mesh = mf.sharedMesh; world = r.transform.localToWorldMatrix; }
                    var local = w2l * world;
                    var c = new GameObject(r.name);
                    c.transform.SetParent(go.transform, false);
                    c.transform.localPosition = local.GetColumn(3);
                    c.transform.localRotation = local.rotation;
                    c.transform.localScale = local.lossyScale;
                    c.AddComponent<MeshFilter>().sharedMesh = mesh;
                    if (baked) OwnedMesh.Own(c, mesh);
                    var mr = c.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = r.sharedMaterials;
                    BodyCopy.Lend(r.sharedMaterials);
                    r.GetPropertyBlock(mpb); BodyCopy.Clean(mpb); if (!mpb.isEmpty) mr.SetPropertyBlock(mpb);
                    var mb = mesh.bounds;
                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                        Vector3 lc = local.MultiplyPoint3x4(corner);
                        if (!any) { bb = new Bounds(lc, Vector3.zero); any = true; } else bb.Encapsulate(lc);
                    }
                    HiddenGear.Hide(r, ((Component)p).transform);
                    names.Add(r.name);
                }
                if (!any) { Object.Destroy(go); continue; }
                var box = go.AddComponent<BoxCollider>();
                box.center = bb.center; box.size = Vector3.Max(bb.size * 0.85f, Vector3.one * 0.03f);
                var rb = go.AddComponent<Rigidbody>();
                GamePhysics.Add(rb);
                rb.mass = 1.2f; rb.drag = 0.1f; rb.angularDrag = 0.4f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.velocity = (n * 0.7f + dir.normalized * 0.6f + Vector3.up * 0.4f + Random.insideUnitSphere * 0.25f).normalized * Random.Range(2.5f, 4.5f) * Mathf.Clamp(power, 0.8f, 1.4f);
                rb.angularVelocity = Random.insideUnitSphere * 10f;
                foreach (var col in ((Component)p).GetComponentsInChildren<Collider>()) if (col != null && col.enabled) Physics.IgnoreCollision(box, col);
                Object.Destroy(go, Plugin.GibLife.Value);
                flew++;
            }
            if (names.Count > 0) Plugin.Detail($"[Gore] head gear knocked off: {string.Join(", ", names)}");
            return flew;
        }

        static bool Ours(Transform t)
        {
            for (var x = t; x != null; x = x.parent) if (x.name.StartsWith("Gore")) return true;
            return false;
        }
    }

    internal sealed class FlapSwing : MonoBehaviour
    {
        public FlapSwing(System.IntPtr p) : base(p) { }
        public Vector3 Axis, Com;
        public float W, A;
        Quaternion rest; Vector3 lastP, lastV; bool has;

        void Start() { rest = transform.localRotation; }

        void Update()
        {
            var par = transform.parent;
            if (par == null) { enabled = false; return; }
            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.04f);
            Vector3 p = transform.position;
            Vector3 v = has ? (p - lastP) / dt : Vector3.zero;
            Vector3 acc = has ? Vector3.ClampMagnitude((v - lastV) / dt, 40f) : Vector3.zero;
            lastP = p; lastV = v; has = true;
            Vector3 g = Physics.gravity - acc;
            Quaternion baseW = par.rotation * rest;
            Vector3 axisW = baseW * Axis;
            Vector3 comW = baseW * (Quaternion.AngleAxis(A * Mathf.Rad2Deg, Axis) * Com);
            float tau = Vector3.Dot(Vector3.Cross(comW, g), axisW) / Mathf.Max(Com.sqrMagnitude, 1e-4f);
            W += (tau - 2.5f * W) * dt;
            A += W * dt;
            if (A < 1.0f) { A = 1.0f; W = -W * 0.2f; }
            if (A > 3f) { A = 3f; W = -W * 0.2f; }
            transform.localRotation = rest * Quaternion.AngleAxis(A * Mathf.Rad2Deg, Axis);
        }
    }
}
