using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Batch mode:
//   Unity.exe -batchmode -quit -projectPath <this> -executeMethod BloodFlowBuild.Bundle   -> Build/bloodandgore.bundle (blood + gore since 1.0.0)
//   Unity.exe -batchmode -quit -projectPath <this> -executeMethod BloodFlowBuild.Preview  -> Build/preview_<view>_<time>.png
//   env BF_VIEW = wall | floor | close | pool (default wall), BF_DEBUG = shader debug mode, BF_TIMES = "0.6,1.5,4,200"
public static class BloodFlowBuild
{
    const string Out = "Build";
    static readonly string[] Shaders = { "Assets/Shaders/BloodRun.shader", "Assets/Shaders/BloodPool.shader", "Assets/Shaders/BloodSplat.shader", "Assets/Shaders/BloodWound.shader", "Assets/Shaders/BloodFlesh.shader", "Assets/Shaders/BloodDrop.shader", "Assets/Shaders/BloodStream.shader", "Assets/Shaders/BloodSquib.shader", "Assets/Shaders/BloodMist.shader", "Assets/Shaders/BloodStamp.shader", "Assets/Shaders/BloodCrown.shader", "Assets/Shaders/BloodCutEdge.shader", "Assets/Gore/GoreBodyCopy.shader", "Assets/Shaders/BloodDrag.shader" };
    // the flesh shader's pictures (colour sRGB + height in alpha, tiling): those whose file is there go into the bundle, made the shader's
    // default textures; the plugin switches each on (_MuscleOn ...) when it finds it in the bundle
    static readonly (string path, string prop, string on)[] Pics = {
        ("Assets/Textures/FleshGut.png", "_GutTex", null), ("Assets/Textures/FleshMuscle.png", "_MuscleTex", "_MuscleOn"),
        ("Assets/Textures/FleshRibs.png", "_RibTex", "_RibsOn"), ("Assets/Textures/FleshLung.png", "_LungTex", "_LungOn") };
    static readonly (string path, bool srgb)[] Extra = { ("Assets/Textures/FleshMuscleDark.png", true), ("Assets/Textures/RimTorn.png", false), ("Assets/Textures/RimPhoto.png", true), ("Assets/Textures/BootPrints.png", false) };
    static readonly List<(string prop, string on, Texture2D tex)> pics = new List<(string, string, Texture2D)>();

    static void PreparePics()
    {
        pics.Clear();
        var props = new List<string>(); var texs = new List<Texture>();
        foreach (var (path, prop, on) in Pics)
        {
            if (!File.Exists(path)) continue;
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Default; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = false;
            ti.sRGBTexture = true; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Repeat; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 8;
            ti.maxTextureSize = 1024;
            var ps = ti.GetDefaultPlatformTextureSettings(); ps.format = TextureImporterFormat.BC7; ps.textureCompression = TextureImporterCompression.CompressedHQ; ti.SetPlatformTextureSettings(ps);
            ti.SaveAndReimport();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            pics.Add((prop, on, tex)); props.Add(prop); texs.Add(tex);
            Debug.Log($"[BloodFlowBuild] picture {path} {tex.width}x{tex.height} {tex.format}");
        }
        // 1.2.91.16: the dark flesh look's muscle picture (colour sRGB + height, like the others) and the torn rim (data, not sRGB:
        // r shade, g blood, b wet shine, a cover; unwrapped round its hole, so it repeats across and clamps up)
        foreach (var (path, srgb) in Extra)
        {
            if (!File.Exists(path)) { Debug.Log("[BloodFlowBuild] missing " + path); continue; }
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = TextureImporterType.Default; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = false;
            ti.sRGBTexture = srgb; ti.mipmapEnabled = true; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 8;
            ti.wrapModeU = TextureWrapMode.Repeat; ti.wrapModeV = srgb ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            ti.maxTextureSize = 2048;
            var ps = ti.GetDefaultPlatformTextureSettings(); ps.format = TextureImporterFormat.BC7; ps.textureCompression = TextureImporterCompression.CompressedHQ; ti.SetPlatformTextureSettings(ps);
            ti.SaveAndReimport();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Debug.Log($"[BloodFlowBuild] picture {path} {tex.width}x{tex.height} {tex.format}");
        }
        var si = (ShaderImporter)AssetImporter.GetAtPath(Shaders[4]);
        si.SetDefaultTextures(props.ToArray(), texs.ToArray());
        si.SaveAndReimport();
    }

    static Material FleshMat()
    {
        var m = new Material(AssetDatabase.LoadAssetAtPath<Shader>(Shaders[4]));
        foreach (var (prop, on, tex) in pics) { m.SetTexture(prop, tex); if (on != null) m.SetFloat(on, 1f); }
        return m;
    }

    static Material SplatMat(Texture atlas)
    {
        var m = new Material(AssetDatabase.LoadAssetAtPath<Shader>(Shaders[2]));
        m.SetTexture("_SplatAtlas", atlas);
        return m;
    }

    // 0.14.6: every shader's compile messages (batch mode does not stop on a broken shader)
    public static void CheckShaders()
    {
        foreach (var path in Shaders)
        {
            var sh = AssetDatabase.LoadAssetAtPath<Shader>(path);
            ShaderUtil.CompilePass(new Material(sh), 0, true);
            var msgs = ShaderUtil.GetShaderMessages(sh);
            Debug.Log($"[BloodFlowBuild] check {path}: {(ShaderUtil.ShaderHasError(sh) ? "ERRORS" : "ok")} ({msgs.Length} messages)");
            foreach (var m in msgs) Debug.Log($"[BloodFlowBuild]   {m.severity} line {m.line}: {m.message}");
        }
    }

