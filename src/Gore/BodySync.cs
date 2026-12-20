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
            public Vector3[] TP; public Quaternion[] TQ; public bool HasTarget;
            public float[] Buf;
            // 1.2.58 smoothing: poses kept with the sender's clock (unscaled seconds) and played a short delay behind
            public int[] Order;                       // parts parent-first (a parent set after its child moved the child off its pose)
            public float[] ST; public Vector3[][] SP; public Quaternion[][] SQ; public bool[] SF; public int SN;
            public float Off; public bool HasOff;     // receive clock - sender clock (smallest seen = least delay)
            // 1.2.91.8 (user: bodies lag / crawl, worst in slow motion): playback delay that adapts to how the poses really arrive
            public float Delay = -1f, Gap, Jit, PrevSendT = -1f;   // Gap: time between poses (sender clock), Jit: how late they come
            public float BlendStart = -1f; public bool BlendNext;  // glide from where the body lies here into the synced poses (no pop)
            public Vector3[] BP, OP; public Quaternion[] BQ, OQ;
        }
        // 1.2.91.29: set by Atsuko's Raid Replay while a replay runs: (profile id, number of parts, buffer of 7 numbers per part) -> 0 = nothing
        // known for now (leave the body to its own physics), 1 = the pose of this moment, 2 = that pose is where it lies still, -1 = not known at all.
        // The recording knows the poses to come, so the body is put exactly there every frame, at any speed (no delay, no chasing).
        // While it is set this machine decides nothing about bodies itself (no claims, not the lead): all of it is in the recording.
        internal static Func<string, int, float[], int> Replay;
        static float[] replayBuf;
        const int Ring = 24;   // 1.2.91.8: room for the longest automatic delay (0.5 s) at 45 poses a second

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
        internal static bool IAmLead { get { if (Replay != null) return false; string me = GoreSync.MyId(); return me != null && me == Lead(); } }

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
            s.BP = new Vector3[s.T.Length]; s.BQ = new Quaternion[s.T.Length]; s.OP = new Vector3[s.T.Length]; s.OQ = new Quaternion[s.T.Length];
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

        internal static Player PlayerOf(Corpse c)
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
            if (!On || p == null || p.IsYourPlayer || Replay != null) return;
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
            if (fresh || !stamped) { s.SN = 0; s.HasOff = false; s.Gap = 0f; s.Jit = 0f; s.PrevSendT = -1f; s.Delay = -1f; }
            float o = now - sendT;
            if (!s.HasOff || o < s.Off) { s.Off = o; s.HasOff = true; } else s.Off += (o - s.Off) * 0.02f;   // follows a slowly growing lag
            // 1.2.91.8: how far apart the poses are sent and how late they come in (the relay through the host adds uneven delay)
            s.Jit = Mathf.Max(o - s.Off, s.Jit * 0.97f);
            if (s.PrevSendT >= 0f && sendT > s.PrevSendT) { float g = sendT - s.PrevSendT; s.Gap = s.Gap <= 0f ? g : Mathf.Lerp(s.Gap, g, 0.2f); }
            if (sendT > s.PrevSendT) s.PrevSendT = sendT;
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
            if (!s.HasTarget) s.BlendNext = true;              // the first pose: glide there from where it lies here (was a jump)
            if (settled && s.SN < 2) s.BlendNext = true;       // a final pose with nothing to glide from (or an old sender's, as 1.2.47)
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
            float now = Time.time, rdt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // 1.2.91.8: the easing runs on real time (on game time a slowed game, slow motion, made followed bodies crawl behind)
            float k = 1f - Mathf.Exp(-14f * rdt);
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var s = active[i];
                if (s.P == null) { active.RemoveAt(i); continue; }
                try
                {
                    if (s.Mine)
                    {
                        if (s.Settled) { active.RemoveAt(i); continue; }
                        // 1.2.91.8: poses per REAL second (on game time slow motion sent a quarter as many: the others ran out of poses)
                        float rnow = Time.realtimeSinceStartup;
                        if (rnow < s.NextSend) continue;
                        s.NextSend = rnow + 1f / Mathf.Clamp(Plugin.SyncRate != null ? Plugin.SyncRate.Value : 10f, 5f, 45f);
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
                        if (Follow(s, k, rdt)) active.RemoveAt(i);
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

        // 1.2.58: one frame of a followed body, played a little behind the sender, evenly between the poses round that moment.
        // 1.2.91.8 (user: latency, slow bodies, worst in slow motion):
        //  - the delay adapts: at least "Ragdoll sync: smoothing delay (s)", more when poses come far apart or unevenly (relay jitter),
        //    so playback rarely runs out of poses; it changes slowly (no speed jumps)
        //  - between poses: a smooth curve through four poses (Catmull-Rom) instead of straight lines, when they are evenly spaced
        //  - out of poses: it carries on the way it was moving for up to 0.12 s instead of stopping
        //  - a light real-time smoothing on top hides the small corrections; the first pose and a lone final pose are glided into
        //    over 0.25 s from where the body lies here (was a jump)
        static bool Follow(S s, float k, float rdt)
        {
            float floor = Plugin.SyncDelay != null ? Plugin.SyncDelay.Value : 0f;
            float rnow = Time.realtimeSinceStartup;
            int n = s.T.Length;
            int rep = 0;
            if (Replay != null)
            {
                if (replayBuf == null || replayBuf.Length < n * 7) replayBuf = new float[n * 7];
                rep = Replay(s.Id, n, replayBuf);
                if (rep == 0) return false;
                if (rep < 0) rep = 0;   // it does not know this body: as without it
            }
            for (int j = 0; j < n; j++) { var rb = s.R[j]; if (rb != null && !rb.isKinematic) rb.isKinematic = true; }
            if (s.OP == null || s.OP.Length != n) { s.BP = new Vector3[n]; s.BQ = new Quaternion[n]; s.OP = new Vector3[n]; s.OQ = new Quaternion[n]; }
            float blendIn = Plugin.SyncBlend != null ? Plugin.SyncBlend.Value : 0.06f;   // 1.2.91.10: was a fixed 0.25 s
            if (s.BlendNext && blendIn <= 0.001f) s.BlendNext = false;                  // 0: no glide, straight onto the poses
            if (s.BlendNext)
            {
                s.BlendNext = false; s.BlendStart = rnow;
                for (int j = 0; j < n; j++) { s.BP[j] = s.T[j].position; s.BQ[j] = s.T[j].rotation; }
            }
            bool done = false, exact = false;
            float smooth = 1f - Mathf.Exp(-30f * rdt);
            int last = s.SN - 1;
            if (rep > 0)
            {   // 1.2.91.29: a replay
                for (int j = 0, q = 0; j < n; j++, q += 7)
                {
                    s.OP[j] = new Vector3(replayBuf[q], replayBuf[q + 1], replayBuf[q + 2]);
                    s.OQ[j] = new Quaternion(replayBuf[q + 3], replayBuf[q + 4], replayBuf[q + 5], replayBuf[q + 6]);
                }
                smooth = 1f;
                exact = true;
                done = rep == 2 && s.Settled && s.BlendStart < 0f;
            }
            else if (floor <= 0f || s.SN < 2)
            {   // chase the newest pose (delay 0, or only one pose so far)
                for (int j = 0; j < n; j++) { s.OP[j] = s.TP[j]; s.OQ[j] = s.TQ[j]; }
                smooth = k;
                if (s.Settled && s.BlendStart < 0f)
                {
                    float err = 0f;
                    for (int j = 0; j < n; j++) err = Mathf.Max(err, (s.T[j].position - s.TP[j]).sqrMagnitude);
                    if (err < 1e-6f) { done = true; exact = true; }
                }
            }
            else
            {
                float want = Mathf.Clamp(Mathf.Max(floor, s.Gap * 1.25f + s.Jit * 1.5f + 0.01f), 0f, 0.5f);
                s.Delay = s.Delay < 0f ? want : s.Delay + (want - s.Delay) * Mathf.Min(1f, rdt * 1.5f);
                float at = rnow - s.Off - s.Delay;   // the sender's clock, a little back
                if (at >= s.ST[last])
                {
                    if (s.SF[last])
                    {   // the end: settle on the final pose
                        float err = 0f;
                        for (int j = 0; j < n; j++) { s.OP[j] = s.SP[last][j]; s.OQ[j] = s.SQ[last][j]; err = Mathf.Max(err, (s.T[j].position - s.OP[j]).sqrMagnitude); }
                        smooth = Mathf.Max(k, 0.25f);
                        if (err < 1e-6f && s.BlendStart < 0f) { done = true; exact = true; }
                    }
                    else
                    {   // late: carry on the way it was moving, a short while
                        float span = Mathf.Max(s.ST[last] - s.ST[last - 1], 1e-3f);
                        float u = 1f + Mathf.Min(at - s.ST[last], Mathf.Min(0.12f, span * 2f)) / span;
                        var PA = s.SP[last - 1]; var PB = s.SP[last]; var QA = s.SQ[last - 1]; var QB = s.SQ[last];
                        for (int j = 0; j < n; j++) { s.OP[j] = Vector3.LerpUnclamped(PA[j], PB[j], u); s.OQ[j] = Quaternion.SlerpUnclamped(QA[j], QB[j], u); }
                    }
                }
                else
                {
                    int a = 0;
                    while (a < last - 1 && s.ST[a + 1] <= at) a++;
                    float span = s.ST[a + 1] - s.ST[a];
                    float u = span > 1e-4f ? Mathf.Clamp01((at - s.ST[a]) / span) : 1f;
                    if (at < s.ST[0]) u = 0f;
                    var PA = s.SP[a]; var PB = s.SP[a + 1]; var QA = s.SQ[a]; var QB = s.SQ[a + 1];
                    // a curve through the poses round it when they are evenly spaced (uneven ones overshoot): smoother turns
                    bool curve = a > 0 && a + 2 <= last && Even(s.ST[a] - s.ST[a - 1], span) && Even(s.ST[a + 2] - s.ST[a + 1], span);
                    var P0 = curve ? s.SP[a - 1] : PA; var P3 = curve ? s.SP[a + 2] : PB;
                    for (int j = 0; j < n; j++)
                    {
                        s.OP[j] = curve ? CatmullRom(P0[j], PA[j], PB[j], P3[j], u) : Vector3.Lerp(PA[j], PB[j], u);
                        s.OQ[j] = Quaternion.Slerp(QA[j], QB[j], u);
                    }
                    if (a > 1)
                    {   // poses before 'a - 1' are not needed any more (one kept before for the curve)
                        for (int r = 0; r < a - 1; r++) { var p0 = s.SP[0]; var q0 = s.SQ[0]; for (int x = 1; x < s.SN; x++) { s.ST[x - 1] = s.ST[x]; s.SF[x - 1] = s.SF[x]; s.SP[x - 1] = s.SP[x]; s.SQ[x - 1] = s.SQ[x]; } s.SP[s.SN - 1] = p0; s.SQ[s.SN - 1] = q0; s.SN--; }
                    }
                }
            }
            // put it on the body, parent-first: glided in at the start, lightly smoothed after
            float bw = 1f;
            if (s.BlendStart >= 0f)
            {
                float t = (rnow - s.BlendStart) / Mathf.Max(0.001f, blendIn);
                if (t >= 1f) s.BlendStart = -1f; else bw = t * t * (3f - 2f * t);
            }
            foreach (int j in s.Order)
            {
                var tr = s.T[j];
                Vector3 p = s.OP[j]; Quaternion q = s.OQ[j];
                if (bw < 1f) { p = Vector3.Lerp(s.BP[j], p, bw); q = Quaternion.Slerp(s.BQ[j], q, bw); }
                else if (!exact) { p = Vector3.Lerp(tr.position, p, smooth); q = Quaternion.Slerp(tr.rotation, q, smooth); }
                tr.SetPositionAndRotation(p, q);
            }
            // a final pose reached: the body stays kinematic where it lies; it leaves the frame loop
            // (still "following" for the push rules until someone claims it)
            return done;
        }

        static bool Even(float g, float span) => span > 1e-4f && g > span * 0.66f && g < span * 1.5f;

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }

        // 1.2.91.8: for the 30 s log line: how far behind followed bodies are played
        internal static string DelayInfo()
        {
            float most = 0f; int nn = 0;
            foreach (var s in active) if (s.Following && s.Delay > 0f) { most = Mathf.Max(most, s.Delay); nn++; }
            return nn > 0 ? $", playback delay up to {most * 1000f:0} ms ({nn} bodies)" : "";
        }

        internal static void Clear() { states.Clear(); active.Clear(); leadId = null; }

        internal static string Summary() => On ? $"ragdoll sync: claims {Claims}, poses sent {Sends} (final {Finals}), followed {Follows}, part mismatches {Mismatch}, lead {(IAmLead ? "this machine" : "other")}{DelayInfo()}; {GoreOps.Summary()}" : "ragdoll sync: off";
    }
}
