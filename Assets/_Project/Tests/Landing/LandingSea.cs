using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Tackle;
using Leviathan.Tests.FishSim;
using Unity.Mathematics;

namespace Leviathan.Tests.Landing
{
    /// <summary>The real rod, the real fish and the net together, on a boat that rocks. The sea and the scent come from the fish tests. Angler 1 stands at the rail and looks north.</summary>
    public sealed class LandingSea : ITackleContext, ILandingContext, IAnglerSource, IDisposable
    {
        public readonly FishLab Lab = new FishLab { DepthM = 14, Tide = 0.12f, Murk = 1.6f }; public readonly TackleModule Rods; public readonly LandingModule Net; public FishModule Fish => Lab.Fish;
        public readonly List<LandingEvent> Told = new List<LandingEvent>(); public readonly List<LandedFish> Caught = new List<LandedFish>(); public readonly NetHands Hands = new NetHands();
        public float Heave, Roll, Period = 4, Raise = 30, Crank, Drag = 0.3f, Chew; /* s to wait after the bite before striking */ public bool HasNet = true, FreeSpool; public NetInput Want; public uint BoatId = 5; public HullShape? Hull; public AnglerSeat Seat = new AnglerSeat { AnglerId = 1, BoatId = 5, BodyPosition = new float3(0, 0.7f, 0), BodyRotation = quaternion.identity };
        BoatState boat; AnglerControlInput rod; int tick; float raised = 30; public double Now => Lab.Now; public float3 Feet, Right = new float3(1, 0, 0), Ahead = new float3(0, 0, 1);

        public LandingSea()
        {
            Rods = new TackleModule(this); Net = new LandingModule(this, Rods, Fish); Lab.Rods = Rods; Net.Raised += (a, e) => Told.Add(e); Net.Landed += Caught.Add; Lab.Boats.Add(default); Lab.People.Add(default); Rock(0); Rods.Equip(1, TackleSetup.JerseyDrift());
        }
        public void Dispose() => Rods.Dispose();

        void Rock(double t)
        {
            float w = 2 * math.PI / Period, s = math.sin((float)t * w), c = math.cos((float)t * w), a = math.radians(Roll); boat = new BoatState { BoatId = BoatId, Position = new float3(0, Heave * s, 0), Velocity = new float3(0, Heave * w * c, 0), Rotation = quaternion.RotateX(a * s), AngularVelocity = new float3(a * w * c, 0, 0) }; Lab.Boats[0] = boat;
            SpaceFormulas.Body(Seat, boat, out Feet, out var turn); Lab.People[0] = new AnglerPresence { AnglerId = 1, HeadPosition = Feet + new float3(0, 1.65f, 0), StandingHeight = 1.8f, OnBoat = 1 };
            var butt = Feet + SpaceFormulas.Turn(turn, new float3(0.25f, 1.05f, 0.3f)); raised += math.clamp(Raise - raised, -1.2f, 1.2f); // a hand turns a rod at most about 70 degrees a second
            rod = new AnglerControlInput { RodButt = butt, RodRotation = SpaceFormulas.Turn(boat.Rotation, SpaceFormulas.Turn(Seat.BodyRotation, quaternion.RotateX(-math.radians(raised)))), RodVelocity = boat.Velocity, CrankRpm = Crank, DragSetting = Drag, FreeSpool = (byte)(FreeSpool ? 1 : 0) }; if (Want.Held) NetHands.OneHanded(ref rod);
        }
        /// <summary>Water, tackle, fish, landing, then four fine steps: the order of the game.</summary>
        public void Run(double seconds, Func<bool> until = null, Action each = null)
        {
            const float meso = 1f / SimRates.MesoHz, micro = 1f / SimRates.MicroHz;
            for (int n = (int)Math.Round(seconds * SimRates.MesoHz); n > 0; n--, tick++)
            {
                Lab.Now = tick / (double)SimRates.MesoHz; Rock(Lab.Now); each?.Invoke(); if (tick % (SimRates.MesoHz / SimRates.MacroHz) == 0) Fish.Step(SimLoops.Macro, Now, 1f / SimRates.MacroHz);
                if (tick % (SimRates.MesoHz / SimRates.OdorHz) == 0) { Rods.Step(SimLoops.Odor, Now, 1f / SimRates.OdorHz); Lab.StepOdor(1f / SimRates.OdorHz); }
                Rods.Step(SimLoops.Meso, Now, meso); Fish.Step(SimLoops.Meso, Now, meso); if (Fish.TryTakeTeeth(1, out float bite)) Rods.Teeth(1, bite); Net.Step(SimLoops.Meso, Now, meso); for (int k = 0; k < SimRates.MicroPerMeso; k++) Rods.Step(SimLoops.Micro, Now + k / (double)SimRates.MicroHz, micro);
                if (until != null && until()) { tick++; return; }
            }
        }
        public TackleSim Rod => Rods.Find(1); public HookedView Look() { Fish.TryGetCatch(1, out var v); return v; } public bool On => Fish.TryGetCatch(1, out var v) && v.Contact == HookContact.Hooked;

