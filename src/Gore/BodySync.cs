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
        }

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
            if (s.Mine && s.Owner != sender && Claims <= 60) Plugin.Detail($"[Gore] ragdoll sync: {p.Profile?.Nickname} taken over by {sender} (claim {claim})");
            s.Claim = claim; s.Owner = sender; s.Mine = false; s.Settled = settled; s.LastGot = Time.time;
            StartFollow(s);
            if (!Parts(s)) { s.HasTarget = false; return; }   // ragdoll not made here yet: the next pose tries again
            int n = data != null ? data.Length / 7 : 0;
            if (n != s.T.Length) { if (Mismatch++ < 10) Plugin.Log.LogWarning($"[Gore] ragdoll sync: {p.Profile?.Nickname} has {s.T.Length} parts here, {n} there: not followed"); return; }
            for (int i = 0, k = 0; i < n; i++, k += 7)
            {
                s.TP[i] = new Vector3(data[k], data[k + 1], data[k + 2]);
                s.TQ[i] = new Quaternion(data[k + 3], data[k + 4], data[k + 5], data[k + 6]);
            }
            if (!s.HasTarget || settled) s.SnapNext = !s.HasTarget || settled;
            s.HasTarget = true;
        }

        static void Send(S s, bool final)
        {
            if (!Parts(s)) return;
            int n = s.T.Length;
            if (s.Buf == null || s.Buf.Length != n * 7) s.Buf = new float[n * 7];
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
                        s.NextSend = now + 0.1f;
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
                        float kk = s.SnapNext ? 1f : k;
                        for (int j = 0; j < s.T.Length; j++)
                        {
                            var rb = s.R[j];
                            if (rb != null && !rb.isKinematic) rb.isKinematic = true;
                            var t = s.T[j];
                            t.SetPositionAndRotation(Vector3.Lerp(t.position, s.TP[j], kk), Quaternion.Slerp(t.rotation, s.TQ[j], kk));
                        }
                        s.SnapNext = false;
                        // a final pose was snapped to: the body stays kinematic where it lies; it is dropped from the frame loop
                        // (still "following" for the push rules until someone claims it)
                        if (s.Settled) active.RemoveAt(i);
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

        internal static void Clear() { states.Clear(); active.Clear(); leadId = null; }

        internal static string Summary() => On ? $"ragdoll sync: claims {Claims}, poses sent {Sends} (final {Finals}), followed {Follows}, part mismatches {Mismatch}, lead {(IAmLead ? "this machine" : "other")}; {GoreOps.Summary()}" : "ragdoll sync: off";
    }
}
