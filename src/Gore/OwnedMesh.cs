using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.79 (perf / memory): meshes this mod makes at run time (falling limb pieces, hole bowls, baked copies of flying gear) are
    // assets: destroying their GameObject does not free them, so they piled up over a raid. This frees the mesh with its object.
    internal sealed class OwnedMesh : MonoBehaviour
    {
        Mesh m;
        internal static void Own(GameObject g, Mesh mesh)
        {
            if (g == null || mesh == null) return;
            g.AddComponent<OwnedMesh>().m = mesh;
        }
        void OnDestroy() { if (m != null) Destroy(m); }
    }
}
