using System;
using EFT;
using UnityEngine;
using BF = Atsuko.BloodFlow;

namespace Atsuko.Gore
{
    internal static class Blood
    {
        static void Warn(string what, Exception e) => Plugin.Log.LogWarning($"[Gore] blood {what}: {e.Message}");

        internal static void Wound(Player p, Transform bone, Vector3 at, Vector3 n, float radius, bool artery)
        {
            if (bone == null || p == null) return;
            try
            {
                var body = BF.Bodies.Get(p);
                if (body == null) return;
                var w = BF.Bodies.AddGoreWound(body, bone, at, n, radius);
                if (artery && w != null) BF.Artery.Open(body, w);
            }
            catch (Exception e) { Warn("wound", e); }
        }

        internal static void LimbOff(Player p, System.Collections.Generic.HashSet<Transform> bones, Transform cutBone, Vector3 C, Vector3 ax)
        { try { int n = BF.Bodies.LimbOff(p, bones, cutBone, C, ax); if (n > 0) Plugin.Detail($"[Gore] cut: {n} wound(s) / gush(es) went with the piece"); } catch (Exception e) { Warn("limb off", e); } }

        internal static void GibHit(Vector3 at, Vector3 n, Vector3 v, float size)
        { try { BF.Spray.GibHit(at, n, v, size); } catch (Exception e) { Warn("gib mark", e); } }

        internal static void Smear(Vector3 a, Vector3 b, Vector3 n, float w)
        { try { BF.Spray.Smear(a, b, n, w); } catch (Exception e) { Warn("smear", e); } }

        internal static void Fountain(Vector3 at, float power, Transform ignore)
        { try { BF.Spray.Fountain(at, power, ignore); } catch (Exception e) { Warn("fountain", e); } }

        internal static void ClearFlesh(Player p, Transform bone, Vector3 at, float r, Vector3 inward = default)
        { try { int n = BF.Bodies.ClearFlesh(p, bone, at, r, inward); if (n > 0) Plugin.Detail($"[Gore] opening: {n} painted wound(s) cleared from it"); } catch (Exception e) { Warn("clear flesh", e); } }
        internal static void CutEdge(Player p, Transform bone, Vector3 at, Vector3 outN, float r, float runs = 1f)
        {
            if (!Plugin.CutEdgePaint.Value) return;
            if (SkinPaint.On && BodyCopy.HolesOn) return;
            try { BF.CutEdge.Set(p, bone, at, outN, r, runs * Plugin.CutRunLength.Value); } catch (Exception e) { Warn("cut edge", e); }
        }

        internal static void HeadBlood(Vector3 at, Vector3 dir, float power, Transform ignore)
        { try { BF.Spray.HeadBlood(at, dir, power, ignore); } catch (Exception e) { Warn("head blood", e); } }

        internal static void FeetRose(Vector3 at, Vector3 dir, float power, Transform ignore)
        { try { BF.Spray.FeetRose(at, dir, power, ignore); } catch (Exception e) { Warn("feet splats", e); } }

        internal static void Burst(Vector3 origin, Vector3 dir, float energy, float cal, Transform ignore = null, bool head = false)
        { try { BF.Spray.Burst(origin, dir, energy, cal, ignore, head); } catch (Exception e) { Warn("burst", e); } }

        internal static void Mist(Vector3 p, Vector3 dir, float deg, int n, float speed)
        { try { BF.Airborne.Mist(p, dir, deg, n, speed); } catch (Exception e) { Warn("mist", e); } }

        internal static void Bowl(Transform bone, Vector3 centre, Vector3 axis, float headR, float holeR)
        { try { BF.Gush.Bowl(bone, centre, axis, headR, holeR); } catch (Exception e) { Warn("bowl", e); } }

        internal static void NeckSoak(Player p, Transform neck, Vector3 top, Vector3 up, float power)
        { try { var b = p != null ? BF.Bodies.Get(p) : null; if (b != null) BF.NeckSoak.Begin(b, neck, top, up, power); } catch (Exception e) { Warn("neck soak", e); } }

        internal static void Gush(Transform bone, Vector3 at, Vector3 dir, float power)
        { try { BF.Gush.Begin(bone, at, dir, power); } catch (Exception e) { Warn("gush", e); } }

        internal static void Squib(Vector3 at, Vector3 dir, float punch, bool exit)
        { try { BF.Squib.Burst(at, dir, punch, exit); } catch (Exception e) { Warn("wound burst", e); } }

        internal static void Spurt(Transform bone, Vector3 at, Vector3 dir, float power, float time)
        { try { BF.Gush.Spurt(bone, at, dir, power, time); } catch (Exception e) { Warn("spurt", e); } }
    }
}
