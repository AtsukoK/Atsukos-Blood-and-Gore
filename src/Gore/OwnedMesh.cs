using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.79 (perf / memory): meshes this mod makes at run time (falling limb pieces, hole bowls, baked copies of flying gear) are
    // assets: destroying their GameObject does not free them, so they piled up over a raid. This frees the mesh with its object.
    // 1.2.84 (user's PC, 2026-12-17: 35 GB used after 2 h, 408 bodies cleaned up): also the insides (torso / limb / head meat, stumps,
    // head chunks) and their own flesh materials, so a body that is deleted takes all of it with it.
    internal sealed class OwnedMesh : MonoBehaviour
    {
        readonly List<Object> objs = new List<Object>(2);
        // every material Cutter.FleshMat made: one per object, never shared, so it can go with that object
        internal static readonly HashSet<Material> FleshMade = new HashSet<Material>();
        internal static int Freed;

        internal static bool Owns(GameObject g, Object o)   // 1.2.91.37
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
        // the object's own mesh (made here) and the flesh materials on it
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
                if (o is Material m) FleshMade.Remove(m);
                Destroy(o); Freed++;
            }
            objs.Clear();
        }
    }
}
