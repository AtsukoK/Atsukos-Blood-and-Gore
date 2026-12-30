using System.Diagnostics;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class FramePhases
    {
        static int frame = -1, fixedFrame = -1, camFrame = -1;
        static long fixed1, upd, late, cull1, postN; static int nFixed, nCams;
        static double pCycle, pHeapMB; static long heapAt; static double pPhysPrev, pPhys, pScripts, pToCull, pCams, pAfter; static int pFixedPrev, pFixed, pCamsN;
        static double f = 1000.0 / Stopwatch.Frequency;
        internal static void Fixed()
        {
            int fc = Time.frameCount;
            if (fc != fixedFrame) { fixedFrame = fc; fixed1 = Stopwatch.GetTimestamp(); nFixed = 0; }
            nFixed++;
        }
        internal static void UpdateStart()
        {
            long now = Stopwatch.GetTimestamp(); int fc = Time.frameCount;
            if (fc == frame) return;
            bool fixedNow = fixedFrame == fc;
            long start = fixedNow ? fixed1 : now;
            if (frame >= 0 && upd != 0)
            {
                pScripts = late > upd ? (late - upd) * f : 0;
                bool cam = camFrame == frame && cull1 != 0;
                pToCull = cam && cull1 > late ? (cull1 - late) * f : 0;
                pCams = cam && postN > cull1 ? (postN - cull1) * f : 0;
                long endDraw = cam && postN > late ? postN : late;
                pAfter = start > endDraw ? (start - endDraw) * f : 0;
                pCamsN = cam ? nCams : 0;
            }
            pPhysPrev = pPhys; pFixedPrev = pFixed;
            pPhys = fixedNow ? (now - fixed1) * f : 0; pFixed = fixedNow ? nFixed : 0;
            pCycle = upd != 0 ? (now - upd) * f : 0;
            try { long h = AllocMeter.Heap(); pHeapMB = heapAt != 0 ? (h - heapAt) / 1048576.0 : 0; heapAt = h; } catch { }
            frame = fc; upd = now; late = 0; cull1 = 0; postN = 0;
        }
        internal static void LateEnd() { if (Time.frameCount == frame) late = Stopwatch.GetTimestamp(); }
        internal static void PreCull(Camera c)
        {
            int fc = Time.frameCount;
            if (fc != camFrame) { camFrame = fc; cull1 = Stopwatch.GetTimestamp(); nCams = 0; postN = cull1; }
            nCams++;
        }
        internal static void PostRender(Camera c) { if (Time.frameCount == camFrame) postN = Stopwatch.GetTimestamp(); }
        static bool hooked;
        internal static void Hook()
        {
            if (hooked) return; hooked = true;
            try { Spt5.AddPreCull(PreCull); Spt5.AddPostRender(PostRender); }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Hitch] camera timing not hooked: " + e.Message); }
        }
        internal static string Line() =>
            $"cycle {pCycle:0} ms: scripts + animation {pScripts:0.0}, to cameras {pToCull:0.0}, cameras {pCams:0.0} ({pCamsN} renders), after (GPU / present / early frame) {pAfter:0.0}, physics + first scripts {pPhys:0.0} ({pFixed} steps), unaccounted {pCycle - pScripts - pToCull - pCams - pAfter - pPhys:0.0}; game heap this frame {pHeapMB:+0.0;-0.0} MB{(pHeapMB < -20 ? " (COLLECTED)" : "")}{AllocMeter.FrameGarbage()}; {Step()}";
        static string Step() { try { return $"physics step {Time.fixedDeltaTime * 1000f:0.####} ms, max frame {Time.maximumDeltaTime * 1000f:0} ms, time scale {Time.timeScale:0.##}, simulation {Physics.simulationMode}"; } catch (System.Exception e) { return "physics step ? " + e.Message; } }
    }
}
