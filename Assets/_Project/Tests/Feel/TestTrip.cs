using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.Feel;
using Unity.Mathematics;

namespace Leviathan.Tests
{
    public sealed class TestStream<T> : IEventStream<T> where T : unmanaged
    {
        readonly T[] ring; long written; public TestStream(int n = 1024) { ring = new T[n]; } public void Post(in T e) => ring[written++ % ring.Length] = e;
        public int Read(ref long cursor, Span<T> into, out int missed) { long oldest = Math.Max(0, written - ring.Length); missed = (int)Math.Max(0, oldest - cursor); cursor = Math.Max(cursor, oldest); int n = (int)Math.Min(into.Length, written - cursor); for (int i = 0; i < n; i++) into[i] = ring[(cursor + i) % ring.Length]; cursor += n; return n; }
    }

    /// <summary>A made-up world for tests only: steel at 21 m, clear green water, and touch signals and fish records that the test writes itself.</summary>
    public sealed class TestWorld : IFeedbackContext, ITackleReadout, IWaterField, IOpticalField, IOdorField, ISurfaceField, ILandingNetSource, IAnglerSource
    {
        public readonly TestStream<AcousticImpulseEvent> SoundEvents = new(); public readonly TestStream<TactileTelemetryFrame> TouchFrames = new(4096); public readonly TestStream<FishDiagnosticTrace> Traces = new(256); public LureTelemetryState Lure; public bool HasLure = true; public uint World = 1; public bool Live, Replay = true; public float3 Wind = new(4, 0, 0);
        public HookedFishForceBridge Fight; public readonly List<BoatState> Boats = new(); public readonly List<AnglerSeat> Seats = new(); public readonly List<LandingNetState> NetsOut = new(); public float Swell;
        public ILandingNetSource Nets => this; public int CopyNets(Span<LandingNetState> into) { for (int i = 0; i < NetsOut.Count; i++) into[i] = NetsOut[i]; return NetsOut.Count; } public int CopySeats(Span<AnglerSeat> into) { for (int i = 0; i < Seats.Count; i++) into[i] = Seats[i]; return Seats.Count; } public bool TryGetPose(uint a, out AnglerPose p) { p = default; return false; }
        SurfaceSample ISurfaceField.Sample(float x, float z, double time) => new() { Height = Swell, Normal = new float3(0, 1, 0) };
        static readonly float3 A = new(.32f, .10f, .12f), B = new(.10f, .11f, .12f);
        public WeatherSample Weather => new() { Wind = Wind, SunDirection = new float3(.5f, -.8f, 0) }; public IWaterField Water => this; public ISurfaceField Surface => this; public WorldSession Session => new() { WorldNumber = World }; public ITackleReadout Tackle => this; public IOpticalField Optics => this; public IOdorField Odor => this; public ISonarReadout Sonar => null; public IRenderReadout Render => null; public BatterySystemState Battery => default;
        public IEventStream<AcousticImpulseEvent> Sounds => SoundEvents; public IEventStream<TactileTelemetryFrame> Touch => TouchFrames; public IEventStream<FishDiagnosticTrace> Trace => Traces; public bool LiveSimLensAllowed => Live; public bool ReplayAllowed => Replay; public bool TryGetFight(uint a, out HookedFishForceBridge f) { f = Fight; return a == 1 && Fight.Fish.Contact == HookContact.Hooked; } public int CopyBoats(Span<BoatState> into) { for (int i = 0; i < Boats.Count; i++) into[i] = Boats[i]; return Boats.Count; } public int CopyMoorings(Span<BoatMooring> into) => 0;
        public bool TryGetLure(uint a, out LureTelemetryState s) { s = Lure; return HasLure; } public bool TryGetRig(uint r, out RigDescriptor d) { d = default; return false; } public int CopyLures(Span<LureTelemetryState> into) => 0;
        public WaterColumnSample Sample(float3 p) => new() { Depth = 21, Substrate = SubstrateId.ArtificialReef }; public void Sample(ReadOnlySpan<float3> p, Span<WaterColumnSample> into) { for (int i = 0; i < p.Length; i++) into[i] = Sample(p[i]); } public WaterGpuConstants Constants => default;
        public OpticalSample Query(float3 s, float3 d) { float x = s.x - d.x, y = s.y - d.y, z = s.z - d.z, r = (float)Math.Sqrt(x * x + y * y + z * z); return new OpticalSample { Transmittance = WaterFormulas.Transmittance(WaterFormulas.Beam(A, B), r), ContrastRatio = WaterFormulas.Contrast(A, B, y / Math.Max(.01f, r), r).y }; }
        OdorSample IOdorField.Sample(float3 p) => new() { Concentration = .3f };
    }

