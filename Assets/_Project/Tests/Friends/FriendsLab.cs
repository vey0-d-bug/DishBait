using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Leviathan.Client;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Feel;
using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Net;
using Leviathan.Reef;
using Leviathan.Tackle;
using Leviathan.Water;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using BoatState = Leviathan.Contracts.BoatState;

namespace Leviathan.Tests.Friends
{
    /// <summary>A connection over the internet, on a clock that the test turns: everything takes Delay seconds and a bit, and of the fast messages some are lost or overtake each other.</summary>
    public sealed class SlowLink : Link
    {
        public static double Clock; readonly List<(double At, byte[] P)> box = new(); SlowLink other; bool closed; readonly ulong peer; readonly System.Random dice; double lastSafe; public double Delay, Jitter, Loss; public long Bytes, Fast, Safe; public bool Dead;
        SlowLink(ulong peer, int seed) { this.peer = peer; dice = new System.Random(seed); }
        public static (SlowLink Server, SlowLink Client) Pair(ulong client, double delay, double jitter, double loss) { var a = new SlowLink(client, (int)client) { Delay = delay, Jitter = jitter, Loss = loss }; var b = new SlowLink(1, (int)client + 50) { Delay = delay, Jitter = jitter, Loss = loss }; a.other = b; b.other = a; return (a, b); }
        public override bool Closed => closed; public override ulong Peer => peer;
        void Put(byte[] p, double at) { if (Dead) return; Bytes += p.Length; int i = other.box.Count; while (i > 0 && other.box[i - 1].At > at) i--; other.box.Insert(i, (at, p)); }
        public override void Send(Msg t, Action<BinaryWriter> b) { if (closed) return; lastSafe = Math.Max(lastSafe, Clock + Delay + Jitter * dice.NextDouble()); var p = Pack(t, b); Assert.LessOrEqual(p.Length, Wire.MaxFrame); Safe++; Put(p, lastSafe); }
        public override void SendFast(Msg t, Action<BinaryWriter> b) { if (closed) return; var p = Pack(t, b); Assert.LessOrEqual(p.Length, t is Msg.Players or Msg.Fish ? 4096 : Wire.MaxDatagram, t.ToString()); Fast++; if (dice.NextDouble() >= Loss) Put(p, Clock + Delay + Jitter * dice.NextDouble()); }
        public override void Poll(Action<Msg, BinaryReader> h) { while (!closed && box.Count > 0 && box[0].At <= Clock) { var p = box[0].P; box.RemoveAt(0); if (!Unpack(p, p.Length, h)) Close(); } }
        public override void Close() { closed = true; other.closed = true; }
    }

    /// <summary>One player's PC without its pictures: the real client, the real simulation and the real way they are joined. An AI angler's hands hold this player's rod, and a mate the net.</summary>
    public sealed class Pc : ISkySource, IDisposable
    {
        public readonly string Name; public readonly NetClient Net; public ReefSim Sim; public ReefFriends Friends; public ReefAngler Mind; public SlowLink Link; public double ClockSeconds => Net.World.ClockSeconds; public WeatherState Weather => Net.World.Weather; public uint Me => Net.Id;
        public readonly List<LandedFish> Caught = new(); public readonly List<(SpeciesId Kind, float Kg)> Booked = new(); public int Newcomers, Stocked, Hooks, Fresh; public bool Fishing = true, Keep = true, Stopped, On; public float CatchScreen = 1; LandedFish screen; float screenLeft, say, sayBots; bool hooked; public int Crowd = 1; public double Slowest;
        readonly BoatState[] boats = new BoatState[32]; readonly AnglerBody[] bodies = new AnglerBody[64]; readonly Dictionary<uint, ReefAngler> others = new(); readonly HashSet<uint> hulls = new(); readonly Bathymetry bed; float calm = 1;

