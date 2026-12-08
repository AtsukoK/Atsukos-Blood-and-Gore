using UnityEngine;

namespace Atsuko.BloodFlow
{
    // Which atlas cell a splat uses and how big its box is (the plugin's World and the Unity preview both use this; the cells come
    // from tools/make_splat_atlas2.py, SplatCells.cs).
    //   kind: 0 = by stretch (round / blob square on, slash glancing), 1 = radial burst, 2 = mist (r = its reach)
    // r: round / blob / burst = the main blob's radius; slash = the head's half width; mist = how far the spray reaches (m)
    public static class SplatPick
    {
        static int Pick(int[] list, float a) => list[Mathf.Min(list.Length - 1, (int)(a * list.Length))];

        public static void Box(Vector3 p, Vector3 along, float r, float st, float a, float b, float m, int kind, out Vector3 c, out float hx, out float hz, out Vector4 d3)
        {
            int cell; float turn, cellM;
            float a2 = Mathf.Repeat(a * 7.31f + b * 3.17f, 1f);
            if (kind == 2)
            {
                cell = Pick(SplatCells.Mist, a);
                cellM = r / 0.45f;
                hx = cellM * 0.5f; hz = hx * (1f + (st - 1f) * 0.4f); c = p;
                turn = b * 6.2832f;
            }
            else if (kind == 1)
            {
                cell = Pick(SplatCells.Burst, a);
                cellM = r / Mathf.Max(0.05f, SplatCells.Size[cell]);
                hx = cellM * 0.5f; hz = hx * (1f + (st - 1f) * 0.5f); c = p;
                turn = st < 1.3f ? b * 6.2832f : (b - 0.5f) * 0.8f;
            }
            else if (st < 2.2f)
            {
                // square on: a round drop; a big one sometimes an irregular blob
                cell = r > 0.02f && a2 < 0.3f ? Pick(SplatCells.Blob, a) : Pick(SplatCells.Round, a);
                cellM = r / Mathf.Max(0.05f, SplatCells.Size[cell]);
                hx = cellM * 0.5f; hz = hx * (1f + (st - 1f) * 0.6f); c = p;
                turn = st < 1.15f ? b * 6.2832f : (b - 0.5f) * 0.6f;
            }
            else
            {
                cell = Pick(SplatCells.Slash, a);
                cellM = r / Mathf.Max(0.01f, SplatCells.Size[cell]);
                float kk = Mathf.Clamp((st - 1f) / 6f, 0.3f, 1.2f);
                hx = cellM * 0.5f; hz = cellM * kk * 0.5f;
                c = p + along * (0.3f * cellM * kk);
                turn = (b - 0.5f) * 0.25f;
            }
            d3 = new Vector4(cell, turn, m < 0.5f ? -1f : 1f, 0f);
        }
    }
}
