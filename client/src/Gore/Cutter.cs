using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.CameraControl;
using UnityEngine;

namespace Atsuko.Gore
{
    internal sealed class GoreBody
    {
        public Player P;
        public InsideMerge.State Insides;
        public readonly Dictionary<SkinnedMeshRenderer, Mesh> Copies = new Dictionary<SkinnedMeshRenderer, Mesh>(Atsuko.BloodFlow.Spt5.PtrEq<SkinnedMeshRenderer>.I);
        public readonly Dictionary<SkinnedMeshRenderer, Mesh> Prepared = new Dictionary<SkinnedMeshRenderer, Mesh>(Atsuko.BloodFlow.Spt5.PtrEq<SkinnedMeshRenderer>.I);
        public readonly List<GameObject> Made = new List<GameObject>();
        public readonly HashSet<Transform> Cut = new HashSet<Transform>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
        public bool InsideShown;
        public MeatMesh.Body Meat;
        public readonly List<GameObject> WaistCaps = new List<GameObject>();
        public bool Halved;
        public float UpDmg, LowDmg, BellyDmg; public int GutsOut; public bool UpGone, LowGone, UpHid, LowHid;
        public Transform HalfRoot;
        public bool Through;
        public Head.Open Head;
        public Torso.Open Torso;
        public readonly Dictionary<Transform, Limb.Ins> Limbs = new Dictionary<Transform, Limb.Ins>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
        public readonly List<(Transform bone, Vector3 local, float r)> Holes = new List<(Transform, Vector3, float)>();
        public readonly Dictionary<int, int> HoleRoot = new Dictionary<int, int>(), HoleExt = new Dictionary<int, int>();
        public readonly List<(GameObject go, float r)> Bowls = new List<(GameObject, float)>();
        public float NextGore, NextHead;
        public readonly List<(Transform bone, Vector3 local)> Hits = new List<(Transform, Vector3)>();
        public readonly List<(Transform bone, Vector3 local, float w)> LimbDmg = new List<(Transform, Vector3, float)>();
        public Vector3 HeadAt, HeadDir; public bool HasHeadHit; public float HeadStrength;
    }

    internal static partial class Cutter
    {
        static readonly Dictionary<Player, GoreBody> bodies = new Dictionary<Player, GoreBody>(Atsuko.BloodFlow.Spt5.PtrEq<Player>.I);
        internal static IEnumerable<GoreBody> AllBodies() => bodies.Values;
        static readonly Il2CppSystem.Collections.Generic.List<BodyRenderer> brs = new Il2CppSystem.Collections.Generic.List<BodyRenderer>(16);
        static Mesh bake;
        static float nextClean;
        static FieldInfo fVrCam; static bool vrLooked;

        internal static Transform Eye()
        {
            if (!vrLooked) { vrLooked = true; var g = Atsuko.BloodFlow.ModFind.Type("TarkovVR.VRGlobals"); fVrCam = g != null ? HarmonyLib.AccessTools.Field(g, "VRCam") : null; }
            try { if (fVrCam?.GetValue(null).As<Camera>() is Camera c && c != null) return c.transform; } catch { }
            Transform t = null;
            try { t = CameraManager.Instance?.Camera?.transform; } catch { }
            if (t == null && Camera.main != null) t = Camera.main.transform;
            return t;
        }

        static bool Look(out Player p, out RaycastHit hit)
        {
            p = null; hit = default;
            var eye = Eye();
            if (eye == null) { Plugin.Log.LogInfo("[Gore] test: no camera"); return false; }
            return Aim(eye.position, eye.forward, out p, out hit, true);
        }

        internal static bool Aim(Vector3 from, Vector3 dir, out Player p, out RaycastHit hit, bool log = false)
        {
            p = null; hit = default;
            int mask = LayerMask.GetMask("HitCollider", "Deadbody", "Player");
            var hits = Physics.RaycastAll(from, dir, 15f, mask, QueryTriggerInteraction.Collide).Arr();
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var h in hits)
            {
                var pl = h.collider.GetComponentInParent<Player>();
                if (pl == null || pl.IsYourPlayer) continue;
                p = pl; hit = h;
                return true;
            }
            if (log) Plugin.Log.LogInfo($"[Gore] test: no bot body in view ({hits.Length} hits on body layers)");
            return false;
        }

        internal static GoreBody Find(Player p) => p != null && bodies.TryGetValue(p, out var b) ? b : null;
        internal static bool IsHalved(Player p) => p != null && bodies.TryGetValue(p, out var hb) && hb.Halved;
        internal static GoreBody Get(Player p)
        {
            if (!bodies.TryGetValue(p, out var b)) { b = new GoreBody { P = p }; bodies[p] = b; }
            return b;
        }

