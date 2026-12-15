using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;

namespace Atsuko.BloodFlow
{
    // 1.2.20 (user: "the current per caliber settings is too simple ... let the full adjustability remain available for the per calibre
    // setting"): a calibre can have its own value for any blood / gore setting, not only the x-master knobs (CalMods). Settings it has
    // no own value for follow the master.
    //  - stored in one setting (saved with the main presets): calibre -> setting key -> value (BepInEx text form), escaped
    //  - used: while the work of one calibre's hit runs (CalMods.Enter ... Done: the hit itself, its queued bursts, drops in flight and
    //    landing, the body's bleeding, the delayed gore), its own values are written straight into the settings' value fields (no
    //    SettingChanged, no save) and the master values put back right after. Plugin.Update / OnGUI put them back too, so the F12 menu,
    //    the designer and saving only ever see the master values.
    internal static class CalOwn
    {
        static readonly Dictionary<string, Dictionary<string, string>> byCal = new Dictionary<string, Dictionary<string, string>>();
        static readonly Dictionary<string, List<(ConfigEntryBase e, object v)>> live = new Dictionary<string, List<(ConfigEntryBase, object)>>();
        static Dictionary<string, ConfigEntryBase> entries;
        static string loadedFrom;

        static Dictionary<string, ConfigEntryBase> Entries()
        {
            if (entries != null || Plugin.Cfg == null) return entries ?? new Dictionary<string, ConfigEntryBase>();
            entries = new Dictionary<string, ConfigEntryBase>();
            foreach (var kv in Plugin.Cfg) if (kv.Value != null && !entries.ContainsKey(kv.Key.Key)) entries[kv.Key.Key] = kv.Value;
            return entries;
        }

