using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT.InventoryLogic;
using EFT;

namespace Atsuko.BloodFlow
{
    internal static class Guns
    {
        static readonly Dictionary<string, List<string>> by = new Dictionary<string, List<string>>(); static readonly Dictionary<string, string> names = new Dictionary<string, string>(); static readonly List<string> none = new List<string>();
        internal static bool Vr { get { try { return UnityEngine.XR.XRSettings.isDeviceActive; } catch { return false; } } }
        internal static string Short(string id, string or)
        {
            if (names.TryGetValue(id, out var n)) return n;
            try { string k = id + " ShortName"; n = k.Localized(); if (string.IsNullOrEmpty(n) || n == k) n = or; } catch { n = or; }
            return names[id] = n ?? "?";
        }
        internal static List<string> Of(string cal)
        {
            if (by.Count == 0 && Singleton<ItemFactory>.Instantiated)
            {
                try
                {
                    foreach (var kv in Singleton<ItemFactory>.Instance.ItemTemplates)
                    {
                        if (!(kv.Value is WeaponTemplate w) || string.IsNullOrEmpty(w.ammoCaliber)) continue;
                        if (!by.TryGetValue(w.ammoCaliber, out var l)) by[w.ammoCaliber] = l = new List<string>(); string n = Short(w._id.ToString(), w.ShortName ?? w.Name); if (!l.Contains(n)) l.Add(n);
                    }
                    foreach (var l in by.Values) l.Sort(StringComparer.OrdinalIgnoreCase);
                    Plugin.Log.LogInfo($"[Blood & Gore] test range: guns for {by.Count} calibers, {by.Values.Sum(x => x.Count)} guns");
                }
                catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] gun list: " + e.Message); }
                if (by.Count == 0) by[""] = none;
            }
            return cal != null && by.TryGetValue(cal, out var r) ? r : none;
        }
    }
}
