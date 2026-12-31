using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Electronics;
using Leviathan.Feel;
using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Tackle;
using Leviathan.Water;
using Unity.Mathematics;
using UnityEngine;
using BoatState = Leviathan.Contracts.BoatState;

namespace Leviathan.Reef
{
    /// <summary>One kind of fish the reef holds, and how many. Another species is one more entry.</summary>
    public struct ReefStock { public FishSpecies Kind; public int Count; public float TypicalKg, MinKg, MaxKg; }

    /// <summary>What an angler run by this PC does with rod and reel, in world space, sampled once a frame.</summary>
    public struct RodHands { public uint AnglerId; public ReelHands Reel; public float FullCrankRpm; public float DragSetting; }

    /// <summary>
    /// The new fishing simulation of the Jersey reef: water, tackle, fish, landing net, sonar and touch, on one clock and in one order. It hands each part what
    /// its contract allows and nothing else. The game gives it bodies, boats and hands once a frame, and reads the results. It draws nothing and knows no network.
    /// </summary>
    public sealed class ReefSim : IWaterContext, ITackleContext, IFishContext, ILandingContext, IElectronicsContext, IFeedbackContext, IRenderReadout, ISonarBoats, IDisposable
    {
        public const float Tick = 1f / SimRates.MesoHz; const float Fine = 1f / SimRates.MicroHz; /** After a hitch the simulation catches up this far and lets the rest go. */ public const int MostTicks = 6;

        public readonly ReefWater Sea; public readonly TackleModule Rods; public readonly FishModule Fish; public readonly LandingModule Net; public readonly SonarModule Screen; public readonly FeelModule Feel; public readonly AnglerRoster Roster = new();
        /// <summary>The baits the fish of this PC can meet: its own rods', and those that friends' PCs tell about.</summary>
        public readonly FriendLines Lines;
        /// <summary>What this PC's own rods and fish let out, kept for the friends' PCs while somebody listens.</summary>
        public readonly Outbox<AcousticImpulseEvent> SoundsOut; public readonly Outbox<OdorPuffEmit> OdorsOut;
        readonly EventRing<AcousticImpulseEvent> sounds = new(4096); readonly EventRing<OdorPuffEmit> odors = new(2048); readonly EventRing<TactileTelemetryFrame> touch = new(4096); readonly EventRing<FishDiagnosticTrace> trace = new(8192);
        readonly IAcousticProxySource[] echoes; readonly Dictionary<uint, ControlShaper> shapers = new(); readonly Dictionary<uint, AnglerControlInput> inputs = new(); readonly Dictionary<uint, RodHands> hands = new(); readonly Dictionary<uint, HullShape> hulls = new();
        BoatState[] boatsWas = new BoatState[32], boatsNow = new BoatState[32], boatsAt = new BoatState[32]; int boatsWere, boats; AnglerBody[] bodiesWas = new AnglerBody[64], bodiesNow = new AnglerBody[64], bodiesAt = new AnglerBody[64]; int bodiesWere, bodies;
        NetInput net; uint netAngler; long ticks; double owed; WorldSession session = new() { WorldNumber = 1 };

        /// <summary>Simulation time of the last finished tick.</summary>
        public double Time => ticks / (double)SimRates.MesoHz;
        /// <summary>Milliseconds the last frame's ticks took, and the slowest single tick since the last call of TakeWorst.</summary>
        public double LastMs { get; private set; } double worst; public double TakeWorst() { double w = worst; worst = 0; return w; }
        /// <summary>Seconds of real time that no tick has covered yet. Free things are drawn this much further on.</summary>
        public double Behind => owed;
        public uint LocalAngler; public bool Practice, Tournament; public SonarSettings Knobs = SonarKnobs.Start; public uint LocalBoat { get; set; } = uint.MaxValue;

        /// <summary>rodHelpers: threads that work on the rods beside this one.</summary>
        public ReefSim(Bathymetry bed, ISkySource sky, uint seed, ComputeShader sonar, int rodHelpers = 3)
        {
            SoundsOut = new Outbox<AcousticImpulseEvent>(sounds); OdorsOut = new Outbox<OdorPuffEmit>(odors);
            Sea = ReefWater.Create(this, sky, bed, seed); Rods = new TackleModule(this, rodHelpers); Lines = new FriendLines(Rods, () => Time); Fish = new FishModule(this); Net = new LandingModule(this, Rods, Fish); Feel = new FeelModule(this) { Anglers = Roster }; echoes = new IAcousticProxySource[] { Sea, Rods, Fish }; if (sonar != null) Screen = new SonarModule(this, this, sonar);
            Feel.Net.Hull = (boat, p) => hulls.TryGetValue(boat, out var h) ? HullDistance(h, p) : 10f;
        }
        public void Dispose() { Rods.Dispose(); Screen?.Dispose(); }

