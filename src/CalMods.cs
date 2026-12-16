using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using EFT.InventoryLogic;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.18 per-calibre multipliers. The master settings stay the base for every round; a calibre can scale a focused set of them
    // ("x master": 1 = same as master). Nothing changes for a calibre until one of its knobs is moved.
    //  - a hit sets Current from the round's calibre (Blood.OnShot); Spray.NewBurst keeps it with the burst, so drops that land
    //    later still use the calibre that threw them; a body keeps the calibre of its last hit for its pool
    //  - stored in one setting (saved with the main presets) by knob id, so knobs can be added later without breaking old values
    //  - calibre presets: text files of just these values, apart from the main presets (load under any main preset)
    internal static class CalMods
    {
        internal sealed class Knob { public string Id, Group, Name, Help; public float Max = 3f; }

        // the knob ids are stored: never rename one
        internal static readonly Knob[] Knobs =
        {
            new Knob { Id = "power", Group = "The round as a whole (1.2.49)", Name = "Power", Help = "How hard this round counts everywhere: wound size, cuts, head bursts, limbs." },
            new Knob { Id = "headdmg", Group = "The round as a whole (1.2.49)", Name = "Head damage", Help = "How much of a head one hit takes (dynamic head)." },
            new Knob { Id = "headburst", Group = "The round as a whole (1.2.49)", Name = "Head bursts / explodes", Help = "x the chances of a head burst and of the whole head exploding. 0 = never." },
            new Knob { Id = "headfull", Group = "The round as a whole (1.2.49)", Name = "Whole head explodes", Help = "1.2.74 (user): x the chance of the whole head exploding (dynamic head: the biggest blowout), also from the round's power alone. 0 = this round never takes the whole head; its power and ordinary bursts stay as they are." },
            new Knob { Id = "wholeblood", Group = "The round as a whole (1.2.49)", Name = "Whole head blood when kept", Help = "1.2.74: with 'Whole head explodes' at 0: 1 = a shot that would have taken the whole head still throws its pieces and blood (and blows out part of the head); 0 = an ordinary head shot. Needs the setting 'Head: whole head switched off keeps its pieces and blood'.", Max = 1f },
            new Knob { Id = "headhole", Group = "The round as a whole (1.2.49)", Name = "Clean tunnel through the head", Help = "x the chance of a clean tunnel through the head (the dynamic head's tunnel; with the Old look the old clean hole through)." },
            new Knob { Id = "limboff", Group = "The round as a whole (1.2.49)", Name = "Limbs come off", Help = "x how easily arms and legs come off. 0 = never." },
            new Knob { Id = "torso", Group = "The round as a whole (1.2.49)", Name = "Chest / belly opens", Help = "x how easily the chest and belly are torn open." },
            new Knob { Id = "entrysize", Group = "Wounds on the body", Name = "Entry wound size", Help = "The hole and the painted wound where the round goes in." },
            new Knob { Id = "exitsize",  Group = "Wounds on the body", Name = "Exit wound size", Help = "The hole and the painted wound where it comes out." },
            new Knob { Id = "exitodds",  Group = "Wounds on the body", Name = "Exit chance", Help = "How often it goes through (an exit wound and the blood behind). x3 = nearly always.", Max = 3f },
            new Knob { Id = "inamt",  Group = "Spray out of the entry (towards the shooter)", Name = "Amount", Help = "How many drops the entry squirt throws." },
            new Knob { Id = "insize", Group = "Spray out of the entry (towards the shooter)", Name = "Drop size" },
            new Knob { Id = "inspd",  Group = "Spray out of the entry (towards the shooter)", Name = "Speed / reach" },
            new Knob { Id = "outamt",  Group = "Spray out of the exit (behind the body)", Name = "Amount", Help = "Exit spray, exit burst and the open area plume." },
            new Knob { Id = "outsize", Group = "Spray out of the exit (behind the body)", Name = "Drop size" },
            new Knob { Id = "outspd",  Group = "Spray out of the exit (behind the body)", Name = "Speed / reach", Help = "Faster = the blood flies further behind." },
            new Knob { Id = "outspread", Group = "Spray out of the exit (behind the body)", Name = "Spread (grouping)", Help = "1.2.57: below 1 = a tighter group round the shot line, above 1 = a wider fan. x Exit spray spread." },
            new Knob { Id = "rndamt",  Group = "Drops round the hit and under it", Name = "Amount", Help = "All-round drops and the drops falling under the hit." },
            new Knob { Id = "rndsize", Group = "Drops round the hit and under it", Name = "Drop size" },
            new Knob { Id = "headamt",  Group = "Head blowout", Name = "Amount", Help = "Drops of a head burst / explode." },
            new Knob { Id = "headsize", Group = "Head blowout", Name = "Drop size" },
            new Knob { Id = "headspd",  Group = "Head blowout", Name = "Speed / reach" },
            new Knob { Id = "flooramt",  Group = "Where it lands: floor", Name = "Amount of splats", Help = "Below 1: some floor marks are left out. Above 1: extra marks beside them." },
            new Knob { Id = "floorsize", Group = "Where it lands: floor", Name = "Splat size" },
            new Knob { Id = "wallamt",  Group = "Where it lands: walls and ceiling", Name = "Amount of splats" },
            new Knob { Id = "wallsize", Group = "Where it lands: walls and ceiling", Name = "Splat size" },
            new Knob { Id = "pool", Group = "Pool under the body", Name = "Pool size", Help = "The pool of a body whose last hit was this calibre." },
        };
        internal static readonly Dictionary<string, int> IndexOf = Knobs.Select((k, i) => (k.Id, i)).ToDictionary(x => x.Id, x => x.i);
        internal static int K(string id) => IndexOf[id];

        // spray source (Spray.NewBurst) -> its amount / size / speed knobs (-1 = none)
        internal static (int amt, int size, int spd) ForSource(string src)
        {
            switch (src)
            {
                case "Entry squirt": return (K("inamt"), K("insize"), K("inspd"));
                case "Exit spray": case "Exit burst": case "Open area plume": return (K("outamt"), K("outsize"), K("outspd"));
                case "All-round drops": case "Under the hit": return (K("rndamt"), K("rndsize"), -1);
                case "Head blowout": return (K("headamt"), K("headsize"), K("headspd"));
                default: return (-1, -1, -1);
            }
        }

        // 1.2.57: the spray sources the exit spread applies to
        internal static bool IsExit(string src) => src == "Exit spray" || src == "Exit burst" || src == "Open area plume";

        // ---------------- stored ----------------
        static readonly Dictionary<string, float[]> byCal = new Dictionary<string, float[]>();
        static string loadedFrom;
        static void Sync()
        {
            string v = Plugin.CalibreCfg != null ? Plugin.CalibreCfg.Value ?? "" : "";
            if (v == loadedFrom) return;
            loadedFrom = v;
            Parse(v, byCal);
        }
        static void Parse(string v, Dictionary<string, float[]> into)
        {
            into.Clear();
            try
            {
                foreach (var part in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int c = part.IndexOf(':'); if (c <= 0) continue;
                    var arr = Ones();
                    foreach (var kv in part.Substring(c + 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int e = kv.IndexOf('='); if (e <= 0) continue;
                        if (IndexOf.TryGetValue(kv.Substring(0, e), out int i) && float.TryParse(kv.Substring(e + 1), NumberStyles.Float, CultureInfo.InvariantCulture, out float f))
                            arr[i] = Mathf.Clamp(f, 0f, Knobs[i].Max);
                    }
                    if (!IsOnes(arr)) into[part.Substring(0, c)] = arr;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] calibre settings could not be read: " + e.Message); }
        }
        static string Serialize(Dictionary<string, float[]> from)
        {
            var parts = new List<string>();
            foreach (var kv in from.OrderBy(k => k.Key))
            {
                if (IsOnes(kv.Value)) continue;
                var vals = new List<string>();
                for (int i = 0; i < Knobs.Length; i++) if (Mathf.Abs(kv.Value[i] - 1f) > 1e-4f) vals.Add(Knobs[i].Id + "=" + kv.Value[i].ToString("0.###", CultureInfo.InvariantCulture));
                parts.Add(kv.Key + ":" + string.Join(",", vals));
            }
            return string.Join("|", parts);
        }
        static float[] Ones() { var a = new float[Knobs.Length]; for (int i = 0; i < a.Length; i++) a[i] = 1f; return a; }
        static bool IsOnes(float[] a) { foreach (var f in a) if (Mathf.Abs(f - 1f) > 1e-4f) return false; return true; }
        static void Write() { if (Plugin.CalibreCfg != null) Designer.SetCalibres(Serialize(byCal)); }

        // ---------------- read / change ----------------
        internal static float Get(string cal, int knob) { var a = Arr(cal); return a != null ? a[knob] : 1f; }
        internal static void Set(string cal, int knob, float v)
        {
            Sync();
            if (string.IsNullOrEmpty(cal)) return;
            if (!byCal.TryGetValue(cal, out var a)) { var was = Arr(cal); a = byCal[cal] = was != null ? (float[])was.Clone() : Ones(); CalOwn.Split(cal); }
            a[knob] = Mathf.Clamp(v, 0f, Knobs[knob].Max);
            if (IsOnes(a)) byCal.Remove(cal);
            Write();
        }
        internal static int ChangedCount(string cal) { Sync(); if (cal == null || !byCal.TryGetValue(cal, out var a)) return 0; int n = 0; foreach (var f in a) if (Mathf.Abs(f - 1f) > 1e-4f) n++; return n; }
        internal static IEnumerable<string> ChangedCalibres() { Sync(); return byCal.Keys.ToList(); }
        internal static void ResetCalibre(string cal) { Sync(); if (cal != null && byCal.Remove(cal)) Write(); CalOwn.ResetCalibre(cal); }
        internal static void ResetAll() { Sync(); CalOwn.ResetAll(); if (byCal.Count == 0) return; byCal.Clear(); Write(); }
        // 1.2.20: x-master knobs + own settings
        internal static int Total(string cal) => ChangedCount(cal) + CalOwn.Count(cal);
        internal static IEnumerable<string> AllCalibres() => ChangedCalibres().Union(CalOwn.Calibres()).ToList();
        internal static void Copy(string from, string to)
        {
            Sync();
            if (from == null || to == null || from == to) return;
            if (byCal.TryGetValue(from, out var a)) byCal[to] = (float[])a.Clone(); else byCal.Remove(to);
            Write();
            CalOwn.Copy(from, to);
        }

        // ---------------- the hit in progress ----------------
        internal static float[] Current;            // set by Blood.OnShot for the round that hit, cleared after the hit (Plugin.Hooks)
        internal static string CurrentCal;
        internal static float Now(int knob) => Current != null ? Current[knob] : 1f;
        internal static string CalOf(EFT.Ballistics.Shot s) { try { return KeyOf(s?.Ammo?.Template as AmmoTemplate); } catch { return null; } }
        // 1.2.49: slugs have their own place in the calibre list ("Caliber12g slug"); until they get own values they use the shell's
        const string SlugEnd = " slug";
        internal static string KeyOf(AmmoTemplate a)
        {
            var c = a?.Caliber; if (c == null) return null;
            return a.ProjectileCount <= 1 && (c == "Caliber12g" || c == "Caliber20g" || c == "Caliber23x75") ? c + SlugEnd : c;
        }
        internal static string ShellOf(string cal) => cal != null && cal.EndsWith(SlugEnd, StringComparison.Ordinal) ? cal.Substring(0, cal.Length - SlugEnd.Length) : null;
        internal static float X(string id) => Now(K(id));
        internal static void ForShot(EFT.Ballistics.Shot s) => Enter(CalOf(s));
        // 1.2.20: the work of one calibre starts: its multipliers and its own settings (CalOwn) are in use until Done
        internal static void Enter(string cal)
        {
            CurrentCal = cal; Current = Arr(cal);
            CalOwn.Use(cal);
        }
        internal static float[] Arr(string cal) { if (cal == null) return null; Sync(); if (byCal.TryGetValue(cal, out var a)) return a; var sh = ShellOf(cal); return sh != null && !CalOwn.HasOwn(cal) && byCal.TryGetValue(sh, out a) ? a : null; }
        internal static void Done() { Current = null; CurrentCal = null; CalOwn.Off(); }
        // Gore makes head blowouts a few frames after the hit: the last head hit's calibre is kept for them for 3 s
        static string lastHead; static float lastHeadAt = -99f;
        internal static void HeadHit() { lastHead = CurrentCal; lastHeadAt = Time.time; }
        internal static string ForBurst(string src) => CurrentCal ?? (src == "Head blowout" && Time.time - lastHeadAt < 3f ? lastHead : null);

        // ---------------- calibre presets (files) ----------------
        static string Dir => Path.Combine(BepInEx.Paths.ConfigPath, "Atsuko.BloodAndGore calibre presets");
        internal static string Status = "";
        internal static List<string> PresetNames()
        {
            try { if (!Directory.Exists(Dir)) return new List<string>(); return Directory.GetFiles(Dir, "*.txt").Select(Path.GetFileNameWithoutExtension).OrderBy(n => n).ToList(); }
            catch { return new List<string>(); }
        }
        internal static void SavePreset(string name)
        {
            name = Clean(name);
            if (name.Length == 0) { var have = PresetNames(); int i = 1; while (have.Contains("Calibres " + i)) i++; name = "Calibres " + i; }
            try { Sync(); Directory.CreateDirectory(Dir); File.WriteAllText(Path.Combine(Dir, name + ".txt"), Serialize(byCal) + "\n" + CalOwn.Text()); Status = $"calibre preset '{name}' saved"; }
            catch (Exception e) { Status = "could not save: " + e.Message; }
        }
        internal static void LoadPreset(string name)
        {
            try
            {
                // 1.2.20: line 1 = the x-master knobs, line 2 = the own settings (older files have line 1 only)
                var lines = File.ReadAllText(Path.Combine(Dir, Clean(name) + ".txt")).Replace("\r", "").Split('\n');
                var tmp = new Dictionary<string, float[]>(); Parse(lines[0].Trim(), tmp);
                Sync(); byCal.Clear(); foreach (var kv in tmp) byCal[kv.Key] = kv.Value;
                Write();
                CalOwn.Load(lines.Length > 1 ? lines[1].Trim() : "");
                Status = $"calibre preset '{name}' loaded ({AllCalibres().Count()} calibres with their own values)";
            }
            catch (Exception e) { Status = "could not load: " + e.Message; }
        }
        internal static void DeletePreset(string name)
        {
            try { File.Delete(Path.Combine(Dir, Clean(name) + ".txt")); Status = $"calibre preset '{name}' deleted"; } catch (Exception e) { Status = "could not delete: " + e.Message; }
        }
        static string Clean(string n)
        {
            n = (n ?? "").Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c.ToString(), "");
            return n;
        }
    }
}