        public Pc(string name, NetClient net, Bathymetry bed) { Name = name; Net = net; this.bed = bed; }
        public TackleSim Rod => Sim.Rods.Find(Me); public bool HasFish => Sim != null && Sim.Fish.TryGetCatch(Me, out var f) && f.Contact == HookContact.Hooked;
        public void Stock()
        {
            Stocked++; void Add(FishSpecies kind, int n, float x, float z, float radius, uint seed) { if (n * Crowd > 0) Sim.Populate(new[] { kind == FishSpecies.SummerFlounder ? new ReefStock { Kind = kind, Count = n * Crowd, TypicalKg = 1.5f, MinKg = .4f, MaxKg = 10 } : new ReefStock { Kind = kind, Count = n * Crowd, TypicalKg = .9f, MinKg = .25f, MaxKg = 4.5f } }, new float2(x, z), radius, Net.SeaSeed + seed); }
            Add(FishSpecies.SummerFlounder, 150, 4, 14, 40, 1); Add(FishSpecies.SummerFlounder, 60, 4, 14, 130, 2); Add(FishSpecies.BlackSeaBass, 90, 4, 14, 40, 3);
        }
        void Begin()
        {
            Sim = new ReefSim(bed, this, Net.SeaSeed, null, 0) { LocalAngler = Me }; Friends = new ReefFriends(Sim, Net); Friends.Share.Taken += _ => Newcomers++; Mind = new ReefAngler(Me * 31 + 5);
            Sim.Net.Mate(Me, true); Sim.Net.Landed += f => { Friends.Share.Landed(f); Booked.Add(((SpeciesId)f.Species, f.Kg)); Net.ReefCatch(f.AnglerId, (SpeciesId)f.Species, f.Kg); if (f.AnglerId != Me) { others[f.AnglerId].Rest(14); Friends.Share.Kept(f.Species); return; } Caught.Add(f); screen = f; screenLeft = CatchScreen; Mind.Rest(CatchScreen + 8); };
        }
        public void Stop() { foreach (uint id in others.Keys.ToList()) Leave(id); Rod?.ResetLine(); Friends.Leave(); On = false; Fishing = false; }
        void Leave(uint id) { if (!others.Remove(id)) return; Sim.Rods.Remove(id); if (Friends.IsKeeper) Net.ReefRun(id, false); }

