using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Water;
using Unity.Mathematics;

namespace Leviathan.Reef
{
    /// <summary>
    /// One reef on several PCs. Every PC runs its own angler's rod, line, net and the fish on that hook, so a fight never waits for the network. One PC, the keeper, runs everything else that lives:
    /// the free fish and the AI anglers. The others are guests. They tell the keeper about their bait, and it shows them the fish around them.
    /// When a fish takes a guest's bait, it goes to that guest's PC whole, with its character and its memory, and comes back the same way when it gets off or is let go.
    /// This class only writes and reads the messages. It doesn't know how they travel: Send gives them to the network, and Hear takes what arrived.
    /// </summary>
    public sealed class ReefShare
    {
        /// <summary>Addresses besides a player's number: everybody else on the reef, and whoever is the keeper when the message gets there.</summary>
        public const uint Everyone = 0, Keeper = 0xFFFFFFFE;
        /// <summary>Longest message for the fast lane, which has to fit into one datagram, and for the safe one.</summary>
        public const int FastBytes = 1100, SafeBytes = 32000;
        public delegate void Post(uint to, byte[] data, bool mustArrive);

        enum Say : byte { Bait = 1, Sounds, Scent, Bite, Back, Gone, Kept, Released, Fish, Water, Why, Net, Estate, Moment }

        const double BaitEvery = 1.0 / 30, FightEvery = 1.0 / 30, ShowEvery = 1.0 / 20, WaterEvery = 2, ShowAgain = 0.5, Quiet = 2.0;
        const float Around = 32, AroundTop = 75, TopLayer = -5, Moved = .03f, Unit = .005f, TooFar = 1f; const int Datagrams = 3, PerDatagram = 26;

        readonly ReefSim sim; readonly Post post; readonly MemoryStream page = new(); readonly BinaryWriter w; uint me; long traceAt; double baitAt, fightAt, showAt, waterAt;
        sealed class Guest { public readonly Dictionary<uint, (SeenFish Was, double At)> Told = new(); public float3 Head; public bool Placed; }
        readonly Dictionary<uint, Guest> guests = new(); readonly List<uint> old = new(); readonly Dictionary<uint, double> gone = new(); readonly List<(byte[] Fish, double Shift)> estate = new();
        readonly Dictionary<uint, (LandingNetState Net, double At)> nets = new(); bool netWasOut; readonly List<AcousticImpulseEvent> heard = new(); readonly List<OdorPuffEmit> scent = new(); SeenFish[] run = new SeenFish[512]; readonly List<(float Rank, int At)> pick = new(); readonly float[] joints = new float[SpineShape.N]; readonly byte[] packet = new byte[FishModule.PacketBytes]; readonly AnglerPresence[] heads = new AnglerPresence[64]; readonly LandingNetState[] myNets = new LandingNetState[32]; readonly FishDiagnosticTrace[] traces = new FishDiagnosticTrace[256];

        /// <summary>This PC runs the free fish and the AI anglers.</summary>
        public bool IsKeeper { get; private set; }
        public uint KeeperId { get; private set; } public uint Reign { get; private set; }
        /// <summary>The others who fish this reef with their own PC.</summary>
        public IReadOnlyCollection<uint> Others => guests.Keys;
        /// <summary>A fish of this kind was kept somewhere, so another may come. Only the keeper hears this.</summary>
        public event Action<ushort> Taken;
        /// <summary>A friend's fish, or that of an AI angler on the keeper's PC, came aboard (true) or was let go (false): where, on deck or on the water, and its kilograms. For what the others hear of it. The player's own don't come by here.</summary>
        public event Action<bool, float3, float> Moment;
        /// <summary>Messages that made no sense and were dropped. For the log.</summary>
        public int Bad { get; private set; } /** Bites handed to a friend, and bites that came from the keeper. */ public int BitesOut { get; private set; } public int BitesIn { get; private set; } /** Bites that came too late to matter. */ public int BitesLate { get; private set; }

        public ReefShare(ReefSim sim, Post post) { this.sim = sim; this.post = post; w = new BinaryWriter(page); }

        // ---- who does what -----------------------------------------------------------------------------------------------

