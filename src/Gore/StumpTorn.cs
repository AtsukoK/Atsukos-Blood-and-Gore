using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.91.21 (user: stumps look smooth and flat, more jagged): the torn look of a stump. Same fitted skin edge as Stump.Build, but
    // - the muscle is torn bundles of uneven length with deep splits between them, sunk in round the bone,
    // - the fat line is patchy, the skin edge ragged, with flaps of skin torn out / in,
    // - strips of torn muscle stick out.
    // One mesh, made once. uv.x = what it is (as in Stump: > 0.94 skin, 0.84-0.94 fat, below muscle), uv.y = light that gets in (_Torn).
    internal sealed class StumpTorn
    {
        internal readonly List<Vector3> V = new List<Vector3>();
        internal readonly List<Vector2> UV = new List<Vector2>();
        internal readonly List<int> Tri = new List<int>();
        internal readonly List<(int a, int b)> Weld = new List<(int, int)>();   // the first and last column of a closed strip: one normal

        System.Random rng;
        Vector3 O, Bc, z, e1, e2; float[] R, Lo, Hi; int S; float seed, rm, rb, a, top;
        Vector2[] bun; float[] bunH; Vector2 tilt;

        float Rnd(float x, float y) => x + (y - x) * (float)rng.NextDouble();
        static float N(float x, float y) => Mathf.Clamp01(Mathf.PerlinNoise(x, y));
        static float Sm(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
        float At(float[] f, float az)
        {
            float t = Mathf.Repeat(az / (2f * Mathf.PI), 1f) * S; int i = (int)t % S;
            return Mathf.Lerp(f[i], f[(i + 1) % S], t - Mathf.Floor(t));
        }
        Vector3 Side(float az) => e1 * Mathf.Cos(az) + e2 * Mathf.Sin(az);
        // noise round the limb without a seam
        float Around(float az, float freq, float k) => N(seed + 20f + k * 7.3f + Mathf.Cos(az) * freq, seed * 0.7f + 20f + k * 3.1f + Mathf.Sin(az) * freq);

        // rows x cols grid; out1(r, c) = which way is out there
        void Grid(int rows, int cols, System.Func<int, int, Vector3> p, System.Func<int, int, Vector2> uv, System.Func<int, int, Vector3> outward, bool closed)
        {
            int b0 = V.Count, t0 = Tri.Count;
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) { V.Add(p(r, c)); UV.Add(uv(r, c)); }
            float sum = 0f;
            for (int r = 0; r < rows - 1; r++)
                for (int c = 0; c < cols - 1; c++)
                {
                    int i = b0 + r * cols + c, j = i + 1, k = i + cols, l = k + 1;
                    Tri.Add(i); Tri.Add(j); Tri.Add(k); Tri.Add(j); Tri.Add(l); Tri.Add(k);
                    sum += Vector3.Dot(Vector3.Cross(V[j] - V[i], V[k] - V[i]) + Vector3.Cross(V[l] - V[j], V[k] - V[j]), outward(r, c));
                }
            if (sum < 0f) for (int i = t0; i < Tri.Count; i += 3) { int t = Tri[i + 1]; Tri[i + 1] = Tri[i + 2]; Tri[i + 2] = t; }
            if (closed) for (int r = 0; r < rows; r++) Weld.Add((b0 + r * cols, b0 + r * cols + cols - 1));
        }

        float Ragged(float az) { float n = Around(az, 2.6f, 1f), m = Around(az, 7f, 2f); return 0.002f + a * (0.34f * n * n * n + 0.34f * m * m * m); }

        // blood and torn skin down the outside: an uneven lower edge, not a band
        float Drip(float az) { float n = Around(az, 3.5f, 5f), m = Around(az, 9f, 6f); return a * (0.16f + 0.35f * n * n + 0.15f * m); }

        // the muscle's height over the middle plane at the point p (1 = the skin edge), and how much light gets in there
        float Face(Vector2 p, float rho, float hiAz, float ragAz, out float light, out float split)
        {
            Vector2 w = p + new Vector2(N(seed + p.x * 2.6f + 9f, p.y * 2.6f + 5f) - 0.5f, N(p.x * 2.6f + 31f, seed + p.y * 2.6f + 17f) - 0.5f) * 0.34f;
            float f1 = 9f, f2 = 9f; int bi = 0;
            for (int i = 0; i < bun.Length; i++)
            {
                float dx = bun[i].x - w.x, dy = bun[i].y - w.y, d = dx * dx + dy * dy;
                if (d < f1) { f2 = f1; f1 = d; bi = i; } else if (d < f2) f2 = d;
            }
            f1 = Mathf.Sqrt(f1); f2 = Mathf.Sqrt(f2);
            split = Sm((f2 - f1) / 0.34f);
            float fray = N(seed + p.x * 11f + 40f, p.y * 11f + 40f) - 0.5f + (N(seed + p.x * 23f + 70f, p.y * 23f + 70f) - 0.5f) * 0.6f;
            float body = bunH[bi] + 0.26f * (1f - Mathf.Min(1f, f1 * f1 * 8f)) + fray * 0.2f;
            float h = Mathf.Lerp(-0.42f, body, split) + Vector2.Dot(p, tilt);
            float bone = Sm(1f - (rho - rb / rm) / 0.2f);
            h -= bone * 0.28f;
            light = Mathf.Lerp(0.12f, 1f, split) * Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(h * 1.1f + 0.55f)) * (1f - bone * 0.45f);
            float q = Mathf.Clamp01((1f - rho) / 0.13f);
            float baseH = Mathf.Lerp(hiAz, top, Mathf.Clamp01(1f - rho));
            float rim = hiAz + ragAz * 0.4f - 0.003f;
            light = Mathf.Lerp(0.6f, light, q);
            return Mathf.Lerp(rim, baseH + h * a, Sm(q));
        }

        Vector3 FacePoint(Vector2 p, out float light, out float split)
        {
            float rho = p.magnitude, az = Mathf.Atan2(p.y, p.x);
            return FacePoint(p, rho, Side(az), At(R, az), At(Hi, az), Ragged(az), out light, out split);
        }
        Vector3 FacePoint(Vector2 p, float rho, Vector3 side, float rAz, float hiAz, float ragAz, out float light, out float split)
        {
            float h = Face(p, rho, hiAz, ragAz, out light, out split);
            float k = Mathf.Clamp01((1f - rho) / Mathf.Max(1f - rb / rm, 0.01f));
            return Vector3.Lerp(O, Bc, k) + side * Mathf.Lerp(rAz * 0.955f, rb * 1.04f, k) + z * h;
        }

        // hb: how high the muscle stands at the bone
        internal void Make(Vector3 O, Vector3 Bc, Vector3 z, Vector3 e1, Vector3 e2, float[] R, float[] Lo, float[] Hi, float rm, float rb, float seed, out float hb)
        {
            this.O = O; this.Bc = Bc; this.z = z; this.e1 = e1; this.e2 = e2; this.R = R; this.Lo = Lo; this.Hi = Hi; this.rm = rm; this.rb = rb;
            this.seed = Mathf.Repeat(seed * 1.37f, 90f); S = R.Length; rng = new System.Random((int)(seed * 1000f) ^ 7919);
            a = Mathf.Clamp(rm, 0.025f, 0.075f);          // how rough it is (m): a waist is not torn deeper than a thigh
            top = 0f; for (int s = 0; s < S; s++) top += Hi[s]; top /= S;
            float ta = Rnd(0f, 6.28f); tilt = new Vector2(Mathf.Cos(ta), Mathf.Sin(ta)) * Rnd(0.08f, 0.3f);   // torn longer on one side
            int n = rm > 0.11f ? 18 : rm > 0.05f ? 10 : 7;
            bun = new Vector2[n]; bunH = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 best = Vector2.zero; float bd = -1f;
                for (int t = 0; t < 8; t++)
                {
                    float r = Mathf.Sqrt(Rnd(0.06f, 0.9f)), az = Rnd(0f, 6.28f); var p = new Vector2(Mathf.Cos(az), Mathf.Sin(az)) * r; float d = 9f;
                    for (int j = 0; j < i; j++) d = Mathf.Min(d, (bun[j] - p).magnitude);
                    if (d > bd) { bd = d; best = p; }
                }
                bun[i] = best; bunH[i] = rng.NextDouble() < 0.25 ? Rnd(-0.35f, -0.15f) : Rnd(-0.08f, 0.32f);
            }

            const int A = 60, K = 17;
            float Az(int c) => (c % A) / (float)A * Mathf.PI * 2f;
            // the skin: from behind the torn edge over it (no gap anywhere), ragged, and into the wound
            Grid(5, A + 1, (r, c) =>
            {
                float az = Az(c), rr = At(R, az), g = Ragged(az);
                switch (r)
                {
                    case 0: return O + Side(az) * (rr * 1.035f + 0.0018f) + z * (At(Lo, az) - 0.006f - Drip(az));   // frays out in the shader
                    case 1: return O + Side(az) * (rr * 1.03f + 0.0018f) + z * (At(Lo, az) - 0.006f);
                    case 2: return O + Side(az) * (rr * 1.02f + 0.0014f) + z * (At(Hi, az) + g);
                    case 3: return O + Side(az) * (rr * 0.985f) + z * (At(Hi, az) + g * 0.95f);
                    default: return O + Side(az) * (rr * 0.95f) + z * (At(Hi, az) + g * 0.4f - 0.004f);
                }
            }, (r, c) => new Vector2(r == 0 ? 1f : r == 4 ? 0.95f : 0.985f, r == 4 ? 0.6f : 1f), (r, c) => r == 3 ? z : Side(Az(c)) , true);

            // the muscle
            float inner = rb / rm;
            // per column, once
            var dirs = new Vector2[A + 1]; var sides = new Vector3[A + 1]; var rA = new float[A + 1]; var hA = new float[A + 1]; var gA = new float[A + 1]; var fatA = new float[A + 1]; var rhoK = new float[K];
            for (int c = 0; c <= A; c++)
            {
                float az = Az(c); dirs[c] = new Vector2(Mathf.Cos(az), Mathf.Sin(az)); sides[c] = Side(az); rA[c] = At(R, az); hA[c] = At(Hi, az); gA[c] = Ragged(az);
                fatA[c] = Mathf.Max(0f, Around(az, 1.7f, 3f) - 0.42f) * 0.26f + Mathf.Max(0f, Around(az, 6f, 4f) - 0.5f) * 0.12f;   // 0 = none here
            }
            for (int r = 0; r < K; r++) rhoK[r] = Mathf.Lerp(1f, inner, Mathf.Pow(r / (float)(K - 1), 0.92f));
            Vector2 P(int r, int c) => dirs[c] * rhoK[r];
            var lit = new float[K, A + 1]; var spl = new float[K, A + 1];
            Grid(K, A + 1, (r, c) => { var w = FacePoint(P(r, c), rhoK[r], sides[c], rA[c], hA[c], gA[c], out lit[r, c], out spl[r, c]); return w; }, (r, c) =>
            {
                float rho = rhoK[r], fat = fatA[c];
                float u = rho > 1f - fat ? 0.89f : Mathf.Lerp(0.78f, 0.4f, 1f - rho);
                if (r > 2 && spl[r, c] < 0.5f && spl[r, c] > 0.1f && N(seed + P(r, c).x * 3f + 3f, P(r, c).y * 3f + 60f) > 0.66f) u = 0.87f;   // a bit of fat between the bundles
                return new Vector2(u, lit[r, c]);
            }, (r, c) => z, true);
            hb = 0f; for (int c = 0; c < A; c++) hb += Vector3.Dot(V[V.Count - (A + 1) + c] - Bc, z); hb /= A;
            // close the middle (under the bone)
            {
                int ring = V.Count - (A + 1), m = V.Count; V.Add(Bc + z * (hb - 0.004f)); UV.Add(new Vector2(0.32f, 0.3f));
                bool flip = Vector3.Dot(Vector3.Cross(V[ring + 1] - V[ring], V[m] - V[ring]), z) < 0f;
                for (int c = 0; c < A; c++) { Tri.Add(ring + c); Tri.Add(flip ? m : ring + c + 1); Tri.Add(flip ? ring + c + 1 : m); }
            }

            // flaps of skin with the fat under it
            int nf = rm > 0.11f ? 11 : Mathf.RoundToInt(Rnd(5f, 8.4f));
            for (int f = 0; f < nf; f++) Flap((f + Rnd(-0.35f, 0.35f)) / nf * Mathf.PI * 2f);
            // torn strips of muscle
            int ns = rm > 0.11f ? 44 : rm > 0.05f ? 26 : 15;
            for (int i = 0; i < ns; i++) Strip();
        }

        void Flap(float az0)
        {
            const int C = 7, L = 6;
            float half = Mathf.Min(Rnd(0.013f, 0.034f) * Mathf.Max(a / 0.06f, 0.6f) / rm, 0.6f), len = a * Rnd(0.35f, 0.95f);
            bool inward = rng.NextDouble() < 0.2;
            float th0 = inward ? -0.2f : 0.25f, th1 = inward ? Rnd(-1.6f, -0.9f) : Rnd(1.6f, 3.1f), sk = Rnd(-0.5f, 0.5f), no = Rnd(0f, 50f);
            Vector3 Pt(int l, int c, float lift)
            {
                float x = c / (C - 1f) * 2f - 1f, t = l / (L - 1f);
                float az = az0 + x * half * (1f - 0.72f * t * t) + sk * half * t;
                float own = len * (1f - 0.45f * Mathf.Abs(x) - 0.45f * N(no + c * 0.9f, no));
                Vector3 side = Side(az), p = O + side * (At(R, az) * 1.0f) + z * (At(Hi, az) + Ragged(az) - 0.004f);
                float th = th0; const int M = 5;
                for (int i = 0; i < M; i++) { float q = (i + 0.5f) / M * t; th = Mathf.Lerp(th0, th1, q); p += (z * Mathf.Cos(th) + side * Mathf.Sin(th)) * (own * t / M); }
                Vector3 nrm = side * Mathf.Cos(th) - z * Mathf.Sin(th);       // the skin side
                float thick = (0.0011f + 0.0016f * (1f - x * x)) * (1f - 0.7f * t) + (N(no + c * 0.8f, no + l * 0.8f) - 0.5f) * 0.0012f;
                return p + nrm * (lift * thick + (N(no + 9f + c * 0.5f, no + l * 0.6f) - 0.5f) * 0.008f * t);
            }
            Vector3 Nr(int l, int c, float s)
            {
                float t = l / (L - 1f), th = Mathf.Lerp(th0, th1, t), x = c / (C - 1f) * 2f - 1f;
                return (Side(az0 + x * half) * Mathf.Cos(th) - z * Mathf.Sin(th)) * s;
            }
            float fatty = Rnd(0f, 1f);
            Grid(L, C, (l, c) => Pt(l, c, 1f), (l, c) => new Vector2(0.985f, 1f), (l, c) => Nr(l, c, 1f), false);
            Grid(L, C, (l, c) => Pt(l, c, -1f), (l, c) => new Vector2(l > 0 && l < L - 1 && N(no + c * 0.7f, no + l * 0.7f) > 0.75f - fatty * 0.4f ? 0.89f : 0.75f, Mathf.Lerp(0.6f, 1f, l / (L - 1f))), (l, c) => Nr(l, c, -1f), false);
        }

        void Strip()
        {
            const int C = 6, L = 6;
            float rho = Mathf.Lerp(0.3f, 0.95f, Mathf.Sqrt(Rnd(0f, 1f))), az = Rnd(0f, 6.28f);
            Vector3 at = FacePoint(new Vector2(Mathf.Cos(az), Mathf.Sin(az)) * rho, out float lt, out _) - z * 0.004f;
            float w = Rnd(0.0016f, 0.0046f) * Mathf.Max(a / 0.065f, 0.6f), len = a * Rnd(0.18f, 0.62f), no = Rnd(0f, 50f);
            Vector3 dir = (z + Side(az) * Rnd(-0.2f, 0.7f) + Side(az + 1.57f) * Rnd(-0.5f, 0.5f)).normalized;
            Vector3 bend = (Side(Rnd(0f, 6.28f)) * 0.9f + Side(az) * 0.5f - z * 0.3f) * Rnd(0.3f, 1.1f);
            Vector3 u0 = Vector3.Cross(dir, Side(az + Rnd(0f, 3f))).normalized, v0 = Vector3.Cross(dir, u0).normalized;
            Vector3 Mid(float t) => at + dir * (len * t) + bend * (len * t * t * 0.6f) + (u0 * (N(no, t * 4f) - 0.5f) + v0 * (N(no + 9f, t * 4f) - 0.5f)) * (len * 0.3f * t);
            float ku = rng.NextDouble() < 0.12 ? 0.89f : Rnd(0.45f, 0.78f);
            var mids = new Vector3[L]; var ws = new float[L]; var rs = new Vector3[C];
            for (int l = 0; l < L; l++) { float t = l / (L - 1f); mids[l] = Mid(t); ws[l] = w * (1f - 0.92f * t) * (0.75f + 0.5f * N(no + t * 5f, 3f)); }
            Vector3 Ring(int c) { float q = (c % (C - 1)) / (C - 1f) * 6.2832f; return u0 * Mathf.Cos(q) + v0 * (Mathf.Sin(q) * 0.5f); }
            for (int c = 0; c < C; c++) rs[c] = Ring(c);
            Grid(L, C, (l, c) => mids[l] + rs[c] * ws[l],
                (l, c) => new Vector2(ku, Mathf.Lerp(Mathf.Min(lt, 0.6f), 1f, l / (L - 1f) * 1.4f)), (l, c) => rs[c], true);
        }
    }
}
