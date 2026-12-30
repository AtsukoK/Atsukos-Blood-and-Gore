using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class Torso
    {
        internal sealed class Open
        {
            public readonly List<Transform> Ribs = new List<Transform>(), Organs = new List<Transform>();
            public float R;
            public readonly List<Pit> Pits = new List<Pit>();
            public readonly List<Renderer> Cuttable = new List<Renderer>();
            public Renderer Lining, Muscle;
            public MeatMesh.Body Shaped;
            public bool Solid;
            public int Start, Gone; public float LastBlastOut = -9f;
        }

        internal sealed class Pit
        {
            public Transform Bone; public Vector3 Centre, Dir; public float R, Max;
            public Vector3 CentreW => Fast.TPoint(Bone, Centre);
            public float Depth, Thick, BackR; public Vector3 BackL, BackN; public bool HasBack;
            public float SkinR; public GameObject Lip;
            public int Grows;
            public int Hits;
            public Vector3 EndW => CentreW + Fast.TDir(Bone, Dir).normalized * Depth;
            public readonly List<Lobe> Lobes = new List<Lobe>();
        }

        internal sealed class Lobe
        {
            public Vector3 Centre; public float R, SkinR, Depth; public GameObject Lip;
        }

        static int Tunnels(Open o) { int n = 0; foreach (var t in o.Pits) n += 1 + t.Lobes.Count; return n; }

        static readonly string[] spine = { "Pelvis", "Spine1", "Spine2", "Spine3" };

        static Open Build(Player p, GoreBody b, Transform spine2, Transform pelvis, Transform neck)
        {
            var o = b.Torso = new Open();
            var bones = new List<Transform>();
            foreach (var n in spine) { var t = Rig.Up(spine2, n) ?? Rig.Down(pelvis, n); if (t != null) bones.Add(t); }
            Vector3 up = (neck.position - pelvis.position);
            float len = up.magnitude; up /= Mathf.Max(len, 1e-3f);
            Rig.Axes(spine2, "Spine2", out var fwd, out _);
            fwd = Vector3.ProjectOnPlane(fwd, up).normalized;
            if (fwd.sqrMagnitude < 0.5f) fwd = Vector3.ProjectOnPlane(p.Transform.forward, up).normalized;
            float s = len / 0.47f * Plugin.TorsoScale.Value;
            var rot = Quaternion.LookRotation(fwd, up);
            Vector3 ribC = pelvis.position + up * len * Plugin.TorsoUp.Value + fwd * Plugin.TorsoForward.Value;
            Vector3 right = Vector3.Cross(up, fwd).normalized;
            var lua = Rig.Down(spine2, "LUpperarm"); var rua = Rig.Down(spine2, "RUpperarm");
            float sw = lua != null && rua != null ? Mathf.Abs(Vector3.Dot(lua.position - rua.position, right)) : 0f;
            float bodyD = Cutter.TorsoDepth(p, ribC + up * len * 0.12f, up, fwd);
            float wantW = sw > 0.15f ? sw * 0.84f : 0.311f * s;
            float wantD = bodyD > 0.1f ? bodyD * 0.8f : 0.165f * s;
            float k = Plugin.TorsoScale.Value;
            Vector3 sc = new Vector3(Mathf.Clamp(wantW / 0.311f * k, 0.7f, 1.6f), s, Mathf.Clamp(wantD / 0.165f * k, 0.8f, 1.9f));
            if (bodyD > 0.1f) ribC += fwd * Mathf.Clamp(Cutter.TorsoMid, -0.06f, 0.06f);
            Plugin.Detail($"[Gore] ribcage fit on {p.Profile?.Nickname}: shoulders {sw:0.000} m, body depth {bodyD:0.000} m, spine {len:0.000} m -> scale x {sc.x:0.00} y {sc.y:0.00} z {sc.z:0.00}");
            Place(Gibs.Torso, Gibs.Kind.Torso, ribC, rot, sc, bones, o.Ribs, b);
            if (Gibs.Guts != null)
            {
                Vector3 gs = new Vector3(sc.x * 1.25f, s, sc.z * 1.15f);
                Place(Gibs.Guts, Gibs.Kind.Guts, ribC + up * len * 0.05f + fwd * 0.01f, rot, gs, bones, o.Organs, b);
                if (Plugin.MoreGuts.Value)
                {
                    Place(Gibs.Guts, Gibs.Kind.Guts, ribC - up * len * 0.12f + fwd * 0.005f, rot * Quaternion.Euler(0f, 180f, 0f), gs * 0.9f, bones, o.Organs, b);
                    if (Gibs.Meat != null)
                        for (int i = 0; i < 10; i++)
                        {
                            var q = Random.insideUnitSphere; q.y *= 0.9f;
                            Vector3 mp = ribC + right * q.x * 0.115f * sc.x + up * (q.y * 0.2f * s - len * 0.04f) + fwd * q.z * 0.06f * sc.z;
                            Place(Gibs.Meat, Gibs.Kind.Meat, mp, Random.rotation, Vector3.one * Random.Range(0.8f, 1.4f), bones, o.Organs, b);
                        }
                }
            }
            Wobble.Watch(b, spine2);
            o.Start = o.Ribs.Count + o.Organs.Count;
            foreach (var t in o.Ribs) { var rr = t != null ? t.GetComponent<Renderer>() : null; if (rr != null) o.Cuttable.Add(rr); }
            foreach (var t in o.Organs) { var rr = t != null ? t.GetComponent<Renderer>() : null; if (rr != null) o.Cuttable.Add(rr); }
            float ribHalfW = 0.311f * sc.x * 0.5f, ribHalfD = 0.165f * sc.z * 0.5f;
            float fi = 1f;
            float ex = sw > 0.15f ? Mathf.Max(ribHalfW + 0.01f, sw * 0.5f * fi) : 0.17f * s * fi;
            float ez = bodyD > 0.1f ? Mathf.Max(ribHalfD + 0.01f, bodyD * 0.5f * fi - 0.015f) : 0.115f * s * fi;
            if (MeatMesh.OnTorso && MeatMesh.Ensure(p, b) is MeatMesh.Body shaped)
            {
                o.Shaped = shaped;
                MeatMesh.Mark(shaped);
                return o;
            }
            var lin = new GameObject("Gore torso lining");
            lin.transform.SetParent(spine2, false);
            lin.transform.SetPositionAndRotation(ribC + fwd * 0.005f, rot);
            lin.transform.localScale = Vector3.one / Mathf.Max(1e-4f, spine2.lossyScale.x);
            lin.AddComponent<MeshFilter>().sharedMesh = Clip.Egg(ex, 0.26f * s, ez);
            var linR = lin.AddComponent<MeshRenderer>(); linR.sharedMaterial = Cutter.FleshMat(0, 0.08f);
            linR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            o.Cuttable.Add(linR);
            o.Lining = linR;
            OwnedMesh.OwnRenderer(lin);
            b.Made.Add(lin);
            bool solid = Plugin.SolidInsides.Value;
            if ((Plugin.RibMeat.Value && !Voxels.Walls) || solid)
            {
                var mus = new GameObject("Gore torso muscle");
                mus.transform.SetParent(spine2, false);
                mus.transform.SetPositionAndRotation(ribC + fwd * 0.005f, rot);
                mus.transform.localScale = Vector3.one / Mathf.Max(1e-4f, spine2.lossyScale.x);
                Vector3 outer = new Vector3(ex - 0.003f, 0.25f * s, ez - 0.003f);
                Vector3 innr = new Vector3(Mathf.Min(ribHalfW * 0.95f, outer.x - 0.012f), 0.22f * s, Mathf.Min(ribHalfD * 0.95f, outer.z - 0.012f));
                mus.AddComponent<MeshFilter>().sharedMesh = solid ? Clip.Egg(outer.x, outer.y, outer.z) : Clip.Shell(outer, innr);
                var musR = mus.AddComponent<MeshRenderer>();
                var mm = Cutter.FleshMat(0, 0.05f);
                mm.SetColor("_Muscle", new Color(0.62f, 0.085f, 0.065f, 1f));
                mm.SetColor("_MuscleDark", new Color(0.30f, 0.025f, 0.02f, 1f));
                if (solid) Clip.Fill(mm, 1f, outer, Vector3.zero, Vector3.zero);
                else mm.SetFloat("_InnerOnly", 1f);
                o.Solid = solid;
                musR.sharedMaterial = mm;
                OwnedMesh.OwnRenderer(mus);
                musR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                o.Cuttable.Add(musR);
                o.Muscle = musR;
                b.Made.Add(mus);
                Plugin.Detail($"[Gore] rib meat on {p.Profile?.Nickname}: outer {outer.x:0.000} x {outer.z:0.000}, inner {innr.x:0.000} x {innr.z:0.000} m (half width x half depth)");
            }
            return o;
        }

        internal static void Prepare(Player p, GoreBody b, Transform hitBone)
        {
            if (b == null || b.Torso != null || !Gibs.Ready || Gibs.Torso == null) return;
            var head = p.PlayerBones?.Head?.Original;
            var spine2 = head != null ? Rig.Up(head, "Spine2") : Rig.Up(hitBone, "Spine2");
            var pelvis = spine2 != null ? Rig.Up(spine2, "Pelvis") : null;
            var neck = head != null ? head.parent : null;
            if (spine2 == null || pelvis == null || neck == null) return;
            Build(p, b, spine2, pelvis, neck);
        }

        static readonly System.Diagnostics.Stopwatch sw = new System.Diagnostics.Stopwatch();
        static double tBuild; static int slowLogs;

        static readonly int sT_torso_open = Atsuko.Gore.Steps.Id("torso open");
        internal static bool OpenAt(Player p, GoreBody b, Transform hitBone, Vector3 at, Vector3 outN, Vector3 dir, float power, float size = 1f)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            InsideMerge.Touch(b);
            if (!Gibs.Ready || Gibs.Torso == null) return false;
            sw.Restart(); tBuild = 0;
            var head = p.PlayerBones?.Head?.Original;
            var spine2 = head != null ? Rig.Up(head, "Spine2") : Rig.Up(hitBone, "Spine2");
            var pelvis = spine2 != null ? Rig.Up(spine2, "Pelvis") : null;
            var neck = head != null ? head.parent : null;
            if (spine2 == null || pelvis == null || neck == null) { Plugin.Detail("[Gore] torso: spine bones not found"); return false; }
            var o = b.Torso;
            if (o != null && o.Pits.Count >= Plugin.ChestOpenings.Value) return false;
            if (o == null) { var tb = sw.Elapsed.TotalMilliseconds; o = Build(p, b, spine2, pelvis, neck); tBuild = sw.Elapsed.TotalMilliseconds - tb; }

            float r = size != 1f ? Mathf.Clamp(Plugin.TorsoHole.Value * (0.55f + 0.5f * power * power), 0.04f, 0.16f) * size
                : Mathf.Clamp(Plugin.FirstOpening.Value * Mathf.Pow(Mathf.Max(0.5f, power / 0.92f), 1.3f) * Plugin.CutScale.Value, 0.012f, 0.1f);
            double t0 = sw.Elapsed.TotalMilliseconds;
            Vector3 skin = Cutter.Hole(p, at, outN, hitBone, r, true, 0.03f, 0.1f, true, false);
            double tHole = sw.Elapsed.TotalMilliseconds - t0;
            o.R = r;
            var pit = NewPit(p, o, hitBone, skin, Vector3.Dot(dir, outN) < 0f ? dir : -outN, r);
            pit.R = r * 0.8f; pit.SkinR = r; pit.Lip = Cutter.LastHole;
            double t1 = sw.Elapsed.TotalMilliseconds;
            ApplyCuts(o);
            double tCuts = sw.Elapsed.TotalMilliseconds - t1;
            int chunks = Mathf.RoundToInt(UnityEngine.Random.Range(1f, 3f) * Mathf.Clamp(power, 0.6f, 1.5f));
            for (int i = 0; i < chunks; i++)
                Gibs.Spawn(Gibs.Kind.Meat, at + UnityEngine.Random.insideUnitSphere * 0.03f, (dir * 0.7f + Vector3.up * 0.3f).normalized * UnityEngine.Random.Range(1.5f, 4f) * power + UnityEngine.Random.insideUnitSphere, UnityEngine.Random.Range(0.4f, 0.8f));
            int bowls = Cutter.ClearBowls(b, skin, r);
            if (bowls > 0) Plugin.Detail($"[Gore] opening took {bowls} plain hole bowl(s) away");
            Blood.ClearFlesh(p, hitBone, at, r * 1.15f, Vector3.Dot(dir, outN) < 0f ? dir : -outN);
            Blood.CutEdge(p, hitBone, skin, outN, r, size > 1.05f ? 1.3f : 1f);
            Wobble.Hit(b, dir, power, true);
            double tAll = sw.Elapsed.TotalMilliseconds;
            if (tAll >= 8.0 && slowLogs++ < 60) Plugin.Detail($"[Gore] opening timing on {p.Profile?.Nickname}: {tAll:0.0} ms = insides built {tBuild:0.0}, skin / gear cut {tHole:0.0}, insides cut {tCuts:0.0}, rest {tAll - tBuild - tHole - tCuts:0.0}");
            Plugin.Detail($"[Gore] torso opened on {p.Profile?.Nickname} at {hitBone.name}: hole r {r:0.000}, ribs {o.Ribs.Count}, organs {o.Organs.Count}, pits {o.Pits.Count} (grows to {o.Pits[o.Pits.Count - 1].Max:0.00} m), meat {chunks}, axes {(Rig.Known ? "learned" : "guessed")}");
            return true;
        } finally { Atsuko.Gore.Steps.Add(sT_torso_open, __st0); } }

        static Pit NewPit(Player p, Open o, Transform bone, Vector3 at, Vector3 inward, float r)
        {
            inward = inward.normalized;
            bool found = Cutter.FarSide(p, at, inward, r, out var back);
            float thick = found ? Vector3.Dot(back - at, inward) : 0.25f;
            if (found && thick > 0.36f) { thick = 0.36f; back = at + inward * thick; }
            var t = new Pit { Bone = bone, Centre = bone.InverseTransformPoint(at), Dir = bone.InverseTransformDirection(inward), R = r * 0.8f, Max = Mathf.Clamp(thick * 0.45f, r * 0.8f, 0.12f),
                              Thick = found ? thick : 0f, HasBack = found, BackL = bone.InverseTransformPoint(found ? back : at + inward * 0.25f), BackN = bone.InverseTransformDirection(inward) };
            o.Pits.Add(t);
            return t;
        }

        static readonly int sT_torso_carve = Atsuko.Gore.Steps.Id("torso carve");
        internal static bool Carve(Player p, GoreBody b, Transform hitBone, Vector3 at, Vector3 dir, float power)
        { long __st1 = Atsuko.Gore.Steps.T0(); try {
            InsideMerge.Touch(b);
            var o = b.Torso;
            if (o == null) return false;
            float r = o.R > 0f ? o.R : Plugin.TorsoHole.Value;
            Pit t = null; float td = float.MaxValue;
            foreach (var c in o.Pits)
            {
                if (c.Bone == null) continue;
                Vector3 a0 = c.CentreW, dd = InW(c).normalized;
                float k = Mathf.Clamp(Vector3.Dot(at - a0, dd), -0.03f, Mathf.Max(c.Thick, 0.25f));
                float d = (a0 + dd * k - at).sqrMagnitude, lim = Mathf.Max(c.R, c.SkinR) + 0.08f;
                if (d < lim * lim && d < td) { td = d; t = c; }
            }
            foreach (var c in o.Pits)
            {
                if (c.Bone == null) continue;
                Vector3 dd = InW(c).normalized;
                foreach (var l in c.Lobes)
                {
                    Vector3 a0 = Fast.TPoint(c.Bone, l.Centre);
                    float k = Mathf.Clamp(Vector3.Dot(at - a0, dd), -0.03f, Mathf.Max(l.Depth, 0.15f));
                    float d = (a0 + dd * k - at).sqrMagnitude, lim = Mathf.Max(l.R, l.SkinR) + 0.04f;
                    if (d < lim * lim && d < td) { td = d; t = c; }
                }
            }
            if (t != null && Voxels.OwnHoles)
            {
                Cutter.PlainHole(p, b, at, -dir.normalized, hitBone, Plugin.HoleR(power), false);
                if (Plugin.CutThrough.Value && t.Thick > 0.02f) t.Depth = Mathf.Min(t.Depth + Plugin.PitStep.Value * Mathf.Clamp(power, 0.6f, 2.5f), t.Thick * 0.8f);
                MeatPit(o, t, at, Plugin.HoleR(power), power);
                ApplyCuts(o);
                Plugin.Detail($"[Gore] torso hit beside a wound on {p.Profile?.Nickname}: own hole (no widening)");
                return true;
            }
            if (t == null)
            {
                if (o.Pits.Count >= Plugin.ChestOpenings.Value) return false;
                t = NewPit(p, o, hitBone, at, dir, r);
            }
            float ease = Mathf.Max(0.1f, Plugin.CutEase.Value);
            if (Plugin.WoundLobes.Value && t.Bone != null)
            {
                int done = Reach(p, b, o, t, hitBone, at, dir, power, ease);
                if (done != 0) return done > 0;
            }
            t.Hits++;
            int wait = Mathf.Max(0, Mathf.RoundToInt((Plugin.RibHits.Value / ease - 1f) / Mathf.Max(1f, power * power)));
            if (t.Hits <= wait)
            {
                if (Random.value < 0.4f) Gibs.Spawn(Gibs.Kind.Meat, t.CentreW + Random.insideUnitSphere * 0.02f, (-InW(t).normalized * 0.7f + Vector3.up * 0.3f) * Random.Range(1f, 2.5f) + Random.insideUnitSphere * 0.5f, Random.Range(0.25f, 0.4f));
                Plugin.Detail($"[Gore] torso wound on {p.Profile?.Nickname}: hit {t.Hits}/{wait} before it grows");
                return true;
            }
            float before = t.R, beforeD = t.Depth;
            bool full = Plugin.FullInsides.Value && !Plugin.InsidesWhole.Value;
            float cap = (full ? Mathf.Max(t.Max, 0.2f) : t.Max) * Mathf.Clamp(power / 1.25f, 1f, 1.5f);
            t.R = Mathf.Min(t.R + Plugin.PitStep.Value * Plugin.CutScale.Value * Mathf.Clamp(power, 0.6f, 2.5f) * ease, cap);
            if (Plugin.CutThrough.Value && t.Thick > 0.02f)
            {
                t.Depth = Mathf.Min(t.Depth + Plugin.PitStep.Value * 2f *
                                     Mathf.Clamp(power, 0.6f, 2.5f) * ease, t.Thick + 0.04f);
                if (t.Depth >= t.Thick - t.R * 0.5f && t.R > t.BackR + 0.008f)
                {
                    Vector3 bw = Fast.TPoint(t.Bone, t.BackL), bn = Fast.TDir(t.Bone, t.BackN).normalized;
                    Cutter.Hole(p, bw, bn, t.Bone, t.R * 0.9f, true, 0.03f, 0.1f, true, false);
                    Blood.ClearFlesh(p, t.Bone, bw, t.R * 1.1f, -bn);
                    Cutter.ClearBowls(b, bw, t.R * 0.9f);
                    Blood.CutEdge(p, t.Bone, bw, bn, t.R * 0.9f);
                    bool first = t.BackR <= 0f; t.BackR = t.R;
                    Plugin.Detail($"[Gore] torso wound {(first ? "came out of the back" : "back hole wider")} on {p.Profile?.Nickname}: r {t.R:0.000}, body {t.Thick:0.00} m thick");
                    for (int i = 0; i < 2; i++)
                        Gibs.Spawn(Gibs.Kind.Meat, bw + Random.insideUnitSphere * 0.02f, bn * Random.Range(1.5f, 3.5f) * power + Random.insideUnitSphere, Random.Range(0.3f, 0.5f));
                }
            }
            if (t.R / 0.8f > t.SkinR * 1.15f)
            {
                float nr = Mathf.Min(t.R / 0.8f, 0.2f);
                Cutter.Hole(p, t.CentreW, -InW(t).normalized, t.Bone, nr, true, 0.03f, 0.1f, false, false);
                if (t.Lip != null) Object.Destroy(t.Lip);
                t.Lip = Cutter.LastHole;
                t.SkinR = nr;
                Blood.CutEdge(p, t.Bone, t.CentreW, -InW(t).normalized, nr);
            }
            ApplyCuts(o);

            Vector3 c0 = t.CentreW, outw = -InW(t).normalized;
            float big = Mathf.Clamp01((t.R - r * 0.8f) / Mathf.Max(t.Max - r * 0.8f, 0.01f));
            bool grew = t.R > before + 1e-4f || t.Depth > beforeD + 1e-4f;
            bool whole = Plugin.InsidesWhole.Value;
            int out1 = 0;
            if (full)
            {
                t.Grows++;
                int left = o.Start - o.Gone;
                if (left > 0)
                    out1 = ShootOut(b, o, t, outw, power, Mathf.Min(left, power >= Plugin.CutAtOnce.Value ? 4 : 2), Mathf.Max(t.R, t.SkinR) + 0.06f, Mathf.Max(t.Thick, 0.2f));
                o.Gone += out1;
            }
            else if (!whole && grew)
            {
                t.Grows++;
                int every = Mathf.Max(1, Mathf.RoundToInt(Plugin.PiecesEvery.Value / Mathf.Max(0.1f, Plugin.CutEase.Value)));
                int left = Mathf.FloorToInt(o.Start * Plugin.PiecesMax.Value) - o.Gone;
                if (t.Grows % every == 0 && left > 0)
                    out1 = ShootOut(b, o, t, outw, power, Mathf.Min(left, power >= Plugin.CutAtOnce.Value ? 2 : 1));
                o.Gone += out1;
            }
            int shards = whole ? 0 : grew ? Mathf.RoundToInt(UnityEngine.Random.Range(1.5f, 3.5f) * (1f - 0.6f * big) * Mathf.Clamp(power, 0.6f, 1.4f)) : 0;
            int guts = whole ? 0 : Mathf.RoundToInt(UnityEngine.Random.Range(0.3f, 1.3f) + big * 2.5f);
            if (out1 > 0) { shards = Mathf.Max(0, shards - out1); guts = Mathf.Max(0, guts - out1); }
            for (int i = 0; i < shards; i++)
                Gibs.Spawn(Gibs.Kind.Bone, c0 + UnityEngine.Random.insideUnitSphere * 0.03f, (outw * 0.7f + Vector3.up * 0.3f).normalized * UnityEngine.Random.Range(1.2f, 3f) * power + UnityEngine.Random.insideUnitSphere * 1.2f, UnityEngine.Random.Range(0.1f, 0.22f));
            for (int i = 0; i < guts; i++)
                Gibs.Spawn(Gibs.Kind.Guts, c0 + UnityEngine.Random.insideUnitSphere * 0.03f, outw * UnityEngine.Random.Range(1.2f, 3f) * power + Vector3.up * UnityEngine.Random.Range(0.2f, 1f) + UnityEngine.Random.insideUnitSphere, UnityEngine.Random.Range(0.22f, 0.38f));
            if (UnityEngine.Random.value < 0.5f)
                Gibs.Spawn(Gibs.Kind.Meat, c0, outw * UnityEngine.Random.Range(1.2f, 3f) * power + UnityEngine.Random.insideUnitSphere, UnityEngine.Random.Range(0.3f, 0.55f));
            Blood.ClearFlesh(p, t.Bone, c0, Mathf.Max(t.R, r) * 1.15f, InW(t));
            Cutter.ClearBowls(b, c0, Mathf.Max(t.R, r));
            Plugin.Detail($"[Gore] torso pit on {p.Profile?.Nickname}: r {t.R:0.000} / {t.Max:0.000} m, depth {t.Depth:0.00} / {t.Thick:0.00} m, shards {shards}, gut bits {guts}, real pieces out {out1}");
            return true;
        } finally { Atsuko.Gore.Steps.Add(sT_torso_carve, __st1); } }

        static void MeatPit(Open o, Pit t, Vector3 at, float hole, float power)
        {
            if (t.Bone == null) return;
            Vector3 inw = InW(t).normalized; float r = Mathf.Clamp(hole * 1.2f, 0.012f, Mathf.Max(t.Max, 0.02f)), pw = Mathf.Clamp(power, 0.6f, 2.5f);
            Lobe near = null; float nd = float.MaxValue;
            foreach (var l in t.Lobes) { Vector3 v = at - Fast.TPoint(t.Bone, l.Centre); float d = (v - inw * Vector3.Dot(v, inw)).magnitude; if (d < nd) { nd = d; near = l; } }
            if (near != null && (nd < near.R || Tunnels(o) >= Clip.Slots))
            {
                near.R = Mathf.Min(near.R * 1.12f, Mathf.Max(r * 2f, near.R)); near.SkinR = Mathf.Max(near.SkinR, near.R);
                near.Depth = Mathf.Min(near.Depth + Plugin.PitStep.Value * pw, Mathf.Max(t.Thick * 0.8f, 0.06f));
            }
            else if (Tunnels(o) < Clip.Slots) t.Lobes.Add(new Lobe { Centre = t.Bone.InverseTransformPoint(at), R = r, SkinR = r, Depth = 0.05f + 0.01f * pw });
        }
        static int Reach(Player p, GoreBody b, Open o, Pit t, Transform hitBone, Vector3 at, Vector3 dir, float power, float ease)
        {
            Vector3 inw = InW(t).normalized, c0 = t.CentreW;
            Vector3 v = at - c0, perp = v - inw * Vector3.Dot(v, inw);
            float off = perp.magnitude, wr = Mathf.Max(t.R, t.SkinR * 0.8f);
            if (off <= Plugin.LobeEdge.Value * wr || off < 0.008f) return 0;
            Vector3 side = perp / off;

            Lobe near = null; float nd = float.MaxValue;
            foreach (var l in t.Lobes)
            {
                Vector3 lc = Fast.TPoint(t.Bone, l.Centre), lv = at - lc, lp = lv - inw * Vector3.Dot(lv, inw);
                float d = lp.magnitude;
                if (d < Mathf.Max(l.SkinR, l.R) * 0.75f && d < nd) { nd = d; near = l; }
            }
            if (near != null)
            {
                float before = near.R;
                near.R = Mathf.Min(near.R + Plugin.PitStep.Value * Plugin.CutScale.Value * Mathf.Clamp(power, 0.6f, 2.5f) * ease * 0.7f, Mathf.Max(t.R, before));
                near.Depth = Mathf.Min(near.Depth + Plugin.PitStep.Value * 1.5f * Mathf.Clamp(power, 0.6f, 2.5f) * ease, Mathf.Max(t.Thick * 0.8f, 0.06f));
                Vector3 lc = Fast.TPoint(t.Bone, near.Centre);
                if (near.R / 0.8f > near.SkinR * 1.15f)
                {
                    float nr = Mathf.Min(near.R / 0.8f, 0.16f);
                    Cutter.Hole(p, lc, -inw, t.Bone, nr, true, 0.03f, 0.1f, false, false);
                    if (near.Lip != null) Object.Destroy(near.Lip);
                    near.Lip = Cutter.LastHole; near.SkinR = nr;
                    Blood.CutEdge(p, t.Bone, lc, -inw, nr);
                }
                ApplyCuts(o);
                Gibs.Spawn(Gibs.Kind.Meat, lc + Random.insideUnitSphere * 0.02f, (-inw * 0.7f + Vector3.up * 0.3f) * Random.Range(1f, 2.5f) * power + Random.insideUnitSphere * 0.5f, Random.Range(0.25f, 0.4f));
                Blood.ClearFlesh(p, t.Bone, lc, near.SkinR * 1.1f, inw);
                Cutter.ClearBowls(b, lc, near.SkinR);
                Plugin.Detail($"[Gore] torso lobe grown on {p.Profile?.Nickname}: r {before:0.000} -> {near.R:0.000}, depth {near.Depth:0.00}");
                return 1;
            }

            if (t.Lobes.Count < Plugin.LobeMax.Value && Tunnels(o) < Clip.Slots)
            {
                float lr = Mathf.Clamp(t.R * Random.Range(0.6f, 0.8f), 0.015f, Mathf.Max(t.Max, 0.02f));
                float skinR = Mathf.Min(lr / 0.8f, 0.16f);
                float reach = Mathf.Min(off, Mathf.Max(t.SkinR, t.R) * 0.95f + skinR * 0.35f);
                Vector3 lc = c0 + side * reach;
                Vector3 got = Cutter.Hole(p, lc, -inw, t.Bone, skinR, true, 0.03f, 0.1f, false, false);
                var lobe = new Lobe { Centre = t.Bone.InverseTransformPoint(got), R = lr, SkinR = skinR, Depth = Mathf.Max(t.Depth * 0.7f, 0.05f), Lip = Cutter.LastHole };
                t.Lobes.Add(lobe);
                Blood.CutEdge(p, t.Bone, got, -inw, skinR);
                Blood.ClearFlesh(p, t.Bone, got, skinR * 1.1f, inw);
                Cutter.ClearBowls(b, got, skinR);
                ApplyCuts(o);
                for (int i = 0; i < 2; i++)
                    Gibs.Spawn(i == 0 ? Gibs.Kind.Meat : Gibs.Kind.Bone, got + Random.insideUnitSphere * 0.02f, (-inw * 0.7f + Vector3.up * 0.3f).normalized * Random.Range(1.2f, 3f) * power + Random.insideUnitSphere * 0.6f, i == 0 ? Random.Range(0.25f, 0.4f) : Random.Range(0.1f, 0.2f));
                Plugin.Detail($"[Gore] torso lobe {t.Lobes.Count}/{Plugin.LobeMax.Value} on {p.Profile?.Nickname}: r {lr:0.000} at {reach:0.000} m off the wound's middle (wound r {t.R:0.000})");
                return 1;
            }

            float covered = Mathf.Max(t.SkinR, t.R);
            foreach (var l in t.Lobes)
            {
                Vector3 lc = Fast.TPoint(t.Bone, l.Centre), lv = at - lc;
                float d = (lv - inw * Vector3.Dot(lv, inw)).magnitude;
                if (d < l.SkinR) { covered = float.MaxValue; break; }
            }
            if (off > covered && o.Pits.Count < Plugin.ChestOpenings.Value && Tunnels(o) < Clip.Slots)
            {
                Vector3 outN = -dir.normalized;
                if (OpenAt(p, b, hitBone, at, outN, dir, power))
                {
                    Plugin.Detail($"[Gore] torso: wound full of lobes on {p.Profile?.Nickname}, new wound beside it ({o.Pits.Count} wounds)");
                    return 1;
                }
            }
            return 0;
        }

        internal static bool NearPit(GoreBody b, Vector3 at, float margin)
        {
            var o = b?.Torso; if (o == null) return false;
            foreach (var t in o.Pits)
            {
                if (t.Bone == null) continue;
                Vector3 a = t.CentreW, d = InW(t).normalized;
                float len = Mathf.Max(t.Thick, 0.25f);
                float k = Mathf.Clamp(Vector3.Dot(at - a, d), -0.03f, len);
                float lim = Mathf.Max(t.R, t.SkinR) + margin;
                if ((a + d * k - at).sqrMagnitude < lim * lim) return true;
                foreach (var l in t.Lobes)
                {
                    Vector3 la = Fast.TPoint(t.Bone, l.Centre);
                    float lk = Mathf.Clamp(Vector3.Dot(at - la, d), -0.03f, Mathf.Max(l.Depth, 0.15f));
                    float ll = Mathf.Max(l.R, l.SkinR) + margin * 0.5f;
                    if ((la + d * lk - at).sqrMagnitude < ll * ll) return true;
                }
            }
            return false;
        }

        static Vector3 InW(Pit t) => Fast.TDir(t.Bone, t.Dir);

        internal static int BlastOut(GoreBody b, Vector3 outw, float near)
        {
            InsideMerge.Touch(b);
            var o = b?.Torso;
            if (o == null || o.Pits.Count == 0 || Plugin.InsidesWhole.Value) return 0;
            var t = o.Pits[o.Pits.Count - 1];
            if (t.Bone == null) return 0;
            if (Time.time - o.LastBlastOut < 0.5f) return 0;
            o.LastBlastOut = Time.time;
            bool full = Plugin.FullInsides.Value;
            int left = full ? o.Start - o.Gone : Mathf.FloorToInt(o.Start * Plugin.BlastPiecesMax.Value) - o.Gone;
            if (left <= 0) return 0;
            if (full)
            {
                float fr = Mathf.Max(t.SkinR, t.R) * 2.5f + 0.1f, fd = Mathf.Max(t.Thick, 0.25f), fs = Mathf.Lerp(1.6f, 2.6f, near);
                int fn = ShootOut(b, o, t, outw, 1.8f, left, fr, fd, fs, 3);
                o.Gone += fn;
                return fn;
            }
            float reach = Mathf.Max(t.SkinR, t.R) * 1.6f + 0.05f, deep = Mathf.Max(t.Thick * 0.7f, 0.12f), sp = Mathf.Lerp(1.4f, 2.2f, near);
            int n = ShootOut(b, o, t, outw, 1.6f, Mathf.Min(left, 1), reach, deep, sp, 2);
            if (left - n > 0) n += ShootOut(b, o, t, outw, 1.6f, Mathf.Min(left - n, Random.Range(1, 3)), reach, deep, sp, 1);
            o.Gone += n;
            return n;
        }

        static readonly List<(Transform t, float d)> cand = new List<(Transform, float)>();
        static int ShootOut(GoreBody b, Open o, Pit t, Vector3 outw, float power, int max, float reach = -1f, float deep = -1f, float speed = 1f, int which = 3)
        {
            cand.Clear();
            Vector3 a = t.CentreW, e = deep > 0f ? a + InW(t).normalized * deep : t.EndW, ab = e - a;
            float lim = reach > 0f ? reach : t.R + 0.02f;
            void Look(List<Transform> list)
            {
                foreach (var tr in list)
                {
                    if (tr == null || !tr.gameObject.activeInHierarchy) continue;
                    var rr = tr.GetComponent<Renderer>();
                    Vector3 pc = rr != null ? rr.bounds.center : tr.position;
                    float k = Mathf.Clamp01(Vector3.Dot(pc - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                    float d = (a + ab * k - pc).magnitude;
                    if (d < lim) cand.Add((tr, k * ab.magnitude + d));
                }
            }
            if ((which & 1) != 0) Look(o.Ribs);
            if ((which & 2) != 0) Look(o.Organs);
            cand.Sort((x, y) => x.d.CompareTo(y.d));
            int n = 0;
            foreach (var (tr, _) in cand)
            {
                if (n >= max) break;
                var rr = tr.GetComponent<Renderer>();
                if (rr != null) { o.Cuttable.Remove(rr); rr.SetPropertyBlock(null); }
                o.Ribs.Remove(tr); o.Organs.Remove(tr); b.Made.Remove(tr.gameObject);
                Vector3 v = (outw * 0.75f + Vector3.up * 0.3f + Random.insideUnitSphere * 0.35f).normalized * Random.Range(1.5f, 3.5f) * Mathf.Clamp(power, 0.7f, 1.8f) * speed;
                Gibs.Throw(tr, v, 0.08f);
                n++;
            }
            return n;
        }

        static readonly List<(Vector3 a, Vector3 b, float r)> tunnels = new List<(Vector3, Vector3, float)>();
        static readonly List<(Vector3 a, Vector3 b, float r)> none = new List<(Vector3, Vector3, float)>();
        static readonly List<Renderer> inner = new List<Renderer>(), lin1 = new List<Renderer>(), one1 = new List<Renderer>(1);
        static readonly List<(Vector3 a, Vector3 b, float r)> fillTun = new List<(Vector3, Vector3, float)>();

        static readonly List<MeatMesh.Wound> dents = new List<MeatMesh.Wound>();
        static void ApplyCuts(Open o)
        {
            tunnels.Clear();
            foreach (var t in o.Pits)
            {
                if (t.Bone == null) continue;
                tunnels.Add((t.CentreW, t.EndW, t.R));
                Vector3 inw = InW(t).normalized;
                foreach (var l in t.Lobes) { Vector3 lc = Fast.TPoint(t.Bone, l.Centre); tunnels.Add((lc, lc + inw * l.Depth, l.R)); }
            }
            if (true)
            {
                inner.Clear(); lin1.Clear();
                foreach (var r in o.Cuttable) { if (r == null) continue; if (r == o.Lining || (r == o.Muscle && !o.Solid)) lin1.Add(r); else if (r != o.Muscle) inner.Add(r); }
                Clip.Apply(inner, none);
                Clip.Apply(lin1, tunnels);
                if (o.Shaped != null)
                {
                    dents.Clear();
                    foreach (var t in o.Pits)
                    {
                        if (t.Bone == null) continue;
                        Vector3 inw = InW(t).normalized;
                        dents.Add(MeatMesh.At(t.Bone, t.CentreW, inw, Mathf.Max(t.R, t.SkinR) * 0.93f, t.Depth, true));
                        foreach (var l in t.Lobes) dents.Add(MeatMesh.At(t.Bone, Fast.TPoint(t.Bone, l.Centre), inw, Mathf.Max(l.R, l.SkinR) * 0.93f, l.Depth, true));
                        if (t.BackR > 0f) dents.Add(MeatMesh.At(t.Bone, t.HasBack ? Fast.TPoint(t.Bone, t.BackL) : t.EndW, -inw, t.BackR, 0.05f, true));
                    }
                    MeatMesh.Set(o.Shaped, o, dents);
                }
                if (o.Solid && o.Muscle != null)
                {
                    fillTun.Clear();
                    foreach (var t in o.Pits)
                    {
                        if (t.Bone == null) continue;
                        Vector3 inw = InW(t).normalized, c0 = t.CentreW;
                        float lim = t.Thick > 0.02f ? t.Thick * 0.6f : 0.12f;
                        fillTun.Add((c0, c0 + inw * Mathf.Max(t.Depth, Mathf.Min(0.04f + t.R, lim)), t.R));
                        foreach (var l in t.Lobes) { Vector3 lc = Fast.TPoint(t.Bone, l.Centre); fillTun.Add((lc, lc + inw * Mathf.Max(l.Depth, Mathf.Min(0.03f + l.R, lim)), l.R)); }
                    }
                    Clip.ApplyFill(o.Muscle, fillTun);
                }
            }
            else Clip.Apply(o.Cuttable, tunnels);
            if (o.Lining != null)
            {
                if (keepBlock == null) keepBlock = new MaterialPropertyBlock();
                var t = o.Lining.transform; float sc = Mathf.Max(1e-5f, t.lossyScale.x);
                int n = 0;
                foreach (var p in o.Pits)
                {
                    if (p.Bone == null || n >= Clip.Slots) continue;
                    float pr = Mathf.Max(p.R, o.R);
                    if (p.BackR > 0f) continue;
                    float c = Mathf.Max(pr + 0.1f, p.Depth * 0.6f + 0.05f);
                    float rad = Mathf.Min(c - 0.04f, pr + 0.06f + p.Depth * 0.3f);
                    Vector3 l = t.InverseTransformPoint(p.CentreW + InW(p).normalized * c);
                    keeps[n++] = new Vector4(l.x, l.y, l.z, rad / sc);
                    foreach (var lb in p.Lobes)
                    {
                        if (n >= Clip.Slots) break;
                        float lpr = Mathf.Max(lb.R, lb.SkinR * 0.8f);
                        float lcd = Mathf.Max(lpr + 0.1f, lb.Depth * 0.6f + 0.05f);
                        float lrad = Mathf.Min(lcd - 0.04f, lpr + 0.06f + lb.Depth * 0.3f);
                        Vector3 ll = t.InverseTransformPoint(Fast.TPoint(p.Bone, lb.Centre) + InW(p).normalized * lcd);
                        keeps[n++] = new Vector4(ll.x, ll.y, ll.z, lrad / sc);
                    }
                }
                for (int i = n; i < Clip.Slots; i++) keeps[i] = Vector4.zero;
                o.Lining.GetPropertyBlock(keepBlock);
                keepBlock.SetVectorArray("_Keep", keeps);
                keepBlock.SetFloat("_KeepCount", n);
                keepBlock.SetFloat("_KeepOn", 1f);
                keepBlock.SetFloat("_InnerOnly", 1f);
                o.Lining.SetPropertyBlock(keepBlock);
            }
        }
        static MaterialPropertyBlock keepBlock;
        static readonly Vector4[] keeps = new Vector4[Clip.Slots];

        static void Place(GameObject model, Gibs.Kind k, Vector3 c, Quaternion rot, Vector3 s, List<Transform> bones, List<Transform> into, GoreBody b)
        {
            var g = Object.Instantiate(model);
            g.transform.SetPositionAndRotation(c, rot);
            g.transform.localScale = s;
            Gibs.Paint(g, k);
            var kids = new List<Transform>();
            foreach (Transform t in Atsuko.BloodFlow.Spt5.Kids(g.transform)) kids.Add(t);
            if (kids.Count == 0 && g.GetComponent<Renderer>() != null) { var holder = new GameObject("piece holder"); holder.transform.SetPositionAndRotation(c, rot); g.transform.SetParent(holder.transform, true); kids.Add(g.transform); g = holder; }
            foreach (var t in kids)
            {
                Transform best = bones[0]; float bd = float.MaxValue;
                var rr = t.GetComponent<Renderer>();
                Vector3 pc = rr != null ? rr.bounds.center : t.position;
                foreach (var bone in bones) { float d = (bone.position - pc).sqrMagnitude; if (d < bd) { bd = d; best = bone; } }
                t.SetParent(best, true);
                t.name = "Gore " + t.name;
                into.Add(t);
                b.Made.Add(t.gameObject);
            }
            Object.Destroy(g);
        }
    }
}
