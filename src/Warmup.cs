using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.0.80 (user + tester: the first head explode of a session took ~3x the later ones: 20.7 vs 7.4 ms, 49 vs 15-18 ms): Mono
    // compiles each method the first time it runs, and the first head explode / cut / blast touches a large part of this DLL at once.
    // A low-priority background thread compiles every method of this DLL while the game loads (RuntimeHelpers.PrepareMethod: compiles
    // only, runs nothing, no Unity calls, no static constructors). Fuck This JIT does the same from its recording, but only on the
    // launch AFTER a session with the same build; this covers the first launch after every update and players without it.
    // At the start of each raid the gore materials are made once (their shaders' first-use setup), off the hit frame.
    internal static class Warmup
    {
        internal static void Start()
        {
            try
            {
                var t = new Thread(Run) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Blood & Gore warm-up" };
                t.Start();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] warm-up not started: " + e.Message); }
        }

        static void Run()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int done = 0, failed = 0;
            try
            {
                Thread.Sleep(2000);   // let the game's own loading go first
                Type[] types;
                try { types = typeof(Warmup).Assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                foreach (var t in types)
                {
                    if (t == null || t.ContainsGenericParameters) continue;
                    MethodBase[] ms;
                    try { ms = Concat(t.GetMethods(all), t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)); }
                    catch { continue; }
                    foreach (var m in ms)
                    {
                        if (m.IsAbstract || m.ContainsGenericParameters || (m.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0 || (m.Attributes & MethodAttributes.PinvokeImpl) != 0) continue;
                        try { RuntimeHelpers.PrepareMethod(m.MethodHandle); done++; }
                        catch { failed++; }
                    }
                }
            }
            catch (Exception e) { Log("[Blood & Gore] warm-up stopped: " + e.Message); return; }
            Log($"[Blood & Gore] warm-up: {done} methods compiled ahead in {sw.ElapsedMilliseconds} ms (background){(failed > 0 ? $", {failed} skipped" : "")}");
        }

        static MethodBase[] Concat(MethodInfo[] a, ConstructorInfo[] b)
        {
            var r = new MethodBase[a.Length + b.Length];
            Array.Copy(a, r, a.Length); Array.Copy(b, 0, r, a.Length, b.Length);
            return r;
        }

        // BepInEx's log is thread-safe
        static void Log(string s) { try { Plugin.Log.LogInfo(s); } catch { } }

        // at the start of each raid (main thread): the gore materials once, so the first hit does not set the shaders up
        static object warmedWorld;
        internal static void Raid(object world)
        {
            if (ReferenceEquals(world, warmedWorld)) return;
            warmedWorld = world;
            try
            {
                if (Atsuko.Gore.Plugin.Flesh != null) { var m = Atsuko.Gore.Cutter.FleshMat(0, 0.05f); UnityEngine.Object.Destroy(m); }
                if (Atsuko.Gore.Gibs.HeadReady) Atsuko.Gore.Gibs.HeadMat(true);   // kept: the shared one
                if (Atsuko.Gore.Gibs.HeadReady) Atsuko.Gore.Gibs.HeadBloodyMat();   // kept: the shared one
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] raid warm-up: " + e.Message); }
        }
    }
}
