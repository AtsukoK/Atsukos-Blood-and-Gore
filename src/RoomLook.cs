using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using Diz.DependencyManager;
using Diz.Resources;
using EFT;
using EFT.Ballistics;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class RoomLook
    {
        const string Dir = "assets/content/location_objects/00_hideout/prefabs/customization/", AsRoom = "As the room", Plain = "Plain";
        sealed class Look { public string Name, Bundle, Mat, Tex; public float Tile; public MaterialType Hit; }
        sealed class Room { public string Name, Wall, Floor, Ceiling; public float Light; public Color Tint; }
        static Look L(string name, string bundle, string mat, float tile, string tex = "", MaterialType hit = MaterialType.Concrete) => new Look { Name = name, Bundle = Dir + bundle + ".bundle", Mat = mat, Tile = tile, Tex = tex, Hit = hit };

        static readonly Look[] walls =
        {
            L("Labs white paint", "ceilings/ceiling_loft", "City_plaster_white", 2.4f),
            L("Clean light concrete", "walls/wall_prestige_01", "City_Concrete_Panels_04_gray", 2.4f),
            L("Factory stained concrete", "walls/wall_street", "City_Concrete_Damaged_Factory", 2.4f),
            L("Factory brick", "walls/wall_labyrinth", "Factory_Brick_wall_VP", 1.8f, "0", MaterialType.Stone),
            L("Half green paint", "walls/wall_default", "test_wall", 3.6f),
            L("Half blue paint", "walls/wall_blue", "Wall_blue", 3.6f),
            L("Concrete slabs", "walls/wall_concrete", "Train_Concrete_Slab_sdvpbeka", 2.4f),
            L("Old wallpaper", "walls/wall_wallpaper", "City_wallpaper_base_36", 3.6f),
        };
        static readonly Look[] floors =
        {
            L("Labs clean concrete", "floors/floor_concrete", "Autoservice_Concrete_Rough", 2.4f),
            L("Labs concrete slabs", "floors/floor_concrete", "arena_equator_concrete_01", 3f),
            L("Factory old tiles", "floors/floor_street", "City_tiles_communal_factory", 1.8f, "", MaterialType.Tile),
            L("Factory dusty floor", "floors/floor_labyrinth", "Labyrinth_Conrete_VP", 2.4f, "1"),
            L("Rough concrete", "floors/floor_labyrinth", "Labyrinth_Conrete_VP", 2f, "2"),
            L("Checkered tiles", "floors/floor_tile", "City_Dirty_Tile_upd", 1.8f, "", MaterialType.Tile),
            L("Wood boards", "floors/floor_loft", "arena_equator_wood_floor_03", 2f, "", MaterialType.WoodThick),
        };
        static readonly Look[] ceilings =
        {
            L("White paint", "ceilings/ceiling_loft", "City_plaster_white", 2.4f),
            L("Clean ceiling panels", "ceilings/ceiling_prestige", "shopping_mall_roof_armstrong", 3.6f, "", MaterialType.Cardboard),
            L("Rusty ceiling panels", "ceilings/ceiling_concrete", "City_Factory_Armstrong_Old", 2.4f, "", MaterialType.Cardboard),
            L("Concrete slabs", "walls/wall_concrete", "Train_Concrete_Slab_sdvpbeka", 2.4f),
        };
        static readonly Room[] rooms =
        {
            new Room { Name = Plain, Wall = Plain, Floor = Plain, Ceiling = Plain, Light = 1f, Tint = Color.white },
            new Room { Name = "Labs", Wall = "Labs white paint", Floor = "Labs clean concrete", Ceiling = "Clean ceiling panels", Light = 0.8f, Tint = new Color(0.94f, 0.98f, 1.06f) },
            new Room { Name = "Factory hallway", Wall = "Factory stained concrete", Floor = "Factory old tiles", Ceiling = "Rusty ceiling panels", Light = 1f, Tint = new Color(1f, 0.92f, 0.8f) },
            new Room { Name = "Factory brick", Wall = "Factory brick", Floor = "Rough concrete", Ceiling = "Concrete slabs", Light = 1f, Tint = new Color(1f, 0.95f, 0.87f) },
            new Room { Name = "Bunker", Wall = "Concrete slabs", Floor = "Factory dusty floor", Ceiling = "Concrete slabs", Light = 0.85f, Tint = new Color(1f, 0.96f, 0.88f) },
            new Room { Name = "Apartment", Wall = "Old wallpaper", Floor = "Wood boards", Ceiling = "White paint", Light = 0.8f, Tint = new Color(1f, 0.95f, 0.86f) },
        };
        internal static readonly string[] RoomNames = rooms.Select(r => r.Name).ToArray();
        static string[] Names(Look[] l) => new[] { AsRoom, Plain }.Concat(l.Select(x => x.Name)).ToArray();
        internal static readonly string[] WallNames = Names(walls), FloorNames = Names(floors), CeilingNames = Names(ceilings);

        sealed class Box { public Renderer R; public MeshFilter F; public Transform T; public int Kind; public Material Own; public Mesh M; public Vector3 At, Size; public float Tile; public BallisticCollider Hit; }
        static readonly List<Box> boxes = new List<Box>();
        static readonly List<(Light l, float i, Color c)> lights = new List<(Light, float, Color)>();
        static string lightKey = "";

        internal static void Add(GameObject go, Material own)
        {
            var r = go.GetComponent<Renderer>(); var f = go.GetComponent<MeshFilter>(); if (r == null || f == null) return;
            boxes.Add(new Box { R = r, F = f, T = go.transform, Own = own, Kind = go.name == "floor" ? 1 : go.name == "ceiling" ? 2 : 0 });
        }
        internal static void Add(Light l) => lights.Add((l, l.intensity, l.color));

        internal static void Reset()
        {
            foreach (var b in boxes) if (b.M != null) UnityEngine.Object.Destroy(b.M);
            Holes(true);
            boxes.Clear(); lights.Clear(); lightKey = "";
            foreach (var m in made.Values) if (m != null) UnityEngine.Object.Destroy(m);
            made.Clear(); failed.Clear();
            foreach (var t in tokens.Values) try { t.Release(); } catch { }
            tokens.Clear();
        }

        static Look Find(int kind, string own, Room room)
        {
            string n = own == AsRoom || string.IsNullOrEmpty(own) ? (kind == 1 ? room.Floor : kind == 2 ? room.Ceiling : room.Wall) : own;
            return (kind == 1 ? floors : kind == 2 ? ceilings : walls).FirstOrDefault(x => x.Name == n);
        }

        internal static void Tick()
        {
            if (boxes.Count == 0 || Plugin.RangeRoom == null) return;
            var room = rooms.FirstOrDefault(r => r.Name == (Test ?? Plugin.RangeRoom.Value)) ?? rooms[0];
            bool own = Test == null;
            Look w = Find(0, own ? Plugin.RangeWalls.Value : AsRoom, room), f = Find(1, own ? Plugin.RangeFloor.Value : AsRoom, room), c = Find(2, own ? Plugin.RangeCeiling.Value : AsRoom, room);
            Material wm = Get(w), fm = Get(f), cm = Get(c);
            foreach (var b in boxes)
            {
                if (b.R == null) continue;
                var look = b.Kind == 1 ? f : b.Kind == 2 ? c : w; Surface(b, look); var m = b.Kind == 1 ? fm : b.Kind == 2 ? cm : wm;
                var use = m != null ? m : b.Own; if (use != null && b.R.sharedMaterial != use) b.R.sharedMaterial = use;
                if (m == null || !b.R.gameObject.activeSelf) continue;
                Vector3 at = b.T.localPosition, size = b.T.localScale;
                if (b.M != null && b.Tile == look.Tile && b.At == at && b.Size == size) continue;
                b.At = at; b.Size = size; b.Tile = look.Tile; Shape(b);
            }
            if (lightKey != room.Name)
            {
                lightKey = room.Name;
                foreach (var (l, i, col) in lights) if (l != null) { l.intensity = i * room.Light; l.color = col * room.Tint; }
            }
        }

        internal static string Test;
        static void Surface(Box b, Look look)
        {
            bool on = Plugin.RangeImpacts == null || Plugin.RangeImpacts.Value;
            if (!on) { if (b.Hit != null) { UnityEngine.Object.Destroy(b.Hit); b.Hit = null; } return; }
            var type = look != null ? look.Hit : MaterialType.Concrete;
            if (b.Hit == null) b.Hit = b.R.gameObject.AddComponent<BallisticCollider>();
            else if (b.Hit.TypeOfMaterial == type) return;
            b.Hit.TypeOfMaterial = type; b.Hit.Associate(type);
        }

        static readonly HarmonyLib.AccessTools.FieldRef<DeferredDecals.DeferredDecalRenderer, List<DynamicDeferredDecalRenderer>> fHoles = Ref<List<DynamicDeferredDecalRenderer>>("_dynamicDecals");
        static readonly HarmonyLib.AccessTools.FieldRef<DeferredDecals.DeferredDecalRenderer, Transform> fHome = Ref<Transform>("_dynamicDecalsParent");
        static HarmonyLib.AccessTools.FieldRef<DeferredDecals.DeferredDecalRenderer, T> Ref<T>(string n)
        { try { return HarmonyLib.AccessTools.FieldRefAccess<DeferredDecals.DeferredDecalRenderer, T>(n); } catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test room holes: " + e.Message); return null; } }
        internal static int Holes(bool clear)
        {
            int n = 0;
            try
            {
                var fx = Singleton<Systems.Effects.Effects>.Instantiated ? Singleton<Systems.Effects.Effects>.Instance : null;
                var d = fx != null ? fx.DeferredDecals : null; if (d == null || fHoles == null || fHome == null || boxes.Count == 0) return 0;
                var list = fHoles(d); var home = fHome(d); if (list == null) return 0;
                foreach (var h in list)
                {
                    if (h == null || h.TransformHelper == null) continue;
                    var on = h.TransformHelper.parent; if (on == null || on == home) continue;
                    bool ours = false; foreach (var b in boxes) if (b.T == on) { ours = true; break; }
                    if (!ours) continue;
                    n++; if (!clear) continue;
                    h.enabled = false; h.TransformHelper.SetParent(home, true);
                }
                if (clear && n > 0) d.MakeDynamicBufferDirty();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] test room holes: " + e.Message); }
            return n;
        }

        static void Shape(Box b)
        {
            if (b.M == null) { b.M = new Mesh { name = "Blood & Gore room box" }; }
            var P = new Vector3[24]; var N = new Vector3[24]; var T = new Vector4[24]; var U = new Vector2[24]; var I = new int[36];
            var dirs = new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            for (int s = 0; s < 6; s++)
            {
                Vector3 n = dirs[s], v = Mathf.Abs(n.y) > 0.5f ? Vector3.forward : Vector3.up, u = Vector3.Cross(n, v); int o = s * 4;
                P[o] = (n - u - v) * 0.5f; P[o + 1] = (n - u + v) * 0.5f; P[o + 2] = (n + u + v) * 0.5f; P[o + 3] = (n + u - v) * 0.5f;
                for (int k = 0; k < 4; k++)
                {
                    var at = b.At + Vector3.Scale(P[o + k], b.Size);
                    N[o + k] = n; T[o + k] = new Vector4(u.x, u.y, u.z, -1f); U[o + k] = new Vector2(Vector3.Dot(at, u), Vector3.Dot(at, v)) / b.Tile;
                }
                int t = s * 6; I[t] = o; I[t + 1] = o + 1; I[t + 2] = o + 2; I[t + 3] = o; I[t + 4] = o + 2; I[t + 5] = o + 3;
            }
            b.M.Clear(); b.M.vertices = P; b.M.normals = N; b.M.tangents = T; b.M.uv = U; b.M.triangles = I; b.M.RecalculateBounds();
            b.F.sharedMesh = b.M;
        }

        static readonly Look basic = L("basic", "ceilings/ceiling_loft", "City_plaster_white", 1f);
        static readonly Dictionary<string, DependencyGraph<IEasyBundle>.Token> tokens = new Dictionary<string, DependencyGraph<IEasyBundle>.Token>();
        static readonly Dictionary<Look, Material> made = new Dictionary<Look, Material>();
        static readonly HashSet<Look> failed = new HashSet<Look>();

        static Material Source(Look l)
        {
            var ea = Singleton<IEasyAssets>.Instance;
            if (!tokens.TryGetValue(l.Bundle, out var tk))
            {
                if (ea == null || !ea.System.Nodes.ContainsKey(l.Bundle)) throw new Exception("the game has no " + l.Bundle);
                tokens[l.Bundle] = tk = ea.Retain(new[] { l.Bundle });
            }
            var job = tk.LoadingJob;
            if (!job.IsCompleted) return null;
            if (job.IsFaulted || job.IsCanceled) throw new Exception("not loaded: " + job.Exception?.GetBaseException().Message);
            var go = ea.GetAsset<GameObject>(l.Bundle);
            if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) foreach (var m in r.sharedMaterials) if (m != null && m.name == l.Mat) return m;
            throw new Exception($"no material {l.Mat} in {l.Bundle}");
        }

        static Material Get(Look l)
        {
            if (l == null || failed.Contains(l)) return null;
            if (made.TryGetValue(l, out var have) && have != null) return have;
            try
            {
                var src = Source(l); if (src == null) return null;
                Material m;
                bool layered = l.Tex != "" || src.HasProperty("_ParallaxMap");
                if (!layered) m = new Material(src);
                else
                {
                    var bs = Source(basic); if (bs == null) return null;
                    var pic = src.GetTexture("_MainTex" + l.Tex); if (pic == null) throw new Exception($"no picture {l.Tex} in {l.Mat}");
                    m = new Material(bs); m.SetTexture("_MainTex", pic); m.SetTexture("_BumpMap", src.GetTexture("_BumpMap" + l.Tex));
                    if (l.Tex == "" && src.HasProperty("_SpecMap") && src.GetTexture("_SpecMap") != null) m.SetTexture("_SpecMap", src.GetTexture("_SpecMap"));
                    string col = "_Color" + l.Tex; if (src.HasProperty(col)) m.SetColor("_Color", src.GetColor(col));
                }
                foreach (var n in new[] { "_MainTex", "_BumpMap", "_SpecMap" }) if (m.HasProperty(n)) { m.SetTextureScale(n, Vector2.one); m.SetTextureOffset(n, Vector2.zero); }
                float mark = m.HasProperty("_StencilType") ? m.GetFloat("_StencilType") : -1f; if (mark > 0f) m.SetFloat("_StencilType", 0f);
                m.name = "Blood & Gore room " + l.Name; made[l] = m;
                Plugin.Log.LogInfo($"[Blood & Gore] test room look: {l.Name} ({l.Mat}, shader {m.shader.name}, surface mark {mark})");
                return m;
            }
            catch (Exception e)
            {
                failed.Add(l); Plugin.Log.LogWarning($"[Blood & Gore] test room look {l.Name}: {e.Message}; plain instead");
                try { Range.Tell(l.Name + ": not found in the game, plain instead"); } catch { }
                return null;
            }
        }
    }
}
