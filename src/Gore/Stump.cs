using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // 0.9.0 (user, 2026-12-06: cut limbs need real insides, like the head burst): the torn end of a cut limb, fitted to the skin's real
    // torn edge the way the head bowl is (HeadBlow.BlowBowl): per sector round the limb, the lip sits on the last skin that is left
    // (over the jagged triangle edge, so there is never a see-through gap), then a ring of fat, the muscle bulging out torn and lumpy
    // (it pulls out past the skin, which shrinks back), and the broken bone sticking out of the middle with marrow in its jagged end.
    // Colours come from the flesh shader's cut face (_Kind 1, uv.x = share of the radius: < 0.13 marrow, < 0.24 bone, 0.84-0.94 fat,
    // > 0.94 the bloody skin edge), so no bundle change was needed.
    internal static class Stump
    {
        const int S = 36;

        // the bone model (Sourceart/3brokenbone, 15 cm): its long axis, the splintered end (more vertices: the jagged break with the
        // marrow) and its middle width, measured once from the mesh, in the model's own root space
        static bool boneKnown; static Vector3 boneTip, boneDir; static float boneLength, boneWidth;
        static bool MeasureBone()
        {
            if (boneKnown) return boneLength > 0f;
            boneKnown = true;
            var mf = Gibs.BoneModel.GetComponentInChildren<MeshFilter>(true);
            var mesh = mf != null ? mf.sharedMesh : null;
            if (mesh == null) return false;
            Matrix4x4 toRoot = Gibs.BoneModel.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var bd = mesh.bounds; Vector3 sz = bd.size;
            int ax = sz.x >= sz.y && sz.x >= sz.z ? 0 : sz.y >= sz.z ? 1 : 2;
            float sign = 1f;
            if (mesh.isReadable)
            {
                int hiN = 0, loN = 0; float c = bd.center[ax], q = sz[ax] * 0.2f;
                foreach (var p in mesh.vertices) { if (p[ax] > c + q) hiN++; else if (p[ax] < c - q) loN++; }
                sign = hiN >= loN ? 1f : -1f;
            }
            Vector3 dl = Vector3.zero; dl[ax] = sign;
            Vector3 tipL = bd.center + dl * sz[ax] * 0.5f;
            boneTip = toRoot.MultiplyPoint3x4(tipL);
            boneDir = toRoot.MultiplyVector(dl).normalized;
            boneLength = toRoot.MultiplyVector(dl * sz[ax]).magnitude;
            float w1 = sz[(ax + 1) % 3], w2 = sz[(ax + 2) % 3];
            boneWidth = toRoot.MultiplyVector(Vector3.one * ((w1 + w2) * 0.5f)).magnitude / 1.732f;
            Plugin.Detail($"[Gore] bone model: long axis {"xyz"[ax]}{(sign > 0 ? "+" : "-")} = splintered end, {boneLength:0.000} m long, {boneWidth:0.000} m wide");
            return boneLength > 0f;
        }

        // the model in the stump: splintered end out along z, 'boneLen' past the muscle top, as thick as the limb's bone, the rest inside
        static void BoneIn(Transform stump, Vector3 Bc, Vector3 z, float rb, float hb, float boneLen, float seed)
        {
            if (!MeasureBone()) return;
            var g = UnityEngine.Object.Instantiate(Gibs.BoneModel);
            foreach (var c in g.GetComponentsInChildren<Collider>(true)) UnityEngine.Object.Destroy(c);
            foreach (var r in g.GetComponentsInChildren<Rigidbody>(true)) UnityEngine.Object.Destroy(r);
            Gibs.Paint(g, Gibs.Kind.Bone);
            // 1.2.91.35 (perf check, 53 blown bodies: 520 stump bones, 262 stumps, 258 cut faces all casting shadows, about 2 ms and
            // 24 million shadow vertices a frame): the bone sits in the stump and the stump in the body's own shadow: none of their own
            foreach (var rr in g.GetComponentsInChildren<Renderer>(true)) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            PieceMerge.Add(g);   // 1.2.91.37
            float scale = Mathf.Clamp(3.0f * rb / Mathf.Max(boneWidth, 0.005f), 0.15f, 2f);
            Quaternion rot = Quaternion.AngleAxis(Mathf.Repeat(seed * 47f, 360f), z) * Quaternion.FromToRotation(boneDir, z);
            Vector3 tipAt = Bc + z * (hb + boneLen * 1.1f);
            g.transform.SetParent(stump, true);
            g.transform.rotation = rot;
            g.transform.localScale = Vector3.one * scale / Mathf.Max(stump.lossyScale.x, 1e-4f);
            g.transform.position = tipAt - rot * (boneTip * scale);
        }

        // one stump made and thrown away at raid start: the first real cut has no extra hitch
        internal static void Warm()
        {
            var g = new GameObject("Gore stump warm-up"); g.SetActive(false);
            Wait = true;
            try { Build("warm", g.transform, new List<Vector3>(), Vector3.zero, Vector3.up, 0.06f, 5f, out _); }
            finally { Wait = false; UnityEngine.Object.Destroy(g); }
        }

        // 1.2.91.21: the torn look (StumpTorn.cs)
        // 1.2.91.27 (user's log: every limb cut cost 6-7 ms more since then): its shape is worked out on a background thread (2-3 ms for
        // each of the two ends), the mesh is put in when it is done, normally the next frame. The object is there at once.
        sealed class TornJob
        {
            public StumpTorn T; public GameObject Go; public Matrix4x4 ToL; public Vector3 Bc, Z; public float Rm, Rb, Hb, BoneLen, Seed;
            public volatile bool Done; public System.Exception Err;
        }
        static readonly List<TornJob> jobs = new List<TornJob>();
        internal static bool Wait;   // true: made at once (the warm-up, the test project)

        static GameObject BuildTorn(string name, Transform parent, Vector3 O, Vector3 Bc, Vector3 z, Vector3 e1, Vector3 e2, float[] Rs, float[] Lo, float[] Hi, float rm, float rb, float boneLen, float seed)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>();
            var mat = Cutter.FleshMat(1, rm);
            mat.SetFloat("_Torn", 1f); mat.SetFloat("_BoneR", 0.1f);
            var pic = Atsuko.BloodFlow.World.StumpMuscle(out var gain, out var tint);
            if (pic != null) { mat.SetTexture("_MusTex", pic); mat.SetVector("_MusGain", gain); mat.SetVector("_LookTint", tint); mat.SetFloat("_MusOn", 1f); }
            var tornR = go.AddComponent<MeshRenderer>(); tornR.sharedMaterial = mat;
            tornR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 1.2.91.35
            // the limb moves on while the shape is worked out: everything is kept in the parent's space as it was now
            var j = new TornJob { T = new StumpTorn(), Go = go, ToL = parent.worldToLocalMatrix, Rm = rm, Rb = rb, BoneLen = boneLen, Seed = seed };
            j.Bc = j.ToL.MultiplyPoint3x4(Bc); j.Z = j.ToL.MultiplyVector(z);
            void Work()
            {
                try
                {
                    j.T.Make(O, Bc, z, e1, e2, Rs, Lo, Hi, rm, rb, seed, out j.Hb);
                    var v = j.T.V; for (int i = 0; i < v.Count; i++) v[i] = j.ToL.MultiplyPoint3x4(v[i]);
                }
                catch (System.Exception e) { j.Err = e; }
                j.Done = true;
            }
            if (Wait || !System.Threading.ThreadPool.QueueUserWorkItem(_ => Work())) { Work(); Finish(j); }
            else jobs.Add(j);
            return go;
        }

        internal static void Tick()
        {
            for (int i = 0; i < jobs.Count; i++)
            {
                if (!jobs[i].Done) continue;
                var j = jobs[i]; jobs.RemoveAt(i);
                try { Finish(j); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] torn stump: " + e); }
                return;   // one a frame
            }
        }

        static void Finish(TornJob j)
        {
            if (j.Go == null) return;   // the body was cleaned up meanwhile
            if (j.Err != null) throw j.Err;
            var t = j.T; var go = j.Go;
            var m = new Mesh { name = go.name };
            m.SetVertices(t.V); m.SetUVs(0, t.UV); m.SetTriangles(t.Tri, 0);
            m.RecalculateNormals();
            var nm = m.normals;
            foreach (var (a, b) in t.Weld) { var n = (nm[a] + nm[b]).normalized; nm[a] = n; nm[b] = n; }
            m.normals = nm; m.RecalculateBounds();
            go.GetComponent<MeshFilter>().sharedMesh = m;
            OwnedMesh.OwnRenderer(go);
            PieceMerge.Add(go);   // 1.2.91.37
            if (Gibs.BoneModel != null) { try { BoneIn(go.transform, go.transform.TransformPoint(j.Bc), go.transform.TransformDirection(j.Z).normalized, j.Rb, j.Hb, j.BoneLen + j.Rb * 1.5f, j.Seed); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] stump bone: " + e.Message); } }
            Plugin.Detail($"[Gore] {go.name} (torn): radius {j.Rm:0.000}, {t.V.Count} points, {t.Tri.Count / 3} triangles");
        }

        // edge: the torn skin edge (world); C: where the bone is cut (world); z: out of this end (towards where the rest went);
        // r0: the limb's radius there (guess); parent: what it hangs on (the stump's bone, or the falling piece)
        internal static GameObject Build(string name, Transform parent, List<Vector3> edge, Vector3 C, Vector3 z, float r0, float seed, out float rMean)
        {
            z.Normalize();
            Vector3 e1 = Vector3.Cross(z, Mathf.Abs(z.y) > 0.9f ? Vector3.right : Vector3.up).normalized, e2 = Vector3.Cross(z, e1);
            // the middle of the torn edge, in the cut plane (the bone is not in the limb's middle: a thigh's bone is to the outside)
            Vector3 O = C;
            if (edge.Count >= 6)
            {
                Vector3 sum = Vector3.zero; foreach (var w in edge) sum += w; sum /= edge.Count;
                O = sum - z * Vector3.Dot(sum - C, z);
                if ((O - C).magnitude > r0 * 0.8f) O = C + (O - C).normalized * r0 * 0.8f;
            }
            var R = new float[S]; var lo = new float[S]; var hi = new float[S]; var has = new bool[S];
            foreach (var w in edge)
            {
                Vector3 d = w - O; float h = Vector3.Dot(d, z); Vector3 rv = d - z * h; float r = rv.magnitude;
                if (r < 0.004f || r > r0 * 1.5f || Mathf.Abs(h) > r0 * 1.6f) continue;   // 1.2.88: 2.6 -> 1.5 (loose cloth made caps wider than the body)
                float az = Mathf.Atan2(Vector3.Dot(rv, e2), Vector3.Dot(rv, e1));
                int s = ((int)Mathf.Floor((az / (2f * Mathf.PI) + 1f) * S)) % S;
                if (!has[s]) { has[s] = true; R[s] = r; lo[s] = h; hi[s] = h; }
                else { R[s] = Mathf.Max(R[s], r); lo[s] = Mathf.Min(lo[s], h); hi[s] = Mathf.Max(hi[s], h); }
            }
            int found = 0; for (int s = 0; s < S; s++) if (has[s]) found++;
            // sectors with no edge point: from the nearest found ones on both sides (none at all: a round limb of r0)
            for (int s = 0; s < S; s++)
            {
                if (has[s]) continue;
                if (found == 0) { R[s] = r0; lo[s] = -r0 * 0.15f; hi[s] = r0 * 0.15f; continue; }
                int a = s, b = s, da = 0, db = 0;
                while (!has[a]) { a = (a + S - 1) % S; da++; }
                while (!has[b]) { b = (b + 1) % S; db++; }
                float t = (float)da / (da + db);
                R[s] = Mathf.Lerp(R[a], R[b], t); lo[s] = Mathf.Lerp(lo[a], lo[b], t); hi[s] = Mathf.Lerp(hi[a], hi[b], t);
            }
            // a little smoothing (the lip reaches past the farthest bit of the edge near it)
            var Rs = new float[S]; var Lo = new float[S]; var Hi = new float[S];
            float rm = 0f;
            for (int s = 0; s < S; s++)
            {
                int a = (s + S - 1) % S, b = (s + 1) % S;
                Rs[s] = Mathf.Max(R[s], (R[a] + R[b]) * 0.5f);
                Lo[s] = Mathf.Min(lo[s], Mathf.Min(lo[a], lo[b]));
                Hi[s] = Mathf.Max(hi[s], Mathf.Max(hi[a], hi[b]));
                rm += Rs[s];
            }
            rm /= S; rMean = rm;
            float rb = Mathf.Clamp(rm * 0.24f, 0.007f, 0.02f);           // the bone (femur ~13 mm, forearm ~7 mm)
            float boneLen = rb * Random.Range(1.6f, 3.2f);                   // how far the broken bone sticks out of the muscle
            Vector3 Bc = C + (O - C) * 0.15f;                                 // the bone: on the bone line

            if (Plugin.TornStumps.Value)
            {
                try { return BuildTorn(name, parent, O, Bc, z, e1, e2, Rs, Lo, Hi, rm, rb, boneLen, seed); }
                catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] torn stump (the old one is used): " + e); }
            }
            var v = new List<Vector3>(); var uv = new List<Vector2>();
            int row = S + 1;
            float N(float x, float y) => Mathf.PerlinNoise(x + seed, y + seed * 0.37f);
            void Ring(Vector3 ctr, System.Func<int, float> rad, System.Func<int, float> h, float u)
            {
                for (int s = 0; s <= S; s++)
                {
                    int si = s % S;
                    float az = (float)si / S * Mathf.PI * 2f;
                    Vector3 side = e1 * Mathf.Cos(az) + e2 * Mathf.Sin(az);
                    v.Add(parent.InverseTransformPoint(ctr + side * rad(si) + z * h(si)));
                    uv.Add(new Vector2(u, (float)si / S));
                }
            }
            // 0: on the skin, just behind the torn edge; 1: over the jagged edge; 2-3: fat and the start of the muscle
            Ring(O, s => Rs[s] * 1.03f + 0.0018f, s => Lo[s] - 0.006f, 1.0f);
            Ring(O, s => Rs[s] * 1.015f + 0.0012f, s => Hi[s] + 0.002f, 0.97f);
            Ring(O, s => Rs[s] * 0.94f, s => Hi[s] + 0.004f + (N(s * 0.6f, 1f) - 0.5f) * 0.004f, 0.9f);
            Ring(O, s => Rs[s] * 0.86f, s => Hi[s] + 0.006f + (N(s * 0.6f, 2f) - 0.5f) * 0.006f, 0.83f);
            // the muscle: pulled out past the skin, torn and lumpy, closing in on the bone
            const int M = 6;
            float top = 0f; for (int s = 0; s < S; s++) top += Hi[s]; top /= S;
            for (int k = 1; k <= M; k++)
            {
                float q = (float)k / M;
                Vector3 ctr = Vector3.Lerp(O, Bc, q);
                float u = Mathf.Lerp(0.8f, 0.26f, q);
                int kk = k;
                Ring(ctr,
                    s => Mathf.Lerp(Rs[s] * 0.8f, rb * 1.08f, q) * (1f + (N(s * 0.9f, kk * 0.7f) - 0.5f) * 0.25f * Mathf.Sin(q * Mathf.PI)),
                    s => Mathf.Lerp(Hi[s], top, q) + 0.006f + rm * (0.12f + 0.32f * Mathf.Sin(q * Mathf.PI * 0.85f) * (0.45f + N(s * 0.5f, kk * 0.9f))),
                    u);
            }
            // the bone: its side out of the muscle, the broken jagged end, marrow in the middle
            float hb = top + 0.006f + rm * 0.12f;
            var jag = new float[S]; for (int s = 0; s < S; s++) jag[s] = 0.55f + 0.45f * N(s * 1.7f, 9f) + ((s * 7) % 5 == 0 ? 0.25f : 0f);
            // 0.9.1 (user): the detailed broken bone model goes in the middle when it is there; the drawn bone only without it
            bool model = Gibs.BoneModel != null;
            if (!model)
            {
                Ring(Bc, s => rb, s => hb, 0.2f);
                Ring(Bc, s => rb * 1.02f, s => hb + boneLen * jag[s], 0.2f);
                Ring(Bc, s => rb * 0.55f, s => hb + boneLen * (jag[s] * 0.8f), 0.12f);
            }
            int centre = v.Count;
            v.Add(parent.InverseTransformPoint(Bc + z * (model ? hb - 0.002f : hb + boneLen * 0.45f))); uv.Add(new Vector2(model ? 0.27f : 0f, 0f));

            int rings = (centre) / row;
            var tri = new List<int>();
            for (int k = 0; k < rings - 1; k++)
                for (int s = 0; s < S; s++)
                {
                    int a = k * row + s, b = a + 1, c = a + row, d = c + 1;
                    tri.Add(a); tri.Add(b); tri.Add(c);
                    tri.Add(b); tri.Add(d); tri.Add(c);
                }
            int last = (rings - 1) * row;
            for (int s = 0; s < S; s++) { tri.Add(last + s); tri.Add(last + s + 1); tri.Add(centre); }

            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            // the outside must be the front (the shader darkens back faces): check on the fat ring, flip if it faces in
            Vector3 zl = parent.InverseTransformDirection(z).normalized;
            var nm = m.normals; float dot = 0f;
            for (int s = 0; s < S; s++) dot += Vector3.Dot(nm[2 * row + s], zl);
            if (dot < 0f)
            {
                for (int i = 0; i < tri.Count; i += 3) { int t = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = t; }
                m.SetTriangles(tri, 0);
                m.RecalculateNormals();
            }
            m.RecalculateBounds();

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var capR = go.AddComponent<MeshRenderer>(); capR.sharedMaterial = Cutter.FleshMat(1, rm);
            capR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 1.2.91.35
            OwnedMesh.OwnRenderer(go);   // 1.2.84
            PieceMerge.Add(go);   // 1.2.91.37
            if (model) { try { BoneIn(go.transform, Bc, z, rb, hb, boneLen, seed); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] stump bone: " + e.Message); } }
            Plugin.Detail($"[Gore] {name}: torn edge found in {found}/{S} sectors ({edge.Count} points), radius {rm:0.000}, bone {rb:0.000} out {boneLen:0.000}");
            return go;
        }
    }
}
