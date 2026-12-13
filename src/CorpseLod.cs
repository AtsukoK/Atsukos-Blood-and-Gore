using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Collections;
using Unity.Jobs;

namespace Atsuko.BloodFlow
{
    // 1.0.61 (user log 2026-12-09: fps 75 -> 48 as corpses pile up; each corpse is ~40 of the game's renderers, ours 10-15 %;
    // 30-35 of 48 corpses drawn at once, many only into the shadow map): on dead bodies
    //  - farther than "Corpse shadows up to" their renderers cast no shadow (no shadow pass for them at all);
    //  - farther than "Hide small gear on corpses beyond" gear pieces smaller than "Small gear size" are not drawn (pouches,
    //    attachments, patches); the body, its clothes and hands always stay.
    // 1.0.78 (user 2026-12-10: big CPU cost looking some ways; log: 80 bodies known behind walls, still 1100+ game renderers drawn,
    // frame 30 ms vs 16 ms at ~400): "Hide dead bodies behind walls" = a body no ray reaches is not drawn at all. Against pop-in the
    // rays start from several eyes: the real one, where you will be after "look ahead" at your speed, and "peek reach" left / right /
    // above (each eye moved only as far as no wall is in the way). Rays go to the body's middle, its sides (a bit wider than the
    // body) and its top. One clear ray shows it at once; it is hidden only after "hide after" seconds unseen. Near bodies are asked
    // more often (10 / s within 15 m, 4 / s within 40 m, 2 / s farther).
    // Only what we changed is put back (when nearer / seen again, when the setting is turned off, or when the piece leaves the body).
    internal static class CorpseLod
    {
        sealed class Mark { public Renderer R; public Transform Root; public ShadowCastingMode Shadow; public bool ShadowOff, Hidden, Occl; }
        static readonly Dictionary<Renderer, Mark> marks = new Dictionary<Renderer, Mark>();
        sealed class List { public float Next, NextScan, NextOcc, LastSeen; public bool Occl, Queued; public Renderer[] R; }
        static readonly Dictionary<Transform, List> lists = new Dictionary<Transform, List>();
        static readonly List<Renderer> drop = new List<Renderer>();
        internal static int ShadowsOff, GearHidden, OccRays;
        static float nextCheck;
        static int occBodies, occRenderers;
        // 1.0.94 (log: "corpse detail" 0.7-1.2 ms a frame with a 10-20 ms spike in nearly every 30 s): Unity's r.name makes a new
        // string on every call (tens of thousands a second here = garbage collector pauses) -> asked once per renderer;
        // all bodies' renderer lists were rebuilt together every 10 s -> staggered, at most a few a frame; the once-a-second check of
        // every marked renderer (thousands) in one frame -> a slice each frame.
        static readonly Dictionary<Renderer, bool> oursCache = new Dictionary<Renderer, bool>();
        static bool Ours(Renderer r)
        {
            if (oursCache.TryGetValue(r, out bool o)) return o;
            if (oursCache.Count > 30000) oursCache.Clear();
            string n = r.name;
            o = n.Contains("(gore") || n.StartsWith("Gore");
            oursCache[r] = o;
            return o;
        }
        static readonly Dictionary<Renderer, bool> gearCache = new Dictionary<Renderer, bool>();
        static bool IsGear(Renderer r)
        {
            if (gearCache.TryGetValue(r, out bool g)) return g;
            if (gearCache.Count > 30000) gearCache.Clear();
            g = Atsuko.Gore.Cutter.Gear(r.name);
            gearCache[r] = g;
            return g;
        }
        static int rescansThisFrame;
        const int MaxRescansPerFrame = 3;
        static readonly List<Renderer> checkList = new List<Renderer>();
        static int checkAt;
        const int ChecksPerFrame = 300;
        static readonly List<Transform> deadLists = new List<Transform>();

        static readonly List<(Transform root, bool dead, bool trims)> work = new List<(Transform, bool, bool)>();
        static readonly HashSet<Transform> workSet = new HashSet<Transform>();
        static readonly List<Transform> extra = new List<Transform>();

        // the eye's own speed (for look ahead)
        static Vector3 lastEye, eyeVel; static float lastEyeT = -1f;

        internal static string OccSummary() =>
            Plugin.HideOccluded != null && Plugin.HideOccluded.Value ? $"hidden behind walls: bodies {occBodies}, renderers {occRenderers}, rays {OccRays}" : "hidden behind walls: off";

