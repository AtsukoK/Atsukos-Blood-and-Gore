using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using BepInEx.Configuration;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.1.26 hit designer (user: "a design app that can configure our blood and gore system ... customize pretty much anything that
    // happens on hits", "visually see their changes through live pictures or simulations", "a dummy that doesn't die ... it will clean
    // itself up so you can do it again"). One window (key in F12, default Shift+F7, in a raid):
    //  - left: what happens (body shot, head shot, killing blow, head blowout, limb off, explosion, knife, shot on the dead) + all /
    //    changed settings
    //  - middle: the settings of that event, in the order it happens (every F12 setting has a place: its F12 section is a stage)
    //  - right: the live test room (TestRoom.cs) with the dummy (Dummy.cs): fire the event's test, the same hit again, cameras you can
    //    turn with the mouse, marks coloured by what threw them, flight paths, reach rings, what the hit made and what it cost
    //  - top: profiles (Presets.cs), search, undo
    // Settings stay the F12 ones (ConfigEntry): the F12 menu keeps working and shows the same values.
    internal static class Designer
    {
        internal static bool Open;

        // ---------------- stages and events ----------------
        sealed class Stage { public string Id, Title; public readonly List<ConfigEntryBase> E = new List<ConfigEntryBase>(); }
        enum Test { Shot, Kill, Knife, Blast, Limb, Dead }
        sealed class Ev { public string Id, Name, Sub; public string[] St; public Test T; public int Part, Round; }

        static readonly string[] floorKeys = { "Floor blood from hits (amount)", "Directional splats on the floor", "Directional floor splats only from the killing blow",
            "Big splat under every hit", "Big floor splat size", "Big floor splats behind hits in the open", "Varied turn and size for floor splats", "Floor impact pictures",
            "Heavy drops land as small pools" };
        static readonly (int sec, string id, string title)[] stageDefs =
        {
            (2, "entry", "Entry wound and bleeding"), (4, "spray", "Spray, drops and mist"), (5, "behind", "Splatter behind the hit"), (-1, "floor", "Floor"),
            (3, "art", "Arteries and gushes"), (6, "look", "Splat pictures"), (7, "headblood", "Head blowout blood"), (8, "open", "Open area kills"),
            (9, "xblood", "Explosion blood"), (10, "pools", "Pools, runs and drips"), (12, "goregen", "Gore: general"), (13, "chest", "Gore: chest and belly"),
            (14, "head", "Gore: head"), (15, "limbs", "Gore: limbs"), (16, "xgore", "Gore: explosions"), (17, "pieces", "Gore: pieces"), (18, "rag", "Ragdolls"),
            (1, "general", "General"), (11, "game", "Game and HollywoodFX blood"), (19, "perf", "Performance"), (21, "special", "Special requests"),
            (22, "designer", "Hit designer"), (20, "tests", "Tests and debug")
        };
        // colliders the tests aim at
        static readonly string[] partNames = { "Head", "Neck", "Chest", "Belly", "Arm", "Leg", "Picked" };
        // 1.3.0.12 (user: point a shot at the body by hand, as a second option next to the set spots): "Picked" = a spot clicked on the
        // dummy in the picture; kept on that body part (its collider's space) and the shot's direction in the dummy's own space, so it
        // stays when the dummy turns or a fresh one is put up
        const int Picked = 6;
        static bool picking, hasPick; static EBodyPartColliderType pickPart; static Vector3 pickLocal, pickDirLocal; static string pickName = "";
        static EBodyPartColliderType CurPart => partIx == Picked ? (hasPick ? pickPart : EBodyPartColliderType.RibcageUp) : parts[Mathf.Clamp(partIx, 0, parts.Length - 1)];
        static bool UsePick => partIx == Picked && hasPick;
        static bool PickAim(out Vector3 aim, out Vector3 from)
        {
            aim = from = Vector3.zero;
            var c = Dummy.Part(pickPart);
            if (!UsePick || c == null || Dummy.P == null) return false;
            aim = c.transform.TransformPoint(pickLocal);
            Vector3 dir = ((Component)Dummy.P).transform.TransformDirection(pickDirLocal).normalized;
            float dist = Plugin.ShotDist != null ? Plugin.ShotDist.Value : 2.6f;
            from = aim - dir * dist;
            if (TestRoom.RoomMask != 0 && Physics.Raycast(aim, -dir, out var h, dist, TestRoom.RoomMask, QueryTriggerInteraction.Ignore)) from = h.point + dir * 0.12f;
            return true;
        }
        static bool IsLimb(EBodyPartColliderType t)
        {
            string n = t.ToString();
            return n.Contains("Arm") || n.Contains("Thigh") || n.Contains("Calf") || n.Contains("Forearm");
        }
        // a click in the picture: the ray from the picture's camera through that point, onto the dummy the tests go to
        static void TryPick(Rect drawn, Vector2 mouse)
        {
            picking = false;
            var cam = TestRoom.Cam;
            if (cam == null || Dummy.P == null) { info = "Pick: no dummy or picture"; return; }
            float u = (mouse.x - drawn.x) / drawn.width, v = 1f - (mouse.y - drawn.y) / drawn.height;
            if (u < 0f || u > 1f || v < 0f || v > 1f) { info = "Pick: click on the picture"; return; }
            var ray = cam.ViewportPointToRay(new Vector3(u, v, 0f));
            BodyPartCollider best = null; RaycastHit bh = default; float bd = float.MaxValue;
            foreach (var h in Physics.RaycastAll(ray, 30f, ~0, QueryTriggerInteraction.Collide))
            {
                var bpc = h.collider != null ? h.collider.GetComponent<BodyPartCollider>() ?? h.collider.GetComponentInParent<BodyPartCollider>() : null;
                if (bpc == null || h.distance >= bd) continue;
                var pl = bpc.GetComponentInParent<EFT.Player>();
                if (pl == null || !ReferenceEquals(pl, Dummy.P)) continue;
                best = bpc; bh = h; bd = h.distance;
            }
            if (best == null) { info = "Pick: that is not on the dummy (aim at the body in the picture)"; return; }
            var col = Dummy.Part(best.BodyPartColliderType);
            var t = col != null ? col.transform : best.transform;
            pickPart = best.BodyPartColliderType; pickLocal = t.InverseTransformPoint(bh.point);
            pickDirLocal = ((Component)Dummy.P).transform.InverseTransformDirection(ray.direction);
            pickName = pickPart.ToString(); hasPick = true; partIx = Picked;
            info = $"Picked a spot on the {pickName}: the shot comes from the way the picture looks at it (turn the picture and pick again for another angle)";
        }
        static readonly EBodyPartColliderType[] parts = { EBodyPartColliderType.HeadCommon, EBodyPartColliderType.NeckFront, EBodyPartColliderType.RibcageUp,
            EBodyPartColliderType.RibcageLow, EBodyPartColliderType.RightUpperArm, EBodyPartColliderType.RightThigh };
        // 1.2.4: every caliber in the game (Dummy.Rounds); the load per caliber (-1 = its default)
        static readonly Dictionary<string, int> loadFor = new Dictionary<string, int>();
        static bool roundsMapped, showRounds;
        static Vector2 roundScroll, rightScroll;   // 1.2.30 rightScroll: everything under the picture scrolls (the fire buttons were cut off)
        static void MapRounds(Ev ev) { if (!roundsMapped) { Dummy.LoadRounds(); if (Dummy.Rounds.Count > 0) { roundsMapped = true; PickRound(Dummy.IndexOf(Dummy.Legacy[Mathf.Clamp(ev.Round, 0, Dummy.Legacy.Length - 1)])); } } }
        // 1.2.30: left click in the range with no weapon out = Fire test (cleans up first, like the button)
        internal static void ClickFire()
        {
            try
            {
                var ev = events[Mathf.Clamp(evIx, 0, events.Length - 1)];
                if (ev.T != Test.Blast && ev.T != Test.Knife) MapRounds(ev);
                Press(false);
                Range.Tell("Test fired: " + ev.Name + (info.Length > 0 ? "  (" + info + ")" : ""));
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] click fire: " + e.Message); }
        }
        static int LoadIx { get { var r = CurRound; return r != null && loadFor.TryGetValue(r.Cal, out var l) ? l : -1; } }
        static Dummy.Round CurRound => Dummy.Rounds.Count > 0 ? Dummy.Rounds[Mathf.Clamp(roundIx, 0, Dummy.Rounds.Count - 1)] : null;
        static string RoundLabel()
        {
            var r = CurRound; var a = Dummy.Load(roundIx, LoadIx);
            if (r == null || a == null) return "?";
            return $"{r.Name}  {a.ShortName ?? a.Name}";
        }
        static void PickRound(int i)
        {
            Dummy.LoadRounds();
            if (Dummy.Rounds.Count == 0) return;
            roundIx = (i % Dummy.Rounds.Count + Dummy.Rounds.Count) % Dummy.Rounds.Count;
            if (calMode && CurRound != null && calSel != CurRound.Cal) { calSel = CurRound.Cal; texts.Clear(); }   // 1.2.20: PER CALIBRE edits the test round's calibre
        }
        static void PickLoad(int by)
        {
            var r = CurRound; if (r == null || r.Loads.Count == 0) return;
            int cur = LoadIx < 0 ? r.Default : LoadIx;
            loadFor[r.Cal] = ((cur + by) % r.Loads.Count + r.Loads.Count) % r.Loads.Count;
        }

        // a test round at a part: from where the shot angle settings say, through the part
        static string ShootAt(EBodyPartColliderType t)
        {
            var c = Dummy.Part(t);
            Vector3 aim = c != null ? c.bounds.center : TestRoom.Stand + Vector3.up * 1.2f;
            Vector3 from = TestRoom.MuzzleFor(aim);
            if (UsePick && t == pickPart && PickAim(out var pa, out var pf)) { aim = pa; from = pf; }   // 1.3.0.12
            TestRoom.ShotA = from; TestRoom.ShotB = aim; TestRoom.HasShot = true;
            return Dummy.Shoot(roundIx, LoadIx, from, aim);
        }
        static readonly Ev[] events =
        {
            new Ev { Id = "body", Name = "Body shot", Sub = "a round into a living body", St = new[] { "entry", "spray", "behind", "floor", "art", "look", "goregen", "chest" }, T = Test.Shot, Part = 2, Round = 1 },
            new Ev { Id = "head", Name = "Head shot", Sub = "not a blowout", St = new[] { "entry", "spray", "behind", "floor", "head", "look" }, T = Test.Shot, Part = 0, Round = 1 },
            new Ev { Id = "kill", Name = "Killing blow", Sub = "the shot that kills", St = new[] { "entry", "spray", "behind", "floor", "open", "pools", "limbs", "rag" }, T = Test.Kill, Part = 2, Round = 2 },
            new Ev { Id = "blow", Name = "Head blowout", Sub = "half head or whole head", St = new[] { "head", "headblood", "floor", "pieces", "rag" }, T = Test.Kill, Part = 0, Round = 4 },
            new Ev { Id = "limb", Name = "Limb off", Sub = "an arm or leg comes away", St = new[] { "limbs", "art", "pieces", "floor" }, T = Test.Limb, Part = 5, Round = 3 },
            new Ev { Id = "blast", Name = "Explosion", Sub = "a blast next to the body", St = new[] { "xgore", "xblood", "pools", "pieces", "rag" }, T = Test.Blast, Part = 2, Round = 1 },
            new Ev { Id = "knife", Name = "Knife", Sub = "stab and slash", St = new[] { "entry", "art", "pools" }, T = Test.Knife, Part = 2, Round = 1 },
            new Ev { Id = "pools", Name = "Walls, pools and ceiling", Sub = "runs, pool streaks, ceiling drips", St = new[] { "pools", "behind", "floor" }, T = Test.Kill, Part = 2, Round = 2 },
            new Ev { Id = "dead", Name = "Shot on the dead", Sub = "hits on a body already down", St = new[] { "entry", "pools", "goregen", "chest", "limbs" }, T = Test.Dead, Part = 2, Round = 1 },
        };
        static readonly Dictionary<string, Stage> stages = new Dictionary<string, Stage>();
        static readonly List<ConfigEntryBase> allEntries = new List<ConfigEntryBase>();
        static readonly Dictionary<string, ConfigEntryBase> byKey = new Dictionary<string, ConfigEntryBase>();
        static bool mapped;
        // 1.2.20: the stages a calibre can have its own values in (the rest: one value for every round)
        static readonly Dictionary<ConfigEntryBase, string> stageOf = new Dictionary<ConfigEntryBase, string>();
        static readonly HashSet<string> calStages = new HashSet<string> { "entry", "spray", "behind", "floor", "art", "look", "headblood", "open", "pools", "goregen", "chest", "head", "limbs", "pieces", "rag" };
        static bool CalOk(ConfigEntryBase e) => stageOf.TryGetValue(e, out var id) && calStages.Contains(id);
        // what a row shows and changes: the master value, or (PER CALIBRE) the calibre's own value / the master it follows
        static object Cur(ConfigEntryBase e) => calMode ? CalOwn.Value(calSel, e) : e.BoxedValue;
        static void Put(ConfigEntryBase e, object v)
        {
            if (!calMode) { Set(e, v); return; }
            if (!CalOk(e)) { info = "That one is the same for every calibre: change it under MASTER SETTINGS."; return; }
            CalOwn.Set(calSel, e, v);
        }
        static bool Marked(ConfigEntryBase e) => calMode ? CalOwn.Has(calSel, e) : Changed(e);

        static void Map()
        {
            if (mapped || Plugin.Cfg == null) return;
            mapped = true;
            foreach (var d in stageDefs) stages[d.id] = new Stage { Id = d.id, Title = d.title };
            var bySec = stageDefs.Where(d => d.sec > 0).ToDictionary(d => d.sec, d => d.id);
            foreach (var kv in Plugin.Cfg.OrderBy(k => k.Key.Section).ThenBy(k => k.Key.Key))
            {
                var e = kv.Value; if (e == null || kv.Key.Section == QuickF12.Section) continue;   // 1.2.79: F12 copies
                if (e == Plugin.FlightPathsCfg || e == Plugin.CalibreCfg || e == Plugin.CalibreOwnCfg) continue;
                if (e == Plugin.DecalPicks || e == Plugin.ImpactUses) { stageOf[e] = "look"; continue; }   // 1.2.22: + impact builder places
                if (e == Plugin.ImpactLib) continue;   // 1.2.22: the impact builder page   // 1.2.21: its own page (sheets), per calibre like the look stage   // 1.2.18: edited on the PER CALIBRE page   // 1.2.5: edited on its own page
                string sec = kv.Key.Section; int dot = sec.IndexOf('.');
                if (dot <= 0 || !int.TryParse(sec.Substring(0, dot), out int n) || n == 0) continue;
                allEntries.Add(e); byKey[kv.Key.Key] = e;
                string id = floorKeys.Contains(kv.Key.Key) ? "floor" : bySec.TryGetValue(n, out var s) ? s : "general";
                stages[id].E.Add(e); stageOf[e] = id;
            }
            // the floor stage in the order of floorKeys
            var fl = stages["floor"].E; fl.Sort((a, b) => Array.IndexOf(floorKeys, a.Definition.Key).CompareTo(Array.IndexOf(floorKeys, b.Definition.Key)));
            Plugin.Log.LogInfo($"[Blood & Gore] hit designer: {allEntries.Count} settings in {stages.Count} stages");
        }

        // ---------------- state ----------------
        static int evIx, partIx = 2, roundIx = 1, view;
        static bool showAll, showChanged, showHelp = true, freshDummy = true, blastKills = true;
        static string search = "", saveName = "", info = "";
        static readonly HashSet<string> openStages = new HashSet<string> { "floor", "head" };
        static Vector2 midScroll, leftScroll;
        static Rect win;
        static bool winSet;
        static int seed = 1;
        static float timeScale = 1f;
        static readonly float[] speeds = { 1f, 0.5f, 0.25f, 0.1f, 0f };
        static readonly string[] speedNames = { "Normal", "1/2", "1/4", "1/10", "Pause" };

        // ---------------- tick ----------------
        internal static void Tick()
        {
            SaveSoon(false);
            var key = Plugin.HitDesignerKey;
            if (key != null && key.Value.MainKey != KeyCode.None && key.Value.IsDown())
            {
                KeyGate.Hook();
                if (Open || !KeyGate.Swallow("hit designer")) Show(!Open);
            }
            // 1.3.0.8 (user: a quick way to open / close the editor): right click in the test range with no weapon in hand
            else if (Range.Active && Plugin.RangeRightClick != null && Plugin.RangeRightClick.Value && Input.GetMouseButtonDown(1) && !Range.WeaponOut
                && !FlightPaths.Drawing && (Open || (Cursor.lockState == CursorLockMode.Locked && !KeyGate.Blocked))) Show(!Open);
            if (!Open) { if (Range.Active && (wantFire || queue.Count > 0)) RunQueue(); return; }   // 1.2.30: click-fire runs with the window shut
            if (!World.Ready) { Show(false); return; }
            Map();
            // 1.2.0: the room, the dummy and the picture live in the test range (Range.cs ticks them); elsewhere: settings only
            bool live = Range.Active && TestRoom.Built;
            if (TestRoom.Live != live) TestRoom.SetLive(live);
            RunQueue();
            Rings();
        }

        static void Show(bool on)
        {
            if (on)
            {
                Open = true; TestRoom.SetLive(Range.Active && TestRoom.Built);
                Plugin.Log.LogInfo("[Blood & Gore] hit designer open");
            }
            else
            {
                Open = false; TestRoom.SetLive(false); SaveSoon(true);
                SetSpeed(1f);
            }
        }

        internal static void Reset()
        {
            Open = false; queue.Clear(); wantFire = false;
            if (timeScale != 1f) { Time.timeScale = 1f; timeScale = 1f; }
            Dummy.Reset(); TestRoom.Reset();
        }

        static void SetSpeed(float s)
        {
            if (s != 1f && Atsuko.Gore.GoreSync.Fika && !Range.InHideout) { info = "Slow motion is for raids without Fika (it would put you out of step with the others)"; s = 1f; }
            timeScale = s; Time.timeScale = s;
        }

        // ---------------- the test runner ----------------
        static readonly List<(float at, Action a)> queue = new List<(float, Action)>();
        static bool wantFire, wantSame;
        static float waitUntil;
        static void After(float s, Action a) => queue.Add((Time.unscaledTime + s, a));
        static void RunQueue()
        {
            if (wantFire && (Dummy.Ready || !Dummy.Can || Time.unscaledTime > waitUntil))
            {
                wantFire = false; Fire(wantSame, false);
            }
            for (int i = 0; i < queue.Count; i++)
                if (Time.unscaledTime >= queue[i].at) { var a = queue[i].a; queue.RemoveAt(i--); try { a(); } catch (Exception e) { info = "test step: " + e.Message; } }
        }

        static void Press(bool same)
        {
            if (!same) seed++;
            if (!Range.Active) { info = "Test hits are in the test range"; return; }
            queue.Clear(); Dummy.KillNext = false;
            TestRoom.ClearBlood();
            if (!Dummy.Ready || (freshDummy && Dummy.Dirty))
            {
                if (Dummy.P != null && freshDummy && Dummy.Dirty) Dummy.RemoveAt(Dummy.Target);   // the range puts it up again (Dummy.EnsureAll)
                wantFire = true; wantSame = same; waitUntil = Time.unscaledTime + 20f;
                info = "Getting a fresh dummy...";
                return;
            }
            Fire(same, true);
        }

        static void Fire(bool same, bool now)
        {
            var ev = events[Mathf.Clamp(evIx, 0, events.Length - 1)];
            UnityEngine.Random.InitState(seed);
            TestRoom.Clear(); TestRoom.StartHit();
            var part = CurPart;
            string err = null;
            if (Dummy.P == null)
            {
                if (ev.T == Test.Shot || ev.T == Test.Kill || ev.T == Test.Dead) { SprayOnly(); info = $"{ev.Name}: no dummy here ({Dummy.State}) - spray only"; }
                else info = $"{ev.Name} needs the dummy ({Dummy.State})";
                return;
            }
            Dummy.Dirty = true;
            switch (ev.T)
            {
                case Test.Shot:
                    err = ShootAt(part); break;
                case Test.Kill:
                    Dummy.KillNext = true; err = ShootAt(part); After(0.8f, () => Dummy.KillNext = false); break;
                case Test.Knife:
                    err = Dummy.Knife(part, TestRoom.Stand + new Vector3(0.1f, 1.2f, -0.7f)); break;
                case Test.Blast:
                    {
                        Dummy.KillNext = blastKills;
                        Vector3 at = TestRoom.Stand + new Vector3(0.5f, 0.15f, -0.6f);   // 1.2.38: 0.8 m from the dummy (was 1.15 m)
                        err = Dummy.Blast(at);
                        After(0.5f, () =>
                        {
                            bool fin = blastKills && Dummy.BlastFinish(at);
                            info = $"Blast: {Dummy.BlastName}" + (blastKills ? (fin ? " - its own damage did not kill, finished off" : " - killed by the blast") : "");
                        });
                        After(0.8f, () => Dummy.KillNext = false);
                        break;
                    }
                case Test.Limb:
                    {
                        int n = 3;
                        if (byKey.TryGetValue("Limb comes off after (hits on it)", out var lh) && lh.BoxedValue is int li) n = li + 1;
                        else if (lh != null && lh.BoxedValue is float lf) n = Mathf.RoundToInt(lf) + 1;
                        n = Mathf.Clamp(n, 1, 10);
                        var lp = (UsePick && IsLimb(part)) || part == EBodyPartColliderType.RightUpperArm || part == EBodyPartColliderType.RightThigh ? part : EBodyPartColliderType.RightThigh;
                        for (int i = 0; i < n; i++) { int k = i; After(0.22f * k, () => { var e2 = ShootAt(lp); if (e2 != null) info = e2; }); }
                        break;
                    }
                case Test.Dead:
                    if (Dummy.Alive)
                    {
                        Dummy.KillNext = true; err = ShootAt(EBodyPartColliderType.RibcageUp);
                        After(0.6f, () => Dummy.KillNext = false);
                        After(2.2f, () => { TestRoom.StartHit(); var e2 = ShootAt(part); if (e2 != null) info = e2; });
                    }
                    else err = ShootAt(part);
                    break;
            }
            info = err ?? $"{ev.Name}: {RoundLabel()} at the {(UsePick ? "picked spot (" + pickName + ")" : partNames[Mathf.Clamp(partIx, 0, Picked)].ToLower())}, hit {seed}{(same ? " (same again)" : "")}";
        }

        // no dummy (Fika client): the spray part of a body hit thrown at the stand-in
        static void SprayOnly()
        {
            var la = Dummy.Load(roundIx, LoadIx);
            float punch = la != null ? Mathf.Clamp(la.Damage * Mathf.Max(1, la.ProjectileCount) / 55f, 0.6f, 2f) : 1f;
            float energy = Mathf.Clamp01(0.8f * punch), sz = Plugin.SizeByPower.Value ? 0.715f * punch : 1f;
            Vector3 dir = Vector3.forward, hp = TestRoom.Stand + new Vector3(0f, 1.25f, -0.12f), ep = hp + dir * 0.24f;
            try
            {
                Spray.Squirt(hp, -dir, dir, energy, sz, null);
                Squib.Burst(hp, -dir * 0.88f, punch * 0.6f, false);
                Spray.AllRound(hp, -dir, energy, sz, null);
                Spray.Under(hp, dir, energy, sz, null);
                if (Plugin.Spray.Value || Plugin.Behind.Value) Spray.Burst(ep, dir, Mathf.Max(energy, 0.45f), sz, null);
                if (Plugin.OpenPlumeExits.Value > 0f) Spray.OpenPlume(ep, dir, punch, null, false);
                Spray.OwnExitSpray(ep, dir, energy, sz, null, null);
                Squib.Burst(ep, dir, punch, true);
            }
            catch (Exception e) { info = "spray-only test: " + e.Message; }
        }

        // reach rings for the event looked at
        static void Rings()
        {
            TestRoom.Rings.Clear();
            // 1.2.4: the next test shot drawn in the picture (dashed: where it starts)
            var evv = events[evIx];
            if (Range.Active && (evv.T == Test.Shot || evv.T == Test.Kill || evv.T == Test.Dead || evv.T == Test.Limb))
            {
                var cp = CurPart;
                var pt = evv.T == Test.Limb ? ((UsePick && IsLimb(cp)) || cp == EBodyPartColliderType.RightUpperArm || cp == EBodyPartColliderType.RightThigh ? cp : EBodyPartColliderType.RightThigh) : cp;
                var pc = Dummy.Part(pt);
                Vector3 aim = pc != null ? pc.bounds.center : TestRoom.Stand + Vector3.up * 1.2f;
                TestRoom.ShotA = TestRoom.MuzzleFor(aim); TestRoom.ShotB = aim; TestRoom.HasShot = true;
                if (UsePick && pt == pickPart && PickAim(out var pa, out var pf)) { TestRoom.ShotA = pf; TestRoom.ShotB = pa; }   // 1.3.0.12
            }
            else TestRoom.HasShot = false;
            var ev = events[evIx];
            Vector3 c = TestRoom.Stand;
            void Ring(string key, Color col) { if (byKey.TryGetValue(key, out var e) && e.BoxedValue is float r && r > 0f) TestRoom.Rings.Add((c, r, col)); }
            if (ev.Id == "body" || ev.Id == "head" || ev.Id == "kill") Ring("Big wall splat reach (m)", new Color(0.95f, 0.7f, 0.24f, 0.9f));
            if (ev.Id == "blow") Ring("Head explode: wall splat reach (m)", new Color(0.7f, 0.55f, 1f, 0.9f));
            if (ev.Id == "blast") { Ring("Explosion: upper body blast within (m)", new Color(1f, 0.5f, 0.3f, 0.9f)); Ring("Explosion: cut in half within (m)", new Color(1f, 0.25f, 0.25f, 0.9f)); }
        }

        // ---------------- settings: set, undo ----------------
        static readonly List<(ConfigEntryBase e, object old, float at)> undo = new List<(ConfigEntryBase, object, float)>();
        static void Set(ConfigEntryBase e, object v)
        {
            if (Equals(e.BoxedValue, v)) return;
            var last = undo.Count > 0 ? undo[undo.Count - 1] : default;
            if (!(last.e == e && Time.unscaledTime - last.at < 1.2f)) undo.Add((e, e.BoxedValue, Time.unscaledTime));
            else undo[undo.Count - 1] = (e, last.old, Time.unscaledTime);
            if (undo.Count > 200) undo.RemoveAt(0);
            // 1.2.18: written to disk once the changes stop (a slider drag wrote the whole config file every frame)
            var cf = Plugin.Cfg; bool save = cf != null && cf.SaveOnConfigSet;
            try { if (cf != null) cf.SaveOnConfigSet = false; e.BoxedValue = v; saveAt = Time.unscaledTime + 0.8f; }
            catch (Exception ex) { info = $"{e.Definition.Key}: {ex.Message}"; }
            finally { if (cf != null) cf.SaveOnConfigSet = save; }
        }
        static float saveAt = -1f;
        static void SaveSoon(bool now)
        {
            if (saveAt < 0f || (!now && Time.unscaledTime < saveAt)) return;
            saveAt = -1f;
            try { Plugin.Cfg?.Save(); } catch (Exception ex) { Plugin.Log.LogWarning("[Blood & Gore] hit designer save: " + ex.Message); }
        }
        static void Undo()
        {
            if (undo.Count == 0) return;
            var u = undo[undo.Count - 1]; undo.RemoveAt(undo.Count - 1);
            try { u.e.BoxedValue = u.old; info = $"Undone: {u.e.Definition.Key}"; } catch { }
        }
        // 1.2.16: changed counts worked out twice a second, not in every GUI pass
        static readonly Dictionary<(List<ConfigEntryBase>, string), (float at, int n)> changedCache = new Dictionary<(List<ConfigEntryBase>, string), (float, int)>();
        static int ChangedIn(List<ConfigEntryBase> list)
        {
            if (list == null) return 0;
            float now = Time.unscaledTime;
            var key = (list, calMode ? calSel ?? "" : null);   // 1.2.20: master changes, or the calibre's own values
            if (changedCache.TryGetValue(key, out var c) && now - c.at < 0.5f) return c.n;
            int n = 0; foreach (var e in list) if (Marked(e)) n++;
            changedCache[key] = (now, n);
            return n;
        }
        static bool Changed(ConfigEntryBase e)
        {
            var v = e.BoxedValue; var d = e.DefaultValue;
            if (v is float f && d is float df) return Mathf.Abs(f - df) > 1e-5f;
            return !Equals(v, d);
        }

        static readonly Dictionary<ConfigEntryBase, string> helpCache = new Dictionary<ConfigEntryBase, string>();
        static readonly Regex versionLead = new Regex(@"^\s*((\d+\.\d+(\.\d+)*[a-z]?\s*(PROTOTYPE|PROOF)?\s*(\([^)]*\))?\s*[:,;]?\s*)|(\([^)]*\)\s*:\s*))+", RegexOptions.Compiled);
        static string Help(ConfigEntryBase e)
        {
            if (helpCache.TryGetValue(e, out var h)) return h;
            h = e.Description?.Description ?? "";
            h = versionLead.Replace(h, "");
            if (h.Length > 0) h = char.ToUpper(h[0]) + h.Substring(1);
            if (h.Length > 260) { int cut = h.IndexOf(". ", 140, StringComparison.Ordinal); h = cut > 0 && cut < 260 ? h.Substring(0, cut + 1) : h.Substring(0, 257) + "..."; }
            helpCache[e] = h;
            return h;
        }

        // ---------------- drawing ----------------
        static GUIStyle sHelp, sKey, sHead, sStage, sSmall, sTitle, sEv, sEvOn, sBox, sTiny, sRound, sRowA, sRowB;
        static void Styles()
        {
            if (sHelp != null) return;
            sKey = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
            sHelp = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true }; sHelp.normal.textColor = new Color(0.66f, 0.69f, 0.72f);
            sSmall = new GUIStyle(GUI.skin.label) { fontSize = 12, wordWrap = true }; sSmall.normal.textColor = new Color(0.8f, 0.82f, 0.85f);
            sHead = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold };
            sTiny = new GUIStyle(GUI.skin.button) { fontSize = 11, padding = new RectOffset(4, 4, 2, 2), margin = new RectOffset(2, 2, 2, 2) };   // 1.3.0.6: small speed buttons
            sTitle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold };
            sStage = new GUIStyle(GUI.skin.button) { fontSize = 14, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 10, 6, 6), richText = true };
            sEv = new GUIStyle(GUI.skin.button) { fontSize = 14, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 8, 6, 6), wordWrap = true, richText = true };
            sEvOn = new GUIStyle(sEv) { fontStyle = FontStyle.Bold }; sEvOn.normal.textColor = new Color(0.45f, 0.9f, 1f);   // 1.2.26: cyan (was the same red as changes) sEvOn.hover.textColor = sEvOn.normal.textColor;
            sBox = new GUIStyle(GUI.skin.box);
        }

        // 1.2.26 window opacity: its own background (the text stays solid)
        static GUIStyle sWin; static Texture2D winTex; static float winOp = -1f;
        static GUIStyle WinStyle()
        {
            float op = Plugin.DesignerOpacity != null ? Mathf.Clamp(Plugin.DesignerOpacity.Value, 0.2f, 1f) : 0.95f;
            if (sWin == null) { sWin = new GUIStyle(GUI.skin.window); winTex = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave }; }
            if (Mathf.Abs(op - winOp) > 1e-3f)
            {
                winOp = op;
                winTex.SetPixel(0, 0, new Color(0.11f, 0.115f, 0.125f, op)); winTex.Apply();
                sWin.normal.background = winTex; sWin.onNormal.background = winTex; sWin.focused.background = winTex; sWin.onFocused.background = winTex;
                sWin.border = new RectOffset(0, 0, 0, 0);
            }
            return sWin;
        }
        internal static void OnGUI()
        {
            if (!Open) return;
            Styles();
            Cursor.visible = true; Cursor.lockState = CursorLockMode.None;
            float s = Mathf.Max(1f, Screen.height / 1080f);
            var keep = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float sw = Screen.width / s, sh = Screen.height / s;
            if (!winSet) { float w = Mathf.Min(sw - 30f, 1640f), h = Mathf.Min(sh - 30f, 940f); win = new Rect((sw - w) * 0.5f, (sh - h) * 0.5f, w, h); winSet = true; }
            win = GUI.Window(0x6B6F7232, win, DrawWindow, "Blood & Gore · Hit designer", WinStyle());
            GUI.matrix = keep;
        }

        static void DrawWindow(int id)
        {
            float W = win.width, H = win.height;
            // top bar (1.2.26: two rows: the preset buttons overlapped the search / undo on narrower windows)
            GUILayout.BeginArea(new Rect(10, 24, W - 20, 28));
            GUILayout.BeginHorizontal();
            // 1.2.17: the preset in use by name, and a list to load any other from
            GUILayout.Label("Preset:", GUILayout.Width(48));
            GUILayout.Label(Presets.Current, sHead, GUILayout.Width(160));
            if (GUILayout.Button(presetList ? "Close the list" : "Load a preset...", GUILayout.Width(120))) presetList = !presetList;
            GUILayout.Space(8);
            if (!Presets.IsBuiltIn(Presets.Current) && GUILayout.Button("Save over '" + Presets.Current + "'", GUILayout.Width(190))) { Presets.SaveCurrent(); Feedback(); }
            GUILayout.Space(8);
            GUILayout.Label("New name", GUILayout.Width(66));
            saveName = GUILayout.TextField(saveName, 40, GUILayout.Width(140));
            if (GUILayout.Button("Save as new", GUILayout.Width(100))) { Presets.SaveAs(saveName); if (Feedback()) saveName = ""; }
            GUILayout.Space(10);
            if (Time.unscaledTime < savedUntil) GUILayout.Label((savedOk ? "<color=#7dff8a><b>" : "<color=#ff6b6b><b>") + savedMsg + "</b></color>", sSmall);
            else if (Presets.Status.Length > 0) GUILayout.Label(Presets.Status, sHelp);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", GUILayout.Width(70))) Show(false);
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            GUILayout.BeginArea(new Rect(10, 54, W - 20, 26));
            GUILayout.BeginHorizontal();
            GUILayout.Label("Search", GUILayout.Width(48));
            search = GUILayout.TextField(search, 60, GUILayout.Width(220));
            if (search.Length > 0 && GUILayout.Button("x", GUILayout.Width(24))) search = "";
            GUILayout.Space(10);
            GUI.enabled = undo.Count > 0;
            if (GUILayout.Button($"Undo ({undo.Count})", GUILayout.Width(80))) Undo();
            GUI.enabled = true;
            GUILayout.Space(10);
            showHelp = GUILayout.Toggle(showHelp, "Explanations", GUILayout.Width(100));
            GUILayout.Space(16);
            // 1.2.26 (user: change the UI opacity in the menu)
            if (Plugin.DesignerOpacity != null)
            {
                GUILayout.Label("Window opacity", GUILayout.Width(100));
                float op = GUILayout.HorizontalSlider(Plugin.DesignerOpacity.Value, 0.2f, 1f, GUILayout.Width(140));
                op = Mathf.Round(op * 20f) / 20f;
                GUILayout.Label((op * 100f).ToString("0") + "%", GUILayout.Width(40));
                if (Mathf.Abs(op - Plugin.DesignerOpacity.Value) > 1e-4f) Set(Plugin.DesignerOpacity, op);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            // 1.2.17: what is being edited, always in view (1.2.26: blue = master, purple = one calibre; red is only for changes)
            var bc = GUI.backgroundColor; GUI.backgroundColor = calMode ? CalModeCol : MasterCol;
            GUI.Box(new Rect(10, 82, W * 0.62f, 20), ""); GUI.Box(new Rect(10, 82, W * 0.62f, 20), "");
            GUI.backgroundColor = bc;
            string banner = calMode
                ? $"<b>EDITING: {CalName(calSel).ToUpperInvariant()} ONLY</b> — red rows are its own values, the rest follow the master; other rounds are not touched"
                : $"<b>EDITING: MASTER SETTINGS</b> — they apply to every round{(nCalBanner > 0 ? $" ({nCalBanner} calibre(s) have their own values: PER CALIBRE)" : "")}";
            GUI.Label(new Rect(16, 83, W * 0.62f - 12, 18), banner, sHelp);

            float top = 106, leftW = 210, rightW = Mathf.Min(660f, W * 0.42f), midX = leftW + 18, midW = W - leftW - rightW - 34;
            DrawLeft(new Rect(8, top, leftW, H - top - 8));
            DrawMiddle(new Rect(midX, top, midW, H - top - 8));
            DrawRight(new Rect(W - rightW - 8, top, rightW, H - top - 8));
            if (presetList) DrawPresetList(new Rect(56, 52 + 2, 330, Mathf.Min(H - 70, 60 + Presets.Names.Count * 32)));
            GUI.DragWindow(new Rect(0, 0, 10000, 22));
        }

        static bool presetList; static Vector2 presetScroll;
        // 1.2.26: a clear "saved" line after saving (user: did not know if anything was saved)
        static string savedMsg = ""; static float savedUntil; static bool savedOk;
        // what the preset action really did (Presets.Status): green = saved / loaded, red = it did not (name taken, Default, an error)
        static bool Feedback()
        {
            string st = Presets.Status ?? "";
            savedOk = st.StartsWith("Saved") || st.StartsWith("Loaded") || st.StartsWith("All ");
            savedMsg = (st.Length > 0 ? st : "nothing happened") + $"  ({DateTime.Now:HH:mm:ss})";
            savedUntil = Time.unscaledTime + 10f; info = savedMsg;
            return savedOk;
        }
        // 1.2.26 colours: red = something you changed; blue = master; purple = per calibre; cyan text = the one picked
        static readonly Color MasterCol = new Color(0.25f, 0.55f, 1f), CalModeCol = new Color(0.62f, 0.4f, 1f), ChangedCol = new Color(1f, 0.35f, 0.35f);

        // ---------------- 1.2.18 PER CALIBRE ----------------
        static bool calMode; static string calSel = "Caliber762x51"; static string calPresetName = "";
        static Vector2 calScroll; static bool calPresets;
        static int nCalBanner => CalMods.AllCalibres().Count();
        static string CalName(string cal) => string.IsNullOrEmpty(cal) ? "?" : Dummy.Pretty(cal);
        static void DrawCalList()
        {
            GUILayout.Label("Calibre", sHead);
            GUILayout.Label("Red = has its own values.", sHelp);
            foreach (var r in Dummy.Rounds)
            {
                int n = CalMods.Total(r.Cal);
                bool on = r.Cal == calSel;
                var c0 = GUI.backgroundColor; if (n > 0) GUI.backgroundColor = ChangedCol;
                if (LBtn(r.Name + (n > 0 ? $"   <size=11>({n} changed)</size>" : ""), on ? sEvOn : sEv, 28))
                { calSel = r.Cal; texts.Clear(); int ix = Dummy.IndexOf(r.Cal); PickRound(ix); }
                GUI.backgroundColor = c0;
            }
        }
        // 1.2.20: PER CALIBRE uses the same events and settings as the master; this head sits over them (presets, reset, copy)
        static bool calQuick, calListOpen;
        static void DrawCalHead()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(CalName(calSel) + " ONLY", sTitle, GUILayout.Width(220));
            if (GUILayout.Button($"Reset {CalName(calSel)} to the master", GUILayout.Width(230))) CalMods.ResetCalibre(calSel);
            GUILayout.Label("Copy from", GUILayout.Width(70));
            var withVals = CalMods.AllCalibres().Where(c => c != calSel).ToList();
            if (withVals.Count == 0) GUILayout.Label("(no other calibre has own values)", sSmall);
            foreach (var c in withVals.Take(4)) if (GUILayout.Button(CalName(c), GUILayout.Width(100))) CalMods.Copy(c, calSel);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Calibre preset", GUILayout.Width(95));
            calPresetName = GUILayout.TextField(calPresetName, 40, GUILayout.Width(140));
            if (GUILayout.Button("Save", GUILayout.Width(60))) { CalMods.SavePreset(calPresetName); calPresetName = ""; }
            if (GUILayout.Button(calPresets ? "Close the list" : "Load...", GUILayout.Width(100))) calPresets = !calPresets;
            if (GUILayout.Button("Every calibre back to the master", GUILayout.Width(230))) CalMods.ResetAll();
            GUILayout.EndHorizontal();
            if (CalMods.Status.Length > 0) GUILayout.Label(CalMods.Status, sHelp);
            if (calPresets)
            {
                var names = CalMods.PresetNames();
                if (names.Count == 0) GUILayout.Label("No calibre presets yet: Save makes one (every calibre's own values in one file).", sSmall);
                foreach (var n in names)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(n, sSmall, GUILayout.Width(220));
                    if (GUILayout.Button("Load", GUILayout.Width(60))) { CalMods.LoadPreset(n); calPresets = false; }
                    if (GUILayout.Button("Delete", GUILayout.Width(60))) CalMods.DeletePreset(n);
                    GUILayout.EndHorizontal();
                }
                GUILayout.Label("A calibre preset holds the own values of every calibre; loading one replaces them all (the master settings stay).", sHelp);
            }
            if (showHelp) GUILayout.Label("Change any setting below and this calibre gets its own value for it (red). Settings you leave alone follow the master settings, also when you change the master later. 'Master' puts one back. The test round on the right is this calibre.", sHelp);
            GUILayout.Space(4);
        }
        static string Shown(object v) => v is float f ? f.ToString("0.###") : v?.ToString() ?? "";
        static void CalRow(ConfigEntryBase e, float w)
        {
            bool ok = CalOk(e), own = ok && CalOwn.Has(calSel, e);
            GUILayout.BeginHorizontal();
            var c0 = GUI.color; if (own) GUI.color = new Color(1f, 0.42f, 0.42f); else if (!ok) GUI.color = new Color(1f, 1f, 1f, 0.5f);
            GUILayout.Label(e.Definition.Key, sKey, GUILayout.Width(w * 0.40f));
            GUI.color = c0;
            if (ok) Value(e, w * 0.46f);
            else GUILayout.Label(Shown(e.BoxedValue) + "   (same for every round: MASTER SETTINGS)", sSmall, GUILayout.Width(w * 0.46f));
            if (own) { if (GUILayout.Button("Master", GUILayout.Width(56))) CalOwn.Clear(calSel, e); }
            else GUILayout.Space(60);
            GUILayout.EndHorizontal();
            if (own) GUILayout.Label($"<color=#ff6b6b>own value</color> - the master is {Shown(e.BoxedValue)}", sHelp, GUILayout.Width(w));
            if (showHelp) { string h = Help(e); if (h.Length > 0) GUILayout.Label(h, sHelp, GUILayout.Width(w)); }
            GUILayout.Space(3);
        }
        // the 1.2.18 x-master knobs: a quick way to scale a few things at once (on top of the own values)
        static void DrawQuickScale()
        {
            GUILayout.Label("Quick scale  —  x the settings in use", sTitle);
            GUILayout.Label("Each value multiplies what this calibre uses (its own value, or the master): 1 = no change, 2 = double, 0 = none. A quick way to make a round bigger or smaller everywhere; for anything exact, change the settings themselves (the events on the left).", sHelp);
            calScroll = GUILayout.BeginScrollView(calScroll);
            string group = null;
            for (int i = 0; i < CalMods.Knobs.Length; i++)
            {
                var k = CalMods.Knobs[i];
                if (k.Group != group) { group = k.Group; GUILayout.Space(6); GUILayout.Label(group, sHead); }
                float v = CalMods.Get(calSel, i);
                bool ch = Mathf.Abs(v - 1f) > 1e-3f;
                GUILayout.BeginHorizontal();
                GUILayout.Label((ch ? "<color=#ff6b6b>" : "") + k.Name + (ch ? "</color>" : ""), GUILayout.Width(170));
                float nv = GUILayout.HorizontalSlider(v, 0f, k.Max, GUILayout.ExpandWidth(true));
                nv = Mathf.Round(nv * 20f) / 20f;
                GUILayout.Label($"x{nv:0.00}", GUILayout.Width(50));
                if (GUILayout.Button("1", GUILayout.Width(24))) nv = 1f;
                GUILayout.EndHorizontal();
                if (showHelp && !string.IsNullOrEmpty(k.Help)) GUILayout.Label(k.Help, sHelp);
                if (Mathf.Abs(nv - v) > 1e-4f) CalMods.Set(calSel, i, nv);
            }
            GUILayout.EndScrollView();
        }
        // ---------------- 1.2.67 CALIBRE POWER ----------------
        static bool powerPage; static Vector2 powerScroll;
        static readonly (string id, string label)[] powerSwitches = { ("headburst", "head bursts / blowouts"), ("headfull", "whole head explodes"), ("wholeblood", "whole head blood when kept"), ("headhole", "clean tunnel"), ("limboff", "limbs come off") };
        static void DrawPower(Rect r)
        {
            Dummy.LoadRounds();
            GUILayout.Label("Calibre power  —  how hard each round hits", sTitle);
            if (showHelp) GUILayout.Label("Power is how hard a round counts for everything Blood & Gore does: wound size, cuts, chest openings, head bursts and blowouts, limbs coming off. Each round starts from its own energy (1 = a 5.45 rifle round); the slider multiplies that for this calibre (1 = as it is, 0.5 = half, 2 = double). The lines under each round show what it does now, worked out with your current settings (at the muzzle, a killing shot; further away rounds are a bit weaker). A changed calibre turns red and is saved like the rest of the calibre settings.", sHelp);
            var rp = Atsuko.Gore.Plugin.RoundPower;
            if (rp != null)
            {
                GUILayout.BeginHorizontal();
                bool ch = Mathf.Abs(rp.Value - 1f) > 1e-3f;
                GUILayout.Label((ch ? "<color=#ff6b6b>" : "") + "<b>All rounds</b> (Round power)" + (ch ? "</color>" : ""), GUILayout.Width(210));
                float nv = GUILayout.HorizontalSlider(rp.Value, 0.2f, 3f, GUILayout.ExpandWidth(true));
                nv = Mathf.Round(nv * 20f) / 20f;
                GUILayout.Label($"x{nv:0.00}", GUILayout.Width(50));
                if (GUILayout.Button("1", GUILayout.Width(24))) nv = 1f;
                GUILayout.EndHorizontal();
                if (Mathf.Abs(nv - rp.Value) > 1e-4f) { rp.Value = nv; PowerPage.Dirty(); }
            }
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Every calibre's power back to 1", GUILayout.Width(240))) foreach (var rd in Dummy.Rounds) if (Mathf.Abs(PowerPage.Get(rd.Cal) - 1f) > 1e-4f) PowerPage.Set(rd.Cal, 1f);
            GUILayout.EndHorizontal();
            GUILayout.Label("energy = the round's own (at the muzzle);  power = its energy's power → with your sliders", sSmall, GUILayout.Width(Mathf.Max(200f, r.width - 20f)));
            // 1.3.0.16 (user: the round power page needed the horizontal scroll to see a whole line; bigger round names, buttons fitted):
            // only a vertical scrollbar; everything in a column as wide as the page: name + energy, then slider + buttons, the switches
            // wrapped in rows that fit, and the text lines wrapped to the width
            // 1.3.0.18 (user: every round in the same colour made the long list hard to scan): rows alternate between two backgrounds
            if (sRowA == null || sRowA.normal.background == null)
            {
                Texture2D Tex1(Color c) { var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave }; t.SetPixel(0, 0, c); t.Apply(); return t; }
                sRowA = new GUIStyle(sBox) { padding = new RectOffset(10, 10, 6, 8), margin = new RectOffset(2, 2, 3, 5) };
                sRowA.normal.background = Tex1(new Color(0.10f, 0.11f, 0.13f, 0.97f));
                sRowB = new GUIStyle(sRowA);
                sRowB.normal.background = Tex1(new Color(0.18f, 0.20f, 0.25f, 0.97f));
            }
            if (sRound == null) { sRound = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, richText = true, wordWrap = true }; sRound.normal.textColor = new Color(0.95f, 0.95f, 0.92f); }
            float w = Mathf.Max(260f, r.width - 30f), inner = w - 14f;
            powerScroll = GUILayout.BeginScrollView(powerScroll, false, true, GUIStyle.none, GUI.skin.verticalScrollbar);
            GUILayout.BeginVertical(GUILayout.Width(w));
            int rowN = 0;
            foreach (var rd in Dummy.Rounds)
            {
                var row = PowerPage.Of(rd);
                float v = PowerPage.Get(rd.Cal);
                bool ch = Mathf.Abs(v - 1f) > 1e-3f;
                GUILayout.BeginVertical(rowN++ % 2 == 0 ? sRowA : sRowB, GUILayout.Width(w));
                GUILayout.BeginHorizontal();
                GUILayout.Label((ch ? "<color=#ff6b6b>" : "") + rd.Name + (ch ? "</color>" : ""), sRound, GUILayout.Width(inner - 90f));
                GUILayout.FlexibleSpace();
                GUILayout.Label(row.Joules > 1f ? $"{row.Joules:0} J" : "", sSmall, GUILayout.Width(80));
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Label("power", sSmall, GUILayout.Width(44));
                float nv = GUILayout.HorizontalSlider(v, 0f, 3f, GUILayout.Width(Mathf.Max(60f, inner - 44f - 50f - 30f - 74f - 16f)), GUILayout.Height(20));
                nv = Mathf.Round(nv * 20f) / 20f;
                GUILayout.Label($"x{nv:0.00}", GUILayout.Width(50));
                if (GUILayout.Button("1", GUILayout.Width(26))) nv = 1f;
                if (GUILayout.Button("its page", GUILayout.Width(70))) { powerPage = false; calMode = true; calQuick = true; calSel = rd.Cal; texts.Clear(); PickRound(Dummy.IndexOf(rd.Cal)); }
                GUILayout.EndHorizontal();
                if (Mathf.Abs(nv - v) > 1e-4f) PowerPage.Set(rd.Cal, nv);
                // 1.2.74 (user: keep a round's power, only choose what it may do): on / off per round; off = that calibre knob at 0,
                // on again = 1 (a value other than 0 or 1 set on the round's own page shows as on, and is kept until switched off)
                GUILayout.Label("this round may:", sSmall);
                int perRow = Mathf.Clamp(Mathf.FloorToInt(inner / 210f), 1, powerSwitches.Length);
                float tw = inner / perRow - 4f;
                for (int i = 0; i < powerSwitches.Length; i++)
                {
                    if (i % perRow == 0) GUILayout.BeginHorizontal();
                    var (id, label) = powerSwitches[i];
                    int k = CalMods.K(id); float kv = CalMods.Get(rd.Cal, k); bool on = kv > 0f;
                    var c0 = GUI.color; if (!on) GUI.color = new Color(1f, 0.42f, 0.42f);
                    bool non = GUILayout.Toggle(on, " " + label + (on && Mathf.Abs(kv - 1f) > 1e-3f ? $" (x{kv:0.##})" : ""), GUILayout.Width(tw));
                    GUI.color = c0;
                    if (non != on) { CalMods.Set(rd.Cal, k, non ? 1f : 0f); PowerPage.Dirty(); }
                    if (i % perRow == perRow - 1 || i == powerSwitches.Length - 1) GUILayout.EndHorizontal();
                }
                GUILayout.Label($"power {row.Raw:0.00} → <b>{row.P:0.00}</b>{(row.Pellets ? "  (per pellet; shotgun pellets have their own settings)" : "")}", sSmall, GUILayout.Width(inner));
                if (!string.IsNullOrEmpty(row.Line1)) GUILayout.Label(row.Line1, sHelp, GUILayout.Width(inner));
                if (!string.IsNullOrEmpty(row.Line2)) GUILayout.Label(row.Line2, sHelp, GUILayout.Width(inner));
                GUILayout.EndVertical();
            }
            GUILayout.EndVertical();
            GUILayout.EndScrollView();
        }

        // ---------------- 1.2.69 QUICK SETTINGS ----------------
        // (user: a lot of features were added; people should not scroll through pages to turn the main ones on or off) the main
        // switches and a few sliders, each the real setting (changing it here is the same as on its own page; master values)
        static bool quickPage; static Vector2 quickScroll;
        static (string group, (ConfigEntryBase e, string note)[] rows)[] quickRows;
        internal static (string, (ConfigEntryBase, string)[])[] QuickRows()
        {
            if (quickRows != null) return quickRows;
            var G = typeof(Atsuko.Gore.Plugin);
            (ConfigEntryBase, string) Q(ConfigEntryBase e, string note) => (e, note);
            quickRows = new[]
            {
                ("Main", new[] {
                    Q(Plugin.Enabled, "Blood & Gore as a whole"),
                    Q(Plugin.LightMode, "less blood far away, for weaker PCs"),
                    Q(Atsuko.Gore.Plugin.RoundPower, "how hard every round hits (each calibre: CALIBRE POWER)"),
                    Q(Plugin.AllSize, "the size of all blood"),
                    Q(Plugin.CrowdLimit, "blood layers on one spot at most (lower = faster up close, 0 = no limit)"),
                    Q(Plugin.CrowdCombine, "full spot: new blood erases an older layer (off: old blood stays, small drops instead)"),
                    Q(Plugin.SlimBoxes, "slim decal boxes (faster up close; off if blood goes missing on walls)"),
                    Q(Plugin.TightStamps, "tight splat boxes (faster, same look; off if splat edges look cut)"),
                    Q(Plugin.PerfCheckRun, "performance check: stand still ~55 s, result as a message") }),
                ("Wounds and cutting", new[] {
                    Q(Atsuko.Gore.Plugin.Wounds, "paint only, cut only, or paint first and cut on later hits"),
                    Q(Atsuko.Gore.Plugin.ShaderHoles, "openings drawn by the body shader instead of cut into the mesh"),
                    Q(Plugin.WoundSize, "size of every wound"),
                    Q(Plugin.ExitAlways, "an exit wound on every hit that goes through"),
                    Q(Plugin.ExitChance, "how often hits go through (x; low = rare exits, ammo still counts)"),
                    Q(Atsuko.Gore.Plugin.ExitHoles, "exit wounds also cut a hole"),
                    Q(Plugin.FleshWounds, "deep layered wounds (skin, fat, flesh)"),
                    Q(Plugin.WetWounds, "shiny wet wounds") }),
                ("Blood", new[] {
                    Q(Plugin.Spray, "blood out of the back of a hit"),
                    Q(Plugin.SprayAmount, "how much of it"),
                    Q(Plugin.EntrySquirtOwn, "entry squirt (towards the shooter) uses its own settings"),
                    Q(Plugin.EntrySquirtAmount, "entry squirt amount"),
                    Q(Plugin.EntrySquirtReach, "entry squirt reach"),
                    Q(Plugin.Trickles, "blood running down bodies"),
                    Q(Plugin.Arterial, "pumping sprays from big wounds"),
                    Q(Plugin.Gushes, "gushes from wounds"),
                    Q(Plugin.Pools, "pools under bodies"),
                    Q(Plugin.Runs, "blood running down walls"),
                    Q(Plugin.RunMinSize, "smallest wall stain that runs down (cm; 0 = any)"),
                    Q(Plugin.StreakChance, "smaller drops: chance of a thin short streak instead"),
                    Q(Plugin.StreakLen, "smaller drops: streak length (cm)"),
                    Q(Plugin.StreakWidth, "smaller drops: streak thickness (x)"),
                    Q(Plugin.DragStreaks, "drag marks: long streaks the way a body was dragged"),
                    Q(Plugin.DragStrength, "drag marks: strength"),
                    Q(Plugin.RainWash, "rain washes blood away (outdoors)"),
                    Q(Plugin.RainTest, "rain test: wash as if it rains"),
                    Q(Plugin.Footprints, "bloody footprints after walking through pools"),
                    Q(Plugin.Mist, "a red mist at hits"),
                    Q(Plugin.Squibs, "little bursts out of wounds"),
                    Q(Plugin.ReplaceGameBlood, "Blood & Gore's blood instead of the game's"),
                    Q(Plugin.BloodDries, "blood dries and darkens over time"),
                    Q(Plugin.DryTime, "how long drying takes"),
                    Q(Plugin.OldLighter, "old blood turns lighter (0 = never)"),
                    Q(Plugin.BleedTime, "how long bodies keep bleeding") }),
                ("Bodies and limbs", new[] {
                    Q(Atsuko.Gore.Plugin.Dismember, "limbs come off"),
                    Q(Atsuko.Gore.Plugin.BigCutChance, "chance a big round takes a limb"),
                    Q(Atsuko.Gore.Plugin.KillLimbChance, "chance the killing shot takes the limb"),
                    Q(Atsuko.Gore.Plugin.BlastLimbs, "explosions tear limbs off"),
                    Q(Atsuko.Gore.Plugin.BlastOpens, "explosions open the chest"),
                    Q(Atsuko.Gore.Plugin.BlastRibChance, "explosion: chance the whole front of the ribcage opens"),
                    Q(Atsuko.Gore.Plugin.BlastHeadChance, "explosion: chance the head is blown open"),
                    Q(Atsuko.Gore.Plugin.FullInsides, "ribcage and guts can be shot apart"),
                    Q(Atsuko.Gore.Plugin.InsidesWhole, "ribs and guts never break"),
                    Q(Atsuko.Gore.Plugin.SolidInsides, "EXPERIMENTAL: solid meat in chest / limb wounds (new bodies)"),
                    Q(Atsuko.Gore.Plugin.SolidDebug, "solid meat: debug colours (test only)"),
                    Q(Atsuko.Gore.Plugin.FromShots, "shots on dead bodies still do gore"),
                    Q(Atsuko.Gore.Plugin.LimbPhysics, "cut off limbs fall with physics"),
                    Q(Atsuko.Gore.Plugin.RagdollsOn, "Blood & Gore's own ragdolls"),
                    Q(Atsuko.Gore.Plugin.RagdollShot, "shot push on dead bodies"),
                    Q(Atsuko.Gore.Plugin.RagdollKillShot, "killing shot push"),
                    Q(Atsuko.Gore.Plugin.WeaponsFall, "weapons drop from dead hands") }),
                ("Head", new[] {
                    Q(Atsuko.Gore.Plugin.HeadLookCfg, "Dynamic = the head itself breaks; Old = swapped pieces"),
                    Q(Atsuko.Gore.Plugin.HeadKillBurst, "chance a killing head shot blows the brains out"),
                    Q(Atsuko.Gore.Plugin.HeadBlowouts, "dynamic head: bursts blow out part of the head"),
                    Q(Atsuko.Gore.Plugin.HeadFull, "the whole head can explode"),
                    Q(Atsuko.Gore.Plugin.HeadFullChance, "chance of the whole head on a burst"),
                    Q(Atsuko.Gore.Plugin.HeadTunnel, "dynamic head: chance of a clean tunnel through"),
                    Q(Atsuko.Gore.Plugin.WholeKeptBlood, "a round kept from taking the whole head still throws its pieces and blood"),
                    Q(Atsuko.Gore.Plugin.HelmetShootOff, "helmets can be shot off") }),
                // 1.3.0.19 (user: realism settings in their own group): everything that makes rounds act more like real ones
                ("Realism", new[] {
                    Q(Plugin.WoundsByEnergy, "wound size from the round's real energy (its weight x speed)"),
                    Q(Atsuko.Gore.Plugin.RealBallistics, "realistic ballistics: hard penetrators (M995, M993, BP) tunnel through heads more, burst them less"),
                    Q(Atsuko.Gore.Plugin.RealSoftPen, "rounds under this penetration expand (not changed)"),
                    Q(Atsuko.Gore.Plugin.RealCleanPen, "full change from this penetration"),
                    Q(Atsuko.Gore.Plugin.RealCleanKeep, "head damage a full penetrator keeps (x)"),
                    Q(Atsuko.Gore.Plugin.RealCleanTunnel, "clean tunnel chance of a full penetrator"),
                    Q(Atsuko.Gore.Plugin.RealBypassJ, "rounds this strong (J) still blow heads (0 = off)"),
                    Q(Atsuko.Gore.Plugin.RealFrag, "rounds that break up (M855, M995, PS, hollow points) are less clean and hit the head harder; needs realistic ballistics on"),
                    Q(Atsuko.Gore.Plugin.RealFragFrom, "rounds with less fragmentation than this stay whole (not changed)"),
                    Q(Atsuko.Gore.Plugin.RealFragFull, "full change from this fragmentation"),
                    Q(Atsuko.Gore.Plugin.RealFragPunch, "extra punch on the head of a fully fragmenting round (x)") }),
                ("Multiplayer", new[] {
                    Q(Atsuko.Gore.Plugin.SyncGore, "everyone in a Fika raid sees the same gore") }),
            };
            return quickRows;
        }
        static void DrawQuick(Rect r)
        {
            GUILayout.Label("Quick settings  —  the main switches in one place", sTitle);
            if (showHelp) GUILayout.Label("These are the same settings as on their own pages (changing one here changes it there), always the master values for every round. Red = changed from the default; Reset puts it back. Everything else is in the lists on the left.", sHelp);
            bool cm = calMode; calMode = false;   // master values here, whatever is being edited on the other pages
            try
            {
                float w = r.width - 40f;
                quickScroll = GUILayout.BeginScrollView(quickScroll);
                foreach (var (group, rows) in QuickRows())
                {
                    GUILayout.Space(4);
                    GUILayout.Label(group, sHead);
                    GUILayout.BeginVertical(sBox);
                    foreach (var (e, note) in rows)
                    {
                        if (e == null) continue;
                        bool ch = Changed(e);
                        GUILayout.BeginHorizontal();
                        var c0 = GUI.color; if (ch) GUI.color = new Color(1f, 0.42f, 0.42f);
                        GUILayout.BeginVertical(GUILayout.Width(w * 0.44f));
                        GUILayout.Label(e.Definition.Key, sKey);
                        GUI.color = c0;
                        GUILayout.Label(note, sSmall);
                        GUILayout.EndVertical();
                        Value(e, w * 0.44f);
                        if (ch) { if (GUILayout.Button("Reset", GUILayout.Width(52))) Set(e, e.DefaultValue); }
                        else GUILayout.Space(56);
                        GUILayout.EndHorizontal();
                        GUILayout.Space(2);
                    }
                    GUILayout.EndVertical();
                }
                GUILayout.EndScrollView();
            }
            finally { calMode = cm; }
        }

        // ---------------- 1.2.21 splat picture sheets ----------------
        static bool decalPage; static int decalGroup; static Vector2 decalScroll;
        static string DecalText() => Plugin.DecalPicks == null ? "" : (string)Cur(Plugin.DecalPicks) ?? "";
        static int DecalKindsChanged() { var t = DecalPick.Parse(DecalText()); int n = 0; for (int g = 0; g < DecalPick.Groups.Length; g++) if (!DecalPick.IsDefault(t, g)) n++; return n; }
        static Texture2D SheetOf(int atlas) => atlas == 0 ? World.StampAtlas : atlas == 1 ? World.ImpactAtlas : World.DripAtlas;
        static void DrawDecals(Rect r)
        {
            var e = Plugin.DecalPicks;
            GUILayout.Label("Splat picture sheets" + (calMode ? "  —  " + CalName(calSel) + " only" : "  —  every round"), sTitle);
            if (showHelp) GUILayout.Label("Pick a kind of splat, then click pictures to allow or stop them. Bright = this kind may use it; dark with OFF = it never does. Nothing ticked = that kind leaves no mark. Fire the test on the right to see it." + (calMode ? " These picks are for this calibre only (red = its own picks)." : ""), sHelp);
            if (e == null) { GUILayout.Label("(setting missing)", sSmall); return; }
            var t = DecalPick.Parse(DecalText());
            bool own = calMode && CalOwn.Has(calSel, e);
            // the kinds
            int cols = 3, i = 0;
            GUILayout.BeginHorizontal();
            for (int g = 0; g < DecalPick.Groups.Length; g++)
            {
                if (i > 0 && i % cols == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                i++;
                var G = DecalPick.Groups[g];
                int on = t[g].Count(b => b);
                bool def = DecalPick.IsDefault(t, g);
                var bc = GUI.backgroundColor;
                if (!def) GUI.backgroundColor = ChangedCol;
                if (GUILayout.Button($"{G.Name}\n<size=11>{on} of {t[g].Length}{(def ? "" : "  (changed)")}</size>", g == decalGroup ? sEvOn : sEv, GUILayout.MinHeight(40))) decalGroup = g;
                GUI.backgroundColor = bc;
            }
            GUILayout.EndHorizontal();
            var K = DecalPick.Groups[decalGroup];
            GUILayout.Space(4);
            GUILayout.Label(K.Name + ": " + K.Help, sHelp);
            // the buttons
            bool changed = false;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("All", GUILayout.Width(60))) { for (int c = 0; c < t[decalGroup].Length; c++) t[decalGroup][c] = true; changed = true; }
            if (GUILayout.Button("None", GUILayout.Width(60))) { for (int c = 0; c < t[decalGroup].Length; c++) t[decalGroup][c] = false; changed = true; }
            if (GUILayout.Button("Built-in choice", GUILayout.Width(120))) { t[decalGroup] = (bool[])K.Default.Clone(); changed = true; }
            if (GUILayout.Button("Every kind built-in", GUILayout.Width(150))) { for (int g = 0; g < t.Length; g++) t[g] = (bool[])DecalPick.Groups[g].Default.Clone(); changed = true; }
            if (calMode && own && GUILayout.Button("Master picks", GUILayout.Width(110))) { CalOwn.Clear(calSel, e); GUILayout.EndHorizontal(); return; }
            GUILayout.EndHorizontal();
            if (t[decalGroup].All(b => !b)) GUILayout.Label("<color=#ff6b6b>Nothing ticked: this kind of splat leaves no mark.</color>", sHelp);
            // the sheet
            var tex = SheetOf(K.Atlas);
            decalScroll = GUILayout.BeginScrollView(decalScroll);
            if (tex == null) GUILayout.Label("This sheet is not loaded (own splat pictures off, or the bundle is missing).", sSmall);
            else
            {
                float w = r.width - 40f; int per = 8; float cs = Mathf.Floor(w / per) - 4f;
                int n = K.Cells.Length, rows = (n + per - 1) / per;
                for (int row = 0; row < rows; row++)
                {
                    GUILayout.BeginHorizontal();
                    for (int c = 0; c < per; c++)
                    {
                        int ix = row * per + c; if (ix >= n) break;
                        Rect box = GUILayoutUtility.GetRect(cs, cs, GUILayout.Width(cs), GUILayout.Height(cs));
                        bool tick = t[decalGroup][ix];
                        var bc = GUI.backgroundColor; GUI.backgroundColor = tick ? new Color(0.3f, 1f, 0.4f) : new Color(0.4f, 0.4f, 0.4f);
                        GUI.Box(box, ""); GUI.backgroundColor = bc;
                        int cell = K.Cells[ix];
                        var uv = new Rect((cell % 8) / 8f, (cell / 8) / 8f, 1f / 8f, 1f / 8f);   // 8 x 8, rows from the bottom (BloodStamp.shader)
                        var c0 = GUI.color; GUI.color = tick ? Color.white : new Color(1f, 1f, 1f, 0.22f);
                        GUI.DrawTextureWithTexCoords(new Rect(box.x + 3, box.y + 3, box.width - 6, box.height - 6), tex, uv, true);
                        GUI.color = c0;
                        if (!tick) GUI.Label(new Rect(box.x + 4, box.y + 2, 40, 18), "<color=#ff6b6b><b>OFF</b></color>", sHelp);
                        GUI.Label(new Rect(box.xMax - 26, box.yMax - 18, 24, 16), "<size=10>" + ix + "</size>", sHelp);
                        if (GUI.Button(box, "", GUIStyle.none)) { t[decalGroup][ix] = !tick; changed = true; }
                    }
                    GUILayout.EndHorizontal();
                    GUILayout.Space(2);
                }
                if (K.Atlas != 0) GUILayout.Label("These sheets store the blood's thickness, so they show as red on black here; in the world they are blood like the rest.", sHelp);
            }
            GUILayout.EndScrollView();
            if (changed) Put(e, DecalPick.Serialize(t));
        }
        // ---------------- 1.2.22 impact builder ----------------
        static bool builtinsOpen;   // 1.2.37
        static bool showBooms; static Vector2 boomScroll;   // 1.2.38
        static bool impPage; static int impSel, impPicsOpen = -1; static Vector2 impScroll; static string impName = "";
        static string edLibText; static List<ImpactBuilder.Impact> edLib = new List<ImpactBuilder.Impact>();
        static List<ImpactBuilder.Impact> Lib()
        {
            string v = Plugin.ImpactLib != null ? Plugin.ImpactLib.Value ?? "" : "";
            if (v != edLibText) { edLibText = v; edLib = ImpactBuilder.ParseLib(v); }
            return edLib;
        }
        static void SaveLib() { if (Plugin.ImpactLib == null) return; string v = ImpactBuilder.SerializeLib(edLib); edLibText = v; Set(Plugin.ImpactLib, v); }
        static ImpactBuilder.Use[] UsesNow() => ImpactBuilder.ParseUses(Plugin.ImpactUses == null ? "" : (string)Cur(Plugin.ImpactUses) ?? "");
        static int ImpactSlotsUsed() { int n = 0; foreach (var u in UsesNow()) if (!string.IsNullOrEmpty(u.Impact)) n++; return n; }
        static float Slide(string label, float v, float min, float max, float step, string unit = "")
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(110));
            float nv = GUILayout.HorizontalSlider(v, min, max, GUILayout.ExpandWidth(true));
            nv = Mathf.Clamp(Mathf.Round(nv / step) * step, min, max);
            GUILayout.Label(nv.ToString(step >= 1f ? "0" : "0.00") + unit, GUILayout.Width(52));
            GUILayout.EndHorizontal();
            return nv;
        }
        static void DrawImpacts(Rect r)
        {
            var lib = Lib();
            GUILayout.Label("Impact builder", sTitle);
            if (showHelp) GUILayout.Label("Make your own impacts from the splat pictures, then say where they are used. An impact is a list of splats: which kind, which pictures, how many, how big, how scattered. Your impacts are one library for every round; where they are used can differ per calibre (PER CALIBRE).", sHelp);
            impScroll = GUILayout.BeginScrollView(impScroll);
            // ---- where they are used ----
            var e = Plugin.ImpactUses;
            var uses = UsesNow();
            bool own = calMode && e != null && CalOwn.Has(calSel, e);
            GUILayout.Label("1.  Where they are used" + (calMode ? "  —  " + CalName(calSel) + " only" : "  —  every round"), sHead);
            bool usesChanged = false;
            var names = new List<string> { "" }; names.AddRange(lib.Select(x => x.Name));
            for (int s = 0; s < ImpactBuilder.Slots.Length; s++)
            {
                var S = ImpactBuilder.Slots[s]; var u = uses[s];
                bool set = !string.IsNullOrEmpty(u.Impact);
                GUILayout.BeginVertical(sBox);
                GUILayout.BeginHorizontal();
                var c0 = GUI.color; if (set) GUI.color = new Color(1f, 0.42f, 0.42f);
                GUILayout.Label(S.Name, sKey, GUILayout.Width(250));
                GUI.color = c0;
                int cur = Mathf.Max(0, names.IndexOf(u.Impact));
                if (set && cur == 0) GUILayout.Label($"<color=#ff6b6b>'{u.Impact}' is gone</color>", sHelp, GUILayout.Width(110));
                if (GUILayout.Button((cur == 0 ? "(nothing)" : names[cur]) + "  ›", GUILayout.Width(170))) { u.Impact = names[(cur + 1) % names.Count]; usesChanged = true; }
                if (set && GUILayout.Button("x", GUILayout.Width(24))) { u.Impact = ""; usesChanged = true; }
                GUILayout.EndHorizontal();
                if (set && S.Landing)
                {
                    GUILayout.BeginHorizontal();
                    bool rp = GUILayout.Toggle(u.Replace, u.Replace ? " replaces the normal splat there" : " adds to the normal splat", GUILayout.Width(260));
                    bool bo = GUILayout.Toggle(u.BigOnly, u.BigOnly ? " only big blobs" : " every drop (many!)", GUILayout.Width(200));
                    GUILayout.EndHorizontal();
                    if (rp != u.Replace || bo != u.BigOnly) { u.Replace = rp; u.BigOnly = bo; usesChanged = true; }
                }
                if (set) GUILayout.Label((ImpactBuilder.SlotAt[s] >= 0f && ImpactBuilder.SlotNote[s] != null && ImpactBuilder.SlotNote[s].Contains(" made ") && !ImpactBuilder.SlotNote[s].Contains("made nothing") ? "<color=#7dff7d>Working: " : "<color=#ffd27d>") + ImpactBuilder.Status(s) + "</color>", sHelp);   // 1.2.35
                if (set && S.Id == "bodywall") { float nr = Slide("Reach", u.Reach, 0.5f, 10f, 0.25f, " m"); if (Mathf.Abs(nr - u.Reach) > 1e-4f) { u.Reach = nr; usesChanged = true; } }
                if (showHelp) GUILayout.Label(S.Help, sHelp);
                GUILayout.EndVertical();
            }
            if (lib.Count == 0) GUILayout.Label("No impacts yet: make one below, then pick it here.", sSmall);
            if (own && GUILayout.Button("Use the master's places for this calibre", GUILayout.Width(300))) CalOwn.Clear(calSel, e);
            if (usesChanged && e != null) Put(e, ImpactBuilder.SerializeUses(uses));
            // ---- the impacts ----
            GUILayout.Space(10);
            GUILayout.Label("2.  Your impacts  (one library for every round)", sHead);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < lib.Count; i++)
            {
                if (i > 0 && i % 4 == 0) { GUILayout.EndHorizontal(); GUILayout.BeginHorizontal(); }
                if (GUILayout.Button(lib[i].Name + $"\n<size=11>{lib[i].Items.Count} splats</size>", i == impSel ? sEvOn : sEv, GUILayout.MinHeight(38), GUILayout.Width(150))) { impSel = i; impName = ""; impPicsOpen = -1; }
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            impName = GUILayout.TextField(impName, 40, GUILayout.Width(160));
            if (GUILayout.Button("New", GUILayout.Width(60)))
            {
                string n = impName.Trim().Replace("|", "").Replace(":", "").Replace(";", "").Replace("~", "");
                if (n.Length == 0) { int k = 1; while (lib.Any(x => x.Name == "Impact " + k)) k++; n = "Impact " + k; }
                while (lib.Any(x => x.Name == n)) n += "+";
                lib.Add(new ImpactBuilder.Impact { Name = n, Items = { new ImpactBuilder.Item { Kind = DecalPick.GLarge } } });
                impSel = lib.Count - 1; impName = ""; SaveLib();
            }
            bool has = impSel >= 0 && impSel < lib.Count;
            GUI.enabled = has;
            if (GUILayout.Button("Rename to this", GUILayout.Width(110)) && has && impName.Trim().Length > 0 && lib.All(x => x.Name != impName.Trim()))
            {
                string old = lib[impSel].Name, nn = impName.Trim().Replace("|", "").Replace(":", "").Replace(";", "").Replace("~", "");
                lib[impSel].Name = nn; impName = ""; SaveLib();
                // the master's places follow the new name (a calibre's own places keep the old name: they show it as gone)
                var mu = ImpactBuilder.ParseUses(Plugin.ImpactUses?.Value ?? ""); bool ch = false;
                foreach (var u in mu) if (u.Impact == old) { u.Impact = nn; ch = true; }
                if (ch) Set(Plugin.ImpactUses, ImpactBuilder.SerializeUses(mu));
            }
            if (GUILayout.Button("Copy", GUILayout.Width(60)) && has)
            {
                var src = lib[impSel]; string n = src.Name + " copy"; while (lib.Any(x => x.Name == n)) n += "+";
                lib.Add(new ImpactBuilder.Impact { Name = n, Items = src.Items.Select(x => x.Clone()).ToList() }); impSel = lib.Count - 1; SaveLib();
            }
            if (GUILayout.Button("Delete", GUILayout.Width(60)) && has) { lib.RemoveAt(impSel); impSel = Mathf.Min(impSel, lib.Count - 1); SaveLib(); has = false; }
            GUI.enabled = true;
            if (GUILayout.Button(builtinsOpen ? "Close the built-in list" : "Copy a built-in impact...", GUILayout.Width(190))) builtinsOpen = !builtinsOpen;   // 1.2.37
            GUILayout.EndHorizontal();
            // 1.2.37 (user: copy a preset of the default impacts to edit slowly)
            if (builtinsOpen)
            {
                GUILayout.BeginVertical(sBox);
                GUILayout.Label("The built-in splats are worked out for each landing (size, speed, how far it flew, the angle). These are lists made to look like each of them at its usual size: copy one, then change it bit by bit. Copying uses nothing yet: pick the copy in a place above.", sHelp);
                foreach (var b in ImpactBuilder.Builtins)
                {
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Copy", GUILayout.Width(60)))
                    {
                        string n = b.Name; while (lib.Any(x => x.Name == n)) n += "+";
                        lib.Add(new ImpactBuilder.Impact { Name = n, Items = b.Items().ToList() });
                        impSel = lib.Count - 1; impName = ""; impPicsOpen = -1; SaveLib(); builtinsOpen = false;
                        info = $"'{n}' copied into your impacts";
                    }
                    GUILayout.Label($"<b>{b.Name}</b>  <size=11>{b.Help}</size>", sHelp);
                    GUILayout.EndHorizontal();
                }
                GUILayout.EndVertical();
            }
            if (has && impSel < lib.Count) DrawImpact(lib[impSel]);
            GUILayout.EndScrollView();
        }
        static void DrawImpact(ImpactBuilder.Impact imp)
        {
            bool ch = false;
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            GUILayout.Label("3.  " + imp.Name + "  —  its splats", sHead);
            GUI.enabled = Range.Active;
            if (GUILayout.Button("Try it on the floor", GUILayout.Width(140))) TryImpact(imp, false);
            if (GUILayout.Button("Try it on the wall", GUILayout.Width(140))) TryImpact(imp, true);
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            if (!Range.Active) GUILayout.Label("Try it works in the test range.", sHelp);
            for (int i = 0; i < imp.Items.Count; i++)
            {
                var it = imp.Items[i]; var K = DecalPick.Groups[Mathf.Clamp(it.Kind, 0, DecalPick.Groups.Length - 1)];
                GUILayout.BeginVertical(sBox);
                GUILayout.BeginHorizontal();
                GUILayout.Label($"Splat {i + 1}", sKey, GUILayout.Width(60));
                if (GUILayout.Button("<", GUILayout.Width(24))) { it.Kind = (it.Kind + DecalPick.Groups.Length - 1) % DecalPick.Groups.Length; it.Pics = null; ch = true; }
                GUILayout.Label(K.Name, sHead, GUILayout.Width(200));
                if (GUILayout.Button(">", GUILayout.Width(24))) { it.Kind = (it.Kind + 1) % DecalPick.Groups.Length; it.Pics = null; ch = true; }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Remove", GUILayout.Width(70))) { imp.Items.RemoveAt(i); ch = true; GUILayout.EndHorizontal(); GUILayout.EndVertical(); break; }
                GUILayout.EndHorizontal();
                if (showHelp) GUILayout.Label(K.Help, sHelp);
                float a = Slide("How many: least", it.CountMin, 0, 20, 1); float b = Slide("How many: most", it.CountMax, 0, 20, 1);
                float s1 = Slide("Size: smallest", it.SizeMin, 0.02f, 0.8f, 0.01f, " m"), s2 = Slide("Size: biggest", it.SizeMax, 0.02f, 0.8f, 0.01f, " m");
                float sc = Slide("Scattered within", it.Scatter, 0f, 2f, 0.05f, " m"), cc = Slide("Chance", it.Chance, 0f, 1f, 0.05f);
                bool al = GUILayout.Toggle(it.Along, it.Along ? " turned along the shot / flight" : " turned any way");
                if ((int)a != it.CountMin || (int)b != it.CountMax || Mathf.Abs(s1 - it.SizeMin) > 1e-4f || Mathf.Abs(s2 - it.SizeMax) > 1e-4f || Mathf.Abs(sc - it.Scatter) > 1e-4f || Mathf.Abs(cc - it.Chance) > 1e-4f || al != it.Along)
                {
                    it.CountMin = (int)a; it.CountMax = Mathf.Max((int)a, (int)b); it.SizeMin = s1; it.SizeMax = Mathf.Max(s1, s2); it.Scatter = sc; it.Chance = cc; it.Along = al; ch = true;
                }
                // its pictures
                GUILayout.BeginHorizontal();
                int on = it.Pics == null ? -1 : it.Pics.Count(x => x);
                GUILayout.Label(it.Pics == null ? "Pictures: as ticked on the sheets page" : $"Pictures: its own, {on} of {it.Pics.Length}" + (on == 0 ? "  <color=#ff6b6b>(none: this splat is never made)</color>" : ""), sSmall);
                if (GUILayout.Button(impPicsOpen == i ? "Close" : "Pick its pictures", GUILayout.Width(130))) impPicsOpen = impPicsOpen == i ? -1 : i;
                if (it.Pics != null && GUILayout.Button("Sheets page ones", GUILayout.Width(130))) { it.Pics = null; ch = true; }
                GUILayout.EndHorizontal();
                if (impPicsOpen == i) ch |= MiniSheet(it, K);
                GUILayout.EndVertical();
                GUILayout.Space(3);
            }
            if (GUILayout.Button("+ Add a splat", GUILayout.Height(28), GUILayout.Width(160))) { imp.Items.Add(new ImpactBuilder.Item { Kind = DecalPick.GDrops, CountMin = 3, CountMax = 6, SizeMin = 0.03f, SizeMax = 0.07f, Scatter = 0.4f }); ch = true; }
            if (ch) SaveLib();
        }
        static bool MiniSheet(ImpactBuilder.Item it, DecalPick.Group K)
        {
            var tex = SheetOf(K.Atlas);
            if (tex == null) { GUILayout.Label("This sheet is not loaded.", sSmall); return false; }
            bool ch = false;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("All", GUILayout.Width(50))) { it.Pics = Enumerable.Repeat(true, K.Cells.Length).ToArray(); ch = true; }
            if (GUILayout.Button("None", GUILayout.Width(50))) { it.Pics = new bool[K.Cells.Length]; ch = true; }
            GUILayout.EndHorizontal();
            var pics = it.Pics ?? (bool[])K.Default.Clone();
            int per = 12; float cs = 46f;
            for (int row = 0; row * per < K.Cells.Length; row++)
            {
                GUILayout.BeginHorizontal();
                for (int c = 0; c < per; c++)
                {
                    int ix = row * per + c; if (ix >= K.Cells.Length) break;
                    Rect box = GUILayoutUtility.GetRect(cs, cs, GUILayout.Width(cs), GUILayout.Height(cs));
                    bool tick = pics[ix];
                    var bc = GUI.backgroundColor; GUI.backgroundColor = tick ? new Color(0.3f, 1f, 0.4f) : new Color(0.4f, 0.4f, 0.4f);
                    GUI.Box(box, ""); GUI.backgroundColor = bc;
                    int cell = K.Cells[ix];
                    var c0 = GUI.color; GUI.color = tick ? Color.white : new Color(1f, 1f, 1f, 0.22f);
                    GUI.DrawTextureWithTexCoords(new Rect(box.x + 2, box.y + 2, box.width - 4, box.height - 4), tex, new Rect((cell % 8) / 8f, (cell / 8) / 8f, 1f / 8f, 1f / 8f), true);
                    GUI.color = c0;
                    if (GUI.Button(box, "", GUIStyle.none)) { pics[ix] = !tick; it.Pics = pics; ch = true; }
                }
                GUILayout.EndHorizontal();
            }
            return ch;
        }
        static void TryImpact(ImpactBuilder.Impact imp, bool wall)
        {
            try
            {
                Vector3 stand = TestRoom.Stand, cam = TestRoom.HasShot ? TestRoom.ShotA : stand + Vector3.back * 2f;
                Vector3 toCam = cam - stand; toCam.y = 0f; if (toCam.sqrMagnitude < 1e-4f) toCam = Vector3.back; toCam.Normalize();
                if (!wall)
                {
                    if (Physics.Raycast(stand + toCam * 0.9f + Vector3.up * 0.5f, Vector3.down, out var h, 3f, Spray.WorldMask, QueryTriggerInteraction.Ignore))
                        ImpactBuilder.Run(imp, h.point, h.normal, -toCam);
                    else info = "No floor found in front of the dummy.";
                }
                else
                {
                    Vector3 d = TestRoom.HasShot ? (TestRoom.ShotB - TestRoom.ShotA).normalized : -toCam;
                    if (Physics.Raycast(stand + Vector3.up * 1.2f + d * 0.5f, d, out var h, 20f, Spray.WorldMask, QueryTriggerInteraction.Ignore))
                        ImpactBuilder.Run(imp, h.point, h.normal, d);
                    else info = "No wall found behind the dummy.";
                }
            }
            catch (Exception ex) { info = "Try it: " + ex.Message; }
        }
        static void DrawPresetList(Rect r)
        {
            GUI.Box(r, ""); GUI.Box(r, "");
            GUILayout.BeginArea(new Rect(r.x + 8, r.y + 6, r.width - 16, r.height - 12));
            GUILayout.Label("Load a preset (settings you changed and did not save are replaced)", sHelp);
            presetScroll = GUILayout.BeginScrollView(presetScroll);
            foreach (var n in Presets.Names)
            {
                GUILayout.BeginHorizontal();
                bool cur = n == Presets.Current;
                GUILayout.Label((cur ? "> " : "   ") + n + (Presets.IsBuiltIn(n) ? "  (defaults)" : ""), cur ? sHead : sSmall, GUILayout.Width(r.width - 110));
                if (GUILayout.Button(cur ? "Reload" : "Load", GUILayout.Width(70), GUILayout.Height(26))) { Presets.Pick(n); Feedback(); presetList = false; }
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            if (GUILayout.Button("Close", GUILayout.Height(24))) presetList = false;
            GUILayout.EndArea();
        }

        // 1.2.31 (user: the options on the left don't line up): two-line buttons wrapped to three lines in a narrow column and were
        // sized for two (text clipped top and bottom, rows overlapping); now each is as tall as its wrapped text
        static float leftW = 220f;
        static readonly GUIContent lbc = new GUIContent();
        static bool LBtn(string text, GUIStyle st, float minH)
        {
            lbc.text = text;
            float h = Mathf.Max(minH, st.CalcHeight(lbc, Mathf.Max(60f, leftW)) + 4f);
            return GUILayout.Button(text, st, GUILayout.Height(h));
        }

        static void DrawLeft(Rect r)
        {
            GUILayout.BeginArea(r);
            leftW = r.width - 22f;   // 1.2.31: the button width inside the scroll view (scrollbar off)
            leftScroll = GUILayout.BeginScrollView(leftScroll);
            // 1.2.67 (user: most people tune the calibre power, it must be easy to find): its own page, first thing in the list
            var pc0 = GUI.backgroundColor; GUI.backgroundColor = new Color(1f, 0.62f, 0.2f);
            bool pageWas = powerPage; int evWas = evIx; bool calWas = calMode, qWas = calQuick, dWas = decalPage, iWas = impPage, aWas = showAll, chWas = showChanged;
            if (LBtn("CALIBRE POWER\n<size=11>how hard each round hits: all calibres on one page</size>", powerPage ? sEvOn : sEv, 48)) { powerPage = true; quickPage = false; search = ""; }
            // 1.2.69 (user): the main on / off switches in one place
            GUI.backgroundColor = new Color(0.35f, 0.85f, 0.45f);
            bool quickWas = quickPage;
            if (LBtn("QUICK SETTINGS\n<size=11>the main features on / off in one list</size>", quickPage ? sEvOn : sEv, 48)) { quickPage = true; powerPage = false; search = ""; }
            GUI.backgroundColor = pc0;
            GUILayout.Space(6);
            // 1.2.18: what you are editing, as two big buttons
            GUILayout.Label("What you are editing", sHead);
            var bc0 = GUI.backgroundColor;
            GUI.backgroundColor = !calMode ? MasterCol : bc0;
            if (LBtn("MASTER SETTINGS\n<size=11>every round</size>", !calMode ? sEvOn : sEv, 44)) { calMode = calQuick = decalPage = impPage = false; texts.Clear(); }
            GUI.backgroundColor = calMode ? CalModeCol : bc0;
            int nCal = CalMods.AllCalibres().Count();
            if (LBtn($"PER CALIBRE\n<size=11>one round's own values ({nCal} have some)</size>", calMode ? sEvOn : sEv, 44)) { calMode = true; texts.Clear(); Dummy.LoadRounds(); PickRound(Dummy.IndexOf(calSel)); }
            GUI.backgroundColor = bc0;
            GUILayout.Space(8);
            if (calMode)
            {
                // 1.2.20: the calibre being edited (the list folds away), then the same events as the master
                int own = CalMods.Total(calSel);
                var c1 = GUI.backgroundColor; GUI.backgroundColor = CalModeCol;
                if (LBtn($"Calibre: {CalName(calSel)}\n<size=11>{(own > 0 ? own + " own values" : "follows the master")}  -  {(calListOpen ? "close the list" : "pick another")}</size>", sEv, 40)) calListOpen = !calListOpen;
                GUI.backgroundColor = c1;
                if (calListOpen) DrawCalList();
                GUILayout.Space(8);
            }
            GUILayout.Label("When this happens", sHead);
            for (int i = 0; i < events.Length; i++)
            {
                bool on = !showAll && !showChanged && !calQuick && search.Length == 0 && i == evIx;
                // 1.2.20: red with a count when something in it was changed
                int evCh = 0; foreach (var sid in events[i].St) if (stages.TryGetValue(sid, out var est) && (!calMode || calStages.Contains(sid))) evCh += ChangedIn(est.E);
                var eb = GUI.backgroundColor; if (evCh > 0) GUI.backgroundColor = ChangedCol;
                string evSub = events[i].Sub + (evCh > 0 ? $"  ({evCh} {(calMode ? "own" : "changed")})" : "");
                bool evClick = LBtn(events[i].Name + "\n<size=11>" + evSub + "</size>", on ? sEvOn : sEv, 46);
                GUI.backgroundColor = eb;
                if (evClick)
                { evIx = i; showAll = showChanged = calQuick = decalPage = impPage = false; search = ""; if (!UsePick) partIx = events[i].Part; if (!calMode) PickRound(Dummy.IndexOf(Dummy.Legacy[Mathf.Clamp(events[i].Round, 0, Dummy.Legacy.Length - 1)])); if (events[i].Id == "blow") { view = 3; TestRoom.View(3); } }
            }
            GUILayout.Space(10);
            GUILayout.Label("Everything", sHead);
            if (LBtn($"All settings ({allEntries.Count})", showAll ? sEvOn : sEv, 34)) { showAll = true; showChanged = calQuick = decalPage = impPage = false; search = ""; }
            int nc = calMode ? CalOwn.Count(calSel) : ChangedIn(allEntries);
            var cb = GUI.backgroundColor; if (nc > 0) GUI.backgroundColor = ChangedCol;
            bool chClick = LBtn(calMode ? $"Its own values ({nc})" : $"Changed from default ({nc})", showChanged ? sEvOn : sEv, 34);
            GUI.backgroundColor = cb;
            if (chClick) { showChanged = true; showAll = calQuick = decalPage = impPage = false; search = ""; }

            {
                int nd = DecalKindsChanged();   // 1.2.21
                var db = GUI.backgroundColor; if (nd > 0) GUI.backgroundColor = ChangedCol;
                if (LBtn($"Splat picture sheets\n<size=11>which pictures each kind may use{(nd > 0 ? $" ({nd} kinds changed)" : "")}</size>", decalPage ? sEvOn : sEv, 40)) { decalPage = true; impPage = false; showAll = showChanged = calQuick = false; search = ""; }
                GUI.backgroundColor = db;
                int ni = ImpactSlotsUsed();   // 1.2.22
                var ib = GUI.backgroundColor; if (ni > 0) GUI.backgroundColor = ChangedCol;
                if (LBtn($"Impact builder\n<size=11>your own impacts{(ni > 0 ? $" ({ni} places in use)" : "")}</size>", impPage ? sEvOn : sEv, 40)) { impPage = true; decalPage = showAll = showChanged = calQuick = false; search = ""; }
                GUI.backgroundColor = ib;
            }
            if (calMode)
            {
                int nq = CalMods.ChangedCount(calSel);
                if (LBtn($"Quick scale x master ({nq})", calQuick ? sEvOn : sEv, 34)) { calQuick = true; showAll = showChanged = decalPage = impPage = false; search = ""; }
            }
            GUILayout.Space(10);
            GUILayout.Label("F12 still works and shows the same settings. Most changes count at once; a few say they need a new raid.", sHelp);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            if (pageWas && powerPage && (evIx != evWas || calMode != calWas || calQuick != qWas || decalPage != dWas || impPage != iWas || showAll != aWas || showChanged != chWas)) powerPage = false;
            if (quickWas && quickPage && (evIx != evWas || calMode != calWas || calQuick != qWas || decalPage != dWas || impPage != iWas || showAll != aWas || showChanged != chWas)) quickPage = false;
        }

        static void DrawMiddle(Rect r)
        {
            GUILayout.BeginArea(r);
            var ev = events[evIx];
            if (powerPage && search.Length == 0) { DrawPower(r); GUILayout.EndArea(); return; }
            if (quickPage && search.Length == 0) { DrawQuick(r); GUILayout.EndArea(); return; }
            if (calMode) DrawCalHead();
            if (calMode && calQuick && search.Length == 0) { DrawQuickScale(); GUILayout.EndArea(); return; }
            if (decalPage && search.Length == 0) { DrawDecals(r); GUILayout.EndArea(); return; }
            if (impPage && search.Length == 0) { DrawImpacts(r); GUILayout.EndArea(); return; }
            if (search.Length > 0) GUILayout.Label($"Search: '{search}'", sTitle);
            else if (showAll) GUILayout.Label("All settings", sTitle);
            else if (showChanged) GUILayout.Label(calMode ? CalName(calSel) + ": its own values" : "Changed from default", sTitle);
            else { GUILayout.Label(ev.Name, sTitle); GUILayout.Label("Its settings, in the order it happens. Open a part to change it, then fire the test on the right.", sHelp); }
            midScroll = GUILayout.BeginScrollView(midScroll);
            float rowW = r.width - 30f;
            if (search.Length > 0)
            {
                string q = search.ToLowerInvariant(); int found = 0;
                foreach (var d in stageDefs)
                {
                    var st = stages.TryGetValue(d.id, out var x) ? x : null; if (st == null) continue;
                    var hits = st.E.Where(e => e.Definition.Key.ToLowerInvariant().Contains(q) || Help(e).ToLowerInvariant().Contains(q)).ToList();
                    if (hits.Count == 0) continue;
                    GUILayout.Label(st.Title, sHead); found += hits.Count;
                    foreach (var e in hits) Row(e, rowW);
                }
                if (found == 0) GUILayout.Label("Nothing found.", sSmall);
            }
            else if (showChanged)
            {
                int n = 0;
                foreach (var d in stageDefs)
                {
                    var st = stages[d.id]; var ch = st.E.Where(Marked).ToList(); if (ch.Count == 0) continue;
                    GUILayout.Label(st.Title, sHead); n += ch.Count;
                    foreach (var e in ch) Row(e, rowW);
                }
                if (n == 0) GUILayout.Label(calMode ? "No own values yet: every setting follows the master. Open an event on the left and change a setting to give this calibre its own value." : "Everything is at its default.", sSmall);
                else if (calMode) { if (GUILayout.Button("All of these back to the master", GUILayout.Height(30))) foreach (var e in allEntries.Where(Marked).ToList()) CalOwn.Clear(calSel, e); }
                else if (GUILayout.Button("Put all of these back to default", GUILayout.Height(30))) foreach (var e in allEntries.Where(Changed).ToList()) Set(e, e.DefaultValue);
            }
            else
            {
                IEnumerable<string> ids = showAll ? stageDefs.Select(d => d.id) : ev.St;
                int k = 0, skippedForCal = 0;
                foreach (var sid in ids)
                {
                    if (!stages.TryGetValue(sid, out var st) || st.E.Count == 0) continue;
                    if (calMode && !calStages.Contains(sid)) { skippedForCal++; continue; }   // 1.2.20: one value for every round
                    k++;
                    int ch = ChangedIn(st.E);
                    bool open = openStages.Contains(sid);
                    string label = (showAll ? "" : k + ".  ") + st.Title + $"   <size=11>({st.E.Count} settings{(ch > 0 ? $", {ch} changed" : "")})</size>" + (open ? "" : "   ›");
                    var sb = GUI.backgroundColor; if (ch > 0) GUI.backgroundColor = ChangedCol;   // 1.2.20
                    if (GUILayout.Button(label, sStage, GUILayout.MinHeight(32))) { if (open) openStages.Remove(sid); else openStages.Add(sid); }
                    GUI.backgroundColor = sb;
                    if (!open) continue;
                    GUILayout.BeginVertical(sBox);
                    foreach (var e in st.E) Row(e, rowW - 12f);
                    GUILayout.EndVertical();
                    GUILayout.Space(4);
                }
                if (skippedForCal > 0) GUILayout.Label("General, performance, explosions, game blood and the test settings are the same for every round: change them under MASTER SETTINGS.", sHelp);
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        static readonly Dictionary<ConfigEntryBase, string> texts = new Dictionary<ConfigEntryBase, string>();
        static void Row(ConfigEntryBase e, float w)
        {
            if (calMode) { CalRow(e, w); return; }
            bool ch = Changed(e);
            GUILayout.BeginHorizontal();
            var c0 = GUI.color; if (ch) GUI.color = new Color(1f, 0.42f, 0.42f);   // 1.2.20: clearly red (was a faint pink)
            GUILayout.Label(e.Definition.Key, sKey, GUILayout.Width(w * 0.40f));
            GUI.color = c0;
            Value(e, w * 0.46f);
            if (ch) { if (GUILayout.Button("Reset", GUILayout.Width(52))) Set(e, e.DefaultValue); }
            else GUILayout.Space(56);
            GUILayout.EndHorizontal();
            if (ch) GUILayout.Label($"<color=#ff6b6b>changed</color> - the default is {Shown(e.DefaultValue)}", sHelp, GUILayout.Width(w));
            if (showHelp) { string h = Help(e); if (h.Length > 0) GUILayout.Label(h, sHelp, GUILayout.Width(w)); }
            GUILayout.Space(3);
        }

        static void Value(ConfigEntryBase e, float w)
        {
            var v = Cur(e); var acc = e.Description?.AcceptableValues;
            switch (v)
            {
                case bool b:
                    { bool nb = GUILayout.Toggle(b, b ? " On" : " Off", GUILayout.Width(w)); if (nb != b) Put(e, nb); break; }
                case float f:
                    if (acc is AcceptableValueRange<float> fr)
                    {
                        float nf = GUILayout.HorizontalSlider(f, fr.MinValue, fr.MaxValue, GUILayout.Width(w - 70f));
                        if (Mathf.Abs(nf - f) > 1e-6f) { float span = fr.MaxValue - fr.MinValue, step = span <= 1.01f ? 0.01f : span <= 10.01f ? 0.05f : span <= 100.01f ? 0.5f : 1f; Put(e, Mathf.Clamp(Mathf.Round(nf / step) * step, fr.MinValue, fr.MaxValue)); }
                        Num(e, f, w: 62f, min: fr.MinValue, max: fr.MaxValue);
                    }
                    else Num(e, f, w: w);
                    break;
                case int i:
                    if (acc is AcceptableValueRange<int> ir)
                    {
                        int ni = Mathf.RoundToInt(GUILayout.HorizontalSlider(i, ir.MinValue, ir.MaxValue, GUILayout.Width(w - 70f)));
                        if (ni != i) Put(e, ni);
                        GUILayout.Label(i.ToString(), GUILayout.Width(62f));
                    }
                    else
                    {
                        string t = texts.TryGetValue(e, out var tt) ? tt : i.ToString();
                        string nt = GUILayout.TextField(t, GUILayout.Width(w)); texts[e] = nt;
                        if (int.TryParse(nt, out var pi) && pi != i) Put(e, pi);
                    }
                    break;
                case Enum en:
                    {
                        var vals = Enum.GetValues(en.GetType()).Cast<object>().ToArray();
                        int cur = Array.IndexOf(vals, v);
                        if (vals.Length <= 4)
                        {
                            int ns = GUILayout.SelectionGrid(cur, vals.Select(x => x.ToString()).ToArray(), vals.Length, GUILayout.Width(w));
                            if (ns != cur) Put(e, vals[ns]);
                        }
                        else if (GUILayout.Button(v + "  ›", GUILayout.Width(w))) Put(e, vals[(cur + 1) % vals.Length]);
                        break;
                    }
                case string str:
                    if (acc is AcceptableValueList<string> sl)
                    {
                        var opts = sl.AcceptableValues; int cur = Array.IndexOf(opts, str);
                        if (opts.Length <= 4) { int ns = GUILayout.SelectionGrid(Mathf.Max(0, cur), opts, opts.Length, GUILayout.Width(w)); if (ns != cur) Put(e, opts[ns]); }
                        else if (GUILayout.Button(str + "  ›", GUILayout.Width(w))) Put(e, opts[(cur + 1) % opts.Length]);
                    }
                    else { string ns = GUILayout.TextField(str, GUILayout.Width(w)); if (ns != str) Put(e, ns); }
                    break;
                case KeyboardShortcut ks:
                    GUILayout.Label(ks.ToString() + "  (change in F12)", sSmall, GUILayout.Width(w)); break;
                default:
                    GUILayout.Label(v?.ToString() ?? "", sSmall, GUILayout.Width(w)); break;
            }
        }

        static void Num(ConfigEntryBase e, float f, float w, float min = float.MinValue, float max = float.MaxValue)
        {
            string shown = f.ToString("0.###");
            string t = texts.TryGetValue(e, out var tt) && GUI.GetNameOfFocusedControl() == "n" + e.GetHashCode() ? tt : shown;
            GUI.SetNextControlName("n" + e.GetHashCode());
            string nt = GUILayout.TextField(t, GUILayout.Width(w));
            texts[e] = nt;
            if (nt != shown && float.TryParse(nt, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var nf) && Mathf.Abs(nf - f) > 1e-6f)
                Put(e, Mathf.Clamp(nf, min, max));
        }

        static void DrawRight(Rect r)
        {
            GUILayout.BeginArea(r);
            if (!Range.Active) { DrawNoRange(); GUILayout.EndArea(); return; }
            var ev = events[evIx];
            float pw = r.width, ph = Mathf.Min(pw * 0.625f, r.height * 0.42f);   // 1.2.30: smaller in a short window (the buttons under it were cut off)
            var pic = GUILayoutUtility.GetRect(pw, ph, GUILayout.Width(pw), GUILayout.Height(ph));
            if (TestRoom.Rt != null) GUI.DrawTexture(pic, TestRoom.Rt, ScaleMode.ScaleToFit, false);
            // turn the camera: drag in the picture, zoom with the wheel
            var evt = Event.current;
            if (picking && pic.Contains(evt.mousePosition) && evt.type == EventType.MouseDown && evt.button == 0)
            {   // 1.3.0.12: the picture is drawn fitted into the box: the drawn part
                Rect drawn = pic;
                if (TestRoom.Rt != null)
                {
                    float ta = TestRoom.Rt.width / (float)TestRoom.Rt.height, ra = pic.width / pic.height;
                    if (ta > ra) { float h = pic.width / ta; drawn = new Rect(pic.x, pic.y + (pic.height - h) * 0.5f, pic.width, h); }
                    else { float w = pic.height * ta; drawn = new Rect(pic.x + (pic.width - w) * 0.5f, pic.y, w, pic.height); }
                }
                TryPick(drawn, evt.mousePosition); evt.Use();
            }
            if (pic.Contains(evt.mousePosition))
            {
                if (evt.type == EventType.MouseDrag) { TestRoom.Yaw += evt.delta.x * 0.35f; TestRoom.Pitch += evt.delta.y * 0.35f; TestRoom.PlaceCam(); evt.Use(); }
                else if (evt.type == EventType.ScrollWheel) { TestRoom.Dist += evt.delta.y * 0.12f; TestRoom.PlaceCam(); evt.Use(); }
            }
            GUI.Label(new Rect(pic.x + 6, pic.yMax - 18, pic.width, 18), picking ? "CLICK A SPOT ON THE DUMMY (the shot comes the way the picture looks)" : "drag to turn, wheel to zoom", sHelp);
            if (ShowPathsKey()) Range.DrawLegend(new Rect(pic.xMax - 250, pic.y + 6, 244, 0), false);   // 1.2.1

            GUILayout.BeginHorizontal();
            int nv = GUILayout.Toolbar(view, new[] { "Front", "Side", "Above", "Close", "Behind" }, GUILayout.Height(26));
            if (nv != view) { view = nv; TestRoom.View(nv); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            TestRoom.ShowMarks = GUILayout.Toggle(TestRoom.ShowMarks, "Colour by part");
            TestRoom.ShowPaths = GUILayout.Toggle(TestRoom.ShowPaths, "Flight paths");
            TestRoom.ShowRings = GUILayout.Toggle(TestRoom.ShowRings, "Reach rings");
            bool bySrc = TestRoom.BySource;
            bool nb = GUILayout.Toggle(bySrc, "Lines by where from");
            if (nb != bySrc) Set(Plugin.RangeLineColours, nb ? "Where it came from" : "What it leaves");
            // 1.3.0.6 (user: "Red blood" only hid the blood): the toggle is gone, the picture always draws in real colours (HDR)
            GUILayout.EndHorizontal();
            rightScroll = GUILayout.BeginScrollView(rightScroll);   // 1.2.30

            // 1.2.5: tests or the flight path editor
            int nTab = GUILayout.Toolbar(tab, new[] { "Tests", $"Flight paths{(FlightPaths.Active > 0 ? $" ({FlightPaths.Active} in use)" : "")}" }, GUILayout.Height(26));
            if (nTab != tab) tab = nTab;
            FlightPaths.ShowPreview = tab == 1;
            if (tab == 1) { DrawPaths(); GUILayout.EndScrollView(); GUILayout.EndArea(); return; }
            GUILayout.Space(4);
            GUILayout.Label("Test: " + ev.Name, sHead);
            GUILayout.BeginHorizontal(); GUILayout.Label("Where", GUILayout.Width(48));
            int npi = GUILayout.Toolbar(partIx, partNames, GUILayout.Height(24));
            if (npi != partIx) { partIx = npi; if (npi == Picked && !hasPick) { picking = true; info = "Click a spot on the dummy in the picture"; } }
            GUILayout.EndHorizontal();
            // 1.3.0.12: the hand-picked spot (a second option next to the set spots)
            GUILayout.BeginHorizontal(); GUILayout.Label("", GUILayout.Width(48));
            var cpk = GUI.backgroundColor; if (picking) GUI.backgroundColor = new Color(0.45f, 0.85f, 1f);
            if (GUILayout.Button(picking ? "Click the dummy in the picture... (cancel)" : hasPick ? "Pick another spot" : "Pick a spot on the body", GUILayout.Height(20), GUILayout.Width(250))) { picking = !picking; if (picking) info = "Click a spot on the dummy in the picture"; }
            GUI.backgroundColor = cpk;
            GUILayout.Label(hasPick ? $"picked: {pickName}{(partIx == Picked ? " (in use)" : " (choose Picked to use it)")}" : "", sSmall);
            if (hasPick && GUILayout.Button("Forget", GUILayout.Height(20), GUILayout.Width(60))) { hasPick = false; picking = false; if (partIx == Picked) partIx = 2; }
            GUILayout.EndHorizontal();
            if (ev.T != Test.Blast && ev.T != Test.Knife)
            {
                MapRounds(ev);
                GUILayout.BeginHorizontal(); GUILayout.Label("Round", GUILayout.Width(48));
                if (GUILayout.Button("<", GUILayout.Width(24), GUILayout.Height(22))) PickRound(roundIx - 1);
                GUILayout.Label(CurRound != null ? CurRound.Name : "(no ammo list yet)", sHead, GUILayout.Width(150));
                if (GUILayout.Button(">", GUILayout.Width(24), GUILayout.Height(22))) PickRound(roundIx + 1);
                if (GUILayout.Button(showRounds ? "close list" : $"all {Dummy.Rounds.Count} calibers", GUILayout.Height(22))) showRounds = !showRounds;
                GUILayout.EndHorizontal();
                // 1.2.18: does this round have its own calibre values
                if (CurRound != null)
                {
                    int cn = CalMods.Total(CurRound.Cal);
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(cn > 0 ? $"<color=#ff6b6b>{CurRound.Name} has its own values ({cn}); the rest follow the master.</color>" : $"{CurRound.Name} follows the master settings.", sHelp);
                    if (!calMode && GUILayout.Button(cn > 0 ? "Edit them" : "Give it its own", GUILayout.Width(110), GUILayout.Height(20))) { calMode = true; calSel = CurRound.Cal; texts.Clear(); }
                    GUILayout.EndHorizontal();
                }
                if (showRounds && Dummy.Rounds.Count > 0)
                {
                    roundScroll = GUILayout.BeginScrollView(roundScroll, GUILayout.Height(110));
                    int pick = GUILayout.SelectionGrid(roundIx, Dummy.Rounds.Select(r => r.Name).ToArray(), 4, GUILayout.Height(Mathf.Ceil(Dummy.Rounds.Count / 4f) * 22f));
                    GUILayout.EndScrollView();
                    if (pick != roundIx) { PickRound(pick); showRounds = false; }
                }
                var ld = Dummy.Load(roundIx, LoadIx);
                GUILayout.BeginHorizontal(); GUILayout.Label("Load", GUILayout.Width(48));
                if (GUILayout.Button("<", GUILayout.Width(24), GUILayout.Height(22))) PickLoad(-1);
                GUILayout.Label(ld != null ? $"{ld.ShortName ?? ld.Name}   damage {ld.Damage:0}{(ld.ProjectileCount > 1 ? $" x{ld.ProjectileCount}" : "")}, pen {ld.PenetrationPower:0}, {ld.InitialSpeed:0} m/s" : "-", sSmall);
                if (GUILayout.Button(">", GUILayout.Width(24), GUILayout.Height(22))) PickLoad(1);
                GUILayout.EndHorizontal();
            }
            // 1.2.4: where the test round comes from, and how the dummies stand
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Shot from side {Plugin.ShotSide.Value:0}°", GUILayout.Width(132));
            float ns = Mathf.Round(GUILayout.HorizontalSlider(Plugin.ShotSide.Value, -180f, 180f, GUILayout.Width(110), GUILayout.Height(20)) / 5f) * 5f;
            if (Mathf.Abs(ns - Plugin.ShotSide.Value) > 0.1f) Set(Plugin.ShotSide, ns);
            GUILayout.Label($"above {Plugin.ShotAbove.Value:0}°", GUILayout.Width(74));
            float na = Mathf.Round(GUILayout.HorizontalSlider(Plugin.ShotAbove.Value, -40f, 75f, GUILayout.Width(90), GUILayout.Height(20)) / 5f) * 5f;
            if (Mathf.Abs(na - Plugin.ShotAbove.Value) > 0.1f) Set(Plugin.ShotAbove, na);
            GUILayout.Label($"{Plugin.ShotDist.Value:0.0} m", GUILayout.Width(44));
            float nd = Mathf.Round(GUILayout.HorizontalSlider(Plugin.ShotDist.Value, 0.5f, 8f, GUILayout.Width(80), GUILayout.Height(20)) * 10f) / 10f;
            if (Mathf.Abs(nd - Plugin.ShotDist.Value) > 0.01f) Set(Plugin.ShotDist, nd);
            GUILayout.EndHorizontal();
            // 1.3.0.16: rounds arrive as if shot from further away (the game's drag for that round)
            GUILayout.BeginHorizontal();
            float far = Plugin.RangeFarDist.Value;
            GUILayout.Label(far < 1f ? "Simulated distance: off" : $"Simulated distance {far:0} m", GUILayout.Width(170));
            float nf = Mathf.Round(GUILayout.HorizontalSlider(far, 0f, 1000f, GUILayout.Width(160), GUILayout.Height(20)) / 25f) * 25f;
            if (Mathf.Abs(nf - far) > 0.1f) Set(Plugin.RangeFarDist, nf);
            var fl = Dummy.Rounds.Count > 0 ? Dummy.Load(roundIx, LoadIx) : null;
            if (fl != null && far >= 1f && fl.InitialSpeed > 0f)
            {
                float v1 = FarShot.Slow(fl.InitialSpeed, fl.BulletMassGram, fl.BulletDiameterMilimeters, fl.BallisticCoeficient, far);
                float j0 = 0.5f * fl.BulletMassGram * 0.001f * fl.InitialSpeed * fl.InitialSpeed, j1 = 0.5f * fl.BulletMassGram * 0.001f * v1 * v1;
                GUILayout.Label($"{fl.ShortName ?? fl.Name}: {fl.InitialSpeed:0} -> {v1:0} m/s, {j0:0} -> {j1:0} J", sSmall);
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Dummies turned {Plugin.RangeDummyTurn.Value:0}°", GUILayout.Width(132));
            float nt2 = Mathf.Round(GUILayout.HorizontalSlider(Plugin.RangeDummyTurn.Value, -180f, 180f, GUILayout.Width(200), GUILayout.Height(20)) / 15f) * 15f;
            if (Mathf.Abs(nt2 - Plugin.RangeDummyTurn.Value) > 0.1f) Set(Plugin.RangeDummyTurn, nt2);
            if (GUILayout.Button("Face me", GUILayout.Height(20))) Set(Plugin.RangeDummyTurn, 0f);
            GUILayout.EndHorizontal();
            Dummy.ClothesRows(sSmall);   // 1.2.91.18
            // 1.2.7: which dummies die from hits
            GUILayout.BeginHorizontal();
            GUILayout.Label("Dies from hits:", GUILayout.Width(132));
            bool lm = GUILayout.Toggle(Plugin.RangeLeftMortal.Value, Dummy.Count > 1 ? "left (plain)" : "the dummy");
            if (lm != Plugin.RangeLeftMortal.Value) Set(Plugin.RangeLeftMortal, lm);
            if (Dummy.Count > 1) { bool rm = GUILayout.Toggle(Plugin.RangeRightMortal.Value, "right (lines)"); if (rm != Plugin.RangeRightMortal.Value) Set(Plugin.RangeRightMortal, rm); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            freshDummy = GUILayout.Toggle(freshDummy, "Fresh dummy for every test");
            { bool el = GUILayout.Toggle(Plugin.RangeEvenLight.Value, "Light every corner"); if (el != Plugin.RangeEvenLight.Value) Set(Plugin.RangeEvenLight, el); }   // 1.2.78
            { float pf = Plugin.RangePictureFps.Value; GUILayout.Label(pf > 0.5f ? $"Picture {pf:0}/s" : "Picture: paused", GUILayout.Width(100)); float npf = Mathf.Round(GUILayout.HorizontalSlider(pf, 0f, 30f, GUILayout.Width(90), GUILayout.Height(20))); if (Mathf.Abs(npf - pf) > 0.4f) Set(Plugin.RangePictureFps, npf); }   // 1.2.81
            GUILayout.EndHorizontal();
            // 1.2.56: a corpse as another mod lays one down (no Player, frozen), wounded through GoreApi.WoundCorpseRandom
            // 1.3.0.6 (user: not for normal users): only with "Hit designer: tools for mod makers" on
            if (Plugin.RangeModderTools.Value) {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Planted corpse:", GUILayout.Width(132));
            if (GUILayout.Button("Plant", GUILayout.Width(56))) PlantedTest.Plant();
            foreach (var st in new[] { "head", "chest", "burst", "shotgun", "sniper", "execution", "any" })
                if (GUILayout.Button(st, GUILayout.Width(st.Length > 6 ? 72 : 56))) PlantedTest.Death(st);
            if (GUILayout.Button("Remove", GUILayout.Width(64))) PlantedTest.Clear();
            GUILayout.EndHorizontal();
            if (!string.IsNullOrEmpty(PlantedTest.Info)) GUILayout.Label(PlantedTest.Info, sSmall);
            }
            // 1.2.2: the movable wall
            GUILayout.BeginHorizontal();
            float wd = Plugin.RangeWallDist.Value;
            GUILayout.Label(wd > 0.05f ? $"Wall behind {wd:0.00} m" : "Wall behind: off", GUILayout.Width(132));
            float nwd = Mathf.Round(GUILayout.HorizontalSlider(wd, 0f, 6f, GUILayout.Width(170), GUILayout.Height(20)) * 4f) / 4f;
            if (Mathf.Abs(nwd - wd) > 0.01f) Set(Plugin.RangeWallDist, nwd);
            if (Dummy.Count > 1)
            {
                string[] wn = { "Both dummies", "Left dummy only", "Right dummy only" };
                int wi = Mathf.Max(0, Array.IndexOf(wn, Plugin.RangeWallBehind.Value));
                int nwi = GUILayout.Toolbar(wi, new[] { "Both", "Left", "Right" }, GUILayout.Height(22));
                if (nwi != wi) Set(Plugin.RangeWallBehind, wn[nwi]);
            }
            GUILayout.EndHorizontal();
            // 1.2.39 (user: move the walls closer to simulate a hallway, a wall between the dummies, or space them out)
            GUILayout.BeginHorizontal();
            float hl = Plugin.RangeHall.Value;
            GUILayout.Label(hl > 0.05f ? $"Hallway {hl:0.00} m" : "Hallway: off", GUILayout.Width(132));
            float nhl = Mathf.Round(GUILayout.HorizontalSlider(hl, 0f, 6f, GUILayout.Width(170), GUILayout.Height(20)) * 4f) / 4f;
            if (Mathf.Abs(nhl - hl) > 0.01f) Set(Plugin.RangeHall, nhl);
            if (Dummy.Count > 1) { bool dv = GUILayout.Toggle(Plugin.RangeDivider.Value, "Wall between the dummies"); if (dv != Plugin.RangeDivider.Value) Set(Plugin.RangeDivider, dv); }
            GUILayout.EndHorizontal();
            if (Dummy.Count > 1)
            {
                GUILayout.BeginHorizontal();
                float sp = Plugin.RangeSpacing.Value;
                GUILayout.Label($"Dummies apart {sp:0.00} m", GUILayout.Width(132));
                float nsp = Mathf.Round(GUILayout.HorizontalSlider(sp, 1f, 6f, GUILayout.Width(170), GUILayout.Height(20)) * 4f) / 4f;
                if (Mathf.Abs(nsp - sp) > 0.01f) Set(Plugin.RangeSpacing, nsp);
                GUILayout.EndHorizontal();
            }
            GUILayout.BeginHorizontal();
            if (Dummy.Count > 1)
            {
                GUILayout.Label("Test hits go to", GUILayout.Width(92));
                int nt = GUILayout.Toolbar(Dummy.Target, new[] { "Plain (left)", "Lines (right)" }, GUILayout.Height(22));
                if (nt != Dummy.Target) { Dummy.Target = nt; TestRoom.PlaceCam(); }
            }
            if (ev.T == Test.Blast) blastKills = GUILayout.Toggle(blastKills, "The blast kills");
            GUILayout.EndHorizontal();
            // 1.2.38 (user: allow the user to select the grenade)
            if (ev.T == Test.Blast)
            {
                int bi = Dummy.BoomIx; var bb = Dummy.CurBoom;
                GUILayout.BeginHorizontal(); GUILayout.Label("Explosive", GUILayout.Width(64));
                if (GUILayout.Button("<", GUILayout.Width(24), GUILayout.Height(22)) && Dummy.Booms.Count > 0) Set(Plugin.RangeExplosive, Dummy.Booms[(bi - 1 + Dummy.Booms.Count) % Dummy.Booms.Count].Tpl);
                GUILayout.Label(bb != null ? bb.Name : "(none found)", sHead, GUILayout.Width(170));
                if (GUILayout.Button(">", GUILayout.Width(24), GUILayout.Height(22)) && Dummy.Booms.Count > 0) Set(Plugin.RangeExplosive, Dummy.Booms[(bi + 1) % Dummy.Booms.Count].Tpl);
                if (GUILayout.Button(showBooms ? "close list" : $"all {Dummy.Booms.Count}", GUILayout.Height(22))) showBooms = !showBooms;
                GUILayout.EndHorizontal();
                if (bb != null) GUILayout.Label($"{(bb.Grenade ? "hand grenade" : "explosive round")}: strength {bb.Strength:0}, full damage to {bb.Min:0.#} m, reaches {bb.Max:0.#} m, {bb.Frags} fragments; set off 0.8 m from the dummy", sSmall);
                if (showBooms && Dummy.Booms.Count > 0)
                {
                    boomScroll = GUILayout.BeginScrollView(boomScroll, GUILayout.Height(110));
                    int pick = GUILayout.SelectionGrid(bi, Dummy.Booms.Select(x => (x.Grenade ? "" : "(round) ") + x.Name).ToArray(), 3, GUILayout.Height(Mathf.Ceil(Dummy.Booms.Count / 3f) * 22f));
                    GUILayout.EndScrollView();
                    if (pick != bi && pick >= 0) { Set(Plugin.RangeExplosive, Dummy.Booms[pick].Tpl); showBooms = false; }
                }
            }
            GUILayout.BeginHorizontal(); GUILayout.Label("Speed", sSmall, GUILayout.Width(48));
            int si = Array.IndexOf(speeds, timeScale); int nsi = GUILayout.Toolbar(Mathf.Max(0, si), speedNames, sTiny, GUILayout.Height(18), GUILayout.Width(250));   // 1.3.0.6: smaller (was full width, 24 high)
            GUILayout.FlexibleSpace();
            if (nsi != si && nsi >= 0) SetSpeed(speeds[nsi]);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            var c0 = GUI.backgroundColor; GUI.backgroundColor = new Color(1f, 0.45f, 0.45f);
            if (GUILayout.Button("Fire test", GUILayout.Height(32))) Press(false);
            GUI.backgroundColor = c0;
            if (GUILayout.Button("Same hit again", GUILayout.Height(32))) Press(true);
            if (GUILayout.Button("Clear", GUILayout.Height(32), GUILayout.Width(70))) { int n = TestRoom.ClearBlood(); info = $"{n} marks and pieces cleared"; }
            if (GUILayout.Button("New dummy", GUILayout.Height(32), GUILayout.Width(95))) { TestRoom.ClearBlood(); Range.NewDummy(); }
            GUILayout.EndHorizontal();
            DrawLineKinds();   // 1.2.34: under the fire buttons (above them its changing size moved the buttons)
            // 1.2.17: auto clean up is a clear on / off (off by default)
            GUILayout.BeginHorizontal();
            bool ac = Plugin.RangeAutoCleanOn.Value;
            bool cf = Plugin.RangeClickFire.Value;   // 1.2.30
            bool ncf = GUILayout.Toggle(cf, " Left click with no weapon out = Fire test (cleans up first)");
            if (ncf != cf) Set(Plugin.RangeClickFire, ncf);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            bool nac = GUILayout.Toggle(ac, $" Clean up by itself {Plugin.RangeAutoClean.Value:0} s after the last hit (off: only Clear / New dummy / {Plugin.RangeCleanKey.Value})");
            if (nac != ac) Plugin.RangeAutoCleanOn.Value = nac;
            GUILayout.EndHorizontal();
            // 1.2.0: shoot it yourself
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Range.WeaponOut ? "Put weapon away" : "Take weapon out", GUILayout.Height(28))) Range.Weapon(!Range.WeaponOut);
            var c1 = GUI.backgroundColor; if (Range.KillArmed) GUI.backgroundColor = new Color(1f, 0.45f, 0.45f);
            if (GUILayout.Button(Range.KillArmed ? "Next hit kills: ON" : "Next hit kills", GUILayout.Height(28))) Range.KillArmed = !Range.KillArmed;
            GUI.backgroundColor = c1;
            if (GUILayout.Button("Back to the hideout", GUILayout.Height(28))) { Show(false); Range.Leave(); }
            GUILayout.EndHorizontal();
            GUILayout.Label($"To shoot it yourself: close this window ({Plugin.HitDesignerKey.Value}), take the weapon out ({Plugin.RangeWeaponKey.Value}). Changes here work at once.", sHelp);
            string ds = Dummy.P != null ? (Dummy.Alive ? "dummy ready" : "dummy down") : Dummy.State;
            GUILayout.Label($"{(info.Length > 0 ? info : "Pick what happens on the left, then Fire test.")}   ·   {ds}", sSmall);

            // what it made
            int floor = 0, wall = 0; foreach (var kv in TestRoom.Count) { floor += kv.Value[0]; wall += kv.Value[1]; }
            double avg = TestRoom.MsFrames > 0 ? TestRoom.MsSum / TestRoom.MsFrames : 0;
            // 1.2.35: what the impact builder's places did (user could not tell if their impacts were used)
            for (int s = 0; s < ImpactBuilder.Slots.Length; s++)
                if (ImpactBuilder.SlotAt[s] >= 0f) GUILayout.Label($"Impact builder, {ImpactBuilder.Slots[s].Name}: {ImpactBuilder.Status(s)}", sSmall);
            GUILayout.Label($"Since the last clean up: {floor + wall} marks ({floor} floor, {wall} walls){(TestRoom.MsFrames > 0 ? $"  ·  blood work {avg:0.00} ms a frame, most {TestRoom.MsPeak:0.0} ms" : "")}", sSmall);
            foreach (var kv in TestRoom.Count.OrderByDescending(k => k.Value[0] + k.Value[1]))
            {
                GUILayout.BeginHorizontal();
                var cc = GUI.color; GUI.color = TestRoom.ColorOf(kv.Key); GUILayout.Label("■", GUILayout.Width(14)); GUI.color = cc;
                GUILayout.Label(kv.Key, sSmall, GUILayout.Width(150));
                GUILayout.Label($"{kv.Value[0]} floor, {kv.Value[1]} wall", sSmall);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        // 1.2.30 (user: once the lines are drawn, tick which effects get lines; all of them overlapping is messy)
        static List<(string key, Color col, int n, int missed)> kinds = new List<(string, Color, int, int)>();
        static float kindsAt;
        static void DrawLineKinds()
        {
            if (Event.current.type == EventType.Layout && Time.unscaledTime >= kindsAt) { kinds = TestRoom.Legend(false); kindsAt = Time.unscaledTime + 0.25f; }
            if (kinds.Count == 0) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label(TestRoom.BySource ? "Lines for (where from):" : "Lines for (what it leaves):", sSmall, GUILayout.Width(150));
            if (GUILayout.Button("All", GUILayout.Width(40), GUILayout.Height(18))) TestRoom.ShowAllKinds();
            if (GUILayout.Button("None", GUILayout.Width(48), GUILayout.Height(18))) foreach (var k in kinds) TestRoom.HideKind(k.key, true);
            GUILayout.EndHorizontal();
            for (int i = 0; i < kinds.Count; i += 3)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < i + 3 && j < kinds.Count; j++)
                {
                    var k = kinds[j];
                    bool on = !TestRoom.Hidden.Contains(k.key);
                    var c0 = GUI.contentColor; GUI.contentColor = on ? k.col : new Color(0.55f, 0.55f, 0.55f);
                    bool non = GUILayout.Toggle(on, $"{k.key} ({k.n})", GUILayout.Width(150));
                    GUI.contentColor = c0;
                    if (non != on) TestRoom.HideKind(k.key, !non);
                }
                GUILayout.EndHorizontal();
            }
        }

        // 1.2.0: not in the test range: settings only, and the way there
        static void DrawNoRange()
        {
            GUILayout.Space(30);
            GUILayout.Label("Live picture, test hits and the dummy", sHead);
            GUILayout.Label("They are in the BLOOD TEST RANGE: a walled, lit room under the hideout with a dummy that does not die. Your inventory, stash and gear work there as in the hideout; take your weapon out and shoot the dummy yourself, or fire test hits from here. The room cleans itself after the last hit.", sSmall);
            GUILayout.Space(10);
            if (Range.InHideout)
            {
                var c0 = GUI.backgroundColor; GUI.backgroundColor = new Color(1f, 0.45f, 0.45f);
                if (GUILayout.Button(Range.Wanted ? "Going there..." : "Go to the test range", GUILayout.Height(44))) { Range.GoNow(); Show(false); }
                GUI.backgroundColor = c0;
            }
            else GUILayout.Label("Get there from the main menu: BLOOD TEST RANGE (under HIDEOUT). Settings changed here in a raid work at once.", sSmall);
        }

        static bool ShowPathsKey() => TestRoom.ShowPaths && TestRoom.Lines.Count > 0;

        // ---------------- 1.2.5 flight path editor page ----------------
        static int tab;
        static Vector2 pathScroll;
        internal static void SetCalOwn(string v) { if (Plugin.CalibreOwnCfg != null && Plugin.CalibreOwnCfg.Value != v) Set(Plugin.CalibreOwnCfg, v); }
        internal static void SetCalibres(string v) { if (Plugin.CalibreCfg != null && Plugin.CalibreCfg.Value != v) Set(Plugin.CalibreCfg, v); }
        internal static void SetPaths(string v) { if (Plugin.FlightPathsCfg != null && Plugin.FlightPathsCfg.Value != v) Set(Plugin.FlightPathsCfg, v); }

        static void DrawPaths()
        {
            GUILayout.Label("Kind of spray", sSmall);
            int nk = GUILayout.SelectionGrid(FlightPaths.KindIx, FlightPaths.Kinds.Select(k => { var fs = FlightPaths.Get(k); return fs.Paths.Count > 0 ? $"{k} ({fs.Paths.Count})" : k; }).ToArray(), 4, GUILayout.Height(48));
            if (nk != FlightPaths.KindIx) FlightPaths.KindIx = nk;
            var set = FlightPaths.Get(FlightPaths.Kind);
            bool dirty = false;
            GUILayout.BeginHorizontal();
            bool on = GUILayout.Toggle(set.On, set.Paths.Count == 0 ? "Use my paths (none drawn yet: built-in)" : "Use my paths for this kind");
            if (on != set.On) { set.On = on; dirty = true; }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label($"How many drops x{set.Count:0.00}", GUILayout.Width(150));
            float nc = Mathf.Round(GUILayout.HorizontalSlider(set.Count, 0f, 4f, GUILayout.Width(120), GUILayout.Height(20)) * 20f) / 20f;
            if (Mathf.Abs(nc - set.Count) > 0.001f) { set.Count = nc; dirty = true; }
            GUILayout.Label($"Mine vs built-in {set.Mix * 100f:0}%", GUILayout.Width(140));
            float nm = Mathf.Round(GUILayout.HorizontalSlider(set.Mix, 0f, 1f, GUILayout.Width(100), GUILayout.Height(20)) * 20f) / 20f;
            if (Mathf.Abs(nm - set.Mix) > 0.001f) { set.Mix = nm; dirty = true; }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            var c0 = GUI.backgroundColor; if (FlightPaths.Drawing) GUI.backgroundColor = new Color(1f, 0.45f, 0.45f);
            if (GUILayout.Button(FlightPaths.Drawing ? $"Drawing ON ({Plugin.PathDrawKey.Value} stops)" : $"Draw in the room ({Plugin.PathDrawKey.Value})", GUILayout.Height(30)))
            { if (!FlightPaths.Drawing) { FlightPaths.Toggle(); Show(false); } else FlightPaths.Toggle(); }
            GUI.backgroundColor = c0;
            if (GUILayout.Button("Add one straight on", GUILayout.Height(30))) { set.Paths.Add(new FlightPaths.FPath { Pitch = 10f, Speed = 4f }); set.On = true; dirty = true; }
            if (GUILayout.Button("Reset this kind", GUILayout.Height(30))) { set.Paths.Clear(); set.Count = 1f; set.Mix = 1f; dirty = true; }
            GUILayout.EndHorizontal();
            GUILayout.Label("Draw: hit the lines dummy first (paths start at that hit, \"straight on\" = that shot's way), then aim where the drops should land and click. Paths are kept relative to the shot, so they work for hits from any side, in raids too.", sHelp);

            GUILayout.BeginHorizontal();
            GUILayout.Label("Scatter", GUILayout.Width(52));
            foreach (var pr in FlightPaths.Presets) if (GUILayout.Button(pr, GUILayout.Height(24))) { FlightPaths.ApplyPreset(set, pr); dirty = true; }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Random", GUILayout.Width(52));
            if (GUILayout.Button("Shake a little", GUILayout.Height(24))) { FlightPaths.Shake(set, 0.4f); dirty = true; }
            if (GUILayout.Button("Shake a lot", GUILayout.Height(24))) { FlightPaths.Shake(set, 1f); dirty = true; }
            if (GUILayout.Button("+4 scattered round", GUILayout.Height(24))) { FlightPaths.Spread(set, 4); dirty = true; }
            GUILayout.EndHorizontal();

            pathScroll = GUILayout.BeginScrollView(pathScroll);
            int del = -1;
            for (int i = 0; i < set.Paths.Count; i++)
            {
                var p = set.Paths[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label($"#{i + 1}", sHead, GUILayout.Width(28));
                dirty |= PathSlider("turn", ref p.Yaw, -180f, 180f, 1f, "0");
                dirty |= PathSlider("up", ref p.Pitch, -89f, 89f, 1f, "0");
                dirty |= PathSlider("m/s", ref p.Speed, 0.3f, 25f, 0.05f, "0.0");
                if (GUILayout.Button("x", GUILayout.Width(22))) del = i;
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
                GUILayout.Space(32);
                dirty |= PathSlider("scatter°", ref p.Cone, 0f, 90f, 1f, "0");
                dirty |= PathSlider("speed ±", ref p.Var, 0f, 1f, 0.01f, "0.00");
                dirty |= PathSlider("share", ref p.Share, 0f, 3f, 0.05f, "0.00");
                GUILayout.EndHorizontal();
            }
            if (del >= 0) { set.Paths.RemoveAt(del); dirty = true; }
            if (set.Paths.Count == 0) GUILayout.Label("No paths for this kind yet: its drops fly the built-in way.", sSmall);
            GUILayout.EndScrollView();
            if (dirty) SetPaths(FlightPaths.Changed());
        }

        static bool PathSlider(string name, ref float v, float min, float max, float step, string fmt)
        {
            GUILayout.Label($"{name} {v.ToString(fmt)}", sSmall, GUILayout.Width(80));
            float n = GUILayout.HorizontalSlider(v, min, max, GUILayout.Width(66), GUILayout.Height(18));
            n = Mathf.Round(n / step) * step;
            if (Mathf.Abs(n - v) < step * 0.5f) return false;
            v = n; return true;
        }
    }
}
