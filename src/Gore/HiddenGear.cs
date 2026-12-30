using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class HiddenGear
    {
        static readonly List<(Renderer r, Transform body)> list = new List<(Renderer, Transform)>();
        static float next;

        internal static void Hide(Renderer r, Transform body)
        {
            if (r == null) return;
            r.forceRenderingOff = true;
            list.Add((r, body));
        }

        internal static bool Has(Renderer r)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].r == r) return true;
            return false;
        }

        internal static void Tick()
        {
            if (list.Count == 0 || Time.time < next) return;
            next = Time.time + 0.5f;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var (r, body) = list[i];
                if (r == null) { list.RemoveAt(i); continue; }
                if (body == null || !body.gameObject.activeInHierarchy || !r.transform.IsChildOf(body))
                {
                    r.forceRenderingOff = false;
                    list.RemoveAt(i);
                }
            }
        }
    }
}
