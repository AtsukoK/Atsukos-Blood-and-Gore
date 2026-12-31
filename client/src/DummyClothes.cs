using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.Customization;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static partial class Dummy
    {
        static Profile altProfile;
        static readonly MongoID[] topOf = new MongoID[2], legsOf = new MongoID[2];
        static List<CustomizationClothing> tops, legs;
        static Dictionary<MongoID, CustomizationSuite> suites;
        static bool fetchingScav;
        static string clothesNote = "";
        static bool Different => Plugin.RangeOwnClothes != null && Plugin.RangeOwnClothes.Value && Count > 1;

        static Profile BaseOf(int i) => i == 1 && Different && altProfile != null ? altProfile : baseProfile;
        static void ClothesReset() { altProfile = null; for (int i = 0; i < 2; i++) { topOf[i] = null; legsOf[i] = null; } clothesNote = ""; }

        static void Lists()
        {
            if (tops != null || !Singleton<CustomizationSolver>.Instantiated) return;
            var cs = Singleton<CustomizationSolver>.Instance;
            suites = new Dictionary<MongoID, CustomizationSuite>(Atsuko.BloodFlow.Spt5.MongoEq.I);
            foreach (var su in cs._customizationSuiteTemplates.Values) try { if (su != null && !suites.ContainsKey(su.MainBodyPartItem)) suites[su.MainBodyPartItem] = su; } catch { }
            List<CustomizationClothing> Of(EBodyModelPart part) => cs.ClothingTemplates
                .Where(c => c != null && c.BodyPart == part && c.Prefab != null && !string.IsNullOrEmpty(c.Prefab.path) && !Zombie(c))
                .OrderBy(Group).ThenBy(NameOf, StringComparer.OrdinalIgnoreCase).ToList();
            tops = Of(EBodyModelPart.Body); legs = Of(EBodyModelPart.Feet);
            Plugin.Log.LogInfo($"[Blood & Gore] test range clothes: {tops.Count} tops, {legs.Count} trousers");
        }

        static bool Zombie(CustomizationClothing c)
        {
            bool Z(string x) => !string.IsNullOrEmpty(x) && (x.IndexOf("zombie", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("infected", StringComparison.OrdinalIgnoreCase) >= 0);
            try { return Z(c.Name) || Z(c.Prefab.path); } catch { return false; }
        }

        static int Group(CustomizationClothing c)
        {
            var s = c.Side;
            if (s == null || s.Length == 0) return 2;
            return s.Contains(EPlayerSide.Savage) ? 0 : 1;
        }
        static string NameOf(CustomizationClothing c)
        {
            string n = null;
            try { if (suites != null && suites.TryGetValue(c.Id, out var su)) { n = su.NameLocalizationKey.Localized(); if (n == su.NameLocalizationKey) n = null; } } catch { }
            if (string.IsNullOrEmpty(n)) n = c.Name;
            if (string.IsNullOrEmpty(n)) { n = c.Prefab.path; n = n.Substring(n.LastIndexOf('/') + 1).Replace(".bundle", ""); }
            return n;
        }
        static string Label(CustomizationClothing c) => (Group(c) == 0 ? "scav / boss: " : Group(c) == 1 ? "PMC: " : "other: ") + NameOf(c);

        static void Dress(int i, Profile prof)
        {
            try
            {
                var want = KillBatch.Top ?? Environment.GetEnvironmentVariable("BG_SKINTEST_TOP");
                if (!string.IsNullOrEmpty(want) && topOf[i] is null) { Lists(); var c = tops?.FirstOrDefault(x => x.Prefab.path.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 || (x.Name ?? "").IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0); Plugin.Log.LogInfo("[SkinTest] top asked for: " + want + " -> " + (c != null ? c.Prefab.path : "none")); if (c != null) topOf[i] = c.Id; }
                if (topOf[i] is not null)
                {
                    var id = topOf[i];
                    if (suites != null && suites.TryGetValue(id, out var su) && su.Is<UpperBodySuit>()) su.SetClothingsToProfile(prof.Customization);
                    prof.Customization[EBodyModelPart.Body] = id;
                }
                if (legsOf[i] is not null) prof.Customization[EBodyModelPart.Feet] = legsOf[i];
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range clothes: " + e.Message); }
        }

        static CustomizationClothing Worn(bool top)
        {
            Lists();
            var list = top ? tops : legs;
            if (list == null) return null;
            int t = Different ? Target : 0;
            var pick = top ? topOf[t] : legsOf[t];
            if (pick is null)
            {
                var bp = BaseOf(t);
                if (bp == null || !bp.Customization.TryGetValue(top ? EBodyModelPart.Body : EBodyModelPart.Feet, out var own)) return null;
                pick = own;
            }
            var id = pick;
            return list.FirstOrDefault(c => c.Id == id);
        }

        internal static string ClothesSay(bool top)
        {
            var c = Worn(top); if (c == null) return Can ? "the scav's own" : "no dummy"; return NameOf(c);
        }
        internal static void StepClothes(bool top, int by)
        {
            Lists();
            var list = top ? tops : legs;
            if (!Can || list == null || list.Count == 0) return;
            if (spawningA[0] || spawningA[1]) return;
            var cur = Worn(top);
            int ix = cur != null ? list.IndexOf(cur) : 0;
            ix = ((ix + by) % list.Count + list.Count) % list.Count;
            var arr = top ? topOf : legsOf;
            if (Different) { arr[Target] = list[ix].Id; RemoveAt(Target); }
            else { arr[0] = arr[1] = list[ix].Id; RemoveAt(0); RemoveAt(1); }
            EnsureAll();
            Plugin.Log.LogInfo($"[Blood & Gore] test range clothes: {(top ? "top" : "trousers")} {ix + 1}/{list.Count} {Label(list[ix])} ({list[ix].Id})");
        }

        internal static async void RandomScav()
        {
            if (!Can || fetchingScav || spawningA[0] || spawningA[1]) return;
            fetchingScav = true; clothesNote = "getting another scav from the server...";
            Range.Say("Getting another scav...", 2f);
            try
            {
                var a = await FromServer();
                var b = Different ? await FromServer() : null;
                if (!Range.Active) return;
                if (a == null) { clothesNote = "the server sent no scav (log)"; Range.Say("The server sent no scav", 2f); return; }
                ClothesReset();
                baseProfile = a; baseIsMine = false; altProfile = b;
                Range.NewDummy();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test range random scav: " + e.Message); clothesNote = "no other scav (log)"; }
            finally { fetchingScav = false; }
        }

        internal static void ClothesRows(GUIStyle small)
        {
            if (!Can) return;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Clothes:", GUILayout.Width(132));
            if (GUILayout.Button("New random scav", GUILayout.Height(22))) RandomScav();
            if (Count > 1)
            {
                bool d = GUILayout.Toggle(Plugin.RangeOwnClothes.Value, "each dummy its own");
                if (d != Plugin.RangeOwnClothes.Value) Plugin.RangeOwnClothes.Value = d;
            }
            GUILayout.EndHorizontal();
            if (clothesNote.Length > 0) GUILayout.Label(clothesNote, small);
            Row(true, small); Row(false, small);
        }
        static void Row(bool top, GUIStyle small)
        {
            var c = Worn(top); var list = top ? tops : legs;
            GUILayout.BeginHorizontal();
            GUILayout.Label((top ? "  Top" : "  Trousers") + (Different ? Target == 0 ? " (left)" : " (right)" : ""), GUILayout.Width(132));
            if (GUILayout.Button("<", GUILayout.Width(30), GUILayout.Height(22))) StepClothes(top, -1);
            if (GUILayout.Button(">", GUILayout.Width(30), GUILayout.Height(22))) StepClothes(top, 1);
            GUILayout.Label(c != null ? $"{list.IndexOf(c) + 1}/{list.Count}  {Label(c)}" : list == null ? "(no list yet)" : "(the scav's own)", small);
            GUILayout.EndHorizontal();
        }
    }
}
