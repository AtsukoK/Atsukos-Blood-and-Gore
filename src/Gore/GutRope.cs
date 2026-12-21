using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.91.23 (user: simple physics intestines hanging from the torso splits): the user's six gut strips on ropes. A rope = N points
    // (Verlet), the first two held inside the cut (some ropes are held at both ends: a loop; some have torn loose). The strip's mesh is
    // skinned to the points, so the bending is done by the graphics card. One bunch per half of a body: the ropes lie on the floor and
    // on each other, keep out of their own half, and cost nothing once they lie still; they wake when the body moves.
    // Not parented to the body (it would be taken for one of its skins): goes with the bone it hangs on. Only local, not over Fika.
    internal sealed class GutRope : MonoBehaviour
    {
        const int N = 13;
        const float H = 1f / 60f;

        sealed class Strip { public Mesh M; public float Len, Rad; }
        static Strip[] strips; static bool tried;
        static Material mat;
        static readonly List<GutRope> all = new List<GutRope>();
        internal static int Live => all.Count;

        sealed class Rope
        {
            public Vector3[] P = new Vector3[N], Q = new Vector3[N];           // now, one step ago
            public Vector3[] Cp = new Vector3[N], Cn = new Vector3[N]; public bool[] On = new bool[N];   // the surface under / in front of it
            public float Seg, R, Curl; public bool Pin, Loop; public int Marks;
            public Vector3 A0, A1, B0, B1;                                  // the held points, in the bone's space
            public Vector3 Up;
            public Transform Root; public Transform[] Bones; public SkinnedMeshRenderer Skin; public Vector3 Scale;
            public GameObject Frozen; public MeshRenderer FR; public Mesh FM;   // 1.2.91.45: a baked copy while asleep
        }

        Transform hang; bool hung; Vector3 cL, zL; float rad;
        readonly List<Rope> ropes = new List<Rope>();
        float acc, calm, awakeSince, dieAt; bool asleep, shown = true; Vector3 sleepP; Quaternion sleepQ; int tick, since;

        // ---- the strips out of the one model: loose parts, length along z, resting middle line at x = y = 0 ----
        internal static bool Ready()
        {
            if (tried) return strips != null;
            tried = true;
            try
            {
                var src = Gibs.GutStrips; var mf = src != null ? src.GetComponentInChildren<MeshFilter>(true) : null;
                var m = mf != null ? mf.sharedMesh : null;
                if (m == null || !m.isReadable) { Plugin.Log.LogWarning("[Gore] hanging guts: no model"); return false; }
                var mx = mf.transform.localToWorldMatrix;
                var v = m.vertices; var nr = m.normals; var tg = m.tangents; var uv = m.uv; var tri = m.triangles;
                for (int i = 0; i < v.Length; i++) { v[i] = mx.MultiplyPoint3x4(v[i]); nr[i] = mx.MultiplyVector(nr[i]).normalized; if (tg.Length > i) { float w = tg[i].w; Vector3 t = mx.MultiplyVector(tg[i]).normalized; tg[i] = new Vector4(t.x, t.y, t.z, w); } }
                var par = new int[v.Length]; for (int i = 0; i < par.Length; i++) par[i] = i;
                int F(int i) { while (par[i] != i) i = par[i] = par[par[i]]; return i; }
                var at = new Dictionary<Vector3, int>();
                for (int i = 0; i < v.Length; i++) { if (at.TryGetValue(v[i], out int o)) par[F(i)] = F(o); else at[v[i]] = i; }
                for (int i = 0; i < tri.Length; i += 3) { par[F(tri[i])] = F(tri[i + 1]); par[F(tri[i + 1])] = F(tri[i + 2]); }
                var parts = new Dictionary<int, List<int>>(); var idx = new int[v.Length];
                for (int i = 0; i < v.Length; i++) { int f = F(i); if (!parts.TryGetValue(f, out var l)) parts[f] = l = new List<int>(); idx[i] = l.Count; l.Add(i); }
                var done = new List<Strip>();
                foreach (var kv in parts)
                {
                    var l = kv.Value; if (l.Count < 100) continue;
                    var b = new Bounds(v[l[0]], Vector3.zero); foreach (int i in l) b.Encapsulate(v[i]);
                    float len = b.size.z, seg = len / (N - 1);
                    if (len < b.size.x * 3f) { Plugin.Log.LogWarning("[Gore] hanging guts: a part of the model is no strip, left out"); continue; }
                    var V = new List<Vector3>(l.Count); var Nn = new List<Vector3>(l.Count); var T = new List<Vector4>(l.Count); var U = new List<Vector2>(l.Count); var U1 = new List<Vector3>(l.Count); var W = new BoneWeight[l.Count];
                    for (int k = 0; k < l.Count; k++)
                    {
                        int i = l[k]; var p = new Vector3(v[i].x - b.center.x, v[i].y - b.center.y, v[i].z - b.min.z);
                        V.Add(p); Nn.Add(nr[i]); U.Add(uv[i]); if (tg.Length > i) T.Add(tg[i]);
                        U1.Add(p + Vector3.right * done.Count);   // its place at rest: the blood pattern sticks to it (shader _Rest)
                        float t = p.z / seg; int c = Mathf.Clamp(Mathf.RoundToInt(t), 0, N - 1); float f = Mathf.Clamp(t - c, -0.5f, 0.5f);
                        W[k] = new BoneWeight
                        {
                            boneIndex0 = c, weight0 = 0.75f - f * f,
                            boneIndex1 = Mathf.Max(c - 1, 0), weight1 = 0.5f * (0.5f - f) * (0.5f - f),
                            boneIndex2 = Mathf.Min(c + 1, N - 1), weight2 = 0.5f * (0.5f + f) * (0.5f + f)
                        };
                    }
                    var tr = new List<int>();
                    for (int i = 0; i < tri.Length; i += 3) if (F(tri[i]) == kv.Key) { tr.Add(idx[tri[i]]); tr.Add(idx[tri[i + 1]]); tr.Add(idx[tri[i + 2]]); }
                    var me = new Mesh { name = "Gore gut strip " + done.Count };
                    me.SetVertices(V); me.SetNormals(Nn); if (T.Count == V.Count) me.SetTangents(T); me.SetUVs(0, U); me.SetUVs(1, U1); me.SetTriangles(tr, 0);
                    me.boneWeights = W;
                    var bp = new Matrix4x4[N]; for (int i = 0; i < N; i++) bp[i] = Matrix4x4.Translate(new Vector3(0f, 0f, -i * seg));
                    me.bindposes = bp; me.RecalculateBounds();
                    UnityEngine.Object.DontDestroyOnLoad(me);
                    done.Add(new Strip { M = me, Len = len, Rad = (b.size.x + b.size.y) * 0.25f });
                }
                if (done.Count == 0) return false;
                strips = done.ToArray();
                Plugin.Log.LogInfo($"[Gore] hanging guts: {strips.Length} strips");
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] hanging guts: " + e); strips = null; }
            return strips != null;
        }

        // C: the middle of the cut (world), z: out of this half, r: the cut's radius, vel: how this half was thrown
        internal static GutRope Spawn(Transform bone, Vector3 C, Vector3 z, float r, int count, Vector3 vel)
        {
            if (bone == null || count <= 0 || !Ready()) return null;
            if (mat == null) mat = Gibs.GutStripMat();
            if (mat == null) return null;
            while (all.Count >= 24) { var old = all[0]; all.RemoveAt(0); if (old != null) Destroy(old.gameObject); }
            z.Normalize();
            var g = new GameObject("Gore hanging guts"); g.transform.position = C;
            var b = g.AddComponent<GutRope>();
            b.hang = bone; b.hung = true; b.cL = bone.InverseTransformPoint(C); b.zL = bone.InverseTransformDirection(z); b.rad = r;
            b.dieAt = float.MaxValue;
            Vector3 e1 = Vector3.Cross(z, Mathf.Abs(z.y) > 0.9f ? Vector3.right : Vector3.up).normalized, e2 = Vector3.Cross(z, e1);
            Vector3 Side(float a) => e1 * Mathf.Cos(a) + e2 * Mathf.Sin(a);
            int first = Random.Range(0, strips.Length); float a0 = Random.Range(0f, 6.28f);
            for (int k = 0; k < count; k++)
            {
                var s = strips[(first + k) % strips.Length];
                float th = Random.Range(0.5f, 0.72f), ln = th * Random.Range(1f, 1.35f);
                var o = new Rope { Seg = s.Len * ln / (N - 1), R = s.Rad * th * 0.85f, Scale = new Vector3(th, th, ln), Curl = Random.Range(1.6f, 1.9f) };
                float roll = Random.value;
                o.Pin = k == 0 || roll > 0.12f; o.Loop = o.Pin && roll > 0.72f;
                float a = a0 + k * 2.4f + Random.Range(-0.4f, 0.4f), d = r * Random.Range(0.1f, 0.5f);
                Vector3 at = C + Side(a) * d, lean = (z + Side(a) * Random.Range(0f, 0.5f)).normalized;
                o.A0 = bone.InverseTransformPoint(at - z * (o.Seg * 0.75f)); o.A1 = bone.InverseTransformPoint(at + lean * (o.Seg * 0.25f));
                float a2 = a + Random.Range(1.2f, 2.6f); Vector3 at2 = C + Side(a2) * (r * Random.Range(0.25f, 0.5f));
                o.B0 = bone.InverseTransformPoint(at2 - z * (o.Seg * 0.75f)); o.B1 = bone.InverseTransformPoint(at2 + z * (o.Seg * 0.25f));
                // starts as a small coil in the cut and spills out
                float cr = o.Seg * 0.75f, ph = Random.Range(0f, 6.28f);
                Vector3 push = vel + lean * Random.Range(0.4f, 1.5f) + Side(Random.Range(0f, 6.28f)) * 0.4f;
                if (!o.Pin) push += lean * Random.Range(0.8f, 2f) + Vector3.up * 0.5f;
                for (int i = 0; i < N; i++)
                {
                    float q = i / (N - 1f);
                    o.P[i] = at + lean * (o.Seg * 0.25f + q * o.Seg * 3f) + Side(ph + i * 1.2f) * (cr * Mathf.Min(1f, i * 0.5f));
                    o.Q[i] = o.P[i] - (push * (0.6f + 0.6f * q) + Random.insideUnitSphere * 0.3f) * H;
                }
                o.Up = Side(a + 1.57f);
                var rg = new GameObject("gut"); rg.transform.SetParent(g.transform, false); o.Root = rg.transform;
                o.Bones = new Transform[N];
                for (int i = 0; i < N; i++) { var t = new GameObject("p").transform; t.SetParent(o.Root, false); t.localScale = o.Scale; o.Bones[i] = t; }
                var sk = rg.AddComponent<SkinnedMeshRenderer>(); ShadowSwitch.Add(sk);   // 1.2.91.42
                sk.sharedMesh = s.M; sk.bones = o.Bones; sk.rootBone = o.Root; sk.sharedMaterial = mat; sk.quality = SkinQuality.Bone4;
                sk.skinnedMotionVectors = false; sk.updateWhenOffscreen = false;
                sk.localBounds = new Bounds(Vector3.zero, Vector3.one * (o.Seg * (N - 1) * 1.3f));
                o.Skin = sk; b.ropes.Add(o); b.Draw(o, 1f);
            }
            all.Add(b);
            return b;
        }

        internal static void Warm()
        {
            if (!Ready()) return;
            var t = new GameObject("Gore gut warm-up");
            try { var b = Spawn(t.transform, new Vector3(0f, -500f, 0f), Vector3.up, 0.12f, 1, Vector3.zero); if (b != null) { b.Step(); Destroy(b.gameObject); } }
            finally { Destroy(t); }
        }

        void Awake() { awakeSince = Time.time; }
        void OnDestroy() { all.Remove(this); foreach (var o in ropes) { if (o.Frozen != null) GutsFrozen--; if (o.FM != null) Destroy(o.FM); } }

        void LateUpdate()
        {
            if (hung && hang == null) { Destroy(gameObject); return; }
            bool show = hang.gameObject.activeInHierarchy;
            if (show != shown) { shown = show; foreach (var o in ropes) { if (o.Skin != null) o.Skin.enabled = show; if (o.Frozen != null) o.Frozen.SetActive(show && !suspended); } }
            if (!show) return;
            float now = Time.time;
            if (asleep)
            {
                if ((hang.position - sleepP).sqrMagnitude < 0.004f * 0.004f && Quaternion.Angle(hang.rotation, sleepQ) < 1.5f)
                {
                    // 1.2.91.45: lying still: drawn from a baked copy (no skinning every frame); its shadow follows the switch
                    if (!frozen && BodyFreeze.On && now >= freezeAt) Freeze();
                    else if (frozen && !BodyFreeze.On) Unfreeze();
                    if (frozen) foreach (var o in ropes) if (o.FR != null && o.Skin != null && o.FR.shadowCastingMode != o.Skin.shadowCastingMode) o.FR.shadowCastingMode = o.Skin.shadowCastingMode;
                    return;
                }
                asleep = false; calm = 0f; awakeSince = now; acc = 0f; since = 0;
                Unfreeze();
            }
            acc = Mathf.Min(acc + Time.deltaTime, H * 3.01f);
            bool any = false; float most = 0f;
            while (acc >= H) { acc -= H; most = Mathf.Max(most, Step()); any = true; }
            // 1.3.0.11 (user: guts move in slow frames): drawn every frame, between the last two steps (the physics stays 60 a second,
            // a VR headset shows 90+); before, frames without a step showed the old pose again
            transform.position = hang.position;   // the test room clears by place
            float alpha = Mathf.Clamp01(acc / H);
            foreach (var o in ropes) Draw(o, alpha);
            if (!any) return;
            calm = most < 0.03f ? calm + Time.deltaTime : 0f;
            // still, or 7 s of small twitching while the body itself lies still
            bool bodyStill = (hang.position - sleepP).sqrMagnitude < 0.004f * 0.004f;
            if (!bodyStill) { awakeSince = now; sleepP = hang.position; since = 0; }
            if (calm > 0.7f || now - awakeSince > 7f) { asleep = true; sleepP = hang.position; sleepQ = hang.rotation; freezeAt = now + 0.5f; }
        }

        // 1.2.91.45: the strips baked as they lie (a plain mesh each), the skinned ones not drawn; undone when it wakes
        bool frozen; float freezeAt; static bool suspended;
        void Freeze()
        {
            frozen = true;
            foreach (var o in ropes)
            {
                if (o.Skin == null || o.Frozen != null) continue;
                try
                {
                    var m = new Mesh { name = "Gore hanging guts (gore frozen)" };
                    o.Skin.BakeMesh(m); m.UploadMeshData(true);
                    var go = new GameObject("gut (gore frozen)") { layer = o.Skin.gameObject.layer };
                    go.transform.SetParent(o.Skin.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = m;
                    var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = o.Skin.sharedMaterial; r.shadowCastingMode = o.Skin.shadowCastingMode;
                    if (o.Skin.HasPropertyBlock()) { var pb = new MaterialPropertyBlock(); o.Skin.GetPropertyBlock(pb); r.SetPropertyBlock(pb); }
                    o.Frozen = go; o.FR = r; o.FM = m;
                    if (suspended) go.SetActive(false); else o.Skin.forceRenderingOff = true;
                    GutsFrozen++;
                }
                catch (System.Exception e) { if (freezeLogs++ < 5) Plugin.Log.LogWarning("[Gore] freezing hanging guts: " + e.Message); }
            }
        }
        void Unfreeze()
        {
            if (!frozen) return;
            frozen = false;
            foreach (var o in ropes)
            {
                if (o.Frozen != null) { Destroy(o.Frozen); o.Frozen = null; o.FR = null; GutsFrozen--; }
                if (o.FM != null) { Destroy(o.FM); o.FM = null; }
                if (o.Skin != null) o.Skin.forceRenderingOff = false;
            }
        }
        static int freezeLogs;
        internal static int GutsFrozen;
        // performance check: drawn skinned for a moment
        internal static void SuspendAll(bool on)
        {
            suspended = on;
            foreach (var b in all)
                foreach (var o in b.ropes)
                    if (o.Frozen != null) { o.Frozen.SetActive(!on && b.shown); if (o.Skin != null) o.Skin.forceRenderingOff = !on; }
        }

        // one step of 1/60 s; returns the fastest point (m/s)
        internal float Step()
        {
            tick++;
            int mask = Atsuko.BloodFlow.Spray.WorldMask; if (mask == 0) mask = Physics.DefaultRaycastLayers;
            Vector3 C = hang.TransformPoint(cL), z = hang.TransformDirection(zL).normalized, g = Physics.gravity * (H * H);
            since++; float damp = Mathf.Lerp(0.988f, 0.86f, (since - 150) / 240f);   // comes to rest for sure: thicker after 2.5 s without the body moving
            foreach (var o in ropes)
            {
                Vector3 a0 = hang.TransformPoint(o.A0), a1 = hang.TransformPoint(o.A1), b0 = hang.TransformPoint(o.B0), b1 = hang.TransformPoint(o.B1);
                // the body was set somewhere else (a synced body, a replay jumped): along with it
                if (o.Pin) { var jump = a0 - o.P[0]; if (jump.sqrMagnitude > 1f) for (int i = 0; i < N; i++) { o.P[i] += jump; o.Q[i] += jump; o.On[i] = false; } }
                for (int i = 0; i < N; i++)
                {
                    var p = o.P[i]; var d = (p - o.Q[i]) * damp;
                    if (d.sqrMagnitude > 0.2f * 0.2f) d = d.normalized * 0.2f;   // 12 m/s at most
                    o.Q[i] = p; var to = p + d + g;
                    Feel(o, i, p, to, mask);
                    o.P[i] = to;
                }
                for (int it = 0; it < 10; it++)
                {
                    if (o.Pin) { o.P[0] = a0; o.P[1] = a1; if (o.Loop) { o.P[N - 1] = b0; o.P[N - 2] = b1; } }
                    for (int i = 0; i + 2 < N; i++)
                    {   // never folded sharply, a little curled
                        var d = o.P[i + 2] - o.P[i]; float l = d.magnitude; if (l < 1e-5f) continue;
                        float lo = o.Seg * 1.35f, hi = o.Seg * o.Curl, k = l < lo ? (lo - l) * 0.25f : l > hi ? (hi - l) * 0.04f : 0f;
                        if (k == 0f) continue;
                        d *= k / l; o.P[i] -= d; o.P[i + 2] += d;
                    }
                    for (int i = 0; i + 1 < N; i++)
                    {
                        var d = o.P[i + 1] - o.P[i]; float l = d.magnitude; if (l < 1e-5f) continue;
                        d *= (l - o.Seg) / l * 0.5f; o.P[i] += d; o.P[i + 1] -= d;
                    }
                    if ((it & 1) == 1) for (int i = 2; i < N; i++) { if (o.Loop && i >= N - 2) break; KeepOut(o, i, C, z); Floor(o, i); }
                }
                if (o.Pin) { o.P[0] = a0; o.P[1] = a1; if (o.Loop) { o.P[N - 1] = b0; o.P[N - 2] = b1; } }
            }
            if ((tick & 1) == 0) Apart();
            float most = 0f;
            foreach (var o in ropes)
                for (int i = 0; i < N; i++)
                {
                    if (o.On[i])
                    {
                        var d = o.P[i] - o.Cp[i]; float h = Vector3.Dot(d, o.Cn[i]);
                        if (h < o.R * 1.15f)
                        {   // wet: slides a little, sticks
                            var v = o.P[i] - o.Q[i]; float vn = Vector3.Dot(v, o.Cn[i]);
                            if (vn < -1.2f * H && o.Marks < 2 && i % 4 == 2) { o.Marks++; Blood.GibHit(o.Cp[i], o.Cn[i], v / H, 0.03f); }
                            if (h < o.R) o.P[i] += o.Cn[i] * (o.R - h);
                            v = (v - o.Cn[i] * vn) * 0.55f; if (v.sqrMagnitude < 0.0006f * 0.0006f) { v = Vector3.zero; }
                            o.Q[i] = o.P[i] - v;
                        }
                    }
                    most = Mathf.Max(most, (o.P[i] - o.Q[i]).sqrMagnitude);
                }
            return Mathf.Sqrt(most) / H;
        }

        // what lies under the point (looked at every other step), or in its way when it is fast
        void Feel(Rope o, int i, Vector3 p, Vector3 to, int mask)
        {
            var d = to - p; float l = d.magnitude;
            if (l > o.R * 0.6f && Physics.Raycast(p, d / l, out var h, l + o.R, mask, QueryTriggerInteraction.Ignore)) { o.On[i] = true; o.Cp[i] = h.point; o.Cn[i] = h.normal; return; }
            if (((i + tick) & 1) != 0) return;
            if (o.On[i] && o.Cn[i].y < 0.4f && Mathf.Abs(Vector3.Dot(p - o.Cp[i], o.Cn[i])) < o.R * 1.5f && (tick & 7) != 0) return;   // at a wall
            o.On[i] = Physics.Raycast(p + Vector3.up * 0.12f, Vector3.down, out h, 0.32f, mask, QueryTriggerInteraction.Ignore);
            if (o.On[i]) { o.Cp[i] = h.point; o.Cn[i] = h.normal; }
        }

        static void Floor(Rope o, int i)
        {
            if (!o.On[i]) return;
            float h = Vector3.Dot(o.P[i] - o.Cp[i], o.Cn[i]);
            if (h < o.R && h > -0.25f) o.P[i] += o.Cn[i] * (o.R - h);
        }

        // not inside its own half: a round block behind the cut
        void KeepOut(Rope o, int i, Vector3 C, Vector3 z)
        {
            var d = o.P[i] - C; float s = Vector3.Dot(d, z);
            if (s > o.R || s < -0.4f) return;
            var side = d - z * s; float r = side.magnitude, R = rad * 0.85f + o.R;
            if (r >= R) return;
            if (s > -0.07f && r < rad * 0.8f) o.P[i] += z * ((o.R - s) * 0.5f);
            else if (r > 1e-4f) o.P[i] += side * ((R - r) / r * 0.5f);
        }

        // the ropes lie on each other, not through each other
        void Apart()
        {
            for (int a = 0; a < ropes.Count; a++)
                for (int b = a; b < ropes.Count; b++)
                {
                    var A = ropes[a]; var B = ropes[b]; float R = (A.R + B.R) * 0.9f;
                    for (int i = 2; i < N; i++)
                        for (int j = a == b ? i + 3 : 2; j < N; j++)
                        {
                            var d = B.P[j] - A.P[i]; float q = d.sqrMagnitude; if (q >= R * R || q < 1e-9f) continue;
                            float l = Mathf.Sqrt(q); d *= (R - l) / l * 0.2f;
                            A.P[i] -= d; A.Q[i] -= d; B.P[j] += d; B.Q[j] += d;
                        }
                }
        }

        static readonly Vector3[] X = new Vector3[N];
        void Draw(Rope o, float alpha)
        {
            if (o.Root == null) return;
            for (int i = 0; i < N; i++) X[i] = Vector3.LerpUnclamped(o.Q[i], o.P[i], alpha);
            if (o.Pin && hang != null)
            {   // the held ends where the body is this frame (it moves every frame, the steps do not)
                X[0] = hang.TransformPoint(o.A0); X[1] = hang.TransformPoint(o.A1);
                if (o.Loop) { X[N - 1] = hang.TransformPoint(o.B0); X[N - 2] = hang.TransformPoint(o.B1); }
            }
            o.Root.position = X[N / 2];
            Vector3 up = o.Up;
            for (int i = 0; i < N; i++)
            {
                Vector3 t = X[Mathf.Min(i + 1, N - 1)] - X[Mathf.Max(i - 1, 0)];
                t = t.sqrMagnitude > 1e-9f ? t.normalized : Vector3.forward;
                up -= t * Vector3.Dot(up, t); if (up.sqrMagnitude < 1e-6f) up = Vector3.Cross(t, Mathf.Abs(t.y) > 0.9f ? Vector3.right : Vector3.up);
                up.Normalize(); if (i == 0) o.Up = up;
                // lying on something: the flat side down
                Vector3 u = up;
                if (o.On[i] && Vector3.Dot(X[i] - o.Cp[i], o.Cn[i]) < o.R * 1.6f) { var n = o.Cn[i] - t * Vector3.Dot(o.Cn[i], t); if (n.sqrMagnitude > 0.05f) { n.Normalize(); if (Vector3.Dot(n, up) < 0f) n = -n; u = Vector3.Slerp(up, n, 0.6f); up = u; } }   // carried on to the next point: no flips, which pinch the skin
                o.Bones[i].SetPositionAndRotation(X[i], Quaternion.LookRotation(t, u));
            }
        }
    }
}
