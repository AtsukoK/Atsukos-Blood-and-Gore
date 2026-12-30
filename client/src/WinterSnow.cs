using System;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class WinterSnow
    {
        static bool tried, ok;
        static FieldInfo pluginField, snowField;
        static MethodInfo groundSnow;
        delegate bool GroundSnow(UnityEngine.Vector3 position, out float ground, out float depth);
        static object boundArea;
        static GroundSnow bound;
        internal static int Lifted;

        static bool Ready()
        {
            if (tried) return ok;
            tried = true;
            try
            {
                if (!Atsuko.BloodFlow.Spt5.TryPlugin("com.harmonyzt.winteroutbreak", out var info) || info?.Instance == null) return false;
                var t = info?.Instance.GetType();
                pluginField = t.GetField("_plugin", BindingFlags.Static | BindingFlags.NonPublic);
                snowField = t.GetField("_voxelSnow", BindingFlags.Instance | BindingFlags.NonPublic);
                groundSnow = snowField?.FieldType.GetMethod("TryGetGroundSnow", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new[] { typeof(UnityEngine.Vector3), typeof(float).MakeByRefType(), typeof(float).MakeByRefType() }, null);
                ok = pluginField != null && snowField != null && groundSnow != null;
                Plugin.Log.LogInfo(ok ? "Winter Outbreak found: floor blood is lifted onto its snow"
                                      : "Winter Outbreak found, but its snow height lookup is not: floor blood stays on the ground under the snow");
            }
            catch (Exception e) { ok = false; Plugin.Log.LogWarning("Winter Outbreak snow link failed: " + e.Message); }
            return ok;
        }

        internal static void Lift(ref Vector3 pos, Vector3 up)
        {
            if (up.y < 0.55f || !Ready()) return;
            try
            {
                var plugin = pluginField.GetValue(null);
                var snow = plugin != null ? snowField.GetValue(plugin) : null;
                if (snow == null) return;
                if (!Spt5.Same(snow, boundArea)) { boundArea = snow; bound = (GroundSnow)Delegate.CreateDelegate(typeof(GroundSnow), snow, groundSnow); }
                if (!bound(pos, out float ground, out float depth) || depth < 0.01f) return;
                float top = ground + depth;
                if (pos.y < ground - 0.15f || pos.y > top + 0.05f) return;
                if (pos.y < top) { pos.y = top; Lifted++; }
            }
            catch (Exception e) { ok = false; Plugin.Log.LogWarning("Winter Outbreak snow lift stopped: " + e.Message); }
        }
    }
}
