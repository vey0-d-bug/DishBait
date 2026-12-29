using System;
using System.Collections.Concurrent;
using System.IO;
using System.Text;
using System.Threading;

namespace Leviathan.Net
{
    /// <summary>
    /// A connection to one other game. Messages sent with Send always arrive and stay in order. Messages sent with SendFast may be lost,
    /// which is right for positions: the next one replaces them. Sockets, Steam and tests each have their own version.
    /// </summary>
    public abstract class Link : IDisposable
    {
        public abstract bool Closed { get; }
        /// <summary>Who is on the other end, when the network itself has proven it (a Steam id). 0 when nobody has.</summary>
        public virtual ulong Peer => 0;
        public abstract void Send(Msg type, Action<BinaryWriter> body);
        public abstract void SendFast(Msg type, Action<BinaryWriter> body);
        public abstract void Poll(Action<Msg, BinaryReader> handle);
        public abstract void Close();
        public void Dispose() => Close();

        /// <summary>One packet: the message type, then its body.</summary>
        public static byte[] Pack(Msg type, Action<BinaryWriter> body) { using var m = new MemoryStream(); using var w = new BinaryWriter(m, Encoding.UTF8); w.Write((byte)type); body?.Invoke(w); w.Flush(); return m.ToArray(); }
        /// <summary>Reads one packet. False when it is damaged, so that the caller can drop the connection.</summary>
        public static bool Unpack(byte[] packet, int length, Action<Msg, BinaryReader> handle)
        {
            if (length < 1 || length > Wire.MaxFrame) return false;
            try { using var r = new BinaryReader(new MemoryStream(packet, 1, length - 1, false), Encoding.UTF8); handle((Msg)packet[0], r); return true; }
            catch (Exception x) when (x is EndOfStreamException or FormatException or DecoderFallbackException) { return false; }
        }
    }

    /// <summary>Two ends in the same process. Tests use it to stand in for Steam, with packet loss when they want it.</summary>
    public sealed class MemoryLink : Link
    {
        readonly ConcurrentQueue<byte[]> inbox = new(); MemoryLink other; int closed; readonly ulong peer; readonly Random dice; readonly double loss;
        MemoryLink(ulong peer, double loss, int seed) { this.peer = peer; this.loss = loss; dice = new Random(seed); }
        public static (MemoryLink a, MemoryLink b) Pair(ulong idA, ulong idB, double loss = 0) { var a = new MemoryLink(idB, loss, 1); var b = new MemoryLink(idA, loss, 2); a.other = b; b.other = a; return (a, b); }
        public override bool Closed => Volatile.Read(ref closed) != 0; public override ulong Peer => peer;
        public override void Send(Msg t, Action<BinaryWriter> b) { if (!Closed) other.inbox.Enqueue(Pack(t, b)); }
        public override void SendFast(Msg t, Action<BinaryWriter> b) { if (!Closed && dice.NextDouble() >= loss) other.inbox.Enqueue(Pack(t, b)); }
        public override void Poll(Action<Msg, BinaryReader> h) { while (!Closed && inbox.TryDequeue(out var p)) if (!Unpack(p, p.Length, h)) Close(); }
        public override void Close() { Volatile.Write(ref closed, 1); Volatile.Write(ref other.closed, 1); }
    }
}
