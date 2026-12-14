using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.33 (user: VC syncs its dismemberment in Fika, ours was local): the gore decision for a hit is made once, on the machine of
    // the HUMAN who fired (bots' shots: every machine still decides by itself, as before), and sent to everyone: the same hit data,
    // the same random seed and the decider's paint gate, so each machine cuts the same limb / opening / head. Clients send to the host,
    // the host applies it (unless it is the headless: relay only) and passes it to every client; a client skips its own packet.
    // 1.0.55 (public user without Fika: 'Could not load type of field GoreNet+<>O ... Fika.Core' broke Newtonsoft's Unity converters
    // (so SPT's /singleplayer/clientmods request failed) and Continuous Load Ammo's patches): NOTHING in this DLL names a Fika type any
    // more. The Fika side is its own small DLL (fikalink/, embedded here as a resource), loaded only when Fika is installed, and used
    // through delegates with plain types.
    internal static class GoreNet
    {
        internal static int Missed;
        static Func<bool> isServer, inRaid;
        static Action<object[]> send, sendPose, sendOp;   // 1.2.47: + ragdoll poses, gore ops
        static Func<string> stats;

        internal static bool IsServer => isServer == null || isServer();
        internal static bool InRaid => inRaid != null && inRaid();
        internal static string Stats() => (stats != null ? stats() : "?") + $" (missed {Missed})";

        internal static void Init()
        {
            byte[] raw;
            using (var s = typeof(GoreNet).Assembly.GetManifestResourceStream("Atsuko.BloodAndGore.Fika.dll"))
            {
                if (s == null) throw new Exception("the Fika link is missing from the DLL");
                using (var ms = new MemoryStream()) { s.CopyTo(ms); raw = ms.ToArray(); }
            }
            var t = Assembly.Load(raw).GetType("Atsuko.BloodAndGore.FikaLink.Bridge", true);
            t.GetField("Log").SetValue(null, (Action<string>)(m => Plugin.Log.LogInfo(m)));
            t.GetField("Headless").SetValue(null, (Func<bool>)(() => GoreSync.Headless));
            t.GetField("MyId").SetValue(null, (Func<string>)GoreSync.MyId);
            t.GetField("Received").SetValue(null, (Action<object[]>)OnReceived);
            t.GetField("ReceivedPose").SetValue(null, (Action<object[]>)(a => { try { BodySync.FromNet(a); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] pose sync: " + e.Message); } }));
            t.GetField("ReceivedOp").SetValue(null, (Action<object[]>)(a => { try { GoreOps.FromNet(a); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] op sync: " + e.Message); } }));
            sendPose = (Action<object[]>)Delegate.CreateDelegate(typeof(Action<object[]>), t.GetMethod("SendPose"));
            sendOp = (Action<object[]>)Delegate.CreateDelegate(typeof(Action<object[]>), t.GetMethod("SendOp"));
            isServer = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), t.GetMethod("IsServer"));
            inRaid = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), t.GetMethod("InRaid"));
            send = (Action<object[]>)Delegate.CreateDelegate(typeof(Action<object[]>), t.GetMethod("Send"));
            stats = (Func<string>)Delegate.CreateDelegate(typeof(Func<string>), t.GetMethod("Stats"));
            t.GetMethod("Init").Invoke(null, null);
            Plugin.Log.LogInfo("[Gore] Fika found: gore from players' shots is synced");
        }

        internal static void Send(GoreSync.Hit h)
        {
            if (send == null) return;
            send(new object[] { h.Sender, h.Victim, h.BonePath, h.Part, h.Pellets, h.Seed, h.Gate, h.Neck, h.WasAlive, h.At, h.Dir, h.N, h.Strength, h.Energy });
        }

        internal static void SendPose(object[] a) { if (sendPose != null) sendPose(a); }
        internal static void SendOp(object[] a) { if (sendOp != null) sendOp(a); }

        static void OnReceived(object[] a)
        {
            var h = new GoreSync.Hit
            {
                Sender = (string)a[0], Victim = (string)a[1], BonePath = (string)a[2], Part = (int)a[3], Pellets = (int)a[4], Seed = (int)a[5], Gate = (int)a[6],
                Neck = (bool)a[7], WasAlive = (bool)a[8], At = (Vector3)a[9], Dir = (Vector3)a[10], N = (Vector3)a[11], Strength = (float)a[12], Energy = (float)a[13]
            };
            if (!Shots.FromNet(h)) Missed++;
        }
    }
}