        static bool skinsMemoOn; static IntPtr skinsMemoP; static List<SkinnedMeshRenderer> skinsMemoNo, skinsMemoGear;
        internal static void SkinsMemo(bool on) { skinsMemoOn = on; skinsMemoP = IntPtr.Zero; skinsMemoNo = null; skinsMemoGear = null; }
        static List<SkinnedMeshRenderer> Skins(Player p, bool gear = false)
        {
            if (skinsMemoOn && p != null)
            {
                if (skinsMemoP != p.Pointer) { skinsMemoP = p.Pointer; skinsMemoNo = null; skinsMemoGear = null; }
                var have = gear ? skinsMemoGear : skinsMemoNo;
                if (have != null) return new List<SkinnedMeshRenderer>(have);
                var made = SkinsWalk(p, gear);
                if (gear) skinsMemoGear = made; else skinsMemoNo = made;
                return new List<SkinnedMeshRenderer>(made);
            }
            if (bakeDepth <= 0 || p == null) return SkinsWalk(p, gear);
            if (skinsFor != p.Pointer) { skinsFor = p.Pointer; skinsAll0 = skinsBody0 = null; }
            var l = gear ? skinsAll0 : skinsBody0;
            if (l == null) { l = SkinsWalk(p, gear); if (gear) skinsAll0 = l; else skinsBody0 = l; }
            var o = new List<SkinnedMeshRenderer>(l.Count + 4); foreach (var s in l) if (Atsuko.BloodFlow.Fast.Alive(s)) o.Add(s);
            return o;
        }
        static IntPtr skinsFor; static List<SkinnedMeshRenderer> skinsAll0, skinsBody0;
        static List<SkinnedMeshRenderer> SkinsWalk(Player p, bool gear)
        {
            var list = new List<SkinnedMeshRenderer>(); var seen = new HashSet<IntPtr>();
            brs.Clear();
            try { p.PlayerBody?.GetBodyRenderersNonAlloc(brs); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] body renderers: " + e.Message); }
            foreach (var br in brs)
                if (br.Renderers != null)
                    foreach (var r in br.Renderers)
                        if (r.As<SkinnedMeshRenderer>() is SkinnedMeshRenderer s && s != null && (gear || !GearR(s)) && seen.Add(s.Pointer)) list.Add(s);
            try
            {
                foreach (var s in ((Component)p).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (s != null && !seen.Contains(s.Pointer) && (gear || !GearR(s)) && !Ours(s.transform) && (Flags(s) & 2) == 0 && s.sharedMesh != null) { seen.Add(s.Pointer); list.Add(s); }
            }
            catch { }
            return list;
        }

        internal static bool Gear(string n) => n.Length > 3 && char.IsUpper(n[0]) && char.IsUpper(n[1]) && n[2] == '_';

        static readonly Dictionary<Renderer, byte> nameFlags = new Dictionary<Renderer, byte>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        internal static byte Flags(Renderer r)
        {
            if (nameFlags.TryGetValue(r, out byte f)) return f;
            if (nameFlags.Count > 30000) nameFlags.Clear();
            string n = r.name;
            f = (byte)((Gear(n) ? 1 : 0) | (n.Contains("(gore") ? 2 : 0)
                | (n.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("helmet", StringComparison.OrdinalIgnoreCase) >= 0 ? 4 : 0));
            nameFlags[r] = f;
            return f;
        }
        internal static bool GearR(Renderer r) => (Flags(r) & 1) != 0;

        static readonly Dictionary<Player, (float at, List<SkinnedMeshRenderer> l)> skinCache = new Dictionary<Player, (float, List<SkinnedMeshRenderer>)>(Atsuko.BloodFlow.Spt5.PtrEq<Player>.I);
        static List<SkinnedMeshRenderer> SkinsCached(Player p)
        {
            float now = Time.time;
            if (skinCache.TryGetValue(p, out var c) && now - c.at < 3f) return c.l;
            if (skinCache.Count > 200) { var dead = new List<Player>(); foreach (var k in skinCache.Keys) if (k == null || now - skinCache[k].at > 10f) dead.Add(k); foreach (var k in dead) skinCache.Remove(k); }
            var l = Skins(p, true);
            skinCache[p] = (now, l);
            return l;
        }

        internal static Mesh Whole(Mesh m) => m != null && origOf.TryGetValue(m, out var o) && o != null && o.isReadable ? o : m;
        static readonly Dictionary<IntPtr, BoneWeight[]> weightCache = new Dictionary<IntPtr, BoneWeight[]>();
        internal static BoneWeight[] Weights(Mesh m)
        {
            if (m == null) return null;
            bool keep = !origOf.ContainsKey(m);
            if (keep && weightCache.TryGetValue(m.Pointer, out var c)) return c;
            var r = m.WeightRead();
            if (keep) { if (weightCache.Count > 600) weightCache.Clear(); weightCache[m.Pointer] = r; }
            return r;
        }

        internal static Transform[] BonesOf(SkinnedMeshRenderer s)
        {
            var a = s.bones; if (a == null) return null;
            var r = new Transform[a.Length];
            for (int i = 0; i < r.Length; i++) r[i] = a[i];
            return r;
        }

        static readonly int sT_head_skin_own_copy = Atsuko.Gore.Steps.Id("head skin own copy");
        static Mesh Own(GoreBody b, SkinnedMeshRenderer s, bool ahead = false)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (b.Copies.TryGetValue(s, out var m))
            {
                if (!ahead && b.Prepared.Remove(s) && m != null) Inside(b, s);
                return m;
            }
            var src = s.sharedMesh;
            if (src == null) return null;
            if (!GpuMesh.Usable(s)) { Plugin.Detail($"[Gore] {s.name}: mesh '{src.name}' not readable, left whole"); b.Copies[s] = null; return null; }
            src = s.sharedMesh;
            var orig = origOf.TryGetValue(src, out var o0) && o0 != null ? o0 : (GpuMesh.GameOf(src) ?? src);
            m = UnityEngine.Object.Instantiate(src);
            Atsuko.BloodFlow.Spt5.WeightsSame(src, m);
            origOf[m] = orig;
            m.name = src.name + " (gore)";
            s.sharedMesh = m;
            b.Copies[s] = m;
            if (ahead) b.Prepared[s] = src;
            else Inside(b, s);
            return m;
        } finally { Atsuko.Gore.Steps.Add(sT_head_skin_own_copy, __st0); } }

        static float nextPrep;
        static readonly List<Player> prepList = new List<Player>();
        internal static void TickPrepare()
        {
            float range = Plugin.PrepareRange.Value;
            if (range <= 0f || VcLink.Busy || Time.time < nextPrep) return;
            nextPrep = Time.time + 0.1f;
            while (preloadQ.Count > 0)
            {
                var (pb, pm) = preloadQ.Dequeue();
                if (pm == null || pb == null || pb.sharedMesh != pm) continue;
                var pw = System.Diagnostics.Stopwatch.StartNew();
                bool did;
                try { did = GoreMesh.Preload(pm); } catch (Exception ex) { Plugin.Log.LogWarning("[Gore] read ahead: " + ex.Message); did = false; }
                if (did) { Preloaded++; double pms = pw.Elapsed.TotalMilliseconds; if (pms >= 3.0 && prepLogged++ < 80) Plugin.Detail($"[Gore] read {pb.name} ahead: {pms:0.0} ms ({pm.vertexCount} vertices)"); return; }
            }
            var gw = Comfort.Common.Singleton<GameWorld>.Instance;
            var eye = Eye();
            if (gw == null || eye == null || gw.AllAlivePlayersList == null) return;
            Vector3 e = eye.position;
            foreach (var kv in bodies)
            {
                var b = kv.Value;
                if (b.Prepared.Count == 0 || kv.Key == null) continue;
                if ((((Component)kv.Key).transform.position - e).sqrMagnitude < (range + 20f) * (range + 20f)) continue;
                foreach (var pr in b.Prepared)
                {
                    if (pr.Key != null && b.Copies.TryGetValue(pr.Key, out var cm))
                    {
                        if (pr.Key.sharedMesh == cm) pr.Key.sharedMesh = origOf.TryGetValue(cm, out var og) && og != null ? og : pr.Value;
                        if (cm != null) origOf.Remove(cm);
                        GoreMesh.Forget(cm);
                        if (cm != null) UnityEngine.Object.Destroy(cm);
                    }
                    b.Copies.Remove(pr.Key);
                }
                b.Prepared.Clear();
                return;
            }
            prepList.Clear(); prepList.AddRange(gw.AllAlivePlayersList);
            Player best = null; float bd = range * range; SkinnedMeshRenderer bs = null;
            foreach (var p in prepList)
            {
                if (p == null || p.IsYourPlayer) continue;
                float d = (((Component)p).transform.position - e).sqrMagnitude;
                if (d >= bd) continue;
                bodies.TryGetValue(p, out var b);
                SkinnedMeshRenderer want = null;
                foreach (var s in SkinsCached(p))
                {
                    if (s == null || s.sharedMesh == null || !Shown(s) || LaterLod(s)) continue;
                    if (b != null && b.Copies.ContainsKey(s)) continue;
                    if ((Flags(s) & 4) != 0) continue;
                    if (BodyCopy.HolesOn && BodyCopy.WouldSwap(s)) continue;
                    want = s; break;
                }
                if (want == null) continue;
                best = p; bd = d; bs = want;
            }
            if (best == null) return;
            var w = System.Diagnostics.Stopwatch.StartNew();
            Mesh own;
            try { own = Own(Get(best), bs, true); } catch (Exception ex) { Plugin.Log.LogWarning("[Gore] prepare: " + ex.Message); return; }
            if (own != null && Plugin.ReadAhead.Value) preloadQ.Enqueue((bs, own));
            double ms = w.Elapsed.TotalMilliseconds;
            if (ms >= 3.0 && prepLogged++ < 80) Plugin.Detail($"[Gore] prepared {bs.name} on {best.Profile?.Nickname} ahead: {ms:0.0} ms ({bs.sharedMesh.vertexCount} vertices)");
        }
        static int prepLogged, splitLogged, slowLogged;
        static readonly Queue<(SkinnedMeshRenderer, Mesh)> preloadQ = new Queue<(SkinnedMeshRenderer, Mesh)>();
        internal static int Preloaded;

        static void Inside(GoreBody b, SkinnedMeshRenderer s)
        {
            if (!Plugin.InsidePaint.Value || Plugin.Flesh == null) return;
            if (BodyCopy.HasCuts(s)) { if (insideSkipped++ < 6) Plugin.Detail($"[Gore] {s.name}: no inside layer (a limb of it is cut by the shader)"); return; }
            if (!s.name.ToLowerInvariant().Contains("head") && BodyCopy.ShowInside(s, 2)) return;
            try
            {
                var go = new GameObject(s.name + " (gore inside)");
                go.transform.SetParent(s.transform, false);
                var r = go.AddComponent<SkinnedMeshRenderer>();
                r.sharedMesh = s.sharedMesh;
                r.bones = s.bones;
                r.rootBone = s.rootBone;
                r.localBounds = s.localBounds;
                r.updateWhenOffscreen = s.updateWhenOffscreen;
                r.quality = s.quality;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = true;
                if (insideMat == null) { insideMat = FleshMat(2, 0.05f); OwnedMesh.FleshMade.Remove(insideMat); }
                int n = Mathf.Max(1, s.sharedMesh.subMeshCount);
                var mats = new Material[n];
                for (int i = 0; i < n; i++) mats[i] = insideMat;
                r.sharedMaterials = mats;
                go.AddComponent<InsideFollow>().Init(s, r);
                b.Made.Add(go);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] body inside: " + e.Message); }
        }
        static void InsidesOf(Player p, GoreBody b)
        {
            if (b.InsideShown || !Plugin.InsidePaint.Value || !BodyCopy.HolesOn) return;
            b.InsideShown = true;
            int n = 0, not = 0;
            foreach (var s in Skins(p))
            {
                if (s == null || s.name.ToLowerInvariant().Contains("head")) continue;
                if (BodyCopy.ShowInside(s, 1)) n++; else { not++; Plugin.Detail($"[Gore] no inside on {s.name}"); }
            }
            Plugin.Detail($"[Gore] insides drawn on {p.Profile?.Nickname}: {n} skins / clothes by the body shader, {not} not");
        }

        static Material insideMat; static int insideSkipped;

        internal static void Rebind(SkinnedMeshRenderer s, Mesh m, bool whole = false)
        {
            try
            {
                Refresh(s, whole);
                foreach (Transform c in Atsuko.BloodFlow.Spt5.Kids(s.transform))
                    if (c.name.EndsWith("(gore inside)") && c.GetComponent<SkinnedMeshRenderer>() is SkinnedMeshRenderer r) Refresh(r);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] rebind: " + e.Message); }
        }

        static void Refresh(SkinnedMeshRenderer r, bool whole = false)
        {
            if (r == null || !r.enabled) return;
            var g = r.gameObject;
            if (whole && g.activeSelf) { g.SetActive(false); g.SetActive(true); }
            else { r.enabled = false; r.enabled = true; }
        }

        sealed class InsideFollow : MonoBehaviour
        {
            public InsideFollow(System.IntPtr p) : base(p) { }
            SkinnedMeshRenderer src, me;
            float nextNear; bool near = true; Transform body;
            internal void Init(SkinnedMeshRenderer s, SkinnedMeshRenderer r)
            {
                src = s; me = r; nextNear = Time.time + UnityEngine.Random.value * 0.25f;
                var pl = s != null ? s.GetComponentInParent<EFT.Player>() : null; body = pl != null ? ((Component)pl).transform : null;
                LateUpdate();
            }
            void LateUpdate()
            {
                if (!Atsuko.BloodFlow.Fast.Alive(src) || !Atsuko.BloodFlow.Fast.Alive(me)) { if (Atsuko.BloodFlow.Fast.Alive(me)) me.enabled = false; return; }
                float now = Atsuko.BloodFlow.Fast.Now;
                if (now >= nextNear)
                {
                    nextNear = now + 0.25f;
                    float far = Plugin.InsideFar != null ? Plugin.InsideFar.Value : 0f;
                    var eye = Eye();
                    near = far <= 0f || eye == null || (src.bounds.center - eye.position).sqrMagnitude < far * far || Atsuko.BloodFlow.ScopeReach.Far(src.bounds.center);
                    if (near && body != null && Atsuko.BloodFlow.Sight.Hidden(body, body.position)) near = false;
                }
                bool on = near && Plugin.InsidePaint.Value && Atsuko.BloodFlow.Fast.Enabled(src) && !Atsuko.BloodFlow.Fast.RenderingOff(src) && Atsuko.BloodFlow.Fast.Visible(src) && !BodyCopy.HasTemp(src);
                if (Atsuko.BloodFlow.Fast.Enabled(me) != on) me.enabled = on;
                if (Atsuko.BloodFlow.Fast.SkinMesh(me) != Atsuko.BloodFlow.Fast.SkinMesh(src)) me.sharedMesh = src.sharedMesh;
            }
        }

        internal static bool PrepareHit(Player p, List<SkinnedMeshRenderer> l, ref int at)
        {
            if (p == null || at > l.Count) return false; if (at++ == 0) { BodyCopy.PrepareAnchor(((Component)p).transform); return true; }
            var s = l[at - 2]; if (s == null || s.sharedMesh == null || !s.sharedMesh.isReadable) return true; LaterLod(s); SkinPaint.Ready(s);
            var m = s.sharedMesh; if (!LaterLod(s) && !trisOf.ContainsKey(m)) { if (trisOf.Count > 200) trisOf.Clear(); trisOf[m] = m.TriAll(); } return true;
        }
        internal static List<SkinnedMeshRenderer> MeatSkins(Player p) => Skins(p);

        internal static List<Vector3> LimbSkin(Player p, Transform cut)
        {
            var outv = new List<Vector3>();
            var b = Get(p);
            var below = new HashSet<Transform>(cut.GetComponentsInChildren<Transform>(true), Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
            foreach (var s in Skins(p))
            {
                if (!Shown(s)) continue;
                var m = Own(b, s);
                if (m == null) continue;
                var bones = s.bones; var bw = m.WeightRead();
                if (bones == null || bw == null || bw.Length != m.vertexCount) continue;
                var inLimb = new bool[bones.Length]; bool any = false;
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null && below.Contains(bones[i])) { inLimb[i] = true; any = true; }
                if (!any) continue;
                Vector3[] wv;
                try { wv = Baked(s); } catch { continue; }
                if (wv.Length != bw.Length) continue;
                for (int i = 0; i < bw.Length; i++)
                {
                    var w = bw[i];
                    float on = (inLimb[w.boneIndex0] ? w.weight0 : 0) + (inLimb[w.boneIndex1] ? w.weight1 : 0) + (inLimb[w.boneIndex2] ? w.weight2 : 0) + (inLimb[w.boneIndex3] ? w.weight3 : 0);
                    if (on > 0.5f) outv.Add(wv[i]);
                }
            }
            return outv;
        }

        internal static float TorsoDepth(Player p, Vector3 c, Vector3 up, Vector3 fwd)
        {
            Vector3 right = Vector3.Cross(up, fwd).normalized;
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var s in Skins(p))
            {
                if (!Shown(s) || s.bounds.SqrDistance(c) > 0.3f * 0.3f) continue;
                foreach (var v in Baked(s))
                {
                    Vector3 d = v - c;
                    if (Mathf.Abs(Vector3.Dot(d, up)) > 0.04f || Mathf.Abs(Vector3.Dot(d, right)) > 0.04f) continue;
                    float f = Vector3.Dot(d, fwd);
                    if (Mathf.Abs(f) > 0.3f) continue;
                    if (f < lo) lo = f; if (f > hi) hi = f;
                }
            }
            TorsoMid = hi > lo ? (hi + lo) * 0.5f : 0f;
            return hi > lo ? hi - lo : 0f;
        }
        internal static float TorsoMid;

        static readonly Dictionary<SkinnedMeshRenderer, Vector3[]> bakeScope = new Dictionary<SkinnedMeshRenderer, Vector3[]>(Atsuko.BloodFlow.Spt5.PtrEq<SkinnedMeshRenderer>.I);
        static int bakeDepth;
        internal static int BakesSaved, BakesMade;
        internal static void BakeScopeBegin() { bakeDepth++; }
        internal static void BakeScopeEnd() { if (--bakeDepth <= 0) { bakeDepth = 0; bakeScope.Clear(); skinsFor = IntPtr.Zero; skinsAll0 = skinsBody0 = null; } }
        static Vector3[] Baked(SkinnedMeshRenderer s)
        {
            if (bakeDepth > 0 && bakeScope.TryGetValue(s, out var cv) && cv != null && s.sharedMesh != null && cv.Length == s.sharedMesh.vertexCount) { BakesSaved++; return cv; }
            var fresh = BakedNow(s);
            if (bakeDepth > 0) bakeScope[s] = fresh;
            return fresh;
        }
        static readonly int sT_skin_bake = Atsuko.Gore.Steps.Id("skin bake");
        static Vector3[] BakedNow(SkinnedMeshRenderer s)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            BakesMade++;
            if (bake == null) bake = new Mesh();
            s.BakeMesh(bake, true);
            var v = bake.VertRead();
            var t = s.transform;
            Vector3 pos = t.position; Quaternion rot = t.rotation;
            for (int i = 0; i < v.Length; i++) v[i] = pos + rot * v[i];
            return v;
        } finally { Atsuko.Gore.Steps.Add(sT_skin_bake, __st0); } }

        static bool Shown(Renderer r) => r.enabled && r.gameObject.activeInHierarchy;

        internal static Material FleshMat(float kind, float scale)
        {
            var m = new Material(Plugin.Flesh);
            m.SetFloat("_Kind", kind); m.SetFloat("_Scale", scale); m.SetFloat("_Seed", UnityEngine.Random.Range(1f, 90f));
            OwnedMesh.FleshMade.Add(m);
            return m;
        }


        internal static void TestHole()
        {
            if (!Look(out var p, out var h)) return;
            Hole(p, h.point, h.normal, h.collider.transform, Plugin.HoleSize.Value);
        }

        internal static GameObject LastHole;

        static readonly Dictionary<Renderer, bool> laterLod = new Dictionary<Renderer, bool>(Atsuko.BloodFlow.Spt5.PtrEq<Renderer>.I);
        static bool LaterLod(Renderer s)
        {
            if (laterLod.TryGetValue(s, out bool v)) return v;
            v = false;
            var g = s.GetComponentInParent<LODGroup>();
            if (g != null)
            {
                var lods = g.GetLODs();
                for (int i = 1; i < lods.Length && !v; i++) foreach (var rr in lods[i].renderers) if (rr == s) { v = true; break; }
                if (lods.Length > 0) foreach (var rr in lods[0].renderers) if (rr == s) { v = false; break; }
            }
            else
            {
                string nm = s.name.ToLowerInvariant();
                int k = nm.LastIndexOf("lod");
                v = k >= 0 && k + 3 < nm.Length && nm[k + 3] >= '1' && nm[k + 3] <= '9';
            }
            if (laterLod.Count > 4000) laterLod.Clear();
            laterLod[s] = v;
            return v;
        }

        internal static int Opened;
        static bool TimedHole(SkinnedMeshRenderer s, Vector3 at, Vector3 n, float r, float d, bool open, bool shader) { long pt = Prof.Now; try { return BodyCopy.TryHole(s, at, n, r, d, open, shader); } finally { Prof.Add("TryHole", pt); } }
        internal static Vector3 Hole(Player p, Vector3 at, Vector3 n, Transform bone, float r, bool open = false, float wall = 0.014f, float gearDepth = 0.1f, bool wound = true, bool bowl = true, bool shader = false)
        {
            if (Plugin.Flesh == null) { Plugin.Log.LogWarning("[Gore] no flesh shader: no holes"); return at; }
            var b = Get(p);
            float seed = UnityEngine.Random.Range(1f, 90f);
            var fit = new List<Vector3>();
            var report = new List<string>();
            n = n.normalized;
            Vector3 bowlAt = at; float bowlOut = float.MinValue;
            bool headShot = bone.name.Contains("Head") || bone.name.Contains("Neck");
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var hidden = new List<SkinnedMeshRenderer>();
            var shownGear = new List<SkinnedMeshRenderer>();
            var hw = new ThreadCuts.Wait();
            void CutOne(SkinnedMeshRenderer s, bool gear, Vector3 at, Vector3 n, bool shown, bool later = false, Action again = null)
            {
                bool bulky = gear && Plugin.GearThrough.Value;
                float reach = bulky ? Mathf.Clamp(Plugin.GearReach.Value, 0.1f, 0.5f) : 0f;
                float sDepth = gear ? Mathf.Max(0.2f, reach + 0.05f) : 0.12f;
                var near = s.bounds; near.Expand(Mathf.Max(r * 3f, 0.08f));
                if (!near.IntersectRay(new Ray(at + n * sDepth, -n), out float nd) || nd > 2f * sDepth) { if (shown) report.Add($"{s.name} missed"); return; }
                Atsuko.BloodFlow.ShaderCensus.Cut(s, gear);
                if ((!headShot || Plugin.HeadShaderCuts.Value) && TimedHole(s, at, n, r, sDepth, open, shader))
                {
                    if (BodyCopy.LastMade && shown && !gear) { Opened++; if (open || r > 0.025f || Plugin.CutAlways) { long pi = Prof.Now; InsidesOf(p, b); Prof.Add("insides", pi); } }
                    if (shown) report.Add($"{s.name} {(BodyCopy.LastMade ? "shader hole" : "shader hole out of reach")}"); return;
                }
                double c0 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                if (s.sharedMesh == null || !GpuMesh.Usable(s)) { Own(b, s); return; }
                var wv = Baked(s);
                double c1 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                var m = s.sharedMesh;
                if (!GoreMesh.SurfaceAlong(wv, at, n, Mathf.Max(r * 0.6f, 0.012f), sDepth, out var sp)
                    && !(gear && s.bounds.IntersectRay(new Ray(at + n * sDepth, -n), out float bd) && bd <= 2f * sDepth
                         && GoreMesh.SurfaceAlongTris(m, wv, at, n, sDepth, out sp)))
                { if (shown) report.Add($"{s.name} missed"); return; }
                if (gear && Vector3.Dot(sp - at, n) > (bulky ? reach : Mathf.Max(0.08f, gearDepth - 0.02f))) { if (shown) report.Add($"{s.name} (gear) too far"); return; }
                double c2 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                m = Own(b, s);
                if (m == null || m.vertexCount != wv.Length) return;
                int vc0 = m.vertexCount;
                double c3 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                GoreMesh.TRefine = GoreMesh.TClip = GoreMesh.TWrite = 0; int hits0 = GoreMesh.CacheHits;
                float gDepth = bulky ? Mathf.Max(gearDepth, Vector3.Dot(sp - at, n) + 0.06f) : gearDepth;
                float gR = bulky ? Mathf.Max(r * 1.4f, 0.025f) : Mathf.Max(r * 1.2f, 0.018f);
                bool clean = Plugin.CleanCuts.Value && !headShot;
                float rough = Plugin.CutRough.Value;
                bool bgGear = later && gear && clean && Plugin.GearThread.Value;
                bool bgSkin = !gear && shown && clean && Plugin.SkinThread.Value;
                bool bgHidden = !shown && clean && Plugin.SkinThread.Value;
                if (bgGear || bgSkin || bgHidden)
                {
                    var hwk = gear || !shown ? null : hw;
                    if (!later && shown)
                    {
                        report.Add($"{s.name} (background)");
                        fit.AddRange(wv);
                        float o = Vector3.Dot(sp - at, n);
                        if (o > bowlOut) { bowlOut = o; bowlAt = sp; }
                    }
                    if (ThreadCuts.Busy(s))
                    {
                        if (again != null) { hwk?.Add(); ThreadCuts.After(s, () => { hwk?.Done(); again(); }); }
                        return;
                    }
                    GoreMesh.NoRefine = !shown;
                    GoreMesh.CutJob job;
                    try { job = gear ? GoreMesh.BeginTube(m, wv, sp, n, gR, gDepth, seed, rough) : GoreMesh.BeginHole(m, wv, sp, r, seed, rough); }
                    finally { GoreMesh.NoRefine = false; }
                    if (job == null) return;
                    if (shown && !gear && !later) Opened++;
                    double mainA = GoreMesh.Clock.Elapsed.TotalMilliseconds - c0;
                    string who = p.Profile?.Nickname;
                    string kind = !shown ? "hidden lod" : gear ? "gear" : "skin";
                    hwk?.Add();
                    ThreadCuts.Start(s, job, j =>
                    {
                        try
                        {
                            double e0 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                            int gc0 = GC.CollectionCount(0);
                            if (s == null || m == null || s.sharedMesh != m) return;
                            if (j.Error != null) { Plugin.Log.LogWarning($"[Gore] background {kind} cut on {s.name}: {j.Error.Message}"); return; }
                            int g2 = GoreMesh.End(j);
                            if (g2 < 0)
                            {
                                ThreadCuts.Stale++;
                                if (again != null) { hwk?.Add(); VcLink.Soon($"{kind} hole again", () => { hwk?.Done(); again(); }); }
                                return;
                            }
                            if (m.vertexCount != vc0) Rebind(s, m);
                            double mainB = GoreMesh.Clock.Elapsed.TotalMilliseconds - e0;
                            bool gc = GC.CollectionCount(0) != gc0;
                            string split = $"(main {mainA + mainB:0.0} ms: bake {c1 - c0:0.0}, find {c2 - c1:0.0}, copy {c3 - c2:0.0}, start {j.MsBegin:0.0}, " +
                                $"write {j.MsWrite:0.0}{(GoreMesh.CacheHits > hits0 ? " kept" : "")}, rebind {mainB - j.MsWrite:0.0}{(gc ? ", memory cleanup ran" : "")}; " +
                                $"background refine {j.MsRefine:0.0}, clip {j.MsClip:0.0}, blend {j.MsPrep:0.0}; {ThreadCuts.FramesOf(j)} frame(s) later; {vc0} v)";
                            ThreadCuts.Note(!shown ? 2 : gear ? 0 : 1, mainA + mainB, j.MsRefine + j.MsClip + j.MsPrep, $"{s.name} {split}");
                            bool slow = mainA + mainB >= 6.0;
                            if ((slow && slowLogged++ < 3000) || (!slow && mainA + mainB + j.MsRefine + j.MsClip >= 3.0 && splitLogged++ < 300))
                                Plugin.Detail($"[Gore] {kind} hole on {who}: {s.name} {g2} {split}");
                        }
                        finally { hwk?.Done(); }
                    });
                    return;
                }
                GoreMesh.NoRefine = !shown;
                int gone;
                try
                {
                    gone = gear ? (clean ? GoreMesh.CutTubeClean(m, wv, sp, n, gR, gDepth, seed, rough) : GoreMesh.CutTube(m, wv, sp, n, gR, gDepth, seed))
                        : clean ? GoreMesh.CutHoleClean(m, wv, sp, r, seed, rough) : GoreMesh.CutHole(m, wv, sp, r, seed);
                }
                finally { GoreMesh.NoRefine = false; }
                if (m.vertexCount != vc0) Rebind(s, m);
                double c4 = GoreMesh.Clock.Elapsed.TotalMilliseconds;
                string split = c4 - c0 >= 3.0
                    ? $" ({c4 - c0:0.0} ms: bake {c1 - c0:0.0}, find {c2 - c1:0.0}, copy {c3 - c2:0.0}, refine {GoreMesh.TRefine:0.0}, clip {GoreMesh.TClip:0.0}, write {GoreMesh.TWrite:0.0}{(GoreMesh.CacheHits > hits0 ? " kept" : "")}, rebind {c4 - c3 - GoreMesh.TRefine - GoreMesh.TClip - GoreMesh.TWrite:0.0}; {vc0} v)"
                    : "";
                if (later && split.Length > 0 && splitLogged++ < 300) Plugin.Detail($"[Gore] gear hole on {p.Profile?.Nickname}: {s.name} {gone}{split}");
                if (!shown || later) return;
                if (gone > 0 && !gear) Opened++;
                report.Add($"{s.name}{(gear ? " (gear)" : "")} {gone}{split}");
                if (gone > 0 && !gear)
                {
                    fit.AddRange(wv);
                    float o = Vector3.Dot(sp - at, n);
                    if (o > bowlOut) { bowlOut = o; bowlAt = sp; }
                }
            }
            foreach (var s in Skins(p, true))
            {
                if (s.bounds.SqrDistance(at) > 0.3f * 0.3f) continue;
                bool gear = Gear(s.name);
                if (gear && headShot) continue;
                if (!Shown(s) || LaterLod(s)) { hidden.Add(s); continue; }
                if (gear && Plugin.GearLater.Value) { shownGear.Add(s); continue; }
                if (!gear && Plugin.SkinThread.Value && Plugin.CleanCuts.Value && !headShot)
                {
                    Vector3 sa = bone.InverseTransformPoint(at), sn = bone.InverseTransformDirection(n);
                    var ss = s; Action again = null; int tries = 0;
                    again = () =>
                    {
                        if (p == null || bone == null || ss == null) return;
                        if (ThreadCuts.Busy(ss)) { hw.Add(); ThreadCuts.After(ss, () => { hw.Done(); again(); }); return; }
                        if (++tries > 3) return;
                        CutOne(ss, false, Fast.TPoint(bone, sa), Fast.TDir(bone, sn).normalized, true, true, again);
                    };
                    CutOne(s, gear, at, n, true, false, again);
                    continue;
                }
                CutOne(s, gear, at, n, true);
            }
            if (shownGear.Count > 0)
            {
                Vector3 ga = bone.InverseTransformPoint(at), gn = bone.InverseTransformDirection(n);
                foreach (var gs in shownGear)
                {
                    Action run = null; int tries = 0;
                    run = () =>
                    {
                        if (p == null || bone == null || gs == null) return;
                        if (ThreadCuts.Busy(gs)) { ThreadCuts.After(gs, run); return; }
                        if (++tries > 3) return;
                        CutOne(gs, true, Fast.TPoint(bone, ga), Fast.TDir(bone, gn).normalized, true, true, run);
                    };
                    VcLink.Soon("gear hole", run);
                }
                report.Add($"{shownGear.Count} gear next frame(s)");
            }
            if (hidden.Count > 0)
            {
                Vector3 la = bone.InverseTransformPoint(at), ln = bone.InverseTransformDirection(n);
                foreach (var hs in hidden)
                {
                    Action run = null; int tries = 0;
                    run = () =>
                    {
                        if (p == null || bone == null || hs == null) return;
                        if (ThreadCuts.Busy(hs)) { ThreadCuts.After(hs, run); return; }
                        if (++tries > 3) return;
                        CutOne(hs, GearR(hs), Fast.TPoint(bone, la), Fast.TDir(bone, ln).normalized, false, false, run);
                    };
                    VcLink.Later("hidden lod hole", run);
                }
                report.Add($"{hidden.Count} other lod(s) later");
            }
            double cutMs = watch.Elapsed.TotalMilliseconds;
            if (cutMs >= 4.0) report.Add($"{cutMs:0.0} ms");
            at = bowlAt;
            if (bowl && Voxels.Walls) bowl = false;
            if (bowl && !open && !headShot && !Plugin.New && BodyCopy.HolesOn && Plugin.InsidePaint.Value && (Plugin.MeatFleshTex == null || Plugin.MeatFleshTex.Value)) bowl = false;
            if (!bowl)
            {
                b.Holes.Add((bone, bone.InverseTransformPoint(at), r));
                LastHole = null;
                long pw = Prof.Now; if (wound) Blood.Wound(p, bone, at, n, r, false); Prof.Add("blood wound", pw);
                Plugin.Detail($"[Gore] skin opened r {r:0.000} on {p.Profile?.Nickname} at {bone.name}: [{string.Join(", ", report)}]");
                return at;
            }
            var go = new GameObject("Gore hole");
            go.transform.SetParent(bone, false);
            go.transform.position = at;
            go.transform.rotation = Quaternion.LookRotation(n);
            float lip = Plugin.HoleRim.Value ? 1f : 0f;
            var mesh = open ? GoreMesh.Bowl(r, wall, seed, 32, 5, true, lip) : GoreMesh.Bowl(r, r * Plugin.BowlDepth.Value, seed, 32, 9, false, lip);
            if (fit.Count > 0) GoreMesh.FitLip(mesh, go.transform.localToWorldMatrix, fit.ToArray(), at, r);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            OwnedMesh.Own(go, mesh);
            var bowlR = go.AddComponent<MeshRenderer>(); bowlR.sharedMaterial = FleshMat(0, r);
            bowlR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            OwnedMesh.OwnRenderer(go);
            hw.Show(bowlR);
            b.Made.Add(go);
            b.Holes.Add((bone, bone.InverseTransformPoint(at), r));
            if (!open) b.Bowls.Add((go, r));
            LastHole = go;
            if (wound) Blood.Wound(p, bone, at, n, r, false);
            Plugin.Detail($"[Gore] hole r {r:0.000} on {p.Profile?.Nickname} at {bone.name}: triangles out per skin [{string.Join(", ", report)}]");
            return at;
        }

        static readonly Dictionary<Mesh, int[]> trisOf = new Dictionary<Mesh, int[]>(Atsuko.BloodFlow.Spt5.PtrEq<Mesh>.I);
        internal static SkinnedMeshRenderer EntryOn;
        internal static int EntryA, EntryB, EntryC; internal static float EntryU, EntryV;
        internal static bool ClothPoint(SkinnedMeshRenderer s, int a, int b, int c, float u, float v, out Vector3 w)
        { w = Vector3.zero; if (s == null) return false; var wv = Baked(s); if (wv == null || a >= wv.Length || b >= wv.Length || c >= wv.Length) return false; w = wv[a] + (wv[b] - wv[a]) * u + (wv[c] - wv[a]) * v; return true; }
        internal static bool EntrySide(Player p, Vector3 at, Vector3 dir, out Vector3 on) { long pt = Prof.Now; try { return EntrySide0(p, at, dir, out on); } finally { Prof.Add("entry side", pt); } }
        static bool EntrySide0(Player p, Vector3 at, Vector3 dir, out Vector3 on)
        {
            on = at; dir = dir.normalized; EntryOn = null;
            Vector3 o = at - dir * 0.14f; float best = 0.22f; bool found = false;
            foreach (var s in Skins(p))
            {
                if (!Shown(s) || LaterLod(s)) continue;
                var box = s.bounds; box.Expand(0.04f);
                if (!box.IntersectRay(new Ray(o, dir), out float bd) || bd > best) continue;
                var m = s.sharedMesh; if (m == null || !m.isReadable) continue;
                var wv = Baked(s); if (wv == null || wv.Length != m.vertexCount) continue;
                if (!trisOf.TryGetValue(m, out var T) || T == null)
                {
                    if (trisOf.Count > 200) trisOf.Clear();
                    trisOf[m] = T = m.TriAll();
                }
                int nv = wv.Length; var sd = Sides(wv, o, o + dir * best);
                for (int t = 0; t + 2 < T.Length; t += 3)
                {
                    int t0 = T[t], t1 = T[t + 1], t2 = T[t + 2]; if (t0 >= nv || t1 >= nv || t2 >= nv || (sd[t0] & sd[t1] & sd[t2]) != 0) continue;
                    Vector3 A = wv[T[t]], e1 = wv[T[t + 1]] - A, e2 = wv[T[t + 2]] - A, h = Vector3.Cross(dir, e2);
                    float det = Vector3.Dot(e1, h); if (det > -1e-10f && det < 1e-10f) continue;
                    float inv = 1f / det; Vector3 q = o - A;
                    float u = Vector3.Dot(q, h) * inv; if (u < 0f || u > 1f) continue;
                    Vector3 qe = Vector3.Cross(q, e1);
                    float v = Vector3.Dot(dir, qe) * inv; if (v < 0f || u + v > 1f) continue;
                    float k = Vector3.Dot(e2, qe) * inv;
                    if (k >= 0f && k < best) { best = k; found = true; EntryOn = s; EntryA = T[t]; EntryB = T[t + 1]; EntryC = T[t + 2]; EntryU = u; EntryV = v; }
                }
            }
            if (found) on = o + dir * best;
            return found;
        }

        internal static bool Beside(Player p, Vector3 at, Vector3 dir, out Vector3 move)
        {
            move = Vector3.zero; dir = dir.normalized; float bd = 0.05f * 0.05f; bool found = false;
            foreach (var s in Skins(p))
            {
                if (!Shown(s) || LaterLod(s) || s.name.ToLowerInvariant().Contains("head")) continue;
                if (s.bounds.SqrDistance(at) > 0.2f * 0.2f) continue; var wv = Baked(s); if (wv == null) continue;
                foreach (var w in wv) { Vector3 o = w - at; float k = Vector3.Dot(o, dir); if (k < -0.12f || k > 0.12f) continue; o -= dir * k; float d = o.sqrMagnitude; if (d < bd) { bd = d; move = o; found = true; } }
            }
            if (found) move += move.normalized * 0.008f; return found;
        }
        static byte[] side = new byte[0];
        static byte[] Sides(Vector3[] v, Vector3 a, Vector3 b)
        {
            int n = v.Length; if (side.Length < n) side = new byte[n + 1024]; var o = side; const float pad = 0.0005f;
            float x0 = Mathf.Min(a.x, b.x) - pad, x1 = Mathf.Max(a.x, b.x) + pad, y0 = Mathf.Min(a.y, b.y) - pad, y1 = Mathf.Max(a.y, b.y) + pad, z0 = Mathf.Min(a.z, b.z) - pad, z1 = Mathf.Max(a.z, b.z) + pad;
            for (int i = 0; i < n; i++)
            {
                ref var p = ref v[i]; int k = 0; float x = p.x, y = p.y, z = p.z;
                if (x < x0) k = 1; else if (x > x1) k = 2; if (y < y0) k |= 4; else if (y > y1) k |= 8; if (z < z0) k |= 16; else if (z > z1) k |= 32; o[i] = (byte)k;
            }
            return o;
        }
        internal static bool Surf(SkinnedMeshRenderer s, Vector3 at, Vector3 n, out int a, out int b, out int c, out float u, out float v, out Vector3 on, out Vector3[] wv)
        { long pt = Prof.Now; try { return Surf0(s, at, n, out a, out b, out c, out u, out v, out on, out wv); } finally { Prof.Add("Surf", pt); } }
        static bool Surf0(SkinnedMeshRenderer s, Vector3 at, Vector3 n, out int a, out int b, out int c, out float u, out float v, out Vector3 on, out Vector3[] wv)
        {
            a = b = c = 0; u = v = 0f; on = at; wv = null; var m = s != null ? s.sharedMesh : null; if (m == null || !m.isReadable) return false;
            wv = Baked(s); if (wv == null || wv.Length != m.vertexCount) return false;
            if (!trisOf.TryGetValue(m, out var T) || T == null) { if (trisOf.Count > 200) trisOf.Clear(); trisOf[m] = T = m.TriAll(); }
            Vector3 dir = -n.normalized; float best = 0.12f; bool found = false; int nv = wv.Length; var sd = Sides(wv, at - dir * best, at + dir * best);
            for (int t = 0; t + 2 < T.Length; t += 3)
            {
                int t0 = T[t], t1 = T[t + 1], t2 = T[t + 2]; if (t0 >= nv || t1 >= nv || t2 >= nv || (sd[t0] & sd[t1] & sd[t2]) != 0) continue;
                Vector3 A = wv[T[t]], e1 = wv[T[t + 1]] - A, e2 = wv[T[t + 2]] - A, h = Vector3.Cross(dir, e2);
                float det = Vector3.Dot(e1, h); if (det > -1e-10f && det < 1e-10f) continue;
                float inv = 1f / det; Vector3 q = at - A; float U = Vector3.Dot(q, h) * inv; if (U < 0f || U > 1f) continue;
                Vector3 qe = Vector3.Cross(q, e1); float V = Vector3.Dot(dir, qe) * inv; if (V < 0f || U + V > 1f) continue;
                float k = Vector3.Dot(e2, qe) * inv; if (Mathf.Abs(k) >= best) continue;
                best = Mathf.Abs(k); found = true; a = T[t]; b = T[t + 1]; c = T[t + 2]; u = U; v = V; on = at + dir * k;
            }
            if (found) return true;
            float bd = 0.06f * 0.06f; for (int i = 0; i < wv.Length; i++) { float d = (wv[i] - at).sqrMagnitude; if (d < bd) { bd = d; a = b = c = i; found = true; } }
            if (found) on = wv[a]; return found;
        }

        internal static void Crossings(Player p, Vector3 o, Vector3 dir, float len, List<(float k, SkinnedMeshRenderer s, bool enter)> L)
        {
            L.Clear(); dir = dir.normalized;
            foreach (var s in Skins(p))
            {
                if (!Shown(s) || LaterLod(s)) continue;
                var box = s.bounds; box.Expand(0.04f);
                if (!box.IntersectRay(new Ray(o, dir), out float bd) || bd > len) continue;
                var m = s.sharedMesh; if (m == null || !m.isReadable) continue;
                var wv = Baked(s); if (wv == null || wv.Length != m.vertexCount) continue;
                if (!trisOf.TryGetValue(m, out var T) || T == null) { if (trisOf.Count > 200) trisOf.Clear(); trisOf[m] = T = m.TriAll(); }
                int nv = wv.Length; var sd = Sides(wv, o, o + dir * len);
                for (int t = 0; t + 2 < T.Length; t += 3)
                {
                    int t0 = T[t], t1 = T[t + 1], t2 = T[t + 2]; if (t0 >= nv || t1 >= nv || t2 >= nv || (sd[t0] & sd[t1] & sd[t2]) != 0) continue;
                    Vector3 A = wv[T[t]], e1 = wv[T[t + 1]] - A, e2 = wv[T[t + 2]] - A, h = Vector3.Cross(dir, e2);
                    float det = Vector3.Dot(e1, h); if (det > -1e-10f && det < 1e-10f) continue;
                    float inv = 1f / det; Vector3 q = o - A; float u = Vector3.Dot(q, h) * inv; if (u < 0f || u > 1f) continue;
                    Vector3 qe = Vector3.Cross(q, e1); float v = Vector3.Dot(dir, qe) * inv; if (v < 0f || u + v > 1f) continue;
                    float k = Vector3.Dot(e2, qe) * inv; if (k >= 0f && k < len) L.Add((k, s, det > 0f));
                }
            }
            L.Sort((x, y) => x.k.CompareTo(y.k));
        }

        static readonly int sT_far_side = Atsuko.Gore.Steps.Id("far side");
        internal static bool FarSide(Player p, Vector3 from, Vector3 dir, float r, out Vector3 back)
        { long __st1 = Atsuko.Gore.Steps.T0(); try {
            back = from; float best = float.MinValue;
            dir = dir.normalized;
            for (int pass = 0; pass < 2 && best <= 0.05f; pass++) foreach (var s in Skins(p))
            {
                if (!Shown(s) || LaterLod(s) != (pass == 1) || s.bounds.SqrDistance(from) > 0.6f * 0.6f) continue;
                var wv = Baked(s);
                if (!GoreMesh.SurfaceAlong(wv, from + dir * 0.3f, dir, Mathf.Max(r * 0.5f, 0.015f), 0.3f, out var sp)) continue;
                float o = Vector3.Dot(sp - from, dir);
                if (o > best) { best = o; back = sp; }
            }
            return best > 0.05f;
        } finally { Atsuko.Gore.Steps.Add(sT_far_side, __st1); } }


        internal static void TestCut()
        {
            if (!Look(out var p, out var h)) return;
            var eye = Eye();
            Sever(p, h.collider.transform, h.point, eye != null ? eye.forward : Vector3.forward);
        }

        internal static Transform CutBone(Transform t)
        {
            while (t != null && !t.name.StartsWith("Base Human")) t = t.parent;
            if (t == null) return null;
            string n = t.name;
            if (n.Contains("Spine") || n.Contains("Pelvis") || n.Contains("Ribcage") || n == "Base HumanRoot") return null;
            if (n.Contains("Palm") || n.Contains("Hand") || n.Contains("Finger") || n.Contains("Digit")) { while (t.parent != null && !t.parent.name.Contains("Forearm")) t = t.parent; t = t.parent ?? t; }
            if (n.Contains("Foot") || n.Contains("Toe")) t = t.parent ?? t;
            if (n.Contains("Neck")) { foreach (Transform c in Atsuko.BloodFlow.Spt5.Kids(t)) if (c.name.Contains("Head")) { t = c; break; } }
            while (t.parent != null && t.parent.name.StartsWith("Base Human") && SameLimb(t.parent.name, t.name)) t = t.parent;
            return t;
        }

        static bool SameLimb(string a, string b)
        {
            string Strip(string s) => s.TrimEnd('1', '2', '3');
            return Strip(a) == Strip(b);
        }

        internal static Transform NextJoint(Transform cut)
        {
            if (cut == null) return null;
            string n = cut.name, want = n.Contains("Upperarm") ? "Forearm" : n.Contains("Forearm") ? "Palm" : n.Contains("Thigh") ? "Calf" : n.Contains("Calf") ? "Foot" : null;
            string side = n.Contains("HumanL") ? "HumanL" : n.Contains("HumanR") ? "HumanR" : "";
            Transform best = null;
            if (want != null)
                foreach (var t in cut.GetComponentsInChildren<Transform>(true))
                {
                    if (t == cut || !t.name.StartsWith("Base Human") || !t.name.Contains(want) || (side != "" && !t.name.Contains(side))) continue;
                    if (best == null || Depth(t, cut) < Depth(best, cut)) best = t;
                }
            if (best == null) best = OldNextJoint(cut);
            if (best != null && (best.position - cut.position).sqrMagnitude >= 0.08f * 0.08f) return best;
            Transform far = null; float fd = 0.08f * 0.08f;
            foreach (var t in cut.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith("Base Human")) continue;
                float d = (t.position - cut.position).sqrMagnitude;
                if (d > fd && d < 0.6f * 0.6f) { fd = d; far = t; }
            }
            return far ?? best;
        }

        static int Depth(Transform t, Transform root) { int d = 0; for (var x = t; x != null && x != root; x = x.parent) d++; return d; }

        static Transform OldNextJoint(Transform cut)
        {
            Transform t = cut;
            for (int guard = 0; guard < 6; guard++)
            {
                Transform same = null, other = null;
                foreach (Transform c in Atsuko.BloodFlow.Spt5.Kids(t))
                {
                    if (!c.name.StartsWith("Base Human")) continue;
                    if (SameLimb(c.name, cut.name)) same = c; else if (other == null) other = c;
                }
                if (same != null) { t = same; continue; }
                return other;
            }
            return null;
        }

        internal static bool AlreadyOff(GoreBody b, Transform cut)
        {
            if (b.Cut.Count == 0) return false;
            for (var t = cut; Atsuko.BloodFlow.Fast.Alive(t); t = t.parent) if (b.Cut.Contains(t)) return true;
            return false;
        }

        internal static GameObject LastPiece;
        static readonly int sT_limb_sever = Atsuko.Gore.Steps.Id("limb sever");
        internal static bool Sever(Player p, Transform hit, Vector3 at, Vector3 dir, float push = 1f, float place = -1f, Transform forceCut = null, Transform forceEnd = null, bool discard = false)
        { long __st2 = Atsuko.Gore.Steps.T0(); try {
            if (Plugin.Flesh == null) { Plugin.Log.LogWarning("[Gore] no flesh shader: no cuts"); return false; }
            var swSever = System.Diagnostics.Stopwatch.StartNew(); double msSkins = 0, msPiece = 0;
            int gcSever = GC.CollectionCount(0);
            var cut = forceCut ?? CutBone(hit);
            if (cut == null) { Plugin.Detail($"[Gore] cut: '{hit.name}' is not on a limb or the head"); return false; }
            if (Shots.Living(p)) { Plugin.Detail($"[Gore] cut on {p.Profile?.Nickname}: skipped, still alive"); return false; }
            BodyFreeze.Wake(p);
            var b = Get(p);
            InsideMerge.Touch(b);
            if (AlreadyOff(b, cut)) { Plugin.Detail("[Gore] cut: already off"); return false; }
            bool head = cut.name.Contains("Head");
            bool headCut = head || cut.name.Contains("Neck");
            if (head && VcLink.HeadGone(p)) return false;
            var below = new HashSet<Transform>(cut.GetComponentsInChildren<Transform>(true), Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
            var end = head ? null : forceEnd ?? NextJoint(cut);
            Vector3 axis = end != null ? end.position - cut.position : Vector3.zero;
            if (axis.sqrMagnitude < 1e-4f)
                foreach (var t in below) if (t.name.StartsWith("Base Human")) { var d = t.position - cut.position; if (d.sqrMagnitude > axis.sqrMagnitude) axis = d; }
            if (axis.sqrMagnitude < 1e-4f) axis = cut.up * 0.2f;
            float len = axis.magnitude; Vector3 ax = axis / len;
            float tpos = head ? 0f : place >= 0f ? Mathf.Clamp(place, 0.2f, 0.85f) : Mathf.Clamp(Vector3.Dot(at - cut.position, ax) / len, 0.3f, 0.72f);
            Vector3 C = cut.position + ax * len * tpos;
            float seed = UnityEngine.Random.Range(1f, 90f);
            Vector3 e1 = Vector3.Cross(ax, Mathf.Abs(ax.y) > 0.9f ? Vector3.right : Vector3.up).normalized, e2 = Vector3.Cross(ax, e1);

            var work = new List<(SkinnedMeshRenderer s, Mesh m, Vector3[] wv, bool[] sub, bool shown)>();
            float rs = 0f; int rn = 0; var rList = new List<float>();
            var skinsAll = Skins(p); var extra = new List<string>(); var skinPtrs = new HashSet<IntPtr>(); foreach (var s0 in skinsAll) if (s0 != null) skinPtrs.Add(s0.Pointer);
            foreach (var s in ((Component)p).GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (s != null && !skinPtrs.Contains(s.Pointer) && !Ours(s.transform) && !s.name.Contains("(gore")) { skinsAll.Add(s); extra.Add(s.name); }
            var farSet = !head && end != null ? new HashSet<Transform>(end.GetComponentsInChildren<Transform>(true), Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I) : null;
            var farOf = new Dictionary<SkinnedMeshRenderer, bool[]>(Atsuko.BloodFlow.Spt5.PtrEq<SkinnedMeshRenderer>.I);
            var hiddenLater = new List<SkinnedMeshRenderer>();
            var shaderWork = new List<(SkinnedMeshRenderer s, Mesh bake, Vector3[] wv, bool[] sub, bool[] far, float[] on)>();
            var shaderQuiet = new List<SkinnedMeshRenderer>();
            var rootT = ((Component)p).transform;
            var unreadable = new List<SkinnedMeshRenderer>();
            var swStep = new System.Diagnostics.Stopwatch(); double tUse = 0, tOwn = 0, tW = 0, tBake = 0; int nOwn = 0, nBake = 0, nSkip = 0, gpuBefore = GpuMesh.Made; double tPre = swSever.Elapsed.TotalMilliseconds;
            foreach (var s in skinsAll)
            {
                if (s == null) continue;
                var sb0 = BonesOf(s); if (sb0 == null) continue;
                bool onLimb = false;
                for (int i = 0; i < sb0.Length; i++) if (sb0[i] != null && below.Contains(sb0[i])) { onLimb = true; break; }
                if (!onLimb) { nSkip++; continue; }
                bool shaderOk = !headCut || Plugin.HeadShaderCuts.Value;
                if (shaderOk && (!Shown(s) || LaterLod(s)) && BodyCopy.CanCut(s, false)) { shaderQuiet.Add(s); continue; }
                swStep.Restart();
                bool usable = s.sharedMesh == null || GpuMesh.Usable(s);
                tUse += swStep.Elapsed.TotalMilliseconds;
                if (!usable) { if (Plugin.LimbModded != null && Plugin.LimbModded.Value) unreadable.Add(s); continue; }
                if ((!headCut || Plugin.HeadShaderCuts.Value) && BodyCopy.CanCut(s))
                {
                    var sbones = sb0;
                    var sIn = new bool[sbones.Length]; bool sAny = false;
                    for (int i = 0; i < sbones.Length; i++) if (sbones[i] != null && below.Contains(sbones[i])) { sIn[i] = true; sAny = true; }
                    if (!sAny) continue;
                    if (!Shown(s) || LaterLod(s)) { shaderQuiet.Add(s); continue; }
                    swStep.Restart();
                    var sm = s.sharedMesh; var sbw = Weights(sm);
                    tW += swStep.Elapsed.TotalMilliseconds;
                    if (sbw == null || sbw.Length != sm.vertexCount) continue;
                    bool[] sFarB = null;
                    if (farSet != null) { sFarB = new bool[sbones.Length]; for (int i = 0; i < sbones.Length; i++) if (sbones[i] != null && farSet.Contains(sbones[i])) sFarB[i] = true; }
                    var sOn = new float[sbw.Length]; var sSub = new bool[sbw.Length]; var sFar = sFarB != null ? new bool[sbw.Length] : null; int sN = 0;
                    for (int i = 0; i < sbw.Length; i++)
                    {
                        var w = sbw[i];
                        float on = (sIn[w.boneIndex0] ? w.weight0 : 0) + (sIn[w.boneIndex1] ? w.weight1 : 0) + (sIn[w.boneIndex2] ? w.weight2 : 0) + (sIn[w.boneIndex3] ? w.weight3 : 0);
                        sOn[i] = on;
                        if (on > 0.5f) { sSub[i] = true; sN++; }
                        if (sFar != null) sFar[i] = ((sFarB[w.boneIndex0] ? w.weight0 : 0) + (sFarB[w.boneIndex1] ? w.weight1 : 0) + (sFarB[w.boneIndex2] ? w.weight2 : 0) + (sFarB[w.boneIndex3] ? w.weight3 : 0)) > 0.5f;
                    }
                    if (sN == 0) continue;
                    swStep.Restart();
                    var bk = new Mesh { name = s.name + " (gore shader piece)" };
                    s.BakeMesh(bk, true);
                    var lvv = bk.VertRead();
                    tBake += swStep.Elapsed.TotalMilliseconds; nBake++;
                    if (lvv.Length != sbw.Length) { UnityEngine.Object.Destroy(bk); continue; }
                    Vector3 tp = s.transform.position; Quaternion tr = s.transform.rotation;
                    var swv = new Vector3[lvv.Length];
                    for (int i = 0; i < lvv.Length; i++)
                    {
                        if (!sSub[i]) continue;
                        swv[i] = tp + tr * lvv[i];
                        Vector3 d = swv[i] - C; float al = Vector3.Dot(d, ax);
                        if (al > -0.025f && al < 0.025f) { float rr = (d - ax * al).magnitude; rs += rr; rn++; rList.Add(rr); }
                    }
                    shaderWork.Add((s, bk, swv, sSub, sFar, sOn));
                    continue;
                }
                if (!Shown(s) || LaterLod(s)) { hiddenLater.Add(s); continue; }
                var bones = sb0;
                var inLimb = new bool[bones.Length]; bool any = false;
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null && below.Contains(bones[i])) { inLimb[i] = true; any = true; }
                if (!any) continue;
                if (!b.Copies.ContainsKey(s))
                {
                    swStep.Restart();
                    var pre = Weights(s.sharedMesh); int pn = 0;
                    if (pre != null)
                        for (int i = 0; i < pre.Length; i++)
                        {
                            var w = pre[i];
                            if ((inLimb[w.boneIndex0] ? w.weight0 : 0) + (inLimb[w.boneIndex1] ? w.weight1 : 0) + (inLimb[w.boneIndex2] ? w.weight2 : 0) + (inLimb[w.boneIndex3] ? w.weight3 : 0) > 0.5f) { pn++; break; }
                        }
                    tW += swStep.Elapsed.TotalMilliseconds;
                    if (pre != null && pn == 0) { nSkip++; continue; }
                }
                swStep.Restart();
                bool hadCopy = b.Copies.ContainsKey(s);
                var m = Own(b, s);
                if (!hadCopy) { tOwn += swStep.Elapsed.TotalMilliseconds; nOwn++; }
                if (m == null) continue;
                swStep.Restart();
                var bw = m.WeightRead();
                tW += swStep.Elapsed.TotalMilliseconds;
                if (bw == null || bw.Length != m.vertexCount) continue;
                var sub = new bool[bw.Length]; int ns = 0;
                for (int i = 0; i < bw.Length; i++)
                {
                    var w = bw[i];
                    float on = (inLimb[w.boneIndex0] ? w.weight0 : 0) + (inLimb[w.boneIndex1] ? w.weight1 : 0) + (inLimb[w.boneIndex2] ? w.weight2 : 0) + (inLimb[w.boneIndex3] ? w.weight3 : 0);
                    if (on > 0.5f) { sub[i] = true; ns++; }
                }
                if (ns == 0) continue;
                if (farSet != null)
                {
                    var inFar = new bool[bones.Length];
                    for (int i = 0; i < bones.Length; i++) if (bones[i] != null && farSet.Contains(bones[i])) inFar[i] = true;
                    var far = new bool[bw.Length];
                    for (int i = 0; i < bw.Length; i++)
                    {
                        var w = bw[i];
                        float on = (inFar[w.boneIndex0] ? w.weight0 : 0) + (inFar[w.boneIndex1] ? w.weight1 : 0) + (inFar[w.boneIndex2] ? w.weight2 : 0) + (inFar[w.boneIndex3] ? w.weight3 : 0);
                        far[i] = on > 0.5f;
                    }
                    farOf[s] = far;
                }
                bool shown = Shown(s);
                Vector3[] wv = null;
                if (shown || !head)
                {
                    swStep.Restart();
                    try { wv = Baked(s); } catch { continue; }
                    tBake += swStep.Elapsed.TotalMilliseconds; nBake++;
                    if (wv.Length != sub.Length) continue;
                }
                if (shown)
                    for (int i = 0; i < wv.Length; i++)
                    {
                        if (!sub[i]) continue;
                        Vector3 d = wv[i] - C; float al = Vector3.Dot(d, ax);
                        if (al > -0.025f && al < 0.025f) { float rr = (d - ax * al).magnitude; rs += rr; rn++; rList.Add(rr); }
                    }
                work.Add((s, m, wv, sub, shown));
            }
            float r0 = rn > 0 ? Mathf.Clamp(LimbR(rList, rs / rn, cut, forceCut != null), 0.02f, forceCut != null ? 0.24f : 0.12f) : (forceCut != null ? 0.14f : 0.045f);
            float Rag(Vector3 d) => head ? -9f : RagAt(d, e1, e2, r0, seed);
            msSkins = swSever.Elapsed.TotalMilliseconds;

            var piece = new GameObject("Gore limb " + cut.name);
            LastPiece = piece;
            piece.transform.SetPositionAndRotation(C, cut.rotation);
            var inv = piece.transform.worldToLocalMatrix;
            var bounds = new Bounds(); bool hasBounds = false;
            var stumpEdge = new List<Vector3>(); var pieceEdge = new List<Vector3>();
            var report = new List<string>();
            foreach (var w in work)
            {
                var limb = new bool[w.sub.Length]; int nl = 0;
                farOf.TryGetValue(w.s, out var farV);
                for (int i = 0; i < limb.Length; i++)
                {
                    if (!w.sub[i]) continue;
                    if (head) { limb[i] = true; nl++; continue; }
                    Vector3 d = w.wv[i] - C;
                    if ((farV != null && farV[i]) || Vector3.Dot(d, ax) > Rag(d)) { limb[i] = true; nl++; }
                }
                if (nl == 0) continue;
                if (w.shown)
                {
                    for (int sm = 0; sm < w.m.subMeshCount; sm++)
                    {
                        var t = Atsuko.FastMath.Mem.Read<int, int>(w.m.GetTriangles(sm));
                        for (int k = 0; k < t.Length; k += 3)
                        {
                            bool a = limb[t[k]], bb = limb[t[k + 1]], c = limb[t[k + 2]];
                            if (a == bb && bb == c) continue;
                            for (int j = 0; j < 3; j++) (limb[t[k + j]] ? pieceEdge : stumpEdge).Add(w.wv[t[k + j]]);
                        }
                    }
                    if (discard) { hasBounds = true; goto dropped; }
                    var lv = new Vector3[w.wv.Length];
                    for (int i = 0; i < lv.Length; i++) lv[i] = inv.MultiplyPoint3x4(w.wv[i]);
                    var pm = SlimPiece(w.m, lv, limb);
                    var child = new GameObject(w.s.name);
                    child.transform.SetParent(piece.transform, false);
                    child.AddComponent<MeshFilter>().sharedMesh = pm;
                    OwnedMesh.Own(child, pm);
                    var cr = child.AddComponent<MeshRenderer>(); cr.sharedMaterials = w.s.sharedMaterials; ShadowSwitch.Add(cr);
                    BodyCopy.Lend(w.s.sharedMaterials);
                    for (int i = 0; i < lv.Length; i++)
                    {
                        if (!limb[i]) continue;
                        if (!hasBounds) { bounds = new Bounds(lv[i], Vector3.zero); hasBounds = true; } else bounds.Encapsulate(lv[i]);
                    }
                }
                dropped:
                int gone = GoreMesh.Drop(w.m, limb, false);
                report.Add($"{w.s.name} {gone}{(w.shown ? "" : " (hidden lod)")}");
            }
            foreach (var w in shaderWork)
            {
                int nl = 0;
                for (int i = 0; i < w.wv.Length; i++)
                {
                    if (!w.sub[i]) continue;
                    Vector3 d = w.wv[i] - C;
                    float al = Vector3.Dot(d, ax), rg = head ? -9f : BodyCopy.Rag(d, ax, e1, r0, seed);
                    bool lim = head || (w.far != null && w.far[i]) || al > rg;
                    if (lim)
                    {
                        nl++;
                        if (!discard) { var lp = inv.MultiplyPoint3x4(w.wv[i]); if (!hasBounds) { bounds = new Bounds(lp, Vector3.zero); hasBounds = true; } else bounds.Encapsulate(lp); }
                    }
                    if (head) { if (w.on[i] < 0.8f) stumpEdge.Add(w.wv[i]); }
                    else if (w.far == null || !w.far[i]) { float dd = al - rg; if (dd > -0.015f && dd < 0.015f) (dd > 0f ? pieceEdge : stumpEdge).Add(w.wv[i]); }
                }
                if (nl == 0) { UnityEngine.Object.Destroy(w.bake); continue; }
                if (discard) hasBounds = true;
                BodyCopy.AddCut(w.s, rootT, cut, below, C, ax, e1, r0, seed, head);
                if (!discard)
                {
                    var child = new GameObject(w.s.name + " (gore shader piece)");
                    child.transform.SetPositionAndRotation(w.s.transform.position, w.s.transform.rotation);
                    child.transform.SetParent(piece.transform, true);
                    child.AddComponent<MeshFilter>().sharedMesh = w.bake;
                    OwnedMesh.Own(child, w.bake);
                    var pr = child.AddComponent<MeshRenderer>();
                    pr.sharedMaterials = w.s.sharedMaterials;
                    ShadowSwitch.Add(pr);
                    BodyCopy.Lend(w.s.sharedMaterials);
                    pr.shadowCastingMode = w.s.shadowCastingMode;
                    BodyCopy.AddPiece(pr, w.s, rootT, below, C, ax, e1, r0, seed);
                }
                else UnityEngine.Object.Destroy(w.bake);
                report.Add($"{w.s.name} shader cut");
            }
            foreach (var qs in shaderQuiet) BodyCopy.AddCut(qs, rootT, cut, below, C, ax, e1, r0, seed, head);
            if (shaderQuiet.Count > 0) report.Add($"{shaderQuiet.Count} hidden lod(s) shader cut");
            if (!hasBounds && unreadable.Count > 0)
            {
                foreach (var bt in below)
                {
                    if (bt == null) continue;
                    var lp = inv.MultiplyPoint3x4(bt.position);
                    if (!hasBounds) { bounds = new Bounds(lp, Vector3.zero); hasBounds = true; } else bounds.Encapsulate(lp);
                }
                if (hasBounds) { bounds.Expand(0.12f); report.Add("sized by bones (meshes not readable)"); }
            }
            if (!hasBounds) { UnityEngine.Object.Destroy(piece); Plugin.Detail($"[Gore] cut at {cut.name}: no skin there [{string.Join(", ", report)}]"); return false; }
            b.Cut.Add(cut);
            if (unreadable.Count > 0) { int nm = SplitLimbByBones(unreadable, piece.transform, cut, below, C, axis, tpos, head || discard); if (nm > 0) report.Add($"{nm} unreadable (modded) split by bones"); }
            MeatMesh.Mark(b.Meat);
            msPiece = swSever.Elapsed.TotalMilliseconds - msSkins;
            if (hiddenLater.Count > 0)
            {
                Vector3 lC = cut.InverseTransformPoint(C), lAx = cut.InverseTransformDirection(ax), lE1 = cut.InverseTransformDirection(e1), lE2 = cut.InverseTransformDirection(e2);
                var cutT = cut;
                foreach (var hs in hiddenLater)
                {
                    var hs0 = hs;
                    Action job = null;
                    job = () =>
                    {
                        if (hs0 == null || cutT == null || b == null) return;
                        if (ThreadCuts.Busy(hs0)) { ThreadCuts.After(hs0, job); return; }
                        CutHiddenLimb(b, hs0, below, farSet, head, Fast.TPoint(cutT, lC), Fast.TDir(cutT, lAx).normalized,
                            Fast.TDir(cutT, lE1).normalized, Fast.TDir(cutT, lE2).normalized, r0, seed);
                    };
                    VcLink.Later("limb off: hidden lod", job);
                }
            }

            int moved = 0;
            foreach (var m in b.Made)
            {
                if (m == null) continue;
                var par = m.transform.parent;
                if (par == null || !below.Contains(par)) continue;
                if (par == cut && !head && Vector3.Dot(m.transform.position - C, ax) <= 0f) continue;
                m.transform.SetParent(piece.transform, true); moved++;
            }
            int rigid = 0;
            var mpbR = new MaterialPropertyBlock();
            foreach (var mr in cut.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null || Ours(mr.transform) || mr.transform.IsChildOf(piece.transform)) continue;
                if (mr.forceRenderingOff || !mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                if (!head && mr.transform.parent == cut && Vector3.Dot(mr.bounds.center - C, ax) <= 0f) continue;
                if (mr.transform.name.StartsWith("Base Human")) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                if (discard) { HiddenGear.Hide(mr, ((Component)p).transform); rigid++; continue; }
                var cp = new GameObject(mr.name + " (gore copy)");
                cp.transform.SetPositionAndRotation(mr.transform.position, mr.transform.rotation);
                cp.transform.localScale = mr.transform.lossyScale;
                cp.transform.SetParent(piece.transform, true);
                cp.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var cr = cp.AddComponent<MeshRenderer>();
                cr.sharedMaterials = mr.sharedMaterials;
                mr.GetPropertyBlock(mpbR); if (!mpbR.isEmpty) cr.SetPropertyBlock(mpbR);
                HiddenGear.Hide(mr, ((Component)p).transform);
                rigid++;
            }
            if (rigid > 0 || extra.Count > 0) Plugin.Detail($"[Gore] cut: also the skins [{string.Join(", ", extra)}], rigid pieces moved {rigid}");
            Blood.LimbOff(p, below, head ? null : cut, C, ax);

            var stump = Stump.Build("Gore stump", head ? cut.parent : cut, stumpEdge, C, ax, r0, seed, out float rad);
            b.Made.Add(stump);
            if (!discard) Stump.Build("Gore cut face", piece.transform, pieceEdge, C, -ax, r0, seed + 11f, out _);

            Blood.Wound(p, head ? cut.parent : cut, C, ax, rad, true);

            Vector3 vel = dir.normalized * 1.5f * push + Vector3.up * (0.8f + 0.4f * (push - 1f));
            {
                Vector3 sum = Vector3.zero; int nv = 0;
                foreach (var t in below) { var rb = t != null ? t.GetComponent<Rigidbody>() : null; if (rb != null && !rb.isKinematic) { sum += rb.velocity; nv++; } }
                if (nv > 0) vel += Vector3.ClampMagnitude(sum / nv, 14f);
            }
            Vector3 spin = UnityEngine.Random.onUnitSphere * UnityEngine.Random.Range(90f, 250f) * Mathf.Sqrt(push);
            if (discard) { }
            else if (Plugin.LimbPhysics.Value)
            {
                LimbBody.Make(piece, p, bounds, piece.transform.InverseTransformDirection(ax), rad, vel, spin);
            }
            else
            {
                var fall = piece.AddComponent<Fall>();
                fall.Middle = bounds.center;
                fall.Along = piece.transform.InverseTransformDirection(ax);
                fall.Rest = rad * 0.9f;
                fall.Velocity = vel;
                fall.Spin = spin;
            }
            UnityEngine.Object.Destroy(piece, 600f);

            Limb.Drop(b, below);
            int off = 0;
            if (p.IsAI) foreach (var c in cut.GetComponentsInChildren<Collider>(true))
                if (c.enabled && (head || !IsPartOf(c.transform, cut) || Vector3.Dot(c.bounds.center - C, ax) > 0f)) { c.enabled = false; off++; }
            double msAll = swSever.Elapsed.TotalMilliseconds;
            Plugin.Detail($"[Gore] cut {p.Profile?.Nickname} at {cut.name} {tpos * 100f:0}% along (hit {hit.name}), limb radius {rad:0.000}, edges {stumpEdge.Count}/{pieceEdge.Count}, colliders off {off}, moved to the piece {moved}, triangles out per skin [{string.Join(", ", report)}], {hiddenLater.Count} hidden lod(s) later, took {msAll:0.0} ms (skins {msSkins:0.0}, piece {msPiece:0.0}, rest {msAll - msSkins - msPiece:0.0}{(GC.CollectionCount(0) != gcSever ? ", memory cleanup ran" : "")}); skins: before the loop {tPre:0.0} ms, readable {tUse:0.0} ms ({GpuMesh.Made - gpuBefore} new GPU copies), own copies {nOwn} {tOwn:0.0} ms, weights {tW:0.0} ms, bakes {nBake} {tBake:0.0} ms, not on the limb {nSkip}");
            return true;
        } finally { Atsuko.Gore.Steps.Add(sT_limb_sever, __st2); } }

        static readonly int sT_split_by_bones = Atsuko.Gore.Steps.Id("split by bones");
        static int SplitLimbByBones(List<SkinnedMeshRenderer> list, Transform piece, Transform cut, HashSet<Transform> below, Vector3 C, Vector3 axis, float tpos, bool noPiece)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            int n = 0;
            Transform bodySquash = null, bodyPoint = null, pieceSquash = null, piecePoint = null, pieceRoot = null;
            var snap = new Dictionary<Transform, Transform>(Atsuko.BloodFlow.Spt5.PtrEq<Transform>.I);
            Vector3 ax = axis.normalized;
            Transform Snap(Transform t)
            {
                if (snap.TryGetValue(t, out var c)) return c;
                c = new GameObject("Gore bone " + t.name).transform;
                c.SetParent(pieceRoot, false);
                c.SetPositionAndRotation(t.position, t.rotation); c.localScale = t.lossyScale;
                snap[t] = c; return c;
            }
            foreach (var s in list)
            {
                try
                {
                    if (s == null || s.sharedMesh == null) continue;
                    var bones = s.bones; if (bones == null || bones.Length == 0) continue;
                    bool any = false; foreach (var t in bones) if (t != null && below.Contains(t)) { any = true; break; }
                    if (!any) continue;
                    bool withPiece = !noPiece && piece != null && Shown(s) && !LaterLod(s);
                    if (withPiece)
                    {
                        if (pieceRoot == null)
                        {
                            pieceRoot = new GameObject("Gore limb bones").transform; pieceRoot.SetParent(piece, true);
                            pieceRoot.position = piece.position; pieceRoot.rotation = piece.rotation;
                            piecePoint = Sink("Gore limb sink", pieceRoot, C);
                            pieceSquash = Squash("Gore limb squash", pieceRoot, cut, cut.position + axis, ax, 1f - tpos);
                        }
                        var pb = new Transform[bones.Length];
                        for (int i = 0; i < bones.Length; i++) { var t = bones[i]; pb[i] = t == null ? null : t == cut ? pieceSquash : below.Contains(t) ? Snap(t) : piecePoint; }
                        var go = new GameObject(s.name + " (gore modded piece)") { layer = s.gameObject.layer };
                        go.transform.SetParent(pieceRoot, false);
                        var r = go.AddComponent<SkinnedMeshRenderer>();
                        r.sharedMesh = s.sharedMesh; r.sharedMaterials = s.sharedMaterials; BodyCopy.Lend(s.sharedMaterials);
                        r.bones = pb; r.rootBone = pieceSquash; r.quality = s.quality; r.updateWhenOffscreen = true;
                        r.shadowCastingMode = s.shadowCastingMode; r.receiveShadows = s.receiveShadows;
                        r.lightProbeUsage = s.lightProbeUsage; r.reflectionProbeUsage = s.reflectionProbeUsage;
                        r.renderingLayerMask = s.renderingLayerMask;
                        for (int i = 0; i < s.sharedMesh.blendShapeCount; i++) r.SetBlendShapeWeight(i, s.GetBlendShapeWeight(i));
                        if (s.HasPropertyBlock()) { var mpb = new MaterialPropertyBlock(); s.GetPropertyBlock(mpb); r.SetPropertyBlock(mpb); }
                        ShadowSwitch.Add(r);
                    }
                    if (bodyPoint == null) bodyPoint = Sink("Gore limb sink", noPiece && cut.parent != null ? cut.parent : cut, C);
                    if (bodySquash == null && !noPiece) bodySquash = Squash("Gore limb squash", cut, cut, cut.position, ax, tpos);
                    var bb = new Transform[bones.Length];
                    for (int i = 0; i < bones.Length; i++)
                    {
                        var t = bones[i];
                        bb[i] = t == null ? null : !below.Contains(t) ? t : (t == cut && bodySquash != null) ? bodySquash : bodyPoint;
                    }
                    s.bones = bb;
                    s.updateWhenOffscreen = true;
                    n++;
                    if (limbBoneLogs++ < 20) Plugin.Detail($"[Gore] limb cut at {cut.name}: {s.name} (mesh '{s.sharedMesh.name}' not readable, modded?) split by bones{(withPiece ? ", copy on the piece" : "")}");
                }
                catch (Exception e) { Plugin.Log.LogWarning($"[Gore] limb cut, split by bones ({s?.name}): {e.Message}"); }
            }
            return n;
        } finally { Atsuko.Gore.Steps.Add(sT_split_by_bones, __st0); } }
        static int limbBoneLogs;

        static Transform Squash(string name, Transform parent, Transform bone, Vector3 pivot, Vector3 axis, float k)
        {
            var rw = Quaternion.FromToRotation(Vector3.right, axis);
            var a = new GameObject(name).transform; a.SetParent(parent, false);
            a.SetPositionAndRotation(pivot, rw);
            var ps = parent.lossyScale; a.localScale = new Vector3(1f / Mathf.Max(1e-4f, ps.x), 1f / Mathf.Max(1e-4f, ps.y), 1f / Mathf.Max(1e-4f, ps.z));
            var sN = new GameObject(name + " scale").transform; sN.SetParent(a, false); sN.localScale = new Vector3(Mathf.Clamp(k, 1e-3f, 1f), 1f, 1f);
            var c = new GameObject(name + " bone").transform; c.SetParent(sN, false);
            var inv = Quaternion.Inverse(rw);
            c.localPosition = inv * (bone.position - pivot); c.localRotation = inv * bone.rotation; c.localScale = bone.lossyScale;
            return c;
        }

        static float LimbR(List<float> rl, float mean, Transform cut, bool forced)
        {
            if (rl.Count < 5) return mean;
            rl.Sort();
            float med = rl[rl.Count / 2];
            if (forced) return med;
            string n = cut != null ? cut.name : "";
            float max = n.Contains("Thigh") ? 0.08f : n.Contains("Calf") ? 0.058f : n.Contains("Upperarm") ? 0.055f : n.Contains("Forearm") ? 0.045f : 0.12f;
            return Mathf.Min(med, max);
        }

        static float RagAt(Vector3 d, Vector3 e1, Vector3 e2, float r0, float seed)
        {
            float az = Mathf.Atan2(Vector3.Dot(d, e2), Vector3.Dot(d, e1));
            float n1 = Mathf.PerlinNoise(Mathf.Cos(az) * 1.4f + seed, Mathf.Sin(az) * 1.4f + seed * 0.5f) - 0.5f;
            float n2 = Mathf.PerlinNoise(Mathf.Cos(az) * 4.5f + seed * 1.3f, Mathf.Sin(az) * 4.5f) - 0.5f;
            return r0 * (n1 * 0.9f + n2 * 0.35f);
        }

        static void CutHiddenLimb(GoreBody b, SkinnedMeshRenderer s, HashSet<Transform> below, HashSet<Transform> farSet, bool head,
            Vector3 C, Vector3 ax, Vector3 e1, Vector3 e2, float r0, float seed)
        {
            var m = Own(b, s);
            if (m == null) return;
            var bones = s.bones; var bw = m.WeightRead();
            if (bones == null || bw == null || bw.Length != m.vertexCount) return;
            var inLimb = new bool[bones.Length]; var inFar = farSet != null ? new bool[bones.Length] : null; bool any = false;
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == null) continue;
                if (below.Contains(bones[i])) { inLimb[i] = true; any = true; }
                if (inFar != null && farSet.Contains(bones[i])) inFar[i] = true;
            }
            if (!any) return;
            Vector3[] wv = null;
            if (!head)
            {
                try { wv = Baked(s); } catch { return; }
                if (wv.Length != bw.Length) return;
            }
            var limb = new bool[bw.Length]; int nl = 0;
            for (int i = 0; i < bw.Length; i++)
            {
                var w = bw[i];
                float on = (inLimb[w.boneIndex0] ? w.weight0 : 0) + (inLimb[w.boneIndex1] ? w.weight1 : 0) + (inLimb[w.boneIndex2] ? w.weight2 : 0) + (inLimb[w.boneIndex3] ? w.weight3 : 0);
                if (on <= 0.5f) continue;
                if (head) { limb[i] = true; nl++; continue; }
                if (inFar != null)
                {
                    float of = (inFar[w.boneIndex0] ? w.weight0 : 0) + (inFar[w.boneIndex1] ? w.weight1 : 0) + (inFar[w.boneIndex2] ? w.weight2 : 0) + (inFar[w.boneIndex3] ? w.weight3 : 0);
                    if (of > 0.5f) { limb[i] = true; nl++; continue; }
                }
                Vector3 d = wv[i] - C;
                if (Vector3.Dot(d, ax) > RagAt(d, e1, e2, r0, seed)) { limb[i] = true; nl++; }
            }
            if (nl == 0) return;
            GoreMesh.Drop(m, limb, false);
        }

        static Mesh SlimPiece(Mesh src, Vector3[] lv, bool[] limb)
        {
            int n = lv.Length;
            var map = new int[n];
            for (int i = 0; i < n; i++) map[i] = -1;
            var used = new List<int>(1024);
            int subs = src.subMeshCount;
            var tris = new List<int>[subs];
            for (int sm = 0; sm < subs; sm++)
            {
                var t = Atsuko.FastMath.Mem.Read<int, int>(src.GetTriangles(sm));
                var keep = new List<int>(t.Length / 4);
                for (int k = 0; k < t.Length; k += 3)
                {
                    int a = t[k], b = t[k + 1], c = t[k + 2];
                    if (!(limb[a] || limb[b] || limb[c])) continue;
                    if (map[a] < 0) { map[a] = used.Count; used.Add(a); }
                    if (map[b] < 0) { map[b] = used.Count; used.Add(b); }
                    if (map[c] < 0) { map[c] = used.Count; used.Add(c); }
                    keep.Add(map[a]); keep.Add(map[b]); keep.Add(map[c]);
                }
                tris[sm] = keep;
            }
            var uv0 = src.UvRead();
            bool hasUv = uv0 != null && uv0.Length == n;
            var v = new Vector3[used.Count];
            var uv = hasUv ? new Vector2[used.Count] : null;
            for (int i = 0; i < used.Count; i++) { v[i] = lv[used[i]]; if (hasUv) uv[i] = uv0[used[i]]; }
            var pm = new Mesh
            {
                name = src.name + " piece",
                indexFormat = used.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
            };
            pm.vertices = v.U();
            if (hasUv) pm.uv = uv.U();
            pm.subMeshCount = subs;
            for (int sm = 0; sm < subs; sm++) pm.Tris(tris[sm], sm, false);
            pm.RecalculateNormals(); pm.RecalculateTangents(); pm.RecalculateBounds();
            return pm;
        }

        static bool IsPartOf(Transform c, Transform bone)
        {
            for (var t = c; t != null; t = t.parent)
            {
                if (t == bone) return true;
                if (t.name.StartsWith("Base Human")) return false;
            }
            return false;
        }


        internal static int HitsNear(GoreBody b, Vector3 at, float reach, Transform bone = null)
        {
            int n = 0;
            foreach (var h in b.Hits)
                if (h.bone != null && (bone == null || h.bone == bone) && (Fast.TPoint(h.bone, h.local) - at).sqrMagnitude < reach * reach) n++;
            return n;
        }

        internal static int ClearBowls(GoreBody b, Vector3 at, float r, float margin = 0.04f)
        {
            if (b == null) return 0;
            int n = 0;
            for (int i = b.Bowls.Count - 1; i >= 0; i--)
            {
                var (go, hr) = b.Bowls[i];
                if (go == null) { b.Bowls.RemoveAt(i); continue; }
                float lim = r + hr + margin;
                if ((go.transform.position - at).sqrMagnitude > lim * lim) continue;
                b.Made.Remove(go); UnityEngine.Object.Destroy(go); b.Bowls.RemoveAt(i); n++;
            }
            return n;
        }

        static readonly int sT_plain_hole = Atsuko.Gore.Steps.Id("plain hole");
        internal static int MidHole;
        internal static bool PlainHole(Player p, GoreBody b, Vector3 at, Vector3 n, Transform bone, float r, bool limb, bool shader = false)
        { long __st3 = Atsuko.Gore.Steps.T0(); try {
            Vector3 Cut(Vector3 x, float rr) => limb ? Hole(p, x, n, bone, rr, false, 0.014f, 0.1f, true, false, shader) : Hole(p, x, n, bone, rr, shader: shader);
            int i = -1; float best = float.MaxValue;
            for (int k = 0; k < b.Holes.Count; k++)
            {
                var h0 = b.Holes[k];
                if (h0.bone == null) continue;
                float d = (Fast.TPoint(h0.bone, h0.local) - at).sqrMagnitude, lim = h0.r * 1.2f;
                if (d < lim * lim && d < best) { best = d; i = k; }
            }
            if (i < 0) { Cut(at, r); return true; }
            if (Voxels.OwnHoles)
            {
                if (best < 0.3f * 0.3f * b.Holes[i].r * b.Holes[i].r) { MidHole++; return false; }
                Cut(at, r); return true;
            }
            if (!Plugin.WoundLobes.Value || Plugin.HoleExtMax.Value <= 0) return false;
            var h = b.Holes[i];
            Vector3 c = Fast.TPoint(h.bone, h.local), nn = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.up;
            Vector3 v = at - c; v -= nn * Vector3.Dot(v, nn);
            float off = v.magnitude;
            if (off <= Plugin.LobeEdge.Value * h.r || off < 0.003f) return false;
            int root = b.HoleRoot.TryGetValue(i, out var rt) ? rt : i;
            int used = b.HoleExt.TryGetValue(root, out var u) ? u : 0;
            int idx = b.Holes.Count;
            if (used < Plugin.HoleExtMax.Value)
            {
                float er = Mathf.Clamp(r, h.r * 0.55f, h.r * 0.85f);
                Vector3 ec = c + v / off * Mathf.Min(off, h.r * 0.9f + er * 0.3f);
                Cut(ec, er);
                if (b.Holes.Count > idx) { b.HoleRoot[idx] = root; b.HoleExt[root] = used + 1; }
                Plugin.Detail($"[Gore] hole torn longer ({used + 1}/{Plugin.HoleExtMax.Value}) on {p.Profile?.Nickname}: r {er:0.000} beside r {h.r:0.000}");
                return true;
            }
            if (off > h.r * 0.8f) { Cut(at, r); Plugin.Detail($"[Gore] hole used up its extensions on {p.Profile?.Nickname}: a new hole beside it"); return true; }
            return false;
        } finally { Atsuko.Gore.Steps.Add(sT_plain_hole, __st3); } }

        internal static bool HoleNear(GoreBody b, Vector3 at, float share)
        {
            foreach (var h in b.Holes)
                if (h.bone != null && (Fast.TPoint(h.bone, h.local) - at).sqrMagnitude < h.r * share * h.r * share) return true;
            return false;
        }

        static readonly Dictionary<Mesh, Mesh> origOf = new Dictionary<Mesh, Mesh>(Atsuko.BloodFlow.Spt5.PtrEq<Mesh>.I);
        static int reusedLogs;

        internal static void Tick()
        {
            if (Time.time < nextClean) return;
            nextClean = Time.time + 10f;
            var gone = new List<Player>();
            foreach (var kv in bodies) if (kv.Key == null) gone.Add(kv.Key);
            foreach (var p in gone)
            {
                int back = 0, kept = 0;
                foreach (var kv in bodies[p].Copies)
                {
                    var m = kv.Value; if (m == null) continue;
                    var s = kv.Key;
                    if (s != null && s.sharedMesh == m)
                    {
                        if (origOf.TryGetValue(m, out var og) && og != null) { s.sharedMesh = og; back++; try { Rebind(s, og); } catch { } }
                        else { kept++; continue; }
                    }
                    origOf.Remove(m);
                    GoreMesh.Forget(m);
                    UnityEngine.Object.Destroy(m);
                }
                if ((back > 0 || kept > 0) && reusedLogs++ < 20) Plugin.Detail($"[Gore] clean-up of a removed player: {back} reused gear renderer(s) given the game's mesh back{(kept > 0 ? $", {kept} copy(ies) kept (no original)" : "")}");
                bodies.Remove(p);
            }
            if (origOf.Count > 2000) { var dead = new List<Mesh>(); foreach (var kv in origOf) if (kv.Key == null) dead.Add(kv.Key); foreach (var d in dead) origOf.Remove(d); }
        }
    }
}
