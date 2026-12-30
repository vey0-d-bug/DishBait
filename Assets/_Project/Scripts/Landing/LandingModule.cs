using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.FishSim;
using Leviathan.Tackle;
using Unity.Mathematics;

namespace Leviathan.Landing
{
    public enum LandingEvent : byte { NetOut, NetAway, Splash, LastRun, Touched, InTheBag, SlippedOut, Lost, Landed, Knock }

    /// <summary>What the landing code is handed. Boats are only read, so the net also works on a deck that another PC moves.</summary>
    public interface ILandingContext : IWorldContext
    {
        IAnglerSource Anglers { get; } int CopyBoats(Span<BoatState> into);
        /// <summary>False when nobody's hand is on a net, for example for an AI angler.</summary>
        bool TryGetNetInput(uint anglerId, out NetInput input);
        /// <summary>The hull of a boat, from WorldLayout and DeckShape. False when it isn't known: the net then only knows the water.</summary>
        bool TryGetHull(uint boatId, out HullShape hull);
    }

    /// <summary>A fish that came aboard. Packed holds all it is and remembers, for a release or for the host.</summary>
    public sealed class LandedFish { public uint AnglerId, FishId; public ushort Species; public float Kg, LengthM; public double Time; public byte[] Packed; }

    /// <summary>One angler's net, for drawing, sound and the network.</summary>
    public struct NetView { public uint AnglerId; public float3 Hoop, Velocity, Grip; public quaternion Rotation; public bool Out, FishInside; public float LoadN; }

    /// <summary>
    /// The end of a fight: the net in the angler's free hand, and the moment a fish is in the boat. Runs on the PC that runs the angler's rod, after water, tackle and fish in each 60 Hz tick.
    /// There is no rule here that says when a fish is caught. It is caught when it lies in the bag and the bag is up at the rail.
    /// </summary>
    public sealed class LandingModule : ISimModule, ILandingNetSource
    {
        sealed class Hand { public uint Id; public LandingNetBody Net; public NetInput Want; public bool Mate, Bagged, WasWet, HadFish; public int Runs; public float Aboard, Quiet, Idle, Clear; public LandingNetState State; public bool Show; }
        const uint NoFish = 0xFFFFFFFF;
        public const float AboardSeconds = 0.4f; // how long the bag has to be up with the fish in it
        readonly ILandingContext ctx; readonly TackleModule tackle; readonly FishModule fish; readonly List<Hand> hands = new List<Hand>(); readonly AnglerSeat[] seats = new AnglerSeat[64]; readonly BoatState[] boats = new BoatState[64]; uint world; bool started;

        public LandingModule(ILandingContext context, TackleModule tackle, FishModule fish) { ctx = context; this.tackle = tackle; this.fish = fish; }
        public SimLoops Loops => SimLoops.Meso;
        /// <summary>The angler and what happened. LastRun and Lost come with or without a net out.</summary>
        public event Action<uint, LandingEvent> Raised;
        /// <summary>Raised after the fish left the water and the cast is over. Keep it, or give it back with LetGo. Online, send it to the host.</summary>
        public event Action<LandedFish> Landed;

        /// <summary>Someone else holds the net: always for AI anglers, and for a player who switches this help on. The player then keeps both hands on the rod.</summary>
        public void Mate(uint anglerId, bool on) => Of(anglerId).Mate = on;
        public bool TryGetNet(uint anglerId, out NetView v) { foreach (var h in hands) if (h.Id == anglerId && h.Net.Out) { v = View(h); return true; } v = default; return false; }
        public int CopyNets(Span<NetView> into) { int n = 0; foreach (var h in hands) if (h.Net.Out && n < into.Length) into[n++] = View(h); return n; }
        /// <summary>The nets as other systems and other PCs get them, relative to the body. A net that was just put away is in here for one more tick, with InHand 0.</summary>
        public int CopyNets(Span<LandingNetState> into) { int n = 0; foreach (var h in hands) if (h.Show && n < into.Length) into[n++] = h.State; return n; }
        static NetView View(Hand h) => new NetView { AnglerId = h.Id, Hoop = h.Net.Position, Velocity = h.Net.Velocity, Grip = h.Net.Grip, Rotation = h.Net.Rotation, Out = true, FishInside = h.Bagged, LoadN = h.Net.LoadN };
        Hand Of(uint id) { foreach (var h in hands) if (h.Id == id) return h; var made = new Hand { Id = id }; hands.Add(made); return made; }

