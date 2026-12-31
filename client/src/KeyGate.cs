using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Comfort.Common;
using EFT;
using EFT.UI.Screens;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static class KeyGate
    {
        static int frame = -1;
        static string why;
        static object cm; static PropertyInfo cmShown; static float cmLookAt;
        static float logAt;

        internal static string Why
        {
            get
            {
                if (Time.frameCount == frame) return why;
                frame = Time.frameCount;
                why = Check();
                return why;
            }
        }
        internal static bool Blocked => Why != null;

        internal static bool Swallow(string what)
        {
            var w = Why;
            if (w == null) return false;
            if (Time.realtimeSinceStartup > logAt) { logAt = Time.realtimeSinceStartup + 1f; Debug.Log($"[{typeof(KeyGate).Namespace}] {what} key ignored: {w}"); }
            return true;
        }

        delegate IntPtr LLProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct KB { public uint vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint msg; public IntPtr w, l; public uint time; public int x, y; }
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, LLProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        static Thread thread; static volatile uint threadId; static volatile bool ending;
        static LLProc proc;
        static IntPtr hook;
        static bool hookTried;
        static volatile bool hookOk;
        static readonly bool[] seen = new bool[256], injected = new bool[256];

        internal static void Hook()
        {
            if (hookTried) return;
            hookTried = true;
            try
            {
                Application.quitting += Stop;
                thread = new Thread(() =>
                {
                    try
                    {
                        Atsuko.BloodFlow.Spt5.Attach();
                        threadId = GetCurrentThreadId();
                        proc = Proc;
                        hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
                        hookOk = hook != IntPtr.Zero;
                        if (!hookOk) { Debug.Log($"[{typeof(KeyGate).Namespace}] keyboard hook failed: background keys are not told apart"); return; }
                        while (!ending && GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) { }
                        hookOk = false;
                        UnhookWindowsHookEx(hook);
                    }
                    catch (Exception e) { hookOk = false; Debug.Log($"[{typeof(KeyGate).Namespace}] keyboard hook: {e.Message}"); }
                    finally { Atsuko.BloodFlow.Spt5.Detach(); }
                }) { IsBackground = true, Name = "KeyGate hook" };
                thread.Start();
            }
            catch { }
        }

        static void Stop()
        {
            try
            {
                ending = true;
                if (threadId != 0) PostThreadMessage(threadId, 0x12, IntPtr.Zero, IntPtr.Zero);
                thread?.Join(500);
            }
            catch { }
        }

        static IntPtr Proc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                int msg = (int)w;
                if (code >= 0 && (msg == 0x100 || msg == 0x104))
                {
                    var k = (KB)Marshal.PtrToStructure(l, typeof(KB));
                    if (k.vk < 256) { injected[k.vk] = (k.flags & 0x10) != 0; seen[k.vk] = true; }
                }
            }
            catch { }
            return CallNextHookEx(hook, code, w, l);
        }

        internal static bool Background(int vk, string what)
        {
            if (Application.isFocused || !hookOk || vk <= 0 || vk > 255 || !seen[vk] || injected[vk]) return false;
            if (Time.realtimeSinceStartup > logAt) { logAt = Time.realtimeSinceStartup + 1f; Debug.Log($"[{typeof(KeyGate).Namespace}] {what} key ignored: the game is in the background and it came from the real keyboard"); }
            return true;
        }

        static string Check()
        {
            try { if (SettingsOpen()) return "the F12 settings are open"; } catch { }
            try
            {
                if (!Singleton<GameWorld>.Instantiated) return null;
                var g = Singleton<AbstractGame>.Instance;
                if (g == null || g.Status != GameStatus.Started) return "the raid is loading or ending";
                if (!EftScreenManager.Instance.CheckCurrentScreen(EEftScreenType.BattleUI)) return "a menu is open";
            }
            catch { }
            return null;
        }

        static bool SettingsOpen()
        {
            if (cmShown == null)
            {
                if (Time.realtimeSinceStartup < cmLookAt) return false;
                cmLookAt = Time.realtimeSinceStartup + 5f;
                foreach (var pi in Atsuko.BloodFlow.Spt5.AllPlugins())
                {
                    var inst = pi?.Instance;
                    if (inst == null || inst.GetType().Name != "ConfigurationManager") continue;
                    var p = inst.GetType().GetProperty("DisplayingWindow", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (p == null) continue;
                    cm = inst; cmShown = p; break;
                }
                if (cmShown == null) return false;
            }
            return cm != null && (bool)cmShown.GetValue(cm);
        }
    }
}
