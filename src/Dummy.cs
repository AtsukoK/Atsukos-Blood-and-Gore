using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Systems.Effects;

namespace Atsuko.BloodFlow
{
    // 1.1.26 hit designer: a real bot standing in the test room that does not die (unless a test asks for it), its AI off, hit by
    // real rounds (the game's ballistics: every Blood & Gore part runs as on a real hit), knife hits and blasts. Spawned the way
    // Atsuko's Spawn Scav does (BotSpawner.method_10 with a BotCreationData from the server), only where the bots run (no Fika raid,
    // or the Fika host); as a Fika client there is no dummy (the room then uses its plain stand-in and spray-only test hits).
    // Clean up: a living dummy leaves the map the game's way (BotLeaveData.RemoveFromMap); a dead one is taken out of the loot lists
    // and switched off (as Atsuko's Body Cleanup does: its model never goes back to the game's pool).
    internal static class Dummy
    {
        internal static Player P;
        internal static BotOwner Bot;
        internal static bool KillNext;          // the next damage kills (a killing blow test)
        internal static string State = "none";
        static bool spawning;
        static float spawnStarted, nextReady;
        static BotCreationData ready;
        static bool fetching;
        static Vector3 stand; static bool hasStand;
        static readonly List<GameObject> hidden = new List<GameObject>();
        static FieldInfo creatorF, zonesF, tokenF, inProcF;
        static MethodInfo spawnM;

        internal static bool Alive => P != null && P.HealthController != null && P.HealthController.IsAlive;
        internal static bool Can => Atsuko.Gore.GoreSync.OwnsBots();

        internal static bool Is(Player p) => p != null && P != null && p == P;

        internal static void Tick(Vector3 standAt)
        {
            stand = standAt; hasStand = true;
            if (P == null && !spawning) return;
            if (P != null && Bot != null && Alive)
            {
                try { if (Bot.BotState == EBotState.Active) Bot.Disable(); } catch { }
                // keep it standing on its spot, facing the shooter (-z)
                if ((P.Position - stand).sqrMagnitude > 0.35f * 0.35f) try { P.Teleport(stand, false); } catch { }
                try { P.Rotation = new Vector2(180f, 0f); } catch { }
            }
            if (spawning && Time.time - spawnStarted > 25f) { spawning = false; State = "spawn took too long"; }
        }

        // a bot profile fetched ahead, so a new dummy is there at once
        internal static void Prefetch()
        {
            if (!Can || fetching || ready != null || Time.time < nextReady) return;
            if (!Look(out _, out var sp)) return;
            Fetch(sp);
        }

        static async void Fetch(BotSpawner sp)
        {
            fetching = true;
            try
            {
                var creator = (IBotCreator)creatorF.GetValue(sp);
                var d = await BotCreationData.Create(new GetProfileDataParams(EPlayerSide.Savage, WildSpawnType.assault, BotDifficulty.easy, 0f), creator, 1, sp);
                if (d != null) ready = d;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] dummy profile: " + e.Message); nextReady = Time.time + 10f; }
            finally { fetching = false; }
        }

        internal static void Spawn()
        {
            if (!Can) { State = "no dummy as a Fika client (the host runs the bots)"; return; }
            if (spawning || P != null) return;
            Go();
        }

