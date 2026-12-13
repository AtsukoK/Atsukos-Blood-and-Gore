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
    // 1.2.1: two dummies side by side: 0 = the plain one (left), 1 = the lines one (right: every drop thrown from it leaves a coloured
    // line along its real flight, TestRoom.Flew). The designer's test hits go to the one picked (Target).
    internal static class Dummy
    {
        internal static readonly Player[] Ps = new Player[2];
        internal static readonly bool[] DirtyA = new bool[2];            // hit since it was put up
        internal static readonly string[] States = { "none", "none" };
        static readonly bool[] spawningA = new bool[2];
        static readonly float[] spawnStartedA = new float[2];
        static readonly float[] readyAt = new float[2];
        // 1.2.5: a new body's hit colliders are only in place a moment after it is made (rounds fired at once went through nothing)
        internal static bool Ready => P != null && Time.unscaledTime >= readyAt[Mathf.Clamp(Target, 0, 1)];
        static readonly Rigidbody[][] deadRbs = new Rigidbody[2][];
        static readonly bool[] deadLogged = new bool[2];
        static readonly int[] caught = new int[2];
        // 1.2.11: where the dead dummy's root object was at death; it is held there (something kept moving the root down and every
        // ragdoll part, children of it, was carried through the floor with it: the log showed free fall, never a resting body)
        static readonly Vector3[] deathRoot = new Vector3[2];
        static readonly float[] rootDrift = new float[2], deathAt = new float[2];
        static readonly bool[] driftLogged = new bool[2];
        internal static int Target;                                       // which one the designer's test hits go to
        internal static bool KillNext;                                    // the next damage on the target kills (a killing blow test)
        static float killUntil; static int killSlot = -1;
        static Profile baseProfile; static bool baseIsMine;
        static System.Threading.Tasks.Task<Profile> fetchTask;
        static int made;

        internal static int Count => Plugin.RangeLinesDummy != null && Plugin.RangeLinesDummy.Value ? 2 : 1;
        internal static Player P => Ps[Mathf.Clamp(Target, 0, 1)];
        internal static bool Dirty { get => DirtyA[Target]; set => DirtyA[Target] = value; }
        internal static string State => States[Target];
        internal static bool Alive => AliveAt(Target);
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
                    // keep it standing on its spot, facing the shooter (-z) turned by the setting. 1.2.4: the body itself is turned
                    // too (the game turns the body only when the look is far off it, so new dummies stood any way)
                    if ((p.Position - st).sqrMagnitude > 0.35f * 0.35f) try { p.Teleport(st, false); } catch { }
                    float yaw = 180f + (Plugin.RangeDummyTurn != null ? Plugin.RangeDummyTurn.Value : 0f);
                    var q = Quaternion.Euler(0f, yaw, 0f);
                    try { p.Rotation = new Vector2(yaw, 0f); } catch { }
                    try { p.MovementContext._myTransformRotation = q; } catch { }
                    try { p.Transform.rotation = q; } catch { }
                }
                if (p != null && !AliveAt(i)) Catch(i, p);
                if (spawningA[i] && Time.unscaledTime - spawnStartedA[i] > 30f) { spawningA[i] = false; States[i] = "putting it up took too long (log)"; }
            }
        }

        // 1.2.5: dead bodies fell through the range floor (cause unknown: their layer does hit the floor's). A dead dummy's body is
        // lifted back onto the floor when it sinks under it; what its physics looked like is written to the log once.
        static void Catch(int i, Player p)
        {
            float floorY = TestRoom.O.y;
            var rbs = deadRbs[i];
            if (rbs == null)
            {
                try { rbs = deadRbs[i] = p.GetComponentsInChildren<Rigidbody>(true); } catch { rbs = deadRbs[i] = new Rigidbody[0]; }
            }
            // 1.2.9: no tunnelling: continuous collision checks on the dummy's ragdoll and no part faster than 9 m/s (a killing hit
            // threw parts fast enough to pass the floor between two physics steps)
            foreach (var rb in rbs)
            {
                if (rb == null) continue;
                if (!deadLogged[i]) { try { rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; } catch { } }
                if (!rb.isKinematic && rb.velocity.sqrMagnitude > 81f) rb.velocity = rb.velocity.normalized * 9f;
            }
            try
            {
                var rt = ((Component)p).transform;
                if (!deadLogged[i]) { deathRoot[i] = rt.position; rootDrift[i] = 0f; deathAt[i] = Time.time; driftLogged[i] = false; }
                else
                {
                    var d = rt.position - deathRoot[i];
                    if (d.sqrMagnitude > 1e-6f)
                    {
                        rootDrift[i] += d.magnitude;
                        rt.position = deathRoot[i];
                    }
                    if (!driftLogged[i] && Time.time - deathAt[i] > 2f)
                    {
                        driftLogged[i] = true;
                        string kin = "";
                        foreach (var rb in rbs) if (rb != null && rb.isKinematic) kin += rb.name + " ";
                        Rigidbody low = null;
                        foreach (var rb in rbs) if (rb != null && !rb.isKinematic && (low == null || rb.worldCenterOfMass.y < low.worldCenterOfMass.y)) low = rb;
                        string lowNote = "none";
                        if (low != null)
                        {
                            int own = 0; string kinds = "";
                            foreach (var c in low.GetComponentsInChildren<Collider>(true)) if (c != null && c.attachedRigidbody == low) { own++; kinds += $"{c.GetType().Name}{(c.enabled ? "" : "(off)")}{(c.isTrigger ? "(trigger)" : "")}@{LayerMask.LayerToName(c.gameObject.layer)} "; }
                            try
                            {
                                Collider lc = null; foreach (var c in low.GetComponentsInChildren<Collider>(true)) if (c != null && c.attachedRigidbody == low) { lc = c; break; }
                                var room = TestRoom.Root; Collider fl = null;
                                if (room != null) foreach (var c in room.GetComponentsInChildren<Collider>(false)) if (c != null && c.name == "floor") { fl = c; break; }
                                if (lc != null && fl != null)
                                {
                                    bool pen = Physics.ComputePenetration(lc, lc.transform.position, lc.transform.rotation, fl, fl.transform.position, fl.transform.rotation, out _, out float depth);
                                    kinds += $"| vs floor: overlap {pen} {depth:0.00} m, pair ignored {Physics.GetIgnoreCollision(lc, fl)}, floor enabled {fl.enabled} layer {LayerMask.LayerToName(fl.gameObject.layer)} incl {Names(fl.includeLayers.value)} excl {Names(fl.excludeLayers.value)}, part incl {Names(lc.includeLayers.value)} body incl {Names(low.includeLayers.value)} ";
                                }
                            }
                            catch (Exception e) { kinds += "| floor test failed " + e.Message; }
                            lowNote = $"{low.name} at {low.worldCenterOfMass.y - TestRoom.O.y:0.00} m, speed {low.velocity.magnitude:0.0}, mode {low.collisionDetectionMode}, own colliders {own}: {kinds}";
                        }
                        Plugin.Log.LogInfo($"[Blood & Gore] test range {Name(i)} 2 s after death: root was moved {rootDrift[i]:0.00} m in all (held in place), kinematic parts: {(kin == "" ? "none" : kin)}; lowest part {lowNote}; test cubes (dropped from 1.5 m): {CubeNote()}");
                    }
                }
            }
            catch { }
            if (!deadLogged[i]) DeathPhysics(i, p, rbs);
            if (!deadLogged[i])
            {
                deadLogged[i] = true;
                int kin = 0, cols = 0; var layers = new HashSet<string>();
                foreach (var rb in rbs) { if (rb == null) continue; if (rb.isKinematic) kin++; }
                try { foreach (var c in p.GetComponentsInChildren<Collider>(false)) { if (c == null || !c.enabled || c.isTrigger) continue; cols++; layers.Add(LayerMask.LayerToName(c.gameObject.layer)); } } catch { }
                Plugin.Log.LogInfo($"[Blood & Gore] test range {Name(i)} died: {rbs.Length} rigidbodies ({kin} kinematic), {cols} solid colliders on {string.Join(", ", layers)}; body at y {p.Position.y - floorY:0.00} m over the floor");
            }
            // 1.2.8: only a real fall-through (25 cm under), at most 3 lifts, the body keeps moving (1.2.6 lifted on a few cm of normal
            // contact and stopped it every time: the bodies bounced and froze in the air)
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

        // every dummy that should be there and is not: put up
        internal static void EnsureAll()
        {
            for (int i = 0; i < Count; i++) if (Ps[i] == null && States[i] == "none") SpawnAt(i);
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
            spawningA[i] = true; spawnStartedA[i] = Time.unscaledTime;
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                if (gw == null || gw.MainPlayer == null) { States[i] = "no game world"; return; }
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
                var prof = baseProfile.Clone();
                prof.Id = MongoID.Generate(true).ToString();
                if (baseIsMine || Plugin.RangeStripDummy.Value) Strip(prof);
                await HideoutPlayer.UpdateHideoutBundles(prof, JobYieldPriority.Low);
                if (!Range.Active || i >= Count) { States[i] = "none"; return; }
                Vector3 at = TestRoom.StandOf(i);
                int id = 900 + (++made);
                var lp = await LocalPlayer.Create(gw, id, at, Quaternion.Euler(0f, 180f, 0f), "Player", "", EPointOfView.ThirdPerson, prof, true,
                    EUpdateQueue.Update, Player.EUpdateMode.Auto, Player.EUpdateMode.Auto, AppEnvironment.Config.CharacterController.BotPlayerMode,
                    () => 1f, () => 1f, new DumbStatisticsManager(), ThirdPersonCustomizationFilter.Default, null, ELocalMode.TRAINING, false, true);
                if (lp == null) { States[i] = "the game made no body (log)"; return; }
                Ps[i] = lp; DirtyA[i] = false;
                if (!Range.Active || i >= Count) { RemoveAt(i); return; }
                try { lp.Teleport(at, true); lp.Rotation = new Vector2(180f, 0f); } catch { }
                ShowBody(lp);
                readyAt[i] = Time.unscaledTime + 0.7f; deadRbs[i] = null; deadLogged[i] = false; caught[i] = 0; driftLogged[i] = false;
                States[i] = "ready";
                Plugin.Log.LogInfo($"[Blood & Gore] test range {Name(i)} up ({(baseIsMine ? "copy of your profile" : "scav from the server")}, {prof.Info?.Nickname})");
            }
            catch (Exception e) { Plugin.Log.LogError($"[Blood & Gore] test range {Name(i)}: " + e); States[i] = "could not be put up (log)"; }
            finally { spawningA[i] = false; }
        }

        // 1.2.3: a bot body starts hidden (LocalPlayer.botPlayerCulling, mode Auto, not seen yet) and only the raid's culling system
        // ever marks it seen; the hideout has none, so the dummies stood there invisible. Culling off = always drawn.
        static FieldInfo cullF;
        static void ShowBody(LocalPlayer lp)
        {
            try
            {
                if (cullF == null) cullF = AccessTools.Field(typeof(LocalPlayer), "botPlayerCulling");
                var c = cullF?.GetValue(lp) as BasePlayerCulling;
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
                var t = s.LoadBots(new List<CountTypeBotWave> { new CountTypeBotWave(1, WildSpawnType.assault, BotDifficulty.easy) });
                var done = await System.Threading.Tasks.Task.WhenAny(t, System.Threading.Tasks.Task.Delay(12000));
                if (done != t) { Plugin.Log.LogWarning("[Blood & Gore] test range: the server sent no scav in 12 s, the dummies are copies of you"); return null; }
                var arr = t.Result;
                if (arr == null || arr.Length == 0 || arr[0] == null) { Plugin.Log.LogWarning("[Blood & Gore] test range: the server sent no scav, the dummies are copies of you"); return null; }
                return arr[0];
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range: no scav from the server (" + e.GetBaseException().Message + "), the dummies are copies of you"); return null; }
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

        internal static void Remove() { RemoveAt(0); RemoveAt(1); KillNext = false; }

        // a dummy gone: out of the world, disposed, back to the pool; its blood registry entry freed
        internal static void RemoveAt(int i)
        {
            var p = Ps[i];
            Ps[i] = null; DirtyA[i] = false; States[i] = "none";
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
            // 1.2.8: destroyed, not back to the game's pool (a cut-up / blown-apart body came back out of the pool as the next dummy)
            try { UnityEngine.Object.Destroy(p.gameObject); }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] dummy destroy: " + e.Message); try { p.gameObject.SetActive(false); } catch { } }
        }

        internal static void Reset()
        {
            for (int i = 0; i < 2; i++) { Ps[i] = null; spawningA[i] = false; DirtyA[i] = false; States[i] = "none"; }
            KillNext = false; baseProfile = null; fetchTask = null; Target = 0;
        }

        // 1.2.12: the dead ragdoll falls with no collision at all (1.2.11: root never moved). At death: write down everything that can
        // stop a ragdoll touching the room and undo it: rigidbodies with collisions off, colliders told to ignore the room colliders,
        // the dummy in another physics scene than the room (then the room's floor and walls are copied into the dummy's scene).
        static GameObject sceneFloor;
        // 1.2.14: two plain test cubes dropped at each death (Deadbody / Default layer): do ANY bodies land on this floor?
        static readonly List<Rigidbody> cubes = new List<Rigidbody>();
        static void DropCubes()
        {
            foreach (var c in cubes) if (c != null) UnityEngine.Object.Destroy(c.gameObject);
            cubes.Clear();
            int k = 0;
            foreach (var ln in new[] { "Deadbody", "Default" })
            {
                int l = LayerMask.NameToLayer(ln); if (l < 0) continue;
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = "Blood & Gore test cube " + ln;
                g.transform.localScale = Vector3.one * 0.3f;
                g.transform.position = TestRoom.O + new Vector3(k == 0 ? -2.6f : 2.6f, 1.5f, -2f);
                g.layer = l;
                var rb = g.AddComponent<Rigidbody>(); rb.mass = 5f;
                cubes.Add(rb); k++;
            }
        }
        static string CubeNote()
        {
            string s = "";
            foreach (var c in cubes) if (c != null) s += $"{c.name.Replace("Blood & Gore test cube ", "")} cube at {c.position.y - TestRoom.O.y:0.00} m; ";
            return s == "" ? "no cubes" : s;
        }
        static string Names(int mask) { var s = ""; for (int l = 0; l < 32; l++) if ((mask & (1 << l)) != 0) s += LayerMask.LayerToName(l) + ","; return s; }
        static void DeathPhysics(int i, Player p, Rigidbody[] rbs)
        {
            try
            {
                var room = TestRoom.Root;
                var go = ((Component)p).gameObject;
                int noDetect = 0, ignoredPairs = 0, trig = 0, meshNC = 0;
                foreach (var rb in rbs) if (rb != null && !rb.detectCollisions) { noDetect++; rb.detectCollisions = true; }
                // 1.2.13: Unity 2022 per-body / per-collider layer overrides (can be set in the game's prefabs, not visible in its code)
                int rbEx = 0, colEx = 0; string exNote = "";
                foreach (var rb in rbs)
                {
                    if (rb == null) continue;
                    if (rb.excludeLayers.value != 0) { rbEx++; if (exNote.Length < 200) exNote += $"{rb.name} body excl {Names(rb.excludeLayers.value)}; "; rb.excludeLayers = 0; }
                }
                var mine = p.GetComponentsInChildren<Collider>(false);
                var roomCols = room != null ? room.GetComponentsInChildren<Collider>(false) : new Collider[0];
                foreach (var c in mine)
                {
                    if (c == null || !c.enabled) continue;
                    if (c.isTrigger) { trig++; continue; }
                    if (c.excludeLayers.value != 0) { colEx++; if (exNote.Length < 400) exNote += $"{c.name} collider excl {Names(c.excludeLayers.value)}; "; c.excludeLayers = 0; }
                    if (c is MeshCollider mc && !mc.convex && c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) meshNC++;
                    foreach (var rc in roomCols)
                        if (rc != null && Physics.GetIgnoreCollision(c, rc)) { ignoredPairs++; Physics.IgnoreCollision(c, rc, false); }
                }
                bool samePhys = room == null || go.scene.GetPhysicsScene() == room.scene.GetPhysicsScene();
                int dead = LayerMask.NameToLayer("Deadbody"), hp = LayerMask.NameToLayer("HighPolyCollider");
                string where = $"dummy scene '{go.scene.name}', room scene '{(room != null ? room.scene.name : "-")}', same physics {samePhys}";
                if (!samePhys && room != null && (sceneFloor == null || sceneFloor.scene != go.scene))
                {
                    sceneFloor = new GameObject("Blood & Gore ragdoll floor");
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(sceneFloor, go.scene);
                    foreach (var rc in roomCols)
                    {
                        if (!(rc is BoxCollider) || rc.gameObject.layer != hp) continue;
                        var x = new GameObject(rc.name + " (ragdoll copy)");
                        x.transform.SetParent(sceneFloor.transform, false);
                        x.transform.SetPositionAndRotation(rc.transform.position, rc.transform.rotation);
                        x.transform.localScale = rc.transform.lossyScale;
                        x.AddComponent<BoxCollider>();
                        x.layer = hp;
                    }
                    where += " -> room copied into the dummy's scene";
                }
                int deadMask = 1 << dead;
                foreach (var rc in roomCols) if (rc != null) { rc.includeLayers = rc.includeLayers.value | deadMask; rc.excludeLayers = rc.excludeLayers.value & ~deadMask; }
                Physics.SyncTransforms();
                DropCubes();
                Plugin.Log.LogInfo($"[Blood & Gore] test range {Name(i)} layer overrides: bodies with exclusions {rbEx}, colliders with exclusions {colEx} (all cleared) {exNote}");
                Plugin.Log.LogInfo($"[Blood & Gore] test range {Name(i)} death physics: {where}; rigidbodies with collisions off {noDetect} (turned on); collider pairs told to ignore the room {ignoredPairs} (undone); trigger colliders {trig}; moving non-convex mesh colliders {meshNC}; Deadbody vs HighPolyCollider ignored now {Physics.GetIgnoreLayerCollision(dead, hp)}; physics auto {Physics.autoSimulation}, step {Time.fixedDeltaTime:0.000}");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range death physics: " + e); }
        }

        // ---------------- 1.2.8: a dummy's death must not cut its killing hit short ----------------
        // no kill credit for a dummy (stats, quests, achievements of the shooter)
        internal static bool KilledByPre(Player __instance) => !Is(__instance);
        static int deadErrs;
        // anything in the game's death code that fails on a dummy (no bot brain, the hideout) is written down and swallowed, so the
        // hit goes on to its impact effect and the blood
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

        // ---------------- damage: none, unless this test kills ----------------
        internal static void DamagePre(ActiveHealthController __instance, ref float damage, DamageInfo damageInfo)
        {
            if (__instance == null) return;
            int i = SlotOf(__instance.Player);
            if (i < 0) return;
            // 1.2.5: only a real hit can be the killing blow (a fresh dummy settling took fall damage, and "next hit kills" killed it
            // with no round ever landing)
            const EDamageType hits = EDamageType.Bullet | EDamageType.Melee | EDamageType.Explosion | EDamageType.GrenadeFragment | EDamageType.Sniper
                | EDamageType.Blunt | EDamageType.Landmine | EDamageType.Impact | EDamageType.ThermobaricExplosion | EDamageType.Artillery | EDamageType.Btr;
            if ((damageInfo.DamageType & hits) == 0) { damage = 0f; return; }
            DirtyA[i] = true; Range.Hit();
            if (Mortal(i)) return;   // 1.2.7: this one takes the real damage
            if (Range.KillArmed) { Range.KillArmed = false; killUntil = Time.time + 0.3f; killSlot = i; }
            bool kill = (KillNext && i == Target) || (Time.time < killUntil && i == killSlot);
            damage = kill ? damage * 60f + 200f : 0f;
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

        // ---------------- rounds (1.2.4: every caliber in the game, every load) ----------------
        internal sealed class Round { public string Cal, Name; public List<AmmoTemplate> Loads = new List<AmmoTemplate>(); public int Default; }
        internal static List<Round> Rounds = new List<Round>();
        static string explosiveTpl;
        // the six rounds of 1.1.26 (the events' defaults point at these)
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
                    if (!(kv.Value is AmmoTemplate a) || string.IsNullOrEmpty(a.Caliber) || a.HasGrenaderComponent || a.Damage <= 0f) continue;
                    if (!by.TryGetValue(a.Caliber, out var r)) by[a.Caliber] = r = new Round { Cal = a.Caliber, Name = Pretty(a.Caliber) };
                    r.Loads.Add(a);
                }
                foreach (var r in by.Values)
                {
                    r.Loads.Sort((x, y) => (y.Damage * Mathf.Max(1, y.ProjectileCount)).CompareTo(x.Damage * Mathf.Max(1, x.ProjectileCount)));
                    // the default load: the hardest-hitting one (12 gauge: buckshot, as before)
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
            try { return Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(true).ToString(), tpl, null) as Ammo; }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] ammo item: " + e.Message); return null; }
        }

        // a real round from 'from' through 'to'; buckshot fires its pellets
        internal static string Shoot(int roundIx, int loadIx, Vector3 from, Vector3 to)
        {
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null) return "no game world";
            var tpl = Load(roundIx, loadIx);
            var ammo = tpl != null ? MakeAmmo(tpl._id.ToString()) : null;
            if (ammo == null) return "no round found";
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
