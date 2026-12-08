using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // An opened artery: the wound throws a jet of blood with every heartbeat (drops that land as blades and stains on walls and
    // floor), fading out after death. With Visceral Combat installed its squirt particle shows the jet in the air, turned out of
    // the wound and switched on for each beat.
    internal static class Artery
    {
        sealed class Jet
        {
            public Body B;
            public Wound W;
            public float Until, NextBeat, Period, PulseOff;
            public GameObject Vis;
            public ParticleSystem[] Ps;
            public float[] BaseSpeed;
            public bool On;
            public bool Short;                       // a wound's short squirt, not an artery
            public float Power = 1f, Count = 1f;
        }

        static readonly List<Jet> jets = new List<Jet>();
        internal static int Made, Beats;
        static bool looked;
        static PropertyInfo instanceProp;
        static FieldInfo containerField, squirterField;

        static float Rand(float a, float b) => UnityEngine.Random.Range(a, b);

        internal static void Reset()
        {
            foreach (var j in jets) if (j.Vis != null) UnityEngine.Object.Destroy(j.Vis);
            jets.Clear();
        }

        // the chance a hit on this piece opens an artery
        internal static float Chance(EBodyPartColliderType t)
        {
            switch (t)
            {
                case EBodyPartColliderType.NeckFront:
                case EBodyPartColliderType.NeckBack: return 0.75f;
                case EBodyPartColliderType.LeftThigh:
                case EBodyPartColliderType.RightThigh: return 0.35f;
                case EBodyPartColliderType.LeftUpperArm:
                case EBodyPartColliderType.RightUpperArm: return 0.25f;
                case EBodyPartColliderType.RibcageUp: return 0.12f;
                default: return 0f;
            }
        }

        internal static void Open(Body b, Wound w)
        {
            if (!Plugin.Arterial.Value || b == null || w == null || w.Bone == null) return;
            int mine = 0;
            foreach (var j in jets) if (j.B == b && !j.Short) mine++;
            if (mine >= 2 || jets.Count >= 8) return;
            float now = Time.time;
            var jet = new Jet
            {
                B = b, W = w,
                Until = now + (b.Dead ? Rand(5f, 10f) : Rand(7f, 15f)) * Plugin.BleedTime.Value,
                NextBeat = now + 0.05f,
                Period = Rand(0.5f, 0.7f),
            };
            w.BleedUntil = Mathf.Max(w.BleedUntil, jet.Until + 10f);
            try { MakeVis(jet); } catch (Exception e) { Blood.Fault("artery squirt", e); }
            jets.Add(jet);
            Made++;
        }

        // a hit wound squirts a few short pulses (weaker and shorter than an artery; one at a time per body, a few in all)
        internal static void Squirt(Body b, Wound w)
        {
            if (b == null || w == null || w.Bone == null) return;
            int shorts = 0;
            foreach (var j in jets) if (j.Short) { shorts++; if (j.B == b) return; }
            if (shorts >= 6 || jets.Count >= 14) return;
            float now = Time.time;
            jets.Add(new Jet { B = b, W = w, Short = true, Until = now + Rand(1.2f, 2.6f), NextBeat = now + Rand(0.06f, 0.18f), Period = Rand(0.38f, 0.55f), Power = Rand(0.35f, 0.55f), Count = 0.45f });
            Squirts++;
        }
        internal static int Squirts;

        static void Look()
        {
            if (looked) return;
            looked = true;
            var entry = AccessTools.TypeByName("VisceralCombat.VisceralEntry");
            if (entry == null) return;
            instanceProp = AccessTools.Property(entry, "Instance");
            containerField = AccessTools.Field(entry, "effectContainer");
            var container = AccessTools.TypeByName("VisceralCombat.Dismemberment.Classes.EffectContainer");
            squirterField = container != null ? AccessTools.Field(container, "limbSquirter") : null;
        }

        static void MakeVis(Jet j)
        {
            if (!Plugin.UseVCJet.Value) return;
            Look();
            if (instanceProp == null || containerField == null || squirterField == null) return;
            var inst = instanceProp.GetValue(null);
            var c = inst != null ? containerField.GetValue(inst) : null;
            var prefab = c != null ? squirterField.GetValue(c) as GameObject : null;
            if (prefab == null) return;
            var go = UnityEngine.Object.Instantiate(prefab);
            go.transform.SetParent(j.W.Bone, false);
            go.transform.position = j.W.Pos;
            j.Ps = go.GetComponentsInChildren<ParticleSystem>(true);
            if (j.Ps.Length == 0) { UnityEngine.Object.Destroy(go); return; }
            // turn it so its first emitter's shape points out of the wound
            var ps0 = j.Ps[0];
            Quaternion shapeLocal = Quaternion.Inverse(go.transform.rotation) * ps0.transform.rotation * Quaternion.Euler(ps0.shape.rotation);
            go.transform.rotation = Quaternion.LookRotation(j.W.Nrm, Mathf.Abs(j.W.Nrm.y) > 0.95f ? Vector3.forward : Vector3.up) * Quaternion.Inverse(shapeLocal);
            j.BaseSpeed = new float[j.Ps.Length];
            for (int i = 0; i < j.Ps.Length; i++)
            {
                var p = j.Ps[i];
                var main = p.main;
                main.loop = true;
                j.BaseSpeed[i] = main.startSpeedMultiplier;
                var em = p.emission; em.enabled = false;
                p.Play();
            }
            j.Vis = go;
            go.SetActive(true);
        }

        static void SetVis(Jet j, bool on, float strength)
        {
            if (j.Vis == null || j.Ps == null || j.On == on) return;
            j.On = on;
            for (int i = 0; i < j.Ps.Length; i++)
            {
                var p = j.Ps[i];
                if (p == null) continue;
                var em = p.emission; em.enabled = on;
                if (on) { var main = p.main; main.startSpeedMultiplier = j.BaseSpeed[i] * Mathf.Lerp(0.5f, 1.1f, strength); }
            }
        }

        internal static void Tick(Vector3 cam)
        {
            float now = Time.time, max2 = Plugin.MaxDistance.Value * Plugin.MaxDistance.Value;
            for (int i = jets.Count - 1; i >= 0; i--)
            {
                var j = jets[i];
                if (j.B == null || j.B.Gone || j.W.Bone == null || now > j.Until || !Plugin.Arterial.Value)
                {
                    if (j.Vis != null) UnityEngine.Object.Destroy(j.Vis);
                    jets.RemoveAt(i);
                    continue;
                }
                // dead: the heart has stopped - a few weakening pushes, then it only runs out
                if (j.B.Dead && j.Until > j.B.DeadAt + 9f) j.Until = j.B.DeadAt + Rand(5f, 9f);
                float strength = j.B.Dead ? Mathf.Clamp01(1f - (now - j.B.DeadAt) / 8f) : Mathf.Clamp01((j.Until - now) / 4f) * 0.4f + 0.6f;
                if (j.On && now >= j.PulseOff) SetVis(j, false, strength);
                if (now < j.NextBeat) continue;
                j.NextBeat = now + j.Period * (j.B.Dead ? 1.6f : 1f) * Rand(0.92f, 1.08f);
                if ((j.W.Pos - cam).sqrMagnitude > max2 || strength < 0.05f) continue;
                Beats++;
                SetVis(j, true, strength);
                j.PulseOff = now + 0.22f;
                Vector3 n = j.W.Nrm, p = j.W.Pos + n * 0.015f;
                // the jet: along the wound's normal, a little upwards, with some spread
                Vector3 dir = (n + Vector3.up * 0.25f + UnityEngine.Random.insideUnitSphere * 0.18f).normalized;
                // (0.13.1) without Visceral Combat's jet particle: each beat is a short smooth stream of this mod's own (it lands and
                // spatters itself), with fewer loose drops beside it
                bool own = j.Vis == null && Plugin.SmoothStreams.Value && StreamTube.Ready;
                if (own) Gush.Spurt(j.W.Bone, p, dir, Mathf.Lerp(0.55f, 1.15f, strength) * j.Power * (j.Short ? 0.8f : 1f), j.Short ? 0.14f : 0.22f);
                Spray.Jet(p, dir, Rand(2.5f, 5f) * Mathf.Lerp(0.35f, 1f, strength) * Plugin.ArterialPower.Value * j.Power, Mathf.Max(own ? 2 : 3, Mathf.RoundToInt(Rand(10f, 22f) * Mathf.Lerp(0.4f, 1f, strength) * j.Count * (own ? 0.35f : 1f))), j.B.Root);
                if (Plugin.Mist.Value) Airborne.Mist(p, dir, 25f, Mathf.RoundToInt(6f * strength), 2.5f * j.Power + 1f);
                // what runs back over the skin
                if (UnityEngine.Random.value < 0.5f)
                    BodyPaint.Add(new BodyPaint.Stamp { B = j.B, P = j.W.Pos, N = n, Size = Rand(0.04f, 0.07f), H = 0.1f, Tex = BodyPaint.Pick(Tex.Soak) }, false);
            }
        }

        internal static string Summary() => $"arteries {Made}, wound squirts {Squirts} ({jets.Count} open), beats {Beats}";
    }
}
