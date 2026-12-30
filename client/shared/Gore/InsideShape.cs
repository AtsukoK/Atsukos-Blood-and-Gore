using System;
using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    public static partial class HeadShape
    {
        public sealed class Opening { public Vector3 P, D; public float R, Depth; }

        public static float OpenF(IList<Opening> os, Vector3 p, float k, float deeper, float rag)
        {
            float f = -1f;
            foreach (var o in os)
            {
                var q = p - o.P; float t = Vector3.Dot(q, o.D); float far = o.Depth * deeper;
                if (t < -0.08f || t > far + o.R) continue;
                float r = o.R * k * Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(t / Mathf.Max(far, 1e-3f)));
                float side = (q - o.D * t).magnitude;
                float x = r * (1f + rag * Fb(p * 34f) + rag * 0.5f * Fb(p * 90f)) - side;
                if (t > far) x -= (t - far) * 2f;
                f = Mathf.Max(f, x);
            }
            return f;
        }

        public static Part CutOpen(Part a, Func<Vector3, float> f, float edge, float thick, out Part wall) => CutPart(a, f, edge, thick, out wall);

        public static void Dig(Part a, IList<Opening> os, float k, float amount)
        {
            var t0 = new float[os.Count]; var t1 = new float[os.Count];
            for (int j = 0; j < os.Count; j++) { t0[j] = float.MaxValue; t1[j] = float.MinValue; foreach (var p in a.v) { float t = Vector3.Dot(p - os[j].P, os[j].D); if (t < t0[j]) t0[j] = t; if (t > t1[j]) t1[j] = t; } }
            for (int i = 0; i < a.v.Count; i++)
            {
                var p = a.v[i]; var push = Vector3.zero;
                for (int j = 0; j < os.Count; j++)
                {
                    var o = os[j]; var q = p - o.P; float t = Vector3.Dot(q, o.D); var sideV = q - o.D * t; float side = sideV.magnitude;
                    float w = 1f - side / (o.R * k); if (w <= 0f) continue;
                    w = w * w * (3f - 2f * w);
                    float face = 1f - Mathf.Clamp01((t - t0[j]) / Mathf.Max(0.001f, t1[j] - t0[j]));
                    face = face * face * (3f - 2f * face);
                    push += o.D * o.Depth * amount * w * face * (1f + 0.35f * Fb(p * 40f)) + (side > 1e-5f ? sideV / side : Vector3.zero) * o.R * 0.12f * w * face * Fb(p * 23f);
                }
                a.v[i] = p + push;
            }
            a.n = new List<Vector3>(Normals(a.v, a.v, a.t, a.n));
        }

        public static void Renormal(Part a) => a.n = new List<Vector3>(Normals(a.v, a.v, a.t, a.n));

        public static Part Egg(Vector3 c, Vector3 r, int seg, bool inward)
        {
            var o = new Part { t = new[] { new List<int>() } };
            int rings = seg, sides = seg * 2;
            for (int y = 0; y <= rings; y++)
            {
                float a = Mathf.PI * y / rings;
                for (int x = 0; x <= sides; x++)
                {
                    float b = 2f * Mathf.PI * x / sides;
                    var u = new Vector3(Mathf.Sin(a) * Mathf.Cos(b), -Mathf.Cos(a), Mathf.Sin(a) * Mathf.Sin(b));
                    var p = c + Vector3.Scale(u, r); var n = new Vector3(u.x / r.x, u.y / r.y, u.z / r.z).normalized;
                    o.v.Add(p); o.n.Add(inward ? -n : n); o.uv.Add(new Vector2(x / (float)sides * 4f, y / (float)rings * 3f)); o.tan.Add(new Vector4(-Mathf.Sin(b), 0, Mathf.Cos(b), 1));
                }
            }
            var l = o.t[0]; int w = sides + 1;
            for (int y = 0; y < rings; y++)
                for (int x = 0; x < sides; x++)
                {
                    int i0 = y * w + x, i1 = i0 + 1, i2 = i0 + w, i3 = i2 + 1;
                    if (!inward) { l.Add(i0); l.Add(i2); l.Add(i1); l.Add(i1); l.Add(i2); l.Add(i3); }
                    else { l.Add(i0); l.Add(i1); l.Add(i2); l.Add(i1); l.Add(i3); l.Add(i2); }
                }
            var t0 = l; var v0 = o.v; int bad = 0, all = 0;
            for (int i = 0; i < t0.Count; i += 3) { var q = Vector3.Cross(v0[t0[i + 1]] - v0[t0[i]], v0[t0[i + 2]] - v0[t0[i]]); if (q.sqrMagnitude < 1e-12f) continue; all++; if (Vector3.Dot(q, o.n[t0[i]]) < 0f) bad++; }
            if (bad > all / 2) for (int i = 0; i < t0.Count; i += 3) { int s = t0[i + 1]; t0[i + 1] = t0[i + 2]; t0[i + 2] = s; }
            return o;
        }
    }
}
