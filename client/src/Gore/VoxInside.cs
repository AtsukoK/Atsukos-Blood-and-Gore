using System;
using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static partial class VoxBody
    {
        internal static Shader InShader;
        const float Core = 0.074f;
        const float Wall = 0.038f, RibDepth = 0.030f, GutDepth = 0.041f;
        sealed class Model { public Vector3[] P, N; public Vector4[] T; public Vector2[] UV; public int[] I; }
        static Model ribs, guts; static bool modelsTried;
        sealed class Inside { public Vector3[] P, N; public Vector4[] T, U0; public BoneWeight[] W; public int[] IRib, IGut; public string Fit; }

        static bool Models()
        {
            if (!modelsTried && Gibs.Ready) { modelsTried = true; ribs = Read(Gibs.Torso); guts = Read(Gibs.Guts); if (ribs == null || guts == null) Plugin.Log.LogWarning("[Gore] solid body: the rib / organ models cannot be read, the drawn insides stay"); }
            return InShader != null && ribs != null && guts != null;
        }
        static Model Read(GameObject g)
        {
            if (g == null) return null;
            var P = new List<Vector3>(); var N = new List<Vector3>(); var T = new List<Vector4>(); var U = new List<Vector2>(); var I = new List<int>();
            foreach (var f in g.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = f.sharedMesh; if (m == null || !m.isReadable) return null;
                var x = g.transform.worldToLocalMatrix * f.transform.localToWorldMatrix; int o = P.Count;
                var p = m.VertRead(); var n = m.NormRead(); var t = m.TanRead(); var u = m.UvRead(); if (n.Length != p.Length || u.Length != p.Length) return null;
                for (int i = 0; i < p.Length; i++)
                {
                    P.Add(x.MultiplyPoint3x4(p[i])); N.Add(x.MultiplyVector(n[i]).normalized); U.Add(u[i]);
                    Vector4 q = t.Length == p.Length ? t[i] : new Vector4(1, 0, 0, 1); Vector3 d = x.MultiplyVector(q).normalized; T.Add(new Vector4(d.x, d.y, d.z, q.w));
                }
                foreach (int i in m.TriRead(0)) I.Add(o + i);
            }
            var sum = new Dictionary<Vector3Int, Vector3>(); Vector3Int Q(Vector3 v) => Vector3Int.RoundToInt(v * 2500f);
            for (int i = 0; i < I.Count; i += 3)
            {
                Vector3 a = P[I[i]], b = P[I[i + 1]], c = P[I[i + 2]], n = Vector3.Cross(b - a, c - a); if (Vector3.Dot(n, N[I[i]] + N[I[i + 1]] + N[I[i + 2]]) < 0f) n = -n;
                for (int k = 0; k < 3; k++) { var q = Q(P[I[i + k]]); sum.TryGetValue(q, out var o); sum[q] = o + n; }
            }
            for (int i = 0; i < P.Count; i++) if (sum.TryGetValue(Q(P[i]), out var o) && o.sqrMagnitude > 1e-16f) N[i] = o.normalized;
            return P.Count == 0 ? null : new Model { P = P.ToArray(), N = N.ToArray(), T = T.ToArray(), UV = U.ToArray(), I = I.ToArray() };
        }

        static float Hollow(Tpl t, Vector3 r, float dep)
        {
            Vector3 o = r - t.Pel; float h = Vector3.Dot(o, t.Up), x = Mathf.Abs(Vector3.Dot(o, t.Rt)), z = Mathf.Abs(Vector3.Dot(o, t.Fw) - 0.015f);
            float core = Mathf.Max(dep, Mathf.Max(Core + 0.014f - z, Core + 0.010f - x));
            return Mathf.Max(Mathf.Max(Mathf.Max(Wall - dep, core - Core), x - 0.155f), Mathf.Max(-h - 0.03f, h - t.HNeck * 0.93f));
        }
        static float Field(Tpl t, Vector3 p)
        {
            Vector3 g = (p - t.Min) / t.C; int x = Mathf.FloorToInt(g.x), y = Mathf.FloorToInt(g.y), z = Mathf.FloorToInt(g.z); float fx = g.x - x, fy = g.y - y, fz = g.z - z, s = 0f;
            for (int i = 0; i < 8; i++) s += t.Base(x + (i & 1), y + (i >> 1 & 1), z + (i >> 2)) * ((i & 1) != 0 ? fx : 1 - fx) * ((i & 2) != 0 ? fy : 1 - fy) * ((i & 4) != 0 ? fz : 1 - fz);
            return s;
        }

        const float Spot = 0.035f;
        internal static int Bullets; static readonly HashSet<int> counted = new HashSet<int>();
        static float Limit(Inst b, Shot s, out bool ribsSeen)
        {
            ribsSeen = false; if (!b.T.Model || Torso(b.T, s.A) >= 0.05f) return Far;
            int need = Plugin.SolidOpen != null ? Plugin.SolidOpen.Value : 3; float n = s.Weight; counted.Clear(); counted.Add(s.Bullet);
            foreach (var (p, w, id) in b.Past) if ((p - s.A).sqrMagnitude < Spot * Spot && counted.Add(id)) n += w;
            b.Past.Add((s.A, s.Weight, s.Bullet));
            float lim; ribsSeen = n >= need;
            if (ribsSeen) { float more = n - need; lim = need <= 1 || more >= 4f ? Far : 0.046f + more * 0.014f; }
            else lim = Mathf.Lerp(0.018f, 0.0255f, need > 2 ? Mathf.Clamp01((n - 1f) / (need - 2f)) : 0f);
            if (forced) Plugin.Log.LogInfo($"[Gore] solid body: spot hit {n:0.0} of {need} (bullet {s.Bullet}), may dig {(lim > 1f ? "any depth" : (lim * 100f).ToString("0.0") + " cm")}");
            return lim;
        }

        const int HB = 28, AB = 24; const float H0 = -0.08f;
        static readonly float[] GutY = { -0.2f, -0.165f, -0.04f, 0.03f, 0.2f }, GutH = { -0.055f, -0.01f, 0.47f, 0.625f, 0.955f };
        const float BowelTop = -0.036f;
        static float OrganAt(float y, out float slope)
        {
            int i = 0; while (i < GutY.Length - 2 && y > GutY[i + 1]) i++;
            slope = (GutH[i + 1] - GutH[i]) / (GutY[i + 1] - GutY[i]); return GutH[i] + (y - GutY[i]) * slope;
        }
        static void Fit(Tpl t)
        {
            var a = new List<Vector3>(); var n = new List<Vector3>(); var tan = new List<Vector4>(); var u = new List<Vector4>(); var w = new List<BoneWeight>();
            var o = new Inside(); string say = "";
            o.IRib = Put(t, ribs, RibDepth, 0.055f, 0.72f, 1.5f, 0f, a, n, tan, u, w, ref say);
            o.IGut = Put(t, guts, GutDepth, 0.02f, 0.6f, 3f, 1f, a, n, tan, u, w, ref say);
            o.P = a.ToArray(); o.N = n.ToArray(); o.T = tan.ToArray(); o.U0 = u.ToArray(); o.W = w.ToArray(); o.Fit = say; t.In = o;
        }
        static int[] Put(Tpl t, Model m, float depth, float least, float kMin, float kMax, float part, List<Vector3> oP, List<Vector3> oN, List<Vector4> oT, List<Vector4> oU, List<BoneWeight> oW, ref string say)
        {
            float H = t.HNeck, s = H / 0.44f, top = H * 1.1f, dh = (top - H0) / (HB - 1);
            float Inner(Vector3 p) => Mathf.Max(Field(t, p), Torso(t, p)) + depth;
            var mid = new float[HB]; var body = new float[HB, AB];
            for (int i = 0; i < HB; i++)
            {
                Vector3 c = t.Pel + t.Up * (H0 + dh * i); float f0 = 0f, f1 = 0f; bool any = false;
                for (float z = -0.16f; z <= 0.19f; z += 0.004f) if (Inner(c + t.Fw * z) < 0f) { if (!any) f0 = z; f1 = z; any = true; }
                mid[i] = any ? (f0 + f1) * 0.5f : i > 0 ? mid[i - 1] : 0f;
            }
            for (int q = 0; q < 2; q++) { var c = (float[])mid.Clone(); for (int i = 0; i < HB; i++) mid[i] = (c[Mathf.Max(0, i - 1)] + c[i] * 2f + c[Mathf.Min(HB - 1, i + 1)]) * 0.25f; }
            for (int i = 0; i < HB; i++) for (int j = 0; j < AB; j++)
            {
                float an = j * Mathf.PI * 2f / AB; Vector3 c = t.Pel + t.Up * (H0 + dh * i) + t.Fw * mid[i], d = t.Rt * Mathf.Cos(an) + t.Fw * Mathf.Sin(an); float r = 0.02f;
                while (r < 0.24f && Inner(c + d * r) < 0f) r += 0.004f;
                body[i, j] = r;
            }
            int nv = m.P.Length; var h = new float[nv]; var sl = new float[nv]; var ang = new float[nv]; var rad = new float[nv]; var reach = new float[HB, AB];
            for (int k = 0; k < nv; k++)
            {
                Vector3 p = m.P[k]; sl[k] = s; h[k] = H * 0.5f + p.y * s; if (part > 0.5f) { h[k] = H * OrganAt(p.y, out float q); sl[k] = H * q; } rad[k] = Mathf.Sqrt(p.x * p.x + p.z * p.z); ang[k] = Mathf.Repeat(Mathf.Atan2(p.z, p.x) / (Mathf.PI * 2f) * AB, AB);
                int i = Mathf.Clamp(Mathf.RoundToInt((h[k] - H0) / dh), 0, HB - 1), j = Mathf.RoundToInt(ang[k]) % AB; if (rad[k] >= least) reach[i, j] = Mathf.Max(reach[i, j], rad[k]);
            }
            var kk = new float[HB, AB]; var ww = new float[HB, AB];
            for (int i = 0; i < HB; i++) for (int j = 0; j < AB; j++)
            {
                float r = 0f; for (int e = -1; e <= 1; e++) for (int g = -1; g <= 1; g++) { int q = i + e; if (q >= 0 && q < HB) r = Mathf.Max(r, reach[q, (j + g + AB) % AB]); }
                if (r > 0f) { kk[i, j] = Mathf.Clamp(body[i, j] / r, kMin, kMax); ww[i, j] = 1f; }
            }
            for (int q = 0; q < 4; q++)
            {
                var k2 = new float[HB, AB]; var w2 = new float[HB, AB];
                for (int i = 0; i < HB; i++) for (int j = 0; j < AB; j++)
                {
                    float sk = 0f, sw = 0f;
                    for (int e = -1; e <= 1; e++) for (int g = -1; g <= 1; g++) { int y = i + e; if (y < 0 || y >= HB) continue; int x = (j + g + AB) % AB; float b = (e == 0 ? 2f : 1f) * (g == 0 ? 2f : 1f) * ww[y, x]; sk += kk[y, x] * b; sw += b; }
                    if (sw > 0f) { k2[i, j] = sk / sw; w2[i, j] = Mathf.Max(ww[i, j], Mathf.Min(1f, sw / 16f + 0.05f)); }
                }
                kk = k2; ww = w2;
            }
            int off = oP.Count, pushed = 0; float kLo = 9f, kHi = 0f, mc = t.C;
            for (int k = 0; k < nv; k++)
            {
                float fi = Mathf.Clamp((h[k] - H0) / dh, 0f, HB - 1.001f), fj = ang[k]; int i = (int)fi, j = (int)fj % AB, j1 = (j + 1) % AB; fi -= i; fj -= Mathf.Floor(fj);
                float sc = Mathf.Lerp(Mathf.Lerp(kk[i, j], kk[i, j1], fj), Mathf.Lerp(kk[i + 1, j], kk[i + 1, j1], fj), fi); if (sc <= 0f) sc = 1f; kLo = Mathf.Min(kLo, sc); kHi = Mathf.Max(kHi, sc);
                Vector3 p = m.P[k], r = t.Pel + t.Up * h[k] + t.Fw * (Mathf.Lerp(mid[i], mid[i + 1], fi) + p.z * sc) + t.Rt * (p.x * sc);
                for (int q = 0; q < 6; q++)
                {
                    float f = Field(t, r) + depth * 0.6f; if (f <= 0f) break; if (q == 0) pushed++;
                    var g = new Vector3(Field(t, r + Vector3.right * mc) - Field(t, r - Vector3.right * mc), Field(t, r + Vector3.up * mc) - Field(t, r - Vector3.up * mc), Field(t, r + Vector3.forward * mc) - Field(t, r - Vector3.forward * mc));
                    if (g.sqrMagnitude < 1e-10f) break; r -= g.normalized * Mathf.Min(f, 0.02f);
                }
                Vector3 V(Vector3 v) => (t.Rt * v.x + t.Up * v.y + t.Fw * v.z).normalized; Vector3 tg = V(m.T[k]);
                oP.Add(r); oN.Add(V(new Vector3(m.N[k].x / sc, m.N[k].y / sl[k], m.N[k].z / sc))); oT.Add(new Vector4(tg.x, tg.y, tg.z, m.T[k].w)); oU.Add(new Vector4(m.UV[k].x, m.UV[k].y, part, 0f));
                Vector3 gc = (r - t.Min) / t.C; oW.Add(t.W[Corner(t, t.At(Mathf.Clamp((int)gc.x, 0, t.X - 1), Mathf.Clamp((int)gc.y, 0, t.Y - 1), Mathf.Clamp((int)gc.z, 0, t.Z - 1)), r)]);
            }
            say += $"{(part < 0.5f ? "ribs" : ", organs")} stretched {kLo:0.00}-{kHi:0.00}x, {pushed} of {nv} corners pushed in";
            var tri = new List<int>(m.I.Length * 3 / 2); foreach (int k in m.I) tri.Add(off + k);
            if (part > 0.5f)
            {
                var copy = new Dictionary<int, int>();
                for (int i = 0; i < m.I.Length; i += 3)
                {
                    if (m.P[m.I[i]].y > BowelTop || m.P[m.I[i + 1]].y > BowelTop || m.P[m.I[i + 2]].y > BowelTop) continue;
                    for (int q = 0; q < 3; q++)
                    {
                        int k = m.I[i + q]; if (!copy.TryGetValue(k, out int c))
                        {
                            Vector3 v = oP[off + k]; float hh = Vector3.Dot(v - t.Pel, t.Up), fi = Mathf.Clamp((hh - H0) / dh, 0f, HB - 1.001f); int y = (int)fi;
                            Vector3 ax = t.Pel + t.Up * hh + t.Fw * Mathf.Lerp(mid[y], mid[y + 1], fi - y), at = ax + (v - ax) * 0.72f + t.Up * 0.012f;
                            c = copy[k] = oP.Count; oP.Add(at); oN.Add(oN[off + k]); oT.Add(oT[off + k]); oU.Add(oU[off + k]); oW.Add(oW[off + k]);
                        }
                        tri.Add(c);
                    }
                }
                say += $", second layer of bowels {copy.Count} corners";
            }
            return tri.ToArray();
        }
        static List<Vector4> oC = new List<Vector4>(); static bool oCarved; static double tIn;
        static void OpenTorso(Inst b)
        {
            var t = b.T; int bx = (t.X + B - 1) / B, by = (t.Y + B - 1) / B, bz = (t.Z + B - 1) / B; b.Hollowed = true;
            for (int z = 0; z < bz; z++) for (int y = 0; y < by; y++) for (int x = 0; x < bx; x++)
            {
                int key = x + bx * (y + by * z); if (b.Blocks.ContainsKey(key)) continue; bool any = false;
                for (int k = 0; k <= B && !any; k += 3) for (int j = 0; j <= B && !any; j += 3) for (int i = 0; i <= B; i += 3)
                { int X = x * B + i, Y = y * B + j, Z = z * B + k; if (Hollow(t, t.Min + new Vector3(X, Y, Z) * t.C, -t.Base(X, Y, Z)) < t.C * 2f) { any = true; break; } }
                if (any) b.Blocks[key] = new Block { Dirty = true };
            }
        }
        static readonly HashSet<int> redo = new HashSet<int>();
        static void CarveInside(Inst b)
        {
            var t = b.T; lost.Clear(); int n = t.In.P.Length, bx = (t.X + B - 1) / B, by = (t.Y + B - 1) / B, bz = (t.Z + B - 1) / B; if (b.InLost == null) b.InLost = new bool[n];
            if (t.InBlocks == null)
            {
                var d = new Dictionary<int, List<int>>();
                for (int i = 0; i < n; i++)
                {
                    Vector3 g = (t.In.P[i] - t.Min) / t.C; int x = Mathf.Clamp(Mathf.FloorToInt(g.x), 0, t.X - 1) / B, y = Mathf.Clamp(Mathf.FloorToInt(g.y), 0, t.Y - 1) / B, z = Mathf.Clamp(Mathf.FloorToInt(g.z), 0, t.Z - 1) / B, k = x + bx * (y + by * z);
                    if (!d.TryGetValue(k, out var l)) d[k] = l = new List<int>(); l.Add(i);
                }
                t.InBlocks = d;
            }
            if (b.OC == null) { b.OC = new List<Vector4>(n); foreach (var p in t.In.P) b.OC.Add(new Vector4(p.x, p.y, p.z, Band)); b.InAt = 0; }
            oC = b.OC; redo.Clear();
            foreach (var kv in b.Blocks) if (kv.Value.Stamp > b.InAt)
            { int x = kv.Key % bx, y = kv.Key / bx % by, z = kv.Key / (bx * by); for (int e = 0; e < 8; e++) { int X = x - (e & 1), Y = y - (e >> 1 & 1), Z = z - (e >> 2); if (X >= 0 && Y >= 0 && Z >= 0) redo.Add(X + bx * (Y + by * Z)); } }
            b.InAt = works; Fresh();
            foreach (int key in redo)
            {
                if (!t.InBlocks.TryGetValue(key, out var l)) continue;
                foreach (int at0 in l)
                {
                    var p = t.In.P[at0]; Vector3 g = (p - t.Min) / t.C; int x = Mathf.FloorToInt(g.x), y = Mathf.FloorToInt(g.y), z = Mathf.FloorToInt(g.z); float fx = g.x - x, fy = g.y - y, fz = g.z - z, s = 0f;
                    for (int i = 0; i < 8; i++) s += Mathf.Min(CarveOf(b, x + (i & 1), y + (i >> 1 & 1), z + (i >> 2)), Band) * ((i & 1) != 0 ? fx : 1 - fx) * ((i & 2) != 0 ? fy : 1 - fy) * ((i & 4) != 0 ? fz : 1 - fz);
                    oC[at0] = new Vector4(p.x, p.y, p.z, s); if (s < 0f && !b.InLost[at0]) { b.InLost[at0] = true; lost.Add(at0); }
                }
            }
            BoreInside(b); oCarved = true;
        }
        static void PutInside(Inst b)
        {
            if (!oCarved || b.Go == null) return; oCarved = false; var d = b.T.In;
            if (b.In == null)
            {
                var go = new GameObject("solid insides (gore meat)"); go.transform.SetParent(b.Go.transform, false); go.layer = b.Go.layer;
                var m = new Mesh { name = "Gore solid insides", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.MarkDynamic();
                m.SetVertices(d.P); m.SetNormals(d.N); m.SetTangents(d.T); m.SetUVs(0, d.U0); m.boneWeights = Mem.W(d.W); m.bindposes = b.T.BindU ??= b.T.Bind.ToArray().U(); m.subMeshCount = 2; m.Tris(d.IRib, 0, false); m.Tris(d.IGut, 1, false);
                b.In = go.AddComponent<SkinnedMeshRenderer>(); b.In.bones = b.Bones; b.In.rootBone = b.R.rootBone; b.In.localBounds = b.R.localBounds; b.In.updateWhenOffscreen = true; b.In.quality = SkinQuality.Bone4;
                b.In.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                float seed = b.R.sharedMaterial.GetFloat("_Seed"); var mats = new[] { Gibs.InsideMat(InShader, false), Gibs.InsideMat(InShader, true) };
                foreach (var q in mats) { q.SetFloat("_Seed", seed); OwnedMesh.Own(go, q); }
                b.In.sharedMaterials = mats; b.In.sharedMesh = m; b.InM = m; OwnedMesh.Own(go, m); b.In.enabled = b.R.enabled; BodyFreeze.Live.Add(b.In.Pointer);
                b.R.sharedMaterial.SetFloat("_Model", 1f);
                if (logs++ < 30) Plugin.Log.LogInfo($"[Gore] solid body: rib and organ models fitted for {b.P.Profile?.Nickname}: {d.Fit}, {tFit:0} ms (background)");
            }
            b.InM.SetUVs(1, b.OC);
        }
        static readonly List<int> lost = new List<int>(); internal static int ChipsOut;
        static void Chips(Inst b)
        {
            if (lost.Count == 0) return; var l = lost; var d = b.T.In;
            if (Plugin.SolidChips.Value && l.Count >= 4 && take.Count > 0)
            {
                int n = Mathf.Min(Mathf.CeilToInt(l.Count / 18f), Mathf.Min(3 + take.Count, 10));
                for (int k = 0; k < n; k++)
                {
                    int i = l[UnityEngine.Random.Range(0, l.Count)]; var w = d.W[i]; int bn = w.boneIndex0; float bw = w.weight0;
                    if (w.weight1 > bw) { bn = w.boneIndex1; bw = w.weight1; } if (w.weight2 > bw) { bn = w.boneIndex2; bw = w.weight2; } if (w.weight3 > bw) bn = w.boneIndex3;
                    if (b.Bones[bn] == null || b.Off != null && b.Off[bn]) continue;
                    Vector3 p = (b.Bones[bn].localToWorldMatrix * b.T.Bind[bn]).MultiplyPoint3x4(d.P[i]); Vector3 o = -take[0].WDir; float best = 1e9f;
                    foreach (var s in take) { float q = (s.WAt - p).sqrMagnitude; if (q < best) { best = q; o = -s.WDir; } }
                    bool gut = d.U0[i].z > 0.5f; Vector3 v = (o.normalized + UnityEngine.Random.insideUnitSphere * 0.55f + Vector3.up * 0.25f) * UnityEngine.Random.Range(1.6f, 4.5f);
                    Gibs.Spawn(gut ? Gibs.Kind.Guts : UnityEngine.Random.value < 0.3f ? Gibs.Kind.Bone : Gibs.Kind.Torso, p + o.normalized * 0.03f, v, gut ? UnityEngine.Random.Range(0.2f, 0.42f) : UnityEngine.Random.Range(0.3f, 0.6f)); ChipsOut++;
                }
            }
            lost.Clear();
        }
        static void HalveInside(Inst b) { SetInside(b, HalfInside(b)); }
        static void SetInside(Inst b, HalfData h)
        {
            b.InCuts = b.Cuts; Atsuko.BloodFlow.Spt5.WeightsChanged(b.InM); b.InM.boneWeights = Mem.W(h.W); b.InM.Tris(h.Rib, 0, false); b.InM.Tris(h.Gut, 1, false);
            b.In.sharedMesh = null; b.In.sharedMesh = b.InM;
        }
        sealed class HalfData { public BoneWeight[] W; public int[] Rib, Gut; public bool[] Up; public bool Same(bool[] u) { if (u == null || Up == null || u.Length != Up.Length) return false; for (int i = 0; i < u.Length; i++) if (u[i] != Up[i]) return false; return true; } }
        static HalfData Halves(Tpl t, bool[] up, int upI, int lowI) => HalfInside(new Inst { T = t, Up = up, UpI = upI, LowI = lowI });
        static HalfData HalfInside(Inst b)
        {
            var d = b.T.In; var w = (BoneWeight[])d.W.Clone(); var up = new bool[w.Length]; var off = new bool[w.Length]; var gone = b.Off;
            for (int i = 0; i < w.Length; i++) { up[i] = UpperAt(b, d.P[i], w[i]); Fold(b, ref w[i], up[i]); off[i] = gone != null && Gone(b, w[i]); }
            int[] Part(int[] I)
            {
                var o = new List<int>(I.Length);
                for (int i = 0; i + 2 < I.Length; i += 3) { int x = I[i], y = I[i + 1], z = I[i + 2]; if (up[x] == up[y] && up[y] == up[z] && !(off[x] || off[y] || off[z])) { o.Add(x); o.Add(y); o.Add(z); } }
                return o.ToArray();
            }
            return new HalfData { W = w, Rib = Part(d.IRib), Gut = Part(d.IGut), Up = b.Up };
        }
        static double tFit;
    }
}