        /// <summary>Drops the rig, waits for a real bite in cloudy water, where fish are less picky, and strikes: late, when it has swallowed the hook, or quick, for a hook in the lip. The water is clear again for the fight.</summary>
        public uint Hook(float kg = 1.4f, bool quick = false, FishSpecies kind = null)
        {
            kind ??= FishSpecies.SummerFlounder;
            float clear = Lab.Murk, set = Drag; Lab.Murk = 3f; Drag = 0.3f; FreeSpool = true; Run(30, () => Rod.OnBottom || kind.School > 0 && Rod.Bait.y < -5); FreeSpool = false; Run(1); uint id = 0; const int Tries = 6; var offered = new uint[Tries]; uint seed = 1;
            for (int i = 0; i < Tries; i++) { seed = Hungry(kg, seed + 1, kind); var b = Rod.Bait; float a = i * 1.05f; offered[i] = Fish.Add(kind, kg, new float3(b.x + 1.2f * math.cos(a), kind.School > 0 ? b.y : -13.9f, b.z + 1.2f * math.sin(a)), seed); } // fish differ, and not every one bites
            Run(100, () => Fish.TryGetCatch(1, out var v) && (id = v.FishId) != 0); foreach (uint o in offered) if (o != id) Fish.Remove(o); if (id == 0) return 0; if (Chew > 0) { FreeSpool = kind.School > 0; Run(Chew); FreeSpool = false; } if (quick) { var b = new byte[FishModule.PacketBytes]; Run(3, () => { Fish.Pack(id, 0, b); var c = FishModule.Peek(b); return c.InMouth > 0.72f || c.Contact != HookContact.Mouthed; }); } Crank = quick ? 180 : 60; if (quick) Raise = 75; Run(6, () => Rod.TensionN > 4); Raise = 75; Run(3, () => On); Crank = 0; Lab.Murk = clear; Drag = set; return id;
        }
        /// <summary>Works the rig up and down off the bottom until something bites, lets it chew a moment and strikes. Returns the fish, or 0.</summary>
        public uint WaitAndStrike(double seconds) { uint id = 0; Raise = 30; FreeSpool = true; Run(30, () => Rod.OnBottom); FreeSpool = false; Crank = 40; Run(10, () => Rod.TensionN > 1); Crank = 0; Run(seconds, () => Fish.TryGetCatch(1, out var v) && (id = v.FishId) != 0, () => Raise = 34 + 10 * math.sin((float)Now * 1.6f)); if (id == 0) return 0; Run(1.2, () => On); Crank = 150; Run(6, () => Rod.TensionN > 4); Raise = 75; Run(3, () => On); Crank = 0; return On ? id : 0; }
        /// <summary>The next seed that makes a bold fish with an empty stomach.</summary>
        static uint Hungry(float kg, uint seed, FishSpecies kind) { var m = new FishLab().Fish; var bytes = new byte[FishModule.PacketBytes]; for (; ; seed++) { uint id = m.Add(kind, kg, new float3(0, -5, 0), seed); m.Pack(id, 0, bytes); var c = FishModule.Peek(bytes); m.Remove(id); if (c.Boldness > 0.7f && c.Full < 0.3f) return seed; } }
        /// <summary>Reels until the fish lies at the surface beside the boat, and gives line when it runs hard.</summary>
        public void BringUp(double limit = 120) { Run(limit, () => !On || Rod.LineOut < 3.5 && Look().Mouth.y > -0.9f, Fight); Crank = 0; }
        public void Fight() { Raise = 45; Crank = Rod.TensionN > 25 ? 0 : 70; }
        /// <summary>What a patient angler does while someone nets: keep the head at the surface, with the rod low enough to leave the fish in the water.</summary>
        public void Lead() { var f = Look(); Crank = Rod.TensionN > 25 || Want.Held ? 0 : f.Mouth.y < -0.7f || Rod.LineOut > 2.2 ? 70 : 0; if (f.Mouth.y > 0.05f) Raise = math.max(15, Raise - 0.5f); else if (f.Mouth.y < -0.25f) Raise = math.min(75, Raise + 0.5f); }

        public bool TryGetInput(uint a, out AnglerControlInput i) { i = rod; return a == 1; }
        public bool TryGetHookedFish(uint a, out IHookedFishBody f) => Fish.TryGetHookedFish(a, out f);
        public bool TryGetHull(uint b, out HullShape h) { h = Hull ?? default; return Hull != null; }
        /// <summary>The angler goes to the starboard side of a real boat and looks out over it.</summary>
        public void ToTheSide() { Hull = new HullShape { Length = 9.6f, Beam = 3f, Gunwale = 1.35f, Keel = -0.2f }; Seat.BodyPosition = new float3(1.05f, 0.62f, -1.75f); Seat.BodyRotation = quaternion.RotateY(math.PI / 2); Right = new float3(0, 0, -1); Ahead = new float3(1, 0, 0); Rock(0); }
        public bool TryGetNetInput(uint a, out NetInput i) { i = Want; return HasNet && a == 1; }
        public IEventSink<AcousticImpulseEvent> Sounds => Lab.SoundLog; public IEventSink<OdorPuffEmit> Odors => Lab.OdorLog; sealed class Nowhere : IEventSink<TactileTelemetryFrame> { public void Post(in TactileTelemetryFrame e) { } } public IEventSink<TactileTelemetryFrame> Touch { get; } = new Nowhere();
        public IAnglerSource Anglers => this; public ISolidField Solids => Lab; public WeatherSample Weather => Lab.Weather; public IWaterField Water => Lab; public ISurfaceField Surface => Lab; public WorldSession Session => Lab.Session;
        public int CopyBoats(Span<BoatState> into) { into[0] = boat; return 1; } public int CopySeats(Span<AnglerSeat> into) { into[0] = Seat; return 1; } public bool TryGetPose(uint a, out AnglerPose p) { p = default; return false; }
    }
}
