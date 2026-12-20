using System;
using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.91.35 (perf, user's 53 blown-open bodies: GPU at 47 %, mod code 0.2 ms, still 40 fps): the frame went to drawing work on
    // the CPU. Unity's own render counters (they work in release games) and the main / render thread times, read each frame, so the
    // performance check and the 30 s line can say how many draws, material switches and shadow casters each part adds.
    internal static class RenderStats
    {
        static ProfilerRecorder setPass, draws, batches, shadows, skinned, verts;
        static bool started, failed;
        static readonly FrameTiming[] ft = new FrameTiming[1];

        static void Start()
        {
            started = true;
            try
            {
                setPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
                draws = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
                batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
                shadows = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
                skinned = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Visible Skinned Meshes Count");
                verts = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
            }
            catch (Exception e) { failed = true; Plugin.Log.LogInfo("[Blood & Gore] render counters not available: " + e.Message); }
        }

        internal struct Sample { public double SetPass, Draws, Batches, Shadows, Skinned, Verts, Main, Render, Gpu; public int N, NT; }

        static long Last(ProfilerRecorder r) { try { return r.Valid ? r.LastValue : -1; } catch { return -1; } }

        // one frame into s
        internal static void Add(ref Sample s)
        {
            if (!started) Start();
            if (failed) return;
            s.SetPass += Last(setPass); s.Draws += Last(draws); s.Batches += Last(batches); s.Shadows += Last(shadows); s.Skinned += Last(skinned); s.Verts += Last(verts);
            s.N++;
            try
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, ft) > 0 && ft[0].cpuMainThreadFrameTime > 0)
                { s.Main += ft[0].cpuMainThreadFrameTime; s.Render += ft[0].cpuRenderThreadFrameTime; s.Gpu += ft[0].gpuFrameTime; s.NT++; }
            }
            catch { }
        }

        internal static string Text(Sample s)
        {
            if (failed || s.N == 0) return "render counters n/a";
            var sb = new StringBuilder();
            sb.Append($"set pass {s.SetPass / s.N:0}, draws {s.Draws / s.N:0}, batches {s.Batches / s.N:0}, shadow casters {s.Shadows / s.N:0}, skinned {s.Skinned / s.N:0}, vertices {s.Verts / s.N / 1000:0}k");
            if (s.NT > 0) sb.Append($"; main thread {s.Main / s.NT:0.0} ms, render thread {s.Render / s.NT:0.0} ms, GPU {s.Gpu / s.NT:0.0} ms");
            return sb.ToString();
        }

        // the 30 s line
        static Sample line;
        internal static void Tick() { Add(ref line); }
        internal static string TakeLine() { var t = Text(line); line = default; return t; }

        // what our extra renderers are, by kind (performance check: one line of the biggest groups)
        internal static string Census(IEnumerable<Renderer> rs)
        {
            var groups = new Dictionary<string, int[]>();   // count, visible, shadow casting, skinned
            var mats = new HashSet<Material>();
            int total = 0;
            foreach (var r in rs)
            {
                if (r == null) continue;
                total++;
                string n = r.name;
                int cut = n.IndexOf(" (", StringComparison.Ordinal); if (cut > 0 && !n.Contains("(gore")) n = n.Substring(0, cut);
                var tn = r.transform.parent != null && n.Length < 6 ? r.transform.parent.name + "/" + n : n;
                string key = (r is SkinnedMeshRenderer ? "skinned " : "") + tn;
                if (!groups.TryGetValue(key, out var g)) groups[key] = g = new int[4];
                g[0]++;
                if (r.isVisible) g[1]++;
                if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) g[2]++;
                foreach (var m in r.sharedMaterials) if (m != null) mats.Add(m);
            }
            var list = new List<KeyValuePair<string, int[]>>(groups);
            list.Sort((a, b) => b.Value[0].CompareTo(a.Value[0]));
            var sb = new StringBuilder($"{total} renderers, {mats.Count} different materials; by kind (count / visible / casting shadows):");
            for (int i = 0; i < list.Count && i < 25; i++) sb.Append($"\n    {list[i].Key}: {list[i].Value[0]} / {list[i].Value[1]} / {list[i].Value[2]}");
            if (list.Count > 25) sb.Append($"\n    ... {list.Count - 25} more kinds");
            return sb.ToString();
        }
    }
}
