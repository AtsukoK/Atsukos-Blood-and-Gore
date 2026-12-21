using System;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Scripting;

namespace Atsuko.BloodFlow
{
    // 1.2.25 (user: "a huge memory leak as I exited the tester", 23 GB+; the Freeze Probe log: heap 1.2 -> 31 GB in 25 min in the
    // test range, GC mode Disabled: EFT turns the garbage collector off in raids and the range counts as one, so every allocation
    // stays). Measures who allocates: the mono heap in use (only grows while the GC is off) before / after each of our parts,
    // and how much it grew in all (every mod + the game), written every 30 s. Plus a safety net for the test range: past
    // "Test range memory clean-up past (GB)" of growth one collection is forced (and one when leaving the range).
    internal static class AllocMeter
    {
        internal const int PUpdate = 0, PLate = 1, PGui = 2, PGore = 3, PGoreLate = 4, PHits = 5, PCams = 6;
        static readonly string[] names = { "update", "late update", "GUI", "gore update", "gore late", "hits", "cameras" };
        static readonly long[] sum = new long[names.Length];
        static readonly int[] calls = new int[names.Length];
        static bool broken;

        // 1.2.91.45: a part's own allocations = bytes this thread allocated during it (the heap size counted every other thread's too:
        // the stumps merge's worker threads, the game's, other mods'); the heap size only for the report's "grew"
        static bool threadBroken, threadTested; static byte[] probe;
        internal static long Now()
        {
            if (broken) return 0;
            if (!threadTested)
            {
                // 1.2.91.46: Unity's runtime answered 0 every time (no error): tried once with a known allocation
                threadTested = true;
                try { long a = GC.GetAllocatedBytesForCurrentThread(); probe = new byte[4096]; long b = GC.GetAllocatedBytesForCurrentThread(); if (b - a < 4096) threadBroken = true; }
                catch { threadBroken = true; }
                Plugin.Log.LogInfo("[Alloc] counting " + (threadBroken ? "the heap size (all threads)" : "this thread's own allocations"));
            }
            if (!threadBroken) { try { return GC.GetAllocatedBytesForCurrentThread() + 1; } catch { threadBroken = true; } }
            return Heap();
        }
        internal static long Heap()
        {
            if (broken) return 0;
            try { return Profiler.GetMonoUsedSizeLong(); } catch { broken = true; return 0; }
        }
        internal static void End(int part, long t0)
        {
            if (t0 == 0) return;
            long d = Now() - t0;
            if (d > 0) sum[part] += d;
            calls[part]++;
        }

        static float nextReport = -1f; static long lastHeap; static float lastAt;
        internal static void Tick()
        {
            if (broken) return;
            float now = Time.realtimeSinceStartup;
            if (nextReport < 0f) { nextReport = now + 30f; lastHeap = Heap(); lastAt = now; return; }
            RangeSafety(now);
            if (now < nextReport) return;
            long heap = Heap(); long grew = heap - lastHeap; float secs = Mathf.Max(1f, now - lastAt);
            long ours = 0; foreach (var s in sum) ours += s;
            var parts = new System.Text.StringBuilder();
            for (int i = 0; i < names.Length; i++) { if (i > 0) parts.Append(", "); parts.Append(names[i]).Append(' ').Append((sum[i] / 1048576.0).ToString("0.0")); }
            string gc = "?"; try { gc = GarbageCollector.GCMode.ToString(); } catch { }
            Plugin.Log.LogInfo($"[Alloc] last {secs:0} s: heap {heap / 1048576} MB, {(grew >= 0 ? "grew " + (grew / 1048576.0).ToString("0") + " MB (" + (grew / 1048576.0 / secs).ToString("0.0") + " MB/s)" : "shrank (a collection ran)")}; GC {gc}; " +
                $"this mod {ours / 1048576.0:0.0} MB{(threadBroken ? "" : " (own thread)")} ({(grew > 0 ? 100.0 * ours / grew : 0):0}% of the growth): {parts}{(Range.Active ? "; in the test range" : "")}; Blood & Gore update by part (MB): {Blood.AllocParts()}");
            Array.Clear(sum, 0, sum.Length); Array.Clear(calls, 0, calls.Length);
            lastHeap = heap; lastAt = now; nextReport = now + 30f;
        }

        // ---------------- test range safety net ----------------
        static long rangeBase; static bool wasActive;
        static void RangeSafety(float now)
        {
            bool act = Range.Active;
            if (act && !wasActive) rangeBase = Heap();
            if (!act && wasActive) Collect("left the test range");
            wasActive = act;
            if (!act || Plugin.RangeFreeMemGB == null || Plugin.RangeFreeMemGB.Value <= 0f) return;
            if (Heap() - rangeBase > (long)(Plugin.RangeFreeMemGB.Value * 1073741824.0)) Collect("test range heap grew past " + Plugin.RangeFreeMemGB.Value.ToString("0.#") + " GB");
        }
        internal static void Collect(string why)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            long before = Heap();
            GarbageCollector.Mode mode = GarbageCollector.Mode.Enabled;
            try { mode = GarbageCollector.GCMode; } catch { }
            try
            {
                if (mode != GarbageCollector.Mode.Enabled) GarbageCollector.GCMode = GarbageCollector.Mode.Enabled;
                GC.Collect();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Alloc] collection failed: " + e.Message); }
            finally { try { if (GarbageCollector.GCMode != mode) GarbageCollector.GCMode = mode; } catch { } }
            long after = Heap(); rangeBase = after; lastHeap = after;
            Plugin.Log.LogInfo($"[Alloc] memory cleaned ({why}): heap {before / 1048576} -> {after / 1048576} MB in {sw.ElapsedMilliseconds} ms");
        }
    }
}
