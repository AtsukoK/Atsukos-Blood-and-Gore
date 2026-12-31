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
using Il2CppSystems.Effects;
using Diz.Jobs;
using EFT.AssetsManager;

namespace Atsuko.BloodFlow
{
    internal static partial class Dummy
    {
        internal static readonly Player[] Ps = new Player[2];
        internal static readonly bool[] DirtyA = new bool[2];
        internal static readonly string[] States = { "none", "none" };
        static readonly bool[] spawningA = new bool[2];
        static readonly float[] spawnStartedA = new float[2];
        static readonly float[] readyAt = new float[2];
        static readonly int[] gen = new int[2], tries = new int[2];
        static readonly float[] failAt = new float[2];
        static void Failed(int i, string why)
        {
            States[i] = why; failAt[i] = Time.unscaledTime; tries[i]++;
            Plugin.Log.LogWarning($"[Blood & Gore] test range {Name(i)}: {why} (try {tries[i]}, trying again soon)");
        }
        internal static bool Ready => P != null && Time.unscaledTime >= readyAt[Mathf.Clamp(Target, 0, 1)];
        static readonly Rigidbody[][] deadRbs = new Rigidbody[2][];
        static readonly bool[] deadLogged = new bool[2];
        static readonly int[] caught = new int[2];
        internal static int Target;
        internal static bool KillNext;
        static float killUntil; static int killSlot = -1;
        static Profile baseProfile; static bool baseIsMine;
        static System.Threading.Tasks.Task<Profile> fetchTask;
        static int made;

        internal static int Count => Plugin.RangeLinesDummy != null && Plugin.RangeLinesDummy.Value ? 2 : 1;
        internal static Player P => Ps[Mathf.Clamp(Target, 0, 1)];
        internal static bool Dirty { get => DirtyA[Target]; set => DirtyA[Target] = value; }
        internal static string State => States[Target];
        internal static bool Alive => AliveAt(Target);
        internal static bool ReadyAt(int i) => Time.unscaledTime >= readyAt[i];
        internal static bool AliveAt(int i) => Ps[i] != null && Ps[i].HealthController != null && Ps[i].HealthController.IsAlive;
        internal static bool Can => Range.Active;
        internal static int SlotOf(Player p) { if (p == null) return -1; for (int i = 0; i < 2; i++) if (Ps[i] == p) return i; return -1; }
        internal static bool Is(Player p) => SlotOf(p) >= 0;
        internal static string Name(int i) => i == 0 ? "plain dummy" : "lines dummy";
        internal static bool Mortal(int i) => i == 0 ? Plugin.RangeLeftMortal != null && Plugin.RangeLeftMortal.Value : Plugin.RangeRightMortal != null && Plugin.RangeRightMortal.Value;

        internal static void Tick()
        {
            if (Target >= Count) Target = 0;
            for (int i = 0; i < 2; i++)
            {
                var p = Ps[i];
                if (p != null && p.gameObject == null) { Ps[i] = null; States[i] = "none"; continue; }
                if (i >= Count) { if (p != null) RemoveAt(i); continue; }
                Vector3 st = TestRoom.StandOf(i);
                if (p != null && AliveAt(i))
                {
                    if ((p.Position - st).sqrMagnitude > 0.35f * 0.35f) try { p.Teleport(st, false); } catch { }
                    float yaw = 180f + (Plugin.RangeDummyTurn != null ? Plugin.RangeDummyTurn.Value : 0f);
                    var q = Quaternion.Euler(0f, yaw, 0f);
                    try { p.Rotation = new Vector2(yaw, 0f); } catch { }
                    try { p.MovementContext._myTransformRotation = q; } catch { }
                    try { p.Transform.rotation = q; } catch { }
                }
                if (p != null && !AliveAt(i)) Catch(i, p);
                if (spawningA[i] && Time.unscaledTime - spawnStartedA[i] > 30f) { spawningA[i] = false; gen[i]++; Failed(i, "putting it up took too long"); }
            }
        }

