using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;
using Systems.Effects;
using Diz.Jobs;
using EFT.AssetsManager;

namespace Atsuko.BloodFlow
{
    // 1.2.0 test range (Range.cs): a body standing at the far end of the room under the hideout that does not die (unless a test or
    // "next hit kills" asks for it), hit by real rounds (the game's ballistics: every Blood & Gore part runs as on a real hit), knife
    // hits, blasts and the player's own shots. The hideout has no bot spawner, so the body is made the way the game makes a raid bot's
    // (LocalPlayer.Create, as LocalGame.CreateBotByProfile) with no AI brain at all: it just stands. Its profile: a scav from the SPT
    // server (session.LoadBots); if that does not come back, a copy of your own profile (new id, no gear: only the clothes).
    // Gone: unregistered, disposed and back to the game's pool (as BaseLocalGame.CleanUp does with bots).
    internal static class Dummy
    {
        internal static Player P;
        internal static bool KillNext;          // the next damage kills (a killing blow test)
        internal static bool Dirty;             // hit since it was put up
        internal static string State = "none";
        static bool spawning;
        static float spawnStarted, killUntil;
        static Profile baseProfile; static bool baseIsMine, serverTried;
        static int made;
        static Vector3 stand; static bool hasStand;

        internal static bool Alive => P != null && P.HealthController != null && P.HealthController.IsAlive;
        internal static bool Can => Range.Active;
        internal static bool Is(Player p) => p != null && P != null && p == P;

        internal static void Tick(Vector3 standAt)
        {
            stand = standAt; hasStand = true;
            if (P != null && P.gameObject == null) { P = null; State = "none"; }
            if (P != null && Alive)
            {
                // keep it standing on its spot, facing the shooter (-z)
                if ((P.Position - stand).sqrMagnitude > 0.35f * 0.35f) try { P.Teleport(stand, false); } catch { }
                try { P.Rotation = new Vector2(180f, 0f); } catch { }
            }
            if (spawning && Time.unscaledTime - spawnStarted > 30f) { spawning = false; State = "putting up the dummy took too long (log)"; }
        }

        internal static void Spawn()
        {
            if (!Can) { State = "the dummy is in the test range (main menu: BLOOD TEST RANGE)"; return; }
            if (spawning || P != null) return;
            Go();
        }

        static async void Go()
        {
            spawning = true; spawnStarted = Time.unscaledTime;
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                if (gw == null || gw.MainPlayer == null) { State = "no game world"; return; }
                if (baseProfile == null && !serverTried)
                {
                    serverTried = true;
                    State = "getting a scav from the server...";
                    baseProfile = await FromServer();
                    baseIsMine = false;
                }
                if (baseProfile == null) { baseProfile = gw.MainPlayer.Profile; baseIsMine = true; }
                State = "putting up the dummy...";
                var prof = baseProfile.Clone();
                prof.Id = MongoID.Generate(true).ToString();
                if (baseIsMine || Plugin.RangeStripDummy.Value) Strip(prof);
                await HideoutPlayer.UpdateHideoutBundles(prof, JobYieldPriority.Low);
                if (!Range.Active) { State = "none"; return; }
                Vector3 at = hasStand ? stand : TestRoom.Stand;
                int id = 900 + (++made);
                var lp = await LocalPlayer.Create(gw, id, at, Quaternion.Euler(0f, 180f, 0f), "Player", "", EPointOfView.ThirdPerson, prof, true,
                    EUpdateQueue.Update, Player.EUpdateMode.Auto, Player.EUpdateMode.Auto, AppEnvironment.Config.CharacterController.BotPlayerMode,
                    () => 1f, () => 1f, new DumbStatisticsManager(), ThirdPersonCustomizationFilter.Default, null, ELocalMode.TRAINING, false, true);
                if (lp == null) { State = "the game made no body (log)"; return; }
                if (!Range.Active) { P = lp; Remove(); return; }
                P = lp; Dirty = false; KillNext = false;
                try { lp.Teleport(at, true); lp.Rotation = new Vector2(180f, 0f); } catch { }
                State = "ready";
                Plugin.Log.LogInfo($"[Blood & Gore] test range dummy up ({(baseIsMine ? "copy of your profile" : "scav from the server")}, {prof.Info?.Nickname})");
            }
            catch (Exception e) { Plugin.Log.LogError("[Blood & Gore] test range dummy: " + e); State = "the dummy could not be put up (log)"; }
            finally { spawning = false; }
        }

