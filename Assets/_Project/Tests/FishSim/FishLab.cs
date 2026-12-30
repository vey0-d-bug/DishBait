using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.FishSim;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    public sealed class Stream<T> : IEventStream<T> where T : unmanaged
    {
        public readonly List<T> All = new List<T>(); public void Post(in T e) => All.Add(e);
        public int Read(ref long cursor, Span<T> into, out int missed) { missed = 0; int n = (int)math.min(into.Length, (int)(All.Count - cursor)); for (int i = 0; i < n; i++) into[i] = All[(int)cursor + i]; cursor += n; return n; }
    }

    /// <summary>A bait that a test moves by hand.</summary>
    public sealed class Bait
    {
        public uint Angler = 1, Cast = 1; public Func<double, float3> Path; public RigDescriptor Rig; public float Wobble, Flash, LineSeen; public bool InWater = true, CastOpen = true, Smells; public double SmellFrom;
        public float3 At(double t) => Path(t); public float3 Speed(double t) => (Path(t + 0.01) - Path(t - 0.01)) / 0.02f;
        public static RigDescriptor Squid(uint id = 1, float length = 0.12f) => new RigDescriptor { RigId = id, LengthM = length, SilhouetteAreaM2 = length * 0.028f, MassKg = 0.02f, SinkerMassKg = 0.17f, LeaderDiameterMm = 0.5f, Reflectance = new float3(0.7f, 0.7f, 0.65f), Scent = CompoundProfile.Squid, Feel = MouthFeel.NaturalBait };
        public static RigDescriptor Hard(uint id = 1) => new RigDescriptor { RigId = id, LengthM = 0.12f, SilhouetteAreaM2 = 0.0034f, MassKg = 0.03f, SinkerMassKg = 0f, LeaderDiameterMm = 0.5f, Reflectance = new float3(0.7f, 0.7f, 0.7f), Scent = CompoundProfile.None, Feel = MouthFeel.HardLure };
    }

    /// <summary>
    /// A small sea to test fish in: a sand bottom, a tide that is slower near the bottom, green coastal water, solid wrecks that block sight, and scent as real drifting puffs.
    /// It plays the parts of workstreams 01, 02 and 05 until those exist.
    /// </summary>
    public sealed class FishLab : IFishContext, IWaterField, IOpticalField, IOdorField, ISurfaceField, ISolidField, ITackleReadout
    {
        public float DepthM = 24, Tide = 0.35f, Murk = 1f, Temp = 17, Oxygen = 7, Lux = 60000, Eddies = 0.03f; public uint World = 1, Player; public WeatherSample Sky = new WeatherSample { SunDirection = math.normalize(new float3(0.3f, -1, 0.2f)), Cloud = 0.2f, Wind = new float3(3, 0, 0) };
        public readonly List<(float3 Centre, float3 Half)> Wrecks = new List<(float3, float3)>(); public readonly List<Bait> Baits = new List<Bait>(); public readonly List<AnglerPresence> People = new List<AnglerPresence>(); public readonly List<BoatState> Boats = new List<BoatState>();
        public readonly Stream<AcousticImpulseEvent> SoundLog = new Stream<AcousticImpulseEvent>(); public readonly Stream<OdorPuffEmit> OdorLog = new Stream<OdorPuffEmit>(); public readonly Stream<FishDiagnosticTrace> Said = new Stream<FishDiagnosticTrace>();
        public readonly FishModule Fish; public double Now; int tick; public readonly Dictionary<uint, Line> Lines = new Dictionary<uint, Line>(); public int OpticsAsked, OdorAsked;
        struct Puff { public float3 P; public float Size, Amount, Decay, Swirl; public CompoundProfile What; } readonly List<Puff> puffs = new List<Puff>(); int odorSeen;

        /// <summary>A stand-in for the angler: a spring for a line, a drag, and a strike at a set moment.</summary>
        public sealed class Line { public float3 RodTip; public double StrikeAt = double.MaxValue; public float StrikeN = 20, DragN = 25, Rest = 0.2f, Out, Reel; public float Tension, Slack, Belly; /* N: the river dragging on the line keeps this much on it, whatever the angler does */ public FishToTackle Last; public bool SlackLine; public readonly List<HookContact> Seen = new List<HookContact>(); public float MaxThrust, MaxSpeed; /// <summary>A real rod in place of the spring: gets the time and what the fish did last, gives what the line does to it.</summary>
            public Func<double, FishToTackle, TackleToFish> Rod; }

        public FishLab() { Fish = new FishModule(this); }
        static readonly float3 A = new float3(0.32f, 0.08f, 0.10f), B = new float3(0.22f, 0.25f, 0.28f);
        /// <summary>Cloudiness of New Jersey reef water, NTU, or 0 for the plain test water. The formulas are those of WaterClarity in workstream 01, for summer: 1.1 on a dry day, 3.3 on a murky one.</summary>
        public float JerseyNtu;
        float3 JerseyA { get { float Band(float nm, float pure, float algae) => pure + algae * math.pow(2.5f, 0.65f) + 0.12f * math.exp(-0.0165f * (nm - 440)) + 0.035f * JerseyNtu * math.exp(-0.011f * (nm - 440)); return new float3(Band(620, 0.2755f, 0.009f), Band(530, 0.0434f, 0.011f), Band(450, 0.0092f, 0.036f)); } }
        float3 JerseyB { get { float Band(float nm) => 0.55f * JerseyNtu * math.pow(550f / nm, 0.6f) + 0.0019f * math.pow(550f / nm, 4.32f); return new float3(Band(620), Band(530), Band(450)); } }
        float3 LightShare => JerseyNtu > 0 ? new float3(0.40f, 0.56f, 0.04f) : new float3(1, 1, 1) / 3f;
        public WaterGpuConstants Constants => new WaterGpuConstants { AbsorptionPerMetre = JerseyNtu > 0 ? JerseyA : A * (0.6f + 0.4f * Murk), ScatteringPerMetre = JerseyNtu > 0 ? JerseyB : B * Murk, PhaseG = 0.92f, SurfaceTempC = Temp, DeepTempC = Temp, ThermoclineDepth = 12, ThermoclineWidth = 5, SalinityPpt = 31, TurbidityNtu = 2 * Murk, SunDirection = Sky.SunDirection, SurfaceLux = Lux, FlowScale = 1 };
        bool InWreck(float x, float z) { foreach (var w in Wrecks) if (math.abs(x - w.Centre.x) < w.Half.x && math.abs(z - w.Centre.z) < w.Half.z) return true; return false; }
        /// <summary>Set it for a river or a pool: depth, flow and turbulence at a point. Null = the flat sea.</summary>
        public Func<float3, (float Depth, float3 Flow, float Turbulence)> Shape;
        public WaterColumnSample Sample(float3 p) { if (Shape != null) { var r = Shape(p); return new WaterColumnSample { Depth = r.Depth, Flow = r.Flow, Turbulence = r.Turbulence, TempC = Temp, DissolvedOxygenMgL = Oxygen, Substrate = SubstrateId.Gravel }; } float up = math.max(0.02f, p.y + DepthM); return new WaterColumnSample { Depth = DepthM, Flow = new float3(Tide * math.min(1f, math.pow(up / 3f, 0.25f)), 0, 0), Turbulence = Eddies, TempC = Temp, DissolvedOxygenMgL = Oxygen, SalinityPpt = 31, TurbidityNtu = 2 * Murk, Substrate = InWreck(p.x, p.z) ? SubstrateId.ArtificialReef : SubstrateId.Sand }; }
        public void Sample(ReadOnlySpan<float3> pos, Span<WaterColumnSample> into) { for (int i = 0; i < pos.Length; i++) into[i] = Sample(pos[i]); }
        /// <summary>The farthest that any fish has felt for a wall, in its own lengths from its middle. Only counted while Watch is on.</summary>
        public float FarthestFelt; public bool Watch;
        SolidSample ISolidField.Sample(float3 p)
        {
            if (Watch) { float near = float.MaxValue; Span<FishAgentState> all = stackalloc FishAgentState[64]; for (int i = 0, n = Fish.CopyAgents(all); i < n; i++) near = math.min(near, math.distance(all[i].Position, p) / all[i].LengthM); FarthestFelt = math.max(FarthestFelt, near); }
            var best = new SolidSample { Distance = 10, Normal = new float3(0, 1, 0) };
            foreach (var w in Wrecks)
            {
                float3 o = p - w.Centre, q = math.abs(o) - w.Half, side = new float3(o.x < 0 ? -1 : 1, o.y < 0 ? -1 : 1, o.z < 0 ? -1 : 1), far = math.max(q, new float3(0, 0, 0)); float outside = math.length(far), inside = math.max(q.x, math.max(q.y, q.z)), d = outside + math.min(0f, inside); if (d >= best.Distance) continue;
                best = new SolidSample { Distance = d, Substrate = SubstrateId.ArtificialReef, Normal = outside > 1e-6f ? far / outside * side : inside == q.x ? new float3(side.x, 0, 0) : inside == q.y ? new float3(0, side.y, 0) : new float3(0, 0, side.z) };
            }
            return best;
        }
        void ISolidField.Sample(ReadOnlySpan<float3> pos, Span<SolidSample> into) { for (int i = 0; i < pos.Length; i++) into[i] = ((ISolidField)this).Sample(pos[i]); }
        public bool Blocked(float3 a, float3 b)
        {
            foreach (var w in Wrecks) { float3 d = b - a; float t0 = 0, t1 = 1; bool hit = true; for (int k = 0; k < 3 && hit; k++) { float o = k == 0 ? a.x - w.Centre.x : k == 1 ? a.y - w.Centre.y : a.z - w.Centre.z, v = k == 0 ? d.x : k == 1 ? d.y : d.z, h = k == 0 ? w.Half.x : k == 1 ? w.Half.y : w.Half.z; if (math.abs(v) < 1e-9f) { hit = math.abs(o) < h; continue; } float u = (-h - o) / v, s = (h - o) / v; if (u > s) { float q = u; u = s; s = q; } t0 = math.max(t0, u); t1 = math.min(t1, s); hit = t0 < t1; } if (hit) return true; }
            return false;
        }
        public OpticalSample Query(float3 s, float3 d)
        {
            OpticsAsked++; var c = Constants; float3 to = s - d; float r = math.length(to), wet = r; if (s.y > 0 && d.y < 0) wet = r * -d.y / (s.y - d.y); float3 kd = WaterFormulas.Kd(c.AbsorptionPerMetre, c.ScatteringPerMetre), down = WaterFormulas.Transmittance(kd, math.max(0, -s.y)) * LightShare * Lux;
            if (Blocked(d, s)) return new OpticalSample { DownwellingLux = down };
            bool window = s.y > 0 && math.length(to.xz) < 1.137f * to.y; return new OpticalSample { Transmittance = WaterFormulas.Transmittance(WaterFormulas.Beam(c.AbsorptionPerMetre, c.ScatteringPerMetre), wet), ContrastRatio = WaterFormulas.Contrast(c.AbsorptionPerMetre, c.ScatteringPerMetre, to.y / math.max(1e-4f, r), wet).y, SurfaceRippleFactor = 0.3f, DownwellingLux = down, InsideSnellsWindow = (byte)(window ? 1 : 0) };
        }
        public SurfaceSample Sample(float x, float z, double t) => new SurfaceSample { Normal = new float3(0, 1, 0) };
        OdorSample IOdorField.Sample(float3 p)
        {
            OdorAsked++; float sum = 0, best = 0, hits = 0; var what = CompoundProfile.None; foreach (var q in puffs) { float d2 = math.distancesq(p, q.P) / (q.Size * q.Size); if (d2 > 9) continue; float c = q.Amount * 0.02f * 0.02f * 0.02f / (q.Size * q.Size * q.Size) * math.exp(-0.5f * d2); sum += c; hits++; if (c > best) { best = c; what = q.What; } }
            return new OdorSample { Concentration = sum, FilamentHz = math.min(8, hits), FlowDirection = math.normalizesafe(Sample(p).Flow), Compound = what };
        }
        public void StepOdor(float dt)
        {
            foreach (var b in Baits) if (b.InWater && b.Smells && Now >= b.SmellFrom) OdorLog.Post(new OdorPuffEmit { Time = Now, Origin = b.At(Now), Concentration = 1, DecayRate = 0.002f, Compound = b.Rig.Scent });
            for (; odorSeen < OdorLog.All.Count; odorSeen++) { var e = OdorLog.All[odorSeen]; puffs.Add(new Puff { P = e.Origin, Size = 0.03f, Amount = e.Concentration, Decay = e.DecayRate, Swirl = odorSeen * 2.399f, What = e.Compound }); }
            for (int i = 0; i < puffs.Count; i++) { var q = puffs[i]; float s = Eddies * 0.8f, w = (float)Now * 0.35f; q.P += Sample(q.P).Flow * dt + new float3(0, math.sin(w * 1.3f + q.Swirl) * s * 0.4f, math.sin(w + q.Swirl * 0.2f) * s + math.cos(q.Swirl) * s * 0.35f) * dt; if (q.P.y < -DepthM + 0.02f) q.P.y = -DepthM + 0.02f; q.Size += 0.0022f * dt; q.Amount *= math.exp(-q.Decay * dt); puffs[i] = q; }
            puffs.RemoveAll(q => q.P.x > 80 || q.Amount < 1e-4f); if (puffs.Count > 1000) puffs.RemoveRange(0, puffs.Count - 1000);
        }

        /// <summary>Set it to put the fish in a real water module (reef or river) instead of the small test sea. Step it in Before, which runs first in every 60 Hz tick.</summary>
        public object Sea; public Action Before; public IFallingWater Falls => Sea as IFallingWater;
        public WeatherSample Weather => Sky; public IWaterField Water => Sea as IWaterField ?? this; public ISurfaceField Surface => Sea as ISurfaceField ?? this; public IOpticalField Optics => Sea as IOpticalField ?? this; public IOdorField Odor => Sea as IOdorField ?? this; public ISolidField Solids => Sea as ISolidField ?? this; /// <summary>Set it to test with real rods instead of the stand-in line.</summary>
        public ITackleReadout Rods; public ITackleReadout Tackle => Rods ?? this; public WorldSession Session => new WorldSession { WorldNumber = World, LocalPlayer = Player };
        IEventStream<AcousticImpulseEvent> IFishContext.Sounds => SoundLog; IEventSink<OdorPuffEmit> IFishContext.Odors => OdorLog; IEventSink<FishDiagnosticTrace> IFishContext.Trace => Said;
        public int CopyAnglers(Span<AnglerPresence> into) { for (int i = 0; i < People.Count; i++) into[i] = People[i]; return People.Count; }
        public int CopyBoats(Span<BoatState> into) { for (int i = 0; i < Boats.Count; i++) into[i] = Boats[i]; return Boats.Count; }
        LureTelemetryState State(Bait b) { bool held = Fish.TryGetHookedFish(b.Angler, out _) && Lines.TryGetValue(b.Angler, out _); return new LureTelemetryState { Time = Now, AnglerId = b.Angler, RigId = b.Rig.RigId, Position = held ? Lines[b.Angler].Last.MouthPosition : b.At(Now), Velocity = held ? Lines[b.Angler].Last.MouthVelocity : b.Speed(Now), Rotation = new quaternion { value = new float4(0, 0, 0, 1) }, WobbleHz = b.Wobble, FlashIntensity = b.Flash, LineVisibilityIndex = b.LineSeen, InWater = (byte)(b.InWater ? 1 : 0), CastId = b.Cast, CastOpen = (byte)(b.CastOpen ? 1 : 0) }; }
        public bool TryGetLure(uint a, out LureTelemetryState s) { foreach (var b in Baits) if (b.Angler == a) { s = State(b); return true; } s = default; return false; }
        public bool TryGetRig(uint r, out RigDescriptor d) { foreach (var b in Baits) if (b.Rig.RigId == r) { d = b.Rig; return true; } d = default; return false; }
        public int CopyLures(Span<LureTelemetryState> into) { int n = math.min(into.Length, Baits.Count); for (int i = 0; i < n; i++) into[i] = State(Baits[i]); return n; }

        /// <summary>Runs the world in the order the scheduler of the contracts prescribes.</summary>
        public void Run(double seconds, Func<bool> until = null)
        {
            for (int n = (int)(seconds * SimRates.MesoHz); n > 0; n--, tick++)
            {
                Now = tick / (double)SimRates.MesoHz; const float meso = 1f / SimRates.MesoHz; Before?.Invoke();
                if (tick % (SimRates.MesoHz / SimRates.MacroHz) == 0) Fish.Step(SimLoops.Macro, Now, 1f / SimRates.MacroHz); if (tick % (SimRates.MesoHz / SimRates.OdorHz) == 0) StepOdor(1f / SimRates.OdorHz);
                Fish.Step(SimLoops.Meso, Now, meso);
                for (int k = 0; k < SimRates.MicroPerMeso; k++) foreach (var l in Lines) Micro(l.Key, l.Value, Now + k / (double)SimRates.MicroHz, 1f / SimRates.MicroHz);
                if (until != null && until()) { tick++; return; }
            }
        }
        void Micro(uint angler, Line l, double t, float dt)
        {
            if (!Fish.TryGetHookedFish(angler, out var body)) { l.Out = 0; return; }
            if (l.Rod != null) { var real = l.Rod(t, l.Last); l.Tension = real.LineTensionN; l.Slack = real.SlackSeconds; l.Out = 1; l.Last = body.StepMicro(real, dt); if (l.Seen.Count == 0 || l.Seen[l.Seen.Count - 1] != l.Last.Contact) l.Seen.Add(l.Last.Contact); return; }
            float3 to = l.RodTip - l.Last.MouthPosition; float d = math.length(to); if (l.Out <= 0) { to = default; d = 0; l.Slack = 0; }
            bool struck = t >= l.StrikeAt; float stretch = l.Out > 0 ? d - l.Out : 0, pull = struck && !l.SlackLine ? math.clamp(stretch * 30f, 0, l.DragN) : l.Rest; if (l.SlackLine) pull = 0; else if (struck) pull = math.max(pull, l.Belly); l.Out = l.Out <= 0 ? 0 : struck ? math.max(1f, l.Out - l.Reel * dt) : d; if (struck && stretch * 30f > l.DragN) l.Out = d - l.DragN / 30f;
            bool hit = struck && t < l.StrikeAt + 0.35; if (hit && !l.SlackLine) pull = math.max(pull, l.StrikeN); l.Tension = pull; l.Slack = pull < 0.1f ? l.Slack + dt : 0;
            l.Last = body.StepMicro(new TackleToFish { Time = t, AnglerId = angler, LineTensionN = pull, LineDirection = math.normalizesafe(to, new float3(0, 1, 0)), HookPointForceN = pull, SlackSeconds = l.Slack }, dt); if (l.Out <= 0) l.Out = math.distance(l.RodTip, l.Last.MouthPosition);
            if (l.Seen.Count == 0 || l.Seen[l.Seen.Count - 1] != l.Last.Contact) l.Seen.Add(l.Last.Contact); if (t > l.StrikeAt + 0.5) { l.MaxThrust = math.max(l.MaxThrust, math.length(l.Last.ThrustN)); l.MaxSpeed = math.max(l.MaxSpeed, math.length(l.Last.MouthVelocity)); }
        }
        public bool Heard(TraceReason why) { foreach (var s in Said.All) if (s.Reason == why) return true; return false; }
        public FishAgentState Look(uint id) { Span<FishAgentState> all = stackalloc FishAgentState[512]; int n = Fish.CopyAgents(all); for (int i = 0; i < n; i++) if (all[i].FishId == id) return all[i]; throw new Exception("no fish " + id); }
        public string Story() { var s = new System.Text.StringBuilder(); foreach (var t in Said.All) s.Append($"\n{t.Time,7:F2} s fish {t.FishId} {t.Reason,-15} by {t.Sense,-11} signal {t.Signal:G3} needs {t.Threshold:G3} at {t.DistanceM:F2} m, {t.Activity}"); return s.ToString(); }
    }
}