    /// <summary>
    /// Plays a whole drift: an 8 oz rig drops to a steel wreck, drags over steel, gravel and sand, a flounder takes and spits it, a second one is hooked and runs, and the rig comes home.
    /// The touch signal is worked out from simple springs and masses, as workstream 02 would send it.
    /// </summary>
    public sealed class TestTrip
    {
        public readonly TestWorld World = new(); public readonly FeelModule Module; public double Time; public Action EachMicro = () => { }; uint noise = 9; float tension, shake, shakeV; public uint Cast;
        public TestTrip() { Module = new FeelModule(World) { Angler = 1, RodTip = new float3(0, 3, 0) }; }
        float Noise() { noise = noise * 1664525 + 1013904223; return (int)noise / 2147483648f; }
        /// <summary>at gives the lure's place for the seconds since the start of this part, touch changes the frame.</summary>
        public void Run(float seconds, float pull, Func<float, float3> at, Func<float, TactileTelemetryFrame, TactileTelemetryFrame> touch = null)
        {
            int n = (int)Math.Round(seconds * SimRates.MicroHz); double from = Time; const float dt = 1f / SimRates.MicroHz;
            for (int i = 0; i < n; i++)
            {
                float t = i * dt; Time = from + t; if (i % 4 == 0) { float3 p = at(t), q = at(t + 1 / 60f); World.Lure = new LureTelemetryState { Time = Time, AnglerId = 1, Position = p, Velocity = new float3((q.x - p.x) * 60, (q.y - p.y) * 60, (q.z - p.z) * 60), InWater = (byte)(p.y < 0 ? 1 : 0), CastOpen = 1, CastId = Cast }; Module.Step(SimLoops.Meso, Time, 1 / 60f); }
                tension += (pull - tension) * dt * 12; var f = new TactileTelemetryFrame { Time = Time, LineTensionN = Math.Max(0, tension + .1f * Noise()), DragLoad = tension / 60 }; if (touch != null) f = touch(t, f);
                float hit = f.BiteImpulse * 900 + f.ContactImpulse * 260; shakeV += -hit - (2 * .12f * 380 * shakeV + 380f * 380 * shake) * dt; shake += shakeV * dt; f.RodTipAccel = new float3(f.RodTipAccel.x, f.RodTipAccel.y - 9.81f + Math.Clamp(-380f * 380 * shake, -60, 60) * .3f, f.RodTipAccel.z); World.TouchFrames.Post(f); Module.Step(SimLoops.Micro, Time, dt); EachMicro();
            }
            Time = from + n * (double)dt;
        }
        public void Fish(uint id, SenseChannel s, TraceReason r, float signal, float limit, float3 where, uint angler = 1) { float3 l = World.Lure.Position; float x = l.x - where.x, y = l.y - where.y, z = l.z - where.z; World.Traces.Post(new FishDiagnosticTrace { Time = Time, FishId = id, AnglerId = angler, CastId = Cast, FishPosition = where, DistanceM = (float)Math.Sqrt(x * x + y * y + z * z), Signal = signal, Threshold = limit, Sense = s, Reason = r }); }
        public void Home(float seconds = .5f) { World.Lure.CastOpen = 0; World.Lure.InWater = 0; World.Lure.Position = new float3(0, 2, 0); int n = (int)(seconds * 60); for (int i = 0; i < n; i++) { Module.Step(SimLoops.Meso, Time, 1 / 60f); for (int k = 0; k < 4; k++) { World.TouchFrames.Post(new TactileTelemetryFrame { Time = Time, RodTipAccel = new float3(0, -9.81f, 0) }); Module.Step(SimLoops.Micro, Time, 1 / 240f); EachMicro(); Time += 1 / 240.0; } } }

