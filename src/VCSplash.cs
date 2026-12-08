using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // Visceral Combat's NEW hit blood (its "blood 3DFX" set, what it plays on normal hits: the light / heavy bleed sprays and the
    // squirts), played out of the far side of every hit through a body, living or dead (Visceral Combat itself skips many hits and
    // most corpse hits). Its drops paint the game's bleeding decals where they land (its own ParticleFloorPainter). The OLD
    // volumetric splashes (bloodParticles, for limbs coming off) are not used: oversized. Found by reflection: nothing happens
    // without Visceral Combat.
    internal static class VCSplash
    {
        static bool looked;
        static PropertyInfo instanceProp;
        static FieldInfo containerField, heavyField, lightField, squirt1Field, squirt2Field;
        static Type painterType;
        static readonly List<(GameObject go, float until)> alive = new List<(GameObject, float)>();
        static float nextAt;
        internal static int Played;

        static void Look()
        {
            if (looked) return;
            looked = true;
            try
            {
                var entry = AccessTools.TypeByName("VisceralCombat.VisceralEntry");
                if (entry == null) { Plugin.Log.LogInfo("[BloodFlow] Visceral Combat not found - no hit sprays from it"); return; }
                instanceProp = AccessTools.Property(entry, "Instance");
                containerField = AccessTools.Field(entry, "effectContainer");
                var container = AccessTools.TypeByName("VisceralCombat.Dismemberment.Classes.EffectContainer");
                if (container != null)
                {
                    heavyField = AccessTools.Field(container, "heavyBleedEffect");
                    lightField = AccessTools.Field(container, "lightBleedEffect");
                    squirt1Field = AccessTools.Field(container, "squirtEffect1");
                    squirt2Field = AccessTools.Field(container, "squirtEffect2");
                }
                painterType = AccessTools.TypeByName("VisceralCombat.Dismemberment.Classes.ParticleFloorPainter");
                Plugin.Log.LogInfo($"[BloodFlow] Visceral Combat found: hit sprays {(instanceProp != null && containerField != null && heavyField != null && lightField != null ? "usable" : "NOT usable (its parts were renamed)")}, floor painter {(painterType != null ? "found" : "not found")}");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] looking for Visceral Combat failed: " + e.Message); instanceProp = null; }
        }

        static GameObject Prefab(FieldInfo f)
        {
            if (f == null || instanceProp == null || containerField == null) return null;
            var inst = instanceProp.GetValue(null);
            var c = inst != null ? containerField.GetValue(inst) : null;
            return c != null ? f.GetValue(c) as GameObject : null;
        }

        internal static void Reset()
        {
            foreach (var a in alive) if (a.go != null) UnityEngine.Object.Destroy(a.go);
            alive.Clear();
        }

        // out of the far side of a hit, flying on along the bullet's way
        internal static bool Play(Vector3 at, Vector3 dir, float energy, Transform ignore)
        {
            if (!Plugin.UseVC.Value) return false;
            Look();
            float now = Time.time;
            if (now < nextAt) return false;
            for (int i = alive.Count - 1; i >= 0; i--)
                if (alive[i].go == null || now > alive[i].until) { if (alive[i].go != null) UnityEngine.Object.Destroy(alive[i].go); alive.RemoveAt(i); }
            if (alive.Count >= 16) return false;
            var prefab = Prefab(energy > 0.55f ? heavyField : lightField);
            if (prefab == null) return false;
            nextAt = now + 0.05f;
            float time = UnityEngine.Random.Range(1f, 3f);
            Spawn(prefab, at, Quaternion.LookRotation(dir), time);
            // now and then a squirt with it, as Visceral Combat does
            if (UnityEngine.Random.value < 0.25f)
            {
                var sq = Prefab(UnityEngine.Random.value < 0.8f ? squirt1Field : squirt2Field);
                if (sq != null) Spawn(sq, at, Quaternion.LookRotation(dir), time);
            }
            Played++;
            return true;
        }

        static void Spawn(GameObject prefab, Vector3 at, Quaternion rot, float time)
        {
            var go = UnityEngine.Object.Instantiate(prefab);
            go.transform.SetPositionAndRotation(at, rot);
            go.SetActive(true);
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main;
                main.loop = false;
                main.duration = time;
                var col = ps.collision;
                col.sendCollisionMessages = true;
                if (painterType != null && ps.gameObject.GetComponent(painterType) == null) ps.gameObject.AddComponent(painterType);
                ps.Play();
            }
            alive.Add((go, Time.time + time + 5f));
        }
    }
}
