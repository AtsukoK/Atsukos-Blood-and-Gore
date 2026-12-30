using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static partial class Head
    {
        internal static bool Through(Player p, GoreBody b, Transform head, Vector3 at, Vector3 dir, float punch)
        {
            if (head == null || b == null || b.Through) return false;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            dir = dir.normalized;
            Axes(head, out var fwd, out var up);
            Vector3 centre = head.position + up * Plugin.SkullUp.Value + fwd * Plugin.SkullForward.Value;
            float pk = Mathf.Clamp(punch, 0.7f, 2f);
            float rIn = Mathf.Clamp(Plugin.ThroughSize.Value * 0.55f * (0.8f + 0.2f * pk), 0.01f, 0.04f);
            float rOut = Mathf.Clamp(Plugin.ThroughSize.Value * (0.8f + 0.2f * pk), 0.015f, 0.07f);
            if (!Cutter.FarSide(p, at, dir, rOut, out var exitGuess)) exitGuess = centre + dir * 0.09f;
            Vector3 entry = Cutter.Hole(p, at, -dir, head, rIn, false, 0.014f, 0.1f, true, false);
            Vector3 exit = Cutter.Hole(p, exitGuess, dir, head, rOut, false, 0.014f, 0.1f, true, false);
            float len = Vector3.Dot(exit - entry, dir);
            if (len < 0.05f || len > 0.3f) { Plugin.Detail($"[Gore] head through on {p.Profile?.Nickname}: odd length {len:0.000} m, tube left out"); }
            else Tube(b, head, entry, exit, rIn, rOut, CoreMatrix(b, head, fwd, up));
            b.Through = true;
            if (Plugin.HeadSnap.Value > 0f) Snap(head, dir * 3f * Plugin.HeadSnap.Value * Mathf.Clamp(pk, 0.8f, 1.5f));
            BackSpray(exit, dir, dir, pk, ((Component)p).transform);
            Blood.Mist(entry, -dir, 40f, 8, 1.5f);
            Plugin.Detail($"[Gore] head shot CLEAN THROUGH on {p.Profile?.Nickname}: entry r {rIn:0.000}, exit r {rOut:0.000}, length {len:0.000} m, took {sw.Elapsed.TotalMilliseconds:0.0} ms");
            return true;
        }

        static void Tube(GoreBody b, Transform head, Vector3 entry, Vector3 exit, float rIn, float rOut, Matrix4x4 core)
        {
            const int segs = 20, rings = 10;
            float seed = Random.Range(1f, 90f);
            Vector3 ax = exit - entry; float len = ax.magnitude; ax /= len;
            Vector3 e1 = Vector3.Cross(ax, Mathf.Abs(ax.y) > 0.9f ? Vector3.right : Vector3.up).normalized, e2 = Vector3.Cross(ax, e1);
            var go = new GameObject("Gore head through");
            go.transform.SetParent(head, false);
            go.transform.position = entry;
            go.transform.rotation = Quaternion.identity;
            var w2l = go.transform.worldToLocalMatrix; var l2w = go.transform.localToWorldMatrix;
            int row = segs + 1, n = row * (rings + 1);
            var v = new Vector3[n * 2]; var u0 = new Vector2[n * 2]; var u1 = new Vector2[n * 2];
            for (int k = 0; k <= rings; k++)
            {
                float t = (float)k / rings;
                float inset = 0.005f;
                float along = Mathf.Lerp(inset, len - inset, t);
                float r = Mathf.Lerp(rIn, rOut, t * t) * 1.05f;
                float flare = Mathf.Max(0f, 1f - Mathf.Min(t, 1f - t) / 0.12f);
                r *= 1f + 0.35f * flare;
                for (int s = 0; s <= segs; s++)
                {
                    float az = (float)(s % segs) / segs * Mathf.PI * 2f;
                    float lump = 1f + (Mathf.PerlinNoise(az * 1.3f + seed, t * 3.1f + seed * 0.7f) - 0.5f) * 0.4f;
                    Vector3 P = entry + ax * along + (e1 * Mathf.Cos(az) + e2 * Mathf.Sin(az)) * r * lump;
                    int i = k * row + s;
                    v[i] = v[i + n] = w2l.MultiplyPoint3x4(P);
                    Vector3 c = core.MultiplyPoint3x4(P);
                    u0[i] = u0[i + n] = new Vector2(c.x, c.y);
                    u1[i] = u1[i + n] = new Vector2(c.z, 0f);
                }
            }
            var tri = new List<int>(segs * rings * 12);
            for (int k = 0; k < rings; k++)
                for (int s = 0; s < segs; s++)
                {
                    int a = k * row + s, bb = a + 1, c = a + row, d = c + 1;
                    tri.Add(a); tri.Add(c); tri.Add(bb); tri.Add(bb); tri.Add(c); tri.Add(d);
                    tri.Add(a + n); tri.Add(bb + n); tri.Add(c + n); tri.Add(bb + n); tri.Add(d + n); tri.Add(c + n);
                }
            var mesh = new Mesh { name = "Gore head through" };
            mesh.SetVertices(v); mesh.Tris(tri, 0);
            mesh.SetUVs(0, u0); mesh.SetUVs(1, u1);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = Gibs.HeadReady ? Gibs.HeadMat(true) : Cutter.FleshMat(0, rOut);
            OwnedMesh.OwnRenderer(go);
            b.Made.Add(go);
        }
    }
}
