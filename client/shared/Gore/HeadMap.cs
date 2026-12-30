using UnityEngine;

namespace Atsuko.Gore
{
    public static class HeadMap
    {
        public static bool Fit(GameObject model, out Matrix4x4 toCore)
        {
            toCore = Matrix4x4.identity;
            foreach (Transform t in Atsuko.BloodFlow.Spt5.Kids(model.transform))
            {
                var mf = t.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                var m = mf.sharedMesh;
                var v = m.vertices; var u0 = new System.Collections.Generic.List<Vector2>(); var u1 = new System.Collections.Generic.List<Vector2>();
                m.GetUVs(0, u0); m.GetUVs(1, u1);
                if (u0.Count != v.Length || u1.Count != v.Length || v.Length < 8) continue;
                var local = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
                var ata = new double[4, 4]; var atb = new double[4, 3];
                for (int i = 0; i < v.Length; i++)
                {
                    Vector3 r = local.MultiplyPoint3x4(v[i]);
                    double[] a = { r.x, r.y, r.z, 1 };
                    double[] c = { u0[i].x, u0[i].y, u1[i].x };
                    for (int j = 0; j < 4; j++)
                    {
                        for (int k = 0; k < 4; k++) ata[j, k] += a[j] * a[k];
                        for (int k = 0; k < 3; k++) atb[j, k] += a[j] * c[k];
                    }
                }
                var x = Solve(ata, atb);
                if (x == null) continue;
                for (int row = 0; row < 3; row++)
                    for (int col = 0; col < 4; col++) toCore[row, col] = (float)x[col, row];
                toCore[3, 0] = 0; toCore[3, 1] = 0; toCore[3, 2] = 0; toCore[3, 3] = 1;
                return true;
            }
            return false;
        }

        static double[,] Solve(double[,] a, double[,] b)
        {
            var m = new double[4, 7];
            for (int i = 0; i < 4; i++) { for (int j = 0; j < 4; j++) m[i, j] = a[i, j]; for (int j = 0; j < 3; j++) m[i, 4 + j] = b[i, j]; }
            for (int c = 0; c < 4; c++)
            {
                int p = c; for (int r = c + 1; r < 4; r++) if (System.Math.Abs(m[r, c]) > System.Math.Abs(m[p, c])) p = r;
                if (System.Math.Abs(m[p, c]) < 1e-14) return null;
                if (p != c) for (int j = 0; j < 7; j++) { var tmp = m[c, j]; m[c, j] = m[p, j]; m[p, j] = tmp; }
                double d = m[c, c]; for (int j = 0; j < 7; j++) m[c, j] /= d;
                for (int r = 0; r < 4; r++)
                {
                    if (r == c) continue;
                    double f = m[r, c]; if (f == 0) continue;
                    for (int j = 0; j < 7; j++) m[r, j] -= f * m[c, j];
                }
            }
            var x = new double[4, 3];
            for (int i = 0; i < 4; i++) for (int j = 0; j < 3; j++) x[i, j] = m[i, 4 + j];
            return x;
        }
    }
}
