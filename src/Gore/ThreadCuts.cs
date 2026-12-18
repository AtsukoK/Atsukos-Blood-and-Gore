using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.92 (log of 1.0.91: refine 61% + clip 16% of all cutting time; drawn gear holes 8.9 ms median, 51 over 16 ms, max 37):
    // drawn gear holes (already made in the frames after the hit since 1.0.90) are refined and cut on a thread-pool thread.
    // Begin (copies) and End (mesh write + rebind) stay on the main thread; Tick finishes done jobs, at most a few per frame.
    // One job per renderer at a time: a second hole on it waits (After) until the first is written.
    // 1.0.93: drawn skin / clothes holes too (setting "Cut skin on a background thread"); their flesh bowl waits (Wait).
    internal static class ThreadCuts
    {
        sealed class Pend { public SkinnedMeshRenderer Key; public GoreMesh.CutJob Job; public Action<GoreMesh.CutJob> Done; }
        static readonly List<Pend> pend = new List<Pend>();
        static readonly Dictionary<SkinnedMeshRenderer, List<Action>> waiting = new Dictionary<SkinnedMeshRenderer, List<Action>>();
        internal static int Stale;
        static readonly System.Diagnostics.Stopwatch writeWatch = new System.Diagnostics.Stopwatch();
        const double WriteBudgetMs = 2.0;
        // per kind: 0 = gear, 1 = skin / clothes (1.0.93), 2 = hidden detail levels (1.0.94)
        static readonly string[] kindName = { "gear", "skin", "hidden lod" };
        static readonly int[] count = new int[3];
        static readonly double[] bgSum = new double[3], bgWorst = new double[3], mainWorst = new double[3], mainSum = new double[3];
        static readonly string[] worstWhat = new string[3];
        static float nextReport;

        // 1.0.93: one Hole's background skin cuts; its flesh bowl stays hidden until they are all written (or 0.5 s at most)
        internal sealed class Wait
        {
            int left; Renderer target; float deadline;
            internal void Add() { left++; }
            internal void Done() { if (--left <= 0) { left = 0; Reveal(); } }
            internal void Show(Renderer r)
            {
                if (left <= 0 || r == null) return;
                target = r; r.enabled = false; deadline = Time.time + 1.5f;   // 1.0.94: 0.5 -> 1.5 s (writes are spread by time now)
                waits.Add(this);
            }
            internal bool Overdue => Time.time >= deadline;
            internal void Reveal()
            {
                if (target != null) target.enabled = true;
                target = null;
            }
            internal bool Open => target != null;
        }
        static readonly List<Wait> waits = new List<Wait>();

        internal static bool Busy(SkinnedMeshRenderer s)
        {
            foreach (var x in pend) if (x.Key == s) return true;
            return false;
        }

        internal static void After(SkinnedMeshRenderer s, Action run)
        {
            if (!waiting.TryGetValue(s, out var l)) waiting[s] = l = new List<Action>();
            l.Add(run);
        }

        internal static void Start(SkinnedMeshRenderer s, GoreMesh.CutJob job, Action<GoreMesh.CutJob> done)
        {
            job.Frame = Time.frameCount;
            pend.Add(new Pend { Key = s, Job = job, Done = done });
            if (!ThreadPool.QueueUserWorkItem(_ => GoreMesh.Run(job))) GoreMesh.Run(job);   // no pool: do it here (old behaviour)
        }

        internal static int FramesOf(GoreMesh.CutJob j) => Time.frameCount - j.Frame;

        internal static void Note(int k, double main, double bg, string what)
        {
            count[k]++; bgSum[k] += bg; mainSum[k] += main;
            if (bg > bgWorst[k]) bgWorst[k] = bg;
            if (main > mainWorst[k]) { mainWorst[k] = main; worstWhat[k] = what; }
        }

        internal static void Tick()
        {
            // finished jobs: written in start order. 1.0.94: by time, not count (3 big writes in one blast frame could still add up
            // to 10-15 ms): about 2 ms of writes a frame, at least one
            int written = 0;
            writeWatch.Restart();
            for (int i = 0; i < pend.Count; i++)
            {
                if (written > 0 && writeWatch.Elapsed.TotalMilliseconds >= WriteBudgetMs) break;
                var x = pend[i];
                if (!x.Job.Done) continue;
                pend.RemoveAt(i); i--;
                written++;
                try { x.Done(x.Job); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] background cut finish: " + e.Message); }
            }
            // holes that waited for a renderer: back in the gear-hole line once its job is written
            if (waiting.Count > 0)
            {
                List<SkinnedMeshRenderer> free = null;
                foreach (var kv in waiting) if (kv.Key == null || !Busy(kv.Key)) (free ?? (free = new List<SkinnedMeshRenderer>())).Add(kv.Key);
                if (free != null)
                    foreach (var k in free)
                    {
                        var l = waiting[k]; waiting.Remove(k);
                        if (k == null) continue;
                        foreach (var run in l) VcLink.Soon("hole (waited)", run);
                    }
            }
            // bowls whose cuts are done or took too long
            for (int i = waits.Count - 1; i >= 0; i--)
            {
                var w = waits[i];
                if (!w.Open) { waits.RemoveAt(i); continue; }
                if (w.Overdue) { w.Reveal(); waits.RemoveAt(i); }
            }
            if (count[0] + count[1] + count[2] > 0 && Time.time >= nextReport)
            {
                nextReport = Time.time + 30f;
                for (int k = 0; k < 3; k++)
                {
                    if (count[k] == 0) continue;
                    Plugin.Log.LogInfo($"[Gore] background {kindName[k]} cuts (last 30 s): {count[k]}, background {bgSum[k]:0} ms in all (worst {bgWorst[k]:0.0}), " +
                        $"main thread {mainSum[k] / count[k]:0.0} ms avg, worst {mainWorst[k]:0.0}: {worstWhat[k]}");
                    count[k] = 0; bgSum[k] = bgWorst[k] = mainWorst[k] = mainSum[k] = 0; worstWhat[k] = null;
                }
                Plugin.Log.LogInfo($"[Gore] background cuts: cut again {Stale}, still running {pend.Count}, bowls waiting {waits.Count}; skin bakes {Cutter.BakesMade}, reused within a hit {Cutter.BakesSaved}");
                Stale = 0;
            }
        }
    }
}
