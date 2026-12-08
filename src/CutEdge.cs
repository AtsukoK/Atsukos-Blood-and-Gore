using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.0.27 (user: paint the cut openings' edges like the blood pools; clothes stay too clean round a hole in the torso): a decal box
    // round each of Gore's cut-mode openings (Shaders/BloodCutEdge.shader) paints a torn skin / fat / raw flesh edge, blood soaked into
    // the cloth round it and runs of blood down from it. Openings near each other share one edge. The box follows its bone.
    internal sealed class CutEdgeMark
    {
        public Transform Bone;
        public Vector3 LP, LN, LDown;
        public float R, Seed, Start, RunScale, NextMove;
        public int Slot = -1, Id;
        public Vector3 LastP, LastN;
        public Vector3 Pos => Bone.TransformPoint(LP);
        public Vector3 Nrm => Bone.TransformDirection(LN).normalized;
    }

    internal static class CutEdge
    {
        const float Pad = 0.09f;      // soaked cloth + skin round the cut (m, past R)
        const float RunMax = 0.3f;    // longest run below it (m)

        // an opening at pos (outward normal n, radius r) on bone: a new mark, or the one already there grown
        internal static void Set(IPlayer p, Transform bone, Vector3 pos, Vector3 n, float r, float runScale = 1f)
        {
            if (World.CutEdges == null || p == null || bone == null) return;
            var b = Bodies.Get(p);
            if (b == null) return;
            n = n.normalized;
            CutEdgeMark m = null;
            foreach (var e in b.E)
                if (e.Bone != null && (e.Pos - pos).sqrMagnitude < 0.03f * 0.03f && Vector3.Dot(e.Nrm, n) > 0.5f) { m = e; break; }
            if (m != null) { m.R = Mathf.Max(m.R, r); m.RunScale = Mathf.Max(m.RunScale, runScale); }
            else
            {
                Vector3 down = Vector3.ProjectOnPlane(Vector3.down, n);
                if (down.sqrMagnitude < 0.04f) down = Vector3.ProjectOnPlane(bone.up, n);   // facing up / down: any way along the surface
                if (down.sqrMagnitude < 1e-4f) down = Vector3.Cross(n, Vector3.right);
                m = new CutEdgeMark
                {
                    Bone = bone, LP = bone.InverseTransformPoint(pos), LN = bone.InverseTransformDirection(n), LDown = bone.InverseTransformDirection(down.normalized),
                    R = r, Seed = Random.Range(1f, 90f), Start = Time.time, RunScale = runScale, Id = World.NewId()
                };
                m.Slot = World.Alloc(World.CutEdges, m.Id);
                b.E.Add(m);
            }
            foreach (var e in b.E) Put(b, e);   // its neighbours share the edge with it
        }

        static void Frame(CutEdgeMark m, out Vector3 c, out Vector3 n, out Vector3 right, out Vector3 along)
        {
            c = m.Pos; n = m.Nrm;
            along = Vector3.ProjectOnPlane(m.Bone.TransformDirection(m.LDown), n).normalized;
            if (along.sqrMagnitude < 0.5f) along = Vector3.Cross(n, Vector3.right).normalized;
            right = Vector3.Cross(n, along).normalized;     // right x up = along (own-shader boxes)
        }

        static void Put(Body b, CutEdgeMark m)
        {
            if (m.Bone == null || !World.Owns(World.CutEdges, m.Slot, m.Id)) { m.Slot = -1; return; }
            Frame(m, out var c, out var n, out var right, out var along);
            // the box: Pad round the cut, and the runs' length below it (centre moved down so the box holds them)
            float half = m.R + Pad, run = RunMax * m.RunScale;
            float shift = run * 0.5f;
            Vector3 bc = c + along * shift;
            // the two nearest other openings of this body (in this box's frame), so the edge goes round both
            Vector4 n1 = Vector4.zero, n2 = Vector4.zero; float d1 = float.MaxValue, d2 = float.MaxValue;
            foreach (var o in b.E)
            {
                if (o == m || o.Bone == null || o.Slot < 0) continue;
                Vector3 d = o.Pos - bc;
                float dist = d.magnitude;
                if (dist > half + run + o.R + 0.05f || Mathf.Abs(Vector3.Dot(d, n)) > 0.1f) continue;
                var v = new Vector4(Vector3.Dot(d, right), Vector3.Dot(d, along), o.R, 0f);
                if (dist < d1) { d2 = d1; n2 = n1; d1 = dist; n1 = v; }
                else if (dist < d2) { d2 = dist; n2 = v; }
            }
            World.PutOwn(World.CutEdges, m.Slot, bc, new Vector3(half, 0.07f, half + shift), right, n, along,
                new Vector4(Flesh.AmbientCode(c, n), m.Seed, m.Start, m.RunScale),
                new Vector4(0f, -shift, m.R, 0f),
                new Vector4(n1.x, n1.y, n1.z, n2.x),
                new Vector4(n2.y, n2.z, 0f, 0f));
            m.LastP = c; m.LastN = n;
        }

        internal static void Free(CutEdgeMark m)
        {
            if (m.Slot >= 0 && World.CutEdges != null) World.Free(World.CutEdges, m.Slot, m.Id);
            m.Slot = -1;
        }

        // every frame: marks follow their bones (rewritten only when moved; far bodies 4 times a second)
        internal static void Move(Body b, float now, bool far)
        {
            for (int i = 0; i < b.E.Count; i++)
            {
                var m = b.E[i];
                if (m.Slot < 0) continue;
                if (m.Bone == null) { Free(m); continue; }
                if (far && now < m.NextMove) continue;
                m.NextMove = now + 0.25f;
                Vector3 c = m.Pos;
                if ((c - m.LastP).sqrMagnitude < 0.0005f * 0.0005f && Vector3.Dot(m.Nrm, m.LastN) > 0.9998f) continue;
                Put(b, m);
            }
        }
    }
}
