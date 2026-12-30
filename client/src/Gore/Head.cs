using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static partial class Head
    {
        internal static bool Known => Rig.Known;
        static void Axes(Transform head, out Vector3 fwd, out Vector3 up) => Rig.Axes(head, "Head", out fwd, out up);

        internal sealed class Open
        {
            public Transform Root;
            public readonly List<Transform> Pieces = new List<Transform>();
            public int Holes;
            public readonly List<Renderer> Lining = new List<Renderer>(), Brain = new List<Renderer>();
            public readonly List<Opening> Openings = new List<Opening>();
            public int Entries;
            public Transform Core;
            public Material KeepMat;
            public readonly List<Piece> Solid = new List<Piece>();
            public int Total;
            public float MinY, MaxY;
            public float TopDamage;
            public readonly List<Vector4> Skin = new List<Vector4>();
            public bool Popped;
        }

        internal sealed class Piece
        {
            public Transform T; public Renderer R; public Vector3 Mid; public float Size; public bool Brain, Bone; public int Index;
        }

        internal sealed class Opening
        {
            public Vector3 Local;
            public float R;
            public float Crater;
            public GameObject Lip;
            public float Keep;
            public Opening Parent;
            public int LobeCount;
        }

        static int MainCount(Open o) { int n = 0; foreach (var h in o.Openings) if (h.Parent == null) n++; return n; }

        internal static bool NearOpening(GoreBody b, Vector3 at, float share)
        {
            var o = b.Head;
            if (o == null || o.Root == null) return false;
            foreach (var h in o.Openings) if ((Fast.TPoint(o.Root, h.Local) - at).sqrMagnitude < h.R * share * h.R * share) return true;
            return false;
        }

        static readonly List<(Vector3 c, float r)> spheres = new List<(Vector3, float)>();

        static void ApplyCuts(Open o)
        {
            spheres.Clear();
            foreach (var h in o.Openings) spheres.Add((Fast.TPoint(o.Root, h.Local), Mathf.Max(h.Crater, h.R * 1.05f)));
            Clip.Apply(o.Lining, spheres);
            for (int i = 0; i < spheres.Count; i++) spheres[i] = (spheres[i].c, spheres[i].r * 0.7f);
            Clip.Apply(o.Brain, spheres);
        }

        static Transform NewRoot(Transform head)
        {
            Axes(head, out var fwd, out var up);
            var root = new GameObject("Gore skull").transform;
            root.SetParent(head, false);
            float s = Plugin.SkullScale.Value;
            root.position = head.position + up * Plugin.SkullUp.Value + fwd * Plugin.SkullForward.Value;
            root.rotation = Quaternion.LookRotation(fwd, up);
            root.localScale = Vector3.one * s / Mathf.Max(1e-4f, head.lossyScale.x);
            return root;
        }

        static void SolidHit(Player p, GoreBody b, Transform head, Vector3 at, Vector3 dir, float power, bool entry)
        {
            var o = b.Head;
            if (o == null)
            {
                o = b.Head = new Open();
                o.Root = NewRoot(head);
                var core = UnityEngine.Object.Instantiate(Gibs.HeadCore, o.Root, false);
                core.transform.localPosition = Vector3.zero; core.transform.localRotation = Quaternion.identity; core.transform.localScale = Vector3.one;
                o.Core = core.transform;
                o.KeepMat = Gibs.HeadMat(false);
                foreach (Transform t in Atsuko.BloodFlow.Spt5.Kids(core.transform))
                {
                    var r = t.GetComponent<Renderer>();
                    var mf = t.GetComponent<MeshFilter>();
                    if (r == null || mf == null || mf.sharedMesh == null) continue;
                    var mb = mf.sharedMesh.bounds;
                    r.sharedMaterial = o.KeepMat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.enabled = false;
                    string n = t.name;
                    int us = n.LastIndexOf('_');
                    string flags = us >= 0 ? n.Substring(us + 1) : "";
                    o.Solid.Add(new Piece { Index = t.GetSiblingIndex(), T = t, R = r, Mid = o.Root.InverseTransformPoint(Fast.TPoint(t, mb.center)), Size = Vector3.Scale(mb.extents, t.lossyScale).magnitude / Mathf.Max(1e-5f, o.Root.lossyScale.x), Brain = flags.Contains("B"), Bone = flags.Contains("S") });
                }
                b.Made.Add(o.Root.gameObject);
                o.Total = o.Solid.Count;
                o.MinY = float.MaxValue; o.MaxY = float.MinValue;
                foreach (var pc in o.Solid) { o.MinY = Mathf.Min(o.MinY, pc.Mid.y); o.MaxY = Mathf.Max(o.MaxY, pc.Mid.y); }
            }
            float rs = Mathf.Max(1e-5f, o.Root.lossyScale.x);
            Vector3 centre = o.Root.position;
            Vector3 outN = (at - centre).normalized;
            Vector3 inward = Vector3.Dot(dir, outN) > 0f ? -dir.normalized : dir.normalized;
            float r0 = Mathf.Clamp(Plugin.HeadHole.Value * (0.45f + 0.2f * power), 0.022f, 0.06f) * (entry ? 0.7f : 1f);

            Opening op = null; float best = float.MaxValue;
            foreach (var h in o.Openings)
            {
                float d = Vector3.Distance(Fast.TPoint(o.Root, h.Local), at);
                if (d < best) { best = d; op = h; }
            }
            bool grow = op != null && (best < op.R * 1.6f + 0.01f || o.Openings.Count >= 4);
            if (grow && Plugin.WoundLobes.Value && best < op.R * 1.6f + 0.01f && best > Plugin.LobeEdge.Value * op.R)
            {
                if (op.LobeCount < Plugin.LobeMax.Value) op.LobeCount++;
                else if (o.Openings.Count < 4 && best > op.R) grow = false;
            }
            o.Holes++;
            Vector3 skin = Cutter.Hole(p, at, outN, head, grow ? r0 * 0.8f : r0, false, 0.014f, 0.1f, true, false);
            AddSkin(o, skin, grow ? r0 * 0.8f : r0);
            if (grow) op.Keep = Mathf.Min(Mathf.Max(op.Keep, Vector3.Distance(Fast.TPoint(o.Root, op.Local), skin) + r0 + 0.05f), 0.2f);
            else { op = new Opening { Local = o.Root.InverseTransformPoint(skin), R = r0, Keep = r0 + 0.06f }; o.Openings.Add(op); }

            var line = new List<(float t, Piece pc)>();
            Vector3 a0 = skin - inward * 0.01f;
            foreach (var pc in o.Solid)
            {
                Vector3 m = Fast.TPoint(o.Root, pc.Mid);
                float t = Vector3.Dot(m - a0, inward);
                if (t < -0.02f || t > Plugin.HeadDepth.Value) continue;
                if ((pc.Mid - o.Root.InverseTransformPoint(centre)).magnitude * rs < 0.05f) continue;
                float off = (m - (a0 + inward * t)).magnitude;
                if (off < pc.Size * rs * 0.55f + r0 * 0.3f) line.Add((t, pc));
            }
            line.Sort((x, y) => x.t.CompareTo(y.t));
            int most = entry ? 1 : grow ? UnityEngine.Random.Range(1, 3) : (power > 1.3f ? 3 : 2);
            int left = Mathf.Max(0, Mathf.RoundToInt(o.Total * Plugin.HeadKeep.Value) - (o.Total - o.Solid.Count));
            most = Mathf.Min(most, left);
            int gone = 0, brains = 0, bones = 0;
            for (int i = 0; i < line.Count && gone < most; i++)
            {
                var pc = line[i].pc;
                o.Solid.Remove(pc);
                if (pc.T == null) continue;
                Vector3 m = Fast.TPoint(o.Root, pc.Mid);
                KnockOut(pc, (-inward * 0.5f + dir.normalized * 0.5f + outN * 0.4f).normalized * UnityEngine.Random.Range(1.5f, 3.5f) * power + UnityEngine.Random.insideUnitSphere * 0.8f);
                if (pc.Brain) brains++;
                if (pc.Bone) bones++;
                gone++;
                op.Keep = Mathf.Min(Mathf.Max(op.Keep, Vector3.Distance(Fast.TPoint(o.Root, op.Local), m) + pc.Size * rs + 0.05f), 0.2f);
            }
            Vector3 atL = o.Root.InverseTransformPoint(at);
            bool popped = false;
            if (atL.y > Mathf.Lerp(o.MinY, o.MaxY, 0.55f))
            {
                o.TopDamage += power * (entry ? 0.6f : 1f);
                if (Plugin.HeadPop.Value && !o.Popped && o.TopDamage >= Plugin.HeadPopDamage.Value) { Pop(p, b, o, head, dir, outN, power); popped = true; }
            }
            int loose = DropLoose(o, dir, power);
            ApplyKeep(o);

            Vector3 from = skin + outN * 0.01f;
            Vector3 fly = (dir.normalized * 0.6f + outN * 0.4f).normalized;
            for (int i = 0; i < bones; i++)
                Gibs.Spawn(Gibs.Kind.Bone, from + UnityEngine.Random.insideUnitSphere * 0.015f, fly * UnityEngine.Random.Range(1.5f, 3.5f) * power + UnityEngine.Random.insideUnitSphere, UnityEngine.Random.Range(0.08f, 0.16f));
            int bc = brains > 0 ? brains + UnityEngine.Random.Range(0, 2) : 0;
            for (int i = 0; i < bc; i++)
                Gibs.Spawn(Gibs.Kind.Brain, from + UnityEngine.Random.insideUnitSphere * 0.015f, fly * UnityEngine.Random.Range(1.5f, 4f) * power + UnityEngine.Random.insideUnitSphere * 1.2f, UnityEngine.Random.Range(0.35f, 0.6f));
            if (gone == 0 && left == 0 && UnityEngine.Random.value < 0.6f)
                Gibs.Spawn(UnityEngine.Random.value < 0.5f ? Gibs.Kind.Brain : Gibs.Kind.Bone, from + UnityEngine.Random.insideUnitSphere * 0.01f, fly * UnityEngine.Random.Range(1.5f, 3.5f) * power + UnityEngine.Random.insideUnitSphere, UnityEngine.Random.Range(0.12f, 0.3f));
            if (UnityEngine.Random.value < 0.5f)
                Gibs.Spawn(Gibs.Kind.Meat, from, fly * UnityEngine.Random.Range(1.5f, 3f) * power + UnityEngine.Random.insideUnitSphere, UnityEngine.Random.Range(0.25f, 0.45f));
            Plugin.Detail($"[Gore] solid head {(entry ? "entry " : "")}{(grow ? "chipped" : "opened")} on {p.Profile?.Nickname}: pieces out {gone} of {line.Count} on the line ({o.Solid.Count} left of {o.Total}, may still lose {Mathf.Max(0, left - gone)}, loose fell {loose}, top damage {o.TopDamage:0.0}{(popped ? " POPPED" : "")}, brain {brains}, bone {bones}), openings {o.Openings.Count}, keep {op.Keep:0.000} m, axes {(Known ? "learned" : "guessed")}");
        }

        static void KnockOut(Piece pc, Vector3 v)
        {
            if (pc.T == null || pc.R == null) return;
            pc.R.sharedMaterial = Gibs.HeadMat(true);
            pc.R.enabled = true;
            pc.R.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            Gibs.Throw(pc.T, v, 0.08f);
            pc.T.localScale *= 0.85f;
        }

        static List<int>[] adj;
        internal static void WarmNeighbours() { try { Neighbours(); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] head piece warm-up: " + e.Message); } }
        static void Neighbours()
        {
            if (adj != null || Gibs.HeadCore == null) return;
            var root = Gibs.HeadCore.transform;
            int n = root.childCount;
            var adjL = new List<int>[n];
            for (int i = 0; i < n; i++) adjL[i] = new List<int>();
            var cells = new Dictionary<long, List<int>>();
            for (int i = 0; i < n; i++)
            {
                var t = root.GetChild(i);
                var mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var m = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
                var seen = new HashSet<long>();
                foreach (var v0 in mf.sharedMesh.VertRead())
                {
                    Vector3 v = m.MultiplyPoint3x4(v0);
                    long k = ((long)Mathf.RoundToInt(v.x / 0.0015f) & 0x1FFFFF) | (((long)Mathf.RoundToInt(v.y / 0.0015f) & 0x1FFFFF) << 21) | (((long)Mathf.RoundToInt(v.z / 0.0015f) & 0x1FFFFF) << 42);
                    if (!seen.Add(k)) continue;
                    if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<int>();
                    l.Add(i);
                }
            }
            var count = new Dictionary<long, int>();
            foreach (var l in cells.Values)
                for (int a = 0; a < l.Count; a++)
                    for (int c = a + 1; c < l.Count; c++)
                    {
                        long key = Mathf.Min(l[a], l[c]) * 100000L + Mathf.Max(l[a], l[c]);
                        count.TryGetValue(key, out int k); count[key] = k + 1;
                    }
            int pairs = 0;
            foreach (var kv in count)
            {
                if (kv.Value < 4) continue;
                int a = (int)(kv.Key / 100000L), c = (int)(kv.Key % 100000L);
                adjL[a].Add(c); adjL[c].Add(a); pairs++;
            }
            Plugin.Detail($"[Gore] solid head: {pairs} touching piece pairs among {n}");
            adj = pairs == 0 ? new List<int>[0] : adjL;
        }

        static readonly Queue<Piece> bfs = new Queue<Piece>();
        static int DropLoose(Open o, Vector3 dir, float power)
        {
            Neighbours();
            if (adj == null || adj.Length == 0 || o.Solid.Count == 0) return 0;
            var byIndex = new Dictionary<int, Piece>();
            foreach (var pc in o.Solid) if (pc.Index >= 0 && pc.Index < adj.Length) byIndex[pc.Index] = pc;
            var reached = new HashSet<int>();
            float anchorY = Mathf.Lerp(o.MinY, o.MaxY, 0.3f);
            bfs.Clear();
            foreach (var pc in byIndex.Values) if (pc.Mid.y <= anchorY && reached.Add(pc.Index)) bfs.Enqueue(pc);
            if (bfs.Count == 0) return 0;
            while (bfs.Count > 0)
            {
                var pc = bfs.Dequeue();
                foreach (int j in adj[pc.Index]) if (byIndex.TryGetValue(j, out var nb) && reached.Add(j)) bfs.Enqueue(nb);
            }
            int fell = 0;
            Vector3 centre = o.Root.position;
            for (int i = o.Solid.Count - 1; i >= 0; i--)
            {
                var pc = o.Solid[i];
                if (reached.Contains(pc.Index)) continue;
                o.Solid.RemoveAt(i);
                Vector3 m = Fast.TPoint(o.Root, pc.Mid);
                KnockOut(pc, (m - centre).normalized * UnityEngine.Random.Range(0.5f, 1.5f) + dir.normalized * UnityEngine.Random.Range(0.3f, 1.2f) * power + UnityEngine.Random.insideUnitSphere * 0.4f);
                fell++;
            }
            return fell;
        }

        static void Pop(Player p, GoreBody b, Open o, Transform head, Vector3 dir, Vector3 outN, float power)
        {
            o.Popped = true;
            float rs = Mathf.Max(1e-5f, o.Root.lossyScale.x);
            Vector3 hitL = o.Root.InverseTransformDirection(outN);
            Vector3 nL = (Vector3.up + new Vector3(hitL.x, 0f, hitL.z) * 0.35f).normalized;
            Vector3 mid = Vector3.zero; foreach (var pc in o.Solid) mid += pc.Mid; if (o.Solid.Count > 0) mid /= o.Solid.Count;
            Vector3 cL = new Vector3(mid.x, Mathf.Lerp(o.MinY, o.MaxY, 0.52f), mid.z);
            Vector3 centre = o.Root.position;
            Vector3 upW = Fast.TDir(o.Root, nL).normalized;
            int flew = 0;
            for (int i = o.Solid.Count - 1; i >= 0; i--)
            {
                var pc = o.Solid[i];
                if (Vector3.Dot(pc.Mid - cL, nL) <= 0f) continue;
                o.Solid.RemoveAt(i);
                Vector3 m = Fast.TPoint(o.Root, pc.Mid);
                Vector3 v = ((m - centre).normalized * 0.6f + upW * 0.5f + dir.normalized * 0.5f).normalized * UnityEngine.Random.Range(2f, 5f) * Mathf.Clamp(power, 0.8f, 1.6f) + UnityEngine.Random.insideUnitSphere * 1.2f;
                KnockOut(pc, v);
                flew++;
            }
            float above = (o.MaxY - cL.y) * rs + 0.03f;
            Vector3 crown = Fast.TPoint(o.Root, cL) + upW * above;
            Vector3 cut = Cutter.Hole(p, crown, upW, head, Mathf.Clamp(above * 1.15f, 0.08f, 0.13f), false, 0.014f, 0.1f, true, false);
            AddSkin(o, cut, Mathf.Clamp(above * 1.15f, 0.08f, 0.13f));
            Vector3 fwdL = Vector3.ProjectOnPlane(Vector3.forward, nL).normalized;
            for (int k = 0; k < 2; k++)
            {
                Vector3 c = cL + (nL * 0.1f + fwdL * (k == 0 ? 0.05f : -0.05f)) / rs;
                o.Openings.Insert(0, new Opening { Local = c, R = 0f, Keep = 0.15f });
            }
            Vector3 from = Fast.TPoint(o.Root, cL) + upW * 0.03f;
            int brains = UnityEngine.Random.Range(7, 12), bones = UnityEngine.Random.Range(5, 9), meat = UnityEngine.Random.Range(2, 4);
            for (int i = 0; i < brains + bones + meat; i++)
            {
                var kind = i < brains ? Gibs.Kind.Brain : i < brains + bones ? Gibs.Kind.Bone : Gibs.Kind.Meat;
                Vector3 v = (upW * 0.7f + dir.normalized * 0.5f + UnityEngine.Random.insideUnitSphere * 0.7f).normalized * UnityEngine.Random.Range(2f, 5.5f) * Mathf.Clamp(power, 0.8f, 1.6f);
                float sc = kind == Gibs.Kind.Brain ? UnityEngine.Random.Range(0.4f, 0.75f) : kind == Gibs.Kind.Bone ? UnityEngine.Random.Range(0.1f, 0.2f) : UnityEngine.Random.Range(0.3f, 0.5f);
                Gibs.Spawn(kind, from + UnityEngine.Random.insideUnitSphere * 0.04f, v, sc);
            }
            Blood.Burst(from, (upW + dir.normalized).normalized, 1f, 1.5f, ((Component)p).transform, true);
            Blood.Burst(from, (upW * 0.5f + dir.normalized).normalized, 1f, 1.2f, ((Component)p).transform, true);
            Blood.Burst(from, upW, 0.8f, 1.2f, ((Component)p).transform, true);
            Plugin.Detail($"[Gore] solid head POPPED on {p.Profile?.Nickname}: {flew} pieces off the top, {o.Solid.Count} left, gibs {brains + bones + meat}");
        }

        static readonly Vector4[] keeps = new Vector4[4];
        static readonly Vector4[] skins = new Vector4[8];

        static void AddSkin(Open o, Vector3 w, float r)
        {
            Vector3 l = o.Root.InverseTransformPoint(w);
            float rs = Mathf.Max(1e-5f, o.Root.lossyScale.x);
            int near = -1; float nd = float.MaxValue;
            for (int i = 0; i < o.Skin.Count; i++)
            {
                float d = ((Vector3)o.Skin[i] - l).magnitude * rs;
                float gap = d - o.Skin[i].w - r;
                if (gap < nd) { nd = gap; near = i; }
            }
            bool merge = Plugin.WoundLobes.Value
                ? near >= 0 && (o.Skin.Count >= 8 || ((Vector3)o.Skin[near] - l).magnitude * rs + r <= o.Skin[near].w * 1.15f)
                : near >= 0 && (nd < -0.5f * r || o.Skin.Count >= 8);
            if (merge)
            {
                var h = o.Skin[near];
                float d = ((Vector3)h - l).magnitude * rs;
                if (d + r <= h.w) return;
                if (d + h.w <= r) { o.Skin[near] = new Vector4(l.x, l.y, l.z, r); return; }
                float nr = Mathf.Min((d + r + h.w) * 0.5f, 0.15f);
                Vector3 c = (Vector3)h + ((l - (Vector3)h).normalized * (nr - h.w) / rs);
                o.Skin[near] = new Vector4(c.x, c.y, c.z, nr);
                return;
            }
            o.Skin.Add(new Vector4(l.x, l.y, l.z, r));
        }

        static void ApplyKeep(Open o)
        {
            if (o.Core == null || o.KeepMat == null) return;
            float cs = Mathf.Max(1e-5f, o.Core.lossyScale.x), rs = Mathf.Max(1e-5f, o.Root.lossyScale.x);
            int n = 0;
            foreach (var h in o.Openings)
            {
                if (n >= 4) break;
                Vector3 w = Fast.TPoint(o.Root, h.Local);
                Vector3 c = Gibs.HeadToCore.MultiplyPoint3x4(o.Core.InverseTransformPoint(w));
                keeps[n++] = new Vector4(c.x, c.y, c.z, h.Keep / cs);
            }
            for (int i = n; i < 4; i++) keeps[i] = Vector4.zero;
            o.KeepMat.SetVectorArray("_Keep", keeps);
            o.KeepMat.SetFloat("_KeepCount", n);
            int m = 0;
            foreach (var h in o.Skin)
            {
                if (m >= 8) break;
                Vector3 c = Gibs.HeadToCore.MultiplyPoint3x4(o.Core.InverseTransformPoint(Fast.TPoint(o.Root, (Vector3)h)));
                skins[m++] = new Vector4(c.x, c.y, c.z, (h.w * 1.1f + 0.006f) / cs);
            }
            for (int i = m; i < 8; i++) skins[i] = Vector4.zero;
            o.KeepMat.SetVectorArray("_SkinCut", skins);
            o.KeepMat.SetFloat("_SkinCount", m);
            o.KeepMat.SetFloat("_Shell", Plugin.HeadShell.Value / cs);
            foreach (var pc in o.Solid)
            {
                if (pc.R == null) continue;
                bool near = false;
                foreach (var h in o.Openings)
                    if ((pc.Mid - h.Local).magnitude * rs < h.Keep + pc.Size * rs) { near = true; break; }
                pc.R.enabled = near;
            }
        }

        internal static bool Solid(GoreBody b) => Plugin.SolidHead.Value && Gibs.HeadReady && (b.Head == null || b.Head.Core != null);

        internal static void OpenAt(Player p, GoreBody b, Transform head, Vector3 at, Vector3 dir, float power, bool entry = false)
        {
            if (head == null) return;
            if (Plugin.SolidHead.Value && Gibs.HeadReady && (b.Head == null || b.Head.Core != null)) { SolidHit(p, b, head, at, dir, power, entry); return; }
            if (!Gibs.Ready) { Plugin.Log.LogWarning("[Gore] head: no skull model"); return; }
            Axes(head, out var fwd, out var up);
            var o = b.Head;
            if (o == null)
            {
                o = b.Head = new Open();
                var root = new GameObject("Gore skull").transform;
                root.SetParent(head, false);
                float s = Plugin.SkullScale.Value;
                root.position = head.position + up * Plugin.SkullUp.Value + fwd * Plugin.SkullForward.Value;
                root.rotation = Quaternion.LookRotation(fwd, up);
                root.localScale = Vector3.one * s / Mathf.Max(1e-4f, head.lossyScale.x);
                var skull = UnityEngine.Object.Instantiate(Gibs.Skull, root, false);
                skull.transform.localPosition = Vector3.zero; skull.transform.localRotation = Quaternion.identity;
                Gibs.Paint(skull, Gibs.Kind.Skull);
                foreach (Transform c in Atsuko.BloodFlow.Spt5.Kids(skull.transform))
                {
                    if (c.name.StartsWith("face")) { c.gameObject.SetActive(false); continue; }
                    o.Pieces.Add(c);
                }
                if (Gibs.Brain != null)
                {
                    var brain = UnityEngine.Object.Instantiate(Gibs.Brain, root, false);
                    brain.transform.localPosition = new Vector3(0f, 0.012f, 0.01f);
                    brain.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                    brain.transform.localScale = Vector3.one * 0.85f;
                    Gibs.Paint(brain, Gibs.Kind.Brain);
                    o.Brain.AddRange(brain.GetComponentsInChildren<Renderer>(true));
                }
                o.Root = root;
                var bb = new Bounds(); bool any = false;
                foreach (var rr in o.Brain)
                {
                    var mf = rr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var mb = mf.sharedMesh.bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                        var lc = root.InverseTransformPoint(Fast.TPoint(rr.transform, corner));
                        if (!any) { bb = new Bounds(lc, Vector3.zero); any = true; } else bb.Encapsulate(lc);
                    }
                }
                if (!any) bb = new Bounds(new Vector3(0f, 0.012f, 0.01f), new Vector3(0.13f, 0.1f, 0.16f));
                float rs = root.lossyScale.x;
                var lin = new GameObject("Gore head lining");
                lin.transform.SetParent(root, false);
                lin.transform.localPosition = bb.center;
                lin.transform.localRotation = Quaternion.identity;
                lin.transform.localScale = Vector3.one / Mathf.Max(1e-4f, rs);
                lin.AddComponent<MeshFilter>().sharedMesh = Clip.Egg(bb.extents.x * 1.1f * rs, bb.extents.y * 1.1f * rs, bb.extents.z * 1.1f * rs);
                var linR = lin.AddComponent<MeshRenderer>(); linR.sharedMaterial = Cutter.FleshMat(0, 0.05f);
                OwnedMesh.OwnRenderer(lin);
                o.Lining.Add(linR);
                b.Made.Add(root.gameObject);
            }

            float r0 = Mathf.Clamp(Plugin.HeadHole.Value * (0.55f + 0.25f * power), 0.03f, 0.08f);
            Opening op = null; float best = float.MaxValue;
            foreach (var h in o.Openings)
            {
                float d = Vector3.Distance(Fast.TPoint(o.Root, h.Local), at);
                if (d < best) { best = d; op = h; }
            }
            bool grow = op != null && (best < op.R * 1.8f || (Plugin.WoundLobes.Value ? MainCount(o) : o.Openings.Count) >= 3);
            bool lobe = false;
            if (grow && Plugin.WoundLobes.Value && best < op.R * 1.8f && best > Plugin.LobeEdge.Value * op.R && o.Openings.Count < Clip.Slots)
            {
                var root = op.Parent ?? op;
                if (root.LobeCount < Plugin.LobeMax.Value) { lobe = true; grow = false; }
                else if (MainCount(o) < 3 && best > op.R) grow = false;
            }
            o.Holes++;
            Vector3 mid;
            float r;
            int most = 99;
            if (lobe)
            {
                var root = op.Parent ?? op;
                r = Mathf.Max(0.02f, root.R * UnityEngine.Random.Range(0.6f, 0.8f));
                Vector3 oc = Fast.TPoint(o.Root, op.Local);
                Vector3 at2 = oc + (at - oc).normalized * Mathf.Min(best, op.R * 0.95f + r * 0.35f);
                Vector3 skin = Cutter.Hole(p, at2, (at2 - o.Root.position).normalized, head, r, true);
                var lb = new Opening { Local = o.Root.InverseTransformPoint(skin), R = r, Lip = Cutter.LastHole, Parent = root, Crater = r * 1.05f };
                o.Openings.Add(lb);
                root.LobeCount++;
                mid = skin;
                most = UnityEngine.Random.Range(1, 3);
            }
            else if (grow)
            {
                op.Crater = Mathf.Min(Mathf.Max(op.Crater, op.R * 1.05f) + 0.006f * Mathf.Clamp(power, 0.6f, 1.5f), op.R * 1.5f);
                r = op.R * 1.3f;
                mid = at;
                most = UnityEngine.Random.Range(1, 3);
            }
            else
            {
                r = r0;
                Vector3 skin = Cutter.Hole(p, at, (at - o.Root.position).normalized, head, r, true);
                op = new Opening { Local = o.Root.InverseTransformPoint(skin), R = r, Lip = Cutter.LastHole };
                o.Openings.Add(op);
                mid = skin;
            }
            ApplyCuts(o);

            int flew = 0;
            Vector3 centre = o.Root.position;
            o.Pieces.RemoveAll(t => t == null);
            var near = new List<(float d, Transform t)>();
            foreach (var t in o.Pieces)
            {
                var rr = t.GetComponent<Renderer>();
                Vector3 pc = rr != null ? rr.bounds.center : t.position;
                float d = Vector3.Distance(pc, mid);
                if (d <= r * 1.0f || (d < r * 1.4f && UnityEngine.Random.value < 0.25f)) near.Add((d, t));
            }
            near.Sort((x, y) => x.d.CompareTo(y.d));
            for (int i = 0; i < near.Count && flew < most; i++)
            {
                var t = near[i].t;
                var rr = t.GetComponent<Renderer>();
                Vector3 pc = rr != null ? rr.bounds.center : t.position;
                o.Pieces.Remove(t);
                Vector3 outw = (pc - centre).normalized;
                Gibs.Throw(t, dir.normalized * UnityEngine.Random.Range(1.5f, 4f) * power + outw * UnityEngine.Random.Range(1f, 3f) + Vector3.up * UnityEngine.Random.Range(0f, 1.5f));
                flew++;
            }
            Vector3 outDir = (at - centre).normalized;
            int chunks = Mathf.RoundToInt(UnityEngine.Random.Range(grow ? 1f : 2f, grow ? 2.5f : 4f) * Mathf.Clamp(power, 0.6f, 1.5f));
            for (int i = 0; i < chunks; i++)
            {
                Vector3 v = (dir.normalized * 0.6f + outDir * 0.4f).normalized * UnityEngine.Random.Range(1.5f, 4.5f) * power + UnityEngine.Random.insideUnitSphere * 1.2f;
                Gibs.Spawn(i % 3 == 2 ? Gibs.Kind.Meat : Gibs.Kind.Brain, at + outDir * 0.02f + UnityEngine.Random.insideUnitSphere * 0.02f, v, i % 3 == 2 ? UnityEngine.Random.Range(0.3f, 0.5f) : UnityEngine.Random.Range(0.45f, 0.75f));
            }
            Plugin.Detail($"[Gore] head {(lobe ? "opening reached (lobe)" : grow ? "opening grown" : "opened")} on {p.Profile?.Nickname}: r {r:0.000} ({o.Openings.Count} openings), skull pieces off {flew} ({o.Pieces.Count} left), chunks {chunks}, axes {(Known ? "learned" : "guessed")}");
        }
    }
}
