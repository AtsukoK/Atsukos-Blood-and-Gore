using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    internal sealed class OwnedMesh : MonoBehaviour
    {
        public OwnedMesh(System.IntPtr p) : base(p) { }
        readonly List<Object> objs = new List<Object>(2);
        internal static readonly HashSet<Material> FleshMade = new HashSet<Material>(Atsuko.BloodFlow.Spt5.PtrEq<Material>.I);
        internal static int Freed;

        internal static bool Owns(GameObject g, Object o)
        {
            var c = g != null ? g.GetComponent<OwnedMesh>() : null;
            return c != null && c.objs.Contains(o);
        }
        internal static void Own(GameObject g, Object o)
        {
            if (g == null || o == null) return;
            var c = g.GetComponent<OwnedMesh>() ?? g.AddComponent<OwnedMesh>();
            if (!c.objs.Contains(o)) c.objs.Add(o);
        }
        internal static void OwnRenderer(GameObject g)
        {
            if (g == null) return;
            var mf = g.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Own(g, mf.sharedMesh);
            var r = g.GetComponent<Renderer>();
            if (r != null) foreach (var m in r.sharedMaterials) if (m != null && FleshMade.Contains(m)) Own(g, m);
        }
        void OnDestroy()
        {
            foreach (var o in objs)
            {
                if (o == null) continue;
                if (o.As<Material>() is Material m) FleshMade.Remove(m);
                Destroy(o); Freed++;
            }
            objs.Clear();
        }
    }
}
