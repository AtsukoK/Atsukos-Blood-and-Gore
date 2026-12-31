using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppSystems.Effects;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    internal static class BodyPaint
    {
        internal struct Stamp
        {
            public Body B;
            public Vector3 P, N, Up;
            public float Size, H, Len;
            public Texture Tex;
        }

        static TextureDecalsPainter P;
        static Material inter, merge;
        static Il2CppSystem.Collections.Generic.Dictionary<Renderer, RenderTexture> layers;
        static ObjectPool<RenderTexture> pool;
        static CommandBuffer buf;
                static readonly Queue<Stamp> high = new Queue<Stamp>(), low = new Queue<Stamp>();
        internal static int Painted, Draws, Dropped, Deferred;

        static readonly int _Decal = Shader.PropertyToID("_Decal"), _DecalsTex = Shader.PropertyToID("_DecalsTex"),
            _DecalPower = Shader.PropertyToID("_DecalPower"), _ObjectDecalTexture = Shader.PropertyToID("_ObjectDecalTexture"),
            _Right = Shader.PropertyToID("_Right"), _Up = Shader.PropertyToID("_Up"), _Fwd = Shader.PropertyToID("_Fwd"), _Point = Shader.PropertyToID("_Point");

        internal static bool Ready => P != null && inter != null;

        internal static bool Init(Effects fx)
        {
            Clear();
            P = fx.TexDecals;
            if (P == null) { Plugin.Log.LogWarning("[BloodFlow] the game has no body blood painter here - no wounds on bodies"); return false; }
            try
            {
                var i = P._drawInterceptionMaterial;
                var m = P._screenToTexMaterial;
                layers = P._renderers;
                pool = P._texturesPool;
                if (i == null || m == null || layers == null || pool == null) throw new Exception("its materials / layers are not made yet");
                inter = new Material(i) { name = "BloodFlow body projection" };
                merge = new Material(m) { name = "BloodFlow body merge" };
                buf = new CommandBuffer { name = "BloodFlow body blood" };
                Tex.MakeBody(P._bloodDecalTexture);
                Plugin.Log.LogInfo($"[BloodFlow] body blood ready: projection '{i.shader.name}', merge '{m.shader.name}', layers {(int)P._renderTexDimension} px, own wound shapes {(Tex.BodyUsable ? "usable" : "not usable: the game's picture is used")}");
                return true;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("[BloodFlow] body blood painter not usable - no wounds on bodies: " + e.Message);
                P = null; inter = null;
                return false;
            }
        }

        internal static void Clear()
        {
            high.Clear(); low.Clear();
            if (inter != null) UnityEngine.Object.Destroy(inter);
            if (merge != null) UnityEngine.Object.Destroy(merge);
            foreach (var t in targets.Values) { if (t.a != null) { t.a.Release(); UnityEngine.Object.Destroy(t.a); } if (t.b != null) { t.b.Release(); UnityEngine.Object.Destroy(t.b); } }
            targets.Clear();
            foreach (var m in interPool) if (m != null) UnityEngine.Object.Destroy(m);
            foreach (var m in mergePool) if (m != null) UnityEngine.Object.Destroy(m);
            interPool.Clear(); mergePool.Clear(); decalShader.Clear(); inst.Clear();
            buf?.Release(); buf = null;
            P = null; inter = null; merge = null; layers = null; pool = null;
        }

        internal static Texture Pick(Texture own) => Plugin.OwnShapes.Value && Tex.BodyUsable && own != null ? own : (P != null ? P._bloodDecalTexture : own);

        static readonly int sT_blood__body_paint_stamp = Atsuko.Gore.Steps.Id("blood: body paint stamp");
        internal static void Add(Stamp s, bool important)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (!Ready || s.Tex == null) return;
            var q = important ? high : low;
            if (q.Count >= (important ? 96 : 48)) { q.Dequeue(); Dropped++; }
            q.Enqueue(s);
        } finally { Atsuko.Gore.Steps.Add(sT_blood__body_paint_stamp, __st0); } }

        static readonly Dictionary<Shader, bool> decalShader = new Dictionary<Shader, bool>(Atsuko.BloodFlow.Spt5.PtrEq<Shader>.I);
        static readonly List<Material> interPool = new List<Material>(), mergePool = new List<Material>();
        static readonly Dictionary<long, (RenderTexture a, RenderTexture b)> targets = new Dictionary<long, (RenderTexture, RenderTexture)>();
        static readonly System.Diagnostics.Stopwatch paintWatch = new System.Diagnostics.Stopwatch();
        static int used;
        const int MaxDrawsPerFrame = 96;

        static bool IsDecal(Material sm)
        {
            if (sm == null) return false;
            var sh = sm.shader;
            if (sh == null) return false;
            if (!decalShader.TryGetValue(sh, out var ok)) decalShader[sh] = ok = sh.name.Contains("_Decal");
            return ok;
        }

        static readonly Dictionary<Renderer, Material> inst = new Dictionary<Renderer, Material>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static readonly List<Renderer> deadTmp = new List<Renderer>();
        static float nextSweep;
        internal static int LayersFreed;
        static void Sweep()
        {
            if (Time.time < nextSweep) return;
            nextSweep = Time.time + 5f;
            deadTmp.Clear();
            foreach (var kv in layers) if (kv.Key == null) deadTmp.Add(kv.Key);
            foreach (var r in deadTmp)
            {
                if (layers.TryGetValue(r, out var rt) && rt != null) { try { P.DestroyDecalTexture(rt); } catch { } }
                layers.Remove(r);
                LayersFreed++;
            }
            deadTmp.Clear();
            foreach (var kv in inst) if (kv.Key == null) deadTmp.Add(kv.Key);
            foreach (var r in deadTmp) { if (inst[r] != null && !Atsuko.Gore.BodyCopy.Keeps(inst[r])) UnityEngine.Object.Destroy(inst[r]); inst.Remove(r); }
        }

        internal static bool Paused;
        static readonly List<(Material m, float power)> hiddenPower = new List<(Material, float)>();
        internal static int HideLayers()
        {
            ShowLayers();
            Paused = true;
            if (layers == null) return 0;
            var seen = new HashSet<Material>(Atsuko.BloodFlow.Spt5.PtrEq<Material>.I);
            foreach (var kv in layers)
            {
                var r = kv.Key;
                if (r == null || kv.Value == null) continue;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || !m.HasProperty(_DecalsTex) || m.GetTexture(_DecalsTex) != kv.Value || !seen.Add(m)) continue;
                    hiddenPower.Add((m, m.GetFloat(_DecalPower)));
                    m.SetFloat(_DecalPower, 0f);
                }
            }
            return hiddenPower.Count;
        }
        internal static void ShowLayers()
        {
            foreach (var (m, pw) in hiddenPower) if (m != null) m.SetFloat(_DecalPower, pw);
            hiddenPower.Clear();
            Paused = false;
        }

        internal static void Pump()
        {
            if (!Ready || Paused) return;
            try { Sweep(); } catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] body layer sweep: " + e.Message); nextSweep = Time.time + 60f; }
            int n = Plugin.StampsPerFrame.Value;
            double budget = Plugin.PaintFrameMs.Value;
            paintWatch.Restart();
            used = 0;
            buf.Clear();
            bool first = true;
            while (n > 0 && (high.Count > 0 || low.Count > 0))
            {
                if (!first && budget > 0.0 && paintWatch.Elapsed.TotalMilliseconds > budget) { Deferred++; break; }
                if (used > MaxDrawsPerFrame - 16) break;
                var s = high.Count > 0 ? high.Dequeue() : low.Dequeue();
                if (s.B == null || s.B.Gone) continue;
                n--; first = false;
                int d = 0;
                var rs = s.B.Renderers();
                float reach = s.Size + 0.12f;
                for (int i = 0; i < rs.Count; i++)
                {
                    var r = rs[i];
                    if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                    if (r.bounds.SqrDistance(s.P) > reach * reach) continue;
                    if (!IsDecal(r.sharedMaterial)) continue;
                    if (Draw(r, Atsuko.Gore.BodyCopy.SkinMesh(r) ? OnSkin(s) : s)) d++;
                }
                Painted++; Draws += d;
            }
            if (used > 0) Graphics.ExecuteCommandBuffer(buf);
        }

        internal static bool SkinAsCloth;
        static Stamp OnSkin(Stamp s)
        {
            if (SkinAsCloth || !ReferenceEquals(s.Tex, Tex.Soak) || s.Tex is null) return s;
            if (s.Size < 0.035f) { s.Tex = Tex.Dot; s.Size *= 0.4f; return s; }
            int k = Mathf.Abs(Mathf.FloorToInt((s.P.x + s.P.y * 3f + s.P.z * 7f) * 997f)); s.Tex = Tex.SkinDrops[k % Tex.SkinDrops.Length];
            var n = s.N.normalized; var side = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up); s.Up = Quaternion.AngleAxis(k * 0.37f % 360f, n) * side;
            return s;
        }

        static Material Copy(List<Material> pool, Material src, int i, string name)
        {
            while (pool.Count <= i) pool.Add(new Material(src) { name = name + " " + pool.Count });
            return pool[i];
        }

        static bool Draw(Renderer r, Stamp s)
        {
            if (!layers.TryGetValue(r, out var layer) || layer == null)
            {
                layer = pool.Withdraw();
                if (layer == null) return false;
                var mat = r.material;
                inst[r] = mat;
                mat.SetTexture(_DecalsTex, layer);
                mat.SetFloat(_DecalPower, 1f);
                layers[r] = layer;
            }
            if (!layer.IsCreated()) layer.Create();
            long key = ((long)layer.width << 32) | (uint)layer.height;
            if (!targets.TryGetValue(key, out var t) || t.a == null || t.b == null)
            {
                t = (new RenderTexture(layer.width, layer.height, 16) { name = "BloodFlow body target" },
                     new RenderTexture(layer.width, layer.height, 16) { name = "BloodFlow body merge" });
                targets[key] = t;
            }
            bool copy = CanCopy(t.b, layer);
            Vector3 n = s.N.normalized;
            Vector3 up = s.Up.sqrMagnitude > 0.01f ? s.Up : Vector3.up;
            Vector3 right = Vector3.Cross(n, Mathf.Abs(Vector3.Dot(n, up.normalized)) > 0.999f ? Vector3.right : up).normalized;
            Vector3 fwd = Vector3.Cross(n, right).normalized;
            var im = Copy(interPool, inter, used, "BloodFlow body projection");
            var mm = Copy(mergePool, merge, used, "BloodFlow body merge");
            used++;
            im.SetVector(_Right, new Vector4(right.x, right.y, right.z, s.Size));
            im.SetVector(_Up, new Vector4(n.x, n.y, n.z, s.H));
            im.SetVector(_Fwd, new Vector4(fwd.x, fwd.y, fwd.z, s.Len > 0f ? s.Len : s.Size));
            im.SetVector(_Point, s.P);
            im.SetTexture(_Decal, s.Tex);
            mm.SetTexture(_ObjectDecalTexture, layer);
            buf.SetRenderTarget(t.a);
            buf.ClearRenderTarget(true, true, new Color(0f, 0f, 0f, 0f));
            buf.DrawRenderer(r, im);
            buf.Blit(t.a, t.b, mm);
            if (copy) buf.CopyTexture(t.b, layer); else buf.Blit(t.b, layer);
            return true;
        }
        static readonly Dictionary<RenderTexture, bool> copyOk = new Dictionary<RenderTexture, bool>(Atsuko.BloodFlow.Spt5.PtrEq<RenderTexture>.I);
        static bool CanCopy(RenderTexture from, RenderTexture to)
        {
            if (copyOk.TryGetValue(to, out var ok)) return ok;
            ok = SystemInfo.copyTextureSupport != CopyTextureSupport.None && from.width == to.width && from.height == to.height
                 && from.format == to.format && from.sRGB == to.sRGB && to.antiAliasing <= 1 && from.antiAliasing <= 1 && !to.useMipMap;
            if (copyOk.Count > 2048) copyOk.Clear();
            copyOk[to] = ok;
            if (copyLogs++ < 2) Plugin.Log.LogInfo($"[BloodFlow] body paint: layer {to.width}x{to.height} {to.format} (sRGB {to.sRGB}) -> {(ok ? "copied" : "blitted (not the same kind as the merge texture " + from.format + ")")}");
            return ok;
        }
        static int copyLogs;

        static readonly Dictionary<Renderer, (float until, bool open)> rained = new Dictionary<Renderer, (float, bool)>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static float lastWash;
        internal static void Wash(float perSec, float floor, Func<Vector3, bool> open)
        {
            float t = Time.time;
            if (t - lastWash < 0.25f) return;
            float dt = Mathf.Min(t - lastWash, 1f);
            lastWash = t;
            if (!Ready) return;
            int rays = 8;
            foreach (var kv in inst)
            {
                var r = kv.Key; var mat = kv.Value;
                if (r == null || mat == null) continue;
                if (!rained.TryGetValue(r, out var o) || t > o.until)
                {
                    if (rays <= 0) continue;
                    rays--;
                    o = (t + 8f, open(r.bounds.center + Vector3.up * (r.bounds.extents.y + 0.05f)));
                    rained[r] = o;
                }
                if (!o.open) continue;
                float pw = mat.GetFloat(_DecalPower);
                if (pw <= floor) continue;
                mat.SetFloat(_DecalPower, Mathf.Max(floor, pw - perSec * dt));
            }
            if (rained.Count > 512) { deadTmp.Clear(); foreach (var kv in rained) if (kv.Key == null || !inst.ContainsKey(kv.Key)) deadTmp.Add(kv.Key); foreach (var r in deadTmp) rained.Remove(r); deadTmp.Clear(); }
        }

        internal static string Summary() => Ready ? $"body paints {Painted} ({Draws} draws, {Dropped} skipped, {Deferred} frames left for later), waiting {high.Count + low.Count}, body blood layers {layers?.Count ?? 0} (freed {LayersFreed} of gone body parts)" : "bodies off";
    }
}