        internal static void Reset() { if (pending) Late(); RestoreAll(); lists.Clear(); lastEyeT = -1f; eyeVel = Vector3.zero; oursCache.Clear(); gearCache.Clear(); checkList.Clear(); checkAt = 0; }

        internal static void Tick(IEnumerable<Body> bodies)
        {
            if (pending) Late();   // 1.0.94: a batch LateUpdate did not read (should not happen): read it before a new one
            float now = Time.time;
            float sf = Plugin.CorpseShadowFar.Value, gf = Plugin.SmallGearFar.Value, gs = Plugin.SmallGearSize.Value;
            Transform eye = null; try { eye = Blood.Eye(); } catch { }
            if (eye == null) return;
            Vector3 ep = eye.position;
            bool occOn = Plugin.HideOccluded != null && Plugin.HideOccluded.Value;
            // eye speed, smoothed; a jump (teleport, respawn, camera switch) starts over
            if (lastEyeT >= 0f && now > lastEyeT)
            {
                Vector3 v = (ep - lastEye) / (now - lastEyeT);
                if (v.sqrMagnitude > 400f) eyeVel = Vector3.zero;
                else eyeVel = Vector3.Lerp(eyeVel, Vector3.ClampMagnitude(v, 8f), 0.25f);
            }
            lastEye = ep; lastEyeT = now;
            Eyes(eye, ep, occOn);

            // 1.0.79: every corpse of the raid (Ragdolls' list), not only the bodies Blood Flow knows (hit near you). The far shadow /
            // small gear trims stay on Blood Flow's bodies as before (same look); the hiding behind walls covers all of them
            work.Clear(); workSet.Clear();
            rescansThisFrame = 0;
            foreach (var b in bodies)
            {
                if (b.Root == null || b.Foreign) continue;   // 1.1.8: creatures (UT Monsters) look after themselves
                workSet.Add(b.Root);
                work.Add((b.Root, b.Dead && !b.Gone, true));
            }
            if (occOn)
            {
                extra.Clear();
                try { Atsuko.Gore.Ragdolls.CorpseRoots(extra); } catch { }
                foreach (var t in extra) if (t != null && workSet.Add(t)) work.Add((t, true, false));
            }
            foreach (var (root, dead, trims) in work)
            {
                if (root == null) continue;
                if (!dead)
                {
                    if (lists.TryGetValue(root, out var gl) && gl.Occl) SetOccl(gl, root, false);
                    continue;
                }
                if (!lists.TryGetValue(root, out var l)) { l = new List { Next = now + Random.value * 0.5f, NextOcc = now + Random.value * 0.2f, LastSeen = now }; lists[root] = l; }
                bool rescan = false;
                // 1.0.94: a new body is listed at once; a re-list waits if this frame already did its share (spread over frames, and
                // 8-12 s apart so bodies made together drift apart)
                if (l.R == null || (now >= l.NextScan && rescansThisFrame < MaxRescansPerFrame))
                {
                    l.R = root.GetComponentsInChildren<Renderer>(true); l.NextScan = now + 8f + Random.value * 4f; rescan = true; rescansThisFrame++;
                }

                // behind walls (own timing, near bodies often)
                if (occOn)
                {
                    if ((now >= l.NextOcc || rescan) && !l.Queued)
                    {
                        // 1.0.94: the rays go in one batch on worker threads (read in LateUpdate); the old one-by-one way if that fails
                        if (!batchBroken) Queue(l, root, ep, now, rescan);
                        else
                        {
                            bool occ = Occluded(l, ep, now);
                            if (occ != l.Occl || (occ && rescan)) SetOccl(l, root, occ);
                        }
                    }
                }
                else if (l.Occl) SetOccl(l, root, false);

                if (!trims || now < l.Next) continue;
                l.Next = now + 0.5f;
                float d = (root.position - ep).magnitude;
                bool noShadow = sf > 0f && d > sf, hideSmall = gf > 0f && d > gf;
                foreach (var r in l.R)
                {
                    if (r == null) continue;
                    if (Ours(r)) continue;
                    marks.TryGetValue(r, out var m);
                    // shadows
                    if (noShadow)
                    {
                        if (r.shadowCastingMode != ShadowCastingMode.Off && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly)
                        {
                            if (m == null) { m = new Mark { R = r, Root = root }; marks[r] = m; }
                            m.Shadow = r.shadowCastingMode; m.ShadowOff = true; r.shadowCastingMode = ShadowCastingMode.Off; ShadowsOff++;
                        }
                    }
                    else if (m != null && m.ShadowOff) { r.shadowCastingMode = m.Shadow; m.ShadowOff = false; ShadowsOff--; }
                    // small gear
                    bool small = false;
                    if (hideSmall && !(r is SkinnedMeshRenderer && !IsGear(r)) && !(r is ParticleSystemRenderer) && !(r is TrailRenderer) && !(r is LineRenderer))
                    {
                        var e = r.bounds.size;
                        small = Mathf.Max(e.x, Mathf.Max(e.y, e.z)) < gs;
                    }
                    if (small)
                    {
                        if (m == null || !m.Hidden)
                        {
                            if (m == null)
                            {
                                if (r.forceRenderingOff) continue;   // hidden by someone else
                                m = new Mark { R = r, Root = root }; marks[r] = m;
                            }
                            m.Hidden = true; r.forceRenderingOff = true; GearHidden++;
                        }
                    }
                    else if (m != null && m.Hidden) { m.Hidden = false; GearHidden--; Show(m); }
                    if (m != null && !m.Hidden && !m.ShadowOff && !m.Occl) marks.Remove(r);
                }
            }
            Send(now);
            // a piece taken off the body (loot, a dropped gun) gets back what we changed; dead entries go
            // 1.0.94: every marked renderer is still checked about once a second, but a slice of them each frame
            if (checkAt >= checkList.Count && now >= nextCheck)
            {
                nextCheck = now + 1f;
                checkList.Clear(); checkList.AddRange(marks.Keys); checkAt = 0;
                if (lists.Count > 0)
                {
                    deadLists.Clear();
                    foreach (var kv in lists) if (kv.Key == null) deadLists.Add(kv.Key);
                    foreach (var k in deadLists) { if (lists[k].Occl) occBodies--; lists.Remove(k); }
                }
            }
            if (checkAt < checkList.Count)
            {
                int end = Mathf.Min(checkList.Count, checkAt + ChecksPerFrame);
                drop.Clear();
                for (; checkAt < end; checkAt++)
                {
                    var r = checkList[checkAt];
                    if (!marks.TryGetValue(r, out var m)) continue;   // already put back meanwhile
                    if (r == null) { if (m.Occl) occRenderers--; drop.Add(r); oursCache.Remove(r); gearCache.Remove(r); continue; }
                    if (m.Root == null || !r.transform.IsChildOf(m.Root)) { Restore(m); drop.Add(r); }
                }
                foreach (var r in drop) marks.Remove(r);
            }
        }

