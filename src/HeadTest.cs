using System;
using System.Text;
using EFT;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.91.47 (user: fps drops from 200 to 160 after head blowouts; "can't you make an automated test in the test range that does it
    // all by itself?"): in the test range, one switch runs it all. Fresh dummies, a baseline, every dummy's head blown with a .338
    // (the next hit kills), the frame time every 5 s for a minute after, then fresh dummies again, blown again, and right after that a
    // short performance check of the parts a blowout adds (heads, blood in the air, gore, wounds, wall blood). The player only stands
    // still and looks at the dummies. Result in the log ("[Head test]") and as a message.
    internal static class HeadTest
    {
        enum St { Off, Fresh, Settle, Base, Blow, Curve, Fresh2, Settle2, Blow2, Check }
        static St st = St.Off;
        static float at, until;
        static double sum; static int n; static float worst;
        static double baseMs; static float baseWorst;
        static readonly double[] curve = new double[12]; static readonly float[] curveWorst = new float[12];
        static int bucket, shots;
        // the parts a blowout adds: heads, blood in the air, gore pieces, wounds on bodies, wall / floor blood
        static readonly int[] checkSteps = { 10, 11, 5, 0, 1 };

        internal static bool Running => st != St.Off;

        static void Go(St s, float wait = 0f) { st = s; at = Time.unscaledTime; until = at + wait; sum = 0; n = 0; worst = 0; }
        static void Say(string s, float secs = 6f) { Range.Say(s, secs); Plugin.Log.LogInfo("[Head test] " + s); }

        internal static void Tick()
        {
            if (st == St.Off)
            {
                if (Plugin.HeadTestRun == null || !Plugin.HeadTestRun.Value) return;
                Plugin.HeadTestRun.Value = false;
                if (!Range.Active) { Plugin.Log.LogInfo("[Head test] only in the test range"); Range.Say("Head test: only in the test range"); return; }
                if (PerfCheck.Running) return;
                Say("Head test: stand still and look at the dummies, about 2.5 minutes. Starting...", 8f);
                Range.NewDummy(); Go(St.Fresh, 20f);
                return;
            }
            if (!Range.Active) { Stop("left the test range"); return; }
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime * 1000f;
            switch (st)
            {
                case St.Fresh:
                case St.Fresh2:
                    if (AllAlive()) { Go(st == St.Fresh ? St.Settle : St.Settle2, st == St.Fresh ? 4f : 2.5f); break; }
                    if (now > until) Stop("the dummies did not come back");
                    break;
                case St.Settle:
                    if (now >= until) { Say("Head test: measuring without blowouts (5 s), stand still", 5f); Go(St.Base, 5f); }
                    break;
                case St.Base:
                    Add(dt);
                    if (now >= until) { baseMs = sum / Math.Max(1, n); baseWorst = worst; BlowAll(); Go(St.Blow, 1.5f); }
                    break;
                case St.Blow:
                    if (now >= until) { Dummy.KillNext = false; bucket = 0; Array.Clear(curve, 0, curve.Length); Array.Clear(curveWorst, 0, curveWorst.Length); Say("Head test: measuring the minute after the blowouts", 5f); Go(St.Curve, 5f); }
                    break;
                case St.Curve:
                    Add(dt);
                    if (now >= until)
                    {
                        curve[bucket] = sum / Math.Max(1, n); curveWorst[bucket] = worst; bucket++;
                        if (bucket < curve.Length) Go(St.Curve, 5f);
                        else { Say("Head test: fresh dummies for the second part", 5f); Range.NewDummy(); Go(St.Fresh2, 20f); }
                    }
                    break;
                case St.Settle2:
                    if (now >= until) { BlowAll(); Go(St.Blow2, 1.2f); }
                    break;
                case St.Blow2:
                    if (now >= until) { Dummy.KillNext = false; PerfCheck.Start(checkSteps, "head test"); Say("Head test: switching the parts off one by one (about 40 s), stand still", 6f); Go(St.Check); }
                    break;
                case St.Check:
                    if (!PerfCheck.Running) Finish();
                    break;
            }
        }

        static void Add(float dt) { sum += dt; n++; if (dt > worst) worst = dt; }

        static bool AllAlive()
        {
            for (int i = 0; i < Dummy.Count; i++) if (!Dummy.AliveAt(i)) return false;
            return true;
        }

        // every dummy's head: a .338 (Lapua) round, the next hit kills
        static void BlowAll()
        {
            int round = Dummy.IndexOf("Caliber86x70");
            int keep = Dummy.Target;
            for (int i = 0; i < Dummy.Count; i++)
            {
                Dummy.Target = i;
                var c = Dummy.Part(EBodyPartColliderType.HeadCommon);
                if (c == null) continue;
                Vector3 aim = c.bounds.center, from = TestRoom.MuzzleFor(aim);
                Dummy.KillNext = true;
                string err = Dummy.Shoot(round, -1, from, aim);
                if (err != null) Plugin.Log.LogInfo("[Head test] shot at dummy " + i + ": " + err); else shots++;
            }
            Dummy.Target = keep;
        }

        static void Finish()
        {
            st = St.Off;
            var sb = new StringBuilder("[Head test] result (avg frame ms / worst frame):");
            sb.Append($"\n  before the blowouts: {baseMs:0.00} ms ({(baseMs > 0 ? 1000 / baseMs : 0):0} fps), worst {baseWorst:0}");
            sb.Append("\n  after the blowouts, every 5 s:");
            double most = 0; int mostAt = 0;
            for (int i = 0; i < curve.Length; i++)
            {
                sb.Append($"\n    {i * 5,2}-{i * 5 + 5,2} s: {curve[i]:0.00} ms ({(curve[i] > 0 ? 1000 / curve[i] : 0):0} fps), +{curve[i] - baseMs:0.00} ms, worst {curveWorst[i]:0}");
                if (curve[i] - baseMs > most) { most = curve[i] - baseMs; mostAt = i * 5; }
            }
            sb.Append($"\n  the most: +{most:0.00} ms at {mostAt}-{mostAt + 5} s; rounds fired {shots}");
            sb.Append("\n  right after a second blowout, each part off for a moment: " + PerfCheck.LastResult + " (the full lines are in the performance check above)");
            Plugin.Log.LogInfo(sb.ToString());
            Range.Say($"Head test done: +{most:0.0} ms at most after the blowouts. {PerfCheck.LastResult}", 15f);
            shots = 0;
        }

        static void Stop(string why)
        {
            if (st == St.Off) return;
            st = St.Off; Dummy.KillNext = false;
            if (PerfCheck.Running) PerfCheck.Abort();
            Say("Head test stopped: " + why, 6f);
        }
    }
}
