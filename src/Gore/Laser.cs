using System;
using System.Reflection;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // Test aiming: a laser from the off hand (like SPT-VR's menu laser); green on a bot body. The off-hand trigger makes the chosen
    // test (hole / cut) where it points. Off in flat mode (no SPT-VR poses).
    static class Laser
    {
        static Transform beam, dot;
        static Material beamM, dotM;
        static bool down;
        static FieldInfo fOffsetter; static bool looked;
        // SPT-VR's Handedness.OffHandPose / OffHandTrigger (1.0.0: by reflection, so the mod needs no SPT-VR)
        static PropertyInfo pOffHand, pTrigger;
        static object Get(PropertyInfo p, object o) { try { return p?.GetValue(o); } catch { return null; } }
        static T Prop<T>(object o, string name) { var p = o?.GetType().GetProperty(name); var v = p == null ? null : Get(p, o); return v is T t ? t : default; }

        static bool Pose(out Vector3 pos, out Quaternion rot)
        {
            pos = Vector3.zero; rot = Quaternion.identity;
            if (!looked) { looked = true; var g = Atsuko.BloodFlow.ModFind.Type("TarkovVR.VRGlobals"); fOffsetter = g == null ? null : HarmonyLib.AccessTools.Field(g, "vrOffsetter");
                var hd = Atsuko.BloodFlow.ModFind.Type("TarkovVR.Source.Controls.Handedness");
                pOffHand = hd == null ? null : HarmonyLib.AccessTools.Property(hd, "OffHandPose");
                pTrigger = hd == null ? null : HarmonyLib.AccessTools.Property(hd, "OffHandTrigger"); }
            var go = fOffsetter?.GetValue(null) as GameObject;
            var pose = Get(pOffHand, null);
            if (go == null || pose == null) return false;
            pos = go.transform.TransformPoint(Prop<Vector3>(pose, "localPosition"));
            rot = go.transform.rotation * Prop<Quaternion>(pose, "localRotation");
            return true;
        }

        internal static void Tick()
        {
            if (!Plugin.LaserAim.Value || !Pose(out var from, out var rot)) { Hide(); return; }
            var dir = rot * Quaternion.Euler(45f, 0f, 0f) * Vector3.forward;
            bool pool = Plugin.LaserDoes.Value == LaserShot.Pool;
            Player p = null; RaycastHit h = default;
            bool onBody = !pool && Cutter.Aim(from, dir, out p, out h);
            bool world = Physics.Raycast(from, dir, out var w, 15f, EFTHardSettings.Instance.ENVIRONMENT_HIT_MASK, QueryTriggerInteraction.Ignore);
            bool onFloor = pool && world && w.normal.y > 0.5f;
            Vector3 end = onBody ? h.point : world ? w.point : from + dir * 15f;
            Draw(from, end, onBody || onFloor);

            float axis = 0f;
            try { var tr = Get(pTrigger, null); var ap = tr?.GetType().GetProperty("axis"); if (ap != null) axis = (float)ap.GetValue(tr); else { var af = tr?.GetType().GetField("axis"); if (af != null) axis = (float)af.GetValue(tr); } } catch { }
            if (!down && axis > 0.75f)
            {
                down = true;
                if (onFloor) PoolAt(w.point, w.normal);
                else if (onBody)
                {
                    if (Plugin.LaserDoes.Value == LaserShot.Cut) Cutter.Sever(p, h.collider.transform, h.point, dir);
                    else if (Plugin.LaserDoes.Value == LaserShot.Open) OpenTest(p, h, dir);
                    else if (Plugin.LaserDoes.Value == LaserShot.BlowHead) Head.Chunks(p, Cutter.Get(p), p.PlayerBones?.Head?.Original ?? h.collider.transform, h.point, dir, 1.3f, true, true);
                    else if (Plugin.LaserDoes.Value == LaserShot.HeadThrough && HeadMorph.On && p.PlayerBones?.Head?.Original != null)
                    {   // 1.2.69: the dynamic head's clean tunnel (a 5.45-class round)
                        var hd = p.PlayerBones.Head.Original; var th = HeadShape.Round(HeadMorph.PointIn(hd, h.point), HeadMorph.DirIn(hd, dir), 1f, Plugin.HeadDmg.Value);
                        th.Hole *= Plugin.HeadHoleSize.Value; th.Tunnel = Mathf.Clamp(th.Hole, 0.004f, 0.014f); th.Depth = 0f; th.Crater = 0f;
                        HeadMorph.Add(p, Cutter.Get(p), hd, new System.Collections.Generic.List<HeadShape.Hit> { th });
                    }
                    else if (Plugin.LaserDoes.Value == LaserShot.HeadThrough) Head.Through(p, Cutter.Get(p), p.PlayerBones?.Head?.Original ?? h.collider.transform, h.point, dir, 1.2f);
                    else Cutter.Hole(p, h.point, h.normal, h.collider.transform, Plugin.HoleSize.Value);
                }
            }
            else if (down && axis < 0.3f) down = false;
        }

        // as a strong round would: the head opens, the chest / belly opens, a limb comes off; the opening where the laser points
        static void OpenTest(Player p, RaycastHit h, Vector3 dir)
        {
            var bpc = h.collider.GetComponent<BodyPartCollider>() ?? h.collider.GetComponentInParent<BodyPartCollider>();
            var part = bpc != null ? bpc.BodyPartType : EBodyPart.Chest;
            var b = Cutter.Get(p);
            if (part == EBodyPart.Head) Head.OpenAt(p, b, p.PlayerBones?.Head?.Original ?? h.collider.transform, h.point, dir, 1.3f);
            else if (part == EBodyPart.Chest || part == EBodyPart.Stomach)
            {
                // an opened chest pointed at again near its opening: shoot the ribcage there away a bit more
                if (b.Torso != null && Cutter.HoleNear(b, h.point, 1.6f)) Torso.Carve(p, b, h.collider.transform, h.point, dir, 1.3f);
                else Torso.OpenAt(p, b, h.collider.transform, h.point, h.normal, dir, 1.3f);
            }
            else if (Plugin.Dismember.Value) Cutter.Sever(p, h.collider.transform, h.point, dir);
            else Cutter.Hole(p, h.point, h.normal, h.collider.transform, Plugin.ShotHole.Value * 1.3f * 1.5f);
        }

        // the blood side's pool (1.0.0: a direct call, same plugin)
        static void PoolAt(Vector3 at, Vector3 n)
        {
            try { Plugin.Log.LogInfo("[Gore] laser pool: " + Atsuko.BloodFlow.Blood.PoolAt(at, n, true)); }
            catch (Exception e) { Plugin.Log.LogError("[Gore] laser pool: " + e.Message); }
        }

        static void Draw(Vector3 from, Vector3 end, bool onBody)
        {
            if (beam == null)
            {
                beam = Part(PrimitiveType.Cube, out beamM);
                dot = Part(PrimitiveType.Sphere, out dotM);
            }
            beam.gameObject.SetActive(true); dot.gameObject.SetActive(true);
            var c = onBody ? new Color(0.2f, 1f, 0.3f) : new Color(1f, 0.25f, 0.2f);
            beamM.color = c; dotM.color = c;
            float len = Mathf.Max(0.02f, Vector3.Distance(from, end));
            beam.SetPositionAndRotation(from + (end - from) * 0.5f, Quaternion.LookRotation(end - from));
            beam.localScale = new Vector3(0.002f, 0.002f, len);
            dot.position = end;
            dot.localScale = Vector3.one * Mathf.Clamp(len * 0.006f, 0.008f, 0.04f);
        }

        static Transform Part(PrimitiveType type, out Material m)
        {
            var g = GameObject.CreatePrimitive(type);
            g.name = "Atsuko Gore laser";
            UnityEngine.Object.Destroy(g.GetComponent<Collider>());
            var r = g.GetComponent<MeshRenderer>();
            m = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default"));
            r.material = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            UnityEngine.Object.DontDestroyOnLoad(g);
            return g.transform;
        }

        static void Hide()
        {
            if (beam != null) { beam.gameObject.SetActive(false); dot.gameObject.SetActive(false); }
            down = false;
        }
    }
}
