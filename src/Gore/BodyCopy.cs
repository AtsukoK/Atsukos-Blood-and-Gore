using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.1.11 PROTOTYPE (2026-12-13): holes by shader instead of mesh cuts. The 1.1.10 census showed 98 % of cut tries land on one game
    // shader, "p0/Reflective/Bumped Specular SMap_Decal". Atsuko/Gore/BodyCopy SMap_Decal is an exact copy of its deferred pass (made from
    // the compiled game shader) that can also leave capsules out (_HoleA/_HoleB, world space).
    // "Test: own body shader (look check)": every body's materials with that shader are swapped to copies (same textures and values);
    // off swaps them back. Compare a body with it on and off: it must look the same.
    // "Test: shader holes instead of cuts": a cut that would land on a swapped renderer becomes a shader hole held by its nearest bone
    // (no mesh copy, no refine, no write). Holes are put in world space every frame (LateUpdate) for visible renderers.
    internal static class BodyCopy
    {
        const string GameShader = "p0/Reflective/Bumped Specular SMap_Decal";
        const int MaxHoles = 16;

        struct Hole { public Transform Bone; public Vector3 A, B, U; public float R, Stretch, Seed; }   // 1.1.12: U (bone space), stretch, seed

        static readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
        static readonly HashSet<Material> ours = new HashSet<Material>();
        static readonly Dictionary<Renderer, Material[]> original = new Dictionary<Renderer, Material[]>();
        static readonly Dictionary<Renderer, List<Hole>> holes = new Dictionary<Renderer, List<Hole>>();
        static readonly Vector4[] A = new Vector4[MaxHoles], B = new Vector4[MaxHoles], C = new Vector4[MaxHoles];
        static MaterialPropertyBlock mpb;
        static float nextScan;
        static readonly HashSet<int> swept = new HashSet<int>();   // 1.1.13: bodies the look check has gone over
        static readonly int _DecalsTex = Shader.PropertyToID("_DecalsTex"), _DecalPower = Shader.PropertyToID("_DecalPower"),
            _HoleA = Shader.PropertyToID("_HoleA"), _HoleB = Shader.PropertyToID("_HoleB"), _HoleC = Shader.PropertyToID("_HoleC"), _HoleCount = Shader.PropertyToID("_HoleCount");
        internal static int Swapped => original.Count;
        internal static int HoleCount, SwappedOnHit;

        // 1.1.12: the shader holes switch alone is enough (the look check only for comparing the look: holes off, look check on/off)
        static bool Wanted => Plugin.BodyShader != null && (Plugin.BodyCopyTest != null && Plugin.BodyCopyTest.Value || Plugin.ShaderHoles != null && Plugin.ShaderHoles.Value);

        internal static void Tick()
        {
            if (Plugin.BodyShader == null) return;
            if (!Wanted) { if (original.Count > 0) RestoreAll(); return; }
            // 1.1.13 (log: the 2 s sweep over every body cost 2.6-4 ms, and bodies are only known from their first hit, so every first
            // hit was still a mesh cut): shader holes swap the renderer the moment it is cut (TryHole). The sweep is only for the look
            // check, and looks at each body once, one body a frame
            if (Plugin.BodyCopyTest == null || !Plugin.BodyCopyTest.Value) return;
            if (Time.time < nextScan) return;
            nextScan = Time.time + 0.05f;
            foreach (var b in Atsuko.BloodFlow.Bodies.All)
            {
                if (b == null || b.Gone || !swept.Add(b.Root.GetInstanceID())) continue;
                int n = 0;
                foreach (var r in b.Root.GetComponentsInChildren<Renderer>(true))
                    if (r != null && !original.ContainsKey(r) && Swap(r)) n++;
                if (n > 0) Plugin.Detail($"[Gore] body copy: {n} renderer(s) swapped for the look check ({original.Count} in all, {copies.Count} materials)");
                break;
            }
        }

        static bool Swap(Renderer r)
        {
            var mats = r.sharedMaterials;
            Material[] now = null;
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || m.shader == null || m.shader.name != GameShader) continue;
                if (!copies.TryGetValue(m, out var c) || c == null)
                {
                    c = new Material(Plugin.BodyShader) { name = m.name + " (gore copy)" };
                    c.CopyPropertiesFromMaterial(m);
                    c.renderQueue = m.renderQueue;
                    copies[m] = c; ours.Add(c);
                }
                if (now == null) now = (Material[])mats.Clone();
                now[i] = c;
            }
            if (now == null) return false;
            original[r] = mats;
            r.sharedMaterials = now;
            return true;
        }

        static void RestoreAll()
        {
            int n = 0;
            foreach (var kv in original)
            {
                var r = kv.Key;
                if (r == null) continue;
                var cur = r.sharedMaterials;
                var back = (Material[])kv.Value.Clone();
                for (int i = 0; i < back.Length && i < cur.Length; i++)
                {
                    // blood paint made its own instance of our copy meanwhile: give the original an instance with that blood layer
                    var c = cur[i];
                    if (c == null || ours.Contains(c) || back[i] == null || !c.HasProperty(_DecalsTex)) continue;
                    var layer = c.GetTexture(_DecalsTex);
                    if (layer == null || layer == back[i].GetTexture(_DecalsTex)) continue;
                    var inst = new Material(back[i]) { name = back[i].name + " (Instance)" };
                    inst.SetTexture(_DecalsTex, layer);
                    inst.SetFloat(_DecalPower, c.GetFloat(_DecalPower));
                    back[i] = inst;
                }
                r.sharedMaterials = back;
                if (holes.ContainsKey(r)) { r.GetPropertyBlock(Mpb); Mpb.SetFloat(_HoleCount, 0f); r.SetPropertyBlock(Mpb); }
                n++;
            }
            original.Clear();
            holes.Clear();
            swept.Clear();
            Plugin.Log.LogInfo($"[Gore] body copy: {n} renderer(s) given their game material back (shader holes there are gone)");
        }

        static MaterialPropertyBlock Mpb => mpb ?? (mpb = new MaterialPropertyBlock());

        static bool IsSwapped(Renderer r)
        {
            if (!original.ContainsKey(r)) return false;
            foreach (var m in r.sharedMaterials) if (m != null && m.shader == Plugin.BodyShader) return true;
            return false;
        }

        // instead of a mesh cut: a capsule from just outside the surface (at + n * outside) to a little under it
        internal static bool TryHole(SkinnedMeshRenderer s, Vector3 at, Vector3 n, float r, float outside)
        {
            if (!Wanted || Plugin.ShaderHoles == null || !Plugin.ShaderHoles.Value || s == null) return false;
            // 1.1.13: swapped right now if it is not yet (or the game gave it a material of its own again)
            if (!IsSwapped(s))
            {
                original.Remove(s);
                if (!Swap(s)) return false;   // not the copied shader: the mesh cut as before
                SwappedOnHit++;
            }
            // 1.1.12: a mesh the hole does not reach (the head on a chest hit came in by its box) gets nothing (and no mesh cut either)
            float reachR = r * 1.25f + 0.02f;
            if (s.bounds.SqrDistance(at) > reachR * reachR && s.bounds.SqrDistance(at - n * 0.03f) > reachR * reachR) return true;
            Transform bone = null; float best = float.MaxValue;
            var bones = s.bones;
            if (bones != null) foreach (var t in bones) { if (t == null) continue; float d = (t.position - at).sqrMagnitude; if (d < best) { best = d; bone = t; } }
            if (bone == null) bone = s.rootBone != null ? s.rootBone : s.transform;
            if (!holes.TryGetValue(s, out var list)) holes[s] = list = new List<Hole>();
            Vector3 a = at + n * outside, b = at - n * Mathf.Max(0.03f, r * 0.8f);
            if (list.Count >= MaxHoles)
            {
                // full: the nearest hole grows a little instead
                int k = 0; float kd = float.MaxValue;
                for (int i = 0; i < list.Count; i++) { float d = (list[i].Bone.TransformPoint(list[i].B) - at).sqrMagnitude; if (d < kd) { kd = d; k = i; } }
                var h = list[k]; h.R = Mathf.Min(h.R * 1.15f, 0.12f); list[k] = h;
                return true;
            }
            // 1.1.12: a random oval turn and length, and its own edge pattern
            Vector3 side = Vector3.Cross(n, Random.onUnitSphere);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(n, Vector3.up);
            list.Add(new Hole { Bone = bone, A = bone.InverseTransformPoint(a), B = bone.InverseTransformPoint(b), R = r,
                                U = bone.InverseTransformDirection(side.normalized), Stretch = Random.Range(1f, 1.8f), Seed = Random.Range(0f, 100f) });
            HoleCount++;
            return true;
        }

        // every frame: holes to world space for the renderers drawn (also in shadows: isVisible counts shadow casting)
        internal static void Late()
        {
            if (holes.Count == 0) return;
            List<Renderer> gone = null;
            foreach (var kv in holes)
            {
                var r = kv.Key;
                if (r == null) { (gone ?? (gone = new List<Renderer>())).Add(r); continue; }
                if (!r.isVisible) continue;
                int n = 0;
                foreach (var h in kv.Value)
                {
                    if (h.Bone == null || n >= MaxHoles) continue;
                    Vector3 a = h.Bone.TransformPoint(h.A), b = h.Bone.TransformPoint(h.B);
                    Vector3 u = h.Bone.TransformDirection(h.U);
                    A[n] = new Vector4(a.x, a.y, a.z, h.R); B[n] = new Vector4(b.x, b.y, b.z, h.Stretch); C[n] = new Vector4(u.x, u.y, u.z, h.Seed); n++;
                }
                r.GetPropertyBlock(Mpb);
                Mpb.SetVectorArray(_HoleA, A);
                Mpb.SetVectorArray(_HoleB, B);
                Mpb.SetVectorArray(_HoleC, C);
                Mpb.SetFloat(_HoleCount, n);
                r.SetPropertyBlock(Mpb);
            }
            if (gone != null) foreach (var r in gone) { holes.Remove(r); original.Remove(r); }
        }
    }
}
