using System;
using System.Collections.Generic;
using DeferredDecals;
using HarmonyLib;
using Il2CppSystems.Effects;
using UnityEngine;
using ManagedMesh = DeferredDecals.DeferredDecalRenderer.ManagedMesh;

namespace Atsuko.BloodFlow
{
    internal sealed class Kind
    {
        public string Name;
        public Material[] Mats;
        public ManagedMesh[] Meshes;
        public bool[] ChunkDirty;
        public int Cap, Next, Live, ChunkSize = World.Chunk;
        public int[] Owner;
        public Vector3[] MP, MN; public float[] MH;
        public bool Dirty;
        public float UploadEvery, NextUpload;
        public Texture Own;
        public int OwnRows, OwnCols, GameRows, GameCols;
        public string MainProp;
        public readonly List<KeyValuePair<string, Texture>> Original = new List<KeyValuePair<string, Texture>>();
        public bool UsingOwn, PreferGame;
        public bool Grid;
        public Vector2 MainScale = Vector2.one, MainOffset;
        public long[] Cells;
        public Vector3[] CellPos; public float[] CellSize;
        public bool OneShot, DropsWhenFull;
        public int PendSlot = -1, PendOwner, PendNext; public bool PendLeave; public float PendMH; public Vector3 PendMP, PendMN;
        public List<Vector4>[] Uv3, Uv4, Uv5;
        public int Rows => UsingOwn ? OwnRows : GameRows;
        public int Cols => UsingOwn ? OwnCols : GameCols;
    }

    internal static class World
    {
        internal static Kind Stains, Drops, Pools, Runs, Spatter, Smears, Flows, Needles, Streaks, Puddles, Splats, Wounds, Flesh, Leftovers;
        internal static Kind Rills;
        internal static Kind CutEdges, Drags;
        internal static void PaintCap()
        {
            float cap = Atsuko.Gore.Plugin.PaintFirst && Atsuko.Gore.Plugin.PaintMaxLevel != null ? Atsuko.Gore.Plugin.PaintMaxLevel.Value : 0f;
            Shader.SetGlobalFloat("_BFMaxLevel", cap);
        }

        static readonly string[] woundCols = { "_Fresh", "_Dark", "_Dry", "_Ambient" };
        static Color[] woundBase;
        static readonly Color[] wallCols = { new Color(0.30f, 0.013f, 0.009f, 1f), new Color(0.165f, 0.007f, 0.005f, 1f), new Color(0.07f, 0.013f, 0.01f, 1f), new Color(0.6f, 0.06f, 0.045f, 1f) };
        static readonly Color bodyFresh = new Color(0.11f, 0.005f, 0.003f, 1f), bodyDark = new Color(0.06f, 0.002f, 0.0015f, 1f);
        internal static Vector4 FleshTint()
        {
            return LookTint(Plugin.DarkFlesh.Value);
        }
        static Vector4 LookTint(bool dark)
        {
            if (!dark) return Vector4.one;
            float k = Plugin.DarkFleshAmount.Value;
            return new Vector4(k, k * 0.78f, k * 0.72f, 1f);
        }
        internal static Texture2D StumpMuscle(out Vector4 gain, out Vector4 tint)
        {
            bool dark = Plugin.DarkFlesh.Value && MuscleDarkTex != null;
            gain = dark ? new Vector4(1f / 0.7f, 1f / (0.7f * 0.78f), 1f / (0.7f * 0.72f), 1f) : Vector4.one;
            tint = FleshTint();
            return dark ? MuscleDarkTex : MuscleTex;
        }
        internal static void FleshLook()
        {
            bool dark = Plugin.DarkFlesh.Value;
            Vector4 tint = FleshTint();
            var muscle = dark && MuscleDarkTex != null ? MuscleDarkTex : MuscleTex;
            Vector4 boost = dark && MuscleDarkTex != null ? new Vector4(1f / 0.7f, 1f / (0.7f * 0.78f), 1f / (0.7f * 0.72f), 1f) : Vector4.one;
            if (Flesh != null) foreach (var m in Flesh.Mats)
            {
                if (m == null) continue;
                if (muscle != null) m.SetTexture("_MuscleTex", muscle);
                m.SetVector("_MuscleBoost", boost); m.SetVector("_FleshTint", tint);
            }
            bool darkRim = Atsuko.Gore.Plugin.RimDark != null && Atsuko.Gore.Plugin.RimDark.Value;
            Vector4 rimTint = LookTint(darkRim);
            var rimMuscle = darkRim && MuscleDarkTex != null ? MuscleDarkTex : MuscleTex;
            Vector4 rimBoost = darkRim && MuscleDarkTex != null ? new Vector4(1f / 0.7f, 1f / (0.7f * 0.78f), 1f / (0.7f * 0.72f), 1f) : Vector4.one;
            if (CutEdges != null) foreach (var m in CutEdges.Mats)
            {
                if (m == null) continue;
                Texture2D sheet = null;
                if (Atsuko.Gore.Plugin.RimPhoto != null && Atsuko.Gore.Plugin.RimPhoto.Value) sheet = RimSheets.Get(Atsuko.Gore.Plugin.RimSheet != null ? Atsuko.Gore.Plugin.RimSheet.Value : null);
                bool photo = sheet != null;
                bool rim = photo || (RimTex != null && rimMuscle != null && (Atsuko.Gore.Plugin.RimPicture == null || Atsuko.Gore.Plugin.RimPicture.Value));
                m.SetFloat("_RimOn", rim ? 1f : 0f);
                m.SetFloat("_RimPhoto", photo ? 1f : 0f);
                m.SetFloat("_SmallLook", Atsuko.Gore.Plugin.RimSmall == null || Atsuko.Gore.Plugin.RimSmall.Value ? 1f : 0f);
                if (sheet != null) { m.SetTexture("_RimPhotoTex", sheet); m.SetFloat("_RimPhotoBig", RimSheets.BigRow2 ? 1f : 0f); }
                if (RimTex != null) m.SetTexture("_RimTex", RimTex);
                if (rimMuscle != null) m.SetTexture("_RimFlesh", rimMuscle);
                m.SetVector("_MuscleBoost", rimBoost); m.SetVector("_FleshTint", rimTint);
                m.SetFloat("_RimBright", Atsuko.Gore.Plugin.RimBright != null ? Atsuko.Gore.Plugin.RimBright.Value : 1f);
                m.SetFloat("_RimBurst", Atsuko.Gore.Plugin.RimBurst != null ? Atsuko.Gore.Plugin.RimBurst.Value : 0f);
            }
            float match = Plugin.BodyBloodMatch != null ? Plugin.BodyBloodMatch.Value : 1f;
            Color Toward(Color body, int i) => Color.Lerp(body, wallCols[i], match);
            float dim = Mathf.Lerp(1f, 0.75f, match);
            foreach (var kd in new[] { Flesh, CutEdges })
                if (kd != null) foreach (var m in kd.Mats)
                    if (m != null) { m.SetColor("_RunFresh", Toward(bodyFresh, 0)); m.SetColor("_RunDark", Toward(bodyDark, 1)); m.SetFloat("_SoakDim", dim); }
            try
            {
                Texture2D sp = null;
                if (Atsuko.Gore.Plugin.RimPhoto != null && Atsuko.Gore.Plugin.RimPhoto.Value) sp = RimSheets.Get(Atsuko.Gore.Plugin.RimSheet != null ? Atsuko.Gore.Plugin.RimSheet.Value : null);
                Atsuko.Gore.SkinPaint.Look(sp, RimSheets.BigRow2, Toward(bodyFresh, 0), Toward(bodyDark, 1), dim, rimTint);
            }
            catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] skin paint look: " + e.Message); }
            if (Flesh != null) foreach (var m in Flesh.Mats) if (m != null) m.SetFloat("_Unit", 0.022f * (Plugin.FleshWidth != null ? Plugin.FleshWidth.Value : 1f));
            if (Wounds != null && Wounds.Mats.Length > 0 && Wounds.Mats[0] != null)
            {
                foreach (var m in Wounds.Mats) if (m != null) m.SetFloat("_SoakDim", dim);
                if (woundBase == null) { woundBase = new Color[woundCols.Length]; for (int i = 0; i < woundCols.Length; i++) woundBase[i] = Wounds.Mats[0].GetColor(woundCols[i]); }
                foreach (var m in Wounds.Mats)
                    if (m != null) for (int i = 0; i < woundCols.Length; i++) { var c = Toward(woundBase[i], i); m.SetColor(woundCols[i], new Color(c.r * tint.x, c.g * tint.y, c.b * tint.z, c.a)); }
            }
        }