        /// <summary>Fills the reef. The same seed gives the same fish.</summary>
        public void Populate(IReadOnlyList<ReefStock> stock, float2 centre, float radius, uint seed) { uint s = seed; foreach (var k in stock) Fish.Populate(k.Kind, k.Count, centre, radius, k.TypicalKg, k.MinKg, k.MaxKg, s++); }
        /// <summary>Another world: every part forgets what it remembered.</summary>
        public void NewWorld(uint localPlayer = 0) { session.WorldNumber++; session.LocalPlayer = localPlayer; shapers.Clear(); inputs.Clear(); boatsWere = bodiesWere = 0; owed = 0; Lines.Clear(); Fish.Step(SimLoops.Frame, Time, 0); /* the fish of the old world go now, so that Populate can follow at once */ }

        /// <summary>The same world goes on, but from now on this PC is player number so-and-so in it: 0 when it takes over the free fish from a friend's PC. Rod, line and a hooked fish stay as they are. Call it between two frames.</summary>
        public void Become(uint localPlayer) { if (localPlayer == session.LocalPlayer) return; uint was = session.LocalPlayer; session.LocalPlayer = localPlayer; Fish.Renumber(was, localPlayer); }
        /// <summary>Something that happened on a friend's PC. Everybody here notices it, and it isn't sent on.</summary>
        public void Hear(in AcousticImpulseEvent e) => sounds.Post(e); public void Smell(in OdorPuffEmit e) => odors.Post(e); public void Learn(in FishDiagnosticTrace t) => trace.Post(t); public IEventStream<FishDiagnosticTrace> Traces => trace;

        // ---- what the game tells it, once a frame ------------------------------------------------------------------------

        public void SetBoats(ReadOnlySpan<BoatState> now) { (boatsWas, boatsNow) = (boatsNow, boatsWas); boatsWere = boats; boats = Math.Min(now.Length, boatsNow.Length); now[..boats].CopyTo(boatsNow); }
        /// <summary>Everybody on the reef, in world space, with the rod's own pose for the anglers this PC runs.</summary>
        public void SetBodies(ReadOnlySpan<AnglerBody> now) { (bodiesWas, bodiesNow) = (bodiesNow, bodiesWas); bodiesWere = bodies; bodies = Math.Min(now.Length, bodiesNow.Length); now[..bodies].CopyTo(bodiesNow); }
        public bool TryGetBody(uint angler, out AnglerBody body) { for (int i = 0; i < bodies; i++) if (bodiesNow[i].AnglerId == angler) { body = bodiesNow[i]; return true; } body = default; return false; }
        public void SetHands(in RodHands h) => hands[h.AnglerId] = h;
        public void SetHull(uint boat, HullShape shape) => hulls[boat] = shape;
        public void SetNet(uint angler, in NetInput want) { netAngler = angler; net = want; }

        /// <summary>Runs the ticks that are due. Each tick gets bodies and boats as they were at its own moment between the last frame and this one, so a rod moves as evenly at 45 or 144 frames a second as at 60.</summary>
        public int Advance(float dt)
        {
            if (dt <= 0) return 0; double from = owed; owed += dt; int due = (int)(owed / Tick); bool hitch = due > MostTicks; if (hitch) { owed = MostTicks * Tick; due = MostTicks; } if (due == 0) { Rods.Step(SimLoops.Frame, Time, dt); return 0; } var clock = System.Diagnostics.Stopwatch.StartNew(); double before = 0;
            for (int i = 1; i <= due; i++) { One(hitch ? i / (float)due : (float)Math.Clamp((i * (double)Tick - from) / dt, 0, 1)); double ms = clock.Elapsed.TotalMilliseconds; worst = Math.Max(worst, ms - before); before = ms; } owed -= due * Tick; Fish.Step(SimLoops.Frame, Time, dt); Rods.Step(SimLoops.Frame, Time, dt); LastMs = clock.Elapsed.TotalMilliseconds; return due;
        }

