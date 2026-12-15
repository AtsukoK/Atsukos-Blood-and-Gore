using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.47 (user, Fika test: "the ragdolls become desynced after torso splits"): ragdoll pose sync.
    // Nothing synced dead bodies: Fika's CorpsePositionSyncer is never created or sent in this Fika, ObservedCorpse.MoveTo pulls a
    // bot's body towards the headless host's copy (never cut or pushed there, so 1.0.74 turned that off for bodies we pushed), and
    // our pushes / blasts / splits ran on each machine by itself.
    // Now one machine OWNS each body for a while and sends its ragdoll bone poses (10 a second) until it lies still, then a final
    // pose; the others make the body's parts kinematic and follow (smoothly), and do not push it themselves. Owner = the machine that
    // last acted on it (its player's shot push, its mod weapon cut, the blast decider) with a higher claim number; equal claims: the
    // lower profile id. Every death fall is owned by the "lead" client (lowest human profile id) unless someone acts on it.
    // Parts = the body's rigidbodies on "Base Human..." bones, by name (the same skeleton everywhere; a count mismatch is skipped).
    internal static class BodySync
    {
        sealed class S
        {
            public Player P; public string Id;
            public int Claim; public string Owner; public bool Mine, Following, Settled;
            public float ClaimedAt, NextSend, StillSince = -1f, LastGot;
            public Transform[] T; public Rigidbody[] R;
            public Vector3[] TP; public Quaternion[] TQ; public bool HasTarget, SnapNext;
            public float[] Buf;
            // 1.2.58 smoothing: poses kept with the sender's clock (unscaled seconds) and played a short delay behind
            public int[] Order;                       // parts parent-first (a parent set after its child moved the child off its pose)
            public float[] ST; public Vector3[][] SP; public Quaternion[][] SQ; public bool[] SF; public int SN;
            public float Off; public bool HasOff;     // receive clock - sender clock (smallest seen = least delay)
        }
        const int Ring = 10;

        static readonly Dictionary<Player, S> states = new Dictionary<Player, S>();
        static readonly List<S> active = new List<S>();
        static readonly List<Player> dropList = new List<Player>();
        static string leadId; static float nextLead;
        internal static int Claims, Sends, Finals, Follows, Mismatch;

        internal static bool On => GoreSync.On && Plugin.SyncRagdolls != null && Plugin.SyncRagdolls.Value && !GoreSync.Headless;

        // ---------------- lead ----------------
        internal static string Lead()
        {
            if (Time.time < nextLead && leadId != null) return leadId;
            nextLead = Time.time + 2f;
            string best = null;
            try
            {
                var gw = Singleton<GameWorld>.Instance;
                foreach (var ip in gw.RegisteredPlayers)
                {
                    if (ip == null || ip.IsAI) continue;
                    string id = ip.ProfileId;
                    try { if (ip.Profile?.Nickname != null && ip.Profile.Nickname.StartsWith("headless_", StringComparison.Ordinal)) continue; } catch { }   // the Fika headless host's own player
                    if (string.IsNullOrEmpty(id)) continue;
                    if (best == null || string.CompareOrdinal(id, best) < 0) best = id;
                }
            }
            catch { }
            leadId = best ?? GoreSync.MyId();
            return leadId;
        }
        internal static bool IAmLead { get { string me = GoreSync.MyId(); return me != null && me == Lead(); } }

        // ---------------- parts ----------------
        static readonly List<Rigidbody> rbTmp = new List<Rigidbody>();
        static readonly Comparison<Rigidbody> byName = (a, b) => string.CompareOrdinal(a.name, b.name);
        static bool Parts(S s)
        {
            if (s.T != null)
            {
                bool ok = true;
                for (int i = 0; i < s.T.Length; i++) if (s.T[i] == null) { ok = false; break; }
                if (ok) return s.T.Length > 0;
            }
            rbTmp.Clear();
            ((Component)s.P).GetComponentsInChildren(true, rbTmp);
            for (int i = rbTmp.Count - 1; i >= 0; i--)
            {
                var rb = rbTmp[i];
                if (rb == null || !rb.name.StartsWith("Base Human", StringComparison.Ordinal)) rbTmp.RemoveAt(i);
            }
            if (rbTmp.Count == 0) { s.T = null; return false; }
            rbTmp.Sort(byName);
            s.R = rbTmp.ToArray();
            s.T = new Transform[s.R.Length];
            for (int i = 0; i < s.R.Length; i++) s.T[i] = s.R[i].transform;
            s.TP = new Vector3[s.T.Length]; s.TQ = new Quaternion[s.T.Length];
            s.Buf = new float[s.T.Length * 7];
            // 1.2.58: parent-first order for setting world poses
            int n = s.T.Length; var depth = new int[n]; s.Order = new int[n];
            for (int i = 0; i < n; i++) { s.Order[i] = i; int d = 0; for (var t = s.T[i]; t != null && d < 64; t = t.parent) d++; depth[i] = d; }
            Array.Sort(depth, s.Order);
            s.ST = new float[Ring]; s.SF = new bool[Ring]; s.SP = new Vector3[Ring][]; s.SQ = new Quaternion[Ring][]; s.SN = 0;
            for (int r = 0; r < Ring; r++) { s.SP[r] = new Vector3[n]; s.SQ[r] = new Quaternion[n]; }
            return true;
        }

        static S Get(Player p, bool make)
        {
            if (p == null) return null;
            if (states.TryGetValue(p, out var s)) return s;
            if (!make) return null;
            s = new S { P = p, Id = p.ProfileId };
            states[p] = s;
            return s;
        }

        static Player PlayerOf(Corpse c)
        {
            if (c == null) return null;
            var p = ((Component)c).GetComponent<Player>();
            return p != null ? p : ((Component)c).GetComponentInParent<Player>();
        }

        // ---------------- queries for Ragdolls ----------------
        // this machine follows another machine's poses for the body: no local pushes / wakes on it
        internal static bool Following(Player p) => p != null && states.TryGetValue(p, out var s) && s.Following;
        internal static bool Following(Corpse c) => states.Count > 0 && c != null && Following(PlayerOf(c));
        internal static bool Following(Collider col)
        {
            if (states.Count == 0 || col == null) return false;
            var p = col.GetComponentInParent<Player>();
            return Following(p);
        }
        internal static bool Synced(Corpse c) { var p = PlayerOf(c); return p != null && states.TryGetValue(p, out var s) && (s.Following || s.Mine); }

        // ---------------- claims ----------------
        // this machine acted on the body (its push, cut or blast): it owns the poses from now on
        internal static void Claim(Player p, string why)
        {
            if (!On || p == null || p.IsYourPlayer) return;
            string me = GoreSync.MyId();
            if (me == null) return;
            var s = Get(p, true);
            if (s.Mine && !s.Settled) { s.ClaimedAt = Time.time; s.StillSince = -1f; return; }   // already ours and sending
            StopFollow(s);
            s.Claim++; s.Owner = me; s.Mine = true; s.Settled = false;
            s.ClaimedAt = Time.time; s.NextSend = 0f; s.StillSince = -1f;
            if (!active.Contains(s)) active.Add(s);
            Claims++;
            if (Claims <= 30) Plugin.Detail($"[Gore] ragdoll sync: {p.Profile?.Nickname} owned here ({why}), claim {s.Claim}");
        }
        internal static void Claim(Corpse c, string why) { if (On && c != null) Claim(PlayerOf(c), why); }
        internal static void Claim(Collider col, string why) { if (On && col != null) Claim(col.GetComponentInParent<Player>(), why); }

        // a ragdoll was made (Ragdolls.CreatedPost): the lead owns its death fall
        internal static void OnRagdoll(Corpse c)
        {
            if (!On || Plugin.SyncDeathFalls == null || !Plugin.SyncDeathFalls.Value || !IAmLead) return;
            var p = PlayerOf(c);
            if (p == null || p.IsYourPlayer) return;
            var s = Get(p, false);
            if (s != null && (s.Mine || s.Following)) return;   // someone already acts on it
            Claim(p, "death fall");
        }

        static void StopFollow(S s)
        {
            if (!s.Following) return;
            s.Following = false; s.HasTarget = false;
            if (s.R != null)
                foreach (var rb in s.R)
                {
                    if (rb == null) continue;
                    try { rb.isKinematic = false; rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.WakeUp(); } catch { }
                }
        }

        static void StartFollow(S s)
        {
            if (s.Following) return;
            s.Following = true; s.Mine = false;
            if (!active.Contains(s)) active.Add(s);
            Follows++;
            if (Follows <= 30) Plugin.Detail($"[Gore] ragdoll sync: {s.P.Profile?.Nickname} follows {s.Owner} (claim {s.Claim})");
        }

        // ---------------- network ----------------
        internal static void FromNet(object[] a)
        {
            if (!On || !Singleton<GameWorld>.Instantiated) return;
            string sender = (string)a[0], victim = (string)a[1]; int claim = (int)a[2]; bool settled = (bool)a[3]; var data = (float[])a[4];
            var ip = Singleton<GameWorld>.Instance.GetEverExistedPlayerByID(victim);
            var p = ip as Player;
            if (p == null || p.IsYourPlayer) return;
            var s = Get(p, true);
            // a lower claim, or the same claim from a higher id while another owner holds it: older news
            if (claim < s.Claim) return;
            if (claim == s.Claim && s.Owner != null && s.Owner != sender && string.CompareOrdinal(sender, s.Owner) > 0) return;
            // 1.2.58: moving poses come unreliable + sequenced, the final one reliable: a moving pose of the same claim after the final is old
            if (!settled && s.Settled && !s.Mine && claim == s.Claim && s.Owner == sender) return;
            if (s.Mine && s.Owner != sender && Claims <= 60) Plugin.Detail($"[Gore] ragdoll sync: {p.Profile?.Nickname} taken over by {sender} (claim {claim})");
            bool fresh = claim != s.Claim || s.Owner != sender || !s.Following;
            s.Claim = claim; s.Owner = sender; s.Mine = false; s.Settled = settled; s.LastGot = Time.time;
            StartFollow(s);
            if (!Parts(s)) { s.HasTarget = false; return; }   // ragdoll not made here yet: the next pose tries again
            int n = data != null ? data.Length / 7 : 0;
            if (n != s.T.Length) { if (Mismatch++ < 10) Plugin.Log.LogWarning($"[Gore] ragdoll sync: {p.Profile?.Nickname} has {s.T.Length} parts here, {n} there: not followed"); return; }
            float now = Time.realtimeSinceStartup;
            bool stamped = data.Length == n * 7 + 1;            // 1.2.58+: the sender's clock is the last number
            float sendT = stamped ? data[data.Length - 1] : now;
            if (fresh || !stamped) { s.SN = 0; s.HasOff = false; }
            float o = now - sendT;
            if (!s.HasOff || o < s.Off) { s.Off = o; s.HasOff = true; } else s.Off += (o - s.Off) * 0.02f;   // follows a slowly growing lag
            if (s.SN > 0 && sendT <= s.ST[s.SN - 1]) return;   // out of order
            if (s.SN == Ring)
            {   // drop the oldest, reuse its arrays
                var p0 = s.SP[0]; var q0 = s.SQ[0];
                for (int r = 1; r < Ring; r++) { s.ST[r - 1] = s.ST[r]; s.SF[r - 1] = s.SF[r]; s.SP[r - 1] = s.SP[r]; s.SQ[r - 1] = s.SQ[r]; }
                s.SP[Ring - 1] = p0; s.SQ[Ring - 1] = q0; s.SN = Ring - 1;
            }
            int w = s.SN++;
            s.ST[w] = sendT; s.SF[w] = settled;
            for (int i = 0, k = 0; i < n; i++, k += 7)
            {
                s.SP[w][i] = s.TP[i] = new Vector3(data[k], data[k + 1], data[k + 2]);
                s.SQ[w][i] = s.TQ[i] = new Quaternion(data[k + 3], data[k + 4], data[k + 5], data[k + 6]);
            }
            if (!s.HasTarget) s.SnapNext = true;               // the first pose: jump there
            if (settled && s.SN < 2) s.SnapNext = true;        // a final pose with nothing to glide from (or an old sender's, as 1.2.47)
            s.HasTarget = true;
        }

        static void Send(S s, bool final)
        {
            if (!Parts(s)) return;
            int n = s.T.Length;
            if (s.Buf == null || s.Buf.Length != n * 7 + 1) s.Buf = new float[n * 7 + 1];
            s.Buf[n * 7] = Time.realtimeSinceStartup;   // 1.2.58: the send time, for the receiver's even playback
            for (int i = 0, k = 0; i < n; i++, k += 7)
            {
                var t = s.T[i]; Vector3 pos = t.position; Quaternion q = t.rotation;
                s.Buf[k] = pos.x; s.Buf[k + 1] = pos.y; s.Buf[k + 2] = pos.z;
                s.Buf[k + 3] = q.x; s.Buf[k + 4] = q.y; s.Buf[k + 5] = q.z; s.Buf[k + 6] = q.w;
            }
            var copy = (float[])s.Buf.Clone();   // the packet keeps its own (sent later by Fika)
            GoreNet.SendPose(new object[] { s.Owner, s.Id, s.Claim, final, copy });
            Sends++; if (final) Finals++;
        }

        // ---------------- every frame ----------------
        internal static void Tick()
        {
            if (active.Count == 0) return;
            if (!On) { foreach (var s in active) StopFollow(s); active.Clear(); states.Clear(); return; }
            float now = Time.time, dt = Time.deltaTime;
            float k = 1f - Mathf.Exp(-14f * dt);
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var s = active[i];
                if (s.P == null) { active.RemoveAt(i); continue; }
                try
                {
                    if (s.Mine)
                    {
                        if (s.Settled) { active.RemoveAt(i); continue; }
                        if (now < s.NextSend) continue;
                        s.NextSend = now + 1f / Mathf.Clamp(Plugin.SyncRate != null ? Plugin.SyncRate.Value : 10f, 5f, 45f);
                        if (!Parts(s)) { if (now - s.ClaimedAt > 4f) { s.Settled = true; active.RemoveAt(i); } continue; }   // no ragdoll here
                        bool moving = false; int loose = 0;
                        foreach (var rb in s.R) if (rb != null && !rb.isKinematic) { loose++; if (rb.velocity.sqrMagnitude > 0.04f) moving = true; }
                        // the ragdoll has not started here yet (still the living body's parts): wait for it, up to 3 s
                        if (loose == 0 && now - s.ClaimedAt < 3f) continue;
                        if (moving) s.StillSince = -1f; else if (s.StillSince < 0f) s.StillSince = now;
                        bool final = (s.StillSince >= 0f && now - s.StillSince > 0.8f && now - s.ClaimedAt > 1f) || now - s.ClaimedAt > 25f;
                        Send(s, final);
                        if (final) { s.Settled = true; active.RemoveAt(i); }
                    }
                    else if (s.Following)
                    {
                        if (!s.HasTarget || !Parts(s)) { if (now - s.LastGot > 30f) { StopFollow(s); active.RemoveAt(i); } continue; }
                        if (Shots.Living(s.P)) { if (now - s.LastGot > 30f) { s.Following = false; active.RemoveAt(i); } continue; }   // the death is not here yet: its animated body is left alone
                        if (Follow(s, k)) active.RemoveAt(i);
                    }
                    else active.RemoveAt(i);
                }
                catch (Exception e) { Plugin.Log.LogWarning("[Gore] ragdoll sync tick: " + e.Message); active.RemoveAt(i); }
            }
            if (states.Count > 300)
            {
                dropList.Clear();
                foreach (var kv in states) if (kv.Key == null) dropList.Add(kv.Key);
                foreach (var p in dropList) states.Remove(p);
            }
        }

        // 1.2.58: one frame of a followed body. Played 'Ragdoll sync: smoothing delay' behind the sender, evenly between the two poses
        // round that moment; past the newest pose it eases towards it. Parts are set parent-first. True = the final pose is reached.
        static bool Follow(S s, float k)
        {
            float delay = Plugin.SyncDelay != null ? Plugin.SyncDelay.Value : 0f;
            int n = s.T.Length;
            for (int j = 0; j < n; j++) { var rb = s.R[j]; if (rb != null && !rb.isKinematic) rb.isKinematic = true; }
            if (s.SnapNext || delay <= 0f || s.SN < 2)
            {
                float kk = s.SnapNext ? 1f : k;
                foreach (int j in s.Order)
                {
                    var t = s.T[j];
                    t.SetPositionAndRotation(Vector3.Lerp(t.position, s.TP[j], kk), Quaternion.Slerp(t.rotation, s.TQ[j], kk));
                }
                bool snapped = s.SnapNext; s.SnapNext = false;
                // a final pose reached: the body stays kinematic where it lies; it leaves the frame loop
                // (still "following" for the push rules until someone claims it)
                return s.Settled && (snapped || delay <= 0f || s.SN < 2);
            }
            float at = Time.realtimeSinceStartup - s.Off - delay;   // the sender's clock, a little back
            int last = s.SN - 1;
            if (at >= s.ST[last])
            {   // past the newest pose (late packet, or the end): ease to it
                bool end = s.SF[last];
                float kk = end ? Mathf.Max(k, 0.25f) : k;
                float err = 0f;
                foreach (int j in s.Order)
                {
                    var t = s.T[j];
                    var tp = s.SP[last][j];
                    err = Mathf.Max(err, (t.position - tp).sqrMagnitude);
                    t.SetPositionAndRotation(Vector3.Lerp(t.position, tp, kk), Quaternion.Slerp(t.rotation, s.SQ[last][j], kk));
                }
                if (end && err < 1e-6f) { foreach (int j in s.Order) s.T[j].SetPositionAndRotation(s.SP[last][j], s.SQ[last][j]); return true; }
                return false;
            }
            int a = 0;
            while (a < last - 1 && s.ST[a + 1] <= at) a++;
            float span = s.ST[a + 1] - s.ST[a];
            float u = span > 1e-4f ? Mathf.Clamp01((at - s.ST[a]) / span) : 1f;
            if (at < s.ST[0]) u = 0f;
            var PA = s.SP[a]; var PB = s.SP[a + 1]; var QA = s.SQ[a]; var QB = s.SQ[a + 1];
            foreach (int j in s.Order) s.T[j].SetPositionAndRotation(Vector3.Lerp(PA[j], PB[j], u), Quaternion.Slerp(QA[j], QB[j], u));
            if (a > 0)
            {   // poses before 'a' are not needed any more
                for (int r = 0; r < a; r++) { var p0 = s.SP[0]; var q0 = s.SQ[0]; for (int x = 1; x < s.SN; x++) { s.ST[x - 1] = s.ST[x]; s.SF[x - 1] = s.SF[x]; s.SP[x - 1] = s.SP[x]; s.SQ[x - 1] = s.SQ[x]; } s.SP[s.SN - 1] = p0; s.SQ[s.SN - 1] = q0; s.SN--; }
            }
            return false;
        }

        internal static void Clear() { states.Clear(); active.Clear(); leadId = null; }

        internal static string Summary() => On ? $"ragdoll sync: claims {Claims}, poses sent {Sends} (final {Finals}), followed {Follows}, part mismatches {Mismatch}, lead {(IAmLead ? "this machine" : "other")}; {GoreOps.Summary()}" : "ragdoll sync: off";
    }
}
