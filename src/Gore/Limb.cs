using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.30 (user: arms and legs had no meat or bones inside, only the damage layers): the first time a limb (upper arm, forearm,
    // thigh, calf) is hit in cut mode it gets insides, fitted to its drawn skin:
    //  - a muscle SHELL: an outer tube just under the skin (86 % of the measured radius, station by station, so it follows the limb's
    //    shape) and an inner tube hugging the bone. Inside faces only (as the rib meat): never seen from outside; through a hole you
    //    see meat; where a wound's tunnel cuts it, its walls look solid and the bone stays hidden behind the inner tube until the wound
    //    is deep enough to cut that too.
    //  - the bone along the joint line (shaft + thicker ends), never cut.
    // Hits: small holes are skin + cloth only (no red cup: the meat inside shows). A big round, or a second hit within 6 cm, tears a
    // gash (three overlapping skin holes along the limb + the painted torn edge); hits into a gash eat down to the bone (bone shards
    // and meat fly out when it gets there) and widen it. A limb that comes off takes its insides with it (Drop; the stump has its own).
    internal static class Limb
    {
        internal sealed class Ins
        {
            public Transform Bone;                // the limb's cut bone (first bone of the segment)
            public GameObject Muscle, BoneGo;
            public MeshRenderer MuscleR;
            public bool Solid; public MeatMesh.Body Shaped;   // 1.2.91.19: how its meat was made (the settings may change later)
            public Vector3 A, B;                  // the bone line, local to Bone (joint to next joint)
            public float Rb, Ri, R0;              // bone radius, inner tube radius, mean limb radius
            public readonly List<Gash> Gashes = new List<Gash>();
        }
        internal sealed class Gash
        {
            public Vector3 At, In, N;             // skin point, inward direction, outward normal: local to the limb bone
            public float R, SkinR, Depth, ToBone, Long = 0.7f; public int Hits; public bool BoneHit;
        }

        const int K = 9, Seg = 20;

        internal static Ins Ensure(Player p, GoreBody b, Transform hit)
        {
            var cut = Cutter.CutBone(hit);
            if (cut == null || cut.name.Contains("Head")) return null;
            if (b.Limbs.TryGetValue(cut, out var have)) return have.Muscle != null ? have : null;
            if (Cutter.AlreadyOff(b, cut)) return null;
            var end = Cutter.NextJoint(cut);
            if (end == null) return null;
            Vector3 P0 = cut.position, P1 = end.position, axis = P1 - P0;
            float len = axis.magnitude;
            if (len < 0.08f) return null;
            Vector3 ax = axis / len;
            Vector3 e1 = Vector3.Cross(ax, Mathf.Abs(ax.y) > 0.9f ? Vector3.right : Vector3.up).normalized, e2 = Vector3.Cross(ax, e1);

            // the limb's skin round each station along it: middle and mean radius
            var skin = Cutter.LimbSkin(p, cut);
            var C = new Vector3[K]; var R = new float[K]; var ok = new bool[K];
            // 1.1.7 (user: the meat tube still popped out on a cut): the skin's radius per sector round each station (limbs are oval, and
            // gear on one side made the mean too big): the tube follows the nearest skin in each direction, never the mean
            var RS = new float[K, Seg]; var secs = new List<float>[Seg];
            for (int s = 0; s < Seg; s++) secs[s] = new List<float>();
            float sumR = 0f; int nR = 0;
            for (int k = 0; k < K; k++)
            {
                float t = Mathf.Lerp(0.07f, 0.93f, k / (K - 1f));
                Vector3 S = P0 + ax * len * t;
                Vector3 sum = Vector3.zero; int n = 0;
                foreach (var v in skin)
                {
                    Vector3 d = v - S; float al = Vector3.Dot(d, ax);
                    if (Mathf.Abs(al) > 0.018f) continue;
                    Vector3 rad = d - ax * al;
                    if (rad.sqrMagnitude > 0.16f * 0.16f) continue;
                    sum += rad; n++;
                }
                if (n < 10) { C[k] = S; continue; }
                Vector3 mid = S + sum / n;
                float rs = 0f; int rn = 0;
                foreach (var v in skin)
                {
                    Vector3 d = v - S; float al = Vector3.Dot(d, ax);
                    if (Mathf.Abs(al) > 0.018f) continue;
                    Vector3 rad = d - ax * al;
                    if (rad.sqrMagnitude > 0.16f * 0.16f) continue;
                    Vector3 rv = v - ax * Vector3.Dot(v - mid, ax) - mid;
                    rs += rv.magnitude; rn++;
                    float ang = Mathf.Atan2(Vector3.Dot(rv, e2), Vector3.Dot(rv, e1));
                    int sec = ((int)Mathf.Round(ang / (Mathf.PI * 2f) * Seg) % Seg + Seg) % Seg;
                    secs[sec].Add(rv.magnitude);
                }
                for (int s = 0; s < Seg; s++)
                {
                    var l = secs[s];
                    if (l.Count == 0) { RS[k, s] = -1f; continue; }
                    l.Sort();
                    RS[k, s] = l[Mathf.Min(l.Count - 1, l.Count / 6)];   // a low share: the body's own skin, not the gear over it
                    l.Clear();
                }
                C[k] = mid; R[k] = Mathf.Clamp(rs / Mathf.Max(rn, 1), 0.02f, 0.12f); ok[k] = true; sumR += R[k]; nR++;
            }
            if (nR < 3) { Plugin.Detail($"[Gore] limb insides: {cut.name} skin not found ({nR} stations)"); b.Limbs[cut] = new Ins { Bone = cut }; return null; }
            float r0 = sumR / nR;
            for (int k = 0; k < K; k++) if (!ok[k]) R[k] = r0;   // stations without skin (gaps): the mean, on the bone line
            float rb = Mathf.Clamp(r0 * 0.2f, 0.008f, 0.02f), ri = rb * 1.4f;

            var ins = new Ins { Bone = cut, Rb = rb, Ri = ri, R0 = r0 };
            // the pieces: children of the limb bone, unscaled
            GameObject Child(string name)
            {
                var g = new GameObject(name);
                g.transform.SetParent(cut, false);
                g.transform.SetPositionAndRotation(cut.position, cut.rotation);
                g.transform.localScale = Vector3.one / Mathf.Max(1e-4f, cut.lossyScale.x);
                b.Made.Add(g);
                return g;
            }
            // the muscle shell: outer tube (faces out) + inner tube round the bone (faces in)
            var mus = Child("Gore limb muscle");
            var T = mus.transform;
            var ro = new float[K]; var co = new Vector3[K]; var ci = new Vector3[K]; var rin = new float[K];
            var ros = new float[K, Seg];
            for (int k = 0; k < K; k++)
            {
                float t = Mathf.Lerp(0.07f, 0.93f, k / (K - 1f));
                Vector3 onBone = P0 + ax * len * t;
                ro[k] = Mathf.Min(Mathf.Max(R[k] * 0.86f * Plugin.InsideSize.Value, Vector3.Distance(C[k], onBone) + ri + 0.004f), R[k] * 0.9f);   // 1.0.35: smaller, never past 90 % of the skin
                // 1.1.7: the two stations at each end narrow (the joint bends after the tube is made: the knee / elbow skin folds in)
                float endK = k == 0 || k == K - 1 ? 0.78f : k == 1 || k == K - 2 ? 0.9f : 1f;
                for (int s = 0; s < Seg; s++)
                {
                    float sr = ok[k] ? RS[k, s] : -1f;
                    if (sr <= 0f)   // no skin found that way: the smallest neighbour, else the station's mean
                    {
                        float a = ok[k] ? RS[k, (s + Seg - 1) % Seg] : -1f, b2 = ok[k] ? RS[k, (s + 1) % Seg] : -1f;
                        sr = a > 0f && b2 > 0f ? Mathf.Min(a, b2) : a > 0f ? a : b2 > 0f ? b2 : R[k];
                    }
                    sr = Mathf.Min(sr, R[k] * 1.1f);
                    ros[k, s] = Mathf.Min(ro[k], sr * 0.86f * Plugin.InsideSize.Value) * endK;
                }
                co[k] = T.InverseTransformPoint(C[k]); ci[k] = T.InverseTransformPoint(onBone); rin[k] = ri;
            }
            Vector3 lax = T.InverseTransformDirection(ax).normalized, le1 = T.InverseTransformDirection(e1).normalized, le2 = T.InverseTransformDirection(e2).normalized;
            var outer = Tube(co, ros, lax, le1, le2, false);
            // 1.2.77 Solid insides (experimental): only the outer tube, drawn as solid meat minus the gash tunnels (the bone shows where
            // a gash reaches it); its limit for the shader: the bone line out past the tube's ends, as thick as its thickest point
            var shaped = MeatMesh.OnLimbs ? MeatMesh.Ensure(p, b) : null; bool solid = Plugin.SolidInsides.Value && shaped == null;
            ins.Solid = solid; ins.Shaped = shaped;
            Mesh mesh;
            if (shaped != null)
            {
                // 1.2.91.19: the body's own surface, shrunk (MeatMesh); here only its bone
                Object.Destroy(outer);
                MeatMesh.Mark(shaped);
            }
            else if (solid)
            {
                mesh = outer; mesh.name = "Gore limb muscle (solid)";
                float rmax = 0f; foreach (var x in ros) rmax = Mathf.Max(rmax, x);
                var fm = MeatMat();
                Clip.Fill(fm, 2f, new Vector3(rmax * 1.05f, 0f, 0f), T.InverseTransformPoint(P0 - ax * rmax), T.InverseTransformPoint(P1 + ax * rmax));
                mus.AddComponent<MeshFilter>().sharedMesh = mesh;
                var fmr = mus.AddComponent<MeshRenderer>(); fmr.sharedMaterial = fm;
                Clip.ApplyFill(fmr, new List<(Vector3, Vector3, float)>());   // 1.2.91: shows under the skin's holes before any gash
            }
            else
            {
                var inner = Tube(ci, rin, lax, le1, le2, true);
                mesh = Join(outer, inner, "Gore limb muscle");
                mus.AddComponent<MeshFilter>().sharedMesh = mesh;
                mus.AddComponent<MeshRenderer>().sharedMaterial = MeatMat();
            }
            var mr = mus.GetComponent<MeshRenderer>();
            OwnedMesh.OwnRenderer(mus);   // 1.2.84
            if (mr != null) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // none with the shaped meat
            ins.Muscle = mus; ins.MuscleR = mr;

            // the bone: a shaft along the joint line with thicker ends, never cut
            var bone = Child("Gore limb bone");
            var BT = bone.transform;
            var bc = new Vector3[K]; var br = new float[K];
            for (int k = 0; k < K; k++)
            {
                float t = Mathf.Lerp(0.05f, 0.95f, k / (K - 1f));
                bc[k] = BT.InverseTransformPoint(P0 + ax * len * t);
                float endK = Mathf.Max(0f, 1f - Mathf.Min(k, K - 1 - k) / 1.5f);   // the two stations at each end swell
                br[k] = rb * (1f + 0.6f * endK);
            }
            var bm = Tube(bc, br, BT.InverseTransformDirection(ax).normalized, BT.InverseTransformDirection(e1).normalized, BT.InverseTransformDirection(e2).normalized, false);
            bm.name = "Gore limb bone";
            bone.AddComponent<MeshFilter>().sharedMesh = bm;
            var bR = bone.AddComponent<MeshRenderer>();
            bR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Gibs.Paint(bone, Gibs.Kind.Bone);
            OwnedMesh.OwnRenderer(bone);   // 1.2.84 (its mesh; the bone material is shared)
            ins.BoneGo = bone;
            ins.A = cut.InverseTransformPoint(P0); ins.B = cut.InverseTransformPoint(P1);
            b.Limbs[cut] = ins;
            ApplyCuts(ins);   // 1.0.36: nothing drawn until a gash opens
            Plugin.Detail($"[Gore] limb insides on {p.Profile?.Nickname} {cut.name}: {len:0.000} m long, radius {r0:0.000} m ({nR}/{K} stations), bone {rb:0.000} m");
            return ins;
        }

        // a hit on a limb (cut mode, it did not come off): true = handled
        // gate (1.0.31): 2 = cut-only mode (rules below); Paint then cut: 1 = the painted wound is deep enough (open a gash), 0 = paint
        // only (nothing cut, unless it lands in a gash), -1 = no paint there (hit rules, but no plain holes)
        internal static bool Hit(Player p, GoreBody b, Transform hitBone, Vector3 at, Vector3 n, Vector3 dir, bool exits, Vector3 ep, Vector3 en, float strength, bool full, int gate = 2)
        {
            if (gate == 0)
            {
                // only a hit into a gash already open does something
                var cb = Cutter.CutBone(hitBone);
                if (cb == null || !b.Limbs.TryGetValue(cb, out var have) || have.Muscle == null || have.Gashes.Count == 0) return true;
            }
            // 1.2.89 (user: big arm blowouts with see-through insides do not fit): arms get no gashes. A hit stays painted (paint then
            // cut) or makes a small shallow hole; the arm can still come off whole (Shots.LimbOpened lets arms through).
            if (IsArm(hitBone))
            {
                if (gate != 2 || full) return true;
                try { Ensure(p, b, hitBone); } catch { }   // 1.2.91: the arm's meat, seen through its small holes
                float ra = Mathf.Min(Plugin.ShotHole.Value * strength, 0.012f);
                Cutter.PlainHole(p, b, at, n, hitBone, ra, true);
                if (exits) Cutter.PlainHole(p, b, ep, en, hitBone, Mathf.Min(ra * 1.4f, 0.015f), true);
                return true;
            }
            var ins = Ensure(p, b, hitBone);
            if (ins == null) return false;
            var L = ins.Bone;
            // into a gash: it eats down to the bone and widens
            foreach (var g in ins.Gashes)
            {
                Vector3 gc = L.TransformPoint(g.At);
                Vector3 gin = L.TransformDirection(g.In).normalized;
                // near the gash's line from the skin to its bottom
                float k = Mathf.Clamp(Vector3.Dot(at - gc, gin), -0.02f, Mathf.Max(g.Depth, 0.02f));
                Vector3 la = L.TransformDirection((ins.B - ins.A).normalized);
                Vector3 off = at - (gc + gin * k);
                off -= la * Mathf.Clamp(Vector3.Dot(off, la), -g.R, g.R);   // along the gash (it is long)
                if (off.magnitude > g.R + 0.03f) continue;
                Carve(p, b, ins, g, strength);
                return true;
            }
            if (gate == 0) return true;
            float ease = Mathf.Max(0.1f, Plugin.CutEase.Value);
            int near = Cutter.HitsNear(b, at, 0.06f);
            bool rules = strength * ease >= Plugin.LimbGashMin.Value || near >= Mathf.Max(1, Mathf.RoundToInt(Plugin.LimbGashHits.Value / ease));
            if (!full && ins.Gashes.Count < Plugin.LimbGashMax.Value && Plugin.LimbGashes.Value && (gate == 1 || rules))
            {
                Open(p, b, ins, at, n, dir, strength);
                return true;
            }
            if (gate != 2) return true;   // paint then cut: small hits stay painted (no plain holes)
            // a plain hole: skin and cloth only (no red cup), the meat inside shows; an exit the same
            if (full) return true;
            float r = Plugin.ShotHole.Value * strength;
            // 1.1.9: beside a hole: torn longer toward the hit (Cutter.PlainHole)
            if (!NearGash(ins, at, 0.03f)) Cutter.PlainHole(p, b, at, n, hitBone, r, true);
            if (exits && !NearGash(ins, ep, 0.03f)) Cutter.PlainHole(p, b, ep, en, hitBone, r * Mathf.Lerp(1.3f, 2.2f, Mathf.InverseLerp(0.8f, 1.6f, strength)), true);
            return true;
        }

        internal static bool IsArm(Transform t)
        {
            for (int i = 0; i < 3 && t != null; i++, t = t.parent) { string n = t.name; if (n.Contains("Upperarm") || n.Contains("Forearm")) return true; if (n.Contains("Spine") || n.Contains("Pelvis")) return false; }
            return false;
        }

        internal static bool NearGash(Ins ins, Vector3 at, float margin)
        {
            foreach (var g in ins.Gashes) if ((ins.Bone.TransformPoint(g.At) - at).magnitude < g.SkinR * 1.8f + margin) return true;
            return false;
        }

        // the point on the bone line nearest to w
        static Vector3 OnBone(Ins ins, Vector3 w)
        {
            Vector3 a = ins.Bone.TransformPoint(ins.A), bb = ins.Bone.TransformPoint(ins.B), d = bb - a;
            float t = Mathf.Clamp01(Vector3.Dot(w - a, d) / Mathf.Max(d.sqrMagnitude, 1e-6f));
            return a + d * t;
        }

        static void Open(Player p, GoreBody b, Ins ins, Vector3 at, Vector3 n, Vector3 dir, float power)
        {
            var L = ins.Bone;
            Vector3 la = L.TransformDirection((ins.B - ins.A).normalized);
            Vector3 bp = OnBone(ins, at);
            Vector3 inw = bp - at; float dist = inw.magnitude;
            inw = dist > 1e-4f ? inw / dist : -n;
            float r = Mathf.Clamp(ins.R0 * (0.2f + 0.15f * power * power) * Plugin.LimbGashSize.Value * Plugin.CutScale.Value, 0.008f, 0.05f);   // 1.0.36: smaller (user: way too large)
            bool tear = power >= Plugin.CutAtOnce.Value;   // 1.0.36: only big rounds tear a long gash; others one round opening
            // three overlapping skin holes along the limb: a long tear
            Vector3 c = Cutter.Hole(p, at, n, L, r, true, 0.02f, 0.1f, false, false);
            if (tear) for (int s = -1; s <= 1; s += 2) Cutter.Hole(p, c + la * s * r * 0.7f, n, L, r * 0.8f, true, 0.02f, 0.1f, false, false);
            float toBone = Mathf.Max(0.005f, (OnBone(ins, c) - c).magnitude - ins.Ri);
            var g = new Gash
            {
                At = L.InverseTransformPoint(c), In = L.InverseTransformDirection(inw), N = L.InverseTransformDirection(n),
                R = r, SkinR = r, ToBone = toBone, Long = tear ? 0.7f : 0.2f,
                Depth = toBone * Mathf.Clamp(0.35f + 0.25f * power, 0.3f, 0.95f),
            };
            ins.Gashes.Add(g);
            ApplyCuts(ins);
            Cutter.ClearBowls(b, c, r * 1.9f);
            Blood.ClearFlesh(p, L, c, r * 1.3f, inw);
            Blood.CutEdge(p, L, c, n, r, 0.8f);
            if (tear) for (int s = -1; s <= 1; s += 2) Blood.CutEdge(p, L, c + la * s * r * 0.7f, n, r * 0.8f, 0f);
            int chunks = Random.Range(1, 3);
            for (int i = 0; i < chunks; i++)
                Gibs.Spawn(Gibs.Kind.Meat, c + Random.insideUnitSphere * 0.02f, (-dir * 0.3f + n * 0.6f + Vector3.up * 0.3f).normalized * Random.Range(1f, 3f) * power + Random.insideUnitSphere * 0.5f, Random.Range(0.25f, 0.45f));
            Plugin.Detail($"[Gore] limb gash on {p.Profile?.Nickname} {L.name}: r {r:0.000} m, depth {g.Depth:0.000} / {toBone:0.000} m to the bone, gashes {ins.Gashes.Count}");
        }

        static void Carve(Player p, GoreBody b, Ins ins, Gash g, float power)
        {
            var L = ins.Bone;
            g.Hits++;
            Vector3 c = L.TransformPoint(g.At), inw = L.TransformDirection(g.In).normalized, n = L.TransformDirection(g.N).normalized;
            float pw = Mathf.Clamp(power, 0.6f, 2.5f) * Mathf.Max(0.1f, Plugin.CutEase.Value);
            g.Depth = Mathf.Min(g.Depth + g.ToBone * 0.4f * pw, g.ToBone + ins.Rb * 3f);
            g.R = Mathf.Min(g.R * (1f + 0.07f * pw), Mathf.Max(g.SkinR, ins.R0 * 0.55f));   // 1.0.36: grows less
            if (g.R > g.SkinR * 1.15f)
            {
                Cutter.Hole(p, c, n, L, g.R, true, 0.02f, 0.1f, false, false);
                g.SkinR = g.R;
                Blood.CutEdge(p, L, c, n, g.R, 0.5f);
            }
            ApplyCuts(ins);
            Gibs.Spawn(Gibs.Kind.Meat, c + Random.insideUnitSphere * 0.015f, (n * 0.7f + Vector3.up * 0.3f).normalized * Random.Range(1f, 2.5f) * pw + Random.insideUnitSphere * 0.5f, Random.Range(0.2f, 0.35f));
            if (!g.BoneHit && g.Depth >= g.ToBone + 0.003f)
            {
                g.BoneHit = true;
                int shards = Random.Range(2, 5);
                for (int i = 0; i < shards; i++)
                    Gibs.Spawn(Gibs.Kind.Bone, c + inw * g.ToBone * 0.5f + Random.insideUnitSphere * 0.01f, (n * 0.7f + Vector3.up * 0.3f).normalized * Random.Range(1.2f, 3f) * pw + Random.insideUnitSphere, Random.Range(0.08f, 0.16f));
            }
            Plugin.Detail($"[Gore] limb gash on {p.Profile?.Nickname} {L.name} hit {g.Hits}: r {g.R:0.000} m, depth {g.Depth:0.000} / {g.ToBone:0.000} m{(g.BoneHit ? ", bone showing" : "")}");
        }

        // the muscle shell takes each gash as two tunnels: a sausage along the limb at the skin (the long tear) and one from the skin
        // inward as deep as the gash (once it passes the inner tube the bone shows)
        static readonly List<(Vector3 a, Vector3 b, float r)> tun = new List<(Vector3, Vector3, float)>();
        static readonly List<Renderer> one = new List<Renderer>(1);
        static MaterialPropertyBlock keepBlock;
        static readonly Vector4[] keeps = new Vector4[Clip.Slots];
        static readonly List<MeatMesh.Wound> dents = new List<MeatMesh.Wound>();
        static void ApplyCuts(Ins ins)
        {
            if (ins.MuscleR == null && ins.Shaped == null) return;
            var L = ins.Bone;
            Vector3 la = L.TransformDirection((ins.B - ins.A).normalized);
            tun.Clear();
            foreach (var g in ins.Gashes)
            {
                Vector3 c = L.TransformPoint(g.At), inw = L.TransformDirection(g.In).normalized;
                tun.Add((c - la * g.R * g.Long, c + la * g.R * g.Long, g.R * 0.65f));
                tun.Add((c - inw * 0.01f, c + inw * g.Depth, g.R * 0.75f));
            }
            if (ins.Shaped != null)
            {
                dents.Clear();
                foreach (var g in ins.Gashes)
                {
                    Vector3 c = L.TransformPoint(g.At), inw = L.TransformDirection(g.In).normalized;
                    float deep = Mathf.Min(Mathf.Max(g.Depth, g.R * 0.65f), ins.R0 * 1.15f);   // to the bone, never out of the far side
                    dents.Add(MeatMesh.At(L, c, inw, g.R * 0.95f, deep, false));
                    dents.Add(MeatMesh.At(L, c, inw, g.R * 0.75f, deep * 0.6f, false, la, g.R * g.Long));
                }
                MeatMesh.Set(ins.Shaped, ins, dents);
                if (ins.BoneGo != null) ins.BoneGo.SetActive(ins.Gashes.Count > 0 || !Plugin.PaintFirst);
                return;
            }
            if (ins.Solid) Clip.ApplyFill(ins.MuscleR, tun);   // 1.2.91: + the skin's shader holes
            else { one.Clear(); one.Add(ins.MuscleR); Clip.Apply(one, tun); }
            // 1.0.36 (user: a slight outline of the meat through the limb's skin, and big black rings round the legs seen from the feet:
            // the tube's open ends / where it pokes out at a narrow ankle or bent knee): the muscle is drawn only in balls round the
            // gashes (as the torso lining), nowhere else; the bone only once there is a gash
            var mt = ins.MuscleR.transform; float sc = Mathf.Max(1e-5f, mt.lossyScale.x);
            int n = 0;
            for (int i = ins.Gashes.Count - 1; i >= 0 && n < Clip.Slots; i--)
            {
                var g = ins.Gashes[i];
                Vector3 c = L.TransformPoint(g.At), bp = OnBone(ins, c);
                float rad = (c - bp).magnitude + g.R * 1.2f + 0.01f;
                Vector3 l = mt.InverseTransformPoint(bp);
                keeps[n++] = new Vector4(l.x, l.y, l.z, rad / sc);
            }
            for (int i = n; i < Clip.Slots; i++) keeps[i] = Vector4.zero;
            if (keepBlock == null) keepBlock = new MaterialPropertyBlock();
            ins.MuscleR.GetPropertyBlock(keepBlock);
            keepBlock.SetVectorArray("_Keep", keeps);
            keepBlock.SetFloat("_KeepCount", n);
            keepBlock.SetFloat("_KeepOn", Plugin.PaintFirst ? 1f : 0f);   // cut-only mode makes plain holes too: all of it drawn there
            ins.MuscleR.SetPropertyBlock(keepBlock);
            if (ins.BoneGo != null) ins.BoneGo.SetActive(ins.Gashes.Count > 0 || !Plugin.PaintFirst);
        }

        // the limb came off (Cutter.Sever): its insides and everything below go
        internal static void Drop(GoreBody b, HashSet<Transform> below)
        {
            var gone = new List<Transform>();
            foreach (var kv in b.Limbs) if (below.Contains(kv.Key)) gone.Add(kv.Key);
            foreach (var t in gone)
            {
                var ins = b.Limbs[t];
                if (ins.Muscle != null) { b.Made.Remove(ins.Muscle); Object.Destroy(ins.Muscle); }
                if (ins.BoneGo != null) { b.Made.Remove(ins.BoneGo); Object.Destroy(ins.BoneGo); }
                ins.Muscle = null; ins.BoneGo = null; ins.MuscleR = null;
            }
        }

        static Material MeatMat()
        {
            var mm = Cutter.FleshMat(0, 0.05f);
            mm.SetColor("_Muscle", new Color(0.62f, 0.085f, 0.065f, 1f));
            mm.SetColor("_MuscleDark", new Color(0.30f, 0.025f, 0.02f, 1f));
            mm.SetFloat("_InnerOnly", 1f);
            return mm;
        }

        // ---------------- meshes ----------------

        // a closed tube through the stations (centres c, radii r), capped with a point a little past each end. Faces out (inward = true:
        // faces in). Every triangle is turned to face away from (or towards) its station's centre.
        static Mesh Tube(Vector3[] c, float[] r, Vector3 ax, Vector3 e1, Vector3 e2, bool inward)
        {
            var rr = new float[c.Length, Seg];
            for (int k = 0; k < c.Length; k++) for (int s = 0; s < Seg; s++) rr[k, s] = r[k];
            return Tube(c, rr, ax, e1, e2, inward);
        }

        // 1.1.7: a radius per station and sector (sector s points along e1 cos a + e2 sin a, a = s / Seg of a turn)
        static Mesh Tube(Vector3[] c, float[,] r, Vector3 ax, Vector3 e1, Vector3 e2, bool inward)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>(); var ref_ = new List<Vector3>();
            int n = c.Length;
            for (int k = 0; k < n; k++)
                for (int s = 0; s < Seg; s++)
                {
                    float a = s * Mathf.PI * 2f / Seg;
                    v.Add(c[k] + (e1 * Mathf.Cos(a) + e2 * Mathf.Sin(a)) * r[k, s]);
                    uv.Add(new Vector2(0.85f, (float)s / Seg));
                }
            float r0m = float.MaxValue, r1m = float.MaxValue;
            for (int s = 0; s < Seg; s++) { r0m = Mathf.Min(r0m, r[0, s]); r1m = Mathf.Min(r1m, r[n - 1, s]); }
            int capA = v.Count; v.Add(c[0] - ax * r0m * 0.6f); uv.Add(new Vector2(0.85f, 0f));
            int capB = v.Count; v.Add(c[n - 1] + ax * r1m * 0.6f); uv.Add(new Vector2(0.85f, 0f));
            void Add(int i0, int i1, int i2, Vector3 inside)
            {
                Vector3 nn = Vector3.Cross(v[i1] - v[i0], v[i2] - v[i0]);
                Vector3 mid = (v[i0] + v[i1] + v[i2]) / 3f;
                bool outF = Vector3.Dot(nn, mid - inside) > 0f;
                if (outF == inward) { tri.Add(i0); tri.Add(i2); tri.Add(i1); } else { tri.Add(i0); tri.Add(i1); tri.Add(i2); }
            }
            for (int k = 0; k < n - 1; k++)
                for (int s = 0; s < Seg; s++)
                {
                    int a0 = k * Seg + s, a1 = k * Seg + (s + 1) % Seg, b0 = a0 + Seg, b1 = a1 + Seg;
                    Vector3 inside = (c[k] + c[k + 1]) * 0.5f;
                    Add(a0, a1, b0, inside); Add(a1, b1, b0, inside);
                }
            for (int s = 0; s < Seg; s++)
            {
                Add(capA, s, (s + 1) % Seg, c[0]);
                Add(capB, (n - 1) * Seg + s, (n - 1) * Seg + (s + 1) % Seg, c[n - 1]);
            }
            var m = new Mesh { name = "Gore limb tube" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static Mesh Join(Mesh a, Mesh b, string name)
        {
            var v = new List<Vector3>(a.vertices); var n = new List<Vector3>(a.normals); var uv = new List<Vector2>(); a.GetUVs(0, uv);
            var tri = new List<int>(a.triangles);
            int o = v.Count;
            v.AddRange(b.vertices); n.AddRange(b.normals);
            var uvb = new List<Vector2>(); b.GetUVs(0, uvb); uv.AddRange(uvb);
            foreach (var i in b.triangles) tri.Add(i + o);
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds();
            Object.Destroy(a); Object.Destroy(b);
            return m;
        }
    }
}