        public void Frame(float dt)
        {
            if (Stopped) return; Net.Update(dt); Assert.IsNull(Net.Error, Name); if (!Net.Ready || Net.World.Sector != SectorId.JerseyReef || !Net.Players.ContainsKey(Me)) return; if (Sim == null) Begin(); if (Fishing) Friends.Join(); if (Friends.Poll(Stock)) { Fresh++; calm = 1; hooked = false; foreach (uint id in others.Keys.ToList()) Leave(id); } if (!Friends.In) return;
            if (!On) { On = true; calm = 1; Sim.Rods.Equip(Me, TackleSetup.JerseyDrift(6)); } double rt = Net.RenderTime; int nb = 0, n = 0;
            foreach (var (id, t) in Net.Boats) { float k = t.Blend(rt); var b = new BoatState { BoatId = id, Position = Vector3.LerpUnclamped(t.A.Pos, t.B.Pos, k), Rotation = Quaternion.Slerp(t.A.Rot, t.B.Rot, Mathf.Clamp01(k)), Velocity = (t.B.Pos - t.A.Pos) / (float)Math.Max(.01, t.Tb - t.Ta) }; boats[nb++] = b; if (hulls.Add(id)) Sim.SetHull(id, new HullShape { Length = WorldLayout.BoatLength, Beam = WorldLayout.BoatBeam, Gunwale = 1.37f, Keel = -.9f }); }
            var here = new HashSet<uint>(); foreach (var (id, t) in Net.Players)
            {
                int at = Array.FindIndex(boats, 0, nb, b => b.BoatId == t.B.Boat); if (at < 0) continue; bool bot = Friends.IsKeeper && Friends.IsBot(id) && t.B.Gear.Drifts; if (bot) { here.Add(id); if (!others.ContainsKey(id)) { others[id] = new ReefAngler(id * 7919 + 13); Sim.Rods.Equip(id, TackleSetup.JerseyDrift(6 + (int)id % 3 * 2), true); Sim.Net.Mate(id, true); Net.ReefRun(id, true); } }
                Vector3 feet = (Vector3)boats[at].Position + (Quaternion)boats[at].Rotation * t.B.DeckPos; float yaw = ((Quaternion)boats[at].Rotation).eulerAngles.y + (t.B.DeckPos.x > 0 ? 90 : -90); var facing = Quaternion.Euler(0, yaw, 0); float raise = id == Me ? Mind.Raise : bot ? others[id].Raise : 40;
                bodies[n++] = new AnglerBody { AnglerId = id, Player = bot || !Friends.IsKeeper || id == Me ? Friends.PlayerOf(id) : id, BoatId = (uint)t.B.Boat, Feet = feet, Facing = facing, Head = feet + Vector3.up * 1.65f, HeadRotation = facing, RodButt = feet + facing * new Vector3(.1f, 1.1f, .3f), RodRotation = facing * Quaternion.Euler(-raise, 0, 0), HasPose = bot || id == Me };
            }
            foreach (uint id in others.Keys.ToList()) if (!here.Contains(id)) Leave(id); calm -= dt; if (calm > 0) Rod.ForgetWorld(); Sim.SetBoats(boats.AsSpan(0, nb)); Sim.SetBodies(bodies.AsSpan(0, n)); void Hands(uint id, ReefAngler m) { var r = Sim.Rods.Find(id); m.Step(r, Sim.Fish.TryGetCatch(id, out var f) ? f.Mouth.y : -9, dt); Sim.SetHands(new RodHands { AnglerId = id, FullCrankRpm = r.HasFish ? ReefAngler.Pace : 200, DragSetting = ReefAngler.Drag, Reel = m.Reel }); }
            Hands(Me, Mind); foreach (var (id, m) in others) Hands(id, m); Sim.Advance(dt); Slowest = Math.Max(Slowest, Sim.LastMs); Friends.Share.Step(); if (HasFish && !hooked) Hooks++; hooked = HasFish;
            if (screen != null && (screenLeft -= dt) <= 0) { if (Keep) Friends.Share.Kept(screen.Species); else { float3 at = Rod.RodTip; at.y = -.4f; Friends.Share.Release(screen, at); } Net.Resolve(Keep); screen = null; }
            say -= dt; if (say <= 0 && screen == null) { say = 1f / 30; Report(Me); } sayBots -= dt; if (sayBots <= 0) { sayBots = .1f; foreach (uint id in others.Keys) Report(id); }
        }
        void Report(uint id) { var r = Sim.Rods.Find(id); Sim.Rods.TryGetLure(id, out var l); Net.ReefRod(id, new RodReport { State = r.State != RigState.Out ? AnglerState.Idle : r.Fight.Fish.Contact == HookContact.Hooked ? AnglerState.Fighting : r.Bait.y < 0 ? AnglerState.LureInWater : AnglerState.Flight, Lure = r.Bait, LureVel = l.Velocity, Tip = r.RodTip, Butt = r.RodTip, RodDir = Vector3.forward, LineOut = (float)r.LineOut, TensionN = (float)r.TensionN, Wet = r.Bait.y < 0, OnBottom = r.OnBottom }); }
        public SeenFish[] Run() { var a = new SeenFish[Sim.Fish.Count]; int n = Sim.Fish.CopyRun(a); return a[..n]; }
        public FishAgentState[] All() { var a = new FishAgentState[Sim.Fish.Count]; int n = Sim.Fish.CopyAgents(a); return a[..n]; }
        public void Dispose() { Net.Dispose(); Sim?.Dispose(); }
    }

