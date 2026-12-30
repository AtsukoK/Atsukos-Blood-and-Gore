using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using System.Threading.Tasks;

namespace Atsuko.BloodFlow
{
    internal static class Airborne
    {
        struct D { public Vector3 P0, V0; public float T0, T1, W, K, S; }
        static readonly D[] list = new D[6000]; static int cnt; internal static int Count => cnt;
        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Matrix4x4> mats = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Matrix4x4>(1023);
        static Mesh mesh, tear;
        static Material mat;
        internal static int Made, Peak;
        internal static int Live => cnt;
        internal static Shader DropShader;

        static bool Ready()
        {
            if (mat != null) return true;
            if (DropShader == null) return false;
            mat = new Material(DropShader) { enableInstancing = true };
            mat.SetColor("_Color", new Color(0.17f, 0.007f, 0.005f));
            mesh = Ball();
            tear = Tear();
            return true;
        }

        internal static void Add(Vector3 p0, Vector3 v0, float t0, float t1, float w, float k = 0f, float stretch = 0f)
        {
            if (!Plugin.VisibleDrops.Value || t1 <= t0 || cnt >= list.Length || !Ready()) return;
            list[cnt++] = new D { P0 = p0, V0 = v0, T0 = t0, T1 = t1, W = w, K = k, S = stretch };
            Made++;
            if (cnt > Peak) Peak = cnt;
        }