        TactileTelemetryFrame Drag(float t, TactileTelemetryFrame f, SubstrateId s, float push) { f.Substrate = s; f.ContactImpulse = push / SimRates.MicroHz * (1 + .3f * Noise()); return f; }
        public void Drift()
        {
            Cast++; Run(10.4f, 2.0f, t => new float3(.5f * t * .3f, 1 - t * 2.1f, 0), (t, f) => { f.DragRpm = 0; return f; });
            Run(.5f, .8f, t => new float3(1.6f, -20.9f, 0), (t, f) => { if (t < .006f) { f.Substrate = SubstrateId.ArtificialReef; f.ContactImpulse = .22f; } return f; });
            Run(6, 6, t => new float3(1.6f + .3f * t, -20.9f, 0), (t, f) => Drag(t, f, SubstrateId.ArtificialReef, 3)); Fish(31, SenseChannel.Hearing, TraceReason.BelowThreshold, 88, 94, new float3(11, -20.8f, 1));
            Run(6, 6, t => new float3(3.4f + .3f * t, -20.9f, 0), (t, f) => Drag(t, f, SubstrateId.Gravel, 3)); Fish(42, SenseChannel.Smell, TraceReason.Detected, .11f, .05f, new float3(8.6f, -20.95f, .4f));
            Run(3, 6, t => new float3(5.2f + .3f * t, -20.9f, 0), (t, f) => Drag(t, f, SubstrateId.Sand, 3)); Fish(42, SenseChannel.LateralLine, TraceReason.Approached, .4f, .2f, new float3(7.1f, -20.95f, .2f)); Fish(17, SenseChannel.Sight, TraceReason.Detected, .25f, .1f, new float3(7.6f, -20.8f, -.9f));
            Run(1.2f, 6, t => new float3(6.1f + .3f * t, -20.9f, 0), (t, f) => Drag(t, f, SubstrateId.Sand, 3)); Fish(17, SenseChannel.Sight, TraceReason.LineSeen, .31f, .2f, new float3(7.0f, -20.8f, -.4f)); Fish(42, SenseChannel.Taste, TraceReason.Took, .8f, .3f, new float3(6.5f, -20.9f, 0));
            Run(.25f, .2f, t => new float3(6.46f, -20.9f, 0), (t, f) => { f.LineTensionN = .3f; tension = .3f; return f; });
            Run(1.15f, 5, t => new float3(6.46f, -20.9f, 0), (t, f) => { if (t < .005f) f.BiteImpulse = .035f; else if (t is > .16f and < .165f) f.BiteImpulse = .06f; return f; }); Fish(42, SenseChannel.Touch, TraceReason.Spat, 6.5f, 5, new float3(6.5f, -20.9f, 0));
            Run(5, 6, t => new float3(6.5f + .3f * t, -20.9f, 0), (t, f) => Drag(t, f, SubstrateId.Sand, 3)); Fish(8, SenseChannel.Sight, TraceReason.Detected, .3f, .1f, new float3(9.2f, -20.9f, .3f)); Run(1, 6, t => new float3(8 + .3f * t, -20.9f, 0)); Fish(8, SenseChannel.Taste, TraceReason.Took, .9f, .3f, new float3(8.3f, -20.9f, 0));
            Run(.8f, 5, t => new float3(8.3f, -20.9f, 0), (t, f) => { if (t < .005f) f.BiteImpulse = .09f; return f; }); Fish(8, SenseChannel.Touch, TraceReason.Hooked, 22, 9, new float3(8.3f, -20.9f, 0));
            Run(5, 42, t => new float3(8.3f + 1.4f * t, -20.5f, .5f * t), (t, f) => { float beat = (float)Math.Sin(t * 2 * Math.PI * 5); f.LineTensionN += 9 * beat; f.RodTipAccel = new float3(6 * beat, 12 * beat, 0); f.DragLoad = 1; f.DragRpm = 420 * Math.Clamp(t, 0, 1) * (.75f + .25f * beat); return f; });
            Run(12, 25, t => new float3(15.3f * (1 - t / 12.2f), -20.5f + 20.3f * t / 12, 2.5f * (1 - t / 12.2f)), (t, f) => { float beat = (float)Math.Sin(t * 2 * Math.PI * 4); f.LineTensionN += 5 * beat; f.RodTipAccel = new float3(0, 7 * beat, 0); f.DragLoad = .5f; return f; }); Home(1);
        }
    }
}
