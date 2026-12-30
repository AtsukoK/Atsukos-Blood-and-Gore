using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static partial class Head
    {
        sealed class ChunkState { public float Damage; public int Chunks; public bool Burst; }
        internal static bool Burst(GoreBody b) => b != null && chunkStates.TryGetValue(b, out var st) && st.Burst;
        static readonly Dictionary<GoreBody, ChunkState> chunkStates = new Dictionary<GoreBody, ChunkState>();
        const int MaxChunksPerHead = 16;

        static float R(float a, float b) => Random.Range(a, b);

        static readonly int sT_head_chunks = Atsuko.Gore.Steps.Id("head chunks");
        internal static void Chunks(Player p, GoreBody b, Transform head, Vector3 at, Vector3 dir, float power, bool exit, bool force)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (Atsuko.BloodFlow.KillTest.Off("BURST")) return;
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
                st.Burst = true;
                float share = Blowouts ? (BlowShare >= 0f ? BlowShare : ShareOf(Punch)) : 0f;
                bool follow = share > 0f && Plugin.HeadPiecesFollow != null && Plugin.HeadPiecesFollow.Value;
                Vector3 org = follow ? centre + (dir + up * 0.45f).normalized * 0.075f : from;
                float spread = follow ? 0.035f + 0.03f * share : 0.04f, grow = follow ? 1f + 0.25f * share : 1f;
                long pf = Prof.Now;
                int n = Random.Range(4, 7);
                for (int i = 0; i < n && st.Chunks < MaxChunksPerHead; i++)
                {
                    Vector3 v = (dir * 0.6f + outN * 0.6f + up * 0.35f + Random.insideUnitSphere * 0.5f).normalized * R(2.5f, 5.5f) * Mathf.Clamp(power, 0.8f, 1.6f);
                    Vector3 cat = org + Random.insideUnitSphere * spread; int cp = Random.Range(3, 7), cs = Random.Range(1, int.MaxValue); float cz = R(0.95f, 1.1f) * grow;
                    Gibs.Later(() => { var k2 = Random.state; Random.InitState(cs); try { Chunk(cat, v, cp, cz); } finally { Random.state = k2; } }); made++; st.Chunks++;
                }
                Prof.Add("burst: chunks", pf); pf = Prof.Now;
                int brains = Random.Range(2, 4), bones = Random.Range(2, 4);
                for (int i = 0; i < bones; i++)
                {
                    Vector3 v = (dir * 0.6f + outN * 0.5f + up * 0.3f + Random.insideUnitSphere * 0.7f).normalized * R(2.5f, 5.5f) * Mathf.Clamp(power, 0.8f, 1.6f);
                    Vector3 sat = from + Random.insideUnitSphere * 0.03f; int ss = Random.Range(1, int.MaxValue);
                    Gibs.Later(() => { var k2 = Random.state; Random.InitState(ss); try { SkullBit(sat, v); } finally { Random.state = k2; } }); bits++;
                }
                bones = 0;
                for (int i = 0; i < brains + bones; i++)
                {
                    var kind = i < brains ? Gibs.Kind.Brain : Gibs.Kind.Bone;
                    Vector3 v = (dir * 0.6f + outN * 0.5f + up * 0.3f + Random.insideUnitSphere * 0.7f).normalized * R(2f, 5f) * Mathf.Clamp(power, 0.8f, 1.6f);
                    Gibs.Spawn(kind, from + Random.insideUnitSphere * 0.03f, v, kind == Gibs.Kind.Brain ? R(0.35f, 0.6f) : R(0.15f, 0.3f));
                    bits++;
                }
                int bloodSeed = Random.Range(1, int.MaxValue);
                Transform pTr = ((Component)p).transform;
                bool blown = false; Vector3 hole = at, hn = outN;
                try { blown = Blow(p, b, head, at, dir, outN, power, out hole, out hn); } catch (System.Exception e) { Plugin.Log.LogError("[Gore] head blow: " + e); }
                Axes(head, out var hf, out var hu);
                Vector3 mid = blown ? BlowCentre : head.position + hu * Plugin.SkullUp.Value + hf * Plugin.SkullForward.Value;
                Vector3 ax = blown ? BlowAxis : outN;
                Prof.Add("burst: blow", pf); pf = Prof.Now;
                if (follow) { int extra = Extra(st, blown, from, dir, up, power, share, made); made += extra >> 8; bits += extra & 0xff; }
                Vector3 bcL = BlowCentre, baL = BlowAxis; float brL = BlowR, bhrL = BlowHoleR;
                System.Action blood = () =>
                {
                    var rs = Random.state; Random.InitState(bloodSeed);
                    try
                    {
                        Blood.Burst(from, (dir + outN).normalized, 1f, 1.5f, pTr, true);
                        Blood.Burst(from, (outN + up * 0.5f).normalized, 0.9f, 1.3f, pTr, true);
                        Blood.Burst(from, dir, 0.8f, 1.2f, pTr, true);
                        if (blown) { Blood.Gush(head, mid + ax * 0.01f, (hn + dir * 0.3f).normalized, Mathf.Clamp(power, 0.8f, 1.3f)); Blood.Bowl(head, bcL, baL, brL, bhrL); }
                        else Blood.Gush(head, mid + ax * 0.01f, (outN + up * 0.5f).normalized, Mathf.Clamp(power, 0.8f, 1.3f));
                        Blood.HeadBlood(mid + (blown ? baL * brL * 0.3f : Vector3.zero), dir, power, pTr);
                        Vector3 bo = blown ? bcL + baL * brL * 0.6f : at;
                        Blood.Squib(bo, (blown ? hn : outN) + dir * 0.5f, 1.9f * Mathf.Clamp(power, 0.8f, 1.3f), true);
                        Blood.Squib(bo, (blown ? hn : outN) + dir * 0.2f + up * 0.3f, 1.5f * Mathf.Clamp(power, 0.8f, 1.3f), true);
                        int ns = Plugin.HeadSpurts.Value;
                        if (ns > 0)
                        {
                            Vector3 sc = mid + ax * (blown ? brL * 0.45f : 0.03f), sn = blown ? hn : outN;
                            Vector3 main = blown ? (hn + dir * 0.3f).normalized : (outN + up * 0.5f).normalized;
                            Vector3 t1 = Vector3.Cross(sn, Mathf.Abs(sn.y) > 0.9f ? Vector3.right : Vector3.up).normalized, t2 = Vector3.Cross(sn, t1);
                            float a0 = R(0f, 360f);
                            for (int i = 0; i < ns; i++)
                            {
                                float az = (a0 + 360f * i / ns + R(-20f, 20f)) * Mathf.Deg2Rad, tilt = R(35f, 75f) * Mathf.Deg2Rad;
                                Vector3 side = t1 * Mathf.Cos(az) + t2 * Mathf.Sin(az);
                                Vector3 d = (sn * Mathf.Cos(tilt) + side * Mathf.Sin(tilt) + dir * 0.25f).normalized;
                                if (Vector3.Dot(d, main) > 0.9f) d = (d + side * 0.6f).normalized;
                                Blood.Spurt(head, sc + side * R(0.005f, 0.015f), d, R(0.9f, 1.4f) * Mathf.Clamp(power, 0.8f, 1.3f), R(0.3f, 0.7f));
                            }
                        }
            
                    }
                    catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] head explode blood: " + e.Message); }
                    finally { Random.state = rs; }
                };
                if (Gibs.InPump) blood(); else Gibs.LaterFirst(blood);
            }
            else
            {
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
        } finally { Atsuko.Gore.Steps.Add(sT_head_chunks, __st0); } }

        const int MaxChunksFollow = 28;
        static int Extra(ChunkState st, bool blown, Vector3 from, Vector3 dir, Vector3 up, float power, float share, int had)
        {
            float k = Mathf.Lerp(0f, 1.4f, Mathf.InverseLerp(0.25f, 0.85f, share)) * Plugin.HeadPiecesAmt.Value;
            if (k <= 0.01f) return 0;
            var keep = Random.state;
            int seed = Random.Range(int.MinValue, int.MaxValue);
            Random.state = keep;
            Random.InitState(seed ^ 0x5bd1e995);
            int chunks = 0, bits = 0;
            bool shadowLater = Plugin.GoreShadows != null && Plugin.GoreShadows.Value;
            try
            {
                Vector3 c = blown ? BlowCentre : from, ax = blown ? BlowAxis : (dir + up * 0.45f).normalized;
                float reach = blown ? BlowR : 0.05f;
                int nc = Mathf.RoundToInt(Mathf.Max(had, 4) * k), nb = Mathf.RoundToInt(3f * k), nbr = Mathf.RoundToInt(2f * k);
                Vector3 hc = blown ? BlowCentre : from - ax * 0.05f;
                for (int i = 0; i < nc && st.Chunks < MaxChunksFollow; i++)
                {
                    Vector3 outD = (ax + Random.insideUnitSphere * 0.85f).normalized;
                    Vector3 at = hc + outD * R(0.075f, 0.1f);
                    bool slow = Random.value < 0.45f;
                    Vector3 v = (outD * 0.8f + dir * 0.4f + up * 0.25f + Random.insideUnitSphere * 0.35f).normalized * (slow ? R(1.2f, 2.8f) : R(2.5f, 5.5f) * Mathf.Clamp(power, 0.8f, 1.6f));
                    int pcs = Random.Range(4, 8), cs = Random.Range(1, int.MaxValue); float sz = R(1f, 1.2f) * (1f + 0.2f * share);
                    chunks++; st.Chunks++;
                    Gibs.Later(() =>
                    {
                        var k2 = Random.state; Random.InitState(cs);
                        try
                        {
                            if (Chunk(at, v, pcs, sz) && shadowLater && LastChunk != null)
                            { var r = LastChunk.GetComponent<MeshRenderer>(); var sg = Flyers.Last != null && ReferenceEquals(Flyers.Last.G, LastChunk) ? Flyers.Last : null; if (r != null && sg != null) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; sg.ShadowLater = r; } }
                        }
                        finally { Random.state = k2; }
                    });
                }
                for (int i = 0; i < nb; i++)
                {
                    Vector3 v = (ax * 0.6f + dir * 0.5f + up * 0.3f + Random.insideUnitSphere * 0.7f).normalized * R(2f, 5f) * Mathf.Clamp(power, 0.8f, 1.6f);
                    if (SkullBit(hc + (ax + Random.insideUnitSphere * 0.8f).normalized * R(0.07f, 0.095f), v)) bits++;
                }
                for (int i = 0; i < nbr; i++)
                {
                    Vector3 v = (ax * 0.6f + dir * 0.5f + up * 0.3f + Random.insideUnitSphere * 0.7f).normalized * R(1.5f, 4.5f) * Mathf.Clamp(power, 0.8f, 1.6f);
                    Gibs.Spawn(Gibs.Kind.Brain, hc + (ax + Random.insideUnitSphere * 0.7f).normalized * R(0.05f, 0.08f), v, R(0.35f, 0.6f));
                    bits++;
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] head burst extra pieces: " + e.Message); }
            finally { Random.state = keep; }
            return (chunks << 8) | Mathf.Min(bits, 255);
        }

        static List<int> skullIdx;
        internal static bool SkullBit(Vector3 at, Vector3 v)
        {
            if (Gibs.HeadCore == null || Atsuko.BloodFlow.KillTest.NoPieces) return false;
            if (Gibs.InPump) return SkullBitNow(at, v);
            int seed = Random.Range(1, int.MaxValue); float t0 = Time.time;
            Gibs.Later(() => { var k = Random.state; Random.InitState(seed); try { Gibs.Along(ref at, ref v, t0); SkullBitNow(at, v); } finally { Random.state = k; } });
            return true;
        }
        static bool Chunk(Vector3 at, Vector3 v, int pieces, float size)
        {
            if (Gibs.HeadCore == null || Atsuko.BloodFlow.KillTest.NoPieces) return false;
            if (Gibs.InPump) return ChunkNow(at, v, pieces, size);
            int seed = Random.Range(1, int.MaxValue); float t0 = Time.time;
            Gibs.Later(() => { var k = Random.state; Random.InitState(seed); try { Gibs.Along(ref at, ref v, t0); ChunkNow(at, v, pieces, size); } finally { Random.state = k; } });
            return true;
        }

        static readonly int sT_skull_bit = Atsuko.Gore.Steps.Id("skull bit");
        static bool SkullBitNow(Vector3 at, Vector3 v)
        { long __st1 = Atsuko.Gore.Steps.T0(); try {
            if (Gibs.HeadCore == null || Atsuko.BloodFlow.KillTest.NoPieces) return false;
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
            CacheFor(root);
            if (!skullMeshes.TryGetValue(t.GetSiblingIndex(), out var mesh) || mesh == null)
            {
                mesh = BuildSkull(t); if (mesh == null) return false;
                skullMeshes[t.GetSiblingIndex()] = mesh;
            }
            var go = new GameObject("Gore skull bit");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Gibs.HeadBloodyMat();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.transform.position = at; go.transform.rotation = Random.rotation;
            go.transform.localScale = Vector3.Scale(t.localScale, Vector3.one * Plugin.SkullScale.Value * R(0.6f, 0.85f));
            Gibs.Throw(go.transform, v, 0.03f);
            return true;
        } finally { Atsuko.Gore.Steps.Add(sT_skull_bit, __st1); } }

        internal static void TornPiece(Vector3 at, Vector3 v, int plates)
        {
            int np = Mathf.Clamp(plates / 3, 3, 9); float sz = Mathf.Clamp(0.95f + plates * 0.012f, 1f, 1.35f);
            Gibs.Later(() => Chunk(at, v, np, sz));
            Gibs.Spawn(Gibs.Kind.Brain, at, v * 0.8f + Random.insideUnitSphere, R(0.35f, 0.6f));
        }

        static GameObject LastChunk;
        const int ChunkVariants = 6;
        static readonly Dictionary<int, Mesh> chunkMeshes = new Dictionary<int, Mesh>(), skullMeshes = new Dictionary<int, Mesh>();
        static System.IntPtr cacheRoot; internal static int meshesMade;
        static Mesh BuildChunk(Transform root, List<int> set)
        {
            var ci = new List<CombineInstance>();
            foreach (int i in set)
            {
                var t = root.GetChild(i);
                var mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                ci.Add(new CombineInstance { mesh = mf.sharedMesh, transform = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) });
            }
            if (ci.Count == 0) return null;
            var mesh = new Mesh { name = "Gore head chunk (shared)" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.CombineMeshes(ci.ToArray(), true, true);
            var verts = mesh.VertRead(); mesh.RecalculateBounds();
            Vector3 mid = mesh.bounds.center;
            for (int i = 0; i < verts.Length; i++) verts[i] -= mid;
            mesh.SetVertices(verts); mesh.RecalculateBounds(); mesh.UploadMeshData(false);
            Object.DontDestroyOnLoad(mesh); meshesMade++;
            return mesh;
        }
        static Mesh BuildSkull(Transform t)
        {
            var mf = t.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return null;
            var mesh = Object.Instantiate(mf.sharedMesh); mesh.name = "Gore skull bit (shared)";
            var verts = mesh.VertRead(); mesh.RecalculateBounds();
            Vector3 mid = mesh.bounds.center;
            for (int i = 0; i < verts.Length; i++) verts[i] -= mid;
            mesh.SetVertices(verts); mesh.RecalculateBounds(); mesh.UploadMeshData(false);
            Object.DontDestroyOnLoad(mesh); meshesMade++;
            return mesh;
        }

        static readonly System.Random warmRnd = new System.Random(12345);
        static int warmKey = -1, warmSkull = -1; static bool warmLogged; static readonly System.Diagnostics.Stopwatch warmWatch = new System.Diagnostics.Stopwatch();
        internal static void WarmChunks()
        {
            if (Gibs.HeadCore == null || Plugin.HeadChunks == null || !Plugin.HeadChunks.Value) return;
            var root = Gibs.HeadCore.transform;
            CacheFor(root);
            if (warmKey >= 7 * ChunkVariants && warmSkull >= 0 && skullIdx != null && warmSkull >= skullIdx.Count) return;
            int n = root.childCount; if (n == 0) return;
            if (!warmLogged) { warmLogged = true; warmWatch.Restart(); }
            Neighbours();
            if (skullIdx == null)
            {
                skullIdx = new List<int>();
                for (int i = 0; i < n; i++) { string nm = root.GetChild(i).name; int us = nm.LastIndexOf('_'); if (us >= 0 && nm.Substring(us + 1).Contains("S")) skullIdx.Add(i); }
            }
            if (warmSkull < 0) warmSkull = 0;
            if (warmSkull < skullIdx.Count)
            {
                int ix = skullIdx[warmSkull++];
                if (!skullMeshes.TryGetValue(ix, out var sm) || sm == null) { var m = BuildSkull(root.GetChild(ix)); if (m != null) skullMeshes[ix] = m; }
                return;
            }
            if (warmKey < 0) warmKey = 0;
            if (warmKey < 7 * ChunkVariants)
            {
                int pieces = warmKey / ChunkVariants + 1, variant = warmKey % ChunkVariants; warmKey++;
                int key = pieces * 16 + variant;
                if (chunkMeshes.TryGetValue(key, out var have) && have != null) return;
                var set = new List<int> { warmRnd.Next(0, n) };
                for (int tries = 0; set.Count < pieces && tries < 30; tries++)
                {
                    if (adj == null || adj.Length != n) break;
                    var nb = adj[set[warmRnd.Next(0, set.Count)]];
                    if (nb.Count == 0) continue;
                    int c = nb[warmRnd.Next(0, nb.Count)];
                    if (!set.Contains(c)) set.Add(c);
                }
                var mesh = BuildChunk(root, set);
                if (mesh != null) chunkMeshes[key] = mesh;
                if (warmKey >= 7 * ChunkVariants) Plugin.Detail($"[Gore] head chunk library ready: {chunkMeshes.Count} chunks, {skullMeshes.Count} skull bits ({warmWatch.ElapsedMilliseconds} ms since it started)");
            }
        }

        static void CacheFor(Transform root)
        {
            var ptr = root.Pointer;
            if (ptr == cacheRoot) return;
            foreach (var m in chunkMeshes.Values) if (m != null) Object.Destroy(m);
            foreach (var m in skullMeshes.Values) if (m != null) Object.Destroy(m);
            chunkMeshes.Clear(); skullMeshes.Clear(); cacheRoot = ptr; warmKey = -1; warmSkull = -1; warmLogged = false;
        }
        static readonly int sT_chunk_mesh = Atsuko.Gore.Steps.Id("chunk mesh");
        static bool ChunkNow(Vector3 at, Vector3 v, int pieces, float size)
        { long __st2 = Atsuko.Gore.Steps.T0(); try {
            if (Gibs.HeadCore == null || Atsuko.BloodFlow.KillTest.NoPieces) return false;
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
            int variant = Random.Range(0, ChunkVariants);
            CacheFor(root);
            int key = Mathf.Clamp(pieces, 1, 12) * 16 + variant;
            if (!chunkMeshes.TryGetValue(key, out var mesh) || mesh == null)
            {
                mesh = BuildChunk(root, set);
                if (mesh == null) return false;
                chunkMeshes[key] = mesh;
            }
            var go = new GameObject("Gore head chunk");
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = Gibs.HeadMat(true);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            go.transform.position = at; go.transform.rotation = Random.rotation;
            go.transform.localScale = Vector3.one * Plugin.SkullScale.Value * size;
            Gibs.Throw(go.transform, v, 0.05f + 0.03f * set.Count);
            LastChunk = go;
            return true;
        } finally { Atsuko.Gore.Steps.Add(sT_chunk_mesh, __st2); } }
    }

    internal sealed class OwnMesh : MonoBehaviour
    {
        public OwnMesh(System.IntPtr p) : base(p) { }
        public Mesh M;
        void OnDestroy() { if (M != null) Destroy(M); }
    }
}
