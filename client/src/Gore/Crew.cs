using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Atsuko.Gore
{
    internal sealed class Crew : TaskScheduler
    {
        internal static readonly int Threads = Math.Max(1, Math.Min(5, Environment.ProcessorCount / 3));
        internal static readonly Crew Sched = new Crew();
        internal static readonly ParallelOptions Few = new ParallelOptions { MaxDegreeOfParallelism = Threads, TaskScheduler = Sched };
        readonly Queue<Task> q = new Queue<Task>(); int idle, started;

        protected override void QueueTask(Task t)
        {
            bool start = false;
            lock (q) { q.Enqueue(t); if (idle > 0) Monitor.Pulse(q); if (idle < q.Count && started < Threads && !Atsuko.BloodFlow.Quit.Ending) { started++; start = true; } }
            if (start) Atsuko.BloodFlow.Quit.Own(new Thread(Loop) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal, Name = "Blood & Gore work" }).Start();
        }
        internal void Wake() { lock (q) Monitor.PulseAll(q); }
        void Loop()
        {
            Atsuko.BloodFlow.Spt5.Attach();
            try
            {
            while (true)
            {
                Task t;
                lock (q) { while (q.Count == 0 && !Atsuko.BloodFlow.Quit.Ending) { idle++; Monitor.Wait(q); idle--; } if (Atsuko.BloodFlow.Quit.Ending) return; t = q.Dequeue(); }
                TryExecuteTask(t);
            }
            }
            finally { Atsuko.BloodFlow.Spt5.Detach(); }
        }
        protected override bool TryExecuteTaskInline(Task t, bool queued) => TryExecuteTask(t);
        protected override IEnumerable<Task> GetScheduledTasks() { lock (q) return q.ToArray(); }
        public override int MaximumConcurrencyLevel => Threads;

        internal static bool Queue(WaitCallback f) { Task.Factory.StartNew(() => f(null), CancellationToken.None, TaskCreationOptions.DenyChildAttach, Sched); return true; }
        internal static Task Run(Action f) => Task.Factory.StartNew(f, CancellationToken.None, TaskCreationOptions.DenyChildAttach, Sched);
    }
}
