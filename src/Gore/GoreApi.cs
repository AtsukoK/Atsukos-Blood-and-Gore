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
                if (p.HealthController == null || p.HealthController.IsAlive) return false;
                var bone = Cutter.CutBone(hit);
                if (bone == null || bone.name.Contains("Head")) return false;
                bool ok = Plugin.LimbFling.Value > 0f ? LimbFling.Start(p, hit, at, dir, 2f) : Cutter.Sever(p, hit, at, dir, 2f);
                if (ok) Plugin.Detail($"[Gore] limb off by a mod weapon: {p.Profile?.Nickname} {bone.name}");
                return ok;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] limb cut (weapon): " + e.Message); return false; }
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

        public static bool CutInHalf(Player p, Vector3 at)
        {
            try { return VcLink.HalfNow(p, at); }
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
