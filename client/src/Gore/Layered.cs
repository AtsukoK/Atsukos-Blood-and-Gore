using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class Layered
    {
        internal static bool On => Voxels.On && Plugin.New && Plugin.LayerBody != null && Plugin.LayerBody.Value;

        static readonly Dictionary<Renderer, SkinnedMeshRenderer> layers = new Dictionary<Renderer, SkinnedMeshRenderer>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static readonly HashSet<Renderer> skip = new HashSet<Renderer>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static Material mat;
        internal static int Made, Skipped;
        static readonly int _BGLayer = Shader.PropertyToID("_BGLayer"), _GoreCull = Shader.PropertyToID("_GoreCull"), _GoreInside = Shader.PropertyToID("_GoreInside");

        static bool Eligible(SkinnedMeshRenderer s)
        {
            if ((Cutter.Flags(s) & (1 | 2 | 4)) != 0) return false;
            string n = s.name.ToLowerInvariant();
            string[] no = { "beard", "hair", "glasses", "mask", "backpack", "helmet" };
            foreach (var w in no) if (n.Contains(w)) return false;
            return true;
        }

        internal static void Push(Renderer r, MaterialPropertyBlock mpb, int holes, int mode, int restOk)
        {
            if (!On || mode != 1 || restOk <= 0 || holes <= 0 || r == null) return;
            var s = r.As<SkinnedMeshRenderer>();
            if (s == null || s.sharedMesh == null || skip.Contains(r)) return;
            if (!layers.TryGetValue(r, out var L) || L == null)
            {
                if (!Eligible(s)) { skip.Add(r); Skipped++; return; }
                L = Make(s);
                if (L == null) { skip.Add(r); return; }
                layers[r] = L;
            }
            if (Fast.SkinMesh(L) != Fast.SkinMesh(s)) L.sharedMesh = s.sharedMesh;
            L.SetPropertyBlock(mpb);
        }

        static SkinnedMeshRenderer Make(SkinnedMeshRenderer s)
        {
            try
            {
                if (Plugin.BodyShader == null) return null;
                if (mat == null)
                {
                    mat = new Material(Plugin.BodyShader) { name = "B&G muscle layer" };
                    mat.SetFloat(_BGLayer, 1f); mat.SetFloat(_GoreCull, 2f); mat.SetFloat(_GoreInside, 0f);
                }
                var go = new GameObject(s.name + " (gore muscle layer)");
                go.transform.SetParent(s.transform, false);
                var L = go.AddComponent<SkinnedMeshRenderer>();
                L.sharedMesh = s.sharedMesh;
                L.bones = s.bones;
                L.rootBone = s.rootBone;
                L.localBounds = s.localBounds;
                L.updateWhenOffscreen = s.updateWhenOffscreen;
                L.quality = s.quality;
                L.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                L.receiveShadows = true;
                int n = Mathf.Max(1, s.sharedMesh.subMeshCount);
                var mats = new Material[n];
                for (int i = 0; i < n; i++) mats[i] = mat;
                L.sharedMaterials = mats;
                srcOf[L.Pointer] = s; BodyFreeze.Live.Add(L.Pointer);
                Made++;
                if (Made <= 12) Plugin.Detail($"[Gore] layered body: muscle layer under {s.name} ({Made} made)");
                return L;
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] layered body: " + e.Message); return null; }
        }

        internal static void Clear()
        {
            foreach (var kv in layers) if (kv.Value != null) Object.Destroy(kv.Value.gameObject);
            layers.Clear(); skip.Clear(); srcOf.Clear();
        }

        static float nextPrune;
        internal static void Prune()
        {
            if (Time.unscaledTime < nextPrune) return;
            nextPrune = Time.unscaledTime + 10f;
            List<Renderer> dead = null;
            foreach (var kv in layers) if (kv.Key == null || kv.Value == null) (dead ?? (dead = new List<Renderer>())).Add(kv.Key);
            if (dead != null) foreach (var d in dead) { if (layers[d] is SkinnedMeshRenderer l0) srcOf.Remove(l0.Pointer); layers.Remove(d); }
            skip.RemoveWhere(x => x == null);
        }

        internal static void Tick()
        {
            if (layers.Count == 0) return;
            bool all = On;
            foreach (var kv in layers)
            {
                var me = kv.Value; if (!Fast.Alive(me)) continue;
                var src = kv.Key; bool on = false;
                if (all && Fast.Alive(src) && Fast.Enabled(src))
                {
                    var ss = srcOf[me.Pointer];
                    on = (Fast.RenderingOff(src) ? BodyFreeze.IsFrozen(ss) : Fast.Visible(src)) && !BodyCopy.HasTemp(ss);
                    if (on && Fast.SkinMesh(me) != Fast.SkinMesh(ss)) me.sharedMesh = ss.sharedMesh;
                }
                if (Fast.Enabled(me) != on) me.enabled = on;
            }
        }
        static readonly Dictionary<System.IntPtr, SkinnedMeshRenderer> srcOf = new Dictionary<System.IntPtr, SkinnedMeshRenderer>();
    }
}
