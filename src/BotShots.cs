using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class BotShots
    {
        internal enum Mode { Full, Spread, Simple, Off }
        internal static readonly string[] Names = { "Full", "Spread out", "Simple", "Off" };
        static readonly bool all = Environment.GetEnvironmentVariable("BG_BOTSHOTS_ALL") == "1";

        internal static Mode Now { get { var v = Plugin.BotShotMode?.Value; return v == Names[1] ? Mode.Spread : v == Names[2] ? Mode.Simple : v == Names[3] ? Mode.Off : Mode.Full; } }

        static readonly Dictionary<string, bool> isBot = new Dictionary<string, bool>();
        internal static Mode Of(Shot s) { var m = Now; if (m == Mode.Full || s == null) return Mode.Full; if (all) return m; try { return ByBot(!string.IsNullOrEmpty(s.PlayerProfileID) ? s.PlayerProfileID : s.Player?.iPlayer?.ProfileId) ? m : Mode.Full; } catch { return Mode.Full; } }
        static bool ByBot(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (isBot.TryGetValue(id, out bool b)) return b;
            if (!Singleton<GameWorld>.Instantiated) return false;
            var p = Singleton<GameWorld>.Instance.GetEverExistedPlayerByID(id);
            if (p == null) return false;
            return isBot[id] = p.IsAI && !p.IsYourPlayer;
        }

        static float calmDt = 0.016f; static bool calm; static int turnFrame = -1;
        static Vector3 eye, fwd; static bool eyeOk;
        internal static float Wait => Plugin.BotShotWait.Value;

        internal static bool Close(Vector3 p)
        {
            float r = Plugin.BotShotNear.Value; if (r <= 0f || !eyeOk) return false;
            var d = p - eye; float m = d.sqrMagnitude;
            return m <= r * r && (m < 4f || Vector3.Dot(d.normalized, fwd) > 0.4f);
        }
        internal static bool Turn(float born, bool playersFirst)
        {
            int f = Time.frameCount; if (turnFrame == f) return false;
            if (Time.time - born < Wait && (playersFirst || !calm || FrameShare.Busy)) return false;
            turnFrame = f; Waited++; return true;
        }

        static readonly List<(Blood.HitIn H, float Born)> queue = new List<(Blood.HitIn, float)>();
        const int Most = 24;
        internal const int MostGore = 16;
        internal static int Waited, Simples, Dropped, Skipped;
        internal static void Later(Blood.HitIn h)
        {
            if (queue.Count >= Most) { var o = queue[0].H; queue.RemoveAt(0); Dropped++; Run(o, true); }
            queue.Add((h, Time.time));
        }
        static void Run(Blood.HitIn h, bool simple)
        {
            var body = Spray.HitBody; int no = Spray.HitNo; var dir = Spray.ShotDir; string cal = CalMods.CurrentCal; bool within = CalMods.Current != null || cal != null;
            try { CalMods.Enter(h.Cal); Blood.MakeHit(h, simple); }
            catch (Exception e) { Blood.Fault("bot hit", e); }
            finally { CalMods.Done(); Spray.HitBody = body; Spray.HitNo = no; Spray.ShotDir = dir; if (within) CalMods.Enter(cal); }
        }

        internal static void Tick()
        {
            float dt = Time.unscaledDeltaTime;
            calm = dt < calmDt * 1.25f + 0.001f;
            calmDt = Mathf.Lerp(calmDt, Mathf.Clamp(dt, 0.002f, 0.1f), 0.05f);
            if (Now != Mode.Spread) { eyeOk = false; while (queue.Count > 0) { var o = queue[0].H; queue.RemoveAt(0); if (Now != Mode.Off) Run(o, true); } return; }
            var t = Blood.Eye(); eyeOk = t != null; if (eyeOk) { eye = t.position; fwd = t.forward; }
            if (queue.Count > 0 && Turn(queue[0].Born, false)) { var h = queue[0].H; queue.RemoveAt(0); Run(h, false); }
        }
        internal static void Reset() { queue.Clear(); isBot.Clear(); eyeOk = false; }

        internal static string Summary()
        {
            var m = Now; if (m == Mode.Full) return "";
            string s = $"; bots' shots {Names[(int)m]}: {Simples} simple, {Waited} waited their turn, {Dropped} over the limit, {Skipped} skipped, {queue.Count} waiting";
            Simples = Waited = Dropped = Skipped = 0; return s;
        }
    }

    internal static partial class Spray
    {
        internal static void SimpleHit(Vector3 hp, Vector3 dir, float energy, float sz, Transform own, bool through)
        {
            burstNow = NewBurst("Under the hit");
            if (!World.Ready) return;
            float k = Mathf.Sqrt(sz) * Mathf.Lerp(0.85f, 1.2f, energy) * Plugin.SpatterSize.Value;
            if (through && Plugin.Behind.Value)
            {
                Raycasts++;
                if (Physics.Raycast(hp, dir, out var w, Mathf.Lerp(2f, 4f, energy), mask, QueryTriggerInteraction.Ignore)) SimpleSplat(w.point, w.normal, dir, Rand(0.1f, 0.18f) * k);
            }
            float u = Plugin.UnderSplat.Value;
            if (u > 0f && Ground(hp, 2.5f, own, out var g) && g.normal.y > 0.6f) SimpleSplat(g.point, g.normal, dir, Rand(0.08f, 0.15f) * k * u * Plugin.FloorSplatSize.Value);
        }
        static void SimpleSplat(Vector3 p, Vector3 n, Vector3 along, float half)
        {
            if (World.Stamps) World.Stamp(p, n, along, half, World.StampLarge);
            else if (World.Splats != null) { World.Axes(n, Rand(0f, 360f), out _, out var a); World.PutSplat(p, n, a, half * 0.6f, 1.2f); }
            else return;
            Spatters++;
        }
    }
}
