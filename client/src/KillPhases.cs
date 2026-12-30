using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Atsuko.BloodFlow
{
    internal static class KillPhases
    {
        internal static readonly bool On = Environment.GetEnvironmentVariable("BG_KILLPHASES") == "1";
        const int Frames = 7;
        sealed class Group { public int N; public readonly Dictionary<string, double[]> Sum = new Dictionary<string, double[]>(); }
        static readonly Dictionary<string, Group> groups = new Dictionary<string, Group>();
        static int killAt = -1000; static Group now;

        internal static void Install() { }
        internal static void Shot(string mode)
        {
            if (!On) return;
            if (!groups.TryGetValue(mode, out now)) groups[mode] = now = new Group();
            now.N++; killAt = Fast.FrameCount;
        }
        internal static void Add(string what, double ms)
        {
            if (!On || now == null) return;
            int f = Fast.FrameCount - killAt; if (f < 0 || f >= Frames) return;
            if (!now.Sum.TryGetValue(what, out var a)) now.Sum[what] = a = new double[Frames];
            a[f] += ms;
        }
        internal static void Report()
        {
            if (!On) return;
            foreach (var g in groups)
            {
                var o = new StringBuilder($"[KillPhases] {g.Key}, {g.Value.N} kills: ms in the shot frame and the {Frames - 1} after");
                foreach (var k in g.Value.Sum.OrderByDescending(x => x.Value.Sum()).Take(25)) o.Append("\n   " + k.Key + ": " + string.Join(" / ", k.Value.Select(x => (x / Math.Max(1, g.Value.N)).ToString("0.00"))));
                Plugin.Log.LogInfo(o.ToString());
            }
        }
    }
}