        /// <summary>Puts a landed fish back in the water, tired and wiser. Call it on the PC that runs the free fish, which online is the host. False if the bytes are no fish.</summary>
        public static bool LetGo(FishModule fish, LandedFish caught, float3 at, double now) => fish.Unpack(caught.Packed) && fish.Release(caught.FishId, at, now);

        public void Step(SimLoops loop, double time, float dt)
        {
            if (loop != SimLoops.Meso) return; var s = ctx.Session; if (!started || s.WorldNumber != world) { foreach (var h in hands) { bool mate = h.Mate; h.Net = default; h.Want = default; h.Bagged = h.HadFish = h.Show = false; h.Runs = 0; h.Aboard = 0; h.Mate = mate; } world = s.WorldNumber; started = true; }
            foreach (var h in hands) h.Show = h.Net.Out;
            int count = ctx.Anglers.CopySeats(seats), afloat = ctx.CopyBoats(boats);
            for (int i = 0; i < count; i++) if (seats[i].Player == s.LocalPlayer) One(Of(seats[i].AnglerId), seats[i], afloat, time, dt);
            for (int k = hands.Count - 1; k >= 0; k--) { bool here = false; for (int i = 0; i < count; i++) here |= seats[i].AnglerId == hands[k].Id && seats[i].Player == s.LocalPlayer; if (!here && hands[k].Net.Out) Stow(hands[k]); if (hands[k].Show) hands[k].State.Time = time; }
        }