        static void Catch(int i, Player p)
        {
            float floorY = TestRoom.O.y;
            var rbs = deadRbs[i];
            if (rbs == null)
            {
                try { rbs = deadRbs[i] = p.GetComponentsInChildren<Rigidbody>(true); } catch { rbs = deadRbs[i] = new Rigidbody[0]; }
            }
            if (!deadLogged[i])
            {
                deadLogged[i] = true;
                int kin = 0, cols = 0; var layers = new HashSet<string>();
                foreach (var rb in rbs) { if (rb == null) continue; if (rb.isKinematic) kin++; }
                try { foreach (var c in p.GetComponentsInChildren<Collider>(false)) { if (c == null || !c.enabled || c.isTrigger) continue; cols++; layers.Add(LayerMask.LayerToName(c.gameObject.layer)); } } catch { }
                Plugin.Log.LogInfo($"[Blood & Gore] test range {Name(i)} died: {rbs.Length} rigidbodies ({kin} kinematic), {cols} solid colliders on {string.Join(", ", layers)}; body at y {p.Position.y - floorY:0.00} m over the floor");
            }
            if (caught[i] >= 3) return;
            float min = float.MaxValue;
            foreach (var rb in rbs) if (rb != null && !rb.isKinematic) min = Mathf.Min(min, rb.worldCenterOfMass.y);
            if (min == float.MaxValue || min > floorY - 0.25f) return;
            float up = floorY + 0.25f - min;
            foreach (var rb in rbs)
            {
                if (rb == null || rb.isKinematic) continue;
                rb.position += Vector3.up * up;
                var v = rb.velocity; if (v.y < 0f) v.y = 0f; rb.velocity = v;
            }
            caught[i]++;
            Plugin.Log.LogWarning($"[Blood & Gore] test range {Name(i)}: its body fell {-(min - floorY):0.00} m through the floor, lifted back ({caught[i]} of 3)");
        }

        internal static void EnsureAll()
        {
            for (int i = 0; i < Count; i++)
            {
                if (Ps[i] != null || spawningA[i]) continue;
                if (States[i] == "none") { SpawnAt(i); continue; }
                if (failAt[i] > 0f && Time.unscaledTime - failAt[i] > (tries[i] < 4 ? 2f : 10f)) { failAt[i] = 0f; States[i] = "none"; SpawnAt(i); }
            }
        }

        internal static void Spawn() => SpawnAt(Target);

        internal static void SpawnAt(int i)
        {
            if (!Can) { States[i] = "the dummies are in the test range (main menu: BLOOD TEST RANGE)"; return; }
            if (spawningA[i] || Ps[i] != null) return;
            Go(i);
        }

        static async void Go(int i)
        {
            spawningA[i] = true; spawnStartedA[i] = Time.unscaledTime; Range.Did($"{Name(i)} being made");
            int g = ++gen[i];
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                if (gw == null || gw.MainPlayer == null) { Failed(i, "no game world"); return; }
                if (baseProfile == null)
                {
                    States[i] = "getting a scav from the server...";
                    if (fetchTask == null) fetchTask = FromServer();
                    var sp = await fetchTask;
                    if (baseProfile == null)
                    {
                        if (sp != null) { baseProfile = sp; baseIsMine = false; }
                        else { baseProfile = gw.MainPlayer.Profile; baseIsMine = true; }
                    }
                }
                States[i] = "putting it up...";
                var prof = BaseOf(i).Clone();
                prof.Id = MongoID.Generate(true).ToString();
                Dress(i, prof);
                if (baseIsMine || Plugin.RangeStripDummy.Value) Strip(prof);
                await Il2CppAsync.From(HideoutPlayer.UpdateHideoutBundles(prof, JobYieldPriority.Low));
                if (!Range.Active || i >= Count) { States[i] = "none"; return; }
                Vector3 at = TestRoom.StandOf(i);
                int id = 900 + (++made);
                var lp = await Il2CppAsync.From(LocalPlayer.Create(gw, id, at, Quaternion.Euler(0f, 180f, 0f), "Player", "", EPointOfView.ThirdPerson, prof, true,
                    EUpdateQueue.Update, Player.EUpdateMode.Auto, Player.EUpdateMode.Auto, AppEnvironment.Config.CharacterController.BotPlayerMode,
                    (Il2CppSystem.Func<float>)(System.Func<float>)(() => 1f), (Il2CppSystem.Func<float>)(System.Func<float>)(() => 1f), new DumbStatisticsManager(), ThirdPersonCustomizationFilter.Default, null, ELocalMode.TRAINING, false, true));
                if (lp == null) { if (g == gen[i]) Failed(i, "the game made no body"); return; }
                if (g != gen[i] || Ps[i] != null)
                {
                    Plugin.Log.LogInfo($"[Blood & Gore] test range {Name(i)}: a late body thrown away");
                    try { if (gw.RegisteredPlayers.Contains(lp)) gw.UnregisterPlayer(lp); } catch { }
                    try { lp.Dispose(); } catch { }
                    try { UnityEngine.Object.Destroy(lp.gameObject); } catch { }
                    return;
                }
                Ps[i] = lp; DirtyA[i] = false; tries[i] = 0; failAt[i] = 0f;
                if (!Range.Active || i >= Count) { RemoveAt(i); return; }
                try { lp.Teleport(at, true); lp.Rotation = new Vector2(180f, 0f); } catch { }
                ShowBody(lp);
                readyAt[i] = Time.unscaledTime + 0.7f; Range.Did($"{Name(i)} made"); deadRbs[i] = null; deadLogged[i] = false; caught[i] = 0;
                States[i] = "ready";
                Plugin.Log.LogInfo($"[Blood & Gore] test range {Name(i)} up ({(baseIsMine ? "copy of your profile" : "scav from the server")}, {prof.Info?.Nickname})");
            }
            catch (Exception e) { Plugin.Log.LogError($"[Blood & Gore] test range {Name(i)}: " + e); if (g == gen[i]) Failed(i, "could not be put up"); }
            finally { if (g == gen[i]) spawningA[i] = false; }
        }

