using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.48 (user: guts stringy or bobbly, cheap): the organs in an opened body and the loose guts / meat / brain pieces wobble when the
    // body is hit, stops, is thrown or lands. A "kick" (way, size, time) is written once into the piece's property block; the shader
    // (GoreWobble.cginc) swings and fades it by itself. Per frame: one clock value, and only while something wobbles.
    internal static class Wobble
    {
        static readonly int idA = Shader.PropertyToID("_WobA"), idB = Shader.PropertyToID("_WobB"), idP = Shader.PropertyToID("_WobP"), idO = Shader.PropertyToID("_WobO"), idT = Shader.PropertyToID("_GoreTime");
        const float Near = 20f, Gap = 0.25f;   // further than this no new kicks; least time between kicks of one body / piece
        const int BodiesATick = 4;             // most bodies kicked by their own movement per check (10 checks a second)

        sealed class Track { public GoreBody B; public Transform Bone; public Vector3 P, V; public float Next; public bool Has; }
        static readonly List<Track> tracks = new List<Track>();
        static MaterialPropertyBlock mpb;
        static float clockUntil, nextLook, lookAt;
        internal static int BodyKicks, PieceKicks;

        internal static bool On => Plugin.WobbleAmt != null && Plugin.WobbleAmt.Value > 0.001f;
        internal static float Lasts => 6f / Fade;   // 1.2.91.34: how long a kick still moves (the shader stops it at 6 / fade)
        static float Fade => 3f / Mathf.Max(0.1f, Plugin.WobbleTime.Value);

        // the insides of a body were built (Torso.Build)
        internal static void Watch(GoreBody b, Transform bone)
        {
            if (b == null || bone == null) return;
            foreach (var t in tracks) if (t.B == b) return;
            tracks.Add(new Track { B = b, Bone = bone });
        }

        static bool Close(Vector3 p)
        {
            var e = Atsuko.BloodFlow.Blood.Eye();
            return e != null && (e.position - p).sqrMagnitude < Near * Near;
        }

        // a hit on an opened body
        internal static void Hit(GoreBody b, Vector3 dir, float power, bool fresh = false)
        {
            if (!On || b == null || b.Torso == null) return;
            foreach (var t in tracks) if (t.B == b) { KickBody(t, dir.normalized * Mathf.Clamp(0.005f + 0.006f * power, 0.006f, 0.018f), fresh); return; }
        }

        static bool KickBody(Track t, Vector3 way, bool fresh)
        {
            float now = Time.time;
            if (now < t.Next || t.Bone == null || t.B.Torso == null || !Close(t.Bone.position)) return false;
            // 1.2.91.34: merged insides: only when they are seen, and the real pieces back first (they wobble)
            if (InsideMerge.Merged(t.B, out bool seen)) { if (!fresh && !seen) return false; InsideMerge.Touch(t.B); fresh = true; }
            bool any = false;
            foreach (var tr in t.B.Torso.Organs)
            {
                if (tr == null) continue;
                var r = tr.GetComponent<Renderer>();
                if (r == null || (!fresh && !r.isVisible)) continue;   // behind a wall / not looked at: nothing to do
                Put(r, way, 0.16f, 3.6f, t.Bone.position); any = true;
            }
            if (any) { t.Next = now + Gap; BodyKicks++; }
            return any;
        }

        // a loose soft piece thrown or landing: v = how its speed changed (m/s)
        internal static void Piece(Renderer r, Vector3 v, float size)
        {
            if (!On || r == null || !Close(r.transform.position)) return;
            float a = Mathf.Min(size * 0.16f, 0.014f) * Mathf.Clamp01(v.magnitude / 3f);
            if (a < 0.0008f) return;
            Put(r, v.normalized * a, Mathf.Max(size * 1.2f, 0.03f), 5f, r.transform.position); PieceKicks++;
        }

        static void Put(Renderer r, Vector3 way, float wave, float hz, Vector3 middle)
        {
            float now = Time.time;
            way = Vector3.ClampMagnitude(way * Plugin.WobbleAmt.Value, 0.035f);
            if (mpb == null) mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);   // keeps the wound cuts that are on it
            if (mpb.GetVector(idP).w < 0.5f) mpb.SetVector(idO, r.transform.InverseTransformDirection(r.transform.position - middle));   // once: its place in the set, so touching pieces swing as one
            mpb.SetVector(idB, mpb.GetVector(idP).w > 0.5f ? mpb.GetVector(idA) : new Vector4(0f, 0f, 0f, -1000f));   // the one before goes on fading
            mpb.SetVector(idA, new Vector4(way.x, way.y, way.z, now));
            mpb.SetVector(idP, new Vector4(Fade, 2f * Mathf.PI * hz * Plugin.WobbleSpeed.Value, 2f * Mathf.PI / wave, 1f));
            r.SetPropertyBlock(mpb);
            Shader.SetGlobalFloat(idT, now);
            clockUntil = Mathf.Max(clockUntil, now + 6.5f / Fade);
        }

        internal static void Tick()
        {
            float now = Time.time;
            if (now < clockUntil) Shader.SetGlobalFloat(idT, now);
            if (tracks.Count == 0 || now < nextLook) return;
            float dt = now - lookAt; lookAt = now; nextLook = now + 0.1f;
            if (dt < 0.02f) return;
            bool on = On; int kicked = 0;
            for (int i = tracks.Count - 1; i >= 0; i--)
            {
                var t = tracks[i];
                if (t.B.P == null || t.Bone == null) { tracks.RemoveAt(i); continue; }
                Vector3 p = t.Bone.position, v = (p - t.P) / dt;
                // the body stopped, was pushed or hit the floor: the insides go on the other way for a moment
                if (t.Has && on && dt < 0.4f && kicked < BodiesATick)
                {
                    Vector3 dv = v - t.V; float m = dv.magnitude;
                    if (m > 0.7f && m < 60f && KickBody(t, -dv / m * Mathf.Min(m * 0.005f, 0.018f), false)) kicked++;
                }
                t.P = p; t.V = v; t.Has = true;
            }
        }
    }
}
