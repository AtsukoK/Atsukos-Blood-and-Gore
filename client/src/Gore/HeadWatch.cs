using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class HeadWatch
    {
        static Transform head; static float until, from; static int watches, lines; static int startFrame;
        static readonly Dictionary<int, string> last = new Dictionary<int, string>();
        static readonly HashSet<int> seen = new HashSet<int>();

        internal static bool On = false;
        internal static void Start(Transform h)
        {
            if (!On || h == null || !(Atsuko.BloodFlow.Plugin.DetailLog?.Value ?? false) || watches >= 3) return;
            watches++; head = h; from = Time.unscaledTime; until = from + 6f; last.Clear(); lines = 0; startFrame = Time.frameCount;
            Plugin.Log.LogInfo($"[Gore] head watch {watches}: start frame {startFrame}, time scale {Time.timeScale:0.00}");
        }

        static string Sig(Renderer r)
        {
            var sb = new StringBuilder();
            sb.Append(r.gameObject.activeInHierarchy ? "act" : "INACT").Append(r.enabled ? " on" : " OFF").Append(r.forceRenderingOff ? " FORCEDOFF" : "").Append(r.isVisible ? " vis" : " notvis");
            Mesh m = r.As<SkinnedMeshRenderer>() is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
            sb.Append(" mesh=").Append(m == null ? "none" : m.name + "(" + m.vertexCount + "v id" + m.GetInstanceID() + ")");
            var mats = r.sharedMaterials;
            sb.Append(" mats=");
            for (int i = 0; i < mats.Length && i < 3; i++) sb.Append(mats[i] == null ? "null" : mats[i].name + "/" + (mats[i].shader != null ? mats[i].shader.name : "?")).Append(';');
            var lod = r.GetComponentInParent<LODGroup>(); if (lod != null) sb.Append(" lodgroup");
            return sb.ToString();
        }

        internal static void Tick()
        {
            if (head == null || until <= 0f) return;
            if (Time.unscaledTime > until) { Plugin.Log.LogInfo($"[Gore] head watch end ({lines} lines)"); until = 0f; head = null; return; }
            Vector3 hp = head.position; seen.Clear();
            foreach (var r in Object.FindObjectsOfType<Renderer>())
            {
                if (r == null || r.Is<ParticleSystemRenderer>() || r.Is<TrailRenderer>() || r.Is<LineRenderer>()) continue;
                if ((r.bounds.center - hp).sqrMagnitude > 0.35f * 0.35f) continue;
                int id = r.GetInstanceID(); seen.Add(id);
                string s = Sig(r);
                if (last.TryGetValue(id, out var o) && o == s) continue;
                last[id] = s;
                if (lines++ < 400) Plugin.Log.LogInfo($"[Gore] head watch f+{Time.frameCount - startFrame} t+{Time.unscaledTime - from:0.000}s: {Path(r.transform)} [{r.GetType().Name}] {s}");
            }
            var gone = new List<int>();
            foreach (var k in last.Keys) if (!seen.Contains(k)) gone.Add(k);
            foreach (var k in gone) { last.Remove(k); if (lines++ < 400) Plugin.Log.LogInfo($"[Gore] head watch f+{Time.frameCount - startFrame}: renderer {k} left / gone"); }
        }

        internal static void Note(string what)
        {
            if (head == null || until <= 0f || lines++ >= 400) return;
            Plugin.Log.LogInfo($"[Gore] head watch f+{Time.frameCount - startFrame} t+{Time.unscaledTime - from:0.000}s: EVENT {what}");
        }

        static string Path(Transform t)
        {
            string s = t.name; var p = t.parent;
            for (int i = 0; i < 3 && p != null; i++, p = p.parent) s = p.name + "/" + s;
            return s;
        }
    }
}
