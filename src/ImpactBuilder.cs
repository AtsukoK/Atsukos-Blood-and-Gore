using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.22 custom impact builder (user: "let a user create a custom blood impact from scratch, where users can pick all the
    // available categories in drops/decals. And then create their own list of decals that spawn on a specific hit on the body /
    // floor / wall").
    //  - an IMPACT is a named list of splats: each = a kind of splat picture (DecalPick groups), which of its pictures, how many,
    //    how big, how far scattered, turned along the shot or any way, and a chance. Impacts are one library for every calibre
    //    ("Impact builder impacts" setting, master only).
    //  - SLOTS say where an impact is used: a body is hit (on the floor under it / the wall behind it), a drop lands on the floor /
    //    a wall / the ceiling. Landing slots add to the normal splat or replace it. The slots are one setting in the Splat pictures
    //    stage, so a calibre can use other impacts (PER CALIBRE, CalOwn).
    //  - stamps go through World.Stamp with the item's pictures forced (DecalPick.Force); at most 60 a frame from here
    internal static class ImpactBuilder
    {
        internal sealed class Item
        {
            public int Kind;                  // DecalPick group
            public bool[] Pics;               // null = the kind's pictures as picked on the sheets page
            public int CountMin = 1, CountMax = 1;
            public float SizeMin = 0.08f, SizeMax = 0.15f;   // half size (m)
            public float Scatter = 0.2f;      // m round the point
            public bool Along = true;         // tail along the shot / flight (else any turn)
            public float Chance = 1f;
            public Item Clone() { var i = (Item)MemberwiseClone(); i.Pics = Pics == null ? null : (bool[])Pics.Clone(); return i; }
        }
        internal sealed class Impact { public string Name; public List<Item> Items = new List<Item>(); }

        // ---------------- the library ----------------
        static readonly CultureInfo C = CultureInfo.InvariantCulture;
        static string F(float f) => f.ToString("0.###", C);
        static float P(string s, float d) => float.TryParse(s, NumberStyles.Float, C, out var f) ? f : d;
        static int Pi(string s, int d) => int.TryParse(s, NumberStyles.Integer, C, out var i) ? i : d;
        internal static List<Impact> ParseLib(string v)
        {
            var r = new List<Impact>();
            if (string.IsNullOrEmpty(v)) return r;
            try
            {
                foreach (var part in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int c = part.IndexOf(':'); if (c <= 0) continue;
                    var imp = new Impact { Name = Uri.UnescapeDataString(part.Substring(0, c)) };
                    foreach (var it in part.Substring(c + 1).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var f = it.Split(',');
                        if (f.Length < 10) continue;
                        int k = Mathf.Clamp(Pi(f[0], 0), 0, DecalPick.Groups.Length - 1);
                        var i = new Item
                        {
                            Kind = k, CountMin = Pi(f[2], 1), CountMax = Pi(f[3], 1), SizeMin = P(f[4], 0.08f), SizeMax = P(f[5], 0.15f),
                            Scatter = P(f[6], 0.2f), Along = f[7] == "1", Chance = P(f[8], 1f)
                        };
                        if (f[1].Length > 0) { i.Pics = new bool[DecalPick.Groups[k].Cells.Length]; for (int b = 0; b < i.Pics.Length && b < f[1].Length; b++) i.Pics[b] = f[1][b] == '1'; }
                        imp.Items.Add(i);
                    }
                    r.Add(imp);
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] impact builder impacts could not be read: " + e.Message); }
            return r;
        }
        internal static string SerializeLib(List<Impact> lib)
        {
            return string.Join("|", lib.Select(imp => Uri.EscapeDataString(imp.Name ?? "Impact") + ":" + string.Join(";", imp.Items.Select(i =>
                string.Join(",", i.Kind.ToString(C), i.Pics == null ? "" : new string(i.Pics.Select(b => b ? '1' : '0').ToArray()), i.CountMin.ToString(C), i.CountMax.ToString(C),
                    F(i.SizeMin), F(i.SizeMax), F(i.Scatter), i.Along ? "1" : "0", F(i.Chance), "0")))));   // last field: room for later
        }

        // ---------------- 1.2.37 built-in looks to copy ----------------
        // (user: let users copy a preset of the default impacts and slowly edit them). The built-in splats are worked out per landing
        // (size, speed, how far it flew, the angle), not stored lists; these are lists made to look like each of them at its usual
        // size, as a starting point. Sizes are half sizes (m), as on the page.
        static Item I(int kind, int c0, int c1, float s0, float s1, float scatter, bool along = true, float chance = 1f)
            => new Item { Kind = kind, CountMin = c0, CountMax = c1, SizeMin = s0, SizeMax = s1, Scatter = scatter, Along = along, Chance = chance };
        internal static readonly (string Name, string Help, Func<Item[]> Items)[] Builtins =
        {
            ("Wall behind a body hit", "the cluster a hit throws on the wall close behind: one big splat, slanted spray round it, drops further out, sometimes a drip picture",
                () => new[] { I(DecalPick.GLarge, 1, 1, 0.2f, 0.35f, 0f), I(DecalPick.GDirSpray, 1, 3, 0.1f, 0.22f, 0.2f), I(DecalPick.GDrops, 4, 9, 0.04f, 0.09f, 0.45f, false), I(DecalPick.GRound, 6, 14, 0.012f, 0.03f, 0.6f, false), I(DecalPick.GDrips, 1, 1, 0.12f, 0.3f, 0.15f, true, 0.35f) }),
            ("Floor under a body hit", "what lands under a hit: a floor splat with spines the way it went and drops round it",
                () => new[] { I(DecalPick.GFloor, 1, 1, 0.12f, 0.25f, 0f), I(DecalPick.GRound, 4, 9, 0.012f, 0.03f, 0.4f, false), I(DecalPick.GAngled, 2, 5, 0.015f, 0.035f, 0.5f) }),
            ("Big wall splat (main cluster)", "the big splat of the main cluster close behind a hit",
                () => new[] { I(DecalPick.GLarge, 1, 1, 0.2f, 0.4f, 0f) }),
            ("Slanted wall spray", "a cluster that came in at a slant: a directional spray, its tail along the flight",
                () => new[] { I(DecalPick.GDirSpray, 1, 1, 0.1f, 0.25f, 0f) }),
            ("Fine wall spray", "the other clusters: fine spray",
                () => new[] { I(DecalPick.GSpray, 1, 1, 0.08f, 0.2f, 0f) }),
            ("Far drops", "clusters that flew far break up into drops",
                () => new[] { I(DecalPick.GDrops, 1, 1, 0.06f, 0.15f, 0f, false) }),
            ("Lower wall drips", "lower-wall clusters: a drip picture, its drips running down",
                () => new[] { I(DecalPick.GDrips, 1, 1, 0.12f, 0.35f, 0f) }),
            ("Drop impact", "a single drop: round when it came in square, a teardrop when at an angle",
                () => new[] { I(DecalPick.GRound, 1, 1, 0.02f, 0.045f, 0f, false, 0.5f), I(DecalPick.GAngled, 1, 1, 0.02f, 0.045f, 0f, true, 0.5f) }),
            ("Big floor splat", "a big blob on the floor (head drops, under hits)",
                () => new[] { I(DecalPick.GFloor, 1, 1, 0.15f, 0.3f, 0f), I(DecalPick.GRound, 3, 7, 0.012f, 0.03f, 0.35f, false) }),
            ("Blast burst", "next to an explosion",
                () => new[] { I(DecalPick.GBlast, 1, 1, 0.3f, 0.6f, 0f, false), I(DecalPick.GDrops, 3, 6, 0.05f, 0.12f, 0.8f, false) }),
        };

        // ---------------- the slots ----------------
        internal sealed class Slot { public string Id, Name, Help; public bool Landing; }
        // the ids are stored: never rename one
        internal static readonly Slot[] Slots =
        {
            new Slot { Id = "bodyfloor", Name = "A body is hit: on the floor under it", Help = "Once per hit on a body, on the floor below the hit point." },
            new Slot { Id = "bodywall", Name = "A body is hit: on the wall behind it", Help = "Once per hit on a body, on the first wall the shot's line meets behind it (within the reach)." },
            new Slot { Id = "landfloor", Name = "Blood lands on the floor", Help = "Each drop / blob of spray that lands on a floor.", Landing = true },
            new Slot { Id = "landwall", Name = "Blood lands on a wall", Help = "Each drop / blob of spray that lands on a wall.", Landing = true },
            new Slot { Id = "landceil", Name = "Blood lands on the ceiling", Help = "Each drop / blob of spray that lands on a ceiling.", Landing = true },
        };
        internal sealed class Use { public string Impact = ""; public bool Replace, BigOnly = true; public float Reach = 3f; }
        internal static Use[] ParseUses(string v)
        {
            var r = new Use[Slots.Length];
            for (int i = 0; i < r.Length; i++) r[i] = new Use();
            if (string.IsNullOrEmpty(v)) return r;
            foreach (var part in v.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var f = part.Split('~');
                int s = Array.FindIndex(Slots, x => x.Id == f[0]); if (s < 0 || f.Length < 5) continue;
                r[s] = new Use { Impact = Uri.UnescapeDataString(f[1]), Replace = f[2] == "1", BigOnly = f[3] == "1", Reach = P(f[4], 3f) };
            }
            return r;
        }
        internal static string SerializeUses(Use[] u)
        {
            var parts = new List<string>();
            for (int i = 0; i < Slots.Length; i++)
                if (u[i] != null && !string.IsNullOrEmpty(u[i].Impact))
                    parts.Add(string.Join("~", Slots[i].Id, Uri.EscapeDataString(u[i].Impact), u[i].Replace ? "1" : "0", u[i].BigOnly ? "1" : "0", F(u[i].Reach)));
            return string.Join(";", parts);
        }

        // ---------------- in use ----------------
        static string libText, usesText; static Dictionary<string, Impact> lib = new Dictionary<string, Impact>();
        static readonly Dictionary<string, Use[]> usesCache = new Dictionary<string, Use[]>();
        static Use[] uses = ParseUses("");
        static bool anyUse;
        static void Sync()
        {
            string lt = Plugin.ImpactLib != null ? Plugin.ImpactLib.Value ?? "" : "";
            if (lt != libText) { libText = lt; lib = new Dictionary<string, Impact>(); foreach (var i in ParseLib(lt)) lib[i.Name] = i; }
            string ut = Plugin.ImpactUses != null ? Plugin.ImpactUses.Value ?? "" : "";   // a calibre's own uses are poked in by CalOwn
            if (!ReferenceEquals(ut, usesText) && ut != usesText)
            {
                usesText = ut;
                if (!usesCache.TryGetValue(ut, out uses)) { if (usesCache.Count > 64) usesCache.Clear(); usesCache[ut] = uses = ParseUses(ut); }
                anyUse = uses.Any(x => !string.IsNullOrEmpty(x.Impact));
            }
        }
        static int frame, madeThisFrame;
        internal static int Made, Replaced;
        // 1.2.35 (user: how can I tell they are active? I see no difference): what each place did last, shown on the builder page and
        // under the test buttons, and logged (at most once a second a place)
        internal static readonly string[] SlotNote = new string[5];
        internal static readonly float[] SlotAt = { -1f, -1f, -1f, -1f, -1f };
        internal static readonly int[] SlotMade = new int[5], SlotTimes = new int[5];
        static readonly float[] logAt = new float[5];
        static void Note(int s, string what, int made)
        {
            SlotNote[s] = what; SlotAt[s] = Time.unscaledTime;
            if (made > 0) { SlotMade[s] += made; SlotTimes[s]++; }
            if (Time.unscaledTime >= logAt[s]) { logAt[s] = Time.unscaledTime + 1f; Plugin.Log.LogInfo($"[Blood & Gore] impact builder, {Slots[s].Name}: {what}"); }
        }
        internal static string Status(int s)
        {
            if (SlotAt[s] < 0f) return "not used yet since the game started";
            return $"{Time.unscaledTime - SlotAt[s]:0} s ago: {SlotNote[s]}   (in all: {SlotMade[s]} splats from {SlotTimes[s]} times)";
        }
        internal static void ResetStatus() { for (int i = 0; i < 5; i++) { SlotNote[i] = null; SlotAt[i] = -1f; SlotMade[i] = SlotTimes[i] = 0; } }
        static bool Budget() { if (Time.frameCount != frame) { frame = Time.frameCount; madeThisFrame = 0; } return madeThisFrame < 60; }

        // a body was hit (Hooks.Hit, under the round's calibre)
        internal static void OnBodyHit(Vector3 at, Vector3 dir)
        {
            if (!World.Ready || !World.Stamps) return;
            Sync(); if (!anyUse) return;
            if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
            dir.Normalize();
            var uf = uses[0];
            if (Get(uf, out var fimp))
            {
                if (Physics.Raycast(at + Vector3.up * 0.05f, Vector3.down, out var fh, 3f, Spray.WorldMask, QueryTriggerInteraction.Ignore))
                { int m = Run(fimp, fh.point, fh.normal, dir); Note(0, m > 0 ? $"'{fimp.Name}' made {m} splats" : $"'{fimp.Name}' made nothing ({Why})", m); }
                else Note(0, "no floor within 3 m under the hit", 0);
            }
            else if (!string.IsNullOrEmpty(uf.Impact)) Note(0, $"'{uf.Impact}' not found or empty", 0);
            var uw = uses[1];
            if (Get(uw, out var wimp))
            {
                float reach = Mathf.Max(0.3f, uw.Reach);
                if (Physics.Raycast(at + dir * 0.25f, dir, out var wh, reach, Spray.WorldMask, QueryTriggerInteraction.Ignore) && Mathf.Abs(wh.normal.y) < 0.6f)
                { int m = Run(wimp, wh.point, wh.normal, dir); Note(1, m > 0 ? $"'{wimp.Name}' made {m} splats on the wall {wh.distance + 0.25f:0.00} m behind" : $"'{wimp.Name}' made nothing ({Why})", m); }
                else Note(1, $"no wall within the reach ({reach:0.0} m) along the shot behind the hit", 0);
            }
            else if (!string.IsNullOrEmpty(uw.Impact)) Note(1, $"'{uw.Impact}' not found or empty", 0);
        }
        // a drop / blob landed (Spray.Land): true = the normal splat is replaced
        internal static bool OnLand(Vector3 p, Vector3 n, Vector3 dir, bool big)
        {
            if (Plugin.ImpactUses == null) return false;
            Sync(); if (!anyUse) return false;
            int s = n.y > 0.6f ? 2 : n.y < -0.6f ? 4 : 3;
            var u = uses[s];
            if (!Get(u, out var imp)) { if (!string.IsNullOrEmpty(u.Impact)) Note(s, $"'{u.Impact}' not found or empty", 0); return false; }
            if (u.BigOnly && !big) return false;
            int m = Run(imp, p, n, dir);
            Note(s, m > 0 ? $"'{imp.Name}' made {m} splats" + (u.Replace ? " (instead of the normal splat)" : "") : $"'{imp.Name}' made nothing ({Why})", m);
            if (u.Replace) Replaced++;
            return u.Replace;
        }
        static bool Get(Use u, out Impact imp) { imp = null; return u != null && !string.IsNullOrEmpty(u.Impact) && lib.TryGetValue(u.Impact, out imp) && imp.Items.Count > 0; }

        static readonly int[] stampGroup = { World.StampLarge, World.StampDrops, World.StampSpray, World.SprayDirectional, World.ImpactRound, World.ImpactAngled, World.WallDrips, World.FloorHeavy, World.BlastBurst };
        static string Why = "";
        internal static int Run(Impact imp, Vector3 p, Vector3 n, Vector3 dir)
        {
            int made = 0, off = 0, noPics = 0, chance = 0; bool full = false;
            Why = "";
            if (imp == null || !World.Ready || !World.Stamps) { Why = "splats are off"; return 0; }
            n = n.sqrMagnitude > 1e-6f ? n.normalized : Vector3.up;
            Vector3 t1 = Vector3.Cross(n, Mathf.Abs(n.y) > 0.9f ? Vector3.right : Vector3.up).normalized, t2 = Vector3.Cross(n, t1);
            foreach (var it in imp.Items)
            {
                if (it.Chance < 1f && UnityEngine.Random.value > it.Chance) { chance++; continue; }
                int cnt = UnityEngine.Random.Range(Mathf.Max(0, it.CountMin), Mathf.Max(it.CountMin, it.CountMax) + 1);
                int[] pics = it.Pics == null ? null : Enumerable.Range(0, it.Pics.Length).Where(i => it.Pics[i]).ToArray();
                if (pics != null && pics.Length == 0) { noPics++; continue; }
                for (int c = 0; c < cnt; c++)
                {
                    if (!Budget()) { full = true; break; }
                    Vector3 q = p;
                    if (it.Scatter > 0.001f)
                    {
                        var o = UnityEngine.Random.insideUnitCircle * it.Scatter;
                        Vector3 cand = p + t1 * o.x + t2 * o.y;
                        // onto the surface there (a scattered splat must not hang in the air past an edge)
                        if (Physics.Raycast(cand + n * 0.15f, -n, out var h, 0.4f, Spray.WorldMask, QueryTriggerInteraction.Ignore) && Vector3.Dot(h.normal, n) > 0.8f) q = h.point;
                        else { off++; continue; }
                    }
                    Vector3 along = it.Along ? dir : Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), n) * t1;
                    float half = UnityEngine.Random.Range(Mathf.Min(it.SizeMin, it.SizeMax), Mathf.Max(it.SizeMin, it.SizeMax));
                    DecalPick.Force(it.Kind, pics);
                    try { World.Stamp(q + n * 0.002f, n, along, half, stampGroup[Mathf.Clamp(it.Kind, 0, stampGroup.Length - 1)]); }
                    finally { DecalPick.Force(-1, null); }
                    madeThisFrame++; Made++; made++;
                }
            }
            var w = new List<string>();
            if (off > 0) w.Add($"{off} scattered off the surface");
            if (noPics > 0) w.Add($"{noPics} splat rows have no pictures ticked");
            if (chance > 0) w.Add($"{chance} rows skipped by chance");
            if (full) w.Add("60 a frame reached");
            Why = w.Count > 0 ? string.Join(", ", w) : "no splats in it";
            return made;
        }
    }
}
