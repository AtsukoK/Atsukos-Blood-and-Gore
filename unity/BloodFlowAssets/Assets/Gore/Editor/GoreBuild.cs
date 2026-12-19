// Batch mode:
//   Unity.exe -batchmode -quit -projectPath <this> -executeMethod GoreBuild.Bundle   -> Build/gore.bundle
//   Unity.exe -batchmode -quit -projectPath <this> -executeMethod GoreBuild.Preview  -> Build/gore_<view>.png (GORE_VIEW = hole | cut | far)
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Atsuko.Gore;

public static class GoreBuild
{
    const string Out = "Build";
    const string FleshShader = "Assets/Gore/GoreFlesh.shader";
    const string BoneShader = "Assets/Gore/GoreBone.shader";
    const string Skull = "Assets/Gore/Models/Skull/";
    const string Meat = "Assets/Gore/Models/Meat/";
    const string BoneM = "Assets/Gore/Models/Bone/";
    const string Brain = "Assets/Gore/Models/Brain/";
    const string TorsoD = "Assets/Gore/Models/Torso/";
    const string GutsD = "Assets/Gore/Models/Guts/";
    const string StripD = "Assets/Gore/Models/GutStrips/";
    const string HeadD = "Assets/Gore/Models/Head/";
    const string HeadShader = "Assets/Gore/GoreHead.shader";
    internal static readonly string[] Assets = {
        FleshShader, "Assets/Gore/GoreMeat.shader", BoneShader, HeadShader, "Assets/Gore/GoreSkinWet.shader", "Assets/Gore/GoreBodyCopy.shader", HeadD + "head_core.fbx", HeadD + "head_field.asset",
        Skull + "skull_pieces.fbx", Skull + "skull.fbx", Skull + "skull_basecolor.png", Skull + "skull_normal.png", Skull + "skull_roughness.png",
        Meat + "meat.fbx", Meat + "meat_basecolor.png", Meat + "meat_normal.png", Meat + "meat_roughness.png",
        BoneM + "bone.fbx", BoneM + "bone_basecolor.png", BoneM + "bone_normal.png", BoneM + "bone_roughness.png",
        Brain + "brain.fbx", Brain + "brain_pieces.fbx", Brain + "brain_basecolor.png", Brain + "brain_normal.png", Brain + "brain_roughness.png",
        TorsoD + "torso_pieces.fbx", TorsoD + "torso_basecolor.png", TorsoD + "torso_normal.png", TorsoD + "torso_roughness.png",
        GutsD + "guts_pieces.fbx", GutsD + "guts_basecolor.png", GutsD + "guts_normal.png", GutsD + "guts_roughness.png",
        StripD + "strips.fbx", StripD + "strips_basecolor.png", StripD + "strips_normal.png", StripD + "strips_roughness.png" };

    // models: no materials of their own (the plugin makes them), meshes kept as they are; normal maps as normal maps, roughness linear
    internal static void PrepareModels()
    {
        MakeHeadField();
        foreach (var dir in new[] { Skull, Meat, BoneM, Brain, TorsoD, GutsD, StripD, HeadD })
            foreach (var f in Directory.GetFiles(dir))
            {
                string a = f.Replace('\\', '/');
                if (a.EndsWith(".fbx") && a.Contains("/Head/"))
                {
                    // the solid head: its uv0 / uv1 are places in the head, never to be touched
                    var mi = (ModelImporter)AssetImporter.GetAtPath(a);
                    mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.importAnimation = false; mi.isReadable = true;
                    mi.globalScale = 1; mi.useFileScale = true; mi.meshCompression = ModelImporterMeshCompression.Off;
                    mi.generateSecondaryUV = false; mi.optimizeMeshVertices = false; mi.importTangents = ModelImporterTangents.None;
                    mi.SaveAndReimport();
                }
                else if (a.EndsWith(".fbx"))
                {
                    var mi = (ModelImporter)AssetImporter.GetAtPath(a);
                    mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.importAnimation = false; mi.isReadable = true;
                    mi.globalScale = 1; mi.useFileScale = true; mi.meshCompression = ModelImporterMeshCompression.Off;
                    mi.SaveAndReimport();
                }
                else if (a.EndsWith(".png"))
                {
                    var ti = (TextureImporter)AssetImporter.GetAtPath(a);
                    ti.textureType = a.Contains("_normal") ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    ti.sRGBTexture = a.Contains("_basecolor");
                    ti.mipmapEnabled = true; ti.maxTextureSize = 1024;
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    ti.SaveAndReimport();
                }
            }
        AssetDatabase.Refresh();
    }

