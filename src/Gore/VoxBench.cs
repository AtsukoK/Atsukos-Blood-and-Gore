using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static partial class VoxBody
    {
        static readonly string dumpTo = Environment.GetEnvironmentVariable("BG_VOXDUMP"); static BinaryWriter dump; static Inst dumped;
        static void W3(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        static Vector3 R3(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        static void WM(BinaryWriter w, Model m)
        {
            w.Write(m.P.Length); for (int i = 0; i < m.P.Length; i++) { W3(w, m.P[i]); W3(w, m.N[i]); w.Write(m.T[i].x); w.Write(m.T[i].y); w.Write(m.T[i].z); w.Write(m.T[i].w); w.Write(m.UV[i].x); w.Write(m.UV[i].y); }
            w.Write(m.I.Length); foreach (int i in m.I) w.Write(i);
        }
        static Model RM(BinaryReader r)
        {
            int n = r.ReadInt32(); var m = new Model { P = new Vector3[n], N = new Vector3[n], T = new Vector4[n], UV = new Vector2[n] };
            for (int i = 0; i < n; i++) { m.P[i] = R3(r); m.N[i] = R3(r); m.T[i] = new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()); m.UV[i] = new Vector2(r.ReadSingle(), r.ReadSingle()); }
            m.I = new int[r.ReadInt32()]; for (int i = 0; i < m.I.Length; i++) m.I[i] = r.ReadInt32(); return m;
        }
        static void DumpWork(Inst b)
        {
            if (string.IsNullOrEmpty(dumpTo) || dumped != null && dumped != b) return;
            try
            {
                if (dump == null)
                {
                    if (b.T.T == null || !b.T.Model) return; var t = b.T; dumped = b; dump = new BinaryWriter(File.Create(dumpTo)); var w = dump;
                    w.Write(t.C); w.Write(t.P.Count); for (int i = 0; i < t.P.Count; i++) { W3(w, t.P[i]); var q = t.W[i]; w.Write(q.boneIndex0); w.Write(q.boneIndex1); w.Write(q.boneIndex2); w.Write(q.boneIndex3); w.Write(q.weight0); w.Write(q.weight1); w.Write(q.weight2); w.Write(q.weight3); }
                    w.Write(t.T.Count); foreach (int i in t.T) w.Write(i);
                    w.Write(t.Names.Count); foreach (var s in t.Names) w.Write(s); w.Write(t.Joint.Count); foreach (var kv in t.Joint) { w.Write(kv.Key); W3(w, kv.Value); }
                    WM(w, ribs); WM(w, guts);
                }
                dump.Write(take.Count); foreach (var s in take) { W3(dump, s.A); W3(dump, s.D); dump.Write(s.R); dump.Write(s.Depth); dump.Write(s.Limit); dump.Write(s.Weight); dump.Write(s.Bullet); dump.Write(s.Stump); dump.Write(s.LimbBone != null); dump.Write(s.J0 ?? ""); dump.Write(s.J1 ?? ""); }
                dump.Write(workHalf); dump.Write(b.Cuts); dump.Write(b.UpI); dump.Write(b.LowI); for (int i = 0; i < b.Off.Length; i++) { dump.Write(b.Off[i]); dump.Write(b.Up != null && b.Up[i]); }
                dump.Flush();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] vox dump: " + e); }
        }
        internal static string Bench(string file, string to, int rounds)
        {
            logs = 100000; var say = new System.Text.StringBuilder(); byte[] all1 = File.ReadAllBytes(file);
            for (int round = 0; round < rounds; round++)
            {
                var r = new BinaryReader(new MemoryStream(all1)); var w = round == rounds - 1 ? new BinaryWriter(File.Create(to)) : null;
                var t = new Tpl { Key = "bench", C = r.ReadSingle(), Model = true }; int n = r.ReadInt32();
                for (int i = 0; i < n; i++) { t.P.Add(R3(r)); t.W.Add(new BoneWeight { boneIndex0 = r.ReadInt32(), boneIndex1 = r.ReadInt32(), boneIndex2 = r.ReadInt32(), boneIndex3 = r.ReadInt32(), weight0 = r.ReadSingle(), weight1 = r.ReadSingle(), weight2 = r.ReadSingle(), weight3 = r.ReadSingle() }); }
                n = r.ReadInt32(); for (int i = 0; i < n; i++) t.T.Add(r.ReadInt32()); n = r.ReadInt32(); for (int i = 0; i < n; i++) t.Names.Add(r.ReadString()); n = r.ReadInt32(); for (int i = 0; i < n; i++) { string k = r.ReadString(); t.Joint[k] = R3(r); }
                ribs = RM(r); guts = RM(r); var b = new Inst { T = t, Bones = new Transform[t.Names.Count], Src = new List<SkinnedMeshRenderer>() }; double sum = 0, worst = 0; int step = 0; double c0 = tCarve, l0 = tLeft, m0 = tMesh, i0 = tIn;
                while (r.BaseStream.Position < r.BaseStream.Length)
                {
                    try
                    {
                        take.Clear(); limbLeft.Clear(); n = r.ReadInt32();
                        for (int i = 0; i < n; i++) { var s = new Shot { A = R3(r), D = R3(r), R = r.ReadSingle(), Depth = r.ReadSingle(), Limit = r.ReadSingle(), Weight = r.ReadSingle(), Bullet = r.ReadInt32(), Stump = r.ReadBoolean() }; bool limb = r.ReadBoolean(); s.J0 = r.ReadString(); s.J1 = r.ReadString(); s.Limb = limb; take.Add(s); }
                        workHalf = b.Half = r.ReadBoolean(); b.Cuts = r.ReadInt32(); b.UpI = r.ReadInt32(); b.LowI = r.ReadInt32(); b.Off = new bool[b.Bones.Length]; b.Up = new bool[b.Bones.Length]; for (int i = 0; i < b.Off.Length; i++) { b.Off[i] = r.ReadBoolean(); b.Up[i] = r.ReadBoolean(); }
                    }
                    catch (EndOfStreamException) { break; }
                    long g0 = GC.GetTotalMemory(false); var q = System.Diagnostics.Stopwatch.StartNew(); Work(b); double ms = q.Elapsed.TotalMilliseconds; if (step > 0) { sum += ms; worst = Math.Max(worst, ms); }
                    if (step == 0) { say.Append($"round {round}: first {ms:0} ms (fill {t.Ms:0}, fit {tFit:0})"); c0 = tCarve; l0 = tLeft; m0 = tMesh; i0 = tIn; }
                    if (round == rounds - 1) say.Append($"\n  {step}: {take.Count} shots {ms:0.0} ms, {b.Blocks.Count} blocks, {oV.Count} corners {oI.Count / 3} triangles, limbs {string.Join(" ", limbLeft.ConvertAll(x => x.left.ToString("0.000")).ToArray())}");
                    if (w != null) { w.Write(oV.Count); for (int i = 0; i < oV.Count; i++) { W3(w, oV[i]); W3(w, oN[i]); for (int k = 0; k < 4; k++) { w.Write(o0[i][k]); w.Write(o1[i][k]); w.Write(o2[i][k]); } var g = oW[i]; w.Write(g.boneIndex0); w.Write(g.weight0); } w.Write(oI.Count); foreach (int i in oI) w.Write(i); int nc = oCarved ? oC.Count : 0; w.Write(nc); for (int i = 0; i < nc; i++) w.Write(oC[i].w); }
                    step++;
                }
                say.Append($"\nround {round}: {step - 1} batches after the first, {sum / Math.Max(1, step - 1):0.0} ms on average, {worst:0.0} worst; carving {(tCarve - c0) / step:0.0}, limbs {(tLeft - l0) / step:0.0}, surface {(tMesh - m0) / step:0.0} (organs {(tIn - i0) / step:0.0})\n"); w?.Close();
            }
            return say.ToString();
        }
    }
}