        /// <summary>
        /// Who fishes here and which of them is the keeper, as the server says. It starts a new world unless this one simply goes on. stock is called when this PC has to fill the reef with fish:
        /// at the very start, and when it takes over from a keeper that was gone at once. Then the fish it could see stay where they are, and stock fills up the rest.
        /// </summary>
        public void Rule(uint keeper, uint reign, uint myId, IReadOnlyList<uint> people, Action stock)
        {
            bool mine = keeper == myId, first = me != myId || KeeperId == 0, took = mine && !IsKeeper && !first, lost = !mine && IsKeeper && !first; me = myId; KeeperId = keeper; Reign = reign; IsKeeper = mine;
            old.Clear(); foreach (uint id in guests.Keys) if (!Has(people, id)) old.Add(id); foreach (uint id in old) guests.Remove(id); foreach (uint id in people) if (id != myId && !guests.ContainsKey(id)) guests[id] = new Guest(); foreach (var g in guests.Values) g.Told.Clear();
            sim.SoundsOut.Open = guests.Count > 0; sim.OdorsOut.Open = guests.Count > 0 && !mine; waterAt = baitAt = fightAt = showAt = 0;
            if (first || lost) { sim.NewWorld(mine ? 0 : myId); nets.Clear(); gone.Clear(); traceAt = -1; if (mine) { sim.Fish.StartIds(Ids(reign)); estate.Clear(); stock(); } }
            else if (took)
            {
                sim.Become(0); sim.Fish.StartIds(Ids(reign)); if (estate.Count > 0) { ForgetFree(); foreach (var (fish, shift) in estate) sim.Fish.AdoptFree(fish, shift); estate.Clear(); } else Restock(stock);
            }
            if (!mine) estate.Clear(); foreach (uint id in old) { if (IsKeeper) sim.Fish.TakeBack(id, sim.Time); sim.Lines.Remove(id); nets.Remove(id); }
        }
        static bool Has(IReadOnlyList<uint> l, uint id) { for (int i = 0; i < l.Count; i++) if (l[i] == id) return true; return false; }
        /// <summary>A range of fish numbers for each keeper in turn.</summary>
        static uint Ids(uint reign) => 1 + reign % 4000 * 1000000;
        /// <summary>The fish this PC was shown are the keeper's own now, complete, so the shown ones go first.</summary>
        void ForgetFree() { int at = 0; var ids = new List<uint>(); while (sim.Fish.NextFree(ref at, out uint id)) ids.Add(id); foreach (uint id in ids) sim.Fish.Remove(id); }
        /// <summary>Fills the reef around the fish that are already here. For each of those, the nearest new one of its kind stays away.</summary>
        void Restock(Action stock)
        {
            int n = Run(); var here = new List<SeenFish>(); var known = new HashSet<uint>(); for (int i = 0; i < n; i++) { known.Add(run[i].Id); if (!run[i].HasBones) here.Add(run[i]); } stock(); n = Run(); var spare = new List<SeenFish>(); for (int i = 0; i < n; i++) if (!known.Contains(run[i].Id)) spare.Add(run[i]);
            foreach (var f in here) { int best = -1; float d = float.MaxValue; for (int i = 0; i < spare.Count; i++) if (spare[i].Species == f.Species) { float e = math.distancesq(spare[i].Pos, f.Pos); if (e < d) { d = e; best = i; } } if (best < 0) continue; sim.Fish.Remove(spare[best].Id); spare.RemoveAt(best); }
        }
        int Run() { if (run.Length < sim.Fish.Count) run = new SeenFish[sim.Fish.Count + 64]; return sim.Fish.CopyRun(run); }

        /// <summary>
        /// This PC stops fishing here. If it was the keeper, all free fish go to heir, who will be the next one. Call it before the server is told, so that the fish are there first.
        /// </summary>
        public void Leave(uint heir)
        {
            if (IsKeeper && heir != 0) { sim.Fish.TakeBack(0, sim.Time); int at = 0; var fish = new byte[(SafeBytes - 64) / FishModule.FreeBytes * FishModule.FreeBytes]; while (true) { int n = sim.Fish.PackFree(ref at, fish); if (n == 0) break; Begin(Say.Estate); w.Write(sim.Time); w.Write(fish, 0, n * FishModule.FreeBytes); Send(heir, true); } }
            guests.Clear(); nets.Clear(); estate.Clear(); sim.SoundsOut.Open = sim.OdorsOut.Open = false; sim.SoundsOut.Take(heard); sim.OdorsOut.Take(scent);
        }
        /// <summary>Whom the fish go to: the next in the server's list.</summary>
        public static uint Heir(IReadOnlyList<uint> people, uint me) { for (int i = 0; i < people.Count; i++) if (people[i] != me) return people[i]; return 0; }