        static FieldInfo cullF;
        static void ShowBody(LocalPlayer lp)
        {
            try
            {
                var c = lp.botPlayerCulling;
                if (c != null) c.Disable(); else Plugin.Log.LogWarning("[Blood & Gore] test range dummy: no body culling found to switch off");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range dummy culling: " + e.Message); }
            int n = 0;
            try { foreach (var r in lp.GetComponentsInChildren<Renderer>(true)) if (r != null && r.forceRenderingOff) { r.forceRenderingOff = false; n++; } } catch { }
            if (n > 0) Plugin.Log.LogInfo($"[Blood & Gore] test range dummy: {n} hidden body parts switched back on");
        }

        static async System.Threading.Tasks.Task<Profile> FromServer()
        {
            try
            {
                var app = Singleton<ClientApplication<IEftSession>>.Instantiated ? Singleton<ClientApplication<IEftSession>>.Instance : null;
                var s = app?.GetClientBackEndSession();
                if (s == null) return null;
                var waves = new Il2CppSystem.Collections.Generic.List<CountTypeBotWave>(); waves.Add(new CountTypeBotWave(1, WildSpawnType.assault, BotDifficulty.easy));
                var t = Il2CppAsync.From(s.LoadBots(waves));
                var done = await System.Threading.Tasks.Task.WhenAny(t, Il2CppAsync.Seconds(12f));
                if (done != t) { Plugin.Log.LogWarning("[Blood & Gore] test range: the server sent no scav in 12 s, the dummies are copies of you"); return null; }
                var arr = t.Result;
                if (arr == null || arr.Length == 0 || arr[0] == null) { Plugin.Log.LogWarning("[Blood & Gore] test range: the server sent no scav, the dummies are copies of you"); return null; }
                return arr[0];
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range: no scav from the server (" + e.GetBaseException().Message + "), the dummies are copies of you"); return null; }
        }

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

        internal static void Remove() { RemoveAt(0); RemoveAt(1); KillNext = false; }

        internal static void RemoveAt(int i)
        {
            var p = Ps[i];
            Ps[i] = null; DirtyA[i] = false; States[i] = "none";
            Range.Did($"{Name(i)} removed");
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
            try { UnityEngine.Object.Destroy(p.gameObject); }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] dummy destroy: " + e.Message); try { p.gameObject.SetActive(false); } catch { } }
        }

        internal static void Reset()
        {
            for (int i = 0; i < 2; i++) { Ps[i] = null; spawningA[i] = false; DirtyA[i] = false; States[i] = "none"; gen[i]++; tries[i] = 0; failAt[i] = 0f; }
            KillNext = false; baseProfile = null; fetchTask = null; Target = 0; ClothesReset();
        }

        internal static bool KilledByPre(Player __instance) => !Is(__instance);
        static int deadErrs;
        internal static readonly bool Voice = Environment.GetEnvironmentVariable("BG_DUMMYVOICE") == "1";
        internal static bool SpeechPre(Player __instance)
        {
            try
            {
                if (!Is(__instance)) return true; if (!Voice) return false;
                if (__instance._speechSource == null) __instance.CreateSpeechSource();
                return __instance._speechSource != null;
            }
            catch (Exception e) { if (Voice) Plugin.Log.LogWarning("[Voice] " + e.Message); return !Voice; }
        }
        internal static void VoicePost(Player __instance, TaggedClip clip, float time)
        {
            try { if (Is(__instance)) Plugin.Log.LogInfo($"[Voice] {clip.Clip.name} {clip.Length:0.0} s, load type {clip.Clip.loadType}, head {__instance.HealthController.GetBodyPartHealth(EBodyPart.Head).Current:0}, alive {__instance.HealthController.IsAlive}, setting {Atsuko.Gore.Plugin.NoHeadBreath.Value}"); } catch { }
        }
        internal static Exception OnDeadFinalizer(Player __instance, Exception __exception)
        {
            if (__exception == null || !Is(__instance)) return __exception;
            if (deadErrs++ < 5) Plugin.Log.LogWarning("[Blood & Gore] test range dummy death (swallowed, the hit goes on): " + __exception);
            return null;
        }
        static int shotErrs;
        internal static Exception ShotFinalizer(Exception __exception)
        {
            if (__exception != null && Range.Active && shotErrs++ < 5) Plugin.Log.LogWarning("[Blood & Gore] test range: the game's shot handling failed: " + __exception);
            return __exception;
        }

        internal static void DamagePre(ActiveHealthController __instance, ref float damage, DamageInfo damageInfo)
        {
            if (__instance == null) return;
            int i = SlotOf(__instance.Player);
            if (i < 0) return;
            const EDamageType hits = EDamageType.Bullet | EDamageType.Melee | EDamageType.Explosion | EDamageType.GrenadeFragment | EDamageType.Sniper
                | EDamageType.Blunt | EDamageType.Landmine | EDamageType.Impact | EDamageType.ThermobaricExplosion | EDamageType.Artillery | EDamageType.Btr;
            if (plainKill) return;
            if ((damageInfo.DamageType & hits) == 0) { damage = 0f; return; }
            DirtyA[i] = true; Range.Hit();
            if (Designer.RealHits(i)) return;
            if (Range.KillArmed) { Range.KillArmed = false; killUntil = Time.time + 0.3f; killSlot = i; }
            bool kill = (KillNext && i == Target) || (Time.time < killUntil && i == killSlot);
            damage = kill ? damage * 60f + 200f : 0f;
        }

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

        internal sealed class Round { public string Cal, Name; public List<AmmoTemplate> Loads = new List<AmmoTemplate>(); public int Default; }
        internal static List<Round> Rounds = new List<Round>();
        internal static readonly string[] Legacy = { "Caliber9x19PARA", "Caliber545x39", "Caliber762x39", "Caliber762x54R", "Caliber86x70", "Caliber12g" };

        static readonly Dictionary<string, string> names = new Dictionary<string, string>
        {
            { "Caliber86x70", ".338 Lapua (8.6x70)" }, { "Caliber127x99", ".50 BMG (12.7x99)" }, { "Caliber127x33", ".50 AE" },
            { "Caliber1143x23ACP", ".45 ACP" }, { "Caliber9x19PARA", "9x19" }, { "Caliber556x45NATO", "5.56x45" }, { "Caliber762x35", ".300 BLK (7.62x35)" },
            { "Caliber366TKM", ".366 TKM" }, { "Caliber12g", "12 gauge" }, { "Caliber20g", "20 gauge" }, { "Caliber23x75", "23x75 (KS-23)" },
            { "Caliber9x33R", ".357 Magnum" }, { "Caliber127x55", "12.7x55" }, { "Caliber68x51", "6.8x51" }, { "Caliber9x18PM", "9x18 PM" },
            { "Caliber9x18PMM", "9x18 PM" }, { "Caliber762x25TT", "7.62x25 TT" }, { "Caliber9x21", "9x21" }, { "Caliber57x28", "5.7x28" }, { "Caliber46x30", "4.6x30" },
            { "Caliber762x51", "7.62x51" }, { "Caliber762x54R", "7.62x54R" }, { "Caliber762x39", "7.62x39" }, { "Caliber545x39", "5.45x39" }, { "Caliber9x39", "9x39" },
        };
        internal static string Pretty(string cal)
        {
            if (cal == null) return "?";
            if (names.TryGetValue(cal, out var n)) return n;
            var shell = CalMods.ShellOf(cal); if (shell != null) return Pretty(shell) + " slug";
            string c = cal.StartsWith("Caliber") ? cal.Substring(7) : cal;
            var m = System.Text.RegularExpressions.Regex.Match(c, @"^(\d+)x(\d+)(.*)$");
            if (m.Success)
            {
                string a = m.Groups[1].Value;
                if (a.Length >= 2) a = a.Substring(0, a.Length == 4 ? 2 : 1) + "." + a.Substring(a.Length == 4 ? 2 : 1);
                return a + "x" + m.Groups[2].Value + (m.Groups[3].Value.Length > 0 ? " " + m.Groups[3].Value : "");
            }
            return c;
        }

        internal static void LoadRounds()
        {
            if (Rounds.Count > 0) return;
            try
            {
                var by = new Dictionary<string, Round>();
                foreach (var kv in Singleton<ItemFactory>.Instance.ItemTemplates)
                {
                    if (!(kv.Value.As<AmmoTemplate>() is AmmoTemplate a) || string.IsNullOrEmpty(a.Caliber) || a.Damage <= 0f) continue;
                    if (a.ammoType == "grenade" || (a.HasGrenaderComponent && a.ExplosionStrength > 0f)) continue;
                    string ck = CalMods.KeyOf(a);
                    if (!by.TryGetValue(ck, out var r)) by[ck] = r = new Round { Cal = ck, Name = Pretty(ck) };
                    r.Loads.Add(a);
                }
                foreach (var r in by.Values)
                {
                    r.Loads.Sort((x, y) => (y.Damage * Mathf.Max(1, y.ProjectileCount)).CompareTo(x.Damage * Mathf.Max(1, x.ProjectileCount)));
                    r.Default = 0;
                    if (r.Cal == "Caliber12g") { int b = r.Loads.FindIndex(x => x.ProjectileCount >= 2); if (b >= 0) r.Default = b; }
                    else { int b = r.Loads.FindIndex(x => x.ProjectileCount <= 1); if (b >= 0) r.Default = b; }
                }
                Rounds = by.Values.OrderBy(r => r.Loads[r.Default].Damage * Mathf.Max(1, r.Loads[r.Default].ProjectileCount)).ToList();
                Plugin.Log.LogInfo($"[Blood & Gore] test range: {Rounds.Count} calibers, {Rounds.Sum(r => r.Loads.Count)} loads");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] ammo list: " + e.Message); }
        }

        internal static int IndexOf(string cal) { LoadRounds(); return Mathf.Max(0, Rounds.FindIndex(r => r.Cal == cal)); }
        internal static AmmoTemplate Load(int roundIx, int loadIx)
        {
            LoadRounds();
            if (Rounds.Count == 0) return null;
            var r = Rounds[Mathf.Clamp(roundIx, 0, Rounds.Count - 1)];
            if (r.Loads.Count == 0) return null;
            return r.Loads[loadIx < 0 ? r.Default : Mathf.Clamp(loadIx, 0, r.Loads.Count - 1)];
        }

        static Ammo MakeAmmo(string tpl)
        {
            if (tpl == null) return null;
            try { return Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(true).ToString(), tpl, null).As<Ammo>(); }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] ammo item: " + e.Message); return null; }
        }

        internal static string Shoot(int roundIx, int loadIx, Vector3 from, Vector3 to)
        {
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null) return "no game world";
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var tpl = Load(roundIx, loadIx);
            var ammo = tpl != null ? MakeAmmo(tpl._id.ToString()) : null;
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp(); if (KillPhases.On) KillPhases.Add("shot: make the round", (t1 - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            if (ammo == null) return "no round found";
            int who = gw.MainPlayer != null ? gw.MainPlayer.RaidId : 0;
            Vector3 dir = (to - from).normalized;
            try
            {
                var calc = gw.SharedBallisticsCalculator;
                int pellets = Mathf.Max(1, ammo.ProjectileCount);
                for (int i = 0; i < pellets; i++)
                {
                    Vector3 d = pellets > 1 ? (dir * 100f + UnityEngine.Random.insideUnitSphere * 2.2f).normalized : dir;
                    calc.Shoot(ammo, from, d, 0, who, null, 1f, i * 2);
                }
                if (KillPhases.On) KillPhases.Add("shot: fire it", (System.Diagnostics.Stopwatch.GetTimestamp() - t1) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                return null;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test round: " + e); return "shot failed (log)"; }
        }

        static bool plainKill;
        internal static string KillPlain()
        {
            var p = Ps[Target]; if (p == null || p.ActiveHealthController == null) return "no dummy";
            plainKill = true;
            try { p.ActiveHealthController.ApplyDamage(EBodyPart.Head, 1000f, new DamageInfo { DamageType = EDamageType.Fall, Damage = 1000f }); return null; } catch (Exception e) { return e.Message; } finally { plainKill = false; }
        }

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

        internal static string BlastName = "";
        internal static bool BlastFinish(Vector3 from)
        {
            var p = Ps[Target];
            if (p == null || p.ActiveHealthController == null || !p.HealthController.IsAlive) return false;
            var bpc = PartCollider(EBodyPartColliderType.RibcageUp);
            Vector3 c = bpc != null ? bpc.transform.position : p.Position + Vector3.up * 1.3f;
            Vector3 dir = (c - from).normalized;
            var di = new DamageInfo { DamageType = EDamageType.Explosion, HitPoint = c, HitNormal = -dir, Direction = dir, Damage = 1000f };
            if (bpc != null) di.HittedBallisticCollider = bpc;
            bool k = KillNext; KillNext = true;
            try { p.ActiveHealthController.ApplyDamage(EBodyPart.Chest, 1000f, di); }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] blast finish: " + e.Message); }
            finally { KillNext = k; }
            return true;
        }

        internal sealed class Boom { public string Tpl, Name, Effect; public bool Grenade; public float Strength, Min, Max; public int Frags; }
        internal static List<Boom> Booms = new List<Boom>();
        internal static void LoadBooms()
        {
            if (Booms.Count > 0 || !Singleton<ItemFactory>.Instantiated) return;
            try
            {
                foreach (var kv in Singleton<ItemFactory>.Instance.ItemTemplates)
                {
                    if (kv.Value.As<ThrowWeapTemplate>() is ThrowWeapTemplate g && g.Strength > 0f)
                        Booms.Add(new Boom { Tpl = g._id.ToString(), Name = NameOf(g), Effect = g.ExplosionEffectType, Grenade = true, Strength = g.Strength, Min = g.MinExplosionDistance, Max = g.MaxExplosionDistance, Frags = g.FragmentsCount });
                    else if (kv.Value.As<AmmoTemplate>() is AmmoTemplate a && a.ExplosionStrength > 0f)
                        Booms.Add(new Boom { Tpl = a._id.ToString(), Name = NameOf(a), Effect = a.ExplosionType, Grenade = false, Strength = a.ExplosionStrength, Min = a.MinExplosionDistance, Max = a.MaxExplosionDistance, Frags = a.FragmentsCount });
                }
                Booms.Sort((x, y) => (y.Grenade ? 1 : 0).CompareTo(x.Grenade ? 1 : 0) != 0 ? (y.Grenade ? 1 : 0).CompareTo(x.Grenade ? 1 : 0) : y.Strength.CompareTo(x.Strength));
                Plugin.Log.LogInfo($"[Blood & Gore] hit designer explosives: {Booms.Count} ({string.Join(", ", Booms.Select(b => b.Name))})");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] explosives list: " + e.Message); }
        }
        static string NameOf(ItemTemplate t) { string n = null; try { n = t.ShortName; } catch { } return string.IsNullOrEmpty(n) ? t.Name : n; }
        internal static int BoomIx
        {
            get
            {
                LoadBooms();
                string want = Plugin.RangeExplosive != null ? Plugin.RangeExplosive.Value : "";
                int i = Booms.FindIndex(b => b.Tpl == want);
                return i >= 0 ? i : (Booms.Count > 0 ? 0 : -1);
            }
        }
        internal static Boom CurBoom { get { int i = BoomIx; return i >= 0 ? Booms[i] : null; } }

        internal static string Blast(Vector3 at)
        {
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null) return "no game world";
            var b = CurBoom;
            if (b == null) return "no explosives in the game's items";
            BlastName = $"{b.Name} (strength {b.Strength:0}, reach {b.Min:0.#}-{b.Max:0.#} m, {b.Frags} fragments)";
            IExplosiveItem ex = null; Item item = null;
            try
            {
                item = Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(true).ToString(), b.Tpl, null);
                ex = b.Grenade ? item.As<ThrowWeap>()?.TryCast<IExplosiveItem>() : item?.GetItemComponent<ExplosiveAmmoComponent>();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] explosive item: " + e.Message); }
            if (ex == null) return "could not make " + b.Name;
            try
            {
                if (Singleton<Effects>.Instantiated && !string.IsNullOrEmpty(b.Effect)) Singleton<Effects>.Instance.EmitGrenade(b.Effect, at, Vector3.up);
                Grenade.Explosion(null, ex, at, gw.MainPlayer != null ? gw.MainPlayer.RaidId : 0, gw.SharedBallisticsCalculator, item, Vector3.up * 0.08f);
                return null;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test blast: " + e); return "blast failed (log)"; }
        }
    }
}
