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

        static volatile MethodBase[] list; static int next, done, failed, left, frames; static double ms, most; static bool said;
        static void Run()
        {
            try
            {
                for (int i = 0; i < 20 && !Quit.Ending; i++) Thread.Sleep(100);
                if (Quit.Ending) return;
                var sw = System.Diagnostics.Stopwatch.StartNew(); Type[] types;
                try { types = typeof(Warmup).Assembly.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                var gore = new System.Collections.Generic.List<MethodBase>(); var rest = new System.Collections.Generic.List<MethodBase>(); int no = 0;
                foreach (var t in types)
                {
                    if (t == null || t.ContainsGenericParameters) continue; MethodBase[] ms0;
                    try { ms0 = Concat(t.GetMethods(all), t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)); }
                    catch { continue; }
                    foreach (var m in ms0)
                    {
                        if (Quit.Ending) return;
                        if (m.IsAbstract || m.ContainsGenericParameters || (m.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0 || (m.Attributes & MethodAttributes.PinvokeImpl) != 0) continue;
                        bool ok; try { ok = Safe(m); } catch { ok = false; }
                        if (!ok) no++; else (t.FullName.StartsWith("Atsuko.Gore") ? gore : rest).Add(m);
                    }
                }
                gore.AddRange(rest); left = no; list = gore.ToArray();
                Log($"[Blood & Gore] warm-up: {list.Length} methods listed in {sw.ElapsedMilliseconds} ms (background), {no} left out");
            }
            catch (Exception e) { Log("[Blood & Gore] warm-up stopped: " + e.Message); return; }
            try { PrepareOutside(); } catch (Exception e) { Log("[Blood & Gore] warm-up of outside methods stopped: " + e.Message); }
        }

        static System.Reflection.Emit.OpCode[] one, two;
        static bool Safe(MethodBase m)
        {
            var il = m.GetMethodBody()?.GetILAsByteArray(); if (il == null) return false;
            if (one == null)
            {
                var a = new System.Reflection.Emit.OpCode[256]; var b = new System.Reflection.Emit.OpCode[256];
                foreach (var f in typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)) { var o = (System.Reflection.Emit.OpCode)f.GetValue(null); int v = (ushort)o.Value; if (v < 256) a[v] = o; else b[v & 255] = o; }
                two = b; one = a;
            }
            var mod = m.Module; var ta = m.DeclaringType != null && m.DeclaringType.IsGenericType ? m.DeclaringType.GetGenericArguments() : null; var ma = m.IsGenericMethod ? m.GetGenericArguments() : null;
            for (int i = 0; i < il.Length;)
            {
                var o = il[i] == 0xFE ? two[il[i + 1]] : one[il[i]]; i += o.Size;
                switch (o.OperandType)
                {
                    case System.Reflection.Emit.OperandType.InlineNone: break;
                    case System.Reflection.Emit.OperandType.ShortInlineBrTarget: case System.Reflection.Emit.OperandType.ShortInlineI: case System.Reflection.Emit.OperandType.ShortInlineVar: i += 1; break;
                    case System.Reflection.Emit.OperandType.InlineVar: i += 2; break;
                    case System.Reflection.Emit.OperandType.InlineI8: case System.Reflection.Emit.OperandType.InlineR: i += 8; break;
                    case System.Reflection.Emit.OperandType.InlineSwitch: i += 4 + 4 * BitConverter.ToInt32(il, i); break;
                    case System.Reflection.Emit.OperandType.InlineField:
                        var f = mod.ResolveField(BitConverter.ToInt32(il, i), ta, ma); i += 4;
                        if (f.IsStatic && !f.IsLiteral && f.DeclaringType != null && f.DeclaringType.Assembly != typeof(Warmup).Assembly && !Harmless(f.DeclaringType) && !(f.DeclaringType.Assembly.GetName().Name.StartsWith("UnityEngine")) && f.DeclaringType.TypeInitializer != null) return false;
                        break;
                    default: i += 4; break;
                }
            }
            return true;
        }
        internal static void Tick()
        {
            var l = list; if (l == null || said) return;
            if (next >= l.Length)
            {
                said = true; Log($"[Blood & Gore] warm-up: {done} methods compiled ahead in {ms:0} ms over {frames} frames (menu / loading), one at most {most:0} ms{(failed > 0 ? $", {failed} failed" : "")}, {left} left out");
                if (Atsuko.Gore.Prof.On) foreach (var t in typeof(Warmup).Assembly.GetTypes()) if (!t.ContainsGenericParameters && t.TypeInitializer != null) try { RuntimeHelpers.RunClassConstructor(t.TypeHandle); } catch (Exception e) { Log("[Blood & Gore] warm-up: STATIC SETUP FAILED " + t.FullName + ": " + (e.InnerException ?? e)); }
                return;
            }
            if (KillTest.Menu == null || Comfort.Common.Singleton<EFT.GameWorld>.Instantiated) return;
            var sw = System.Diagnostics.Stopwatch.StartNew(); double was = 0; frames++;
            while (next < l.Length && was < 8.0)
            {
                try { l[next].MethodHandle.GetFunctionPointer(); done++; } catch { failed++; }
                next++; double now = sw.Elapsed.TotalMilliseconds; if (now - was > most) most = now - was; was = now;
            }
            ms += was;
        }

        static bool Harmless(Type t)
        {
            if (t == null || t.ContainsGenericParameters) return false; var a = t.Assembly;
            if (a == typeof(object).Assembly || a == typeof(System.Linq.Enumerable).Assembly || a == typeof(System.Collections.Generic.Stack<int>).Assembly) return true;
            return a.GetName().Name.StartsWith("UnityEngine") && t.IsValueType;
        }
        static bool Valued(MethodBase m)
        {
            var t = m.DeclaringType; if (t != null && t.IsGenericType) foreach (var a in t.GetGenericArguments()) if (a.IsValueType && !a.IsPrimitive) return true;
            if (m.IsGenericMethod) foreach (var a in m.GetGenericArguments()) if (a.IsValueType && !a.IsPrimitive) return true;
            return t != null && !t.IsGenericType && !m.IsGenericMethod && t.IsValueType && t.Assembly != typeof(object).Assembly;
        }
        static void PrepareOutside()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew(); var mod = typeof(Warmup).Module;
            var types = new System.Collections.Generic.HashSet<Type>(); var methods = new System.Collections.Generic.HashSet<MethodBase>();
            void AddType(Type t)
            {
                if (t == null || t.ContainsGenericParameters) return; if (t.IsArray) { AddType(t.GetElementType()); return; }
                if (!t.IsConstructedGenericType || !Harmless(t) || !types.Add(t)) return; foreach (var a in t.GetGenericArguments()) AddType(a);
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
                            if (m is MethodBase mb && mb.Module != mod) { if (Harmless(mb.DeclaringType)) methods.Add(mb); AddType(mb.DeclaringType); }
                            else if (m is FieldInfo fi) AddType(fi.DeclaringType);
                        }
                        misses = 0;
                    }
                    catch (ArgumentOutOfRangeException) { misses++; }
                    catch { }
                }
            }
            var corlib = typeof(object).Assembly; var ash = corlib.GetType("System.Collections.Generic.ArraySortHelper`1");
            foreach (var t in new System.Collections.Generic.List<Type>(types))
            {
                var def = t.GetGenericTypeDefinition(); var args = t.GetGenericArguments();
                foreach (var n in def.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic))
                    try { if (n.IsGenericTypeDefinition && n.GetGenericArguments().Length == args.Length) types.Add(n.MakeGenericType(args)); } catch { }
                if (args.Length != 1 || def != typeof(System.Collections.Generic.List<>)) continue;
                try { if (ash != null) types.Add(ash.MakeGenericType(args)); } catch { }
                try { types.Add(typeof(System.Collections.Generic.EqualityComparer<>).MakeGenericType(args)); types.Add(typeof(System.Collections.Generic.Comparer<>).MakeGenericType(args)); } catch { }
            }
            const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (var t in types) try { foreach (var m in t.GetMethods(all)) methods.Add(m); foreach (var c in t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)) methods.Add(c); } catch { }
            int done = 0, failed = 0;
            foreach (var m in methods)
            {
                if (Quit.Ending) return;
                if (m.IsAbstract || m.ContainsGenericParameters || (m.MethodImplementationFlags & MethodImplAttributes.InternalCall) != 0 || (m.Attributes & MethodAttributes.PinvokeImpl) != 0) continue;
                if (!Valued(m)) continue;
                try { m.MethodHandle.GetFunctionPointer(); done++; } catch { failed++; }
            }
            Log($"[Blood & Gore] warm-up: {done} outside methods compiled ahead ({types.Count} list / dictionary types) in {sw.ElapsedMilliseconds} ms (background){(failed > 0 ? $", {failed} skipped" : "")}");
        }

        static MethodBase[] Concat(MethodInfo[] a, ConstructorInfo[] b)
        {
            var r = new MethodBase[a.Length + b.Length];
            Array.Copy(a, r, a.Length); Array.Copy(b, 0, r, a.Length, b.Length);
            return r;
        }

        static void Log(string s) { try { Plugin.Log.LogInfo(s); } catch { } }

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

        static object warmedWorld;
        internal static void Raid(object world)
        {
            if (ReferenceEquals(world, warmedWorld)) return;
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