        static void Sync()
        {
            string v = Plugin.CalibreOwnCfg != null ? Plugin.CalibreOwnCfg.Value ?? "" : "";
            if (v == loadedFrom) return;
            Off();
            loadedFrom = v;
            Parse(v, byCal);
            Rebuild();
        }
        internal static void Parse(string v, Dictionary<string, Dictionary<string, string>> into)
        {
            into.Clear();
            try
            {
                foreach (var part in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int c = part.IndexOf(':'); if (c <= 0) continue;
                    var d = new Dictionary<string, string>();
                    foreach (var kv in part.Substring(c + 1).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        int e = kv.IndexOf('='); if (e <= 0) continue;
                        d[Uri.UnescapeDataString(kv.Substring(0, e))] = Uri.UnescapeDataString(kv.Substring(e + 1));
                    }
                    if (d.Count > 0) into[Uri.UnescapeDataString(part.Substring(0, c))] = d;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] calibre own settings could not be read: " + e.Message); }
        }
        internal static string Serialize(Dictionary<string, Dictionary<string, string>> from)
        {
            var parts = new List<string>();
            foreach (var kv in from.OrderBy(k => k.Key))
            {
                if (kv.Value.Count == 0) continue;
                parts.Add(Uri.EscapeDataString(kv.Key) + ":" + string.Join(",", kv.Value.OrderBy(x => x.Key).Select(x => Uri.EscapeDataString(x.Key) + "=" + Uri.EscapeDataString(x.Value))));
            }
            return string.Join("|", parts);
        }
        static void Rebuild()
        {
            live.Clear();
            var all = Entries();
            foreach (var kv in byCal)
            {
                var list = new List<(ConfigEntryBase, object)>();
                foreach (var s in kv.Value)
                {
                    if (!all.TryGetValue(s.Key, out var e)) continue;   // a setting no longer there: kept in the text, not used
                    try { list.Add((e, TomlTypeConverter.ConvertToValue(s.Value, e.SettingType))); } catch { }
                }
                if (list.Count > 0) live[kv.Key] = list;
            }
        }
        static void Write() { Off(); loadedFrom = Serialize(byCal); Rebuild(); Designer.SetCalOwn(loadedFrom); }

        // ---------------- read / change (the designer) ----------------
        internal static bool Has(string cal, ConfigEntryBase e) { Sync(); return cal != null && e != null && byCal.TryGetValue(cal, out var d) && d.ContainsKey(e.Definition.Key); }
        // the calibre's own value, or the master value
        internal static object Value(string cal, ConfigEntryBase e)
        {
            Sync();
            if (cal != null && (live.TryGetValue(cal, out var list) || Shell(cal) is string sh && live.TryGetValue(sh, out list))) foreach (var x in list) if (x.e == e) return x.v;
            return e.BoxedValue;
        }
        internal static void Set(string cal, ConfigEntryBase e, object v)
        {
            Sync();
            if (string.IsNullOrEmpty(cal) || e == null || v == null) return;
            string s;
            try { s = TomlTypeConverter.ConvertToString(v, e.SettingType); } catch { return; }
            if (!byCal.TryGetValue(cal, out var d)) d = byCal[cal] = Shell(cal) is string sh && byCal.TryGetValue(sh, out var sd) ? new Dictionary<string, string>(sd) : new Dictionary<string, string>();
            if (d.TryGetValue(e.Definition.Key, out var old) && old == s) return;
            d[e.Definition.Key] = s;
            Write();
        }
        internal static void Clear(string cal, ConfigEntryBase e)
        {
            Sync();
            if (cal == null || e == null || !byCal.TryGetValue(cal, out var d) || !d.Remove(e.Definition.Key)) return;
            if (d.Count == 0) byCal.Remove(cal);
            Write();
        }
        // 1.2.49: a slug without values of its own uses its shell's (its first own value starts from a copy of them)
        static string Shell(string cal) => !HasOwn(cal) ? CalMods.ShellOf(cal) : null;
        internal static bool HasOwn(string cal) => cal != null && byCal.ContainsKey(cal);
        internal static void Split(string cal) { Sync(); var sh = Shell(cal); if (sh != null && byCal.TryGetValue(sh, out var d)) { byCal[cal] = new Dictionary<string, string>(d); Write(); } }
        internal static int Count(string cal) { Sync(); return cal != null && byCal.TryGetValue(cal, out var d) ? d.Count : 0; }
        internal static IEnumerable<string> Calibres() { Sync(); return byCal.Keys.ToList(); }
        internal static IEnumerable<string> Keys(string cal) { Sync(); return cal != null && byCal.TryGetValue(cal, out var d) ? d.Keys.ToList() : new List<string>(); }
        internal static void ResetCalibre(string cal) { Sync(); if (cal != null && byCal.Remove(cal)) Write(); }
        internal static void ResetAll() { Sync(); if (byCal.Count == 0) return; byCal.Clear(); Write(); }
        internal static void Copy(string from, string to)
        {
            Sync();
            if (from == null || to == null || from == to) return;
            if (byCal.TryGetValue(from, out var d)) byCal[to] = new Dictionary<string, string>(d); else byCal.Remove(to);
            Write();
        }
        internal static string Text() { Sync(); return Serialize(byCal); }
        internal static void Load(string text)
        {
            var tmp = new Dictionary<string, Dictionary<string, string>>(); Parse(text ?? "", tmp);
            Sync(); byCal.Clear(); foreach (var kv in tmp) byCal[kv.Key] = kv.Value;
            Write();
        }

        // ---------------- in use while a calibre's work runs ----------------
        static string applied;
        static readonly List<(ConfigEntryBase e, object master)> saved = new List<(ConfigEntryBase, object)>();
        static readonly Dictionary<Type, FieldInfo> fields = new Dictionary<Type, FieldInfo>();
        static bool broken;
        internal static bool Any { get { Sync(); return live.Count > 0; } }

        static void Poke(ConfigEntryBase e, object v)
        {
            var t = e.GetType();
            if (!fields.TryGetValue(t, out var f)) fields[t] = f = t.GetField("_typedValue", BindingFlags.Instance | BindingFlags.NonPublic);
            if (f == null) throw new MissingFieldException(t.Name, "_typedValue");
            f.SetValue(e, v);
        }
        internal static void Use(string cal)
        {
            if (cal == applied || broken) return;
            Off();
            if (cal == null) return;
            Sync();
            if (!live.TryGetValue(cal, out var list) && !(Shell(cal) is string sh && live.TryGetValue(sh, out list))) return;
            try
            {
                foreach (var x in list) { saved.Add((x.e, x.e.BoxedValue)); Poke(x.e, x.v); }
                applied = cal;
            }
            catch (Exception ex)
            {
                applied = cal; Off(); broken = true;
                Plugin.Log.LogError("[Blood & Gore] calibre own settings cannot be used (master settings for every calibre): " + ex.Message);
            }
        }
        internal static void Off()
        {
            if (saved.Count == 0) { applied = null; return; }
            for (int i = saved.Count - 1; i >= 0; i--) try { Poke(saved[i].e, saved[i].master); } catch { }
            saved.Clear();
            applied = null;
        }
    }
}