    public static void Bundle()
    {
        Directory.CreateDirectory(Out);
        PrepareAtlas();
        PreparePics();
        PrepareStamps();
        var names = new List<string>(Shaders) { Atlas };
        if (File.Exists(Stamps)) names.Add(Stamps);
        if (File.Exists(Impacts)) names.Add(Impacts);
        if (File.Exists(Drips)) names.Add(Drips);
        foreach (var (path, _, _) in Pics) if (File.Exists(path)) names.Add(path);
        foreach (var (path, _) in Extra) if (File.Exists(path)) names.Add(path);
        // 1.0.0 (Blood & Gore): the gore shaders + models in the same bundle (was gore.bundle, GoreBuild.Bundle)
        GoreBuild.PrepareModels();
        foreach (var a in GoreBuild.Assets) if (File.Exists(a) && !names.Contains(a)) names.Add(a); else if (!File.Exists(a)) Debug.Log("[BloodFlowBuild] gore asset missing: " + a);
        var build = new AssetBundleBuild { assetBundleName = "bloodandgore.bundle", assetNames = names.ToArray() };
        var m = BuildPipeline.BuildAssetBundles(Out, new[] { build }, BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.ForceRebuildAssetBundle, BuildTarget.StandaloneWindows64);
        Debug.Log("[BloodFlowBuild] bundle " + (m != null ? "built" : "FAILED"));
        if (m == null) EditorApplication.Exit(1);
    }

    // decals in the same layout as the game's DeferredDecalRenderer static meshes (World.cs)
    sealed class Batch
    {
        public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
        public readonly List<Vector4> T = new List<Vector4>(), U0 = new List<Vector4>(), U1 = new List<Vector4>(), U2 = new List<Vector4>(), U3 = new List<Vector4>(), U4 = new List<Vector4>(), U5 = new List<Vector4>();
        readonly Vector3[] box = new Vector3[24];

        public void Add(Vector3 c, Vector3 size, Vector3 right, Vector3 up, Vector3 along, Vector4 data, Vector4 d3 = default, Vector4 d4 = default, Vector4 d5 = default)
        {
            Box(box, c, size, right, up, along);
            for (int i = 0; i < 24; i++)
            {
                V.Add(box[i]); N.Add(size); T.Add(data);
                U0.Add(new Vector4(right.x, right.y, right.z, c.x)); U1.Add(new Vector4(up.x, up.y, up.z, c.y)); U2.Add(new Vector4(along.x, along.y, along.z, c.z));
                U3.Add(d3); U4.Add(d4); U5.Add(d5);
            }
        }

