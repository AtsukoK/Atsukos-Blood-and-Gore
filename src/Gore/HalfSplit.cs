using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.40 (user: "why can't the top stay as the ragdoll?"): cut in half WITHOUT freezing the upper body into a solid piece.
    //  - the ragdoll joint(s) that tie the upper body (Spine1 and down from it) to the pelvis are handed to an unseen loose rigidbody
    //    (no gravity, no collider, tiny mass) instead of the pelvis: the joint object stays (the game keeps lists of its joints: a
    //    destroyed one would break its clean-up, as the destroyed helmet did in 1.0.34), but nothing holds the halves together now;
    //  - every skin on the body is split at the waist where its weights change over (ragged by noise): each vertex goes wholly to its
    //    side's bones (no skin stretched across the gap), the triangles across it are dropped; both halves stay skinned, so both bend;
    //  - a torn stump on each side (on the pelvis and on Spine1), blood, a push on the upper half away from the blast.
    internal static partial class Cutter
    {
        sealed class JointAnchor : MonoBehaviour
        {
            public Joint J; public Transform Body; float next;
            void Update()
            {
                if (Time.time < next) return;
                next = Time.time + 2f;
                // 1.2.87: only when the joint or the body is gone. A body only switched off for a while kept its joint but lost
                // the anchor, so the joint held to the world point instead: the torso was back at the legs when it showed again
                if (J == null || Body == null) Destroy(gameObject);
            }
        }

        // the first bone above the pelvis (towards the head) that is a ragdoll part (has a rigidbody): bones between it and the pelvis
        // move with the pelvis, so the split must be there (else the skin of those bones would stretch to the flying half)
        internal static Transform UpperRoot(Player p, Transform s1)
        {
            var pelvis = s1 != null ? s1.parent : null;
            var head = p.PlayerBones?.Head?.Original;
            if (pelvis == null || head == null) return null;
            var chain = new List<Transform>();
            for (var t = head; t != null && t != pelvis; t = t.parent) chain.Add(t);
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                if (!chain[i].name.StartsWith("Base Human")) continue;
                var rb = chain[i].GetComponent<Rigidbody>();
                if (rb != null) return chain[i];
            }
            return null;
        }

        internal static bool RagdollReady(Player p, Transform s1)
        {
            var root = UpperRoot(p, s1);
            if (root == null) return false;
            var upper = new HashSet<Transform>(root.GetComponentsInChildren<Transform>(true));
            foreach (var j in ((Component)p).GetComponentsInChildren<Joint>(true))
            {
                if (j == null || j.connectedBody == null) continue;
                if (upper.Contains(j.transform) != upper.Contains(j.connectedBody.transform)) return true;
            }
            return false;
        }

        // the ragdoll joints across the waist (one side in 'upper', the other not) handed to loose anchors; joints already on an
        // anchor are left as they are. Returns how many were handed over now.
        static int FreeWaist(Player p, HashSet<Transform> upper, Transform body)
        {
            int freed = 0;
            foreach (var j in ((Component)p).GetComponentsInChildren<Joint>(true))
            {
                if (j == null || j.connectedBody == null) continue;
                if (j.connectedBody.GetComponent<JointAnchor>() != null) continue;
                bool a = upper.Contains(j.transform), c = upper.Contains(j.connectedBody.transform);
                if (a == c) continue;
                var go = new GameObject("Gore joint anchor");
                go.transform.position = j.transform.TransformPoint(j.anchor);
                go.transform.rotation = j.transform.rotation;
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.01f; rb.useGravity = false; rb.drag = 0f; rb.angularDrag = 0.05f;
                rb.velocity = j.connectedBody.velocity;
                var an = go.AddComponent<JointAnchor>(); an.J = j; an.Body = body;
                j.autoConfigureConnectedAnchor = true;
                j.connectedBody = rb;
                freed++;
            }
            return freed;
        }

        // 1.2.91.25: the upper half's first bone when t is part of a halved body (either half), else null
        internal static Transform HalfOf(Transform t)
        {
            foreach (var kv in bodies)
            {
                var b = kv.Value;
                if (b == null || !b.Halved || b.HalfRoot == null || kv.Key == null) continue;
                if (t.IsChildOf(b.HalfRoot) || t.IsChildOf(((Component)kv.Key).transform)) return b.HalfRoot;
            }
            return null;
        }

        internal static int Refreed;   // 1.2.87: waist joints that came back with a rebuilt ragdoll and were freed again

        // 1.2.87 (tester: torsos of halved bodies teleported back to the legs, or stretched while still joined): after the game or
        // Euphoria Style Physics rebuilt a ragdoll (CorpseRagdoll.Start), every halved body on it gets its waist joints freed
        // again, before the next physics step.
        internal static void RagdollRebuilt(object ragdoll)
        {
            if (ragdoll == null) return;
            foreach (var kv in bodies)
            {
                var b = kv.Value; var p = kv.Key;
                if (b == null || !b.Halved || b.HalfRoot == null || p == null) continue;
                try
                {
                    var cp = ((Component)p).GetComponentInChildren<EFT.Interactive.Corpse>(true) ?? ((Component)p).GetComponentInParent<EFT.Interactive.Corpse>();
                    if (cp == null || !ReferenceEquals(cp.Ragdoll, ragdoll)) continue;
                    cp.Ragdoll._keepRigidbody = true;
                    var upper = new HashSet<Transform>(b.HalfRoot.GetComponentsInChildren<Transform>(true));
                    int n = FreeWaist(p, upper, ((Component)p).transform);
                    if (n > 0)
                    {
                        Refreed += n;
                        Plugin.Log.LogInfo($"[Gore] cut in half: the ragdoll of {p.Profile?.Nickname} was rebuilt with {n} waist joint(s) again, freed (no snap back to the legs; {Refreed} so far)");
                    }
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] cut in half, rebuilt ragdoll: " + e.Message); }
            }
        }

        internal static bool SplitHalf(Player p, Transform s1, Transform s2, Vector3 away, float push)
        {
            var b = Get(p);
            InsideMerge.Touch(b);   // 1.2.91.34
            var root = UpperRoot(p, s1);
            if (root == null) { Plugin.Detail("[Gore] cut in half: no ragdoll part above the pelvis"); return false; }
            var pelvis = root.parent;   // what the stump hangs on (moves with the pelvis part)
            Plugin.Detail($"[Gore] cut in half: split above {pelvis.name} at {root.name}");
            s1 = root;
            var upper = new HashSet<Transform>(root.GetComponentsInChildren<Transform>(true));
            var body = ((Component)p).transform;

            EspLink.Take(p);   // 1.0.59: its muscles would pull the halves back together
            // 1. the joints across the waist go to loose anchors
            int freed = FreeWaist(p, upper, body);
            if (freed == 0) { Plugin.Detail("[Gore] cut in half: no ragdoll joint across the waist"); return false; }
            b.HalfRoot = root;
            // 1.2.87: the game strips a still body's rigidbodies and rebuilds the ragdoll later (and so does Euphoria Style Physics
            // near you): a rebuilt ragdoll has a fresh waist joint that pulled the torso back to the legs. Kept, and freed again on a rebuild
            try { var cp = ((Component)p).GetComponentInChildren<EFT.Interactive.Corpse>(true) ?? ((Component)p).GetComponentInParent<EFT.Interactive.Corpse>(); if (cp != null && cp.Ragdoll != null) cp.Ragdoll._keepRigidbody = true; } catch { }

            // 2. the skins split at the waist
            float seed = Random.Range(1f, 90f);
            var upEdge = new List<Vector3>(); var lowEdge = new List<Vector3>();
            var skinsAll = Skins(p);
            foreach (var s in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (s != null && !skinsAll.Contains(s) && !Ours(s.transform) && !s.name.Contains("(gore")) skinsAll.Add(s);
            int split = 0, dropped = 0, oneSide = 0, byBones = 0;
            Transform upSink = null, lowSink = null;
            foreach (var s in skinsAll)
            {
                // 1.3.0.2 (tester: halved bots in MODDED clothes and gear (APBS: CAG, Artem, Painter, Courtier) stretched between the halves):
                // modded meshes are often built without Read/Write, so Own() cannot copy them and they were left whole, joined across the gap.
                // Split by bones instead, no mesh reading needed: see SplitByBones
                if (s.sharedMesh != null && !s.sharedMesh.isReadable && !b.Copies.ContainsKey(s))
                {
                    if (Plugin.HalfModded != null && Plugin.HalfModded.Value && SplitByBones(s, upper, root, pelvis, ref upSink, ref lowSink)) byBones++;
                    continue;
                }
                var m = Own(b, s);
                if (m == null) continue;
                var bones = s.bones; var bw = m.boneWeights;
                if (bones == null || bw == null || bw.Length != m.vertexCount) continue;
                var up = new bool[bones.Length]; int nu = 0;
                int s1i = -1, pi = -1;
                for (int i = 0; i < bones.Length; i++)
                {
                    if (bones[i] == null) continue;
                    if (upper.Contains(bones[i])) { up[i] = true; nu++; }
                    if (bones[i] == s1) s1i = i; else if (bones[i] == pelvis) pi = i;
                }
                if (nu == 0 || nu == bones.Length) continue;
                Vector3[] wv; try { wv = Baked(s); } catch { continue; }
                if (wv.Length != bw.Length) continue;
                bool shown = Shown(s);
                bool moved = false;   // 1.2.91.18: any weight changed
                var side = new bool[bw.Length]; bool anyUp = false, anyLow = false;
                for (int i = 0; i < bw.Length; i++)
                {
                    var w = bw[i];
                    float u = (up[w.boneIndex0] ? w.weight0 : 0) + (up[w.boneIndex1] ? w.weight1 : 0) + (up[w.boneIndex2] ? w.weight2 : 0) + (up[w.boneIndex3] ? w.weight3 : 0);
                    float tot = w.weight0 + w.weight1 + w.weight2 + w.weight3;
                    if (tot > 1e-5f) u /= tot;
                    float nz = 0f;
                    if (u > 0.02f && u < 0.98f) nz = (Mathf.PerlinNoise(wv[i].x * 9f + seed, wv[i].z * 9f + wv[i].y * 4f) - 0.5f) * 0.5f;
                    side[i] = u + nz > 0.5f;
                    if (side[i]) anyUp = true; else anyLow = true;
                    // wholly to its own side's bones
                    float k0 = up[w.boneIndex0] == side[i] ? w.weight0 : 0f, k1 = up[w.boneIndex1] == side[i] ? w.weight1 : 0f;
                    float k2 = up[w.boneIndex2] == side[i] ? w.weight2 : 0f, k3 = up[w.boneIndex3] == side[i] ? w.weight3 : 0f;
                    float sum = k0 + k1 + k2 + k3;
                    if (sum > 1e-5f) { w.weight0 = k0 / sum; w.weight1 = k1 / sum; w.weight2 = k2 / sum; w.weight3 = k3 / sum; }
                    else
                    {
                        int to = side[i] ? s1i : pi;
                        if (to >= 0) { w.boneIndex0 = to; w.weight0 = 1f; w.weight1 = w.weight2 = w.weight3 = 0f; }
                    }
                    if (!moved && !w.Equals(bw[i])) moved = true;
                    bw[i] = w;
                }
                if (!anyUp || !anyLow)
                {
                    // 1.2.91.18: all of it on one side (a cut-off jacket, a belt): no triangle to drop, but some corners may still have
                    // hung a little on the other half's bones; that was left as it was and stretched when the halves came apart
                    if (moved) { GoreMesh.SetWeights(m, bw); Cutter.Rebind(s, m); s.updateWhenOffscreen = true; oneSide++; }
                    continue;
                }
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    var tri = m.GetTriangles(sm);
                    var keep = new List<int>(tri.Length);
                    for (int t = 0; t + 2 < tri.Length; t += 3)
                    {
                        int a = tri[t], bb = tri[t + 1], c = tri[t + 2];
                        if (side[a] == side[bb] && side[bb] == side[c]) { keep.Add(a); keep.Add(bb); keep.Add(c); continue; }
                        dropped++;
                        if (shown)
                            for (int q = 0; q < 3; q++) { int v = tri[t + q]; (side[v] ? upEdge : lowEdge).Add(wv[v]); }
                    }
                    m.SetTriangles(keep, sm);
                }
                GoreMesh.SetWeights(m, bw);   // 1.0.54: keeps the skin layout (was m.boneWeights = bw: always 4 bones per vertex)
                Cutter.Rebind(s, m);          // 1.0.55: the renderer rebuilds its skinning buffers for the new weights
                s.updateWhenOffscreen = true;   // the halves may lie apart: never culled by the old bounds
                split++;
            }
            if (split == 0) { Plugin.Detail("[Gore] cut in half: no skin to split (the joints are loose anyway)"); }
            b.Halved = true;
            MeatMesh.Mark(b.Meat);   // 1.2.91.19: its meat splits too
            WatchStretch(p, skinsAll);   // 1.2.91.18

            // 3. the torn ends
            var hd = p.PlayerBones?.Head?.Original;
            Vector3 ax = hd != null ? hd.position - pelvis.position : root.position - pelvis.position; ax = ax.sqrMagnitude > 1e-6f ? ax.normalized : Vector3.up;
            Vector3 C = Vector3.zero; int nc = 0;
            foreach (var v in lowEdge) { C += v; nc++; }
            foreach (var v in upEdge) { C += v; nc++; }
            C = nc > 0 ? C / nc : s1.position;
            float rs = 0f; foreach (var v in lowEdge) { var d = v - C; rs += (d - ax * Vector3.Dot(d, ax)).magnitude; }
            float r0 = lowEdge.Count > 0 ? Mathf.Clamp(rs / lowEdge.Count, 0.07f, 0.24f) : 0.14f;
            float rad = r0;
            try
            {
                if (lowEdge.Count >= 6) { var st = Stump.Build("Gore stump", pelvis, lowEdge, C, ax, r0, seed, out rad); b.Made.Add(st); }
                if (upEdge.Count >= 6) { var st2 = Stump.Build("Gore cut face", s1, upEdge, C, -ax, r0, seed + 11f, out _); b.Made.Add(st2); }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] cut in half stumps: " + e.Message); }
            Blood.Wound(p, pelvis, C, ax, rad, true);
            Blood.Wound(p, s1, C, -ax, rad, true);
            Blood.Gush(pelvis, C, ax, 1.4f);
            Blood.Gush(s1, C, -ax, 1.2f);

            // 4. the upper half thrown
            Ragdolls.WakeBody(p);
            int pushed = 0;
            Vector3 vel = (away + Vector3.up * 0.5f).normalized * push;
            foreach (var rb in ((Component)p).GetComponentsInChildren<Rigidbody>(true))
            {
                if (rb == null || rb.isKinematic || !upper.Contains(rb.transform)) continue;
                rb.velocity += vel;
                rb.angularVelocity += Random.insideUnitSphere * 3f;
                pushed++;
            }
            foreach (var rb in ((Component)p).GetComponentsInChildren<Rigidbody>(true))
                if (rb != null && !rb.isKinematic && !upper.Contains(rb.transform) && rb.GetComponent<JointAnchor>() == null) rb.velocity += -away * push * 0.25f;
            // 1.2.91.23: guts hanging out of both halves
            int guts = Plugin.HangGuts.Value;
            if (guts > 0)
            {
                try
                {
                    GutRope.Spawn(pelvis, C, ax, rad, Random.Range(Mathf.Max(1, guts - 1), guts + 2), -away * push * 0.25f);
                    GutRope.Spawn(s1, C, -ax, rad, Random.Range(Mathf.Max(1, guts - 1), guts + 2), vel);
                }
                catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] hanging guts: " + e.Message); }
            }
            Plugin.Detail($"[Gore] ragdoll cut in half: joints freed {freed}, skins split {split} (+ {oneSide} on one side only, + {byBones} unreadable (modded) split by bones), triangles out {dropped}, edges {lowEdge.Count}/{upEdge.Count}, radius {rad:0.000}, upper parts pushed {pushed}");
            return true;
        }

        // 1.3.0.2: a skin whose mesh cannot be read (modded clothing / gear) split without touching the mesh. The game's renderer keeps the
        // UPPER half: its lower bones are swapped for a point of no size at the cut on the torso, so the lower part of the cloth shrinks
        // into the cut instead of stretching to the legs. A second renderer with the same mesh (child of the first: it goes, hides and
        // is looted with it) keeps the LOWER half the same way, with its upper bones swapped for a point at the cut on the pelvis.
        // Cloth that hung on both halves near the waist is pulled in toward the cut (no torn edge there: the stumps cover it).
        static bool SplitByBones(SkinnedMeshRenderer s, HashSet<Transform> upper, Transform root, Transform pelvis, ref Transform upSink, ref Transform lowSink)
        {
            try
            {
                var bones = s.bones;
                if (bones == null || bones.Length == 0) return false;
                bool anyU = false, anyL = false;
                foreach (var t in bones) { if (t == null) continue; if (upper.Contains(t)) anyU = true; else anyL = true; }
                if (!anyU || !anyL) return false;   // all on one side: it goes with its half already
                if (upSink == null) upSink = Sink("Gore half sink (upper)", root, root.position);
                if (lowSink == null) lowSink = Sink("Gore half sink (lower)", pelvis, root.position);
                var upB = new Transform[bones.Length]; var lowB = new Transform[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    var t = bones[i];
                    bool u = t != null && upper.Contains(t);
                    upB[i] = t == null ? null : u ? t : upSink;
                    lowB[i] = t == null ? null : u ? lowSink : t;
                }
                var go = new GameObject("Gore half (lower) " + s.name) { layer = s.gameObject.layer };
                go.transform.SetParent(s.transform, false);
                var r = go.AddComponent<SkinnedMeshRenderer>();
                r.sharedMesh = s.sharedMesh;
                r.sharedMaterials = s.sharedMaterials;
                r.rootBone = s.rootBone != null && upper.Contains(s.rootBone) ? pelvis : s.rootBone;
                r.bones = lowB;
                r.quality = s.quality; r.updateWhenOffscreen = true;
                r.shadowCastingMode = s.shadowCastingMode; r.receiveShadows = s.receiveShadows;
                r.lightProbeUsage = s.lightProbeUsage; r.reflectionProbeUsage = s.reflectionProbeUsage; r.probeAnchor = s.probeAnchor;
                r.renderingLayerMask = s.renderingLayerMask; r.motionVectorGenerationMode = s.motionVectorGenerationMode;
                r.allowOcclusionWhenDynamic = s.allowOcclusionWhenDynamic;
                for (int i = 0; i < s.sharedMesh.blendShapeCount; i++) r.SetBlendShapeWeight(i, s.GetBlendShapeWeight(i));
                if (s.HasPropertyBlock()) { var mpb = new MaterialPropertyBlock(); s.GetPropertyBlock(mpb); r.SetPropertyBlock(mpb); }
                // same detail level as the original (else it would draw on top of the other levels)
                var lod = s.GetComponentInParent<LODGroup>();
                if (lod != null)
                {
                    var lods = lod.GetLODs(); bool ch = false;
                    for (int i = 0; i < lods.Length; i++)
                    {
                        var rs = lods[i].renderers; if (rs == null) continue;
                        if (System.Array.IndexOf(rs, s) >= 0) { var n = new Renderer[rs.Length + 1]; rs.CopyTo(n, 0); n[rs.Length] = r; lods[i].renderers = n; ch = true; }
                    }
                    if (ch) lod.SetLODs(lods);
                }
                go.AddComponent<HalfFollow>().Init(s, r);
                s.bones = upB;
                s.updateWhenOffscreen = true;
                if (halfBoneLogs++ < 20) Plugin.Detail($"[Gore] cut in half: {s.name} (mesh '{s.sharedMesh.name}' not readable, modded?) split by bones{(lod != null ? ", LOD kept" : "")}");
                return true;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning($"[Gore] cut in half, split by bones ({s?.name}): {e.Message}"); return false; }
        }
        static int halfBoneLogs;

        static Transform Sink(string name, Transform parent, Vector3 at)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.position = at; t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one * 1e-4f;   // a point: whatever hangs on it shrinks into the cut
            return t;
        }

        // the lower-half copy shows when the game's renderer shows (switched off, hidden by distance / walls, knocked off: the same);
        // while the body is frozen (BodyFreeze) each one has its own frozen twin, so only hides that are not the freeze are copied
        sealed class HalfFollow : MonoBehaviour
        {
            SkinnedMeshRenderer src, me; bool iHid;
            internal void Init(SkinnedMeshRenderer s, SkinnedMeshRenderer r) { src = s; me = r; LateUpdate(); }
            void LateUpdate()
            {
                if (me == null) return;
                if (src == null) { me.enabled = false; return; }
                if (me.enabled != src.enabled) me.enabled = src.enabled;
                bool hide = src.forceRenderingOff && !BodyFreeze.IsFrozen(src);
                if (hide && !me.forceRenderingOff) { me.forceRenderingOff = true; iHid = true; }
                else if (!hide && iHid) { me.forceRenderingOff = false; iHid = false; }
                if (me.sharedMesh != src.sharedMesh) me.sharedMesh = src.sharedMesh;
            }
        }
    }
}