        internal static void EdgeWidth()
        {
            if (CutEdges == null) return;
            float w = Atsuko.Gore.Plugin.CutEdgeWidth != null ? Atsuko.Gore.Plugin.CutEdgeWidth.Value : 1.3f;
            foreach (var m in CutEdges.Mats) if (m != null) m.SetFloat("_Edge", w);
            Shader.SetGlobalFloat("_BGEdge", w);
        }
        internal static Kind Stamped;
        internal static Shader RunShader, PoolShader, SplatShader, WoundShader, FleshShader, StampShader, CutEdgeShader, DragShader, RillShader;
        internal static Texture2D GutTex, MuscleTex, RibTex, LungTex, MuscleDarkTex, RimTex, RimPhotoTex, BootTex;
        internal static Texture2D StampAtlas;
        internal static Texture2D DripAtlas;
        internal static Texture2D ImpactAtlas;
        internal static Texture2D SplatAtlas;
        static readonly int timeId = Shader.PropertyToID("_BloodFlowTime"), noDryId = Shader.PropertyToID("_BloodFlowNoDry"), dryMulId = Shader.PropertyToID("_BloodFlowDryMul"), lightenId = Shader.PropertyToID("_BloodFlowLighten");
        static readonly List<Kind> all = new List<Kind>();
        static readonly Dictionary<Material, ManagedMesh> stashed = new Dictionary<Material, ManagedMesh>(Atsuko.BloodFlow.Spt5.PtrEq<Material>.I);
        internal static bool DecalsReady => meshes != null;
        internal static void HideDecals(bool hide, int which = 0)
        {
            if (meshes == null) { stashed.Clear(); return; }
            if (hide)
            {
                foreach (var k in all) if (k?.Mats != null && (which == 0 || (k == Wounds || k == Flesh || k == CutEdges) == (which == 2))) foreach (var m in k.Mats)
                    if (m != null && meshes.TryGetValue(m, out var mm)) { stashed[m] = mm; meshes.Remove(m); }
            }
            else
            {
                foreach (var kv in stashed) if (kv.Key != null && !meshes.ContainsKey(kv.Key)) meshes[kv.Key] = kv.Value;
                stashed.Clear();
            }
        }
        internal static string DecalSummary()
        {
            int live = 0, cap = 0, chunks = 0;
            foreach (var k in all) { if (k == null) continue; live += k.Live; cap += k.Cap; chunks += k.Meshes?.Length ?? 0; }
            return $"decal kinds {all.Count}, owned decals {live}, slots {cap}, meshes {chunks} (real ones made so far {ChunksUsed})";
        }
        static readonly Dictionary<Material, Color> gameColors = new Dictionary<Material, Color>(Atsuko.BloodFlow.Spt5.PtrEq<Material>.I);
        static DeferredDecalRenderer R;
        static Il2CppSystem.Collections.Generic.Dictionary<Material, ManagedMesh> meshes;
        static Il2CppSystem.Collections.Generic.Dictionary<Camera, DeferredDecalRenderer.CameraData> cams;
        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector3> verts = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector3>(24);
        static int ids = 1;
        internal const int Chunk = 256;
        static float nextCheck;



        internal static bool Ready => R != null && Stains != null;
        internal static int NewId() => ids++;
        internal static IEnumerable<KeyValuePair<Material, DeferredDecalRenderer.ManagedMesh>> AllMeshes()
        {
            var r = new List<KeyValuePair<Material, DeferredDecalRenderer.ManagedMesh>>();
            if (meshes != null) foreach (var kv in meshes) r.Add(new KeyValuePair<Material, DeferredDecalRenderer.ManagedMesh>(kv.Key, kv.Value));
            return r;
        }
        internal static int ClearIn(Bounds b, bool worldOnly = false)
        {
            int n = 0;
            foreach (var k in all)
            {
                if (worldOnly && (k == Wounds || k == Flesh || k == CutEdges)) continue;
                for (int c = 0; c < k.Meshes.Length; c++)
                {
                    var m = k.Meshes[c];
                    var mv = m == null ? null : m.Vertices;
                    if (mv == null) continue;
                    var all3 = mv.F();
                    bool any = false;
                    for (int i = 0; i < k.ChunkSize; i++)
                    {
                        int s = c * k.ChunkSize + i, v0 = i * 24;
                        if (s >= k.Cap || v0 + 24 > all3.Length) break;
                        var p = all3[v0];
                        if (p == Vector3.zero || !(b.Contains(p) || b.Contains(new Vector3(m.Uvs0[v0].w, m.Uvs1[v0].w, m.Uvs2[v0].w)))) continue;
                        if (all3[v0 + 6] == p && all3[v0 + 1] == p && k.Owner[s] == 0) continue;
                        Mem.Fill(mv, v0 + 1, 23, p);
                        if (k.Owner[s] != 0) { k.Owner[s] = 0; k.Live--; }
                        Uncount(k, s);
                        if (k.MH != null && s < k.MH.Length) k.MH[s] = 0f;
                        any = true; n++;
                    }
                    if (any) { k.ChunkDirty[c] = true; k.Dirty = true; k.NextUpload = 0f; }
                }
            }
            return n;
        }

        internal static string LeftIn(Bounds b)
        {
            var sb = new System.Text.StringBuilder(); if (meshes == null) return "no decals";
            foreach (var kv in meshes)
            {
                string who = "the game's " + (kv.Key != null ? kv.Key.name : "?");
                foreach (var k in all) for (int c = 0; c < k.Mats.Length; c++) if (k.Mats[c] == kv.Key) who = $"{k.Name}[{c}]" + (k.ChunkDirty[c] ? " waiting" : "") + (k.Meshes[c] != kv.Value ? " OTHER MESH" : "");
                int A(Vector3[] v) { int n = 0; if (v != null) for (int i = 0; i + 24 <= v.Length; i += 24) if (v[i] != Vector3.zero && b.Contains(v[i]) && (v[i + 6] - v[i]).sqrMagnitude + (v[i + 1] - v[i]).sqrMagnitude > 1e-9f) n++; return n; }
                int own = A(kv.Value.Vertices.F()), gpu = kv.Value.Mesh != null ? A(kv.Value.Mesh.VertRead()) : 0;
                if (own + gpu > 0) sb.Append($"{who}: {own} / {gpu}; ");
            }
            return sb.Length == 0 ? "nothing" : sb.ToString();
        }

