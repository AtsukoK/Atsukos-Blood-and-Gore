using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.0.80 (user + tester: the first head explode of a session took ~3x the later ones: 20.7 vs 7.4 ms, 49 vs 15-18 ms): Mono
    // compiles each method the first time it runs, and the first head explode / cut / blast touches a large part of this DLL at once.
    // A low-priority background thread compiles every method of this DLL while the game loads (RuntimeHelpers.PrepareMethod: compiles
    // only, runs nothing, no Unity calls, no static constructors). Fuck This JIT does the same from its recording, but only on the
    // launch AFTER a session with the same build; this covers the first launch after every update and players without it.
    // At the start of each raid the gore materials are made once (their shaders' first-use setup), off the hit frame.
    internal static class Warmup
    {
        internal static void Start()
        {
            try
            {
                var t = new Thread(Run) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Blood & Gore warm-up" };
                t.Start();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] warm-up not started: " + e.Message); }
        }

        static void Run()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int done = 0, failed = 0;
            try
            {
                Thread.Sleep(2000);   // let the game's own loading go first
                Type[] types;
                try { types = typeof(Warmup).Assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                foreach (var t in types)
                {
                    if (t == null || t.ContainsGenericParameters) continue;
                    MethodBase[] ms;
                    try { ms = Concat(t.GetMethods(all), t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)); }
                    catch { continue; }
                    foreach (var m in ms)
                    {
                        if (m.IsAbstract || m.ContainsGenericParameters || (m.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0 || (m.Attributes & MethodAttributes.PinvokeImpl) != 0) continue;
                        try { RuntimeHelpers.PrepareMethod(m.MethodHandle); done++; }
                        catch { failed++; }
                    }
                }
            }
            catch (Exception e) { Log("[Blood & Gore] warm-up stopped: " + e.Message); return; }
            Log($"[Blood & Gore] warm-up: {done} methods compiled ahead in {sw.ElapsedMilliseconds} ms (background){(failed > 0 ? $", {failed} skipped" : "")}");
        }

        static MethodBase[] Concat(MethodInfo[] a, ConstructorInfo[] b)
        {
            var r = new MethodBase[a.Length + b.Length];
            Array.Copy(a, r, a.Length); Array.Copy(b, 0, r, a.Length, b.Length);
            return r;
        }

        // BepInEx's log is thread-safe
        static void Log(string s) { try { Plugin.Log.LogInfo(s); } catch { } }

        // 1.1.2 (tester on 1.1.0: "first kill and rendered gore effects still caused a noticeable fps drop"): making a material does not
        // set its shader up on the graphics card; that happens the first time something is drawn with it (each pass), so it landed on
        // the first kill. Now, while the raid still loads, every material that uses one of this mod's shaders (world blood, body
        // blood, flesh, head, gibs) is drawn once into a tiny texture off screen, each pass; the gib models with their own meshes
        // (their vertex layouts too). Global keywords (shadows, VR stereo) may still differ from the real frame: most, not all, of
        // the setup moves here.
        internal static void Shaders()
        {
            if (Plugin.WarmShaders == null || !Plugin.WarmShaders.Value || Plugin.Bundle == null) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            RenderTexture rt = null; UnityEngine.Rendering.CommandBuffer cb = null; var temp = new System.Collections.Generic.List<UnityEngine.Object>();
            int mats = 0, draws = 0, failed = 0;
            try
            {
                var ours = new System.Collections.Generic.HashSet<Shader>();
                foreach (var s in Plugin.Bundle.LoadAllAssets<Shader>()) if (s != null && s.isSupported) ours.Add(s);
                if (ours.Count == 0) return;
                var list = new System.Collections.Generic.List<Material>();
                var seen = new System.Collections.Generic.HashSet<Shader>();
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m != null && m.shader != null && ours.Contains(m.shader)) { list.Add(m); seen.Add(m.shader); }
                foreach (var s in ours) if (!seen.Contains(s)) { var m = new Material(s); temp.Add(m); list.Add(m); }   // shaders with no material yet

                rt = new RenderTexture(16, 16, 24, RenderTextureFormat.ARGBHalf) { name = "Blood & Gore warm-up" };
                rt.Create();
                var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
                cb = new UnityEngine.Rendering.CommandBuffer { name = "Blood & Gore warm-up" };
                cb.SetRenderTarget(rt);
                cb.ClearRenderTarget(true, true, Color.clear);
                cb.SetViewProjectionMatrices(Matrix4x4.TRS(new Vector3(0f, 0f, -3f), Quaternion.identity, new Vector3(1f, 1f, -1f)).inverse, Matrix4x4.Perspective(60f, 1f, 0.1f, 10f));
                var at = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(20f, 30f, 0f), Vector3.one * 0.5f);
                foreach (var m in list)
                {
                    try
                    {
                        if (cube != null) for (int p = 0; p < m.passCount; p++) { cb.DrawMesh(cube, at, m, 0, p); draws++; }
                        mats++;
                    }
                    catch { failed++; }
                }
                // the gib models: their meshes with their materials (a shader's input layout is made per vertex layout)
                foreach (var (g, gm) in Atsuko.Gore.Gibs.Models())
                {
                    foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null) continue;
                        for (int i = 0; i < mf.sharedMesh.subMeshCount; i++)
                        {
                            var m = gm[Mathf.Min(i, gm.Length - 1)];
                            if (m == null) continue;
                            try { for (int p = 0; p < m.passCount; p++) { cb.DrawMesh(mf.sharedMesh, at, m, i, p); draws++; } } catch { failed++; }
                        }
                    }
                }
                Graphics.ExecuteCommandBuffer(cb);
                Plugin.Log.LogInfo($"[Blood & Gore] shader warm-up: {mats} materials, {draws} draws in {sw.ElapsedMilliseconds} ms (while loading){(failed > 0 ? $", {failed} skipped" : "")}");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] shader warm-up: " + e.Message); }
            finally
            {
                cb?.Release();
                if (rt != null) { rt.Release(); UnityEngine.Object.Destroy(rt); }
                foreach (var o in temp) if (o != null) UnityEngine.Object.Destroy(o);
            }
        }

        // at the start of each raid (main thread): the gore materials once, so the first hit does not set the shaders up
        static object warmedWorld;
        internal static void Raid(object world)
        {
            if (ReferenceEquals(world, warmedWorld)) return;
            warmedWorld = world;
            try
            {
                if (Atsuko.Gore.Plugin.Flesh != null) { var m = Atsuko.Gore.Cutter.FleshMat(0, 0.05f); UnityEngine.Object.Destroy(m); }
                if (Atsuko.Gore.Plugin.Flesh != null && Atsuko.Gore.Plugin.TornStumps.Value) Atsuko.Gore.Stump.Warm();   // 1.2.91.21
                if (Atsuko.Gore.Plugin.HangGuts.Value > 0) Atsuko.Gore.GutRope.Warm();   // 1.2.91.23
                if (Atsuko.Gore.Gibs.HeadReady) Atsuko.Gore.Gibs.HeadMat(true);   // kept: the shared one
                if (Atsuko.Gore.Gibs.HeadReady) Atsuko.Gore.Gibs.HeadBloodyMat();   // kept: the shared one
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] raid warm-up: " + e.Message); }
        }
    }
}
