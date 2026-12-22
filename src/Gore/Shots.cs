using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using Comfort.Common;
using UnityEngine;

namespace Atsuko.Gore
{
    // Gore from real hits (EffectsCommutator.PlayHitEffect, which also plays on ragdolls): only on the dead. A hit on someone still
    // alive is looked at again a moment later (the killing shot's effect plays before the death): dead by then = gore after all.
    // Everything is kept relative to the hit bone, so a falling ragdoll does not matter.
    internal static class Shots
    {
        sealed class Pending
        {
            public Player P; public Transform Bone; public Collider Col; public EBodyPart Part; public bool Neck, WasAlive;
            public Vector3 At, Dir, N;           // in the bone's space
            public float Strength, Due, Until, Energy, Pen, Frag; public int Tries, Frame, Pellets = 1; public object ShotRef;   // 1.3.0.17: the bullet itself   // 1.3.0.1: Pen = the round's penetration (0 = not known)
            public string Cal;   // 1.2.20: the round's calibre (its own settings when the gore is made)
            // 1.2.49 shotguns: pellets in the shell (1 = not a shotgun), who fired, how far, every pellet that hit this part (head: in the head bone's space)
            public int Round = 1; public string Shooter; public float Born, Dist; public List<(Vector3 At, Vector3 Dir, float E)> Pel;
            public bool Told;   // Fika: the head part of this hit comes as its own message (GoreOps 5)
            public int Auth, Seed, ForcedGate = 9;   // 1.0.33 Fika sync: GoreSync.Authority (3 = from the network), the decision's seed, the decider's paint gate
        }

