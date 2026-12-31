using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Net
{
    /// <summary>Two buffered states of a remote object, so that it can be drawn slightly in the past without jumps.</summary>
    /// <summary>
    /// The last few updates of one thing. The picture runs a little behind the server (InterpolationDelay), so Seek picks the two updates around
    /// that moment. Keeping only the newest two is not enough: they lie after the moment being drawn, and everything moves in steps.
    /// </summary>
    public sealed class Track<T>
    {
        public T A, B; public double Ta = -1, Tb = -1; readonly List<(double t, T s)> past = new();
        public void Push(double t, T s) { if (past.Count > 0 && t <= past[^1].t) return; past.Add((t, s)); if (past.Count > 24) past.RemoveAt(0); if (past.Count == 1) { A = B = s; Ta = t - 0.033; Tb = t; } }
        public void Seek(double t)
        {
            if (past.Count < 2) return; int i = 1; while (i < past.Count - 1 && past[i].t < t) i++;
            (Ta, A) = past[i - 1]; (Tb, B) = past[i]; if (i > 1) past.RemoveRange(0, i - 1);
        }
        /// <summary>0 at A, 1 at B, and a little beyond when the next update is late.</summary>
        public float Blend(double t) => Tb <= Ta ? 1f : Mathf.Clamp((float)((t - Ta) / (Tb - Ta)), 0f, 1.25f);
    }

    public sealed class NetClient : IDisposable
    {
        public uint Id { get; private set; } public uint SeaSeed { get; private set; } public string Name { get; private set; } public bool Ready { get; private set; } public string Error { get; private set; }
        public PlayerProfile Profile { get; private set; } = new(); public WorldState World; public SelfState Self; public double SimTime { get; private set; }
        public readonly Dictionary<uint, Track<PlayerState>> Players = new(); public readonly Dictionary<ushort, Track<BoatState>> Boats = new(); public readonly Dictionary<uint, Track<FishState>> Fish = new();
        public readonly List<CatchRecord> Feed = new(), Board = new(); public readonly List<PartyMember> Party = new(); public readonly List<Bounty> Bounties = new(); public readonly FishMarket Market = new(1);
        public event Action<CatchRecord, bool> Caught; public event Action<string> Announced; public event Action<uint, SessionEvent> Event; public event Action<Vector3, uint> Lightning; public event Action<SectorId> SectorChanged; public event Action<string> Noted; public event Action<string> ProfileReceived;
        /// <summary>How far the picture runs behind. Updates over the internet arrive less evenly than on one PC.</summary>
        public readonly double InterpolationDelay = 0.085; public double RenderTime => SimTime - InterpolationDelay; public long BytesIn { get; private set; } public bool UsingUdp { get; private set; }
        Link tcp; readonly Socket udp; EndPoint server; uint udpKey, seq; readonly byte[] buf = new byte[4096]; double clockError; float udpTimer; bool gotWorld; readonly Arrival arrival; IAsyncResult connecting; Socket raw; double connectAge;

        public NetClient(string host, int port, string name, string token, SectorId sector) : this(host, port, new Arrival { Name = name, Token = token ?? "", Sector = sector }) { }
        /// <summary>Joins a friend's world over a link that is already open.</summary>
        public NetClient(Link link, Arrival a) { arrival = a; tcp = link; InterpolationDelay = 0.12; SayHello(); }
        void SayHello() => tcp.Send(Msg.Hello, w => { w.Write(Wire.Version); arrival.Write(w); });
        public NetClient(string host, int port, Arrival a)
        {
            arrival = a; IPAddress ip = null; if (!IPAddress.TryParse(host, out ip)) foreach (var h in Dns.GetHostAddresses(host)) if (h.AddressFamily == AddressFamily.InterNetwork) { ip = h; break; }
            if (ip == null) throw new ArgumentException($"no IPv4 address for {host}");
            server = new IPEndPoint(ip, port); raw = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp); connecting = raw.BeginConnect(server, null, null);
            udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false }; udp.Bind(new IPEndPoint(IPAddress.IsLoopback(ip) ? IPAddress.Loopback : IPAddress.Any, 0));
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) udp.IOControl(-1744830452, new byte[4], null);
        }

        public void Update(float dt)
        {
            if (Error != null) return;
            if (tcp == null)
            {
                connectAge += dt; if (!connecting.IsCompleted) { if (connectAge > 10) Error = "The server did not answer."; return; }
                try { raw.EndConnect(connecting); } catch (SocketException e) { Error = $"Could not connect: {e.SocketErrorCode}"; return; }
                tcp = new Framed(raw); SayHello();
            }
            SimTime += dt + Mathf.Clamp((float)clockError, -0.5f, 0.5f) * Mathf.Min(1, dt * 2f); clockError *= 1 - Mathf.Min(1, dt * 2f);
            tcp.Poll(Handle); if (tcp.Closed && Error == null) Error = "The connection to the server was lost.";
            if (udp != null && udpKey != 0) { udpTimer -= dt; if (udpTimer <= 0) { udpTimer = UsingUdp ? 2f : 0.25f; SendUdp(Msg.UdpHello, null); } }
            for (int i = 0; udp != null && i < 256; i++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n; try { if (udp.Available == 0) break; n = udp.ReceiveFrom(buf, ref from); } catch (SocketException) { break; }
                if (n < 1 || !from.Equals(server)) continue; UsingUdp = true; BytesIn += n;
                try { using var r = new BinaryReader(new MemoryStream(buf, 1, n - 1, false), Encoding.UTF8); Handle((Msg)buf[0], r); } catch (EndOfStreamException) { }
            }
            double now = RenderTime; foreach (var t in Players.Values) t.Seek(now); foreach (var t in Boats.Values) t.Seek(now); foreach (var t in Fish.Values) t.Seek(now); selfTrack.Seek(now); BlendSelf();
        }

        void SendUdp(Msg m, Action<BinaryWriter> body) { using var s = new MemoryStream(); using var w = new BinaryWriter(s); w.Write((byte)m); w.Write(udpKey); body?.Invoke(w); w.Flush(); try { udp.SendTo(s.GetBuffer(), 0, (int)s.Length, SocketFlags.None, server); } catch (SocketException) { } }

        readonly Track<SelfState> selfTrack = new();
        /// <summary>The player's own lure, line and tension move between two updates like everything else in the water, instead of jumping with each one.</summary>
        void BlendSelf()
        {
            if (selfTrack.Tb < 0) return; SelfState a = selfTrack.A, b = selfTrack.B; if (a.LureWet == b.LureWet && a.State == b.State && (a.Lure - b.Lure).sqrMagnitude < 9f) { float k = selfTrack.Blend(RenderTime); b.Lure = Vector3.LerpUnclamped(a.Lure, b.Lure, k); b.Tip = Vector3.LerpUnclamped(a.Tip, b.Tip, k); b.LineOut = Mathf.LerpUnclamped(a.LineOut, b.LineOut, k); b.LineDepth = Mathf.LerpUnclamped(a.LineDepth, b.LineDepth, k); b.TensionN = Mathf.Max(0, Mathf.LerpUnclamped(a.TensionN, b.TensionN, k)); } Self = b;
        }

        byte strikes; short drag;
        public void SendInput(bool cast, bool strikeNow, int dragNotches, Vector3 aim, float lift, bool move, Vector3 pos, float yaw, float throttle, float steer, bool slowReel = false, Vector3? butt = null)
        {
            if (!Ready) return; if (strikeNow) strikes++; drag += (short)dragNotches; seq++;
            void Body(BinaryWriter w) { w.Write(seq); w.Write((byte)((cast ? 1 : 0) | (move ? 2 : 0) | (slowReel ? 4 : 0) | (butt != null ? 8 : 0))); w.Write(strikes); w.Write(drag); w.Put(aim); w.Put(pos); w.Write(yaw); w.Write(lift); w.Write(throttle); w.Write(steer); if (butt is { } b) { w.PutHalf(b.x); w.PutHalf(b.y); w.PutHalf(b.z); } }
            if (UsingUdp) SendUdp(Msg.Input, Body); else tcp.SendFast(Msg.Input, Body);
        }
        /// <summary>What came for the shared reef since it was last looked at, in order. Whoever fishes there empties it once a frame.</summary>
        public readonly Queue<ReefNote> Reef = new();
        void Keep(in ReefNote n) { if (Reef.Count > 8192) Reef.Clear(); Reef.Enqueue(n); }
        void Fast(Msg m, Action<BinaryWriter> b) { if (UsingUdp) SendUdp(m, b); else tcp?.SendFast(m, b); }
        /// <summary>This PC runs that angler's rod from now on, or no longer.</summary>
        public void ReefRun(uint angler, bool on) => tcp?.Send(Msg.ReefRun, w => { w.Write(angler); w.Write(on); });
        public void ReefCatch(uint angler, SpeciesId s, float kg) => tcp?.Send(Msg.ReefCatch, w => { w.Write(angler); w.Write((byte)s); w.Write(kg); });
        public void ReefRod(uint angler, RodReport r) => Fast(Msg.ReefRod, w => { w.Write(angler); w.Write(SimTime); ReefRoom.Put(w, r); });
        /// <summary>To another PC on the reef: a player's number, or one of the addresses in ReefRoom.</summary>
        public void ReefSend(uint to, byte[] data, bool mustArrive) { void Body(BinaryWriter w) { w.Write(to); w.Write(data); } if (mustArrive) tcp?.Send(Msg.ReefMail, Body); else Fast(Msg.ReefFast, Body); }
        public void SetGear(Loadout g) => tcp?.Send(Msg.SetGear, w => w.Put(g));
        public void Buy(int slot, int i) => tcp?.Send(Msg.Buy, w => { w.Write((byte)slot); w.Write((byte)i); });
        public void Resolve(bool keep) => tcp?.Send(Msg.Resolve, w => w.Write(keep));
        public void Travel(SectorId s) => tcp?.Send(Msg.Travel, w => w.Write((byte)s));
        public void Director(int weather, float hour) => tcp?.Send(Msg.Director, w => { w.Write((sbyte)weather); w.Write(hour); });
        public void ResetLine() => tcp?.Send(Msg.ResetLine, null);
        public void ToggleTie() => tcp?.Send(Msg.Tie, null);
        public void ToggleAnchor() => tcp?.Send(Msg.Anchor, null);
        public void Assist() => tcp?.Send(Msg.Assist, null);

        void Handle(Msg m, BinaryReader r)
        {
            switch (m)
            {
                case Msg.Welcome: Id = r.ReadUInt32(); udpKey = r.ReadUInt32(); SeaSeed = r.ReadUInt32(); SimTime = r.ReadDouble(); Name = r.ReadString(); break;
                case Msg.Reject: Error = r.ReadString(); break;
                case Msg.Profile: { string j = r.ReadString(); Profile = JsonUtility.FromJson<PlayerProfile>(j); ProfileReceived?.Invoke(j); break; }
                case Msg.ReefRoster: Keep(new ReefNote { Roster = ReefRoom.Read(r) }); break;
                case Msg.ReefPost or Msg.ReefFast: { uint from = r.ReadUInt32(); Keep(new ReefNote { From = from, Data = r.ReadBytes(ReefRoom.MostMail) }); break; }
                case Msg.Note: Noted?.Invoke(r.ReadString()); break;
                case Msg.Feed: { var c = r.Catch(); bool t = r.ReadBoolean(); Feed.Add(c); if (Feed.Count > 32) Feed.RemoveAt(0); Caught?.Invoke(c, t); break; }
                case Msg.Announce: Announced?.Invoke(r.ReadString()); break;
                case Msg.Event: Event?.Invoke(r.ReadUInt32(), (SessionEvent)r.ReadByte()); break;
                case Msg.Lightning: { var p = r.V3(); Lightning?.Invoke(p, r.ReadUInt32()); break; }
                case Msg.Market: foreach (var s in Species.All) Market.SetDemand(s.Id, r.ReadSingle(), r.ReadSingle()); break;
                case Msg.Board: { int n = r.ReadByte(); Board.Clear(); for (int i = 0; i < n; i++) Board.Add(r.Catch()); break; }
                case Msg.Bounties: { int n = r.ReadUInt16(); Bounties.Clear(); for (int i = 0; i < n; i++) Bounties.Add(new Bounty { FishName = r.ReadString(), Species = (SpeciesId)r.ReadByte(), Kg = r.ReadSingle(), Reward = r.ReadInt32(), LostBy = r.ReadString(), Sector = (SectorId)r.ReadByte() }); break; }
                case Msg.Party: { int n = r.ReadByte(); Party.Clear(); for (int i = 0; i < n; i++) { var p = new PartyMember { Id = r.ReadUInt32(), Name = r.ReadString(), Level = r.ReadUInt16(), Sector = (SectorId)r.ReadByte(), Fighting = r.ReadBoolean() }; p.Self = p.Id == Id; Party.Add(p); } break; }
                case Msg.World:
                    {
                        var w = new WorldState { SimTime = r.ReadDouble(), ClockSeconds = r.ReadDouble(), Sector = (SectorId)r.ReadByte(), Preset = (WeatherPreset)r.ReadByte() }; if (w.SimTime <= World.SimTime && gotWorld) return;
                        w.Weather = new WeatherState { WindSpeed = r.ReadSingle(), WindDirection = r.ReadSingle(), Rain = r.ReadSingle(), Cloud = r.ReadSingle(), Mist = r.ReadSingle(), Lightning = r.ReadSingle(), AirTemp = r.ReadSingle(), Pressure = r.ReadSingle() };
                        w.SurfaceTemp = r.ReadSingle(); w.DeepTemp = r.ReadSingle(); w.ThermoDepth = r.ReadSingle(); w.Turbidity = r.ReadSingle(); w.Hatch = r.ReadSingle(); w.Solunar = r.ReadSingle(); w.OxygenSurface = r.ReadSingle(); w.Online = r.ReadUInt16();
                        bool changed = !gotWorld || w.Sector != World.Sector; World = w; double e = w.SimTime - SimTime; if (Math.Abs(e) > 0.5 || !gotWorld) { SimTime = w.SimTime; clockError = 0; } else clockError = clockError * 0.9 + e * 0.1;
                        gotWorld = true; if (changed) { Players.Clear(); Boats.Clear(); Fish.Clear(); SectorChanged?.Invoke(w.Sector); } Ready = Id != 0; break;
                    }
                case Msg.Self:
                    { double st = r.ReadDouble(); var self = new SelfState { State = (AnglerState)r.ReadByte(), Charge = r.ReadSingle(), TensionN = r.ReadSingle(), BreakN = r.ReadSingle(), DragN = r.ReadSingle(), LineOut = r.ReadSingle(), LineDepth = r.ReadSingle(), Wear = r.ReadSingle(), DragSlip = r.ReadSingle(), LureSpeed = r.ReadSingle(), StateTime = r.ReadSingle(), Lure = r.V3(), Tip = r.V3(), Fish = r.ReadUInt32(), LureWet = r.ReadBoolean(), OnBottom = r.ReadBoolean(), Current = r.ReadSingle() }; selfTrack.Push(st, self); break; }
                case Msg.Players:
                    {
                        double t = r.ReadDouble(); int n = r.ReadByte();
                        for (int i = 0; i < n; i++)
                        {
                            int size = r.ReadByte(); long next = r.BaseStream.Position + size; var p = new PlayerState { Id = r.ReadUInt32(), Pos = r.V3(), Yaw = r.Angle() }; byte f = r.ReadByte(); p.Moving = (f & 1) != 0; p.State = (AnglerState)(f >> 1); p.Boat = r.ReadSByte(); p.DeckPos = new Vector3(r.Half(), r.Half(), r.Half()); p.Charge = r.ReadByte() / 255f; p.Tension = r.ReadByte() / 255f; p.Lure = r.V3();
                            p.RodDir = new Vector3(r.Half(), r.Half(), r.Half()); p.TipLoad = new Vector3(r.Half(), r.Half(), r.Half()); p.Gear = r.Gear(); p.Palette = r.ReadByte(); p.Fish = r.ReadUInt32(); p.Butt = new Vector3(r.Half(), r.Half(), r.Half()); r.BaseStream.Position = next; Get(Players, p.Id).Push(t, p);
                        }
                        Prune(Players, t); break;
                    }
                case Msg.Boats: { double t = r.ReadDouble(); int n = r.ReadByte(); for (int i = 0; i < n; i++) { var b = new BoatState { Id = r.ReadUInt16(), Pos = r.V3(), Rot = r.Q(), Speed = r.Half(), Anchor = (AnchorState)r.ReadByte(), AnchorAt = r.V3(), Owner = r.ReadUInt32(), TiedTo = r.ReadUInt16() }; Get(Boats, b.Id).Push(t, b); } Prune(Boats, t); break; }
                case Msg.Fish: { double t = r.ReadDouble(); int n = r.ReadByte(); for (int i = 0; i < n; i++) { var f = new FishState { Id = r.ReadUInt32(), Species = (SpeciesId)r.ReadByte(), Kg = r.Half(), Pos = r.V3(), Yaw = r.Angle(), Pitch = r.Angle(), TailPhase = r.Half(), Mode = (FishMode)r.ReadByte(), Stamina = r.ReadByte() / 255f, Hue = r.ReadSByte() / 127f }; Get(Fish, f.Id).Push(t, f); } Prune(Fish, t); break; }
            }
        }
        static Track<T> Get<K, T>(Dictionary<K, Track<T>> d, K k) { if (!d.TryGetValue(k, out var t)) d[k] = t = new Track<T>(); return t; }
        static void Prune<K, T>(Dictionary<K, Track<T>> d, double t) { List<K> dead = null; foreach (var e in d) if (t - e.Value.Tb > 1.0) (dead ??= new List<K>()).Add(e.Key); if (dead != null) foreach (var k in dead) d.Remove(k); }
        public void Dispose() { tcp?.Dispose(); if (tcp == null) raw?.Close(); udp?.Close(); }

        /// <summary>The player as they stand now, to go on from the same spot in another world.</summary>
        public Arrival Here()
        {
            var a = new Arrival { Name = arrival.Name, Token = arrival.Token, Sector = World.Sector }; if (!Players.TryGetValue(Id, out var t)) return a; var me = t.B; a.HasPlace = true; a.Pos = me.Pos; a.Yaw = me.Yaw;
            if (me.Boat >= 0 && Boats.TryGetValue((ushort)me.Boat, out var bt)) { var b = bt.B; a.OnBoat = true; a.Deck = me.DeckPos; a.BoatPos = b.Pos; a.BoatYaw = b.Rot.eulerAngles.y; a.Anchored = b.Anchor == AnchorState.Holding; a.AnchorAt = b.AnchorAt; }
            if (Self.State == AnglerState.Fighting && Fish.TryGetValue(Self.Fish, out var ft)) { var f = ft.B; a.HasFight = !Species.Get(f.Species).IsBoss; a.Species = f.Species; a.Kg = f.Kg; a.Hue = f.Hue; a.Stamina = f.Stamina; a.FishPos = f.Pos; a.LineOut = Self.LineOut; }
            return a;
        }
    }
}
