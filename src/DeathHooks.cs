using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using HarmonyLib;

namespace Atsuko.BloodFlow
{
    internal static class DeathHooks
    {
        static bool installed; static Harmony h;
        static readonly Dictionary<MethodBase, string> names = new Dictionary<MethodBase, string>();
        static readonly List<(int f, string n, double ms)> log = new List<(int, string, double)>();
        static readonly Regex Want = new Regex("dead|death|kill|die|ApplyDamage|ApplyShot", RegexOptions.IgnoreCase);
        static readonly double TickMs = 1000.0 / Stopwatch.Frequency;

        internal static void Install()
        {
            if (installed) return; installed = true;
            try
            {
                h = new Harmony("atsuko.bloodandgore.deathhooks");
                var pre = new HarmonyMethod(typeof(DeathHooks).GetMethod(nameof(Pre), BindingFlags.NonPublic | BindingFlags.Static)) { priority = Priority.First + 100 };
                var post = new HarmonyMethod(typeof(DeathHooks).GetMethod(nameof(Fin), BindingFlags.NonPublic | BindingFlags.Static)) { priority = Priority.Last - 100 };
                var targets = Harmony.GetAllPatchedMethods().Where(m => Want.IsMatch(m.Name)).ToList();
                foreach (var extra in new[] { AccessTools.Method(typeof(EFT.Player), "OnDead"), AccessTools.Method(typeof(EFT.Player), "OnBeenKilledByAggressor"),
                                              AccessTools.Method(typeof(EFT.Player), "CreateCorpse") })
                    if (extra != null && !targets.Contains(extra)) targets.Add(extra);
                int nT = 0, nP = 0;
                foreach (var m in targets)
                {
                    if (m == null || m.DeclaringType == null || m.DeclaringType.Assembly == typeof(DeathHooks).Assembly) continue;
                    if (m.IsAbstract || m.ContainsGenericParameters) continue;
                    var info = Harmony.GetPatchInfo(m);
                    string tgt = m.DeclaringType.Name + "." + m.Name;
                    var list = new List<(Patch p, string kind)>();
                    if (info != null)
                    {
                        foreach (var p in info.Prefixes) list.Add((p, "prefix"));
                        foreach (var p in info.Postfixes) list.Add((p, "postfix"));
                        foreach (var p in info.Finalizers) list.Add((p, "finalizer"));
                        foreach (var p in info.Transpilers) Plugin.Log.LogInfo($"[DeathHooks] {p.owner} transpiler on {tgt} (inside TOTAL, not timed alone)");
                    }
                    try { h.Patch(m, prefix: pre, finalizer: post); names[m] = "TOTAL " + tgt; nT++; }
                    catch (Exception e) { Plugin.Log.LogInfo($"[DeathHooks] cannot time {tgt}: {e.Message}"); }
                    foreach (var (p, kind) in list)
                    {
                        var pm = p.PatchMethod;
                        if (pm == null || names.ContainsKey(pm) || pm.DeclaringType?.Assembly == typeof(DeathHooks).Assembly && p.owner == h.Id) continue;
                        try { h.Patch(pm, prefix: pre, finalizer: post); names[pm] = $"{p.owner} {kind} on {tgt} ({pm.DeclaringType?.Name}.{pm.Name})"; nP++; }
                        catch (Exception e) { Plugin.Log.LogInfo($"[DeathHooks] cannot time {p.owner} {kind} on {tgt}: {e.Message}"); }
                    }
                }
                Plugin.Log.LogInfo($"[DeathHooks] timing {nT} death methods and {nP} mod patches on them");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[DeathHooks] " + e); }
        }

        static void Pre(out long __state) { __state = Stopwatch.GetTimestamp(); }
        static Exception Fin(Exception __exception, long __state, MethodBase __originalMethod)
        {
            if (installed && __originalMethod != null && names.TryGetValue(__originalMethod, out var n))
            {
                double ms = (Stopwatch.GetTimestamp() - __state) * TickMs;
                lock (log) if (log.Count < 20000) log.Add((UnityEngine.Time.frameCount, __exception != null ? n + " [threw]" : n, ms));
            }
            return __exception;
        }

        internal static void Reset() { lock (log) log.Clear(); }

        internal static void Flush(int kill, string mode)
        {
            List<(int f, string n, double ms)> c; lock (log) { c = new List<(int, string, double)>(log); log.Clear(); }
            int kf = Bodies.LastDeathFrame;
            string Sum(IEnumerable<(int f, string n, double ms)> xs)
            {
                var g = xs.GroupBy(x => x.n).Select(x => (n: x.Key, ms: x.Sum(y => y.ms), cnt: x.Count())).OrderByDescending(x => x.ms).Where(x => x.ms >= 0.05).ToList();
                return g.Count == 0 ? "-" : string.Join(" | ", g.Select(x => $"{x.ms:0.00} ms {x.n}{(x.cnt > 1 ? " x" + x.cnt : "")}"));
            }
            Plugin.Log.LogInfo($"[DeathHooks] kill {kill}{mode} KILL FRAME: {Sum(c.Where(x => x.f == kf))}");
            Plugin.Log.LogInfo($"[DeathHooks] kill {kill}{mode} REST OF 4 s: {Sum(c.Where(x => x.f != kf))}");
        }
    }
}