        // ---------------- behind walls ----------------

        static readonly Vector3[] eyes = new Vector3[8];
        static int eyeN;

        // the eyes the rays start from: each moved from the real eye only as far as nothing is in the way
        static void Eyes(Transform eye, Vector3 ep, bool on)
        {
            eyeN = 0;
            if (!on) return;
            int mask = Sight.WallMask();
            float side = Plugin.HideSideReach.Value, lead = Plugin.HideLookAhead.Value;
            Vector3 right = eye.right; right.y = 0f;
            right = right.sqrMagnitude > 1e-4f ? right.normalized : Vector3.right;
            eyes[eyeN++] = ep;
            Vector3 ahead = ep; bool moving = false;
            Vector3 mv = eyeVel; mv.y = 0f;
            if (lead > 0f && mv.sqrMagnitude > 0.25f)   // moving faster than 0.5 m/s
            {
                ahead = Reach(ep, ep + mv * lead, mask);
                eyes[eyeN++] = ahead; moving = true;
            }
            if (side > 0f)
            {
                eyes[eyeN++] = Reach(ep, ep + right * side, mask);
                eyes[eyeN++] = Reach(ep, ep - right * side, mask);
                eyes[eyeN++] = Reach(ep, ep + Vector3.up * Mathf.Min(0.35f, side), mask);
                if (moving)
                {
                    eyes[eyeN++] = Reach(ahead, ahead + right * side, mask);
                    eyes[eyeN++] = Reach(ahead, ahead - right * side, mask);
                }
            }
        }

        static Vector3 Reach(Vector3 from, Vector3 to, int mask)
        {
            Vector3 d = to - from; float len = d.magnitude;
            if (len < 1e-3f) return from;
            d /= len;
            OccRays++;
            if (Physics.Raycast(from, d, out var hit, len + 0.15f, mask, QueryTriggerInteraction.Ignore))
                return from + d * Mathf.Max(0f, hit.distance - 0.15f);
            return to;
        }

        static readonly Vector3[] targets = new Vector3[4];

