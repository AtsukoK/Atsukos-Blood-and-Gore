using System.Collections.Generic;
using EFT;
using EFT.Visual;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    // 1.2.10: the hit designer's picture shows your whole third-person body (head, body, gear) instead of the first-person view's
    // floating arms + legs. The game keeps the body there in first person but draws it as shadow only (PlayerBody.UpdatePlayerRenders);
    // only for the picture camera's render those renderers are switched to drawn and the first-person hands hidden, then put back.
    internal static class PictureBody
    {
        static bool hooked;
        static readonly List<Renderer> shown = new List<Renderer>(), hidden = new List<Renderer>();
        static readonly HashSet<Renderer> handSet = new HashSet<Renderer>(); static readonly List<Renderer> scanList = new List<Renderer>();
        static readonly List<Renderer> cacheShadow = new List<Renderer>(), cacheHands = new List<Renderer>();
        static float nextScan;
        static Player cachedFor;
        static int fails;

        internal static void Hook()
        {
            if (hooked) return;
            hooked = true;
            Camera.onPreCull += Pre;
            Camera.onPostRender += Post;
        }

        static void Scan(Player p)
        {
            cacheShadow.Clear(); cacheHands.Clear();
            cachedFor = p; nextScan = Time.unscaledTime + 1f;
            var hands = handSet; hands.Clear();   // 1.2.25: reused (no new set / array each second)
            var body = p.PlayerBody;
            if (body != null && body.BodySkins != null && body.BodySkins.TryGetValue(EBodyModelPart.Hands, out var hs) && hs != null)
                foreach (var r in hs.GetRenderers()) if (r != null) { hands.Add(r); cacheHands.Add(r); }
            p.GetComponentsInChildren(true, scanList);
            foreach (var r in scanList)
                if (r != null && !hands.Contains(r) && r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) cacheShadow.Add(r);
        }

        static void Pre(Camera c)
        {
            if (c == null || c != TestRoom.Cam || !Plugin.RangePictureBody.Value || !Range.Active) return;
            long am = AllocMeter.Now(); try { PreInner(c); } finally { AllocMeter.End(AllocMeter.PCams, am); }
        }
        static void PreInner(Camera c)
        {
            try
            {
                var gw = Comfort.Common.Singleton<GameWorld>.Instance;
                var p = gw != null ? gw.MainPlayer : null;
                if (p == null || p.PointOfView != EPointOfView.FirstPerson) return;
                if (p != cachedFor || Time.unscaledTime >= nextScan) Scan(p);
                foreach (var r in cacheShadow) if (r != null && r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) { r.shadowCastingMode = ShadowCastingMode.On; shown.Add(r); }
                foreach (var r in cacheHands) if (r != null && r.enabled) { r.enabled = false; hidden.Add(r); }
            }
            catch (System.Exception e) { if (fails++ < 3) Plugin.Log.LogWarning("[Blood & Gore] picture body: " + e.Message); Post(c); }
        }

        static void Post(Camera c)
        {
            if (shown.Count == 0 && hidden.Count == 0) return;
            foreach (var r in shown) if (r != null) r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            foreach (var r in hidden) if (r != null) r.enabled = true;
            shown.Clear(); hidden.Clear();
        }
    }
}
