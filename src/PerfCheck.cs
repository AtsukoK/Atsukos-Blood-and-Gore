using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.85 (user: 50 fps in the underground bunkers with nothing happening; "something has been eating performance over the
    // course of the mod"): a check run where the player stands. Each step switches part of what Blood & Gore draws off for a few
    // seconds and measures the frame time (the frames are GPU-bound up close, so the difference is that part's GPU cost), then
    // everything is put back exactly. Result in the log and as a message.
    internal static class PerfCheck
    {
        // 1.2.91.13 (user): + "no blood paint on bodies" and "no solid insides" (each on its own); the shader step keeps the paint now
        // 1.2.91.26: wounds on bodies apart from wall / floor blood; "as it is" measured again before and after every step and each step
        // compared with the two round it (one stutter in the first step made every saving wrong); a warm-up; the head's movement noted
        static readonly string[] Names = { "no wounds on bodies (wounds, flesh, torn edges)", "no wall / floor blood", "bodies on the game's own shader (no shader holes)", "no blood paint on bodies", "no solid insides", "no gore pieces or insides", "gore pieces cast no shadows", "bodies with holes cast no shadows", "no skinned gore copies (insides, meat)", "still bodies not frozen (a minus = what freezing gains)", "no blown-open heads (dynamic heads hidden)", "no blood in the air (drops, gushes, mist, streams)", "Blood & Gore draws nothing extra" };
        static readonly string[] Short = { "wounds", "wall blood", "shader holes", "body paint", "solid insides", "gore", "gore shadows", "holed shadows", "skinned copies", "frozen", "heads", "air blood", "all" };
        const float Warm = 3f, Settle = 1f, Measure = 2.5f;
        // stage: even = as it is, odd = step (stage - 1) / 2
        // 1.2.91.47: a chosen set of steps only (the range's head test); null = all
        static int[] plan;
        static int Steps => plan != null ? plan.Length : Names.Length;
        static int StepAt(int k) => plan != null ? plan[k] : k;
        static int Stages => Steps * 2 + 1;
        internal static string LastResult = "";
        internal static void Start(int[] only, string why)
        {
            if (stage >= 0) return;
            plan = only;
            Plugin.Log.LogInfo("[Blood & Gore] performance check started (" + why + ")");
            camP = Vector3.zero; movedM = turnedDeg = 0f;
            Go(0);
        }
        static int stage = -1;
        static float stageAt;
        static double sum; static int frames; static float worst;
        static RenderStats.Sample cur;   // 1.2.91.35: draws, material switches, shadow casters, thread times of this stage
        static readonly RenderStats.Sample[] stats = new RenderStats.Sample[Names.Length * 2 + 1];
        static readonly List<(Renderer r, UnityEngine.Rendering.ShadowCastingMode m)> shadowSaved = new List<(Renderer, UnityEngine.Rendering.ShadowCastingMode)>();
        static string census;
        static readonly double[] ms = new double[Names.Length * 2 + 1];
        static readonly float[] worstMs = new float[Names.Length * 2 + 1];
        static Vector3 camP, camF; static float movedM, turnedDeg;
        static List<(Renderer r, Material[] m)> bodySaved;
        static readonly List<Renderer> goreHidden = new List<Renderer>();
        internal static bool Running => stage >= 0;

        internal static void Tick()
        {
            if (stage < 0)
            {
                if (Plugin.PerfCheckRun == null || !Plugin.PerfCheckRun.Value) return;
                Plugin.PerfCheckRun.Value = false;
                plan = null;
                if (!World.DecalsReady) { Plugin.Log.LogInfo("[Blood & Gore] performance check: only in a raid or the test range"); return; }
                Plugin.Log.LogInfo("[Blood & Gore] performance check started: stand still and look the same way for about 95 s");
                Note("Blood & Gore performance check: stand still, about 95 s");
                camP = Vector3.zero; movedM = turnedDeg = 0f;
                Go(0);
                return;
            }
            float t = Time.unscaledTime - stageAt, settle = stage == 0 ? Warm : Settle;
            if (t < settle) return;
            var cam = Camera.main;
            if (cam != null)
            {
                var tr = cam.transform;
                if (camP == Vector3.zero) { camP = tr.position; camF = tr.forward; }
                movedM = Mathf.Max(movedM, (tr.position - camP).magnitude); turnedDeg = Mathf.Max(turnedDeg, Vector3.Angle(tr.forward, camF));
            }
            float dt = Time.unscaledDeltaTime * 1000f;
            sum += dt; frames++; if (dt > worst) worst = dt;
            RenderStats.Add(ref cur);
            if (t < settle + Measure) return;
            ms[stage] = frames > 0 ? sum / frames : 0; worstMs[stage] = worst; stats[stage] = cur;
            if (stage + 1 < Stages) Go(stage + 1);
            else Finish();
        }

        static void Go(int st)
        {
            Undo();
            stage = st; stageAt = Time.unscaledTime; sum = 0; frames = 0; worst = 0; cur = default;
            if (st % 2 == 0) return;
            int s = StepAt((st - 1) / 2);
            try
            {
                bool all = s == Names.Length - 1;
                if (st == 1) census = RenderStats.Census(GoreRenderers());
                bool bodies = s == 2 || all, paint = s == 3 || all, fill = s == 4, gore = s == 5 || all;
                if (s == 0) World.HideDecals(true, 2);
                if (s == 1) World.HideDecals(true, 1);
                if (all) World.HideDecals(true);
                if (bodies) bodySaved = Atsuko.Gore.BodyCopy.ToGameShader();
                if (paint) lastPaint = BodyPaint.HideLayers();
                if (fill) { var fl = new List<Renderer>(); Atsuko.Gore.Clip.FillRenderers(fl); foreach (var r in fl) { r.enabled = false; goreHidden.Add(r); } lastFill = fl.Count; }
                if (gore) HideGore();
                if (s == 6) foreach (var r in GoreRenderers()) ShadowOff(r);
                if (s == 7) foreach (var r in Atsuko.Gore.BodyCopy.SwappedRenderers()) ShadowOff(r);
                if (s == 9 || all) { Atsuko.Gore.BodyFreeze.Suspend(true); suspended = true; }   // 1.2.91.45
                if (s == 10) foreach (var r in GoreRenderers()) if (r.name == "Gore dynamic head") { r.enabled = false; goreHidden.Add(r); }   // 1.2.91.47
                if (s == 11 || all) NoAir = true;
                if (s == 8) foreach (var r in UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>())
                        if (r != null && r.enabled && (r.name.EndsWith("(gore inside)") || r.name.EndsWith("(gore meat)"))) { r.enabled = false; goreHidden.Add(r); }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] performance check step " + s + ": " + e.Message); }
        }

        static void Undo()
        {
            try { World.HideDecals(false); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] performance check: decals back: " + e.Message); }
            try { if (bodySaved != null) Atsuko.Gore.BodyCopy.BackFromGameShader(bodySaved); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] performance check: bodies back: " + e.Message); }
            bodySaved = null;
            try { BodyPaint.ShowLayers(); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] performance check: body paint back: " + e.Message); }
            foreach (var r in goreHidden) if (r != null) r.enabled = true;
            goreHidden.Clear();
            NoAir = false;
            if (suspended) { suspended = false; try { Atsuko.Gore.BodyFreeze.Suspend(false); } catch { } }
            foreach (var (r, m) in shadowSaved) if (r != null) r.shadowCastingMode = m;
            shadowSaved.Clear();
        }

        // every enabled renderer of this mod's gore: pieces and gibs ("Gore ..." roots), limb pieces, and the insides / stumps /
        // bowls on bodies (objects named "Gore ...", or under one)
        static void HideGore()
        {
            foreach (var r in GoreRenderers()) { r.enabled = false; goreHidden.Add(r); }
            lastGore = goreHidden.Count;
        }
        internal static List<Renderer> GoreRenderers()
        {
            var list = new List<Renderer>();
            foreach (var o in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                var r = o;
                if (r == null || !r.enabled) continue;
                bool ours = false;
                var t = r.transform;
                for (int i = 0; i < 4 && t != null; i++, t = t.parent) if (t.name.StartsWith("Gore")) { ours = true; break; }
                if (!ours && r.GetComponentInParent<Atsuko.Gore.LimbBody>() != null) ours = true;
                if (!ours && r is SkinnedMeshRenderer && r.name.Contains("(gore")) ours = true;   // census: skinned copies too (not hidden by the gore step)
                if (ours) list.Add(r);
            }
            return list;
        }
        static void ShadowOff(Renderer r)
        {
            if (r == null || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) return;
            shadowSaved.Add((r, r.shadowCastingMode)); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static void Finish()
        {
            Undo();
            stage = -1;
            double low = double.MaxValue, high = 0, avg = 0; int n = 0;
            for (int i = 0; i < Stages; i += 2) { low = Math.Min(low, ms[i]); high = Math.Max(high, ms[i]); avg += ms[i]; n++; }
            avg /= n;
            var sb = new StringBuilder("[Blood & Gore] performance check (avg frame ms / worst; each step against 'as it is' right before and after it):");
            sb.Append($"\n  as it is, drawing: {RenderStats.Text(stats[0])}");
            sb.Append($"\n  as it is: {avg:0.0} ms ({(avg > 0 ? 1000 / avg : 0):0} fps), between {low:0.0} and {high:0.0} over the check (savings smaller than that spread mean little)");
            var note = new StringBuilder($"B&G check: as is {avg:0.0} ms");
            for (int k = 0; k < Steps; k++)
            {
                int s = StepAt(k), i = k * 2 + 1; double save = (ms[i - 1] + ms[i + 1]) * 0.5 - ms[i];
                sb.Append($"\n  {Names[s]}: {ms[i]:0.0} ms ({(ms[i] > 0 ? 1000 / ms[i] : 0):0} fps), worst {worstMs[i]:0}, saves {save:0.0} ms; {RenderStats.Text(stats[i])}");
                note.Append($" | {Short[s]} -{save:0.0}");
            }
            bool moved = movedM > 0.15f || turnedDeg > 15f;
            sb.Append($"\n  head moved {movedM * 100f:0} cm, turned {turnedDeg:0} degrees" + (moved ? ": TOO MUCH, the steps saw different views, run it again" : ""));
            sb.Append($"\n  drawn now: {World.DecalSummary()}; bodies on our shader {Atsuko.Gore.BodyCopy.Swapped}; gore renderers hidden in the check {lastGore}; solid insides {lastFill}; painted body materials {lastPaint}; {Atsuko.Gore.PieceMerge.Summary()}; insides merged {Atsuko.Gore.InsideMerge.Merges}, undone {Atsuko.Gore.InsideMerge.Splits} (body moved {Atsuko.Gore.InsideMerge.BentSplits}); openings reused {OpeningsReusedText()}; {Atsuko.Gore.BodyFreeze.Summary()}");
            sb.Append("\n  our extra renderers: " + census);
            Plugin.Log.LogInfo(sb.ToString());
            LastResult = note.ToString();
            Note(note + " ms" + (moved ? " (you moved too much: run it again)" : ""));
        }
        static int lastGore, lastFill, lastPaint;
        static bool suspended;
        internal static bool NoAir;   // 1.2.91.47: blood in the air not drawn (perf check)
        static string OpeningsReusedText() => Bodies.OpeningsReused.ToString();

        static void Note(string s)
        {
            try { EFT.Communications.NotificationManager.DisplayMessageNotification(s); } catch { }
        }

        // the test range / raid end: put everything back
        internal static void Abort() { if (stage >= 0) { Undo(); stage = -1; } }
    }
}
