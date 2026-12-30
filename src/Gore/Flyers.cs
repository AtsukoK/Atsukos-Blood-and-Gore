using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class Flyers
    {
        internal sealed class F
        {
            public GameObject G; public Transform T; public Vector3 P, V, W; public Quaternion Q;
            public float R = 0.01f, Size = 0.03f, Span; public Renderer Soft;
            public Renderer ShadowLater;
            internal float Born, Slow, NextWobble, NextSmear; internal int Marks, Ray; internal Vector3 LastP; internal bool Sliding;
        }
        static readonly List<F> all = new List<F>(256);
        internal static F Last;
        internal static int Count => all.Count;

        internal static F Add(GameObject g, Vector3 v, Vector3 w)
        {
            var t = g.transform;
            var f = new F { G = g, T = t, V = v, W = w, Born = Time.time, P = t.position, Q = t.rotation };
            all.Add(f); Last = f;
            return f;
        }
        internal static void Clear() { all.Clear(); Last = null; }

        const int BatchFrom = 6;
        static NativeArray<RaycastCommand> cmd; static NativeArray<RaycastHit> hits;
        static bool broken; static int bodyMask = -1, errs;
        static void Ensure(int n)
        {
            if (cmd.IsCreated && cmd.Length >= n) return;
            int c = 256; while (c < n) c *= 2;
            if (cmd.IsCreated) cmd.Dispose(); if (hits.IsCreated) hits.Dispose();
            cmd = new NativeArray<RaycastCommand>(c, Allocator.Persistent); hits = new NativeArray<RaycastHit>(c, Allocator.Persistent);
        }

        internal static void Tick()
        {
            if (all.Count == 0) return;
            float now = Time.time, dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) return;
            if (bodyMask < 0) { int l = LayerMask.NameToLayer("Deadbody"); bodyMask = l >= 0 ? 1 << l : 0; }
            int world = Atsuko.BloodFlow.Spray.WorldMask; if (world == 0) world = Physics.DefaultRaycastLayers;
            var g = Physics.gravity;

            for (int i = all.Count - 1; i >= 0; i--)
            {
                var f = all[i];
                if (f.T == null) { RemoveAt(i); continue; }
                if (now - f.Born > 15f) { UnityEngine.Object.Destroy(f.G); RemoveAt(i); continue; }
                f.V += g * dt; f.V *= 1f - 0.05f * dt; f.Ray = -1;
            }

            if (!broken && all.Count >= BatchFrom)
            {
                try
                {
                    Ensure(all.Count);
                    var qa = new QueryParameters(world, false, QueryTriggerInteraction.Ignore, Physics.queriesHitBackfaces);
                    var qb = qa; qb.layerMask = world | bodyMask;
                    int n = 0;
                    foreach (var f in all)
                    {
                        float sp = f.V.magnitude, len = sp * dt; if (len <= 1e-6f) continue;
                        cmd[n] = new RaycastCommand(f.P, f.V / sp, now - f.Born > 0.3f ? qb : qa, len + f.R); f.Ray = n++;
                    }
                    if (n > 0) RaycastCommand.ScheduleBatch(cmd.GetSubArray(0, n), hits.GetSubArray(0, n), 8, 1).Complete();
                }
                catch (Exception e) { broken = true; foreach (var f in all) f.Ray = -1; Plugin.Log.LogWarning("[Gore] flying pieces: ray batch not usable, single rays: " + e.Message); }
            }

            for (int i = all.Count - 1; i >= 0; i--)
            {
                var f = all[i]; bool done;
                try { done = Move(f, now, dt, world); }
                catch (Exception e) { done = true; if (errs++ < 5) Plugin.Log.LogWarning("[Gore] flying piece: " + e.Message); }
                if (done) RemoveAt(i);
            }
        }

        static bool Move(F f, float now, float dt, int world)
        {
            var step = f.V * dt; float len = step.magnitude;
            RaycastHit h = default; bool hit = false;
            if (f.Ray >= 0) { h = hits[f.Ray]; hit = h.colliderInstanceID != 0; }
            else if (len > 1e-6f) hit = Physics.Raycast(f.P, step / len, out h, len + f.R, now - f.Born > 0.3f ? world | bodyMask : world, QueryTriggerInteraction.Ignore);
            bool rest = false;
            if (hit)
            {
                Vector3 hp = h.point, n = h.normal; float vn = Vector3.Dot(f.V, n); var vt = f.V - n * vn; float hard = -vn;
                f.P = hp + n * f.R;
                if (hard > 0.7f)
                {
                    if (f.Soft != null && now >= f.NextWobble) { f.NextWobble = now + 0.25f; Wobble.Piece(f.Soft, f.V, f.Span); }
                    if (f.Marks < 4 && now - f.Born < 8f) { Blood.GibHit(hp, n, f.V, f.Size * (f.Marks == 0 ? 1f : 0.7f)); f.Marks++; }
                }
                float moved = (hp - f.LastP).sqrMagnitude;
                if (f.Sliding && now >= f.NextSmear && now - f.Born < 8f && moved > 0.03f * 0.03f)
                {
                    if (moved < 0.4f * 0.4f) Blood.Smear(f.LastP, hp, n, f.Size * 0.45f);
                    f.NextSmear = now + 0.12f;
                }
                if (!f.Sliding || moved > 0.03f * 0.03f) f.LastP = hp;
                f.Sliding = n.y > 0.5f;
                f.V = vt * (n.y > 0.5f ? 0.55f : 0.8f) - n * vn * 0.25f;
                f.W *= 0.6f;
                if (n.y > 0.5f && f.V.sqrMagnitude < 0.35f * 0.35f) f.Slow += dt * 4f;
                rest = n.y > 0.5f && (f.V.sqrMagnitude < 0.12f * 0.12f || f.Slow > 1f);
            }
            else { f.P += step; f.Sliding = false; }
            if (!rest) { float wl = f.W.magnitude; if (wl > 0.01f) f.Q = Quaternion.AngleAxis(wl * dt * Mathf.Rad2Deg, f.W / wl) * f.Q; }
            f.T.SetPositionAndRotation(f.P, f.Q);
            if (!rest) return false;
            var col = h.collider;
            if (col != null)
            {
                var onP = col.GetComponentInParent<EFT.Player>();
                if (onP != null && SimpleGib.Alive(onP)) { UnityEngine.Object.Destroy(f.G); return true; }
                if (((1 << col.gameObject.layer) & bodyMask) != 0 || onP != null) f.T.SetParent(col.transform, true);
            }
            if (f.ShadowLater != null) f.ShadowLater.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            PieceMerge.Add(f.G);
            return true;
        }

        static void RemoveAt(int i)
        {
            var f = all[i]; int last = all.Count - 1;
            all[i] = all[last]; all.RemoveAt(last);
            if (ReferenceEquals(Last, f)) Last = null;
        }
    }
}
