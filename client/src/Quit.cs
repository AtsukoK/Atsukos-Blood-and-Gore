using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class Quit
    {
        internal static volatile bool Ending;
        static readonly List<Thread> threads = new List<Thread>();
        static bool on;

        internal static void Init()
        {
            if (on) return;
            on = true;
            try { Application.quitting += Stop; }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] quit signal not hooked: " + e.Message); }
        }
        internal static Thread Own(Thread t) { lock (threads) threads.Add(t); return t; }

        static void Stop()
        {
            try
            {
                Ending = true;
                Atsuko.Gore.Crew.Sched.Wake();
                Thread[] all; lock (threads) all = threads.ToArray();
                var sw = System.Diagnostics.Stopwatch.StartNew(); int left = 0;
                foreach (var t in all)
                    try { if (t.IsAlive && !t.Join((int)Math.Max(0L, 1500L - sw.ElapsedMilliseconds))) left++; } catch { }
                Plugin.Log.LogInfo($"[Blood & Gore] closing: {all.Length - left} of {all.Length} background threads ended in {sw.ElapsedMilliseconds} ms");
            }
            catch { }
        }
    }
}
