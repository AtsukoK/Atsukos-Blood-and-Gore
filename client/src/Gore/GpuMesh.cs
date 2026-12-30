using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.Gore
{
    internal static class GpuMesh
    {
        static readonly Dictionary<IntPtr, Mesh> clones = new Dictionary<IntPtr, Mesh>();
        static readonly HashSet<IntPtr> failed = new HashSet<IntPtr>();
        internal static int Made, Failed; internal static double Ms;
        internal static bool On = true;
        static readonly bool NoGpu = SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
        internal static bool ReadOk = true;
        static readonly Dictionary<IntPtr, Mesh> gameOf = new Dictionary<IntPtr, Mesh>();
        internal static Mesh GameOf(Mesh m) => m != null && gameOf.TryGetValue(m.Pointer, out var g) ? g : null;

        internal static bool Usable(SkinnedMeshRenderer s)
        {
            var m = s != null ? s.sharedMesh : null;
            if (m == null) return false;
            if (m.isReadable) return true;
            if (!On || NoGpu || !SafeNow()) return false;
            if (Mine(s)) return false;
            var c = Readable(m);
            if (c == null || !c.isReadable) return false;
            s.sharedMesh = c;
            return true;
        }

        static int mainThread = -1;
        internal static void Frame() { mainThread = Environment.CurrentManagedThreadId; }
        static bool SafeNow()
        {
            if (mainThread < 0 || Environment.CurrentManagedThreadId != mainThread) return false;
            try { if (Atsuko.BloodFlow.Range.Active) return true; } catch { }
            try { var g = Comfort.Common.Singleton<EFT.AbstractGame>.Instance; return g != null && g.Status == EFT.GameStatus.Started; }
            catch { return false; }
        }
        static bool Mine(SkinnedMeshRenderer s)
        {
            try
            {
                if (!Comfort.Common.Singleton<EFT.GameWorld>.Instantiated) return false;
                var mp = Comfort.Common.Singleton<EFT.GameWorld>.Instance.MainPlayer;
                return mp != null && mp.HealthController != null && mp.HealthController.IsAlive && s.transform.IsChildOf(mp.transform);
            }
            catch { return false; }
        }

        internal static string Probe(Mesh m)
        {
            var sb = new System.Text.StringBuilder();
            try
            {
                sb.Append($"'{m.name}' verts {m.vertexCount} readable {m.isReadable} streams {m.vertexBufferCount} subs {m.subMeshCount} idx {m.indexFormat} blendshapes {m.blendShapeCount} target {m.vertexBufferTarget}/{m.indexBufferTarget};");
                var attrs = m.GetVertexAttributes();
                sb.Append(" attrs:");
                foreach (var a in attrs) sb.Append($" {a.attribute}/{a.format}x{a.dimension}@{a.stream}+{m.GetVertexAttributeOffset(a.attribute)}");
                for (int s = 0; s < m.vertexBufferCount; s++) sb.Append($" stride{s} {m.GetVertexBufferStride(s)}");
                try { var bp = m.GetBindposes(); sb.Append($"; bindposes {bp.Length}"); } catch (Exception e) { sb.Append("; bindposes ERR " + e.Message); }
                try { sb.Append($"; hasBoneWeights {m.HasBoneWeights()}"); } catch (Exception e) { sb.Append("; hasBoneWeights ERR " + e.Message); }
                try { var bw = m.GetAllBoneWeights(); sb.Append($"; allBoneWeights {bw.Length}"); } catch (Exception e) { sb.Append("; allBoneWeights ERR " + e.Message); }
                try { var bpv = m.GetBonesPerVertex(); sb.Append($"; bonesPerVertex {bpv.Length}"); } catch (Exception e) { sb.Append("; bonesPerVertex ERR " + e.Message); }
                Plugin.Log.LogInfo("[GpuMesh] probe part 1: " + sb);
                sb.Clear();
                IntPtr self = m.m_CachedPtr;
                sb.Append($"self 0x{self.ToInt64():X} vertexCount_Injected {Mesh.get_vertexCount_Injected(self)}");
                for (int s = 0; s < m.vertexBufferCount; s++)
                {
                    try { sb.Append($"; stride{s}_Injected {Mesh.GetVertexBufferStride_Injected(self, s)}"); } catch (Exception e) { sb.Append($"; stride{s} ERR {e.Message}"); }
                    try { long v = Mesh.GetVertexBufferImpl_Injected(self, s).ToInt64(); sb.Append($"; vbImpl{s} 0x{v:X} (low32 {(int)(v & 0xFFFFFFFF)})"); } catch (Exception e) { sb.Append($"; vbImpl{s} ERR {e.Message}"); }
                }
                try { long v = Mesh.GetIndexBufferImpl_Injected(self).ToInt64(); sb.Append($"; ibImpl 0x{v:X} (low32 {(int)(v & 0xFFFFFFFF)}), index count sub0 {m.GetIndexCount(0)}"); } catch (Exception e) { sb.Append("; ibImpl ERR " + e.Message); }
                for (int s = 0; s < m.vertexBufferCount; s++)
                {
                    try
                    {
                        var t0 = Time.realtimeSinceStartupAsDouble;
                        var bytes = ReadVb(m, s, out int cnt, out int st);
                        sb.Append($"; vb{s} count {cnt} stride {st} read {(Time.realtimeSinceStartupAsDouble - t0) * 1000:0.0} ms");
                        if (s == m.GetVertexAttributeStream(VertexAttribute.Position) && bytes.Length >= 12)
                        {
                            int off = m.GetVertexAttributeOffset(VertexAttribute.Position);
                            sb.Append($" first pos ({BitConverter.ToSingle(bytes, off):0.000}, {BitConverter.ToSingle(bytes, off + 4):0.000}, {BitConverter.ToSingle(bytes, off + 8):0.000}) bounds {m.bounds.center} ext {m.bounds.extents}");
                        }
                        if (s == m.GetVertexAttributeStream(VertexAttribute.BlendWeight) && bytes.Length >= st)
                        {
                            int wo = m.GetVertexAttributeOffset(VertexAttribute.BlendWeight), io = m.GetVertexAttributeOffset(VertexAttribute.BlendIndices);
                            sb.Append($" first weights {BitConverter.ToSingle(bytes, wo):0.00}/{BitConverter.ToSingle(bytes, wo + 4):0.00}/{BitConverter.ToSingle(bytes, wo + 8):0.00}/{BitConverter.ToSingle(bytes, wo + 12):0.00} bones {BitConverter.ToUInt32(bytes, io)}/{BitConverter.ToUInt32(bytes, io + 4)}/{BitConverter.ToUInt32(bytes, io + 8)}/{BitConverter.ToUInt32(bytes, io + 12)}");
                        }
                    }
                    catch (Exception e) { sb.Append($"; vb{s} ERR {e.Message}"); }
                }
                try
                {
                    var bytes = ReadIb(m, out int cnt, out int st);
                    sb.Append($"; ib count {cnt} stride {st}, first index {(st == 2 ? BitConverter.ToUInt16(bytes, 0) : BitConverter.ToInt32(bytes, 0))}");
                }
                catch (Exception e) { sb.Append("; ib ERR " + e.Message); }
            }
            catch (Exception e) { sb.Append(" ERR " + e); }
            return sb.ToString();
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct SpanW { public IntPtr begin; public int length; }
        delegate void GetDataD(IntPtr self, IntPtr span, int managedStart, int bufferStart, int count, int elemSize);
        static GetDataD getData;
        static unsafe byte[] ReadNative(IntPtr buf, out int count, out int stride)
        {
            if (buf == IntPtr.Zero) throw new Exception("no native buffer");
            try
            {
                count = GraphicsBuffer.get_count_Injected(buf); stride = GraphicsBuffer.get_stride_Injected(buf);
                if (count <= 0 || stride <= 0 || (long)count * stride > 256L * 1024 * 1024) throw new Exception($"odd buffer {count} x {stride}");
                var bytes = new byte[count * stride];
                getData ??= Il2CppInterop.Runtime.IL2CPP.ResolveICall<GetDataD>("UnityEngine.GraphicsBuffer::InternalGetData_Injected");
                fixed (byte* p = bytes) { var w = new SpanW { begin = (IntPtr)p, length = bytes.Length }; getData(buf, (IntPtr)(&w), 0, 0, count, stride); }
                return bytes;
            }
            finally { GraphicsBuffer.DestroyBuffer_Injected(buf); }
        }
        static byte[] ReadVb(Mesh m, int s, out int count, out int stride) => ReadNative(Mesh.GetVertexBufferImpl_Injected(m.m_CachedPtr, s), out count, out stride);
        static byte[] ReadIb(Mesh m, out int count, out int stride) => ReadNative(Mesh.GetIndexBufferImpl_Injected(m.m_CachedPtr), out count, out stride);

        static Il2CppSystem.Array A(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase a) => new Il2CppSystem.Array(a.Pointer);
        static byte[] B(Il2CppStructArray<byte> a, int at, int n) { var r = new byte[n]; for (int i = 0; i < n; i++) r[i] = a[at + i]; return r; }

        static readonly int sT_gpu_copy__readable_ = Atsuko.Gore.Steps.Id("gpu copy (readable)");
        internal static Mesh Readable(Mesh m)
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (m == null) return null;
            if (m.isReadable) return m;
            if (clones.TryGetValue(m.Pointer, out var c) && c != null) return c;
            if (failed.Contains(m.Pointer)) return null;
            var t0 = Time.realtimeSinceStartupAsDouble;
            try
            {
                c = Build(m);
                Ms += (Time.realtimeSinceStartupAsDouble - t0) * 1000;
                if (c == null) { failed.Add(m.Pointer); Failed++; return null; }
                clones[m.Pointer] = c; gameOf[c.Pointer] = m; Made++;
                if (Made <= 8) Plugin.Detail($"[Gore] GPU copy of '{m.name}': {m.vertexCount} verts in {(Time.realtimeSinceStartupAsDouble - t0) * 1000:0.0} ms");
                return c;
            }
            catch (Exception e)
            {
                failed.Add(m.Pointer); Failed++;
                if (Failed <= 5) Plugin.Log.LogWarning($"[Gore] GPU copy of '{m.name}' failed: {e.Message}");
                return null;
            }
        } finally { Atsuko.Gore.Steps.Add(sT_gpu_copy__readable_, __st0); } }

        static Mesh Build(Mesh m)
        {
            if (!ReadOk) return null;
            int n = m.vertexCount;
            var attrs = m.GetVertexAttributes();
            if (m.blendShapeCount > 0) { if (Failed < 5) Plugin.Log.LogInfo($"[Gore] GPU copy of '{m.name}' skipped: {m.blendShapeCount} blend shapes (their buffer cannot be read)"); return null; }
            bool skinned = m.HasVertexAttribute(VertexAttribute.BlendIndices);
            var c = new Mesh { name = m.name + " (readable)" };
            c.indexFormat = m.indexFormat;
            c.SetVertexBufferParams(n, attrs);
            for (int s = 0; s < m.vertexBufferCount; s++)
            {
                if (m.GetVertexBufferStride(s) <= 0) continue;
                var bytes = ReadVb(m, s, out int cnt, out int st);
                if (cnt < n) { UnityEngine.Object.Destroy(c); if (Failed < 5) Plugin.Log.LogWarning($"[Gore] GPU copy of '{m.name}': stream {s} has {cnt} of {n} vertices"); return null; }
                var ia = Atsuko.BloodFlow.Spt5.Scratch<byte>.Fill<byte>(new ReadOnlySpan<byte>(bytes, 0, n * st));
                c.SetVertexBufferData(ia, 0, 0, n * st, s, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            }
            {
                var bytes = ReadIb(m, out int cnt, out int st);
                const MeshUpdateFlags f = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices;
                c.SetIndexBufferParams(cnt, st == 2 ? IndexFormat.UInt16 : IndexFormat.UInt32);
                if (st == 2) { var ia = Atsuko.BloodFlow.Spt5.Scratch<ushort>.Fill<ushort>(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, ushort>(new ReadOnlySpan<byte>(bytes, 0, cnt * 2))); c.SetIndexBufferData(ia, 0, 0, cnt, f); }
                else { var ia = Atsuko.BloodFlow.Spt5.Scratch<int>.Fill<int>(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(new ReadOnlySpan<byte>(bytes, 0, cnt * 4))); c.SetIndexBufferData(ia, 0, 0, cnt, f); }
            }
            c.subMeshCount = m.subMeshCount;
            for (int i = 0; i < m.subMeshCount; i++) c.SetSubMesh(i, m.GetSubMesh(i), MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            try { c.bindposes = m.bindposes; } catch (Exception e) { if (Failed < 5) Plugin.Log.LogWarning($"[Gore] GPU copy of '{m.name}': bind poses not copied: {e.Message}"); }
            c.bounds = m.bounds;
            if (skinned && !c.HasBoneWeights()) { if (Failed < 5) Plugin.Log.LogWarning($"[Gore] GPU copy of '{m.name}': no bone weights came back, not used"); UnityEngine.Object.Destroy(c); return null; }
            if (!skinned && m.bindposeCount > 0) { if (Failed < 5) Plugin.Log.LogWarning($"[Gore] GPU copy of '{m.name}': skinned but the weights are not in its vertex streams, not used"); UnityEngine.Object.Destroy(c); return null; }
            return c;
        }

        internal static string Check(Mesh m, Mesh c)
        {
            try
            {
                var v = c.vertices; var bw = c.boneWeights;
                return $"copy '{c.name}' readable {c.isReadable} verts {v.Length} tris {c.triangles.Length / 3} (orig idx {m.GetIndexCount(0)}+) boneWeights {bw.Length} bindposes {c.bindposes.Length} first {(v.Length > 0 ? v[0].ToString() : "-")} bounds now {c.bounds.center}";
            }
            catch (Exception e) { return "copy check ERR " + e.Message; }
        }
    }
}
