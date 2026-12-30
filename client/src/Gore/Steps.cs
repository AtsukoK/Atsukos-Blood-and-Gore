using System.Diagnostics;

namespace Atsuko.Gore
{
    internal static class Steps
    {
        const int Max = 256;
        static readonly string[] names = new string[Max];
        static readonly long[] cur = new long[Max], last = new long[Max];
        static readonly int[] curN = new int[Max], lastN = new int[Max];
        static int count, curFrame = -1, lastFrame = -1;
        static int g0, g1, g2, lg0, lg1, lg2;

        internal static int Id(string name) { lock (names) { if (count >= Max) return Max - 1; names[count] = name; return count++; } }
        internal static long T0() => Stopwatch.GetTimestamp();

        internal static int Main = -1;
        internal static void Add(int id, long t0)
        {
            if (System.Environment.CurrentManagedThreadId != Main) return;
            long dt = Stopwatch.GetTimestamp() - t0;
            int f = Atsuko.BloodFlow.Fast.FrameCount;
            if (f != curFrame)
            {
                if (curFrame >= 0) { System.Array.Copy(cur, last, Max); System.Array.Copy(curN, lastN, Max); lastFrame = curFrame; }
                lg0 = System.GC.CollectionCount(0) - g0; lg1 = System.GC.CollectionCount(1) - g1; lg2 = System.GC.CollectionCount(2) - g2;
                g0 = System.GC.CollectionCount(0); g1 = System.GC.CollectionCount(1); g2 = System.GC.CollectionCount(2);
                System.Array.Clear(cur, 0, Max); System.Array.Clear(curN, 0, Max); curFrame = f;
            }
            cur[id] += dt; curN[id]++;
            if (dt * 1000.0 / Stopwatch.Frequency > 4.0 && slowLogs < 60)
            {
                slowLogs++;
                Atsuko.Gore.Plugin.Log.LogInfo($"[Steps] slow step {names[id]} {dt * 1000.0 / Stopwatch.Frequency:0.0} ms; .NET collections this frame so far: gen0 {System.GC.CollectionCount(0) - g0}, gen1 {System.GC.CollectionCount(1) - g1}, gen2 {System.GC.CollectionCount(2) - g2}");
            }
        }
        static int slowLogs;

        static string Top(long[] t, int[] n)
        {
            var sb = new System.Text.StringBuilder();
            var used = new bool[Max];
            for (int k = 0; k < 7; k++)
            {
                int best = -1;
                for (int i = 0; i < count; i++) if (!used[i] && t[i] > 0 && (best < 0 || t[i] > t[best])) best = i;
                if (best < 0) break;
                double ms = t[best] * 1000.0 / Stopwatch.Frequency;
                if (ms < 0.2) break;
                used[best] = true;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(names[best]).Append(' ').Append(ms.ToString("0.0"));
                if (n[best] > 1) sb.Append(" x").Append(n[best]);
            }
            return sb.Length > 0 ? sb.ToString() : "-";
        }

        internal static string Line()
        {
            int f = UnityEngine.Time.frameCount;
            string now = curFrame == f ? Top(cur, curN) : "-";
            int lf = curFrame == f ? lastFrame : curFrame;
            string prev = lf == f - 1 ? (curFrame == f ? Top(last, lastN) : Top(cur, curN)) : "-";
            int d0 = System.GC.CollectionCount(0) - g0, d1 = System.GC.CollectionCount(1) - g1, d2 = System.GC.CollectionCount(2) - g2;
            return $"gore steps this frame: {now} / last frame: {prev}; mod-side .NET collections since this frame's first step: gen0 {d0} gen1 {d1} gen2 {d2}";
        }
    }
}
