using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.1.10 (one-raid question, 2026-12-13): which material kinds (shaders) the game draws bodies, clothes and gear with, and how many
    // cuts land on each. Answers whether "swap to our own copy that can leave holes out" would cover most hits with a few copies.
    // Read only: nothing is changed. Each body is looked at once alive and once dead. Table written to
    // BepInEx/BloodAndGore_shaders.txt (overwritten) and a short line in the log when new kinds turn up.
    internal static class ShaderCensus
    {
        sealed class Kind
        {
            public string Name;
            public readonly HashSet<int> Renderers = new HashSet<int>();
            public readonly HashSet<string> Mats = new HashSet<string>();
            public readonly List<string> Samples = new List<string>();
            public int Skinned, Cuts, GearCuts, Queue;
            public string Props;
        }

        static readonly Dictionary<string, Kind> kinds = new Dictionary<string, Kind>();
        static readonly HashSet<int> seenAlive = new HashSet<int>(), seenDead = new HashSet<int>();
        static readonly List<string> fresh = new List<string>();
        static float nextScan, nextFile;
        static bool dirty;

        static bool Ours(Shader sh) => sh != null && sh.name.StartsWith("Atsuko/", StringComparison.Ordinal);

        static Kind Get(Shader sh)
        {
            string name = sh != null ? sh.name : "(no shader)";
            if (!kinds.TryGetValue(name, out var k))
            {
                k = new Kind { Name = name };
                kinds[name] = k;
                fresh.Add(name);
            }
            return k;
        }

        static void Add(Renderer r)
        {
            if (r == null) return;
            var mats = r.sharedMaterials;
            if (mats == null) return;
            foreach (var m in mats)
            {
                if (m == null || Ours(m.shader)) continue;
                var k = Get(m.shader);
                if (k.Renderers.Add(r.GetInstanceID()))
                {
                    if (r is SkinnedMeshRenderer) k.Skinned++;
                    if (k.Samples.Count < 12 && !k.Samples.Contains(r.name)) k.Samples.Add(r.name);
                }
                k.Mats.Add(m.name);
                if (k.Props == null)
                {
                    k.Queue = m.renderQueue;
                    try { k.Props = string.Join(", ", m.GetTexturePropertyNames()); } catch { k.Props = "?"; }
                }
                dirty = true;
            }
        }

        // a cut tried on this mesh (the shot line came near it)
        internal static void Cut(Renderer r, bool gear)
        {
            try
            {
                if (r == null) return;
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || Ours(m.shader)) continue;
                    var k = Get(m.shader);
                    if (gear) k.GearCuts++; else k.Cuts++;
                    dirty = true;
                }
            }
            catch { }
        }

        internal static void Tick()
        {
            if (Time.time < nextScan) return;
            nextScan = Time.time + 5f;
            try
            {
                foreach (var b in Bodies.All)
                {
                    if (b == null || b.Gone) continue;
                    int id = b.Root.GetInstanceID();
                    var set = b.Dead ? seenDead : seenAlive;
                    if (!set.Add(id)) continue;
                    foreach (var r in b.Root.GetComponentsInChildren<Renderer>(true)) Add(r);
                }
                if (fresh.Count > 0)
                {
                    Plugin.Log.LogInfo($"[Shaders] new material kind(s) on bodies: {string.Join(" | ", fresh)} (now {kinds.Count} in all; table in BepInEx/BloodAndGore_shaders.txt)");
                    fresh.Clear();
                }
                if (dirty && Time.time >= nextFile) { nextFile = Time.time + 30f; dirty = false; WriteFile(); }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Shaders] census: " + e.Message); }
        }

        static void WriteFile()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Blood & Gore material census, {DateTime.Now:yyyy-MM-dd HH:mm:ss}. Bodies looked at: {seenAlive.Count} alive, {seenDead.Count} dead.");
            sb.AppendLine("Sorted by cut tries (skin/clothes + gear), then by how many renderers use it.");
            sb.AppendLine();
            foreach (var k in kinds.Values.OrderByDescending(x => x.Cuts + x.GearCuts).ThenByDescending(x => x.Renderers.Count))
            {
                sb.AppendLine($"== {k.Name}");
                sb.AppendLine($"   renderers {k.Renderers.Count} (skinned {k.Skinned}), materials {k.Mats.Count}, cut tries {k.Cuts} skin/clothes + {k.GearCuts} gear, queue {k.Queue}, _Decal {(k.Name.Contains("_Decal") ? "yes" : "no")}");
                sb.AppendLine($"   textures: {k.Props}");
                sb.AppendLine($"   e.g. {string.Join(", ", k.Samples)}");
            }
            try { File.WriteAllText(Path.Combine(BepInEx.Paths.BepInExRootPath, "BloodAndGore_shaders.txt"), sb.ToString()); }
            catch (Exception e) { Plugin.Log.LogWarning("[Shaders] file: " + e.Message); }
        }
    }
}
