using System;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.3.0.21 (user, report from Winter Outbreak players: our blood does not show on their snow): Winter Outbreak
    // (com.harmonyzt.winteroutbreak) draws its snow as its own meshes up to 30 cm (16 by default) above the real ground, without
    // colliders. Our raycasts hit the ground under it, and a floor decal's box (half depth 3-20 cm) centred there ends inside the
    // snow: nothing seen lies in the box, so nothing is drawn. Their own SnowBlood.cs moves the game's blood the same way.
    // Here: a floor-facing world decal whose centre sits on snow-covered ground is moved up to the snow's top.
    // Soft link, reflection only: no reference to their DLL; without the mod (or after any error) this does nothing.
    internal static class WinterSnow
    {
        static bool tried, ok;
        static FieldInfo pluginField, snowField;
        static MethodInfo groundSnow;
        // their public VoxelSnowArea.TryGetGroundSnow, bound to the raid's snow area (a new one each raid): no allocation per decal
        delegate bool GroundSnow(Vector3 position, out float ground, out float depth);
        static object boundArea;
        static GroundSnow bound;
        internal static int Lifted;

        static bool Ready()
        {
            if (tried) return ok;
            tried = true;
            try
            {
                if (!Chainloader.PluginInfos.TryGetValue("com.harmonyzt.winteroutbreak", out var info) || info.Instance == null) return false;
                var t = info.Instance.GetType();
                pluginField = t.GetField("_plugin", BindingFlags.Static | BindingFlags.NonPublic);
                snowField = t.GetField("_voxelSnow", BindingFlags.Instance | BindingFlags.NonPublic);
                groundSnow = snowField?.FieldType.GetMethod("TryGetGroundSnow", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(Vector3), typeof(float).MakeByRefType(), typeof(float).MakeByRefType() }, null);
                ok = pluginField != null && snowField != null && groundSnow != null;
                Plugin.Log.LogInfo(ok ? "Winter Outbreak found: floor blood is lifted onto its snow"
                                      : "Winter Outbreak found, but its snow height lookup is not: floor blood stays on the ground under the snow");
            }
            catch (Exception e) { ok = false; Plugin.Log.LogWarning("Winter Outbreak snow link failed: " + e.Message); }
            return ok;
        }

        // pos: a world decal's centre, up: its surface normal. Moves pos to the snow top when it lies on snow-covered ground.
        // Safe to call again on a lifted point (it stays at the top).
        internal static void Lift(ref Vector3 pos, Vector3 up)
        {
            if (up.y < 0.55f || !Ready()) return;
            try
            {
                var plugin = pluginField.GetValue(null);
                var snow = plugin != null ? snowField.GetValue(plugin) : null;
                if (snow == null) return;
                if (!ReferenceEquals(snow, boundArea)) { boundArea = snow; bound = (GroundSnow)Delegate.CreateDelegate(typeof(GroundSnow), snow, groundSnow); }
                if (!bound(pos, out float ground, out float depth) || depth < 0.01f) return;
                float top = ground + depth;
                if (pos.y < ground - 0.15f || pos.y > top + 0.05f) return;   // a roof, a table, a ledge above the snow: leave it
                if (pos.y < top) { pos.y = top; Lifted++; }
            }
            catch (Exception e) { ok = false; Plugin.Log.LogWarning("Winter Outbreak snow lift stopped: " + e.Message); }
        }
    }
}
