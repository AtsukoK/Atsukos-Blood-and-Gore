using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.67 (user: limbs should be flung back hard before they come off, like the head's snap before a burst): a limb that is
    // going to come off first gets a hard shove along the round on its ragdoll parts (the far part swings the most); after the
    // fling time it is cut where it was hit (Cutter.Sever), and the piece keeps the speed the limb had (Sever inherits it).
    // The cut runs later than the hit, so it replays the hit's own random seed: every Fika machine still cuts the same line.
    internal static class LimbFling
    {
        sealed class Job
        {
            public Player P; public Transform Bone; public Vector3 LocalAt, Dir; public float Push, Due; public int Seed, Tries; public bool Flung;
        }
        static readonly List<Job> jobs = new List<Job>();
        static int logs;

        internal static bool Start(Player p, Transform bone, Vector3 at, Vector3 dir, float push)
        {
            if (p == null || bone == null || jobs.Count > 24) return false;
            foreach (var j in jobs) if (j.P == p && j.Bone == bone) return true;   // already on its way off
            Ragdolls.WakeBody(p);   // a frozen body: loose again for the fling
            jobs.Add(new Job { P = p, Bone = bone, LocalAt = bone.InverseTransformPoint(at), Dir = dir.normalized, Push = push, Due = Time.time, Seed = Random.Range(1, int.MaxValue) });
            return true;
        }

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
                    if ((rb == null || rb.isKinematic) && ++j.Tries < 6) { j.Due = now + 0.05f; continue; }   // ragdoll not loose yet
                    j.Flung = true;
                    j.Due = now + Plugin.LimbFlingTime.Value;
                    if (rb != null && !rb.isKinematic)
                    {
                        float v = 6f * Plugin.LimbFling.Value * Mathf.Clamp(j.Push, 1f, 1.8f);
                        Vector3 kick = (j.Dir + Vector3.up * 0.15f).normalized * v;
                        rb.AddForce(kick, ForceMode.VelocityChange);
                        int n = 0;
                        foreach (var c in rb.GetComponentsInChildren<Rigidbody>())   // forearm / hand, calf / foot: swing further out
                            if (c != rb && !c.isKinematic) { c.AddForce(kick * 1.3f, ForceMode.VelocityChange); n++; }
                        if (logs++ < 8) Plugin.Log.LogInfo($"[Gore] limb flung back first ({rb.name}, {v:0.0} m/s, {n} part(s) below), off in {Plugin.LimbFlingTime.Value:0.00} s");
                    }
                    continue;
                }
                jobs.RemoveAt(i);
                var st = Random.state;
                Random.InitState(j.Seed);
                try { Cutter.Sever(j.P, j.Bone, j.Bone.TransformPoint(j.LocalAt), j.Dir, j.Push); }
                catch (System.Exception e) { Plugin.Log.LogError("[Gore] limb fling cut: " + e); }
                finally { Random.state = st; }
            }
        }
    }
}
