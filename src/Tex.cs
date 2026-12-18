using System;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // The mod's own blood pictures, made in code when the first raid starts, in the colour of the game's own blood picture
    // (read back once, 64 x 64), so they fit whatever the game's (or HollywoodFX's) decal shader does with them.
    internal static class Tex
    {
        internal static Texture2D Stain, Pool, Drop, Run, Spatter, Blob, Needle;   // world: 2 x 2 sheets (Run, Blob: one picture)
        internal static Texture2D Entry, Exit, Dot, Soak;          // bodies
        internal static Texture2D FlatNormal;
        internal const int StainRows = 2, PoolRows = 2, DropRows = 1, RunRows = 4, SpatterRows = 2, NeedleRows = 5, BlobRows = 4;
        internal static bool WorldUsable, BodyUsable;              // false: the game's picture has no shape in its alpha - its own pictures are kept
        static bool worldMade, bodyMade;

        internal static void MakeWorld(Texture gameTex)
        {
            if (worldMade) return;
            worldMade = true;
            Color c = new Color(0.30f, 0.02f, 0.015f);
            WorldUsable = Sample(gameTex, "world blood", ref c);
            c = Vivid(c);
            // Every world sheet: columns = variants, rows = the same shapes drawn 1, 2, 4, 8, 16 x longer (along v). The game's decal
            // shader only draws square boxes right (a long box showed as a dot of its middle): a long decal is a square box with a
            // long picture in it (World.Put picks the row).
            Stain = Stretched(256, 2, StainRows, c, "stains", FromShape(256, 0, (u, v, s) => Splat(u, v, s, 0.24f, 0.75f, 10)));
            Pool = Stretched(256, 2, PoolRows, c, "pools", FromShape(256, 100, (u, v, s) => Splat(u, v, s, 0.40f, 0.25f, 0)));
            Drop = Stretched(64, 4, DropRows, c, "drops", FromShape(64, 200, (u, v, s) => Splat(u, v, s, 0.26f, 0.35f, 3)));
            Run = Stretched(256, 2, RunRows, c, "runs", FromShape(256, 300, RunShape));
            Spatter = Stretched(512, 2, SpatterRows, c, "spatter", v => SpatterTile(512, v == 0, 800 + v));
            // a pointed diamond with hollow sides: stretched along a drop's travel it becomes a sharp blade
            Needle = Stretched(256, 2, NeedleRows, c, "needles", FromShape(256, 1000, (u, v, s) =>
            {
                float x = Mathf.Abs(u - 0.5f) / 0.47f, y = Mathf.Abs(v - 0.5f) / 0.47f;
                float p = 0.62f + 0.25f * H(s, 1, 9);
                float d = Mathf.Pow(Mathf.Pow(x, p) + Mathf.Pow(y, p), 1f / p);
                d *= 1f + 0.08f * (N(u * 5f, v * 5f, s) - 0.5f);
                return new Vector2(0.8f + 0.25f * (N(u * 8f, v * 8f, s + 3) - 0.5f), Mathf.Clamp01((1f - d) / 0.12f));
            }));
            // a round blob with a wavy edge: stretched by its box into runs and smears, whichever way the shader turns it
            Blob = Stretched(256, 2, BlobRows, c, "blob", FromShape(256, 900, (u, v, s) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                float r = 0.43f + 0.04f * (Angular(u, v, s, 3f) - 0.5f) * 2f;
                return new Vector2(0.78f + 0.25f * (F(u * 6f, v * 6f, s + 1) - 0.5f) - 0.1f * Mathf.Clamp01(1f - d / r), Mathf.Clamp01((r - d) / 0.05f));
            }));
            FlatNormal = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "BloodFlow flat normal" };
            var px = new Color32[16];
            for (int i = 0; i < 16; i++) px[i] = new Color32(128, 128, 255, 255);
            FlatNormal.SetPixels32(px);
            FlatNormal.Apply(false, true);
        }

        internal static void MakeBody(Texture gameTex)
        {
            if (bodyMade) return;
            bodyMade = true;
            Color c = new Color(0.28f, 0.015f, 0.01f);
            BodyUsable = Sample(gameTex, "body blood", ref c);
            var ft = World.FleshTint();                      // 1.2.91.16: the dark flesh look darkens the painted wounds too
            c = new Color(c.r * ft.x, c.g * ft.y, c.b * ft.z, c.a);
            Entry = Make(128, 128, c, 400, (u, v, s) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                if (d < 0.07f) return new Vector2(0.12f, 1f);                       // the hole
                if (d < 0.15f) return new Vector2(0.45f, 1f);                       // its bruised rim
                var sp = Splat(u, v, s, 0.30f, 0.7f, 6);
                return new Vector2(0.9f * sp.x, sp.y * 0.9f);
            });
            Exit = Make(256, 256, c, 500, (u, v, s) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                float ragged = 0.11f + 0.05f * (Angular(u, v, s + 7, 5f) - 0.5f) * 2f;
                if (d < ragged) return new Vector2(0.15f, 1f);
                var sp = Splat(u, v, s, 0.36f, 0.9f, 14);
                return new Vector2(Mathf.Lerp(0.35f, 0.95f, Mathf.InverseLerp(ragged, 0.36f, d)) * sp.x, sp.y);
            });
            Dot = Make(64, 64, c, 600, (u, v, s) =>
            {
                float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f));
                return new Vector2(0.85f, Mathf.Clamp01((0.42f - d) / 0.12f));
            });
            Soak = Make(128, 128, c, 700, (u, v, s) =>
            {
                var sp = Splat(u, v, s, 0.40f, 0.35f, 0);
                return new Vector2(0.7f * sp.x, sp.y * 0.85f);
            });
        }

        // the game's hue, but bright enough: HollywoodFX's pictures average very dark (0.17), which the decal shader turned black
        static Color Vivid(Color c)
        {
            float m = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            if (m < 0.01f) c = new Color(0.5f, 0.03f, 0.02f);
            else c = c * (0.5f / m);
            c.g = Mathf.Min(c.g, 0.06f); c.b = Mathf.Min(c.b, 0.05f);
            c *= Plugin.Brightness.Value;
            c.a = 1f;
            Plugin.Detail($"[BloodFlow] own blood colour {c.r:F2} {c.g:F2} {c.b:F2}");
            return c;
        }

        // pictures are made again at the next raid (brightness changed)
        internal static void Remake() { worldMade = false; bodyMade = false; }

        // the mean colour where the game's picture has blood (weighted by alpha); false when its alpha is solid everywhere (a mask in
        // the colour channels instead: then its own pictures are kept, as the shader may read them differently)
        static bool Sample(Texture t, string what, ref Color c)
        {
            if (t == null) { Plugin.Log.LogWarning($"[BloodFlow] {what}: no game picture to match - own shapes in a default red"); return true; }
            RenderTexture rt = null, prev = RenderTexture.active;
            Texture2D tx = null;
            try
            {
                rt = RenderTexture.GetTemporary(64, 64, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                tx = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                tx.ReadPixels(new Rect(0, 0, 64, 64), 0, 0, false);
                tx.Apply(false);
                var px = tx.GetPixels32();
                double r = 0, g = 0, b = 0, w = 0, a = 0;
                foreach (var p in px)
                {
                    double al = p.a / 255.0;
                    a += al; w += al;
                    r += p.r / 255.0 * al; g += p.g / 255.0 * al; b += p.b / 255.0 * al;
                }
                double am = a / px.Length;
                Plugin.Detail($"[BloodFlow] {what} picture '{t.name}' {t.width}x{t.height}: mean alpha {am:F2}, colour {(w > 0 ? r / w : 0):F2} {(w > 0 ? g / w : 0):F2} {(w > 0 ? b / w : 0):F2}");
                if (am > 0.97 || w < 1e-3)
                {
                    Plugin.Log.LogWarning($"[BloodFlow] {what}: the game's picture has no shape in its alpha - its own pictures are kept for this");
                    return false;
                }
                c = new Color((float)(r / w), (float)(g / w), (float)(b / w), 1f);
                return true;
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[BloodFlow] {what}: reading the game's picture failed ({e.Message}) - default red"); return true; }
            finally
            {
                RenderTexture.active = prev;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (tx != null) UnityEngine.Object.Destroy(tx);
            }
        }

        // ---- shapes: (u, v, seed) -> (shade, alpha), u v in 0..1 ----

        static Vector2 Splat(float u, float v, int s, float radius, float rough, int satellites)
        {
            float du = u - 0.5f, dv = v - 0.5f, d = Mathf.Sqrt(du * du + dv * dv);
            float r = radius * (1f + rough * 0.5f * (Angular(u, v, s, 2.5f) - 0.5f) * 2f + rough * 0.25f * (Angular(u, v, s + 3, 7f) - 0.5f) * 2f);
            float a = Mathf.Clamp01((r - d) / 0.02f);
            for (int i = 0; i < satellites && a < 1f; i++)
            {
                float ang = H(i, 1, s) * Mathf.PI * 2f, dist = radius * (1.05f + 0.8f * H(i, 2, s)), sr = 0.012f + 0.03f * H(i, 3, s) * H(i, 4, s);
                if (dist + sr > 0.49f) dist = 0.49f - sr;
                float sx = 0.5f + Mathf.Cos(ang) * dist, sy = 0.5f + Mathf.Sin(ang) * dist;
                float sd = Mathf.Sqrt((u - sx) * (u - sx) + (v - sy) * (v - sy));
                a = Mathf.Max(a, Mathf.Clamp01((sr - sd) / 0.008f));
            }
            float shade = 0.82f + 0.3f * (F(u * 9f, v * 9f, s + 11) - 0.5f) - 0.12f * Mathf.Clamp01(1f - d / Mathf.Max(radius, 0.01f));
            return new Vector2(shade, a);
        }

        // a filled streak with wavy sides and round ends - the box it is drawn in gives the run its shape, whichever way the shader turns it
        static Vector2 RunShape(float u, float v, int s)
        {
            float hw = 0.40f + 0.07f * (N(v * 7f, 0.5f, s) - 0.5f) * 2f;
            const float cap = 0.08f;
            if (v < cap) hw *= Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((cap - v) / cap, 2f)));
            else if (v > 1f - cap) hw *= Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((v - 1f + cap) / cap, 2f)));
            float a = Mathf.Clamp01((hw - Mathf.Abs(u - 0.5f)) / 0.06f);
            return new Vector2(0.8f + 0.2f * (N(u * 4f, v * 20f, s + 5) - 0.5f), a);
        }

        // one tile of blood thrown from a hit: drops of all sizes, stretched outwards from the middle, thick in the middle, thinning out.
        // Heavy: a dense middle; else lighter.
        static (float[] a, float[] sh) SpatterTile(int tile, bool heavy, int seed)
        {
            int size = tile;
            var a = new float[size * size];
            var sh = new float[size * size];
            for (int i = 0; i < sh.Length; i++) sh[i] = 0.85f;
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            int ox = 0, oy = 0;
            float half = tile * 0.5f, cx = half, cy = half;
            if (heavy)
                for (int i = 0; i < 6; i++)
                {
                    float ang = R() * 6.2832f, dist = R() * half * 0.1f;
                    float rad = half * (0.03f + 0.04f * R());
                    Ellipse(a, sh, size, ox, oy, tile, cx + Mathf.Cos(ang) * dist, cy + Mathf.Sin(ang) * dist, rad * (1.5f + 2f * R()), rad, ang, 0.72f + 0.15f * R());
                }
            int n = heavy ? 320 : 220;
            for (int i = 0; i < n; i++)
            {
                float f = Mathf.Pow(R(), heavy ? 0.8f : 0.6f);              // 0 middle .. 1 edge
                float dist = f * half * 0.93f, ang = R() * 6.2832f;
                float px = cx + Mathf.Cos(ang) * dist, py = cy + Mathf.Sin(ang) * dist;
                float big = R(); big = big * big * big;
                float w = half * Mathf.Lerp(0.008f, 0.03f, big) * Mathf.Lerp(1.2f, 0.75f, f);
                float len = w * (1.8f + f * (2.5f + 5f * R()));
                float shade = 0.75f + 0.25f * R();
                Ellipse(a, sh, size, ox, oy, tile, px, py, len, w, ang + (R() - 0.5f) * 0.15f, shade);
                if (R() < 0.5f)
                {
                    float k = len * 0.8f;
                    Ellipse(a, sh, size, ox, oy, tile, px + Mathf.Cos(ang) * k, py + Mathf.Sin(ang) * k, w * 1.5f, w * 1.3f, ang, shade);
                }
            }
            for (int i = 0; i < (heavy ? 90 : 40); i++)
            {
                float dist = Mathf.Pow(R(), 1.5f) * half * 0.6f, ang = R() * 6.2832f;
                float w = half * 0.008f * (0.6f + R());
                Ellipse(a, sh, size, ox, oy, tile, cx + Mathf.Cos(ang) * dist, cy + Mathf.Sin(ang) * dist, w, w, ang, 0.9f);
            }
            return (a, sh);
        }

        static Func<int, (float[] a, float[] sh)> FromShape(int tile, int seed, Func<float, float, int, Vector2> shape) => v =>
        {
            var a = new float[tile * tile]; var sh = new float[tile * tile];
            for (int y = 0; y < tile; y++)
                for (int x = 0; x < tile; x++)
                {
                    var r = shape((x + 0.5f) / tile, (y + 0.5f) / tile, seed + v);
                    a[y * tile + x] = Mathf.Clamp01(r.y); sh[y * tile + x] = r.x;
                }
            return (a, sh);
        };

        // variants across, rows = the base tile squeezed 2^row x in u (so it is that much longer than wide along v)
        static Texture2D Stretched(int tile, int variants, int rows, Color c, string name, Func<int, (float[] a, float[] sh)> baseTile)
        {
            int w = tile * variants, h = tile * rows;
            var px = new Color32[w * h];
            for (int v = 0; v < variants; v++)
            {
                var (ba, bs) = baseTile(v);
                for (int r = 0; r < rows; r++)
                {
                    float A = 1 << r;
                    for (int x = 0; x < tile; x++)
                    {
                        float u0 = 0.5f + ((float)x / tile - 0.5f) * A, u1 = 0.5f + ((float)(x + 1) / tile - 0.5f) * A;
                        int s0 = Mathf.FloorToInt(u0 * tile), s1 = Mathf.CeilToInt(u1 * tile) - 1;
                        int count = Mathf.Max(1, s1 - s0 + 1);
                        for (int y = 0; y < tile; y++)
                        {
                            float sa = 0f, ss = 0f;
                            for (int sx = s0; sx <= s1; sx++)
                            {
                                if (sx < 0 || sx >= tile) continue;
                                int i = y * tile + sx;
                                sa += ba[i]; ss += bs[i] * ba[i];
                            }
                            float al = sa / count, shade = sa > 1e-4f ? ss / sa : 0.8f;
                            px[(r * tile + y) * w + v * tile + x] = Pixel(c, new Vector2(shade, al));
                        }
                    }
                }
            }
            return Finish(w, h, px, "BloodFlow " + name);
        }

        // a soft ellipse into the alpha / shade buffers, kept inside its tile
        static void Ellipse(float[] a, float[] sh, int size, int ox, int oy, int tile, float cx, float cy, float len, float wid, float ang, float shade)
        {
            len = Mathf.Max(len, 0.7f); wid = Mathf.Max(wid, 0.7f);
            float co = Mathf.Cos(ang), si = Mathf.Sin(ang), r = len + 2f;
            int x0 = Mathf.Max(ox + 1, Mathf.FloorToInt(cx - r)), x1 = Mathf.Min(ox + tile - 2, Mathf.CeilToInt(cx + r));
            int y0 = Mathf.Max(oy + 1, Mathf.FloorToInt(cy - r)), y1 = Mathf.Min(oy + tile - 2, Mathf.CeilToInt(cy + r));
            float soft = 1.2f / wid;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                    float al = (dx * co + dy * si) / len, ac = (-dx * si + dy * co) / wid;
                    float d = Mathf.Sqrt(al * al + ac * ac);
                    float v = Mathf.Clamp01((1f - d) / soft);
                    if (v <= 0f) continue;
                    int i = y * size + x;
                    if (v > a[i]) { a[i] = v; sh[i] = shade; }
                }
        }

        static Texture2D Sheet(int tile, Color c, int seed, Func<float, float, int, Vector2> shape)
        {
            int size = tile * 2;
            var px = new Color32[size * size];
            for (int ty = 0; ty < 2; ty++)
                for (int tx = 0; tx < 2; tx++)
                {
                    int s = seed + ty * 2 + tx;
                    for (int y = 0; y < tile; y++)
                        for (int x = 0; x < tile; x++)
                            px[(ty * tile + y) * size + tx * tile + x] = Pixel(c, shape((x + 0.5f) / tile, (y + 0.5f) / tile, s));
                }
            return Finish(size, size, px, "BloodFlow sheet " + seed);
        }

        static Texture2D Make(int w, int h, Color c, int seed, Func<float, float, int, Vector2> shape)
        {
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = Pixel(c, shape((x + 0.5f) / w, (y + 0.5f) / h, seed));
            return Finish(w, h, px, "BloodFlow " + seed);
        }

        static Color32 Pixel(Color c, Vector2 sa)
        {
            float k = Mathf.Clamp(sa.x, 0f, 1.4f), a = Mathf.Clamp01(sa.y);
            return new Color32((byte)(Mathf.Clamp01(c.r * k) * 255f), (byte)(Mathf.Clamp01(c.g * k) * 255f), (byte)(Mathf.Clamp01(c.b * k) * 255f), (byte)(a * 255f));
        }

        static Texture2D Finish(int w, int h, Color32[] px, string name)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            t.SetPixels32(px);
            t.Apply(true, true);   // mipmaps, then let go of the CPU copy
            return t;
        }

        // ---- noise ----

        static float H(int x, int y, int s)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + s * 1442695041);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        static float N(float x, float y, int s)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(H(xi, yi, s), H(xi + 1, yi, s), fx), Mathf.Lerp(H(xi, yi + 1, s), H(xi + 1, yi + 1, s), fx), fy);
        }

        static float F(float x, float y, int s)
        {
            return 0.5f * N(x, y, s) + 0.3f * N(x * 2.1f, y * 2.1f, s + 1) + 0.2f * N(x * 4.3f, y * 4.3f, s + 2);
        }

        // noise round the centre: the same at angle 0 and 2 pi, so the outline closes
        static float Angular(float u, float v, int s, float freq)
        {
            float ang = Mathf.Atan2(v - 0.5f, u - 0.5f);
            return F(Mathf.Cos(ang) * freq + 20f, Mathf.Sin(ang) * freq + 20f, s);
        }
    }
}
