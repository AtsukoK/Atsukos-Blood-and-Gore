using UnityEngine;
using EFT;

namespace Atsuko.Gore
{
    // 1.0.31 (user: heads only ever blew a chunk out of one side with pieces hanging; and the AK-50, the biggest round, sometimes did
    // nothing): the WHOLE head explodes. It comes off at the neck (Cutter.Sever's head cut: the skin weighted to the head goes, a torn
    // stump with the spine on the neck), the falling head is taken away at once and in its place a storm of head chunks (the solid
    // head's own pieces: scalp, skull, brain), brain, skull bits and meat flies out every way (mostly with the round), the helmet /
    // gear flies, blood bursts, mist and a gush from the neck. Rounds of "whole head explodes from round power" do it on any head hit,
    // alive or dead (and on the neck); killing head shots that burst do it by chance (more for bigger rounds).
    internal static partial class Head
    {
        internal static bool Explode(Player p, GoreBody b, Transform head, Vector3 at, Vector3 dir, float punch, Transform cutAt = null)
        {
            if (p == null || head == null || b == null) return false;
            if (Cutter.AlreadyOff(b, head) || VcLink.HeadGone(p)) return false;
            if (!chunkStates.TryGetValue(b, out var st)) chunkStates[b] = st = new ChunkState();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            Axes(head, out var fwd, out var up);
            Vector3 c = head.position + up * Plugin.SkullUp.Value + fwd * Plugin.SkullForward.Value;
            Transform neck = head.parent;
            Vector3 neckTop = head.position;
            float pw = Mathf.Clamp(punch, 0.9f, 2.2f), sp = Mathf.Lerp(1f, 1.5f, Mathf.InverseLerp(1f, 2.2f, pw));
            int gear = 0;
            try { if (Plugin.HeadGearOff.Value) gear = Cutter.KnockGear(p, b, head, dir, up, pw); } catch (System.Exception e) { Plugin.Log.LogError("[Gore] head explode gear: " + e.Message); }
            // 1.0.45: cutAt = the neck (upper body blast). 1.0.49 fix: this comment used to sit at the end of the line and swallowed the
            // failure block, so the head piece below was only removed when the cut FAILED = the cut head stayed and rolled off.
            bool cutOk = cutAt != null ? Cutter.Sever(p, cutAt, at, dir, pw, 0.15f, cutAt, head) : Cutter.Sever(p, head, at, dir, pw);
            if (!cutOk) { Plugin.Log.LogInfo($"[Gore] head explode on {p.Profile?.Nickname}: the neck cut failed"); return false; }
            if (Cutter.LastPiece != null) { Object.Destroy(Cutter.LastPiece); Cutter.LastPiece = null; }
            st.Burst = true;

            // the storm: every way, mostly along the shot and a little up
            Vector3 Way(float shot) { var o = Random.onUnitSphere; return (o + dir * shot + up * 0.3f).normalized; }
            int chunks = 0, bits = 0;
            int nc = Random.Range(9, 14);
            for (int i = 0; i < nc; i++)
            {
                var o = Way(0.9f);
                if (Chunk(c + o * 0.04f, o * R(2.5f, 6.5f) * sp, Random.Range(2, 6), R(0.8f, 1.05f))) chunks++;
            }
            int nb = Random.Range(5, 9);
            for (int i = 0; i < nb; i++) { var o = Way(0.8f); Gibs.Spawn(Gibs.Kind.Brain, c + Random.insideUnitSphere * 0.04f, o * R(2f, 6f) * sp, R(0.35f, 0.65f)); bits++; }
            int ns = Random.Range(6, 10);
            for (int i = 0; i < ns; i++) { var o = Way(0.8f); if (SkullBit(c + Random.insideUnitSphere * 0.04f, o * R(2.5f, 7f) * sp)) bits++; }
            int nm = Random.Range(3, 6);
            for (int i = 0; i < nm; i++) { var o = Way(0.6f); Gibs.Spawn(Gibs.Kind.Meat, c + Random.insideUnitSphere * 0.04f, o * R(1.5f, 4.5f) * sp, R(0.25f, 0.45f)); bits++; }

            // blood: bursts every way, a mist cloud along the shot and up, the big head splash, a gush out of the neck
            for (int i = 0; i < 6; i++) Blood.Burst(c, Way(0.8f), 1.1f, 1.6f);
            Blood.Mist(c, dir, 55f, 60, 6.5f * Mathf.Clamp(pw, 0.9f, 1.4f));
            Blood.Mist(c, up, 85f, 30, 3.5f);
            Blood.HeadBlood(c, dir, pw, ((Component)p).transform);
            Blood.Squib(c, dir, 2.2f, true);
            Blood.Squib(c, (up + dir * 0.3f).normalized, 1.8f, true);
            if (neck != null) Blood.Gush(neck, neckTop, up, Mathf.Clamp(pw, 0.9f, 1.3f));
            Plugin.Log.LogInfo($"[Gore] WHOLE HEAD exploded on {p.Profile?.Nickname}: punch {punch:0.00}, chunks {chunks}, bits {bits}, gear off {gear}, took {sw.Elapsed.TotalMilliseconds:0.0} ms");
            return true;
        }
    }
}
