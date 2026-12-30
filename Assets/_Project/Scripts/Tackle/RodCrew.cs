using System;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace Leviathan.Tackle
{
    /// <summary>
    /// A few threads that share out the rods of one step. The caller works along and returns when every rod is done, so nothing outside ever sees a half finished step.
    /// Steps follow each other within microseconds, four to a tick, so a helper keeps looking for a moment before it goes to sleep. Dispose it, or its threads stay.
    /// </summary>
    public sealed class RodCrew : IDisposable
    {
        const int LookFor = 200; // microseconds
        readonly Thread[] helpers; readonly SemaphoreSlim bell = new SemaphoreSlim(0); readonly object gate = new object();
        // One round of work. "ticket" holds the round (32 bits), how many rods it has (16) and the next one to hand out (16). They change together, so a helper that wakes up late can't take work from the wrong round.
        long ticket; int left, asleep; Action<int> job; volatile bool closing; Exception fault;

        public RodCrew(int helperThreads)
        {
            helpers = new Thread[Math.Max(0, helperThreads)]; for (int i = 0; i < helpers.Length; i++) { helpers[i] = new Thread(Help) { IsBackground = true, Name = "Rods " + (i + 1) }; helpers[i].Start(); }
        }
        public int Helpers => helpers.Length;

        /// <summary>Calls each(0) to each(n - 1), in any order and on any thread. Pass the same delegate every time, so that nothing is allocated. An error in one of them comes out here.</summary>
        public void Run(int n, Action<int> each)
        {
            if (closing) throw new ObjectDisposedException(nameof(RodCrew)); if (n <= 0) return; if (n > 65535) throw new ArgumentOutOfRangeException(nameof(n)); if (n == 1 || helpers.Length == 0) { for (int i = 0; i < n; i++) each(i); return; }
            job = each; Volatile.Write(ref left, n); long round = (Volatile.Read(ref ticket) >> 32) + 1; Interlocked.Exchange(ref ticket, round << 32 | (long)n << 16);
            int wake = Math.Min(Volatile.Read(ref asleep), n - 1); if (wake > 0) bell.Release(wake);
            Work(round); var spin = new SpinWait(); while (Volatile.Read(ref left) > 0) { if (spin.NextSpinWillYield) spin.Reset(); spin.SpinOnce(); }
            if (fault != null) { var e = fault; fault = null; ExceptionDispatchInfo.Capture(e).Throw(); }
        }

        void Work(long round)
        {
            for (;;)
            {
                long now = Volatile.Read(ref ticket); if (now >> 32 != round) return; int i = (int)(now & 0xFFFF), n = (int)(now >> 16 & 0xFFFF); if (i >= n) return;
                if (Interlocked.CompareExchange(ref ticket, now + 1, now) != now) continue;
                try { job(i); } catch (Exception e) { lock (gate) fault ??= e; } finally { Interlocked.Decrement(ref left); }
            }
        }

        void Help()
        {
            long done = 0; var clock = new System.Diagnostics.Stopwatch(); long patience = LookFor * System.Diagnostics.Stopwatch.Frequency / 1000000;
            while (!closing)
            {
                clock.Restart(); long round; while ((round = Volatile.Read(ref ticket) >> 32) == done && !closing && clock.ElapsedTicks < patience) Thread.SpinWait(20);
                if (round != done) { done = round; Work(round); continue; }
                Interlocked.Increment(ref asleep); if (Volatile.Read(ref ticket) >> 32 == done && !closing) bell.Wait(); Interlocked.Decrement(ref asleep);
            }
        }

        public void Dispose() { if (closing) return; closing = true; bell.Release(helpers.Length + 1); foreach (var t in helpers) t.Join(); bell.Dispose(); }
    }
}
