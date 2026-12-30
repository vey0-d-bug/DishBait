using System;
using Leviathan.Contracts;

namespace Leviathan.Reef
{
    /// <summary>
    /// A fixed ring of events. Every reader has a cursor of its own, so nobody takes events from anybody else. When readers fall too far behind, the oldest
    /// events are gone and Read says how many. Used from the simulation's thread only.
    /// </summary>
    public sealed class EventRing<T> : IEventStream<T> where T : unmanaged
    {
        readonly T[] ring; long head; public EventRing(int size) { ring = new T[size]; } public long Count => head;
        public void Post(in T e) { ring[head % ring.Length] = e; head++; }
        public int Read(ref long cursor, Span<T> into, out int missed)
        {
            // A cursor from another world can lie ahead of this ring. It starts over at the newest event.
            missed = 0; if (cursor < 0 || cursor > head) cursor = head; long oldest = Math.Max(0, head - ring.Length); if (cursor < oldest) { missed = (int)Math.Min(int.MaxValue, oldest - cursor); cursor = oldest; }
            int n = (int)Math.Min(into.Length, head - cursor); for (int i = 0; i < n; i++) into[i] = ring[(cursor + i) % ring.Length]; cursor += n; return n;
        }
    }
}
