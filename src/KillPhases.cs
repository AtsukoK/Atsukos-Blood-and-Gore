using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.LowLevel;

namespace Atsuko.BloodFlow
{
    internal static class KillPhases
    {
        internal static readonly bool On = Environment.GetEnvironmentVariable("BG_KILLPHASES") == "1";
        sealed class Marker { }
        const int Ring = 512, Max = 260, After = 60;
        static readonly List<string> names = new List<string>();
        static readonly float[][] ring = Enumerable.Range(0, Ring).Select(_ => new float[Max]).ToArray();
        static readonly int[] frameOf = new int[Ring];
        static long last; static int cur, killAt = -1; static string killMode = "";
        static bool installed; static long camT;
        sealed class Group { public int N; public double[][] Sum = Enumerable.Range(0, 7).Select(_ => new double[Max]).ToArray(); }
        static readonly Dictionary<string, Group> groups = new Dictionary<string, Group>();

        internal static void Install()
        {
            if (!On || installed) return; installed = true;
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                var ph = loop.subSystemList[i]; if (ph.subSystemList == null || ph.subSystemList.Length == 0) continue;
                var l = new List<PlayerLoopSystem>();
                if (names.Count == 0) l.Add(new PlayerLoopSystem { type = typeof(Marker), updateDelegate = Begin });
                foreach (var s in ph.subSystemList)
                {
                    int id = names.Count; if (id >= Max - 40) { l.Add(s); continue; }
                    names.Add((ph.type?.Name ?? "?") + "/" + (s.type?.Name ?? "?"));
                    l.Add(s);
                    l.Add(new PlayerLoopSystem { type = typeof(Marker), updateDelegate = () => { long t = Stopwatch.GetTimestamp(); ring[cur][id] += (float)((t - last) * 1000.0 / Stopwatch.Frequency); last = t; } });
                }
                ph.subSystemList = l.ToArray(); loop.subSystemList[i] = ph;
            }
            PlayerLoop.SetPlayerLoop(loop);
            if (Environment.GetEnvironmentVariable("BG_KILLSCRIPTS") == "1") try { TimeScripts(); } catch (Exception e) { Plugin.Log.LogWarning("[KillPhases] scripts: " + e.Message); }
            if (Environment.GetEnvironmentVariable("BG_KILLSOUNDS") == "1") try { WatchSounds(); } catch (Exception e) { Plugin.Log.LogWarning("[KillPhases] sounds: " + e.Message); }
            Camera.onPreCull += c => { camT = Stopwatch.GetTimestamp(); };
            Camera.onPreRender += c => { long t = Stopwatch.GetTimestamp(); Add("cam " + c.name + ": cull", (t - camT) * 1000.0 / Stopwatch.Frequency); camT = t; };
            Camera.onPostRender += c => { long t = Stopwatch.GetTimestamp(); Add("cam " + c.name + ": draw", (t - camT) * 1000.0 / Stopwatch.Frequency); camT = t; };
            Plugin.Log.LogInfo($"[KillPhases] watching {names.Count} steps of the frame");
        }
        static int own = -1, gcSeen = -1; static readonly Dictionary<string, int> extra = new Dictionary<string, int>();
        internal static void Add(string what, double ms)
        {
            if (!installed) return;
            if (!extra.TryGetValue(what, out int id)) { id = names.Count; if (id >= Max) return; names.Add("* " + what); extra[what] = id; }
            ring[cur][id] += (float)ms;
        }
        static void Begin()
        {
            long t = Stopwatch.GetTimestamp(); if (last == 0) last = t;
            Add("between frames (outside the steps)", (t - last) * 1000.0 / Stopwatch.Frequency);
            int gc = GC.CollectionCount(0); if (gc != gcSeen) { if (gcSeen >= 0) Add("memory clean-ups (count)", gc - gcSeen); gcSeen = gc; }
            try { Slow(); } catch (Exception e) { Plugin.Log.LogWarning("[KillPhases] " + e.Message); }
            cur = Time.frameCount % Ring; Array.Clear(ring[cur], 0, Max); frameOf[cur] = Time.frameCount; last = t;
            if (killAt > 0 && Time.frameCount > killAt + After + 2) { int k = killAt; killAt = -1; try { Take(k); } catch (Exception e) { Plugin.Log.LogWarning("[KillPhases] " + e.Message); } }
        }
        static int slowSaid;
        static void Slow()
        {
            int f = Time.frameCount - 1; if (killAt <= 0 || f < killAt || frameOf[cur] != f || slowSaid >= 30) return;
            double sum = 0; for (int i = 0; i < names.Count; i++) if (!names[i].StartsWith("* ")) sum += ring[cur][i];
            if (sum < 40) return; slowSaid++;
            Plugin.Log.LogInfo($"[KillPhases] SLOW frame, {f - killAt} after the shot, {sum:0} ms: " + string.Join(", ", Enumerable.Range(0, names.Count).Where(i => ring[cur][i] > 0.8f).OrderByDescending(i => ring[cur][i]).Take(16).Select(i => names[i] + " " + ring[cur][i].ToString("0.0"))));
        }
        static int soundsSaid;
        static void WatchSounds()
        {
            var h = new HarmonyLib.Harmony("atsuko.bloodandgore.killsounds"); int n = 0; var pre = new HarmonyLib.HarmonyMethod(typeof(KillPhases), nameof(Sound));
            foreach (var m in typeof(AudioSource).GetMethods(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly).Where(x => x.Name.StartsWith("Play")))
                try { h.Patch(m, prefix: pre); n++; } catch (Exception e) { Plugin.Log.LogInfo("[KillPhases] not watched: " + m + " " + e.Message); }
            Plugin.Log.LogInfo($"[KillPhases] watching {n} ways to start a sound");
        }
        static bool Sound(AudioSource __instance, object[] __args, System.Reflection.MethodBase __originalMethod)
        {
            if (killAt < 0 || frameOf[cur] < killAt || frameOf[cur] > killAt + 4) return true;
            var sc = __args.Length > 0 && __args[0] is AudioClip sa ? sa : __instance.clip; bool str = sc != null && sc.loadType == AudioClipLoadType.Streaming; bool mute = killMode == "MUTED" || (killMode == "NO-STREAMED" && str) || (killMode == "ONLY-STREAMED" && !str); Add("sounds started (count)", 1);
            if (soundsSaid++ < 400)
            {
                var c = __args.Length > 0 && __args[0] is AudioClip ac ? ac : __instance.clip;
                string who = string.Join(" < ", new StackTrace(2, false).GetFrames().Select(x => x.GetMethod()).Where(x => x != null && x.DeclaringType != null && x.DeclaringType != typeof(AudioSource)).Take(5).Select(x => x.DeclaringType.Name + "." + x.Name));
                Plugin.Log.LogInfo($"[KillSounds] {killMode} +{frameOf[cur] - killAt} {__originalMethod.Name}: " + (c == null ? "no clip" : $"{c.name}, {c.length:0.0} s, {c.channels} ch, {c.frequency} Hz, {c.loadType}, {c.loadState}, preload {c.preloadAudioData}, background {c.loadInBackground}") + (mute ? " MUTED" : "") + " by " + who);
            }
            return !mute;
        }
        static void TimeScripts()
        {
            var h = new HarmonyLib.Harmony("atsuko.bloodandgore.killphases"); int n = 0;
            var pre = new HarmonyLib.HarmonyMethod(typeof(KillPhases), nameof(Pre)); var post = new HarmonyLib.HarmonyMethod(typeof(KillPhases), nameof(Post));
            var types = new List<Type>();
            foreach (var a in BepInEx.Bootstrap.Chainloader.PluginInfos.Values.Where(x => x.Instance != null).Select(x => x.Instance.GetType().Assembly).Distinct())
            { Type[] ts; try { ts = a.GetTypes(); } catch (System.Reflection.ReflectionTypeLoadException e) { ts = e.Types.Where(x => x != null).ToArray(); } types.AddRange(ts); }
            types.AddRange(typeof(EFT.GameWorld).Assembly.GetTypes().Where(x => x.Name.Contains("TickListener") || x == typeof(EFT.GameWorld) || x.Name == "EffectsController" || x.Name == "Effects" || x.Name == "BetterAudio" || x.Name == "MonoBehaviourSingleton" || x.Name == "AsyncWorker" || x.Name == "JobScheduler"));
            foreach (var t in types) foreach (var name in new[] { "Update", "LateUpdate" })
                try { if (!typeof(MonoBehaviour).IsAssignableFrom(t) || t.ContainsGenericParameters) continue; var m = t.GetMethod(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null); if (m == null || m.IsAbstract) continue; h.Patch(m, pre, post); n++; } catch { }
            Plugin.Log.LogInfo($"[KillPhases] timing {n} scripts of the mods and the game");
        }
        static readonly Dictionary<System.Reflection.MethodBase, string> scripts = new Dictionary<System.Reflection.MethodBase, string>();
        static void Pre(out long __state) => __state = Stopwatch.GetTimestamp();
        static void Post(long __state, System.Reflection.MethodBase __originalMethod)
        {
            if (!scripts.TryGetValue(__originalMethod, out var s)) scripts[__originalMethod] = s = $"script {__originalMethod.DeclaringType.FullName}.{__originalMethod.Name}";
            double ms = (Stopwatch.GetTimestamp() - __state) * 1000.0 / Stopwatch.Frequency; if (ms > 0.3) Add(s, ms);
        }
        internal static void Shot(string mode) { if (On) { Install(); killAt = frameOf[cur]; killMode = mode;    } }
        static void Take(int k)
        {
            if (!groups.TryGetValue(killMode, out var g)) groups[killMode] = g = new Group(); g.N++;
            void Sum(int b, int f0, int f1) { int n = 0; for (int f = f0; f <= f1; f++) if (frameOf[f % Ring] == f) n++; if (n == 0) return; for (int f = f0; f <= f1; f++) if (frameOf[f % Ring] == f) for (int i = 0; i < names.Count; i++) g.Sum[b][i] += ring[f % Ring][i] / n; }
            Sum(0, k - 61, k - 2); for (int j = 0; j < 5; j++) Sum(1 + j, k + j, k + j); Sum(6, k + 5, k + After - 1);
        }
        internal static void Report()
        {
            if (!On) return;
            foreach (var kv in groups)
            {
                var g = kv.Value; var sb = new StringBuilder($"[KillPhases] {kv.Key}: {g.N} kills; ms per step: before | shot frame | +1 | +2 | +3 | +4 | +5..59");
                string Row(Func<int, double> v) => string.Join(" | ", Enumerable.Range(0, 7).Select(b => (v(b) / g.N).ToString("0.00")));
                sb.Append("\n   WHOLE FRAME (steps): " + Row(b => Enumerable.Range(0, names.Count).Where(i => !names[i].StartsWith("* ")).Sum(i => g.Sum[b][i])));
                foreach (int i in Enumerable.Range(0, names.Count).OrderByDescending(i => Enumerable.Range(1, 6).Max(b => g.Sum[b][i])).Where(i => Enumerable.Range(0, 7).Any(b => g.Sum[b][i] / g.N > 0.15)))
                    sb.Append("\n   " + names[i] + ": " + Row(b => g.Sum[b][i]));
                Plugin.Log.LogInfo(sb.ToString());
            }
        }
    }
}
