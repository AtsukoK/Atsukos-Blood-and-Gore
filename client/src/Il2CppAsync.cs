using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Atsuko.BloodFlow
{
    internal static class Il2CppAsync
    {
        interface IWait { bool Check(); }

        sealed class GameTask<T> : IWait
        {
            public Il2CppSystem.Threading.Tasks.Task<T> Task; public TaskCompletionSource<T> Tcs;
            public bool Check()
            {
                if (!Task.IsCompleted) return false;
                if (Task.IsFaulted) Tcs.TrySetException(new Exception("game task failed: " + (Task.Exception?.ToString() ?? "?")));
                else if (Task.IsCanceled) Tcs.TrySetCanceled();
                else Tcs.TrySetResult(Task.Result);
                return true;
            }
        }

        sealed class GameTaskPlain : IWait
        {
            public Il2CppSystem.Threading.Tasks.Task Task; public TaskCompletionSource<bool> Tcs;
            public bool Check()
            {
                if (!Task.IsCompleted) return false;
                if (Task.IsFaulted) Tcs.TrySetException(new Exception("game task failed: " + (Task.Exception?.ToString() ?? "?")));
                else if (Task.IsCanceled) Tcs.TrySetCanceled();
                else Tcs.TrySetResult(true);
                return true;
            }
        }

        sealed class Timer : IWait
        {
            public float Until; public int Frames; public TaskCompletionSource<bool> Tcs;
            public bool Check()
            {
                if (Frames > 0) { Frames--; return false; }
                if (UnityEngine.Time.realtimeSinceStartup < Until) return false;
                Tcs.TrySetResult(true);
                return true;
            }
        }

        static readonly List<IWait> waits = new List<IWait>(), now = new List<IWait>();

        static TaskCompletionSource<T> New<T>() => new TaskCompletionSource<T>(TaskCreationOptions.None);

        public static Task<T> From<T>(Il2CppSystem.Threading.Tasks.Task<T> t)
        {
            var w = new GameTask<T> { Task = t, Tcs = New<T>() };
            if (!w.Check()) waits.Add(w);
            return w.Tcs.Task;
        }

        public static Task From(Il2CppSystem.Threading.Tasks.Task t)
        {
            var w = new GameTaskPlain { Task = t, Tcs = New<bool>() };
            if (!w.Check()) waits.Add(w);
            return w.Tcs.Task;
        }

        public static Task Seconds(float s) { var w = new Timer { Until = UnityEngine.Time.realtimeSinceStartup + s, Tcs = New<bool>() }; waits.Add(w); return w.Tcs.Task; }
        public static Task NextFrame() { var w = new Timer { Frames = 1, Tcs = New<bool>() }; waits.Add(w); return w.Tcs.Task; }

        public static void Pump()
        {
            if (waits.Count == 0) return;
            now.Clear(); now.AddRange(waits);
            foreach (var w in now)
            {
                bool done;
                try { done = w.Check(); } catch { done = true; }
                if (done) waits.Remove(w);
            }
        }
    }
}
