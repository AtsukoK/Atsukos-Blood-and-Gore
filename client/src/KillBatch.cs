using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Configuration;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class KillBatch
    {
        static readonly string file = Environment.GetEnvironmentVariable("BG_BATCH");
        internal static bool On => !string.IsNullOrEmpty(file);
        internal static string Name = "", Top;
        internal static bool Skin;
        static readonly Queue<string> todo = new Queue<string>(); static string lineNow;
        internal static void Again() { Restore(); near.Clear(); late.Clear(); calm.Clear(); shotAt = -1f; var l = todo.ToList(); todo.Clear(); if (lineNow != null) todo.Enqueue(lineNow); foreach (var x in l) todo.Enqueue(x); }
        static DateTime read; static bool waiting; static float lookAt; static int warned;
        static readonly List<(string name, List<(ConfigEntryBase e, string v)> set)> arms = new List<(string, List<(ConfigEntryBase, string)>)>();
        static readonly HashSet<string> bare = new HashSet<string>(); internal static bool IsBare(string arm) => arm != null && bare.Contains(arm);
        static readonly Dictionary<ConfigEntryBase, string> was = new Dictionary<ConfigEntryBase, string>();
        static readonly Dictionary<ConfigFile, bool> saveWas = new Dictionary<ConfigFile, bool>();

        static void Read()
        {
            read = File.GetLastWriteTimeUtc(file); waiting = false;
            foreach (var l in File.ReadAllLines(file)) { var t = l.Trim(); if (t.Length > 0 && t[0] != '#') todo.Enqueue(t); }
            Plugin.Log.LogInfo($"[Batch] {todo.Count} lines read");
        }

        internal static bool Next(float now, out bool finished)
        {
            finished = false;
            if (now < lookAt) return false; lookAt = now + 0.5f;
            if (read == default) Read();
            else if (waiting && File.GetLastWriteTimeUtc(file) != read) Read();
            if (waiting) return false;
            while (todo.Count > 0)
            {
                string line = todo.Dequeue();
                if (line == "wait") { waiting = true; Plugin.Log.LogInfo("[Batch] waiting for new lines"); return false; }
                lineNow = line; try { Setup(line); return true; } catch (Exception e) { Plugin.Log.LogWarning($"[Batch] BAD LINE '{line}': {e.Message}"); Restore(); }
            }
            finished = true; return false;
        }

        static ConfigEntryBase Entry(string n)
        {
            if (n.StartsWith("@"))
            {
                foreach (var pi in BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins.Values)
                    if (pi.Instance is BepInEx.Unity.IL2CPP.BasePlugin bp) foreach (var kv in bp.Config) if (kv.Key.Key == n.Substring(1)) return kv.Value;
                throw new Exception("no mod setting " + n);
            }
            foreach (var t in new[] { typeof(Atsuko.Gore.Plugin), typeof(Plugin) })
            { var f = t.GetField(n, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public); if (f?.GetValue(null) is ConfigEntryBase e) return e; }
            throw new Exception("no setting " + n);
        }
        static List<(ConfigEntryBase, string)> Sets(string s)
        {
            var o = new List<(ConfigEntryBase, string)>();
            foreach (var p in s.Split(';')) { var t = p.Trim(); if (t.Length == 0 || t == "bare") continue; int i = t.IndexOf('='); o.Add((Entry(t.Substring(0, i).Trim()), t.Substring(i + 1).Trim())); }
            return o;
        }
        static void Setup(string line)
        {
            var parts = line.Split('|'); var w = parts[0].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Skin = w[0] == "skin"; if (!Skin && w[0] != "kills") throw new Exception("skin or kills");
            Name = w[1]; var a = new Dictionary<string, string>(); foreach (var x in w.Skip(2)) { int i = x.IndexOf('='); a[x.Substring(0, i)] = x.Substring(i + 1); }
            string S(string k) => a.TryGetValue(k, out var v) ? v : null;
            float F(string k, float d) => a.TryGetValue(k, out var v) ? float.Parse(v, CultureInfo.InvariantCulture) : d;
            Top = S("top"); arms.Clear(); bare.Clear();
            if (Skin) arms.Add(("", Sets(parts.Length > 1 ? parts[1] : "")));
            else foreach (var p in parts.Skip(1)) { int i = p.IndexOf(':'); arms.Add((p.Substring(0, i).Trim(), Sets(p.Substring(i + 1)))); if (p.Substring(i + 1).Split(';').Any(x => x.Trim() == "bare")) bare.Add(p.Substring(0, i).Trim()); }
            if (arms.Count == 0) arms.Add(("as set", Sets("")));
            KillTest.Take(Skin, (int)F("shots", 0), F("gap", 0.15f), S("cal"), S("at"), S("half"), F("blast", 0f), (int)F("n", 20));
            frames.Clear(); foreach (var x in arms) frames[x.name] = new Arm();
            Plugin.Log.LogInfo($"[Batch] ===== {line}"); KillTest.First(UseArm(0));
            KillTest.Fresh();
        }

        internal static string UseArm(int i)
        {
            Restore(); var a = arms[Pick(i)];
            foreach (var (e, v) in a.set)
            {
                if (!saveWas.ContainsKey(e.ConfigFile)) { saveWas[e.ConfigFile] = e.ConfigFile.SaveOnConfigSet; e.ConfigFile.SaveOnConfigSet = false; }
                if (!was.ContainsKey(e)) was[e] = e.GetSerializedValue();
                e.SetSerializedValue(v);
                if (!string.Equals(e.GetSerializedValue(), v, StringComparison.OrdinalIgnoreCase) && warned++ < 20) Plugin.Log.LogWarning($"[Batch] {e.Definition.Key} is {e.GetSerializedValue()}, asked for {v}");
            }
            return a.name;
        }
        static readonly System.Random rnd = new System.Random(5); static readonly List<int> order = new List<int>();
        static int Pick(int i)
        {
            if (i == 0) order.Clear();
            while (order.Count <= i) { var l = Enumerable.Range(0, arms.Count).ToList(); while (l.Count > 0) { int k = rnd.Next(l.Count); order.Add(l[k]); l.RemoveAt(k); } }
            return order[i];
        }
        internal static int Arms => arms.Count;
        static void Restore()
        {
            foreach (var k in was) k.Key.SetSerializedValue(k.Value);
            was.Clear(); foreach (var c in saveWas) c.Key.SaveOnConfigSet = c.Value; saveWas.Clear();
        }

        sealed class Arm { public readonly List<float> Worst = new List<float>(), Over = new List<float>(), Calm = new List<float>(), Late = new List<float>(), Paused = new List<float>(), Own = new List<float>(); }
        static readonly Dictionary<string, Arm> frames = new Dictionary<string, Arm>();
        static readonly List<float> near = new List<float>(), late = new List<float>(), calm = new List<float>(); static string armNow; static float shotAt = -1f;
        internal static void Shot(string arm, bool warm) { Close(); armNow = warm ? null : arm; shotAt = Time.unscaledTime; lastPause = pauseAt = GC.GetTotalPauseDuration(); worstOwn = 0f; }
        static TimeSpan pauseAt, lastPause; static float worstOwn;
        internal static void Frame(float now, float dt)
        {
            if (shotAt < 0f) return; float t = now - shotAt; dt *= 1000f; var pz = GC.GetTotalPauseDuration(); float gcMs = (float)(pz - lastPause).TotalMilliseconds; lastPause = pz; if (t > 0f && t < 0.6f) worstOwn = Mathf.Max(worstOwn, dt - gcMs);
            if (t <= 0f) return; if (t < 0.6f) near.Add(dt); else if (t < 2.5f) late.Add(dt); else if (t < 3.9f) calm.Add(dt);
        }
        static float Med(List<float> l, float q = 0.5f) { if (l.Count == 0) return 0f; var s = l.OrderBy(x => x).ToList(); return s[Mathf.Clamp((int)(q * (s.Count - 1) + 0.5f), 0, s.Count - 1)]; }
        static void Close()
        {
            if (shotAt >= 0f && armNow != null && near.Count > 0 && calm.Count > 0 && frames.TryGetValue(armNow, out var a))
            {
                float c = Med(calm); a.Calm.Add(c); a.Worst.Add(near.Max()); a.Own.Add(worstOwn); a.Over.Add(near.Sum(x => Mathf.Max(0f, x - c))); a.Late.Add(late.Count > 0 ? late.Max() : 0f); a.Paused.Add((float)(GC.GetTotalPauseDuration() - pauseAt).TotalMilliseconds);
            }
            near.Clear(); late.Clear(); calm.Clear(); shotAt = -1f;
        }
        internal static void Done()
        {
            Close(); Restore(); Top = null;
            if (!Skin) foreach (var k in frames)
            {
                var a = k.Value;
                Plugin.Log.LogInfo($"[Batch] {Name} / {k.Key}: {a.Worst.Count} kills, calm frame {Med(a.Calm):0.0} ms; worst frame after the shot: middle {Med(a.Worst):0.0}, average {(a.Worst.Count > 0 ? a.Worst.Average() : 0f):0.0}, 9 of 10 under {Med(a.Worst, 0.9f):0.0}, worst {(a.Worst.Count > 0 ? a.Worst.Max() : 0f):0.0}; all over calm {Med(a.Over):0.0} ms; worst 0.6-2.5 s later: middle {Med(a.Late):0.0}, worst {(a.Late.Count > 0 ? a.Late.Max() : 0f):0.0}; mod runtime stopped {(a.Paused.Count > 0 ? a.Paused.Average() : 0f):0.0} ms a kill; worst frame WITHOUT those stops: middle {Med(a.Own):0.0}, 9 of 10 under {Med(a.Own, 0.9f):0.0}, worst {(a.Own.Count > 0 ? a.Own.Max() : 0f):0.0}  [{string.Join(" ", a.Worst.Select(x => x.ToString("0")))}]");
            }
            string prof = Atsuko.Gore.Prof.Say(); if (prof.Length > 0) Plugin.Log.LogInfo($"[Batch] {Name} " + prof); Atsuko.Gore.Prof.Clear();
            Plugin.Log.LogInfo($"[Batch] done: {Name}; our memory {GC.GetTotalMemory(false) / 1048576} MB, whole game {System.Diagnostics.Process.GetCurrentProcess().PrivateMemorySize64 / 1048576} MB");
        }
    }
}
