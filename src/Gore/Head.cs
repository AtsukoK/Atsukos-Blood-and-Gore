using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // An opened head: the skull model (16 vault pieces + the face) and the brain are placed inside the head, on its bone; the scalp is
    // torn open where the round came out (a hole in the head meshes with an open lip); the skull pieces at the opening fly off with
    // brain chunks and bits of meat; the rest of the skull and brain show through the opening.
    // The head bone's own axes (which way is the face, which way is up) are the same for every character (one rig): they are learned
    // once from a living bot standing up (its body faces where it walks, the world's up is the head's up).
    internal static partial class Head
    {
        internal static bool Known => Rig.Known;
        static void Axes(Transform head, out Vector3 fwd, out Vector3 up) => Rig.Axes(head, "Head", out fwd, out up);

        internal sealed class Open
        {
            public Transform Root;                    // the skull + brain, on the head bone
            public readonly List<Transform> Pieces = new List<Transform>();
            public int Holes;
            public readonly List<Renderer> Lining = new List<Renderer>(), Brain = new List<Renderer>();
            public readonly List<Opening> Openings = new List<Opening>();
            public int Entries;                       // small entry holes made on this head (a few at most)
            // the solid head
            public Transform Core;                    // the model's root (its space is what HeadMap maps)
            public Material KeepMat;
            public readonly List<Piece> Solid = new List<Piece>();
            public int Total;                         // pieces it started with
            public float MinY, MaxY;                  // the pieces' middles, lowest / highest (Root's space, y up)
            public float TopDamage;                   // hits on the top of the head so far (power summed)
            public readonly List<Vector4> Skin = new List<Vector4>();   // where the skin is cut open (Root's space xyz, radius m): the head's outer shell shows only there
            public bool Popped;                       // the top of the head is blown off
        }

        // one piece of the solid head, still on it: its middle + size in Root's space, what it holds
        internal sealed class Piece
        {
            public Transform T; public Renderer R; public Vector3 Mid; public float Size; public bool Brain, Bone; public int Index;
        }

        // one opening in the head; more hits near it make it bigger (chipping the head away) instead of opening a new one
        internal sealed class Opening
        {
            public Vector3 Local;                     // its middle on the skin, in Root's space
            public float R;                           // metres (the scalp opening; it stays this size)
            public float Crater;                      // how far the brain / lining are shot away round it (grows with more hits)
            public GameObject Lip;
            public float Keep;                        // the solid head: how far round it the head's pieces are drawn
            public Opening Parent;                    // 1.1.9: a lobe of this opening (a hit near its edge)
            public int LobeCount;                     // 1.1.9: lobes / reaches made from it
        }

        // 1.1.9: openings that are not lobes (the per-head limits count these)
        static int MainCount(Open o) { int n = 0; foreach (var h in o.Openings) if (h.Parent == null) n++; return n; }

        // is 'at' on / near an opening of this head (a small entry hole there would only clutter it)?
        internal static bool NearOpening(GoreBody b, Vector3 at, float share)
        {
            var o = b.Head;
            if (o == null || o.Root == null) return false;
            foreach (var h in o.Openings) if ((o.Root.TransformPoint(h.Local) - at).sqrMagnitude < h.R * share * h.R * share) return true;
            return false;
        }

        static readonly List<(Vector3 c, float r)> spheres = new List<(Vector3, float)>();

        // the lining and the brain are cut out at every opening (a crater), their back stays: the head is never see-through
        static void ApplyCuts(Open o)
        {
            spheres.Clear();
            foreach (var h in o.Openings) spheres.Add((o.Root.TransformPoint(h.Local), Mathf.Max(h.Crater, h.R * 1.05f)));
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

        // ---------------- the solid head ----------------
        // A head of flesh, skull and brain (one solid, broken into pieces, the layers drawn by GoreHead.shader) sits in the head, hidden
        // except within the keep balls round the openings. Every hit opens the skin there (no bowl: the pieces fill it) and knocks out
        // the pieces on the round's line nearest the surface: more hits in one place chip deeper, bit by bit.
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
                foreach (Transform t in core.transform)
                {
                    var r = t.GetComponent<Renderer>();
                    var mf = t.GetComponent<MeshFilter>();
                    if (r == null || mf == null || mf.sharedMesh == null) continue;
                    var mb = mf.sharedMesh.bounds;   // (a hidden renderer's bounds are not kept up to date)
                    r.sharedMaterial = o.KeepMat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.enabled = false;
                    string n = t.name;
                    int us = n.LastIndexOf('_');
                    string flags = us >= 0 ? n.Substring(us + 1) : "";
                    o.Solid.Add(new Piece { Index = t.GetSiblingIndex(), T = t, R = r, Mid = o.Root.InverseTransformPoint(t.TransformPoint(mb.center)), Size = Vector3.Scale(mb.extents, t.lossyScale).magnitude / Mathf.Max(1e-5f, o.Root.lossyScale.x), Brain = flags.Contains("B"), Bone = flags.Contains("S") });
                }
                b.Made.Add(o.Root.gameObject);
                o.Total = o.Solid.Count;
                o.MinY = float.MaxValue; o.MaxY = float.MinValue;
                foreach (var pc in o.Solid) { o.MinY = Mathf.Min(o.MinY, pc.Mid.y); o.MaxY = Mathf.Max(o.MaxY, pc.Mid.y); }
            }
            float rs = Mathf.Max(1e-5f, o.Root.lossyScale.x);
            Vector3 centre = o.Root.position;
            Vector3 outN = (at - centre).normalized;
            // into the head from 'at': back along the round where it came out, along it where it went in
            Vector3 inward = Vector3.Dot(dir, outN) > 0f ? -dir.normalized : dir.normalized;
            float r0 = Mathf.Clamp(Plugin.HeadHole.Value * (0.45f + 0.2f * power), 0.022f, 0.06f) * (entry ? 0.7f : 1f);

            Opening op = null; float best = float.MaxValue;
            foreach (var h in o.Openings)
            {
                float d = Vector3.Distance(o.Root.TransformPoint(h.Local), at);
                if (d < best) { best = d; op = h; }
            }
            bool grow = op != null && (best < op.R * 1.6f + 0.01f || o.Openings.Count >= 4);
            // 1.1.9: an off-centre hit reaches the opening toward it (its own skin cut there, kept as its own ball); once it has reached
            // "lobes per wound" times, a hit past its edge starts a new opening on that spot
            if (grow && Plugin.WoundLobes.Value && best < op.R * 1.6f + 0.01f && best > Plugin.LobeEdge.Value * op.R)
            {
                if (op.LobeCount < Plugin.LobeMax.Value) op.LobeCount++;
                else if (o.Openings.Count < 4 && best > op.R) grow = false;
            }
            o.Holes++;
            Vector3 skin = Cutter.Hole(p, at, outN, head, grow ? r0 * 0.8f : r0, false, 0.014f, 0.1f, true, false);
            AddSkin(o, skin, grow ? r0 * 0.8f : r0);
            if (grow) op.Keep = Mathf.Min(Mathf.Max(op.Keep, Vector3.Distance(o.Root.TransformPoint(op.Local), skin) + r0 + 0.05f), 0.2f);
            else { op = new Opening { Local = o.Root.InverseTransformPoint(skin), R = r0, Keep = r0 + 0.06f }; o.Openings.Add(op); }

            // the pieces on the line, nearest the surface first
            var line = new List<(float t, Piece pc)>();
            Vector3 a0 = skin - inward * 0.01f;
            foreach (var pc in o.Solid)
            {
                Vector3 m = o.Root.TransformPoint(pc.Mid);
                float t = Vector3.Dot(m - a0, inward);
                // never deeper than ~9 cm, and the middle of the head always stays (shots from all sides tunnelled right through: see-through)
                // (and never past the chip depth: 9 cm from every side hollowed the head out, 2026-12-04)
                if (t < -0.02f || t > Plugin.HeadDepth.Value) continue;
                if ((pc.Mid - o.Root.InverseTransformPoint(centre)).magnitude * rs < 0.05f) continue;
                float off = (m - (a0 + inward * t)).magnitude;
                if (off < pc.Size * rs * 0.55f + r0 * 0.3f) line.Add((t, pc));
            }
            line.Sort((x, y) => x.t.CompareTo(y.t));
            // an entry knocks one piece in (the front chips too, 2026-12-04: only exits used to), an exit more
            int most = entry ? 1 : grow ? UnityEngine.Random.Range(1, 3) : (power > 1.3f ? 3 : 2);
            // the head keeps most of its fill: once its share is out, hits only bleed and throw small bits (a head with 46 of 56
            // pieces gone was an empty shell, 2026-12-04)
            int left = Mathf.Max(0, Mathf.RoundToInt(o.Total * Plugin.HeadKeep.Value) - (o.Total - o.Solid.Count));
            most = Mathf.Min(most, left);
            int gone = 0, brains = 0, bones = 0;
            for (int i = 0; i < line.Count && gone < most; i++)
            {
                var pc = line[i].pc;
                o.Solid.Remove(pc);
                if (pc.T == null) continue;
                Vector3 m = o.Root.TransformPoint(pc.Mid);
                KnockOut(pc, (-inward * 0.5f + dir.normalized * 0.5f + outN * 0.4f).normalized * UnityEngine.Random.Range(1.5f, 3.5f) * power + UnityEngine.Random.insideUnitSphere * 0.8f);
                if (pc.Brain) brains++;
                if (pc.Bone) bones++;
                gone++;
                // the keep ball reaches past what was knocked out (so the pieces behind it are drawn)
                op.Keep = Mathf.Min(Mathf.Max(op.Keep, Vector3.Distance(o.Root.TransformPoint(op.Local), m) + pc.Size * rs + 0.05f), 0.2f);
            }
            // many hits on the top of the head blow its top half off (2026-12-05)
            Vector3 atL = o.Root.InverseTransformPoint(at);
            bool popped = false;
            if (atL.y > Mathf.Lerp(o.MinY, o.MaxY, 0.55f))
            {
                o.TopDamage += power * (entry ? 0.6f : 1f);
                if (Plugin.HeadPop.Value && !o.Popped && o.TopDamage >= Plugin.HeadPopDamage.Value) { Pop(p, b, o, head, dir, outN, power); popped = true; }
            }
            // pieces left hanging with nothing joining them to the neck fall out too (one was seen floating, 2026-12-05)
            int loose = DropLoose(o, dir, power);
            ApplyKeep(o);

            // small bits: bone shards, brain, meat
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

        // a piece of the solid head flies off (drawn whole with the all-material, a bit smaller so it does not catch on the head)
        static void KnockOut(Piece pc, Vector3 v)
        {
            if (pc.T == null || pc.R == null) return;
            pc.R.sharedMaterial = Gibs.HeadMat(true);
            pc.R.enabled = true;
            pc.R.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            Gibs.Throw(pc.T, v, 0.08f);
            pc.T.localScale *= 0.85f;
        }

        // which pieces of the head model touch (share face corners): worked out once from the model, by child index
        static List<int>[] adj;
        static void Neighbours()
        {
            if (adj != null || Gibs.HeadCore == null) return;
            var root = Gibs.HeadCore.transform;
            int n = root.childCount;
            adj = new List<int>[n];
            for (int i = 0; i < n; i++) adj[i] = new List<int>();
            var cells = new Dictionary<long, List<int>>();
            for (int i = 0; i < n; i++)
            {
                var t = root.GetChild(i);
                var mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var m = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
                var seen = new HashSet<long>();
                foreach (var v0 in mf.sharedMesh.vertices)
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
                adj[a].Add(c); adj[c].Add(a); pairs++;
            }
            Plugin.Detail($"[Gore] solid head: {pairs} touching piece pairs among {n}");
            if (pairs == 0) adj = new List<int>[0];      // nothing learned: never drop pieces as loose
        }

        // pieces no longer joined (through other pieces) to the bottom of the head fall out; returns how many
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
                Vector3 m = o.Root.TransformPoint(pc.Mid);
                KnockOut(pc, (m - centre).normalized * UnityEngine.Random.Range(0.5f, 1.5f) + dir.normalized * UnityEngine.Random.Range(0.3f, 1.2f) * power + UnityEngine.Random.insideUnitSphere * 0.4f);
                fell++;
            }
            return fell;
        }

        // the top half of the head is blown off: every piece above a cut (tilted a little towards the hit side) flies, the scalp above it
        // goes, lots of brain, bone and blood; the head's lower half stays, drawn round the cut
        static void Pop(Player p, GoreBody b, Open o, Transform head, Vector3 dir, Vector3 outN, float power)
        {
            o.Popped = true;
            float rs = Mathf.Max(1e-5f, o.Root.lossyScale.x);
            Vector3 hitL = o.Root.InverseTransformDirection(outN);
            Vector3 nL = (Vector3.up + new Vector3(hitL.x, 0f, hitL.z) * 0.35f).normalized;
            Vector3 mid = Vector3.zero; foreach (var pc in o.Solid) mid += pc.Mid; if (o.Solid.Count > 0) mid /= o.Solid.Count;
            Vector3 cL = new Vector3(mid.x, Mathf.Lerp(o.MinY, o.MaxY, 0.52f), mid.z);
            Vector3 centre = o.Root.position;
            Vector3 upW = o.Root.TransformDirection(nL).normalized;
            int flew = 0;
            for (int i = o.Solid.Count - 1; i >= 0; i--)
            {
                var pc = o.Solid[i];
                if (Vector3.Dot(pc.Mid - cL, nL) <= 0f) continue;
                o.Solid.RemoveAt(i);
                Vector3 m = o.Root.TransformPoint(pc.Mid);
                Vector3 v = ((m - centre).normalized * 0.6f + upW * 0.5f + dir.normalized * 0.5f).normalized * UnityEngine.Random.Range(2f, 5f) * Mathf.Clamp(power, 0.8f, 1.6f) + UnityEngine.Random.insideUnitSphere * 1.2f;
                KnockOut(pc, v);
                flew++;
            }
            // the scalp above the cut (a big ragged ball round the crown)
            float above = (o.MaxY - cL.y) * rs + 0.03f;
            Vector3 crown = o.Root.TransformPoint(cL) + upW * above;
            Vector3 cut = Cutter.Hole(p, crown, upW, head, Mathf.Clamp(above * 1.15f, 0.08f, 0.13f), false, 0.014f, 0.1f, true, false);
            AddSkin(o, cut, Mathf.Clamp(above * 1.15f, 0.08f, 0.13f));
            // the lower half is drawn round the cut: two balls just above it (front and back) reach a few cm under it
            Vector3 fwdL = Vector3.ProjectOnPlane(Vector3.forward, nL).normalized;
            for (int k = 0; k < 2; k++)
            {
                Vector3 c = cL + (nL * 0.1f + fwdL * (k == 0 ? 0.05f : -0.05f)) / rs;
                o.Openings.Insert(0, new Opening { Local = c, R = 0f, Keep = 0.15f });
            }
            // brain, bone and blood everywhere
            Vector3 from = o.Root.TransformPoint(cL) + upW * 0.03f;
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

        // a cut in the skin (world point, radius m); at most 8 balls: one inside / near another, or past 8, grows the nearest to hold both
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
                if (d + r <= h.w) return;                                   // already inside it
                if (d + h.w <= r) { o.Skin[near] = new Vector4(l.x, l.y, l.z, r); return; }
                float nr = Mathf.Min((d + r + h.w) * 0.5f, 0.15f);
                Vector3 c = (Vector3)h + ((l - (Vector3)h).normalized * (nr - h.w) / rs);
                o.Skin[near] = new Vector4(c.x, c.y, c.z, nr);
                return;
            }
            o.Skin.Add(new Vector4(l.x, l.y, l.z, r));
        }

        // the keep balls (in the model's own space) on the head's material; pieces wholly outside them are not drawn at all
        static void ApplyKeep(Open o)
        {
            if (o.Core == null || o.KeepMat == null) return;
            float cs = Mathf.Max(1e-5f, o.Core.lossyScale.x), rs = Mathf.Max(1e-5f, o.Root.lossyScale.x);
            int n = 0;
            foreach (var h in o.Openings)
            {
                if (n >= 4) break;
                Vector3 w = o.Root.TransformPoint(h.Local);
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
                Vector3 c = Gibs.HeadToCore.MultiplyPoint3x4(o.Core.InverseTransformPoint(o.Root.TransformPoint((Vector3)h)));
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

        // the head of p opened at 'at' (on the head's surface) by a round going 'dir'; power 0.5 .. 2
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
                foreach (Transform c in skull.transform)
                {
                    // the face (with the jaw) would show through the cheeks and chin: only the vault is kept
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
                // a dark lining round the brain, inside the skull: what shows behind the brain (and fills the gaps), never see-through
                var bb = new Bounds(); bool any = false;
                foreach (var rr in o.Brain)
                {
                    var mf = rr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null) continue;
                    var mb = mf.sharedMesh.bounds;
                    for (int c = 0; c < 8; c++)
                    {
                        var corner = mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1));
                        var lc = root.InverseTransformPoint(rr.transform.TransformPoint(corner));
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
                OwnedMesh.OwnRenderer(lin);   // 1.2.84
                o.Lining.Add(linR);
                b.Made.Add(root.gameObject);
            }

            // a hit near an opening makes it bigger (the head is chipped away bit by bit); else a new one (3 at most, then the nearest grows)
            float r0 = Mathf.Clamp(Plugin.HeadHole.Value * (0.55f + 0.25f * power), 0.03f, 0.08f);
            Opening op = null; float best = float.MaxValue;
            foreach (var h in o.Openings)
            {
                float d = Vector3.Distance(o.Root.TransformPoint(h.Local), at);
                if (d < best) { best = d; op = h; }
            }
            bool grow = op != null && (best < op.R * 1.8f || (Plugin.WoundLobes.Value ? MainCount(o) : o.Openings.Count) >= 3);
            // 1.1.9: near an opening but off its middle: a lobe there (a smaller opening overlapping it: the hole tears toward the hit);
            // its lobes used up, a hit past its edge starts a new opening on that spot (3 at most), which can grow lobes again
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
                // on the edge, toward the hit (overlapping, so it reads as one torn opening)
                Vector3 oc = o.Root.TransformPoint(op.Local);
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
                // chipped, not re-torn (a re-torn bigger lip made a big dark ring, 2026-12-04): the scalp opening stays, the crater
                // inside goes a little deeper, one or two skull pieces near the hit come off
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

            // skull pieces at the opening fly off, along the round and out of the head (nearest first; a chip only one or two)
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
            // brain and meat out of the opening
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
