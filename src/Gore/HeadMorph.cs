using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    public enum HeadLook { Dynamic, Old }
    public enum PelletMode { TightGroupBlowsOut, SmallHolesOnly, AddTogether }

    // 1.2.49 (user: the half face burst still shows the face under the painted wound): the head itself changes. Every hit pushes the
    // face in, breaks plates of bone and opens the skin there; a real skull, brain and flesh fitted into that head lie behind it; it adds
    // up hit by hit. The math is HeadShape (shared with the Unity preview) and runs on worker threads; here: what a head is made of, the
    // hits kept per body, reading and writing the meshes.
    internal static class HeadMorph
    {
        sealed class Skin
        {
            public SkinnedMeshRenderer R; public bool Main, Hair, Later;
            public GoreMesh.SkinBase Base; public int Applied, From;      // From: hits before this one are already in Base
            public Mesh M; public int WroteV = -1; public uint WroteI;
            public HeadShape.SkinOut Out;
        }
        internal sealed class State
        {
            internal GoreBody B; internal Transform Head; internal int Seed;
            internal readonly List<HeadShape.Hit> Hits = new List<HeadShape.Hit>();
            internal List<object> Skins = new List<object>();
            internal FitJob Fit; internal GameObject Go; internal Mesh Mesh;
            internal bool Dirty, Later, Dead; internal Job Run; internal float At;
            internal HeadShape.Look Look; internal int Thrown;
        }
        internal sealed class FitJob { public volatile bool Done; public HeadShape.Fit Fit; public Exception Error; }
        internal sealed class Job { public volatile bool Done; public bool Later; public int Hits; public HeadShape.Inner Inner; public HeadShape.Damage D; public Exception Error; public double Ms; public string Prof; internal List<object> Skins; }

        static HeadShape.Part skullP, brainP; static bool modelsTried;
        static Material[] mats;
        static readonly List<State> states = new List<State>();
        static readonly Dictionary<int, FitJob> fits = new Dictionary<int, FitJob>();       // by the game's own head mesh
        static readonly Dictionary<int, float> share = new Dictionary<int, float>();        // how much of a mesh hangs on the head bone
        internal static Shader Wet; internal static GameObject SkullModel;
        internal static int Made, Writes; static int logs;

        internal static bool Ready => Wet != null && Wet.isSupported && SkullModel != null && Gibs.Brain != null && Plugin.BoneShader != null;
        internal static bool On => Plugin.HeadLookCfg != null && Plugin.HeadLookCfg.Value == HeadLook.Dynamic && Ready;

        // the head bone's space -> head space (HeadShape): the bone's x points down, its y out of the face (every EFT head)
        static readonly Quaternion turn = Quaternion.LookRotation(new Vector3(0, -1, 0), new Vector3(-1, 0, 0));
        static readonly Vector3 shift = new Vector3(0, 0.058f, 0.022f);
        static readonly Matrix4x4 fromHead = Matrix4x4.TRS(-(turn * shift), turn, Vector3.one), toHead = fromHead.inverse;
        internal static Vector3 PointIn(Transform head, Vector3 world) => toHead.MultiplyPoint3x4(head.InverseTransformPoint(world));
        internal static Vector3 DirIn(Transform head, Vector3 world) => toHead.MultiplyVector(head.InverseTransformDirection(world)).normalized;

        static bool Models()
        {
            if (skullP != null) return true;
            if (modelsTried || !Ready) return false;
            modelsTried = true;
            try { brainP = HeadShape.From(Gibs.Brain, HeadShape.BrainAt, 1); skullP = HeadShape.From(SkullModel, HeadShape.SkullAt, 3); }
            catch (Exception e) { Plugin.Log.LogError("[Gore] head damage models: " + e); skullP = null; }
            return skullP != null;
        }
        static Material[] Mats()
        {
            if (mats != null && mats[0] != null) return mats;
            return mats = new[] { new Material(Wet), Gibs.HeadPart("Skull/skull", new Color(0.22f, 0.105f, 0.075f), 0.8f, 0), Gibs.HeadPart("Skull/skull", new Color(0.12f, 0.05f, 0.04f), 1.15f, 1),
                Gibs.HeadPart("Skull/skull", new Color(0.32f, 0.17f, 0.13f), 0.6f, 2), Gibs.HeadPart("Brain/brain", new Color(0.32f, 0.135f, 0.13f), 0.72f, 0), Gibs.HeadPart("Meat/meat", new Color(0.30f, 0.10f, 0.09f), 0.85f, 0) };
        }
        // each model with its materials, for the shader warm-up
        internal static Material[] WarmMats() => Ready ? Mats() : null;

        static FitJob FitOf(Mesh game, Mesh now, int bone)
        {
            int id = game.GetInstanceID();
            if (fits.TryGetValue(id, out var f)) return f;
            if (!Models()) return null;
            if (fits.Count > 60) { foreach (var k in fits.Keys.ToList()) if (!states.Any(s => s.Fit == fits[k])) fits.Remove(k); }
            fits[id] = f = new FitJob();
            var b = GoreMesh.Capture(now, toHead * now.bindposes[bone]); var job = f;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { job.Fit = HeadShape.MakeFit(b.P, b.HeadNormals(), b.AllTris(), skullP, brainP); } catch (Exception e) { job.Error = e; }
                job.Done = true;
            });
            return f;
        }

        // the share of a skin that hangs on the head bone (a head, hair, a beard: most of it)
        static float HeadShare(Mesh m, int bone)
        {
            int id = m.GetInstanceID();
            if (share.TryGetValue(id, out float v)) return v;
            if (share.Count > 2000) share.Clear();
            int n = 0, on = 0;
            try
            {
                var cnt = m.GetBonesPerVertex(); var w = m.GetAllBoneWeights(); int o = 0;
                for (int i = 0; i < cnt.Length; i++) { int c = cnt[i]; n++; if (c > 0 && w[o].boneIndex == bone && w[o].weight > 0.5f) on++; o += c; }
            }
            catch { }
            return share[id] = n > 0 ? (float)on / n : 0f;
        }
        static int HeadBone(SkinnedMeshRenderer s, Transform head)
        {
            var bs = s.bones; int n = s.sharedMesh.bindposes.Length;
            for (int i = 0; i < bs.Length && i < n; i++) if (bs[i] == head) return i;
            return -1;
        }
        static uint Indices(Mesh m) { uint n = 0; for (int i = 0; i < m.subMeshCount; i++) n += m.GetIndexCount(i); return n; }

        static List<Skin> Find(Player p, Transform head)
        {
            var l = new List<Skin>();
            foreach (var s in Cutter.HeadSkins(p))
            {
                if (s == null || s.sharedMesh == null || !s.sharedMesh.isReadable || s.sharedMesh.vertexCount < 30) continue;
                int b = HeadBone(s, head); if (b < 0 || HeadShare(s.sharedMesh, b) < 0.3f) continue;
                bool face = s.name.IndexOf("head", StringComparison.OrdinalIgnoreCase) >= 0 && s.name.IndexOf("hair", StringComparison.OrdinalIgnoreCase) < 0 && s.name.IndexOf("beard", StringComparison.OrdinalIgnoreCase) < 0;
                l.Add(new Skin { R = s, Hair = !face, Later = Cutter.LowerLod(s) || !s.enabled || !s.gameObject.activeInHierarchy });
            }
            // the main one: the drawn head with the most points
            var main = l.Where(x => !x.Later && !x.Hair).OrderByDescending(x => x.R.sharedMesh.vertexCount).FirstOrDefault() ?? l.Where(x => !x.Later).OrderByDescending(x => x.R.sharedMesh.vertexCount).FirstOrDefault();
            if (main != null) { main.Main = true; main.Hair = false; }
            return main != null ? l : new List<Skin>();
        }

        internal static State Of(GoreBody b) { if (b == null) return null; foreach (var s in states) if (s.B == b && !s.Dead) return s; return null; }
        internal static bool Has(Player p) { if (states.Count == 0 || p == null) return false; foreach (var s in states) if (s.B.P == p && !s.Dead) return true; return false; }

        static HeadShape.Look LookNow() => new HeadShape.Look
        {
            Plate = Mathf.Clamp(Plugin.HeadPlate.Value, 0.014f, 0.04f), SkinExtra = Plugin.HeadSkinMore.Value, Loose = Plugin.HeadLoose.Value, Blood = Plugin.HeadWetAmt.Value, Most = Plugin.HeadMost.Value
        };

        // new hits on a dead man's head. False = this head cannot change (the old look is used)
        internal static bool Add(Player p, GoreBody b, Transform head, IList<HeadShape.Hit> hits)
        {
            if (!On || p == null || b == null || head == null || hits == null || hits.Count == 0) return false;
            if (Cutter.AlreadyOff(b, head) || VcLink.HeadGone(p)) return false;
            var st = Of(b);
            if (st == null)
            {
                if (!Models()) return false;
                var sk = Find(p, head);
                if (sk.Count == 0) { if (logs++ < 20) Plugin.Detail($"[Gore] dynamic head on {p.Profile?.Nickname}: no head skin found, old look"); return false; }
                var main = sk.First(x => x.Main); var game = Cutter.GameMesh(b, main.R);
                var fit = FitOf(game, main.R.sharedMesh, HeadBone(main.R, head));
                if (fit == null) return false;
                st = new State { B = b, Head = head, Seed = p.ProfileId != null ? Hash(p.ProfileId) : 5, Fit = fit, Look = LookNow() };
                foreach (var s in sk) st.Skins.Add(s);
                OldWounds(p, st);
                states.Add(st); Made++;
            }
            st.Look = Keep(LookNow(), st.Look);
            int merged = 0;
            int baked = 0; foreach (Skin sk0 in st.Skins) baked = Math.Max(baked, sk0.From);   // hits before this are baked into a skin: never changed
            foreach (var h in hits) { if (Merge(st.Hits, h, baked)) merged++; else st.Hits.Add(h); }   // 1.2.73
            if (merged > 0) Merged += merged;
            // a head takes at most this many (each one costs): the smallest old ones are forgotten first
            while (st.Hits.Count > 40) { int lo = 0; for (int i = 1; i < st.Hits.Count - hits.Count; i++) if (st.Hits[i].Bone < st.Hits[lo].Bone) lo = i; st.Hits.RemoveAt(lo); foreach (Skin s in st.Skins) { if (s.From > lo) s.From--; if (s.Applied > lo) s.Applied--; } }
            st.Dirty = true; st.At = Time.time;
            return true;
        }
        // 1.2.73 (user: a head shot 40 times took 1.2 s to rebuild, the work grows with every hit): a hit on the spot of an earlier one
        // becomes part of it (one bigger, deeper hit) instead of a hit of its own. Same breaks for the same shots; the head's hit list
        // stays short. Every machine merges the same hits in the same order (Fika). Blowouts, their markers and tunnels stay their own.
        internal static int Merged;
        static bool Plain(HeadShape.Hit h) => h.Exit >= 0f && h.Tunnel <= 0f && !h.Out;
        static bool Merge(List<HeadShape.Hit> list, HeadShape.Hit h, int from)
        {
            if (!Plain(h)) return false;
            int best = -1; float bd = 9f;
            for (int i = from; i < list.Count; i++)
            {
                var e = list[i]; if (!Plain(e) || e.Bone < 0.004f) continue;   // the small painted old wounds stay as they are
                float m = Mathf.Clamp(0.6f * Mathf.Max(e.Bone, h.Bone), 0.01f, 0.035f);
                float d = (e.P - h.P).magnitude;
                if (d < m && d < bd && Vector3.Dot(e.D.normalized, h.D.normalized) > 0.5f) { bd = d; best = i; }
            }
            if (best < 0) return false;
            var o = list[best]; var n = o;
            float Grow(float a, float b, float k, float max) => Mathf.Min(max, Mathf.Max(a, b) + k * Mathf.Min(a, b));
            n.P = Vector3.Lerp(o.P, h.P, 0.3f);
            n.D = (o.D.normalized + h.D.normalized).normalized;
            n.Bone = Grow(o.Bone, h.Bone, 0.15f, 0.085f);   // hits on one spot overlap: together they break only a little more than the biggest (preview: m_*.png)
            n.Hole = Grow(o.Hole, h.Hole, 0.25f, 0.03f);
            n.R = Mathf.Min(0.13f, Mathf.Max(o.R, h.R) * 1.05f);
            n.Depth = Grow(o.Depth, h.Depth, 0.2f, 0.045f);
            n.Sag = Mathf.Max(o.Sag, h.Sag);
            n.Crater = Grow(o.Crater, h.Crater, 0.2f, 0.06f);
            n.Blood = Mathf.Max(o.Blood, h.Blood);
            n.Exit = Mathf.Max(o.Exit, h.Exit);
            list[best] = n;
            return true;
        }
        // the plate size of a head stays as its first hit made it (the cells would jump)
        static HeadShape.Look Keep(HeadShape.Look n, HeadShape.Look first) { n.Plate = first.Plate; return n; }
        static int Hash(string s) { unchecked { int h = 17; foreach (char c in s) h = h * 31 + c; return h & 0x7fffffff; } }

        // wounds painted on the face while he lived: small holes of their own now
        static void OldWounds(Player p, State st)
        {
            var body = Atsuko.BloodFlow.Bodies.Get(p); if (body == null) return;
            foreach (var f in body.F)
            {
                if (f.Kind != 4 || f.Bone == null || st.Hits.Count >= 12) continue;
                var h = HeadShape.Round(PointIn(st.Head, f.Pos), DirIn(st.Head, -f.Nrm), 0.6f, 1f); h.Bone = 0.002f; st.Hits.Add(h);
            }
        }
        static void ClearPaint(Player p)
        {
            var body = Atsuko.BloodFlow.Bodies.Get(p); if (body == null) return;
            for (int i = body.F.Count - 1; i >= 0; i--) if (body.F[i].Kind == 4) { Atsuko.BloodFlow.Flesh.Free(body.F[i]); body.F.RemoveAt(i); }
        }

        internal static void Drop(GoreBody b)
        {
            foreach (var s in states) if (s.B == b) { s.Dead = true; if (s.Go != null) UnityEngine.Object.Destroy(s.Go); s.Go = null; }
        }

        static void Start(State st, bool later)
        {
            var j = new Job { Later = later, Hits = st.Hits.Count, Skins = new List<object>() };
            var raw = st.Hits.ToArray(); var per = new List<(Skin s, HeadShape.Hit[] raw)>();
            foreach (Skin s in st.Skins)
            {
                if (s.R == null || s.Later != later) continue;
                var m = Cutter.OwnHead(st.B, s.R); if (m == null) continue;
                // something else cut this skin since (a clean hole, a neck cut): that is its new start, only newer hits go on it
                if (s.Base == null || m != s.M || m.vertexCount != s.WroteV || Indices(m) != s.WroteI)
                {
                    int bone = HeadBone(s.R, st.Head); if (bone < 0) continue;
                    bool again = s.Base != null; s.Base = GoreMesh.Capture(m, toHead * m.bindposes[bone]); s.M = m; s.WroteV = m.vertexCount; s.WroteI = Indices(m);
                    if (again) s.From = s.Applied;
                }
                s.Out = null; j.Skins.Add(s); per.Add((s, s.From > 0 ? raw.Skip(s.From).ToArray() : raw));
            }
            st.Run = j; var fit = st.Fit.Fit; var look = st.Look; int seed = st.Seed;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                var w = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    var seeds = HeadShape.Seeds(fit, look.Plate, seed);
                    var all = HeadShape.Break(seeds, HeadShape.Expand(fit, raw), look); j.D = all;
                    HeadShape.Damage For(HeadShape.Hit[] r) => r.Length == raw.Length ? all : HeadShape.Break(seeds, HeadShape.Expand(fit, r), look);
                    foreach (var (s, r) in per) if (!s.Main) s.Out = HeadShape.Skin(s.Base, For(r), s.Hair, null);
                    if (!later)
                    {
                        var (ms, mr) = per.FirstOrDefault(x => x.s.Main);
                        if (ms == null || mr.Length == raw.Length) { HeadShape.All(fit, all, ms?.Base, out HeadShape.SkinOut so, out j.Inner); if (ms != null) ms.Out = so; }
                        else { HeadShape.All(fit, all, null, out HeadShape.SkinOut none, out j.Inner); ms.Out = HeadShape.Skin(ms.Base, For(mr), false, j.Inner); }
                        j.Prof = HeadShape.Prof;
                    }
                }
                catch (Exception e) { j.Error = e; }
                j.Ms = w.Elapsed.TotalMilliseconds; j.Done = true;
            });
        }

        static void Finish(State st)
        {
            var j = st.Run; st.Run = null;
            if (j.Error != null) { Plugin.Log.LogError("[Gore] dynamic head: " + j.Error); st.Dirty = false; return; }
            if (st.Head == null || Cutter.AlreadyOff(st.B, st.Head)) { st.Dead = true; return; }
            var w = System.Diagnostics.Stopwatch.StartNew(); int cut = 0, n = 0;
            foreach (Skin s in j.Skins)
            {
                if (s.R == null || s.M == null || s.Out == null) continue;
                // cut by something else while the worker ran: done again from the new mesh
                if (s.M.vertexCount != s.WroteV || Indices(s.M) != s.WroteI || ThreadCuts.Busy(s.R)) { st.Dirty = true; continue; }
                GoreMesh.Write(s.M, s.Out); s.WroteV = s.M.vertexCount; s.WroteI = Indices(s.M); cut += s.Out.Cut; s.Out = null; s.Applied = j.Hits; n++; Writes++;
                Cutter.Rebind(s.R, s.M, true);   // 1.2.91.35: the object off and on (heads stopped drawing)
            }
            if (!j.Later && j.Inner != null)
            {
                if (st.Go == null)
                {
                    st.Go = new GameObject("Gore dynamic head"); st.Go.transform.SetParent(st.Head, false);
                    st.Go.transform.localPosition = fromHead.GetColumn(3); st.Go.transform.localRotation = turn; st.Go.layer = st.Head.gameObject.layer;
                    st.Mesh = new Mesh { name = "Gore dynamic head" }; st.Mesh.MarkDynamic();
                    st.Go.AddComponent<MeshFilter>().sharedMesh = st.Mesh; st.Go.AddComponent<OwnMesh>().M = st.Mesh;
                    var r = st.Go.AddComponent<MeshRenderer>(); r.sharedMaterials = Mats(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; ShadowSwitch.Add(r);
                    st.B.Made.Add(st.Go);
                }
                j.Inner.Fill(st.Mesh);
                // 1.2.60: blowout parts that tore off fly away (the head lost them in this job)
                if (j.D?.Torn != null && j.D.Torn.Count > st.Thrown)
                {
                    for (int k = st.Thrown; k < j.D.Torn.Count; k++)
                    {
                        var pc = j.D.Torn[k];
                        var at = st.Head.TransformPoint(fromHead.MultiplyPoint3x4(pc.Centre)); var away = st.Head.TransformDirection(fromHead.MultiplyVector(pc.Away)).normalized; var shot = st.Head.TransformDirection(fromHead.MultiplyVector(j.D.BA)).normalized;
                        Head.TornPiece(at, (away * 0.6f + shot * 0.6f + Vector3.up * 0.25f).normalized * UnityEngine.Random.Range(2.5f, 5f), pc.Plates.Count);
                    }
                    st.Thrown = j.D.Torn.Count;
                }
                ClearPaint(st.B.P);
                st.Later = true;
            }
            if (logs++ < 60) Plugin.Detail($"[Gore] dynamic head on {st.B.P?.Profile?.Nickname}{(j.Later ? " (lower detail)" : "")}: {j.Hits} hits ({Merged} merged into earlier ones so far), {j.D?.GoneCount} of {j.D?.Seeds.Length} plates gone, {n} skins, worker {j.Ms:0} ms ({j.Prof}), main thread {w.Elapsed.TotalMilliseconds:0.0} ms");
        }

        static float nextPrep;
        internal static void Tick()
        {
            int did = 0;
            for (int i = states.Count - 1; i >= 0; i--)
            {
                var st = states[i];
                if (st.Dead || st.B.P == null || st.Head == null) { states.RemoveAt(i); continue; }
                if (Cutter.AlreadyOff(st.B, st.Head)) { st.Dead = true; states.RemoveAt(i); continue; }   // the head came off: its inside went along with the piece (Sever), or away with it
                if (st.Run != null) { if (!st.Run.Done || did > 0) continue; did++; Finish(st); continue; }
                if (!st.Fit.Done) continue;
                if (st.Fit.Error != null) { Plugin.Log.LogError("[Gore] dynamic head fit: " + st.Fit.Error); st.Dead = true; continue; }
                if (st.Dirty) { st.Dirty = false; Start(st, false); }
                else if (st.Later && Time.time - st.At > 0.4f) { st.Later = false; Start(st, true); }   // the lower detail levels once the shooting on it stops
            }
            if (On && Time.time >= nextPrep) { nextPrep = Time.time + 0.5f; Ahead(); }
        }

        // one near bot's head fitted ahead per half second, so the first hit does not wait for it
        static readonly HashSet<int> looked = new HashSet<int>();
        static void Ahead()
        {
            var gw = Comfort.Common.Singleton<GameWorld>.Instance; var eye = Cutter.Eye();
            if (gw == null || eye == null || gw.AllAlivePlayersList == null) return;
            int tried = 0;
            foreach (var p in gw.AllAlivePlayersList)
            {
                if (p == null || p.IsYourPlayer || looked.Contains(p.GetInstanceID()) || (((Component)p).transform.position - eye.position).sqrMagnitude > 70f * 70f) continue;
                var head = p.PlayerBones?.Head?.Original; if (head == null) continue;
                if (++tried > 3) return;
                var main = Find(p, head).FirstOrDefault(x => x.Main); if (main == null) continue;   // not drawn yet: again later
                looked.Add(p.GetInstanceID()); if (looked.Count > 2000) looked.Clear();
                FitOf(main.R.sharedMesh, main.R.sharedMesh, HeadBone(main.R, head)); return;
            }
        }
    }

    internal static partial class Cutter
    {
        internal static List<SkinnedMeshRenderer> HeadSkins(Player p) => Skins(p, false);
        internal static bool LowerLod(Renderer r) => LaterLod(r);
        internal static Mesh OwnHead(GoreBody b, SkinnedMeshRenderer s) => Own(b, s);
        // the game's mesh of a skin (our copies are made per body)
        internal static Mesh GameMesh(GoreBody b, SkinnedMeshRenderer s) => b.Prepared.TryGetValue(s, out var m) && m != null ? m : s.sharedMesh;
    }
}
