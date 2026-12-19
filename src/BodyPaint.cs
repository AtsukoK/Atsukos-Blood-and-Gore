using System;
using System.Collections.Generic;
using HarmonyLib;
using Systems.Effects;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    // Paints into the body's own blood layer, the way the game's TextureDecalsPainter does (the body shaders named "..._Decal" show
    // _DecalsTex): the renderer is drawn into its texture space with the projecting material, then merged into its layer. Same
    // layer textures as the game's (its _renderers / pool), but own copies of its two materials, so its queued hits are never
    // drawn with this mod's settings, and the projection's size, turn and picture are this mod's.
    internal static class BodyPaint
    {
        internal struct Stamp
        {
            public Body B;
            public Vector3 P, N, Up;
            public float Size, H, Len;   // Len: half length along Up (a streak); 0 = round
            public Texture Tex;
        }

        static TextureDecalsPainter P;
        static Material inter, merge;
        static Dictionary<Renderer, RenderTexture> layers;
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
                var i = (Material)AccessTools.Field(typeof(TextureDecalsPainter), "_drawInterceptionMaterial").GetValue(P);
                var m = (Material)AccessTools.Field(typeof(TextureDecalsPainter), "_screenToTexMaterial").GetValue(P);
                layers = (Dictionary<Renderer, RenderTexture>)AccessTools.Field(typeof(TextureDecalsPainter), "_renderers").GetValue(P);
                pool = (ObjectPool<RenderTexture>)AccessTools.Field(typeof(TextureDecalsPainter), "_texturesPool").GetValue(P);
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

        // the picture to use: own shapes, or the game's blood picture
        internal static Texture Pick(Texture own) => Plugin.OwnShapes.Value && Tex.BodyUsable && own != null ? own : (P != null ? P._bloodDecalTexture : own);

        internal static void Add(Stamp s, bool important)
        {
            if (!Ready || s.Tex == null) return;
            var q = important ? high : low;
            if (q.Count >= (important ? 96 : 48)) { q.Dequeue(); Dropped++; }
            q.Enqueue(s);
        }

        // 1.0.52 (user: can body paint be made cheaper; it peaked at 10 ms):
        //  - the shader check read shader.name (a new string every time: ~620k per raid = garbage collector pauses) -> cached per shader
        //  - every draw was its own ExecuteCommandBuffer (up to ~64 a frame) -> all of a frame's draws go in one buffer, sent once.
        //    A buffer reads material values when it runs, so each draw of the frame gets its own copy of the two materials (pool).
        //  - a time budget besides the count ("Body paint: work per frame (ms)"); at least one stamp a frame.
        static readonly Dictionary<Shader, bool> decalShader = new Dictionary<Shader, bool>();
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

        // 1.2.84 (user's PC: 35 GB used after a long session): the game's painter keeps every body part's blood layer (a render
        // texture) until the raid ends, even after the body is gone. Every 5 s the layers of body parts that no longer exist are
        // freed, with the material instance this mod gave them.
        static readonly Dictionary<Renderer, Material> inst = new Dictionary<Renderer, Material>();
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

        // 1.2.91.13 performance check step "no blood paint on bodies": no new painting (the queue waits) and every painted layer shown
        // at power 0, put back exactly after
        internal static bool Paused;
        static readonly List<(Material m, float power)> hiddenPower = new List<(Material, float)>();
        internal static int HideLayers()
        {
            ShowLayers();
            Paused = true;
            if (layers == null) return 0;
            var seen = new HashSet<Material>();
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
                    if (Draw(r, s)) d++;
                }
                Painted++; Draws += d;
            }
            if (used > 0) Graphics.ExecuteCommandBuffer(buf);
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
                var mat = r.material;   // (the game does the same: the renderer gets its own material instance with the layer)
                inst[r] = mat;   // 1.2.84: freed when the body part is gone (Sweep)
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
            // 1.2.91.14: the merge result goes into the layer with a plain copy (no shader pass over the whole texture) when the two
            // are the same kind of texture; else the blit as before. Same pixels either way.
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
        static readonly Dictionary<RenderTexture, bool> copyOk = new Dictionary<RenderTexture, bool>();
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

        // 1.2.91.4 (rain): the blood layer of body parts out in the rain fades (their material's _DecalPower) down to 'floor'
        static readonly Dictionary<Renderer, (float until, bool open)> rained = new Dictionary<Renderer, (float, bool)>();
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
