using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Leviathan.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Leviathan.Net
{
    /// <summary>TCP for things that must arrive, UDP for positions. One thread owns the world and all sockets.</summary>
    public sealed class NetServer : IDisposable
    {
        sealed class Client { public Link Tcp; public ServerPlayer Player; public uint UdpKey; public EndPoint Udp; public uint LastSeq; public byte LastStrike; public short LastDrag; public double LastMove, Joined; public string SavePath; public bool Greeted; public double LastTold = -9; }

        public readonly WorldServer World; public int Port { get; } public bool OpenDirector = true; public string SaveDir; public int ClientCount => clients.Count; public const int MaxPeople = MergeRule.MaxPeople;
        /// <summary>People in this world, AI anglers not counted.</summary>
        public int People => Volatile.Read(ref people); int people;
        /// <summary>No room for another friend. Counts those still on their way in.</summary>
        public bool Full => clients.Count + arriving.Count >= MaxPeople;
        /// <summary>True while the player is away in a friend's world: the clock stands still as soon as nobody is left.</summary>
        public volatile bool Sleep;
        readonly System.Collections.Concurrent.ConcurrentQueue<Link> arriving = new();
        /// <summary>Takes in a friend. Safe from any thread.</summary>
        public void Attach(Link l) => arriving.Enqueue(l);
        /// <summary>Sends every friend back to their own world.</summary>
        public void Dismiss(string why) => Run(_ => { foreach (var c in clients) if (c.Tcp.Peer != 0) { c.Tcp.Send(Msg.Reject, w => w.Write(why)); c.Tcp.Close(); } });
        /// <summary>The players who share the Jersey reef's new fishing.</summary>
        public readonly ReefRoom Reef;
        public long Ticks { get; private set; } public double AverageStepMs { get; private set; }
        readonly Socket listener, udp; readonly List<Client> clients = new(); readonly byte[] buf = new byte[2048]; readonly MemoryStream ms = new(new byte[4096], 0, 4096, true, true); readonly BinaryWriter mw; readonly RandomNumberGenerator rngKey = RandomNumberGenerator.Create();
        Thread thread; volatile bool stop; double time, nextSlow; int sendTick; public const float Tick = 1f / 60f;

        public NetServer(WorldServer world, int port = Wire.DefaultPort, bool lan = false)
        {
            World = world; Reef = new ReefRoom(world); mw = new BinaryWriter(ms, Encoding.UTF8); var ip = lan ? IPAddress.Any : IPAddress.Loopback;
            // Port 0 lets the system choose, but it only checks TCP: the same number can be reserved for UDP, so choose again then.
            for (int attempt = 0; ; attempt++)
            {
                listener = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { Blocking = false }; udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
                try { listener.Bind(new IPEndPoint(ip, port)); Port = ((IPEndPoint)listener.LocalEndPoint).Port; udp.Bind(new IPEndPoint(ip, Port)); listener.Listen(32); break; }
                catch (SocketException) when (port == 0 && attempt < 200) { listener.Dispose(); udp.Dispose(); }
            }
            if (Environment.OSVersion.Platform == PlatformID.Win32NT) udp.IOControl(-1744830452, new byte[4], null); // a closed client port must not break receives
            World.Caught += (r, t) => All(Msg.Feed, w => { w.Put(r); w.Write(t); });
            World.Announce += s => All(Msg.Announce, w => w.Write(s));
            World.PlayerEvent += (p, e) => InSector(p.Sector, Msg.Event, w => { w.Write(p.Id); w.Write((byte)e); });
            World.Lightning += (s, p, seed) => InSector(s, Msg.Lightning, w => { w.Put(p); w.Write(seed); });
            World.BountyPosted += _ => All(Msg.Bounties, WriteBounties);
        }

        readonly System.Collections.Concurrent.ConcurrentQueue<Action<WorldServer>> queue = new();
        /// <summary>Runs an action on the server thread before the next step.</summary>
        public void Run(Action<WorldServer> a) => queue.Enqueue(a);
        public void Start() { thread = new Thread(Loop) { IsBackground = true, Name = "Leviathan server" }; thread.Start(); }

        void Loop()
        {
            var sw = Stopwatch.StartNew(); double next = 0;
            while (!stop)
            {
                double now = sw.Elapsed.TotalSeconds; if (now < next) { Thread.Sleep(1); continue; }
                if (now - next > 0.25) next = now; next += Tick; double t0 = sw.Elapsed.TotalMilliseconds;
                try { Step(Tick); } catch (Exception e) { Debug.LogException(e); }
                AverageStepMs += (sw.Elapsed.TotalMilliseconds - t0 - AverageStepMs) * 0.02;
            }
        }

        public void Step(float dt)
        {
            time += dt; Ticks++; while (queue.TryDequeue(out var job)) job(World); Accept();
            for (int i = clients.Count - 1; i >= 0; i--) { var c = clients[i]; c.Tcp.Poll((m, r) => OnTcp(c, m, r)); if (c.Tcp.Closed || !c.Greeted && time - c.Joined > 10) Drop(c); }
            { int n = 0; foreach (var c in clients) if (c.Greeted) n++; Volatile.Write(ref people, n); } if (Sleep && clients.Count == 0) return;
            ReceiveUdp(); World.Step(dt); if (Reef.Step(time)) foreach (var c in clients) if (c.Greeted && Reef.Has(c.Player.Id)) c.Tcp.Send(Msg.ReefRoster, Reef.Write);
            if (++sendTick % 2 == 0) foreach (var c in clients) if (c.Greeted) SendSnapshot(c);
            if (time < nextSlow) return; nextSlow = time + 1.0;
            foreach (var c in clients) if (c.Greeted) { SendParty(c); c.Tcp.Send(Msg.Market, w => { foreach (var s in Species.All) { w.Write(World.Market.Demand(s.Id)); w.Write(World.Market.Trend(s.Id)); } }); c.Tcp.Send(Msg.Board, w => { w.Write((byte)World.Board.Top.Count); foreach (var r in World.Board.Top) w.Put(r); }); if (c.Player.Dirty) SendProfile(c); }
        }

        void Accept() { while (arriving.TryDequeue(out var l)) clients.Add(new Client { Tcp = l, Joined = time }); while (true) { Socket s; try { s = listener.Accept(); } catch (SocketException) { return; } clients.Add(new Client { Tcp = new Framed(s), Joined = time }); } }

        void Drop(Client c) { clients.Remove(c); c.Tcp.Dispose(); if (c.Player == null) return; Save(c); World.Leave(c.Player.Id); Debug.Log($"[server] {c.Player.Name} left"); }
        void Save(Client c) { if (c.SavePath == null) return; try { c.Player.Profile.Save(c.SavePath); } catch (IOException e) { Debug.LogWarning($"[server] could not save {c.Player.Name}: {e.Message}"); } }

        void OnTcp(Client c, Msg m, BinaryReader r)
        {
            if (!c.Greeted) { if (m == Msg.Hello) Greet(c, r); else c.Tcp.Close(); return; }
            var p = c.Player;
            switch (m)
            {
                case Msg.SetGear: World.SetGear(p, r.Gear()); SendProfile(c); break;
                case Msg.Buy: p.Profile.Buy(r.ReadByte(), r.ReadByte()); SendProfile(c); break;
                case Msg.Resolve: World.ResolveCatch(p, r.ReadBoolean()); SendProfile(c); Save(c); break;
                case Msg.Travel: { int s = r.ReadByte(); if (s < SectorInfo.Count) World.Place(p, (SectorId)s); break; }
                case Msg.Director:
                    {
                        int w = r.ReadSByte(); float h = r.ReadSingle(); if (c.Tcp.Peer != 0) { if (time - c.LastTold > 4) { c.LastTold = time; Tell(c, "Weather and time belong to the friend whose water this is."); } break; } if (!OpenDirector) break;
                        if (w >= 0 && w <= (int)WeatherPreset.Cat4Storm) World.SetWeather(p.Sector, (WeatherPreset)w); if (h >= 0 && h < 24) World.Clock.SetHour(h); break;
                    }
                case Msg.Assist: World.AssistBoss(p); break;
                case Msg.ResetLine: p.Session.ResetLine(); break;
                case Msg.Anchor: World.ToggleAnchor(p); break;
                case Msg.Tie: Tell(c, World.ToggleTie(p)); break;
                case Msg.Input: OnInput(c, r); break; // used when UDP is blocked
                case Msg.ReefRun or Msg.ReefCatch or Msg.ReefMail or Msg.ReefFast or Msg.ReefRod: OnReef(c, m, r); break;
            }
        }

        void OnReef(Client c, Msg m, BinaryReader r)
        {
            uint me = c.Player.Id; switch (m)
            {
                case Msg.ReefRun: Reef.Run(c.Player, r.ReadUInt32(), r.ReadBoolean(), time); return;
                case Msg.ReefRod: Reef.Rod(c.Player, r); return;
                case Msg.ReefCatch: Reef.Catch(c.Player, r.ReadUInt32(), (SpeciesId)r.ReadByte(), r.ReadSingle()); return;
            }
            bool fast = m == Msg.ReefFast; uint to = r.ReadUInt32(); int most = fast ? ReefRoom.MostFast : ReefRoom.MostMail; var data = r.ReadBytes(most + 1); if (data.Length > most || !Reef.Has(me)) return; Reef.Heard(me, time);
            foreach (var o in clients) if (o.Greeted && Reef.Goes(me, to, o.Player.Id)) { if (fast) Emit(o, Msg.ReefFast, w => { w.Write(me); w.Write(data); }); else o.Tcp.Send(Msg.ReefPost, w => { w.Write(me); w.Write(data); }); }
        }

        void Greet(Client c, BinaryReader r)
        {
            int v = r.ReadInt32();
            if (v != Wire.Version) { c.Tcp.Send(Msg.Reject, w => w.Write($"This server needs protocol {Wire.Version}, the client has {v}.")); c.Tcp.Close(); return; }
            var a = Arrival.Read(r); string token = a.Token; PlayerProfile prof = null; bool friend = c.Tcp.Peer != 0;
            int here = 0; foreach (var o in clients) if (o.Greeted) here++;
            if (friend && here >= MaxPeople) { c.Tcp.Send(Msg.Reject, w => w.Write("This world is full.")); c.Tcp.Close(); return; }
            if (friend) prof = PlayerProfile.FromGuest(a.Profile); // friends bring their own progress, and their own game saves it
            else if (SaveDir != null && token.Length is >= 16 and <= 128)
            {
                // The token is the player's secret, so only its hash is stored.
                c.SavePath = SavePathFor(SaveDir, token); prof = PlayerProfile.Load(c.SavePath);
            }
            prof ??= new PlayerProfile(); prof.Name = a.Name; var k = new byte[4]; rngKey.GetBytes(k); c.UdpKey = BitConverter.ToUInt32(k, 0) | 1;
            c.Player = World.Join(prof, a.Sector, false, friend ? null : token); World.Settle(c.Player, a); c.Player.Party = 1; c.Greeted = true; c.LastMove = time;
            c.Tcp.Send(Msg.Welcome, w => { w.Write(c.Player.Id); w.Write(c.UdpKey); w.Write(World.SeaSeed); w.Write(World.SimTime); w.Write(c.Player.Name); });
            SendProfile(c); foreach (var f in World.Feed) c.Tcp.Send(Msg.Feed, w => { w.Put(f); w.Write(false); }); c.Tcp.Send(Msg.Bounties, WriteBounties);
            Debug.Log($"[server] {c.Player.Name} joined in {a.Sector}");
        }

        public static string SavePathFor(string dir, string token) { using var sha = SHA256.Create(); return Path.Combine(dir, BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(token)), 0, 12).Replace("-", "").ToLowerInvariant() + ".json"); }
        static void Tell(Client c, string s) { if (s != null) c.Tcp.Send(Msg.Note, w => w.Write(s)); }

        void ReceiveUdp()
        {
            for (int n = 0; n < 512; n++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0); int len; try { if (udp.Available == 0) return; len = udp.ReceiveFrom(buf, ref from); } catch (SocketException) { return; }
                if (len < 5) continue; uint key = BitConverter.ToUInt32(buf, 1); Client c = null; foreach (var x in clients) if (x.Greeted && x.UdpKey == key) { c = x; break; } if (c == null) continue;
                c.Udp = from; var kind = (Msg)buf[0]; if (kind is not (Msg.Input or Msg.ReefFast or Msg.ReefRod)) continue;
                try { using var r = new BinaryReader(new MemoryStream(buf, 5, len - 5, false)); if (kind == Msg.Input) OnInput(c, r); else OnReef(c, kind, r); } catch (EndOfStreamException) { }
            }
        }

        void OnInput(Client c, BinaryReader r)
        {
            uint seq = r.ReadUInt32(); if (seq <= c.LastSeq) return; var p = c.Player;
            byte flags = r.ReadByte(), strikes = r.ReadByte(); short drag = r.ReadInt16(); Vector3 aim = r.V3(), pos = r.V3(); float yaw = r.ReadSingle(), lift = r.ReadSingle(), thr = r.ReadSingle(), steer = r.ReadSingle();
            Vector3? butt = null; if ((flags & 8) != 0) { var b = new Vector3(r.Half(), r.Half(), r.Half()); if (Wire.Finite(b)) butt = Vector3.ClampMagnitude(b, 2.3f); } p.Butt = butt;
            if (!Wire.Finite(aim) || !Wire.Finite(pos) || !float.IsFinite(yaw + lift + thr + steer)) return;
            bool first = c.LastSeq == 0; c.LastSeq = seq; p.Input.Cast = (flags & 1) != 0; p.Input.SlowReel = (flags & 4) != 0; p.Input.Strike = false; p.Input.Aim = aim; p.Input.RodLift = Mathf.Clamp01(lift); p.Throttle = Mathf.Clamp(thr, -0.4f, 1); p.Steer = Mathf.Clamp(steer, -1, 1);
            if (!first) { if (strikes != c.LastStrike) p.StrikeLatch = true; p.DragLatch += Mathf.Clamp((short)(drag - c.LastDrag), -10, 10); }
            c.LastStrike = strikes; c.LastDrag = drag;
            if ((flags & 2) != 0) World.MoveRequest(p, pos, yaw, Mathf.Min(0.25f, (float)(time - c.LastMove))); else { p.Yaw = yaw; p.Moving = false; } c.LastMove = time;
        }

        void All(Msg m, Action<BinaryWriter> b) { foreach (var c in clients) if (c.Greeted) c.Tcp.Send(m, b); }
        void InSector(SectorId s, Msg m, Action<BinaryWriter> b) { foreach (var c in clients) if (c.Greeted && c.Player.Sector == s) c.Tcp.Send(m, b); }
        void SendProfile(Client c) { c.Player.Dirty = false; c.Tcp.Send(Msg.Profile, w => w.Write(JsonUtility.ToJson(c.Player.Profile))); }
        void WriteBounties(BinaryWriter w) { int n = 0; foreach (var s in World.Sectors) n += s.Eco.Bounties.Count; w.Write((ushort)n); foreach (var s in World.Sectors) foreach (var b in s.Eco.Bounties) { w.Write(b.FishName ?? ""); w.Write((byte)b.Species); w.Write(b.Kg); w.Write(b.Reward); w.Write(b.LostBy ?? ""); w.Write((byte)s.Id); } }

        void SendParty(Client c)
        {
            var l = new List<ServerPlayer>(); foreach (var p in World.Players.Values) if (p.Party == c.Player.Party) l.Add(p); l.Sort((x, y) => x.IsBot != y.IsBot ? x.IsBot.CompareTo(y.IsBot) : x.Id.CompareTo(y.Id)); // people before AI anglers
            c.Tcp.Send(Msg.Party, w => { int n = Mathf.Min(l.Count, 8); w.Write((byte)n); for (int i = 0; i < n; i++) { var p = l[i]; w.Write(p.Id); w.Write(p.Name); w.Write((ushort)p.Profile.Level); w.Write((byte)p.Sector); w.Write(p.Session.State == AnglerState.Fighting); } });
        }

        void Emit(Client c, Msg type, Action<BinaryWriter> body)
        {
            if (c.Udp == null) { c.Tcp.SendFast(type, body); return; }
            ms.SetLength(0); ms.Position = 0; mw.Write((byte)type); body(mw); mw.Flush();
            try { udp.SendTo(ms.GetBuffer(), 0, (int)ms.Length, SocketFlags.None, c.Udp); } catch (SocketException) { }
        }

        readonly List<ServerPlayer> near = new(); readonly List<Fish> nearFish = new();
        void SendSnapshot(Client c)
        {
            var me = c.Player; var s = World.Sectors[(int)me.Sector]; double t = World.SimTime;
            Emit(c, Msg.World, w =>
            {
                w.Write(t); w.Write(World.Clock.Seconds); w.Write((byte)s.Id); w.Write((byte)s.Weather.Preset); var x = s.Weather.Now; w.Write(x.WindSpeed); w.Write(x.WindDirection); w.Write(x.Rain); w.Write(x.Cloud); w.Write(x.Mist); w.Write(x.Lightning); w.Write(x.AirTemp); w.Write(x.Pressure);
                w.Write(s.Water.SurfaceTemp); w.Write(s.Water.DeepTemp); w.Write(s.Water.ThermoclineDepth); w.Write(s.Water.Turbidity); w.Write(s.Water.Hatch); w.Write(World.Clock.Solunar); w.Write(s.Water.OxygenAt(0.5f)); w.Write((ushort)World.Players.Count);
            });
            var q = me.Session;
            Emit(c, Msg.Self, w => { w.Write(t); w.Write((byte)q.State); w.Write(q.Charge); w.Write(q.TensionN); w.Write(q.BreakN); w.Write(q.DragN); w.Write(q.LineOut); w.Write(q.LineDepth); w.Write(q.Wear); w.Write(q.DragSlip); w.Write(q.LureSpeed); w.Write(q.StateTime); w.Put(q.LurePos); w.Put(q.RodTip); w.Write(q.Hooked?.Id ?? 0); w.Write(q.LureWet); w.Write(q.OnBottom); w.Write(q.Current.magnitude); });
            near.Clear(); foreach (var p in World.Players.Values) if (p.Sector == me.Sector) near.Add(p); near.Sort((a, b) => (a.Pos - me.Pos).sqrMagnitude.CompareTo((b.Pos - me.Pos).sqrMagnitude));
            for (int start = 0; start < near.Count || start == 0; start += 13)
            {
                int a = start, n = Mathf.Min(13, near.Count - a);
                Emit(c, Msg.Players, w =>
                {
                    w.Write(t); w.Write((byte)n);
                    for (int i = a; i < a + n; i++) { var p = near[i]; var f = p.Session; w.PutBlock(w => { w.Write(p.Id); w.Put(p.Pos); w.PutAngle(p.Yaw); w.Write((byte)((p.Moving ? 1 : 0) | (int)f.State << 1)); w.Write((sbyte)p.BoatId); w.PutHalf(p.DeckPos.x); w.PutHalf(p.DeckPos.y); w.PutHalf(p.DeckPos.z); w.Write((byte)(f.Charge * 255)); w.Write((byte)(f.Tension * 255)); w.Put(f.LurePos); w.PutHalf(f.RodDir.x); w.PutHalf(f.RodDir.y); w.PutHalf(f.RodDir.z); w.PutHalf(f.TipLoad.x); w.PutHalf(f.TipLoad.y); w.PutHalf(f.TipLoad.z); w.Put(f.Gear); w.Write(p.Palette); w.Write(f.Hooked?.Id ?? 0); w.PutHalf(p.Held.x); w.PutHalf(p.Held.y); w.PutHalf(p.Held.z); }); }
                });
            }
            if (s.Boats.Count > 0) Emit(c, Msg.Boats, w => { int n = 0; foreach (var b in s.Boats) if (b.Crewed) n++; w.Write(t); w.Write((byte)n); foreach (var b in s.Boats) { if (!b.Crewed) continue; w.Write(b.Id); w.Put(b.Body.Pos); w.PutQ(b.Body.Rot); w.PutHalf(b.Body.Vel.magnitude); w.Write((byte)b.Anchor.State); w.Put(b.Anchor.Point); w.Write(b.Owner); w.Write(s.TiedTo(b)); } });
            Vector3 centre = me.Session.State >= AnglerState.LureInWater ? me.Session.LurePos : me.Pos; nearFish.Clear();
            foreach (var f in s.Eco.Fish) if ((f.Pos - centre).sqrMagnitude < 70 * 70 || (f.Pos - me.Pos).sqrMagnitude < 70 * 70 || f.Mode == FishMode.Hooked) nearFish.Add(f); nearFish.Sort((a, b) => (a.Pos - centre).sqrMagnitude.CompareTo((b.Pos - centre).sqrMagnitude));
            { int n = Mathf.Min(34, nearFish.Count); Emit(c, Msg.Fish, w => { w.Write(t); w.Write((byte)n); for (int i = 0; i < n; i++) { var f = nearFish[i]; w.Write(f.Id); w.Write((byte)f.Def.Id); w.PutHalf(f.Kg); w.Put(f.Pos); w.PutAngle(f.Yaw + f.HeadShake); w.PutAngle(f.Pitch); w.PutHalf(f.TailPhase % 6.2831853f); /* one turn only: a half float is too coarse for a phase that keeps growing */ w.Write((byte)f.Mode); w.Write((byte)(f.Stamina * 255)); w.Write((sbyte)(f.Genome.Hue * 127)); } }); }
        }

        public void Dispose() { stop = true; thread?.Join(2000); foreach (var c in clients.ToArray()) { if (c.Player != null) Save(c); c.Tcp.Dispose(); } clients.Clear(); listener.Close(); udp.Close(); rngKey.Dispose(); }
    }
}
