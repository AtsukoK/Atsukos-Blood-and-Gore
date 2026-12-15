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

    // 1.2.47 ragdoll sync: one body's ragdoll bone poses from the machine that owns it (see Gore/BodySync.cs).
    // As object[] { Sender, Victim, Claim, Settled, float[] Data (per bone: px py pz qx qy qz qw) }
    public struct PosePacket : INetSerializable
    {
        public string Sender, Victim; public int Claim; public bool Settled; public float[] Data;
        public void Serialize(NetDataWriter w)
        {
            w.Put(Sender ?? ""); w.Put(Victim ?? ""); w.Put(Claim); w.Put(Settled);
            int n = Data != null ? Data.Length : 0; w.Put((ushort)n);
            for (int i = 0; i < n; i++) w.Put(Data[i]);
        }
        public void Deserialize(NetDataReader r)
        {
            Sender = r.GetString(); Victim = r.GetString(); Claim = r.GetInt(); Settled = r.GetBool();
            int n = r.GetUShort(); Data = new float[n];
            for (int i = 0; i < n; i++) Data[i] = r.GetFloat();
        }
        internal object[] ToArray() => new object[] { Sender, Victim, Claim, Settled, Data };
        internal static PosePacket From(object[] a) => new PosePacket { Sender = (string)a[0], Victim = (string)a[1], Claim = (int)a[2], Settled = (bool)a[3], Data = (float[])a[4] };
    }

    // 1.2.47 gore that is not a shot decision (blast on a body, a mod weapon's cut, blood of a hit only its shooter saw), see Gore/GoreOps.cs.
    // As object[] { Sender, Victim, Kind, Seed, Flags, I1, S1, A, B, C, float[] F }
    public struct OpPacket : INetSerializable
    {
        public string Sender, Victim, S1; public int Kind, Seed, Flags, I1; public Vector3 A, B, C; public float[] F;
        static void PutV(NetDataWriter w, Vector3 v) { w.Put(v.x); w.Put(v.y); w.Put(v.z); }
        static Vector3 GetV(NetDataReader r) => new Vector3(r.GetFloat(), r.GetFloat(), r.GetFloat());
        public void Serialize(NetDataWriter w)
        {
            w.Put(Sender ?? ""); w.Put(Victim ?? ""); w.Put(S1 ?? ""); w.Put(Kind); w.Put(Seed); w.Put(Flags); w.Put(I1);
            PutV(w, A); PutV(w, B); PutV(w, C);
            int n = F != null ? F.Length : 0; w.Put((byte)n);
            for (int i = 0; i < n; i++) w.Put(F[i]);
        }
        public void Deserialize(NetDataReader r)
        {
            Sender = r.GetString(); Victim = r.GetString(); S1 = r.GetString(); Kind = r.GetInt(); Seed = r.GetInt(); Flags = r.GetInt(); I1 = r.GetInt();
            A = GetV(r); B = GetV(r); C = GetV(r);
            int n = r.GetByte(); F = new float[n];
            for (int i = 0; i < n; i++) F[i] = r.GetFloat();
        }
        internal object[] ToArray() => new object[] { Sender, Victim, Kind, Seed, Flags, I1, S1, A, B, C, F };
        internal static OpPacket From(object[] a) => new OpPacket
        {
            Sender = (string)a[0], Victim = (string)a[1], Kind = (int)a[2], Seed = (int)a[3], Flags = (int)a[4], I1 = (int)a[5], S1 = (string)a[6],
            A = (Vector3)a[7], B = (Vector3)a[8], C = (Vector3)a[9], F = (float[])a[10]
        };
    }

    public static class Bridge
    {
        // set by the main DLL before Init
        public static Action<string> Log;
        public static Func<bool> Headless;
        public static Func<string> MyId;
        public static Action<object[]> Received;
        public static Action<object[]> ReceivedPose, ReceivedOp;   // 1.2.47
        public static int PosesSent, PosesGot, OpsSent, OpsGot;

        public static int Sent, Got, Relayed;

        public static void Init()
        {
            FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(OnManager);
        }

        static void OnManager(FikaNetworkManagerCreatedEvent e)
        {
            if (FikaBackendUtils.IsServer)
            {
                e.Manager.RegisterPacket<GorePacket>(OnHostGot);
                e.Manager.RegisterPacket<PosePacket>(OnHostPose);   // 1.2.47
                e.Manager.RegisterPacket<OpPacket>(OnHostOp);
            }
            else
            {
                e.Manager.RegisterPacket<GorePacket>(OnClientGot);
                e.Manager.RegisterPacket<PosePacket>(OnClientPose);
                e.Manager.RegisterPacket<OpPacket>(OnClientOp);
            }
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

        public static string Stats() => $"{Sent}, got {Got}, relayed {Relayed}; poses sent {PosesSent} got {PosesGot}; ops sent {OpsSent} got {OpsGot}";

        // 1.2.47: client -> host -> every client (the headless host only passes them on); a machine skips its own
        public static void SendPose(object[] a)
        {
            var m = Manager; if (m == null) return;
            var p = PosePacket.From(a);
            m.SendData(ref p, PoseWay(p));   // 1.2.58: moving poses unreliable + sequenced (a lost one no longer holds back the next)
            PosesSent++;
        }
        public static void SendOp(object[] a)
        {
            var m = Manager; if (m == null) return;
            var p = OpPacket.From(a);
            m.SendData(ref p, DeliveryMethod.ReliableOrdered);
            OpsSent++;
        }
        static DeliveryMethod PoseWay(PosePacket p) => p.Settled ? DeliveryMethod.ReliableOrdered : DeliveryMethod.Sequenced;
        static void OnHostPose(PosePacket p) { TakePose(p); var m = Manager; if (m != null) { m.SendData(ref p, PoseWay(p)); Relayed++; } }
        static void OnClientPose(PosePacket p) => TakePose(p);
        static void TakePose(PosePacket p)
        {
            if (IsHeadless() || (MyId != null && p.Sender == MyId())) return;
            PosesGot++; ReceivedPose?.Invoke(p.ToArray());
        }
        static void OnHostOp(OpPacket p) { TakeOp(p); var m = Manager; if (m != null) { m.SendData(ref p, DeliveryMethod.ReliableOrdered); Relayed++; } }
        static void OnClientOp(OpPacket p) => TakeOp(p);
        static void TakeOp(OpPacket p)
        {
            if (IsHeadless() || (MyId != null && p.Sender == MyId())) return;
            OpsGot++; ReceivedOp?.Invoke(p.ToArray());
        }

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
