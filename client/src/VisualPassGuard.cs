using System;
using System.Collections.Generic;
using EFT;

namespace Atsuko.BloodFlow
{
    internal static class VisualPassGuard
    {
        static readonly HashSet<IntPtr> told = new HashSet<IntPtr>();
        internal static int Swallowed;
        internal static Exception Fin(Player __instance, Exception __exception)
        {
            if (__exception == null) return null;
            Swallowed++;
            try
            {
                if (__instance != null && told.Count < 12 && told.Add(__instance.Pointer))
                {
                    var sb = new System.Text.StringBuilder();
                    sb.Append($"[Blood & Gore] game error in Player.VisualPass (now quiet): '{__instance.Profile?.Nickname}' type {__instance.GetIl2CppType().Name}, yours {__instance.IsYourPlayer}, AI {__instance.IsAI}, alive {__instance.HealthController?.IsAlive}, active {__instance.gameObject.activeInHierarchy}, enabled animators {__instance.EnabledAnimators}; animators:");
                    var arr = __instance._animators;
                    if (arr == null) sb.Append(" none");
                    else for (int i = 0; i < arr.Length; i++)
                        {
                            var a = arr[i];
                            if (a == null) { sb.Append($" [{i}] null"); continue; }
                            var w = a.TryCast<AnimationSystem.UnityAnimatorWrapper>();
                            sb.Append(w == null ? $" [{i}] not a unity animator" : $" [{i}] '{w._animatorName}' unity animator {(w._animator == null ? "MISSING" : "ok")}");
                        }
                    sb.Append("; " + __exception.Message.Split('\n')[0]);
                    Plugin.Log.LogWarning(sb.ToString());
                }
            }
            catch { }
            return null;
        }
    }
}