        public Mesh Mesh()
        {
            var m = new Mesh { indexFormat = IndexFormat.UInt32 };
            m.SetVertices(V); m.SetNormals(N); m.SetTangents(T);
            m.SetUVs(0, U0); m.SetUVs(1, U1); m.SetUVs(2, U2); m.SetUVs(3, U3); m.SetUVs(4, U4); m.SetUVs(5, U5);
            m.triangles = Trigs(V.Count / 24);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 10000f);
            return m;
        }
    }

    static float Rnd(int k, int salt) => Mathf.Repeat(Mathf.Sin(k * 12.9898f + salt * 78.233f) * 43758.5453f, 1f);

    // same as World.SplatBox in the plugin (both use BloodShared/SplatPick.cs)
    static void SplatBox(Vector3 p, Vector3 along, float r, float st, float a, float b, float m, out Vector3 c, out float hx, out float hz, out Vector4 d3)
        => Atsuko.BloodFlow.SplatPick.Box(p, along, r, st, a, b, m, 0, out c, out hx, out hz, out d3);

    // the splat shader's atlas: a linear single-channel distance field, no mips, made the shader's default texture (goes into the bundle)
    const string Atlas = "Assets/Textures/SplatAtlas.png";
    static Texture2D PrepareAtlas()
    {
        var ti = (TextureImporter)AssetImporter.GetAtPath(Atlas);
        if (ti.sRGBTexture || ti.mipmapEnabled || ti.textureCompression != TextureImporterCompression.Uncompressed || ti.textureType != TextureImporterType.Default
            || ti.maxTextureSize != 2048 || ti.GetDefaultPlatformTextureSettings().format != TextureImporterFormat.R8)
        {
            ti.textureType = TextureImporterType.Default; ti.alphaSource = TextureImporterAlphaSource.None;
            ti.sRGBTexture = false; ti.mipmapEnabled = false; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Bilinear;
            ti.textureCompression = TextureImporterCompression.Uncompressed; ti.maxTextureSize = 2048;
            var ps = ti.GetDefaultPlatformTextureSettings(); ps.format = TextureImporterFormat.R8; ps.textureCompression = TextureImporterCompression.Uncompressed; ti.SetPlatformTextureSettings(ps);
            ti.SaveAndReimport();
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Atlas);
        Debug.Log($"[BloodFlowBuild] atlas {tex.width}x{tex.height} {tex.format}");
        var si = (ShaderImporter)AssetImporter.GetAtPath(Shaders[2]);
        si.SetDefaultTextures(new[] { "_SplatAtlas" }, new Texture[] { tex });
        si.SaveAndReimport();
        return tex;
    }

    // 0.14.0: the stamp atlas (tools/make_stamp_atlas.py): blood colour + thickness in alpha, 8 x 8 cells; world spatter (the game's
    // decal shader, as an own picture) and the squib shader's shapes. sRGB like Tex.cs's pictures, mipmapped (the squib reads a blurred mip)
    const string Stamps = "Assets/Textures/StampAtlas.png";
    static void PrepareStamps()
    {
        if (!File.Exists(Stamps)) { Debug.Log("[BloodFlowBuild] no stamp atlas"); return; }
        var ti = (TextureImporter)AssetImporter.GetAtPath(Stamps);
        ti.textureType = TextureImporterType.Default; ti.alphaSource = TextureImporterAlphaSource.FromInput; ti.alphaIsTransparency = true;
        ti.sRGBTexture = true; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4;
        ti.maxTextureSize = 4096; ti.isReadable = false;
        var ps = ti.GetDefaultPlatformTextureSettings(); ps.maxTextureSize = 4096; ps.format = TextureImporterFormat.BC7; ps.textureCompression = TextureImporterCompression.CompressedHQ; ti.SetPlatformTextureSettings(ps);
        ti.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Stamps);
        Debug.Log($"[BloodFlowBuild] stamps {tex.width}x{tex.height} {tex.format}");
        var si = (ShaderImporter)AssetImporter.GetAtPath(Shaders[7]);
        si.SetDefaultTextures(new[] { "_StampAtlas" }, new Texture[] { tex });
        si.SaveAndReimport();
        PrepareImpacts();
        PrepareDrips();
    }

    // 0.14.23: the wall drip atlas (tools/make_drip_atlas.py): r thickness, g reveal order, linear, two channels (BC5)
    const string Drips = "Assets/Textures/DripAtlas.png";
    static void PrepareDrips()
    {
        if (!File.Exists(Drips)) { Debug.Log("[BloodFlowBuild] no drip atlas"); return; }
        var ti = (TextureImporter)AssetImporter.GetAtPath(Drips);
        ti.textureType = TextureImporterType.Default; ti.alphaSource = TextureImporterAlphaSource.None; ti.alphaIsTransparency = false;
        ti.sRGBTexture = false; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4;
        ti.maxTextureSize = 4096; ti.isReadable = false; ti.npotScale = TextureImporterNPOTScale.None;   // 0.14.24: 4096 x 2048
        var ps = ti.GetDefaultPlatformTextureSettings(); ps.maxTextureSize = 4096; ps.format = TextureImporterFormat.BC5; ps.textureCompression = TextureImporterCompression.CompressedHQ; ti.SetPlatformTextureSettings(ps);
        ti.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Drips);
        Debug.Log($"[BloodFlowBuild] drips {tex.width}x{tex.height} {tex.format}");
    }

    // 0.14.6: the impact atlas (tools/make_impact_atlas.py): raw blood thickness in every channel, linear, one channel kept (BC4)
    const string Impacts = "Assets/Textures/ImpactAtlas.png";
    static void PrepareImpacts()
    {
        if (!File.Exists(Impacts)) { Debug.Log("[BloodFlowBuild] no impact atlas"); return; }
        var ti = (TextureImporter)AssetImporter.GetAtPath(Impacts);
        ti.textureType = TextureImporterType.Default; ti.alphaSource = TextureImporterAlphaSource.None; ti.alphaIsTransparency = false;
        ti.sRGBTexture = false; ti.mipmapEnabled = true; ti.wrapMode = TextureWrapMode.Clamp; ti.filterMode = FilterMode.Trilinear; ti.anisoLevel = 4;
        ti.maxTextureSize = 4096; ti.isReadable = false;
        var ps = ti.GetDefaultPlatformTextureSettings(); ps.maxTextureSize = 4096; ps.format = TextureImporterFormat.BC4; ps.textureCompression = TextureImporterCompression.CompressedHQ; ti.SetPlatformTextureSettings(ps);
        ti.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Impacts);
        Debug.Log($"[BloodFlowBuild] impacts {tex.width}x{tex.height} {tex.format}");
    }

    // 0.14.0: the wound burst (squib) at 6 ages, 3 kinds of cell (medium, large, spray), in front of a grey wall -> Build/preview_squib.png
    public static void PreviewSquib()
    {
        PrepareStamps();
        Directory.CreateDirectory(Out);
        var wm = new Material(Shader.Find("Standard")); wm.color = new Color(0.45f, 0.43f, 0.4f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = new Vector3(0, 1, 1.2f); wall.transform.localScale = new Vector3(6, 4, 0.2f);
        wall.GetComponent<Renderer>().sharedMaterial = wm;
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1f; sun.transform.rotation = Quaternion.Euler(35, 20, 0);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.3f, 0.3f, 0.33f);
        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.renderingPath = RenderingPath.DeferredShading; cam.allowHDR = true; cam.fieldOfView = 40; cam.backgroundColor = Color.black;
        cam.transform.position = new Vector3(0, 1, -2.2f); cam.transform.LookAt(new Vector3(0, 1, 0));
        var rt = new RenderTexture(1500, 760, 24, RenderTextureFormat.ARGBHalf); cam.targetTexture = rt;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var cl = new List<Vector2>(); var inf = new List<Vector4>(); var tr = new List<int>();
        float[] ages = { 0.04f, 0.2f, 0.38f, 0.55f, 0.72f, 0.88f };
        int[] cells = { 16 + 3, 0 + 5, 48 + 2 };
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < ages.Length; col++)
            {
                var c = new Vector3(-1.25f + col * 0.5f, 1.55f - row * 0.55f, 0);
                float half = 0.22f * Mathf.Lerp(0.3f, 1f, Mathf.Min(1f, (1f - Mathf.Pow(1f - ages[col], 3f)) * 1.4f));
                int b = v.Count;
                v.Add(c + new Vector3(-half, -half, 0)); v.Add(c + new Vector3(half, -half, 0)); v.Add(c + new Vector3(half, half, 0)); v.Add(c + new Vector3(-half, half, 0));
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                int cell = cells[row];
                for (int j = 0; j < 4; j++) { n.Add(Vector3.back); cl.Add(new Vector2((cell % 8) / 8f, (cell / 8) / 8f)); inf.Add(new Vector4(ages[col], 7.3f + row, 0.125f, 0)); }
                tr.Add(b); tr.Add(b + 2); tr.Add(b + 1); tr.Add(b); tr.Add(b + 3); tr.Add(b + 2);
            }
        var mesh = new Mesh(); mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv); mesh.SetUVs(1, cl); mesh.SetUVs(2, inf); mesh.SetTriangles(tr, 0);
        var go = new GameObject("squibs"); go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mat = new Material(AssetDatabase.LoadAssetAtPath<Shader>(Shaders[7])); mat.SetTexture("_StampAtlas", AssetDatabase.LoadAssetAtPath<Texture2D>(Stamps));
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        var px = tex.GetPixels();
        for (int i = 0; i < px.Length; i++) { var q = px[i]; px[i] = new Color(Tone(q.r), Tone(q.g), Tone(q.b)); }
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(Path.Combine(Out, "preview_squib.png"), tex.EncodeToPNG());
        Debug.Log("[BloodFlowBuild] squib preview written");
    }

    // 0.14.2: the blood mist cloud at 6 ages (2 rows, different seeds) in front of a grey wall -> Build/preview_mist.png
    // 1.2.42: the mist before (top: old shader copy, 3 s life, rounding out) and after (bottom: 0.9 s, stays stretched, ragged), the
    // same moments in seconds left to right; the plume goes up the picture
    public static void PreviewMistCompare()
    {
        Directory.CreateDirectory(Out);
        var wm = new Material(Shader.Find("Standard")); wm.color = new Color(0.45f, 0.43f, 0.4f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = new Vector3(0, 1, 1.2f); wall.transform.localScale = new Vector3(8, 4, 0.2f);
        wall.GetComponent<Renderer>().sharedMaterial = wm;
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1f; sun.transform.rotation = Quaternion.Euler(35, 20, 0);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.3f, 0.3f, 0.33f);
        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.renderingPath = RenderingPath.DeferredShading; cam.allowHDR = true; cam.fieldOfView = 50; cam.backgroundColor = Color.black;
        cam.depthTextureMode = DepthTextureMode.Depth;
        cam.transform.position = new Vector3(0, 1, -2.4f); cam.transform.LookAt(new Vector3(0, 1, 0));
        var rt = new RenderTexture(1600, 760, 24, RenderTextureFormat.ARGBHalf); cam.targetTexture = rt;
        float[] secs = { 0.05f, 0.12f, 0.25f, 0.4f, 0.6f, 0.85f, 1.3f, 2.0f };
        for (int row = 0; row < 2; row++)
        {
            bool old = row == 0;
            float life = old ? 3.0f : 0.9f;
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var inf = new List<Vector4>(); var tr = new List<int>();
            for (int col = 0; col < secs.Length; col++)
            {
                float t = secs[col] / life; if (t >= 1f) continue;
                var c = new Vector3(-1.93f + col * 0.55f, old ? 1.5f : 0.55f, 0);
                float half = Mathf.Lerp(0.065f, 0.36f, 1f - Mathf.Pow(1f - Mathf.Min(1f, t * (old ? 1.6f : 2.4f)), 2.2f));
                float w = old ? Mathf.Lerp(0.52f, 0.9f, Mathf.Clamp01(t * 1.5f)) : Mathf.Lerp(0.42f, 0.68f, Mathf.Clamp01(t));
                Vector3 r = Vector3.right * half * w, u = Vector3.up * half;
                int b = v.Count;
                v.Add(c - r - u); v.Add(c + r - u); v.Add(c + r + u); v.Add(c - r + u);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                for (int j = 0; j < 4; j++) inf.Add(new Vector4(t, 13.7f + col * 5.3f, 1.1f, 0));
                tr.Add(b); tr.Add(b + 2); tr.Add(b + 1); tr.Add(b); tr.Add(b + 3); tr.Add(b + 2);
            }
            var mesh = new Mesh(); mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetUVs(1, inf); mesh.SetTriangles(tr, 0);
            var go = new GameObject(old ? "mist old" : "mist new"); go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var sh = old ? AssetDatabase.LoadAssetAtPath<Shader>("Assets/Editor/MistOldPreview.shader") : AssetDatabase.LoadAssetAtPath<Shader>(Shaders[8]);
            var mat = new Material(sh); mat.SetVector("_MistLight", new Vector4(0.9f, 0.9f, 0.9f, 0));
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        }
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        var px = tex.GetPixels();
        for (int i = 0; i < px.Length; i++) { var q = px[i]; px[i] = new Color(Tone(q.r), Tone(q.g), Tone(q.b)); }
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(Path.Combine(Out, "preview_mist_compare.png"), tex.EncodeToPNG());
        Debug.Log("[BloodFlowBuild] mist compare written");
    }

    public static void PreviewMist()
    {
        Directory.CreateDirectory(Out);
        var wm = new Material(Shader.Find("Standard")); wm.color = new Color(0.45f, 0.43f, 0.4f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = new Vector3(0, 1, 1.2f); wall.transform.localScale = new Vector3(8, 4, 0.2f);
        wall.GetComponent<Renderer>().sharedMaterial = wm;
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1f; sun.transform.rotation = Quaternion.Euler(35, 20, 0);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.3f, 0.3f, 0.33f);
        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.renderingPath = RenderingPath.DeferredShading; cam.allowHDR = true; cam.fieldOfView = 50; cam.backgroundColor = Color.black;
        cam.depthTextureMode = DepthTextureMode.Depth;
        cam.transform.position = new Vector3(0, 1, -2.4f); cam.transform.LookAt(new Vector3(0, 1, 0));
        var rt = new RenderTexture(1500, 700, 24, RenderTextureFormat.ARGBHalf); cam.targetTexture = rt;
        var v = new List<Vector3>(); var uv = new List<Vector2>(); var inf = new List<Vector4>(); var tr = new List<int>();
        float[] ages = { 0.05f, 0.15f, 0.3f, 0.5f, 0.7f, 0.9f };
        for (int row = 0; row < 2; row++)
            for (int col = 0; col < ages.Length; col++)
            {
                var c = new Vector3(-1.75f + col * 0.7f, 1.45f - row * 0.85f, 0);
                float half = Mathf.Lerp(0.08f, 0.45f, 1f - Mathf.Pow(1f - Mathf.Min(1f, ages[col] * 1.6f), 2.2f));
                int b = v.Count;
                v.Add(c + new Vector3(-half, -half, 0)); v.Add(c + new Vector3(half, -half, 0)); v.Add(c + new Vector3(half, half, 0)); v.Add(c + new Vector3(-half, half, 0));
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(1, 0)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(0, 1));
                for (int j = 0; j < 4; j++) inf.Add(new Vector4(ages[col], 13.7f + row * 21f, 1.1f, 0));
                tr.Add(b); tr.Add(b + 2); tr.Add(b + 1); tr.Add(b); tr.Add(b + 3); tr.Add(b + 2);
            }
        var mesh = new Mesh(); mesh.SetVertices(v); mesh.SetUVs(0, uv); mesh.SetUVs(1, inf); mesh.SetTriangles(tr, 0);
        var go = new GameObject("mist"); go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mat = new Material(AssetDatabase.LoadAssetAtPath<Shader>(Shaders[8])); mat.SetVector("_MistLight", new Vector4(0.9f, 0.9f, 0.9f, 0));
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        var px = tex.GetPixels();
        for (int i = 0; i < px.Length; i++) { var q = px[i]; px[i] = new Color(Tone(q.r), Tone(q.g), Tone(q.b)); }
        tex.SetPixels(px); tex.Apply();
        File.WriteAllBytes(Path.Combine(Out, "preview_mist.png"), tex.EncodeToPNG());
        Debug.Log("[BloodFlowBuild] mist preview written");
    }

    public static void Preview()
    {
        var atlasTex = PrepareAtlas();
        PreparePics();
        Directory.CreateDirectory(Out);
        string view = System.Environment.GetEnvironmentVariable("BF_VIEW") ?? "wall";
        float dbgMode = float.TryParse(System.Environment.GetEnvironmentVariable("BF_DEBUG"), out var dm) ? dm : 0f;
        var times = new List<float>();
        foreach (var s in (System.Environment.GetEnvironmentVariable("BF_TIMES") ?? "0.6,1.5,4,12,200").Split(','))
            if (float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var t)) times.Add(t);

        var wm = new Material(Shader.Find("Standard"));
        wm.color = new Color(0.45f, 0.43f, 0.4f);
        wm.SetFloat("_Glossiness", 0.15f);
        var fm = new Material(Shader.Find("Standard"));
        fm.color = new Color(0.32f, 0.31f, 0.29f);
        fm.SetFloat("_Glossiness", 0.1f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.transform.position = new Vector3(0, 1, 0.5f);
        wall.transform.localScale = new Vector3(4, 2, 0.2f);
        wall.GetComponent<Renderer>().sharedMaterial = wm;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.GetComponent<Renderer>().sharedMaterial = fm;

        var lightGo = new GameObject("sun");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.0f;
        lightGo.transform.rotation = Quaternion.Euler(40, 30, 0);
        var lamp = new GameObject("lamp").AddComponent<Light>();
        lamp.type = LightType.Point; lamp.range = 4; lamp.intensity = 1.2f;
        lamp.transform.position = new Vector3(0.4f, 1.6f, -0.6f);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.3f, 0.3f, 0.33f);

        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.renderingPath = RenderingPath.DeferredShading;
        cam.allowHDR = true;
        cam.fieldOfView = 40;
        cam.nearClipPlane = 0.02f;
        cam.backgroundColor = Color.black;
        switch (view)
        {
            case "close": cam.transform.position = new Vector3(-0.35f, 1.45f, -0.25f); cam.transform.LookAt(new Vector3(-0.3f, 1.35f, 0.4f)); break;
            case "floor": cam.transform.position = new Vector3(0, 1.5f, -1.2f); cam.transform.LookAt(new Vector3(0, 0, -0.1f)); break;
            case "flesh": cam.transform.position = new Vector3(0.02f, 1.08f, -0.78f); cam.transform.LookAt(new Vector3(0, 1.02f, -0.4f)); break;
            case "fleshside": cam.transform.position = new Vector3(-0.45f, 1.1f, -0.6f); cam.transform.LookAt(new Vector3(-0.02f, 1.05f, -0.4f)); break;
            case "wound": cam.transform.position = new Vector3(0.05f, 1.15f, -1.05f); cam.transform.LookAt(new Vector3(0, 1.05f, -0.4f)); break;
            case "hole": cam.transform.position = new Vector3(-0.03f, 0.93f, -0.62f); cam.transform.LookAt(new Vector3(-0.03f, 0.92f, -0.4f)); break;
            case "splat": cam.transform.position = new Vector3(0.05f, 0.42f, -0.3f); cam.transform.LookAt(new Vector3(0.05f, 0f, 0.03f)); break;
            case "wallsplat": cam.transform.position = new Vector3(-0.45f, 1.3f, -0.15f); cam.transform.LookAt(new Vector3(-0.4f, 1.25f, 0.4f)); break;
            case "runs": cam.transform.position = new Vector3(0, 1.76f, -0.75f); cam.transform.LookAt(new Vector3(0, 1.76f, 0.4f)); break;
            case "dragclose": cam.transform.position = new Vector3(-0.55f, 0.55f, -1.25f); cam.transform.LookAt(new Vector3(-0.5f, 0f, -0.7f)); break;   // 1.2.91.6
            case "drag": cam.transform.position = new Vector3(-0.1f, 1.2f, -2.1f); cam.transform.LookAt(new Vector3(-0.35f, 0f, -0.75f)); break;   // 1.2.91.6
            case "pool": cam.transform.position = new Vector3(0.2f, 0.7f, -0.9f); cam.transform.LookAt(new Vector3(0, 0, -0.35f)); break;
            default: cam.transform.position = new Vector3(0, 1.2f, -1.4f); cam.transform.LookAt(new Vector3(0, 1.0f, 0.4f)); break;
        }
        var rt = new RenderTexture(1000, 750, 24, RenderTextureFormat.ARGBHalf);
        cam.targetTexture = rt;

        // runs on the wall face (z = 0.4, facing -z), from 0 s
        Vector3 wn = Vector3.back, down = Vector3.down, wr = Vector3.Cross(wn, down).normalized;
        var runs = new Batch();
        var rr = new[] { new Vector4(-0.9f, 1.75f, 0.012f, 0.9f), new Vector4(-0.45f, 1.7f, 0.018f, 0.6f), new Vector4(-0.1f, 1.8f, 0.008f, 0.75f), new Vector4(0.25f, 1.65f, 0.014f, 0.45f), new Vector4(0.6f, 1.75f, 0.011f, 1.0f), new Vector4(0.95f, 1.6f, 0.02f, 0.3f) };
        if (view == "runs")
        {
            // 0.14.34: 8 straight runs, different seeds (styles: line / split / dotted), box as World.PutStreak (4 w wide, 1.6 w margins)
            float so = float.TryParse(System.Environment.GetEnvironmentVariable("BF_SEED"), out var sv) ? sv : 0f;
            for (int k = 0; k < 8; k++)
            {
                var p = new Vector3(-0.42f + k * 0.12f, 1.97f, 0.4f);
                float w = 0.008f + (k % 3) * 0.004f, len = 0.36f;
                runs.Add(p + down * (len * 0.5f), new Vector3(w * 4f, 0.2f, len * 0.5f + w * 1.6f), wr, wn, down, new Vector4(0f, len / 0.3f, 1.3f + k * 2.7f + so, w), new Vector4(0f, 0.045f, 0f, 0f));
            }
        }
        else
        for (int k = 0; k < rr.Length; k++)
        {
            var p = new Vector3(rr[k].x, rr[k].y, 0.4f);
            float w = rr[k].z, len = rr[k].w;
            // runs 1, 3, 4 bent by the drop's speed (as World.PutStreak): tan0, k
            float tan0 = k == 1 ? 2.5f : k == 3 ? -1.5f : k == 4 ? 3.7f : 0f, kb = k == 4 ? 0.07f : 0.045f;
            float X = tan0 * kb * (1f - Mathf.Exp(-len / kb));
            runs.Add(p + down * (len * 0.5f) + wr * (X * 0.5f), new Vector3(w * 4f + Mathf.Abs(X), 0.2f, len * 0.5f + w * 1.6f), wr, wn, down, new Vector4(0f, len / 0.3f, (k % 2 == 0 ? 1 : -1) * (1.3f + k * 2.7f), w), new Vector4(tan0, kb, X * 0.5f, 0f));
        }
        // a run that reaches the floor (ends 1 cm above it) at x = -0.2
        runs.Add(new Vector3(-0.2f, 0.55f, 0.4f) + down * 0.27f, new Vector3(0.035f, 0.2f, 0.27f + 0.014f), wr, wn, down, new Vector4(0f, 1.8f, 7.7f, 0.014f));

        // splats: on the wall a row of hits from square on to glancing, on the floor drops and a few glancing ones
        var splats = new Batch();
        for (int k = 0; k < 7; k++)
        {
            float st = 1f + k * 1.1f, R = 0.012f + 0.004f * (k % 3);
            var along = Quaternion.AngleAxis(-60f + k * 25f, wn) * down;
            var right = Vector3.Cross(wn, along).normalized;
            var touch = new Vector3(-0.75f + k * 0.25f, 1.25f, 0.4f);
            SplatBox(touch, along, R, st, Rnd(k, 1), Rnd(k, 2), Rnd(k, 3), out var c, out float hx, out float hz, out var d3);
            splats.Add(c, new Vector3(hx, 0.15f, hz), right, wn, along, new Vector4(0f, st, 3.1f + k * 1.7f, R), d3);
        }
        for (int k = 0; k < 10; k++)
        {
            float R = 0.006f + 0.003f * (k % 4);
            float st = k < 6 ? 1f : 2.5f + k * 0.4f;
            var along = Quaternion.AngleAxis(k * 40f, Vector3.up) * Vector3.forward;
            var right = Vector3.Cross(Vector3.up, along).normalized;
            var touch = new Vector3(-0.6f + k * 0.13f, 0f, -0.05f + (k % 2) * 0.12f);
            SplatBox(touch, along, R, st, Rnd(k, 4), Rnd(k, 5), Rnd(k, 6), out var c, out float hx, out float hz, out var d3);
            splats.Add(c, new Vector3(hx, 0.1f, hz), right, Vector3.up, along, new Vector4(0f, st, 1.1f + k * 2.3f, R), d3);
        }

        // pools on the floor: a big one (body pool, 4 arms), a small one at the foot of the run, one with 2 long arms down a slope
        var pools = new Batch();
        AddPool(pools, new Vector3(0.1f, 0, -0.35f), 0.28f, 4f, 5.5f, new[] { 0.3f, 1.9f, 3.4f, 4.9f }, new[] { 0.45f, 0.3f, 0.5f, 0.25f }, 0.85f);
        AddPool(pools, new Vector3(-0.2f, 0, 0.385f), 0.035f, 1.5f, 2.2f, new[] { 3.3f, 0f, 0f, 0f }, new[] { 0.05f, 0, 0, 0 }, 1f, 1.8f);
        AddPool(pools, new Vector3(-0.75f, 0, -0.25f), 0.14f, 3f, 8.3f, new[] { 4.5f, 5.1f, 0f, 0f }, new[] { 0.5f, 0.35f, 0, 0 }, 0.9f);

        // wounds on a torso-like capsule standing in front of the wall (cloth colour), entry and exit, small and big
        var torso = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        torso.transform.position = new Vector3(0, 1.0f, -0.25f);
        torso.transform.localScale = new Vector3(0.34f, 0.45f, 0.34f);
        var cm = new Material(Shader.Find("Standard")); cm.color = new Color(0.22f, 0.24f, 0.18f); cm.SetFloat("_Glossiness", 0.1f);
        torso.GetComponent<Renderer>().sharedMaterial = cm;
        var wounds = new Batch();
        Physics.SyncTransforms();
        var wp = new[] { new Vector4(-0.07f, 1.18f, 0.012f, 1), new Vector4(0.06f, 1.05f, 0.016f, 1), new Vector4(-0.03f, 0.92f, 0.025f, -1), new Vector4(0.11f, 1.22f, 0.01f, 1) };
        for (int k = 0; k < wp.Length; k++)
        {
            var from = new Vector3(wp[k].x, wp[k].y, -1f);
            if (!Physics.Raycast(from, Vector3.forward, out var h, 2f)) { Debug.Log($"[BloodFlowBuild] wound {k}: no hit"); continue; }
            Debug.Log($"[BloodFlowBuild] wound {k}: hit {h.collider.name} at {h.point} n {h.normal}");
            Vector3 n = h.normal, dn = Vector3.ProjectOnPlane(Vector3.down, n).normalized, wrt = Vector3.Cross(n, dn).normalized;
            float R = wp[k].z, trail = 0.18f;
            float halfZ = (R * 1.8f + trail + R) * 0.5f;
            Vector3 c = h.point + dn * (halfZ - R * 1.8f);
            wounds.Add(c, new Vector3(R * 3f, 0.05f, halfZ), wrt, n, dn, new Vector4(0f, R, (1.7f + k * 3.1f) * wp[k].w, 40f), new Vector4(trail, 0.25f, 0, 0));
        }

        // layered flesh wounds (Flesh.cs / BloodFlesh.shader): a deep chest one (4 blobs), a fresh small one, a belly one, a side one
        var flesh = new Batch();
        var fp = new[] {
            (new Vector2(-0.06f, 1.16f), 1, new[] { 2.4f, 1.6f, 1.1f, 0.9f }, new[] { new Vector2(0, 0), new Vector2(0.03f, 0.025f), new Vector2(-0.035f, -0.02f), new Vector2(0.01f, -0.045f) }),
            (new Vector2(0.1f, 1.28f), 1, new[] { 0.8f, 0, 0, 0 }, new[] { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero }),
            (new Vector2(0.06f, 0.86f), 2, new[] { 3.4f, 2.0f, 0, 0 }, new[] { Vector2.zero, new Vector2(-0.03f, 0.02f), Vector2.zero, Vector2.zero }),
            (new Vector2(0.13f, 1.05f), 0, new[] { 1.3f, 0.9f, 0, 0 }, new[] { Vector2.zero, new Vector2(0.0f, 0.03f), Vector2.zero, Vector2.zero }) };
        int kindAll = int.TryParse(System.Environment.GetEnvironmentVariable("BF_FLESHKIND"), out var ka) ? ka : -1;   // every patch this kind (4 = head)
        foreach (var (xy, kind0, st, cs) in fp)
        {
            int kind = kindAll >= 0 ? kindAll : kind0;
            if (!Physics.Raycast(new Vector3(xy.x, xy.y, -1f), Vector3.forward, out var h, 2f)) continue;
            Vector3 n = h.normal, al = Vector3.ProjectOnPlane(Vector3.down, n).normalized, rt2 = Vector3.Cross(n, al).normalized;
            float reach = 0.03f;
            for (int k = 0; k < 4; k++) if (st[k] > 0) reach = Mathf.Max(reach, cs[k].magnitude + (st[k] + 1.7f) * 0.022f + 0.012f);
            flesh.Add(h.point, new Vector3(reach, 0.035f, reach), rt2, n, al, new Vector4(0f, kind, 3.3f + kind * 7.1f, 0f),
                new Vector4(cs[0].x, cs[0].y, cs[1].x, cs[1].y), new Vector4(cs[2].x, cs[2].y, cs[3].x, cs[3].y), new Vector4(st[0], st[1], st[2], st[3]));
        }

        // 1.2.91.6 drag marks (as World.PutDrag): a curving trail out of a pool, 0.3 m pieces, wetness running out over the way
        var drags = new Batch();
        if (view == "drag" || view == "dragclose")
        {
            float wetD = 1f, dist = 0f, dw = 0.34f, ovD = 0.05f, decay = 2.5f * 1.5f;
            Vector3 prev = new Vector3(-0.9f, 0f, -1.0f);
            for (int k = 1; k <= 18 && wetD > 0.05f; k++)
            {
                float a = k * 0.3f;
                Vector3 nxt = new Vector3(-0.9f + a * 0.55f, 0f, -1.0f + Mathf.Sin(a * 0.9f) * 0.35f + a * 0.45f);
                Vector3 alongD = nxt - prev; float l = alongD.magnitude; alongD /= l;
                Vector3 rightD = Vector3.Cross(Vector3.up, alongD).normalized;
                float wetB = wetD * Mathf.Exp(-l / decay);
                drags.Add((prev + nxt) * 0.5f, new Vector3(dw * 0.5f * 1.3f, 0.1f, l * 0.5f + ovD), rightD, Vector3.up, alongD,
                    new Vector4(0f, 5.3f, wetD, wetB), new Vector4(dist + l * 0.5f, 1f, dw, ovD));
                dist += l; wetD = wetB; prev = nxt;
            }
            AddPool(pools, new Vector3(-0.95f, 0, -1.05f), 0.22f, 3f, 5.5f, new[] { 0.3f, 1.9f, 3.4f, 4.9f }, new[] { 0.3f, 0.2f, 0.35f, 0.2f }, 0.85f);
        }

        var mats = new List<(Mesh, Material)>
        {
            (drags.Mesh(), new Material(AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/BloodDrag.shader"))),
            (flesh.Mesh(), FleshMat()),
            (runs.Mesh(), new Material(AssetDatabase.LoadAssetAtPath<Shader>(Shaders[0]))),
            (pools.Mesh(), new Material(AssetDatabase.LoadAssetAtPath<Shader>(Shaders[1]))),
            (splats.Mesh(), SplatMat(atlasTex)),
            (wounds.Mesh(), new Material(AssetDatabase.LoadAssetAtPath<Shader>(Shaders[3]))),
        };
        var normalsId = Shader.PropertyToID("_NormalsCopy");
        var buf = new CommandBuffer { name = "decals" };
        buf.GetTemporaryRT(normalsId, -1, -1);
        buf.Blit(BuiltinRenderTextureType.GBuffer2, normalsId);
        buf.SetRenderTarget(new RenderTargetIdentifier[] { BuiltinRenderTextureType.GBuffer0, BuiltinRenderTextureType.GBuffer1, BuiltinRenderTextureType.GBuffer2, BuiltinRenderTextureType.CameraTarget }, BuiltinRenderTextureType.CameraTarget);
        foreach (var (mesh, mat) in mats) buf.DrawMesh(mesh, Matrix4x4.identity, mat);
        buf.ReleaseTemporaryRT(normalsId);
        cam.AddCommandBuffer(CameraEvent.BeforeLighting, buf);

        Shader.SetGlobalFloat("_BloodFlowDebug", dbgMode);
        Shader.SetGlobalFloat("_FleshHeadBrain", System.Environment.GetEnvironmentVariable("BF_HEADBRAIN") == "1" ? 1f : 0f);   // 1.2.41
        foreach (float time in times)
        {
            Shader.SetGlobalFloat("_BloodFlowTime", time);
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            var px = tex.GetPixels();
            for (int i = 0; i < px.Length; i++) { var q = px[i]; px[i] = new Color(Tone(q.r), Tone(q.g), Tone(q.b)); }
            tex.SetPixels(px);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(Out, $"preview_{view}{System.Environment.GetEnvironmentVariable("BF_TAG") ?? ""}{(dbgMode > 0 ? "_d" + dbgMode : "")}_{time:0.0}s.png"), tex.EncodeToPNG());
        }
        Debug.Log("[BloodFlowBuild] previews written");
    }

    // a pool like World.PutPool writes it
    static void AddPool(Batch b, Vector3 c, float maxR, float tau, float seed, float[] ang, float[] len, float aspect, float startAt = 0f)
    {
        float reach = maxR * 1.6f;
        for (int k = 0; k < 4; k++) reach = Mathf.Max(reach, len[k] + maxR * 0.35f);
        var right = Vector3.right; var along = Vector3.forward;
        b.Add(c, new Vector3(reach, 0.1f, reach), right, Vector3.up, along, new Vector4(startAt, tau, seed, maxR),
            new Vector4(ang[0], len[0], ang[1], len[1]), new Vector4(ang[2], len[2], ang[3], len[3]), new Vector4(1e9f, aspect, 1.2f, 0));
    }

    static float Tone(float v) => Mathf.Pow(Mathf.Clamp01(v / (1f + v)) * 1.6f, 1f / 2.2f);

    // the same box layout as the game's DeferredDecalMeshHelper.GenerateVerts / GenerateTrigs
    static void Box(Vector3[] a, Vector3 p, Vector3 s, Vector3 r, Vector3 u, Vector3 f)
    {
        Vector3 v1 = p - r * s.x - u * s.y + f * s.z, v2 = p + r * s.x - u * s.y + f * s.z, v3 = p + r * s.x - u * s.y - f * s.z, v4 = p - r * s.x - u * s.y - f * s.z;
        Vector3 v5 = p - r * s.x + u * s.y + f * s.z, v6 = p + r * s.x + u * s.y + f * s.z, v7 = p + r * s.x + u * s.y - f * s.z, v8 = p - r * s.x + u * s.y - f * s.z;
        var o = new[] { v1, v2, v3, v4, v8, v5, v1, v4, v5, v6, v2, v1, v7, v8, v4, v3, v6, v7, v3, v2, v8, v7, v6, v5 };
        o.CopyTo(a, 0);
    }

    static int[] Trigs(int n)
    {
        var t = new int[n * 36];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < 6; j++)
            {
                int b = i * 36 + j * 6, v = i * 24 + j * 4;
                t[b] = v + 3; t[b + 1] = v; t[b + 2] = v + 1; t[b + 3] = v + 3; t[b + 4] = v + 1; t[b + 5] = v + 2;
            }
        return t;
    }
}
