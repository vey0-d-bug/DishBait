using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Leviathan.Net;
using Steamworks;

namespace Leviathan.Steam
{
    /// <summary>A connection to a friend's game over Steam's relays. Steam proves who the friend is, and neither side sees the other's address.</summary>
    public sealed class SteamLink : Link
    {
        readonly HSteamNetConnection conn; readonly ulong peer; int closed; readonly IntPtr[] batch = new IntPtr[64]; byte[] buf = new byte[4096];
        public SteamLink(HSteamNetConnection conn, ulong peer) { this.conn = conn; this.peer = peer; }
        public HSteamNetConnection Handle => conn; public override ulong Peer => peer; public override bool Closed => Volatile.Read(ref closed) != 0;

        public override void Send(Msg t, Action<BinaryWriter> b) => Push(Pack(t, b), Constants.k_nSteamNetworkingSend_Reliable);
        public override void SendFast(Msg t, Action<BinaryWriter> b) => Push(Pack(t, b), Constants.k_nSteamNetworkingSend_UnreliableNoNagle);
        void Push(byte[] p, int flags)
        {
            if (Closed) return; var pin = GCHandle.Alloc(p, GCHandleType.Pinned); EResult r; try { r = SteamNetworkingSockets.SendMessageToConnection(conn, pin.AddrOfPinnedObject(), (uint)p.Length, flags, out _); } finally { pin.Free(); }
            // A lost position does not matter. A lost event would leave the two games disagreeing.
            if (r != EResult.k_EResultOK && (flags & Constants.k_nSteamNetworkingSend_Reliable) != 0) Close();
        }

        public override void Poll(Action<Msg, BinaryReader> handle)
        {
            while (!Closed)
            {
                int n = SteamNetworkingSockets.ReceiveMessagesOnConnection(conn, batch, batch.Length); if (n < 0) { Close(); return; }
                for (int i = 0; i < n; i++)
                {
                    int len; bool ok;
                    try { var m = Marshal.PtrToStructure<SteamNetworkingMessage_t>(batch[i]); len = m.m_cbSize; ok = len >= 1 && len <= Wire.MaxFrame; if (ok) { if (buf.Length < len) buf = new byte[len]; Marshal.Copy(m.m_pData, buf, 0, len); } }
                    finally { SteamNetworkingMessage_t.Release(batch[i]); }
                    if (Closed) continue; if (!ok || !Unpack(buf, len, handle)) Close(); // the rest of the batch still has to be released
                }
                if (n < batch.Length) return;
            }
        }
        /// <summary>Lets messages already queued go out first, so that a goodbye arrives.</summary>
        public override void Close() { if (Interlocked.Exchange(ref closed, 1) == 0) SteamNetworkingSockets.CloseConnection(conn, 0, null, true); }
    }
}
