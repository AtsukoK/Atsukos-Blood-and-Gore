using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class LimbFling
    {
        sealed class Job
        {
            public Player P; public Transform Bone; public Vector3 LocalAt, Dir; public float Push, Due; public int Seed, Tries; public bool Flung;
        }
        static readonly List<Job> jobs = new List<Job>();
        static int logs;

        static readonly int sT_limb_fling_start = Atsuko.Gore.Steps.Id("limb fling start");
        internal static bool Start(Player p, Transform bone, Vector3 at, Vector3 dir, float push)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (p == null || bone == null || jobs.Count > 24) return false;
            foreach (var j in jobs) if (j.P == p && j.Bone == bone) return true;
            Ragdolls.WakeBody(p);
            jobs.Add(new Job { P = p, Bone = bone, LocalAt = bone.InverseTransformPoint(at), Dir = dir.normalized, Push = push, Due = Time.time, Seed = Random.Range(1, int.MaxValue) });
            return true;
        } finally { Atsuko.Gore.Steps.Add(sT_limb_fling_start, __st0); } }

        internal static void Tick()
        {
            if (jobs.Count == 0) return;
            float now = Time.time;
            for (int i = jobs.Count - 1; i >= 0; i--)
            {
                var j = jobs[i];
                if (now < j.Due) continue;
                if (j.P == null || j.Bone == null) { jobs.RemoveAt(i); continue; }
                if (!j.Flung)
                {
                    var rb = j.Bone.GetComponent<Rigidbody>() ?? j.Bone.GetComponentInParent<Rigidbody>();
                    if ((rb == null || rb.isKinematic) && ++j.Tries < 6) { j.Due = now + 0.05f; continue; }
                    j.Flung = true;
                    j.Due = now + Plugin.LimbFlingTime.Value;
                    if (rb != null && !rb.isKinematic)
                    {
                        float v = 6f * Plugin.LimbFling.Value * Mathf.Clamp(j.Push, 1f, 1.8f);
                        Vector3 kick = (j.Dir + Vector3.up * 0.15f).normalized * v;
                        rb.AddForce(kick, ForceMode.VelocityChange);
                        int n = 0;
                        foreach (var c in rb.GetComponentsInChildren<Rigidbody>())
                            if (c != rb && !c.isKinematic) { c.AddForce(kick * 1.3f, ForceMode.VelocityChange); n++; }
                        if (logs++ < 8) Plugin.Detail($"[Gore] limb flung back first ({rb.name}, {v:0.0} m/s, {n} part(s) below), off in {Plugin.LimbFlingTime.Value:0.00} s");
                    }
                    continue;
                }
                jobs.RemoveAt(i);
                var st = Random.state;
                Random.InitState(j.Seed);
                try { Cutter.Sever(j.P, j.Bone, Fast.TPoint(j.Bone, j.LocalAt), j.Dir, j.Push); }
                catch (System.Exception e) { Plugin.Log.LogError("[Gore] limb fling cut: " + e); }
                finally { Random.state = st; }
            }
        }
    }
}
