using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using Comfort.Common;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class Shots
    {
        sealed class Pending
        {
            public Player P; public Transform Bone; public Collider Col; public EBodyPart Part; public bool Neck, WasAlive;
            public Vector3 At, Dir, N;
            public float Strength, Due, Until, Energy, Pen, Frag; public int Tries, Frame, Pellets = 1; public object ShotRef;
            public string Cal;
            public int Round = 1; public string Shooter; public float Born, Dist; public List<(Vector3 At, Vector3 Dir, float E)> Pel;
            public bool Slow;
            public bool Told;
            public int Auth, Seed, ForcedGate = 9;
        }

        static readonly List<Pending> pending = new List<Pending>();
        static readonly System.Diagnostics.Stopwatch tickWatch = new System.Diagnostics.Stopwatch();
        static int deferred;
        static readonly HashSet<(Shot, Vector3)> seen = new HashSet<(Shot, Vector3)>()   ;
        static int seenFrame;
        static int made, neckSkipped, lateLogs, cuts;
        static readonly Dictionary<int, (int frame, float time)> diedAt = new Dictionary<int, (int, float)>();
        internal static void Died(Player p)
        {
            try
            {
                if (p == null) return;
                if (diedAt.Count > 128) { var old = new List<int>(); foreach (var kv in diedAt) if (Time.time - kv.Value.time > 5f) old.Add(kv.Key); foreach (var k in old) diedAt.Remove(k); }
                diedAt[p.GetInstanceID()] = (Time.frameCount, Time.time);
            }
            catch { }
        }
        static bool JustDied(Player p) => p != null && diedAt.TryGetValue(p.GetInstanceID(), out var t) && (Time.frameCount - t.frame <= 2 || Time.time - t.time < 0.1f);
        static int justKilledLogs, megaLogs;
        internal static bool Waiting(Player p) { foreach (var q in pending) if (q.P == p) return true; return false; }

        internal static void Hit(Shot s, PlayerHitInfo hi)
        {
            try
            {
                if (s != null) try { BodyFreeze.HitNear(s.HitPoint); } catch { }
                if (!Plugin.FromShots.Value || s == null || GoreSync.Headless) return;
                Atsuko.BloodFlow.CalMods.ForShot(s);
                if (!(s.HittedBallisticCollider.As<BodyPartCollider>() is BodyPartCollider bpc)) { if (!GearHit(s)) PieceHit(s); return; }
                Take(s, bpc);
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] hit: " + e.Message); }
            finally { Atsuko.BloodFlow.CalMods.Done(); }
        }

        static int gearLogs;
        static bool GearHit(Shot s)
        {
            var c = s.HitCollider;
            if (c == null) return false;
            var p = c.GetComponentInParent<Player>();
            if (p == null || p.IsYourPlayer) return false;
            BodyPartCollider best = null; float bd = float.MaxValue;
            var head = p.PlayerBones?.Head?.Original;
            bool onHead = head != null && c.transform.IsChildOf(head);
            foreach (var b in p.GetComponentsInChildren<BodyPartCollider>(false))
            {
                if (b == null || b.Collider == null || !b.Collider.enabled) continue;
                if (onHead && b.BodyPartType != EBodyPart.Head) continue;
                if (b.BodyPartColliderType == EBodyPartColliderType.NeckFront || b.BodyPartColliderType == EBodyPartColliderType.NeckBack) continue;
                float d = (b.Collider.ClosestPoint(s.HitPoint) - s.HitPoint).sqrMagnitude;
                if (d < bd) { bd = d; best = b; }
            }
            if (best == null || bd > 0.12f * 0.12f) return false;
            if (gearLogs++ < 12) Plugin.Detail($"[Gore] hit on worn gear '{c.name}' (layer {LayerMask.LayerToName(c.gameObject.layer)}) of {p.Profile?.Nickname}: counted as a hit on {best.BodyPartType}{(onHead ? " (head gear)" : "")}, {Mathf.Sqrt(bd) * 100f:0.0} cm off it");
            Take(s, best);
            return true;
        }

        static int sameBulletLogs;
        static void Take(Shot s, BodyPartCollider bpc)
        {
            try
            {
                if (Time.frameCount != seenFrame) { seen.Clear(); seenFrame = Time.frameCount; }
                if (!seen.Add((s, s.HitPoint))) return;
                var p = bpc.Player.As<Player>();
                if (p == null || p.IsYourPlayer) return;
                var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                var bone = col != null ? col.transform : bpc.transform;
                float cal = s.BulletDiameterMilimeters > 0.5f ? Mathf.Clamp(s.BulletDiameterMilimeters / 7.62f, 0.6f, 1.6f) : 1f;
                float energy = Mathf.InverseLerp(150f, 900f, Mathf.Sqrt(Atsuko.BloodFlow.FarShot.V2(s)));
                Vector3 dir = s.Direction.sqrMagnitude > 1e-6f ? s.Direction.normalized : -s.HitNormal;
                bool alive = Living(p);
                float mass = Mass(s);
                float e = mass > 0f ? 0.5f * mass * 0.001f * Atsuko.BloodFlow.FarShot.V2(s) : 0f;
                string shooter0 = Spt5.ShooterId(s);
                if (!alive)
                {
                    int au = BodySync.On ? GoreSync.Authority(shooter0) : 0;
                    if (au == 1) BodySync.Claim(p, "shot");
                    if (au != 2) Ragdolls.Shot(col, dir, s.HitPoint, e > 0f ? e : 1500f * energy);
                }
                else
                {
                    int au = BodySync.On ? GoreSync.Authority(shooter0) : 0;
                    if (au != 2) Ragdolls.Shot(col, dir, s.HitPoint, e > 0f ? e : 1500f * energy, p, true, au == 1);
                }
                var botMode = Atsuko.BloodFlow.BotShots.Of(s);
                if (botMode == Atsuko.BloodFlow.BotShots.Mode.Simple || botMode == Atsuko.BloodFlow.BotShots.Mode.Off) return;
                bool slow = botMode == Atsuko.BloodFlow.BotShots.Mode.Spread && !Atsuko.BloodFlow.BotShots.Close(s.HitPoint);
                int round = 1; try { round = Mathf.Max(1, (s.Ammo?.Template.As<EFT.InventoryLogic.AmmoTemplate>())?.ProjectileCount ?? 1); } catch { }
                bool neck = bpc.BodyPartColliderType == EBodyPartColliderType.NeckFront || bpc.BodyPartColliderType == EBodyPartColliderType.NeckBack;
                var hb = round > 1 && bpc.BodyPartType == EBodyPart.Head && !neck ? p.PlayerBones?.Head?.Original : null;
                foreach (var q in pending)
                    if (q.P == p && q.Part == bpc.BodyPartType && (q.Frame == Time.frameCount && (round > 1 || q.Round > 1 || bpc.BodyPartType == EBodyPart.Head || !Voxels.OwnHoles || ReferenceEquals(q.ShotRef, s)) || round > 1 && q.Round > 1 && q.Shooter == shooter0 && Time.time - q.Born < 0.05f))
                    {
                        if (!slow) q.Slow = false;
                        if (Spt5.Same(q.ShotRef, s))
                        {
                            q.Energy = Mathf.Max(q.Energy, e); q.Pen = Mathf.Max(q.Pen, s.PenetrationPower); q.Frag = Mathf.Max(q.Frag, s.FragmentationChance);
                            if (sameBulletLogs++ < 10) Plugin.Detail($"[Gore] same bullet hit {p.Profile?.Nickname} {bpc.BodyPartType} again ({bpc.BodyPartColliderType}): not added ({e:0} J)");
                            return;
                        }
                        if (hb != null) (q.Pel ?? (q.Pel = new List<(Vector3, Vector3, float)>())).Add((hb.InverseTransformPoint(s.HitPoint), hb.InverseTransformDirection(dir), e));
                        if (q.Neck && !neck) { q.Neck = false; q.Bone = bone; q.Col = col; q.At = bone.InverseTransformPoint(s.HitPoint); q.Dir = bone.InverseTransformDirection(dir); q.N = bone.InverseTransformDirection(s.HitNormal); }
                        q.Energy += e; q.Pen = Mathf.Max(q.Pen, s.PenetrationPower); q.Frag = Mathf.Max(q.Frag, s.FragmentationChance); q.Pellets++; q.Strength = Mathf.Max(q.Strength, cal * (0.7f + 0.6f * energy)) + 0.08f;
                        return;
                    }
                string shooter = shooter0;
                bool killedNow = !alive && JustDied(p);
                if (killedNow && justKilledLogs++ < 12) Plugin.Detail($"[Gore] killing shot on {p.Profile?.Nickname} {bpc.BodyPartType}: died with this hit");
                if (slow)
                {
                    int waiting = 0, oldest = -1;
                    for (int k = 0; k < pending.Count; k++) if (pending[k].Slow) { waiting++; if (oldest < 0 || pending[k].Born < pending[oldest].Born) oldest = k; }
                    if (waiting >= Atsuko.BloodFlow.BotShots.MostGore) { pending.RemoveAt(oldest); Atsuko.BloodFlow.BotShots.Dropped++; }
                }
                pending.Add(new Pending
                {
                    Slow = slow, Auth = GoreSync.Authority(shooter), Cal = Atsuko.BloodFlow.CalMods.CurrentCal,
                    P = p, Bone = bone, Col = col, Part = bpc.BodyPartType, Round = round, Shooter = shooter0, Born = Time.time, Dist = Vector3.Distance(s.MasterOrigin, s.HitPoint) + Atsuko.BloodFlow.FarShot.Metres,
                    Pel = hb != null ? new List<(Vector3, Vector3, float)> { (hb.InverseTransformPoint(s.HitPoint), hb.InverseTransformDirection(dir), e) } : null,
                    Neck = neck,
                    At = bone.InverseTransformPoint(s.HitPoint), Dir = bone.InverseTransformDirection(dir), N = bone.InverseTransformDirection(s.HitNormal),
                    Strength = cal * (0.7f + 0.6f * energy), Due = Time.time + (round > 1 ? 0.04f : 0f), Until = Time.time + 2.5f , WasAlive = alive || killedNow, Energy = e, Pen = s.PenetrationPower, Frag = s.FragmentationChance, Frame = Time.frameCount, ShotRef = s
                });
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] hit: " + e.Message); }
        }

        static bool massBroken; static int massLogs;
        static float Mass(Shot s)
        {
            if (massBroken) return 0f;
            try
            {
                float m = Atsuko.BloodFlow.Spt5.MassOf(s);
                if (m <= 0f) return 0f;
                if (massLogs++ < 6) Plugin.Detail($"[Gore] round: {m:0.0} g, {Mathf.Sqrt(s.VelocitySqrMagnitude):0} m/s, {0.5f * m * 0.001f * s.VelocitySqrMagnitude:0} J");
                return m;
            }
            catch (Exception ex) { massBroken = true; Plugin.Log.LogWarning("[Gore] bullet mass: " + ex.Message); return 0f; }
        }

        static int gateLogs, headLogs;
        static int Merge(int a, int b) => a > 0 || b > 0 ? 1 : a == 0 || b == 0 ? 0 : -1;

        internal static float Power => (Plugin.RoundPower != null ? Plugin.RoundPower.Value : 1f) * Atsuko.BloodFlow.CalMods.X("power");
        internal static float Raw(float energyJ, float strength) => energyJ > 1f ? Mathf.Clamp(Mathf.Pow(energyJ / 1300f, 1f / 3f), 0.4f, 2.2f) : Mathf.Clamp(strength / 0.9f, 0.5f, 2f);
        internal static float Punch(float energyJ, float strength) => Mathf.Max(Plugin.MinPunch.Value, Raw(energyJ, strength)) * Power;

        static float PenT(Pending d) => d == null ? 0f : PenT(d.Pen, d.Energy, d.Round > 1, d.Frag);
        static float PenScale(Pending d) => d == null ? 1f : PenScaleOf(PenT(d)) * FragX(d.Frag, d.Energy, d.Round > 1);
        internal static float FragT(float frag, float energyJ, bool pellets)
        {
            if (Plugin.RealBallistics == null || !Plugin.RealBallistics.Value || Plugin.RealFrag == null || !Plugin.RealFrag.Value || frag <= 0f || pellets) return 0f;
            if (Plugin.RealBypassJ.Value > 0f && energyJ >= Plugin.RealBypassJ.Value) return 0f;
            float lo = Plugin.RealFragFrom.Value, hi = Mathf.Max(lo + 0.02f, Plugin.RealFragFull.Value);
            return Mathf.InverseLerp(lo, hi, frag);
        }
        internal static float FragX(float frag, float energyJ, bool pellets) { float f = FragT(frag, energyJ, pellets); return f <= 0f ? 1f : Mathf.Lerp(1f, Plugin.RealFragPunch.Value, f); }
        internal static float PenT(float pen, float energyJ, bool pellets, float frag = 0f)
        {
            if (Plugin.RealBallistics == null || !Plugin.RealBallistics.Value || pen <= 0f || pellets) return 0f;
            if (Plugin.RealBypassJ.Value > 0f && energyJ >= Plugin.RealBypassJ.Value) return 0f;
            float lo = Plugin.RealSoftPen.Value, hi = Mathf.Max(lo + 0.5f, Plugin.RealCleanPen.Value);
            return Mathf.InverseLerp(lo, hi, pen) * (1f - FragT(frag, energyJ, pellets));
        }
        internal static float PenScaleOf(float t) => t <= 0f ? 1f : Mathf.Lerp(1f, Mathf.Clamp01(Plugin.RealCleanKeep.Value), t);
        internal static float TunnelChance(float t) => Mathf.Lerp(Plugin.HeadTunnel.Value, Mathf.Max(Plugin.HeadTunnel.Value, Plugin.RealCleanTunnel.Value), t);

        internal static bool Bot(Player p) { if (p == null) return false; if (p.IsAI) return true; try { return Atsuko.BloodFlow.Dummy.Is(p); } catch { return false; } }
        internal static bool Living(Player p)
        {
            if (p == null) return false;
            if (p.HealthController != null && p.HealthController.IsAlive) return true;
            if (p.IsAI) return false;
            try { return ((Component)p).GetComponentInChildren<EFT.Interactive.Corpse>(true) == null && ((Component)p).GetComponentInParent<EFT.Interactive.Corpse>() == null; }
            catch { return true; }
        }

        static int limbWaits;
        static int exitHoleLogs, exitMissLogs;
        internal static int exitOnCloth, exitOnCollider;
        static readonly int sT_exit_hole = Atsuko.Gore.Steps.Id("exit hole");
        static void ExitHole(Pending d, GoreBody b, bool limb, Vector3 ep, Vector3 en)
        { long __st2 = Atsuko.Gore.Steps.T0(); try {
            try
            {
                if (d.P == null || b == null || d.Bone == null || (b.Holes.Count >= Plugin.MaxHoles.Value && !Voxels.On)   ) return;
                if (Torso.NearPit(b, ep, 0.06f) || Cutter.HoleNear(b, ep, 1.2f)) return;
                bool limbKind = limb && Plugin.LimbInsides.Value;
                if (limbKind) { var ins = Limb.Ensure(d.P, b, d.Bone); if (ins == null) limbKind = false; else if (Limb.NearGash(ins, ep, 0.03f)) return; }
                float r = Plugin.HoleR(d.Strength) * Plugin.ExitMul(d.Strength);
                int opened0 = Cutter.Opened;
                bool cutOk; BodyCopy.MakingExit = true;
                try { cutOk = Cutter.PlainHole(d.P, b, ep, en, d.Bone, r, limbKind, true); } finally { BodyCopy.MakingExit = false; }
                if (cutOk)
                {
                    made++;
                    bool opened = Cutter.Opened > opened0;
                    if (opened) try { Blood.CutEdge(d.P, d.Bone, ep, en, r, 0.7f); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] exit hole rim: " + e.Message); }
                    if (opened ? exitHoleLogs++ < 20 : exitMissLogs++ < 20)
                        Plugin.Log.LogInfo($"[Gore] exit hole {(opened ? "cut" : "MISSED the clothes / skin (no rim painted)")} on {d.P.Profile?.Nickname} {d.Part}: r {r:0.000}{(limbKind ? " (limb)" : "")}; chest / belly exits on the clothes {exitOnCloth}, on the collider {exitOnCollider}");
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] exit hole: " + e.Message); }
        } finally { Atsuko.Gore.Steps.Add(sT_exit_hole, __st2); } }

        static bool LimbOpened(GoreBody b, Transform bone)
        {
            if (Plugin.LimbAfterCut == null || !Plugin.LimbAfterCut.Value || !Plugin.Cutting || !Plugin.LimbInsides.Value || !Plugin.LimbGashes.Value) return true;
            if (Limb.IsArm(bone)) return true;
            if (b == null || bone == null) return true;
            var cb = Cutter.CutBone(bone);
            return cb != null && b.Limbs.TryGetValue(cb, out var have) && have.Gashes.Count > 0;
        }

        static readonly List<Pending> aliveHits = new List<Pending>();
        static float nextAliveCheck; static int aliveLogs;
        static void KeepAlive(Pending d)
        {
            if (!Plugin.Cutting || d.Auth == 2 || d.Neck || d.Part == EBodyPart.Head || d.P == null || d.Bone == null) return;
            int mine = 0, oldest = -1;
            for (int k = 0; k < aliveHits.Count; k++) if (ReferenceEquals(aliveHits[k].P, d.P)) { if (oldest < 0) oldest = k; mine++; }
            if (mine >= 40 && oldest >= 0) aliveHits.RemoveAt(oldest);
            if (aliveHits.Count >= 400) aliveHits.RemoveAt(0);
            aliveHits.Add(d);
        }
        static void AliveTick()
        {
            float now = Time.time; if (now < nextAliveCheck) return; nextAliveCheck = now + 0.2f;
            int k = 0;
            for (int i = 0; i < aliveHits.Count; i++)
            {
                var d = aliveHits[i];
                if (d.P == null || d.Bone == null || !Fast.Alive(d.Bone)) { aliveHits.RemoveAt(i--); continue; }
                if (Living(d.P)) continue;
                aliveHits.RemoveAt(i--);
                d.WasAlive = false; d.Due = now + 0.03f * k++; d.Until = now + 5f; d.Frame = Time.frameCount;
                pending.Add(d);
            }
            if (k > 0 && aliveLogs++ < 20) Plugin.Log.LogInfo($"[Gore] {k} earlier hit(s) on a body that lived on after them: cut now that it is dead");
        }
        internal static void ClearAliveHits() => aliveHits.Clear();

        static readonly List<Pending> owed = new List<Pending>();
        static void Owe(Pending d)
        {
            bool limb = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm || d.Part == EBodyPart.LeftLeg || d.Part == EBodyPart.RightLeg;
            if (!limb || !Plugin.Dismember.Value) return;
            owed.Add(new Pending { P = d.P, Bone = d.Bone, Part = d.Part, At = d.At, Dir = d.Dir, Strength = d.Strength, Energy = d.Energy, Pen = d.Pen, Frag = d.Frag, Seed = d.Seed ^ 0x5bd1e995, Until = Time.time + 1.5f, WasAlive = true, Cal = d.Cal });
        }
        static readonly int sT_owed_hits = Atsuko.Gore.Steps.Id("owed hits");
        static void OwedTick()
        { long __st1 = Atsuko.Gore.Steps.T0(); try {
            float now = Time.time;
            for (int i = owed.Count - 1; i >= 0; i--)
            {
                var d = owed[i];
                if (d.P == null || d.Bone == null || now > d.Until) { owed.RemoveAt(i); continue; }
                if (Living(d.P)) continue;
                owed.RemoveAt(i);
                var st = UnityEngine.Random.state;
                UnityEngine.Random.InitState(d.Seed == 0 ? 1 : d.Seed);
                try
                {
                    Atsuko.BloodFlow.CalMods.Enter(d.Cal);
                    bool arm = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm;
                    float ease = Mathf.Max(0.01f, Plugin.DismemberEase.Value * Atsuko.BloodFlow.CalMods.X("limboff") * (arm ? Plugin.ArmEase.Value : Plugin.LegEase.Value));
                    float lpunch = Punch(d.Energy, d.Strength);
                    if (GoreApi.Spared(d.P)) continue;
                    if (Atsuko.BloodFlow.CalMods.X("limboff") <= 0f) continue;
                    bool big = lpunch >= Plugin.BigCutPunch.Value && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BigCutChance.Value * ease);
                    bool kill = UnityEngine.Random.value < Mathf.Clamp01(Plugin.KillLimbChance.Value * ease * Mathf.Pow(lpunch, 2f));
                    if (kill && !big && !LimbOpened(Cutter.Get(d.P), d.Bone)) kill = false;
                    if (!big && !kill) { if (cuts < 20) Plugin.Detail($"[Gore] owed limb on {d.P.Profile?.Nickname} {d.Part}: rolls said no (punch {lpunch:0.00})"); continue; }
                    Vector3 at = Fast.TPoint(d.Bone, d.At), dir = Fast.TDir(d.Bone, d.Dir).normalized;
                    float f = Mathf.Clamp(lpunch, 1f, 2.5f);
                    if (Plugin.LimbFling.Value > 0f ? LimbFling.Start(d.P, d.Bone, at, dir, f) : Cutter.Sever(d.P, d.Bone, at, dir, f))
                    { if (++cuts <= 20) Plugin.Detail($"[Gore] limb off by {(big ? "a big round" : "the killing shot")} (owed from the living cut): {d.P.Profile?.Nickname} {d.Part}, punch {lpunch:0.00}"); }
                }
                catch (Exception e) { Plugin.Log.LogError("[Gore] owed limb: " + e); }
                finally { UnityEngine.Random.state = st; Atsuko.BloodFlow.CalMods.Done(); }
            }
        } finally { Atsuko.Gore.Steps.Add(sT_owed_hits, __st1); } }

        static int warmErrs;
        internal static void Tick()
        {
            if (owed.Count > 0) OwedTick();
            if (aliveHits.Count > 0) AliveTick();
            if (pending.Count == 0) { try { if (!GoreSync.Headless) Head.WarmChunks(); } catch (Exception e) { if (warmErrs++ < 3) Plugin.Log.LogWarning("[Gore] head chunk library: " + e.Message); } return; }
            float now = Time.time;
            tickWatch.Restart(); int did = 0;
            try {
            int quick = 0; bool playersFirst = false;
            foreach (var q in pending) if (!q.Slow) { quick++; if (now - q.Born < 0.25f) playersFirst = true; }
            double budget = Mathf.Max(1f, Plugin.GoreFrameMs.Value); if (quick <= 8) budget = Math.Min(budget, 0.8);
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (i >= pending.Count) continue;
                if (did > 0 && tickWatch.Elapsed.TotalMilliseconds >= budget) { deferred++; break; }
                var d = pending[i];
                if (now < d.Due) continue;
                if (d.P == null || d.Bone == null) { pending.RemoveAt(i); continue; }
                if (Living(d.P))
                {
                    bool liveOk = Plugin.Cutting && d.Auth != 2 && Bot(d.P) && !d.Neck && d.Part != EBodyPart.Head;
                    bool bigNow = liveOk && Plugin.CutLivingBig.Value && (d.Energy > 1f ? Punch(d.Energy, d.Strength) : d.Strength / 0.92f) >= Plugin.CutAtOnce.Value;
                    bool cutOnlyNow = liveOk && !bigNow && Plugin.CutAlways && (now >= d.Born + CutOnlyWait || Time.frameCount >= d.Frame + 3 && now >= d.Born + 0.02f && GoreSync.OwnsBots());
                    if ((bigNow || cutOnlyNow) && (!d.Slow || Atsuko.BloodFlow.BotShots.Turn(d.Born, playersFirst || did > 0)))
                    {
                        pending.RemoveAt(i);
                        if (liveLogs++ < 12) Plugin.Detail($"[Gore] {(bigNow ? "big round" : "cut mode hit")} on living {d.P.Profile?.Nickname} {d.Part}: cut at once");
                        did++;
                        try { Apply(d); Owe(d); }
                        catch (Exception e) { Plugin.Log.LogError("[Gore] living cut: " + e); }
                        continue;
                    }
                    if (now > d.Until)
                    {
                        try { if (Plugin.Cutting) Cutter.Get(d.P).Hits.Add((d.Bone, d.At)); } catch { }
                        pending.RemoveAt(i);
                        KeepAlive(d);
                    }
                    continue;
                }
                if (d.Slow && !Atsuko.BloodFlow.BotShots.Turn(d.Born, playersFirst || did > 0)) continue;
                if (d.WasAlive && lateLogs < 12) { lateLogs++; Plugin.Detail($"[Gore] death known {(now - (d.Until - 2.5f)) * 1000f:0} ms after the hit"); }
                pending.RemoveAt(i);
                if (d.Auth == 2) { netWaits++; continue; }
                did++;
                try { Apply(d); }
                catch (Exception e) { Plugin.Log.LogError("[Gore] shot gore: " + e); }
            }
            } finally { if (did > 0) Atsuko.BloodFlow.FrameShare.Used(tickWatch.Elapsed.TotalMilliseconds); }
        }

        static int netWaits, netApplied, liveLogs;
        const float CutOnlyWait = 0.12f;

        static readonly int sT_hit__whole_ = Atsuko.Gore.Steps.Id("hit (whole)");
        static void Apply(Pending d)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (d.Seed == 0) d.Seed = UnityEngine.Random.Range(1, int.MaxValue);
            var st = UnityEngine.Random.state;
            UnityEngine.Random.InitState(d.Seed);
            Cutter.BakeScopeBegin();
            long pa = Prof.Now; try { Atsuko.BloodFlow.CalMods.Enter(d.Cal); ApplyInner(d); }
            finally { UnityEngine.Random.state = st; Atsuko.BloodFlow.CalMods.Done(); Cutter.BakeScopeEnd(); Prof.Add("whole hit", pa); }
        } finally { Atsuko.Gore.Steps.Add(sT_hit__whole_, __st0); } }

        internal static bool FromNet(GoreSync.Hit h)
        {
            try
            {
                if (!Singleton<GameWorld>.Instantiated) return false;
                var p = Singleton<GameWorld>.Instance.GetEverExistedPlayerByProfileId(h.Victim);
                if (p == null) { Plugin.Detail($"[Gore] sync: player {h.Victim} not found"); return false; }
                var bone = GoreSync.Find(((Component)p).transform, h.BonePath);
                if (bone == null) { Plugin.Detail($"[Gore] sync: bone {h.BonePath} not found on {p.Profile?.Nickname}"); return false; }
                var d = new Pending
                {
                    P = p, Bone = bone, Col = bone.GetComponent<Collider>(), Part = (EBodyPart)h.Part, Neck = h.Neck, WasAlive = h.WasAlive,
                    At = h.At, Dir = h.Dir, N = h.N, Strength = h.Strength, Energy = h.Energy, Pellets = Mathf.Abs(h.Pellets), Told = h.Pellets < 0, Seed = h.Seed, ForcedGate = h.Gate, Auth = 3
                };
                if (p.IsYourPlayer) return true;
                if (!p.IsAI && Living(p)) { if (netApplied++ < 20) Plugin.Detail($"[Gore] sync: hit on {p.Profile?.Nickname} skipped (a player still alive here)"); return true; }
                if (netApplied++ < 20) Plugin.Detail($"[Gore] sync: hit on {p.Profile?.Nickname} {d.Part} from another player, applied here");
                Apply(d);
                if (Living(d.P)) Owe(d);
                return true;
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] sync apply: " + e); return false; }
        }

        static void PieceHit(Shot s)
        {
            var c = s.HitCollider;
            if (c == null) return;
            var lb = c.GetComponentInParent<LimbBody>();
            if (lb == null || lb.Rb == null) return;
            bool was = lb.Frozen;
            lb.Wake();
            Vector3 dir = s.Direction.sqrMagnitude > 1e-6f ? s.Direction.normalized : -s.HitNormal;
            float mass = Mass(s);
            float e = mass > 0f ? 0.5f * mass * 0.001f * Atsuko.BloodFlow.FarShot.V2(s) : 1500f;
            if (true)
            {
                float imp = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(e, 50f)) * 0.12f, 1f, 8f) * Mathf.Max(0.2f, Plugin.RagdollShot.Value);
                lb.Rb.AddForceAtPosition(dir * imp, s.HitPoint, ForceMode.Impulse);
            }
            try { Blood.GibHit(s.HitPoint, s.HitNormal, dir * 1.5f, 0.05f); } catch { }
            if (LimbBody.ShotPieces++ < 10) Plugin.Detail($"[Gore] cut limb shot: {lb.name}{(was ? " (was frozen, woken)" : "")}, {e:0} J");
        }

        const int FExplode = 1, FThrough = 2, FKill = 4, FExit = 8, FSmall = 16, FTunnel = 32, FWholeKept = 64;

        static readonly int sT_head_shot = Atsuko.Gore.Steps.Id("head shot");
        static void HeadShot(Pending d, GoreBody b, Transform head, Vector3 at, Vector3 dir, bool exits, Vector3 ep)
        { long __st3 = Atsuko.Gore.Steps.T0(); try {
            float punch = Punch(d.Energy, d.Strength), raw = Raw(d.Energy, d.Strength), burst = Atsuko.BloodFlow.CalMods.X("headburst");
            float penT = PenT(d), penS = PenScale(d), punchFull = punch;
            punch *= penS; raw *= penS;
            bool small = false, tight = false; float wide = 0f; int n = d.Pel != null ? d.Pel.Count : 0;
            if (n > 0 && Plugin.PelletHead.Value != PelletMode.AddTogether)
            {
                for (int i = 0; i < n; i++) for (int j = i + 1; j < n; j++) wide = Mathf.Max(wide, Vector3.Distance(d.Pel[i].At, d.Pel[j].At));
                tight = Plugin.PelletHead.Value == PelletMode.TightGroupBlowsOut && n >= 2 && n >= Mathf.CeilToInt(Plugin.PelletShare.Value * d.Round - 0.01f) && wide <= Plugin.PelletGroup.Value && (Plugin.PelletFar.Value <= 0f || d.Dist <= Plugin.PelletFar.Value);
                small = !tight;
                if (tight)
                {
                    Vector3 a = Vector3.zero, w = Vector3.zero; foreach (var q in d.Pel) { a += q.At; w += q.Dir; }
                    at = Fast.TPoint(head, a / n); dir = Fast.TDir(head, w.normalized).normalized;
                    raw = Mathf.Max(raw, 1.7f); punch = Mathf.Max(punch, 1.5f);
                }
                else { raw = Plugin.PelletPower.Value; punch = raw * Power; exits = false; }
            }
            float chance = Plugin.HeadBurstByRound.Value ? 1f - Mathf.Pow(1f - Mathf.Clamp(Plugin.HeadKillBurst.Value, 0f, 0.999f), Mathf.Pow(punch, 3.5f)) : Plugin.HeadKillBurst.Value;
            chance = Mathf.Clamp01(chance * burst);
            bool kill = !small && (tight ? burst > 0f : d.WasAlive && UnityEngine.Random.value < chance);
            float fullX = Atsuko.BloodFlow.CalMods.X("headfull");
            bool bigWould = Plugin.HeadFull.Value && !small && !tight && burst > 0f && d.Energy > 1f && punch >= Plugin.HeadFullFrom.Value;
            bool chanceWould = Plugin.HeadFull.Value && kill && UnityEngine.Random.value < Mathf.Clamp01((tight ? Plugin.PelletExplode.Value * burst : Plugin.HeadFullChance.Value * burst * punch * punch * punch) * (fullX > 0f ? fullX : 1f));
            bool bigFull = bigWould && fullX > 0f, chanceFull = chanceWould && fullX > 0f;
            bool wholeKept = fullX <= 0f && (bigWould || chanceWould) && Plugin.WholeKeptBlood.Value && Atsuko.BloodFlow.CalMods.X("wholeblood") > 0f;
            if (wholeKept) kill = true;
            float tunnelChance = TunnelChance(penT);
            bool tunnel = HeadMorph.On && !bigFull && !chanceFull && !wholeKept && !small && !tight && punchFull >= 0.8f
                && UnityEngine.Random.value < tunnelChance * Atsuko.BloodFlow.CalMods.X("headhole");
            if (tunnel) kill = false;
            bool through = !tunnel && !HeadMorph.On && !bigFull && !chanceFull && Plugin.HeadThrough.Value && d.WasAlive && !small && !tight && !b.Through && HeadMorph.Of(b) == null && punchFull >= 0.8f
                && UnityEngine.Random.value < Mathf.Lerp(Plugin.HeadThroughChance.Value, Mathf.Max(Plugin.HeadThroughChance.Value, Plugin.RealCleanTunnel.Value), penT) * Atsuko.BloodFlow.CalMods.X("headhole");
            int flags = (bigFull || chanceFull ? FExplode : 0) | (through ? FThrough : 0) | (kill ? FKill : 0) | (exits ? FExit : 0) | (small ? FSmall : 0) | (tunnel ? FTunnel : 0) | (wholeKept ? FWholeKept : 0);

            var f = new List<float> { punch, d.Strength };
            float dmg = Plugin.HeadDmg.Value * Atsuko.BloodFlow.CalMods.X("headdmg"), least = Plugin.HeadWeakest.Value;
            void One(Vector3 lp, Vector3 ld, float x, bool exit, bool tun = false)
            {
                var h = HeadShape.Round(HeadMorph.PointIn(head, lp), HeadMorph.DirIn(head, ld), x, dmg * UnityEngine.Random.Range(0.8f, 1.25f));
                float ex = Plugin.HeadExitAmt.Value; if (exit && ex > 0f) h.Exit = Mathf.Min(0.08f, Mathf.Max(0.012f, h.Bone * 1.15f) * ex);
                h.Hole *= Plugin.HeadHoleSize.Value;
                if (tun) h.Tunnel = Mathf.Clamp(h.Hole, 0.004f, 0.014f);
                HeadShape.Pack(h, f);
            }
            if (small) for (int i = 0; i < n && i < Mathf.Min(Plugin.PelletHoles.Value, 14); i++) One(Fast.TPoint(head, d.Pel[i].At), Fast.TDir(head, d.Pel[i].Dir), raw * Power, false);
            else { float x = Mathf.Max(least, raw) * Power; One(at, dir, x, tunnel || !tight && (x >= 0.85f || UnityEngine.Random.value < 0.35f), tunnel); }

            if (headLogs++ < 40) Plugin.Detail($"[Gore] head shot on {d.P.Profile?.Nickname}{(d.WasAlive ? " (killing)" : "")}: {Atsuko.BloodFlow.CalMods.CurrentCal}, {d.Energy:0} J{(d.Round > 1 ? $", {n} of {d.Round} pellets within {wide * 100f:0} cm at {d.Dist:0} m: {(tight ? "TIGHT GROUP" : small ? "small holes" : "added together")}" : "")}, power {punch:0.00}{(penT > 0f || Mathf.Abs(penS - 1f) > 1e-4f ? $" (pen {d.Pen:0}{(d.Frag > 0f && Plugin.RealFrag.Value ? $", frag {d.Frag:0.00}" : "")}: realistic x{penS:0.00}, tunnel {tunnelChance * 100f:0}%)" : "")}, burst chance {chance * 100f:0}% -> {((flags & FExplode) != 0 ? "WHOLE HEAD" : tunnel ? "clean tunnel (dynamic)" : through ? "clean hole through" : kill ? "BURST" : "no burst")}");
            Vector3 la = head.InverseTransformPoint(at), lb = head.InverseTransformDirection(dir), lc = head.InverseTransformPoint(ep); var fa = f.ToArray(); int seed = UnityEngine.Random.Range(1, int.MaxValue);
            if (d.Auth == 1) GoreOps.SendHead(d.P, seed, flags, n, la, lb, lc, fa);
            GoreOps.Seeded(seed, () => HeadDo(d.P, b, head, flags, at, dir, ep, fa));
        } finally { Atsuko.Gore.Steps.Add(sT_head_shot, __st3); } }

        internal static void HeadFromNet(Player p, int seed, int flags, int pellets, Vector3 a, Vector3 b, Vector3 c, float[] f)
        {
            var head = p.PlayerBones?.Head?.Original; if (head == null || f == null || f.Length < 2 || VcLink.HeadGone(p)) return;
            var body = Cutter.Get(p); if (Cutter.AlreadyOff(body, head)) return;
            body.HeadAt = a; body.HeadDir = b; body.HasHeadHit = true; body.HeadStrength = f[1];
            GoreOps.Seeded(seed, () => HeadDo(p, body, head, flags, Fast.TPoint(head, a), Fast.TDir(head, b).normalized, Fast.TPoint(head, c), f));
        }

        static int hitGearLogs;
        static void HeadDo(Player p, GoreBody b, Transform head, int flags, Vector3 at, Vector3 dir, Vector3 ep, float[] f)
        {
            float punch = f[0], strength = f[1]; made++;
            bool explode = (flags & FExplode) != 0;
            bool blowouts = Head.Blowouts && !(explode && Plugin.HeadBlowWhole.Value);
            if (explode && !blowouts && Head.Explode(p, b, head, at, dir, punch)) return;
            if ((flags & FThrough) != 0 && Head.Through(p, b, head, at, dir, punch)) return;
            bool morphed = false;
            if (HeadMorph.On)
            {
                var hits = new List<HeadShape.Hit>(); for (int i = 2; i + HeadShape.Floats <= f.Length; i += HeadShape.Floats) hits.Add(HeadShape.Unpack(f, i));
                morphed = HeadMorph.Add(p, b, head, hits);
            }
            if (explode && blowouts && !morphed && Head.Explode(p, b, head, at, dir, punch)) return;
            Head.Punch = Plugin.HeadBurstByRound.Value ? punch : 1f;
            bool exits = (flags & FExit) != 0, kill = (flags & FKill) != 0 || explode && blowouts;
            bool firstBurst = !Head.Burst(b);
            Head.BlowShare = explode && blowouts ? Head.MaxShare : Head.ShareOf(punch);
            try
            {
                if ((flags & FTunnel) != 0)
                {
                    Head.Chunks(p, b, head, at, dir, 0.3f, false, false);
                    Blood.Burst(ep, dir, 0.7f, 1.1f, ((Component)p).transform, true);
                }
                else
                {
                    Head.Chunks(p, b, head, at, dir, (flags & FSmall) != 0 ? 0.35f : strength * 0.7f, false, false);
                    if (exits || kill) Head.Chunks(p, b, head, exits ? ep : at, dir, strength, true, kill);
                }
            }
            finally { Head.BlowShare = -1f; }
            if ((flags & FWholeKept) != 0 && firstBurst) try { Head.WholeBlood(p, b, head, at, dir, punch); } catch (Exception e) { Plugin.Log.LogError("[Gore] whole head blood: " + e.Message); }
            if (morphed && Plugin.HeadGearOff.Value && punch >= Plugin.HeadGearFrom.Value)
            {
                try { int g = Cutter.KnockGear(p, b, head, dir, (dir.normalized * 0.8f + Vector3.up * 0.3f).normalized, Mathf.Clamp(punch, 0.8f, 1.5f)); if (g > 0 && hitGearLogs++ < 20) Plugin.Detail($"[Gore] head hit power {punch:0.00} knocked {g} gear off {p.Profile?.Nickname}"); }
                catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] head hit gear: " + e.Message); }
            }
        }

        internal static int Limited;
        internal static readonly List<(Transform bone, Vector3 at, EBodyPart part)> Applied = new List<(Transform, Vector3, EBodyPart)>();
        internal static bool KeepApplied;
        internal static readonly Dictionary<int, (SkinnedMeshRenderer s, int a, int b, int c, float u, float v)> OnCloth = new Dictionary<int, (SkinnedMeshRenderer, int, int, int, float, float)>();
        internal static bool IsLiving(Player p) => Living(p);
        internal static bool OldExits;
        static readonly List<(float k, SkinnedMeshRenderer s, bool enter)> lineX = new List<(float, SkinnedMeshRenderer, bool)>();
        static bool TrueExit(Player p, Vector3 at, Vector3 dir, float energy, out Vector3 exit)
        {
            exit = at; const float back = 0.14f; Vector3 o = at - dir * back;
            Cutter.Crossings(p, o, dir, back + (energy >= 4500f ? 0.65f : 0.5f), lineX);
            float best = -1f;
            for (int i = 0; i < lineX.Count; i++)
            {
                if (lineX[i].enter || lineX[i].k < back + 0.03f) continue;
                float k = lineX[i].k, gap = i + 1 < lineX.Count ? lineX[i + 1].k - k : float.MaxValue;
                best = k;
                if (gap > 0.05f && k - back >= 0.08f) break;
            }
            if (best < 0f) return false;
            exit = o + dir * best; return true;
        }
        internal static int TestShots, TestOut, TestHoles;
        static void ExitCheck(Pending d, GoreBody b, Vector3 at, Vector3 dir)
        {
            TestShots++; if (!TrueExit(d.P, at, dir, d.Energy, out var x)) { Plugin.Log.LogInfo($"[ExitTest] {d.Part}: no way out found"); return; }
            TestOut++; float near = 9f, hr = 0f; foreach (var h in b.Holes) if (h.bone != null) { float q = Vector3.Distance(h.bone.TransformPoint(h.local), x) - h.r * 0.3f; if (q < near) { near = q; hr = h.r; } }
            bool ok = near < 0.02f; if (ok) TestHoles++;
            Plugin.Log.LogInfo($"[ExitTest] {d.Part} {d.Energy:0} J: leaves after {Vector3.Dot(x - at, dir) * 100f:0} cm, nearest hole {near * 100f:0.0} cm, radius {hr * 100f:0.0} cm{(ok ? "" : "  MISSING")}");
        }
        static void SolidShot(Pending d, GoreBody b, bool limb, Vector3 at, Vector3 dir, Vector3 n, bool exits, Vector3 ep, Vector3 en)
        {
            if (Atsuko.BloodFlow.KillTest.Off("SOLID")) return;
            long pAll = Prof.Now; VoxBody.Bullets++; int n0 = 0; var sw = System.Diagnostics.Stopwatch.StartNew(); double tHole = 0, tVox = 0;
            float r = Plugin.HoleR(d.Strength) * (Plugin.CutHoleScale != null && !Plugin.New ? Plugin.CutHoleScale.Value : 1f), push = Mathf.Clamp(Punch(d.Energy, d.Strength), 1f, 2.5f);
            float energy = VoxBody.Boost(d.Energy, d.Round, limb), wide = VoxBody.Wide(d.Energy, d.Round, limb), open = 0f, weight = VoxBody.WeightOf(energy); r *= wide;
            bool torso = !limb && (d.Part == EBodyPart.Chest || d.Part == EBodyPart.Stomach), upper = false, pop = false, dead = !Living(d.P);
            if (torso || limb && !Limb.IsArm(d.Bone))
            {
                var wst = Cutter.Waist(d.P, b); upper = wst != null && d.Bone.IsChildOf(wst); if (upper) b.UpDmg += weight; else b.LowDmg += limb ? weight * 0.5f : weight;
                if (d.Part == EBodyPart.Stomach && dead && !b.Halved && Plugin.SolidGuts.Value > 0 && b.GutsOut < 2)
                { b.BellyDmg += weight; if (b.BellyDmg >= Plugin.SolidGuts.Value) { pop = true; b.BellyDmg = 0f; b.GutsOut++; open = 8f; r *= 1.6f; } }
            }
            Vector3 popAt = at, popOut = -dir;
            if (limb && Limb.IsArm(d.Bone)) r = Mathf.Min(r, 0.012f);
            var hb = d.Bone; if (d.Neck) while (hb.parent != null && (hb.name.Contains("Neck") || hb.name.Contains("Head"))) hb = hb.parent;
            float cr = Plugin.HoleR(d.Strength) * wide * (pop ? 1.6f : 1f); if (limb && Plugin.LimbInsides.Value && Limb.IsArm(d.Bone)) cr = Mathf.Min(cr, 0.012f);
            float odds = exits && !pop && Plugin.SolidThru != null ? Plugin.SolidThru.Value : 0f; bool clean = odds > 0f && new System.Random(d.Seed ^ 0x5bd1e995).NextDouble() < odds;
            float wayR = cr < 0.03f ? r : cr; if (wayR > 0.015f) wayR = 0.015f + (wayR - 0.015f) * 0.35f;
            SkinnedMeshRenderer inS = null; Vector3 inW = at;
            void Pierce(SkinnedMeshRenderer s, Vector3 w) { if (clean && inS != null) VoxBody.Through(d.P, inS, inW, s, w, wayR * Plugin.SolidThruSize.Value); inS = null; }
            void Both(SkinnedMeshRenderer s, Vector3 w, Vector3 into, Vector3 axis, bool exit)
            {
                float mul = exit && exits ? Plugin.ExitMul(d.Strength) : 1f;
                double h0 = sw.Elapsed.TotalMilliseconds;
                if (clean) BodyCopy.MarkThrough(((Component)d.P).transform, hb, w, cr * mul);
                try { if (!Cutter.HoleNear(b, w, 0.3f)) { Ensured++; long ph = Prof.Now; Cutter.PlainHole(d.P, b, w, axis, hb, cr * mul, limb && Plugin.LimbInsides.Value); Prof.Add("PlainHole", ph); } }
                catch (Exception e) { Plugin.Log.LogError("[Gore] hole for every bullet: " + e.Message); }
                double h1 = sw.Elapsed.TotalMilliseconds; tHole += h1 - h0;
                long pv = Prof.Now; VoxBody.Hit(d.P, b, s, hb, w, into, r * mul, energy, limb, push, open); Prof.Add("flesh hit", pv); tVox += sw.Elapsed.TotalMilliseconds - h1; n0++; if (pop) { popAt = w; popOut = -into; }
            }
            dir = dir.normalized; Vector3 o = at - dir * 0.14f; float end = exits ? Vector3.Dot(ep - o, dir) + 0.06f : 0.26f, lastIn = -1f, lastOut = -1f;
            double c0 = sw.Elapsed.TotalMilliseconds; long px = Prof.Now; Cutter.Crossings(d.P, o, dir, end, crossed); Prof.Add("Crossings", px); double tCross = sw.Elapsed.TotalMilliseconds - c0;
            bool stump = b.Halved && b.HalfRoot != null && VoxBody.Stump(d.P, d.Bone.IsChildOf(b.HalfRoot), o, dir, end, exits, r, energy, Plugin.ExitMul(d.Strength), ref n0);
            foreach (var (k, s, enter) in crossed)
            {
                if (enter) { if (lastIn >= 0f && k - lastIn < 0.03f) continue; lastIn = k; Both(s, o + dir * k, dir, n, false); if (inS == null) { inS = s; inW = o + dir * k; } }
                else
                {
                    bool more = false; foreach (var q in crossed) if (!q.enter && q.k > k + 1e-4f && q.k - k < 0.03f) { more = true; break; }
                    if (more || !exits && k > 0.24f) continue; lastOut = k; Both(s, o + dir * k, -dir, dir, true); Pierce(s, o + dir * k);
                }
                if (n0 >= 8) break;
            }
            if (lastIn < 0f && !stump && Cutter.EntrySide(d.P, at, dir, out var a1)) { var on = Cutter.EntryOn; Both(on, a1, dir, n, false); if (inS == null) { inS = on; inW = a1; } }
            if (exits && lastOut < 0f && Cutter.EntrySide(d.P, ep, -dir, out var a2)) { var on = Cutter.EntryOn; Both(on, a2, -dir, dir, true); Pierce(on, a2); }
            if (n0 == 0) EnsureHoles(d, b, limb, at, n, exits, ep, en);
            if (pop)
            {
                var gb = d.Bone; Vector3 la = gb.InverseTransformPoint(popAt), lo = gb.InverseTransformDirection(popOut);
                VcLink.Later("guts out of the belly", () =>
                {
                    if (d.P == null || gb == null || b.Halved) return; Vector3 a = gb.TransformPoint(la), o = gb.TransformDirection(lo).normalized;
                    VcLink.HangGuts(d.P, gb, a, o, b); for (int i = 0; i < 3; i++) Gibs.Spawn(Gibs.Kind.Guts, a + o * 0.03f, (o + UnityEngine.Random.insideUnitSphere * 0.5f + Vector3.up * 0.3f) * UnityEngine.Random.Range(1f, 2.5f), UnityEngine.Random.Range(0.2f, 0.4f));
                    try { Blood.Burst(a, o, 1.1f, 1.6f); } catch { }
                });
            }
            Prof.Add("SolidShot", pAll); SolidMs += sw.Elapsed.TotalMilliseconds; SolidN++; if (sw.Elapsed.TotalMilliseconds > 4.0 && solidLogs++ < 60) Plugin.Detail($"[Gore] solid shot took {sw.Elapsed.TotalMilliseconds:0.0} ms: before {c0:0.0}, crossings {tCross:0.0}, {n0} holes {tHole:0.0}, flesh {tVox:0.0}");
            int burst = Plugin.SolidBurst.Value;
            if (burst > 0 && b.Halved && dead && (torso || limb && !Limb.IsArm(d.Bone)) && (upper ? b.UpDmg : b.LowDmg) >= burst) Cutter.BurstHalf(d.P, b, upper, dir);
            if (VoxBody.Test) Plugin.Log.LogInfo($"[Gore] solid shot {d.Part} at {at.ToString("F3")} dir {dir.ToString("F2")}: {crossed.Count} crossings, {n0} wounds, exits {exits}, bone {hb.name}, holes {b.Holes.Count}: {string.Join(" ", crossed.ConvertAll(q => (q.enter ? "in " : "out ") + q.k.ToString("0.000")).ToArray())}");
        }
        static readonly List<(float k, SkinnedMeshRenderer s, bool enter)> crossed = new List<(float, SkinnedMeshRenderer, bool)>();
        internal static int Ensured, NoCloth, Moved, SolidN; internal static double SolidMs; static int solidLogs;
        static void EnsureHoles(Pending d, GoreBody b, bool limb, Vector3 at, Vector3 n, bool exits, Vector3 ep, Vector3 en)
        {
            try
            {
                var hb = d.Bone;
                if (d.Neck) while (hb.parent != null && (hb.name.Contains("Neck") || hb.name.Contains("Head"))) hb = hb.parent;
                float r = Plugin.HoleR(d.Strength); bool lim = limb && Plugin.LimbInsides.Value;
                if (lim && Limb.IsArm(d.Bone)) r = Mathf.Min(r, 0.012f);
                if (!Cutter.HoleNear(b, at, 0.6f)) { if (!d.Neck) Ensured++; Cutter.PlainHole(d.P, b, at, n, hb, r, lim); }
                if (exits && !Cutter.HoleNear(b, ep, 0.6f)) Cutter.PlainHole(d.P, b, ep, en, hb, r * Plugin.ExitMul(d.Strength), lim);
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] hole for every bullet: " + e.Message); }
        }
        static void ApplyInner(Pending d)
        {
            if (KeepApplied) Applied.Add((d.Bone, d.At, d.Part));
            var b = Cutter.Get(d.P);
            float now = Time.time;
            Vector3 at = Fast.TPoint(d.Bone, d.At), dir = Fast.TDir(d.Bone, d.Dir).normalized, n = Fast.TDir(d.Bone, d.N).normalized;
            if (d.Round > 1 && d.Part != EBodyPart.Head) d.Energy *= Plugin.PelletBody.Value;
            if (Cutter.HalfGone(b, d.Bone)) return;
            b.Hits.Add((d.Bone, d.At));
            bool limb = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm || d.Part == EBodyPart.LeftLeg || d.Part == EBodyPart.RightLeg;
            float lpunch = 0f, lhere = 0f;
            bool livingNow = Living(d.P);
            if (limb && Plugin.Dismember.Value)
            {
                lpunch = Punch(d.Energy, d.Strength);
                b.LimbDmg.Add((d.Bone, d.At, Mathf.Pow(lpunch, 3f)));
                float spot = Plugin.LimbSpotSize.Value;
                foreach (var h in b.LimbDmg) if (h.bone == d.Bone && (h.local - d.At).sqrMagnitude < spot * spot) lhere += h.w;
            }
            if (d.Part == EBodyPart.Head) { if (now < b.NextHead) return; b.NextHead = now + 0.05f; }
            else
            {
                if (now < b.NextGore && !(Voxels.OwnHoles && d.Round <= 1)) { Limited++; return; }
                b.NextGore = now + 0.06f;
            }
            if (n.sqrMagnitude < 0.5f) n = -dir;

            bool exits = false; Vector3 ep = at, en = dir;
            if (d.Col != null && d.Col.enabled)
            {
                var ray = new Ray(at + dir * 0.7f, -dir);
                if (d.Col.Raycast(ray, out var h, 0.7f) && (h.point - at).sqrMagnitude > 0.03f * 0.03f) { ep = h.point; en = h.normal; exits = true; }
            }
            bool limbHit = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm || d.Part == EBodyPart.LeftLeg || d.Part == EBodyPart.RightLeg;
            if (!exits && limbHit && Cutter.FarSide(d.P, at, dir, Plugin.ShotHole.Value, out var far))
            {
                float thru = Vector3.Dot(far - at, dir);
                if (thru > 0.03f && thru < 0.22f) { ep = far; en = dir; exits = true; }
            }
            bool byLine = VoxBody.On && Voxels.OwnHoles && !OldExits && !d.Neck && (d.Part == EBodyPart.Chest || d.Part == EBodyPart.Stomach), lineOk = false;
            if (exits && !byLine && (d.Part == EBodyPart.Chest || d.Part == EBodyPart.Stomach) && !d.Neck && Cutter.FarSide(d.P, at, dir, Plugin.ShotHole.Value, out var tfar))
            {
                float colThru = Vector3.Dot(ep - at, dir), thru = Vector3.Dot(tfar - at, dir);
                if (thru > colThru - 0.06f && thru < colThru + 0.12f) { ep = tfar; en = dir; exitOnCloth++; }
                else exitOnCollider++;
            }
            if (Voxels.OwnHoles && (d.Neck || d.Part != EBodyPart.Head))
            {
                bool met = Cutter.EntrySide(d.P, at, dir, out var onCloth);
                if (!met && Cutter.Beside(d.P, at, dir, out var mv) && Cutter.EntrySide(d.P, at + mv, dir, out onCloth)) { met = true; Moved++; ep += mv; }
                if (met) at = onCloth; else { NoCloth++; Cutter.EntryOn = null; }
                if (KeepApplied && Applied.Count > 0) { Applied[Applied.Count - 1] = (d.Bone, d.Bone.InverseTransformPoint(at), d.Part); OnCloth[Applied.Count - 1] = (Cutter.EntryOn, Cutter.EntryA, Cutter.EntryB, Cutter.EntryC, Cutter.EntryU, Cutter.EntryV); }
                Vector3 lean = n - dir; if (lean.sqrMagnitude > 0.01f) n = lean.normalized;
            }
            if (byLine && TrueExit(d.P, at, dir, d.Energy, out var tx)) { ep = tx; en = dir; exits = lineOk = true; exitOnCloth++; }
            if (byLine && !lineOk && exits) { if (Cutter.EntrySide(d.P, ep, -dir, out var bx) && Vector3.Dot(bx - at, dir) > 0.03f) { ep = bx; en = dir; } exitOnCollider++; }
            bool full = b.Holes.Count >= Plugin.MaxHoles.Value && !Voxels.On;
            bool ptc = Plugin.PaintFirst;
            float punchNow = d.Energy > 1f ? Punch(d.Energy, d.Strength) : d.Strength / 0.92f;
            bool atOnce = punchNow >= Plugin.CutAtOnce.Value;
            float cutEase0 = Mathf.Max(0.1f, Plugin.CutEase.Value);
            int Gate(Vector3 w, float need)
            {
                if (!ptc || atOnce) return 1;
                float lv = limb ? Atsuko.BloodFlow.Flesh.LevelNear(d.P, w, Plugin.LimbPaintReach.Value) : Atsuko.BloodFlow.Flesh.LevelAt(d.P, w);
                if (lv < 0f) return -1;
                return lv >= need * (limb ? Plugin.LimbCutLevel.Value : Plugin.PaintCutLevel.Value) / cutEase0 ? 1 : 0;
            }
            int gate = Gate(at, 1f);
            if (exits) gate = Merge(gate, Gate(ep, 2f));
            if (d.ForcedGate != 9) gate = d.ForcedGate;
            if (d.Auth == 1)
                GoreSync.Send(new GoreSync.Hit
                {
                    Sender = GoreSync.MyId(), Victim = d.P.ProfileId, BonePath = GoreSync.Path(((Component)d.P).transform, d.Bone), Part = (int)d.Part,
                    Pellets = d.Part == EBodyPart.Head && Plugin.HeadChunks.Value ? -d.Pellets : d.Pellets , Seed = d.Seed, Gate = gate, Neck = d.Neck, WasAlive = d.WasAlive, At = d.At, Dir = d.Dir, N = d.N,
                    Strength = d.Strength, Energy = d.Energy
                });
            if (ptc && gateLogs < 30) { gateLogs++; Plugin.Detail($"[Gore] paint then cut on {d.P.Profile?.Nickname} {d.Part}: punch {punchNow:0.00}{(atOnce ? " (cuts at once)" : "")}, paint depth {Atsuko.BloodFlow.Flesh.LevelAt(d.P, at):0.00}{(exits ? $" / exit {Atsuko.BloodFlow.Flesh.LevelAt(d.P, ep):0.00}" : "")} -> {(gate > 0 ? "CUT" : gate == 0 ? "paint only" : "no paint: hit rules")}"); }

            bool megaPart = !d.Neck && (d.Part == EBodyPart.Chest || d.Part == EBodyPart.Stomach) && Plugin.BigBlowouts != null && Plugin.BigBlowouts.Value;
            string megaNo = !megaPart ? null : !d.WasAlive ? "not the killing shot (body already dead)" : livingNow ? "still alive (cut while living)" : d.Round != 1 ? "shotgun pellets" : !Plugin.Cutting ? "wound mode is paint only"
                : d.Energy < Plugin.BigBlowEnergy.Value ? $"{d.Energy:0} J, under the {Plugin.BigBlowEnergy.Value:0} J setting" : null;
            bool megaRoll = megaPart && megaNo == null && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BigBlowChance.Value);
            if (megaPart && !megaRoll && megaLogs++ < 20) Plugin.Detail($"[Gore] Mega killshot skipped on {d.P.Profile?.Nickname} {d.Part}: {megaNo ?? "the chance roll said no"}");
            if (megaRoll)
            {
                bool belly = d.Part == EBodyPart.Stomach;
                bool guts = belly && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BigBlowGuts.Value);
                Plugin.Detail($"[Gore] big round body blowout on {d.P.Profile?.Nickname}: {(belly ? "belly" : "chest")}{(guts ? " + hanging guts" : "")}, {d.Energy:0} J");
                VcLink.BulletBlowout(d.P, b, belly, at, dir, exits ? ep : at + dir * 0.25f, guts, UnityEngine.Random.Range(1, int.MaxValue));
                return;
            }
            if ((d.Neck || d.Part == EBodyPart.Head) && GoreApi.HeadSpared(d.P)) { if (headLogs++ < 6) Plugin.Detail($"[Gore] head hit on {d.P.Profile?.Nickname}: kept (the weapon spares heads)"); return; }
            if (d.Neck && Plugin.HeadFull.Value && Atsuko.BloodFlow.CalMods.X("headfull") > 0f && d.Energy > 1f && Punch(d.Energy, d.Strength) * PenScale(d) >= Plugin.HeadFullFrom.Value)
            {
                var hd = d.P.PlayerBones?.Head?.Original;
                if (hd != null && Head.Blowouts && !Plugin.HeadBlowWhole.Value && !Head.Burst(b))
                {
                    var pp = d.P; var hit = at; var way = dir; float pu = Punch(d.Energy, d.Strength) * PenScale(d);
                    GoreOps.Seeded(d.Seed, () => { Head.BlowShare = Head.MaxShare; Head.Punch = pu; try { Head.Chunks(pp, b, hd, hit, way, pu, true, true); } finally { Head.BlowShare = -1f; } });
                    if (Head.Burst(b)) { made++; return; }
                }
                if (hd != null && Head.Explode(d.P, b, hd, at, dir, Punch(d.Energy, d.Strength) * PenScale(d))) { made++; return; }
            }
            if (d.Neck && Voxels.OwnHoles && Plugin.CutAlways && !livingNow)
            {
                if (exits) { if (Cutter.EntrySide(d.P, ep, -dir, out var nx)) { ep = nx; en = dir; } else exits = false; }
                if (VoxBody.On) SolidShot(d, b, false, at, dir, n, exits, ep, en); else EnsureHoles(d, b, false, at, n, exits, ep, en);
                made++; return;
            }
            if (d.Neck) { if (++neckSkipped <= 3) Plugin.Detail($"[Gore] neck hit on {d.P.Profile?.Nickname}: left to Blood Flow (no cut, no head pieces)"); return; }

            if (d.Part == EBodyPart.Head && VcLink.HeadGone(d.P)) return;
            const bool owed = false;
            float headStr = d.Part == EBodyPart.Head ? Mathf.Max(d.Strength, 0.92f * Punch(d.Energy, d.Strength)) : d.Strength;
            if (d.Part == EBodyPart.Head && d.Told) return;
            if (d.Part == EBodyPart.Head && (headStr >= Plugin.HeadOpenMin.Value || owed || HeadMorph.On && Plugin.HeadChunks.Value))
            {
                if (headStr > d.Strength && headLogs++ < 6) Plugin.Detail($"[Gore] head hit: calibre strength {d.Strength:0.00} -> by energy {headStr:0.00} ({d.Energy:0} J)");
                d.Strength = headStr;
                var head = d.P.PlayerBones?.Head?.Original ?? d.Bone;
                b.HeadAt = head.InverseTransformPoint(at); b.HeadDir = head.InverseTransformDirection(dir); b.HasHeadHit = true; b.HeadStrength = d.Strength;
                if (Plugin.HeadChunks.Value)
                {
                    HeadShot(d, b, head, at, dir, exits, ep);
                    return;
                }
                d.Strength *= PenScale(d);
                if (Head.Solid(b))
                {
                    Head.OpenAt(d.P, b, head, at, dir, d.Strength * 0.7f, true);
                    if (exits) Head.OpenAt(d.P, b, head, ep, dir, d.Strength);
                    made++;
                    return;
                }
                if (exits && !Cutter.HoleNear(b, at, 1.2f) && !Head.NearOpening(b, at, 2.2f) && (b.Head == null || b.Head.Entries < 3))
                {
                    Cutter.Hole(d.P, at, n, head, Plugin.ShotHole.Value * 0.8f);
                    if (b.Head != null) b.Head.Entries++;
                }
                Head.OpenAt(d.P, b, head, exits ? ep : at, dir, d.Strength);
                made++;
                return;
            }

            if (limb && Plugin.Dismember.Value && !livingNow && !(VoxBody.On && Voxels.OwnHoles && Plugin.Cutting && Plugin.SolidLimbs.Value) && !GoreApi.Spared(d.P) && Atsuko.BloodFlow.CalMods.X("limboff") > 0f)
            {
                bool arm = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm;
                float ease = Mathf.Max(0.01f, Plugin.DismemberEase.Value * Atsuko.BloodFlow.CalMods.X("limboff") * (arm ? Plugin.ArmEase.Value : Plugin.LegEase.Value));
                float need = Plugin.LimbSpotHits.Value / ease;
                bool big = lpunch >= Plugin.BigCutPunch.Value && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BigCutChance.Value * ease);
                bool killShot = d.WasAlive && UnityEngine.Random.value < Mathf.Clamp01(Plugin.KillLimbChance.Value * ease * Mathf.Pow(lpunch, 2f));
                bool opened = LimbOpened(b, d.Bone);
                if ((lhere >= need || killShot) && !opened && !big && limbWaits++ < 10) Plugin.Detail($"[Gore] limb kept on {d.P.Profile?.Nickname} {d.Part}: not cut open yet (Limbs come off only once cut open)");
                if (((lhere >= need || killShot) && opened) || big)
                {
                    if (Plugin.LimbFling.Value > 0f ? LimbFling.Start(d.P, d.Bone, at, dir, Mathf.Clamp(lpunch, 1f, 2.5f)) : Cutter.Sever(d.P, d.Bone, at, dir, Mathf.Clamp(lpunch, 1f, 2.5f)))
                    {
                        if (++cuts <= 20) Plugin.Detail($"[Gore] limb off by {(lhere >= need ? "shots on one spot" : big ? "a big round" : "the killing shot")}: punch {lpunch:0.00}, spot {lhere:0.0}/{need:0.0} (ease {ease:0.00})");
                        made++; return;
                    }
                }
            }

            if (!Plugin.Cutting) return;
            if (Plugin.HeadBurstByRound.Value && d.Energy > 1f) d.Strength = 0.92f * Punch(d.Energy, d.Strength);
            if (VoxBody.On && Voxels.OwnHoles && !ptc) { SolidShot(d, b, limb, at, dir, n, exits, ep, en); if (Atsuko.BloodFlow.KillTest.ExitTest && !limb) ExitCheck(d, b, at, dir); made++; return; }
            bool exitCut = exits && Plugin.ExitHoles.Value && d.Part != EBodyPart.Head && !d.Neck;
            try
            {
                if (limb && Plugin.LimbInsides.Value && Limb.Hit(d.P, b, d.Bone, at, n, dir, exits, ep, en, d.Strength, full, ptc ? gate : 2)) { made++; return; }
                float cutEase = Mathf.Max(0.1f, Plugin.CutEase.Value * Atsuko.BloodFlow.CalMods.X("torso"));
                bool torsoPart = d.Part == EBodyPart.Chest || d.Part == EBodyPart.Stomach;
                if (torsoPart && b.Torso != null) Wobble.Hit(b, dir, d.Strength);
                if (torsoPart && b.Torso != null && Torso.NearPit(b, at, 0.06f))
                {
                    if (Torso.Carve(d.P, b, d.Bone, at, dir, Mathf.Max(d.Strength, 0.8f))) { made++; return; }
                }
                if (torsoPart && (ptc ? gate != 0 : d.Strength * cutEase >= Plugin.TorsoOpenMin.Value))
                {
                    Vector3 op = exits ? ep : at;
                    int here = Cutter.HitsNear(b, at, 0.12f);
                    if (here >= Mathf.Max(1, Mathf.RoundToInt(Plugin.RibHits.Value / cutEase)) && b.Torso != null && Cutter.HoleNear(b, op, 1.3f))
                    {
                        if (Torso.Carve(d.P, b, d.Bone, op, dir, d.Strength)) { made++; return; }
                    }
                    int need = d.Strength >= 1.45f ? 1 : d.Strength >= 1.2f ? Mathf.Max(1, Plugin.TorsoHits.Value - 1) : Plugin.TorsoHits.Value;
                    need = Mathf.Max(1, Mathf.RoundToInt(need / cutEase));
                    if (here >= Mathf.Max(1, Mathf.RoundToInt(Plugin.RibHits.Value / cutEase)) && b.Torso != null && Cutter.HoleNear(b, op, 1.3f)) { }
                    else if ((ptc ? gate > 0 || (gate < 0 && here >= need && d.Strength * cutEase >= Plugin.TorsoOpenMin.Value) : here >= need) && !Torso.NearPit(b, op, 0.07f) && !Torso.NearPit(b, at, 0.07f))
                    {
                        if (!ptc && exits && !Cutter.HoleNear(b, at, 1.2f) && !Torso.NearPit(b, at, 0.06f)) Cutter.Hole(d.P, at, n, d.Bone, Plugin.HoleR(d.Strength));
                        if (Torso.OpenAt(d.P, b, d.Bone, op, exits ? en : n, dir, d.Strength))
                        {
                            if (exits && d.Strength >= 1.6f && !Torso.NearPit(b, at, 0.07f)) Torso.OpenAt(d.P, b, d.Bone, at, n, dir, d.Strength * 0.85f);
                            made++; return;
                        }
                    }
                }

                if (full) return;
                if (ptc) return;
                float r = Plugin.HoleR(d.Strength);
                float beside = Voxels.OwnHoles ? 0f : 0.06f;
                if (!Torso.NearPit(b, at, beside) && Cutter.PlainHole(d.P, b, at, n, d.Bone, r, false)) made++;
                if (exits && !Torso.NearPit(b, ep, beside) && Cutter.PlainHole(d.P, b, ep, en, d.Bone, r * Plugin.ExitMul(d.Strength), false)) made++;
                if (made > 0 && torsoPart && b.Meat == null && MeatMesh.OnTorso) MeatMesh.Mark(MeatMesh.Ensure(d.P, b));
            }
            finally
            {
                if (exitCut) ExitHole(d, b, limb, ep, en);
                if (!ptc && !full && Voxels.OwnHoles && d.Part != EBodyPart.Head && !d.Neck) EnsureHoles(d, b, limb, at, n, exits, ep, en);
            }
        }
    }
}