        static long Now => System.Diagnostics.Stopwatch.GetTimestamp(); long waterT, rodsT, fishT, netT, feelT, timed;
        /// <summary>What each part costs for one tick of a sixtieth of a second, in milliseconds, since the last call. The steps that run once a second or ten times a second are not in it.</summary>
        public string TakeCosts() { double k = 1000.0 / System.Diagnostics.Stopwatch.Frequency / Math.Max(1, timed); string s = $"per tick rods {rodsT * k:0.00}, fish {fishT * k:0.00}, water {waterT * k:0.00}, net {netT * k:0.00}, feel {feelT * k:0.00} ms"; waterT = rodsT = fishT = netT = feelT = timed = 0; return s; }
        void One(float share)
        {
            double t = Time; Between(share); foreach (var b in bodiesAt.AsSpan(0, bodies)) Hold(b);
            Roster.Set(bodiesAt.AsSpan(0, bodies), boatsAt.AsSpan(0, boats), Sea.Weather.SunDirection, t, session.WorldNumber);
            // The order of the tick: water, tackle, fish, landing, then the fine steps, and touch last.
            if (ticks % (SimRates.MesoHz / SimRates.MacroHz) == 0) { float h = 1f / SimRates.MacroHz; Sea.Step(SimLoops.Macro, t, h); Fish.Step(SimLoops.Macro, t, h); }
            if (ticks % (SimRates.MesoHz / SimRates.OdorHz) == 0) { float h = 1f / SimRates.OdorHz; Rods.Step(SimLoops.Odor, t, h); Sea.Step(SimLoops.Odor, t, h); }
            long mark = Now; void Took(ref long part) { long now = Now; part += now - mark; mark = now; } Sea.Step(SimLoops.Meso, t, Tick); Took(ref waterT); Rods.Step(SimLoops.Meso, t, Tick); Took(ref rodsT); Fish.Step(SimLoops.Meso, t, Tick); foreach (uint id in inputs.Keys) if (Fish.TryTakeTeeth(id, out float work)) Rods.Teeth(id, work); /* teeth wear through a leader */ Took(ref fishT); Net.Step(SimLoops.Meso, t, Tick); Took(ref netT); Feel.Step(SimLoops.Meso, t, Tick); Took(ref feelT);
            for (int k = 0; k < SimRates.MicroPerMeso; k++) { double m = t + k * (double)Fine; Rods.Step(SimLoops.Micro, m, Fine); Took(ref rodsT); Feel.Step(SimLoops.Micro, m, Fine); Took(ref feelT); } ticks++; timed++;
        }

        /// <summary>One ping. Thirty times a second, with the picture, never on a server.</summary>
        public void Ping(float dt) => Screen?.Step(SimLoops.Sonar, Time, dt);

        void Between(float k)
        {
            for (int i = 0; i < boats; i++)
            {
                var b = boatsNow[i]; for (int j = 0; j < boatsWere; j++) { var a = boatsWas[j]; if (a.BoatId != b.BoatId || math.lengthsq(b.Position - a.Position) > 25) continue; b.Position = math.lerp(a.Position, b.Position, k); b.Rotation = math.slerp(a.Rotation, b.Rotation, k); break; } boatsAt[i] = b;
            }
            for (int i = 0; i < bodies; i++)
            {
                var b = bodiesNow[i]; for (int j = 0; j < bodiesWere; j++) { var a = bodiesWas[j]; if (a.AnglerId != b.AnglerId || math.lengthsq(b.Feet - a.Feet) > 25) continue; b.Feet = math.lerp(a.Feet, b.Feet, k); b.Facing = math.slerp(a.Facing, b.Facing, k); b.Head = math.lerp(a.Head, b.Head, k); b.HeadRotation = math.slerp(a.HeadRotation, b.HeadRotation, k); if (a.HasPose && b.HasPose) { b.RodButt = math.lerp(a.RodButt, b.RodButt, k); b.RodRotation = math.slerp(a.RodRotation, b.RodRotation, k); } break; } bodiesAt[i] = b;
            }
        }

