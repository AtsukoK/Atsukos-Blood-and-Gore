using System;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.82: for other mods' weapons (a beam held on the middle of a body, a blade through it): cut a body in half now. The weapons find this by name (reflection), so they still run without Blood & Gore.
    // Same cut as a close blast (VcLink.Half): both halves ragdolls, guts / meat / blood, upper half thrown from 'at'.
    // Obeys the gore switches ("cut in half" and dismemberment on); the chance roll is skipped.
    public static class GoreApi
    {
        // 1.0.84: a mod weapon's explosion at 'at' reaching 'reach' m: dead bodies near it are opened / torn / cut in half and
        // pushed as by a grenade. Kills count as explosion kills when the weapon's hits use an explosion damage type.
        public static void Blast(Vector3 at, float reach)
        {
            try { if (!GoreSync.Headless) Ragdolls.ModBlast(at, reach); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast (weapon): " + e.Message); }
        }

        // 1.0.86: a mod weapon takes off the arm / leg whose collider 'hit' it is on, at 'at' (dead bodies only: a living body
        // keeps its limbs in Gore). Flung back first when "Limb off: flung back first" is on. False if nothing was cut.
        public static bool CutLimb(Player p, Transform hit, Vector3 at, Vector3 dir)
        {
            try
            {
                if (p == null || hit == null || p.IsYourPlayer || GoreSync.Headless || !Plugin.Dismember.Value) return false;
                if (p.HealthController == null || Shots.Living(p)) return false;
                // 1.2.47 Fika: done here, sent to the others (same seed), and this machine owns the body's pose for a while
                if (!GoreOps.Cuts) return CutLimbHere(p, hit, at, dir);
                int seed = GoreOps.NewSeed();
                BodySync.Claim(p, "limb cut");
                bool ok = GoreOps.Seeded(seed, () => CutLimbHere(p, hit, at, dir));
                if (ok) GoreOps.SendLimb(p, hit, at, dir, seed);
                return ok;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] limb cut (weapon): " + e.Message); return false; }
        }

        internal static bool CutLimbHere(Player p, Transform hit, Vector3 at, Vector3 dir)
        {
            if (p == null || hit == null || !Plugin.Dismember.Value) return false;
            var bone = Cutter.CutBone(hit);
            if (bone == null || bone.name.Contains("Head")) return false;
            bool ok = Plugin.LimbFling.Value > 0f ? LimbFling.Start(p, hit, at, dir, 2f) : Cutter.Sever(p, hit, at, dir, 2f);
            if (ok) Plugin.Detail($"[Gore] limb off by a mod weapon: {p.Profile?.Nickname} {bone.name}");
            return ok;
        }

        // 1.0.100: a mod weapon asks that this body's arms and legs are not taken
        // off by its hits for 'seconds' (the big-round, killing-shot and same-spot rules are skipped for them). Blasts are not affected.
        public static void SpareLimbs(Player p, float seconds)
        {
            if (p == null) return;
            spared[p] = Time.time + Mathf.Max(0.1f, seconds);
            if (spared.Count > 64) { var gone = new System.Collections.Generic.List<Player>(); foreach (var kv in spared) if (kv.Key == null || kv.Value < Time.time) gone.Add(kv.Key); foreach (var k in gone) spared.Remove(k); }
        }
        static readonly System.Collections.Generic.Dictionary<Player, float> spared = new System.Collections.Generic.Dictionary<Player, float>();
        internal static bool Spared(Player p) => p != null && spared.TryGetValue(p, out var until) && Time.time <= until;

        // 1.0.100: a mod weapon asks that this body's head is not burst, exploded or
        // chipped by hits for 'seconds' (wound blood stays). Blasts are not affected.
        public static void SpareHead(Player p, float seconds)
        {
            if (p == null) return;
            sparedHead[p] = Time.time + Mathf.Max(0.1f, seconds);
            if (sparedHead.Count > 64) { var gone = new System.Collections.Generic.List<Player>(); foreach (var kv in sparedHead) if (kv.Key == null || kv.Value < Time.time) gone.Add(kv.Key); foreach (var k in gone) sparedHead.Remove(k); }
        }
        static readonly System.Collections.Generic.Dictionary<Player, float> sparedHead = new System.Collections.Generic.Dictionary<Player, float>();
        internal static bool HeadSpared(Player p) => p != null && sparedHead.TryGetValue(p, out var until) && Time.time <= until;

        // 1.0.107 (user: a mod that cleans up all bodies): every loose gore piece (gibs, cut-off limbs, blown heads, joint
        // anchors of halves) is removed and the blood tracking of bodies is reset, so the bodies themselves can then be removed
        // safely (Atsuko's Body Cleanup calls this by name before it removes the corpses). Returns how many pieces went.
        // 1.1.26 hit designer: gore pieces, thrown gibs and cut-off limbs inside the test room only
        internal static int ClearIn(Bounds box)
        {
            int n = 0;
            try { n += Gibs.ClearIn(box); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] room clear: gibs " + e.Message); }
            try { foreach (var lb in LimbBody.All.ToArray()) if (lb != null && box.Contains(lb.transform.position)) { LimbBody.All.Remove(lb); UnityEngine.Object.Destroy(lb.gameObject); n++; } }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] room clear: limbs " + e.Message); }
            try
            {
                for (int s = 0; s < UnityEngine.SceneManagement.SceneManager.sceneCount; s++)
                {
                    var sc = UnityEngine.SceneManagement.SceneManager.GetSceneAt(s);
                    if (!sc.isLoaded) continue;
                    foreach (var go in sc.GetRootGameObjects())
                        if (go != null && go.name.StartsWith("Gore ") && box.Contains(go.transform.position)) { UnityEngine.Object.Destroy(go); n++; }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] room clear: pieces " + e.Message); }
            return n;
        }

        public static int ClearPieces()
        {
            int n = 0;
            try { Atsuko.BloodFlow.CorpseLod.Reset(); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] clear: corpse lod " + e.Message); }
            try { Atsuko.BloodFlow.Bodies.Reset(); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] clear: bodies " + e.Message); }
            try { n += Gibs.ClearAll(); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] clear: gibs " + e.Message); }
            try
            {
                foreach (var lb in LimbBody.All.ToArray()) if (lb != null) { UnityEngine.Object.Destroy(lb.gameObject); n++; }
                LimbBody.All.Clear();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] clear: limbs " + e.Message); }
            try
            {
                for (int s = 0; s < UnityEngine.SceneManagement.SceneManager.sceneCount; s++)
                {
                    var sc = UnityEngine.SceneManagement.SceneManager.GetSceneAt(s);
                    if (!sc.isLoaded) continue;
                    foreach (var go in sc.GetRootGameObjects())
                        if (go != null && go.name.StartsWith("Gore ")) { UnityEngine.Object.Destroy(go); n++; }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] clear: pieces " + e.Message); }
            Plugin.Log.LogInfo($"[Gore] cleared {n} gore pieces (asked by another mod)");
            return n;
        }

        // 1.1.8: creatures that are not players (Atsuko's UT Monsters): they bleed like bare bodies. CreatureBody once per creature
        // (its root, its renderers: painted when their shader is a "_Decal" one; its colliders, for pools and trickles over it);
        // CreatureHit for every hit (anchors = transforms that follow the skin where the round went in / out; exitAnchor null = no
        // exit point on the body); CreatureDied when it dies; CreatureColliders when its colliders change (ragdoll). The body is
        // forgotten when its root is destroyed. Found by name (reflection), so the creature mod runs without Blood & Gore.
        public static object CreatureBody(Transform root, Renderer[] renderers, Collider[] colliders)
        {
            try { return GoreSync.Headless ? null : Atsuko.BloodFlow.Bodies.GetForeign(root, renderers, colliders); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] creature body: " + e.Message); return null; }
        }

        public static void CreatureHit(object body, Transform anchor, Vector3 at, Vector3 normal, Vector3 dir, float punch, bool head, Transform exitAnchor, Vector3 exitAt, Vector3 exitNormal)
        {
            try { if (body is Atsuko.BloodFlow.Body b && !b.Gone) Atsuko.BloodFlow.Blood.OnCreature(b, anchor, at, normal, dir, punch, head, exitAnchor, exitAt, exitNormal); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] creature hit: " + e.Message); }
            finally { Atsuko.BloodFlow.Spray.HitBody = null; Atsuko.BloodFlow.Spray.ShotDir = UnityEngine.Vector3.zero; Atsuko.BloodFlow.CalMods.Done(); }   // 1.1.23, 1.2.5
        }

        public static void CreatureDied(object body)
        {
            try { if (body is Atsuko.BloodFlow.Body b) { b.ForeignDead = true; b.NextCheck = 0f; b.ForgetColliders(); } }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] creature died: " + e.Message); }
        }

        public static void CreatureColliders(object body, Collider[] colliders)
        {
            try { if (body is Atsuko.BloodFlow.Body b) { b.FC = colliders; b.ForgetColliders(); } }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] creature colliders: " + e.Message); }
        }

        // 1.1.8: blood thrown from a point (gibs flying off), and a pool under a point
        public static void BloodBurst(Vector3 at, Vector3 dir, float punch)
        {
            try { if (!GoreSync.Headless) Atsuko.BloodFlow.Blood.WorldBurst(at, dir, punch); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blood burst: " + e.Message); }
        }

        public static void BloodPool(Vector3 at, Vector3 normal, float size)
        {
            try { if (!GoreSync.Headless) Atsuko.BloodFlow.Blood.WorldPool(at, normal, size); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blood pool: " + e.Message); }
        }

        public static bool CutInHalf(Player p, Vector3 at)
        {
            try
            {
                if (!GoreOps.Cuts || p == null || p.IsYourPlayer) return VcLink.HalfNow(p, at);
                int seed = GoreOps.NewSeed();   // 1.2.47 Fika: done here, sent to the others
                BodySync.Claim(p, "cut in half");
                bool ok = GoreOps.Seeded(seed, () => VcLink.HalfNow(p, at));
                if (ok) GoreOps.SendHalf(p, at, seed);
                return ok;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] cut in half (weapon): " + e.Message); return false; }
        }
    }

    internal static partial class VcLink
    {
        internal static bool HalfNow(Player p, Vector3 at)
        {
            if (p == null || p.IsYourPlayer) return false;
            bool dead = p.HealthController == null || !p.HealthController.IsAlive;
            halfBonus[p] = 2f;   // the roll always passes
            bool ok = Half(p, at, true, dead);
            if (!ok) halfBonus.Remove(p);
            Plugin.Detail($"[Gore] cut in half by a weapon on {p.Profile?.Nickname}: {(ok ? "yes" : "no (switched off, too far, or already)")}");
            return ok;
        }
    }
}
