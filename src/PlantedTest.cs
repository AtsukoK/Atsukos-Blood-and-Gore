using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.AssetsManager;
using EFT.Interactive;
using EFT.InventoryLogic;
using JsonType;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.56: test for GoreApi.WoundCorpse* in the test range. Makes a corpse the way another mod's GameWorld.SpawnLootCorpse does
    // (Corpse.CreateStillCorpse: no Player, ragdoll off, frozen pose) from a copy of the dummy: its clothes, cloned gear, its pose
    // tipped onto its back beside it. Then the designer's buttons give it a made-up death through the public API, as the other mod would.
    internal static class PlantedTest
    {
        static readonly List<Corpse> made = new List<Corpse>();
        internal static string Info = "";
        internal static int Count { get { made.RemoveAll(c => c == null); return made.Count; } }

        internal static void Plant()
        {
            try
            {
                if (!Singleton<GameWorld>.Instantiated) { Info = "no game world"; return; }
                var p = Dummy.Ps[Dummy.Target] ?? Dummy.Ps[0] ?? Dummy.Ps[1];
                if (p == null || p.Equipment == null) { Info = "no dummy to copy: wait until one stands"; return; }
                var gw = Singleton<GameWorld>.Instance;
                var pool = ((Component)p).GetComponent<PlayerPoolObject>();
                if (pool == null || pool.RigidbodySpawners == null || pool.RigidbodySpawners.Length == 0) { Info = "the dummy has no ragdoll bones"; return; }

                // the dummy's pose, tipped onto its back (feet stay, the face looks up), 1.3 m to its right, a little off the floor
                Transform root = ((Component)p).transform;
                Vector3 side = root.right * (1.3f + 0.9f * Count);
                Quaternion q = Quaternion.AngleAxis(-90f, root.right);
                var bones = new TransformSync[pool.RigidbodySpawners.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    var t = pool.RigidbodySpawners[i].transform;
                    bones[i] = new TransformSync { Position = root.position + side + q * (t.position - root.position) + Vector3.up * 0.14f, Rotation = q * t.rotation };
                }

                var json = new JsonCorpse
                {
                    Id = MongoID.Generate(),
                    Item = p.Equipment.CloneItem(),
                    Customization = p.Profile.Customization,
                    Side = p.Side,
                    Bones = bones,
                    ProfileID = MongoID.Generate(),
                    IsZombieCorpse = false,
                    Position = root.position + side,
                    Rotation = (q * root.rotation).eulerAngles,
                };
                var c = Corpse.CreateStillCorpse<Corpse>(gw, json, null);
                if (c == null) { Info = "the game made no corpse"; return; }
                made.Add(c);
                Info = $"planted corpse {Count} (no Player, frozen); now give it a death";
                Plugin.Log.LogInfo($"[Blood & Gore] planted test corpse made from {p.Profile?.Nickname}: {bones.Length} bones, {c.GetComponentsInChildren<BodyPartCollider>(true).Length} hit colliders");
            }
            catch (Exception e) { Info = "plant failed: " + e.Message; Plugin.Log.LogWarning("[Blood & Gore] planted test corpse: " + e); }
        }

        // through the public API, as another mod would call it (a seed of 0: a new death each time)
        internal static void Death(string style)
        {
            made.RemoveAll(c => c == null);
            if (made.Count == 0) { Info = "plant a corpse first"; return; }
            var c = made[made.Count - 1];
            int n = Atsuko.Gore.GoreApi.WoundCorpseRandom(c, style, 0);
            Info = $"{style}: {n} hits kept on the last planted corpse (Detailed log: 'random corpse death' + 'corpse wound kept' lines)";
        }

        internal static void Clear()
        {
            var gw = Singleton<GameWorld>.Instantiated ? Singleton<GameWorld>.Instance : null;
            foreach (var c in made)
            {
                if (c == null) continue;
                try
                {
                    if (gw != null)
                    {
                        gw.LootList.Remove(c);
                        try { if (c.ItemOwner != null) gw.ItemOwners.Remove(c.ItemOwner); } catch { }
                        try { gw.LootItems.Remove(c.GetNetId()); } catch { }
                    }
                    try { c.GetComponentInChildren<PlayerBody>()?.Dispose(); } catch { }
                    UnityEngine.Object.Destroy(c.gameObject);
                }
                catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] planted test corpse remove: " + e.Message); }
            }
            int n = made.Count;
            made.Clear();
            if (n > 0) Info = $"{n} planted corpse(s) removed";
        }
    }
}
