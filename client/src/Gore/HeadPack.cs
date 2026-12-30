using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atsuko.Gore
{
    internal sealed class HeadPack
    {
        [StructLayout(LayoutKind.Sequential)]
        struct V { public Vector3 P, N; public Vector4 T; public Color C; public Vector2 UV; public Vector3 Rest; }
        static readonly VertexAttributeDescriptor[] layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord1, VertexAttributeFormat.Float32, 3),
        };
        V[] verts; int[] idx; int[] start = new int[HeadShape.Inner.Subs], count = new int[HeadShape.Inner.Subs]; Bounds bounds; int n, ni;
        internal static int Used, Failed; internal static bool Raw = false;

        internal static HeadPack Make(HeadShape.Inner o)
        {
            int n = o.V.Count;
            if (n == 0 || o.N.Count != n || o.Tan.Count != n || o.UV.Count != n || o.Rest.Count != n || o.Col.Count != n) return null;
            var p = new HeadPack { n = n, verts = new V[n] };
            Vector3 lo = o.V[0], hi = o.V[0];
            for (int i = 0; i < n; i++)
            {
                var v = o.V[i]; lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v);
                p.verts[i] = new V { P = v, N = o.N[i], T = o.Tan[i], C = o.Col[i], UV = o.UV[i], Rest = o.Rest[i] };
            }
            p.bounds = new Bounds((lo + hi) * 0.5f, hi - lo);
            int all = 0; for (int s = 0; s < HeadShape.Inner.Subs; s++) all += o.T[s].Count;
            p.idx = new int[all]; p.ni = all;
            int at = 0;
            for (int s = 0; s < HeadShape.Inner.Subs; s++) { p.start[s] = at; p.count[s] = o.T[s].Count; o.T[s].CopyTo(p.idx, at); at += o.T[s].Count; }
            return p;
        }

        internal bool Fill(Mesh m)
        {
            if (!Raw) return false;
            try
            {
                const MeshUpdateFlags f = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
                m.Clear();
                m.SetVertexBufferParams(n, layout);
                unsafe { fixed (V* vp = verts) m.InternalSetVertexBufferData(0, (System.IntPtr)vp, 0, 0, n, sizeof(V), f); }
                m.SetIndexBufferParams(ni, IndexFormat.UInt32);
                unsafe { fixed (int* ip = idx) m.InternalSetIndexBufferData((System.IntPtr)ip, 0, 0, ni, 4, f); }
                m.subMeshCount = HeadShape.Inner.Subs;
                for (int s = 0; s < HeadShape.Inner.Subs; s++)
                    m.SetSubMesh(s, new SubMeshDescriptor(start[s], count[s], MeshTopology.Triangles) { firstVertex = 0, vertexCount = n, bounds = bounds }, f);
                m.bounds = bounds;
                Used++;
                return true;
            }
            catch (Exception e) { if (Failed++ < 5) Plugin.Log.LogWarning("[Gore] packed head inside: " + e.Message + " (written the old way)"); return false; }
        }
    }
}
