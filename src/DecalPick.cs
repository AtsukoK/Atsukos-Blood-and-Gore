using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.21 decal sheet picker (user: "pick from our decal sheets ... which decals a certain splat or drop ... is allowed to use ...
    // on which bullet type, and on which kind of particle. it must be easy to understand and see"). Each kind of splat picture
    // (World.Stamp's groups) has a list of the sheet cells it may use; the hit designer shows the sheets and you tick pictures.
    //  - stored in one setting, "Splat pictures allowed (made in the hit designer)", in the Splat pictures stage: so a calibre can
    //    have its own picks like any other setting (CalOwn); only kinds that differ from the built-in choice are written
    //  - a kind with nothing ticked leaves no mark
    internal static class DecalPick
    {
        internal sealed class Group
        {
            public string Id, Name, Help; public int Atlas;   // atlas: 0 StampAtlas, 1 ImpactAtlas, 2 DripAtlas (8 x 8 cells, rows from the bottom)
            public int[] Cells; public bool[] Default;
        }
        static int[] Range(int from, int n) => Enumerable.Range(from, n).ToArray();
        static bool[] All(int n, params int[] off) { var a = new bool[n]; for (int i = 0; i < n; i++) a[i] = !off.Contains(i); return a; }
        static bool[] Only(int n, int[] on) { var a = new bool[n]; foreach (var i in on) if (i >= 0 && i < n) a[i] = true; return a; }
        static readonly int[] FloorKeepDefault = { 0, 2, 5, 8, 9, 10, 11, 12, 13, 14, 15, 17, 18, 22 };   // = World.FloorKeep (0.14.40)

        // the ids are stored: never rename one
        internal static readonly Group[] Groups =
        {
            new Group { Id = "large", Name = "Big splats", Help = "Wall splats, big floor splats under hits, head hits on the floor.", Atlas = 0, Cells = Range(0, 16), Default = All(16) },
            new Group { Id = "drops", Name = "Small drop splats", Help = "The small marks of single drops (when not using the impact pictures).", Atlas = 0, Cells = Range(32, 16), Default = All(16) },
            new Group { Id = "spray", Name = "Spray splats", Help = "Fine spray marks.", Atlas = 0, Cells = Range(48, 16), Default = All(16) },
            new Group { Id = "dirspray", Name = "Directional spray (walls)", Help = "Spray with a tail along its flight, on walls behind hits.", Atlas = 0, Cells = Range(16, 16).Concat(Range(48, 8)).ToArray(), Default = All(24) },
            new Group { Id = "round", Name = "Drop impacts: round", Help = "What a drop leaves when it lands straight on.", Atlas = 1, Cells = Range(0, 32), Default = All(32) },
            new Group { Id = "angled", Name = "Drop impacts: angled", Help = "What a drop leaves when it lands at a slant (tail along the way it flew).", Atlas = 1, Cells = Range(32, 32), Default = All(32) },
            new Group { Id = "drips", Name = "Wall splats with drips", Help = "Wall splats whose drips run down. The first one is left out by default (too many streaks).", Atlas = 2, Cells = Range(0, 24), Default = All(24, 0) },
            new Group { Id = "floor", Name = "Heavy floor impacts", Help = "Big drops and blobs hitting the floor, tail along their way. Near-copies are left out by default.", Atlas = 2, Cells = Range(24, 24), Default = Only(24, FloorKeepDefault) },
            new Group { Id = "blast", Name = "Explosion bursts", Help = "The big burst splats of explosions.", Atlas = 2, Cells = Range(48, 8), Default = All(8) },
        };
        internal static readonly Dictionary<string, int> IndexOf = Groups.Select((g, i) => (g.Id, i)).ToDictionary(x => x.Id, x => x.i);

        // ---------------- stored text <-> ticks ----------------
        // "floor:1010...;drips:0111..." (one 0/1 per cell of the kind)
        internal static bool[][] Parse(string v)
        {
            var r = new bool[Groups.Length][];
            for (int i = 0; i < Groups.Length; i++) r[i] = (bool[])Groups[i].Default.Clone();
            if (string.IsNullOrEmpty(v)) return r;
            foreach (var part in v.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int c = part.IndexOf(':'); if (c <= 0) continue;
                if (!IndexOf.TryGetValue(part.Substring(0, c).Trim(), out int g)) continue;
                string bits = part.Substring(c + 1).Trim();
                for (int i = 0; i < r[g].Length; i++) r[g][i] = i < bits.Length ? bits[i] == '1' : Groups[g].Default[i];
            }
            return r;
        }
        internal static string Serialize(bool[][] t)
        {
            var parts = new List<string>();
            for (int g = 0; g < Groups.Length; g++)
            {
                if (IsDefault(t, g)) continue;
                parts.Add(Groups[g].Id + ":" + new string(t[g].Select(b => b ? '1' : '0').ToArray()));
            }
            return string.Join(";", parts);
        }
        internal static bool IsDefault(bool[][] t, int g) { for (int i = 0; i < t[g].Length; i++) if (t[g][i] != Groups[g].Default[i]) return false; return true; }

        // ---------------- in use (World.Stamp) ----------------
        // the setting's text -> for each kind the allowed indexes (cached by text: a calibre with its own picks has its own text)
        static readonly Dictionary<string, int[][]> cache = new Dictionary<string, int[][]>();
        static string lastText; static int[][] last;
        static int[][] Now()
        {
            string v = Plugin.DecalPicks != null ? Plugin.DecalPicks.Value ?? "" : "";
            if (ReferenceEquals(v, lastText) || v == lastText) return last;
            if (!cache.TryGetValue(v, out var a))
            {
                var t = Parse(v);
                a = new int[Groups.Length][];
                for (int g = 0; g < Groups.Length; g++) a[g] = Enumerable.Range(0, t[g].Length).Where(i => t[g][i]).ToArray();
                if (cache.Count > 64) cache.Clear();
                cache[v] = a;
            }
            lastText = v; last = a;
            return a;
        }
        internal static int Kills;   // stamps left out because their kind had nothing ticked
        // a random allowed index (into the kind's Cells) of a kind, -1 = nothing allowed
        // 1.2.22 impact builder: one splat with its own pictures (World.Stamp's kind must match, else the normal choice)
        static int forceG = -1; static int[] forceIx;
        internal static void Force(int g, int[] ix) { forceG = g; forceIx = ix; }
        internal static int Pick(int g)
        {
            if (g == forceG && forceIx != null && forceIx.Length > 0) return forceIx[UnityEngine.Random.Range(0, forceIx.Length)];
            var a = Now()[g];
            if (a.Length == 0) { Kills++; return -1; }
            return a[UnityEngine.Random.Range(0, a.Length)];
        }
        internal static int Cell(int g, int ix) => Groups[g].Cells[ix];
        internal const int GLarge = 0, GDrops = 1, GSpray = 2, GDirSpray = 3, GRound = 4, GAngled = 5, GDrips = 6, GFloor = 7, GBlast = 8;
    }
}
