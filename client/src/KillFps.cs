using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class KillFps
    {
        const int N = 4096;
        static readonly float[] at = new float[N], ft = new float[N], bg = new float[N];
        static int head, lastKillFrame = -1, logs;
        static readonly System.Collections.Generic.List<(float t, int n)> open = new System.Collections.Generic.List<(float, int)>();
        static int kills; static readonly System.Collections.Generic.List<float> killTimes = new System.Collections.Generic.List<float>();

        internal static void Frame(double fdtMs, double bgMs)
        {
            float now = Time.unscaledTime;
            at[head] = now; ft[head] = (float)fdtMs; bg[head] = (float)bgMs; head = (head + 1) % N;
            if (Bodies.LastDeathFrame != lastKillFrame && Bodies.LastDeathFrame > 0)
            {
                lastKillFrame = Bodies.LastDeathFrame; kills++;
                open.Add((now, kills)); bareOf[kills] = KillTest.Bare; modeOf[kills] = KillTest.Bare ? " BARE" : KillTest.NoBlood ? " NO-BLOOD" : KillTest.NoGore ? " NO-GORE" : KillTest.NoPieces ? " NO-PIECES" : KillTest.NoDyn ? " OLD-HEAD" : KillTest.NoDrops ? " NO-DROPS" : KillTest.OffPart != null ? " NO-" + KillTest.OffPart : ""; killTimes.Add(now); if (killTimes.Count > 64) killTimes.RemoveAt(0);
            }
            for (int i = open.Count - 1; i >= 0; i--)
            {
                if (now - open[i].t < 2.05f) continue;
                var k = open[i]; open.RemoveAt(i);
                if (logs++ < 300) Write(k.t, k.n);
            }
        }

        static readonly System.Collections.Generic.Dictionary<int, string> modeOf = new System.Collections.Generic.Dictionary<int, string>();
        static readonly System.Collections.Generic.Dictionary<int, bool> bareOf = new System.Collections.Generic.Dictionary<int, bool>();
        static void Write(float t0, int n)
        {
            var firsts = new System.Collections.Generic.List<(float, float)>();
            for (int i = 0; i < N; i++) { float d = at[i] - t0; if (at[i] > 0f && d >= 0f && d < 0.1f) firsts.Add((d, ft[i])); }
            firsts.Sort((x, y) => x.Item1.CompareTo(y.Item1));
            var fsb = new System.Text.StringBuilder(); for (int i = 0; i < firsts.Count && i < 6; i++) fsb.Append(i == 0 ? "" : " ").Append(firsts[i].Item2.ToString("0.0"));
            bool bare = bareOf.TryGetValue(n, out var bb) && bb; bareOf.Remove(n);
            string W(float a, float b)
            {
                double s = 0, g = 0, worst = 0; int c = 0;
                for (int i = 0; i < N; i++)
                {
                    float d = at[i] - t0; if (at[i] <= 0f || d < a || d >= b) continue;
                    s += ft[i]; g += bg[i]; c++; if (ft[i] > worst) worst = ft[i];
                }
                if (c == 0) return "-";
                double avg = s / c;
                return $"{avg:0.0} ms ({1000.0 / avg:0} fps, worst {worst:0}, B&G {g / c:0.0})";
            }
            int others = 0; foreach (var kt in killTimes) if (kt != t0 && kt > t0 - 1f && kt < t0 + 2f) others++;
            Plugin.Log.LogInfo($"[KillFps] kill {n}{(modeOf.TryGetValue(n, out var md) ? md : "")}: first frames {fsb} ms | second before {W(-1f, 0f)} | 0-0.25 s {W(0f, 0.25f)} | 0.25-0.5 s {W(0.25f, 0.5f)} | 0.5-1 s {W(0.5f, 1f)} | 1-2 s {W(1f, 2f)}{(others > 0 ? $" (+{others} kills inside)" : "")}");
        }
    }
}
