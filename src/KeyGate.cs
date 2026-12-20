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
    // (2026-12-12, user: our hotkeys still worked in F12, loading screens and pause menus): keys do nothing while
    //  - the F12 settings window (Configuration Manager, also shown by VR Mod Settings) is open,
    //  - a raid is loading or ending (the game is not running yet / any more),
    //  - in a raid, any screen other than the normal raid view is up (Esc menu, inventory, settings, end screens).
    // Alt-tabbed (game window not focused): only presses another program sends (the VR radial wheel / OpenXR Companion, Steam Input,
    // macro tools: Windows marks them injected) count; a key typed on the real keyboard in another window does nothing (user: slow
    // motion toggled while typing in another window). Read with a low-level keyboard hook on its own thread.
    // Out of a raid only the F12 check applies (each mod decides itself whether it works there).
    // Shared file: _tools/shared/KeyGate.cs.template (copied into each mod with its namespace).
    internal static class KeyGate
    {
        static int frame = -1;
        static string why;
        static object cm; static PropertyInfo cmShown; static float cmLookAt;
        static float logAt;

        // null = keys work; otherwise why not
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

        // a press that came while blocked: say so in the log (at most once a second)
        internal static bool Swallow(string what)
        {
            var w = Why;
            if (w == null) return false;
            if (Time.realtimeSinceStartup > logAt) { logAt = Time.realtimeSinceStartup + 1f; Debug.Log($"[{typeof(KeyGate).Namespace}] {what} key ignored: {w}"); }
            return true;
        }

        // ---- alt-tabbed: real keyboard or a program? ----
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
        static LLProc proc;            // kept: the hook calls it
        static IntPtr hook;
        static bool hookTried;
        static volatile bool hookOk;
        static readonly bool[] seen = new bool[256], injected = new bool[256];

        // start the hook (cheap after the first call): call it every frame from where the keys are read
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
                        threadId = GetCurrentThreadId();
                        proc = Proc;
                        hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);   // WH_KEYBOARD_LL
                        hookOk = hook != IntPtr.Zero;
                        if (!hookOk) { Debug.Log($"[{typeof(KeyGate).Namespace}] keyboard hook failed: background keys are not told apart"); return; }
                        while (!ending && GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) { }
                        hookOk = false;
                        UnhookWindowsHookEx(hook);
                    }
                    catch (Exception e) { hookOk = false; Debug.Log($"[{typeof(KeyGate).Namespace}] keyboard hook: {e.Message}"); }
                }) { IsBackground = true, Name = "KeyGate hook" };
                thread.Start();
            }
            catch { }
        }

        // 2026-12-20 (user: the game often hangs when it closes): while the game closes, the runtime waits for every thread, and this one
        // sat in GetMessage for good (a small test under the same runtime never exited either). So it is told to end first.
        static void Stop()
        {
            try
            {
                ending = true;
                if (threadId != 0) PostThreadMessage(threadId, 0x12, IntPtr.Zero, IntPtr.Zero);   // WM_QUIT
                thread?.Join(500);
            }
            catch { }
        }

        static IntPtr Proc(int code, IntPtr w, IntPtr l)
        {
            try
            {
                int msg = (int)w;
                if (code >= 0 && (msg == 0x100 || msg == 0x104))   // key down
                {
                    var k = (KB)Marshal.PtrToStructure(l, typeof(KB));
                    if (k.vk < 256) { injected[k.vk] = (k.flags & 0x10) != 0; seen[k.vk] = true; }   // LLKHF_INJECTED
                }
            }
            catch { }
            return CallNextHookEx(hook, code, w, l);
        }

        // a press of Windows key vk read while the game may be in the background: true = drop it (alt-tabbed and typed on the
        // real keyboard). Not known (hook failed / never seen) = kept, as before.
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
                foreach (var pi in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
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
