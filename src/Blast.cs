using System;
using System.Reflection;
using EFT;
using EFT.Ballistics;
using Systems.Effects;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // Explosion kills (2026-12-05, user): a body killed by a grenade, mine, artillery or a thermobaric blast gets big gaping flesh
    // wounds in the belly / groin on the side facing the blast (several layered hits in one place = deep, past the gut), torn arms
    // and legs, sometimes the chest; each with a wound that bleeds and a burst of blood. Checked once, when the body is seen dead.
    internal static class Blast
    {
        internal static int Done;
        static int seen;
        static readonly FieldInfo lastInfo = AccessTools.Field(typeof(Player), "LastDamageInfo");
        const EDamageType Kinds = EDamageType.Explosion | EDamageType.GrenadeFragment | EDamageType.Landmine | EDamageType.Artillery | EDamageType.ThermobaricExplosion;

        static float Rand(float a, float b) => UnityEngine.Random.Range(a, b);

        // 0.14.27 (user sheets 14 + 15): big burst splats where the body was blown apart: one wide one on the floor under it, and a few
        // thrown away from the blast onto the floor and walls behind it (a wall hit also drops a smaller one at its foot)
        internal static int SplatsMade;
        static void Splats(Vector3 c, Vector3 src)
        {
            float size = Plugin.BlastSplats.Value;
            if (size <= 0.01f || !World.Ready) return;
            int mask = Spray.WorldMask;
            if (Physics.Raycast(c + Vector3.up * 0.3f, Vector3.down, out var g, 3f, mask, QueryTriggerInteraction.Ignore))
            {
                World.Stamp(g.point, g.normal, Vector3.zero, Rand(0.9f, 1.3f) * size, World.BlastBurst, 0.15f); SplatsMade++;
            }
            Vector3 away = c - src; away.y = Mathf.Max(away.y, 0f);
            if (away.sqrMagnitude < 0.01f) away = UnityEngine.Random.onUnitSphere;
            away.Normalize();
            int n = UnityEngine.Random.Range(2, 4);
            for (int i = 0; i < n; i++)
            {
                // out and a bit down, spread wide: what does not reach a wall comes down on the floor further out
                Vector3 d = (away + UnityEngine.Random.insideUnitSphere * 0.7f + Vector3.down * Rand(0.1f, 0.6f)).normalized;
                if (!Physics.Raycast(c, d, out var h, 4f, mask, QueryTriggerInteraction.Ignore)) continue;
                float half = Mathf.Lerp(0.8f, 0.45f, h.distance / 4f) * Rand(0.85f, 1.15f) * size;
                World.Stamp(h.point, h.normal, Vector3.zero, half, World.BlastBurst, 0.12f + h.distance * 0.05f); SplatsMade++;
                if (h.normal.y < 0.5f && Physics.Raycast(h.point + h.normal * 0.15f, Vector3.down, out var f, 2.5f, mask, QueryTriggerInteraction.Ignore))
                {
                    World.Stamp(f.point, f.normal, Vector3.zero, half * 0.6f, World.BlastBurst, 0.25f); SplatsMade++;
                }
            }
        }

        // 1.0.39 (user: grenade kills in tight hallways should cover the walls in big high-velocity splashes): unseen drops thrown out
        // four ways (round the body, the first way away from the blast), a few each, fast and nearly level; each flies for real
        // (gravity, a raycast per step) and stamps a big splash where it lands: a wall close by takes it big (with drips now and then),
        // drops that fly far and come down on the floor leave smaller ones
        internal static int WallSplats;
        static void WallBlood(Vector3 c, Vector3 src)
        {
            float size = Plugin.BlastWallBlood.Value;
            if (size <= 0.01f || !World.Ready) return;
            int mask = Spray.WorldMask;
            Vector3 away = c - src; away.y = 0f;
            float yaw0 = away.sqrMagnitude > 0.01f ? Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg : Rand(0f, 360f);
            for (int k = 0; k < 4; k++)
            {
                float yaw = yaw0 + k * 90f + Rand(-20f, 20f);
                int drops = k == 0 ? 4 : 3;   // more on the side away from the blast
                for (int j = 0; j < drops; j++)
                {
                    float y = (yaw + Rand(-25f, 25f)) * Mathf.Deg2Rad;
                    Vector3 dir = new Vector3(Mathf.Sin(y), Rand(-0.15f, 0.35f), Mathf.Cos(y)).normalized;
                    Vector3 v = dir * Rand(10f, 18f) * (k == 0 ? 1.15f : 1f);
                    Vector3 pos = c + Vector3.up * Rand(-0.2f, 0.3f);
                    float travelled = 0f;
                    for (int step = 0; step < 60; step++)
                    {
                        const float dt = 0.015f;
                        Vector3 seg = v * dt + 0.5f * Physics.gravity * dt * dt;
                        float len = seg.magnitude;
                        if (len < 1e-5f) break;
                        if (Physics.Raycast(pos, seg / len, out var h, len, mask, QueryTriggerInteraction.Ignore))
                        {
                            travelled += h.distance;
                            float speed = v.magnitude;
                            float half = Mathf.Lerp(0.3f, 0.75f, Mathf.InverseLerp(4f, 18f, speed)) * Rand(0.85f, 1.2f) * size * (j == 0 ? 1f : 0.75f);
                            bool wall = h.normal.y < 0.5f;
                            if (!wall && travelled > 4f) half *= 0.55f;
                            int group = wall && Rand(0f, 1f) < 0.4f ? World.WallDrips : World.BlastBurst;
                            World.Stamp(h.point, h.normal, v, half, group, 0.12f + travelled * 0.03f);
                            WallSplats++;
                            break;
                        }
                        pos += seg; travelled += len;
                        v += Physics.gravity * dt;
                    }
                }
            }
        }

        internal static void OnDeath(Body b)
        {
            if (!Plugin.BlastWounds.Value || !Plugin.FleshWounds.Value || !World.Ready || b == null || b.Root == null) return;
            var pl = b.P as Player;
            if (pl == null || pl.IsYourPlayer) return;
            EDamageType t = pl.LastDamageType;
            DamageInfo di = default; bool has = false;
            try { if (lastInfo != null) { di = (DamageInfo)lastInfo.GetValue(pl); has = true; } } catch { }
            if (++seen <= 12) Plugin.Log.LogInfo($"[BloodFlow] death of {pl.Profile?.Nickname}: last damage {t} / {(has ? di.DamageType.ToString() : "?")}");
            if ((t & Kinds) == 0 && !(has && (di.DamageType & Kinds) != 0)) return;

            Vector3 c = b.Centre();
            Vector3 cam = Camera.main != null ? Camera.main.transform.position : c;
            if ((c - cam).sqrMagnitude > Plugin.MaxDistance.Value * Plugin.MaxDistance.Value) return;
            // where the blast came from: its origin if the game gave one near, else against the last damage's direction, else above
            Vector3 src;
            if (has && di.MasterOrigin != Vector3.zero && (di.MasterOrigin - c).sqrMagnitude < 30f * 30f && (di.MasterOrigin - c).sqrMagnitude > 0.01f) src = di.MasterOrigin;
            else if (has && di.Direction.sqrMagnitude > 0.01f) src = c - di.Direction.normalized * 2f;
            else src = c + Vector3.up * 2f;
            float amount = Plugin.BlastAmount.Value;
            int spots = 0;
            foreach (var bpc in b.Root.GetComponentsInChildren<BodyPartCollider>(false))
            {
                var col = bpc.Collider != null ? bpc.Collider : bpc.GetComponent<Collider>();
                if (col == null || !col.enabled) continue;
                int n, hits; float chance;
                switch (bpc.BodyPartColliderType)
                {
                    case EBodyPartColliderType.Pelvis: case EBodyPartColliderType.RibcageLow:
                        n = 2; hits = 7; chance = 1f; break;
                    case EBodyPartColliderType.PelvisBack: case EBodyPartColliderType.SpineDown:
                        n = 1; hits = 5; chance = 0.6f; break;
                    case EBodyPartColliderType.LeftThigh: case EBodyPartColliderType.RightThigh:
                    case EBodyPartColliderType.LeftCalf: case EBodyPartColliderType.RightCalf:
                        n = UnityEngine.Random.value < 0.4f ? 2 : 1; hits = UnityEngine.Random.Range(2, 5); chance = 0.75f; break;
                    case EBodyPartColliderType.LeftUpperArm: case EBodyPartColliderType.RightUpperArm:
                    case EBodyPartColliderType.LeftForearm: case EBodyPartColliderType.RightForearm:
                        n = 1; hits = UnityEngine.Random.Range(2, 5); chance = 0.6f; break;
                    case EBodyPartColliderType.RibcageUp:
                    case EBodyPartColliderType.LeftSideChestDown: case EBodyPartColliderType.RightSideChestDown:
                        n = 1; hits = 4; chance = 0.35f; break;
                    default: continue;
                }
                if (UnityEngine.Random.value > Mathf.Clamp01(chance * amount)) continue;
                hits = Mathf.Max(1, Mathf.RoundToInt(hits * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(amount))));
                var bone = col.transform;
                Vector3 cc = col.bounds.center;
                Vector3 toSrc = (src - cc).normalized;
                for (int s = 0; s < n; s++)
                {
                    // a point on the side facing the blast (spread a little), its outward normal
                    Vector3 side = Vector3.ProjectOnPlane(UnityEngine.Random.insideUnitSphere, toSrc) * 0.12f;
                    Vector3 outside = cc + toSrc * 0.6f + side;
                    Vector3 p = col.ClosestPoint(outside);
                    if ((outside - p).sqrMagnitude < 1e-6f) continue;
                    Vector3 nrm = (outside - p).normalized;
                    try
                    {
                        for (int k = 0; k < hits; k++)
                        {
                            Vector3 hp = p + Vector3.ProjectOnPlane(UnityEngine.Random.insideUnitSphere, nrm) * 0.02f;
                            Flesh.Hit(b, pl, bone, hp, nrm, Rand(1.1f, 1.5f), bpc.BodyPartType, k == 0 && n > 1, false);
                        }
                        if (Plugin.Wounds.Value) Bodies.AddWound(b, bone, p, nrm, true, 1.6f);
                        if (s == 0 && World.Ready) Spray.Burst(p, (nrm + Vector3.up * 0.4f).normalized, Rand(0.4f, 0.7f), 1.3f, b.Root);
                        spots++;
                    }
                    catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] blast wound: " + e.Message); }
                }
            }
            try { Splats(c, src); } catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] blast splats: " + e.Message); }
            try { WallBlood(c, src); } catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] blast wall blood: " + e.Message); }
            Done++;
            Plugin.Log.LogInfo($"[BloodFlow] blast kill ({((t & Kinds) != 0 ? t : di.DamageType)}) on {pl.Profile?.Nickname}: {spots} torn places, wall blood splashes so far {WallSplats}");
        }
    }
}
