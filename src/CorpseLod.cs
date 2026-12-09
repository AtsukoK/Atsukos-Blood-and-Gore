using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.BloodFlow
{
    // 1.0.61 (user log 2026-12-09: fps 75 -> 48 as corpses pile up; each corpse is ~40 of the game's renderers, ours 10-15 %;
    // 30-35 of 48 corpses drawn at once, many only into the shadow map): on dead bodies
    //  - farther than "Corpse shadows up to" their renderers cast no shadow (no shadow pass for them at all);
    //  - farther than "Hide small gear on corpses beyond" gear pieces smaller than "Small gear size" are not drawn (pouches,
    //    attachments, patches); the body, its clothes and hands always stay.
    // Only what we changed is put back (when nearer again, when the setting is turned off, or when the piece leaves the body: loot).
    internal static class CorpseLod
    {
        sealed class Mark { public Renderer R; public Transform Root; public ShadowCastingMode Shadow; public bool ShadowOff, Hidden; }
        static readonly Dictionary<Renderer, Mark> marks = new Dictionary<Renderer, Mark>();
        sealed class List { public float Next, NextScan; public Renderer[] R; }
        static readonly Dictionary<Transform, List> lists = new Dictionary<Transform, List>();
        static readonly List<Renderer> drop = new List<Renderer>();
        internal static int ShadowsOff, GearHidden;
        static float nextCheck;

        internal static void Reset() { RestoreAll(); lists.Clear(); }

        internal static void Tick(IEnumerable<Body> bodies)
        {
            float now = Time.time;
            float sf = Plugin.CorpseShadowFar.Value, gf = Plugin.SmallGearFar.Value, gs = Plugin.SmallGearSize.Value;
            Transform eye = null; try { eye = Blood.Eye(); } catch { }
            if (eye == null) return;
            Vector3 ep = eye.position;
            foreach (var b in bodies)
            {
                if (!b.Dead || b.Gone || b.Root == null) continue;
                if (!lists.TryGetValue(b.Root, out var l)) { l = new List { Next = now + Random.value * 0.5f }; lists[b.Root] = l; }
                if (now < l.Next) continue;
                l.Next = now + 0.5f;
                if (l.R == null || now >= l.NextScan) { l.R = b.Root.GetComponentsInChildren<Renderer>(true); l.NextScan = now + 10f; }
                float d = (b.Root.position - ep).magnitude;
                bool noShadow = sf > 0f && d > sf, hideSmall = gf > 0f && d > gf;
                foreach (var r in l.R)
                {
                    if (r == null) continue;
                    string n = r.name;
                    if (n.Contains("(gore") || n.StartsWith("Gore")) continue;
                    marks.TryGetValue(r, out var m);
                    // shadows
                    if (noShadow)
                    {
                        if (r.shadowCastingMode != ShadowCastingMode.Off && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly)
                        {
                            if (m == null) { m = new Mark { R = r, Root = b.Root }; marks[r] = m; }
                            m.Shadow = r.shadowCastingMode; m.ShadowOff = true; r.shadowCastingMode = ShadowCastingMode.Off; ShadowsOff++;
                        }
                    }
                    else if (m != null && m.ShadowOff) { r.shadowCastingMode = m.Shadow; m.ShadowOff = false; ShadowsOff--; }
                    // small gear
                    bool small = false;
                    if (hideSmall && !(r is SkinnedMeshRenderer s && !Atsuko.Gore.Cutter.Gear(n)) && !(r is ParticleSystemRenderer) && !(r is TrailRenderer) && !(r is LineRenderer))
                    {
                        var e = r.bounds.size;
                        small = Mathf.Max(e.x, Mathf.Max(e.y, e.z)) < gs;
                    }
                    if (small)
                    {
                        if (!r.forceRenderingOff && (m == null || !m.Hidden))
                        {
                            if (m == null) { m = new Mark { R = r, Root = b.Root }; marks[r] = m; }
                            m.Hidden = true; r.forceRenderingOff = true; GearHidden++;
                        }
                    }
                    else if (m != null && m.Hidden) { r.forceRenderingOff = false; m.Hidden = false; GearHidden--; }
                    if (m != null && !m.Hidden && !m.ShadowOff) marks.Remove(r);
                }
            }
            // a piece taken off the body (loot, a dropped gun) gets back what we changed; dead entries go
            if (now >= nextCheck)
            {
                nextCheck = now + 1f;
                drop.Clear();
                foreach (var kv in marks)
                {
                    var m = kv.Value;
                    if (kv.Key == null) { drop.Add(kv.Key); continue; }
                    if (m.Root == null || !kv.Key.transform.IsChildOf(m.Root)) { Restore(m); drop.Add(kv.Key); }
                }
                foreach (var r in drop) marks.Remove(r);
                if (lists.Count > 0) { var dead = new List<Transform>(); foreach (var k in lists.Keys) if (k == null) dead.Add(k); foreach (var k in dead) lists.Remove(k); }
            }
        }

        static void Restore(Mark m)
        {
            if (m.R == null) return;
            if (m.ShadowOff) { m.R.shadowCastingMode = m.Shadow; m.ShadowOff = false; ShadowsOff--; }
            if (m.Hidden) { m.R.forceRenderingOff = false; m.Hidden = false; GearHidden--; }
        }

        internal static void RestoreAll()
        {
            foreach (var m in marks.Values) Restore(m);
            marks.Clear(); ShadowsOff = 0; GearHidden = 0;
        }
    }
}
