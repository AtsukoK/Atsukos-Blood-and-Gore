using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // A head burst that takes part of the head away (2026-12-05, user: "the head is still mostly intact"):
    //  - the game's own head model (face, scalp, hair, beard) loses a big ragged piece on the side the round came out, tilted up (the top
    //    and back of the skull go, the jaw stays); a torn bowl is fitted into the opening, drawn with the solid head's layer field
    //    (scalp at its rim, the skull's ring, brain inside), so the opening is filled and never see-through
    //  - a few torn flaps of the scalp stay hanging at the edge and swing with the body (FlapSwing)
    //  - helmets / caps / masks / headsets fly off whole (a copy of what is drawn flies, the real one is hidden)
    //  - the ragdoll's head snaps back along the round
    //  - a cone of blood, mist and fast bits sprays out behind
    internal static partial class Head
    {
        internal static float Punch = 1f;
        // 1.2.60: dynamic blowouts (the dynamic head + the setting); BlowShare >= 0: the share the next burst takes (set round Chunks)
        internal static float BlowShare = -1f;
        internal static bool Blowouts => HeadMorph.On && Plugin.HeadBlowouts.Value;
        internal static float MaxShare => Mathf.Clamp(1f - Plugin.HeadBlowLeast.Value, 0.1f, 0.92f);
        internal static float ShareOf(float punch) => Mathf.Clamp((0.2f + 0.45f * (punch - 1f)) * Plugin.HeadBlowAmt.Value, 0.12f, MaxShare);
        internal static Vector3 BlowCentre, BlowAxis; internal static float BlowR, BlowHoleR;   // the last blow: the skull's middle, out of the opening, the head's radius there   // the last head shot's punch (Shots.Punch): 1 = a 5.45 rifle round
        // returns false if nothing could be cut (then the caller does the old burst only); hole: the middle of the opening, n: out of it
        internal static bool Blow(Player p, GoreBody b, Transform head, Vector3 at, Vector3 dir, Vector3 outN, float power, out Vector3 hole, out Vector3 n)
        {
            hole = at; n = outN;
            if (!Plugin.HeadBlowOff.Value) return false;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Axes(head, out var fwd, out var up);
            Vector3 centre = head.position + up * Plugin.SkullUp.Value + fwd * Plugin.SkullForward.Value;
            // the exit side, tilted up: the top / back of the skull goes, never the jaw
            Vector3 side = Vector3.ProjectOnPlane(outN, up);
            n = (side.normalized * 0.75f + up * 0.85f).normalized;
            if (side.sqrMagnitude < 1e-4f) n = up;
            float r = Plugin.HeadBlowSize.Value * Mathf.Lerp(0.92f, 1.1f, Mathf.InverseLerp(0.8f, 1.6f, power)) * Mathf.Clamp(0.75f + 0.25f * Punch, 0.85f, 1.25f);   // 0.8.4: bigger rounds take more
            // 1.2.49 the dynamic head: the burst is one more (big) hit on it, from inside out
            bool morph = false; int cut = 0;
            // 1.2.60 (user): a dynamic blowout: the side the round came out is blown away (a share by the round), weak parts tear off / hang
            if (Blowouts)
            {
                float share = BlowShare >= 0f ? BlowShare : ShareOf(Punch);
                HeadShape.BowlY = Plugin.HeadBlowBowl.Value ? 0.125f : 0f; HeadShape.BowlPart = Plugin.HeadBlowBowl.Value ? 0.2f : 2f; HeadShape.ThinHangs = !Plugin.HeadBlowBowl.Value;   // 1.2.62 (off = 1.2.60 rules)
                var req = HeadShape.BlowRequest(HeadMorph.PointIn(head, at - dir.normalized * 0.12f), HeadMorph.DirIn(head, dir), Mathf.Clamp(Punch, 1f, 2.5f), share, Random.Range(1, 1 << 23), HeadMorph.DirIn(head, Vector3.down));
                morph = HeadMorph.Add(p, b, head, new[] { req });
                if (morph) { n = (dir.normalized * 0.8f + up * 0.2f).normalized; r = 0.06f + 0.07f * share; }
                if (morph) Plugin.Detail($"[Gore] head BLOWOUT on {p.Profile?.Nickname}: {share * 100f:0}% of the head, power {Punch:0.00}");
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
                if (!Cutter.BlowSkin(p, b, head, centre + n * 0.09f, n, r, out hole, out cut)) return false;
                Cutter.BlowBowl(b, head, hole, n, r, CoreMatrix(b, head, fwd, up), centre);
            }
            BlowHoleR = r;   // 0.9.2: the opening's radius, for Blood Flow's pour (Blood.Bowl)
            BlowCentre = centre; BlowR = Mathf.Max(0.04f, (hole - centre).magnitude); BlowAxis = BlowR > 0.04f ? (hole - centre).normalized : n;
            int flaps = !morph && Plugin.HeadFlaps.Value > 0 ? Cutter.LastFlaps(b, head, hole, n, r, Plugin.HeadFlaps.Value) : 0;
            int gear = Plugin.HeadGearOff.Value ? Cutter.KnockGear(p, b, head, dir, n, power) : 0;
            if (Plugin.HeadSnap.Value > 0f) Snap(head, ((dir.normalized * 0.8f + n * 0.3f).normalized * 4f * Plugin.HeadSnap.Value * Mathf.Clamp(power, 0.8f, 1.5f)));
            BackSpray(hole, dir.normalized, n, power, ((Component)p).transform);
            Plugin.Detail($"[Gore] head BLOWN on {p.Profile?.Nickname}: r {r:0.000}, triangles out {cut}, flaps {flaps}, gear off {gear}, took {sw.Elapsed.TotalMilliseconds:0.0} ms");
            return true;
        }

        // the solid head's layer field space (what GoreHead.shader reads from uv0.xy + uv1.x) for a point in the world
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
            // fast bits that reach the wall behind (each leaves its mark and slides)
            // (0.8.7, user: not too many brain / bone bits) 2 brain, 2 skull bits, 2 meat
            for (int i = 0; i < 6; i++)
            {
                var kind = i < 2 ? Gibs.Kind.Brain : i < 4 ? Gibs.Kind.Bone : Gibs.Kind.Meat;
                Vector3 v = (main + Random.insideUnitSphere * 0.35f).normalized * Random.Range(5f, 8.5f) * Mathf.Clamp(power, 0.8f, 1.4f);
                Vector3 at = from + Random.insideUnitSphere * 0.03f;
                if (kind == Gibs.Kind.Bone) { Head.SkullBit(at, v); continue; }
                Gibs.Spawn(kind, at, v, kind == Gibs.Kind.Brain ? Random.Range(0.3f, 0.5f) : Random.Range(0.25f, 0.4f));
            }
        }

        // ---- the head snapping back: a push on the ragdoll's head (it may only become a ragdoll a moment after death: tried a few times)
        sealed class SnapJob { public Transform Head; public Vector3 V; public float Due; public int Tries; }
        static readonly List<SnapJob> snaps = new List<SnapJob>();
        static int snapLogs;

        static void Snap(Transform head, Vector3 v) { if (head != null && snaps.Count < 16) snaps.Add(new SnapJob { Head = head, V = v, Due = Time.time }); }

        // 1.0.81: the whole-head-explode shove: on the chest part (the ragdoll part holding the neck), pushed at the top of the neck so
        // the torso tips back; the part below it (spine / pelvis) gets a third so the body goes along instead of only folding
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
                    rb.AddForceAtPosition(s.V * rb.mass, s.Neck.TransformPoint(s.LocalAt), ForceMode.Impulse);
                    var below = rb.transform.parent != null ? rb.transform.parent.GetComponentInParent<Rigidbody>() : null;
                    if (below != null && !below.isKinematic) below.AddForce(s.V * 0.35f, ForceMode.VelocityChange);
                    Ragdolls.Pushed(rb.GetComponentInParent<EFT.Interactive.Corpse>());   // Fika: not pulled back to the host's copy
                    if (shoveLogs++ < 6) Plugin.Detail($"[Gore] head explode shove: {rb.name} {s.V.magnitude:0.0} m/s{(below != null ? ", " + below.name + " too" : "")}");
                    shoves.RemoveAt(i);
                }
                else if (++s.Tries < 10) s.Due = now + 0.08f;   // not a ragdoll yet (dies this frame)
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
        // the last blow's skin: which triangles each head skin lost (for the flaps)
        static SkinnedMeshRenderer blowSkin; static Mesh blowMesh; static List<int[]> blowBefore;
        static readonly List<Vector3> blowFit = new List<Vector3>(), blowEdge = new List<Vector3>();
        static HashSet<long> blowGone;   // 1.1.14: the triangles a shader hole hides (the mesh keeps them all), for the flaps

        // the head's skins lose the ragged ball (centre: the skin along n through 'aim', radius r); returns the skin point there
        internal static bool BlowSkin(Player p, GoreBody b, Transform head, Vector3 aim, Vector3 n, float r, out Vector3 sp, out int cut)
        {
            sp = aim; cut = 0; blowSkin = null; blowMesh = null; blowBefore = null; blowGone = null; blowFit.Clear(); blowEdge.Clear();
            // the triangles before (to find what went), for the head's own skins only (not gear)
            var before = new Dictionary<SkinnedMeshRenderer, (Mesh m, List<int[]> t, int count)>();
            // 1.1.14: skins the shader will hole keep their mesh: no copy, the hole is told by the hole count
            var shaderSkins = new Dictionary<SkinnedMeshRenderer, int>();
            foreach (var s in Skins(p, false))
            {
                if (s.bounds.SqrDistance(aim) > 0.3f * 0.3f) continue;
                if (Plugin.HeadShaderCuts.Value && BodyCopy.HolesOn && BodyCopy.WouldSwap(s) && s.sharedMesh != null && s.sharedMesh.isReadable) { shaderSkins[s] = BodyCopy.HolesOf(s); continue; }
                var m = Own(b, s);
                if (m == null) continue;
                var tl = new List<int[]>(); int c = 0;
                for (int k = 0; k < m.subMeshCount; k++) { var t = m.GetTriangles(k); tl.Add(t); c += t.Length / 3; }
                before[s] = (m, tl, c);
            }
            if (before.Count == 0 && shaderSkins.Count == 0) return false;
            sp = Hole(p, aim, n, head, r, false, 0.014f, 0.1f, true, false);
            if (shaderSkins.Count > 0) ShaderBlow(aim, n, r, shaderSkins, ref sp, ref cut);
            int most = 0;
            foreach (var kv in before)
            {
                int now = 0;
                for (int k = 0; k < kv.Value.m.subMeshCount; k++) now += kv.Value.m.GetTriangles(k).Length / 3;
                int gone = kv.Value.count - now;
                cut += gone;
                if (gone > 0)
                {
                    // the skin round the opening as it is drawn now; and what is left of it near the opening (where the torn edge is)
                    var bw = Baked(kv.Key);
                    float reach2 = (2.6f * r) * (2.6f * r);
                    foreach (var w in bw) if ((w - sp).sqrMagnitude < reach2) blowFit.Add(w);
                    for (int k = 0; k < kv.Value.m.subMeshCount; k++)
                    {
                        var t = kv.Value.m.GetTriangles(k);
                        foreach (int vi in t) if (vi < bw.Length && (bw[vi] - sp).sqrMagnitude < reach2) blowEdge.Add(bw[vi]);
                    }
                }
                if (gone > most) { most = gone; blowSkin = kv.Key; blowMesh = kv.Value.m; blowBefore = kv.Value.t; blowGone = null; }
            }
            return cut > 0;
        }

        // 1.1.14: the blow on skins drawn by the own body shader: the mesh stays whole, the hole is a capsule from the aim point in along
        // -n (BodyCopy.TryHole). What it hides is worked out here the same way, so the bowl (fit + torn edge) and the flaps get what the
        // mesh cut gave them before. sp: the outermost skin point on the shot line (the mesh cut found it by its surface search).
        static void ShaderBlow(Vector3 aim, Vector3 n, float r, Dictionary<SkinnedMeshRenderer, int> skins, ref Vector3 sp, ref int cut)
        {
            int most = 0; float spOut = float.MinValue; bool spSet = false;
            Vector3 a = aim, bEnd = aim - n * Mathf.Max(0.03f, r * 0.8f);
            float hr = r * 0.95f, reach2 = (2.6f * r) * (2.6f * r), line2 = Mathf.Max(r * 0.6f, 0.012f); line2 *= line2;
            foreach (var kv in skins)
            {
                var s = kv.Key;
                if (BodyCopy.HolesOf(s) <= kv.Value) continue;   // this one got no hole (not reached, or not swapped)
                var bw = Baked(s);
                var m = s.sharedMesh;
                if (bw == null || m == null || bw.Length != m.vertexCount) continue;
                // which vertices lie inside the hole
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
                    var t = m.GetTriangles(k); tl.Add(t);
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
                // the torn edge: what is still drawn near the opening
                for (int i = 0; i < bw.Length; i++)
                {
                    if ((bw[i] - aim).sqrMagnitude >= reach2 * 4f) continue;
                    blowFit.Add(bw[i]);
                    if (!inside[i]) blowEdge.Add(bw[i]);
                }
                if (gone > most) { most = gone; blowSkin = s; blowMesh = m; blowBefore = tl; blowGone = goneSet; }
            }
            // fit / edge were gathered round the aim point, the bowl wants them round the skin point: keep the old reach there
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

        // the torn bowl in the opening, drawn with the solid head's layers (core: world -> the layer field's space)
        // (0.8.1, user + video 2026-12-05: the 0.8.0 bowl was a flat disc laid over the opening, so the head kept its whole round
        // outline (a red dome) and the disc's edge stuck out in spikes where the head curved away under it.) Now every vertex is placed
        // round the head's middle c: the lip follows the torn edge of what is left of the skin (sector by sector, from blowEdge) and
        // lies on the head's surface (blowFit), then the wall drops straight in through scalp and skull and the bowl goes down to
        // below the head's middle: a real hollow, the outline of the head is gone there.
        internal static void BlowBowl(GoreBody b, Transform head, Vector3 sp, Vector3 n, float r, Matrix4x4 core, Vector3 c)
        {
            float seed = UnityEngine.Random.Range(1f, 90f);
            var go = new GameObject("Gore blown head");
            go.transform.SetParent(head, false);
            go.transform.position = sp;
            go.transform.rotation = Quaternion.LookRotation(n);
            const int segs = 40, rings = 10;
            var mesh = GoreMesh.Bowl(r, r * 0.5f, seed, segs, rings);   // for its triangles only: every vertex is placed again here
            var v = mesh.vertices;
            int row = segs + 1;
            Vector3 a = sp - c; float headR = a.magnitude;
            if (headR < 0.03f) { a = n; headR = 0.09f; } else a /= headR;
            Vector3 e1 = Vector3.Cross(a, Mathf.Abs(a.y) > 0.9f ? Vector3.right : Vector3.up).normalized, e2 = Vector3.Cross(a, e1);

            // the skin's surface: directions from c and how far out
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
                if (b1 < 0.97f) return headR;                              // nothing near that way: a round head
                return (r1 * 3f + r2 * 2f + r3) / 6f;
            }

            // the torn edge: the least angle off the axis of what is left of the skin, per sector round it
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
                hi[s] = Mathf.Max(l, Mathf.Max(m0, rr));                  // the lip reaches past the farthest bit of the edge near it
            }

            // rings 0-2: the lip on the skin round the torn edge, then the wall straight in; the rest: the hollow down to B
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
                    v[i] = go.transform.InverseTransformPoint(P);
                }
            mesh.vertices = v;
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
            OwnedMesh.OwnRenderer(go);   // 1.2.84
            b.Made.Add(go);
        }

        // torn flaps of the scalp hanging at the opening's edge: pieces of what the blow took out of the skin, put back hinged at the edge
        internal static int LastFlaps(GoreBody b, Transform head, Vector3 sp, Vector3 n, float r, int count)
        {
            var s = blowSkin; var m = blowMesh;
            if (s == null || m == null || blowBefore == null) return 0;
            if (bake == null) bake = new Mesh();
            s.BakeMesh(bake, true);
            var bv = bake.vertices; var bn = bake.normals; var bt = bake.tangents;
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
                    var at = m.GetTriangles(k);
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
            BodyCopy.Clean(mpb);   // 1.1.14: the flap is drawn whole (the body's holes would clip it)
            for (int tries = 0; tries < count * 5 && made < count && cand.Count > 6; tries++)
            {
                var seedT = cand[UnityEngine.Random.Range(0, cand.Count)];
                float reach = UnityEngine.Random.Range(0.025f, 0.04f);
                var tris = new List<(int a, int b, int c)>();
                for (int i = cand.Count - 1; i >= 0; i--)
                    if (cand[i].sub == seedT.sub && (cand[i].mid - seedT.mid).sqrMagnitude < reach * reach) { tris.Add((cand[i].a, cand[i].b, cand[i].c)); cand.RemoveAt(i); }
                if (tris.Count < 6) continue;
                // the hinge: the flap's corner farthest from the opening's middle (at the torn edge)
                Vector3 hp = sp; float hd = -1f;
                foreach (var t in tris) foreach (int vi in new[] { t.a, t.b, t.c }) { float d = (bv[vi] - sp).sqrMagnitude; if (d > hd) { hd = d; hp = bv[vi]; } }
                Vector3 radial = Vector3.ProjectOnPlane(hp - sp, n);
                if (radial.sqrMagnitude < 1e-6f) continue;
                Vector3 axisW = Vector3.Cross(n, radial.normalized).normalized;
                var go = new GameObject("Gore scalp flap");
                go.transform.SetParent(head, false);
                go.transform.position = hp;
                go.transform.rotation = head.rotation;
                var map = new Dictionary<int, int>();
                var lv = new List<Vector3>(); var ln = new List<Vector3>(); var lt = new List<Vector4>(); var lu = new List<Vector2>();
                var front = new List<int>();
                foreach (var t in tris)
                    foreach (int vi in new[] { t.a, t.b, t.c })
                    {
                        if (!map.TryGetValue(vi, out int ni))
                        {
                            ni = lv.Count; map[vi] = ni;
                            lv.Add(go.transform.InverseTransformPoint(bv[vi]));
                            ln.Add(vi < bn.Length ? go.transform.InverseTransformDirection(bn[vi]).normalized : Vector3.up);
                            if (vi < bt.Length) { Vector3 tw = go.transform.InverseTransformDirection(rot * (Vector3)bt[vi]).normalized; lt.Add(new Vector4(tw.x, tw.y, tw.z, bt[vi].w)); } else lt.Add(new Vector4(1, 0, 0, 1));
                            lu.Add(vi < uv.Count ? uv[vi] : Vector2.zero);
                        }
                        front.Add(ni);
                    }
                // the back of the flap: torn flesh (the skin is drawn one-sided)
                int nf = lv.Count;
                var back = new List<int>();
                for (int i = 0; i < nf; i++) { lv.Add(lv[i] - ln[i] * 0.0015f); ln.Add(-ln[i]); lt.Add(lt[i]); lu.Add(new Vector2(0.3f, UnityEngine.Random.value)); }
                for (int i = 0; i < front.Count; i += 3) { back.Add(front[i] + nf); back.Add(front[i + 2] + nf); back.Add(front[i + 1] + nf); }
                var fm = new Mesh { name = "Gore scalp flap" };
                fm.SetVertices(lv); fm.SetNormals(ln); fm.SetTangents(lt); fm.SetUVs(0, lu);
                fm.subMeshCount = 2; fm.SetTriangles(front, 0); fm.SetTriangles(back, 1);
                fm.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh = fm;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = new[] { mats.Length > 0 ? mats[Mathf.Min(seedT.sub, mats.Length - 1)] : FleshMat(0, 0.03f), FleshMat(0, 0.03f) };
                OwnedMesh.OwnRenderer(go);   // 1.2.84
                if (!mpb.isEmpty) mr.SetPropertyBlock(mpb, 0);
                Vector3 com = Vector3.zero; for (int i = 0; i < nf; i++) com += lv[i]; com /= Mathf.Max(1, nf);
                var sw = go.AddComponent<FlapSwing>();
                sw.Axis = go.transform.InverseTransformDirection(axisW).normalized;
                sw.Com = com;
                sw.A = UnityEngine.Random.Range(1.7f, 2.4f); sw.W = UnityEngine.Random.Range(0.5f, 2f);   // 0.8.1: starts folded out over the torn edge (lying flat they covered the opening), then it hangs
                b.Made.Add(go);
                made++;
            }
            return made;
        }

        static long Key(int a, int b, int c) => ((long)a << 42) | ((long)b << 21) | (long)c;

        // helmets, caps, masks, glasses, headsets: what is drawn of them flies off whole (copied), the real ones are hidden
        internal static int KnockGear(Player p, GoreBody b, Transform head, Vector3 dir, Vector3 n, float power)
        {
            var skins = new HashSet<Renderer>(Skins(p, false));
            var groups = new Dictionary<Transform, List<Renderer>>();
            var names = new List<string>();
            Vector3 hc = head.position + n * 0.06f;
            // 1.2.88 (user: a blown-off helmet is back on the head up close, gone far away): the game shows one level of detail of a
            // gear piece at a time (the others inactive); only the one shown at the hit was hidden. Now every level is taken (and hidden),
            // only the shown one is copied into the flying piece.
            foreach (var r in ((Component)p).GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r.forceRenderingOff || skins.Contains(r)) continue;
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                if (Ours(r.transform)) continue;
                string ln = r.name.ToLowerInvariant();
                if (ln.Contains("eye") || ln.Contains("teeth") || ln.Contains("tongue") || ln.Contains("jaw")) continue;   // the body's own bits
                Transform key = null;
                if (r.transform.IsChildOf(head) && r.transform != head)
                {
                    key = r.transform;
                    while (key.parent != null && key.parent != head) key = key.parent;
                }
                else if (r is SkinnedMeshRenderer sk && Gear(sk.name) && (sk.bounds.center - hc).magnitude < 0.16f && sk.bounds.extents.magnitude < 0.22f) key = sk.transform;
                if (key == null) continue;
                if (!groups.TryGetValue(key, out var l)) groups[key] = l = new List<Renderer>();
                l.Add(r);
            }
            int flew = 0;
            var mpb = new MaterialPropertyBlock();
            foreach (var kv in groups)
            {
                // only the closest level of detail (the others would be drawn on top of it)
                var skip = new HashSet<Renderer>();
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
                    if (skip.Contains(r) || !r.enabled || !r.gameObject.activeInHierarchy) { HiddenGear.Hide(r, ((Component)p).transform); continue; }   // 1.2.88: other levels: hidden, not copied
                    Mesh mesh; Matrix4x4 world;
                    bool baked = false;
                    if (r is SkinnedMeshRenderer s) { mesh = new Mesh(); s.BakeMesh(mesh, true); baked = true; world = Matrix4x4.TRS(s.transform.position, s.transform.rotation, Vector3.one); }
                    else { var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue; mesh = mf.sharedMesh; world = r.transform.localToWorldMatrix; }
                    var local = w2l * world;
                    var c = new GameObject(r.name);
                    c.transform.SetParent(go.transform, false);
                    c.transform.localPosition = local.GetColumn(3);
                    c.transform.localRotation = local.rotation;
                    c.transform.localScale = local.lossyScale;
                    c.AddComponent<MeshFilter>().sharedMesh = mesh;
                    if (baked) OwnedMesh.Own(c, mesh);   // 1.0.79: the baked copy is ours, freed with it (a plain gear mesh is the game's)
                    var mr = c.AddComponent<MeshRenderer>();
                    mr.sharedMaterials = r.sharedMaterials;
                    BodyCopy.Lend(r.sharedMaterials);   // 1.2.86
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
                GamePhysics.Add(rb);   // 1.3.0.9
                rb.mass = 1.2f; rb.drag = 0.1f; rb.angularDrag = 0.4f;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.velocity = (n * 0.7f + dir.normalized * 0.6f + Vector3.up * 0.4f + Random.insideUnitSphere * 0.25f).normalized * Random.Range(2.5f, 4.5f) * Mathf.Clamp(power, 0.8f, 1.4f);
                rb.angularVelocity = Random.insideUnitSphere * 10f;
                // it should not catch on the body it came off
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

    // a flap hinged at one edge: gravity (and the body's own moves) swing it about the hinge, damped
    internal sealed class FlapSwing : MonoBehaviour
    {
        public Vector3 Axis, Com;     // in this object's own space at rest (Com: from the hinge)
        public float W, A;            // rad/s, rad (0 = where it was on the head; + = peeled up and out)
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
            if (A < 1.0f) { A = 1.0f; W = -W * 0.2f; }   // never back over the opening (0.8.1)
            if (A > 3f) { A = 3f; W = -W * 0.2f; }
            transform.localRotation = rest * Quaternion.AngleAxis(A * Mathf.Rad2Deg, Axis);
        }
    }
}
