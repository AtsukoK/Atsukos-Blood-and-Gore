using System;
using Comfort.Common;
using EFT;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;
using UnityEngine;

namespace Atsuko.BloodAndGore.FikaLink
{
    // 1.0.33 gore sync, moved here in 1.0.55 (see FikaLink.csproj). The main DLL talks to it only through Bridge's static members, with
    // plain types: a hit travels as object[] { Sender, Victim, BonePath, Part, Pellets, Seed, Gate, Neck, WasAlive, At, Dir, N, Strength, Energy }.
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

        internal object[] ToArray() => new object[] { Sender, Victim, BonePath, Part, Pellets, Seed, Gate, Neck, WasAlive, At, Dir, N, Strength, Energy };

        internal static GorePacket From(object[] a) => new GorePacket
        {
            Sender = (string)a[0], Victim = (string)a[1], BonePath = (string)a[2], Part = (int)a[3], Pellets = (int)a[4], Seed = (int)a[5], Gate = (int)a[6],
            Neck = (bool)a[7], WasAlive = (bool)a[8], At = (Vector3)a[9], Dir = (Vector3)a[10], N = (Vector3)a[11], Strength = (float)a[12], Energy = (float)a[13]
        };
    }

    public static class Bridge
    {
        // set by the main DLL before Init
        public static Action<string> Log;
        public static Func<bool> Headless;
        public static Func<string> MyId;
        public static Action<object[]> Received;

        public static int Sent, Got, Relayed;

        public static void Init()
        {
            FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(OnManager);
        }

        static void OnManager(FikaNetworkManagerCreatedEvent e)
        {
            if (FikaBackendUtils.IsServer) e.Manager.RegisterPacket<GorePacket>(OnHostGot);
            else e.Manager.RegisterPacket<GorePacket>(OnClientGot);
            Log?.Invoke($"[Gore] Fika gore sync registered as {(FikaBackendUtils.IsServer ? "HOST" : "CLIENT")}{(IsHeadless() ? " (headless: relay only)" : "")}");
        }

        static bool IsHeadless() => Headless != null && Headless();

        static IFikaNetworkManager Manager => Singleton<IFikaNetworkManager>.Instantiated ? Singleton<IFikaNetworkManager>.Instance : null;

        public static bool IsServer() => FikaBackendUtils.IsServer || !FikaBackendUtils.IsClient;

        public static bool InRaid() => Manager != null && Singleton<GameWorld>.Instantiated && (FikaBackendUtils.IsServer || FikaBackendUtils.IsClient);

        public static void Send(object[] hit)
        {
            var m = Manager;
            if (m == null) return;
            var p = GorePacket.From(hit);
            m.SendData(ref p, DeliveryMethod.ReliableOrdered);   // client: to the host; host: to every client
            Sent++;
        }

        public static string Stats() => $"{Sent}, got {Got}, relayed {Relayed}";

        static void OnHostGot(GorePacket p)
        {
            if (!IsHeadless()) Take(p);
            var m = Manager;
            if (m != null) { m.SendData(ref p, DeliveryMethod.ReliableOrdered); Relayed++; }
        }

        static void OnClientGot(GorePacket p) => Take(p);

        static void Take(GorePacket p)
        {
            if (IsHeadless()) return;
            if (MyId != null && p.Sender == MyId()) return;   // our own, back from the host
            Got++;
            Received?.Invoke(p.ToArray());
        }
    }
}