        void One(Hand h, in AnglerSeat seat, int afloat, double time, float dt)
        {
            BoatState boat = default; bool aboard = seat.BoatId != uint.MaxValue, found = !aboard; for (int i = 0; i < afloat && !found; i++) if (boats[i].BoatId == seat.BoatId) { boat = boats[i]; found = true; }
            bool on = fish.TryGetCatch(h.Id, out var f); if (!found) { if (h.Net.Out) Stow(h); return; }
            if (on && f.LastRuns > h.Runs) Raise(h, LandingEvent.LastRun); h.Runs = on ? f.LastRuns : 0; if (h.HadFish && !on) { h.Bagged = false; h.Aboard = 0; Raise(h, LandingEvent.Lost); } h.HadFish = on && f.Contact == HookContact.Hooked;

            SpaceFormulas.Body(seat, boat, out var feet, out var turn); float3 up = SpaceFormulas.Turn(turn, new float3(0, 1, 0)), ahead = SpaceFormulas.Turn(turn, new float3(0, 0, 1)); ahead = math.normalizesafe(new float3(ahead.x, 0, ahead.z), new float3(0, 0, 1)); float3 right = math.cross(new float3(0, 1, 0), ahead);
            float3 deck = aboard ? boat.Velocity + math.cross(boat.AngularVelocity, feet - boat.Position) : default; float surface = ctx.Surface.Sample(feet.x + ahead.x, feet.z + ahead.z, time).Height;
            // A mate waits a moment before putting the net away.
            NetInput want = default; if (h.Mate) { if (on && f.Contact == HookContact.Hooked) { want = NetHands.Mate(f, h.Net, feet, right, ahead, surface, h.Want); h.Idle = want.Held ? 0f : h.Idle + dt; if (!want.Held && h.Net.Out && h.Idle < 3f) { want.Held = true; want.Lift = 0.75f; } } } else if (!ctx.TryGetNetInput(h.Id, out want)) want = default;
            h.Want = want; if (!want.Held) { if (h.Net.Out) Stow(h); return; }
            if (!h.Net.Out) { h.Net.Take(feet, up, ahead, deck); h.WasWet = false; Raise(h, LandingEvent.NetOut); }

            // The deck is where it is now; the net then swings to where it will be at the end of this tick's micro steps.
            float load = on && f.Hold.Middle ? f.Kg * 9.81f * math.saturate(1f - f.Wet) : 0f; h.Net.Step(want, feet, up, right, ahead, deck, surface, ctx.Water.Sample(new float3(h.Net.Position.x, math.min(h.Net.Position.y, -0.1f), h.Net.Position.z)).Flow, load, dt);
            h.Clear += dt; if (aboard && ctx.TryGetHull(seat.BoatId, out var hull)) { float hit = h.Net.KeepOff(hull, boat.Position, boat.Rotation, deck); if (hit > 0.4f && h.Clear > 0.3f) Raise(h, LandingEvent.Knock); if (hit > 0f) h.Clear = 0; } // leaning on the side is one knock
            float3 hoop = SpaceFormulas.In(feet, turn, h.Net.Position); quaternion back = SpaceFormulas.Back(turn); bool first = !h.Show;
            h.State = new LandingNetState { Time = time, AnglerId = h.Id, HolderId = h.Mate ? uint.MaxValue : h.Id, FishInside = on && f.Hold.Head && f.Hold.Middle ? f.FishId : NoFish, HoopPosition = hoop, HoopVelocity = first ? default : (hoop - h.State.HoopPosition) / dt, HoopRotation = SpaceFormulas.Turn(back, h.Net.Rotation), GripPosition = SpaceFormulas.In(feet, turn, h.Net.Grip), LoadN = h.Net.LoadN, InHand = 1 }; h.Show = true;
            bool wet = h.Net.Position.y < surface; if (wet && !h.WasWet) Raise(h, LandingEvent.Splash); h.WasWet = wet; if (!on || f.Contact != HookContact.Hooked) return;
            fish.SetNet(h.Id, h.Net.Hoop, time); h.Quiet += dt; if (f.Touched) { if (h.Quiet > 0.5f) Raise(h, LandingEvent.Touched); h.Quiet = 0; } // one report for one touch
            if (f.Hold.Bagged != h.Bagged) { h.Bagged = f.Hold.Bagged; Raise(h, h.Bagged ? LandingEvent.InTheBag : LandingEvent.SlippedOut); }
            bool high = h.Net.Position.y > surface + 0.4f && h.Net.Position.y > feet.y + LandingNetBody.RailHeight - 0.25f; h.Aboard = h.Bagged && high ? h.Aboard + dt : 0f; if (h.Aboard >= AboardSeconds) Aboard(h, f, time);
        }

        void Aboard(Hand h, in HookedView f, double time)
        {
            var bytes = new byte[FishModule.PacketBytes]; if (fish.Pack(f.FishId, ctx.Session.LocalPlayer, bytes) == 0) return;
            var caught = new LandedFish { AnglerId = h.Id, FishId = f.FishId, Species = f.Species, Kg = f.Kg, LengthM = f.LengthM, Time = time, Packed = bytes };
            if (!f.LineGone) tackle.Find(h.Id)?.Landed(); fish.Remove(f.FishId); h.HadFish = h.Bagged = false; h.State.FishInside = NoFish; h.State.LoadN = 0; h.Runs = 0; h.Aboard = 0; Raise(h, LandingEvent.Landed); Landed?.Invoke(caught); // both in this tick: a fish whose cast is over would swim off
        }
        void Stow(Hand h) { fish.ClearNet(h.Id); bool had = h.Bagged; h.Net.Out = false; h.State.InHand = 0; h.State.FishInside = NoFish; h.State.LoadN = 0; h.State.HoopVelocity = default; h.Bagged = false; h.Aboard = 0; if (had) Raise(h, LandingEvent.SlippedOut); Raise(h, LandingEvent.NetAway); }
        void Raise(Hand h, LandingEvent e) => Raised?.Invoke(h.Id, e);
    }
}
