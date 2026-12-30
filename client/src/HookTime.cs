using System.Collections.Generic;
using System.Diagnostics;

namespace Atsuko.BloodFlow
{
    internal static class HookTime
    {
        static readonly Dictionary<string, (double sum, double max, int n)> d = new Dictionary<string, (double, double, int)>();
        static int frame = -1, lastFrame = -2, logs; static double frameMs, lastFrameMs; static string frameTop = "-", lastFrameTop = "-"; static double topMs;
        internal static long Start() => Stopwatch.GetTimestamp();
        internal static void End(string what, long t0)
        {
            double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
            int f = UnityEngine.Time.frameCount;
            if (f != frame) { lastFrameMs = frameMs; lastFrameTop = frameTop; lastFrame = frame; frame = f; frameMs = 0; topMs = 0; frameTop = "-"; }
            frameMs += ms; if (ms > topMs) { topMs = ms; frameTop = $"{what} {ms:0.0} ms"; }
            d.TryGetValue(what, out var v); d[what] = (v.sum + ms, ms > v.max ? ms : v.max, v.n + 1);
            if (ms >= 3.0 && logs++ < 300) Plugin.Log.LogInfo($"[Gore] slow hook: {what} took {ms:0.0} ms (inside the game's call)");
        }
        internal static string Frames()
        {
            int f = UnityEngine.Time.frameCount;
            double now = f == frame ? frameMs : 0; string nt = f == frame ? frameTop : "-";
            double last = f == frame ? (lastFrame == f - 1 ? lastFrameMs : 0) : (frame == f - 1 ? frameMs : 0);
            string lt = f == frame ? (lastFrame == f - 1 ? lastFrameTop : "-") : (frame == f - 1 ? frameTop : "-");
            return $"hooks {last:0.0} / {now:0.0} ms (most: {(last >= now ? lt : nt)})";
        }
        internal static string Take()
        {
            if (d.Count == 0) return "hooks: none";
            var sb = new System.Text.StringBuilder("hooks (calls, total / most ms):");
            foreach (var kv in d) sb.Append($" {kv.Key} {kv.Value.n}x {kv.Value.sum:0.0}/{kv.Value.max:0.0},");
            d.Clear();
            return sb.ToString();
        }
    }
}
