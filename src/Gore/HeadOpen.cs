using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static partial class Head
    {
        sealed class OpenNowRec { public GoreBody B; public int Tag, Gen; public bool Later; public float Until; }
        static readonly List<OpenNowRec> opens = new List<OpenNowRec>();
        static readonly List<(SkinnedMeshRenderer R, bool Later)> openSkins = new List<(SkinnedMeshRenderer, bool)>();
        static int openLogs, dropLogs;

        internal static void OpenNow(Player p, GoreBody b, Transform head, Vector3 centre, Vector3 dir, Vector3 up, float share)
        {
            if (Atsuko.BloodFlow.KillTest.Off("OPEN")) return;
            if (Plugin.HeadOpenAtOnce == null || !Plugin.HeadOpenAtOnce.Value || b == null || head == null) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            openSkins.Clear();
            int gen = HeadMorph.SkinsOf(b, openSkins);
            if (gen < 0 || openSkins.Count == 0) return;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : -up;
            const float Rh = 0.095f; float lo = 0f, hi = 2f * Rh;
            for (int it = 0; it < 24; it++) { float h = (lo + hi) * 0.5f, kept = h * h * (3f * Rh - h) / (4f * Rh * Rh * Rh); if (kept < 1f - share) lo = h; else hi = h; }
            float cut = -Rh + (lo + hi) * 0.5f + 0.006f;
            bool bowl = Plugin.HeadBlowBowl == null || Plugin.HeadBlowBowl.Value;
            Vector3 ax = (dir + up * (bowl ? 0.45f : 0.2f)).normalized;
            Vector3 c = centre + up * (bowl ? 0.015f : 0f);
            Vector3 a = c + ax * 0.25f, bb = c + ax * cut;
            float r = Rh * (0.62f + 0.45f * Mathf.Clamp01(share));
            Vector3 side = Vector3.Cross(ax, up);
            float seed = Mathf.Abs(centre.x * 37.1f + centre.z * 11.7f + share * 5.3f) % 100f;
            int made = 0;
            foreach (var (sr, later) in openSkins)
            {
                int tag = BodyCopy.TempHole(sr, head, a, bb, side, r, seed);
                if (tag <= 0) continue;
                opens.Add(new OpenNowRec { B = b, Tag = tag, Gen = gen, Later = later, Until = Time.time + 1.5f });
                made++;
            }
            HeadWatch.Start(head);
            if (openLogs++ < 30) Plugin.Detail($"[Gore] head blowout opened at once on {p?.Profile?.Nickname}: {made} of {openSkins.Count} skins, share {share * 100f:0}%, radius {r:0.000}, cut {cut:0.000} m, {sw.Elapsed.TotalMilliseconds:0.00} ms");
        }

        internal static void Ready(GoreBody b, int gen, bool? later)
        {
            for (int i = opens.Count - 1; i >= 0; i--)
            {
                var o = opens[i];
                if (o.B != b || o.Gen > gen || later.HasValue && o.Later != later.Value) continue;
                BodyCopy.DropTemp(o.Tag); opens.RemoveAt(i);
                HeadWatch.Note("stand-in dropped (" + (later == null ? "gone" : later.Value ? "lower detail" : "main") + ")");
                if (dropLogs++ < 30) Plugin.Detail($"[Gore] head stand-in opening removed after {BodyCopy.LastTempAge:0.00} s ({(later == null ? "head gone / failed" : later.Value ? "lower detail head ready" : "worked-out head ready")}), given back to the game material {BodyCopy.GivenBack} so far");
            }
        }

        internal static void OpenTick()
        {
            HeadWatch.Tick();
            if (opens.Count == 0) return;
            float now = Time.time;
            for (int i = opens.Count - 1; i >= 0; i--)
            {
                var o = opens[i];
                if (now < o.Until && o.B != null && o.B.P != null) continue;
                BodyCopy.DropTemp(o.Tag); opens.RemoveAt(i);
                HeadWatch.Note("stand-in TIMED OUT");
                if (dropLogs++ < 30) Plugin.Detail($"[Gore] head stand-in opening removed after {BodyCopy.LastTempAge:0.00} s (TIMED OUT{(o.Later ? ", lower detail" : "")})");
            }
        }
    }
}