        internal static void Mist(Vector3 p, Vector3 dir, float deg, int n, float speed)
        {
            if (!Plugin.VisibleDrops.Value || n <= 0 || !Ready()) return;
            float now = Time.time;
            Vector3 side = Vector3.Cross(dir, Mathf.Abs(dir.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
            for (int i = 0; i < n; i++)
            {
                Vector3 d = Quaternion.AngleAxis(Random.Range(0f, 360f), dir) * (Quaternion.AngleAxis(Random.Range(0f, deg) * Mathf.Sqrt(Random.value), side) * dir);
                Add(p + Random.insideUnitSphere * 0.01f, d * speed * Random.Range(0.4f, 1.2f), now, now + Random.Range(0.18f, 0.45f), Random.Range(0.0012f, 0.003f), Random.Range(4f, 8f));
            }
        }

        static readonly List<Matrix4x4> segs = new List<Matrix4x4>(1024);
        internal static int SegPeak;
        internal static void Seg(Vector3 a, Vector3 b, float w)
        {
            if (!Plugin.VisibleDrops.Value || segs.Count >= 4000 || !Ready()) return;
            Vector3 d = b - a; float l = d.magnitude;
            var r = l > 1e-4f ? Quaternion.LookRotation(d / l) : Quaternion.identity;
            segs.Add(Matrix4x4.TRS((a + b) * 0.5f, r, new Vector3(w, w, l * 1.5f + w)));
        }

        internal static void Clear() { Wait(); cnt = 0; segs.Clear(); }
        internal static bool TestParts(out Mesh m, out Mesh t, out Material mt) { m = null; t = null; mt = null; if (!Ready()) return false; m = mesh; t = tear; mt = mat; return true; }

        internal static void Draw(Vector3 cam)
        {
            Wait();
            if ((cnt == 0 && segs.Count == 0) || mat == null) return; if (KillTest.NoDrops) { cnt = 0; segs.Clear(); return; }
            float now = Time.time, sz = Plugin.DropSize.Value;
            Vector3 g = Physics.gravity;
            int n = 0;
            if (segs.Count > SegPeak) SegPeak = segs.Count;
            for (int i = 0; i < segs.Count; i++)
            {
                mats[n++] = segs[i];
                if (n == mats.Length) { if (!PerfCheck.NoAir) Graphics.DrawMeshInstanced(mesh, 0, mat, mats, n, null, ShadowCastingMode.Off, false); n = 0; }
            }
            segs.Clear();
            if (n > 0) { if (!PerfCheck.NoAir) Graphics.DrawMeshInstanced(mesh, 0, mat, mats, n, null, ShadowCastingMode.Off, false); n = 0; }
            if (cnt == 0) return;
            if (KillPhases.On && !compared && cnt > 800) { compared = true; jRoom = TestRoom.Space(out jMin, out jMax); Compare(now, sz, g, cam); }
            for (int i = cnt - 1; i >= 0; i--) if (now >= list[i].T1) list[i] = list[--cnt];
            if (cnt == 0) return;
            jNow = now; jSz = sz; jG = g; jCam = cam; jCnt = cnt; jRoom = TestRoom.Space(out jMin, out jMax);
            int parts = (cnt + Chunk - 1) / Chunk;
            if (outs.Length < parts) { System.Array.Resize(ref outs, parts); System.Array.Resize(ref outN, parts); }
            for (int i = 0; i < parts; i++) if (outs[i] == null) outs[i] = new Matrix4x4[Chunk * 4];
            jParts = parts;
            if (cnt >= 150 && !jobsBad && !MainOnly)
            {
                try { jobs = new Task[parts]; for (int i = 0; i < parts; i++) { int k = i; jobs[i] = Atsuko.Gore.Crew.Run(() => { try { Part(k); } catch (System.Exception) { outN[k] = 0; jobFault = true; } }); } running = true; return; }
                catch (System.Exception e) { jobsBad = true; Plugin.Log.LogWarning("[BloodFlow] drops on the worker threads not usable, back to the main thread: " + e.Message); }
            }
            for (int i = 0; i < parts; i++) Part(i);
            Hand();
        }

        internal static bool MainOnly;
        const int Chunk = 255;
        static Matrix4x4[][] outs = new Matrix4x4[0][]; static int[] outN = new int[0];
        static float jNow, jSz; static Vector3 jG, jCam, jMin, jMax; static bool jRoom, running, jobsBad = System.Environment.GetEnvironmentVariable("BG_NODROPJOBS") == "1"; static volatile bool jobFault; static int jCnt, jParts; static Task[] jobs;
        static void Part(int i)
        {
            var o = outs[i]; int n = 0;
            for (int k = i * Chunk, e = System.Math.Min(jCnt, k + Chunk); k < e; k++)
                if (jNow >= list[k].T0) n += Pieces(ref list[k], jNow, jSz, jG.x, jG.y, jG.z, jCam, o, n);
            outN[i] = n;
        }
        static void Wait() { if (running) { running = false; Task.WaitAll(jobs); } }
        internal static void Finish()
        {
            if (!running) return;
            Wait();
            if (jobFault) { jobFault = false; jobsBad = true; Plugin.Log.LogWarning("[BloodFlow] drops on the worker threads failed, back to the main thread"); for (int i = 0; i < jParts; i++) Part(i); }
            Hand();
        }
        internal static string Drawn = "";
        static void Hand()
        {
            if (KillTest.Running) { int all = 0; for (int i = 0; i < jParts; i++) all += outN[i]; Drawn = $"{jCnt} drops, {all} pieces drawn ({(jobsBad || MainOnly || jCnt < 150 ? "main thread" : "worker threads")}), first at {(all > 0 ? ((Vector3)outs[0][0].GetColumn(3)).ToString("0.00") : "-")}"; }
            int n = 0;
            for (int i = 0; i < jParts; i++)
            {
                int c = outN[i], from = 0;
                while (from < c)
                {
                    int m = System.Math.Min(c - from, mats.Length - n);
                    Mem.Put<UnityEngine.Matrix4x4, Matrix4x4>(mats, n, new System.ReadOnlySpan<Matrix4x4>(outs[i], from, m)); from += m; n += m;
                    if (n == mats.Length) { if (!PerfCheck.NoAir) Graphics.DrawMeshInstanced(tear, 0, mat, mats, n, null, ShadowCastingMode.Off, false); n = 0; }
                }
            }
            if (n > 0) if (!PerfCheck.NoAir) Graphics.DrawMeshInstanced(tear, 0, mat, mats, n, null, ShadowCastingMode.Off, false);
        }

        static float Rep(float x) => x - (float)System.Math.Floor(x);
        static int Pieces(ref D d, float now, float sz, float gx, float gy, float gz, Vector3 cam, Matrix4x4[] o, int n)
        {
            float t = now - d.T0, px, py, pz, vx, vy, vz;
            if (d.K > 0f)
            {
                float e = System.MathF.Exp(-d.K * t), q = (1f - e) / d.K, h = 0.2f * t * t, u = 0.4f * t;
                px = d.P0.x + d.V0.x * q + gx * h; py = d.P0.y + d.V0.y * q + gy * h; pz = d.P0.z + d.V0.z * q + gz * h;
                vx = d.V0.x * e + gx * u; vy = d.V0.y * e + gy * u; vz = d.V0.z * e + gz * u;
            }
            else
            {
                float h = 0.5f * t * t;
                px = d.P0.x + d.V0.x * t + gx * h; py = d.P0.y + d.V0.y * t + gy * h; pz = d.P0.z + d.V0.z * t + gz * h;
                vx = d.V0.x + gx * t; vy = d.V0.y + gy * t; vz = d.V0.z + gz * t;
            }
            float cx = px - cam.x, cy = py - cam.y, cz = pz - cam.z;
            if (cx * cx + cy * cy + cz * cz > 45f * 45f && !(jRoom && px >= jMin.x && px <= jMax.x && py >= jMin.y && py <= jMax.y && pz >= jMin.z && pz <= jMax.z)) return 0;
            float w = d.W * sz, sp = System.MathF.Sqrt(vx * vx + vy * vy + vz * vz);
            float len = d.S > 0f ? System.Math.Min(w + sp * d.S, w * 40f) : System.Math.Min(w + sp * 0.004f, w * 6f);
            float fx = 0f, fy = 0f, fz = 1f, rx = 1f, rz = 0f, ux = 0f, uy = 1f, uz = 0f;
            if (sp > 0.01f)
            {
                float si = 1f / sp; fx = vx * si; fy = vy * si; fz = vz * si;
                float m = fx * fx + fz * fz;
                if (m > 1e-10f) { float mi = 1f / System.MathF.Sqrt(m); rx = fz * mi; rz = -fx * mi; }
                ux = fy * rz; uy = fz * rx - fx * rz; uz = -fy * rx;
            }
            float ph = Rep(d.T0 * 137.13f + d.P0.x * 53.7f + d.P0.z * 31.3f) * 6.2832f;
            float wob = 0.13f * System.MathF.Sin(t * 38f + ph);
            float h1 = Rep(ph * 7.31f);
            w *= 0.6f + 0.75f * h1 * h1;
            float aspect = len / System.Math.Max(w, 1e-5f);
            int k = aspect <= 4.5f ? 1 : System.Math.Min(4, (int)System.Math.Ceiling(aspect / 4.5f));
            float seg = len / k;
            for (int j = 0; j < k; j++)
            {
                float wj = w * (1f - 0.17f * j) * (0.55f + 0.7f * Rep(ph * 3.7f + j * 0.618f));
                float lj = System.Math.Max(j == 0 ? seg * 0.95f : seg * 0.7f, wj * 1.05f);
                float wb = j % 2 == 0 ? wob : -wob, a = wj * (1f + wb), b = wj * (1f - wb), back = seg * j + (j > 0 ? (seg - lj) * 0.5f : 0f);
                ref Matrix4x4 x = ref o[n + j];
                x.m00 = rx * a; x.m10 = 0f; x.m20 = rz * a; x.m30 = 0f;
                x.m01 = ux * b; x.m11 = uy * b; x.m21 = uz * b; x.m31 = 0f;
                x.m02 = fx * lj; x.m12 = fy * lj; x.m22 = fz * lj; x.m32 = 0f;
                x.m03 = px - fx * back; x.m13 = py - fy * back; x.m23 = pz - fz * back; x.m33 = 1f;
            }
            return k;
        }

        static bool compared;
        static void Compare(float now, float sz, Vector3 g, Vector3 cam)
        {
            var a = new Matrix4x4[4]; var o = new Matrix4x4[4]; float worst = 0f, worstPos = 0f; int drops = 0, wrong = 0, pieces = 0;
            for (int i = 0; i < cnt; i++)
            {
                var d = list[i]; if (now >= d.T1 || now < d.T0) continue;
                int c = OldPieces(d, now, sz, g, cam, o), e = Pieces(ref list[i], now, sz, g.x, g.y, g.z, cam, a, 0); drops++; pieces += c;
                if (c != e) { wrong++; continue; }
                for (int j = 0; j < c; j++)
                {
                    float big = Mathf.Max(1e-6f, o[j].GetColumn(2).magnitude);
                    for (int m = 0; m < 12; m++) worst = Mathf.Max(worst, Mathf.Abs(a[j][m] - o[j][m]) / big);
                    worstPos = Mathf.Max(worstPos, ((Vector3)(a[j].GetColumn(3) - o[j].GetColumn(3))).magnitude);
                }
            }
            Plugin.Log.LogInfo($"[KillPhases] drops old against new: {drops} drops, {pieces} pieces, {wrong} with another number of pieces, worst shape difference {worst * 100f:0.000}% of the length, worst place {worstPos * 1000f:0.000} mm");
        }
        static int OldPieces(D d, float now, float sz, Vector3 g, Vector3 cam, Matrix4x4[] o)
        {
            float t = now - d.T0; Vector3 p, v;
            if (d.K > 0f) { float e = Mathf.Exp(-d.K * t); p = d.P0 + d.V0 * ((1f - e) / d.K) + 0.2f * g * t * t; v = d.V0 * e + 0.4f * g * t; }
            else { p = d.P0 + d.V0 * t + 0.5f * g * t * t; v = d.V0 + g * t; }
            if ((p - cam).sqrMagnitude > 45f * 45f && !TestRoom.In(p)) return 0;
            float w = d.W * sz, sp = v.magnitude, len = d.S > 0f ? Mathf.Min(w + sp * d.S, w * 40f) : Mathf.Min(w + sp * 0.004f, w * 6f);
            var r = sp > 0.01f ? Quaternion.LookRotation(v / sp) : Quaternion.identity;
            float ph = Mathf.Repeat(d.T0 * 137.13f + d.P0.x * 53.7f + d.P0.z * 31.3f, 1f) * 6.2832f, wob = 0.13f * Mathf.Sin(t * 38f + ph), h1 = Mathf.Repeat(ph * 7.31f, 1f);
            w *= Mathf.Lerp(0.6f, 1.35f, h1 * h1);
            Vector3 dirv = sp > 0.01f ? v / sp : Vector3.forward; float aspect = len / Mathf.Max(w, 1e-5f);
            int k = aspect <= 4.5f ? 1 : Mathf.Min(4, Mathf.CeilToInt(aspect / 4.5f)); float seg = len / k;
            for (int j = 0; j < k; j++)
            {
                float hj = Mathf.Repeat(ph * 3.7f + j * 0.618f, 1f), wj = w * ((1f - 0.17f * j) * Mathf.Lerp(0.55f, 1.25f, hj)), lj = Mathf.Max(j == 0 ? seg * 0.95f : seg * 0.7f, wj * 1.05f), wb = j % 2 == 0 ? wob : -wob;
                o[j] = Matrix4x4.TRS(p - dirv * (seg * j + (seg - lj) * 0.5f * (j > 0 ? 1f : 0f)), r, new Vector3(wj * (1f + wb), wj * (1f - wb), lj));
            }
            return k;
        }

        static Mesh Tear()
        {
            const int rings = 14, seg = 12;
            var verts = new List<Vector3>(); var norms = new List<Vector3>(); var tris = new List<int>();
            float R(float u) { float head = Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((u - 0.62f) / 0.38f, 2f))); float tail = Mathf.Pow(Mathf.Clamp01(u / 0.62f), 1.6f); return 0.5f * (u >= 0.62f ? head : tail * 0.98f + 0.02f); }
            verts.Add(new Vector3(0f, 0f, -0.5f)); norms.Add(Vector3.back);
            for (int i = 1; i < rings; i++)
            {
                float u = i / (float)rings, z = u - 0.5f, rr = R(u);
                float du = 0.002f, dr = (R(Mathf.Min(1f, u + du)) - R(Mathf.Max(0f, u - du))) / (2f * du);
                for (int j = 0; j < seg; j++)
                {
                    float a = j * Mathf.PI * 2f / seg; Vector3 rad = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    verts.Add(rad * rr + new Vector3(0f, 0f, z));
                    norms.Add((rad - Vector3.forward * dr).normalized);
                }
            }
            verts.Add(new Vector3(0f, 0f, 0.5f)); norms.Add(Vector3.forward);
            int top = verts.Count - 1;
            for (int j = 0; j < seg; j++) { int a = 1 + j, b = 1 + (j + 1) % seg; tris.AddRange(new[] { 0, b, a }); }
            for (int i = 0; i < rings - 2; i++)
                for (int j = 0; j < seg; j++)
                {
                    int a = 1 + i * seg + j, b = 1 + i * seg + (j + 1) % seg, c = a + seg, e = b + seg;
                    tris.AddRange(new[] { a, b, c, b, e, c });
                }
            int last = 1 + (rings - 2) * seg;
            for (int j = 0; j < seg; j++) { int a = last + j, b = last + (j + 1) % seg; tris.AddRange(new[] { a, b, top }); }
            var tri = tris.ToArray();
            Vector3 n0 = Vector3.Cross(verts[tri[4]] - verts[tri[3]], verts[tri[5]] - verts[tri[3]]);
            Vector3 c0 = (verts[tri[3]] + verts[tri[4]] + verts[tri[5]]) / 3f; c0.z = 0f;
            if (Vector3.Dot(n0, c0) < 0f) for (int i = 0; i < tri.Length; i += 3) { int k = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = k; }
            var m = new Mesh { name = "blood teardrop" };
            m.SetVertices(verts); m.SetNormals(norms); m.Tris(tri, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one);
            return m;
        }

