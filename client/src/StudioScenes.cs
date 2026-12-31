using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static partial class Designer
    {
        internal sealed class Scene
        {
            public string Id, Title, Watch; public bool Body, Split, Kill; public string Cal = "Caliber545x39";
            public EBodyPartColliderType Part = EBodyPartColliderType.RibcageUp;
            public float Yaw, Pitch, Dist, Yaw2, Pitch2, Dist2; public Vector3 Off;
            public float Again;
        }
        static readonly Scene[] scenes =
        {
            new Scene { Id = "hole_chest", Title = "Bullet holes, chest", Watch = "Left: where the bullet goes in. Right: where it comes out.", Body = true, Split = true, Yaw = -14, Pitch = 4, Dist = 0.58f, Yaw2 = 166, Pitch2 = 4, Dist2 = 0.62f },
            new Scene { Id = "hole_repeat", Title = "Several shots on one spot", Watch = "Five shots land on the same spot. Left: front. Right: back.", Body = true, Split = true, Yaw = -14, Pitch = 4, Dist = 0.58f, Yaw2 = 166, Pitch2 = 4, Dist2 = 0.62f },
            new Scene { Id = "hole_belly", Title = "Several shots in the belly", Watch = "Eight shots land on the belly. Left: front. Right: back.", Body = true, Split = true, Part = EBodyPartColliderType.RibcageLow, Yaw = 32, Pitch = 24, Dist = 0.8f, Yaw2 = 166, Pitch2 = 4, Dist2 = 0.85f },
            new Scene { Id = "head_small", Title = "Head shot, small round", Watch = "Left: where the bullet goes in. Right: the other side.", Body = true, Split = true, Part = EBodyPartColliderType.HeadCommon, Cal = "Caliber9x19PARA", Yaw = -18, Pitch = 3, Dist = 0.62f, Yaw2 = 160, Pitch2 = 3, Dist2 = 0.62f },
            new Scene { Id = "head_kill", Title = "Head shot, killing round", Watch = "A big round kills with a head shot. Watch the head, the pieces and the blood behind.", Body = true, Kill = true, Part = EBodyPartColliderType.HeadCommon, Cal = "Caliber86x70", Yaw = -38, Pitch = 16, Dist = 2.0f, Off = new Vector3(0, -0.25f, 0.4f) },
            new Scene { Id = "limb_shot", Title = "Shot in the leg", Watch = "Left: where the bullet goes in. Right: where it comes out.", Body = true, Split = true, Part = EBodyPartColliderType.RightThigh, Yaw = -14, Pitch = 6, Dist = 0.58f, Yaw2 = 166, Pitch2 = 6, Dist2 = 0.62f },
            new Scene { Id = "limb_off", Title = "Leg shot off", Watch = "The leg of a dead body is shot until it comes off.", Body = true, Part = EBodyPartColliderType.RightThigh, Cal = "Caliber762x54R", Yaw = -30, Pitch = 22, Dist = 2.4f },
            new Scene { Id = "blast", Title = "Explosion", Watch = "A grenade goes off beside the dummy.", Body = true, Kill = true, Yaw = -30, Pitch = 24, Dist = 2.8f, Off = new Vector3(0, -0.5f, 0.3f) },
            new Scene { Id = "kill_fall", Title = "Killed by a shot", Watch = "The shot kills. Watch how the body is pushed and falls.", Body = true, Kill = true, Cal = "Caliber762x54R", Yaw = -50, Pitch = 18, Dist = 3.0f, Off = new Vector3(0, -0.45f, 0.4f) },
            new Scene { Id = "body_bleed", Title = "Bleeding", Watch = "A living dummy is hit. Watch the blood soak in, run down and drip.", Body = true, Yaw = -18, Pitch = 8, Dist = 1.45f, Off = new Vector3(0, -0.25f, 0) },
            new Scene { Id = "pool", Title = "Blood pool", Watch = "A pool as it lies under a dead body, at its full size.", Yaw = 0, Pitch = 52, Dist = 3.3f },
            new Scene { Id = "flow_stairs", Title = "A pool at the top of the stairs", Watch = "A large pool spreads until it goes over the edge (played faster than in a raid).", Yaw = 28, Pitch = 24, Dist = 2.7f },
            new Scene { Id = "flow_bench", Title = "A pool on a bench", Watch = "A large pool on a bench goes over the edge and drips to the floor (played faster than in a raid).", Yaw = 26, Pitch = 16, Dist = 1.9f },
            new Scene { Id = "flow_rail", Title = "Blood by a railway sleeper", Watch = "A pool on uneven gravel and over a slab with slanted sides.", Yaw = 30, Pitch = 34, Dist = 2.3f },
            new Scene { Id = "flow_crate", Title = "Blood down a crate", Watch = "A shot's blood runs down a crate, over its battens and onto the floor (played faster than in a raid).", Yaw = -72, Pitch = 16, Dist = 1.35f },
            new Scene { Id = "wall_splat", Title = "Blood on the wall behind a hit", Watch = "One hit's blood flies at a wall one metre behind.", Yaw = -90, Pitch = 9, Dist = 2.5f },
            new Scene { Id = "wall_runs", Title = "Blood running down a wall", Watch = "Fresh splats run down the wall (played faster than in a raid).", Yaw = -90, Pitch = 4, Dist = 1.5f },
            new Scene { Id = "ceiling", Title = "Blood on the ceiling", Watch = "Blood hits the ceiling and drips onto the floor.", Yaw = -20, Pitch = -24, Dist = 2.4f },
            new Scene { Id = "drips", Title = "Blood drip trail", Watch = "The drops someone bleeding leaves behind while walking.", Yaw = 0, Pitch = 52, Dist = 1.35f },
            new Scene { Id = "footprints", Title = "Bloody footprints", Watch = "Someone walks out of a pool.", Yaw = 0, Pitch = 50, Dist = 3.0f },
            new Scene { Id = "drag", Title = "Drag marks", Watch = "A body was dragged out of its pool.", Yaw = 0, Pitch = 50, Dist = 3.3f },
            new Scene { Id = "mist", Title = "Blood in the air", Watch = "The blood of a hit, in slow motion, again and again.", Yaw = -78, Pitch = 6, Dist = 1.2f, Again = 0.45f },
            new Scene { Id = "colour", Title = "Blood colour", Watch = "A pool, a splat and runs side by side.", Yaw = -62, Pitch = 24, Dist = 2.9f },
        };
        static Scene SceneOf(string id) { foreach (var s in scenes) if (s.Id == id) return s; return null; }

        static Scene scene; static string sceneKey = "";
        static float wantAt = -1f, madeAt = -99f, nextLive; static bool autoPreview = true, slow, growPool, showLines;
        static int sSeed = 7; static string sBullet;
        static Vector3 look, look2; static bool lookSet;
        static float cYaw, cPitch, cDist, cYaw2, cPitch2, cDist2;
        static bool wide;
        internal static bool Simple => Open && Plugin.NewMenu != null && Plugin.NewMenu.Value;
        internal static bool HideLines => Simple && !showLines;
        internal static bool Two => Simple && scene != null && scene.Split && !wide && lookSet;

        static void Preview(string key, bool dragging)
        {
            if (scene == null || !Range.Active) return;
            sceneKey = key ?? "";
            if (!autoPreview) return;
            float now = Time.unscaledTime;
            if (scene.Id == "pool" || scene.Id == "drag" || scene.Id == "footprints" || scene.Id == "drips") { if (now >= nextLive) { nextLive = now + 0.09f; wantAt = now; } else wantAt = nextLive; }
            else wantAt = now + (dragging ? 0.45f : 0.12f);
        }
        static void SetScene(string id, bool force = false)
        {
            var s = SceneOf(id); if (s == null || (s == scene && !force)) return;
            StopPeek(); queue.Clear(); Dummy.KillNext = false;
            Spray.RunRush = 1f; scene = s; wide = false; lookSet = false; holeIn = holeOut = 0f; growPool = false; compare = 0;
            cYaw = s.Yaw; cPitch = s.Pitch; cDist = s.Dist; cYaw2 = s.Yaw2; cPitch2 = s.Pitch2; cDist2 = s.Dist2; lineSeen = false;
            SideCam(); picking = false;
            Slow(s.Again > 0f);
            wantAt = Time.unscaledTime + 0.05f;
        }
        static void Slow(bool on) { slow = on; SetSpeed(on ? 0.25f : 1f); }

        static void SceneTick()
        {
            float now = Time.unscaledTime;
            if (peekEnd > 0f && now >= peekEnd) StopPeek();
            if (!Range.Active || !TestRoom.Built || scene == null) return;
            for (int i = 0; i < queue.Count; i++)
                if (now >= queue[i].at) { var a = queue[i].a; queue.RemoveAt(i--); try { a(); } catch (Exception e) { info = e.Message; Plugin.Log.LogWarning("[Blood & Gore] preview step: " + e); } }
            if (scene.Again > 0f && wantAt < 0f && now - madeAt > scene.Again / Mathf.Max(0.1f, timeScale)) wantAt = now;
            if (wantAt >= 0f && now >= wantAt && same && scene.Body && !shootNow) { if (AimCam()) wantAt = -1f; }
            else if (wantAt >= 0f && now >= wantAt)
            {
                try { if (Make()) { wantAt = -1f; madeAt = now; shootNow = false; } }
                catch (Exception e) { wantAt = -1f; shootNow = false; info = e.Message; Plugin.Log.LogWarning("[Blood & Gore] preview: " + e); }
            }
            Follow();
            Measure();
        }

        internal static bool RailTop;
        static bool Make()
        {
            var s = scene;
            if (!s.Body)
            {
                queue.Clear(); lookSet = false;
                WipeBlood(); TestRoom.Props(s.Id.StartsWith("flow_") ? s.Id : "");
                UnityEngine.Random.InitState(sSeed);
                try { InCal(() => World_(s, 0f)); } finally { UnityEngine.Random.InitState(Environment.TickCount); }
                TestRoom.HasShot = false;
                return true;
            }
            TestRoom.Props("");
            if (same && Dummy.P != null) { if (!Dummy.ReadyAt(Dummy.Target)) return false; queue.Clear(); BodyScene(s); return true; }
            int t = -1;
            for (int k = 0; k < Dummy.Count; k++) { int i = (Dummy.Target + 1 + k) % Dummy.Count; if (FreshAt(i)) { t = i; break; } }
            if (t < 0)
            {
                for (int i = 0; i < Dummy.Count; i++) if (Dummy.Ps[i] != null && (Dummy.DirtyA[i] || !Dummy.AliveAt(i)) && (i != Dummy.Target || Dummy.Count == 1)) Dummy.RemoveAt(i);
                return false;
            }
            int old = Dummy.Target; Dummy.Target = t; queue.Clear(); Dummy.KillNext = false; holeIn = holeOut = 0f;
            TestRoom.ClearBlood();
            if (old != t && Dummy.Ps[old] != null && (Dummy.DirtyA[old] || !Dummy.AliveAt(old))) Dummy.RemoveAt(old);
            BodyScene(s);
            return true;
        }
        static bool FreshAt(int i) => Dummy.Ps[i] != null && !Dummy.DirtyA[i] && Dummy.AliveAt(i) && Dummy.ReadyAt(i);
        static void WipeBlood()
        {
            Spray.Reset(); Spray.ForgetRuns(); Artery.Reset(); NeckSoak.Clear(); Footprints.Clear();
            World.ClearIn(TestRoom.Box); TestRoom.Clear();
        }

        static bool FloorAt(Vector3 p, out RaycastHit h) => Physics.Raycast(p + Vector3.up * 1.2f, Vector3.down, out h, 3f, Spray.WorldMask, QueryTriggerInteraction.Ignore);
        static bool WallAt(float z, float y, out RaycastHit h) => Physics.Raycast(TestRoom.O + new Vector3(0f, y, z), Vector3.left, out h, 6f, Spray.WorldMask, QueryTriggerInteraction.Ignore);
        static void World_(Scene s, float side)
        {
            Spray.SameSeed = sSeed; Spray.RunRush = 1f;
            Vector3 O = TestRoom.O; var mid = O + new Vector3(side, 0f, 0.7f);
            switch (s.Id)
            {
                case "pool":
                    {
                        if (!FloorAt(mid, out var h)) break;
                        float r = 0.42f * Plugin.PoolSize.Value; Look(h.point); poolAcross = 0f;
                        if (!Plugin.Enabled.Value || !Plugin.Pools.Value) break;
                        bool timed = growPool || sceneKey == "Pool growth seconds" || sceneKey == "Flow speed";
                        Spray.PreviewBack = timed ? 0f : 600f;
                        try { Spray.Pool(h.point, h.normal, r, true, null); } finally { Spray.PreviewBack = 0f; }
                        poolAcross = r * 2f;
                        if (compare == 0 && r > 1.2f) cDist = Mathf.Max(cDist, Mathf.Min(r * 2.9f, 6f));
                        break;
                    }
                case "flow_stairs":
                case "flow_bench":
                    {
                        bool bench = s.Id == "flow_bench"; Vector3 at = O + (bench ? new Vector3(0.05f, 0f, -0.93f) : new Vector3(0.05f, 0f, -0.62f));
                        Look(O + (bench ? new Vector3(0f, 0.3f, -0.95f) : new Vector3(0f, 0.42f, -1.15f)));
                        if (!Plugin.Enabled.Value || !Plugin.Pools.Value || !FloorAt(at, out var h)) break;
                        var pl = Spray.Pool(h.point, h.normal, (bench ? 0.42f : 0.85f) * Plugin.PoolSize.Value, true, null);
                        if (pl != null && pl.Shader) Spray.Quicken(pl, 2.6f);
                        break;
                    }
                case "flow_rail":
                    {
                        Look(O + new Vector3(0f, 0.15f, -0.9f));
                        Vector3 at = O + (RailTop ? new Vector3(-0.25f, 0f, -0.9f) : new Vector3(0.35f, 0f, -0.35f));
                        if (!Plugin.Enabled.Value || !FloorAt(at, out var h)) break;
                        var pl = Spray.Pool(h.point, h.normal, (RailTop ? 0.4f : 0.6f) * Plugin.PoolSize.Value, true, null);
                        if (pl != null && pl.Shader) { Spray.Quicken(pl, 2.6f); Plugin.Log.LogInfo($"[MenuTest] rail pool: normal {pl.N}, uneven {pl.Off * 100f:0.0} cm, fitted {Spray.PoolsFitted}"); }
                        break;
                    }
                case "flow_crate":
                    {
                        Vector3 hit = O + new Vector3(-2.8f, 0.9f, 0.7f), from = hit + Vector3.right * 0.6f, dir = Vector3.left;
                        Spray.RunRush = 3f / Mathf.Clamp(Plugin.WallRunSpeed.Value * Plugin.FlowSpeed.Value, 0.03f, 3f);
                        Look(hit + new Vector3(0.1f, -0.38f, 0f)); if (!Plugin.Enabled.Value) break;
                        Spray.Burst(from, dir, 0.9f, 1f, null); Spray.Burst(from + Vector3.forward * 0.25f, (dir + Vector3.forward * 0.15f).normalized, 0.7f, 1f, null); Spray.Burst(from - Vector3.forward * 0.25f, (dir - Vector3.forward * 0.15f).normalized, 0.7f, 1f, null);
                        break;
                    }
                case "drag":
                    {
                        if (!FloorAt(mid + new Vector3(-1.5f, 0f, 0f), out var h)) break;
                        Spray.PreviewBack = 600f; try { Spray.Pool(h.point, h.normal, 0.35f * Plugin.PoolSize.Value, true, null); } finally { Spray.PreviewBack = 0f; }
                        float wet = 1f, trail = 0f, seed = 31f; Vector3 a = h.point;
                        for (int i = 0; i < 16 && wet > 0.08f; i++)
                        {
                            Vector3 b = a + new Vector3(0.32f, 0f, Mathf.Sin(i * 0.5f) * 0.03f); if (b.x > O.x + 3.2f) break;
                            float wb = wet * Mathf.Exp(-0.32f / (2.5f * Mathf.Max(0.05f, Plugin.DragLength.Value))), w = 0.12f * (0.55f + 0.75f * wet) * 2.2f;
                            if (Plugin.PoolsFollow.Value) { if (Plugin.DragStreaks.Value) Spray.DragMark(a, b, Vector3.up, w, wet, wb, trail + 0.16f, seed); else Spray.Smear(a, b, Vector3.up, w); }
                            trail += 0.32f; wet = wb; a = b;
                        }
                        Look(O + new Vector3(side + 0.1f, 0f, 0.7f)); break;
                    }
                case "footprints":
                    {
                        if (!FloorAt(mid + new Vector3(-1.4f, 0f, 0f), out var h)) break;
                        Spray.PreviewBack = 600f; try { Spray.Pool(h.point, h.normal, 0.4f * Plugin.PoolSize.Value, true, null); } finally { Spray.PreviewBack = 0f; }
                        if (Plugin.Footprints.Value) Footprints.PreviewWalk(h.point + Vector3.right * 0.35f, Vector3.right, O.x + 3.2f);
                        Look(O + new Vector3(side + 0.1f, 0f, 0.7f)); break;
                    }
                case "drips":
                    {
                        if (Plugin.Drips.Value && Plugin.DripRate.Value > 0f)
                        {
                            float x = -1.9f;
                            for (int i = 0; i < 80 && x < 2f; i++)
                            {
                                x += 0.7f * UnityEngine.Random.Range(0.25f, 0.6f) / Plugin.DripRate.Value;
                                var off = UnityEngine.Random.insideUnitCircle * (0.05f + Plugin.DripSpread.Value);
                                if (FloorAt(mid + new Vector3(x + off.x, 0f, off.y), out var h)) Spray.Drop(h.point, h.normal, UnityEngine.Random.Range(0.012f, 0.024f) * 1.1f * Plugin.DripSize.Value, 0.02f);
                            }
                        }
                        Look(mid); break;
                    }
                case "wall_splat":
                case "wall_runs":
                case "colour":
                    {
                        bool runs = s.Id == "wall_runs", col = s.Id == "colour";
                        if (!WallAt(0.7f + side, runs ? 2.0f : 1.45f, out var h)) break;
                        Spray.RunRush = !runs ? 1f : sceneKey == "Wall run speed" || sceneKey == "Flow speed" ? 8f : 3f / Mathf.Clamp(Plugin.WallRunSpeed.Value * Plugin.FlowSpeed.Value, 0.03f, 3f);
                        Vector3 from = h.point + Vector3.right * (runs ? 0.6f : 1f), dir = Vector3.left;
                        Look(col ? new Vector3(h.point.x + 0.4f, O.y + 0.7f, O.z + 0.9f + side) : runs ? h.point - Vector3.up * 0.3f : h.point + new Vector3(0.35f, -0.4f, 0f));
                        if (!Plugin.Enabled.Value) break;
                        if (Plugin.Spray.Value || Plugin.Behind.Value) Spray.Burst(from, dir, 0.9f, 1f, null); Spray.GameBehind(from, dir, 0.9f);
                        if (runs) { Spray.Burst(from + Vector3.forward * 0.45f, (dir + Vector3.forward * 0.25f).normalized, 0.7f, 1f, null); Spray.Burst(from - Vector3.forward * 0.45f, (dir - Vector3.forward * 0.25f + Vector3.up * 0.15f).normalized, 0.7f, 1f, null); }
                        else { Spray.OwnExitSpray(from, dir, 0.9f, 1f, null, null); Spray.Under(from, dir, 0.9f, 1f, null); Spray.AllRound(from, Vector3.right, 0.9f, 1f, null); }
                        if (col && Plugin.Pools.Value && FloorAt(new Vector3(h.point.x + 1.0f, O.y, O.z + 1.3f), out var f)) { Spray.PreviewBack = 600f; try { Spray.Pool(f.point, f.normal, 0.35f * Plugin.PoolSize.Value, true, null); } finally { Spray.PreviewBack = 0f; } }
                        break;
                    }
                case "ceiling":
                    {
                        Vector3 from = mid + Vector3.up * 2.5f, dir = new Vector3(0.12f, 1f, 0.1f).normalized;
                        Spray.Burst(from, dir, 1f, 1f, null); Spray.OwnExitSpray(from, dir, 1f, 1f, null, null);
                        Look(mid + Vector3.up * 2.5f); break;
                    }
                case "mist":
                    {
                        Vector3 hp = mid + new Vector3(0f, 1.35f, 0f), dir = Vector3.forward, ep = hp + dir * 0.24f; const float e = 0.9f;
                        Spray.Squirt(hp, -dir, dir, e, 1f, null); Squib.Burst(hp, -dir * 0.88f, 0.6f, false); Spray.AllRound(hp, -dir, e, 1f, null);
                        Spray.Burst(ep, dir, e, 1f, null); Spray.OwnExitSpray(ep, dir, e, 1f, null, null); Squib.Burst(ep, dir, 1f, true);
                        if (Plugin.OpenPlumeExits.Value > 0f) Spray.OpenPlume(ep, dir, 1f, null, false);
                        Look(hp + new Vector3(0f, -0.1f, 0.35f)); break;
                    }
            }
        }

        static void BodyScene(Scene s)
        {
            Dummy.LoadRounds();
            if (Dummy.Rounds.Count == 0) { info = "The game's ammunition is not loaded yet"; return; }
            string cal = CurCal; roundIx = Dummy.IndexOf(cal); roundsMapped = true;
            UnityEngine.Random.InitState(sSeed); Spray.SameSeed = sSeed;
            TestRoom.Clear(); TestRoom.StartHit();
            var part = PartOf(s); bool kill = Kills(s);
            if (shotPart < 0 && s.Id == "body_bleed" && sceneKey.StartsWith("Arterial")) part = EBodyPartColliderType.NeckFront;
            var c = Dummy.Part(part); Vector3 aim = c != null ? c.bounds.center : TestRoom.Stand + Vector3.up * 1.2f, from0 = TestRoom.MuzzleFor(aim); if (UsePick && PickAim(out var pa, out var pf)) { aim = pa; from0 = pf; }
            Look(aim + s.Off, aim); shotDir = (aim - from0).normalized;
            Dummy.Dirty = true;
            void One(EBodyPartColliderType p) { UnityEngine.Random.InitState(sSeed + queue.Count); var e = ShootAt(p); TestRoom.HasShot = false; if (e != null) info = e; }
            void Dead(Action then) { if (!Dummy.Alive) { then(); return; } Dummy.KillPlain(); After(1.9f / Mathf.Max(0.25f, timeScale), then); }
            Dummy.KillNext = kill; if (s.Id != "blast") After(s.Id == "hole_repeat" || s.Id == "hole_belly" ? 2.5f : 0.8f, () => Dummy.KillNext = false);
            switch (s.Id)
            {
                case "hole_chest": case "limb_shot": case "head_small": case "body_bleed": One(part); break;
                case "hole_repeat": for (int i = 0; i < 5; i++) After(0.05f + 0.3f * i, () => One(part)); break;
                case "hole_belly": for (int i = 0; i < 8; i++) After(0.05f + 0.25f * i, () => One(part)); break;
                case "head_kill": case "kill_fall": One(part); break;
                case "limb_off":
                    Dead(() =>
                    {
                        FollowPart(part);
                        for (int i = 0; i < 15; i++)
                        {
                            float off = ((i * 2) % 5 - 2) * 0.03f;
                            After(0.2f * i, () =>
                            {
                                var lc = Dummy.Part(part); if (lc == null) return;
                                Vector3 at = lc.bounds.center, from = TestRoom.MuzzleFor(at), along = lc.transform.right;
                                var side = Vector3.Cross(along, (at - from).normalized); if (side.sqrMagnitude < 0.05f) side = Vector3.Cross(Vector3.up, (at - from).normalized);
                                UnityEngine.Random.InitState(sSeed + queue.Count); var e = Dummy.Shoot(roundIx, LoadIx, from, at + side.normalized * off); if (e != null) info = e;
                            });
                        }
                    });
                    break;
                case "blast":
                    {
                        Vector3 at = TestRoom.Stand + new Vector3(0.5f, 0.15f, -0.6f);
                        var e = Dummy.Blast(at); if (e != null) info = e;
                        if (kill) After(0.5f, () => Dummy.BlastFinish(at)); After(0.8f, () => Dummy.KillNext = false); break;
                    }
            }
        }
        static float partAt; static Collider partC;
        static void Follow()
        {
            if (!scene.Body || scene.Split || !lookSet || Dummy.P == null || Dummy.AliveAt(Dummy.Target)) { partC = null; return; }
            if (partC == null) { if (Time.unscaledTime < partAt) return; partAt = Time.unscaledTime + 0.4f; partC = Dummy.Part(PartOf(scene)); if (partC == null) partC = Dummy.Part(EBodyPartColliderType.RibcageUp); if (partC == null) return; }
            look = Vector3.Lerp(look, partC.bounds.center + Vector3.up * 0.15f, 1f - Mathf.Exp(-2.5f * Time.unscaledDeltaTime));
        }
        static Vector3 shotDir;
        static bool AimCam()
        {
            if (scene == null || !scene.Body) return true; var c = Dummy.P != null ? Dummy.Part(PartOf(scene)) : null; if (c == null) return false;
            Vector3 a = c.bounds.center, f = TestRoom.MuzzleFor(a); if (UsePick && PickAim(out var pa, out var pf)) { a = pa; f = pf; } Look(a + scene.Off, a); shotDir = (a - f).normalized; return true;
        }
        static void FollowPart(EBodyPartColliderType part) { var c = Dummy.Part(part); if (c != null) Look(c.bounds.center + Vector3.up * 0.1f); }

        static void Look(Vector3 a, Vector3? b = null) { look = a; look2 = b ?? a; if (scene.Split) look = look2; lookSet = true; }
        internal static void Pose(int which)
        {
            if (!Simple || !lookSet || scene == null) return;
            bool b = which == 1;
            TestRoom.Yaw = b ? cYaw2 : cYaw; TestRoom.Pitch = b ? cPitch2 : cPitch; TestRoom.Dist = b ? cDist2 : wide ? 2.6f : cDist;
            TestRoom.Focus = (b ? look2 : look) - (TestRoom.Stand - new Vector3(0f, 0.05f, 0f));
            TestRoom.PlaceCam();
            var t = TestRoom.Cam.transform; camP[which] = t.position; camR[which] = t.rotation; camT[which] = Mathf.Tan(TestRoom.Cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        }
        static readonly Vector3[] camP = new Vector3[2]; static readonly Quaternion[] camR = { Quaternion.identity, Quaternion.identity }; static readonly float[] camT = { 0.5f, 0.5f };
        static bool OnPicture(int which, Rect r, Vector3 w, out Vector2 at, out float pixelsPerMetre)
        {
            Vector3 l = Quaternion.Inverse(camR[which]) * (w - camP[which]); at = default; pixelsPerMetre = 0f;
            if (l.z < 0.05f) return false;
            const float aspect = 1280f / 800f; float half = Mathf.Max(r.height * 0.5f, r.width * 0.5f / aspect);
            pixelsPerMetre = half / (l.z * camT[which]);
            at = new Vector2(r.center.x + l.x * pixelsPerMetre, r.center.y - l.y * pixelsPerMetre);
            return at.x >= r.x && at.x <= r.xMax && at.y >= r.y && at.y <= r.yMax;
        }

        static float holeIn, holeOut, poolAcross, nextMeasure; static Vector3 atIn, atOut; static int holeCount;
        static float Drawn(float r) => Mode != 'P' && r < 0.03f && Atsuko.Gore.Plugin.CutHoleScale != null && !Atsuko.Gore.Plugin.New ? r * Atsuko.Gore.Plugin.CutHoleScale.Value : r;
        static bool lineSeen;
        static void LineCam()
        {
            var d = (atOut - atIn).normalized; if (d.sqrMagnitude < 0.5f) return; cYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg; cPitch = -Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg; cYaw2 = cYaw + 180f; cPitch2 = -cPitch; look = look2 = (atIn + atOut) * 0.5f;
        }
        static void Measure()
        {
            if (!scene.Body || Time.unscaledTime < nextMeasure) return;
            nextMeasure = Time.unscaledTime + 0.2f; holeCount = 0; holeIn = holeOut = 0f;
            var p = Dummy.P; if (p == null || !Dummy.Dirty) return;
            var b = Atsuko.Gore.Cutter.Get(p); if (b == null) return;
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var h in b.Holes)
            {
                if (h.bone == null) continue;
                Vector3 w = Fast_(h.bone, h.local); float k = Vector3.Dot(w - look2, shotDir); holeCount++;
                if (k < lo) { lo = k; holeIn = Drawn(h.r) * 2f; atIn = w; }
                if (k > hi) { hi = k; holeOut = Drawn(h.r) * 2f; atOut = w; }
            }
            if (hi - lo < 0.06f) holeOut = 0f;
            else if (scene.Split && sceneKey.Contains("clean hole through") && Time.unscaledTime - madeAt > 0.7f) { if (!lineSeen) { lineSeen = true; LineCam(); } }
            if (!sceneKey.Contains("clean hole through")) lineSeen = false;
        }
        static bool HolesNow(out float into, out float outof)
        {
            into = outof = 0f; if (!HasMode("VSM", Mode)) return false;
            Dummy.LoadRounds(); if (Dummy.Rounds.Count == 0) return false;
            var a = Dummy.Load(Dummy.IndexOf(CurCal), LoadOf(CurCal)); if (a == null) return false; if (CalMods.Total(CurCal) > 0) CalMods.Enter(CurCal); try {
            float J = 0.5f * a.BulletMassGram * 0.001f * a.InitialSpeed * a.InitialSpeed, st = 0.92f * Atsuko.Gore.Shots.Punch(J, 0.92f);
            int pellets = Mathf.Max(1, a.ProjectileCount);
            float r = Atsuko.Gore.Plugin.HoleR(st);
            if (Mode == 'V') r *= Atsuko.Gore.VoxBody.Wide(J, pellets, IsLimb(PartOf(scene)));
            into = Drawn(r) * 2f; outof = Drawn(r * Atsuko.Gore.Plugin.ExitMul(st)) * 2f; return true; } finally { CalMods.Done(); }
        }

        static ConfigEntryBase peekE; static object peekOld; static float peekEnd; static string peekText = "";
        static void Temp(ConfigEntryBase e, object v)
        {
            var cf = Plugin.Cfg; bool save = cf != null && cf.SaveOnConfigSet;
            try { if (cf != null) cf.SaveOnConfigSet = false; e.BoxedValue = v; } finally { if (cf != null) cf.SaveOnConfigSet = save; }
        }
        static void Peek(ConfigEntryBase e, object v, string word)
        {
            StopPeek(); SaveSoon(true);
            peekE = null; peekOld = Now_(e); peekE = e; peekEnd = Time.unscaledTime + (scene != null && scene.Body ? 6f : 3.5f); peekText = word;
            Try_(e, v); if (scene != null) { sceneKey = e.Definition.Key; wantAt = Time.unscaledTime; }
        }
        static void StopPeek()
        {
            if (peekE == null) return;
            var e = peekE; peekE = null; peekEnd = -1f; Untry_(e, peekOld);
            if (scene != null && Open) wantAt = Time.unscaledTime;
        }
        static int compare; static readonly string[] cmpSay = { "", "", "" }; static string cmpLo = "", cmpHi = "", cmpKey = ""; static readonly Vector3[] cmpAt = new Vector3[3];
        static bool CanCompare => scene != null && (scene.Id == "pool" || scene.Id == "wall_splat" || scene.Id == "wall_runs");
        static void Compare(ConfigEntryBase e, object lo, object hi, string wLo, string wHi)
        {
            if (!CanCompare || e == null || !Range.Active) return;
            StopPeek(); SaveSoon(true); queue.Clear(); WipeBlood(); compare = 1; cmpLo = wLo; cmpHi = wHi; cmpKey = e.Definition.Key; sceneKey = cmpKey; wantAt = -1f;
            object mine = Now_(e); string V_(object v) => v is float f ? Unit(e, f, Convert.ToSingle(hi)) : v + ""; cmpSay[0] = V_(lo); cmpSay[1] = V_(mine); cmpSay[2] = V_(hi); bool wall = scene.Id != "pool"; float gap = wall ? 1.55f : 1.75f, wait = wall ? 1.3f : 0.02f;
            peekE = e; peekOld = mine; peekEnd = Time.unscaledTime + wait * 3f + 1.5f; peekText = "";
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                After(wait * k + 0.01f, () =>
                {
                    Try_(e, k == 0 ? lo : k == 1 ? mine : hi); UnityEngine.Random.InitState(sSeed); InCal(() => World_(scene, (k - 1) * gap)); cmpAt[k] = look;
                    look = wall ? new Vector3(look.x, look.y, TestRoom.O.z + 0.7f) : TestRoom.O + new Vector3(0f, 0f, 0.7f); cDist = wall ? 4.2f : 4.6f;
                });
            }
            After(wait * 3f, () => { Untry_(e, mine); peekE = null; peekEnd = -1f; compare = 2; });
        }
        static void PeekOff() { if (peekE == null) return; if (compare == 1) EndCompare(); else StopPeek(); }
        static void EndCompare() { if (compare == 0) return; if (peekE != null) StopPeek(); compare = 0; queue.Clear(); if (scene != null) { cDist = scene.Dist; wantAt = Time.unscaledTime; } }
    }
}