        static async System.Threading.Tasks.Task<Profile> FromServer()
        {
            try
            {
                var app = Singleton<ClientApplication<IEftSession>>.Instantiated ? Singleton<ClientApplication<IEftSession>>.Instance : null;
                var s = app?.GetClientBackEndSession();
                if (s == null) return null;
                var t = s.LoadBots(new List<CountTypeBotWave> { new CountTypeBotWave(1, WildSpawnType.assault, BotDifficulty.easy) });
                var done = await System.Threading.Tasks.Task.WhenAny(t, System.Threading.Tasks.Task.Delay(12000));
                if (done != t) { Plugin.Log.LogWarning("[Blood & Gore] test range: the server sent no scav in 12 s, the dummy is a copy of you"); return null; }
                var arr = t.Result;
                if (arr == null || arr.Length == 0 || arr[0] == null) { Plugin.Log.LogWarning("[Blood & Gore] test range: the server sent no scav, the dummy is a copy of you"); return null; }
                return arr[0];
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range: no scav from the server (" + e.GetBaseException().Message + "), the dummy is a copy of you"); return null; }
        }

        // everything worn or carried off (the clothes are not items: they stay)
        static void Strip(Profile prof)
        {
            int n = 0;
            try
            {
                foreach (var slot in prof.Inventory.Equipment.GetAllSlots().ToList())
                {
                    if (slot?.ContainedItem == null) continue;
                    try { if (slot.RemoveItemWithoutRestrictions().Succeeded) n++; } catch { }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range dummy gear: " + e.Message); }
            Plugin.Log.LogInfo($"[Blood & Gore] test range dummy: {n} gear items taken off");
        }

        // the dummy gone: out of the world, disposed, back to the pool; its blood registry entry freed
        internal static void Remove()
        {
            var p = P;
            P = null; KillNext = false; Dirty = false; State = "none";
            if (p == null) return;
            try { Bodies.Forget(p); } catch { }
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            try
            {
                if (gw != null)
                {
                    var c = gw.LootList.OfType<EFT.Interactive.Corpse>().FirstOrDefault(x => x != null && x.gameObject == p.gameObject);
                    if (c != null)
                    {
                        gw.LootList.Remove(c);
                        try { if (c.ItemOwner != null) gw.ItemOwners.Remove(c.ItemOwner); } catch { }
                        try { gw.LootItems.Remove(c.GetNetId()); } catch { }
                    }
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] dummy corpse: " + e.Message); }
            try { if (gw != null && gw.RegisteredPlayers.Contains(p)) gw.UnregisterPlayer(p); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] dummy unregister: " + e.Message); }
            try { p.Dispose(); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] dummy dispose: " + e.Message); }
            try { AssetPoolObject.ReturnToPool(p.gameObject); }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] dummy to pool: " + e.Message); try { p.gameObject.SetActive(false); } catch { } }
        }

        internal static void Reset() { P = null; spawning = false; KillNext = false; Dirty = false; State = "none"; baseProfile = null; serverTried = false; }

        // ---------------- damage: none, unless this test kills ----------------
        internal static void DamagePre(ActiveHealthController __instance, ref float damage)
        {
            if (P == null || __instance == null || __instance.Player != P) return;
            Dirty = true; Range.Hit();
            if (Range.KillArmed) { Range.KillArmed = false; killUntil = Time.time + 0.3f; }
            damage = KillNext || Time.time < killUntil ? damage * 60f + 200f : 0f;
        }

        // ---------------- where to aim ----------------
        internal static Collider Part(EBodyPartColliderType t)
        {
            if (P == null) return null;
            foreach (var bpc in P.GetComponentsInChildren<BodyPartCollider>(false))
                if (bpc != null && bpc.BodyPartColliderType == t) return bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
            return null;
        }
        internal static BodyPartCollider PartCollider(EBodyPartColliderType t)
        {
            if (P == null) return null;
            foreach (var bpc in P.GetComponentsInChildren<BodyPartCollider>(false)) if (bpc != null && bpc.BodyPartColliderType == t) return bpc;
            return null;
        }

        // ---------------- rounds ----------------
        static readonly Dictionary<string, string> ammoFor = new Dictionary<string, string>();
        internal static readonly string[] Calibers = { "Caliber9x19PARA", "Caliber545x39", "Caliber762x39", "Caliber762x54R", "Caliber86x70", "Caliber12g" };
        static string explosiveTpl;

        static string AmmoTpl(string caliber)
        {
            if (ammoFor.TryGetValue(caliber, out var id)) return id;
            id = null;
            try
            {
                var f = Singleton<ItemFactory>.Instance;
                AmmoTemplate pick = null;
                foreach (var kv in f.ItemTemplates)
                {
                    if (!(kv.Value is AmmoTemplate a) || a.Caliber != caliber || a.HasGrenaderComponent) continue;
                    if (caliber == "Caliber12g" && a.ProjectileCount < 2) continue;   // buckshot
                    if (pick == null || a.Damage > pick.Damage) pick = a;
                }
                id = pick?._id.ToString();
                if (pick != null) Plugin.Log.LogInfo($"[Blood & Gore] hit designer round for {caliber}: {pick.Name} (damage {pick.Damage}, pen {pick.PenetrationPower}, {pick.InitialSpeed} m/s)");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] ammo list: " + e.Message); }
            ammoFor[caliber] = id;
            return id;
        }

        static Ammo MakeAmmo(string tpl)
        {
            if (tpl == null) return null;
            try { return Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(true).ToString(), tpl, null) as Ammo; }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] ammo item: " + e.Message); return null; }
        }

        // a real round from 'from' through 'to'; buckshot fires its pellets
        internal static string Shoot(int caliberIx, Vector3 from, Vector3 to)
        {
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null) return "no game world";
            string cal = Calibers[Mathf.Clamp(caliberIx, 0, Calibers.Length - 1)];
            var ammo = MakeAmmo(AmmoTpl(cal));
            if (ammo == null) return "no round found for " + cal;
            string who = gw.MainPlayer != null ? gw.MainPlayer.ProfileId : null;
            Vector3 dir = (to - from).normalized;
            try
            {
                var calc = gw.SharedBallisticsCalculator;
                int pellets = Mathf.Max(1, ammo.ProjectileCount);
                for (int i = 0; i < pellets; i++)
                {
                    Vector3 d = pellets > 1 ? (dir * 100f + UnityEngine.Random.insideUnitSphere * 2.2f).normalized : dir;
                    calc.Shoot(ammo, from, d, who, null, 1f, i * 2);
                }
                return null;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test round: " + e); return "shot failed (log)"; }
        }

        // a knife hit on a part (the blood and gore of a knife hit; no damage)
        internal static string Knife(EBodyPartColliderType t, Vector3 from)
        {
            var bpc = PartCollider(t);
            if (bpc == null) return "no dummy";
            var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
            Vector3 c = col != null ? col.bounds.center : bpc.transform.position;
            Vector3 dir = (c - from).normalized;
            Vector3 hp = col != null ? col.ClosestPoint(c - dir * 0.5f) : c;
            var di = new DamageInfo { DamageType = EDamageType.Melee, HitPoint = hp, HitNormal = -dir, Direction = dir, HittedBallisticCollider = bpc, Damage = 0f };
            try { Hooks.Knife(di); } catch (Exception e) { return "knife: " + e.Message; }
            return null;
        }

        // a real blast (the game's grenade explosion with a grenade launcher round's numbers)
        internal static string Blast(Vector3 at)
        {
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null) return "no game world";
            if (explosiveTpl == null)
            {
                try
                {
                    foreach (var kv in Singleton<ItemFactory>.Instance.ItemTemplates)
                    {
                        if (!(kv.Value is AmmoTemplate a) || a.ExplosionStrength <= 0f) continue;
                        var it = MakeAmmo(a._id.ToString());
                        if (it != null && it.GetItemComponent<ExplosiveAmmoComponent>() != null) { explosiveTpl = a._id.ToString(); Plugin.Log.LogInfo("[Blood & Gore] hit designer blast: " + a.Name); break; }
                    }
                }
                catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] blast round: " + e.Message); }
                if (explosiveTpl == null) { explosiveTpl = ""; }
            }
            if (explosiveTpl.Length == 0) return "no explosive round in the game's items";
            var ammo = MakeAmmo(explosiveTpl);
            var comp = ammo?.GetItemComponent<ExplosiveAmmoComponent>();
            if (comp == null) return "explosive round without its explosive part";
            try
            {
                if (Singleton<Effects>.Instantiated && !string.IsNullOrEmpty(comp.Template.ExplosionType)) Singleton<Effects>.Instance.EmitGrenade(comp.Template.ExplosionType, at, Vector3.up);
                Grenade.Explosion(null, comp, at, gw.MainPlayer != null ? gw.MainPlayer.ProfileId : null, gw.SharedBallisticsCalculator, null, Vector3.up * 0.08f);
                return null;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test blast: " + e); return "blast failed (log)"; }
        }
    }
}
