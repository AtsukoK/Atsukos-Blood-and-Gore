using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class ThreadCuts
    {
        sealed class Pend { public SkinnedMeshRenderer Key; public GoreMesh.CutJob Job; public Action<GoreMesh.CutJob> Done; }
        static readonly List<Pend> pend = new List<Pend>();
        static readonly Dictionary<SkinnedMeshRenderer, List<Action>> waiting = new Dictionary<SkinnedMeshRenderer, List<Action>>(Atsuko.BloodFlow.Spt5.PtrEq<SkinnedMeshRenderer>.I);
        internal static int Stale;
        static readonly System.Diagnostics.Stopwatch writeWatch = new System.Diagnostics.Stopwatch();
        const double WriteBudgetMs = 2.0;
        static readonly string[] kindName = { "gear", "skin", "hidden lod" };
        static readonly int[] count = new int[3];
        static readonly double[] bgSum = new double[3], bgWorst = new double[3], mainWorst = new double[3], mainSum = new double[3];
        static readonly string[] worstWhat = new string[3];
        static float nextReport;

        internal sealed class Wait
        {
            int left; Renderer target; float deadline;
            internal void Add() { left++; }
            internal void Done() { if (--left <= 0) { left = 0; Reveal(); } }
            internal void Show(Renderer r)
            {
                if (left <= 0 || r == null) return;
                target = r; r.enabled = false; deadline = Time.time + 1.5f;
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
            if (!Crew.Queue(_ => GoreMesh.Run(job))) GoreMesh.Run(job);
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
