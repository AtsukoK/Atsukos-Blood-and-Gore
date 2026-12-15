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

        // 1.2.50 (asked by another mod author): wounds on a corpse another mod laid down (GameWorld.SpawnLootCorpse: its colliders have
        // no Player, so shots never reach Blood & Gore). Call once per bullet: hitPoint near the body, direction = the way the round
        // flew, caliberMm = bullet width (5.45, 7.62, 9, 12.7; buckshot pellets 8.5). Safe to call while the player is far away:
        // the hits are kept and made real the first time the body is within blood distance. Treated as an old death: entry / exit
        // wounds, soaked paint, flesh and a pool, no fresh spray. No gore cuts (those need a real Player). False if nothing was kept
        // (no body collider near hitPoint, Blood & Gore off, or a headless host). Found by name (reflection): a soft dependency works.
        // 1.2.54: the width picks a typical round (WidthPunch): 9 mm = a pistol, 8.6 = .338, 12.7 = heavy (it was "every width is a rifle round").
        public static bool WoundCorpse(EFT.Interactive.Corpse corpse, Vector3 hitPoint, Vector3 direction, float caliberMm)
            => PlantHit(corpse, hitPoint, direction, WidthPunch(caliberMm), null, $"{caliberMm:0.##} mm");

        // 1.2.54: the same with the real round: 'ammo' = an ammo template id (e.g. "5656d7c34bdc2d9d198b4587", 7.62x39 PS) or an EFT
        // calibre name (e.g. "Caliber762x39": its hardest-hitting load). Energy from the round's weight and speed, as real shots;
        // that calibre's own settings apply. False also when the ammo is not found. A shotgun load = one pellet per call.
        public static bool WoundCorpseAmmo(EFT.Interactive.Corpse corpse, Vector3 hitPoint, Vector3 direction, string ammo)
        {
            try
            {
                var a = FindAmmo(ammo);
                if (a == null) { if (corpseLogs++ < 6) Plugin.Log.LogWarning($"[BloodFlow] corpse wound (other mod): ammo '{ammo}' not found"); return false; }
                float v = a.InitialSpeed * 0.9f;   // a little slower than at the muzzle: the range is not known
                float e = 0.5f * a.BulletMassGram * 0.001f * v * v;
                float width = a.BulletDiameterMilimeters > 0.5f ? Mathf.Clamp(a.BulletDiameterMilimeters / 7.62f, 0.6f, 1.6f) : 1f;
                float raw = Shots.Raw(e, width * (0.7f + 0.6f * Mathf.InverseLerp(150f, 900f, v)));
                return PlantHit(corpse, hitPoint, direction, raw, Atsuko.BloodFlow.CalMods.KeyOf(a), $"{a.ShortName ?? a.Name} {e:0} J");
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[BloodFlow] corpse wound (other mod, ammo): " + ex.Message); return false; }
        }

        static EFT.InventoryLogic.AmmoTemplate FindAmmo(string ammo)
        {
            if (string.IsNullOrEmpty(ammo) || !Comfort.Common.Singleton<ItemFactory>.Instantiated) return null;
            if (ammo.Length == 24 && System.Text.RegularExpressions.Regex.IsMatch(ammo, "^[0-9a-fA-F]{24}$")
                && Comfort.Common.Singleton<ItemFactory>.Instance.ItemTemplates.TryGetValue(new MongoID(ammo), out var t) && t is EFT.InventoryLogic.AmmoTemplate at) return at;
            Atsuko.BloodFlow.Dummy.LoadRounds();
            foreach (var r in Atsuko.BloodFlow.Dummy.Rounds)
                if (string.Equals(r.Cal, ammo, StringComparison.OrdinalIgnoreCase) && r.Loads.Count > 0) return r.Loads[Mathf.Clamp(r.Default, 0, r.Loads.Count - 1)];
            return null;
        }

        // 1.2.54: a typical round's punch (1 = a 5.45 rifle round; before Round power and the weakest-round floor) from its width alone.
        // Width cannot tell 9x19 from 9x39, 7.62x25 from 7.62x39, 5.56 from 5.7x28, a 7 mm pellet from 6.8x51 or 12.7x55 from 12.7x108:
        // the commoner one is taken. Values from the game's own ammo (cube root of the energy at 0.9 x muzzle speed, best loads); the game
        // gives the 7.62 rounds 7.62-7.92 mm and 5.56 5.7-6.0. WoundCorpseAmmo is exact. Below 1 the "Weakest round counts as" floor (1) lifts it.
        internal static float WidthPunch(float mm)
        {
            if (mm <= 0.5f) return 1f;
            if (mm < 5.0f) return 0.65f;    // 4.6x30
            if (mm < 5.65f) return 0.95f;   // 5.45 (5.62)
            if (mm < 6.05f) return 1.0f;    // 5.56 (5.7 / 6.0), also 5.7x28
            if (mm < 7.5f) return 1.3f;     // 6.8x51 (7.0); a 7 mm buckshot pellet: pass 8.5
            if (mm < 8.05f) return 1.25f;   // 7.62x39 / x51 / x54R (7.62-7.92)
            if (mm < 8.55f) return 0.5f;    // a buckshot pellet (8.4 / 8.5)
            if (mm < 8.8f) return 1.6f;     // .338 (8.58)
            if (mm < 9.5f) return 0.75f;    // 9x19 / 9x18 / 9x21 / 9x39 (9-9.27)
            if (mm < 11.0f) return 1.2f;    // .366 TKM (9.55)
            if (mm < 12.0f) return 0.7f;    // .45 ACP (11.51)
            if (mm < 14.0f) return 1.2f;    // 12.7x55 / 12g slugs (12.7-13); 12.7x108 / .50 BMG = 2.2: use WoundCorpseAmmo
            if (mm < 20.0f) return 1.15f;   // shotgun slugs (13.5-18.6)
            return 1.6f;                    // 23 mm
        }

        static bool PlantHit(EFT.Interactive.Corpse corpse, Vector3 hitPoint, Vector3 direction, float rawPunch, string cal, string what)
        {
            try
            {
                if (corpse == null || GoreSync.Headless || !Atsuko.BloodFlow.Plugin.Enabled.Value) return false;
                Vector3 dir = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.down;
                var parts = corpse.GetComponentsInChildren<BodyPartCollider>(true);
                if (parts == null || parts.Length == 0) return false;
                // the collider the round went into: a ray along the shot from 0.5 m before the point; else the nearest surface
                // 1.2.53: armour plates are colliders of their own (ArmorPlateCollider): never the wound's place, but a plate the line
                // crosses before the body counts for the armour check below
                BodyPartCollider best = null; Vector3 at = hitPoint, n = -dir; float bestD = float.MaxValue, bestRay = -1f;
                var plates = new System.Collections.Generic.List<(ArmorPlateCollider P, float Dist)>();
                foreach (var bp in parts)
                {
                    var c = bp != null ? (bp.Collider != null ? bp.Collider : bp.GetComponent<Collider>()) : null;
                    if (c == null) continue;
                    if (c.Raycast(new Ray(hitPoint - dir * 0.5f, dir), out var h, 1f))
                    {
                        if (bp is ArmorPlateCollider apc) { plates.Add((apc, h.distance)); continue; }
                        float d = Mathf.Abs(h.distance - 0.5f);
                        if (d < bestD) { bestD = d; best = bp; at = h.point; n = h.normal; bestRay = h.distance; }
                    }
                }
                if (best == null)
                    foreach (var bp in parts)
                    {
                        var c = bp != null ? (bp.Collider != null ? bp.Collider : bp.GetComponent<Collider>()) : null;
                        if (c == null || bp is ArmorPlateCollider || (c is MeshCollider mc && !mc.convex)) continue;
                        Vector3 cp = c.ClosestPoint(hitPoint);
                        float d = (cp - hitPoint).magnitude;
                        if (d < bestD && d < 0.25f) { bestD = d; best = bp; at = cp; n = (cp - c.bounds.center).sqrMagnitude > 1e-6f ? (cp - c.bounds.center).normalized : -dir; }
                    }
                if (best == null) return false;
                var col = best.Collider != null ? best.Collider : best.GetComponent<Collider>();
                var bone = col.transform;

                // the body: the real player's if this corpse still has one, else a body of its own (like a creature, dead from the start)
                Atsuko.BloodFlow.Body b;
                IPlayer owner = best.Player;
                if (owner != null) b = Atsuko.BloodFlow.Bodies.Get(owner);
                else
                {
                    var rs = corpse.GetComponentsInChildren<Renderer>(true);
                    var cs = new System.Collections.Generic.List<Collider>(parts.Length);
                    foreach (var bp in parts) { var c = bp != null ? (bp.Collider != null ? bp.Collider : bp.GetComponent<Collider>()) : null; if (c != null) cs.Add(c); }
                    b = Atsuko.BloodFlow.Bodies.GetForeign(corpse.transform, rs, cs.ToArray());
                    if (b != null && !b.Dead)
                    {
                        // an old death: dead already (no death blast check, no fresh death bleeding), so the pool comes as soon as it is near
                        float now = Time.time;
                        b.ForeignDead = true; b.Dead = true; b.DeadAt = now - 30f; b.KillHit = b.HitSeq;
                        b.ForgetColliders();
                        b.SettlePos = b.Centre(); b.SettleAt = now - 1f;
                    }
                }
                if (b == null) return false;
                if (b.Planted.Count >= 14) b.Planted.RemoveAt(0);

                // 1.2.54: the raw punch is kept; the weakest-round floor and Round power (this calibre's) are applied when it is made real
                float punch = Mathf.Clamp(rawPunch, 0.4f, 2.2f);
                bool neck = best.BodyPartColliderType == EBodyPartColliderType.NeckFront || best.BodyPartColliderType == EBodyPartColliderType.NeckBack;
                string armour = Armoured(corpse, best, plates, bestRay);
                b.Planted.Add(new Atsuko.BloodFlow.PlantedHit
                {
                    Bone = bone, LP = bone.InverseTransformPoint(at), LN = bone.InverseTransformDirection(n), LD = bone.InverseTransformDirection(dir),
                    Punch = punch, Part = best.BodyPartType, Neck = neck, Bare = armour == null, Cal = cal,
                });
                if (corpseLogs++ < 6) Plugin.Detail($"[BloodFlow] corpse wound kept (other mod): {best.BodyPartType} {bone.name}, {what}{(cal != null ? " (" + cal + ")" : "")}, raw punch {punch:0.00}, {(armour != null ? "under " + armour : "bare")}, {(owner != null ? "player body" : "own body")}");
                return true;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] corpse wound (other mod): " + e.Message); return false; }
        }
        static int corpseLogs;

        // 1.2.53: the game's own armour rule for the corpse's worn gear (ArmorComponent.ShotMatches): soft armour / helmets by the hit
        // collider's type, plates when the shot line crosses one of its plate colliders before the body. Destroyed armour does not
        // count. The name of the covering item, or null = bare (gets a flesh wound, as a real shot on skin does).
        static string Armoured(EFT.Interactive.Corpse corpse, BodyPartCollider hit, System.Collections.Generic.List<(ArmorPlateCollider P, float Dist)> plates, float bodyRay)
        {
            try
            {
                var gear = corpse.Item;
                if (gear == null) return null;
                var all = new System.Collections.Generic.List<EFT.InventoryLogic.Item>(64);
                EFT.InventoryLogic.Item.TraverseTree(gear, all, (x, c) => true);   // every worn item, plates inside vests too
                foreach (var it in all)
                {
                    var a = it?.GetItemComponent<EFT.InventoryLogic.ArmorComponent>();
                    if (a == null || a.IsDestroyed) continue;
                    if (a.ShotMatches(hit.BodyPartColliderType, 0)) return a.Item?.ShortName ?? "armour";
                    foreach (var pl in plates)
                        if ((bodyRay < 0f || pl.Dist <= bodyRay + 0.02f) && a.ShotMatches(pl.P.BodyPartColliderType, pl.P.ArmorPlateColliderType))
                            return a.Item?.ShortName ?? "plate";
                }
            }
            catch (Exception e) { if (corpseLogs++ < 6) Plugin.Log.LogWarning("[BloodFlow] corpse armour check: " + e.Message); }
            return null;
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
