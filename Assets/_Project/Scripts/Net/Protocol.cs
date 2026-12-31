using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Net
{
    public enum Msg : byte
    {
        // client to server
        Hello = 1, SetGear, Buy, Resolve, Travel, Director, Assist, UdpHello, Input, ResetLine, Anchor, Tie,
        ReefRun = 20, ReefCatch, ReefMail, // the shared reef, see ReefRoom
        // server to client
        Welcome = 32, Profile, Feed, Announce, Event, Market, Board, Party, Bounties, Lightning, Reject, Note,
        ReefRoster = 48, ReefPost,
        World = 64, Players, Boats, Fish, Self,
        ReefFast = 72, ReefRod // both ways, and may be lost
    }

    public static class Wire
    {
        public const int Version = 20, DefaultPort = 27960, MaxFrame = 1 << 18, MaxDatagram = 1200;
        public static void Put(this BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        public static Vector3 V3(this BinaryReader r) => new(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
        public static void PutQ(this BinaryWriter w, Quaternion q) { w.Write((short)(q.x * 32767)); w.Write((short)(q.y * 32767)); w.Write((short)(q.z * 32767)); w.Write((short)(q.w * 32767)); }
        public static Quaternion Q(this BinaryReader r) => new Quaternion(r.ReadInt16() / 32767f, r.ReadInt16() / 32767f, r.ReadInt16() / 32767f, r.ReadInt16() / 32767f).normalized;
        public static void PutHalf(this BinaryWriter w, float f) => w.Write(Mathf.FloatToHalf(f));
        public static float Half(this BinaryReader r) => Mathf.HalfToFloat(r.ReadUInt16());
        public static void PutAngle(this BinaryWriter w, float deg) => w.Write((ushort)(Mathf.Repeat(deg, 360f) / 360f * 65535f));
        public static float Angle(this BinaryReader r) => r.ReadUInt16() / 65535f * 360f;
        public static void Put(this BinaryWriter w, Loadout g) { w.Write(g.Rod); w.Write(g.Reel); w.Write(g.Line); w.Write(g.Lure); w.Write(g.Weight); w.Write(g.Leader); w.Write(g.Soft); w.Write(g.Colour); w.Write(g.Natural); }
        public static Loadout Gear(this BinaryReader r) => new(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
        public const ushort NoBoat = 0xFFFF;
        /// <summary>Writes a block with its length in front, so that a reader can skip what a newer game added at its end.</summary>
        public static void PutBlock(this BinaryWriter w, Action<BinaryWriter> body) { long at = w.BaseStream.Position; w.Write((byte)0); body(w); w.Flush(); long end = w.BaseStream.Position; w.BaseStream.Position = at; w.Write(checked((byte)(end - at - 1))); w.Flush(); w.BaseStream.Position = end; }
        public static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z) && v.sqrMagnitude < 1e9f;
        public static void Put(this BinaryWriter w, CatchRecord c) { w.Write(c.Angler ?? ""); w.Write((byte)c.Species); w.Write(c.Kg); w.Write(c.LengthM); w.Write((byte)c.Sector); w.Write(c.When); w.Write(c.Kept); w.Write(c.Value); w.Write(c.FishName ?? ""); }
        public static CatchRecord Catch(this BinaryReader r) { var c = new CatchRecord { Angler = r.ReadString(), Species = (SpeciesId)r.ReadByte(), Kg = r.ReadSingle(), LengthM = r.ReadSingle(), Sector = (SectorId)r.ReadByte(), When = r.ReadDouble(), Kept = r.ReadBoolean(), Value = r.ReadInt32(), FishName = r.ReadString() }; if (c.FishName == "") c.FishName = null; return c; }
    }

    /// <summary>Length-prefixed messages over a non-blocking TCP socket.</summary>
    public sealed class Framed : Link
    {
        readonly Socket Socket; bool closed; public override bool Closed => closed; byte[] inBuf = new byte[8192]; int have; byte[] outBuf = new byte[8192]; int outLen, outPos;
        public Framed(Socket s) { Socket = s; s.Blocking = false; s.NoDelay = true; }

        /// <summary>A stream has no fast lane. NetServer and NetClient use UDP next to it when they can.</summary>
        public override void SendFast(Msg type, Action<BinaryWriter> body) => Send(type, body);
        public override void Send(Msg type, Action<BinaryWriter> body)
        {
            if (Closed) return; using var m = new MemoryStream(); using var w = new BinaryWriter(m, Encoding.UTF8); w.Write(0); w.Write((byte)type); body?.Invoke(w); w.Flush();
            var b = m.GetBuffer(); int n = (int)m.Length; BitConverter.TryWriteBytes(new Span<byte>(b, 0, 4), n - 4);
            if (outPos > 0) { Buffer.BlockCopy(outBuf, outPos, outBuf, 0, outLen - outPos); outLen -= outPos; outPos = 0; }
            if (outLen + n > 4 << 20) { Close(); return; } // the peer has stopped reading
            if (outBuf.Length < outLen + n) Array.Resize(ref outBuf, Math.Max(outBuf.Length * 2, outLen + n)); Buffer.BlockCopy(b, 0, outBuf, outLen, n); outLen += n; Flush();
        }

        public void Flush()
        {
            while (!Closed && outPos < outLen) { int n = Socket.Send(outBuf, outPos, outLen - outPos, SocketFlags.None, out var e); if (e == SocketError.WouldBlock) return; if (e != SocketError.Success || n <= 0) { Close(); return; } outPos += n; }
            outPos = outLen = 0;
        }

        public override void Poll(Action<Msg, BinaryReader> handle)
        {
            Flush();
            while (!Closed)
            {
                if (have == inBuf.Length) Array.Resize(ref inBuf, inBuf.Length * 2);
                int n = Socket.Receive(inBuf, have, inBuf.Length - have, SocketFlags.None, out var e);
                if (e == SocketError.WouldBlock) break; if (e != SocketError.Success || n <= 0) { Close(); break; }
                have += n; int p = 0;
                while (have - p >= 5)
                {
                    int len = BitConverter.ToInt32(inBuf, p); if (len < 1 || len > Wire.MaxFrame) { Close(); return; }
                    if (have - p - 4 < len) break;
                    try { using var r = new BinaryReader(new MemoryStream(inBuf, p + 5, len - 1, false), Encoding.UTF8); handle((Msg)inBuf[p + 4], r); }
                    catch (Exception x) when (x is EndOfStreamException or FormatException or DecoderFallbackException) { Close(); return; }
                    p += 4 + len;
                }
                if (p > 0) { Buffer.BlockCopy(inBuf, p, inBuf, 0, have - p); have -= p; }
            }
        }
        public override void Close() { if (closed) return; closed = true; try { Socket.Close(); } catch (SocketException) { } }
    }

    public struct PlayerState { public uint Id; public Vector3 Pos; public float Yaw; public bool Moving; public short Boat; public Vector3 DeckPos; public AnglerState State; public float Charge, Tension; public Vector3 Lure, RodDir, TipLoad; public Loadout Gear; public byte Palette; public uint Fish; /** Where the rod is held, from the feet and turned with the body. */ public Vector3 Butt; }
    public struct BoatState { public ushort Id; public Vector3 Pos; public Quaternion Rot; public float Speed; public AnchorState Anchor; public Vector3 AnchorAt; /** The player whose boat it is, 0 for AI crews. */ public uint Owner; /** The boat this one has its ropes on, or NoBoat. */ public ushort TiedTo; }
    public struct FishState { public uint Id; public SpeciesId Species; public float Kg, Yaw, Pitch, TailPhase, Stamina; public Vector3 Pos; public FishMode Mode; public float Hue; }
    public struct SelfState { public AnglerState State; public float Charge, TensionN, BreakN, DragN, LineOut, LineDepth, Wear, DragSlip, LureSpeed, StateTime; public Vector3 Lure, Tip; public uint Fish; public bool LureWet, OnBottom; public float Current; }
    public struct WorldState { public double SimTime, ClockSeconds; public SectorId Sector; public WeatherState Weather; public WeatherPreset Preset; public float SurfaceTemp, DeepTemp, ThermoDepth, Turbidity, Hatch, Solunar, OxygenSurface; public int Online; }
    public struct PartyMember { public uint Id; public string Name; public int Level; public SectorId Sector; public bool Self; public bool Fighting; }
}
