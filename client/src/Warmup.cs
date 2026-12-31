using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class Warmup
    {
        internal static void Start()
        {
            try
            {
                var t = new Thread(Run) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Blood & Gore warm-up" };
                Quit.Own(t).Start();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] warm-up not started: " + e.Message); }
        }

        static void Run()
        {
            Spt5.Attach();
            try { Work(); } finally { Spt5.Detach(); }
        }
        static void Work()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            int done = 0, failed = 0;
            try
            {
                for (int i = 0; i < 20 && !Quit.Ending; i++) Thread.Sleep(100);
                if (Quit.Ending) return;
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
                        if (Quit.Ending) return;
                        if (m.IsAbstract || m.ContainsGenericParameters || (m.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0 || (m.Attributes & MethodAttributes.PinvokeImpl) != 0) continue;
                        try { RuntimeHelpers.PrepareMethod(m.MethodHandle); done++; }
                        catch { failed++; }
                    }
                }
            }
            catch (Exception e) { Log("[Blood & Gore] warm-up stopped: " + e.Message); return; }
            Log($"[Blood & Gore] warm-up: {done} methods compiled ahead in {sw.ElapsedMilliseconds} ms (background){(failed > 0 ? $", {failed} skipped" : "")}");
            try { CollectInterop(); } catch (Exception e) { Log("[Blood & Gore] game type list for warm-up failed: " + e.Message); }
            try { PrepareOutside(); } catch (Exception e) { Log("[Blood & Gore] warm-up of outside methods stopped: " + e.Message); }
        }

        static void PrepareOutside()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var mod = typeof(Warmup).Module; var own = typeof(Warmup).Assembly;
            var types = new System.Collections.Generic.HashSet<Type>();
            var methods = new System.Collections.Generic.HashSet<MethodBase>();
            void AddType(Type t)
            {
                if (t == null || t.ContainsGenericParameters) return;
                if (t.IsArray) { AddType(t.GetElementType()); return; }
                if (!t.IsConstructedGenericType || !types.Add(t)) return;
                foreach (var a in t.GetGenericArguments()) AddType(a);
            }
            for (int table = 0; table < 3; table++)
            {
                int prefix = table == 0 ? 0x1B000000 : table == 1 ? 0x0A000000 : 0x2B000000;
                for (int i = 1, misses = 0; i < 400000 && misses < 50 && !Quit.Ending; i++)
                {
                    try
                    {
                        if (table == 0) AddType(mod.ResolveType(prefix | i));
                        else
                        {
                            var m = mod.ResolveMember(prefix | i);
                            if (m is MethodBase mb && mb.Module != mod) { methods.Add(mb); AddType(mb.DeclaringType); }
                            else if (m is FieldInfo fi) AddType(fi.DeclaringType);
                        }
                        misses = 0;
                    }
                    catch (ArgumentOutOfRangeException) { misses++; }
                    catch { }
                }
            }
            var corlib = typeof(object).Assembly;
            var ash = corlib.GetType("System.Collections.Generic.ArraySortHelper`1"); var gash = corlib.GetType("System.Collections.Generic.GenericArraySortHelper`1");
            foreach (var t in new System.Collections.Generic.List<Type>(types))
            {
                var def = t.GetGenericTypeDefinition(); var args = t.GetGenericArguments();
                foreach (var n in def.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                    try { if (n.IsGenericTypeDefinition && n.GetGenericArguments().Length == args.Length) types.Add(n.MakeGenericType(args)); } catch { }
                if (args.Length == 1 && args[0].IsValueType && def == typeof(System.Collections.Generic.List<>))
                {
                    try { if (ash != null) types.Add(ash.MakeGenericType(args)); } catch { }
                    try { if (gash != null && typeof(IComparable<>).MakeGenericType(args).IsAssignableFrom(args[0])) types.Add(gash.MakeGenericType(args)); } catch { }
                    try { types.Add(typeof(System.Collections.Generic.EqualityComparer<>).MakeGenericType(args)); types.Add(typeof(System.Collections.Generic.Comparer<>).MakeGenericType(args)); } catch { }
                }
            }
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (var t in types)
            {
                try { foreach (var m in t.GetMethods(all)) methods.Add(m); foreach (var c in t.GetConstructors(all)) methods.Add(c); } catch { }
            }
            int done = 0, failed = 0;
            foreach (var m in methods)
            {
                if (Quit.Ending) return;
                try
                {
                    if (m.IsAbstract || m.ContainsGenericParameters || (m.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0 || (m.Attributes & MethodAttributes.PinvokeImpl) != 0) continue;
                    var dt = m.DeclaringType;
                    var ta = dt != null && dt.IsGenericType ? dt.GetGenericArguments() : Type.EmptyTypes;
                    var ma = m.IsGenericMethod ? m.GetGenericArguments() : Type.EmptyTypes;
                    if (ta.Length + ma.Length == 0) RuntimeHelpers.PrepareMethod(m.MethodHandle);
                    else
                    {
                        var h = new RuntimeTypeHandle[ta.Length + ma.Length];
                        for (int i = 0; i < ta.Length; i++) h[i] = ta[i].TypeHandle;
                        for (int i = 0; i < ma.Length; i++) h[ta.Length + i] = ma[i].TypeHandle;
                        RuntimeHelpers.PrepareMethod(m.MethodHandle, h);
                    }
                    done++;
                }
                catch { failed++; }
            }
            Log($"[Blood & Gore] warm-up: {done} outside methods compiled ahead ({types.Count} list / dictionary types) in {sw.ElapsedMilliseconds} ms (background){(failed > 0 ? $", {failed} skipped" : "")}");
        }

        static readonly System.Collections.Generic.List<Type> interop = new System.Collections.Generic.List<Type>();
        static volatile bool interopReady; static int interopNext; static int interopDone, interopFailed; static double interopMs; static bool interopLogged;
        static void CollectInterop()
        {
            var mod = typeof(Warmup).Module;
            var seen = new System.Collections.Generic.HashSet<Type>();
            void Add(Type t)
            {
                for (; t != null; t = t.DeclaringType)
                {
                    if (t.IsGenericTypeDefinition || t.ContainsGenericParameters || t.IsArray || t.IsPointer || t.IsByRef) continue;
                    if (t.Assembly == typeof(Warmup).Assembly) continue;
                    if (!typeof(Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase).IsAssignableFrom(t) && !(t.IsValueType && t.Assembly.Location.IndexOf("interop", StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                    string an = t.Assembly.GetName().Name ?? "";
                    if (!(an.StartsWith("UnityEngine") || an.StartsWith("Unity.") || an.StartsWith("Il2Cppmscorlib") || an.StartsWith("Il2CppSystem"))) continue;
                    if (seen.Add(t)) interop.Add(t);
                }
            }
            for (int table = 0; table < 2; table++)
            {
                int prefix = table == 0 ? 0x01000000 : 0x0A000000;
                for (int i = 1, misses = 0; i < 200000 && misses < 50 && !Quit.Ending; i++)
                {
                    try
                    {
                        if (table == 0) Add(mod.ResolveType(prefix | i));
                        else Add(mod.ResolveMember(prefix | i)?.DeclaringType);
                        misses = 0;
                    }
                    catch (ArgumentOutOfRangeException) { misses++; }
                    catch { }
                }
            }
            interopReady = true;
            Log($"[Blood & Gore] warm-up: {interop.Count} game types listed, set up a few a frame once the raid runs");
        }
        static void TickInterop()
        {
            if (!interopReady || interopNext >= interop.Count) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (interopNext < interop.Count && sw.Elapsed.TotalMilliseconds < 1.0)
            {
                var t = interop[interopNext++];
                try { RuntimeHelpers.RunClassConstructor(t.TypeHandle); interopDone++; } catch (Exception e) { if (interopFailed++ < 5) Log("[Blood & Gore] warm-up: game type " + t.FullName + " not set up: " + (e.InnerException ?? e).Message); }
            }
            interopMs += sw.Elapsed.TotalMilliseconds;
            if (interopNext >= interop.Count && !interopLogged) { interopLogged = true; Log($"[Blood & Gore] warm-up: {interopDone} game types set up in {interopMs:0} ms over several frames{(interopFailed > 0 ? $", {interopFailed} failed" : "")}"); }
        }

        static MethodBase[] Concat(MethodInfo[] a, ConstructorInfo[] b)
        {
            var r = new MethodBase[a.Length + b.Length];
            Array.Copy(a, r, a.Length); Array.Copy(b, 0, r, a.Length, b.Length);
            return r;
        }

        static void Log(string s) { try { Plugin.Log.LogInfo(s); } catch { } }

        static bool queued; static float startedAt = -1f; static RenderTexture oldRt; static int freeAt;
        internal static void Queue() { queued = true; startedAt = -1f; }
        internal static void TickQueued()
        {
            if (oldRt != null && Time.frameCount >= freeAt) { try { oldRt.Release(); UnityEngine.Object.Destroy(oldRt); } catch { } oldRt = null; }
            if (interopReady && interopNext < interop.Count && !queued && startedAt >= 0f) TickInterop();
            if (!queued) TickRehearse();
            if (!queued) return;
            bool ready = false;
            try { ready = Range.Active; } catch { }
            if (!ready) try { var g = Comfort.Common.Singleton<EFT.AbstractGame>.Instance; ready = g != null && g.Status == EFT.GameStatus.Started; } catch { }
            if (!ready) { startedAt = -1f; return; }
            if (startedAt < 0f) { startedAt = Time.time; return; }
            if (Time.time - startedAt < 2f) return;
            queued = false;
            Shaders(); Atsuko.Gore.Head.WarmNeighbours();
            rehearseAt = Time.time + 1.5f;
        }

        static float rehearseAt = -1f, rehearseClearAt = -1f; static Vector3 rehearsePos;
        internal static void TickRehearse()
        {
            if (rehearseClearAt > 0f && Time.time >= rehearseClearAt)
            {
                rehearseClearAt = -1f;
                int n = 0; try { n = Atsuko.Gore.Gibs.ClearIn(new Bounds(rehearsePos, new Vector3(400f, 1200f, 400f))); } catch { }
                Log($"[Blood & Gore] first-kill rehearsal cleared ({n} pieces)");
            }
            if (rehearseAt < 0f || Time.time < rehearseAt) return;
            rehearseAt = -1f;
            if (Plugin.Enabled == null || !Plugin.Enabled.Value) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var st = UnityEngine.Random.state;
            int done = 0, failed = 0;
            void One(System.Action a) { try { a(); done++; } catch (Exception e) { if (failed++ < 3) Log("[Blood & Gore] first-kill rehearsal part: " + e.Message); } }
            try
            {
                UnityEngine.Random.InitState(4321);
                var cam = Camera.main;
                Vector3 c = Vector3.zero; if (cam != null) c = cam.transform.position;
                rehearsePos = c + Vector3.down * 600f;
                Vector3 at = rehearsePos, fwd = Vector3.forward;
                foreach (Atsuko.Gore.Gibs.Kind k in Enum.GetValues(typeof(Atsuko.Gore.Gibs.Kind)))
                    if (k != Atsuko.Gore.Gibs.Kind.Skull) { var kk = k; One(() => Atsuko.Gore.Gibs.Spawn(kk, at, fwd, 1f)); }
                One(() => { var gw = Comfort.Common.Singleton<EFT.GameWorld>.Instance; if (gw != null) Bodies.Warm(gw.MainPlayer); });
                One(() => World.GameWallBlood(at, Vector3.up));
                One(() => Atsuko.Gore.Head.SkullBit(at, fwd));
                One(() => Atsuko.Gore.Head.TornPiece(at, fwd, 12));
                One(() => Squib.Burst(at, fwd, 1f, false));
                One(() => Squib.Burst(at, fwd, 1f, true));
                One(() => Spray.Burst(at, fwd, 0.6f, 1f, null));
                One(() => Spray.AllRound(at, Vector3.up, 0.6f, 1f, null));
                One(() => Spray.Squirt(at, Vector3.up, fwd, 0.6f, 1f, null));
                One(() => Spray.OwnExitSpray(at, fwd, 0.6f, 1f, null, null));
                One(() => Atsuko.Gore.Blood.Burst(at, fwd, 0.6f, 1f, null, true));
                One(() => Spt5.ReserveMeshScratch(96000, 300000));
            }
            finally { UnityEngine.Random.state = st; }
            rehearseClearAt = Time.time + 5f;
            Log($"[Blood & Gore] first-kill rehearsal: {done} parts made out of sight in {sw.Elapsed.TotalMilliseconds:0.0} ms{(failed > 0 ? $", {failed} failed" : "")} (gib pieces follow over the next frames)");
        }

        internal static void Shaders()
        {
            if (Plugin.WarmShaders == null || !Plugin.WarmShaders.Value || Plugin.Bundle == null) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            RenderTexture rt = null; UnityEngine.Rendering.CommandBuffer cb = null; var temp = new System.Collections.Generic.List<UnityEngine.Object>();
            int mats = 0, draws = 0, failed = 0;
            try
            {
                var ours = new System.Collections.Generic.HashSet<Shader>();
                foreach (var s in Plugin.Bundle.LoadAllAs<Shader>()) if (s != null && s.isSupported) ours.Add(s);
                if (ours.Count == 0) return;
                var list = new System.Collections.Generic.List<Material>();
                var seen = new System.Collections.Generic.HashSet<Shader>();
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                    if (m != null && m.shader != null && ours.Contains(m.shader)) { list.Add(m); seen.Add(m.shader); }
                foreach (var s in ours) if (!seen.Contains(s)) { var m = new Material(s); temp.Add(m); list.Add(m); }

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
                Plugin.Log.LogInfo($"[Blood & Gore] shader warm-up: {mats} materials, {draws} draws in {sw.ElapsedMilliseconds} ms (raid started){(failed > 0 ? $", {failed} skipped" : "")}");
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] shader warm-up: " + e.Message); }
            finally
            {
                cb?.Release();
                if (rt != null) { if (oldRt != null) { try { oldRt.Release(); UnityEngine.Object.Destroy(oldRt); } catch { } } oldRt = rt; freeAt = Time.frameCount + 5; }
                foreach (var o in temp) if (o != null) UnityEngine.Object.Destroy(o);
            }
        }

        static object warmedWorld;
        internal static void Raid(object world)
        {
            if (Spt5.Same(world, warmedWorld)) return;
            warmedWorld = world;
            try
            {
                if (Atsuko.Gore.Plugin.Flesh != null) { var m = Atsuko.Gore.Cutter.FleshMat(0, 0.05f); UnityEngine.Object.Destroy(m); }
                if (Atsuko.Gore.Plugin.Flesh != null && Atsuko.Gore.Plugin.TornStumps.Value) Atsuko.Gore.Stump.Warm();
                if (Atsuko.Gore.Plugin.HangGuts.Value > 0) Atsuko.Gore.GutRope.Warm();
                if (Atsuko.Gore.Gibs.HeadReady) Atsuko.Gore.Gibs.HeadMat(true);
                if (Atsuko.Gore.Gibs.HeadReady) Atsuko.Gore.Gibs.HeadBloodyMat();
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] raid warm-up: " + e.Message); }
        }
    }
}
