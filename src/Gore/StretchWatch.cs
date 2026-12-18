using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.2.91.18 (user screenshot: a halved body with its jacket pulled out into long flat sheets; cause not found): after a body was cut
    // in half its shown skins are looked at a few times; triangles pulled out long are taken out of the mesh, and the log says which
    // clothing, which bones and how long after the cut, so the cause can be found.
    internal static partial class Cutter
    {
        sealed class StretchJob { public Player P; public SkinnedMeshRenderer S; public float At, Next; public int Step; public bool Seen; }
        static readonly List<StretchJob> stretch = new List<StretchJob>();
        static readonly float[] stretchAt = { 0.3f, 1f, 2.5f, 6f, 15f, 30f, 60f };
        internal static int StretchFixed;

        static void WatchStretch(Player p, List<SkinnedMeshRenderer> skins)
        {
            foreach (var s in skins)
                if (s != null) stretch.Add(new StretchJob { P = p, S = s, At = Time.time, Next = Time.time + stretchAt[0] });
        }

        // one skin a frame at most
        internal static void TickStretch()
        {
            if (stretch.Count == 0) return;
            float now = Time.time;
            for (int i = 0; i < stretch.Count; i++)
            {
                var j = stretch[i];
                if (j.S == null || j.P == null) { stretch.RemoveAt(i); return; }
                if (now < j.Next) continue;
                j.Step++;
                if (j.Step >= stretchAt.Length) stretch.RemoveAt(i); else j.Next = j.At + stretchAt[j.Step];
                if (!Shown(j.S)) continue;
                CheckStretch(j, now);
                return;
            }
        }

        static void CheckStretch(StretchJob j, float now)
        {
            var b = Get(j.P); var s = j.S;
            var m = s.sharedMesh;
            if (m == null || !m.isReadable) return;
            var wv = BakedNow(s); var rest = m.vertices;
            if (wv.Length != rest.Length) return;
            float scale = Mathf.Max(0.01f, Mathf.Abs(s.transform.lossyScale.x));
            int bad = 0; float longest = 0f; int la = -1, lb = -1;
            var keepAll = new List<(int sub, List<int> keep)>();
            bool Long(int x, int y)
            {
                float d = (wv[x] - wv[y]).magnitude;
                if (d < 0.22f || d < 4f * scale * (rest[x] - rest[y]).magnitude) return false;
                if (d > longest) { longest = d; la = x; lb = y; }
                return true;
            }
            for (int sm = 0; sm < m.subMeshCount; sm++)
            {
                if (m.GetTopology(sm) != MeshTopology.Triangles) continue;
                var tri = m.GetTriangles(sm);
                List<int> keep = null;
                for (int t = 0; t + 2 < tri.Length; t += 3)
                {
                    int x = tri[t], y = tri[t + 1], z = tri[t + 2];
                    bool l = Long(x, y) | Long(y, z) | Long(z, x);
                    if (l)
                    {
                        bad++;
                        if (keep == null) { keep = new List<int>(tri.Length); for (int q = 0; q < t; q++) keep.Add(tri[q]); }
                        continue;
                    }
                    if (keep != null) { keep.Add(x); keep.Add(y); keep.Add(z); }
                }
                if (keep != null) keepAll.Add((sm, keep));
            }
            if (bad == 0) return;
            var bw = m.boneWeights; var bones = s.bones;
            string Who(int v)
            {
                if (v < 0 || bw == null || v >= bw.Length) return "?";
                var w = bw[v]; string r = "";
                void One(int ix, float k) { if (k > 0.01f) r += $"{(ix >= 0 && ix < bones.Length && bones[ix] != null ? bones[ix].name.Replace("Base Human", "") : "none")} {k:0.00} "; }
                One(w.boneIndex0, w.weight0); One(w.boneIndex1, w.weight1); One(w.boneIndex2, w.weight2); One(w.boneIndex3, w.weight3);
                return r.Trim();
            }
            bool mine = b.Copies.TryGetValue(s, out var own) && own == m;
            if (mine) { foreach (var (sm, keep) in keepAll) m.SetTriangles(keep, sm); StretchFixed += bad; }
            Plugin.Log.LogWarning($"[Gore] cut in half, stretched cloth on {j.P.Profile?.Nickname} {now - j.At:0.0} s after the cut: {s.name}, {bad} triangles{(mine ? " taken out" : " left (not our mesh any more)")}, longest {longest:0.00} m between [{Who(la)}] and [{Who(lb)}]; mesh {m.name}, holes {BodyCopy.HolesOf(s)}");
        }
    }
}