    /// <summary>A server and the PCs of a few friends, stepped by the test instead of by the clock on the wall.</summary>
    public sealed class Bay : IDisposable
    {
        public const float Dt = 1f / 60; public readonly NetServer Server; public WorldServer World => Server.World; public readonly List<Pc> Pcs = new(); public double Now; readonly Bathymetry bed; ulong next = 100;
        static Bathymetry jersey; public static Bathymetry Jersey { get { if (jersey != null) return jersey; string p = Environment.GetEnvironmentVariable("HEIGHTS") ?? "Assets/StreamingAssets/World/jersey.lvh"; if (!File.Exists(p)) Assert.Ignore("the world isn't built on this PC"); return jersey = Bathymetry.Load(p); } }
        static readonly Bathymetry Bowl = Bathymetry.FromFunction(65, 512, (x, z) => Mathf.Max(-20, (Mathf.Sqrt(x * x + z * z) - 205) * .25f));
        public Bay(int bots = 0) { bed = Jersey; SlowLink.Clock = 0; AnglerBot.AllOnTheReef = true; Server = new NetServer(new WorldServer(id => id == SectorId.JerseyReef ? bed : Bowl, 77, 9f, .05f), 0); if (bots > 0) AnglerBot.Populate(World, bots); World.SetWeather(SectorId.JerseyReef, WeatherPreset.ClearDay); }
        public Pc Join(string name, double delay = .03, double jitter = .005, double loss = 0, int crowd = 1) { var (s, c) = SlowLink.Pair(++next, delay, jitter, loss); Server.Attach(s); var pc = new Pc(name, new NetClient(c, new Arrival { Name = name, Sector = SectorId.JerseyReef }), bed) { Link = c, Crowd = crowd }; Pcs.Add(pc); return pc; }
        /// <summary>By real sockets of this PC, the way -client joins.</summary>
        public Pc Dial(string name) { var pc = new Pc(name, new NetClient("127.0.0.1", Server.Port, name, Guid.NewGuid().ToString("N"), SectorId.JerseyReef), bed); Pcs.Add(pc); return pc; }
        public void Step() { Now += Dt; SlowLink.Clock = Now; Server.Step(Dt); foreach (var p in Pcs) p.Frame(Dt); }
        public bool Until(Func<bool> done, double seconds, Action each = null) { double end = Now + seconds; while (!done()) { if (Now > end) return false; Step(); each?.Invoke(); } return true; }
        public void For(double seconds, Action each = null) => Until(() => false, seconds, each);
        public void Settle() { Assert.IsTrue(Until(() => Pcs.All(p => p.Stopped || p.On), 10), "not everybody got a place on the reef"); For(1); }
        readonly Dictionary<Pc, double> fed = new(); uint seed = 1;
        /// <summary>So that a test needn't wait for the luck of a drift: now and then a flounder of 1 kg settles two metres from this player's bait on the bottom. Whether it bites is up to the fish.</summary>
        public void Tempt(Pc p, bool sure = true) { if (sure) SetHook(p); if (fed.TryGetValue(p, out double at) && Now - at < 8 || p.HasFish || !p.Rod.OnBottom || p.Rod.State != RigState.Out) return; fed[p] = Now; var k = Pcs.FirstOrDefault(x => !x.Stopped && x.Friends is { IsKeeper: true }); if (k == null) return; float w = seed * 2.4f; k.Sim.Fish.Add(FishSpecies.SummerFlounder, 1, (float3)p.Rod.Bait + new float3(2 * math.cos(w), 0, 2 * math.sin(w)), seed++ * 977); Tempted++; }
        /// <summary>For the message of a test that failed.</summary>
        public string How(Pc p) => $"after {Now:0} s, {Tempted} flounder put there, {p.Hooks} hooked, {p.Friends.Share.BitesIn} bites in, {p.Friends.Share.BitesLate} late, rod {p.Rod.State}, on the bottom {p.Rod.OnBottom}, bait {p.Rod.Bait}, tip {p.Rod.RodTip}, line out {p.Rod.LineOut:0.0}, keeper sent {string.Join(",", Pcs.Where(x => x.Friends?.Share != null).Select(x => x.Friends.Share.BitesOut))}, bad {string.Join(",", Pcs.Where(x => x.Friends?.Share != null).Select(x => x.Friends.Share.Bad))}";
        readonly Dictionary<Pc, double> bitten = new();
        /// <summary>The AI angler hooks only one bite in eight or so, alone just as with friends. For tests about what comes after, a bite that lasted 1.5 s on this PC is hooked for certain.</summary>
        void SetHook(Pc p)
        {
            if (p.Sim == null || !p.Sim.Fish.TryGetCatch(p.Me, out var v) || v.Contact != HookContact.Mouthed || !p.Sim.Fish.Runs(v.FishId)) { bitten.Remove(p); return; } if (!bitten.TryGetValue(p, out double since)) { bitten[p] = Now; return; } if (Now - since < 1.5) return; bitten.Remove(p);
            const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic; var all = (System.Collections.IDictionary)typeof(FishModule).GetField("byId", any).GetValue(p.Sim.Fish); object agent = all[v.FishId]; var core = agent.GetType().GetField("F", any); var f = (FishCore)core.GetValue(agent);
            f.Contact = HookContact.Hooked; f.InMouth = 1; f.Depth = 6; f.HookedAt = p.Sim.Time; f.Held = 0; f.Fear = 1; f.FleeWhy = TraceReason.Hooked; core.SetValue(agent, f);
        }
        public int Tempted;
        public Pc Keeper => Pcs.Single(p => !p.Stopped && p.Friends is { IsKeeper: true });
        public void Dispose() { foreach (var p in Pcs) p.Dispose(); Server.Dispose(); AnglerBot.AllOnTheReef = false; }
    }
}
