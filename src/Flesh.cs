using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // Layered flesh wounds (Dead Island 2 style, 2026-12-04, Shaders/BloodFlesh.shader): every hit on a body adds a blob to the patch
    // there, or deepens the one it lands on; the shader draws soaked cloth, torn skin, muscle and the ribs / gut / bone as the blobs
    // grow. Nothing is cut out of the body, so nothing can be seen through. A patch is a decal box on the hit bone that follows it.
    internal sealed class FleshPatch
    {
        public Transform Bone;
        public Vector3 LP, LN, LAlong;
        public int Kind;                                   // 0 limb, 1 chest, 2 belly, 3 neck (the spine in it), 4 head
        public readonly Vector2[] C = new Vector2[4];      // blob middles round LP, in the patch's frame (x right, y along), m
        public readonly float[] S = new float[4];          // blob strengths (0 = none)
        public float First, Last, Seed, NextMove;
        public int Slot = -1, Id;
        public Vector3 LastP, LastN;
        // 1.2.64 (user: wounds slid on bent ragdolls): near a joint also held on the bone across it (Bone2, W 0..0.5), see BodyCopy.Anchor
        public Transform Bone2; public Vector3 LP2, LN2, LAlong2; public float W;
        bool Two => W > 0f && Bone2 != null;
        public Vector3 Pos => Two ? Vector3.Lerp(Bone.TransformPoint(LP), Bone2.TransformPoint(LP2), W) : Bone.TransformPoint(LP);
        public Vector3 Nrm => (Two ? Vector3.Lerp(Bone.TransformDirection(LN), Bone2.TransformDirection(LN2), W) : Bone.TransformDirection(LN)).normalized;
        public Vector3 AlongW => Two ? Vector3.Lerp(Bone.TransformDirection(LAlong), Bone2.TransformDirection(LAlong2), W) : Bone.TransformDirection(LAlong);
    }

    internal static class Flesh
    {
        internal static int Made, Deepened;
        const float Unit = 0.022f;                         // as _Unit in the shader
        const float MaxS = 6.5f;                           // deepest a blob gets (past the ribs: the dark inside, 2026-12-05)
        const int MaxPatches = 32;                         // per body; past it hits go on the nearest patch (12 + dropping the oldest made wounds vanish)

        // a hit at pos (normal n) on bone; strength ~0.6 .. 2
        internal static void Hit(Body b, Player p, Transform bone, Vector3 pos, Vector3 n, float strength, EBodyPart part, bool exit, bool neck = false)
        {
            if (!Plugin.FleshWounds.Value || World.Flesh == null || b == null || bone == null) return;
            bool head = part == EBodyPart.Head && !neck;     // the neck counts as the head in the game (2026-12-05)
            if (head && !Plugin.HeadWounds.Value) return;  // off: Atsuko's Gore's solid head draws heads
            if (head && Atsuko.Gore.HeadMorph.Has(p)) return;   // 1.2.49: this head is damaged for real, nothing painted on it
            if (Bodies.InOpening(b, pos)) return;          // 1.0.8: inside one of Gore's real torso openings: the real insides show
            if (head) strength *= 1.4f;                    // heads open up sooner (skull after ~2 hits in one place, brain after ~3)
            n = n.normalized;
            float s0 = Mathf.Clamp((exit ? 1.1f : 0.8f) * strength, 0.45f, 2.1f) * Plugin.FleshAmount.Value;   // 0.12.7: wider (was 0.6-1.4): pistol vs .338 shows

            // the patch it lands on: the nearest one facing the same way whose blobs reach near the hit
            FleshPatch best = null; float bd = float.MaxValue; Vector2 bl = Vector2.zero;
            foreach (var f in b.F)
            {
                if (f.Bone == null) continue;
                if (Vector3.Dot(f.Nrm, n) < 0.35f) continue;
                Frame(f, out var c, out var fn, out var right, out var along);
                Vector3 d = pos - c;
                if (Mathf.Abs(Vector3.Dot(d, fn)) > 0.06f) continue;
                var l = new Vector2(Vector3.Dot(d, right), Vector3.Dot(d, along));
                if (l.magnitude > 0.12f) continue;
                if (l.magnitude < bd) { bd = l.magnitude; best = f; bl = l; }
            }
            if (best != null)
            {
                int near = -1, free = -1; float nd = float.MaxValue;
                for (int k = 0; k < 4; k++)
                {
                    if (best.S[k] <= 0f) { if (free < 0) free = k; continue; }
                    float d = (best.C[k] - bl).magnitude;
                    if (d < nd) { nd = d; near = k; }
                }
                if (near >= 0 && (nd < 0.022f || free < 0))
                {
                    // on a blob already: deeper (and a little wider), its middle drawn a bit towards the hit
                    best.S[near] = Mathf.Min(best.S[near] + 0.55f * Mathf.Clamp(strength, 0.45f, 2.2f) * Plugin.FleshAmount.Value, MaxS);
                    best.C[near] = Vector2.Lerp(best.C[near], bl, 0.25f);
                }
                else { best.C[free] = bl; best.S[free] = s0; }
                best.Last = Time.time;
                Put(best);
                Deepened++;
                return;
            }

            // a new patch: its frame down the body (the spine for the chest / belly, the bone for a limb)
            Vector3 alongW = Along(p, bone, part, neck || head);
            alongW = Vector3.ProjectOnPlane(alongW, n);
            if (alongW.sqrMagnitude < 1e-4f) alongW = Vector3.ProjectOnPlane(Vector3.down, n);
            if (alongW.sqrMagnitude < 1e-4f) alongW = Vector3.Cross(n, Vector3.right);
            alongW.Normalize();
            var np = new FleshPatch
            {
                Bone = bone, LP = bone.InverseTransformPoint(pos), LN = bone.InverseTransformDirection(n), LAlong = bone.InverseTransformDirection(alongW),
                Kind = head ? 4 : neck ? 3 : part == EBodyPart.Chest ? 1 : part == EBodyPart.Stomach ? 2 : 0,
                First = Time.time, Last = Time.time, Seed = Random.Range(1f, 90f), Id = World.NewId()
            };
            np.S[0] = s0;
            // 1.2.64: held on the bone the skin there follows (+ the one across a nearby joint); heads and necks stay on their bone
            if (!head && !neck && p != null)
            {
                try
                {
                    if (Atsuko.Gore.BodyCopy.Anchor(((Component)p).transform, pos, out var a1, out var a2, out float aw) && a1 != null)
                    {
                        np.Bone = a1; np.LP = a1.InverseTransformPoint(pos); np.LN = a1.InverseTransformDirection(n); np.LAlong = a1.InverseTransformDirection(alongW);
                        if (a2 != null && aw > 0f) { np.Bone2 = a2; np.W = aw; np.LP2 = a2.InverseTransformPoint(pos); np.LN2 = a2.InverseTransformDirection(n); np.LAlong2 = a2.InverseTransformDirection(alongW); }
                    }
                }
                catch { }
            }
            if (b.F.Count >= MaxPatches)
            {
                // full: never drop a wound, the hit goes on the nearest patch's nearest blob instead
                FleshPatch nf = null; float nd2 = float.MaxValue;
                foreach (var f in b.F) { if (f.Bone == null) continue; float d2 = (f.Pos - pos).sqrMagnitude; if (d2 < nd2) { nd2 = d2; nf = f; } }
                if (nf != null)
                {
                    int k0 = 0; float kd = float.MaxValue;
                    Frame(nf, out var c0, out _, out var r0, out var a0);
                    var l0 = new Vector2(Vector3.Dot(pos - c0, r0), Vector3.Dot(pos - c0, a0));
                    for (int k = 0; k < 4; k++) { if (nf.S[k] <= 0f) { k0 = k; kd = -1; break; } float d = (nf.C[k] - l0).magnitude; if (d < kd) { kd = d; k0 = k; } }
                    if (kd < 0f) { nf.C[k0] = Vector2.ClampMagnitude(l0, 0.12f); nf.S[k0] = s0; }
                    else nf.S[k0] = Mathf.Min(nf.S[k0] + 0.3f * Plugin.FleshAmount.Value, MaxS);
                    nf.Last = Time.time; Put(nf); Deepened++;
                }
                return;
            }
            np.Slot = World.Alloc(World.Flesh, np.Id);
            b.F.Add(np);
            Put(np);
            Made++;
        }

        static Vector3 Along(Player p, Transform bone, EBodyPart part, bool neck)
        {
            try
            {
                if (neck)
                {
                    var pb = p?.PlayerBones;
                    if (pb?.Neck != null && pb.Head?.Original != null) return pb.Neck.position - pb.Head.Original.position;
                }
                if (part == EBodyPart.Chest || part == EBodyPart.Stomach)
                {
                    var pb = p?.PlayerBones;
                    if (pb?.Neck != null && pb.Pelvis?.Original != null) return pb.Pelvis.Original.position - pb.Neck.position;
                }
                if (bone.childCount > 0)
                {
                    Transform far = null; float fd = 0f;
                    foreach (Transform c in bone) { float d = (c.position - bone.position).sqrMagnitude; if (d > fd) { fd = d; far = c; } }
                    if (far != null && fd > 0.03f * 0.03f) return far.position - bone.position;
                }
            }
            catch { }
            return Vector3.down;
        }

        // 1.0.31 (Gore wound mode Paint then cut): how deep the painted wound is at pos (the shader's level: 0 torn skin, 1 muscle, more
        // = deeper, as painted before the cap); -1 = no painted wound there (armour stopped it, or wounds off)
        // 1.1.6 (Gore Paint then cut on arms and legs): the deepest painted level within reach of pos (spread hits on a limb add up)
        internal static float LevelNear(IPlayer p, Vector3 pos, float reach)
        {
            if (reach <= 0f) return LevelAt(p, pos);
            if (p == null) return -1f;
            var b = Bodies.Get(p);
            if (b == null) return -1f;
            float best = -1f;
            foreach (var f in b.F)
            {
                if (f.Bone == null) continue;
                Frame(f, out var c, out var fn, out var right, out var along);
                Vector3 d = pos - c;
                if (Mathf.Abs(Vector3.Dot(d, fn)) > 0.08f) continue;
                var l = new Vector2(Vector3.Dot(d, right), Vector3.Dot(d, along));
                for (int k = 0; k < 4; k++)
                {
                    if (f.S[k] <= 0f) continue;
                    float lv = f.S[k] - Mathf.Max(0f, (f.C[k] - l).magnitude - reach) / Unit;
                    if (lv > best) best = lv;
                }
            }
            return best;
        }

        internal static float LevelAt(IPlayer p, Vector3 pos)
        {
            if (p == null) return -1f;
            var b = Bodies.Get(p);
            if (b == null) return -1f;
            float best = -1f;
            foreach (var f in b.F)
            {
                if (f.Bone == null) continue;
                Frame(f, out var c, out var fn, out var right, out var along);
                Vector3 d = pos - c;
                if (Mathf.Abs(Vector3.Dot(d, fn)) > 0.08f) continue;
                var l = new Vector2(Vector3.Dot(d, right), Vector3.Dot(d, along));
                for (int k = 0; k < 4; k++)
                {
                    if (f.S[k] <= 0f) continue;
                    float lv = f.S[k] - (f.C[k] - l).magnitude / Unit;
                    if (lv > best) best = lv;
                }
            }
            return best;
        }

        static void Frame(FleshPatch f, out Vector3 c, out Vector3 n, out Vector3 right, out Vector3 along)
        {
            c = f.Pos; n = f.Nrm;
            along = Vector3.ProjectOnPlane(f.AlongW, n).normalized;
            if (along.sqrMagnitude < 0.5f) along = Vector3.Cross(n, Vector3.right).normalized;
            right = Vector3.Cross(n, along).normalized;     // right x up = along (own-shader boxes)
        }

        static void Put(FleshPatch f)
        {
            if (f.Bone == null || !World.Owns(World.Flesh, f.Slot, f.Id)) { f.Slot = -1; return; }
            Frame(f, out var c, out var n, out var right, out var along);
            float reach = 0.03f;
            for (int k = 0; k < 4; k++) if (f.S[k] > 0f) reach = Mathf.Max(reach, f.C[k].magnitude + (f.S[k] + 1.7f) * Unit * Mathf.Max(1f, Plugin.FleshWidth.Value) + 0.012f);
            // 1.2.66 (user video, range dummy in a raincoat: a straight-edged band of clean coat across a wide chest wound): the box was
            // 3.5 cm deep however wide the wound; a loose coat curves more than that away from the hit across 10-15 cm, and the paint
            // stopped dead where the cloth left the box. Deeper with the width now (up to 8 cm; the shader still drops surfaces that face
            // away, so arms and the back stay clean).
            float depth = Mathf.Clamp(0.035f + reach * 0.35f, 0.035f, 0.08f);
            World.PutOwn(World.Flesh, f.Slot, c, new Vector3(reach, depth, reach), right, n, along,
                new Vector4(AmbientCode(c, n), f.Kind, f.Seed, f.Last),
                new Vector4(f.C[0].x, f.C[0].y, f.C[1].x, f.C[1].y), new Vector4(f.C[2].x, f.C[2].y, f.C[3].x, f.C[3].y),
                new Vector4(f.S[0], f.S[1], f.S[2], f.S[3]));
            f.LastP = c; f.LastN = n;
        }

        // the scene's ambient light at the wound (light probes), packed in one float for the shader: the wound then
        // replaces the light buffer instead of multiplying it, so the face under it no longer shows through
        static readonly Vector3[] AmbDir = new Vector3[1];
        static readonly Color[] AmbCol = new Color[1];
        static float nextAmbLog;
        internal static float AmbientCode(Vector3 c, Vector3 n)
        {
            try
            {
                float k = Plugin.FleshAmbient.Value;
                if (k <= 0f) return 0f;
                LightProbes.GetInterpolatedProbe(c, null, out var sh);
                AmbDir[0] = n;
                sh.Evaluate(AmbDir, AmbCol);
                Color a = AmbCol[0] * k;
                if (Time.time > nextAmbLog) { nextAmbLog = Time.time + 60f; Plugin.Detail($"[Flesh] ambient at wound {a.r:0.000} {a.g:0.000} {a.b:0.000}"); }
                int r = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(Mathf.Max(a.r, 0f) / 4f) * 255f), 0, 255);
                int g = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(Mathf.Max(a.g, 0f) / 4f) * 255f), 0, 255);
                int b = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(Mathf.Max(a.b, 0f) / 4f) * 255f), 0, 255);
                return 1f + r + g * 256f + b * 65536f;
            }
            catch { return 0f; }
        }

        internal static void Free(FleshPatch f)
        {
            if (f.Slot >= 0 && World.Flesh != null) World.Free(World.Flesh, f.Slot, f.Id);
            f.Slot = -1;
        }

        // every frame: patches follow their bones (rewritten only when moved; far bodies 4 times a second)
        internal static void Move(Body b, float now, bool far)
        {
            for (int i = 0; i < b.F.Count; i++)
            {
                var f = b.F[i];
                if (f.Slot < 0) continue;
                if (f.Bone == null) { Free(f); continue; }
                if (far && now < f.NextMove) continue;
                f.NextMove = now + 0.25f;
                Vector3 c = f.Pos;
                if ((c - f.LastP).sqrMagnitude < 0.0005f * 0.0005f && Vector3.Dot(f.Nrm, f.LastN) > 0.9998f) continue;
                Put(f);
            }
        }
    }
}
