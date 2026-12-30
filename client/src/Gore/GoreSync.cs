using Comfort.Common;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class GoreSync
    {
        internal sealed class Hit
        {
            public string Sender, Victim, BonePath;
            public int Part, Pellets, Seed, Gate;
            public bool Neck, WasAlive;
            public Vector3 At, Dir, N;
            public float Strength, Energy;
        }

        internal static bool Fika;
        internal static bool Headless => Application.isBatchMode || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;

        internal static bool On => Fika && Plugin.SyncGore != null && Plugin.SyncGore.Value && NetInRaid();
        static bool NetInRaid() { try { return GoreNet.InRaid; } catch { return false; } }

        internal static bool OwnsBots()
        {
            if (!Fika || Atsuko.BloodFlow.Range.InHideout) return true;
            try { return GoreNet.IsServer; } catch { return true; }
        }

        internal static string MyId()
        {
            try { return Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance.MainPlayer?.ProfileId : null; } catch { return null; }
        }

        internal static int Authority(string shooter)
        {
            if (!On || string.IsNullOrEmpty(shooter)) return 0;
            string me = MyId();
            if (me != null && shooter == me) return 1;
            try
            {
                var sp = Singleton<GameWorld>.Instance.GetEverExistedPlayerByProfileId(shooter);
                if (sp != null && !sp.IsAI) return 2;
            }
            catch { }
            return 0;
        }

        internal static void Send(Hit h) { try { GoreNet.Send(h); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] sync send: " + e.Message); } }

        internal static string Path(Transform root, Transform t)
        {
            var sb = new System.Text.StringBuilder();
            for (var x = t; x != null && x != root; x = x.parent) sb.Insert(0, sb.Length > 0 ? x.name + "/" : x.name);
            return sb.ToString();
        }

        internal static Transform Find(Transform root, string path)
        {
            if (root == null || string.IsNullOrEmpty(path)) return null;
            var t = root.Find(path);
            if (t != null) return t;
            string last = path.Substring(path.LastIndexOf('/') + 1);
            foreach (var c in root.GetComponentsInChildren<Transform>(true)) if (c.name == last) return c;
            return null;
        }

        internal static string Summary() => Fika ? $"sync: sent {SafeSent()}" : "sync: no Fika";
        static string SafeSent() { try { return GoreNet.Stats(); } catch { return "?"; } }
    }
}
