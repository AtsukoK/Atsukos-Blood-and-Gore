using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal sealed class FleshPatch
    {
        public Transform Bone;
        public Vector3 LP, LN, LAlong;
        public int Kind;
        public readonly Vector2[] C = new Vector2[4];
        public readonly float[] S = new float[4];
        public float First, Last, Seed, NextMove;
        public int Slot = -1, Id;
        public Vector3 LastP, LastN;
        public Transform Bone2; public Vector3 LP2, LN2, LAlong2; public float W;
        bool Two => W > 0f && Bone2 != null;
        public Vector3 Pos => Two ? Vector3.Lerp(Fast.TPoint(Bone, LP), Fast.TPoint(Bone2, LP2), W) : Fast.TPoint(Bone, LP);
        public Vector3 Nrm => (Two ? Vector3.Lerp(Fast.TDir(Bone, LN), Fast.TDir(Bone2, LN2), W) : Fast.TDir(Bone, LN)).normalized;
        public Vector3 AlongW => Two ? Vector3.Lerp(Fast.TDir(Bone, LAlong), Fast.TDir(Bone2, LAlong2), W) : Fast.TDir(Bone, LAlong);
    }

    internal static class Flesh
    {
        internal static int Made, Deepened;
        const float Unit = 0.022f;
        const float MaxS = 6.5f;
        const int MaxPatches = 32;

        static readonly int sT_blood__flesh_hit = Atsuko.Gore.Steps.Id("blood: flesh hit");
        internal static void Hit(Body b, Player p, Transform bone, Vector3 pos, Vector3 n, float strength, EBodyPart part, bool exit, bool neck = false)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (!Plugin.FleshWounds.Value || World.Flesh == null || b == null || bone == null) return;
            bool head = part == EBodyPart.Head && !neck;
            if (head && !Plugin.HeadWounds.Value) return;
            if (head && Atsuko.Gore.HeadMorph.Has(p)) return;
            if (Bodies.InOpening(b, pos)) return;
            if (head) strength *= 1.4f;
            n = n.normalized;
            float s0 = Mathf.Clamp((exit ? 1.1f : 0.8f) * strength, 0.45f, 2.1f) * Plugin.FleshAmount.Value;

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
                    best.S[near] = Mathf.Min(best.S[near] + 0.55f * Mathf.Clamp(strength, 0.45f, 2.2f) * Plugin.FleshAmount.Value, MaxS);
                    best.C[near] = Vector2.Lerp(best.C[near], bl, 0.25f);
                }
                else { best.C[free] = bl; best.S[free] = s0; }
                best.Last = Time.time;
                Put(best);
                Deepened++;
                return;
            }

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
        } finally { Atsuko.Gore.Steps.Add(sT_blood__flesh_hit, __st0); } }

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
                    foreach (Transform c in Atsuko.BloodFlow.Spt5.Kids(bone)) { float d = (c.position - bone.position).sqrMagnitude; if (d > fd) { fd = d; far = c; } }
                    if (far != null && fd > 0.03f * 0.03f) return far.position - bone.position;
                }
            }
            catch { }
            return Vector3.down;
        }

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
            right = Vector3.Cross(n, along).normalized;
        }

        static void Put(FleshPatch f)
        {
            if (f.Bone == null || !World.Owns(World.Flesh, f.Slot, f.Id)) { f.Slot = -1; return; }
            Frame(f, out var c, out var n, out var right, out var along);
            float reach = 0.03f;
            for (int k = 0; k < 4; k++) if (f.S[k] > 0f) reach = Mathf.Max(reach, f.C[k].magnitude + (f.S[k] + 1.7f) * Unit * Mathf.Max(1f, Plugin.FleshWidth.Value) + 0.012f);
            float depth = Mathf.Clamp(0.035f + reach * 0.35f, 0.035f, 0.08f);
            World.PutOwn(World.Flesh, f.Slot, c, new Vector3(reach, depth, reach), right, n, along,
                new Vector4(AmbientCode(c, n), f.Kind, f.Seed, f.Last),
                new Vector4(f.C[0].x, f.C[0].y, f.C[1].x, f.C[1].y), new Vector4(f.C[2].x, f.C[2].y, f.C[3].x, f.C[3].y),
                new Vector4(f.S[0], f.S[1], f.S[2], f.S[3]));
            f.LastP = c; f.LastN = n;
        }

        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector3> AmbDir = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector3>(1);
        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Color> AmbCol = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Color>(1);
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
