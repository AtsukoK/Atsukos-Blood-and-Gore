using System;
using System.Collections.Generic;
using EFT;
using EFT.HealthSystem;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal sealed class Wound
    {
        public Transform Bone;
        public Vector3 LP, LN;
        public bool Exit;
        public float Strength, BleedUntil, NextTrickle;
        public int Trickles;
        public Trickle T;
        public int Slot = -1, Id;
        public Vector3 LDown, LastP, LastN;
        public float R, Seed, HitAt, Trail, Written = -1f, NextMove;
        public Transform Bone2; public Vector3 LP2, LN2, LDown2; public float W;
        bool Two => W > 0f && Bone2 != null;
        public Vector3 Pos => Two ? Vector3.Lerp(Fast.TPoint(Bone, LP), Fast.TPoint(Bone2, LP2), W) : Fast.TPoint(Bone, LP);
        public Vector3 Nrm => (Two ? Vector3.Lerp(Fast.TDir(Bone, LN), Fast.TDir(Bone2, LN2), W) : Fast.TDir(Bone, LN)).normalized;
        public Vector3 DownW => Two ? Vector3.Lerp(Fast.TDir(Bone, LDown), Fast.TDir(Bone2, LDown2), W) : Fast.TDir(Bone, LDown);
        public readonly Flow F = new Flow();
    }

    internal struct FarHit
    {
        public Transform Bone;
        public Vector3 LP, LN;
        public bool Exit, Neck, Bare;
        public float Strength, Paint;
        public EBodyPart Part;
    }

    internal struct PlantedHit
    {
        public Transform Bone;
        public Vector3 LP, LN, LD;
        public float Punch;
        public EBodyPart Part;
        public string Cal;
        public bool Neck, Bare;
    }

    internal sealed class Trickle
    {
        public Vector3 Pos, N;
        public int Steps, Max;
        public float Next, Size;
    }

    internal sealed class Body
    {
        public IPlayer P;
        public Transform Root;
        public Renderer[] DrawnR; public float DrawnAt;
        public bool MoveNow, MoveSlow;
        public float CalPool = 1f; public string Cal;
        public bool Foreign, ForeignDead;
        public Renderer[] FR;
        public Collider[] FC;
        public readonly List<Wound> W = new List<Wound>();
        public readonly List<PlantedHit> Planted = new List<PlantedHit>();
        public readonly List<FarHit> FarHits = new List<FarHit>();
        public readonly List<(Transform Bone, Vector3 LP, float R, Vector3 LD)> NoFlesh = new List<(Transform, Vector3, float, Vector3)>();
        readonly List<Renderer> rs = new List<Renderer>();
        float rsAt = -99f;
        public Collider[] Cols = new Collider[0];
        float colsAt = -99f;
        public bool Dead, PoolMade;
        public int HitSeq, KillHit = -1;
        public bool LightFar;
        public float NextIdle;
        public Vector3 IdleP;
        public bool Idle;
        public float DeadAt, NextCheck, NextDrip;
        public int Bleed;
        public Vector3 SettlePos;
        public float SettleAt;
        public Spray.PoolItem Pool;
        public Vector3 PoolAt, LastSmear;
        public float PoolR, NextFollow, MoveAt;
        public Vector3 MovePos;
        public int PoolsHere, Sliding;
        public Vector3 DragLast; public float DragDist, Wet, DragTrail, DragSeed; public bool DragOn;
        public readonly List<Vector3> HitPools = new List<Vector3>();
        public float NextHitPool;
        public readonly List<FleshPatch> F = new List<FleshPatch>();
        public readonly List<CutEdgeMark> E = new List<CutEdgeMark>();
        public float HeadHitAt = -99f, HeadPunch, HeadMinVy;
        public bool HeadDone, HeadSeen;
        public Vector3 HeadLast, HeadFallV;
        public Transform HeadT;

        public Vector3 Centre()
        {
            var cs = Colliders();
            Vector3 sum = Vector3.zero; int n = 0;
            for (int i = 0; i < cs.Length; i++) { var c = cs[i]; if (c == null) continue; sum += c.bounds.center; n++; }
            return n > 0 ? sum / n : Root.position;
        }
        public bool Gone => !Fast.Alive(Root);

        static readonly Il2CppSystem.Collections.Generic.List<BodyRenderer> tmp = new Il2CppSystem.Collections.Generic.List<BodyRenderer>(16);

        public List<Renderer> Renderers()
        {
            if (Foreign)
            {
                rs.Clear();
                if (FR != null) foreach (var r in FR) if (r != null) rs.Add(r);
                return rs;
            }
            if (Time.time - rsAt < 4f) return rs;
            rsAt = Time.time;
            rs.Clear();
            try
            {
                tmp.Clear();
                P.PlayerBody?.GetBodyRenderersNonAlloc(tmp);
                foreach (var br in tmp)
                    if (br.Renderers != null)
                        foreach (var r in br.Renderers) if (r != null) rs.Add(r);
            }
            catch { }
            return rs;
        }

        public Collider[] Colliders()
        {
            if (Foreign)
            {
                if (Time.time - colsAt < 1f) return Cols;
                colsAt = Time.time;
                var fl = new List<Collider>(FC != null ? FC.Length : 0);
                if (FC != null) foreach (var c in FC) if (c != null && c.enabled) fl.Add(c);
                Cols = fl.ToArray();
                return Cols;
            }
            if (Time.time - colsAt < 3f) return Cols;
            colsAt = Time.time;
            var list = new List<Collider>(32);
            foreach (var c in Root.GetComponentsInChildren<Collider>(false))
            {
                if (c == null || !c.enabled || c.isTrigger || c.Is<CharacterController>()) continue;
                int l = c.gameObject.layer;
                if (l != Bodies.HitLayer && l != Bodies.DeadLayer) continue;
                if (c.bounds.size.sqrMagnitude > 1.6f * 1.6f) continue;
                list.Add(c);
            }
            Cols = list.ToArray();
            return Cols;
        }

        public void ForgetColliders() => colsAt = -99f;
    }

    internal static class Bodies
    {
        internal static int HitLayer = -1, DeadLayer = -1;
        static readonly Dictionary<object, Body> all = new Dictionary<object, Body>(Atsuko.BloodFlow.Spt5.PtrEq<object>.I);
        static float nextFarFlush;
        internal static int FarHitsKept, FarHitsMade;

        internal static void KeepFarHit(Body b, FarHit h)
        {
            if (b.FarHits.Count >= 14) b.FarHits.RemoveAt(0);
            b.FarHits.Add(h);
            FarHitsKept++;
        }

        static void MakeFarHitsReal(Body b)
        {
            var pl = b.P.As<EFT.Player>();
            foreach (var h in b.FarHits)
            {
                if (h.Bone == null) continue;
                Vector3 pos = Fast.TPoint(h.Bone, h.LP), n = Fast.TDir(h.Bone, h.LN).normalized;
                if (Plugin.Wounds.Value)
                {
                    AddWound(b, h.Bone, pos, n, h.Exit, h.Strength);
                    BodyPaint.Add(new BodyPaint.Stamp { B = b, P = pos, N = n, Size = h.Paint * (Wet ? 0.55f : 1f), H = 0.15f, Tex = BodyPaint.Pick(h.Exit ? Tex.Exit : Tex.Entry) }, true);
                }
                try { if (h.Bare && pl != null && World.Ready && !Atsuko.Gore.Plugin.CutReplacesPaint(pl, h.Part, h.Neck)) Flesh.Hit(b, pl, h.Bone, pos, n, h.Strength, h.Part, h.Exit, h.Neck); } catch (Exception e) { Blood.Fault("distant flesh wound", e); }
                FarHitsMade++;
            }
            b.FarHits.Clear();
        }
        static readonly List<object> gone = new List<object>();
        static int activeTrickles;
        internal static int WoundsMade, ExitsMade, TrickleSteps, DripsMade, PoolsMade;
        static float selfNextDrip, selfNextCheck;
        static int selfBleed;

        internal static void Reset()
        {
            all.Clear();
            NeckSoak.Clear();
            activeTrickles = 0;
            if (HitLayer < 0) { HitLayer = LayerMask.NameToLayer("HitCollider"); DeadLayer = LayerMask.NameToLayer("Deadbody"); }
        }

        static readonly int sT_blood__body_new_cast = Atsuko.Gore.Steps.Id("blood: new body cast"), sT_blood__body_new_make = Atsuko.Gore.Steps.Id("blood: new body made");
        internal static void Warm(IPlayer p) { if (p == null) return; all.TryGetValue(p, out _); var c = p.As<Component>(); if (c != null) { var t = c.transform; } var w = new Body { P = null, Root = null }; }
        static readonly int sT_blood__body_lookup = Atsuko.Gore.Steps.Id("blood: body lookup");
        internal static Body Get(IPlayer p)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (p == null) return null;
            if (all.TryGetValue(p, out var b)) return b.Gone ? null : b;
            long __sn = Atsuko.Gore.Steps.T0();
            var root = p.As<Component>()?.transform;
            Atsuko.Gore.Steps.Add(sT_blood__body_new_cast, __sn);
            if (root == null) return null;
            __sn = Atsuko.Gore.Steps.T0();
            b = new Body { P = p, Root = root };
            Atsuko.Gore.Steps.Add(sT_blood__body_new_make, __sn);
            all[p] = b;
            return b;
        } finally { Atsuko.Gore.Steps.Add(sT_blood__body_lookup, __st0); } }

        internal static Body GetForeign(Transform root, Renderer[] rs, Collider[] cs)
        {
            if (root == null) return null;
            if (all.TryGetValue(root, out var b)) return b.Gone ? null : b;
            if (HitLayer < 0) { HitLayer = LayerMask.NameToLayer("HitCollider"); DeadLayer = LayerMask.NameToLayer("Deadbody"); }
            b = new Body { P = null, Root = root, Foreign = true, FR = rs, FC = cs };
            all[root] = b;
            return b;
        }

        internal static int Count => all.Count;
        internal static IEnumerable<Body> All => all.Values;
        internal static void Forget(IPlayer p)
        {
            if (p == null || !all.TryGetValue(p, out var b)) return;
            foreach (var w in b.W) { if (w.T != null) activeTrickles--; FreeWound(w); }
            foreach (var f in b.F) Flesh.Free(f);
            foreach (var e in b.E) CutEdge.Free(e);
            all.Remove(p);
            if (activeTrickles < 0) activeTrickles = 0;
        }
        internal static void Drawn(out int game, out int ours, out int bodiesSeen)
        {
            game = 0; ours = 0; bodiesSeen = 0;
            foreach (var kv in all)
            {
                var b = kv.Value;
                if (b.Gone || b.Root == null) continue;
                bool any = false;
                float tn = Time.time;
                if (b.DrawnR == null || tn - b.DrawnAt > 15f) { b.DrawnR = b.Root.GetComponentsInChildren<Renderer>(true); b.DrawnAt = tn; }
                foreach (var r in b.DrawnR)
                {
                    if (r == null) { b.DrawnAt = -100f; continue; }
                    if (!r.gameObject.activeInHierarchy) continue;
                    if (r == null || !r.enabled || !r.isVisible) continue;
                    any = true;
                    if (r.name.Contains("(gore") || r.name.StartsWith("Gore")) ours++; else game++;
                }
                if (any) bodiesSeen++;
            }
        }

        static float Rand(float a, float b) => UnityEngine.Random.Range(a, b);

        internal static bool NoHole;
        static bool CutMarksHole(Body b, Transform bone)
        {
            if (NoHole) return false;
            try
            {
                if (!(Atsuko.Gore.Plugin.New || Atsuko.Gore.Voxels.OwnHoles) || !Atsuko.Gore.Plugin.CutAlways || Atsuko.Gore.Plugin.CutNoPaint == null || !Atsuko.Gore.Plugin.CutNoPaint.Value || !Atsuko.Gore.SkinPaint.On) return false;
                if (bone == null || bone.name.Contains("Head") || bone.name.Contains("Neck")) return false;
                return Atsuko.Gore.Shots.Bot(b.P.As<EFT.Player>());
            }
            catch { return false; }
        }

        static readonly int sT_blood__wound_add = Atsuko.Gore.Steps.Id("blood: wound add");
        internal static Wound AddWound(Body b, Transform bone, Vector3 pos, Vector3 n, bool exit, float strength)
        { long __st1 = Atsuko.Gore.Steps.T0(); try {
            var w = new Wound
            {
                Bone = bone,
                LP = bone.InverseTransformPoint(pos),
                LN = bone.InverseTransformDirection(n.normalized),
                Exit = exit,
                Strength = Mathf.Clamp(strength, 0.4f, 2.5f),
                NextTrickle = Time.time + Rand(0.5f, 1.4f),
            };
            w.BleedUntil = Time.time + (b.Dead ? Rand(60f, 120f) : Rand(10f, 20f)) * Plugin.BleedTime.Value * (exit ? 1.3f : 1f);
            if (Wet && !InOpening(b, pos) && !CutMarksHole(b, bone))
            {
                n = n.normalized;
                Vector3 down = Vector3.ProjectOnPlane(Vector3.down, n);
                float steep = down.magnitude;
                if (steep < 0.2f) down = Vector3.ProjectOnPlane(bone.up, n);
                if (down.sqrMagnitude < 1e-4f) down = Vector3.ProjectOnPlane(bone.right, n);
                down.Normalize();
                w.LDown = bone.InverseTransformDirection(down);
                var wpl = b.P.As<EFT.Player>();
                if (wpl != null && !bone.name.Contains("Head") && !bone.name.Contains("Neck"))
                {
                    try
                    {
                        if (Atsuko.Gore.BodyCopy.Anchor(((Component)wpl).transform, pos, out var a1, out var a2, out float aw) && a1 != null)
                        {
                            w.Bone = a1; w.LP = a1.InverseTransformPoint(pos); w.LN = a1.InverseTransformDirection(n); w.LDown = a1.InverseTransformDirection(down);
                            if (a2 != null && aw > 0f) { w.Bone2 = a2; w.W = aw; w.LP2 = a2.InverseTransformPoint(pos); w.LN2 = a2.InverseTransformDirection(n); w.LDown2 = a2.InverseTransformDirection(down); }
                        }
                    }
                    catch { }
                }
                w.Id = World.NewId();
                w.HitAt = Time.time; w.F.Start = w.HitAt;
                w.Seed = Rand(1f, 90f) * (exit ? -1f : 1f);
                float cal = Mathf.Clamp(w.Strength, 0.5f, 2f);
                w.R = (exit ? 0.02f : 0.013f) * Mathf.Sqrt(cal) * Plugin.WoundSize.Value;
                w.Trail = Mathf.Min(0.32f, Rand(0.09f, 0.2f) * Mathf.Sqrt(w.Strength) * (exit ? 1.3f : 1f)) * Mathf.Lerp(0.35f, 1f, Mathf.Clamp01(steep * 1.4f));
                w.Slot = World.AllocFree(World.Wounds, w.Id);
                PutWound(w, Time.time);
            }
            b.W.Add(w);
            if (b.W.Count > 14) { var old = b.W[0]; if (old.T != null) activeTrickles--; FreeWound(old); b.W.RemoveAt(0); }
            WoundsMade++;
            if (exit) ExitsMade++;
            return w;
        } finally { Atsuko.Gore.Steps.Add(sT_blood__wound_add, __st1); } }

        internal static Wound AddGoreWound(Body b, Transform bone, Vector3 pos, Vector3 n, float radius)
        {
            var w = AddWound(b, bone, pos, n, true, 2.5f);
            w.BleedUntil = Mathf.Max(w.BleedUntil, Time.time + Rand(40f, 80f) * Plugin.BleedTime.Value);
            if (w.Slot >= 0)
            {
                w.R = radius * 0.6f;
                w.Trail = Mathf.Max(w.Trail, radius * Rand(3f, 5f));
                PutWound(w, Time.time);
            }
            return w;
        }

        internal static bool Wet => Plugin.WetWounds.Value && World.Ready && World.Wounds != null;

        internal static int ClearFlesh(IPlayer p, Transform bone, Vector3 pos, float r, Vector3 inward = default)
        {
            var b = p != null ? Get(p) : null;
            if (b == null || bone == null) return 0;
            int n = 0;
            for (int i = b.NoFlesh.Count - 1; i >= 0; i--)
                if (b.NoFlesh[i].Bone == bone && (b.NoFlesh[i].Bone.TransformPoint(b.NoFlesh[i].LP) - pos).sqrMagnitude < 0.0004f) b.NoFlesh.RemoveAt(i);
            b.NoFlesh.Add((bone, bone.InverseTransformPoint(pos), r, inward.sqrMagnitude > 1e-6f ? bone.InverseTransformDirection(inward.normalized) : Vector3.zero));
            if (Plugin.KeepWoundsRoundOpenings.Value) return 0;
            for (int i = b.F.Count - 1; i >= 0; i--)
            {
                var f = b.F[i];
                if (f.Bone == null || (f.Pos - pos).sqrMagnitude > (r + 0.05f) * (r + 0.05f)) continue;
                Flesh.Free(f); b.F.RemoveAt(i); n++;
            }
            for (int i = b.W.Count - 1; i >= 0; i--)
            {
                var w = b.W[i];
                if (w.Bone == null || (w.Pos - pos).sqrMagnitude > (r + 0.04f) * (r + 0.04f)) continue;
                if (w.T != null) activeTrickles--;
                FreeWound(w); w.T = null; w.Bone = null;
                b.W.RemoveAt(i); n++;
            }
            return n;
        }

        const int OpenSlots = 32;
        static readonly Vector4[] openA = new Vector4[OpenSlots], openB = new Vector4[OpenSlots];
        static readonly List<(float d, Vector4 a, Vector4 b)> openTmp = new List<(float, Vector4, Vector4)>();
        static readonly int _BFOpenA = Shader.PropertyToID("_BFOpenA"), _BFOpenB = Shader.PropertyToID("_BFOpenB"), _BFOpenCount = Shader.PropertyToID("_BFOpenCount");
        static int lastOpenCount = -1;
        static Vector3 openCamP, openCamF; static int openFrame = -100;
        internal static int OpeningsReused;
        static readonly System.Collections.Generic.Dictionary<System.IntPtr, bool> headNeck = new System.Collections.Generic.Dictionary<System.IntPtr, bool>();
        static bool HeadNeck(Transform t)
        {
            if (headNeck.TryGetValue(t.Pointer, out bool v)) return v;
            if (headNeck.Count > 4000) headNeck.Clear();
            var n = t.name; v = n.Contains("Head") || n.Contains("Neck");
            headNeck[t.Pointer] = v; return v;
        }
        internal static void PushOpenings()
        {
            var camO = Camera.main;
            if (camO != null)
            {
                var ct = camO.transform; Vector3 cpos = ct.position, cfwd = ct.forward; int f = Time.frameCount;
                if (f - openFrame < 4 && (cpos - openCamP).sqrMagnitude < 0.05f * 0.05f && Vector3.Dot(cfwd, openCamF) > 0.9994f)
                {
                    OpeningsReused++;
                    try { Atsuko.Gore.BodyCopy.PushField(); } catch (System.Exception e) { Plugin.Log.LogError("[Gore] shader hole openings: " + e.Message); }
                    return;
                }
                openFrame = f; openCamP = cpos; openCamF = cfwd;
            }
            openTmp.Clear();
            if (Plugin.KeepWoundsRoundOpenings.Value)
            {
                var cam = Camera.main;
                Vector3 cp = cam != null ? cam.transform.position : Vector3.zero;
                float k = Atsuko.Gore.BodyCopy.HolesOn ? Plugin.OpeningPaintCut.Value : 0.8f;
                foreach (var b in all.Values)
                    foreach (var o in b.NoFlesh)
                    {
                        if (o.Bone == null) continue;
                        Vector3 c = Fast.TPoint(o.Bone, o.LP);
                        Vector3 a = c, e = c;
                        if (o.LD != Vector3.zero) { Vector3 d = Fast.TDir(o.Bone, o.LD); a = c - d * 0.04f; e = c + d * 0.4f; }
                        bool exact = Atsuko.Gore.BodyCopy.HolesOn && !HeadNeck(o.Bone);
                        openTmp.Add(((c - cp).sqrMagnitude, new Vector4(a.x, a.y, a.z, o.R * k), new Vector4(e.x, e.y, e.z, exact ? 1f : 0f)));
                    }
            }
            try { Atsuko.Gore.BodyCopy.PushField(); } catch (System.Exception e) { Plugin.Log.LogError("[Gore] shader hole openings: " + e.Message); }
            if (openTmp.Count > OpenSlots) openTmp.Sort((x, y) => x.d.CompareTo(y.d));
            int n = Mathf.Min(openTmp.Count, OpenSlots);
            if (n == 0 && lastOpenCount == 0) return;
            for (int i = 0; i < n; i++) { openA[i] = openTmp[i].a; openB[i] = openTmp[i].b; }
            Spt5.SetGlobalVectorArray(_BFOpenA, openA);
            Spt5.SetGlobalVectorArray(_BFOpenB, openB);
            Shader.SetGlobalFloat(_BFOpenCount, n);
            lastOpenCount = n;
        }

        internal static bool InOpening(Body b, Vector3 pos, float margin = 0.03f)
        {
            if (b == null) return false;
            foreach (var o in b.NoFlesh) if (o.Bone != null && (Fast.TPoint(o.Bone, o.LP) - pos).sqrMagnitude < (o.R + margin) * (o.R + margin)) return true;
            return false;
        }

        internal static int LimbOff(IPlayer p, System.Collections.Generic.HashSet<Transform> bones, Transform cutBone, Vector3 C, Vector3 ax)
        {
            var b = p != null ? Get(p) : null;
            if (b == null || bones == null) return 0;
            int n = 0;
            bool Beyond(Transform bone, Vector3 lp) => bone != null && (bones.Contains(bone) && bone != cutBone || bone == cutBone && Vector3.Dot(Fast.TPoint(bone, lp) - C, ax) > 0.005f);
            for (int i = b.W.Count - 1; i >= 0; i--)
            {
                var w = b.W[i];
                if (!Beyond(w.Bone, w.LP)) continue;
                if (w.T != null) activeTrickles--;
                FreeWound(w); w.T = null; w.Bone = null;
                b.W.RemoveAt(i); n++;
            }
            for (int i = b.F.Count - 1; i >= 0; i--)
            {
                var f = b.F[i];
                if (!Beyond(f.Bone, f.LP)) continue;
                Flesh.Free(f);
                b.F.RemoveAt(i); n++;
            }
            n += Gush.DropBones(bones, cutBone, C, ax);
            return n;
        }

        static void FreeWound(Wound w)
        {
            if (w.Slot >= 0 && World.Wounds != null) World.Free(World.Wounds, w.Slot, w.Id);
            w.Slot = -1;
        }

        static void PutWound(Wound w, float now)
        {
            if (w.Bone == null || !World.Owns(World.Wounds, w.Slot, w.Id)) { w.Slot = -1; return; }
            Vector3 p = w.Pos;
            Vector3 n = w.Nrm;
            Vector3 down = Vector3.ProjectOnPlane(w.DownW, n);
            if (down.sqrMagnitude < 1e-6f) return;
            World.PutWound(w.Slot, p, n, down.normalized, w.R, w.Seed, w.HitAt, w.BleedUntil, w.Trail, 0.25f * Plugin.FlowSpeed.Value, w.F);
            w.LastP = p; w.LastN = n; w.Written = w.BleedUntil;
        }

        internal static int StillSkipped;
        internal static int OffScreen, OffScreenMost;
        internal static int StillCount { get { int n = 0; foreach (var kv in all) if (kv.Value.Idle) n++; return n; } }
        static bool Still(Body b, float now)
        {
            if (!b.Dead || now - b.DeadAt < 6f || now - b.HeadHitAt < 8f) { b.Idle = false; return false; }
            Transform probe = null;
            for (int i = 0; i < b.W.Count && !Fast.Alive(probe); i++) probe = b.W[i].Bone;
            if (!Fast.Alive(probe)) probe = b.Root;
            if (!Fast.Alive(probe)) return false;
            Vector3 p = Fast.Pos(probe);
            if ((p - b.IdleP).sqrMagnitude > 0.01f * 0.01f) { b.IdleP = p; b.Idle = false; return false; }
            for (int i = 0; i < b.W.Count; i++) if (b.W[i].T != null) { b.Idle = false; return false; }
            b.Idle = true;
            return true;
        }

        static void MoveWounds(Body b, float now, bool far)
        {
            for (int i = 0; i < b.W.Count; i++)
            {
                var w = b.W[i];
                if (w.Slot < 0) continue;
                if (w.Bone == null) { FreeWound(w); continue; }
                if (far && now < w.NextMove) continue;
                w.NextMove = now + 0.25f;
                bool steered = false;
                { Vector3 fn = w.Nrm, fd = Vector3.ProjectOnPlane(w.DownW, fn); if (fd.sqrMagnitude > 1e-6f) steered = w.F.Tick(now, fn, fd.normalized, w.BleedUntil); }
                Vector3 p = Fast.TPoint(w.Bone, w.LP);
                if (!steered && (p - w.LastP).sqrMagnitude < 0.0005f * 0.0005f && w.Written == w.BleedUntil
                    && Vector3.Dot(Fast.TDir(w.Bone, w.LN), w.LastN) > 0.9998f) continue;
                PutWound(w, now);
            }
        }

        static int lateFrame = -10;
        internal static void LateMove()
        {
            lateFrame = Time.frameCount;
            float now = Time.time;
            foreach (var kv in all)
            {
                var b = kv.Value;
                if (!b.MoveNow || b.Gone) continue;
                b.MoveNow = false;
                CalMods.Enter(b.Cal);
                try { if (World.Wounds != null) MoveWounds(b, now, b.MoveSlow); } catch (Exception e) { Blood.Fault("wet wounds", e); }
                try { if (World.Flesh != null) Flesh.Move(b, now, b.MoveSlow); } catch (Exception e) { Blood.Fault("flesh wounds", e); }
                try { if (World.CutEdges != null) CutEdge.Move(b, now, b.MoveSlow); } catch (Exception e) { Blood.Fault("cut edges", e); }
                finally { CalMods.Done(); }
            }
        }

        internal static void Tick(Vector3 cam)
        {
            if (Time.frameCount - lateFrame > 2) { try { LateMove(); World.FlushBodies(); } catch (Exception e) { Blood.Fault("body decals", e); } lateFrame = -10; }
            float now = Time.time, max = Plugin.MaxDistance.Value, max2 = max * max;
            gone.Clear();
            Transform eye = null; try { eye = Blood.Eye(); } catch { }
            bool offOn = Plugin.OffScreenSlow.Value && eye != null;
            Vector3 fwd = offOn ? eye.forward : Vector3.forward, ep = offOn ? eye.position : cam;
            float cosA = Mathf.Cos(Plugin.OffScreenAngle.Value * Mathf.Deg2Rad);
            int offNow = 0;
            foreach (var kv in all)
            {
                var b = kv.Value;
                if (b.Gone) { gone.Add(kv.Key); continue; }
                Vector3 rootP = Fast.Pos(b.Root);
                float d2 = (rootP - cam).sqrMagnitude;
                bool far = d2 > max2 && !ScopeReach.Far(rootP);
                b.LightFar = Plugin.LightMode.Value && d2 > Plugin.LightFar.Value * Plugin.LightFar.Value;
                if (!far && b.FarHits.Count > 0 && now >= nextFarFlush)
                {
                    nextFarFlush = now + 0.05f;
                    try { MakeFarHitsReal(b); } catch (Exception e) { b.FarHits.Clear(); Blood.Fault("distant blood", e); }
                    b.NextIdle = 0f;
                }
                if (!far && b.Planted.Count > 0 && now >= nextFarFlush)
                {
                    nextFarFlush = now + 0.05f;
                    try { foreach (var h in b.Planted) { CalMods.Enter(h.Cal); Blood.OnPlanted(b, h); } }
                    catch (Exception e) { Blood.Fault("corpse wounds (other mod)", e); }
                    finally { CalMods.Done(); }
                    b.Planted.Clear();
                    b.NextIdle = 0f;
                }
                if (Still(b, now)) { if (now < b.NextIdle) { StillSkipped++; continue; } b.NextIdle = now + 0.25f; }
                bool slow = far;
                if (!slow && offOn)
                {
                    Vector3 to = rootP + Vector3.up * 0.9f - ep;
                    float dist = to.magnitude;
                    if (dist > 3f && Vector3.Dot(to, fwd) < dist * cosA - 1.2f) { slow = true; offNow++; }
                }
                if (!slow && Sight.Hidden(b.Root, rootP)) { slow = true; offNow++; }
                CalMods.Enter(b.Cal);
                b.MoveNow = true; b.MoveSlow = slow;
                try { TickBody(b, now, far, slow && !far); }
                catch (Exception e) { Blood.Fault("body", e); gone.Add(kv.Key); }
            }
            CalMods.Done();
            OffScreen = offNow; if (offNow > OffScreenMost) OffScreenMost = offNow;
            foreach (var p in gone)
            {
                if (all.TryGetValue(p, out var b)) { foreach (var w in b.W) { if (w.T != null) activeTrickles--; FreeWound(w); } foreach (var f in b.F) Flesh.Free(f); foreach (var e in b.E) CutEdge.Free(e); }
                all.Remove(p);
            }
            if (activeTrickles < 0) activeTrickles = 0;
            try { TickSelf(now); } catch (Exception e) { Blood.Fault("own drips", e); }
        }

        static int BleedLevel(IHealthController hc)
        {
            int lvl = 0;
            foreach (var e in hc.GetAllActiveEffects())
            {
                string en = Spt5.Il2Name(e);
                if (en == "HeavyBleeding") return 2;
                if (en == "LightBleeding") lvl = 1;
            }
            return lvl;
        }

        internal static float LastDeathAt = -100f; internal static int LastDeathFrame = -100;
        static void TickBody(Body b, float now, bool far, bool offView = false)
        {
            if (!b.Dead && now - LastDeathAt < 0.25f && b.P != null && b.P.HealthController != null && !b.P.HealthController.IsAlive) b.NextCheck = now;
            if (now >= b.NextCheck)
            {
                b.NextCheck = now + 0.5f;
                var hc = b.P?.HealthController;
                bool alive = b.Foreign ? !b.ForeignDead : (hc == null || hc.IsAlive);
                if (!alive && !b.Dead)
                {
                    b.Dead = true; b.DeadAt = now; b.KillHit = b.HitSeq;
                    b.ForgetColliders();
                    b.SettlePos = b.Centre(); b.SettleAt = now;
                    foreach (var w in b.W) w.BleedUntil = Mathf.Max(w.BleedUntil, now + Rand(50f, 100f) * Plugin.BleedTime.Value);
                    try { Blast.OnDeath(b); } catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] blast check: " + e.Message); }
                }
                b.Bleed = 0;
                if (alive && hc != null)
                {
                    try { b.Bleed = BleedLevel(hc); } catch { }
                    if (b.Bleed > 0) foreach (var w in b.W) w.BleedUntil = Mathf.Max(w.BleedUntil, now + 3f);
                }
            }
            if (!far && !b.HeadDone && now - b.HeadHitAt < 8f && Plugin.HeadFloorSplat.Value > 0f)
                try { HeadFloor(b, now); } catch (Exception e) { b.HeadDone = true; Plugin.Log.LogWarning("[BloodFlow] head floor: " + e.Message); }
            if (far || b.W.Count == 0) return;

            bool anyBleeding = false;
            for (int i = 0; i < b.W.Count; i++)
            {
                var w = b.W[i];
                if (w.Bone == null) continue;
                bool bleeding = now < w.BleedUntil;
                anyBleeding |= bleeding;
                if (w.T != null && now >= w.T.Next) Step(b, w, now);
                if (!bleeding || w.T != null || !Plugin.Trickles.Value || b.LightFar || now < w.NextTrickle || activeTrickles >= 20) continue;
                if (offView && b.Dead && !Plugin.OffViewTrickles.Value) continue;
                StartTrickle(b, w, now);
            }

            if (Plugin.Drips.Value && Plugin.DripRate.Value > 0f && !b.Dead && anyBleeding && now >= b.NextDrip)
            {
                b.NextDrip = now + (b.Bleed == 2 ? Rand(0.25f, 0.6f) : b.Bleed == 1 ? Rand(0.6f, 1.4f) : Rand(1.2f, 2.5f)) / Plugin.DripRate.Value;
                var w = b.W[UnityEngine.Random.Range(0, b.W.Count)];
                if (w.Bone != null && now < w.BleedUntil) DripDown(b, w.Pos, (b.Bleed == 2 ? 1.4f : 1f) * w.Strength, true);
            }

            if (Plugin.Pools.Value && b.Dead && !b.PoolMade && now - b.DeadAt > 1.2f)
            {
                if (now - b.SettleAt > 0.4f)
                {
                    var c = b.Centre();
                    if ((c - b.SettlePos).sqrMagnitude > 0.03f * 0.03f && now - b.DeadAt < 8f) { b.SettlePos = c; b.SettleAt = now; }
                    else MakePool(b);
                }
            }
            if (b.Dead && b.PoolMade && Plugin.PoolsFollow.Value && now >= b.NextFollow) { b.NextFollow = now + 0.2f; Follow(b, now); }
        }

        static void StartTrickle(Body b, Wound w, float now)
        {
            w.Trickles++;
            float gap = b.Dead ? Rand(2.5f, 5f) : b.Bleed == 2 ? Rand(1.5f, 3f) : Rand(4f, 8f);
            w.NextTrickle = now + gap / w.Strength;
            var p = w.Pos;
            float soak = (0.04f + 0.012f * Mathf.Min(w.Trickles, 6)) * Plugin.WoundSize.Value * (w.Exit ? 1.3f : 1f);
            bool paint = !Wet || w.Slot < 0;
            if (paint) BodyPaint.Add(new BodyPaint.Stamp { B = b, P = p, N = w.Nrm, Size = soak, H = 0.12f, Tex = BodyPaint.Pick(Tex.Soak) }, false);
            if (paint) BodyPaint.Add(new BodyPaint.Stamp { B = b, P = p, N = w.Nrm, Size = Rand(0.012f, 0.02f) * Mathf.Sqrt(w.Strength) * Plugin.WoundSize.Value, H = 0.08f, Tex = BodyPaint.Pick(Tex.Dot) }, false);
            w.T = new Trickle
            {
                Pos = p,
                N = w.Nrm,
                Max = UnityEngine.Random.Range(10, 26) + (int)(w.Strength * 6f),
                Next = now + 0.06f,
                Size = Rand(0.014f, 0.022f) * Mathf.Sqrt(w.Strength) * Plugin.WoundSize.Value,
            };
            activeTrickles++;
        }

        static void Step(Body b, Wound w, float now)
        {
            var t = w.T;
            Vector3 next = t.Pos + Vector3.down * Rand(0.015f, 0.025f) + Vector3.ProjectOnPlane(UnityEngine.Random.insideUnitSphere * 0.004f, t.N);
            if (!Surface(b, next, t.N, out var hp, out var hn))
            {
                DripDown(b, t.Pos, 0.8f);
                End(w);
                return;
            }
            Vector3 seg = hp - t.Pos;
            float sl = seg.magnitude;
            bool paint = !Wet || w.Slot < 0;
            if (sl > 0.002f && paint)
                BodyPaint.Add(new BodyPaint.Stamp { B = b, P = (hp + t.Pos) * 0.5f, N = (hn + t.N).normalized, Up = seg / sl, Size = t.Size * 0.55f, Len = sl * 0.75f + t.Size * 0.4f, H = 0.06f, Tex = BodyPaint.Pick(Tex.Dot) }, false);
            t.Pos = hp; t.N = hn; t.Steps++;
            TrickleSteps++;
            t.Size *= 0.98f;
            if (hn.y > 0.75f && t.Steps > 2)
            {
                if (paint) BodyPaint.Add(new BodyPaint.Stamp { B = b, P = hp, N = hn, Size = t.Size * 2.5f, H = 0.06f, Tex = BodyPaint.Pick(Tex.Soak) }, false);
                End(w);
                return;
            }
            if (hn.y < -0.55f) { DripDown(b, hp, 0.9f); End(w); return; }
            if (t.Steps >= t.Max) { End(w); return; }
            t.Next = now + (b.Dead ? Rand(0.06f, 0.11f) : Rand(0.035f, 0.07f)) / Plugin.FlowSpeed.Value;
        }

        static void End(Wound w) { w.T = null; activeTrickles--; }

        internal static bool Surface(Body b, Vector3 p, Vector3 n, out Vector3 hp, out Vector3 hn)
        {
            hp = p; hn = n;
            float best = float.MaxValue;
            var cols = b.Colliders();
            var ray = new Ray(p + n * 0.1f, -n);
            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (c == null) continue;
                if (c.Raycast(ray, out var h, 0.2f) && h.distance < best) { best = h.distance; hp = h.point; hn = h.normal; }
            }
            if (best < float.MaxValue) return true;
            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (c == null || c.Is<MeshCollider>()) continue;
                if ((c.ClosestPoint(p) - p).sqrMagnitude < 0.0001f) return true;
            }
            return false;
        }

        static void HeadFloor(Body b, float now)
        {
            if (b.HeadT == null) b.HeadT = b.P.As<Player>()?.PlayerBones?.Head?.Original;
            if (b.HeadT == null) { b.HeadDone = true; return; }
            Vector3 pos = b.HeadT.position;
            float dt = Mathf.Max(Time.deltaTime, 1e-3f);
            Vector3 v = b.HeadSeen ? (pos - b.HeadLast) / dt : Vector3.zero;
            b.HeadLast = pos;
            if (!b.HeadSeen) { b.HeadSeen = true; b.HeadMinVy = 0f; return; }
            if (v.y < b.HeadMinVy) { b.HeadMinVy = v.y; b.HeadFallV = v; }
            if (b.HeadMinVy > -0.9f || v.y < -0.3f) return;
            bool dead = b.Dead;
            if (!dead) { var hc = b.P?.HealthController; dead = hc != null && !hc.IsAlive; }
            if (!dead) { b.HeadMinVy = 0f; return; }
            if (!Spray.Ground(pos + Vector3.up * 0.05f, 0.4f, b.Root, out var g)) { b.HeadMinVy = 0f; return; }
            b.HeadDone = true;
            float fall = Mathf.Clamp01((-b.HeadMinVy - 0.9f) / 3f);
            float half = Rand(0.2f, 0.32f) * Mathf.Lerp(0.85f, 1.15f, fall) * Mathf.Sqrt(Mathf.Clamp(b.HeadPunch, 0.6f, 1.6f)) * Plugin.HeadFloorSplat.Value * Plugin.SpatterSize.Value;
            Spray.HeadFloor(g.point, g.normal, b.HeadFallV, half);
        }

        internal static void DripDown(Body b, Vector3 from, float strength, bool trail = false)
        {
            if (!World.Ready) return;
            float spr = trail ? Plugin.DripSpread.Value : 0f;
            if (spr > 0f) { var o = UnityEngine.Random.insideUnitCircle * spr; from += new Vector3(o.x, 0f, o.y); }
            if (!Spray.Ground(from + Vector3.down * 0.02f, 2.5f, b?.Root, out var h)) return;
            float fall = Mathf.Sqrt(2f * Mathf.Max(0.05f, from.y - h.point.y) / 9.81f);
            Spray.Drop(h.point, h.normal, Rand(0.012f, 0.024f) * Mathf.Sqrt(strength) * Plugin.DripSize.Value, fall);
            DripsMade++;
        }

        internal static void HitPool(Body b, Vector3 wound, float strength)
        {
            if (!Plugin.Pools.Value || !Plugin.HitPools.Value || b == null || !b.Dead || !World.Ready) return;
            float now = Time.time;
            if (now < b.NextHitPool || b.HitPools.Count >= 6) return;
            if (!Spray.Ground(wound + Vector3.up * 0.1f, 2f, b.Root, out var h) || h.normal.y < 0.6f) return;
            if (b.Pool != null && (h.point - b.Pool.C).sqrMagnitude < Mathf.Max(0.3f, b.Pool.LastR * 0.7f) * Mathf.Max(0.3f, b.Pool.LastR * 0.7f)) return;
            foreach (var q in b.HitPools) if ((q - h.point).sqrMagnitude < 0.3f * 0.3f) return;
            b.NextHitPool = now + 1f;
            b.HitPools.Add(h.point);
            float r = Mathf.Clamp(0.12f + 0.05f * strength, 0.12f, 0.3f) * Plugin.PoolSize.Value * CalMods.Now(CalMods.K("pool")) * UnityEngine.Random.Range(0.8f, 1.15f);
            Spray.Pool(h.point, h.normal, r, true, b.Root);
            PoolsMade++;
        }

        static float PoolStrength(Body b)
        {
            float strength = 0f;
            foreach (var w in b.W) strength += w.Strength * (w.Exit ? 1.4f : 1f);
            return strength;
        }

        static void MakePool(Body b)
        {
            b.PoolMade = true;
            if (!World.Ready) return;
            Vector3 c = b.Centre();
            Wound low = null;
            foreach (var w in b.W) if (w.Bone != null && (low == null || w.Pos.y < low.Pos.y)) low = w;
            Vector3 from = low != null ? Vector3.Lerp(c, low.Pos, 0.4f) : c;
            if (!Spray.Ground(from + Vector3.up * 0.3f, 2.5f, b.Root, out var h) || h.normal.y < 0.6f)
            {
                if (!Spray.Ground(c + Vector3.up * 0.3f, 2.5f, b.Root, out h) || h.normal.y < 0.6f) return;
            }
            b.PoolR = Mathf.Clamp(0.18f + 0.07f * PoolStrength(b), 0.2f, 0.7f) * Plugin.PoolSize.Value * b.CalPool;
            b.Pool = Spray.Pool(h.point, h.normal, b.PoolR, true, b.Root);
            b.PoolAt = new Vector3(c.x, h.point.y, c.z); b.LastSmear = b.PoolAt; b.PoolsHere = 1; b.DragLast = c;
            PoolsMade++;
        }

        static void Follow(Body b, float now)
        {
            if (!World.Ready) return;
            Vector3 c = b.Centre();
            Vector3 step = c - b.DragLast; step.y = 0f;
            b.DragLast = c;
            bool bleeding = false;
            foreach (var w in b.W) if (now < w.BleedUntil) { bleeding = true; break; }
            if (step.sqrMagnitude < 0.03f * 0.03f)
            {
                b.Sliding = 0; b.DragDist = 0f; b.DragOn = false; b.DragTrail = 0f;
                b.LastSmear = new Vector3(c.x, b.LastSmear.y, c.z);
            }
            else if (step.sqrMagnitude < 2f * 2f)
            {
                if (b.Sliding == 0)
                {
                    float r0 = b.Pool != null ? b.Pool.LastR : b.PoolR * 0.5f;
                    Vector3 fromPool = c - b.PoolAt; fromPool.y = 0f;
                    float poolWet = r0 > 0.1f && fromPool.magnitude < r0 + 0.3f ? Mathf.Clamp01(r0 / 0.35f) : 0f;
                    b.Wet = Mathf.Max(b.Wet, poolWet);
                }
                b.Sliding++;
                b.DragDist += step.magnitude;
                if (!b.DragOn && (b.Sliding >= 3 || b.DragDist > 0.35f)) b.DragOn = true;
                if (b.DragOn && Spray.Ground(c + Vector3.up * 0.3f, 2.5f, b.Root, out var h) && h.normal.y >= 0.5f)
                {
                    Vector3 seg = h.point - b.LastSmear; seg.y = 0f;
                    float wet = Mathf.Max(b.Wet, bleeding ? 0.5f : 0f);
                    if (seg.magnitude >= 0.3f && seg.magnitude < 2.5f && wet > 0.08f)
                    {
                        float width = Mathf.Clamp(0.05f + 0.02f * PoolStrength(b), 0.06f, 0.16f) * (0.55f + 0.75f * wet) * Rand(0.85f, 1.15f);
                        Vector3 a = new Vector3(b.LastSmear.x, h.point.y, b.LastSmear.z);
                        float wetB = wet * Mathf.Exp(-seg.magnitude / (2.5f * Plugin.DragLength.Value));
                        if (b.DragTrail <= 0f) b.DragSeed = UnityEngine.Random.Range(1f, 90f);
                        Spray.DragMark(a, h.point, h.normal, width * 2.2f, wet, wetB, b.DragTrail + seg.magnitude * 0.5f, b.DragSeed);
                        b.DragTrail += seg.magnitude;
                        if (bleeding && UnityEngine.Random.value < 0.5f) DripDown(b, c, 0.8f);
                        b.Wet *= Mathf.Exp(-seg.magnitude / (2.5f * Plugin.DragLength.Value));
                        b.LastSmear = h.point;
                    }
                    else if (seg.magnitude >= 2.5f || wet <= 0.08f) b.LastSmear = h.point;
                }
            }
            if (!Spray.Ground(c + Vector3.up * 0.3f, 2.5f, b.Root, out var g) || g.normal.y < 0.5f) return;
            Vector3 away = g.point - b.PoolAt; away.y = 0f;
            float r = b.Pool != null ? b.Pool.LastR : 0f;
            if (away.magnitude <= Mathf.Max(0.5f, r * 1.1f)) { b.MoveAt = 0f; return; }
            if (b.MoveAt <= 0f || (g.point - b.MovePos).sqrMagnitude > 0.1f * 0.1f) { b.MoveAt = now; b.MovePos = g.point; return; }
            if (now - b.MoveAt < 1f) return;
            b.MoveAt = 0f;
            Spray.Freeze(b.Pool);
            b.Pool = null;
            b.PoolAt = g.point;
            b.Wet = 0f;
            if (bleeding && b.PoolsHere < 8 && g.normal.y > 0.6f)
            {
                b.PoolR = Mathf.Max(0.12f, b.PoolR * 0.8f);
                b.Pool = Spray.Pool(g.point, g.normal, b.PoolR, true, b.Root);
                b.PoolsHere++;
                PoolsMade++;
            }
        }

        static void TickSelf(float now)
        {
            if (!Plugin.Drips.Value || !Plugin.DripsSelf.Value || Plugin.DripRate.Value <= 0f || !World.Ready) return;
            var gw = Comfort.Common.Singleton<GameWorld>.Instance;
            var me = gw?.MainPlayer;
            if (me == null || me.HealthController == null || !me.HealthController.IsAlive) return;
            if (now >= selfNextCheck) { selfNextCheck = now + 1f; try { selfBleed = BleedLevel(me.HealthController); } catch { selfBleed = 0; } }
            if (selfBleed == 0 || now < selfNextDrip) return;
            selfNextDrip = now + (selfBleed == 2 ? Rand(0.25f, 0.6f) : Rand(0.8f, 1.8f)) / Plugin.DripRate.Value;
            var off = UnityEngine.Random.insideUnitCircle * 0.18f;
            DripDown(Get(me), me.Position + new Vector3(off.x, 1.0f, off.y), selfBleed == 2 ? 1.4f : 1f, true);
        }
    }
}
