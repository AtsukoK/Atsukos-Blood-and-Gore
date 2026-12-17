using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // Heads without cuts (2026-12-05, user: the cut-open head was see-through in many places): Blood Flow draws the head wound in
    // layers (torn scalp, skull, brain through broken bone; never see-through), and every head hit throws chunks of head built from
    // the solid head's own pieces (a few touching pieces joined into one: scalp outside, skull and brain on the broken faces), small
    // brain and bone bits and blood. After enough hits ("hits to blow the top off") one big burst of large chunks.
    internal static partial class Head
    {
        sealed class ChunkState { public float Damage; public int Chunks; public bool Burst; }
        // 0.9.0: has this head had its big burst (VcLink: such a head is never given to Visceral Combat)
        internal static bool Burst(GoreBody b) => b != null && chunkStates.TryGetValue(b, out var st) && st.Burst;
        static readonly Dictionary<GoreBody, ChunkState> chunkStates = new Dictionary<GoreBody, ChunkState>();
        const int MaxChunksPerHead = 16;

        static float R(float a, float b) => Random.Range(a, b);

        internal static void Chunks(Player p, GoreBody b, Transform head, Vector3 at, Vector3 dir, float power, bool exit, bool force)
        {
            if (!chunkStates.TryGetValue(b, out var st)) chunkStates[b] = st = new ChunkState();
            if (chunkStates.Count > 64) { var dead = new List<GoreBody>(); foreach (var kv in chunkStates) if (kv.Key.P == null) dead.Add(kv.Key); foreach (var k in dead) chunkStates.Remove(k); }
            dir = dir.normalized;
            Axes(head, out var fwd, out var up);
            Vector3 centre = head.position + up * Plugin.SkullUp.Value + fwd * Plugin.SkullForward.Value;
            Vector3 outN = (at - centre).sqrMagnitude > 1e-6f ? (at - centre).normalized : -dir;
            Vector3 from = at + outN * 0.015f;
            st.Damage += power * (exit ? 1f : 0.6f);
            int made = 0, bits = 0;

            if (!st.Burst && (force || (Plugin.HeadPop.Value && st.Damage >= Plugin.HeadPopDamage.Value)))
            {
                // the big one: large chunks out of the side that was hit most, lots of brain and bone, blood everywhere
                st.Burst = true;
                int n = Random.Range(4, 7);
                for (int i = 0; i < n && st.Chunks < MaxChunksPerHead; i++)
                {
                    Vector3 v = (dir * 0.6f + outN * 0.6f + up * 0.35f + Random.insideUnitSphere * 0.5f).normalized * R(2.5f, 5.5f) * Mathf.Clamp(power, 0.8f, 1.6f);
                    if (Chunk(from + Random.insideUnitSphere * 0.04f, v, Random.Range(3, 7), R(0.95f, 1.1f))) { made++; st.Chunks++; }
                }
                // (0.8.7, user) only a few brain bits and small skull bits (pieces of the solid head's skull), not the long bone
                int brains = Random.Range(2, 4), bones = Random.Range(2, 4);
                for (int i = 0; i < bones; i++)
                {
                    Vector3 v = (dir * 0.6f + outN * 0.5f + up * 0.3f + Random.insideUnitSphere * 0.7f).normalized * R(2.5f, 5.5f) * Mathf.Clamp(power, 0.8f, 1.6f);
                    if (SkullBit(from + Random.insideUnitSphere * 0.03f, v)) bits++;
                }
                bones = 0;
                for (int i = 0; i < brains + bones; i++)
                {
                    var kind = i < brains ? Gibs.Kind.Brain : Gibs.Kind.Bone;
                    Vector3 v = (dir * 0.6f + outN * 0.5f + up * 0.3f + Random.insideUnitSphere * 0.7f).normalized * R(2f, 5f) * Mathf.Clamp(power, 0.8f, 1.6f);
                    Gibs.Spawn(kind, from + Random.insideUnitSphere * 0.03f, v, kind == Gibs.Kind.Brain ? R(0.35f, 0.6f) : R(0.15f, 0.3f));
                    bits++;
                }
                Blood.Burst(from, (dir + outN).normalized, 1f, 1.5f, ((Component)p).transform, true);
                Blood.Burst(from, (outN + up * 0.5f).normalized, 0.9f, 1.3f, ((Component)p).transform, true);
                Blood.Burst(from, dir, 0.8f, 1.2f, ((Component)p).transform, true);
                // part of the head goes for real (2026-12-05): the head model loses its top / back on the exit side, a filled torn bowl,
                // hanging scalp flaps, the helmet flies, the head snaps back, a cone of blood behind
                bool blown = false; Vector3 hole = at, hn = outN;
                try { blown = Blow(p, b, head, at, dir, outN, power, out hole, out hn); } catch (System.Exception e) { Plugin.Log.LogError("[Gore] head blow: " + e); }
                // the opened head pumps a stream out of the hole (swings with the falling body, pools where it lands)
                // (0.8.5, user: the streams started in the air) from deep in the head: just out from the skull's middle, inside the hollow
                // (the old skin point is in the air now that the top is gone); Blood Flow 0.12.6+ knows a head stream starts there
                Axes(head, out var hf, out var hu);
                Vector3 mid = blown ? BlowCentre : head.position + hu * Plugin.SkullUp.Value + hf * Plugin.SkullForward.Value;
                Vector3 ax = blown ? BlowAxis : outN;
                if (blown) { Blood.Gush(head, mid + ax * 0.01f, (hn + dir * 0.3f).normalized, Mathf.Clamp(power, 0.8f, 1.3f)); Blood.Bowl(head, BlowCentre, BlowAxis, BlowR, BlowHoleR); }
                else Blood.Gush(head, mid + ax * 0.01f, (outN + up * 0.5f).normalized, Mathf.Clamp(power, 0.8f, 1.3f));
                // (0.8.9, user) slow drops up out of the head that fall back down: a splash on the floor under him straight away;
                // (0.8.10, user) more and wider, biased the way the shot went, + a fast wide spray (door frame, near walls)
                Blood.HeadBlood(mid + (blown ? BlowAxis * BlowR * 0.3f : Vector3.zero), dir, power, p != null ? ((Component)p).transform : null);
                // (0.8.8) the burst of liquid out of the opening (Blood Flow 0.14.0 wound bursts), big: two along it, one back the way it came
                Vector3 bo = blown ? BlowCentre + BlowAxis * BlowR * 0.6f : at;
                Blood.Squib(bo, (blown ? hn : outN) + dir * 0.5f, 1.9f * Mathf.Clamp(power, 0.8f, 1.3f), true);
                Blood.Squib(bo, (blown ? hn : outN) + dir * 0.2f + up * 0.3f, 1.5f * Mathf.Clamp(power, 0.8f, 1.3f), true);
                // (0.8.2, user) short spurts other ways than the main stream, part of the explosion
                int ns = Plugin.HeadSpurts.Value;
                if (ns > 0)
                {
                    Vector3 sc = mid + ax * (blown ? BlowR * 0.45f : 0.03f), sn = blown ? hn : outN;   // half way out of the hollow
                    Vector3 main = blown ? (hn + dir * 0.3f).normalized : (outN + up * 0.5f).normalized;
                    Vector3 t1 = Vector3.Cross(sn, Mathf.Abs(sn.y) > 0.9f ? Vector3.right : Vector3.up).normalized, t2 = Vector3.Cross(sn, t1);
                    float a0 = R(0f, 360f);
                    for (int i = 0; i < ns; i++)
                    {
                        // spread round the opening, tilted 35-75 degrees off its middle, never right along the main stream
                        float az = (a0 + 360f * i / ns + R(-20f, 20f)) * Mathf.Deg2Rad, tilt = R(35f, 75f) * Mathf.Deg2Rad;
                        Vector3 side = t1 * Mathf.Cos(az) + t2 * Mathf.Sin(az);
                        Vector3 d = (sn * Mathf.Cos(tilt) + side * Mathf.Sin(tilt) + dir * 0.25f).normalized;
                        if (Vector3.Dot(d, main) > 0.9f) d = (d + side * 0.6f).normalized;
                        Blood.Spurt(head, sc + side * R(0.005f, 0.015f), d, R(0.9f, 1.4f) * Mathf.Clamp(power, 0.8f, 1.3f), R(0.3f, 0.7f));
                    }
                }
            }
            else
            {
                // one hit: a chunk or two out where it came out (fewer where it went in), a few bits
                int n = exit ? (power > 1.2f ? 2 : 1) : (Random.value < 0.35f ? 1 : 0);
                if (st.Chunks >= MaxChunksPerHead) n = 0;
                for (int i = 0; i < n; i++)
                {
                    Vector3 v = (dir * 0.7f + outN * 0.5f + Random.insideUnitSphere * 0.45f).normalized * R(1.8f, 4f) * Mathf.Clamp(power, 0.7f, 1.6f);
                    if (Chunk(from + Random.insideUnitSphere * 0.02f, v, exit ? Random.Range(2, 5) : Random.Range(1, 3), R(0.9f, 1.05f))) { made++; st.Chunks++; }
                }
                int k = Random.Range(1, exit ? 4 : 2);
                for (int i = 0; i < k; i++)
                {
                    var kind = Random.value < 0.35f ? Gibs.Kind.Brain : Random.value < 0.5f ? Gibs.Kind.Bone : Gibs.Kind.Meat;
                    Vector3 v = (dir * 0.7f + outN * 0.4f + Random.insideUnitSphere * 0.6f).normalized * R(1.5f, 3.5f) * Mathf.Clamp(power, 0.7f, 1.5f);
                    if (kind == Gibs.Kind.Bone) { SkullBit(from, v); continue; }
                    Gibs.Spawn(kind, from, v, kind == Gibs.Kind.Brain ? R(0.35f, 0.6f) : kind == Gibs.Kind.Bone ? R(0.12f, 0.22f) : R(0.25f, 0.4f));
                    bits++;
                }
                if (exit) Blood.Burst(from, (dir + outN * 0.5f).normalized, 0.7f, 1.1f, ((Component)p).transform, true);
            }
            Plugin.Detail($"[Gore] head chunks on {p.Profile?.Nickname}: {(exit ? "exit" : "entry")} power {power:0.00}, chunks {made} (head total {st.Chunks}), bits {bits}, damage {st.Damage:0.0}{(st.Burst && made > 2 ? (force ? " BURST (killing shot)" : " BURST") : "")}");
        }

        // a small bit of skull: one skull piece of the solid head (sometimes with a neighbour), drawn bloody, thrown
        static List<int> skullIdx;
        internal static bool SkullBit(Vector3 at, Vector3 v)
        {
            if (Gibs.HeadCore == null) return false;
            var root = Gibs.HeadCore.transform;
            if (skullIdx == null)
            {
                skullIdx = new List<int>();
                for (int i = 0; i < root.childCount; i++) { string n = root.GetChild(i).name; int us = n.LastIndexOf('_'); if (us >= 0 && n.Substring(us + 1).Contains("S")) skullIdx.Add(i); }
                Plugin.Detail($"[Gore] skull bits: {skullIdx.Count} skull pieces in the solid head");
            }
            if (skullIdx.Count == 0) return false;
            var t = root.GetChild(skullIdx[Random.Range(0, skullIdx.Count)]);
            var mf = t.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return false;
            var mesh = Object.Instantiate(mf.sharedMesh);
            var verts = mesh.vertices; mesh.RecalculateBounds();
            Vector3 mid = mesh.bounds.center;
            for (int i = 0; i < verts.Length; i++) verts[i] -= mid;
            mesh.vertices = verts; mesh.RecalculateBounds();
            var go = new GameObject("Gore skull bit");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Gibs.HeadBloodyMat();
            OwnedMesh.OwnRenderer(go);   // 1.2.84 (the mesh copy)
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.transform.position = at; go.transform.rotation = Random.rotation;
            go.transform.localScale = Vector3.Scale(t.localScale, Vector3.one * Plugin.SkullScale.Value * R(0.6f, 0.85f));
            Gibs.Throw(go.transform, v, 0.03f);
            go.AddComponent<OwnMesh>().M = mesh;   // 1.0.57: freed with the piece (also when the piece limit removes it early)
            return true;
        }

        // 1.2.60: a part a blowout tore off: a big chunk (more pieces for a bigger part), thrown
        internal static void TornPiece(Vector3 at, Vector3 v, int plates)
        {
            int np = Mathf.Clamp(plates / 3, 3, 9); float sz = Mathf.Clamp(0.95f + plates * 0.012f, 1f, 1.35f);
            Gibs.Later(() => Chunk(at, v, np, sz));
            Gibs.Spawn(Gibs.Kind.Brain, at, v * 0.8f + Random.insideUnitSphere, R(0.35f, 0.6f));
        }

        // one chunk of head: a random piece of the solid head model and some of its touching neighbours, joined into one mesh, thrown
        static bool Chunk(Vector3 at, Vector3 v, int pieces, float size)
        {
            if (Gibs.HeadCore == null) return false;
            Neighbours();
            var root = Gibs.HeadCore.transform;
            int n = root.childCount;
            if (n == 0) return false;
            var set = new List<int> { Random.Range(0, n) };
            for (int tries = 0; set.Count < pieces && tries < 30; tries++)
            {
                if (adj == null || adj.Length != n) break;
                var nb = adj[set[Random.Range(0, set.Count)]];
                if (nb.Count == 0) continue;
                int c = nb[Random.Range(0, nb.Count)];
                if (!set.Contains(c)) set.Add(c);
            }
            var ci = new List<CombineInstance>();
            foreach (int i in set)
            {
                var t = root.GetChild(i);
                var mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                ci.Add(new CombineInstance { mesh = mf.sharedMesh, transform = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) });
            }
            if (ci.Count == 0) return false;
            var mesh = new Mesh { name = "Gore head chunk" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.CombineMeshes(ci.ToArray(), true, true);
            var verts = mesh.vertices; mesh.RecalculateBounds();
            Vector3 mid = mesh.bounds.center;
            for (int i = 0; i < verts.Length; i++) verts[i] -= mid;
            mesh.vertices = verts; mesh.RecalculateBounds();
            var go = new GameObject("Gore head chunk");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Gibs.HeadMat(true);
            OwnedMesh.OwnRenderer(go);   // 1.2.84
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.transform.position = at; go.transform.rotation = Random.rotation;
            go.transform.localScale = Vector3.one * Plugin.SkullScale.Value * size;
            Gibs.Throw(go.transform, v, 0.05f + 0.03f * ci.Count);
            go.AddComponent<OwnMesh>().M = mesh;   // 1.0.57: the joined mesh was never destroyed (leaked with every head chunk)
            return true;
        }
    }

    // 1.0.57: a mesh made for one gore piece, destroyed together with it
    internal sealed class OwnMesh : MonoBehaviour
    {
        public Mesh M;
        void OnDestroy() { if (M != null) Destroy(M); }
    }
}
