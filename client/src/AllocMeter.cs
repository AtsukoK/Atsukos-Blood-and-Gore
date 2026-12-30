using System;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Scripting;

namespace Atsuko.BloodFlow
{
    internal static class AllocMeter
    {
        internal const int PUpdate = 0, PLate = 1, PGui = 2, PGore = 3, PGoreLate = 4, PHits = 5, PCams = 6;
        static readonly string[] names = { "update", "late update", "GUI", "gore update", "gore late", "hits", "cameras" };
        static readonly long[] sum = new long[names.Length];
        static readonly int[] calls = new int[names.Length];
        static readonly long[] hsum = new long[names.Length];
        static bool broken;

        static bool threadBroken, threadTested; static byte[] probe;
        internal static long Now()
        {
            if (broken) return 0;
            if (!threadTested)
            {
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
        static Unity.Profiling.ProfilerRecorder gcRec; static int gcState;
        static long gcSum, gcWorst; static int gcFrames, gcLastFrame = -1;
        static void GcInit()
        {
            gcState = -1;
            try { gcRec = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Memory, "GC Allocated In Frame"); if (gcRec.Valid) gcState = 1; }
            catch (Exception e) { Plugin.Log.LogInfo("[Alloc] garbage counter: " + e.Message); }
            Plugin.Log.LogInfo("[Alloc] garbage counter " + (gcState == 1 ? "on (exact game garbage per part)" : "not available (heap size used)"));
        }
        internal static bool Exact => gcState == 1;
        internal static string FrameGarbage() { if (gcState != 1) return ""; try { return $", garbage made last frame {gcRec.LastValue / 1048576.0:0.00} MB"; } catch { return ""; } }
        internal static long H()
        {
            if (gcState == 0) GcInit();
            if (gcState == 1) { try { return ((long)Time.frameCount << 40) + gcRec.CurrentValue + 1; } catch { gcState = -1; } }
            return Heap();
        }
        internal static void HEnd(int part, long h0)
        {
            if (h0 == 0) return; long h1 = H();
            if (gcState == 1 && (h1 >> 40) != (h0 >> 40)) return;
            long d = h1 - h0; if (d > 0) hsum[part] += d;
        }
        static void GcFrame()
        {
            if (gcState != 1) return; int f = Time.frameCount; if (f == gcLastFrame) return; gcLastFrame = f;
            try { long v = gcRec.LastValue; gcSum += v; if (v > gcWorst) gcWorst = v; gcFrames++; } catch { }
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
            GcFrame();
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
                $"this mod {ours / 1048576.0:0.0} MB{(threadBroken ? "" : " (own thread)")} ({(grew > 0 ? 100.0 * ours / grew : 0):0}% of the growth): {parts}{(Range.Active ? "; in the test range" : "")}; {GcLine(secs)}; Blood & Gore update by part (MB): {Blood.AllocParts()}; {(Exact ? "GAME GARBAGE made by this mod's parts (exact, MB)" : "GAME heap growth seen during this mod's parts (all threads, MB)")}: {HParts()}; blood parts: {Blood.HeapParts()}; gore parts: {Atsuko.Gore.Plugin.HeapParts()}");
            Array.Clear(sum, 0, sum.Length); Array.Clear(calls, 0, calls.Length); Array.Clear(hsum, 0, hsum.Length); gcSum = 0; gcWorst = 0; gcFrames = 0;
            lastHeap = heap; lastAt = now; nextReport = now + 30f;
        }

        static string GcLine(float secs)
        {
            if (gcState != 1) return "garbage counter off";
            if (gcFrames > 100 && gcSum == 0) { gcState = -1; return "garbage counter gave 0 (not counted in this build; heap size used from now)"; }
            return $"GAME GARBAGE in all (every mod + the game) {gcSum / 1048576.0:0.0} MB ({gcSum / 1048576.0 / secs:0.0} MB/s), worst frame {gcWorst / 1048576.0:0.00} MB";
        }

        static string HParts()
        {
            var sb = new System.Text.StringBuilder(); long all = 0;
            for (int i = 0; i < names.Length; i++) { all += hsum[i]; if (hsum[i] > 256 * 1024) sb.Append(names[i]).Append(' ').Append((hsum[i] / 1048576.0).ToString("0.0")).Append(", "); }
            return (all / 1048576.0).ToString("0.0") + " in all" + (sb.Length > 0 ? " (" + sb.ToString().TrimEnd(',', ' ') + ")" : "");
        }

        static long rangeBase; static bool wasActive; static float quietAt;
        static void RangeSafety(float now)
        {
            bool act = Range.Active;
            if (act && !wasActive) rangeBase = Heap();
            if (!act && wasActive) Collect("left the test range");
            wasActive = act;
            if (!act || Plugin.RangeFreeMemGB == null || Plugin.RangeFreeMemGB.Value <= 0f) return;
            if (Airborne.Count > 0) quietAt = now + 3f;
            long over = Heap() - rangeBase - (long)(Plugin.RangeFreeMemGB.Value * 1073741824.0);
            if (over > 0 && (now >= quietAt || over > 1073741824L)) Collect("test range heap grew past " + Plugin.RangeFreeMemGB.Value.ToString("0.#") + " GB");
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
