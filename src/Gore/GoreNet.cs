using System.Collections.Generic;
using Comfort.Common;
using EFT;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.33 (user: VC syncs its dismemberment in Fika, ours was local): the gore decision for a hit is made once, on the machine of
    // the HUMAN who fired (bots' shots: every machine still decides by itself, as before), and sent to everyone: the same hit data,
    // the same random seed and the decider's paint gate, so each machine cuts the same limb / opening / head. Clients send to the host,
    // the host applies it (unless it is the headless: relay only) and passes it to every client; a client skips its own packet.
    // Kept in its own class: nothing here is touched without Fika (the plugin still loads without it).
    public struct GorePacket : INetSerializable
    {
        public string Sender, Victim, BonePath;
        public int Part, Pellets, Seed, Gate;
        public bool Neck, WasAlive;
        public Vector3 At, Dir, N;
        public float Strength, Energy;

        static void PutV(NetDataWriter w, Vector3 v) { w.Put(v.x); w.Put(v.y); w.Put(v.z); }
        static Vector3 GetV(NetDataReader r) => new Vector3(r.GetFloat(), r.GetFloat(), r.GetFloat());

        public void Serialize(NetDataWriter w)
        {
            w.Put(Sender ?? ""); w.Put(Victim ?? ""); w.Put(BonePath ?? "");
            w.Put(Part); w.Put(Pellets); w.Put(Seed); w.Put(Gate); w.Put(Neck); w.Put(WasAlive);
            PutV(w, At); PutV(w, Dir); PutV(w, N); w.Put(Strength); w.Put(Energy);
        }

        public void Deserialize(NetDataReader r)
        {
            Sender = r.GetString(); Victim = r.GetString(); BonePath = r.GetString();
            Part = r.GetInt(); Pellets = r.GetInt(); Seed = r.GetInt(); Gate = r.GetInt(); Neck = r.GetBool(); WasAlive = r.GetBool();
            At = GetV(r); Dir = GetV(r); N = GetV(r); Strength = r.GetFloat(); Energy = r.GetFloat();
        }
    }

    internal static class GoreNet
    {
        internal static int Sent, Got, Relayed, Missed;
        internal static bool IsServer => FikaBackendUtils.IsServer || !FikaBackendUtils.IsClient;

        internal static void Init()
        {
            FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(OnManager);
            Plugin.Log.LogInfo("[Gore] Fika found: gore from players' shots is synced");
        }

        static void OnManager(FikaNetworkManagerCreatedEvent e)
        {
            if (FikaBackendUtils.IsServer) e.Manager.RegisterPacket<GorePacket>(OnHostGot);
            else e.Manager.RegisterPacket<GorePacket>(OnClientGot);
            Plugin.Log.LogInfo($"[Gore] Fika gore sync registered as {(FikaBackendUtils.IsServer ? "HOST" : "CLIENT")}{(GoreSync.Headless ? " (headless: relay only)" : "")}");
        }

        static IFikaNetworkManager Manager => Singleton<IFikaNetworkManager>.Instantiated ? Singleton<IFikaNetworkManager>.Instance : null;

        internal static bool InRaid => Manager != null && Singleton<GameWorld>.Instantiated && (FikaBackendUtils.IsServer || FikaBackendUtils.IsClient);

        internal static void Send(GoreSync.Hit h)
        {
            var m = Manager;
            if (m == null) return;
            var p = new GorePacket
            {
                Sender = h.Sender, Victim = h.Victim, BonePath = h.BonePath, Part = h.Part, Pellets = h.Pellets, Seed = h.Seed, Gate = h.Gate,
                Neck = h.Neck, WasAlive = h.WasAlive, At = h.At, Dir = h.Dir, N = h.N, Strength = h.Strength, Energy = h.Energy
            };
            m.SendData(ref p, DeliveryMethod.ReliableOrdered);   // client: to the host; host: to every client
            Sent++;
        }

        static GoreSync.Hit From(GorePacket p) => new GoreSync.Hit
        {
            Sender = p.Sender, Victim = p.Victim, BonePath = p.BonePath, Part = p.Part, Pellets = p.Pellets, Seed = p.Seed, Gate = p.Gate,
            Neck = p.Neck, WasAlive = p.WasAlive, At = p.At, Dir = p.Dir, N = p.N, Strength = p.Strength, Energy = p.Energy
        };

        static void OnHostGot(GorePacket p)
        {
            if (!GoreSync.Headless) Take(p);
            var m = Manager;
            if (m != null) { m.SendData(ref p, DeliveryMethod.ReliableOrdered); Relayed++; }
        }

        static void OnClientGot(GorePacket p) => Take(p);

        static void Take(GorePacket p)
        {
            if (GoreSync.Headless) return;
            if (p.Sender == GoreSync.MyId()) return;   // our own, back from the host
            Got++;
            if (!Shots.FromNet(From(p))) Missed++;
        }
    }
}