        internal static string Summary() => $"drops in the air {cnt} (made {Made}, most at once {Peak}, gush pieces most at once {SegPeak})";

        static Mesh Ball()
        {
            var v = new List<Vector3> { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            var t = new List<int> { 0, 2, 4, 2, 1, 4, 1, 3, 4, 3, 0, 4, 2, 0, 5, 1, 2, 5, 3, 1, 5, 0, 3, 5 };
            for (int s = 0; s < 2; s++)
            {
                var nt = new List<int>();
                var mid = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (mid.TryGetValue(key, out int m)) return m;
                    v.Add(((v[a] + v[b]) * 0.5f).normalized);
                    mid[key] = v.Count - 1;
                    return v.Count - 1;
                }
                for (int i = 0; i < t.Count; i += 3)
                {
                    int a = t[i], b = t[i + 1], c = t[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, ab, b, bc, ca, bc, c, ab, bc, ca });
                }
                t = nt;
            }
            var norms = new Vector3[v.Count];
            var verts = new Vector3[v.Count];
            for (int i = 0; i < v.Count; i++) { norms[i] = v[i]; verts[i] = v[i] * 0.5f; }
            var tri = t.ToArray();
            Vector3 n0 = Vector3.Cross(verts[tri[1]] - verts[tri[0]], verts[tri[2]] - verts[tri[0]]);
            if (Vector3.Dot(n0, verts[tri[0]] + verts[tri[1]] + verts[tri[2]]) < 0f)
                for (int i = 0; i < tri.Length; i += 3) { int k = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = k; }
            var m = new Mesh { name = "blood drop" };
            m.SetVertices(verts); m.SetNormals(norms); m.Tris(tri, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one);
            return m;
        }
    }
}
