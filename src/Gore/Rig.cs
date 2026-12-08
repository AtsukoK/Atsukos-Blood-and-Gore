using System.Collections.Generic;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // Which way the face / chest of a bone points and which way is up, in the bone's own axes: the same for every character (one
    // rig), so learned once from living bots standing up (body forward = the face, world up = up).
    internal static class Rig
    {
        static readonly string[] names = { "Head", "Spine2" };
        static readonly Dictionary<string, Vector3> fwd = new Dictionary<string, Vector3>(), up = new Dictionary<string, Vector3>();
        static int samples;
        static float next;
        internal static bool Known => samples >= 3;

        // a bone above (or at) t whose name ends with 'part' ("Base HumanSpine2")
        internal static Transform Up(Transform t, string part)
        {
            for (var x = t; x != null; x = x.parent) if (x.name.EndsWith(part)) return x;
            return null;
        }

        // a bone at or below t
        internal static Transform Down(Transform t, string part)
        {
            if (t == null) return null;
            foreach (var x in t.GetComponentsInChildren<Transform>(true)) if (x.name == "Base Human" + part) return x;
            return null;
        }

        internal static void Learn()
        {
            if (Known || Time.time < next) return;
            next = Time.time + 2f;
            var gw = Singleton<GameWorld>.Instance;
            if (gw == null || gw.AllAlivePlayersList == null) return;
            foreach (var p in gw.AllAlivePlayersList)
            {
                if (p == null || p.IsYourPlayer || !p.HealthController.IsAlive) continue;
                var head = p.PlayerBones?.Head?.Original;
                if (head == null || p.MovementContext == null || p.MovementContext.IsInPronePose || Mathf.Abs(p.LookDirection.y) > 0.25f) continue;
                Vector3 f = p.Transform.forward;
                foreach (var n in names)
                {
                    var b = n == "Head" ? head : Up(head, n);
                    if (b == null) continue;
                    fwd[n] = (fwd.TryGetValue(n, out var a) ? a : Vector3.zero) + b.InverseTransformDirection(f);
                    up[n] = (up.TryGetValue(n, out var u) ? u : Vector3.zero) + b.InverseTransformDirection(Vector3.up);
                }
                if (++samples >= 3)
                {
                    foreach (var n in names)
                        if (fwd.ContainsKey(n)) { fwd[n] = fwd[n].normalized; up[n] = Vector3.ProjectOnPlane(up[n], fwd[n]).normalized; Plugin.Log.LogInfo($"[Gore] {n} bone axes learned: face {fwd[n]:F2}, up {up[n]:F2}"); }
                    return;
                }
            }
        }

        // world forward / up of a bone of the given kind; false if not learned (then a guess is given)
        internal static bool Axes(Transform bone, string kind, out Vector3 f, out Vector3 u)
        {
            if (Known && fwd.TryGetValue(kind, out var lf)) { f = bone.TransformDirection(lf); u = bone.TransformDirection(up[kind]); return true; }
            var parent = bone.parent;
            u = parent != null ? (bone.position - parent.position).normalized : Vector3.up;
            f = Vector3.ProjectOnPlane(bone.forward, u).normalized;
            return false;
        }
    }
}
