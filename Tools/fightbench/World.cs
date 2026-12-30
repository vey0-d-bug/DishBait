using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using System.Linq; using Leviathan.Contracts; using Leviathan.Core; using Leviathan.FishSim; using Leviathan.Water; using Leviathan.Tackle; using Leviathan.Landing; using Unity.Mathematics; using UnityEngine;

public sealed class Bus<T> : IEventStream<T>, IEventSink<T> where T : unmanaged
{
    public readonly List<T> All = new(); public void Post(in T e) => All.Add(e);
    public int Read(ref long c, Span<T> into, out int missed) { missed = 0; int n = Math.Max(0, Math.Min(into.Length, (int)(All.Count - c))); for (int i = 0; i < n; i++) into[i] = All[(int)c + i]; c += n; return n; }
}
public sealed class Bait
{
    public uint Angler = 1; public Func<double, float3> Path; public RigDescriptor Rig; public float Wobble = 1.2f, LineSeen = .15f; public bool Smells; public uint Cast = 1;
    public static RigDescriptor Squid(uint id) => new RigDescriptor { RigId = id, LengthM = .12f, SilhouetteAreaM2 = .12f * .028f, MassKg = .02f, SinkerMassKg = .17f, LeaderDiameterMm = .5f, Reflectance = new float3(.7f, .7f, .65f), Scent = CompoundProfile.Squid, Feel = MouthFeel.NaturalBait };
}
/// <summary>The real reef: thread 01's water, sea bed and wrecks under thread 03's fish. Nothing here is a stand-in except the bait, which moves on a given path.</summary>
public sealed class Sea : IFishContext, IWaterContext, ISkySource, ITackleContext, IAnglerSource, ILandingContext
{
    static readonly string Res = Environment.GetEnvironmentVariable("REEF") + "/Assets/_Project/Resources/Water/"; static Bathymetry bed; static FlowField flow; static BottomMap bottom;
    public static Bathymetry Bed => bed ??= Bathymetry.Load(Environment.GetEnvironmentVariable("HEIGHTS"));
    public readonly ReefWater W; public readonly FishModule Fish; public double Now, ClockRate = 30; public long Tick; public uint World = 1; public readonly List<Bait> Baits = new(); public readonly List<AnglerPresence> People = new(); public readonly List<BoatState> Boats = new();
    public readonly Bus<AcousticImpulseEvent> Noise = new(); public readonly Bus<OdorPuffEmit> Mail = new(); public readonly Bus<FishDiagnosticTrace> Said = new();
    public double ClockSeconds { get; set; } public WeatherState Weather2; WeatherState ISkySource.Weather => Weather2;
    public Counting Count; readonly bool counted;
    public Sea(double hour = 9, WeatherPreset p = WeatherPreset.ClearDay, uint seed = 7, bool counted = false)
    {
        ClockSeconds = hour * 3600; Weather2 = WeatherState.Of(p); flow ??= FlowField.Load(File.ReadAllBytes(Res + "jersey_flow.bytes")); bottom ??= BottomMap.Load(File.ReadAllBytes(Res + "jersey_bottom.bytes"));
        W = new ReefWater(this, this, Bed, flow, bottom, seed); this.counted = counted; Count = new Counting { W = W }; Fish = new FishModule(this); Rods = new TackleModule(this); Net = new LandingModule(this, Rods, Fish);
    }
    public WeatherSample Weather => W.Weather; public IWaterField Water => counted ? Count : W; public ISurfaceField Surface => W; public IOpticalField Optics => counted ? Count : W; public IOdorField Odor => counted ? Count : W; public ISolidField Solids => counted ? Count : W; public ITackleReadout Tackle => Rods;
    public WorldSession Session => new WorldSession { WorldNumber = World, LocalPlayer = Me };
    IEventStream<AcousticImpulseEvent> IFishContext.Sounds => Noise; IEventSink<AcousticImpulseEvent> IWaterContext.Sounds => Noise; IEventSink<OdorPuffEmit> IFishContext.Odors => Mail; IEventStream<OdorPuffEmit> IWaterContext.Odors => Mail; IEventSink<FishDiagnosticTrace> IFishContext.Trace => Said;
    public int CopyAnglers(Span<AnglerPresence> into) { int n = Math.Min(into.Length, People.Count); for (int i = 0; i < n; i++) into[i] = People[i]; return n; }
    public int CopyBoats(Span<BoatState> into) { int n = Math.Min(into.Length, Boats.Count); for (int i = 0; i < n; i++) into[i] = Boats[i]; return n; }
    public TackleModule Rods; public readonly Dictionary<uint, AnglerControlInput> Hands = new(); public bool Mute;
    sealed class Drop<T> : IEventSink<T> where T : unmanaged { public void Post(in T e) { } } readonly Drop<TactileTelemetryFrame> touch = new();
    bool ITackleContext.TryGetInput(uint a, out AnglerControlInput i) => Hands.TryGetValue(a, out i); bool ITackleContext.TryGetHookedFish(uint a, out IHookedFishBody f) => Fish.TryGetHookedFish(a, out f);
    IEventSink<AcousticImpulseEvent> ITackleContext.Sounds => Noise; IEventSink<OdorPuffEmit> ITackleContext.Odors => Mail; IEventSink<TactileTelemetryFrame> ITackleContext.Touch => touch; IAnglerSource ITackleContext.Anglers => this;
    public LandingModule Net; public readonly List<AnglerSeat> Seats = new(); public readonly Dictionary<uint, NetInput> Nets = new(); public uint Me; readonly List<double> netEach = new(); public double Net99() { netEach.Sort(); return netEach.Count == 0 ? 0 : netEach[(int)(netEach.Count * .99)]; } public double NetMs, WorstNet; public IAnglerSource Anglers => this; public bool Hulled;
#if HULL
    public bool TryGetHull(uint boat, out HullShape h) { h = new HullShape { Length = 9.6f, Beam = 3f, Gunwale = 1.3f, Keel = -.45f }; return Hulled; }
#endif
    public bool TryGetNetInput(uint a, out NetInput i) => Nets.TryGetValue(a, out i); public int CopySeats(Span<AnglerSeat> into) { int n = Math.Min(into.Length, Seats.Count); for (int i = 0; i < n; i++) into[i] = Seats[i]; return n; } bool IAnglerSource.TryGetPose(uint a, out AnglerPose p) { p = default; return false; }
    public double WaterMs, FishMs, WorstFish, WorstWater, WorstBoth; public long Ticks; public readonly List<double> Each = new(); public Action Before;
    public void ResetClocks() { WaterMs = FishMs = WorstFish = WorstWater = WorstBoth = 0; Ticks = 0; Each.Clear(); }
    public double RodMs, WorstRod; public readonly List<double> RodEach = new(), SenseEach = new(), FishEach = new();
    /// <summary>One 60 Hz tick after another, in the order of the contracts: water, rods, fish.</summary>
    public void Run(double seconds, Func<bool> until = null)
    {
        const float dt = 1 / 60f; long end = Tick + (long)Math.Round(seconds * 60); double Ms(long a) => (Stopwatch.GetTimestamp() - a) * 1000.0 / Stopwatch.Frequency;
        for (; Tick < end; Tick++)
        {
            Now = Tick / 60.0; ClockSeconds += ClockRate / 60; Before?.Invoke(); double w = 0, f = 0, r = 0; long t;
            if (Tick % 60 == 0) { t = Stopwatch.GetTimestamp(); W.Step(SimLoops.Macro, Now, 1); w += Ms(t); t = Stopwatch.GetTimestamp(); Fish.Step(SimLoops.Macro, Now, 1); f += Ms(t); }
            if (Tick % 6 == 0) { t = Stopwatch.GetTimestamp(); W.Step(SimLoops.Odor, Now, .1f); w += Ms(t); t = Stopwatch.GetTimestamp(); Rods.Step(SimLoops.Odor, Now, .1f); r += Ms(t); }
            t = Stopwatch.GetTimestamp(); W.Step(SimLoops.Meso, Now, dt); w += Ms(t); t = Stopwatch.GetTimestamp(); Rods.Step(SimLoops.Meso, Now, dt); { double q = Ms(t); r += q; SenseEach.Add(q); } t = Stopwatch.GetTimestamp(); Fish.Step(SimLoops.Meso, Now, dt); f += Ms(t); t = Stopwatch.GetTimestamp(); Net.Step(SimLoops.Meso, Now, dt); { double q = Ms(t); NetMs += q; if (Ticks > 600) netEach.Add(q); }
            for (int m = 0; m < 4; m++) { double at = Now + m / 240.0; Pose?.Invoke(at); t = Stopwatch.GetTimestamp(); Rods.Step(SimLoops.Micro, at, 1 / 240f); r += Ms(t); Micro?.Invoke(at); }
            Rods.Step(SimLoops.Frame, Now, dt); Fish.Step(SimLoops.Frame, Now, dt); After?.Invoke(); Each.Add(w + f + r); RodEach.Add(r); FishEach.Add(f); WaterMs += w; Ticks++;
            if (until != null && until()) { Tick++; return; }
        }
    }
    public Action<double> Pose, Micro;
    public Action After; readonly FishAgentState[] seen = new FishAgentState[4096];
    public Span<FishAgentState> Agents() => seen.AsSpan(0, Fish.CopyAgents(seen));
    public bool Heard(TraceReason r) { foreach (var s in Said.All) if (s.Reason == r) return true; return false; }
    public FishCore Core(uint id) { var b = new byte[FishModule.PacketBytes]; Fish.Pack(id, 0, b); return FishModule.Peek(b); }
    public string Story(int most = 30) => string.Join("\n", Said.All.Take(most).Select(t => $"   {t.Time,7:F2} s fish {t.FishId} {t.Reason,-14} by {t.Sense,-11} signal {t.Signal:G3} needs {t.Threshold:G3} at {t.DistanceM:F2} m, {t.Activity}"));
    public uint Hungry(FishSpecies kind, float kg, float3 at) { for (uint seed = 1; seed < 5000; seed++) { uint id = Fish.Add(kind, kg, at, seed); var c = Core(id); if (c.Full < .35f && c.Boldness > .45f) return id; Fish.Remove(id); } throw new Exception("none"); }
}
public sealed class Counting : IWaterField, IOpticalField, IOdorField, ISolidField
{
    public ReefWater W; public long Waters, Sights, Smells, Touches;
    public WaterGpuConstants Constants => W.Constants; public WaterColumnSample Sample(float3 p) { Waters++; return W.Sample(p); } public void Sample(ReadOnlySpan<float3> p, Span<WaterColumnSample> i) { Waters += p.Length; W.Sample(p, i); }
    public OpticalSample Query(float3 s, float3 d) { Sights++; return W.Query(s, d); } OdorSample IOdorField.Sample(float3 p) { Smells++; return ((IOdorField)W).Sample(p); }
    SolidSample ISolidField.Sample(float3 p) { Touches++; return ((ISolidField)W).Sample(p); } void ISolidField.Sample(ReadOnlySpan<float3> p, Span<SolidSample> i) { Touches += p.Length; ((ISolidField)W).Sample(p, i); }
}
