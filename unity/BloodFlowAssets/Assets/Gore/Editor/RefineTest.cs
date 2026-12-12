// 1.0.85 check (batch mode): a coarse "vest panel" (two triangles, 30 cm) gets a gear tube cut where no corner is near.
// Before 1.0.85 nothing was cut; now the panel is refined first and a round hole comes out. Writes RefineTest.txt next to the project.
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Atsuko.Gore;

public static class RefineTest
{
    static Mesh Panel(bool shape)
    {
        var m = new Mesh();
        m.SetVertices(new List<Vector3> { new Vector3(-0.15f, -0.15f, 0), new Vector3(0.15f, -0.15f, 0), new Vector3(0.15f, 0.15f, 0), new Vector3(-0.15f, 0.15f, 0) });
        m.SetNormals(new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
        m.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) });
        m.subMeshCount = 1;
        m.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
        var cnt = new Unity.Collections.NativeArray<byte>(new byte[] { 1, 2, 1, 2 }, Unity.Collections.Allocator.Temp);
        var ws = new Unity.Collections.NativeArray<BoneWeight1>(new[]
        {
            new BoneWeight1 { boneIndex = 0, weight = 1f },
            new BoneWeight1 { boneIndex = 0, weight = 0.5f }, new BoneWeight1 { boneIndex = 1, weight = 0.5f },
            new BoneWeight1 { boneIndex = 1, weight = 1f },
            new BoneWeight1 { boneIndex = 1, weight = 0.7f }, new BoneWeight1 { boneIndex = 0, weight = 0.3f },
        }, Unity.Collections.Allocator.Temp);
        m.SetBoneWeights(cnt, ws); cnt.Dispose(); ws.Dispose();
        m.bindposes = new[] { Matrix4x4.identity, Matrix4x4.identity };
        if (shape) m.AddBlendShapeFrame("puff", 100f, new[] { Vector3.back * 0.01f, Vector3.back * 0.01f, Vector3.back * 0.01f, Vector3.back * 0.01f }, null, null);
        m.RecalculateBounds();
        return m;
    }

    static float Area(Mesh m)
    {
        var v = m.vertices; var t = m.triangles; float a = 0f;
        for (int i = 0; i < t.Length; i += 3) a += Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude * 0.5f;
        return a;
    }

    // 1.0.92: two meshes alike in every channel
    static bool Same(Mesh ka, Mesh kb, bool shape)
    {
        bool same = ka.vertexCount == kb.vertexCount && ka.triangles.Length == kb.triangles.Length && ka.blendShapeCount == kb.blendShapeCount && ka.subMeshCount == kb.subMeshCount;
        if (!same) return false;
        var va = ka.vertices; var vb = kb.vertices; var ua = ka.uv; var ub = kb.uv; var na = ka.normals; var nb2 = kb.normals;
        var wa = ka.GetAllBoneWeights(); var wb = kb.GetAllBoneWeights(); var ca = ka.GetBonesPerVertex(); var cb = kb.GetBonesPerVertex();
        for (int i = 0; i < va.Length; i++) if ((va[i] - vb[i]).sqrMagnitude > 1e-10f || (ua[i] - ub[i]).sqrMagnitude > 1e-8f || (na[i] - nb2[i]).sqrMagnitude > 1e-8f || ca[i] != cb[i]) return false;
        if (wa.Length != wb.Length) return false;
        for (int i = 0; i < wa.Length; i++) if (wa[i].boneIndex != wb[i].boneIndex || Mathf.Abs(wa[i].weight - wb[i].weight) > 1e-5f) return false;
        for (int sm = 0; sm < ka.subMeshCount; sm++) { var ta = ka.GetTriangles(sm); var tb = kb.GetTriangles(sm); if (ta.Length != tb.Length) return false; for (int i = 0; i < ta.Length; i++) if (ta[i] != tb[i]) return false; }
        if (shape)
        {
            var d1 = new Vector3[ka.vertexCount]; var d2 = new Vector3[kb.vertexCount];
            ka.GetBlendShapeFrameVertices(0, 0, d1, null, null); kb.GetBlendShapeFrameVertices(0, 0, d2, null, null);
            for (int i = 0; i < d1.Length; i++) if ((d1[i] - d2[i]).sqrMagnitude > 1e-10f) return false;
        }
        return true;
    }

    // 1.0.92: a denser "vest" (n x n quads over 40 cm, two submeshes) so the refine has real work
    static Mesh Grid(int q, bool shape)
    {
        var m = new Mesh(); var v = new List<Vector3>(); var uv = new List<Vector2>(); var nr = new List<Vector3>();
        for (int y = 0; y <= q; y++) for (int x = 0; x <= q; x++) { v.Add(new Vector3(-0.2f + 0.4f * x / q, -0.2f + 0.4f * y / q, 0.01f * Mathf.Sin(x * 0.7f))); uv.Add(new Vector2((float)x / q, (float)y / q)); nr.Add(Vector3.back); }
        m.SetVertices(v); m.SetNormals(nr); m.SetUVs(0, uv);
        var t0 = new List<int>(); var t1 = new List<int>();
        for (int y = 0; y < q; y++) for (int x = 0; x < q; x++)
        {
            int a = y * (q + 1) + x, b = a + 1, c = a + q + 1, d = c + 1;
            var T = x < q / 2 ? t0 : t1;
            T.Add(a); T.Add(c); T.Add(b); T.Add(b); T.Add(c); T.Add(d);
        }
        m.subMeshCount = 2; m.SetTriangles(t0, 0); m.SetTriangles(t1, 1);
        int nv = v.Count;
        var cnt = new Unity.Collections.NativeArray<byte>(nv, Unity.Collections.Allocator.Temp);
        var ws = new Unity.Collections.NativeArray<BoneWeight1>(nv * 2, Unity.Collections.Allocator.Temp);
        for (int i = 0; i < nv; i++) { cnt[i] = 2; float k = v[i].x + 0.2f; ws[i * 2] = new BoneWeight1 { boneIndex = 0, weight = 1f - k * 2f }; ws[i * 2 + 1] = new BoneWeight1 { boneIndex = 1, weight = k * 2f }; }
        // heaviest first, as Unity wants
        for (int i = 0; i < nv; i++) if (ws[i * 2].weight < ws[i * 2 + 1].weight) { var tmp = ws[i * 2]; ws[i * 2] = ws[i * 2 + 1]; ws[i * 2 + 1] = tmp; }
        m.SetBoneWeights(cnt, ws); cnt.Dispose(); ws.Dispose();
        m.bindposes = new[] { Matrix4x4.identity, Matrix4x4.identity };
        if (shape) { var dv = new Vector3[nv]; for (int i = 0; i < nv; i++) dv[i] = Vector3.back * 0.01f; m.AddBlendShapeFrame("puff", 100f, dv, null, null); }
        m.RecalculateBounds();
        return m;
    }

    // the 1.0.92 background path: begin here, refine + cut on another thread, write here
    static int Threaded(GoreMesh.CutJob j)
    {
        if (j == null) return 0;
        var th = new System.Threading.Thread(() => GoreMesh.Run(j)); th.Start(); th.Join();
        if (j.Error != null) throw j.Error;
        return GoreMesh.End(j);
    }

    public static void Run()
    {
        var log = new List<string>();
        bool ok = true;
        void Check(bool c, string what) { log.Add((c ? "PASS " : "FAIL ") + what); if (!c) ok = false; }
        try
        {
            Vector3 p = new Vector3(0.04f, 0.03f, 0f), n = Vector3.back;   // off-centre: far from every corner
            float r = 0.035f;
            foreach (bool shape in new[] { false, true })
            {
                var m = Panel(shape);
                float a0 = Area(m);
                Vector3[] wv = m.vertices;
                // the surface: corners miss it, triangles find it
                bool corner = GoreMesh.SurfaceAlong(wv, p, n, 0.012f, 0.2f, out _);
                bool tri = GoreMesh.SurfaceAlongTris(m, wv, p, n, 0.2f, out var sp);
                log.Add($"[{(shape ? "blend shape" : "plain")}] corner search {corner}, triangle search {tri} at {sp}");
                Check(tri && Mathf.Abs(sp.z) < 1e-4f, "triangle search finds the panel on the line");
                int gone = GoreMesh.CutTubeClean(m, wv, tri ? sp : p, n, r, 0.1f, 3f, 0f);
                float a1 = Area(m), hole = a0 - a1, want = Mathf.PI * r * r;
                log.Add($"  triangles out/split {gone}, vertices {m.vertexCount}, triangles {m.triangles.Length / 3}, hole area {hole * 1e4f:0.0} cm2 (circle {want * 1e4f:0.0})");
                Check(gone > 0, "something is cut");
                Check(Mathf.Abs(hole - want) / want < 0.12f, "hole area within 12% of the circle");
                // nothing left inside the circle
                var v = m.vertices; var t = m.triangles; bool inside = false;
                for (int i = 0; i < t.Length; i += 3) { var c = (v[t[i]] + v[t[i + 1]] + v[t[i + 2]]) / 3f; if ((c - p).magnitude < r * 0.8f) inside = true; }
                Check(!inside, "no triangle left inside the hole");
                // every channel the same length
                Check(m.normals.Length == m.vertexCount, "normals per vertex");
                var uv = new List<Vector2>(); m.GetUVs(0, uv); Check(uv.Count == m.vertexCount, "uvs per vertex");
                Check(m.GetBonesPerVertex().Length == m.vertexCount, "bone counts per vertex");
                var bw = m.GetAllBoneWeights(); int sum = 0; foreach (var b in m.GetBonesPerVertex()) sum += b; Check(sum == bw.Length, "bone weights add up");
                bool wOk = true; int at = 0; var bpv = m.GetBonesPerVertex();
                for (int i = 0; i < m.vertexCount; i++) { float s = 0f; for (int k = 0; k < bpv[i]; k++) s += bw[at + k].weight; at += bpv[i]; if (Mathf.Abs(s - 1f) > 1e-3f) wOk = false; }
                Check(wOk, "every vertex's weights sum to 1");
                // uv of a vertex matches its position (the panel maps 1:1)
                bool uvOk = true; for (int i = 0; i < m.vertexCount; i++) { var e = new Vector2((v[i].x + 0.15f) / 0.3f, (v[i].y + 0.15f) / 0.3f); if ((uv[i] - e).magnitude > 1e-3f) uvOk = false; }
                Check(uvOk, "new vertices' uvs blended right");
                if (shape)
                {
                    var dv = new Vector3[m.vertexCount]; m.GetBlendShapeFrameVertices(0, 0, dv, null, null);
                    bool bsOk = true; foreach (var d in dv) if ((d - Vector3.back * 0.01f).magnitude > 1e-5f) bsOk = false;
                    Check(bsOk, "blend shape on new vertices blended right");
                }
                // winding kept: all faces still point the same way
                bool wind = true; for (int i = 0; i < t.Length; i += 3) if (Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).z > 0f) wind = false;
                Check(wind, "winding kept");
                // a plain body hole on a fresh panel
                var m2 = Panel(shape); float b0 = Area(m2);
                GoreMesh.CutHoleClean(m2, m2.vertices, p, r, 3f, 0f);
                float h2 = b0 - Area(m2);
                log.Add($"  body hole: area {h2 * 1e4f:0.0} cm2");
                Check(Mathf.Abs(h2 - want) / want < 0.12f, "body hole area within 12%");
                // 1.0.91: three holes in a row with the kept data give the same mesh as reading it back each time
                Mesh Three(bool keep)
                {
                    GoreMesh.KeepData = keep;
                    var mm = Panel(shape);
                    GoreMesh.CutHoleClean(mm, mm.vertices, p, r, 3f, 0f);
                    GoreMesh.CutHoleClean(mm, mm.vertices, new Vector3(-0.06f, -0.05f, 0f), r, 4f, 0f);
                    GoreMesh.CutTubeClean(mm, mm.vertices, new Vector3(0.07f, -0.08f, 0f), n, r, 0.1f, 5f, 0f);
                    return mm;
                }
                int hits0 = GoreMesh.CacheHits;
                var ka = Three(true); int used = GoreMesh.CacheHits - hits0;
                var kb = Three(false); GoreMesh.KeepData = true;
                bool same = Same(ka, kb, shape);
                log.Add($"  three holes: {ka.vertexCount} vertices, kept data used {used} time(s)");
                Check(used >= 2, "kept data used on the 2nd and 3rd hole");
                Check(same, "kept data gives the same mesh as reading it back");
                // 1.0.92: the same three cuts through the background path (refine + cut on another thread) give the same mesh
                foreach (int q in new[] { 1, 24 })
                {
                    Mesh Cuts(bool bg)
                    {
                        var mm = q == 1 ? Panel(shape) : Grid(q, shape);
                        var h1 = new Vector3(0.04f, 0.03f, 0f); var h2 = new Vector3(-0.06f, -0.05f, 0f); var h3 = new Vector3(0.07f, -0.08f, 0f);
                        if (bg)
                        {
                            Threaded(GoreMesh.BeginTube(mm, mm.vertices, h1, n, r, 0.1f, 3f, 0.15f));
                            Threaded(GoreMesh.BeginHole(mm, mm.vertices, h2, r, 4f, 0.15f));
                            Threaded(GoreMesh.BeginTube(mm, mm.vertices, h3, n, r * 1.4f, 0.1f, 5f, 0.15f));
                        }
                        else
                        {
                            GoreMesh.CutTubeClean(mm, mm.vertices, h1, n, r, 0.1f, 3f, 0.15f);
                            GoreMesh.CutHoleClean(mm, mm.vertices, h2, r, 4f, 0.15f);
                            GoreMesh.CutTubeClean(mm, mm.vertices, h3, n, r * 1.4f, 0.1f, 5f, 0.15f);
                        }
                        return mm;
                    }
                    var sa = Cuts(false); var sb = Cuts(true);
                    log.Add($"  background path ({(q == 1 ? "panel" : q + "x" + q + " grid")}): {sa.vertexCount} vs {sb.vertexCount} vertices, {sa.triangles.Length / 3} vs {sb.triangles.Length / 3} triangles");
                    Check(sa.vertexCount > (q == 1 ? 4 : (q + 1) * (q + 1)), "background test cut something");
                    Check(Same(sa, sb, shape), "background path gives the same mesh as the old one");
                }
                // 1.0.92: a mesh changed between begin and end is not written (End says -1)
                {
                    var mm = Grid(24, shape);
                    var j = GoreMesh.BeginTube(mm, mm.vertices, new Vector3(0.04f, 0.03f, 0f), n, r, 0.1f, 3f, 0f);
                    GoreMesh.CutHoleClean(mm, mm.vertices, new Vector3(-0.06f, -0.05f, 0f), r, 4f, 0f);
                    int vcBefore = mm.vertexCount;
                    int res = Threaded(j);
                    Check(res == -1 && mm.vertexCount == vcBefore, "stale background cut is not written");
                }
            }
        }
        catch (System.Exception e) { log.Add("FAIL exception: " + e); ok = false; }
        log.Add(ok ? "ALL PASS" : "SOME FAILED");
        File.WriteAllLines(Path.Combine(Application.dataPath, "../RefineTest.txt"), log);
        UnityEditor.EditorApplication.Exit(ok ? 0 : 1);
    }
}
