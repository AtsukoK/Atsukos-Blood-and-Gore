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
            bool cutOk = cutAt != null ? Cutter.Sever(p, cutAt, at, dir, pw, 0.15f, cutAt, head, discard: true) : Cutter.Sever(p, head, at, dir, pw, discard: true);
            if (!cutOk) { Plugin.Detail($"[Gore] head explode on {p.Profile?.Nickname}: the neck cut failed"); return false; }
            if (Cutter.LastPiece != null) { Object.Destroy(Cutter.LastPiece); Cutter.LastPiece = null; }
            st.Burst = true;
            // 1.0.81 (user, optional): the impact throws the torso back: a shove on the chest at the top of the neck
            if (Plugin.HeadExplodePush.Value > 0f && neck != null)
                Shove(neck, neckTop, (dir * 0.9f + up * 0.15f).normalized * Plugin.HeadExplodePush.Value * Mathf.Lerp(0.9f, 1.3f, Mathf.InverseLerp(0.9f, 2.2f, pw)));

            // the storm: every way, mostly along the shot and a little up
            // 1.0.56 (user: the pieces felt very small; the modelled skull and brain were not used): the modelled skull bursts apart into
            // its own pieces and the modelled brain flies out in pieces; the head chunks are bigger (more pieces joined) and fewer
            Vector3 Way(float shot) { var o = Random.onUnitSphere; return (o + dir * shot + up * 0.3f).normalized; }
            // 1.0.57 (user: performance much worse in 1.0.56; log: whole head explodes took 20-32 ms in one frame): the skull / brain model
            // bursts and the head chunks are queued (Gibs.Later) and made a few per frame like the other gibs
            int chunks = 0, bits = 0, skullN = 0, brainN = 0;
            float ps = Plugin.HeadExplodePieces != null ? Plugin.HeadExplodePieces.Value : 1f;
            bool models = Plugin.HeadExplodeSkull == null || Plugin.HeadExplodeSkull.Value;
            if (models)
            {
                if (Gibs.Skull != null) { skullN = 1; Gibs.Later(() => { try { BurstModel(Gibs.Skull, Gibs.Kind.Skull, c, fwd, up, dir, sp, Vector3.zero, Quaternion.identity, 1f, 2.5f, 6.5f, 0.04f); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] head explode skull: " + e.Message); } }); }
                var bm = Gibs.BrainPieces != null ? Gibs.BrainPieces : Gibs.Brain;
                if (bm != null) { brainN = 1; Gibs.Later(() => { try { BurstModel(bm, Gibs.Kind.Brain, c, fwd, up, dir, sp, new Vector3(0f, 0.012f, 0.01f), Quaternion.Euler(0f, 90f, 0f), 0.85f, 1.8f, 5f, 0.05f); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] head explode brain: " + e.Message); } }); }
            }
            int nc = models ? Random.Range(4, 7) : Random.Range(6, 10);
            for (int i = 0; i < nc; i++)
            {
                var o = Way(0.9f); Vector3 v = o * R(2.5f, 6.5f) * sp; int np = Random.Range(4, 9); float sz = R(0.95f, 1.15f) * ps;
                Gibs.Later(() => Chunk(c + o * 0.04f, v, np, sz)); chunks++;
            }
            int nb = models ? Random.Range(2, 4) : Random.Range(4, 7);
            for (int i = 0; i < nb; i++) { var o = Way(0.8f); Gibs.Spawn(Gibs.Kind.Brain, c + Random.insideUnitSphere * 0.04f, o * R(2f, 6f) * sp, R(0.6f, 1f) * ps); bits++; }
            int ns = skullN > 0 ? Random.Range(1, 3) : Random.Range(6, 10);
            for (int i = 0; i < ns; i++) { var o = Way(0.8f); var at0 = c + Random.insideUnitSphere * 0.04f; var v = o * R(2.5f, 7f) * sp; Gibs.Later(() => SkullBit(at0, v)); bits++; }
            int nm = Random.Range(2, 4);
            for (int i = 0; i < nm; i++) { var o = Way(0.6f); Gibs.Spawn(Gibs.Kind.Meat, c + Random.insideUnitSphere * 0.04f, o * R(1.5f, 4.5f) * sp, R(0.35f, 0.6f) * ps); bits++; }

            // blood: bursts every way, a mist cloud along the shot and up, the big head splash, a gush out of the neck
            for (int i = 0; i < 6; i++) Blood.Burst(c, Way(0.8f), 1.1f, 1.6f, ((Component)p).transform, true);
            Blood.Mist(c, dir, 55f, 60, 6.5f * Mathf.Clamp(pw, 0.9f, 1.4f));
            Blood.Mist(c, up, 85f, 30, 3.5f);
            Blood.HeadBlood(c, dir, pw, ((Component)p).transform);
            Blood.FeetRose(c, dir, pw, ((Component)p).transform);
            Blood.Squib(c, dir, 2.2f, true);
            Blood.Squib(c, (up + dir * 0.3f).normalized, 1.8f, true);
            if (neck != null) Blood.Gush(neck, neckTop, up, Mathf.Clamp(pw, 0.9f, 1.3f));
            if (neck != null) Blood.NeckSoak(p, neck, neckTop, up, pw);
            Plugin.Detail($"[Gore] WHOLE HEAD exploded on {p.Profile?.Nickname}: punch {punch:0.00}, chunks {chunks}, skull model {(skullN > 0 ? "yes" : "no")}, brain model {(brainN > 0 ? "yes" : "no")}, bits {bits} (queued), gear off {gear}, took {sw.Elapsed.TotalMilliseconds:0.0} ms");
            return true;
        }

        // 1.2.74 (user: a round may be kept from taking the whole head, but keep its pieces and the amount of blood): the whole head
        // explode's storm of pieces and its blood, with the head left on (the shot is a blowout as well). Not the skull / brain models
        // bursting (a whole skull flying out of a head that is still there) and not the gush out of the neck top (inside the head now).
        internal static void WholeBlood(Player p, GoreBody b, Transform head, Vector3 at, Vector3 dir, float punch)
        {
            if (p == null || head == null) return;
            dir = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
            Axes(head, out var fwd, out var up);
            Vector3 c = head.position + up * Plugin.SkullUp.Value + fwd * Plugin.SkullForward.Value;
            Transform neck = head.parent; Vector3 neckTop = head.position;
            float pw = Mathf.Clamp(punch, 0.9f, 2.2f), sp = Mathf.Lerp(1f, 1.5f, Mathf.InverseLerp(1f, 2.2f, pw));
            float ps = Plugin.HeadExplodePieces != null ? Plugin.HeadExplodePieces.Value : 1f;
            // out of the side the round leaves (the head is still in the way of the others)
            Vector3 Way(float shot) { var o = Random.onUnitSphere; if (Vector3.Dot(o, dir) < 0f) o = Vector3.Reflect(o, dir); return (o + dir * shot + up * 0.3f).normalized; }
            Vector3 from = c + dir * 0.06f;
            int chunks = 0, bits = 0;
            int nc = Random.Range(5, 8);
            for (int i = 0; i < nc; i++) { var o = Way(1f); Vector3 v = o * R(2.5f, 6.5f) * sp; int np = Random.Range(4, 9); float sz = R(0.95f, 1.15f) * ps; var at0 = from + o * 0.03f; Gibs.Later(() => Chunk(at0, v, np, sz)); chunks++; }
            int nb = Random.Range(3, 5);
            for (int i = 0; i < nb; i++) { var o = Way(0.9f); Gibs.Spawn(Gibs.Kind.Brain, from + Random.insideUnitSphere * 0.03f, o * R(2f, 6f) * sp, R(0.6f, 1f) * ps); bits++; }
            int ns = Random.Range(5, 8);
            for (int i = 0; i < ns; i++) { var o = Way(0.9f); var at0 = from + Random.insideUnitSphere * 0.03f; var v = o * R(2.5f, 7f) * sp; Gibs.Later(() => SkullBit(at0, v)); bits++; }
            int nm = Random.Range(2, 4);
            for (int i = 0; i < nm; i++) { var o = Way(0.7f); Gibs.Spawn(Gibs.Kind.Meat, from + Random.insideUnitSphere * 0.03f, o * R(1.5f, 4.5f) * sp, R(0.35f, 0.6f) * ps); bits++; }
            for (int i = 0; i < 6; i++) Blood.Burst(from, Way(0.8f), 1.1f, 1.6f, ((Component)p).transform, true);
            Blood.Mist(from, dir, 55f, 60, 6.5f * Mathf.Clamp(pw, 0.9f, 1.4f));
            Blood.Mist(from, up, 85f, 30, 3.5f);
            Blood.HeadBlood(from, dir, pw, ((Component)p).transform);
            Blood.FeetRose(c, dir, pw, ((Component)p).transform);
            Blood.Squib(from, dir, 2.2f, true);
            Blood.Squib(from, (up + dir * 0.3f).normalized, 1.8f, true);
            if (neck != null) Blood.NeckSoak(p, neck, neckTop, up, pw);
            Plugin.Detail($"[Gore] whole head kept on {p.Profile?.Nickname} (calibre switched off): its pieces and blood anyway, punch {punch:0.00}, chunks {chunks}, bits {bits}");
        }

        // 1.0.56: a whole model (the skull, the brain) placed in the head like the opened head's (Head.OpenAt), then every piece of it
        // thrown out from the head's middle, mostly along the shot. Returns the pieces thrown (0 = no model, or one piece only: not used).
        static int BurstModel(GameObject model, Gibs.Kind kind, Vector3 c, Vector3 fwd, Vector3 up, Vector3 dir, float sp, Vector3 lp, Quaternion lr, float ls, float v0, float v1, float mass)
        {
            if (model == null) return 0;
            var root = new GameObject("Gore head burst").transform;
            root.position = c; root.rotation = Quaternion.LookRotation(fwd, up);
            root.localScale = Vector3.one * Plugin.SkullScale.Value;
            var g = Object.Instantiate(model, root, false);
            g.transform.localPosition = lp; g.transform.localRotation = lr; g.transform.localScale = Vector3.one * ls;
            if (!g.activeSelf) g.SetActive(true);
            Gibs.Paint(g, kind);
            var parts = new System.Collections.Generic.List<Transform>();
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) parts.Add(mf.transform);
            int n = 0;
            if (parts.Count >= 2)
                foreach (var t in parts)
                {
                    if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                    Vector3 mid = t.TransformPoint(t.GetComponent<MeshFilter>().sharedMesh.bounds.center);
                    Vector3 o = mid - c; o = o.sqrMagnitude > 1e-6f ? o.normalized : Random.onUnitSphere;
                    Vector3 v = (o + dir * 0.9f + up * 0.25f).normalized * R(v0, v1) * sp + Random.insideUnitSphere * 0.8f;
                    Gibs.Throw(t, v, mass);
                    n++;
                }
            Object.Destroy(root.gameObject);   // the pieces were taken out of it (Gibs.Throw); the rest goes
            return n;
        }
    }
}