        /// <summary>Hands and rod pose become the control record of the tackle, for the anglers whose rods this PC runs.</summary>
        void Hold(in AnglerBody b)
        {
            if (!b.HasPose || b.Player != session.LocalPlayer || !hands.TryGetValue(b.AnglerId, out var h)) { inputs.Remove(b.AnglerId); return; } if (!shapers.TryGetValue(b.AnglerId, out var s)) shapers[b.AnglerId] = s = new ControlShaper(); s.FullCrankRpm = h.FullCrankRpm; s.DragSetting = h.DragSetting; s.BrakeDial = Rods.Find(b.AnglerId)?.Setup.Rig.BrakeDial ?? .3f;
            var r = h.Reel; r.DragClicks = 0; var c = s.Step(r, b.RodButt, b.RodRotation, Tick); if (b.AnglerId == netAngler && net.Held) NetHands.OneHanded(ref c); inputs[b.AnglerId] = c;
        }

        /// <summary>Roughly how far a point in the boat's space is from its hull, negative inside. Only the knock of the hoop uses it.</summary>
        static float HullDistance(in HullShape h, float3 p) { float side = math.abs(p.x) - h.HalfWidth(p.z), end = math.abs(p.z) - h.Length * .5f, top = p.y - h.Gunwale, low = h.Keel - p.y; float3 o = new(math.max(side, 0), math.max(math.max(top, low), 0), math.max(end, 0)); return math.length(o) + math.min(0, math.max(math.max(side, end), math.max(top, low))); }

        // ---- what each part may ask --------------------------------------------------------------------------------------

        public WorldSession Session => session; public WeatherSample Weather => Sea != null ? Sea.Weather : default; public IWaterField Water => Sea; public ISurfaceField Surface => Sea; public IOpticalField Optics => Sea; public IOdorField Odor => Sea; public ISolidField Solids => Sea; public ITackleReadout Tackle => Lines; public IAnglerSource Anglers => Roster; public ILandingNetSource Nets => Net; public ISonarReadout Sonar => Screen; public IRenderReadout Render => this;
        public int CopyBoats(Span<BoatState> into) { int n = Math.Min(boats, into.Length); boatsAt.AsSpan(0, n).CopyTo(into); return n; }
        public bool TryGetBoat(uint id, out BoatState boat) { for (int i = 0; i < boats; i++) if (boatsAt[i].BoatId == id) { boat = boatsAt[i]; return true; } boat = default; return false; }
        public int CopyAnglers(Span<AnglerPresence> into) => Roster.CopyPresence(into); public int CopyMoorings(Span<BoatMooring> into) => 0;
        public bool TryGetInput(uint angler, out AnglerControlInput input) => inputs.TryGetValue(angler, out input); public bool TryGetHookedFish(uint angler, out IHookedFishBody fish) => Fish.TryGetHookedFish(angler, out fish); public bool TryGetFight(uint angler, out HookedFishForceBridge fight) => Rods.TryGetFight(angler, out fight);
        public bool TryGetNetInput(uint angler, out NetInput want) { want = net; return angler == netAngler && angler != 0; } public bool TryGetHull(uint boat, out HullShape hull) => hulls.TryGetValue(boat, out hull);
        IEventStream<OdorPuffEmit> IWaterContext.Odors => odors; IEventSink<AcousticImpulseEvent> IWaterContext.Sounds => sounds; IEventSink<AcousticImpulseEvent> ITackleContext.Sounds => SoundsOut; IEventSink<OdorPuffEmit> ITackleContext.Odors => OdorsOut; IEventSink<TactileTelemetryFrame> ITackleContext.Touch => touch; IEventStream<AcousticImpulseEvent> IFishContext.Sounds => sounds; IEventSink<OdorPuffEmit> IFishContext.Odors => OdorsOut; IEventSink<FishDiagnosticTrace> IFishContext.Trace => trace; IEventSink<AcousticImpulseEvent> IElectronicsContext.Sounds => sounds;
        IEventStream<AcousticImpulseEvent> IFeedbackContext.Sounds => sounds; IEventStream<TactileTelemetryFrame> IFeedbackContext.Touch => touch; IEventStream<FishDiagnosticTrace> IFeedbackContext.Trace => trace; public bool LiveSimLensAllowed => Practice; public bool ReplayAllowed => !Tournament; public BatterySystemState Battery => new() { Volts = 12.8f, CapacityAh = 100, RemainingAh = 100, BoatId = LocalBoat };
        public ReadOnlySpan<IAcousticProxySource> ProxySources => echoes; public SonarSettings Settings => Knobs; public FrameBudgetState Budget => default; public bool TryGetSharedScene(out SharedBvhInfo info) { info = default; return false; }
    }
}