    // the solid head's layer field: head_field.bytes (RGBA8, x fastest) -> a Texture3D asset; head_field.txt -> HeadField.cginc
    static void MakeHeadField()
    {
        var info = File.ReadAllText(HeadD + "head_field.txt").Split((char[])null, System.StringSplitOptions.RemoveEmptyEntries);
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        int res = int.Parse(info[6], inv);
        string inc = "// made by GoreBuild from Models/Head/head_field.txt (tools/head_core.py)\n" +
            $"#define HEAD_FIELD_MIN float3({info[0]}, {info[1]}, {info[2]})\n#define HEAD_FIELD_SIZE float3({info[3]}, {info[4]}, {info[5]})\n#define HEAD_FIELD_RANGE {info[7]}\n";
        const string incPath = "Assets/Gore/HeadField.cginc";
        if (!File.Exists(incPath) || File.ReadAllText(incPath) != inc) { File.WriteAllText(incPath, inc); AssetDatabase.ImportAsset(incPath); AssetDatabase.ImportAsset(HeadShader, ImportAssetOptions.ForceUpdate); }
        var raw = File.ReadAllBytes(HeadD + "head_field.bytes");
        var tex = new Texture3D(res, res, res, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "head_field" };
        tex.SetPixelData(raw, 0); tex.Apply(false, true);
        AssetDatabase.DeleteAsset(HeadD + "head_field.asset");
        AssetDatabase.CreateAsset(tex, HeadD + "head_field.asset");
        AssetDatabase.SaveAssets();
    }

    public static void Bundle()
    {
        Directory.CreateDirectory(Out);
        PrepareModels();
        var build = new AssetBundleBuild { assetBundleName = "gore.bundle", assetNames = Assets };
        var m = BuildPipeline.BuildAssetBundles(Out, new[] { build }, BuildAssetBundleOptions.ChunkBasedCompression, BuildTarget.StandaloneWindows64);
        Debug.Log("[GoreBuild] bundle " + (m != null ? "built" : "FAILED"));
        if (m == null) EditorApplication.Exit(1);
    }

    static Material Flesh(float kind, float scale, float seed)
    {
        var m = new Material(AssetDatabase.LoadAssetAtPath<Shader>(FleshShader));
        m.SetFloat("_Kind", kind); m.SetFloat("_Scale", scale); m.SetFloat("_Seed", seed);
        return m;
    }

