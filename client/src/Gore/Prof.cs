using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Atsuko.Gore
{
    internal static class Prof
    {
        internal static readonly bool On = Environment.GetEnvironmentVariable("BG_PROF") == "1";
        sealed class E { public long T, Max, First; public int N; }
        static readonly Dictionary<string, E> all = new Dictionary<string, E>();
        internal static long Now => On ? Stopwatch.GetTimestamp() : 0L;
        internal static void Add(string what, long since)
        {
            if (!On) return; long d = Stopwatch.GetTimestamp() - since; if (Atsuko.BloodFlow.KillPhases.On) Atsuko.BloodFlow.KillPhases.Add("hit: " + what, d * 1000.0 / Stopwatch.Frequency); if (!all.TryGetValue(what, out var e)) all[what] = e = new E { First = d };
            e.T += d; e.N++; if (d > e.Max) e.Max = d;
            if (what != "whole hit") { hit.TryGetValue(what, out var h); hit[what] = h + d; return; }
            double f = 1000.0 / Stopwatch.Frequency; if (d * f > 8 && slow.Count < 12) { var l = new List<KeyValuePair<string, long>>(hit); l.Sort((x, y) => y.Value.CompareTo(x.Value)); var o = new System.Text.StringBuilder($"hit {e.N} took {d * f:0.0} ms:"); foreach (var k in l) if (k.Value * f > 0.3) o.Append($" {k.Key} {k.Value * f:0.0},"); slow.Add(o.ToString()); }
            hit.Clear();
        }
        static readonly Dictionary<string, long> hit = new Dictionary<string, long>(); static readonly List<string> slow = new List<string>();
        internal static void Clear() { all.Clear(); hit.Clear(); slow.Clear(); }
        internal static string Say()
        {
            if (!On) return ""; var l = new List<KeyValuePair<string, E>>(all); l.Sort((x, y) => y.Value.T.CompareTo(x.Value.T)); double f = 1000.0 / Stopwatch.Frequency; var o = new System.Text.StringBuilder("PROF part: calls, total ms, ms each, first, worst");
            foreach (var k in l) o.Append($"\n   {k.Key}: {k.Value.N}, {k.Value.T * f:0.0}, {k.Value.T * f / k.Value.N:0.000}, {k.Value.First * f:0.00}, {k.Value.Max * f:0.00}"); foreach (var q in slow) o.Append("\n   PROF " + q); return o.ToString();
        }
    }
}