        // ---- telling -----------------------------------------------------------------------------------------------------

        void Begin(Say s) { page.SetLength(0); w.Write((byte)s); }
        void Send(uint to, bool mustArrive) { w.Flush(); post(to, page.ToArray(), mustArrive); }
        void Raw<T>(in T v) where T : unmanaged { var c = v; w.Write(MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref c, 1))); }

        /// <summary>Once a frame, after the simulation has moved.</summary>
        public void Step()
        {
            double now = sim.Time; if (KeeperId == 0) return; if (gone.Count > 0) { old.Clear(); foreach (var (id, t) in gone) if (now > t) old.Add(id); foreach (uint id in old) gone.Remove(id); }
            if (IsKeeper) Hand(now); else GiveBack(now); if (guests.Count == 0) return; Noise(now);
            if (now >= fightAt) { fightAt = now + FightEvery; Net(now); if (!IsKeeper) Fight(now); } if (!IsKeeper) { if (now >= baitAt) { baitAt = now + BaitEvery; Bait(now); } return; }
            Explain(now); if (now >= waterAt) { waterAt = now + WaterEvery; Begin(Say.Water); Raw(sim.Sea.State); Send(Everyone, false); } if (now >= showAt) { showAt = now + ShowEvery; Show(now); }
        }

        /// <summary>A fish that has just taken a friend's bait goes to that friend.</summary>
        void Hand(double now)
        {
            while (sim.Fish.TryTakeMouthing(out uint fish, out uint angler))
            {
                if (!guests.ContainsKey(angler) || !sim.Lines.TryGetLure(angler, out var bait)) continue; if (sim.Fish.HandOver(fish, angler, now, packet) == 0) continue; BitesOut++; Begin(Say.Bite); w.Write(now); Raw(bait.Position); w.Write(packet); Send(angler, true);
            }
        }
        /// <summary>A guest's PC keeps no free fish.</summary>
        void GiveBack(double now) { while (sim.Fish.TryTakeMouthing(out _, out _)) { } int at = 0; while (sim.Fish.NextFree(ref at, out uint id)) { if (sim.Fish.HandOver(id, 0, now, packet) == 0) continue; Begin(Say.Back); w.Write(now); w.Write(packet); Send(Keeper, true); } }

        void Bait(double now)
        {
            if (!sim.Rods.TryGetLure(me, out var lure) || !sim.Rods.TryGetRig(lure.RigId, out var rig)) return; Begin(Say.Bait); w.Write(now); Raw(lure); Raw(rig); Send(Keeper, false);
        }
        void Noise(double now)
        {
            sim.SoundsOut.Take(heard); for (int i = 0; i < heard.Count; i += 24) { Begin(Say.Sounds); w.Write(now); for (int k = i; k < Math.Min(heard.Count, i + 24); k++) Raw(heard[k]); Send(Everyone, false); }
            sim.OdorsOut.Take(scent); if (scent.Count > 0 && !IsKeeper) { Begin(Say.Scent); w.Write(now); foreach (var o in scent) Raw(o); Send(Keeper, true); }
        }
        /// <summary>What the free fish thought of a friend's bait, for the look back at the cast.</summary>
        void Explain(double now)
        {
            if (traceAt < 0) { traceAt = 0; while (sim.Traces.Read(ref traceAt, traces, out _) > 0) { } } int n; while ((n = sim.Traces.Read(ref traceAt, traces, out _)) > 0) foreach (uint id in guests.Keys)
            {
                int k = 0; for (int i = 0; i < n; i++) { if (traces[i].AnglerId != id) continue; if (k++ == 0) { Begin(Say.Why); w.Write(now); } Raw(traces[i]); } if (k > 0) Send(id, true);
            }
        }
        void Net(double now) { int n = sim.Net.CopyNets(myNets); for (int i = 0; i < n; i++) if (myNets[i].AnglerId == me) { if (myNets[i].InHand == 0 && !netWasOut) return; netWasOut = myNets[i].InHand != 0; Begin(Say.Net); Raw(myNets[i]); Send(Everyone, false); return; } if (!netWasOut) return; netWasOut = false; Begin(Say.Net); Raw(new LandingNetState { AnglerId = me }); Send(Everyone, false); }

        /// <summary>The fish on this guest's hook, for all the others.</summary>
        void Fight(double now) { int n = Run(); for (int i = 0; i < n; i++) if (run[i].HasBones) { Begin(Say.Fish); w.Write(now); Raw(run[i].Pos); Put(run[i], run[i].Pos); Send(Everyone, false); } }

        /// <summary>Each guest is told about the fish around them, and only when a fish isn't where they would guess it. A flounder that lies still costs next to nothing.</summary>
        void Show(double now)
        {
            int n = Run(), seen = sim.CopyAnglers(heads); foreach (var (id, g) in guests)
            {
                for (int i = 0; i < seen; i++) if (heads[i].AnglerId == id) { g.Head = heads[i].HeadPosition; g.Placed = true; } if (!g.Placed) continue; bool wet = sim.Lines.TryGetLure(id, out var bait) && bait.InWater != 0; pick.Clear();
                for (int i = 0; i < n; i++)
                {
                    ref var f = ref run[i]; float d = math.distancesq(f.Pos.xz, g.Head.xz); if (wet) d = math.min(d, math.distancesq(f.Pos.xz, bait.Position.xz)); float reach = f.HasBones || f.Pos.y > TopLayer ? AroundTop : Around; if (d > reach * reach) { g.Told.Remove(f.Id); continue; }
                    float rank = math.sqrt(d); if (g.Told.TryGetValue(f.Id, out var t)) { float late = (float)(now - t.At), off = math.distance(f.Pos, t.Was.Pos + t.Was.Vel * late); bool news = f.HasBones || t.Was.HasBones || off > Moved || late > ShowAgain || f.Activity != t.Was.Activity || f.HasGaze != t.Was.HasGaze || math.dot(f.Forward, t.Was.Forward) < .995f || math.abs(f.Swing - t.Was.Swing) > .15f || math.abs(f.Bend - t.Was.Bend) > .1f || math.abs(f.Jaw - t.Was.Jaw) > .15f || math.abs(f.Bury - t.Was.Bury) > .1f || math.abs(f.TailHz - t.Was.TailHz) > .4f; if (!news) continue; rank -= 60 * late + 10 * off; } else rank -= 20; pick.Add((f.HasBones ? rank - 100 : rank, i));
                }
                pick.Sort((a, b) => a.Rank.CompareTo(b.Rank)); int next = 0;
                for (int d = 0; d < Datagrams && next < pick.Count; d++)
                {
                    float3 centre = run[pick[next].At].Pos; Begin(Say.Fish); w.Write(now); Raw(centre); int k = 0; for (; next < pick.Count && k < PerDatagram && page.Position < FastBytes - 80; next++) { ref var f = ref run[pick[next].At]; if (math.cmax(math.abs(f.Pos - centre)) > 32000 * Unit) continue; Put(f, centre); g.Told[f.Id] = (f, now); k++; } Send(id, false);
                }
            }
        }

        static sbyte Small(float v) => (sbyte)math.round(math.clamp(v, -1, 1) * 127); static byte Share(float v) => (byte)math.round(math.saturate(v) * 255);
        void Half(float v) => w.Write((ushort)math.f32tof16(v)); void Near(float3 p, float3 centre) { p = math.clamp((p - centre) / Unit, -32767, 32767); w.Write((short)math.round(p.x)); w.Write((short)math.round(p.y)); w.Write((short)math.round(p.z)); }
        void Put(in SeenFish f, float3 centre)
        {
            w.Write(f.Id); w.Write((byte)f.Species); w.Write((byte)f.Activity); w.Write((byte)((f.HasBones ? 1 : 0) | (f.HasGaze ? 2 : 0) | (int)f.Contact << 2)); Half(f.Kg); Near(f.Pos, centre); Half(f.Vel.x); Half(f.Vel.y); Half(f.Vel.z); w.Write(Small(f.Forward.x)); w.Write(Small(f.Forward.y)); w.Write(Small(f.Forward.z)); w.Write(Small(f.Up.x)); w.Write(Small(f.Up.y)); w.Write(Small(f.Up.z));
            Half(f.TailHz); Half(f.TailPhase); Half(f.Swing); Half(f.Bend); w.Write(Share(f.Bury)); w.Write(Share(f.Jaw)); w.Write(Share(f.White)); if (f.HasGaze) Near(f.Gaze, centre); if (!f.HasBones) return; w.Write(f.AnglerId); w.Write(f.LastRuns); int n = sim.Fish.CopyJoints(f.Id, joints); for (int i = 0; i < SpineShape.N; i++) Half(n > i ? joints[i] : 0);
        }

        // ---- the end of a fight -------------------------------------------------------------------------------------------

        /// <summary>A fish came aboard on this PC, on the player's own line or on an AI angler's.</summary>
        public void Landed(LandedFish f) { if (guests.Count == 0) return; Bury(f.FishId); Begin(Say.Gone); w.Write(f.FishId); Send(Everyone, true); if (sim.TryGetBody(f.AnglerId, out var b)) Tell(true, b.Feet, f.Kg); }
        void Tell(bool landed, float3 at, float kg) { Begin(Say.Moment); w.Write(landed); Raw(at); w.Write(kg); Send(Everyone, true); }
        void Bury(uint id) => gone[id] = sim.Time + Quiet;
        /// <summary>The player keeps the fish. Another may come in its place.</summary>
        public void Kept(ushort species) { if (IsKeeper || guests.Count == 0) { Taken?.Invoke(species); return; } Begin(Say.Kept); w.Write(species); Send(Keeper, true); }
        /// <summary>The player lets the fish go. It goes back to where the free fish are run, with everything it has learned.</summary>
        public void Release(LandedFish f, float3 at)
        {
            gone.Remove(f.FishId); if (guests.Count > 0) Tell(false, new float3(at.x, 0, at.z), f.Kg); if (IsKeeper || guests.Count == 0) { if (sim.Fish.Adopt(f.Packed, 0, default)) sim.Fish.Release(f.FishId, at, sim.Time); return; } Begin(Say.Released); w.Write(sim.Time); Raw(at); w.Write(f.FishId); w.Write(f.Packed); Send(Keeper, true);
        }

        /// <summary>A friend's net, in world space, and the fish in it if there is one.</summary>
        public bool TryGetNet(uint angler, out NetView v, out bool hasFish, out HookedView fish)
        {
            v = default; fish = default; hasFish = false; if (!nets.TryGetValue(angler, out var n) || n.Net.InHand == 0 || sim.Time - n.At > .5) return false; AnglerSeat seat = default; bool found = false; Span<AnglerSeat> seats = stackalloc AnglerSeat[64]; int count = sim.Roster.CopySeats(seats); for (int i = 0; i < count && !found; i++) if (seats[i].AnglerId == angler) { seat = seats[i]; found = true; }
            BoatState boat = default; if (!found || seat.BoatId != uint.MaxValue && !sim.TryGetBoat(seat.BoatId, out boat)) return false; SpaceFormulas.Body(seat, boat, out var feet, out var turn); float ahead = (float)math.clamp(sim.Time - n.At, 0, .1);
            v = new NetView { AnglerId = angler, Hoop = SpaceFormulas.Out(feet, turn, n.Net.HoopPosition + n.Net.HoopVelocity * ahead), Velocity = boat.Velocity + SpaceFormulas.Turn(turn, n.Net.HoopVelocity), Grip = SpaceFormulas.Out(feet, turn, n.Net.GripPosition), Rotation = SpaceFormulas.Turn(turn, n.Net.HoopRotation), Out = true, FishInside = n.Net.FishInside != uint.MaxValue, LoadN = n.Net.LoadN }; hasFish = v.FishInside && sim.Fish.TryGetShown(angler, true, out fish); return true;
        }

        // ---- hearing -----------------------------------------------------------------------------------------------------

        /// <summary>A message from another player's PC. One that makes no sense is dropped and counted.</summary>
        public void Hear(uint from, byte[] data)
        {
            if (data == null || data.Length < 1 || KeeperId == 0 || from == me) return; try { using var r = new BinaryReader(new MemoryStream(data, false)); if (!Read(from, r, data)) Bad++; } catch (Exception x) when (x is IOException or ArgumentException or IndexOutOfRangeException or OverflowException) { Bad++; }
        }
        static T Take<T>(BinaryReader r) where T : unmanaged { T v = default; var b = MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref v, 1)); if (r.Read(b) != b.Length) throw new EndOfStreamException(); return v; }
        static long Left(BinaryReader r) => r.BaseStream.Length - r.BaseStream.Position; static float Half(BinaryReader r) => math.f16tof32(r.ReadUInt16()); static float3 Near(BinaryReader r, float3 centre) => centre + new float3(r.ReadInt16(), r.ReadInt16(), r.ReadInt16()) * Unit; static float3 Way(BinaryReader r) => new float3(r.ReadSByte(), r.ReadSByte(), r.ReadSByte()) / 127f;
        static bool Sane(double t) => t >= 0 && t < 1e9; /** A place on this map, and a number at all. */ bool Here(float3 p) { float half = sim.Sea.Bed.Size * .5f - 2; return math.abs(p.x) < half && math.abs(p.z) < half && p.y > -200 && p.y < 60; }

        bool Read(uint from, BinaryReader r, byte[] data)
        {
            double now = sim.Time; bool keeper = from == KeeperId; if (!keeper && !guests.ContainsKey(from)) return true; // somebody who has just left, or isn't on the list yet
            if (keeper && !IsKeeper) sim.Fish.KeeperSpoke(now); switch ((Say)r.ReadByte())
            {
                case Say.Bait: { double t = r.ReadDouble(); var l = Take<LureTelemetryState>(r); var rig = Take<RigDescriptor>(r); if (!Sane(t) || !Here(l.Position)) return false; if (IsKeeper) sim.Lines.Tell(from, l, rig, t); return true; }
                case Say.Sounds: { double t = r.ReadDouble(); while (Left(r) >= AcousticImpulseEvent.SizeInBytes) { var e = Take<AcousticImpulseEvent>(r); if (!Here(e.Origin) || !math.isfinite(e.SplDb + e.DurationSeconds + math.csum(e.FreqHzBand))) return false; e.Time = now - math.clamp(t - e.Time, 0, .3); sim.Hear(e); } return true; }
                case Say.Scent: { if (!IsKeeper) return true; double t = r.ReadDouble(); while (Left(r) >= OdorPuffEmit.SizeInBytes) { var o = Take<OdorPuffEmit>(r); if (!Here(o.Origin) || !math.isfinite(o.Concentration + o.DecayRate)) return false; if (sim.Sea.Bed.HeightAt(o.Origin.x, o.Origin.z) > -.1f) continue; o.Time = now - math.clamp(t - o.Time, 0, 1.5); sim.Smell(o); } return true; }
                case Say.Bite: { if (IsKeeper || !keeper) return true; double t = r.ReadDouble(); var bait = Take<float3>(r); Bitten(now, t, bait, r.ReadBytes(FishModule.PacketBytes)); return true; }
                case Say.Back: { if (!IsKeeper) return true; double t = r.ReadDouble(); var p = r.ReadBytes(FishModule.PacketBytes); return Sane(t) && p.Length == FishModule.PacketBytes && !(sim.Fish.Runs(FishModule.Peek(p).Id)) && sim.Fish.Adopt(p, now - t, default); }
                case Say.Gone: { uint id = r.ReadUInt32(); if (!sim.Fish.Runs(id)) sim.Fish.Remove(id); Bury(id); return true; }
                case Say.Kept: { ushort s = r.ReadUInt16(); if (IsKeeper && FishSpecies.Get(s) != null) Taken?.Invoke(s); return true; }
                case Say.Released: { if (!IsKeeper) return true; double t = r.ReadDouble(); var at = Take<float3>(r); uint id = r.ReadUInt32(); var p = r.ReadBytes(FishModule.PacketBytes); if (!Sane(t) || !Here(at) || p.Length != FishModule.PacketBytes || FishModule.Peek(p).Id != id || sim.Fish.Runs(id) || !sim.Fish.Adopt(p, now - t, default)) return false; gone.Remove(id); return sim.Fish.Release(id, at, now); }
                case Say.Fish: return Shown(from, keeper, now, r);
                case Say.Water: { var s = Take<WaterState>(r); if (!keeper || IsKeeper) return true; if (!math.isfinite(s.SurfaceTempC + s.DeepTempC + s.ThermoclineDepth + s.Ntu + s.WindCurrent + math.csum(s.SeaWind) + math.csum(s.DriftWind))) return false; sim.Sea.Restore(s); return true; }
                case Say.Why: { if (!keeper) return true; double t = r.ReadDouble(); while (Left(r) >= FishDiagnosticTrace.SizeInBytes) { var e = Take<FishDiagnosticTrace>(r); e.Time = now - math.clamp(t - e.Time, 0, .2); sim.Learn(e); } return true; }
                case Say.Net: { var n = Take<LandingNetState>(r); if (n.AnglerId != from || !math.isfinite(math.csum(n.HoopPosition + n.HoopVelocity + n.GripPosition) + math.csum(n.HoopRotation.value))) return false; nets[from] = (n, now); return true; }
                case Say.Moment: { bool landed = r.ReadBoolean(); var at = Take<float3>(r); float kg = r.ReadSingle(); if (!Here(at) || !(kg > 0 && kg < 5000)) return false; Moment?.Invoke(landed, at, kg); return true; }
                case Say.Estate: { if (!keeper) return true; double t = r.ReadDouble(); if (!Sane(t)) return false; estate.Add((r.ReadBytes((int)Left(r)), now - t)); return true; }
                default: return false;
            }
        }

        bool Shown(uint from, bool keeper, double now, BinaryReader r)
        {
            double said = r.ReadDouble(); var centre = Take<float3>(r); if (!Sane(said) || !math.isfinite(math.csum(centre))) return false;
            while (Left(r) > 0)
            {
                var f = new SeenFish { Id = r.ReadUInt32(), Species = r.ReadByte(), Activity = (FishActivity)r.ReadByte() }; byte flags = r.ReadByte(); f.HasBones = (flags & 1) != 0; f.HasGaze = (flags & 2) != 0; f.Contact = (HookContact)(flags >> 2); f.Kg = Half(r); f.Pos = Near(r, centre); f.Vel = new float3(Half(r), Half(r), Half(r)); f.Forward = Way(r); f.Up = Way(r); f.TailHz = Half(r); f.TailPhase = Half(r); f.Swing = Half(r); f.Bend = Half(r); f.Bury = r.ReadByte() / 255f; f.Jaw = r.ReadByte() / 255f; f.White = r.ReadByte() / 255f;
                if (f.HasGaze) f.Gaze = Near(r, centre); if (f.HasBones) { f.AnglerId = r.ReadUInt32(); f.LastRuns = r.ReadByte(); for (int i = 0; i < SpineShape.N; i++) joints[i] = Half(r); } if (!Here(f.Pos)) return false; if (gone.ContainsKey(f.Id) || !keeper && (!f.HasBones || f.AnglerId != from)) continue; sim.Fish.Mirror(f, f.HasBones ? joints : default, keeper ? 0 : from, said, now);
            }
            return true;
        }

        /// <summary>A fish has this player's bait in its mouth. It was a moment ago and on another PC, so the fish comes to where the bait is now.</summary>
        void Bitten(double now, double t, float3 was, byte[] p)
        {
            if (p.Length != FishModule.PacketBytes || !Sane(t) || !Here(was)) { Bad++; return; } var core = FishModule.Peek(p); bool good = sim.Rods.TryGetLure(me, out var bait) && bait.CastOpen != 0 && bait.CastId == core.CastId && core.AnglerId == me && !sim.Fish.TryGetHookedFish(me, out _); float3 move = good ? bait.Position - was : default;
            if (good && math.length(move) > TooFar || good && ((ISolidField)sim.Sea).Sample(core.Pos + move).Distance < 0) { good = false; move = default; } if (!sim.Fish.Adopt(p, now - t, move)) { Bad++; return; } gone.Remove(core.Id); if (good) BitesIn++; else { BitesLate++; sim.Fish.Spit(core.Id, now); }
        }
    }
}