    public static void Preview()
    {
        Directory.CreateDirectory(Out);
        string view = System.Environment.GetEnvironmentVariable("GORE_VIEW") ?? "hole";
        if (view == "skull" || view == "skullback") { SkullPreview(view); return; }
        if (view.StartsWith("tunnel")) { TunnelPreview(view); return; }
        if (view.StartsWith("head")) { HeadPreview(view); return; }
        var cloth = new Material(Shader.Find("Standard")); cloth.color = new Color(0.22f, 0.24f, 0.18f); cloth.SetFloat("_Glossiness", 0.15f);
        var skin = new Material(Shader.Find("Standard")); skin.color = new Color(0.62f, 0.46f, 0.38f); skin.SetFloat("_Glossiness", 0.3f);
        var floorM = new Material(Shader.Find("Standard")); floorM.color = new Color(0.32f, 0.31f, 0.29f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.GetComponent<Renderer>().sharedMaterial = floorM;

        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.0f; sun.transform.rotation = Quaternion.Euler(40, 30, 0);
        sun.shadows = LightShadows.Soft;
        var lamp = new GameObject("lamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 4; lamp.intensity = 1.2f; lamp.transform.position = new Vector3(0.4f, 1.6f, -0.8f);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.3f, 0.3f, 0.33f);

        // a torso: capsule, a copy of its mesh with holes cut by GoreMesh.CutHole, a bowl in each
        var torso = new GameObject("torso");
        var tmf = torso.AddComponent<MeshFilter>(); var tmr = torso.AddComponent<MeshRenderer>(); tmr.sharedMaterial = cloth;
        // an elliptic tube with ~2 cm triangles, like the game's bodies
        var mesh = Tube(0.18f, 0.13f, 0.75f, 40, 72);
        tmf.sharedMesh = mesh;
        torso.transform.position = new Vector3(0, 0.65f, 0);
        var holes = new[] { new Vector3(-0.06f, 1.12f, 0), new Vector3(0.07f, 0.92f, 0) };
        float[] radii = { 0.045f, 0.06f };
        for (int k = 0; k < holes.Length; k++)
        {
            // where the front of the torso is at that height
            var from = new Vector3(holes[k].x, holes[k].y, -1f);
            var mc = torso.AddComponent<MeshCollider>(); mc.sharedMesh = mesh; Physics.SyncTransforms();
            if (!Physics.Raycast(from, Vector3.forward, out var h, 2f)) { Debug.Log("[GoreBuild] no hit " + k); continue; }
            Object.DestroyImmediate(mc);
            var verts = mesh.vertices; var wv = new Vector3[verts.Length];
            for (int i = 0; i < verts.Length; i++) wv[i] = torso.transform.TransformPoint(verts[i]);
            int gone = GoreMesh.CutHole(mesh, wv, h.point, radii[k], 3.1f + k);
            Debug.Log($"[GoreBuild] hole {k}: {gone} triangles out");
            var bowl = new GameObject("bowl" + k);
            bowl.AddComponent<MeshFilter>().sharedMesh = GoreMesh.Bowl(radii[k], radii[k] * 0.9f, 1.7f + k);
            bowl.AddComponent<MeshRenderer>().sharedMaterial = Flesh(0, radii[k], 2.3f + k);
            bowl.transform.position = h.point;
            bowl.transform.rotation = Quaternion.LookRotation(h.normal);
            var bm = bowl.GetComponent<MeshFilter>().sharedMesh;
            GoreMesh.FitLip(bm, bowl.transform.localToWorldMatrix, wv, h.point, radii[k]);
        }

        // an arm: cylinder cut through, a cap on the stump and one on the piece that fell
        var arm = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(arm.GetComponent<Collider>());
        arm.GetComponent<Renderer>().sharedMaterial = skin;
        arm.transform.position = new Vector3(0.45f, 1.05f, 0); arm.transform.localScale = new Vector3(0.09f, 0.15f, 0.09f);
        var cap1 = new GameObject("cap stump"); cap1.AddComponent<MeshFilter>().sharedMesh = GoreMesh.Cap(0.047f, 1.3f);
        cap1.AddComponent<MeshRenderer>().sharedMaterial = Flesh(1, 0.04f, 1.3f);
        cap1.transform.position = new Vector3(0.45f, 0.9f, 0); cap1.transform.rotation = Quaternion.LookRotation(Vector3.down);
        var piece = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.DestroyImmediate(piece.GetComponent<Collider>());
        piece.GetComponent<Renderer>().sharedMaterial = skin;
        piece.transform.position = new Vector3(0.3f, 0.05f, -0.25f); piece.transform.rotation = Quaternion.Euler(0, 30, 90); piece.transform.localScale = new Vector3(0.08f, 0.13f, 0.08f);
        var cap2 = new GameObject("cap piece"); cap2.AddComponent<MeshFilter>().sharedMesh = GoreMesh.Cap(0.042f, 4.1f);
        cap2.AddComponent<MeshRenderer>().sharedMaterial = Flesh(1, 0.04f, 4.1f);
        cap2.transform.position = piece.transform.position + piece.transform.up * 0.13f; cap2.transform.rotation = Quaternion.LookRotation(piece.transform.up);

        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.renderingPath = RenderingPath.DeferredShading; cam.allowHDR = true; cam.fieldOfView = 40; cam.nearClipPlane = 0.02f; cam.backgroundColor = Color.black;
        switch (view)
        {
            case "cut": cam.transform.position = new Vector3(0.36f, 0.76f, -0.26f); cam.transform.LookAt(new Vector3(0.45f, 0.9f, 0f)); break;
            case "piece": cam.transform.position = new Vector3(0.12f, 0.32f, -0.55f); cam.transform.LookAt(new Vector3(0.32f, 0.06f, -0.25f)); break;
            case "far": cam.transform.position = new Vector3(0.15f, 1.2f, -1.5f); cam.transform.LookAt(new Vector3(0.15f, 0.8f, 0)); break;
            case "side": cam.transform.position = new Vector3(-0.35f, 1.1f, -0.45f); cam.transform.LookAt(new Vector3(-0.03f, 1.05f, -0.1f)); break;
            default: cam.transform.position = new Vector3(0.02f, 1.08f, -0.55f); cam.transform.LookAt(new Vector3(0, 1.02f, 0)); break;
        }
        var rt = new RenderTexture(1000, 750, 24, RenderTextureFormat.ARGBHalf);
        cam.targetTexture = rt;
        cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        var px = tex.GetPixels();
        for (int i = 0; i < px.Length; i++) { var q = px[i]; px[i] = new Color(Tone(q.r), Tone(q.g), Tone(q.b)); }
        tex.SetPixels(px); tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(Path.Combine(Out, "gore_" + view + ".png"), tex.EncodeToPNG());
        Debug.Log("[GoreBuild] preview written");
    }

    static Material Bone(string dir, string name, float part, float blood, float seed)
    {
        var m = new Material(AssetDatabase.LoadAssetAtPath<Shader>(BoneShader));
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + name + "_basecolor.png"));
        m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + name + "_normal.png"));
        m.SetTexture("_RoughMap", AssetDatabase.LoadAssetAtPath<Texture2D>(dir + name + "_roughness.png"));
        m.SetFloat("_Part", part); m.SetFloat("_Blood", blood); m.SetFloat("_Seed", seed);
        return m;
    }

    // the fractured skull, pieces pushed a little apart, and a few meat chunks lying on the floor
    // 1.2.48: the guts at rest (rest0 = wobble off, rest1 = kick long faded: must be the same picture) and at 5 moments after a kick
    // (the mod's default 1.8 cm, and one at the x3 setting) -> Build/gore_wob_*.png; + the shader's compile messages
    public static void WobblePreview()
    {
        PrepareModels();
        var sh = AssetDatabase.LoadAssetAtPath<Shader>(BoneShader);
        for (int i = 0; i < 2; i++) ShaderUtil.CompilePass(new Material(sh), i, true);
        Debug.Log($"[Wobble] shader {(ShaderUtil.ShaderHasError(sh) ? "ERRORS" : "ok")}");
        foreach (var m in ShaderUtil.GetShaderMessages(sh)) Debug.Log($"[Wobble]   {m.severity} {m.file} line {m.line}: {m.message}");
        var fm = new Material(Shader.Find("Standard")); fm.color = new Color(0.4f, 0.4f, 0.4f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.GetComponent<Renderer>().sharedMaterial = fm;
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1f; sun.shadows = LightShadows.Soft; sun.transform.rotation = Quaternion.Euler(40, 30, 0);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.3f, 0.3f, 0.32f);
        var gm = new[] { Bone(GutsD, "guts", 0, 0.4f, 4), Bone(GutsD, "guts", 1, 0.4f, 4), Bone(GutsD, "guts", 3, 0.4f, 4) };
        foreach (var m in gm) m.SetColor("_Tint", new Color(0.85f, 0.7f, 0.68f));
        var g = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(GutsD + "guts_pieces.fbx"));
        g.transform.position = new Vector3(0, 0.3f, 0); g.transform.localScale = new Vector3(1.25f, 1f, 1.2f); Paint(g, gm);
        int verts = 0; foreach (var f in g.GetComponentsInChildren<MeshFilter>()) { verts += f.sharedMesh.vertexCount; }
        Debug.Log($"[Wobble] gut pieces {g.GetComponentsInChildren<MeshFilter>().Length}, vertices {verts}");
        var cam = new GameObject("cam").AddComponent<Camera>(); cam.renderingPath = RenderingPath.DeferredShading; cam.allowHDR = true; cam.fieldOfView = 40; cam.nearClipPlane = 0.02f; cam.backgroundColor = Color.black;
        cam.transform.position = new Vector3(0, 0.35f, -0.85f); cam.transform.LookAt(new Vector3(0, 0.27f, 0));
        void Shot(string name, float t, float amp, float on)
        {
            var b = new MaterialPropertyBlock();
            b.SetVector("_WobA", new Vector4(amp, 0, 0, 100f)); b.SetVector("_WobB", new Vector4(0, 0, 0, -1000f));
            b.SetVector("_WobP", new Vector4(3f / 0.9f, 2f * Mathf.PI * 3.6f, 2f * Mathf.PI / 0.16f, on));
            foreach (var r in g.GetComponentsInChildren<Renderer>()) { b.SetVector("_WobO", r.transform.InverseTransformDirection(r.transform.position - g.transform.position)); r.SetPropertyBlock(b); }
            Shader.SetGlobalFloat("_GoreTime", 100f + t);
            Render(cam, "wob_" + name);
        }
        Shot("rest0", 0f, 0f, 0f); Shot("rest1", 5f, 0.018f, 1f);
        foreach (var t in new[] { 0.06f, 0.14f, 0.22f, 0.4f, 0.8f }) Shot("t" + (int)(t * 100), t, 0.018f, 1f);
        Shot("x3", 0.1f, 0.035f, 1f);
        if (System.Environment.GetEnvironmentVariable("WOB_ANIM") == "1")
        {
            string[] nm = { "s1", "s2" }; float[] am = { 0.012f, 0.024f };   // a rifle hit (0.011-0.013) at strength 1 and 2
            for (int k = 0; k < 2; k++) for (int f = 0; f < 36; f++) Shot("anim_" + nm[k] + "_" + f.ToString("00"), f / 24f - 0.08f, am[k], 1f);
            var ribs = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(TorsoD + "torso_pieces.fbx")); ribs.transform.position = g.transform.position - Vector3.up * 0.01f;
            var tm = new[] { Bone(TorsoD, "torso", 0, 0.8f, 3), Bone(TorsoD, "torso", 1, 0.8f, 3), Bone(TorsoD, "torso", 2, 0.8f, 3) };
            foreach (var m in tm) m.SetColor("_Tint", new Color(0.6f, 0.4f, 0.34f));
            Paint(ribs, tm); foreach (var m in gm) m.SetFloat("_Blood", 0.75f);
            for (int f = 0; f < 36; f++) Shot("anim_ribs_" + f.ToString("00"), f / 24f - 0.08f, 0.012f, 1f);
        }
    }

    static void SkullPreview(string view)
    {
        PrepareModels();
        var floorM = new Material(Shader.Find("Standard")); floorM.color = new Color(0.32f, 0.31f, 0.29f);
        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane); floor.GetComponent<Renderer>().sharedMaterial = floorM;
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 0.8f; sun.transform.rotation = Quaternion.Euler(40, 30, 0);
        sun.shadows = LightShadows.Soft;
        var lamp = new GameObject("lamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 3; lamp.intensity = 0.4f; lamp.transform.position = new Vector3(-0.3f, 0.7f, -0.5f);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.2f, 0.2f, 0.22f);

        var mats = new[] { Bone(Skull, "skull", 0, 0.45f, 1), Bone(Skull, "skull", 1, 0.6f, 2), Bone(Skull, "skull", 2, 0.5f, 3) };
        var skull = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Skull + "skull_pieces.fbx"));
        skull.transform.position = new Vector3(0, 0.25f, 0);
        var all = skull.GetComponentsInChildren<MeshRenderer>();
        Vector3 ctr = Vector3.zero; foreach (var r in all) ctr += r.bounds.center; ctr /= all.Length;
        Debug.Log($"[GoreBuild] skull pieces {all.Length}, size {skull.GetComponentInChildren<Renderer>().bounds.size}");
        foreach (var r in all)
        {
            var mf = r.GetComponent<MeshFilter>();
            var sm = new Material[mf.sharedMesh.subMeshCount];
            for (int k = 0; k < sm.Length; k++) sm[k] = mats[Mathf.Min(k, 2)];
            r.sharedMaterials = sm;
            if (r.name != "face") r.transform.position += (r.bounds.center - ctr) * 0.35f;
        }
        var meatM = Bone(Meat, "meat", 0, 0.3f, 5); meatM.SetColor("_Tint", new Color(0.7f, 0.42f, 0.4f));
        var meat = AssetDatabase.LoadAssetAtPath<GameObject>(Meat + "meat.fbx");
        for (int k = 0; k < 3; k++)
        {
            var g = Object.Instantiate(meat);
            g.transform.position = new Vector3(0.22f + k * 0.09f, 0.03f, -0.12f + k * 0.07f); g.transform.rotation = Quaternion.Euler(k * 70, k * 130, 20);
            g.transform.localScale = Vector3.one * (0.7f + 0.25f * k);
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>()) { var sm = new Material[r.GetComponent<MeshFilter>().sharedMesh.subMeshCount]; for (int s = 0; s < sm.Length; s++) sm[s] = meatM; r.sharedMaterials = sm; }
        }
        // the brain inside the skull (whole, so it shows through the gaps), brain chunks and a broken bone on the floor
        var brainM = new[] { Bone(Brain, "brain", 0, 0.35f, 7), Bone(Brain, "brain", 1, 0.35f, 7), Bone(Brain, "brain", 3, 0.3f, 8) };
        brainM[0].SetColor("_Tint", new Color(0.7f, 0.55f, 0.55f));
        var brain = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Brain + "brain.fbx"));
        brain.transform.position = ctr + new Vector3(0, 0.012f, 0.01f); brain.transform.localScale = Vector3.one * 0.85f;
        brain.transform.rotation = Quaternion.Euler(0, 90, 0);
        Paint(brain, brainM);
        var bp = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Brain + "brain_pieces.fbx"));
        bp.transform.position = new Vector3(-0.22f, 0.04f, -0.1f);
        Paint(bp, brainM);
        int n = 0; foreach (Transform c in bp.transform) { c.localPosition += new Vector3((n % 3) * 0.04f, 0, (n / 3) * 0.04f); n++; }
        var boneMat = Bone(BoneM, "bone", 0, 0.4f, 9); boneMat.SetColor("_Tint", new Color(0.72f, 0.66f, 0.58f));
        var bone = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(BoneM + "bone.fbx"));
        bone.transform.position = new Vector3(0.05f, 0.025f, -0.28f); bone.transform.rotation = Quaternion.Euler(0, 60, 90);
        Paint(bone, new[] { boneMat });

        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.renderingPath = RenderingPath.DeferredShading; cam.allowHDR = true; cam.fieldOfView = 40; cam.nearClipPlane = 0.02f; cam.backgroundColor = Color.black;
        if (view == "skullback") { cam.transform.position = new Vector3(0.25f, 0.55f, 0.45f); cam.transform.LookAt(new Vector3(0.05f, 0.22f, 0)); }
        else { cam.transform.position = new Vector3(-0.1f, 0.5f, -0.75f); cam.transform.LookAt(new Vector3(0.0f, 0.12f, -0.1f)); }
        Render(cam, view);
    }

    // the ribcage + organs with a tunnel clipped through them front to back (GoreCut.cginc), a bright wall behind: see-through check.
    // GORE_VIEW = tunnel (half deep) | tunnelthrough (all the way)
    static void TunnelPreview(string view)
    {
        PrepareModels();
        bool through = view == "tunnelthrough";
        var wallM = new Material(Shader.Find("Standard")); wallM.color = new Color(0.2f, 0.45f, 0.75f);
        var wall = GameObject.CreatePrimitive(PrimitiveType.Quad); wall.GetComponent<Renderer>().sharedMaterial = wallM;
        wall.transform.position = new Vector3(0, 1.0f, 0.6f); wall.transform.localScale = Vector3.one * 2f;
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 0.9f; sun.transform.rotation = Quaternion.Euler(30, 20, 0);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.25f, 0.25f, 0.27f);
        var ribM = new[] { Bone(TorsoD, "torso", 0, 0.55f, 3) }; ribM[0].SetColor("_Tint", new Color(0.72f, 0.64f, 0.55f));
        var gutM = new[] { Bone(GutsD, "guts", 0, 0.4f, 4), Bone(GutsD, "guts", 1, 0.4f, 4), Bone(GutsD, "guts", 3, 0.4f, 5) };
        gutM[0].SetColor("_Tint", new Color(0.85f, 0.7f, 0.68f));
        var ribs = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(TorsoD + "torso_pieces.fbx"));
        ribs.transform.position = new Vector3(0, 1.0f, 0); Paint(ribs, ribM);
        var guts = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(GutsD + "guts_pieces.fbx"));
        guts.transform.position = new Vector3(0, 1.02f, 0.01f); Paint(guts, gutM);
        var all = new System.Collections.Generic.List<Renderer>();
        all.AddRange(ribs.GetComponentsInChildren<Renderer>()); all.AddRange(guts.GetComponentsInChildren<Renderer>());
        var b = new Bounds(all[0].bounds.center, Vector3.zero); foreach (var r in all) b.Encapsulate(r.bounds);
        Debug.Log($"[GoreBuild] torso bounds {b.center} size {b.size}");
        // the model's front: -z or +z? shoot along +z from the front (camera at -z)
        Vector3 inw = Vector3.forward, start = new Vector3(b.center.x + 0.02f, b.center.y + 0.06f, b.min.z - 0.01f);
        float depth = through ? b.size.z + 0.04f : b.size.z * 0.5f, rad = 0.055f;
        var mpb = new MaterialPropertyBlock();
        var A = new Vector4[4]; var B = new Vector4[4];
        foreach (var r in all)
        {
            var t = r.transform; float sc = t.lossyScale.x;
            Vector3 la = t.InverseTransformPoint(start - inw * 0.05f), le = t.InverseTransformPoint(start + inw * depth);
            A[0] = new Vector4(la.x, la.y, la.z, rad / sc); B[0] = new Vector4(le.x, le.y, le.z, 0);
            mpb.Clear(); mpb.SetVectorArray("_CutA", A); mpb.SetVectorArray("_CutB", B); mpb.SetFloat("_CutCount", 1); r.SetPropertyBlock(mpb);
        }
        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.renderingPath = RenderingPath.DeferredShading; cam.allowHDR = true; cam.fieldOfView = 40; cam.nearClipPlane = 0.02f; cam.backgroundColor = Color.black;
        cam.transform.position = start + new Vector3(0.12f, 0.08f, -0.55f); cam.transform.LookAt(start + inw * 0.1f);
        Render(cam, view);
    }

    // the solid head. GORE_VIEW = headcut: the pieces on one side taken away (the layers in section) | headhole: pieces shot out
    // round a point on the side with a keep ball (as on a head in game), two of them flying
    static void HeadPreview(string view)
    {
        PrepareModels();
        var sun = new GameObject("sun").AddComponent<Light>(); sun.type = LightType.Directional; sun.intensity = 1.0f; sun.transform.rotation = Quaternion.Euler(35, 25, 0);
        var lamp = new GameObject("lamp").AddComponent<Light>(); lamp.type = LightType.Point; lamp.range = 3; lamp.intensity = 0.8f; lamp.transform.position = new Vector3(-0.4f, 1.5f, -0.6f);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.28f, 0.28f, 0.3f);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(HeadD + "head_core.fbx");
        bool fitted = HeadMap.Fit(model, out var toCore);
        Debug.Log($"[GoreBuild] head map fitted {fitted}:\n{toCore}");
        var m = new Material(AssetDatabase.LoadAssetAtPath<Shader>(HeadShader));
        m.SetTexture("_Field", AssetDatabase.LoadAssetAtPath<Texture3D>(HeadD + "head_field.asset")); m.SetFloat("_Seed", 3); m.SetFloat("_Blood", 0.45f);
        var g = Object.Instantiate(model); g.transform.position = new Vector3(0, 1.2f, 0);
        var rs = g.GetComponentsInChildren<MeshRenderer>();
        foreach (var r in rs) r.sharedMaterial = m;
        var b = new Bounds(rs[0].bounds.center, Vector3.zero); foreach (var r in rs) b.Encapsulate(r.bounds);
        Debug.Log($"[GoreBuild] head pieces {rs.Length}, bounds {b.center} size {b.size}");
        var cam = new GameObject("cam").AddComponent<Camera>();
        cam.renderingPath = RenderingPath.DeferredShading; cam.allowHDR = true; cam.fieldOfView = 35; cam.nearClipPlane = 0.02f; cam.backgroundColor = new Color(0.05f, 0.06f, 0.08f);
        if (view == "headcut")
        {
            foreach (var r in rs) if (r.bounds.center.x > b.center.x + 0.005f) r.gameObject.SetActive(false);
            cam.transform.position = b.center + new Vector3(0.5f, 0.12f, -0.18f);
        }
        else
        {
            // a wound on the +x side: the pieces within 4.5 cm of it gone, a keep ball of 8 cm round it, two pieces thrown aside
            Vector3 hit = new Vector3(b.max.x, b.center.y + 0.02f, b.center.z - 0.01f);
            int gone = 0;
            foreach (var r in rs)
                if (Vector3.Distance(r.bounds.center, hit) < 0.045f) { r.gameObject.SetActive(false); if (gone++ < 2) { var c = Object.Instantiate(r.gameObject); c.SetActive(true); c.transform.position = hit + new Vector3(0.12f + 0.06f * gone, -0.08f, -0.05f * gone); c.transform.rotation = Quaternion.Euler(30 * gone, 70 * gone, 0); } }
            var kc = toCore.MultiplyPoint3x4(g.transform.InverseTransformPoint(hit));
            var mk = new Material(m);
            mk.SetVectorArray("_Keep", new[] { new Vector4(kc.x, kc.y, kc.z, 0.08f), Vector4.zero, Vector4.zero, Vector4.zero }); mk.SetFloat("_KeepCount", 1);
            foreach (var r in rs) if (r.gameObject.activeSelf) r.sharedMaterial = mk;
            Debug.Log($"[GoreBuild] head hole: {gone} pieces out, keep at {kc}");
            cam.transform.position = b.center + new Vector3(0.45f, 0.1f, -0.25f);
        }
        cam.transform.LookAt(b.center + new Vector3(0.05f, 0, 0));
        Render(cam, view);
    }

    static void Paint(GameObject g, Material[] mats)
    {
        foreach (var r in g.GetComponentsInChildren<MeshRenderer>())
        {
            var sm = new Material[r.GetComponent<MeshFilter>().sharedMesh.subMeshCount];
            for (int k = 0; k < sm.Length; k++) sm[k] = mats[Mathf.Min(k, mats.Length - 1)];
            r.sharedMaterials = sm;
        }
    }

    static void Render(Camera cam, string view)
    {
        var rt = new RenderTexture(1000, 750, 24, RenderTextureFormat.ARGBHalf);
        cam.targetTexture = rt;
        cam.Render();
        var prev = RenderTexture.active; RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        var px = tex.GetPixels();
        for (int i = 0; i < px.Length; i++) { var q = px[i]; px[i] = new Color(Tone(q.r), Tone(q.g), Tone(q.b)); }
        tex.SetPixels(px); tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(Path.Combine(Out, "gore_" + view + ".png"), tex.EncodeToPNG());
        Debug.Log("[GoreBuild] preview written");
    }

    static Mesh Tube(float rx, float rz, float height, int rings, int segs)
    {
        var v = new System.Collections.Generic.List<Vector3>(); var t = new System.Collections.Generic.List<int>();
        for (int k = 0; k <= rings; k++)
            for (int s = 0; s <= segs; s++)
            {
                float a = (float)s / segs * Mathf.PI * 2f;
                v.Add(new Vector3(Mathf.Sin(a) * rx, (float)k / rings * height, -Mathf.Cos(a) * rz));
            }
        int row = segs + 1;
        for (int k = 0; k < rings; k++)
            for (int s = 0; s < segs; s++)
            {
                int a = k * row + s, b = a + 1, c = a + row, d = c + 1;
                t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d);
            }
        var m = new Mesh(); m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    static float Tone(float x) { x = x / (1f + x); return Mathf.Pow(Mathf.Clamp01(x * 1.6f), 1f / 2.2f); }
}
