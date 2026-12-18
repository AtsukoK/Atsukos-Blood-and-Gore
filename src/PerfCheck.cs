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
        static readonly string[] Names = { "as it is", "no wall / floor blood", "bodies on the game's own shader (no shader holes)", "no blood paint on bodies", "no solid insides", "no gore pieces or insides", "Blood & Gore draws nothing extra", "as it is again" };
        const int Last = 7;
        const float Settle = 1.5f, Measure = 5f;
        static int stage = -1;
        static float stageAt;
        static double sum; static int frames; static float worst;
        static readonly double[] ms = new double[8];
        static readonly float[] worstMs = new float[8];
        static List<(Renderer r, Material[] m)> bodySaved;
        static readonly List<Renderer> goreHidden = new List<Renderer>();
        internal static bool Running => stage >= 0;

        internal static void Tick()
        {
            if (stage < 0)
            {
                if (Plugin.PerfCheckRun == null || !Plugin.PerfCheckRun.Value) return;
                Plugin.PerfCheckRun.Value = false;
                if (!World.DecalsReady) { Plugin.Log.LogInfo("[Blood & Gore] performance check: only in a raid or the test range"); return; }
                Plugin.Log.LogInfo("[Blood & Gore] performance check started: stand still and look the same way for about 55 s");
                Note("Blood & Gore performance check: stand still, about 55 s");
                Go(0);
                return;
            }
            float t = Time.unscaledTime - stageAt;
            if (t < Settle) return;
            float dt = Time.unscaledDeltaTime * 1000f;
            sum += dt; frames++; if (dt > worst) worst = dt;
            if (t < Settle + Measure) return;
            ms[stage] = frames > 0 ? sum / frames : 0; worstMs[stage] = worst;
            if (stage + 1 < Names.Length) Go(stage + 1);
            else Finish();
        }

        static void Go(int s)
        {
            Undo();
            stage = s; stageAt = Time.unscaledTime; sum = 0; frames = 0; worst = 0;
            try
            {
                bool all = s == 6;
                bool decals = s == 1 || all, bodies = s == 2 || all, paint = s == 3 || all, fill = s == 4, gore = s == 5 || all;
                if (decals) World.HideDecals(true);
                if (bodies) bodySaved = Atsuko.Gore.BodyCopy.ToGameShader();
                if (paint) lastPaint = BodyPaint.HideLayers();
                if (fill) { var fl = new List<Renderer>(); Atsuko.Gore.Clip.FillRenderers(fl); foreach (var r in fl) { r.enabled = false; goreHidden.Add(r); } lastFill = fl.Count; }
                if (gore) HideGore();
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
        }

        // every enabled renderer of this mod's gore: pieces and gibs ("Gore ..." roots), limb pieces, and the insides / stumps /
        // bowls on bodies (objects named "Gore ...", or under one)
        static void HideGore()
        {
            foreach (var o in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                var r = o;
                if (r == null || !r.enabled) continue;
                bool ours = false;
                var t = r.transform;
                for (int i = 0; i < 4 && t != null; i++, t = t.parent) if (t.name.StartsWith("Gore")) { ours = true; break; }
                if (!ours && r.GetComponentInParent<Atsuko.Gore.LimbBody>() != null) ours = true;
                if (!ours) continue;
                r.enabled = false; goreHidden.Add(r);
            }
            lastGore = goreHidden.Count;
        }

        static void Finish()
        {
            Undo();
            stage = -1;
            var sb = new StringBuilder("[Blood & Gore] performance check (avg frame ms / worst; lower = faster):");
            double basis = (ms[0] + ms[Last]) * 0.5;
            for (int i = 0; i < Names.Length; i++)
                sb.Append($"\n  {Names[i]}: {ms[i]:0.0} ms ({(ms[i] > 0 ? 1000 / ms[i] : 0):0} fps), worst {worstMs[i]:0}" + (i > 0 && i < Last ? $", saves {basis - ms[i]:0.0} ms" : ""));
            sb.Append($"\n  drawn now: {World.DecalSummary()}; bodies on our shader {Atsuko.Gore.BodyCopy.Swapped}; gore renderers hidden in the check {lastGore}; solid insides {lastFill}; painted body materials {lastPaint}");
            Plugin.Log.LogInfo(sb.ToString());
            Note($"B&G check: as is {basis:0.0} ms | wall blood -{basis - ms[1]:0.0} | shader holes -{basis - ms[2]:0.0} | body paint -{basis - ms[3]:0.0} | solid insides -{basis - ms[4]:0.0} | gore -{basis - ms[5]:0.0} | all -{basis - ms[6]:0.0} ms");
        }
        static int lastGore, lastFill, lastPaint;

        static void Note(string s)
        {
            try { EFT.Communications.NotificationManager.DisplayMessageNotification(s); } catch { }
        }

        // the test range / raid end: put everything back
        internal static void Abort() { if (stage >= 0) { Undo(); stage = -1; } }
    }
}
