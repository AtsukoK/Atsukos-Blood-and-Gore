using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static unsafe class Flyers
    {
        internal sealed class F
        {
            public GameObject G; public Transform T; public Vector3 P, V, W; public Quaternion Q;
            public float R = 0.01f, Size = 0.03f, Span, Born, Slow, NextWobble, NextSmear; public int Marks; public Vector3 LastP; public bool Sliding;
            public Renderer Soft, ShadowLater;
        }
        static readonly List<F> all = new List<F>(256);
        internal static F Last;
        internal static int Count => all.Count;

        internal static F Add(GameObject g, Vector3 v, Vector3 w)
        {
            var t = g.transform;
            var f = new F { G = g, T = t, V = v, W = w, Born = Atsuko.BloodFlow.Fast.Now };
            if (!Atsuko.BloodFlow.Fast.PosRot(t, out f.P, out f.Q)) { f.P = t.position; f.Q = t.rotation; }
            all.Add(f); Last = f;
            return f;
        }
        internal static void Clear() { all.Clear(); Last = null; }

        static RaycastCommand[] cmd = new RaycastCommand[256]; static int[] who = new int[256];
        static NativeArray<RaycastCommand> cmdNA; static NativeArray<RaycastHit> hitNA; static int cap;
        static RaycastHit[] hits = new RaycastHit[256];
        static bool broken; static int bodyMask = -1;
        static delegate* unmanaged<IntPtr, Vector3*, Quaternion*, void> setPR; static bool triedPR; static int prChecks;

        static void Ensure(int n)
        {
            if (cap >= n && !(cmdNA is null)) return;
            int c = Math.Max(256, cap); while (c < n) c *= 2;
            if (!(cmdNA is null)) { try { cmdNA.m_Length = cap; hitNA.m_Length = cap; cmdNA.Dispose(); hitNA.Dispose(); } catch { } }
            cmdNA = new NativeArray<RaycastCommand>(c, Allocator.Persistent);
            hitNA = new NativeArray<RaycastHit>(c, Allocator.Persistent);
            cap = c;
            if (cmd.Length < c) { cmd = new RaycastCommand[c]; who = new int[c]; hits = new RaycastHit[c]; }
        }

        static void Put(F f)
        {
            if (!triedPR)
            {
                triedPR = true;
                try { setPR = (delegate* unmanaged<IntPtr, Vector3*, Quaternion*, void>)(IntPtr)Il2CppInterop.Runtime.IL2CPP.il2cpp_resolve_icall("UnityEngine.Transform::SetPositionAndRotation_Injected"); } catch { }
                Plugin.Log.LogInfo($"[Gore] flying pieces: one loop, direct position write {(setPR != null)}");
            }
            var p = Atsuko.BloodFlow.Fast.N(f.T);
            if (setPR != null && p != IntPtr.Zero)
            {
                var a = f.P; var b = f.Q; setPR(p, &a, &b);
                if (prChecks < 6) { prChecks++; var s = f.T.position; if ((s - f.P).sqrMagnitude > 1e-8f) { setPR = null; Plugin.Log.LogWarning("[Gore] flying pieces: direct position write differed, normal way now"); f.T.SetPositionAndRotation(f.P, f.Q); } }
                return;
            }
            f.T.SetPositionAndRotation(f.P, f.Q);
        }

        static readonly List<int> done = new List<int>(64);
        static readonly int sT = Steps.Id("flying pieces");
        internal static void Tick()
        {
            if (all.Count == 0) return;
            long st0 = Steps.T0();
            try
            {
                float now = Atsuko.BloodFlow.Fast.Now, dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) return;
                if (bodyMask < 0) { int l = LayerMask.NameToLayer("Deadbody"); bodyMask = l >= 0 ? 1 << l : 0; }
                int world = Atsuko.BloodFlow.Spray.WorldMask; if (world == 0) world = Physics.DefaultRaycastLayers;
                var g = Physics.gravity;
                QueryParameters qa = new QueryParameters(), qb;
                qa.layerMask = world; qa.hitMultipleFaces = false; qa.hitTriggers = QueryTriggerInteraction.Ignore; qa.hitBackfaces = Physics.queriesHitBackfaces;
                qb = qa; qb.layerMask = world | bodyMask;
                var scene = Physics.defaultPhysicsScene;

                int n = 0;
                if (cmd.Length < all.Count) Ensure(all.Count);
                for (int i = all.Count - 1; i >= 0; i--)
                {
                    var f = all[i];
                    if (!Atsuko.BloodFlow.Fast.Alive(f.T)) { RemoveAt(i); continue; }
                    if (now - f.Born > 15f) { UnityEngine.Object.Destroy(f.G); RemoveAt(i); continue; }
                }
                for (int i = 0; i < all.Count; i++)
                {
                    var f = all[i];
                    f.V += g * dt; f.V *= 1f - 0.05f * dt;
                    var step = f.V * dt; float len = step.magnitude;
                    if (len <= 1e-6f) continue;
                    ref var c = ref cmd[n]; who[n] = i; n++;
                    c._from_k__BackingField = f.P; c._direction_k__BackingField = step / len; c._distance_k__BackingField = len + f.R;
                    c._physicsScene_k__BackingField = scene; c.queryParameters = now - f.Born > 0.3f ? qb : qa;
                }

                bool fast = false;
                if (n > 0 && !broken)
                {
                    try
                    {
                        Ensure(n);
                        fixed (RaycastCommand* src = cmd) Buffer.MemoryCopy(src, cmdNA.m_Buffer, (long)cap * sizeof(RaycastCommand), (long)n * sizeof(RaycastCommand));
                        cmdNA.m_Length = n; hitNA.m_Length = n;
                        var h = RaycastCommand.ScheduleBatch(cmdNA, hitNA, 8, 1, default);
                        h.Complete();
                        fixed (RaycastHit* dst = hits) Buffer.MemoryCopy(hitNA.m_Buffer, dst, (long)hits.Length * sizeof(RaycastHit), (long)n * sizeof(RaycastHit));
                        fast = true;
                    }
                    catch (Exception e) { broken = true; Plugin.Log.LogWarning("[Gore] flying pieces: ray batch not usable, single rays: " + e.Message); }
                }

                int k = 0;
                done.Clear();
                for (int i = 0; i < all.Count; i++)
                {
                    var f = all[i];
                    bool hasRay = k < n && who[k] == i;
                    bool hit = false; Vector3 hp = default, hn = default; int rayIdx = k;
                    var step = f.V * dt; float len = step.magnitude;
                    if (hasRay)
                    {
                        k++;
                        if (fast) { ref var rh = ref hits[rayIdx]; hit = rh.m_Collider.m_rawData != 0; if (hit) { hp = rh.m_Point; hn = rh.m_Normal; } }
                        else
                        {
                            int mask = now - f.Born > 0.3f ? (world | bodyMask) : world;
                            if (Physics.Raycast(f.P, step / len, out var sh, len + f.R, mask, QueryTriggerInteraction.Ignore)) { hit = true; hp = sh.point; hn = sh.normal; hits[rayIdx] = sh; }
                        }
                    }
                    if (hit)
                    {
                        var nrm = hn; float vn = Vector3.Dot(f.V, nrm); var vt = f.V - nrm * vn; float hv = -vn;
                        f.P = hp + nrm * f.R;
                        if (hv > 0.7f)
                        {
                            if (f.Soft != null && now >= f.NextWobble) { f.NextWobble = now + 0.25f; Wobble.Piece(f.Soft, f.V, f.Span); }
                            if (f.Marks < 4 && now - f.Born < 8f) { Blood.GibHit(hp, nrm, f.V, f.Size * (f.Marks == 0 ? 1f : 0.7f)); f.Marks++; }
                        }
                        if (f.Sliding && now >= f.NextSmear && now - f.Born < 8f && (hp - f.LastP).sqrMagnitude > 0.03f * 0.03f)
                        {
                            if ((hp - f.LastP).sqrMagnitude < 0.4f * 0.4f) Blood.Smear(f.LastP, hp, nrm, f.Size * 0.45f);
                            f.NextSmear = now + 0.12f;
                        }
                        if (!f.Sliding || (hp - f.LastP).sqrMagnitude > 0.03f * 0.03f) f.LastP = hp;
                        f.Sliding = nrm.y > 0.5f;
                        f.V = vt * (nrm.y > 0.5f ? 0.55f : 0.8f) - nrm * vn * 0.25f;
                        f.W *= 0.6f;
                        if (nrm.y > 0.5f && f.V.sqrMagnitude < 0.35f * 0.35f) f.Slow += dt * 4f;
                        if (nrm.y > 0.5f && (f.V.sqrMagnitude < 0.12f * 0.12f || f.Slow > 1f))
                        {
                            Turn(f, dt); Put(f);
                            Collider col = null;
                            try { col = hits[rayIdx].collider; } catch { }
                            if (col != null)
                            {
                                var onP = col.GetComponentInParent<EFT.Player>();
                                if (onP != null && SimpleGib.Alive(onP)) { UnityEngine.Object.Destroy(f.G); done.Add(i); continue; }
                                if (((1 << col.gameObject.layer) & bodyMask) != 0 || onP != null) f.T.SetParent(col.transform, true);
                            }
                            if (f.ShadowLater != null) f.ShadowLater.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                            PieceMerge.Add(f.G);
                            done.Add(i); continue;
                        }
                    }
                    else { if (hasRay) f.P += step; f.Sliding = false; }
                    Turn(f, dt);
                    Put(f);
                }
                for (int j = done.Count - 1; j >= 0; j--) RemoveAt(done[j]);
            }
            finally { Steps.Add(sT, st0); }
        }
        static void Turn(F f, float dt)
        {
            float wl = f.W.magnitude; if (wl > 0.01f) f.Q = Quaternion.AngleAxis(wl * dt * Mathf.Rad2Deg, f.W / wl) * f.Q;
        }
        static void RemoveAt(int i)
        {
            var f = all[i]; int last = all.Count - 1;
            all[i] = all[last]; all.RemoveAt(last);
            if (ReferenceEquals(Last, f)) Last = null;
        }
    }
}