        internal static bool Init(Effects fx)
        {
            Clear();
            R = fx.DeferredDecals;
            if (R == null) { Plugin.Log.LogWarning("[BloodFlow] the game has no deferred decals here - no world blood"); return false; }
            meshes = R._meshesDict;
            cams = R._cameras;
            var env = R._environmentBlood;
            var bleed = R._bleedingDecal != null && R._bleedingDecal.DecalMaterial != null ? R._bleedingDecal : env;
            if (env == null || env.DecalMaterial == null) { Plugin.Log.LogWarning("[BloodFlow] the game has no blood decal material - no world blood"); R = null; return false; }
            Describe("environment blood", env.DecalMaterial);
            if (Plugin.DarkenGameBlood.Value)
                foreach (var gm in new[] { env.DecalMaterial, bleed.DecalMaterial })
                    if (gm != null && gm.HasProperty("_Color")) { if (!gameColors.ContainsKey(gm)) gameColors[gm] = gm.GetColor("_Color"); gm.SetColor("_Color", new Color(0.42f, 0.03f, 0.02f, gameColors[gm].a)); }
            if (bleed != env) Describe("bleeding", bleed.DecalMaterial);
            Tex.MakeWorld(MainTexture(env.DecalMaterial, out _));

            int cap = Plugin.MaxStains.Value;
            Stains = MakeKind("stains", env, Tex.Stain, Tex.StainRows, 2, cap, 0.03f);
            Drops = MakeKind("drops", bleed, Tex.Drop, Tex.DropRows, 4, cap, 0.1f);
            Pools = MakeKind("pools", bleed, Tex.Pool, Tex.PoolRows, 2, 128, 0.2f);
            bool streaks = RunShader != null && Plugin.ShaderRuns.Value;
            bool own = Plugin.ShaderRuns.Value;
            Runs = MakeKind("runs", bleed, Tex.Run, Tex.RunRows, 2, streaks ? 256 : 2048, 0.05f);
            bool stamps = Plugin.OwnStamps.Value && StampAtlas != null;
            Spatter = stamps ? MakeKind("spatter", bleed, StampAtlas, 8, 8, 1024, 0.03f) : MakeKind("spatter", env, Tex.Spatter, Tex.SpatterRows, 2, 512, 0.03f);
            Spatter.Grid = stamps;
            if (stamps && StampShader != null && Plugin.SpreadingSplats.Value)
            {
                Stamped = MakeOwn("stamps", StampShader, 8192, 0.03f);
                foreach (var m in Stamped.Mats) { m.SetTexture("_StampAtlas", StampAtlas); if (BootTex != null) m.SetTexture("_BootAtlas", BootTex); if (ImpactAtlas != null) m.SetTexture("_ImpactAtlas", ImpactAtlas); if (DripAtlas != null) m.SetTexture("_DripAtlas", DripAtlas); }
            }
            Smears = MakeKind("smears", bleed, Tex.Blob, Tex.BlobRows, 2, 1024, 0.15f);
            Needles = MakeKind("needles", bleed, Tex.Needle, Tex.NeedleRows, 2, 1024, 0.03f);
            if (streaks) Streaks = MakeOwn("streaks", RunShader, 2048, 0.05f);
            if (own && DragShader != null && Plugin.DragStreaks.Value) Drags = MakeOwn("drags", DragShader, 1024, 0.1f);
            if (streaks && RillShader != null) Rills = MakeOwn("flowing", RillShader, 1024, 0.05f);
            if (own && PoolShader != null) Puddles = MakeOwn("puddles", PoolShader, 256, 0.1f);
            if (own && SplatShader != null && SplatAtlas != null) { Splats = MakeOwn("splats", SplatShader, 10240, 0.03f); foreach (var m in Splats.Mats) m.SetTexture("_SplatAtlas", SplatAtlas); }
            if (WoundShader != null && Plugin.WetWounds.Value) Wounds = MakeOwn("wounds", WoundShader, 192, 0f, 32);
            if (FleshShader != null && Plugin.FleshWounds.Value) {
                Flesh = MakeOwn("flesh", FleshShader, 384, 0f, 32);
                foreach (var m in Flesh.Mats)
                {
                    if (GutTex != null) m.SetTexture("_GutTex", GutTex);
                    if (MuscleTex != null) { m.SetTexture("_MuscleTex", MuscleTex); m.SetFloat("_MuscleOn", 1f); }
                    if (RibTex != null) { m.SetTexture("_RibTex", RibTex); m.SetFloat("_RibsOn", 1f); }
                    if (LungTex != null) { m.SetTexture("_LungTex", LungTex); m.SetFloat("_LungOn", 1f); }
                }
            }
            if (CutEdgeShader != null) CutEdges = MakeOwn("cutedges", CutEdgeShader, 96, 0f, 32);
            EdgeWidth();
            FleshLook();
            PaintCap();
            Flows = MakeKind("flows", bleed, Tex.Blob, Tex.BlobRows, 2, 1500, 0.07f);
            if (Plugin.LeftoverCap.Value > 0)
            {
                Leftovers = MakeKind("leftovers", env, Tex.Stain, Tex.StainRows, 2, Plugin.LeftoverCap.Value, 0.5f);
                foreach (var k in new[] { Stamped, Splats }) if (k != null) { k.MP = new Vector3[k.Cap]; k.MN = new Vector3[k.Cap]; k.MH = new float[k.Cap]; }
            }
            Stains.PreferGame = true;
            Spatter.PreferGame = !Spatter.Grid;
            ApplyShapes();
            Plugin.Log.LogInfo($"[BloodFlow] HollywoodFX {(Hfx ? "found" : "not found")}: stains / spatter use {(Stains.UsingOwn ? "this mod's pictures" : "the game's (HollywoodFX's) pictures")}; spatter {(Spatter.Grid && Spatter.UsingOwn ? "this mod's splat sheets" : Spatter.UsingOwn ? "this mod's pictures" : "the game's pictures")}");
            Dirty();
            foreach (var ok in new[] { Stains, Drops, Spatter, Stamped, Smears, Needles, Splats, Leftovers, Drags }) if (ok != null) ok.OneShot = true;
            foreach (var dk in new[] { Stains, Spatter, Stamped, Needles, Splats }) if (dk != null) dk.DropsWhenFull = true;
            Plugin.Log.LogInfo($"[BloodFlow] world blood ready (stains / drops {cap} each, pools 128, runs {Runs.Cap}, spatter 512, needles {Needles.Cap}, smears 1024, flows 1500, empty decal meshes cost nothing, shader runs {(Streaks != null ? Streaks.Cap.ToString() : (RunShader == null ? "off: no shader" : "off"))}, shader pools {(Puddles != null ? Puddles.Cap.ToString() : "off")}, shader drops {(Splats != null ? Splats.Cap.ToString() : "off")}, wet wounds {(Wounds != null ? Wounds.Cap.ToString() : "off")}), own shapes {(Tex.WorldUsable ? "usable" : "not usable: the game's are used")}");
            return true;
        }

        internal static void Clear()
        {
            try { PerfCheck.Abort(); HideDecals(false); } catch { }
            foreach (var k in all)
                for (int c = 0; c < k.Mats.Length; c++)
                {
                    var mat = k.Mats[c];
                    if (mat == null) continue;
                    if (meshes != null && meshes.TryGetValue(mat, out var m) && m == k.Meshes[c]) { meshes.Remove(mat); try { m.Dispose(); } catch { } }
                    UnityEngine.Object.Destroy(mat);
                }
            all.Clear(); crowd.Clear(); ChunksUsed = 0;
            try { Rain.Clear(); Footprints.Clear(); } catch { }
            Stains = Drops = Pools = Runs = Spatter = Smears = Flows = Needles = Streaks = Puddles = Splats = Wounds = Flesh = Stamped = CutEdges = Drags = Rills = null;
            R = null; meshes = null; cams = null;
        }

        static void Describe(string what, Material m)
        {
            try
            {
                var names = m.TexNames();
                var parts = new List<string>();
                foreach (var n in names) { var t = m.GetTexture(n); parts.Add(n + "=" + (t != null ? t.name + " " + t.width + "x" + t.height : "-") + " scale " + m.GetTextureScale(n) + " offset " + m.GetTextureOffset(n)); }
                var sh = m.shader;
                for (int i = 0; i < sh.GetPropertyCount(); i++)
                {
                    var pn = sh.GetPropertyName(i);
                    if (m.HasFloat(pn)) parts.Add(pn + "=" + m.GetFloat(pn).ToString("0.###"));
                    else if (m.HasColor(pn)) parts.Add(pn + "=" + m.GetColor(pn));
                    else if (m.HasVector(pn)) parts.Add(pn + "=" + m.GetVector(pn));
                }
                parts.Add("keywords [" + string.Join(" ", m.shaderKeywords) + "], queue " + m.renderQueue);
                Plugin.Detail($"[BloodFlow] {what} decal material '{m.name}', shader '{m.shader.name}': {string.Join(", ", parts)}");
            }
            catch (Exception e) { Plugin.Log.LogWarning($"[BloodFlow] reading the {what} material failed: {e.Message}"); }
        }

        static Texture MainTexture(Material m, out string prop)
        {
            prop = null;
            if (m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null) { prop = "_MainTex"; return m.GetTexture(prop); }
            foreach (var n in m.TexNames())
            {
                var t = m.GetTexture(n);
                if (t == null || IsNormalProp(n)) continue;
                prop = n; return t;
            }
            return null;
        }

        static bool IsNormalProp(string n)
        {
            n = n.ToLowerInvariant();
            return n.Contains("bump") || n.Contains("normal") || n.Contains("nrm");
        }

        static Kind MakeKind(string name, DeferredDecalRenderer.SingleDecal src, Texture own, int rows, int cols, int cap, float uploadEvery)
        {
            cap = Mathf.Max(Chunk, (cap + Chunk - 1) / Chunk * Chunk);
            int chunks = cap / Chunk;
            var k = new Kind
            {
                Name = name,
                Mats = new Material[chunks],
                Meshes = new ManagedMesh[chunks],
                ChunkDirty = new bool[chunks],
                Cap = cap,
                Owner = new int[cap],
                UploadEvery = uploadEvery,
                Own = own,
                OwnRows = rows, OwnCols = cols,
                GameRows = Mathf.Max(1, src.TileSheetRows), GameCols = Mathf.Max(1, src.TileSheetColumns),
            };
            for (int c = 0; c < chunks; c++)
            {
                k.Mats[c] = new Material(src.DecalMaterial) { name = "BloodFlow " + name + " " + c };
                k.Meshes[c] = NewChunk(Chunk);
                meshes[k.Mats[c]] = k.Meshes[c];
            }
            MainTexture(k.Mats[0], out k.MainProp);
            if (k.MainProp != null) { k.MainScale = k.Mats[0].GetTextureScale(k.MainProp); k.MainOffset = k.Mats[0].GetTextureOffset(k.MainProp); }
            foreach (var n in k.Mats[0].TexNames()) k.Original.Add(new KeyValuePair<string, Texture>(n, k.Mats[0].GetTexture(n)));
            all.Add(k);
            Shape(k);
            return k;
        }

        static Mesh nothing;
        static readonly Dictionary<int, int[]> trigs = new Dictionary<int, int[]>();
        internal static int ChunksUsed;
        internal static int SetStencil(float rf, float mask, float comp)
        {
            int n = 0;
            foreach (var k in all) foreach (var m in k.Mats) if (m != null && m.HasProperty("_BFStencilComp")) { m.SetFloat("_BFStencilRef", rf); m.SetFloat("_BFStencilMask", mask); m.SetFloat("_BFStencilComp", comp); n++; }
            return n;
        }
        internal static string GameDecalInfo()
        {
            var sb = new System.Text.StringBuilder();
            try
            {
                foreach (var sd in new[] { R?._environmentBlood, R?._bleedingDecal, R?._genericDecal })
                {
                    var m = sd?.DecalMaterial; if (m == null) continue;
                    sb.Append($"['{m.name}' shader '{m.shader.name}' queue {m.renderQueue}");
                    foreach (var pn in new[] { "_StencilType", "_Stencil", "_StencilRef", "_StencilMask", "_StencilComp", "_StencilReadMask" }) if (m.HasProperty(pn)) sb.Append($" {pn}={m.GetFloat(pn)}");
                    sb.Append("] ");
                }
                if (R != null) foreach (var d in R._decals) { var m = d?.DecalMaterial; if (m != null && m.HasProperty("_StencilType")) { sb.Append($"(bullet decal '{m.name}' _StencilType={m.GetFloat("_StencilType")}) "); break; } }
            }
            catch (Exception e) { sb.Append("err " + e.Message); }
            return sb.ToString();
        }
        internal static string ChunkInfo()
        {
            var sb = new System.Text.StringBuilder();
            int shown = 0;
            foreach (var k in all)
            {
                for (int c = 0; c < k.Meshes.Length && shown < 3; c++)
                {
                    var mm = k.Meshes[c];
                    if (mm == null || mm.Mesh == null || mm.Mesh == nothing) continue;
                    shown++;
                    var me = mm.Mesh;
                    int nz = -1; Vector3 gv = Vector3.zero, mv = Vector3.zero;
                    try { var arr = mm.Vertices; for (int i = 0; i < arr.Length; i++) if (arr[i] != Vector3.zero) { nz = i; gv = arr[i]; break; } } catch { }
                    try { if (nz >= 0) { var mvs = me.vertices; if (nz < mvs.Length) mv = mvs[nz]; } } catch (Exception e) { sb.Append(" (mesh read " + e.Message + ")"); }
                    sb.Append($"[{k.Name} chunk {c}: game VertexCount {mm.VertexCount}, arrays {mm.Vertices.Length}, mesh verts {me.vertexCount}, tris {me.triangles.Length / 3}, bounds {me.bounds}, readable {me.isReadable}, indices {me.GetIndexCount(0)} submeshes {me.subMeshCount}; first used vertex {nz}: game {gv} mesh {mv}; uv0 list {mm.Uvs0.Count}; mat '{k.Mats[c].name}' shader '{k.Mats[c].shader.name}' queue {k.Mats[c].renderQueue}] ");
                }
            }
            return sb.ToString();
        }
        internal static bool GameDraw;
        internal static void MarkDirty() => Dirty();
        internal static bool KeepGameMesh = true; static int layoutLogs = 2;
        static readonly Dictionary<IntPtr, Mesh> origMesh = new Dictionary<IntPtr, Mesh>();
        internal static string Layout(Mesh m)
        {
            var sb = new System.Text.StringBuilder($"'{m.name}' verts {m.vertexCount} streams {m.vertexBufferCount} idx {m.GetIndexCount(0)} fmt {m.indexFormat} readable {m.isReadable}:");
            try { foreach (var a in m.GetVertexAttributes()) sb.Append($" {a.attribute}/{a.format}x{a.dimension}@{a.stream}"); } catch (Exception e) { sb.Append(" attrs err " + e.Message); }
            return sb.ToString();
        }
        internal static bool SetVertexCount = true; static int logChunks = 6;
        internal static bool FixViewport = false;
        static readonly Dictionary<int, Rect> lastRects = new Dictionary<int, Rect>();
        static Camera CamOf(DeferredDecalRenderer r, UnityEngine.Rendering.CommandBuffer buffer)
        {
            foreach (var kv in r._cameras) { var b = kv.Value?.StaticDecalsBuffer; if (b != null && b.Pointer == buffer.Pointer) return kv.Key; }
            return null;
        }
        static float rectCheckAt;
        internal static void CheckViewports()
        {
            if (cams == null || Time.unscaledTime < rectCheckAt) return;
            rectCheckAt = Time.unscaledTime + 0.5f;
            try
            {
                foreach (var kv in cams)
                {
                    var c = kv.Key; if (c == null || kv.Value == null) continue;
                    if (lastRects.TryGetValue(c.GetInstanceID(), out var r) && r != c.pixelRect) kv.Value.IsStaticBufferDirty = true;
                }
            }
            catch { }
        }
        internal static int DiagCalls, DiagSkipped, DiagDrawn, DiagOurs;
        internal static string Diag()
        {
            var sb = new System.Text.StringBuilder($"static decal hook calls {DiagCalls} (skipped {DiagSkipped}), last drawn {DiagDrawn} (ours {DiagOurs}); R {(R != null)}");
            try
            {
                if (R != null)
                {
                    sb.Append($", dict {R._meshesDict.Count}, cameras {R._cameras.Count}");
                    foreach (var kv in R._cameras) sb.Append($" ['{kv.Key?.name}' static dirty {kv.Value.IsStaticBufferDirty}, static cmds {kv.Value.StaticDecalsBuffer?.sizeInBytes}]");
                    int shown = 0;
                    foreach (var kv in R._meshesDict)
                    {
                        if (shown >= 2 || kv.Key == null || kv.Key.name.StartsWith("BloodFlow")) continue;
                        var gm = kv.Value?.Mesh; if (gm == null || (nothing != null && gm.Pointer == nothing.Pointer)) continue;
                        sb.Append($" [game chunk '{kv.Key.name}' VertexCount {kv.Value.VertexCount}: {Layout(gm)}]"); shown++;
                    }
                    int nonEmpty = 0; foreach (var k in all) foreach (var mm in k.Meshes) if (mm != null && mm.Mesh != null && mm.Mesh != nothing) nonEmpty++;
                    sb.Append($", our filled chunks {nonEmpty}");
                }
            }
            catch (Exception e) { sb.Append(" err " + e.Message); }
            return sb.ToString();
        }
        internal static bool DrawStaticPre(DeferredDecalRenderer __instance, UnityEngine.Rendering.CommandBuffer buffer)
        {
            DiagCalls++;
            try { if (FixViewport) { var cam = CamOf(__instance, buffer); if (cam != null) { var r = cam.pixelRect; buffer.SetViewport(r); lastRects[cam.GetInstanceID()] = r; } } } catch { }
            if (GameDraw || __instance != R || nothing == null) { DiagSkipped++; return true; }
            var none = nothing;
            int n = 0, ours = 0;
            foreach (var kv in __instance._meshesDict)
            {
                var me = kv.Value.Mesh;
                if (me != null && me.Pointer != none.Pointer) { buffer.DrawMesh(me, Matrix4x4.identity, kv.Key); n++; if (meshes != null && Ours(kv.Key)) ours++; }
            }
            DiagDrawn = n; DiagOurs = ours;
            return false;
        }
        static readonly Dictionary<IntPtr, bool> oursMat = new Dictionary<IntPtr, bool>();
        static bool Ours(Material m)
        {
            if (m == null) return false;
            if (!oursMat.TryGetValue(m.Pointer, out bool o)) { if (oursMat.Count > 512) oursMat.Clear(); o = m.name.StartsWith("BloodFlow"); oursMat[m.Pointer] = o; }
            return o;
        }
        static ManagedMesh NewChunk(int decals)
        {
            var mm = new ManagedMesh(decals);
            if (nothing == null)
                nothing = new Mesh { name = "BloodFlow empty chunk", vertices = new Vector3[3].U(), triangles = new[] { 0, 1, 2 }, bounds = new Bounds(Vector3.zero, Vector3.one * 10000f) };
            var old = mm.Mesh;
            try { mm.Mesh = nothing; }
            catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] empty decal mesh not swapped (the old, slower way is used): " + e.Message); return mm; }
            if (KeepGameMesh && old != null) origMesh[mm.Pointer] = old; else UnityEngine.Object.DestroyImmediate(old);
            return mm;
        }
        static void Fill(ManagedMesh mm, int decals, bool dynamic)
        {
            if (KeepGameMesh && origMesh.TryGetValue(mm.Pointer, out var gm) && gm != null)
            {
                origMesh.Remove(mm.Pointer);
                if (layoutLogs-- > 0) Plugin.Log.LogInfo("[BloodFlow] chunk mesh (game-made) layout: " + Layout(gm));
                mm.Mesh = gm; ChunksUsed++;
                return;
            }
            if (!trigs.TryGetValue(decals, out var t)) { t = new int[decals * 36]; DeferredDecalMeshHelper.GenerateTrigs(t); trigs[decals] = t; }
            var m = new Mesh { name = "BloodFlow decals" };
            if (dynamic) m.MarkDynamic();
            m.vertices = mm.Vertices;
            m.triangles = Atsuko.FastMath.Mem.I(t);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            mm.Mesh = m;
            ChunksUsed++;
        }

        static Kind MakeOwn(string name, Shader shader, int cap, float uploadEvery, int chunk = Chunk)
        {
            cap = Mathf.Max(chunk, (cap + chunk - 1) / chunk * chunk);
            int chunks = cap / chunk;
            var k = new Kind { Name = name, Mats = new Material[chunks], Meshes = new ManagedMesh[chunks], ChunkDirty = new bool[chunks], Cap = cap, Owner = new int[cap], UploadEvery = uploadEvery,
                ChunkSize = chunk, Uv3 = new List<Vector4>[chunks], Uv4 = new List<Vector4>[chunks], Uv5 = new List<Vector4>[chunks] };
            for (int c = 0; c < chunks; c++)
            {
                k.Uv3[c] = Zeros(chunk); k.Uv4[c] = Zeros(chunk); k.Uv5[c] = Zeros(chunk);
                k.Mats[c] = new Material(shader) { name = "BloodFlow " + name + " " + c };
                k.Mats[c].SetFloat("_Brightness", Plugin.Brightness.Value);
                k.Meshes[c] = NewChunk(chunk);
                meshes[k.Mats[c]] = k.Meshes[c];
            }
            all.Add(k);
            return k;
        }

        static List<Vector4> Zeros(int n)
        {
            var l = new List<Vector4>(n * 24);
            for (int i = 0; i < n * 24; i++) l.Add(Vector4.zero);
            return l;
        }

        internal static void SetBrightness()
        {
            foreach (var k in new[] { Streaks, Puddles, Splats, Wounds, Flesh, Stamped, CutEdges, Rills })
                if (k != null) foreach (var m in k.Mats) if (m != null) m.SetFloat("_Brightness", Plugin.Brightness.Value);
        }

        struct Layer { public Kind K; public int Slot; }
        static readonly Dictionary<long, List<Layer>> crowd = new Dictionary<long, List<Layer>>();
        const long NoCell = long.MinValue;
        internal static int CrowdSkipped, CrowdCombined;
        static bool Limited(Kind k) => k != null && k != Wounds && k != Flesh && k != CutEdges && k != Pools && k != Puddles && k != Rills;
        static void Uncount(Kind k, int slot)
        {
            if (k.Cells == null || slot < 0 || slot >= k.Cells.Length) return;
            long old = k.Cells[slot]; if (old == NoCell) return;
            k.Cells[slot] = NoCell;
            if (crowd.TryGetValue(old, out var list))
            {
                for (int i = 0; i < list.Count; i++) if (list[i].K == k && list[i].Slot == slot) { list.RemoveAt(i); break; }
                if (list.Count == 0) crowd.Remove(old);
            }
        }
        static void Erase(Kind k, int s)
        {
            Uncount(k, s);
            if (k.MH != null && s < k.MH.Length) k.MH[s] = 0f;
            int ci = s / k.ChunkSize;
            var m = ci < k.Meshes.Length ? k.Meshes[ci] : null;
            if (m == null || m.Vertices == null) return;
            int v0 = (s % k.ChunkSize) * 24;
            var mv = m.Vertices;
            if (v0 + 24 > mv.Length) return;
            Span<Vector3> one = stackalloc Vector3[1];
            Mem.Get(mv, v0, one);
            Mem.Fill(mv, v0 + 1, 23, one[0]);
            k.ChunkDirty[ci] = true; k.Dirty = true;
        }
        const int SmallExtra = 6;
        static bool inSmall;
        static bool Crowded(Kind k, int slot, Vector3 pos, float half)
        {
            if (!Limited(k)) return false;
            if (k.Cells == null)
            {
                k.Cells = new long[k.Cap]; for (int i = 0; i < k.Cap; i++) k.Cells[i] = NoCell;
                k.CellPos = new Vector3[k.Cap]; k.CellSize = new float[k.Cap];
            }
            long oldKey = k.Cells[slot];
            Uncount(k, slot);
            int lim = Plugin.CrowdLimit.Value;
            if (lim <= 0) return false;
            long x = Mathf.FloorToInt(pos.x * 4f) & 0x1FFFFF, y = Mathf.FloorToInt(pos.y * 4f) & 0x1FFFFF, z = Mathf.FloorToInt(pos.z * 4f) & 0x1FFFFF;
            long key = (x << 42) | (y << 21) | z;
            if (!crowd.TryGetValue(key, out var list)) { list = new List<Layer>(lim); crowd[key] = list; }
            if (list.Count >= lim && !(inSmall && list.Count < lim + SmallExtra))
            {
                int take = -1;
                if (Plugin.CrowdCombine.Value)
                    for (int i = 0; i < list.Count; i++)
                    {
                        var o = list[i];
                        if (o.K.CellSize == null) continue;
                        float oh = o.K.CellSize[o.Slot];
                        if (oh <= half * 1.05f && (o.K.CellPos[o.Slot] - pos).magnitude + oh * 0.7f <= half * 1.1f) { take = i; break; }
                    }
                if (take < 0)
                {
                    CrowdSkipped++;
                    if (k.OneShot && k.PendSlot == slot && oldKey != NoCell)
                    {
                        if (!crowd.TryGetValue(oldKey, out var ol)) { ol = new List<Layer>(); crowd[oldKey] = ol; }
                        ol.Insert(0, new Layer { K = k, Slot = slot });
                        k.Cells[slot] = oldKey;
                    }
                    if (list.Count == 0) crowd.Remove(key);
                    return true;
                }
                var v = list[take];
                Erase(v.K, v.Slot);
                CrowdCombined++;
            }
            list.Add(new Layer { K = k, Slot = slot });
            k.Cells[slot] = key; k.CellPos[slot] = pos; k.CellSize[slot] = half;
            return false;
        }

        internal static float Slim(float half, float depth)
        {
            if (!Plugin.SlimBoxes.Value) return depth;
            return Mathf.Min(depth, Mathf.Max(Plugin.SlimMin.Value, half * 1.2f));
        }

        static void SmallDrops(Vector3 c, Vector3 n, Vector3 right, Vector3 along, float half)
        {
            if (inSmall || Drops == null || half < 0.02f || n.sqrMagnitude < 0.5f) return;
            int count = half > 0.08f ? 3 : half > 0.04f ? 2 : 1;
            inSmall = true;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    Vector2 o = UnityEngine.Random.insideUnitCircle * (half * 0.7f);
                    float sz = Mathf.Clamp(half * UnityEngine.Random.Range(0.15f, 0.3f), 0.006f, 0.03f);
                    PutRound(Drops, Alloc(Drops, NewId()), c + right * o.x + along * o.y, n.normalized, sz, 0.05f, RandomTile(Drops), UnityEngine.Random.Range(0f, 360f));
                    SmallDropsLeft++;
                }
            }
            finally { inSmall = false; }
        }

        static void FillL(List<Vector4> l, int b, Vector4 v)
        {
            if (l == null || b + 24 > l.Count) return;
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(l).Slice(b, 24).Fill(v);
        }

        internal static void PutOwn(Kind k, int slot, Vector3 c, Vector3 size, Vector3 right, Vector3 up, Vector3 along, Vector4 data, Vector4 d3, Vector4 d4, Vector4 d5)
        {
            if (k == null || slot < 0 || slot >= k.Cap) return;
            if (OnWorld(k) && size.x > 1e-4f) WinterSnow.Lift(ref c, up);
            if (Crowded(k, slot, c, Mathf.Max(size.x, size.z)))
            {
                if (GiveBack(k, slot)) { if (k.DropsWhenFull) SmallDrops(c, up, right, along, Mathf.Max(size.x, size.z)); return; }
                size = Vector3.zero;
            }
            else if (k.OneShot && k.PendSlot == slot) Settle(k);
            int ci = slot / k.ChunkSize;
            var m = k.Meshes[ci];
            if (m == null || m.Mesh == null) return;
            DeferredDecalMeshHelper.GenerateVerts(verts, c, size, right, up, along);
            var u0 = new Vector4(right.x, right.y, right.z, c.x);
            var u1 = new Vector4(up.x, up.y, up.z, c.y);
            var u2 = new Vector4(along.x, along.y, along.z, c.z);
            int b = (slot % k.ChunkSize) * 24;
            Mem.Copy(verts, m.Vertices, b, 24);
            Mem.Fill(m.Normals, b, 24, size);
            Mem.Fill(m.Tangents, b, 24, data);
            Mem.Fill(m.Uvs0, b, 24, u0);
            Mem.Fill(m.Uvs1, b, 24, u1);
            Mem.Fill(m.Uvs2, b, 24, u2);
            FillL(k.Uv3[ci], b, d3); FillL(k.Uv4[ci], b, d4); FillL(k.Uv5[ci], b, d5);
            k.Dirty = true;
            k.ChunkDirty[ci] = true;
        }

        internal static void PutPool(int slot, Vector3 c, Vector3 n, float angle, float maxR, float tau, float seed, float aspect, float armSpeed, Vector4 arms01, Vector4 arms23, float start, float stopAt, float refR = 0f, bool shallow = false, float off = 0f, float drop = 0f)
        {
            float all = Plugin.AllSize.Value;
            maxR *= all; arms01.y *= all; arms01.w *= all; arms23.y *= all; arms23.w *= all;
            Axes(n, angle, out var right, out var fwd);
            fwd = -fwd;
            float reach = maxR * 1.6f;
            reach = Mathf.Max(reach, Mathf.Max(Mathf.Max(arms01.y, arms01.w), Mathf.Max(arms23.y, arms23.w)) + maxR * 0.6f + 0.02f);
            if (refR > 0f) reach = Mathf.Max(reach, maxR * 1.45f * Mathf.Max(1f, aspect));
            float depth = shallow ? Mathf.Clamp(off + 0.03f, 0.05f, Mathf.Clamp(drop * 0.7f, 0.05f, 0.25f)) : Mathf.Clamp(Mathf.Max(Plugin.BoxDepth.Value * 0.6f, off * 1.2f + 0.04f), 0.06f, 0.28f);
            PutOwn(Puddles, slot, c, new Vector3(reach, depth, reach), right, n, fwd, new Vector4(start, tau, seed, maxR), arms01, arms23, new Vector4(stopAt, aspect, armSpeed, refR * all));
        }

        internal static void PutDrag(Vector3 a, Vector3 b, Vector3 n, float width, float wetA, float wetB, float mid, float seed, float strength)
        {
            var k = Drags;
            if (k == null) return;
            Vector3 along = Vector3.ProjectOnPlane(b - a, n);
            float l = along.magnitude;
            if (l < 0.05f) return;
            along /= l;
            Vector3 right = Vector3.Cross(n, along).normalized;
            const float ov = 0.05f;
            float depth = Slim(width, Mathf.Clamp(Plugin.BoxDepth.Value * 0.5f, 0.05f, 0.15f));
            int slot = Alloc(k, NewId());
            PutOwn(k, slot, (a + b) * 0.5f, new Vector3(width * 0.5f * 1.3f, depth, l * 0.5f + ov), right, n, along,
                new Vector4(Time.time, seed, Mathf.Clamp01(wetA), Mathf.Clamp01(wetB)), new Vector4(mid, strength, width, ov), Vector4.zero, Vector4.zero);
        }

        internal static void PutSplat(Vector3 p, Vector3 n, Vector3 along, float r, float stretch, int kind = 0)
        {
            var k = Splats;
            if (k == null) return;
            r *= Plugin.AllSize.Value;
            Vector3 right = Vector3.Cross(n, along).normalized;
            SplatBox(p, along, r, stretch, UnityEngine.Random.value, UnityEngine.Random.value, UnityEngine.Random.value, out var c, out float hx, out float hz, out var d3, kind);
            float depth = Slim(Mathf.Max(hx, hz), Mathf.Clamp(Plugin.BoxDepth.Value * 0.5f, 0.04f, 0.15f));
            int slot = Alloc(k, NewId());
            Remember(k, slot, p, n, r, false);
            PutOwn(k, slot, c, new Vector3(hx, depth, hz), right, n, along, new Vector4(Time.time, stretch, UnityEngine.Random.Range(1f, 90f), r), d3, Vector4.zero, Vector4.zero);
        }

        internal static bool PutPrint(Vector3 p, Vector3 n, Vector3 along, float halfLen, int cell, bool left)
        {
            if (Stamped == null || BootTex == null) return false;
            Vector3 right = Vector3.Cross(n, along).normalized;
            int slot = AllocIn(Stamped, NewId(), Stamped.Cap / 2, Stamped.Cap, ref stampSmallNext);
            if (slot < 0) return false;
            if (Stamped.MH != null) Stamped.MH[slot] = 0f;
            PutOwn(Stamped, slot, p, new Vector3(halfLen * 0.5f, 0.06f, halfLen), right, n, along,
                new Vector4(Time.time, 0f, UnityEngine.Random.Range(0f, 90f), halfLen), new Vector4(cell, 3f, 0.5f, 0f), left ? new Vector4(1f, 0f, 1f, 0f) : Vector4.zero, Vector4.zero);
            return true;
        }

        static void Remember(Kind k, int slot, Vector3 p, Vector3 n, float half, bool big)
        {
            if (k.MH == null || slot < 0 || slot >= k.Cap) return;
            bool keep = big || UnityEngine.Random.value < Plugin.LeftoverSmall.Value;
            k.MH[slot] = keep ? half : 0f;
            if (keep) { k.MP[slot] = p; k.MN[slot] = n; }
        }

        internal static int LeftoversMade;
        static void Leave(Kind k, int s)
        {
            float h = k.MH[s];
            k.MH[s] = 0f;
            LeaveData(h, k.MP[s], k.MN[s]);
        }
        static void LeaveData(float h, Vector3 p, Vector3 n)
        {
            if (h <= 0f || Leftovers == null) return;
            Axes(n, UnityEngine.Random.Range(0f, 360f), out var right, out var fwd);
            float r = Mathf.Clamp(h * 0.7f, 0.02f, 0.45f);
            PutRaw(Leftovers, Alloc(Leftovers, NewId()), p, n, right, fwd, r, r, 0.04f + r * 0.5f, RandomTile(Leftovers));
            LeftoversMade++;
        }

        internal static void SplatBox(Vector3 p, Vector3 along, float r, float st, float a, float b, float m, out Vector3 c, out float hx, out float hz, out Vector4 d3, int kind = 0)
            => SplatPick.Box(p, along, r, st, a, b, m, kind, out c, out hx, out hz, out d3);

        internal static void PutStreak(int slot, Vector3 p, Vector3 n, Vector3 down, float w, float len, float start, float dur, bool falls, float tan0 = 0f, float k = 0.03f, bool goesOn = false)
        {
            w *= Plugin.AllSize.Value;
            Vector3 right = Vector3.Cross(n, down).normalized;
            float X = tan0 * k * (1f - Mathf.Exp(-len / Mathf.Max(k, 1e-3f)));
            var size = new Vector3(w * 4f + Mathf.Abs(X), Slim(w * 4f + Mathf.Abs(X), Mathf.Max(0.05f, Plugin.BoxDepth.Value)), len * 0.5f + w * 1.6f);
            float seed = UnityEngine.Random.Range(1f, 90f) * (falls ? -1f : 1f);
            PutOwn(Streaks, slot, p + down * (len * 0.5f) + right * (X * 0.5f), size, right, n, down, new Vector4(start, dur, seed, w), new Vector4(tan0, k, X * 0.5f, 0f), new Vector4(goesOn ? 1f : 0f, 0f, 0f, 0f), Vector4.zero);
        }

        const float RillM = 0.012f;
        internal static void PutRill(Vector3 p, Vector3 n, Vector3 dir, float len, float wa, float wb, float start, float dur, bool stops)
        {
            if (Rills == null) return;
            wa *= Plugin.AllSize.Value; wb *= Plugin.AllSize.Value;
            float hx = Mathf.Max(wa, wb) * 1.6f + 0.002f;
            PutOwn(Rills, Alloc(Rills, NewId()), p + dir * (len * 0.5f), new Vector3(hx, 0.03f, len * 0.5f + RillM), Vector3.Cross(n, dir).normalized, n, dir,
                new Vector4(start, dur, UnityEngine.Random.Range(1f, 90f), len), new Vector4(wa, wb, stops ? 1f : 0f, 0f), Vector4.zero, Vector4.zero);
        }
        internal static int PutSpill(int slot, int id, Vector3 lip, Vector3 outN, Vector3 down, float x0, float x1, float high, float poolStart, float tau, float seed, Vector3 q, float d, float speed, float far, float strand, bool air, float stopAt)
        {
            if (Rills == null) return -1;
            if (slot < 0 || !Owns(Rills, slot, id)) slot = Alloc(Rills, id);
            Vector3 t = Vector3.Cross(outN, down).normalized; float xc = (x0 + x1) * 0.5f;
            PutOwn(Rills, slot, lip + t * xc + down * (high * 0.5f), new Vector3((x1 - x0) * 0.5f, 0.03f, high * 0.5f + RillM), t, outN, down,
                new Vector4(poolStart, tau, seed, high), new Vector4(q.x, q.y, q.z, 1f), new Vector4(d, speed, far, strand), new Vector4(xc, air ? 1f : 0f, stopAt, 0f));
            return slot;
        }

        static int hfx = -1;
        internal static bool Hfx { get { if (hfx < 0) hfx = ModFind.Type("HollywoodFX.Plugin") != null ? 1 : 0; return hfx == 1; } }

        internal static void ApplyShapes()
        {
            foreach (var k in all) Shape(k);
        }

        static void Shape(Kind k)
        {
            bool own = Plugin.OwnShapes.Value && Tex.WorldUsable && k.Own != null && k.MainProp != null
                && !(k.PreferGame && Plugin.HfxPictures.Value && Hfx);
            foreach (var mat in k.Mats)
                foreach (var kv in k.Original)
                {
                    if (own && kv.Key == k.MainProp) { mat.SetTexture(kv.Key, k.Own); mat.SetTextureScale(kv.Key, Vector2.one); mat.SetTextureOffset(kv.Key, Vector2.zero); }
                    else if (own && IsNormalProp(kv.Key) && kv.Value != null) mat.SetTexture(kv.Key, Tex.FlatNormal);
                    else { mat.SetTexture(kv.Key, kv.Value); if (kv.Key == k.MainProp) { mat.SetTextureScale(kv.Key, k.MainScale); mat.SetTextureOffset(kv.Key, k.MainOffset); } }
                }
            k.UsingOwn = own;
        }

        static void Dirty()
        {
            if (cams == null) return;
            foreach (var c in cams) c.Value.IsStaticBufferDirty = true;
        }

        internal static int Alloc(Kind k, int id)
        {
            if (k.OneShot) Settle(k);
            int s = k.Next;
            int prevNext = k.Next, prevOwner = k.Owner[s];
            k.Next = (k.Next + 1) % k.Cap;
            if (prevOwner == 0) k.Live++;
            else if (k.MH != null)
            {
                if (k.OneShot) { k.PendMH = k.MH[s]; k.PendMP = k.MP[s]; k.PendMN = k.MN[s]; k.PendLeave = true; k.MH[s] = 0f; }
                else Leave(k, s);
            }
            if (k.OneShot) { k.PendSlot = s; k.PendOwner = prevOwner; k.PendNext = prevNext; }
            k.Owner[s] = id;
            return s;
        }
        static void Settle(Kind k)
        {
            if (k.PendSlot < 0) return;
            k.PendSlot = -1;
            if (!k.PendLeave) return;
            k.PendLeave = false;
            LeaveData(k.PendMH, k.PendMP, k.PendMN);
        }
        static bool GiveBack(Kind k, int slot)
        {
            if (!k.OneShot || k.PendSlot != slot) return false;
            k.PendSlot = -1;
            k.Next = k.PendNext;
            k.Owner[slot] = k.PendOwner;
            if (k.PendOwner == 0) k.Live--;
            if (k.MH != null) { if (k.PendLeave) { k.MH[slot] = k.PendMH; k.MP[slot] = k.PendMP; k.MN[slot] = k.PendMN; } else k.MH[slot] = 0f; }
            k.PendLeave = false;
            GivenBack++;
            return true;
        }
        internal static int GivenBack, SmallDropsLeft;

        internal static int AllocFree(Kind k, int id)
        {
            for (int i = 0; i < k.Cap; i++)
            {
                int s = (k.Next + i) % k.Cap;
                if (k.Owner[s] != 0) continue;
                k.Next = (s + 1) % k.Cap;
                k.Owner[s] = id; k.Live++;
                return s;
            }
            return Alloc(k, id);
        }

        internal static int AllocIn(Kind k, int id, int from, int to, ref int next)
        {
            to = Mathf.Min(to, k.Cap);
            if (next < from || next >= to) next = from;
            int s = next;
            next = s + 1 >= to ? from : s + 1;
            if (k.Owner[s] == 0) k.Live++;
            else if (k.MH != null) Leave(k, s);
            k.Owner[s] = id;
            return s;
        }

        internal static bool Where(Kind k, int slot, out Vector3 c, out Vector3 n)
        {
            c = n = Vector3.zero;
            if (k == null || slot < 0 || slot >= k.Cap || k.Meshes == null) return false;
            var m = k.Meshes[slot / k.ChunkSize];
            if (m == null || m.Mesh == null) return false;
            int b = (slot % k.ChunkSize) * 24;
            Vector3 size = m.Normals[b];
            if (size.x <= 1e-4f || size.z <= 1e-4f) return false;
            Vector4 u0 = m.Uvs0[b], u1 = m.Uvs1[b], u2 = m.Uvs2[b];
            c = new Vector3(u0.w, u1.w, u2.w);
            n = new Vector3(u1.x, u1.y, u1.z);
            return true;
        }

        internal static Vector4 Data(Kind k, int slot)
        {
            var m = k.Meshes[slot / k.ChunkSize];
            return m == null ? Vector4.zero : m.Tangents[(slot % k.ChunkSize) * 24];
        }

        internal static bool Wash(Kind k, int slot, float ratio)
        {
            if (k == null || slot < 0 || slot >= k.Cap || ratio <= 0f || ratio >= 1f) return false;
            int ci = slot / k.ChunkSize;
            var m = k.Meshes[ci];
            if (m == null || m.Mesh == null) return false;
            int b = (slot % k.ChunkSize) * 24;
            Vector3 size = m.Normals[b];
            if (size.x <= 1e-4f || size.z <= 1e-4f) return false;
            Vector4 u0 = m.Uvs0[b], u1 = m.Uvs1[b], u2 = m.Uvs2[b];
            Vector3 c = new Vector3(u0.w, u1.w, u2.w), right = new Vector3(u0.x, u0.y, u0.z), up = new Vector3(u1.x, u1.y, u1.z), along = new Vector3(u2.x, u2.y, u2.z);
            size.x *= ratio; size.z *= ratio;
            Vector4 data = m.Tangents[b]; data.w *= ratio;
            Span<Vector3> vv = stackalloc Vector3[24];
            var mv = m.Vertices;
            Mem.Get(mv, b, vv);
            for (int i = 0; i < 24; i++) { Vector3 d = vv[i] - c; vv[i] = c + right * (Vector3.Dot(d, right) * ratio) + up * Vector3.Dot(d, up) + along * (Vector3.Dot(d, along) * ratio); }
            Mem.Put(mv, b, (ReadOnlySpan<Vector3>)vv);
            Mem.Fill(m.Normals, b, 24, size);
            Mem.Fill(m.Tangents, b, 24, data);
            for (int i = 0; i < 24; i++)
            {
                if (k == Puddles)
                {
                    Vector4 a = k.Uv3[ci][b + i]; a.y *= ratio; a.w *= ratio; k.Uv3[ci][b + i] = a;
                    Vector4 a2 = k.Uv4[ci][b + i]; a2.y *= ratio; a2.w *= ratio; k.Uv4[ci][b + i] = a2;
                }
                else if (k == Drags)
                {
                    Vector4 a = k.Uv3[ci][b + i]; a.z *= ratio; k.Uv3[ci][b + i] = a;
                }
                else if (k == Streaks)
                {
                    Vector4 a = k.Uv3[ci][b + i]; a.z *= ratio; k.Uv3[ci][b + i] = a;
                }
            }
            k.Dirty = true;
            k.ChunkDirty[ci] = true;
            return true;
        }

        internal static void Free(Kind k, int slot, int id)
        {
            if (!Owns(k, slot, id)) return;
            k.Owner[slot] = 0; k.Live--;
            if (k.MH != null) k.MH[slot] = 0f;
            PutOwn(k, slot, Vector3.zero, new Vector3(1e-5f, 1e-5f, 1e-5f), Vector3.right, Vector3.up, Vector3.forward, Vector4.zero, Vector4.zero, Vector4.zero, Vector4.zero);
        }

        internal static void PutWound(int slot, Vector3 p, Vector3 n, Vector3 fix, float r, float seed, float hitAt, float bleedEnd, float trail, float speed, Flow f)
        {
            r *= Plugin.AllSize.Value;
            Vector3 down = f.Along(n, fix), right = Vector3.Cross(n, down).normalized;
            bool runs = f.Start < Flow.Stopped * 0.5f;
            float depth = Mathf.Max(0.07f, r * 4f);
            float x0 = -r * 3f, x1 = r * 3f, z0 = -1.8f * r, z1 = runs ? trail + r : 1.8f * r;
            if (Mathf.Abs(f.Cur) > 0.01f) z0 = -2.4f * r;
            Vector4 d4 = Vector4.zero;
            if (f.HasOld)
            {
                float reach = trail * (1f - Mathf.Exp(-Mathf.Max(0f, f.OldT - 0.8f) * Mathf.Max(speed, 0.01f))) + r, da = f.OldFromCur;
                float ox = Mathf.Sin(da) * reach, oz = Mathf.Cos(da) * reach;
                x0 = Mathf.Min(x0, ox - r * 1.6f); x1 = Mathf.Max(x1, ox + r * 1.6f); z0 = Mathf.Min(z0, oz - r * 1.6f); z1 = Mathf.Max(z1, oz + r * 1.6f);
                d4.z = da; d4.w = f.OldT;
            }
            float mx = (x0 + x1) * 0.5f, mz = (z0 + z1) * 0.5f;
            d4.x = -mx; d4.y = -mz;
            PutOwn(Wounds, slot, p + right * mx + down * mz, new Vector3((x1 - x0) * 0.5f, depth, (z1 - z0) * 0.5f), right, n, down, new Vector4(hitAt, r, seed, bleedEnd), new Vector4(trail, speed, -f.Cur, runs ? f.Start : -1f), d4, Vector4.zero);
        }

        internal static void Hide(Kind k, int slot, Vector3 pos)
        {
            Put(k, slot, pos, Vector3.up, Vector3.right, Vector3.forward, 1e-4f, 1e-4f, 1e-4f, 0);
        }

        internal static bool Registered(Kind k, int slot)
        {
            int c = slot / k.ChunkSize;
            return meshes != null && meshes.TryGetValue(k.Mats[c], out var m) && m == k.Meshes[c] && m.Mesh != null;
        }

        internal static bool Owns(Kind k, int slot, int id) => k != null && slot >= 0 && slot < k.Cap && k.Owner[slot] == id;

        internal static int RandomTile(Kind k) => UnityEngine.Random.Range(0, k.UsingOwn ? k.OwnCols : k.GameRows * k.GameCols);

        static int stampBigNext, stampSmallNext;
        internal static int DripStamps, FloorStamps, BlastStamps;
        internal const int StampLarge = 0, StampMedium = 1, StampDrops = 2, StampSpray = 3, ImpactRound = 4, ImpactAngled = 5, WallDrips = 6, FloorHeavy = 7, BlastBurst = 8;
        internal const int SprayDirectional = 9;
        internal static bool Drips => Stamped != null && DripAtlas != null;
        static readonly float[] DripHitV = { 0.684f, 0.798f, 0.692f, 0.711f, 0.719f, 0.816f, 0.685f, 0.669f, 0.66f, 0.766f, 0.673f, 0.763f, 0.563f, 0.66f, 0.749f, 0.729f, 0.582f, 0.591f, 0.581f, 0.553f, 0.581f, 0.669f, 0.651f, 0.613f };
        static readonly float[] FloorHitV = { 0.272f, 0.267f, 0.309f, 0.279f, 0.287f, 0.304f, 0.339f, 0.317f, 0.155f, 0.17f, 0.197f, 0.307f, 0.221f, 0.189f, 0.239f, 0.366f, 0.181f, 0.269f, 0.243f, 0.289f, 0.315f, 0.204f, 0.428f, 0.389f };
        internal const float AngledHit = 0.22f;
        internal static bool Stamps => Stamped != null || (Spatter != null && Spatter.Grid && Spatter.UsingOwn);
        internal static bool Impacts => Stamped != null && ImpactAtlas != null;
        internal static int StampTile(int group) => group * 16 + UnityEngine.Random.Range(0, 16);
        static readonly int[] FloorKeep = { 0, 2, 5, 8, 9, 10, 11, 12, 13, 14, 15, 17, 18, 22 };
        internal static void Stamp(Vector3 p, Vector3 n, Vector3 along, float half, int group, float spread = -1f)
        {
            if (!Stamps) return;
            bool dirSpray = group == SprayDirectional;
            if (dirSpray) group = StampSpray;
            half *= Plugin.AllSize.Value;
            if (group == ImpactAngled) half *= Plugin.AngledSize.Value;
            along = Vector3.ProjectOnPlane(along, n);
            if (along.sqrMagnitude < 1e-6f) Axes(n, UnityEngine.Random.Range(0f, 360f), out _, out along);
            along.Normalize();
            Vector3 right = Vector3.Cross(n, along).normalized;
            if (group == StampMedium) group =
                Impacts ? (UnityEngine.Random.value < 0.5f ? ImpactRound : ImpactAngled) : StampSpray;
            bool impact = group == ImpactRound || group == ImpactAngled;
            if (impact && !Impacts) group = group == ImpactRound ? StampDrops : StampSpray;
            float dripDur = 0f;
            if (group == WallDrips)
            {
                Vector3 up = Vector3.ProjectOnPlane(Vector3.up, n);
                if (!Drips || Mathf.Abs(n.y) > 0.5f || up.sqrMagnitude < 0.05f) group = StampLarge;
                else { along = up.normalized; right = Vector3.Cross(n, along).normalized; }
            }
            if (group == FloorHeavy && (!Drips || n.y < 0.5f)) group = StampLarge;
            if (group == BlastBurst && !Drips) group = StampLarge;
            impact = group == ImpactRound || group == ImpactAngled;
            if (group == ImpactRound && Plugin.RoundVariety.Value)
            {
                Axes(n, UnityEngine.Random.Range(0f, 360f), out _, out along);
                along = Vector3.ProjectOnPlane(along, n).normalized;
                right = Vector3.Cross(n, along).normalized;
                float r = UnityEngine.Random.value;
                half *= Mathf.Lerp(0.55f, 1.45f, r * r);
            }
            if (group == FloorHeavy && Plugin.RoundVariety.Value)
            {
                along = Quaternion.AngleAxis(UnityEngine.Random.Range(-35f, 35f), n) * along;
                along = Vector3.ProjectOnPlane(along, n).normalized;
                right = Vector3.Cross(n, along).normalized;
                half *= UnityEngine.Random.Range(0.65f, 1.35f);
            }
            if (Stamped == null)
            {
                PutRaw(Spatter, Alloc(Spatter, NewId()), p, n, right, along, half, half, 0.05f + half * 0.12f, StampTile(group));
                return;
            }
            float atlas = 0f, hitV = 0.5f, cell;
            if (impact)
            {
                atlas = 1f;
                int ig = group == ImpactRound ? DecalPick.GRound : DecalPick.GAngled, ix = DecalPick.Pick(ig);
                if (ix < 0) return;
                cell = DecalPick.Cell(ig, ix);
                if (group == ImpactAngled) hitV = AngledHit;
            }
            else if (group == FloorHeavy)
            {
                atlas = 2f;
                int fc = DecalPick.Pick(DecalPick.GFloor);
                if (fc < 0) return;
                cell = 24 + fc; hitV = FloorHitV[fc];
                FloorStamps++;
            }
            else if (group == BlastBurst)
            {
                atlas = 2f;
                int bx = DecalPick.Pick(DecalPick.GBlast); if (bx < 0) return;
                cell = DecalPick.Cell(DecalPick.GBlast, bx); hitV = 0.5f;
                BlastStamps++;
            }
            else if (group == WallDrips)
            {
                atlas = 2f;
                int dc = DecalPick.Pick(DecalPick.GDrips);
                if (dc < 0) return;
                cell = dc; hitV = DripHitV[dc];
                float speed = UnityEngine.Random.Range(0.18f, 0.45f) * Plugin.FlowSpeed.Value * Plugin.WallRunSpeed.Value;
                dripDur = hitV * 2f * half / Mathf.Max(speed, 0.01f);
                DripStamps++;
            }
            else if (dirSpray && group == StampSpray)
            {
                int dx = DecalPick.Pick(DecalPick.GDirSpray); if (dx < 0) return;
                cell = DecalPick.Cell(DecalPick.GDirSpray, dx);
            }
            else
            {
                int sg = group == StampDrops ? DecalPick.GDrops : group == StampSpray ? DecalPick.GSpray : DecalPick.GLarge;
                int sx = DecalPick.Pick(sg); if (sx < 0) return;
                cell = DecalPick.Cell(sg, sx);
            }
            if (spread < 0f) spread = (impact ? 0.05f : 0.08f) + half * (impact ? 0.9f : 0.45f);
            if (!Plugin.SpreadingSplats.Value) spread = 0f;
            Vector3 c = p + along * (0.5f - hitV) * 2f * half;
            float depth = Slim(half, Mathf.Clamp(Plugin.BoxDepth.Value * 0.5f, 0.05f, 0.2f));
            int half2 = Stamped.Cap / 2;
            bool bigOne = group == StampLarge || group == StampMedium || group == WallDrips || group == FloorHeavy || group == BlastBurst;
            int slot = bigOne ? AllocIn(Stamped, NewId(), 0, half2, ref stampBigNext) : AllocIn(Stamped, NewId(), half2, Stamped.Cap, ref stampSmallNext);
            Remember(Stamped, slot, p, n, half, bigOne);
            Vector4 m4 = Vector4.zero;
            float hx = half, hz = half;
            if (Plugin.TightStamps.Value)
            {
                int ai = Mathf.Clamp((int)atlas, 0, CellRects.M.Length - 1), ce = Mathf.Clamp((int)cell, 0, 63);
                var M = CellRects.M[ai];
                m4 = new Vector4(M[ce * 4], M[ce * 4 + 1], M[ce * 4 + 2], M[ce * 4 + 3]);
                c += right * ((m4.x - m4.z) * half) + along * ((m4.y - m4.w) * half);
                hx = half * (1f - m4.x - m4.z); hz = half * (1f - m4.y - m4.w);
                if (hx < 1e-4f || hz < 1e-4f) { m4 = Vector4.zero; hx = hz = half; c = p + along * (0.5f - hitV) * 2f * half; }
            }
            PutOwn(Stamped, slot, c, new Vector3(hx, depth, hz), right, n, along,
                new Vector4(Time.time, spread, UnityEngine.Random.Range(0f, 90f), half), new Vector4(cell, atlas, hitV, dripDur), m4, Vector4.zero);
        }

        internal static void GameWallBlood(Vector3 p, Vector3 n)
        {
            if (R == null) return;
            try { R.EmitBloodOnEnvironment(p, n); GameWall++; } catch { }
        }
        internal static int GameWall;

        static bool OnWorld(Kind k) => k != Wounds && k != Flesh && k != CutEdges;
        internal static void Put(Kind k, int slot, Vector3 pos, Vector3 up, Vector3 right, Vector3 fwd, float halfX, float halfZ, float halfH, int tile)
        {
            float all = Plugin.AllSize.Value;
            PutRaw(k, slot, pos, up, right, fwd, halfX * all, halfZ * all, halfH * Mathf.Max(1f, all), tile);
        }
        static void PutRaw(Kind k, int slot, Vector3 pos, Vector3 up, Vector3 right, Vector3 fwd, float halfX, float halfZ, float halfH, int tile)
        {
            if (slot < 0 || slot >= k.Cap) return;
            if (OnWorld(k) && halfX > 1e-4f) WinterSnow.Lift(ref pos, up);
            int ci = slot / k.ChunkSize;
            var m = k.Meshes[ci];
            if (m == null || m.Mesh == null) return;
            bool crowded = Crowded(k, slot, pos, Mathf.Max(halfX, halfZ));
            if (crowded && GiveBack(k, slot)) { if (k.DropsWhenFull) SmallDrops(pos, up, right, fwd, Mathf.Max(halfX, halfZ)); return; }
            if (!crowded && k.OneShot && k.PendSlot == slot) Settle(k);
            if (halfX > halfZ) { var t = right; right = fwd; fwd = t; float f = halfX; halfX = halfZ; halfZ = f; }
            int cols = k.Cols, rows = k.Rows;
            if (k.UsingOwn && k.Grid)
            {
                tile = Mathf.Abs(tile) % (rows * cols);
                halfX = halfZ;
                if (Plugin.FlipStamps.Value) { right = -right; fwd = -fwd; }
            }
            else if (k.UsingOwn)
            {
                int row = 0;
                if (rows > 1 && halfX > 1e-6f) row = Mathf.Clamp(Mathf.RoundToInt(Mathf.Log(halfZ / halfX, 2f)), 0, rows - 1);
                tile = row * cols + Mathf.Abs(tile) % cols;
                halfX = halfZ;
                if (row > 0 && Plugin.StreakTurn.Value) { var t = right; right = fwd; fwd = t; }
            }
            else
            {
                halfX = halfZ = Mathf.Sqrt(halfX * halfZ);
                tile = Mathf.Abs(tile) % (rows * cols);
            }
            if (halfX > 1e-3f) halfH = Mathf.Max(halfH, Slim(Mathf.Max(halfX, halfZ), Plugin.BoxDepth.Value));
            var size = crowded ? Vector3.zero : new Vector3(halfX, halfH, halfZ);
            DeferredDecalMeshHelper.GenerateVerts(verts, pos, size, right, up, fwd);
            int tc = tile % cols, tr = tile / cols;
            var rect = new Vector4((float)tc / cols, (float)tr / rows, (float)(tc + 1) / cols, (float)(tr + 1) / rows);
            var u0 = new Vector4(right.x, right.y, right.z, pos.x);
            var u1 = new Vector4(up.x, up.y, up.z, pos.y);
            var u2 = new Vector4(fwd.x, fwd.y, fwd.z, pos.z);
            int b = (slot % k.ChunkSize) * 24;
            Mem.Copy(verts, m.Vertices, b, 24);
            Mem.Fill(m.Normals, b, 24, size);
            Mem.Fill(m.Tangents, b, 24, rect);
            Mem.Fill(m.Uvs0, b, 24, u0);
            Mem.Fill(m.Uvs1, b, 24, u1);
            Mem.Fill(m.Uvs2, b, 24, u2);
            k.Dirty = true;
            k.ChunkDirty[ci] = true;
        }

        internal static void PutRound(Kind k, int slot, Vector3 pos, Vector3 n, float half, float halfH, int tile, float angle)
        {
            Axes(n, angle, out var right, out var fwd);
            Put(k, slot, pos, n, right, fwd, half, half, halfH, tile);
        }

        internal static void Axes(Vector3 n, float angle, out Vector3 right, out Vector3 fwd)
        {
            right = Vector3.Cross(n, Mathf.Abs(Vector3.Dot(n, Vector3.up)) > 0.999f ? Vector3.right : Vector3.up).normalized;
            fwd = Vector3.Cross(n, right).normalized;
            if (angle != 0f)
            {
                var q = Quaternion.AngleAxis(angle, n);
                right = q * right; fwd = q * fwd;
            }
        }

        internal static void Flush()
        {
            Shader.SetGlobalFloat(timeId, Time.time);
            Shader.SetGlobalFloat(noDryId, Plugin.BloodDries.Value ? 0f : 1f);
            Shader.SetGlobalFloat(dryMulId, Plugin.DryTime.Value);
            Shader.SetGlobalFloat(lightenId, Plugin.OldLighter.Value);
            if (!Ready) return;
            float now = Time.time;
            if (now >= nextCheck && stashed.Count == 0)
            {
                nextCheck = now + 1f;
                bool readd = false;
                foreach (var k in all)
                    for (int c = 0; c < k.Mats.Length; c++)
                        if (k.Meshes[c] == null || k.Meshes[c].Mesh == null || !meshes.ContainsKey(k.Mats[c]))
                        {
                            int cs = k.ChunkSize;
                            k.Meshes[c] = NewChunk(cs);
                            Array.Clear(k.Owner, c * cs, cs);
                            if (k.MH != null) Array.Clear(k.MH, c * cs, Mathf.Min(cs, k.MH.Length - c * cs));
                            if (k.Uv3 != null) { k.Uv3[c] = Zeros(cs); k.Uv4[c] = Zeros(cs); k.Uv5[c] = Zeros(cs); }
                            meshes[k.Mats[c]] = k.Meshes[c];
                            readd = true;
                        }
                if (readd) foreach (var k in all) { k.Live = 0; foreach (var o in k.Owner) if (o != 0) k.Live++; }
                if (readd) { Dirty(); Plugin.Log.LogInfo("[BloodFlow] the game cleared its decals - world blood registered again"); }
            }
            int budget = 8;
            foreach (var k in all)
            {
                if (IsBodyKind(k)) continue;
                if (!k.Dirty || now < k.NextUpload) continue;
                if (budget <= 0) break;
                Upload(k, ref budget, now);
            }
        }
        static bool IsBodyKind(Kind k) => k != null && (ReferenceEquals(k, Wounds) || ReferenceEquals(k, Flesh) || ReferenceEquals(k, CutEdges));
        internal static void FlushBodies()
        {
            if (!Ready) return;
            float now = Time.time; int budget = int.MaxValue;
            if (Wounds != null && Wounds.Dirty) Upload(Wounds, ref budget, now);
            if (Flesh != null && Flesh.Dirty) Upload(Flesh, ref budget, now);
            if (CutEdges != null && CutEdges.Dirty) Upload(CutEdges, ref budget, now);
        }
        static void Upload(Kind k, ref int budget, float now)
        {
            {
                k.Dirty = false;
                k.NextUpload = now + k.UploadEvery;
                for (int c = 0; c < k.Meshes.Length; c++)
                    if (k.ChunkDirty[c])
                    {
                        if (budget <= 0) { k.Dirty = true; k.NextUpload = now; break; }
                        budget--;
                        k.ChunkDirty[c] = false;
                        var mm = k.Meshes[c];
                        if (mm.Mesh == nothing) { Fill(mm, k.ChunkSize, k.ChunkSize < Chunk); Dirty(); }
                        int before = -1, idxBefore = -1;
                        if (logChunks > 0) { try { before = mm.VertexCount; idxBefore = (int)mm.Mesh.GetIndexCount(0); } catch { } }
                        if (SetVertexCount) { try { if (mm.VertexCount != mm.Vertices.Length) mm.VertexCount = mm.Vertices.Length; } catch (Exception e) { if (logChunks > 0) Plugin.Log.LogWarning("[BloodFlow] VertexCount not set: " + e.Message); } }
                        mm.UpdateInnerMesh();
                        if (logChunks > 0) { logChunks--; try { Plugin.Log.LogInfo($"[BloodFlow] chunk upload {k.Name} {c}: VertexCount {before} -> {mm.VertexCount}, indices {idxBefore} -> {mm.Mesh.GetIndexCount(0)}, uv0 {mm.Uvs0.Count}; after upload: " + Layout(mm.Mesh)); } catch { } }
                        if (k.Uv3 != null) { mm.Mesh.SetUVs(3, k.Uv3[c]); mm.Mesh.SetUVs(4, k.Uv4[c]); mm.Mesh.SetUVs(5, k.Uv5[c]); }
                    }
            }
        }

        internal static string Summary()
        {
            if (!Ready) return "world off";
            return $"kept: stains {Stains.Live}, drops {Drops.Live}, pools {Pools.Live}, runs {Runs.Live}, spatter {Spatter.Live}, needles {Needles.Live}, smears {Smears.Live}, flows {Flows.Live}, shader runs {(Streaks != null ? Streaks.Live : 0)}, shader pools {(Puddles != null ? Puddles.Live : 0)}, shader drops {(Splats != null ? Splats.Live : 0)}, stamps {(Stamped != null ? Stamped.Live : 0)} (wall drip splats made {DripStamps}, floor impact splats made {FloorStamps}, explosion splats made {BlastStamps}), wet wounds {(Wounds != null ? Wounds.Live : 0)}, flesh wounds {(Flesh != null ? Flesh.Live : 0)} (made {Atsuko.BloodFlow.Flesh.Made}, deepened {Atsuko.BloodFlow.Flesh.Deepened})";
        }
    }
}