        static readonly List<Pending> pending = new List<Pending>();
        static readonly System.Diagnostics.Stopwatch tickWatch = new System.Diagnostics.Stopwatch();
        static int deferred;
        static readonly HashSet<(Shot, Vector3)> seen = new HashSet<(Shot, Vector3)>()   /* 1.0.83: + hit point: the game's shot pool hands one Shot object to several hits in a frame (mod guns) */;
        static int seenFrame;
        static int made, neckSkipped, lateLogs, cuts;
        // 1.2.91.48 (user: Mega killshots did not fire on .50 kills): the hit is read in PlayHitEffect, after the game applied the
        // damage, so a round that killed at once found a dead body and counted as a shot on a corpse (WasAlive false: no killshot
        // blowout, no killing head burst, no killing-shot limb). The moment each body dies is kept; a hit in that same moment kills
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
                if (s != null) try { BodyFreeze.HitNear(s.HitPoint); } catch { }   // 1.2.91.45
                if (!Plugin.FromShots.Value || s == null || GoreSync.Headless) return;
                Atsuko.BloodFlow.CalMods.ForShot(s);   // 1.2.20
                if (!(s.HittedBallisticCollider is BodyPartCollider bpc)) { if (!GearHit(s)) PieceHit(s); return; }
                Take(s, bpc);
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] hit: " + e.Message); }
            finally { Atsuko.BloodFlow.CalMods.Done(); }
        }

        // 1.0.34 (tester: a head only burst once its helmet had been looted): a round can stop on a dead man's helmet / headset / mask
        // model, which is not one of his hit colliders: the hit was ignored. Gear hanging under the head bone now counts as a head hit
        // (other worn gear: as the body part whose bone it hangs under)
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
                // hits stopped by armour count too (the body is dead; the hole goes through the gear and shows the wound under it)
                var p = bpc.Player as Player;
                if (p == null || p.IsYourPlayer) return;
                var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                var bone = col != null ? col.transform : bpc.transform;
                float cal = s.BulletDiameterMilimeters > 0.5f ? Mathf.Clamp(s.BulletDiameterMilimeters / 7.62f, 0.6f, 1.6f) : 1f;
                float energy = Mathf.InverseLerp(150f, 900f, Mathf.Sqrt(Atsuko.BloodFlow.FarShot.V2(s)));
                Vector3 dir = s.Direction.sqrMagnitude > 1e-6f ? s.Direction.normalized : -s.HitNormal;
                bool alive = Living(p);
                // (0.8.4) the round's energy where it hit (J): drives the killing-shot burst and how much of the head goes
                float mass = Mass(s);
                float e = mass > 0f ? 0.5f * mass * 0.001f * Atsuko.BloodFlow.FarShot.V2(s) : 0f;
                string shooter0 = !string.IsNullOrEmpty(s.PlayerProfileID) ? s.PlayerProfileID : s.Player?.iPlayer?.ProfileId;
                if (!alive)
                {
                    // 1.2.47 Fika ragdoll sync: the shooter's machine pushes and sends the pose; another player's shot is not pushed here
                    int au = BodySync.On ? GoreSync.Authority(shooter0) : 0;
                    if (au == 1) BodySync.Claim(p, "shot");
                    if (au != 2) Ragdolls.Shot(col, dir, s.HitPoint, e > 0f ? e : 1500f * energy);   // 0.9.3: push the dead body
                }
                else
                {
                    // 1.2.78: the shot that kills pushes the body too, once it is a ragdoll (owed up to 0.8 s; nothing if it lives)
                    int au = BodySync.On ? GoreSync.Authority(shooter0) : 0;
                    if (au != 2) Ragdolls.Shot(col, dir, s.HitPoint, e > 0f ? e : 1500f * energy, p, true, au == 1);
                }
                // shotgun pellets landing together on one body part count as one bigger hit
                // 1.2.49: pellets of one shell can land a frame or two apart: up to 50 ms counts as together; each one's place is kept
                int round = 1; try { round = Mathf.Max(1, (s.Ammo?.Template as EFT.InventoryLogic.AmmoTemplate)?.ProjectileCount ?? 1); } catch { }
                bool neck = bpc.BodyPartColliderType == EBodyPartColliderType.NeckFront || bpc.BodyPartColliderType == EBodyPartColliderType.NeckBack;
                var hb = round > 1 && bpc.BodyPartType == EBodyPart.Head && !neck ? p.PlayerBones?.Head?.Original : null;
                foreach (var q in pending)
                    if (q.P == p && q.Part == bpc.BodyPartType && (q.Frame == Time.frameCount || round > 1 && q.Round > 1 && q.Shooter == shooter0 && Time.time - q.Born < 0.05f))
                    {
                        // 1.3.0.17 (user: realistic ballistics never acted in the range; log: 5.45 head shots at 5800-6850 J, 7.62x39 at
                        // 12000 J): one bullet going through several hit boxes of the same part (skull, back of the head, eyes, jaw ...)
                        // is reported once per box; each was added as if it were another pellet / bullet (energy x4-5). The same bullet
                        // again: nothing added, its highest energy kept
                        if (ReferenceEquals(q.ShotRef, s))
                        {
                            q.Energy = Mathf.Max(q.Energy, e); q.Pen = Mathf.Max(q.Pen, s.PenetrationPower); q.Frag = Mathf.Max(q.Frag, s.FragmentationChance);
                            if (sameBulletLogs++ < 10) Plugin.Detail($"[Gore] same bullet hit {p.Profile?.Nickname} {bpc.BodyPartType} again ({bpc.BodyPartColliderType}): not added ({e:0} J)");
                            return;
                        }
                        if (hb != null) (q.Pel ?? (q.Pel = new List<(Vector3, Vector3, float)>())).Add((hb.InverseTransformPoint(s.HitPoint), hb.InverseTransformDirection(dir), e));
                        if (q.Neck && !neck) { q.Neck = false; q.Bone = bone; q.Col = col; q.At = bone.InverseTransformPoint(s.HitPoint); q.Dir = bone.InverseTransformDirection(dir); q.N = bone.InverseTransformDirection(s.HitNormal); }   // a pellet in the face beats one in the neck
                        q.Energy += e; q.Pen = Mathf.Max(q.Pen, s.PenetrationPower); q.Frag = Mathf.Max(q.Frag, s.FragmentationChance); q.Pellets++; q.Strength = Mathf.Max(q.Strength, cal * (0.7f + 0.6f * energy)) + 0.08f;
                        return;
                    }
                string shooter = shooter0;
                bool killedNow = !alive && JustDied(p);   // 1.2.91.48: this round killed him
                if (killedNow && justKilledLogs++ < 12) Plugin.Detail($"[Gore] killing shot on {p.Profile?.Nickname} {bpc.BodyPartType}: died with this hit");
                pending.Add(new Pending
                {
                    Auth = GoreSync.Authority(shooter), Cal = Atsuko.BloodFlow.CalMods.CurrentCal,
                    P = p, Bone = bone, Col = col, Part = bpc.BodyPartType, Round = round, Shooter = shooter0, Born = Time.time, Dist = Vector3.Distance(s.MasterOrigin, s.HitPoint) + Atsuko.BloodFlow.FarShot.Metres,
                    Pel = hb != null ? new List<(Vector3, Vector3, float)> { (hb.InverseTransformPoint(s.HitPoint), hb.InverseTransformDirection(dir), e) } : null,
                    Neck = neck,
                    At = bone.InverseTransformPoint(s.HitPoint), Dir = bone.InverseTransformDirection(dir), N = bone.InverseTransformDirection(s.HitNormal),
                    Strength = cal * (0.7f + 0.6f * energy), Due = Time.time + (round > 1 ? 0.04f : 0f), Until = Time.time + 2.5f /* 1.0.47: the Deck host's word on a death came up to 1023 ms late: the 1 s wait dropped those kills' gore */, WasAlive = alive || killedNow, Energy = e, Pen = s.PenetrationPower, Frag = s.FragmentationChance, Frame = Time.frameCount, ShotRef = s
                });
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] hit: " + e.Message); }
        }

        // the bullet's mass (g) from the shot's ammo template; 0 if it cannot be read (then calibre x speed is used)
        static bool massBroken; static int massLogs;
        static float Mass(Shot s)
        {
            if (massBroken) return 0f;
            try
            {
                var t = HarmonyLib.Traverse.Create(s);
                object ammo = t.Property("Ammo").GetValue() ?? t.Field("Ammo").GetValue();
                if (ammo == null) return 0f;
                var tt = HarmonyLib.Traverse.Create(ammo);
                object tpl = tt.Property("Template").GetValue() ?? tt.Field("Template").GetValue() ?? tt.Property("AmmoTemplate").GetValue();
                if (tpl == null) return 0f;
                var mf = HarmonyLib.Traverse.Create(tpl).Field("BulletMassGram");
                if (!mf.FieldExists()) { massBroken = true; Plugin.Log.LogWarning("[Gore] no BulletMassGram on the ammo: energy from calibre x speed"); return 0f; }
                float m = System.Convert.ToSingle(mf.GetValue());
                if (massLogs++ < 6) Plugin.Detail($"[Gore] round: {m:0.0} g, {Mathf.Sqrt(s.VelocitySqrMagnitude):0} m/s, {0.5f * m * 0.001f * s.VelocitySqrMagnitude:0} J");
                return m;
            }
            catch (Exception ex) { massBroken = true; Plugin.Log.LogWarning("[Gore] bullet mass: " + ex.Message); return 0f; }
        }

        // how hard it hits next to a 5.45x39 rifle round (1): the cube root of its energy (9x19 ~0.7, 7.62x39 ~1.15, 7.62x54R ~1.35, .338 ~1.7, slug ~1.3)
        // (0.8.11, user) weak rounds count as at least "Weakest round counts as" (1 = a 5.45): pistols burst heads and take limbs again
        static int gateLogs, headLogs;
        // two paint gates (entry, exit): either deep enough cuts; either painted holds it back; no paint at both = hit rules
        static int Merge(int a, int b) => a > 0 || b > 0 ? 1 : a == 0 || b == 0 ? 0 : -1;

        // 1.2.49: x Round power (all rounds / this calibre's own value) x the calibre's quick scale
        internal static float Power => (Plugin.RoundPower != null ? Plugin.RoundPower.Value : 1f) * Atsuko.BloodFlow.CalMods.X("power");
        internal static float Raw(float energyJ, float strength) => energyJ > 1f ? Mathf.Clamp(Mathf.Pow(energyJ / 1300f, 1f / 3f), 0.4f, 2.2f) : Mathf.Clamp(strength / 0.9f, 0.5f, 2f);
        internal static float Punch(float energyJ, float strength) => Mathf.Max(Plugin.MinPunch.Value, Raw(energyJ, strength)) * Power;

        // 1.3.0.1 (tester tuning for realism: M995 / M993 / BP blew heads open like soft rounds, because head blowouts follow calibre x
        // speed only): optional "Realistic ballistics". 0 = the round expands / tumbles (as before), 1 = a hard penetrator that goes
        // clean through. Off, unknown penetration (network hits, mod weapons), shotgun pellets, or energy past the bypass: 0.
        static float PenT(Pending d) => d == null ? 0f : PenT(d.Pen, d.Energy, d.Round > 1, d.Frag);
        static float PenScale(Pending d) => d == null ? 1f : PenScaleOf(PenT(d)) * FragX(d.Frag, d.Energy, d.Round > 1);
        // 1.3.0.19 (user: take the round's build into account, optional under realistic ballistics): the game's fragmentation chance
        // per round (5.45 BS 0.17, 7N1 0.08, M993 0.13: hard cores stay whole; M855 0.5, M995 0.42, 5.45 PS 0.4, HP / SP 0.35-0.9 break
        // up). 0 = stays whole (under 'fragments from'), 1 = breaks up fully ('fully at' and over). Off, unknown (0), pellets, or past
        // the big round energy: 0.
        internal static float FragT(float frag, float energyJ, bool pellets)
        {
            if (Plugin.RealBallistics == null || !Plugin.RealBallistics.Value || Plugin.RealFrag == null || !Plugin.RealFrag.Value || frag <= 0f || pellets) return 0f;
            if (Plugin.RealBypassJ.Value > 0f && energyJ >= Plugin.RealBypassJ.Value) return 0f;
            float lo = Plugin.RealFragFrom.Value, hi = Mathf.Max(lo + 0.02f, Plugin.RealFragFull.Value);
            return Mathf.InverseLerp(lo, hi, frag);
        }
        // a round that breaks up tears the head more: its punch on the head x up to 'fragmenting rounds hit the head harder'
        internal static float FragX(float frag, float energyJ, bool pellets) { float f = FragT(frag, energyJ, pellets); return f <= 0f ? 1f : Mathf.Lerp(1f, Plugin.RealFragPunch.Value, f); }
        // also used by the hit designer's round power page (same sums)
        internal static float PenT(float pen, float energyJ, bool pellets, float frag = 0f)
        {
            if (Plugin.RealBallistics == null || !Plugin.RealBallistics.Value || pen <= 0f || pellets) return 0f;
            if (Plugin.RealBypassJ.Value > 0f && energyJ >= Plugin.RealBypassJ.Value) return 0f;
            float lo = Plugin.RealSoftPen.Value, hi = Mathf.Max(lo + 0.5f, Plugin.RealCleanPen.Value);
            // 1.3.0.19: a hard round that still breaks up (5.56 M995 / M855A1) is less clean: x (1 - its fragmentation)
            return Mathf.InverseLerp(lo, hi, pen) * (1f - FragT(frag, energyJ, pellets));
        }
        // how much of the round's punch the head still feels (1 = all, the "left for clean rounds" setting at full penetration)
        internal static float PenScaleOf(float t) => t <= 0f ? 1f : Mathf.Lerp(1f, Mathf.Clamp01(Plugin.RealCleanKeep.Value), t);
        internal static float TunnelChance(float t) => Mathf.Lerp(Plugin.HeadTunnel.Value, Mathf.Max(Plugin.HeadTunnel.Value, Plugin.RealCleanTunnel.Value), t);

        // 1.0.70 (user: big-round kills on an arm or leg never took it off; log: "big round on living X LeftArm: cut at once",
        // the man dies a frame later, no "cut X at ..."): the living cut runs while he still lives, so the limb rules were skipped and
        // the hit was gone from the list before the death came. Now such a limb hit is owed: if he dies within 1.5 s it gets the
        // limb rules of a killing shot (big round / killing-shot chances, same seed on every machine).
        // 1.1.1 (tester, Fika co-op: "a friend hits me, my health bar drops to zero and they can't attack me anymore, my model stays in
        // place"): on the shooter's machine another human player's health can read dead while he still stands (the victim's machine has
        // the say). Gore took that as a death: limbs / head cut and their hit colliders switched off there, so his shots passed through.
        // A human player now counts as dead only once his body has really become a corpse; bots as before (their health is the host's)
        internal static bool Living(Player p)
        {
            if (p == null) return false;
            if (p.HealthController != null && p.HealthController.IsAlive) return true;
            if (p.IsAI) return false;
            try { return ((Component)p).GetComponentInChildren<EFT.Interactive.Corpse>(true) == null && ((Component)p).GetComponentInParent<EFT.Interactive.Corpse>() == null; }
            catch { return true; }
        }

        // 1.1.6 (user: limbs came off before any cut showed): shots on one spot / the killing shot take a limb only once that part has an
        // open wound (Limb gash); always true when the setting is off or no limb cuts are made (paint only, Limb insides off)
        static int limbWaits;
        // 1.2.63: the exit cut open now, sized as the normal exit holes (big rounds: big exits)
        static int exitHoleLogs, exitMissLogs;
        internal static int exitOnCloth, exitOnCollider;   // 1.2.91.11: chest / belly exits put on the drawn clothes / left on the collider
        static void ExitHole(Pending d, GoreBody b, bool limb, Vector3 ep, Vector3 en)
        {
            try
            {
                if (d.P == null || b == null || d.Bone == null || b.Holes.Count >= Plugin.MaxHoles.Value) return;
                if (Torso.NearPit(b, ep, 0.06f) || Cutter.HoleNear(b, ep, 1.2f)) return;   // already open there
                bool limbKind = limb && Plugin.LimbInsides.Value;
                if (limbKind) { var ins = Limb.Ensure(d.P, b, d.Bone); if (ins == null) limbKind = false; else if (Limb.NearGash(ins, ep, 0.03f)) return; }
                float r = Plugin.ShotHole.Value * d.Strength * Mathf.Lerp(1.3f, 2.2f, Mathf.InverseLerp(0.8f, 1.6f, d.Strength));
                int opened0 = Cutter.Opened;
                if (Cutter.PlainHole(d.P, b, ep, en, d.Bone, r, limbKind, true))   // 1.2.91.11: always a shader hole where the clothes / skin can take one
                {
                    made++;
                    // 1.2.91.11 (tester screenshot: a torn rim with no hole under it): the rim only where clothes / skin really opened
                    bool opened = Cutter.Opened > opened0;
                    // 1.2.68 (user: the exit holes had no rim like the openings): the same painted torn edge (soaked cloth, torn rim, runs)
                    if (opened) try { Blood.CutEdge(d.P, d.Bone, ep, en, r, 0.7f); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] exit hole rim: " + e.Message); }
                    // 1.2.91.11: logged without "Detailed log" too (the first 20 of each), so a tester's log shows it
                    if (opened ? exitHoleLogs++ < 20 : exitMissLogs++ < 20)
                        Plugin.Log.LogInfo($"[Gore] exit hole {(opened ? "cut" : "MISSED the clothes / skin (no rim painted)")} on {d.P.Profile?.Nickname} {d.Part}: r {r:0.000}{(limbKind ? " (limb)" : "")}; chest / belly exits on the clothes {exitOnCloth}, on the collider {exitOnCollider}");
                }
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] exit hole: " + e.Message); }
        }

        static bool LimbOpened(GoreBody b, Transform bone)
        {
            if (Plugin.LimbAfterCut == null || !Plugin.LimbAfterCut.Value || !Plugin.Cutting || !Plugin.LimbInsides.Value || !Plugin.LimbGashes.Value) return true;
            if (Limb.IsArm(bone)) return true;   // 1.2.89: arms have no gashes to wait for
            if (b == null || bone == null) return true;
            var cb = Cutter.CutBone(bone);
            return cb != null && b.Limbs.TryGetValue(cb, out var have) && have.Gashes.Count > 0;
        }

        static readonly List<Pending> owed = new List<Pending>();
        static void Owe(Pending d)
        {
            bool limb = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm || d.Part == EBodyPart.LeftLeg || d.Part == EBodyPart.RightLeg;
            if (!limb || !Plugin.Dismember.Value) return;
            owed.Add(new Pending { P = d.P, Bone = d.Bone, Part = d.Part, At = d.At, Dir = d.Dir, Strength = d.Strength, Energy = d.Energy, Pen = d.Pen, Frag = d.Frag, Seed = d.Seed ^ 0x5bd1e995, Until = Time.time + 1.5f, WasAlive = true, Cal = d.Cal });
        }
        static void OwedTick()
        {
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
                    Atsuko.BloodFlow.CalMods.Enter(d.Cal);   // 1.2.20
                    bool arm = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm;
                    float ease = Mathf.Max(0.01f, Plugin.DismemberEase.Value * Atsuko.BloodFlow.CalMods.X("limboff") * (arm ? Plugin.ArmEase.Value : Plugin.LegEase.Value));
                    float lpunch = Punch(d.Energy, d.Strength);
                    if (GoreApi.Spared(d.P)) continue;   // 1.0.100: a weapon asked to spare the limbs
                    if (Atsuko.BloodFlow.CalMods.X("limboff") <= 0f) continue;   // 1.2.74: this calibre never takes a limb
                    bool big = lpunch >= Plugin.BigCutPunch.Value && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BigCutChance.Value * ease);
                    bool kill = UnityEngine.Random.value < Mathf.Clamp01(Plugin.KillLimbChance.Value * ease * Mathf.Pow(lpunch, 2f));
                    if (kill && !big && !LimbOpened(Cutter.Get(d.P), d.Bone)) kill = false;   // 1.1.6: only once cut open
                    if (!big && !kill) { if (cuts < 20) Plugin.Detail($"[Gore] owed limb on {d.P.Profile?.Nickname} {d.Part}: rolls said no (punch {lpunch:0.00})"); continue; }
                    Vector3 at = d.Bone.TransformPoint(d.At), dir = d.Bone.TransformDirection(d.Dir).normalized;
                    float f = Mathf.Clamp(lpunch, 1f, 2.5f);
                    if (Plugin.LimbFling.Value > 0f ? LimbFling.Start(d.P, d.Bone, at, dir, f) : Cutter.Sever(d.P, d.Bone, at, dir, f))
                    { if (++cuts <= 20) Plugin.Detail($"[Gore] limb off by {(big ? "a big round" : "the killing shot")} (owed from the living cut): {d.P.Profile?.Nickname} {d.Part}, punch {lpunch:0.00}"); }
                }
                catch (Exception e) { Plugin.Log.LogError("[Gore] owed limb: " + e); }
                finally { UnityEngine.Random.state = st; Atsuko.BloodFlow.CalMods.Done(); }
            }
        }

        internal static void Tick()
        {
            if (owed.Count > 0) OwedTick();
            if (pending.Count == 0) return;
            float now = Time.time;
            // 1.0.87 (user: stutters firing a multi-projectile mod gun): hits landing together (several projectiles / pellets on bodies) were all cut in one
            // frame. Now the work per frame is held to "Explosion gore: work per frame (ms)"; what is left goes on the next frames
            tickWatch.Restart(); int did = 0;
            double budget = Mathf.Max(1f, Plugin.GoreFrameMs.Value);
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (i >= pending.Count) continue;
                if (did > 0 && tickWatch.Elapsed.TotalMilliseconds >= budget) { deferred++; break; }
                var d = pending[i];
                if (now < d.Due) continue;
                if (d.P == null || d.Bone == null) { pending.RemoveAt(i); continue; }
                // (0.8.3, user: bursts felt late) still alive: looked at again every frame (it was every 0.25 s, so a killing shot's gore
                // came 0.25-0.75 s after it); the death is known a frame or two later offline, after the host's word in Fika
                if (Living(d.P))
                {
                    // 1.0.67: big rounds cut at once, the target still alive (not heads / necks: those wait for the death)
                    if (Plugin.CutLivingBig.Value && Plugin.Cutting && d.Auth != 2 && d.P.IsAI && !d.Neck && d.Part != EBodyPart.Head
                        && (d.Energy > 1f ? Punch(d.Energy, d.Strength) : d.Strength / 0.92f) >= Plugin.CutAtOnce.Value)
                    {
                        pending.RemoveAt(i);
                        if (liveLogs++ < 12) Plugin.Detail($"[Gore] big round on living {d.P.Profile?.Nickname} {d.Part}: cut at once");
                        did++;
                        try { Apply(d); Owe(d); }
                        catch (Exception e) { Plugin.Log.LogError("[Gore] living cut: " + e); }
                        continue;
                    }
                    if (now > d.Until)
                    {
                        // 1.0.9 (user: shot a scav many times, the chest never opened): hits while alive count towards "hits in one place"
                        // (no gore yet), so the killing shot or the next one on the body opens it
                        try { if (Plugin.Cutting) Cutter.Get(d.P).Hits.Add((d.Bone, d.At)); } catch { }
                        pending.RemoveAt(i);
                    }
                    continue;
                }
                if (d.WasAlive && lateLogs < 12) { lateLogs++; Plugin.Detail($"[Gore] death known {(now - (d.Until - 2.5f)) * 1000f:0} ms after the hit"); }
                pending.RemoveAt(i);
                if (d.Auth == 2) { netWaits++; continue; }   // 1.0.33: another player's shot: their machine decides, the packet does it here
                did++;
                try { Apply(d); }
                catch (Exception e) { Plugin.Log.LogError("[Gore] shot gore: " + e); }
            }
        }

        static int netWaits, netApplied, liveLogs;

        // 1.0.33: every decision runs from one random seed (the decider's, sent with the packet), so every machine rolls the same
        static void Apply(Pending d)
        {
            if (d.Seed == 0) d.Seed = UnityEngine.Random.Range(1, int.MaxValue);
            var st = UnityEngine.Random.state;
            UnityEngine.Random.InitState(d.Seed);
            // 1.2.91.15: one hit = one pose: each skin is baked once for the whole hit (exit search, holes, gashes)
            Cutter.BakeScopeBegin();
            try { Atsuko.BloodFlow.CalMods.Enter(d.Cal); ApplyInner(d); }   // 1.2.20: under the round's calibre
            finally { UnityEngine.Random.state = st; Atsuko.BloodFlow.CalMods.Done(); Cutter.BakeScopeEnd(); }
        }

        // a decision from another player's machine (GoreNet): the same hit, applied here
        internal static bool FromNet(GoreSync.Hit h)
        {
            try
            {
                if (!Singleton<GameWorld>.Instantiated) return false;
                var p = Singleton<GameWorld>.Instance.GetEverExistedPlayerByID(h.Victim);
                if (p == null) { Plugin.Detail($"[Gore] sync: player {h.Victim} not found"); return false; }
                var bone = GoreSync.Find(((Component)p).transform, h.BonePath);
                if (bone == null) { Plugin.Detail($"[Gore] sync: bone {h.BonePath} not found on {p.Profile?.Nickname}"); return false; }
                var d = new Pending
                {
                    P = p, Bone = bone, Col = bone.GetComponent<Collider>(), Part = (EBodyPart)h.Part, Neck = h.Neck, WasAlive = h.WasAlive,
                    At = h.At, Dir = h.Dir, N = h.N, Strength = h.Strength, Energy = h.Energy, Pellets = Mathf.Abs(h.Pellets), Told = h.Pellets < 0, Seed = h.Seed, ForcedGate = h.Gate, Auth = 3
                };
                // 1.1.1: never on this machine's own player (a hit by our own shots is skipped too), nor on a human player still standing
                if (p.IsYourPlayer) return true;
                if (!p.IsAI && Living(p)) { if (netApplied++ < 20) Plugin.Detail($"[Gore] sync: hit on {p.Profile?.Nickname} skipped (a player still alive here)"); return true; }
                if (netApplied++ < 20) Plugin.Detail($"[Gore] sync: hit on {p.Profile?.Nickname} {d.Part} from another player, applied here");
                Apply(d);
                if (Living(d.P)) Owe(d);
                return true;
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] sync apply: " + e); return false; }
        }

        // 1.0.33 (user: cut limbs could not be shot after a while): a round hitting a cut-off limb lying round wakes and pushes it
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
            // Visceral Combat pushes loose rigidbodies itself (our ragdoll pushes are off then): only a piece that was frozen gets ours
            if (true)   // 1.0.43: always (our own objects: nothing else pushes them)
            {
                float imp = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(e, 50f)) * 0.12f, 1f, 8f) * Mathf.Max(0.2f, Plugin.RagdollShot.Value);
                lb.Rb.AddForceAtPosition(dir * imp, s.HitPoint, ForceMode.Impulse);
            }
            try { Blood.GibHit(s.HitPoint, s.HitNormal, dir * 1.5f, 0.05f); } catch { }
            if (LimbBody.ShotPieces++ < 10) Plugin.Detail($"[Gore] cut limb shot: {lb.name}{(was ? " (was frozen, woken)" : "")}, {e:0} J");
        }

        // ---------------- 1.2.49: a round (or a shell of buckshot) on a dead man's head ----------------
        const int FExplode = 1, FThrough = 2, FKill = 4, FExit = 8, FSmall = 16, FTunnel = 32, FWholeKept = 64;

        // the machine that fired: the rolls and the damage; the same result goes to everyone
        static void HeadShot(Pending d, GoreBody b, Transform head, Vector3 at, Vector3 dir, bool exits, Vector3 ep)
        {
            float punch = Punch(d.Energy, d.Strength), raw = Raw(d.Energy, d.Strength), burst = Atsuko.BloodFlow.CalMods.X("headburst");
            // 1.3.0.1 Realistic ballistics: hard penetrators hit the head softer (burst, whole head, damage size) and tunnel more often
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
                    // the middle of the group
                    Vector3 a = Vector3.zero, w = Vector3.zero; foreach (var q in d.Pel) { a += q.At; w += q.Dir; }
                    at = head.TransformPoint(a / n); dir = head.TransformDirection(w.normalized).normalized;
                    raw = Mathf.Max(raw, 1.7f); punch = Mathf.Max(punch, 1.5f);
                }
                else { raw = Plugin.PelletPower.Value; punch = raw * Power; exits = false; }
            }
            // the killing shot on the head: a chance it blows the brains out at once (the big burst) and the head gushes
            // (0.8.4) the chance follows the round's punch: the setting is the chance for a 5.45 rifle round; pistols seldom, full
            // rifle rounds mostly, .338 / 12.7 / slugs nearly always
            float chance = Plugin.HeadBurstByRound.Value ? 1f - Mathf.Pow(1f - Mathf.Clamp(Plugin.HeadKillBurst.Value, 0f, 0.999f), Mathf.Pow(punch, 3.5f)) : Plugin.HeadKillBurst.Value;
            chance = Mathf.Clamp01(chance * burst);
            bool kill = !small && (tight ? burst > 0f : d.WasAlive && UnityEngine.Random.value < chance);
            // 1.0.31 (user: the AK-50 sometimes did nothing: the burst was only ever rolled on the killing shot of a living man, so a
            // .50 into a head already dead only chipped it): rounds from "whole head explodes from round power" take the whole
            // head on any hit; a killing burst is the whole head by chance (x the round's power cubed)
            // 1.2.74: per calibre 'whole head explodes' (x the chance; 0 = never). At 0 a shot that would have taken the whole head is a
            // blowout with the whole head's pieces and blood (FWholeKept, Head.WholeBlood): the head stays, the rest is as big
            float fullX = Atsuko.BloodFlow.CalMods.X("headfull");
            bool bigWould = Plugin.HeadFull.Value && !small && !tight && burst > 0f && d.Energy > 1f && punch >= Plugin.HeadFullFrom.Value;
            bool chanceWould = Plugin.HeadFull.Value && kill && UnityEngine.Random.value < Mathf.Clamp01((tight ? Plugin.PelletExplode.Value * burst : Plugin.HeadFullChance.Value * burst * punch * punch * punch) * (fullX > 0f ? fullX : 1f));
            bool bigFull = bigWould && fullX > 0f, chanceFull = chanceWould && fullX > 0f;
            bool wholeKept = fullX <= 0f && (bigWould || chanceWould) && Plugin.WholeKeptBlood.Value && Atsuko.BloodFlow.CalMods.X("wholeblood") > 0f;   // optional (setting + per calibre)
            if (wholeKept) kill = true;
            // 1.0.76 (user): or a clean hole through the head (rifle-class killing shots; the whole head went first)
            // 1.2.69 (user: a clean tunnel with the new system): the dynamic head gets a channel through instead of the old swapped head
            float tunnelChance = TunnelChance(penT);
            bool tunnel = HeadMorph.On && !bigFull && !chanceFull && !wholeKept && !small && !tight && punchFull >= 0.8f
                && UnityEngine.Random.value < tunnelChance * Atsuko.BloodFlow.CalMods.X("headhole");
            if (tunnel) kill = false;   // through and out: no burst of brains on top
            bool through = !tunnel && !HeadMorph.On && !bigFull && !chanceFull && Plugin.HeadThrough.Value && d.WasAlive && !small && !tight && !b.Through && HeadMorph.Of(b) == null && punchFull >= 0.8f
                && UnityEngine.Random.value < Mathf.Lerp(Plugin.HeadThroughChance.Value, Mathf.Max(Plugin.HeadThroughChance.Value, Plugin.RealCleanTunnel.Value), penT) * Atsuko.BloodFlow.CalMods.X("headhole");
            int flags = (bigFull || chanceFull ? FExplode : 0) | (through ? FThrough : 0) | (kill ? FKill : 0) | (exits ? FExit : 0) | (small ? FSmall : 0) | (tunnel ? FTunnel : 0) | (wholeKept ? FWholeKept : 0);

            // what it does to the head itself
            var f = new List<float> { punch, d.Strength };
            float dmg = Plugin.HeadDmg.Value * Atsuko.BloodFlow.CalMods.X("headdmg"), least = Plugin.HeadWeakest.Value;
            void One(Vector3 lp, Vector3 ld, float x, bool exit, bool tun = false)
            {
                var h = HeadShape.Round(HeadMorph.PointIn(head, lp), HeadMorph.DirIn(head, ld), x, dmg * UnityEngine.Random.Range(0.8f, 1.25f));
                float ex = Plugin.HeadExitAmt.Value; if (exit && ex > 0f) h.Exit = Mathf.Min(0.08f, Mathf.Max(0.012f, h.Bone * 1.15f) * ex);
                h.Hole *= Plugin.HeadHoleSize.Value;
                if (tun) h.Tunnel = Mathf.Clamp(h.Hole, 0.004f, 0.014f);   // 1.2.69: Expand makes the channel (an ordinary hit if it only grazes) h.Depth *= Plugin.HeadCave.Value; h.Sag *= Plugin.HeadCave.Value; h.Crater = Mathf.Min(0.06f, h.Crater * Plugin.HeadBrain.Value);
                HeadShape.Pack(h, f);
            }
            if (small) for (int i = 0; i < n && i < Mathf.Min(Plugin.PelletHoles.Value, 14); i++) One(head.TransformPoint(d.Pel[i].At), head.TransformDirection(d.Pel[i].Dir), raw * Power, false);
            else { float x = Mathf.Max(least, raw) * Power; One(at, dir, x, tunnel || !tight && (x >= 0.85f || UnityEngine.Random.value < 0.35f), tunnel); }

            if (headLogs++ < 40) Plugin.Detail($"[Gore] head shot on {d.P.Profile?.Nickname}{(d.WasAlive ? " (killing)" : "")}: {Atsuko.BloodFlow.CalMods.CurrentCal}, {d.Energy:0} J{(d.Round > 1 ? $", {n} of {d.Round} pellets within {wide * 100f:0} cm at {d.Dist:0} m: {(tight ? "TIGHT GROUP" : small ? "small holes" : "added together")}" : "")}, power {punch:0.00}{(penT > 0f || Mathf.Abs(penS - 1f) > 1e-4f ? $" (pen {d.Pen:0}{(d.Frag > 0f && Plugin.RealFrag.Value ? $", frag {d.Frag:0.00}" : "")}: realistic x{penS:0.00}, tunnel {tunnelChance * 100f:0}%)" : "")}, burst chance {chance * 100f:0}% -> {((flags & FExplode) != 0 ? "WHOLE HEAD" : tunnel ? "clean tunnel (dynamic)" : through ? "clean hole through" : kill ? "BURST" : "no burst")}");
            Vector3 la = head.InverseTransformPoint(at), lb = head.InverseTransformDirection(dir), lc = head.InverseTransformPoint(ep); var fa = f.ToArray(); int seed = UnityEngine.Random.Range(1, int.MaxValue);
            if (d.Auth == 1) GoreOps.SendHead(d.P, seed, flags, n, la, lb, lc, fa);
            GoreOps.Seeded(seed, () => HeadDo(d.P, b, head, flags, at, dir, ep, fa));
        }

        internal static void HeadFromNet(Player p, int seed, int flags, int pellets, Vector3 a, Vector3 b, Vector3 c, float[] f)
        {
            var head = p.PlayerBones?.Head?.Original; if (head == null || f == null || f.Length < 2 || VcLink.HeadGone(p)) return;
            var body = Cutter.Get(p); if (Cutter.AlreadyOff(body, head)) return;
            body.HeadAt = a; body.HeadDir = b; body.HasHeadHit = true; body.HeadStrength = f[1];
            GoreOps.Seeded(seed, () => HeadDo(p, body, head, flags, head.TransformPoint(a), head.TransformDirection(b).normalized, head.TransformPoint(c), f));
        }

        // every machine, from the same seed
        static int hitGearLogs;
        static void HeadDo(Player p, GoreBody b, Transform head, int flags, Vector3 at, Vector3 dir, Vector3 ep, float[] f)
        {
            float punch = f[0], strength = f[1]; made++;
            // 1.2.60 (user): with the dynamic head, the whole head explode and the side burst are one dynamic blowout (setting)
            bool explode = (flags & FExplode) != 0;
            bool blowouts = Head.Blowouts && !(explode && Plugin.HeadBlowWhole.Value);   // 1.2.61: or the whole head explode stays (setting)
            if (explode && !blowouts && Head.Explode(p, b, head, at, dir, punch)) return;
            if ((flags & FThrough) != 0 && Head.Through(p, b, head, at, dir, punch)) return;
            bool morphed = false;
            if (HeadMorph.On)
            {
                var hits = new List<HeadShape.Hit>(); for (int i = 2; i + HeadShape.Floats <= f.Length; i += HeadShape.Floats) hits.Add(HeadShape.Unpack(f, i));
                morphed = HeadMorph.Add(p, b, head, hits);
            }
            if (explode && blowouts && !morphed && Head.Explode(p, b, head, at, dir, punch)) return;   // a head that cannot change: the old explode
            Head.Punch = Plugin.HeadBurstByRound.Value ? punch : 1f;
            bool exits = (flags & FExit) != 0, kill = (flags & FKill) != 0 || explode && blowouts;
            bool firstBurst = !Head.Burst(b);   // 1.2.74
            Head.BlowShare = explode && blowouts ? Head.MaxShare : Head.ShareOf(punch);
            try
            {
                if ((flags & FTunnel) != 0)
                {   // 1.2.69: clean through: a little out of the hole in, a spray out of the back, nothing that adds up to a head pop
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
            if ((flags & FWholeKept) != 0 && firstBurst) try { Head.WholeBlood(p, b, head, at, dir, punch); } catch (Exception e) { Plugin.Log.LogError("[Gore] whole head blood: " + e.Message); }   // 1.2.74
            // 1.2.62 (user: helmets stayed on after medium hits): a strong enough hit on a dynamic head knocks the gear off without a burst
            // (heads only get gore once dead; after a burst KnockGear finds nothing left)
            if (morphed && Plugin.HeadGearOff.Value && punch >= Plugin.HeadGearFrom.Value)
            {
                try { int g = Cutter.KnockGear(p, b, head, dir, (dir.normalized * 0.8f + Vector3.up * 0.3f).normalized, Mathf.Clamp(punch, 0.8f, 1.5f)); if (g > 0 && hitGearLogs++ < 20) Plugin.Detail($"[Gore] head hit power {punch:0.00} knocked {g} gear off {p.Profile?.Nickname}"); }
                catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] head hit gear: " + e.Message); }
            }
        }

        static void ApplyInner(Pending d)
        {
            var b = Cutter.Get(d.P);
            float now = Time.time;
            Vector3 at = d.Bone.TransformPoint(d.At), dir = d.Bone.TransformDirection(d.Dir).normalized, n = d.Bone.TransformDirection(d.N).normalized;
            if (d.Round > 1 && d.Part != EBodyPart.Head) d.Energy *= Plugin.PelletBody.Value;   // 1.2.49
            b.Hits.Add((d.Bone, d.At));                 // counted even when no gore is made now (pellets, holes full)
            bool limb = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm || d.Part == EBodyPart.LeftLeg || d.Part == EBodyPart.RightLeg;
            // 0.9.0 (user): every shot on an arm / leg counts by its punch cubed (5.45 = 1, 7.62x54R ~2.5, .338 ~5; pistols count as the
            // weakest round setting); the limb comes off when one spot has had enough, or at once now and then from a really big round
            float lpunch = 0f, lhere = 0f;
            // 1.0.67: a target still alive (big round cut at once) keeps his limbs: holes only (checked on each machine at the hit)
            bool livingNow = Living(d.P);
            if (limb && Plugin.Dismember.Value)
            {
                lpunch = Punch(d.Energy, d.Strength);
                b.LimbDmg.Add((d.Bone, d.At, Mathf.Pow(lpunch, 3f)));
                float spot = Plugin.LimbSpotSize.Value;
                foreach (var h in b.LimbDmg) if (h.bone == d.Bone && (h.local - d.At).sqrMagnitude < spot * spot) lhere += h.w;
            }
            if (d.Part == EBodyPart.Head) { if (now < b.NextHead) return; b.NextHead = now + 0.05f; }   // 1.2.49: pellets on the chest in the same shot swallowed the ones on the head
            else
            {
                if (now < b.NextGore) return;               // a shotgun's pellets: one gore step per body per moment
                b.NextGore = now + 0.06f;
            }
            if (n.sqrMagnitude < 0.5f) n = -dir;

            // where the round came out: through the hit collider from the far side
            bool exits = false; Vector3 ep = at, en = dir;
            if (d.Col != null && d.Col.enabled)
            {
                var ray = new Ray(at + dir * 0.7f, -dir);
                if (d.Col.Raycast(ray, out var h, 0.7f) && (h.point - at).sqrMagnitude > 0.03f * 0.03f) { ep = h.point; en = h.normal; exits = true; }
            }
            // no exit through the collider (arms and legs): where the shot line leaves the drawn skin on the far side
            bool limbHit = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm || d.Part == EBodyPart.LeftLeg || d.Part == EBodyPart.RightLeg;
            if (!exits && limbHit && Cutter.FarSide(d.P, at, dir, Plugin.ShotHole.Value, out var far))
            {
                float thru = Vector3.Dot(far - at, dir);
                if (thru > 0.03f && thru < 0.22f) { ep = far; en = dir; exits = true; }
            }
            // 1.2.91.11 (tester screenshot: torn exit rims on the back of a hoodie, no hole): the chest / belly exit came from the hit
            // collider, which does not lie on the clothes (and its normal is rough), so the hole missed the cloth. Now the exit is where
            // the shot line leaves the drawn clothes / skin, as on arms and legs; the collider point stays when that is not found or lies
            // far from it (an arm behind the back is not the exit)
            if (exits && (d.Part == EBodyPart.Chest || d.Part == EBodyPart.Stomach) && !d.Neck && Cutter.FarSide(d.P, at, dir, Plugin.ShotHole.Value, out var tfar))
            {
                float colThru = Vector3.Dot(ep - at, dir), thru = Vector3.Dot(tfar - at, dir);
                if (thru > colThru - 0.06f && thru < colThru + 0.12f) { ep = tfar; en = dir; exitOnCloth++; }
                else exitOnCollider++;
            }
            bool full = b.Holes.Count >= Plugin.MaxHoles.Value;
            // 1.0.31 (user idea) wound mode Paint then cut: a spot is cut open only once Blood Flow's painted wound there is deep enough
            // (1 = yes, 0 = painted but not deep yet: paint only, -1 = no paint there, e.g. under armour: the hit-count rules below);
            // big rounds cut at once
            bool ptc = Plugin.PaintFirst;
            float punchNow = d.Energy > 1f ? Punch(d.Energy, d.Strength) : d.Strength / 0.92f;
            bool atOnce = punchNow >= Plugin.CutAtOnce.Value;
            float cutEase0 = Mathf.Max(0.1f, Plugin.CutEase.Value);
            // 1.0.56 (user: leg holes were cut at once, never painted first; log: 'RightLeg: punch 0.79, paint depth 0.74 / exit 1.74 ->
            // CUT' on the FIRST hit): exit wounds are painted about twice as deep as entries, so the exit side must reach twice the depth
            int Gate(Vector3 w, float need)
            {
                if (!ptc || atOnce) return 1;
                // 1.1.6: arms and legs count the deepest paint near the hit and open sooner (they came off before ever being cut)
                float lv = limb ? Atsuko.BloodFlow.Flesh.LevelNear(d.P, w, Plugin.LimbPaintReach.Value) : Atsuko.BloodFlow.Flesh.LevelAt(d.P, w);
                if (lv < 0f) return -1;
                return lv >= need * (limb ? Plugin.LimbCutLevel.Value : Plugin.PaintCutLevel.Value) / cutEase0 ? 1 : 0;
            }
            int gate = Gate(at, 1f);
            if (exits) gate = Merge(gate, Gate(ep, 2f));
            if (d.ForcedGate != 9) gate = d.ForcedGate;   // 1.0.33: the deciding machine's gate (its paint)
            // 1.0.33: this machine's player fired: send the decision (same hit, same seed, same gate) to everyone
            if (d.Auth == 1)
                GoreSync.Send(new GoreSync.Hit
                {
                    Sender = GoreSync.MyId(), Victim = d.P.ProfileId, BonePath = GoreSync.Path(((Component)d.P).transform, d.Bone), Part = (int)d.Part,
                    Pellets = d.Part == EBodyPart.Head && Plugin.HeadChunks.Value ? -d.Pellets : d.Pellets /* < 0: what it does to the head comes as GoreOps 5 */, Seed = d.Seed, Gate = gate, Neck = d.Neck, WasAlive = d.WasAlive, At = d.At, Dir = d.Dir, N = d.N,
                    Strength = d.Strength, Energy = d.Energy
                });
            if (ptc && gateLogs < 30) { gateLogs++; Plugin.Detail($"[Gore] paint then cut on {d.P.Profile?.Nickname} {d.Part}: punch {punchNow:0.00}{(atOnce ? " (cuts at once)" : "")}, paint depth {Atsuko.BloodFlow.Flesh.LevelAt(d.P, at):0.00}{(exits ? $" / exit {Atsuko.BloodFlow.Flesh.LevelAt(d.P, ep):0.00}" : "")} -> {(gate > 0 ? "CUT" : gate == 0 ? "paint only" : "no paint: hit rules")}"); }

            // 1.2.91.47 (user): a killing .338 / .50 round on the chest or belly blows it open front and back like an explosion does, the
            // belly now and then with guts hanging out of the exit. Decided here, under the hit's seed and after its word went out, from the
            // round's energy (sent with the hit; the calibre is not): the same on every machine and in a raid replay
            bool megaPart = !d.Neck && (d.Part == EBodyPart.Chest || d.Part == EBodyPart.Stomach) && Plugin.BigBlowouts != null && Plugin.BigBlowouts.Value;
            string megaNo = !megaPart ? null : !d.WasAlive ? "not the killing shot (body already dead)" : d.Round != 1 ? "shotgun pellets" : !Plugin.Cutting ? "wound mode is paint only"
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
            // the neck counts as the head in the game, but it is not the head: no skin cut (nothing inside it to show) and no head
            // pieces chipped; Blood Flow draws a layered neck wound with the spine in it (2026-12-05)
            // 1.0.100: a weapon asked to keep this head on
            if ((d.Neck || d.Part == EBodyPart.Head) && GoreApi.HeadSpared(d.P)) { if (headLogs++ < 6) Plugin.Detail($"[Gore] head hit on {d.P.Profile?.Nickname}: kept (the weapon spares heads)"); return; }
            // 1.0.31: a really big round through the neck takes the whole head (the .50 hit the neck: nothing happened)
            if (d.Neck && Plugin.HeadFull.Value && Atsuko.BloodFlow.CalMods.X("headfull") > 0f && d.Energy > 1f && Punch(d.Energy, d.Strength) * PenScale(d) >= Plugin.HeadFullFrom.Value)
            {
                var hd = d.P.PlayerBones?.Head?.Original;
                // 1.2.60: or the biggest blowout there is (from the same seed on every machine)
                if (hd != null && Head.Blowouts && !Plugin.HeadBlowWhole.Value && !Head.Burst(b))
                {
                    var pp = d.P; var hit = at; var way = dir; float pu = Punch(d.Energy, d.Strength) * PenScale(d);
                    GoreOps.Seeded(d.Seed, () => { Head.BlowShare = Head.MaxShare; Head.Punch = pu; try { Head.Chunks(pp, b, hd, hit, way, pu, true, true); } finally { Head.BlowShare = -1f; } });
                    if (Head.Burst(b)) { made++; return; }
                }
                if (hd != null && Head.Explode(d.P, b, hd, at, dir, Punch(d.Energy, d.Strength) * PenScale(d))) { made++; return; }
            }
            if (d.Neck) { if (++neckSkipped <= 3) Plugin.Detail($"[Gore] neck hit on {d.P.Profile?.Nickname}: left to Blood Flow (no cut, no head pieces)"); return; }

            // 0.9.0: a head Visceral Combat took (its bone is shrunk away): left alone (pieces on it spun round wildly)
            if (d.Part == EBodyPart.Head && VcLink.HeadGone(d.P)) return;
            const bool owed = false;   // 1.0.99: owed bursts were for heads taken from Visceral Combat
            // 1.0.97 (user: SMGs never burst a head even after a whole magazine; 5.7x28 hits hard but never did): the head gate used the
            // raw calibre x speed strength (5.7x28 ~0.85, 4.6x30 ~0.68, 5.45 / 5.56 past ~100 m < 0.9), so with "Head opens from" 0.9
            // those rounds never opened, chipped or burst a head at all. Now the head counts the round's energy (punch, never less than
            // "Weakest round counts as") like the body and the burst chance already do: what counts is the stronger of the two.
            float headStr = d.Part == EBodyPart.Head ? Mathf.Max(d.Strength, 0.92f * Punch(d.Energy, d.Strength)) : d.Strength;
            if (d.Part == EBodyPart.Head && d.Told) return;   // 1.2.49: GoreOps 5
            if (d.Part == EBodyPart.Head && (headStr >= Plugin.HeadOpenMin.Value || owed || HeadMorph.On && Plugin.HeadChunks.Value))
            {
                if (headStr > d.Strength && headLogs++ < 6) Plugin.Detail($"[Gore] head hit: calibre strength {d.Strength:0.00} -> by energy {headStr:0.00} ({d.Energy:0} J)");
                d.Strength = headStr;
                var head = d.P.PlayerBones?.Head?.Original ?? d.Bone;
                b.HeadAt = head.InverseTransformPoint(at); b.HeadDir = head.InverseTransformDirection(dir); b.HasHeadHit = true; b.HeadStrength = d.Strength;
                if (Plugin.HeadChunks.Value)
                {
                    // no cuts: Blood Flow draws the layered head wound, here only chunks fly (2026-12-05); 1.2.49: or the dynamic head
                    HeadShot(d, b, head, at, dir, exits, ep);
                    return;
                }
                d.Strength *= PenScale(d);   // 1.3.0.1: Realistic ballistics (old cut heads; HeadShot scales its own)
                // the small entry, the opening where it came out (or at the hit if it did not)
                // the small entry: only a few per head, and none on or beside an opening (they cluttered the head with rings)
                if (Head.Solid(b))
                {
                    // the solid head: the entry chips (one piece), the exit more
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

            // 0.9.0: arms and legs come off after enough on one spot (or a really big round), cut where they were hit
            if (limb && Plugin.Dismember.Value && !livingNow && !GoreApi.Spared(d.P) && Atsuko.BloodFlow.CalMods.X("limboff") > 0f)   // 1.0.100: unless a weapon spared them; 1.2.74: or the calibre's 'limbs come off' is 0
            {
                // 0.9.4: "7. Dismemberment" eases (master x arm / leg) scale the threshold and the chances
                bool arm = d.Part == EBodyPart.LeftArm || d.Part == EBodyPart.RightArm;
                float ease = Mathf.Max(0.01f, Plugin.DismemberEase.Value * Atsuko.BloodFlow.CalMods.X("limboff") * (arm ? Plugin.ArmEase.Value : Plugin.LegEase.Value));
                float need = Plugin.LimbSpotHits.Value / ease;
                bool big = lpunch >= Plugin.BigCutPunch.Value && UnityEngine.Random.value < Mathf.Clamp01(Plugin.BigCutChance.Value * ease);
                bool killShot = d.WasAlive && UnityEngine.Random.value < Mathf.Clamp01(Plugin.KillLimbChance.Value * ease * Mathf.Pow(lpunch, 2f));
                bool opened = LimbOpened(b, d.Bone);
                if ((lhere >= need || killShot) && !opened && !big && limbWaits++ < 10) Plugin.Detail($"[Gore] limb kept on {d.P.Profile?.Nickname} {d.Part}: not cut open yet (Limbs come off only once cut open)");
                if (((lhere >= need || killShot) && opened) || big)
                {
                    // 1.0.67: flung back hard first, torn off a moment later (LimbFling); 0 = cut at once
                    if (Plugin.LimbFling.Value > 0f ? LimbFling.Start(d.P, d.Bone, at, dir, Mathf.Clamp(lpunch, 1f, 2.5f)) : Cutter.Sever(d.P, d.Bone, at, dir, Mathf.Clamp(lpunch, 1f, 2.5f)))
                    {
                        if (++cuts <= 20) Plugin.Detail($"[Gore] limb off by {(lhere >= need ? "shots on one spot" : big ? "a big round" : "the killing shot")}: punch {lpunch:0.00}, spot {lhere:0.0}/{need:0.0} (ease {ease:0.00})");
                        made++; return;
                    }
                }
            }

            // bodies: no cuts unless asked (Blood Flow's layered flesh wounds show the damage)
            if (!Plugin.Cutting) return;
            // (0.8.6) the body follows the round's energy too (5.45 ~0.92 as before; merged pellets count as one heavier hit)
            if (Plugin.HeadBurstByRound.Value && d.Energy > 1f) d.Strength = 0.92f * Punch(d.Energy, d.Strength);
            // 1.2.63 (user: exits were painted but never cut): "Exit wounds always cut a hole" cuts the exit after whatever this hit did
            // (gash, chest opening, plain holes), unless an opening / hole is already there
            bool exitCut = exits && Plugin.ExitHoles.Value && d.Part != EBodyPart.Head && !d.Neck;
            try
            {
                // 1.0.30: arms and legs have muscle and a bone inside (Limb): small holes show meat, gashes open and dig to the bone
                if (limb && Plugin.LimbInsides.Value && Limb.Hit(d.P, b, d.Bone, at, n, dir, exits, ep, en, d.Strength, full, ptc ? gate : 2)) { made++; return; }
                // a big hit on the chest / belly tears it open (ribs, organs)
                // repeated hits on the chest / belly tear it open (ribs and organs show); more in the same place knock pieces out
                float cutEase = Mathf.Max(0.1f, Plugin.CutEase.Value * Atsuko.BloodFlow.CalMods.X("torso"));   // 1.0.9 "Cutting ease": fewer hits, less strength needed
                bool torsoPart = d.Part == EBodyPart.Chest || d.Part == EBodyPart.Stomach;
                // 1.0.9: a hit into an opened chest / belly always carves it (deeper and wider, as the head bowl) - no waiting for more hits
                if (torsoPart && b.Torso != null) Wobble.Hit(b, dir, d.Strength);   // 1.2.48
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
                    // big rounds open it sooner: .338 / slugs at once, full rifle rounds a hit earlier
                    int need = d.Strength >= 1.45f ? 1 : d.Strength >= 1.2f ? Mathf.Max(1, Plugin.TorsoHits.Value - 1) : Plugin.TorsoHits.Value;
                    need = Mathf.Max(1, Mathf.RoundToInt(need / cutEase));
                    if (here >= Mathf.Max(1, Mathf.RoundToInt(Plugin.RibHits.Value / cutEase)) && b.Torso != null && Cutter.HoleNear(b, op, 1.3f)) { }
                    else if ((ptc ? gate > 0 || (gate < 0 && here >= need && d.Strength * cutEase >= Plugin.TorsoOpenMin.Value) : here >= need) && !Torso.NearPit(b, op, 0.07f) && !Torso.NearPit(b, at, 0.07f))   // 1.0.20: 0.02 -> 0.07, no openings packed beside each other   // 1.0.9: plain holes there no longer block it (an earlier exit hole on the same line did)
                    {
                        if (!ptc && exits && !Cutter.HoleNear(b, at, 1.2f) && !Torso.NearPit(b, at, 0.06f)) Cutter.Hole(d.P, at, n, d.Bone, Plugin.ShotHole.Value * d.Strength);
                        if (Torso.OpenAt(d.P, b, d.Bone, op, exits ? en : n, dir, d.Strength))
                        {
                            // 1.0.26: a really big round (12.7 and up) tears the entry open too, not only the exit
                            if (exits && d.Strength >= 1.6f && !Torso.NearPit(b, at, 0.07f)) Torso.OpenAt(d.P, b, d.Bone, at, n, dir, d.Strength * 0.85f);
                            made++; return;
                        }
                    }
                }

                if (full) return;
                if (ptc) return;   // 1.0.31: paint then cut: small hits are Blood Flow's painted wounds, no plain holes
                float r = Plugin.ShotHole.Value * d.Strength;
                // 1.0.29 (user: red impact holes on the cuts): no plain hole within 6 cm of a torso opening
                // 1.1.9: beside a hole: torn longer toward the hit (Cutter.PlainHole)
                if (!Torso.NearPit(b, at, 0.06f) && Cutter.PlainHole(d.P, b, at, n, d.Bone, r, false)) made++;
                if (exits && !Torso.NearPit(b, ep, 0.06f) && Cutter.PlainHole(d.P, b, ep, en, d.Bone, r * Mathf.Lerp(1.3f, 2.2f, Mathf.InverseLerp(0.8f, 1.6f, d.Strength)), false)) made++;   // big rounds: big exits
            }
            finally { if (exitCut) ExitHole(d, b, limb, ep, en); }
        }
    }
}
