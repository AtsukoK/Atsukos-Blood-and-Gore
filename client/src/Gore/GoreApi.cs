using System;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    public static class GoreApi
    {
        public static void Blast(UnityEngine.Vector3 at, float reach)
        {
            try { if (!GoreSync.Headless) Ragdolls.ModBlast(at, reach); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast (weapon): " + e.Message); }
        }

        public static bool CutLimb(Player p, Transform hit, UnityEngine.Vector3 at, UnityEngine.Vector3 dir)
        {
            try
            {
                if (p == null || hit == null || p.IsYourPlayer || GoreSync.Headless || !Plugin.Dismember.Value) return false;
                if (p.HealthController == null || Shots.Living(p)) return false;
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

        public static void SpareLimbs(Player p, float seconds)
        {
            if (p == null) return;
            spared[p] = Time.time + Mathf.Max(0.1f, seconds);
            if (spared.Count > 64) { var gone = new System.Collections.Generic.List<Player>(); foreach (var kv in spared) if (kv.Key == null || kv.Value < Time.time) gone.Add(kv.Key); foreach (var k in gone) spared.Remove(k); }
        }
        static readonly System.Collections.Generic.Dictionary<Player, float> spared = new System.Collections.Generic.Dictionary<Player, float>();
        internal static bool Spared(Player p) => p != null && spared.TryGetValue(p, out var until) && Time.time <= until;

        public static void SpareHead(Player p, float seconds)
        {
            if (p == null) return;
            sparedHead[p] = Time.time + Mathf.Max(0.1f, seconds);
            if (sparedHead.Count > 64) { var gone = new System.Collections.Generic.List<Player>(); foreach (var kv in sparedHead) if (kv.Key == null || kv.Value < Time.time) gone.Add(kv.Key); foreach (var k in gone) sparedHead.Remove(k); }
        }
        static readonly System.Collections.Generic.Dictionary<Player, float> sparedHead = new System.Collections.Generic.Dictionary<Player, float>();
        internal static bool HeadSpared(Player p) => p != null && sparedHead.TryGetValue(p, out var until) && Time.time <= until;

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

        public static int ClearBlood()
        {
            int n = 0;
            try { n += Atsuko.BloodFlow.World.ClearIn(new Bounds(Vector3.zero, Vector3.one * 100000f), worldOnly: true); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] clear blood: world " + e.Message); }
            try { Atsuko.BloodFlow.Spray.Reset(); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] clear blood: spray " + e.Message); }
            try { Atsuko.BloodFlow.Artery.Reset(); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] clear blood: jets " + e.Message); }
            try { Atsuko.BloodFlow.NeckSoak.Clear(); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] clear blood: neck soak " + e.Message); }
            Plugin.Log.LogInfo($"[Gore] cleared {n} blood decals + blood in the air (asked by another mod)");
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

        public static object CreatureBody(Transform root, Renderer[] renderers, Collider[] colliders)
        {
            try { return GoreSync.Headless ? null : Atsuko.BloodFlow.Bodies.GetForeign(root, renderers, colliders); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] creature body: " + e.Message); return null; }
        }

        public static void CreatureHit(object body, Transform anchor, UnityEngine.Vector3 at, UnityEngine.Vector3 normal, UnityEngine.Vector3 dir, float punch, bool head, Transform exitAnchor, UnityEngine.Vector3 exitAt, UnityEngine.Vector3 exitNormal)
        {
            try { if (body is Atsuko.BloodFlow.Body b && !b.Gone) Atsuko.BloodFlow.Blood.OnCreature(b, anchor, at, normal, dir, punch, head, exitAnchor, exitAt, exitNormal); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] creature hit: " + e.Message); }
            finally { Atsuko.BloodFlow.Spray.HitBody = null; Atsuko.BloodFlow.Spray.ShotDir = UnityEngine.Vector3.zero; Atsuko.BloodFlow.CalMods.Done(); }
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

        public static bool WoundCorpse(EFT.Interactive.Corpse corpse, UnityEngine.Vector3 hitPoint, UnityEngine.Vector3 direction, float caliberMm)
            => PlantHit(corpse, hitPoint, direction, WidthPunch(caliberMm), null, $"{caliberMm:0.##} mm");

        public static bool WoundCorpseAmmo(EFT.Interactive.Corpse corpse, UnityEngine.Vector3 hitPoint, UnityEngine.Vector3 direction, string ammo)
        {
            try
            {
                var a = FindAmmo(ammo);
                if (a == null) { if (corpseLogs++ < 6) Plugin.Log.LogWarning($"[BloodFlow] corpse wound (other mod): ammo '{ammo}' not found"); return false; }
                float raw = AmmoPunch(a, out string what);
                return PlantHit(corpse, hitPoint, direction, raw, Atsuko.BloodFlow.CalMods.KeyOf(a), what);
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[BloodFlow] corpse wound (other mod, ammo): " + ex.Message); return false; }
        }

        static float AmmoPunch(EFT.InventoryLogic.AmmoTemplate a, out string what)
        {
            float v = a.InitialSpeed * 0.9f;
            float e = 0.5f * a.BulletMassGram * 0.001f * v * v;
            float width = a.BulletDiameterMilimeters > 0.5f ? Mathf.Clamp(a.BulletDiameterMilimeters / 7.62f, 0.6f, 1.6f) : 1f;
            what = $"{a.ShortName ?? a.Name} {e:0} J";
            return Shots.Raw(e, width * (0.7f + 0.6f * Mathf.InverseLerp(150f, 900f, v)));
        }

        public static int WoundCorpseRandom(EFT.Interactive.Corpse corpse, string style, int seed)
        {
            try
            {
                if (corpse == null || GoreSync.Headless || !Atsuko.BloodFlow.Plugin.Enabled.Value) return 0;
                var rnd = new System.Random(seed != 0 ? seed : Environment.TickCount ^ corpse.GetInstanceID() ^ (int)(Time.realtimeSinceStartup * 1000f));
                float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
                T Pick<T>(params T[] xs) => xs[rnd.Next(xs.Length)];

                string s = string.IsNullOrEmpty(style) ? "any" : style.Trim().ToLowerInvariant();
                if (s == "any")
                {
                    double w = rnd.NextDouble();
                    s = w < 0.32 ? "burst" : w < 0.55 ? "chest" : w < 0.72 ? "head" : w < 0.84 ? "shotgun" : w < 0.94 ? "sniper" : "execution";
                }

                var head = new System.Collections.Generic.List<Collider>(); var torso = new System.Collections.Generic.List<Collider>(); var arms = new System.Collections.Generic.List<Collider>();
                foreach (var bp in corpse.GetComponentsInChildren<BodyPartCollider>(true))
                {
                    if (bp == null || bp.Is<ArmorPlateCollider>()) continue;
                    var c = bp.Collider != null ? bp.Collider : bp.GetComponent<Collider>(); if (c == null) continue;
                    bool neck = bp.BodyPartColliderType == EBodyPartColliderType.NeckFront || bp.BodyPartColliderType == EBodyPartColliderType.NeckBack;
                    if (bp.BodyPartType == EBodyPart.Head && !neck) head.Add(c);
                    else if (bp.BodyPartType == EBodyPart.Chest || bp.BodyPartType == EBodyPart.Stomach) torso.Add(c);
                    else if (bp.BodyPartType == EBodyPart.LeftArm || bp.BodyPartType == EBodyPart.RightArm) arms.Add(c);
                }
                if (torso.Count == 0 && head.Count == 0) return 0;
                if (torso.Count == 0) torso = head; if (head.Count == 0) head = torso; if (arms.Count == 0) arms = torso;

                Vector3 mid = Vector3.zero; foreach (var c in torso) mid += c.bounds.center; mid /= torso.Count;
                Vector3 front = corpse.transform.forward; front.y = 0f; if (front.sqrMagnitude < 0.01f) front = Vector3.forward; front.Normalize();
                float yaw = rnd.NextDouble() < 0.7 ? R(-60f, 60f) : R(60f, 300f);
                float dist = s == "sniper" ? R(60f, 200f) : s == "shotgun" || s == "execution" ? R(1.5f, 6f) : R(8f, 40f);
                Vector3 shooter = mid + Quaternion.AngleAxis(yaw, Vector3.up) * front * dist + Vector3.up * (s == "execution" ? R(1.2f, 1.6f) : R(0.3f, 1.4f));

                string[] cals = s == "sniper" ? new[] { "Caliber86x70", "Caliber762x54R", "Caliber762x51" }
                    : s == "shotgun" ? new[] { "Caliber12g" }
                    : s == "execution" ? new[] { "Caliber9x19PARA", "Caliber9x18PM", "Caliber1143x23ACP", "Caliber762x25TT" }
                    : new[] { "Caliber545x39", "Caliber556x45NATO", "Caliber762x39", "Caliber545x39", "Caliber762x39", "Caliber9x19PARA", "Caliber762x51" };
                string calName = Pick(cals);
                var ammo = FindAmmo(calName);
                float raw = ammo != null ? AmmoPunch(ammo, out string what) : WidthPunch(7.62f);
                string ck = ammo != null ? Atsuko.BloodFlow.CalMods.KeyOf(ammo) : null;
                bool pellets = ammo != null && ammo.ProjectileCount > 1;

                int kept = 0;
                void Shoot(Collider c, float spread)
                {
                    var bb = c.bounds;
                    Vector3 at = bb.center + Vector3.Scale(bb.extents, new Vector3(R(-0.45f, 0.45f), R(-0.45f, 0.45f), R(-0.45f, 0.45f)));
                    Vector3 dir = (at - shooter).normalized;
                    dir = Quaternion.Euler(R(-spread, spread), R(-spread, spread), 0f) * dir;
                    if (PlantHit(corpse, at, dir, raw, ck, $"random {s}, {calName}")) kept++;
                }
                switch (s)
                {
                    case "head": Shoot(Pick(head.ToArray()), 1f); break;
                    case "execution": Shoot(Pick(head.ToArray()), 0.5f); if (rnd.NextDouble() < 0.3) Shoot(Pick(head.ToArray()), 1f); break;
                    case "sniper": Shoot(rnd.NextDouble() < 0.35 ? Pick(head.ToArray()) : Pick(torso.ToArray()), 0.5f); break;
                    case "chest": { int n = rnd.NextDouble() < 0.5 ? 1 : 2; for (int i = 0; i < n; i++) Shoot(Pick(torso.ToArray()), 1.5f); break; }
                    case "shotgun":
                    {
                        var aim = rnd.NextDouble() < 0.3 ? Pick(head.ToArray()) : Pick(torso.ToArray());
                        int n = pellets ? Mathf.Clamp(ammo.ProjectileCount, 2, 9) : 8;
                        if (!pellets) raw = WidthPunch(8.5f);
                        float group = Mathf.Lerp(1.5f, 4f, Mathf.InverseLerp(1.5f, 6f, dist));
                        for (int i = 0; i < n; i++) Shoot(aim, group);
                        break;
                    }
                    default:
                    {
                        int n = rnd.Next(3, 7);
                        for (int i = 0; i < n; i++)
                        {
                            double w = rnd.NextDouble();
                            Shoot(w < 0.75 ? Pick(torso.ToArray()) : w < 0.92 ? Pick(arms.ToArray()) : Pick(head.ToArray()), 2.5f);
                        }
                        break;
                    }
                }
                if (corpseLogs++ < 12) Plugin.Detail($"[BloodFlow] random corpse death (other mod): {s}, {calName}, {kept} hits kept, shooter {dist:0} m at {yaw:0} deg");
                return kept;
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[BloodFlow] random corpse death (other mod): " + ex.Message); return 0; }
        }

        static EFT.InventoryLogic.AmmoTemplate FindAmmo(string ammo)
        {
            if (string.IsNullOrEmpty(ammo) || !Comfort.Common.Singleton<ItemFactory>.Instantiated) return null;
            if (ammo.Length == 24 && System.Text.RegularExpressions.Regex.IsMatch(ammo, "^[0-9a-fA-F]{24}$")
                && Comfort.Common.Singleton<ItemFactory>.Instance.ItemTemplates.TryGetValue(new MongoID(ammo), out var t) && t.As<EFT.InventoryLogic.AmmoTemplate>() is EFT.InventoryLogic.AmmoTemplate at) return at;
            Atsuko.BloodFlow.Dummy.LoadRounds();
            foreach (var r in Atsuko.BloodFlow.Dummy.Rounds)
                if (string.Equals(r.Cal, ammo, StringComparison.OrdinalIgnoreCase) && r.Loads.Count > 0) return r.Loads[Mathf.Clamp(r.Default, 0, r.Loads.Count - 1)];
            return null;
        }

        internal static float WidthPunch(float mm)
        {
            if (mm <= 0.5f) return 1f;
            if (mm < 5.0f) return 0.65f;
            if (mm < 5.65f) return 0.95f;
            if (mm < 6.05f) return 1.0f;
            if (mm < 7.5f) return 1.3f;
            if (mm < 8.05f) return 1.25f;
            if (mm < 8.55f) return 0.5f;
            if (mm < 8.8f) return 1.6f;
            if (mm < 9.5f) return 0.75f;
            if (mm < 11.0f) return 1.2f;
            if (mm < 12.0f) return 0.7f;
            if (mm < 14.0f) return 1.2f;
            if (mm < 20.0f) return 1.15f;
            return 1.6f;
        }

        static bool PlantHit(EFT.Interactive.Corpse corpse, Vector3 hitPoint, Vector3 direction, float rawPunch, string cal, string what)
        {
            try
            {
                if (corpse == null || GoreSync.Headless || !Atsuko.BloodFlow.Plugin.Enabled.Value) return false;
                Vector3 dir = direction.sqrMagnitude > 1e-6f ? direction.normalized : Vector3.down;
                var parts = corpse.GetComponentsInChildren<BodyPartCollider>(true);
                if (parts == null || parts.Length == 0) return false;
                BodyPartCollider best = null; Vector3 at = hitPoint, n = -dir; float bestD = float.MaxValue, bestRay = -1f;
                var plates = new System.Collections.Generic.List<(ArmorPlateCollider P, float Dist)>();
                foreach (var bp in parts)
                {
                    var c = bp != null ? (bp.Collider != null ? bp.Collider : bp.GetComponent<Collider>()) : null;
                    if (c == null) continue;
                    if (c.Raycast(new Ray(hitPoint - dir * 0.5f, dir), out var h, 1f))
                    {
                        if (bp.As<ArmorPlateCollider>() is ArmorPlateCollider apc) { plates.Add((apc, h.distance)); continue; }
                        float d = Mathf.Abs(h.distance - 0.5f);
                        if (d < bestD) { bestD = d; best = bp; at = h.point; n = h.normal; bestRay = h.distance; }
                    }
                }
                if (best == null)
                    foreach (var bp in parts)
                    {
                        var c = bp != null ? (bp.Collider != null ? bp.Collider : bp.GetComponent<Collider>()) : null;
                        if (c == null || bp.Is<ArmorPlateCollider>() || (c.As<MeshCollider>() is MeshCollider mc && !mc.convex)) continue;
                        Vector3 cp = c.ClosestPoint(hitPoint);
                        float d = (cp - hitPoint).magnitude;
                        if (d < bestD && d < 0.25f) { bestD = d; best = bp; at = cp; n = (cp - c.bounds.center).sqrMagnitude > 1e-6f ? (cp - c.bounds.center).normalized : -dir; }
                    }
                if (best == null) return false;
                var col = best.Collider != null ? best.Collider : best.GetComponent<Collider>();
                var bone = col.transform;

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
                        float now = Time.time;
                        b.ForeignDead = true; b.Dead = true; b.DeadAt = now - 30f; b.KillHit = b.HitSeq;
                        b.ForgetColliders();
                        b.SettlePos = b.Centre(); b.SettleAt = now - 1f;
                    }
                }
                if (b == null) return false;
                if (b.Planted.Count >= 14) b.Planted.RemoveAt(0);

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

        static string Armoured(EFT.Interactive.Corpse corpse, BodyPartCollider hit, System.Collections.Generic.List<(ArmorPlateCollider P, float Dist)> plates, float bodyRay)
        {
            try
            {
                var gear = corpse.Item;
                if (gear == null) return null;
                var il = new Il2CppSystem.Collections.Generic.List<EFT.InventoryLogic.Item>(64);
                EFT.InventoryLogic.Item.TraverseTree(gear, il.Cast<Il2CppSystem.Collections.Generic.ICollection<EFT.InventoryLogic.Item>>(), (Il2CppSystem.Func<EFT.InventoryLogic.Item, EFT.InventoryLogic.IContainer, bool>)(System.Func<EFT.InventoryLogic.Item, EFT.InventoryLogic.IContainer, bool>)((x, c) => true));
                var all = new System.Collections.Generic.List<EFT.InventoryLogic.Item>(il.Count); for (int ii = 0; ii < il.Count; ii++) all.Add(il[ii]);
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

        public static void BloodBurst(UnityEngine.Vector3 at, UnityEngine.Vector3 dir, float punch)
        {
            try { if (!GoreSync.Headless) Atsuko.BloodFlow.Blood.WorldBurst(at, dir, punch); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blood burst: " + e.Message); }
        }

        public static void BloodPool(UnityEngine.Vector3 at, UnityEngine.Vector3 normal, float size)
        {
            try { if (!GoreSync.Headless) Atsuko.BloodFlow.Blood.WorldPool(at, normal, size); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blood pool: " + e.Message); }
        }

        public static bool ReplayHalf(Player p, UnityEngine.Vector3 at)
        {
            try { return p != null && GoreOps.Seeded(GoreOps.NewSeed(), () => VcLink.HalfNow(p, at, true)); }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] cut in half (replay): " + e.Message); return false; }
        }
        public static bool IsHalved(Player p) { try { return p != null && Cutter.Get(p).Halved; } catch { return false; } }

        public static bool CutInHalf(Player p, UnityEngine.Vector3 at)
        {
            try
            {
                if (!GoreOps.Cuts || p == null || p.IsYourPlayer) return VcLink.HalfNow(p, at);
                int seed = GoreOps.NewSeed();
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
        static bool halfForce;
        internal static bool HalfNow(Player p, Vector3 at, bool force = false, Vector3? from = null)
        {
            if (p == null || p.IsYourPlayer) return false;
            bool dead = p.HealthController == null || !p.HealthController.IsAlive;
            halfBonus[p] = 2f;
            bool ok; bool was = halfForce; halfForce = force;
            try { ok = Half(p, at, true, dead, from); } finally { halfForce = was; }
            if (!ok) halfBonus.Remove(p);
            Plugin.Detail($"[Gore] cut in half by a weapon on {p.Profile?.Nickname}: {(ok ? "yes" : "no (switched off, too far, or already)")}");
            return ok;
        }
    }
}