        static async void Go()
        {
            spawning = true; spawnStarted = Time.time; State = "getting a bot from the server...";
            try
            {
                if (!Look(out var bc, out var sp)) { State = "no bot spawner here"; spawning = false; return; }
                var gw = Singleton<GameWorld>.Instance;
                var me = gw?.MainPlayer;
                Vector3 at = me != null ? me.Position : Vector3.zero;
                if (NavMesh.SamplePosition(at + (me != null ? -me.Transform.forward * 4f : Vector3.zero), out var nh, 8f, NavMesh.AllAreas)) at = nh.position;
                var zones = (BotZone[])zonesF.GetValue(sp);
                BotZone zone = null; float best = float.MaxValue;
                if (zones != null) foreach (var z in zones) { if (z == null) continue; float dd = (z.transform.position - at).sqrMagnitude; if (dd < best) { best = dd; zone = z; } }
                if (zone == null) { State = "no bot zone on this map"; spawning = false; return; }
                var data = ready; ready = null;
                if (data == null) data = await BotCreationData.Create(new GetProfileDataParams(EPlayerSide.Savage, WildSpawnType.assault, BotDifficulty.easy, 0f), (IBotCreator)creatorF.GetValue(sp), 1, sp);
                if (data == null) { State = "no bot profile came back"; spawning = false; return; }
                int core = 0;
                try { var gp = bc.CoversData?.GetClosest(at); if (gp != null) core = gp.CorePointId; } catch { }
                data.AddPosition(at, core);
                if (inProcF != null) inProcF.SetValue(sp, (int)inProcF.GetValue(sp) + 1);
                var src = (CancellationTokenSource)tokenF.GetValue(sp);
                State = "placing the bot...";
                spawnM.Invoke(sp, new object[] { zone, data, new Action<BotOwner>(Got), src.Token });
            }
            catch (Exception e) { Plugin.Log.LogError("[Blood & Gore] dummy spawn: " + e); State = "spawn failed (log)"; spawning = false; }
        }

        static void Got(BotOwner bo)
        {
            spawning = false;
            try
            {
                Bot = bo; P = bo?.GetPlayer;
                if (P == null) { State = "spawned without a body"; return; }
                try { bo.Disable(); } catch { }
                if (hasStand) P.Teleport(stand, false);
                State = "ready";
                Plugin.Log.LogInfo($"[Blood & Gore] hit designer dummy: {P.Profile?.Nickname} placed in the test room");
            }
            catch (Exception e) { Plugin.Log.LogError("[Blood & Gore] dummy placing: " + e); State = "placing failed (log)"; }
        }

        static bool Look(out BotsController bc, out BotSpawner sp)
        {
            bc = null; sp = null;
            var game = Singleton<IBotGame>.Instantiated ? Singleton<IBotGame>.Instance : null;
            if (game == null || game.BotsController == null) return false;
            bc = game.BotsController; sp = bc.BotSpawner;
            if (sp == null) return false;
            if (creatorF == null)
            {
                var t = typeof(BotSpawner);
                creatorF = AccessTools.Field(t, "_botCreator");
                zonesF = AccessTools.Field(t, "_allBotZones");
                tokenF = AccessTools.Field(t, "_cancellationTokenSource");
                inProcF = AccessTools.Field(t, "_inSpawnProcess");
                spawnM = AccessTools.Method(t, "method_10", new[] { typeof(BotZone), typeof(BotCreationData), typeof(Action<BotOwner>), typeof(CancellationToken) });
                if (creatorF == null || zonesF == null || tokenF == null || spawnM == null)
                { Plugin.Log.LogError($"[Blood & Gore] dummy: game spawner changed (creator {creatorF != null}, zones {zonesF != null}, token {tokenF != null}, method_10 {spawnM != null})"); creatorF = null; return false; }
            }
            return true;
        }

        // the dummy gone: a living one leaves the map, a dead one is switched off; its blood registry entry freed
        internal static void Remove()
        {
            var p = P; var bo = Bot;
            P = null; Bot = null; KillNext = false; State = "none";
            if (p == null) return;
            try { Bodies.Forget(p); } catch { }
            try
            {
                if (p.HealthController != null && p.HealthController.IsAlive && bo != null && bo.LeaveData != null) { bo.LeaveData.RemoveFromMap(); return; }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] dummy leave: " + e.Message); }
            try
            {
                var gw = Singleton<GameWorld>.Instance;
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
            try { p.gameObject.SetActive(false); hidden.Add(p.gameObject); } catch { }
        }

        internal static void Reset() { P = null; Bot = null; spawning = false; ready = null; KillNext = false; State = "none"; hidden.Clear(); }

        // ---------------- damage: none, unless this test kills ----------------
        internal static void DamagePre(ActiveHealthController __instance, ref float damage)
        {
            if (P == null || __instance == null || __instance.Player != P) return;
            damage = KillNext ? damage * 60f + 200f : 0f;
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
