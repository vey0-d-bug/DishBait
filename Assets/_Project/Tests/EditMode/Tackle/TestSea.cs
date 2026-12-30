using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Tackle.Tests
{
    public sealed class Log<T> : IEventSink<T> where T : unmanaged { public readonly List<T> All = new List<T>(); public void Post(in T e) => All.Add(e); }

    /// <summary>A plain sea with known numbers: flat or sloping bottom, a current that is the same everywhere or slower near the bottom, and optionally one steel box.</summary>
    public sealed class TestSea : ITackleContext, IWaterField, ISurfaceField, ISolidField, IAnglerSource
    {
        public float DepthM = 25, Slope; public float3 Flow, Wind; public float WaveHeight; public SubstrateId Bottom = SubstrateId.Sand; public float3 BoxCentre, BoxHalf; public uint World = 1, Me; public List<AnglerSeat> Seats = new List<AnglerSeat>();
        public AnglerControlInput Input = new AnglerControlInput { RodButt = new float3(0, 2, 0), RodRotation = Raised(35), DragSetting = 0.3f }; public IHookedFishBody Fish; public Func<float3, float3> FlowAt;
        public readonly Log<AcousticImpulseEvent> SoundLog = new Log<AcousticImpulseEvent>(); public readonly Log<OdorPuffEmit> OdorLog = new Log<OdorPuffEmit>(); public readonly Log<TactileTelemetryFrame> TouchLog = new Log<TactileTelemetryFrame>();
        /// <summary>A rod pointing north, this many degrees above level.</summary>
        public static quaternion Raised(float degrees) => quaternion.RotateX(-math.radians(degrees));

        public WeatherSample Weather => new WeatherSample { Wind = Wind, AirTempC = 22 };
        public ISolidField Solids => this; public int CopyBoats(Span<BoatState> into) => 0; public IWaterField Water => this; public ISurfaceField Surface => this; public WorldSession Session => new WorldSession { WorldNumber = World, LocalPlayer = Me }; public IAnglerSource Anglers => this;
        public bool TryGetInput(uint a, out AnglerControlInput i) { i = Input; return true; }
        public bool TryGetHookedFish(uint a, out IHookedFishBody f) { f = Fish; return f != null; }
        public IEventSink<AcousticImpulseEvent> Sounds => SoundLog; public IEventSink<OdorPuffEmit> Odors => OdorLog; public IEventSink<TactileTelemetryFrame> Touch => TouchLog;
        public int CopySeats(Span<AnglerSeat> into) { for (int i = 0; i < Seats.Count; i++) into[i] = Seats[i]; return Seats.Count; }
        public bool TryGetPose(uint a, out AnglerPose p) { p = default; return false; }
        public WaterGpuConstants Constants => default;
        public WaterColumnSample Sample(float3 p) => new WaterColumnSample { Depth = DepthM - Slope * p.x, Flow = FlowAt?.Invoke(p) ?? Flow, Substrate = Bottom, SalinityPpt = 31, TempC = 14 };
        public void Sample(ReadOnlySpan<float3> p, Span<WaterColumnSample> into) { for (int i = 0; i < p.Length; i++) into[i] = Sample(p[i]); }
        public SurfaceSample Sample(float x, float z, double t) => new SurfaceSample { Height = WaveHeight * (float)Math.Sin(t * 1.0), Normal = new float3(0, 1, 0) };
        SolidSample ISolidField.Sample(float3 p)
        {
            float3 d = p - BoxCentre, q = math.abs(d) - BoxHalf; float outside = math.length(math.max(q, 0)), inside = math.min(0, math.cmax(q)); float3 n = outside > 1e-6f ? math.normalize(math.max(q, 0) * math.sign(d)) : q.x > q.y && q.x > q.z ? new float3(math.sign(d.x), 0, 0) : q.y > q.z ? new float3(0, math.sign(d.y), 0) : new float3(0, 0, math.sign(d.z));
            return new SolidSample { Distance = BoxHalf.x > 0 ? math.min(10, outside + inside) : 10, Normal = n, Substrate = SubstrateId.ArtificialReef };
        }
        void ISolidField.Sample(ReadOnlySpan<float3> p, Span<SolidSample> into) { for (int i = 0; i < p.Length; i++) into[i] = ((ISolidField)this).Sample(p[i]); }

        /// <summary>Calls the module the way the game's scheduler does: 60 ticks a second, four micro steps in each.</summary>
        public double Now; int tick;
        public void Run(TackleModule m, double seconds, Action<double> each = null)
        {
            int ticks = (int)Math.Round(seconds * SimRates.MesoHz); float micro = 1f / SimRates.MicroHz;
            for (int t = 0; t < ticks; t++, tick++)
            {
                if (tick % 6 == 0) m.Step(SimLoops.Odor, Now, 0.1f); m.Step(SimLoops.Meso, Now, 1f / SimRates.MesoHz);
                for (int s = 0; s < SimRates.MicroPerMeso; s++) { m.Step(SimLoops.Micro, Now, micro); Now += 1.0 / SimRates.MicroHz; }
                m.Step(SimLoops.Frame, Now, 1f / SimRates.MesoHz); each?.Invoke(Now);
            }
        }
        /// <summary>One rod with its rig on the bottom and the spool engaged.</summary>
        public TackleSim Drop(TackleModule m, TackleSetup setup = null, double limit = 60, bool light = false)
        {
            m.Equip(1, setup ?? TackleSetup.JerseyDrift(), light); Run(m, 0.5); var rod = m.Find(1); Input.FreeSpool = 1; double end = Now + limit; while (!rod.OnBottom && Now < end) { Run(m, 1.0 / 60); } Input.ThumbPressure = 1; Run(m, 0.05); Input.ThumbPressure = 0; Input.FreeSpool = 0; Run(m, 0.5); return rod;
        }
    }

    /// <summary>The stand-in fish of ADR-001: a body with mass and drag that pulls with a set force. It decides nothing.</summary>
    public sealed class PullingFish : IHookedFishBody
    {
        public float3 Position, Velocity, Thrust; public float Kg = 2; public HookContact Contact = HookContact.Hooked; public float Bed = -1000; public TackleToFish Last; public int Steps; public double Clock; public Func<double, float3> Pulls;
        /// <summary>Steel the fish cannot swim through. It keeps 3 cm off.</summary>
        public ISolidField Wall;
        public FishToTackle StepMicro(in TackleToFish pull, float dt)
        {
            Steps++; Clock += dt; Last = pull; if (Pulls != null) Thrust = Pulls(Clock); float area = 0.0072f * math.pow(Kg, 2f / 3f); float3 f = Thrust + pull.LineDirection * pull.LineTensionN - Velocity * (0.5f * 1025 * area * math.length(Velocity) + 1.5f);
            Velocity += f / (Kg * 1.2f) * dt; Position += Velocity * dt; if (Position.y < Bed) { Position.y = Bed; Velocity.y = math.max(0, Velocity.y); }
            if (Wall != null) { var s = Wall.Sample(Position); if (s.Distance < 0.03f) { Position += s.Normal * (0.03f - s.Distance); Velocity -= s.Normal * math.min(0, math.dot(Velocity, s.Normal)); } }
            return new FishToTackle { Time = pull.Time, FishId = 7, AnglerId = pull.AnglerId, ThrustN = Thrust, HookHoldIntegrity = 1, MouthPosition = Position, MouthVelocity = Velocity, MassKg = Kg, Contact = Contact };
        }
    }
}
