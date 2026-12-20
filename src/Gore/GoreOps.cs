using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.47 (user, Fika test: cuts mostly synced, ragdolls desynced after torso splits, no blood from the other player's hits):
    // gore decisions that were made on every machine by itself (random rolls) are made on one and sent:
    //   1 = explosion gore on a body (killed by a blast, or a dead body near one): the "lead" player (BodySync.Lead) decides
    //   2 = cut in half by a mod weapon, 3 = limb off by a mod weapon: the machine that did it
    //   5 = a hit on a dead man's head (1.2.49): what it does (explode / clean hole / burst) and the damage on the head, as the shooter's machine has it
    //   4 = the blood of a mod weapon's hit (stakes, blades, beams: their shots are made on the shooter's machine only)
    // The receiver runs the same code with the same random seed, at points given relative to the body.
    // object[] { Sender, Victim, Kind, Seed, Flags, I1, S1, A, B, C, F }
    internal static class GoreOps
    {
        internal const string PackPrefix = "675a4f1ac0ffee0000f1a";   // Atsuko's Weapons item ids
        internal static int Sent, Got, Applied, Missed;

        internal static bool Blasts => BodySync.On;   // the same switch: ragdoll sync carries the blast gore too
        internal static bool Cuts => BodySync.On;
        internal static bool BloodOn => GoreSync.On && !GoreSync.Headless && Plugin.SyncBlood != null && Plugin.SyncBlood.Value;

        // ---------------- seeded runs ----------------
        internal static void Seeded(int seed, Action a)
        {
            var st = UnityEngine.Random.state;
            UnityEngine.Random.InitState(seed);
            try { a(); } finally { UnityEngine.Random.state = st; }
        }
        internal static T Seeded<T>(int seed, Func<T> a)
        {
            var st = UnityEngine.Random.state;
            UnityEngine.Random.InitState(seed);
            try { return a(); } finally { UnityEngine.Random.state = st; }
        }
        internal static int NewSeed() => UnityEngine.Random.Range(1, int.MaxValue);

        // the body's pelvis (where it really lies), else the player object
        internal static Transform Anchor(Player p)
        {
            try
            {
                var hb = p.PlayerBones?.Head?.Original;
                var pel = hb != null ? Rig.Up(hb, "Pelvis") : null;
                if (pel != null) return pel;
            }
            catch { }
            return ((Component)p).transform;
        }

        static void Send(Player p, int kind, int seed, int flags, int i1, string s1, Vector3 a, Vector3 b, Vector3 c, float[] f)
        {
            string me = GoreSync.MyId();
            if (me == null || p == null) return;
            try { GoreNet.SendOp(new object[] { me, p.ProfileId, kind, seed, flags, i1, s1 ?? "", a, b, c, f ?? Array.Empty<float>() }); Sent++; }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] op send: " + e.Message); }
        }

        // ---------------- senders ----------------
        internal static void SendBlast(Player p, Vector3 src, bool known, bool dead, float d, int seed, Vector3? from = null)
        {
            var an = Anchor(p);
            Send(p, 1, seed, (known ? 1 : 0) | (dead ? 2 : 0) | 4, 0, null, an.InverseTransformPoint(src), from ?? Vector3.zero, Vector3.zero, new[] { d });   // 1.2.91.30: b = where the blast really was (things fly away from it)
            Plugin.Detail($"[Gore] op sent: explosion gore on {p.Profile?.Nickname}{(dead ? " (dead body)" : "")}");
        }

        internal static void SendHalf(Player p, Vector3 at, int seed, Vector3? from = null)
        {
            Send(p, 2, seed, 0, 0, null, Anchor(p).InverseTransformPoint(at), from ?? Vector3.zero, Vector3.zero, null);
        }

        internal static void SendLimb(Player p, Transform hit, Vector3 at, Vector3 dir, int seed)
        {
            string path = GoreSync.Path(((Component)p).transform, hit);
            Send(p, 3, seed, 0, 0, path, hit.InverseTransformPoint(at), hit.InverseTransformDirection(dir), Vector3.zero, null);
        }

        // flags: Shots.HeadDo; a / b / c in the head bone's space
        internal static void SendHead(Player p, int seed, int flags, int pellets, Vector3 a, Vector3 b, Vector3 c, float[] f) => Send(p, 5, seed, flags, pellets, null, a, b, c, f);

        static readonly AccessTools.FieldRef<Shot, RaycastHit> shotHit = AccessTools.FieldRefAccess<Shot, RaycastHit>("_hit");
        static readonly AccessTools.FieldRef<Shot, Vector3> shotVel = AccessTools.FieldRefAccess<Shot, Vector3>("_currentVelocity");

        static bool IsPack(Item i) { try { return i != null && i.TemplateId.ToString().StartsWith(PackPrefix, StringComparison.Ordinal); } catch { return false; } }

        // Hooks.Hit: a mod weapon's hit made by this machine's player: its blood goes to the others
        internal static void MaybeSendBlood(Shot s)
        {
            if (s == null || !BloodOn || !(s.HittedBallisticCollider is BodyPartCollider bpc)) return;
            var p = bpc.Player as Player;
            if (p == null || p.IsYourPlayer) return;
            string me = GoreSync.MyId();
            if (me == null || s.PlayerProfileID != me) return;
            if (!IsPack(s.Ammo) && !IsPack(s.Weapon)) return;
            var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
            var t = col != null ? col.transform : bpc.transform;
            float speed = Mathf.Sqrt(s.VelocitySqrMagnitude);
            Send(p, 4, 0, 0, (int)bpc.BodyPartColliderType, s.Ammo != null ? s.Ammo.TemplateId.ToString() : "",
                t.InverseTransformPoint(s.HitPoint), t.InverseTransformDirection(s.HitNormal), t.InverseTransformDirection(s.Direction),
                new[] { speed, s.BulletMassGram, s.BulletDiameterMilimeters, s.PenetrationPower });
        }

        // ---------------- receiving ----------------
        sealed class Op { public Player P; public int Kind, Seed, Flags, I1; public string S1, From; public Vector3 A, B, C; public float[] F; public float Until; }
        static readonly List<Op> waiting = new List<Op>();

        internal static void FromNet(object[] a)
        {
            if (GoreSync.Headless || !GoreSync.On || !Singleton<GameWorld>.Instantiated) return;
            Got++;
            var p = Singleton<GameWorld>.Instance.GetEverExistedPlayerByID((string)a[1]) as Player;
            if (p == null || p.IsYourPlayer) { Missed++; return; }
            var op = new Op { From = (string)a[0], P = p, Kind = (int)a[2], Seed = (int)a[3], Flags = (int)a[4], I1 = (int)a[5], S1 = (string)a[6], A = (Vector3)a[7], B = (Vector3)a[8], C = (Vector3)a[9], F = (float[])a[10], Until = Time.time + 3f };
            if (!TryApply(op)) waiting.Add(op);
        }

        // ops on a body that is still alive here (the death came later than the op) wait up to 3 s
        internal static void Tick()
        {
            if (waiting.Count == 0) return;
            for (int i = waiting.Count - 1; i >= 0; i--)
            {
                var op = waiting[i];
                bool done;
                try { done = op.P == null || TryApply(op); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] op: " + e.Message); done = true; }
                if (done) waiting.RemoveAt(i);
                else if (Time.time > op.Until) { waiting.RemoveAt(i); Missed++; Plugin.Detail($"[Gore] op {op.Kind} on {op.P?.Profile?.Nickname} dropped: still alive here after 3 s"); }
            }
        }

        static bool TryApply(Op op)
        {
            var p = op.P;
            switch (op.Kind)
            {
                case 1:
                {
                    if (!Plugin.Cutting && !Plugin.Dismember.Value) return true;
                    if (Plugin.Flesh == null) return true;
                    if (Shots.Living(p)) return false;
                    Vector3 src = Anchor(p).TransformPoint(op.A);
                    bool known = (op.Flags & 1) != 0, dead = (op.Flags & 2) != 0;
                    float d = op.F != null && op.F.Length > 0 ? op.F[0] : 0f;
                    VcLink.BodyBlast(p, src, known, dead, d, op.Seed, (op.Flags & 4) == 0, false, op.B == Vector3.zero ? (Vector3?)null : op.B);   // 1.2.91.29: 4 = a cut in half comes as its own op
                    break;
                }
                case 2:
                {
                    if (Shots.Living(p)) return false;   // 1.2.91.29: the death is not here yet
                    Vector3 at = Anchor(p).TransformPoint(op.A);
                    Seeded(op.Seed, () => VcLink.HalfNow(p, at, true, op.B == Vector3.zero ? (Vector3?)null : op.B));   // 1.2.91.29: it happened there, so it does here, whatever the distance
                    break;
                }
                case 3:
                {
                    if (Shots.Living(p)) return false;
                    var hit = GoreSync.Find(((Component)p).transform, op.S1);
                    if (hit == null) { Missed++; return true; }
                    Vector3 at = hit.TransformPoint(op.A), dir = hit.TransformDirection(op.B);
                    Seeded(op.Seed, () => GoreApi.CutLimbHere(p, hit, at, dir));
                    break;
                }
                case 5:
                    if (Shots.Living(p)) return false;
                    Shots.HeadFromNet(p, op.Seed, op.Flags, op.I1, op.A, op.B, op.C, op.F);
                    break;
                case 4: Blood(op); break;
                default: return true;
            }
            Applied++;
            return true;
        }

        static readonly Dictionary<string, Item> ammoCache = new Dictionary<string, Item>();
        static void Blood(Op op)
        {
            var p = op.P;
            if (!Atsuko.BloodFlow.Plugin.Enabled.Value) return;
            BodyPartCollider bpc = null;
            foreach (var b in ((Component)p).GetComponentsInChildren<BodyPartCollider>(false))
                if (b != null && (int)b.BodyPartColliderType == op.I1) { bpc = b; break; }
            if (bpc == null) { Missed++; return; }
            var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
            var t = col != null ? col.transform : bpc.transform;
            Item ammo = null;
            if (!string.IsNullOrEmpty(op.S1) && !ammoCache.TryGetValue(op.S1, out ammo))
            {
                try { ammo = Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(true).ToString(), op.S1, null); } catch { ammo = null; }
                ammoCache[op.S1] = ammo;
            }
            float speed = op.F.Length > 0 ? op.F[0] : 300f, mass = op.F.Length > 1 ? op.F[1] : 10f, dia = op.F.Length > 2 ? op.F[2] : 9f, pen = op.F.Length > 3 ? op.F[3] : 20f;
            Vector3 hp = t.TransformPoint(op.A), hn = t.TransformDirection(op.B), dir = t.TransformDirection(op.C);
            if (dir.sqrMagnitude < 1e-6f) dir = -hn;
            dir.Normalize();
            var shot = Shot.Create(ammo, 0, 0, hp - dir * 0.05f, dir, speed, speed, mass, dia, 0f, pen, 0f, 0f, 0f, 0f, 0, 0, null, null, 0f, null, null, 0, null);
            shot.HittedBallisticCollider = bpc;
            ref var h = ref shotHit(shot);
            h.point = hp; h.normal = hn;
            shotVel(shot) = dir * speed;
            try { Atsuko.BloodFlow.CalMods.ForShot(shot); Atsuko.BloodFlow.Blood.OnShot(shot, null); }
            finally { Atsuko.BloodFlow.Spray.HitBody = null; Atsuko.BloodFlow.Spray.ShotDir = Vector3.zero; Atsuko.BloodFlow.CalMods.Done(); }
        }

        internal static void Clear() { waiting.Clear(); }

        internal static string Summary() => $"gore ops: sent {Sent}, got {Got}, applied {Applied}, missed {Missed}";
    }
}
