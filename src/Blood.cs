using System;
using System.Collections.Generic;
using System.Diagnostics;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.CameraControl;
using Systems.Effects;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class Blood
    {
        static Effects fx;
        static bool worldOk, bodyOk;
        static readonly HashSet<(Shot, Vector3)> seen = new HashSet<(Shot, Vector3)>()   /* 1.0.83: + hit point: the game's shot pool hands one Shot object to several hits in a frame (mod guns) */;
        static int seenFrame;
        static readonly Dictionary<string, int> faults = new Dictionary<string, int>();
        static readonly Stopwatch sw = new Stopwatch();
        static double msSum, msMax, prevMs;   // 1.2.91.47 prevMs: hitch log
        static int lastGc, hitchLines; static long lastHeapH; static float nextHitchReset;
        static readonly string[] partNames = { "bodies", "arteries", "gushes", "spray+landings", "gush ribbons", "drops in air", "wound bursts", "mist", "splashes", "body paint", "upload", "corpse detail" };
        static readonly double[] partSum = new double[12], partMax = new double[12];
        // 1.2.73 (user: 226 MB of garbage in 30 s under heavy fire): memory made by each part, written in the [Alloc] line
        static readonly string[] allocNames = { "bodies", "arteries", "gushes", "spray", "gush ribbons", "drops in air", "wound bursts", "mist", "splashes", "body paint", "upload+range+designer", "corpse detail", "neck soak", "other (setup, report, census)",
            "range: watch", "range: room + lines", "range: dummies", "range: flight paths", "range: game patrol", "range: rest", "hit designer", "world upload" };   // 1.2.91.9: 14-21 split the old "upload+range+designer"
        static readonly long[] partAlloc = new long[22]; static long allocAt;
        internal static string AllocParts()
        {
            var l = new List<(long b, int i)>(); for (int i = 0; i < partAlloc.Length; i++) if (partAlloc[i] > 512 * 1024) l.Add((partAlloc[i], i));
            l.Sort((x, y) => y.b.CompareTo(x.b));
            var sb = new System.Text.StringBuilder();
            foreach (var x in l) sb.Append(sb.Length > 0 ? ", " : "").Append(allocNames[x.i]).Append(' ').Append((x.b / 1048576.0).ToString("0.0"));
            System.Array.Clear(partAlloc, 0, partAlloc.Length);
            return sb.Length > 0 ? sb.ToString() : "nothing over 0.5 MB";
        }
        internal static void AllocMark(int into) { long n = AllocMeter.Now(); if (n == 0) return; if (into >= 0 && allocAt != 0 && n > allocAt) partAlloc[into] += n - allocAt; allocAt = n; }
        static int partNow = -1;
        static double partStart;
        static void Part(int next)
        {
            double t = sw.Elapsed.TotalMilliseconds;
            AllocMark(partNow);   // 1.2.73
            if (partNow >= 0) { double d = t - partStart; partSum[partNow] += d; if (d > partMax[partNow]) partMax[partNow] = d; }
            partNow = next; partStart = t;
        }
        static string PartsLine(int frames)
        {
            var sb = new System.Text.StringBuilder("time by part, avg/most ms:");
            for (int i = 0; i < partNames.Length; i++) { sb.Append(' ').Append(partNames[i]).Append(' ').Append((partSum[i] / Math.Max(1, frames)).ToString("F3")).Append('/').Append(partMax[i].ToString("F2")).Append(i < partNames.Length - 1 ? "," : ""); partSum[i] = 0; partMax[i] = 0; }
            return sb.ToString();
        }
        static int frames, hits;
        static double fSum, fMax; static int fN, f25, f50;
        // 1.0.57: rigidbodies that are awake in the scene (ragdolls, gore pieces, loose items): the physics load
        static int AwakeBodies()
        {
            // 1.0.79: corpse parts + cut limbs only (it searched the whole scene for every rigidbody: a hitch every 30 s on big maps)
            try { return Atsuko.Gore.Ragdolls.AwakeParts(); } catch { return -1; }
        }
        static float nextReport, nextRetry, nextDrawn;
        static int drawnN, drawnGame, drawnOurs, drawnBodies;
        static int retries;
        static Vector3 cam;
        internal static double LastMs;   // 1.1.26: this mod's blood work last frame (hit designer)

        static float Rand(float a, float b) => UnityEngine.Random.Range(a, b);

        // 1.2.91.1 (JJ): the chance a hit goes through. ammo = the round's own chance (penetration, energy, punch);
        // Exit on every hit = full chance; heads at least half; then the master Exit chance (x) slider scales it.
        internal static float ExitOdds(float ammo, bool head)
        {
            float p = Plugin.ExitAlways.Value ? 1f : ammo;
            if (head) p = Mathf.Max(p, 0.5f);
            return p * Plugin.ExitChance.Value;
        }

        internal static void Fault(string where, Exception e)
        {
            faults.TryGetValue(where, out int n);
            faults[where] = ++n;
            if (n <= 3) Plugin.Log.LogError($"[BloodFlow] {where} faulted ({n}): {e}");
            else if (n == 4) Plugin.Log.LogError($"[BloodFlow] {where} keeps faulting - not logged any more");
        }

        static void Reset()
        {
            Designer.Reset();   // 1.1.25-1.1.26
            World.Clear();
            BodyPaint.Clear();
            Bodies.Reset();
            Sight.Reset();
            CorpseLod.Reset();
            Spray.Reset();
            Artery.Reset();
            fx = null; worldOk = bodyOk = false;
        }

        static Vector3 CamPos()
        {
            try { var c = CameraManager.Instance?.Camera; if (c != null) return c.transform.position; } catch { }
            var m = Camera.main;
            return m != null ? m.transform.position : Vector3.zero;
        }

        internal static void Tick()
        {
            AllocMark(-1);   // 1.2.76: start counting here (before, "other" also counted the rest of the game's frame since the last update)
            if (!Singleton<GameWorld>.Instantiated || !Singleton<Effects>.Instantiated)
            {
                if (fx != null) Reset();
                return;
            }
            var e = Singleton<Effects>.Instance;
            if (e != fx)
            {
                Reset();
                fx = e;
                Warmup.Raid(Singleton<GameWorld>.Instance);   // 1.0.80
                try { worldOk = World.Init(e); } catch (Exception ex) { Fault("world setup", ex); }
                try { bodyOk = BodyPaint.Init(e); } catch (Exception ex) { Fault("body setup", ex); }
                Warmup.Shaders();   // 1.1.2: still behind the loading / deploy screen
                retries = 0; nextRetry = Time.time + 5f;
            }
            else if ((!worldOk || !bodyOk) && retries < 6 && Time.time >= nextRetry)
            {
                // the game's decal parts may not be made yet on the first frames of a raid
                retries++; nextRetry = Time.time + 5f;
                if (!worldOk) try { worldOk = World.Init(e); } catch (Exception ex) { Fault("world setup", ex); }
                if (!bodyOk) try { bodyOk = BodyPaint.Init(e); } catch (Exception ex) { Fault("body setup", ex); }
            }
            sw.Restart();
            cam = CamPos();
            // 0.14.16: time by part (the 30 s line): which part costs what
            AllocMark(13);   // everything this frame before the parts (setup, Reset, Warmup)
            Part(0); try { Bodies.Tick(cam); } catch (Exception ex) { Fault("bodies", ex); } finally { CalMods.Done(); }
            AllocMark(0);
            try { NeckSoak.Tick(); } catch (Exception ex) { Fault("neck soak", ex); }
            AllocMark(12);
            Part(11); try { CorpseLod.Tick(Bodies.All); } catch (Exception ex) { Fault("corpse detail", ex); }   // 1.0.79: own timer
            Part(1); try { Artery.Tick(cam); } catch (Exception ex) { Fault("arteries", ex); }
            Part(2); try { Gush.Tick(cam, Time.deltaTime); } catch (Exception ex) { Fault("gushes", ex); }
            Part(3); try { Spray.Tick(cam); } catch (Exception ex) { Fault("spray", ex); } finally { CalMods.Done(); }
            Part(4); try { Gush.Draw(cam); } catch (Exception ex) { Fault("gush ribbons", ex); }
            Part(5); try { Airborne.Draw(cam); } catch (Exception ex) { Fault("drops in the air", ex); }
            Part(6); try { Squib.Draw(cam); } catch (Exception ex) { Fault("wound bursts", ex); }
            Part(7); try { Atsuko.BloodFlow.Mist.Draw(cam); } catch (Exception ex) { Fault("mist clouds", ex); }
            Part(8); try { Crown.Draw(cam); } catch (Exception ex) { Fault("landing splashes", ex); }
            try { Rain.Tick(); } catch (Exception ex) { Fault("rain wash", ex); }   // 1.2.91.4
            try { Footprints.Tick(cam); } catch (Exception ex) { Fault("footprints", ex); }   // 1.2.91.4
            Part(9); try { BodyPaint.Pump(); } catch (Exception ex) { Fault("body paint", ex); }
            Part(10); try { World.Flush(); } catch (Exception ex) { Fault("world upload", ex); }
            AllocMark(21);   // 1.2.91.9: the garbage of each of these on its own line
            try { Range.Tick(); } catch (Exception ex) { Fault("test range", ex); }   // 1.2.0
            AllocMark(19);
            try { Designer.Tick(); } catch (Exception ex) { Fault("hit designer", ex); }   // 1.1.25-1.1.26
            AllocMark(20);
            Part(-1);
            sw.Stop();
            double ms = sw.Elapsed.TotalMilliseconds;
            LastMs = ms;   // 1.1.26 hit designer
            msSum += ms; frames++; if (ms > msMax) msMax = ms;
            // 1.0.57: the game's real frame time too (the mod's own time above can't show GPU / physics cost)
            double fdt = Time.unscaledDeltaTime * 1000.0;
            fSum += fdt; fN++; if (fdt > fMax) fMax = fdt; if (fdt > 25.0) f25++; if (fdt > 50.0) f50++;
            // 1.2.91.47 (user: fps dips after head blowouts): every frame over 30 ms gets a line with what this mod did round it
            int gcNow = GC.CollectionCount(0);
            if (fdt > 30.0 && Plugin.Report.Value && hitchLines < 6)
            {
                hitchLines++;
                long heap = AllocMeter.Heap();
                Plugin.Log.LogInfo($"[Hitch] frame {fdt:0} ms: Blood & Gore update {prevMs:0.0} / {ms:0.0} ms (last / this frame), gore update {Atsuko.Gore.Plugin.FrameMs:0.0} ms (most: {Atsuko.Gore.Plugin.FrameTop}), gore late {Atsuko.Gore.Plugin.LateMs:0.0} ms; garbage collections {gcNow - lastGc}; heap {(heap - lastHeapH) / 1048576.0:+0.0;-0.0} MB; bodies {Bodies.Count}");
                lastHeapH = heap;
            }
            if (Time.time >= nextHitchReset) { nextHitchReset = Time.time + 30f; hitchLines = 0; lastHeapH = AllocMeter.Heap(); }
            lastGc = gcNow; prevMs = ms;
            // 1.0.60: what the cameras draw of the bodies (sampled every 5 s, averaged in the 30 s line)
            try { ShaderCensus.Tick(); } catch { }   // 1.1.10 material census (log only)
            if (Plugin.Report.Value && Time.time >= nextDrawn)
            {
                nextDrawn = Time.time + 5f;
                try { Bodies.Drawn(out int g, out int o, out int bs); drawnGame += g; drawnOurs += o; drawnBodies += bs; drawnN++; } catch (Exception ex) { Fault("drawn count", ex); }
            }
            if (Time.time >= nextReport)
            {
                if (Plugin.Report.Value && fN > 0)
                {
                    string gibs = "?";
                    try { gibs = Atsuko.Gore.Gibs.Stats(); } catch { }
                    Plugin.Log.LogInfo($"[Perf] last 30 s: game frame {fSum / fN:F1} ms avg ({1000.0 * fN / Math.Max(1.0, fSum):F0} fps), worst {fMax:F0} ms, frames over 25 ms {f25}, over 50 ms {f50}; this mod {msSum / Math.Max(1, frames):F2} ms avg; bodies {Bodies.Count}; gore pieces {gibs}; corpse / limb physics awake {AwakeBodies()}; drawn: bodies {drawnBodies / Math.Max(1, drawnN)}, their game renderers {drawnGame / Math.Max(1, drawnN)}, ours {drawnOurs / Math.Max(1, drawnN)}; behind walls now {Sight.HiddenCount()}, wall checks {Sight.Checks}; corpse shadows off {CorpseLod.ShadowsOff}, small gear hidden {CorpseLod.GearHidden}; {CorpseLod.OccSummary()}; {Atsuko.Gore.Ragdolls.Summary()}; {Atsuko.Gore.BodySync.Summary()}");
                    drawnN = drawnGame = drawnOurs = drawnBodies = 0; Sight.Checks = 0; CorpseLod.OccRays = 0;
                }
                fSum = 0; fMax = 0; fN = 0; f25 = 0; f50 = 0;
                if (Plugin.Report.Value && hits > 0 && frames > 0)
                    Plugin.Log.LogInfo($"[BloodFlow] last 30 s: {hits} hits; wounds {Bodies.WoundsMade} (exits {Bodies.ExitsMade}), trickle steps {Bodies.TrickleSteps}, drips {Bodies.DripsMade}, pools {Bodies.PoolsMade}, bodies {Bodies.Count} ({Bodies.StillCount} still, {Bodies.StillSkipped} still updates skipped, off screen most at once {Bodies.OffScreenMost}); " +
                        $"{BodyPaint.Summary()}; {Rain.Summary()}; footprints {(Plugin.Footprints.Value ? Atsuko.BloodFlow.Footprints.Prints.ToString() : "off")}; {Spray.Summary()}; {World.Summary()}; own exit sprays {Spray.OwnSprays}; distant hits kept {Bodies.FarHitsKept} made real {Bodies.FarHitsMade}; scoped far {ScopeReach.Used}; game wall blood {World.GameWall} (replaced by own splats {Hooks.GameReplaced}); {Artery.Summary()}; {Gush.Summary()}; {Airborne.Summary()}; {Squib.Summary()}; {Atsuko.BloodFlow.Mist.Summary()}; {Crown.Summary()}; time {msSum / frames:F3} ms avg, {msMax:F2} ms most{(Plugin.LightMode.Value ? " (light mode)" : "")}; {PartsLine(frames)}");
                nextReport = Time.time + 30f;
                if (!(Plugin.Report.Value && hits > 0 && frames > 0)) for (int i = 0; i < partSum.Length; i++) { partSum[i] = 0; partMax[i] = 0; }
                msSum = 0; msMax = 0; frames = 0; hits = 0; Bodies.OffScreenMost = 0;
            }
        }

        // F12 test: a chart of the long shapes, big, on the wall looked at
        // SPT-VR's headset camera (the game's camera may not look where the headset does)
        static System.Reflection.FieldInfo fVrCam;
        static bool vrLooked;
        internal static Transform Eye()
        {
            if (!vrLooked) { vrLooked = true; var g = Atsuko.BloodFlow.ModFind.Type("TarkovVR.VRGlobals"); fVrCam = g != null ? HarmonyLib.AccessTools.Field(g, "VRCam") : null; }
            try { if (fVrCam?.GetValue(null) is Camera c && c != null) return c.transform; } catch { }
            Transform t = null;
            try { t = CameraManager.Instance?.Camera?.transform; } catch { }
            if (t == null && Camera.main != null) t = Camera.main.transform;
            return t;
        }

        internal static void TestChart()
        {
            if (!World.Ready) { Plugin.Log.LogWarning("[BloodFlow] chart: not in a raid"); return; }
            Transform t = Eye();
            if (t == null) return;
            if (!Physics.Raycast(t.position, t.forward, out var h, 10f, EFTHardSettings.Instance.ENVIRONMENT_HIT_MASK, QueryTriggerInteraction.Ignore))
            { Plugin.Log.LogInfo("[BloodFlow] chart: no wall within 10 m"); return; }
            Vector3 n = h.normal;
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, n);
            if (down.sqrMagnitude < 0.1f) down = Vector3.ProjectOnPlane(-t.up, n);
            down.Normalize();
            Vector3 right = Vector3.Cross(n, down).normalized;
            // top row, left to right: one 12 cm round of every kind - 1 drops, 2 pools, 3 flows, 4 smears, 5 runs, 6 needles,
            // 7 stains (HollywoodFX picture), 8 spatter (HollywoodFX picture)
            var kinds = new[] { World.Drops, World.Pools, World.Flows, World.Smears, World.Runs, World.Needles, World.Stains, World.Spatter };
            var names = new List<string>();
            for (int i = 0; i < kinds.Length; i++)
            {
                var k = kinds[i];
                Vector3 p = h.point + right * ((i - 3.5f) * 0.16f) - down * 0.17f;
                int slot = World.Alloc(k, World.NewId());
                World.Put(k, slot, p, n, right, down, 0.06f, 0.06f, 0.05f, 0);
                names.Add($"{i + 1} {k.Name} (own {k.UsingOwn}, slot {slot}, drawn {World.Registered(k, slot)})");
            }
            // bottom row: left 4 = runs 20 cm long, 20 / 10 / 5 / 2.5 cm wide; right 4 = the same with the smear (blob) picture
            for (int r = 0; r < 8; r++)
            {
                var k = r < 4 ? World.Runs : World.Smears;
                Vector3 p = h.point + right * ((r - 3.5f) * 0.16f) + down * 0.12f;
                World.Put(k, World.Alloc(k, World.NewId()), p, n, right, down, 0.05f / (1 << (r % 4)), 0.1f, 0.05f, 0);
            }
            Plugin.Log.LogInfo("[BloodFlow] chart top row: " + string.Join(", ", names));
            Plugin.Log.LogInfo($"[BloodFlow] chart: seen from {t.name}, shapes put on {h.collider.name} {h.distance:F1} m away (runs: own pictures {World.Runs.UsingOwn}, rows {World.Runs.Rows} x {World.Runs.Cols}; needles: own {World.Needles.UsingOwn}, rows {World.Needles.Rows} x {World.Needles.Cols}; turned a quarter {Plugin.StreakTurn.Value})");
        }

        // F12 test: 6 runs side by side on the wall looked at, 8 .. 28 mm wide, growing down
        internal static void TestRuns()
        {
            if (!World.Ready) { Plugin.Log.LogWarning("[BloodFlow] test runs: not in a raid"); return; }
            Transform t = Eye();
            if (t == null) return;
            if (!Physics.Raycast(t.position, t.forward, out var h, 10f, EFTHardSettings.Instance.ENVIRONMENT_HIT_MASK, QueryTriggerInteraction.Ignore))
            { Plugin.Log.LogInfo("[BloodFlow] test runs: no wall within 10 m"); return; }
            Vector3 n = h.normal;
            Vector3 down = Vector3.ProjectOnPlane(Vector3.down, n);
            if (down.sqrMagnitude < 0.1f) { Plugin.Log.LogInfo("[BloodFlow] test runs: that is a floor or ceiling, look at a wall"); return; }
            down.Normalize();
            Vector3 right = Vector3.Cross(n, down).normalized;
            for (int i = 0; i < 6; i++)
                Spray.TestRun(h.point + right * ((i - 2.5f) * 0.1f) - down * 0.15f, n, 0.008f + i * 0.004f);
            Plugin.Log.LogInfo($"[BloodFlow] test runs on {h.collider.name} {h.distance:F1} m away, shader runs {(World.Streaks != null ? "on" : "off (old pieces)")}");
        }

        // F12 test: a body-sized pool on the floor looked at, with drops and slashes round it
        internal static void TestPool()
        {
            if (!World.Ready) { Plugin.Log.LogWarning("[BloodFlow] test pool: not in a raid"); return; }
            Transform t = Eye();
            if (t == null) return;
            if (!Physics.Raycast(t.position, t.forward, out var h, 10f, EFTHardSettings.Instance.ENVIRONMENT_HIT_MASK, QueryTriggerInteraction.Ignore) || h.normal.y < 0.6f)
            { Plugin.Log.LogInfo("[BloodFlow] test pool: look at the floor"); return; }
            PoolAt(h.point, h.normal, false);
            for (int i = 0; i < 14; i++)
            {
                var off = UnityEngine.Random.insideUnitCircle * 0.7f;
                Vector3 p = h.point + new Vector3(off.x, 0.6f, off.y);
                if (Spray.Ground(p, 1.5f, null, out var g)) Spray.TestDrop(g.point, g.normal, i < 7 ? Vector3.down : (new Vector3(off.x, -0.4f, off.y)).normalized, UnityEngine.Random.Range(0.008f, 0.025f));
            }
            Plugin.Log.LogInfo($"[BloodFlow] test pool on {h.collider.name} {h.distance:F1} m away, shader pools {(World.Puddles != null ? "on" : "off")}, shader drops {(World.Splats != null ? "on" : "off")}");
        }

        // a body-sized pool at a floor point (also called by Atsuko's Gore's laser, by reflection); logs what was made
        public static string PoolAt(Vector3 point, Vector3 normal, bool fromLaser)
        {
            if (!World.Ready) { Plugin.Log.LogWarning("[BloodFlow] pool: not in a raid"); return "not in a raid"; }
            var p = Spray.Pool(point, normal, 0.3f * Plugin.PoolSize.Value, true, null);
            string s = p == null ? "no pool made" : $"pool {(p.Shader ? "shader" : "decal")} slot {p.Slot} at {point} normal {normal}, radius {p.MaxR:0.00} m, grows {p.Tau * 3f:0} s, arms {p.Fingers.Count}; shader pools live {(World.Puddles != null ? World.Puddles.Live : -1)}";
            Plugin.Log.LogInfo("[BloodFlow] " + (fromLaser ? "laser " : "test ") + s);
            return s;
        }

        // F12 test: a hit's blood at the surface looked at
        internal static void Test()
        {
            if (!World.Ready) { Plugin.Log.LogWarning("[BloodFlow] test: not in a raid (or world blood not ready)"); return; }
            Transform t = Eye();
            if (t == null) return;
            if (!Physics.Raycast(t.position, t.forward, out var h, 30f, EFTHardSettings.Instance.ENVIRONMENT_HIT_MASK, QueryTriggerInteraction.Ignore))
            { Plugin.Log.LogInfo("[BloodFlow] test: nothing in front of you within 30 m"); return; }
            Spray.Burst(h.point - t.forward * 0.6f, t.forward, 0.8f, 1f, null);
            Spray.GameBehind(h.point - t.forward * 0.6f, t.forward, 0.8f);
            Plugin.Log.LogInfo($"[BloodFlow] test: blood thrown at {h.collider.name} {h.distance:F1} m away");
        }

        static bool Near(Vector3 p) => ScopeReach.Allowed(p, cam, Plugin.MaxDistance.Value * Plugin.MaxDistance.Value);   // 1.1.3: or in a scope

        // 1.1.4 Simulated distant blood: a hit past Distance only writes its wounds down (no spray, no tracing); they bleed when you come near
        static void KeepFar(Shot s, PlayerHitInfo hi, BodyPartCollider bpc, IPlayer p, Vector3 hp, Vector3 hn, Vector3 dir)
        {
            var body = Bodies.Get(p);
            if (body == null) return;
            var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
            var bone = col != null ? col.transform : bpc.transform;
            bool neck = bpc.BodyPartColliderType == EBodyPartColliderType.NeckFront || bpc.BodyPartColliderType == EBodyPartColliderType.NeckBack;
            bool bare = hi == null || hi.Material == MaterialType.Body;
            float cal = s.BulletDiameterMilimeters > 0.5f ? Mathf.Clamp(s.BulletDiameterMilimeters / 7.62f, 0.6f, 1.6f) : 1f;
            float energy = Mathf.InverseLerp(150f, 900f, Mathf.Sqrt(s.VelocitySqrMagnitude));
            float strength = cal * (0.7f + 0.6f * energy);
            float punch = Mathf.Max(Mathf.Clamp(strength / 0.92f, 0.5f, 2f), Plugin.MinPunch.Value) * Atsuko.Gore.Shots.Power;
            strength = Mathf.Max(strength, 0.92f * punch);
            if (hn.sqrMagnitude < 0.01f) hn = -dir;
            Bodies.KeepFarHit(body, new FarHit { Bone = bone, LP = bone.InverseTransformPoint(hp), LN = bone.InverseTransformDirection(hn.normalized), Exit = false, Neck = neck, Bare = bare,
                Strength = strength, Paint = 0.045f * Mathf.Lerp(cal, punch * 0.8f, 0.5f) * Plugin.WoundSize.Value, Part = bpc.BodyPartType });
            float pExit = ExitOdds(Mathf.Max(Mathf.InverseLerp(15f, 50f, s.PenetrationPower) * Mathf.Lerp(0.5f, 1f, energy), Mathf.InverseLerp(0.75f, 1.2f, punch)), bpc.BodyPartType == EBodyPart.Head);
            if (col == null || UnityEngine.Random.value >= pExit) return;
            if (!col.Raycast(new Ray(hp + dir * 0.7f, -dir), out var h, 0.7f) || (h.point - hp).sqrMagnitude <= 0.03f * 0.03f) return;
            Bodies.KeepFarHit(body, new FarHit { Bone = bone, LP = bone.InverseTransformPoint(h.point), LN = bone.InverseTransformDirection(h.normal), Exit = true, Neck = neck, Bare = true,
                Strength = strength * 1.3f, Paint = 0.07f * Mathf.Clamp(0.5f + 0.5f * punch, 0.6f, 1.6f) * Plugin.WoundSize.Value, Part = bpc.BodyPartType });
        }

        internal static void OnShot(Shot s, PlayerHitInfo hi)
        {
            if (fx == null || s == null || !(s.HittedBallisticCollider is BodyPartCollider bpc)) return;
            if (Time.frameCount != seenFrame) { seen.Clear(); seenFrame = Time.frameCount; }
            if (!seen.Add((s, s.HitPoint))) return;
            if (hi != null && !hi.Penetrated && hi.Material != MaterialType.Body) return;   // stopped by armour
            var p = bpc.Player;
            if (p == null || p.IsYourPlayer) return;
            Vector3 hp = s.HitPoint, hn = s.HitNormal, dir = s.Direction.normalized;
            if (!Near(hp)) { if (Plugin.SimDistant.Value) try { KeepFar(s, hi, bpc, p, hp, hn, dir); } catch (Exception ex) { Fault("distant blood", ex); } return; }
            var body = Bodies.Get(p);
            if (body == null) return;
            hits++;
            body.HitSeq++; Spray.HitBody = body; Spray.HitNo = body.HitSeq;   // 1.1.23: the bursts below belong to this hit (cleared in Hooks)
            Spray.ShotDir = dir;   // 1.2.5 flight paths
            if (TestRoom.In(hp)) { Spray.LastRoomHit = hp; Spray.LastRoomDir = dir; }
            CalMods.ForShot(s);   // 1.2.18 per-calibre multipliers for everything this hit makes
            body.CalPool = CalMods.Now(CalMods.K("pool"));
            body.Cal = CalMods.CurrentCal;   // 1.2.20: its bleeding afterwards runs under this calibre's own settings
            if (bpc.BodyPartType == EBodyPart.Head) CalMods.HeadHit();
            float kIn = CalMods.Now(CalMods.K("entrysize")), kOut = CalMods.Now(CalMods.K("exitsize"));
            var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
            var bone = col != null ? col.transform : bpc.transform;
            bool neck = bpc.BodyPartColliderType == EBodyPartColliderType.NeckFront || bpc.BodyPartColliderType == EBodyPartColliderType.NeckBack;
            float cal = s.BulletDiameterMilimeters > 0.5f ? Mathf.Clamp(s.BulletDiameterMilimeters / 7.62f, 0.6f, 1.6f) : 1f;
            float energy = Mathf.InverseLerp(150f, 900f, Mathf.Sqrt(s.VelocitySqrMagnitude));
            float strength = cal * (0.7f + 0.6f * energy);
            // (0.12.7, user) the round's energy where it hit: punch 1 = a 5.45 rifle round (strength ~0.92 as before), 9x19 ~0.7,
            // 7.62x39 ~1.15, 7.62x54R ~1.35, .338 ~1.7; wounds and exits follow it
            float mass = Plugin.WoundsByEnergy.Value ? BulletMass(s) : 0f;
            float joules = mass > 0f ? 0.5f * mass * 0.001f * s.VelocitySqrMagnitude : 0f;
            float punch = joules > 1f ? Mathf.Clamp(Mathf.Pow(joules / 1300f, 1f / 3f), 0.4f, 2.2f) : Mathf.Clamp(strength / 0.92f, 0.5f, 2f);
            if (joules > 1f) strength = 0.92f * punch;
            // (0.14.17, user) weak rounds (pistols) hit like "Weakest round counts as" (1 = a 5.45): size, exits and spray like a rifle
            if (punch < Plugin.MinPunch.Value)
            {
                punch = Plugin.MinPunch.Value;
                strength = Mathf.Max(strength, 0.92f * punch);
                energy = Mathf.Max(energy, Mathf.Clamp01(0.8f * punch));   // a 5.45 at range: ~0.8
            }
            { float pw = Atsuko.Gore.Shots.Power; if (pw != 1f) { punch *= pw; strength *= pw; } }   // 1.2.49 round power (all / this calibre)

            // 0.14.28 (user): what the spray and splats grow with: the round power (5.45 = 0.715 as its width gave), or the width as before
            float sz = Plugin.SizeByPower.Value ? 0.715f * punch : cal;
            if (Plugin.Wounds.Value)
            {
                var wound = Bodies.AddWound(body, bone, hp, hn, false, strength * kIn);
                if (UnityEngine.Random.value < Artery.Chance(bpc.BodyPartColliderType) * Plugin.ArterialChance.Value) Artery.Open(body, wound);
                else if (UnityEngine.Random.value < Plugin.SquirtChance.Value * (!body.Dead ? 1f : Time.time - body.DeadAt < 4f ? 0.6f : 0f)) Artery.Squirt(body, wound);
                BodyPaint.Add(new BodyPaint.Stamp { B = body, P = hp, N = hn, Size = 0.045f * Mathf.Lerp(cal, punch * 0.8f, 0.5f) * Plugin.WoundSize.Value * kIn * (Bodies.Wet ? 0.55f : 1f), H = 0.15f, Tex = BodyPaint.Pick(Tex.Entry) }, true);
            }
            // the layered flesh wound (not through armour: it would be drawn on the vest)
            bool bare = hi == null || hi.Material == MaterialType.Body;
            try { if (bare && World.Ready) Flesh.Hit(body, p as Player, bone, hp, hn, strength * kIn, bpc.BodyPartType, false, neck); } catch (Exception ex) { Fault("flesh wound", ex); }
            // a small squirt out of the entry, towards the shooter
            try { Spray.Squirt(hp, hn, dir, energy, sz, body.Root); } catch (Exception ex) { Fault("entry squirt", ex); }
            // 0.14.0: the burst of liquid at the entry, back out towards the shooter (small)
            // 0.14.3: back along the shot
            try { Squib.Burst(hp, -dir.normalized * 0.88f + (hn.sqrMagnitude > 0.5f ? hn.normalized * 0.12f : Vector3.zero), punch * 0.6f, false); } catch (Exception ex) { Fault("entry burst", ex); }
            try { Spray.AllRound(hp, hn, energy, sz, body.Root); } catch (Exception ex) { Fault("all-round drops", ex); }
            try { Spray.Under(hp, dir, energy, sz, body.Root); } catch (Exception ex) { Fault("splat under the hit", ex); }   // 0.14.14
            if (bpc.BodyPartType == EBodyPart.Head) { body.HeadHitAt = Time.time; body.HeadPunch = Mathf.Max(body.HeadPunch, punch); }   // 0.14.14 Bodies.HeadFloor
            try { if (body.Dead && body.PoolMade) Bodies.HitPool(body, hp, strength); } catch (Exception ex) { Fault("hit pool", ex); }

            // through the body: an exit wound and blood behind it (every hit, also on ragdolls, unless set otherwise)
            float pExit = ExitOdds(Mathf.Max(Mathf.InverseLerp(15f, 50f, s.PenetrationPower) * Mathf.Lerp(0.5f, 1f, energy), Mathf.InverseLerp(0.75f, 1.2f, punch)), bpc.BodyPartType == EBodyPart.Head);
            pExit *= CalMods.Now(CalMods.K("exitodds"));   // 1.2.18
            if (UnityEngine.Random.value < pExit)
            {
                Vector3 ep = hp + dir * 0.12f, en = dir;
                bool onBody = false;
                if (col != null)
                {
                    var ray = new Ray(hp + dir * 0.7f, -dir);
                    if (col.Raycast(ray, out var h, 0.7f) && (h.point - hp).sqrMagnitude > 0.03f * 0.03f) { ep = h.point; en = h.normal; onBody = true; }
                }
                if (Plugin.Wounds.Value && onBody)
                {
                    // the exit grows with the round: a pistol's is a little bigger than its entry, a full rifle round's torn wide,
                    // a .338 / slug blows out a big ragged one (a second blob beside it)
                    float big = Mathf.InverseLerp(0.8f, 1.7f, punch);
                    Bodies.AddWound(body, bone, ep, en, true, strength * Mathf.Lerp(1.15f, 1.8f, big) * kOut);
                    try
                    {
                        if (World.Ready)
                        {
                            Flesh.Hit(body, p as Player, bone, ep, en, strength * Mathf.Lerp(1.1f, 1.7f, big) * kOut, bpc.BodyPartType, true, neck);
                            if (punch > 1.25f)
                            {
                                Vector3 side = Vector3.ProjectOnPlane(UnityEngine.Random.onUnitSphere, en).normalized * UnityEngine.Random.Range(0.015f, 0.03f) * punch;
                                Flesh.Hit(body, p as Player, bone, ep + side, en, strength * Mathf.Lerp(0.8f, 1.3f, big) * kOut, bpc.BodyPartType, true, neck);
                            }
                        }
                    }
                    catch (Exception ex) { Fault("flesh wound", ex); }
                    BodyPaint.Add(new BodyPaint.Stamp { B = body, P = ep, N = en, Size = 0.07f * Mathf.Clamp(0.5f + 0.5f * punch, 0.6f, 1.6f) * Plugin.WoundSize.Value * kOut * (Bodies.Wet ? 0.55f : 1f), H = 0.15f, Tex = BodyPaint.Pick(Tex.Exit) }, true);
                }
                // a dead body: the round has no "penetrated" of its own any more - give it some speed so the blood still flies
                if ((Plugin.Spray.Value || Plugin.Behind.Value) && World.Ready) Spray.Burst(ep, dir, Mathf.Max(energy, 0.45f), sz, body.Root);
                if (World.Ready && Plugin.OpenPlumeExits.Value > 0f) { try { Spray.OpenPlume(ep, dir, punch, body.Root, false); } catch (Exception ex) { Fault("open plume", ex); } }   // 1.0.97
                try { Spray.GameBehind(ep + dir * 0.05f, dir, energy); } catch (Exception ex) { Fault("game wall blood", ex); }
                // Visceral Combat's hit spray if it is there and wanted; otherwise (0.13.1) this mod's own: the same look without it
                try { Spray.OwnExitSpray(ep, dir, energy, sz, bone, body.Root); } catch (Exception ex) { Fault("exit spray", ex); }
                // 0.14.0: the burst of liquid out of the exit, along the round's way
                try { Squib.Burst(ep, dir, punch, true); } catch (Exception ex) { Fault("exit burst", ex); }
            }
        }

        // 1.1.8: a hit on a creature that is not a player (Atsuko's UT Monsters, through GoreApi.CreatureHit): the same blood as a bare
        // body hit (wound, paint into its "_Decal" skin, flesh, artery / squirt, entry and exit spray). The creature gives the wound
        // anchors (transforms that follow its skin) and the exit point; punch = the round's strength (1 = a 5.45 rifle round).
        internal static void OnCreature(Body body, Transform anchor, Vector3 hp, Vector3 hn, Vector3 dir, float punch, bool head, Transform exitAnchor, Vector3 ep, Vector3 en)
        {
            if (fx == null || body == null || anchor == null) return;
            if (!Near(hp)) return;
            hits++;
            body.HitSeq++; Spray.HitBody = body; Spray.HitNo = body.HitSeq;   // 1.1.23 (cleared by the caller, GoreApi)
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : -hn;
            if (hn.sqrMagnitude < 0.01f) hn = -dir;
            punch = Mathf.Max(Mathf.Clamp(punch, 0.4f, 2.2f), Plugin.MinPunch.Value) * Atsuko.Gore.Shots.Power;
            float strength = 0.92f * punch, energy = Mathf.Clamp01(0.8f * punch), sz = Plugin.SizeByPower.Value ? 0.715f * punch : 1f;
            var part = head ? EBodyPart.Head : EBodyPart.Chest;
            if (Plugin.Wounds.Value)
            {
                var wound = Bodies.AddWound(body, anchor, hp, hn, false, strength);
                if (UnityEngine.Random.value < Artery.Chance(head ? EBodyPartColliderType.NeckFront : EBodyPartColliderType.RibcageUp) * Plugin.ArterialChance.Value) Artery.Open(body, wound);
                else if (UnityEngine.Random.value < Plugin.SquirtChance.Value * (!body.Dead ? 1f : Time.time - body.DeadAt < 4f ? 0.6f : 0f)) Artery.Squirt(body, wound);
                BodyPaint.Add(new BodyPaint.Stamp { B = body, P = hp, N = hn, Size = 0.045f * punch * Plugin.WoundSize.Value * (Bodies.Wet ? 0.55f : 1f), H = 0.15f, Tex = BodyPaint.Pick(Tex.Entry) }, true);
            }
            try { if (World.Ready) Flesh.Hit(body, null, anchor, hp, hn, strength, part, false, false); } catch (Exception ex) { Fault("creature flesh", ex); }
            try { Spray.Squirt(hp, hn, dir, energy, sz, body.Root); } catch (Exception ex) { Fault("creature entry squirt", ex); }
            try { Squib.Burst(hp, -dir * 0.88f + hn.normalized * 0.12f, punch * 0.6f, false); } catch (Exception ex) { Fault("creature entry burst", ex); }
            try { Spray.AllRound(hp, hn, energy, sz, body.Root); } catch (Exception ex) { Fault("creature drops", ex); }
            try { Spray.Under(hp, dir, energy, sz, body.Root); } catch (Exception ex) { Fault("creature splat under", ex); }
            try { if (body.Dead && body.PoolMade) Bodies.HitPool(body, hp, strength); } catch (Exception ex) { Fault("creature hit pool", ex); }
            float pExit = ExitOdds(Mathf.InverseLerp(0.6f, 1.1f, punch), head);
            if (UnityEngine.Random.value >= pExit) return;
            bool onBody = exitAnchor != null;
            if (!onBody) { ep = hp + dir * 0.12f; en = dir; }
            if (Plugin.Wounds.Value && onBody)
            {
                float big = Mathf.InverseLerp(0.8f, 1.7f, punch);
                Bodies.AddWound(body, exitAnchor, ep, en, true, strength * Mathf.Lerp(1.15f, 1.8f, big));
                try { if (World.Ready) Flesh.Hit(body, null, exitAnchor, ep, en, strength * Mathf.Lerp(1.1f, 1.7f, big), part, true, false); } catch (Exception ex) { Fault("creature flesh", ex); }
                BodyPaint.Add(new BodyPaint.Stamp { B = body, P = ep, N = en, Size = 0.07f * Mathf.Clamp(0.5f + 0.5f * punch, 0.6f, 1.6f) * Plugin.WoundSize.Value * (Bodies.Wet ? 0.55f : 1f), H = 0.15f, Tex = BodyPaint.Pick(Tex.Exit) }, true);
            }
            if ((Plugin.Spray.Value || Plugin.Behind.Value) && World.Ready) Spray.Burst(ep, dir, Mathf.Max(energy, 0.45f), sz, body.Root);
            if (World.Ready && Plugin.OpenPlumeExits.Value > 0f) { try { Spray.OpenPlume(ep, dir, punch, body.Root, false); } catch (Exception ex) { Fault("creature plume", ex); } }
            try { Spray.GameBehind(ep + dir * 0.05f, dir, energy); } catch (Exception ex) { Fault("creature wall blood", ex); }
            try { Spray.OwnExitSpray(ep, dir, energy, sz, null, body.Root); } catch (Exception ex) { Fault("creature exit spray", ex); }
            try { Squib.Burst(ep, dir, punch, true); } catch (Exception ex) { Fault("creature exit burst", ex); }
        }

        // 1.2.50: a hit another mod gave a corpse it laid down (GoreApi.WoundCorpse), made real now the body is near. The death was
        // earlier, so it is quiet: entry (and exit when the round went through) wounds, soaked paint, flesh, a short bleed; no spray,
        // squibs or wall blood. The pool comes from the body being dead (Bodies.TickBody).
        internal static void OnPlanted(Body body, PlantedHit h)
        {
            if (fx == null || body == null || h.Bone == null) return;
            Vector3 hp = h.Bone.TransformPoint(h.LP), hn = h.Bone.TransformDirection(h.LN).normalized, dir = h.Bone.TransformDirection(h.LD).normalized;
            float punch = Mathf.Clamp(Mathf.Max(h.Punch, Plugin.MinPunch.Value) * Atsuko.Gore.Shots.Power, 0.4f, 2.5f);   // 1.2.54: as Shots.Punch
            float strength = 0.92f * punch, now = Time.time;
            var pl = body.P as Player;
            if (Plugin.Wounds.Value)
            {
                var w = Bodies.AddWound(body, h.Bone, hp, hn, false, strength);
                w.BleedUntil = now + UnityEngine.Random.Range(8f, 20f) * Plugin.BleedTime.Value;
                BodyPaint.Add(new BodyPaint.Stamp { B = body, P = hp, N = hn, Size = 0.045f * punch * Plugin.WoundSize.Value * (Bodies.Wet ? 0.55f : 1f), H = 0.15f, Tex = BodyPaint.Pick(Tex.Entry) }, true);
                BodyPaint.Add(new BodyPaint.Stamp { B = body, P = hp, N = hn, Size = 0.07f * Mathf.Sqrt(punch) * Plugin.WoundSize.Value, H = 0.12f, Tex = BodyPaint.Pick(Tex.Soak) }, false);
            }
            try { if (h.Bare && World.Ready) Flesh.Hit(body, pl, h.Bone, hp, hn, strength, h.Part, false, h.Neck); } catch (Exception ex) { Fault("corpse flesh", ex); }   // 1.2.53: not on armour
            // the exit: same odds as a creature hit; only where the round really comes out of this bone's collider
            float pExit = ExitOdds(Mathf.InverseLerp(0.6f, 1.1f, punch), h.Part == EBodyPart.Head);
            if (UnityEngine.Random.value >= pExit) return;
            var col = h.Bone.GetComponent<Collider>();
            if (col == null || !col.Raycast(new Ray(hp + dir * 0.7f, -dir), out var eh, 0.7f) || (eh.point - hp).sqrMagnitude < 0.03f * 0.03f) return;
            float big = Mathf.InverseLerp(0.8f, 1.7f, punch);
            if (Plugin.Wounds.Value)
            {
                var w = Bodies.AddWound(body, h.Bone, eh.point, eh.normal, true, strength * Mathf.Lerp(1.15f, 1.8f, big));
                w.BleedUntil = now + UnityEngine.Random.Range(8f, 20f) * Plugin.BleedTime.Value;
                BodyPaint.Add(new BodyPaint.Stamp { B = body, P = eh.point, N = eh.normal, Size = 0.07f * Mathf.Clamp(0.5f + 0.5f * punch, 0.6f, 1.6f) * Plugin.WoundSize.Value * (Bodies.Wet ? 0.55f : 1f), H = 0.15f, Tex = BodyPaint.Pick(Tex.Exit) }, true);
            }
            try { if (World.Ready) Flesh.Hit(body, pl, h.Bone, eh.point, eh.normal, strength * Mathf.Lerp(1.1f, 1.7f, big), h.Part, true, h.Neck); } catch (Exception ex) { Fault("corpse flesh", ex); }
        }

        // 1.1.8: blood thrown from a point with no body (a creature's gibs flying off): a burst, spray and drops round it
        internal static void WorldBurst(Vector3 at, Vector3 dir, float punch)
        {
            if (fx == null || !World.Ready || !Near(at)) return;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.up;
            punch = Mathf.Clamp(punch, 0.4f, 2.2f);
            float energy = Mathf.Clamp01(0.8f * punch), sz = 0.715f * punch;
            try { Spray.Burst(at, dir, Mathf.Max(energy, 0.5f), sz, null); } catch (Exception ex) { Fault("world burst", ex); }
            try { Squib.Burst(at, dir, punch, true); } catch (Exception ex) { Fault("world burst squib", ex); }
            try { Spray.AllRound(at, -dir, energy, sz, null); } catch (Exception ex) { Fault("world burst drops", ex); }
        }

        // 1.1.8: a pool on the floor under a point (a creature's corpse or gibs)
        internal static void WorldPool(Vector3 at, Vector3 n, float size)
        {
            if (fx == null || !World.Ready || !Near(at)) return;
            if (!Spray.Ground(at + Vector3.up * 0.3f, 2f, null, out var g)) return;
            Spray.Pool(g.point, g.normal, Mathf.Clamp(size, 0.1f, 1.2f) * Plugin.PoolSize.Value, true, null);
        }

        // the bullet's mass (g) from the shot's ammo template; 0 if it cannot be read
        static bool massBroken; static int massLogs;
        static float BulletMass(Shot s)
        {
            if (massBroken || s == null) return 0f;
            try
            {
                var t = HarmonyLib.Traverse.Create(s);
                object ammo = t.Property("Ammo").GetValue() ?? t.Field("Ammo").GetValue();
                if (ammo == null) return 0f;
                var tt = HarmonyLib.Traverse.Create(ammo);
                object tpl = tt.Property("Template").GetValue() ?? tt.Field("Template").GetValue();
                if (tpl == null) return 0f;
                var mf = HarmonyLib.Traverse.Create(tpl).Field("BulletMassGram");
                if (!mf.FieldExists()) { massBroken = true; Plugin.Log.LogWarning("[BloodFlow] no BulletMassGram: wounds from calibre x speed"); return 0f; }
                float m = Convert.ToSingle(mf.GetValue());
                if (massLogs++ < 4) Plugin.Detail($"[BloodFlow] round {m:0.0} g at {Mathf.Sqrt(s.VelocitySqrMagnitude):0} m/s = {0.5f * m * 0.001f * s.VelocitySqrMagnitude:0} J");
                return m;
            }
            catch (Exception ex) { massBroken = true; Plugin.Log.LogWarning("[BloodFlow] bullet mass: " + ex.Message); return 0f; }
        }

        internal static void OnKnife(DamageInfo info)
        {
            if (fx == null || !(info.HittedBallisticCollider is BodyPartCollider bpc)) return;
            var p = bpc.Player;
            if (p == null || p.IsYourPlayer || !Plugin.Wounds.Value) return;
            Vector3 hp = info.HitPoint, hn = info.HitNormal.sqrMagnitude > 0.01f ? info.HitNormal.normalized : -info.Direction.normalized;
            if (!Near(hp)) return;
            var body = Bodies.Get(p);
            if (body == null) return;
            hits++;
            body.HitSeq++; Spray.HitBody = body; Spray.HitNo = body.HitSeq;   // 1.1.23: the bursts below belong to this hit (cleared in Hooks)
            Spray.ShotDir = info.Direction.normalized;   // 1.2.5 flight paths
            if (TestRoom.In(hp)) { Spray.LastRoomHit = hp; Spray.LastRoomDir = info.Direction.normalized; }
            var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
            Bodies.AddWound(body, col != null ? col.transform : bpc.transform, hp, hn, false, 0.8f);
            // a cut: a short line of small stamps across the swing
            Vector3 along = Vector3.ProjectOnPlane(info.Direction, hn);
            if (along.sqrMagnitude < 1e-4f) along = Vector3.Cross(hn, Vector3.up);
            along.Normalize();
            float len = Rand(0.05f, 0.09f) * Plugin.WoundSize.Value;
            for (int i = 0; i < 6; i++)
            {
                float t = (i / 5f - 0.5f) * 2f * len;
                BodyPaint.Add(new BodyPaint.Stamp { B = body, P = hp + along * t, N = hn, Size = 0.018f * Plugin.WoundSize.Value * (1f - 0.4f * Mathf.Abs(t) / len), H = 0.1f, Tex = BodyPaint.Pick(Tex.Dot) }, true);
            }
        }
    }
}