        static bool Occluded(List l, Vector3 ep, float now)
        {
            // where the body is: its skinned meshes' bounds (a ragdoll lies away from the player's root)
            bool any = false; Bounds bb = default;
            foreach (var r in l.R)
            {
                if (r == null || !(r is SkinnedMeshRenderer) || !r.gameObject.activeInHierarchy) continue;
                if (Ours(r)) continue;
                if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds);
            }
            if (!any) { l.NextOcc = now + 0.5f; l.LastSeen = now; return false; }
            Vector3 c = bb.center;
            float dist = (c - ep).magnitude;
            l.NextOcc = now + (dist < 15f ? 0.1f : dist < 40f ? 0.25f : 0.5f);
            if (dist < Plugin.HideMinDist.Value || eyeN == 0) { l.LastSeen = now; return false; }

            Vector3 to = c - ep; to.y = 0f;
            Vector3 rt = to.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, to.normalized) : Vector3.right;
            float w = Mathf.Min(Mathf.Max(bb.extents.x, bb.extents.z), 1.2f) + 0.25f;
            float h = Mathf.Min(bb.extents.y, 1f) + 0.15f;
            targets[0] = c; targets[1] = c + rt * w; targets[2] = c - rt * w; targets[3] = c + Vector3.up * h;
            int mask = Sight.WallMask();
            for (int e = 0; e < eyeN; e++)
                for (int t = 0; t < targets.Length; t++)
                {
                    Vector3 d = targets[t] - eyes[e]; float len = d.magnitude;
                    if (len < 0.3f) { l.LastSeen = now; return false; }
                    OccRays++;
                    if (!Physics.Raycast(eyes[e], d / len, len - 0.2f, mask, QueryTriggerInteraction.Ignore)) { l.LastSeen = now; return false; }
                }
            return now - l.LastSeen >= Plugin.HideDelay.Value;
        }

        // 1.0.94 (log: ~100k wall rays per 30 s with 80 bodies, all on the main thread): the same rays as Occluded, but every body
        // due this frame goes into one RaycastCommand batch, scheduled now and read in LateUpdate (same frame: no added delay).
        // A body is seen if any of its rays is clear, exactly as before (it just no longer stops at the first clear ray).
        sealed class Ask { public List L; public Transform Root; public bool Rescan; public int Start, Count; public bool SeenNow; }
        static readonly List<Ask> asks = new List<Ask>();
        static readonly List<RaycastCommand> cmdList = new List<RaycastCommand>();
        static NativeArray<RaycastCommand> cmds;
        static NativeArray<RaycastHit> hits;
        static JobHandle handle;
        static bool pending, batchBroken;
        static float batchNow;

        static void Queue(List l, Transform root, Vector3 ep, float now, bool rescan)
        {
            bool any = false; Bounds bb = default;
            foreach (var r in l.R)
            {
                if (r == null || !(r is SkinnedMeshRenderer) || !r.gameObject.activeInHierarchy) continue;
                if (Ours(r)) continue;
                if (!any) { bb = r.bounds; any = true; } else bb.Encapsulate(r.bounds);
            }
            var a = new Ask { L = l, Root = root, Rescan = rescan, Start = cmdList.Count };
            if (!any) { l.NextOcc = now + 0.5f; a.SeenNow = true; asks.Add(a); l.Queued = true; return; }
            Vector3 c = bb.center;
            float dist = (c - ep).magnitude;
            l.NextOcc = now + (dist < 15f ? 0.1f : dist < 40f ? 0.25f : 0.5f);
            if (dist < Plugin.HideMinDist.Value || eyeN == 0) { a.SeenNow = true; asks.Add(a); l.Queued = true; return; }
            Vector3 to = c - ep; to.y = 0f;
            Vector3 rt = to.sqrMagnitude > 1e-4f ? Vector3.Cross(Vector3.up, to.normalized) : Vector3.right;
            float w = Mathf.Min(Mathf.Max(bb.extents.x, bb.extents.z), 1.2f) + 0.25f;
            float h = Mathf.Min(bb.extents.y, 1f) + 0.15f;
            targets[0] = c; targets[1] = c + rt * w; targets[2] = c - rt * w; targets[3] = c + Vector3.up * h;
            var qp = new QueryParameters(Sight.WallMask(), false, QueryTriggerInteraction.Ignore, false);
            for (int e = 0; e < eyeN; e++)
                for (int t = 0; t < targets.Length; t++)
                {
                    Vector3 d = targets[t] - eyes[e]; float len = d.magnitude;
                    if (len < 0.3f) { a.SeenNow = true; continue; }
                    cmdList.Add(new RaycastCommand(eyes[e], d / len, qp, len - 0.2f));
                }
            a.Count = cmdList.Count - a.Start;
            asks.Add(a); l.Queued = true;
        }

        // end of Tick: send the batch
        static void Send(float now)
        {
            if (pending || asks.Count == 0) return;
            batchNow = now;
            try
            {
                int n = cmdList.Count;
                if (n > 0)
                {
                    cmds = new NativeArray<RaycastCommand>(n, Allocator.TempJob);
                    hits = new NativeArray<RaycastHit>(n, Allocator.TempJob);
                    for (int i = 0; i < n; i++) cmds[i] = cmdList[i];
                    handle = RaycastCommand.ScheduleBatch(cmds, hits, 16, 1, default);
                    JobHandle.ScheduleBatchedJobs();
                    OccRays += n;
                }
                pending = true;
            }
            catch (System.Exception e)
            {
                batchBroken = true;
                Plugin.Log.LogWarning("[BloodFlow] wall check batch not usable, back to single rays: " + e.Message);
                if (cmds.IsCreated) cmds.Dispose();
                if (hits.IsCreated) hits.Dispose();
                foreach (var a in asks) a.L.Queued = false;
                asks.Clear(); cmdList.Clear();
            }
        }

        // LateUpdate: read the batch
        internal static void Late()
        {
            if (!pending) return;
            pending = false;
            try
            {
                if (cmds.IsCreated) handle.Complete();
                float now = batchNow;
                foreach (var a in asks)
                {
                    var l = a.L;
                    l.Queued = false;
                    if (a.Root == null) continue;
                    bool seen = a.SeenNow;
                    for (int i = 0; i < a.Count && !seen; i++) if (hits[a.Start + i].colliderInstanceID == 0) seen = true;
                    if (seen) l.LastSeen = now;
                    bool occ = !seen && now - l.LastSeen >= Plugin.HideDelay.Value;
                    if (!(Plugin.HideOccluded != null && Plugin.HideOccluded.Value) || !Plugin.Enabled.Value) occ = false;
                    if (occ != l.Occl || (occ && a.Rescan)) SetOccl(l, a.Root, occ);
                }
            }
            finally
            {
                if (cmds.IsCreated) cmds.Dispose();
                if (hits.IsCreated) hits.Dispose();
                foreach (var a in asks) a.L.Queued = false;   // an error part way must not leave bodies waiting forever
                asks.Clear(); cmdList.Clear();
            }
        }

        static void SetOccl(List l, Transform root, bool occ)
        {
            if (occ != l.Occl) { occBodies += occ ? 1 : -1; l.Occl = occ; }
            if (l.R == null) return;
            foreach (var r in l.R)
            {
                if (r == null) continue;
                marks.TryGetValue(r, out var m);
                if (occ)
                {
                    if (m != null && m.Occl) continue;
                    if (m == null)
                    {
                        if (r.forceRenderingOff) continue;   // hidden by someone else (knocked-off gear, other mods)
                        m = new Mark { R = r, Root = root }; marks[r] = m;
                    }
                    m.Occl = true; occRenderers++;
                    r.forceRenderingOff = true;
                }
                else if (m != null && m.Occl)
                {
                    m.Occl = false; occRenderers--;
                    Show(m);
                    if (!m.Hidden && !m.ShadowOff) marks.Remove(r);
                }
            }
        }

        // drawn again unless something else of ours still wants it hidden (small gear, gear the gore side took off)
        static void Show(Mark m)
        {
            if (m.R == null || m.Hidden || m.Occl) return;
            if (Atsuko.Gore.HiddenGear.Has(m.R)) return;
            m.R.forceRenderingOff = false;
        }

        static void Restore(Mark m)
        {
            if (m.R == null) return;
            if (m.ShadowOff) { m.R.shadowCastingMode = m.Shadow; m.ShadowOff = false; ShadowsOff--; }
            if (m.Hidden) { m.Hidden = false; GearHidden--; }
            if (m.Occl) { m.Occl = false; occRenderers--; }
            Show(m);
        }

        internal static void RestoreAll()
        {
            if (pending) { pending = false; try { if (cmds.IsCreated) handle.Complete(); } catch { } if (cmds.IsCreated) cmds.Dispose(); if (hits.IsCreated) hits.Dispose(); foreach (var a in asks) a.L.Queued = false; asks.Clear(); cmdList.Clear(); }
            foreach (var m in marks.Values) Restore(m);
            marks.Clear(); ShadowsOff = 0; GearHidden = 0; occRenderers = 0; occBodies = 0;
            foreach (var l in lists.Values) l.Occl = false;
        }
    }
}
