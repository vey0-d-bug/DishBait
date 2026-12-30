using System;
using System.Collections.Generic;
using System.IO;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Tackle;
using Leviathan.Water;
using Unity.Mathematics;

namespace Leviathan.TripTests
{
    sealed class Stream<T> : IEventStream<T> where T : unmanaged
    {
        public readonly List<T> All = new List<T>(); public void Post(in T e) => All.Add(e);
        public int Read(ref long cursor, Span<T> into, out int missed) { missed = 0; int n = (int)Math.Min(into.Length, All.Count - cursor); for (int i = 0; i < n; i++) into[i] = All[(int)cursor + i]; cursor += n; return n; }
    }
    sealed class Nowhere<T> : IEventSink<T> where T : unmanaged { public void Post(in T e) { } }

    /// <summary>What one trip came to.</summary>
    public struct Story { public string End; public double Take, Fight, Beaten, Strain, Slack, Far, Loose, LeastOut; public int Casts, Leaps, Runs, LastRuns; public float Hole; public List<string> Log; }

    /// <summary>
    /// The real river, one salmon at its lie, and an angler who wades, casts, lets the fly swing, waits out the take, lifts, plays the fish off the reel and leads it over a companion's net.
    /// Everything between the hands and the fish is the game's own code. The angler is a script with ordinary human limits: 0.7 m/s of wading, a turn of the rod of about 170 degrees a second, one hand on the line.
    /// </summary>
    public sealed class Trip : ITackleContext, IFishContext, ILandingContext, IWaterContext, ISkySource, IAnglerSource, IFlyHands, IDisposable
    {
        public readonly RiverWater River; public readonly Bathymetry Bed; public readonly FishModule Fish; public readonly TackleModule Drift; public readonly FlyModule Flies; public readonly LandingModule Net; public readonly FlyRod Rod;
        readonly Stream<OdorPuffEmit> odors = new Stream<OdorPuffEmit>(); readonly Stream<AcousticImpulseEvent> sounds = new Stream<AcousticImpulseEvent>(); readonly Stream<FishDiagnosticTrace> said = new Stream<FishDiagnosticTrace>(); readonly FlyCaster arms = new FlyCaster();
        double3 feet, walk; double now, up = 0.35; bool playing, laid; FlyHands wish; int tick; double3 butt, axis; HookedView seen; bool on; double took; LandedFish caught; public bool ByReel = true, Bows = true; public double Hold = 13; bool airborne, beaten, swings; byte running;

        public Trip(string resources, string bedFile, float flow)
        {
            Bed = Bathymetry.Load(bedFile); River = new RiverWater(this, this, Bed, RiverField.Load(File.ReadAllBytes(resources + "bigfalls_river.bytes")), BottomMap.Load(File.ReadAllBytes(resources + "bigfalls_bottom.bytes")), 7);
            Drift = new TackleModule(this); Flies = new FlyModule(this, this); tackle = new BothRods(Drift, Flies); Fish = new FishModule(this); Net = new LandingModule(this, Drift, Fish); Rod = Flies.Equip(1, 90, FlySetup.Salmon8()); Net.Mate(1, true); Net.Landed += f => { caught = f; Rod.Landed(); };
            River.Step(SimLoops.Macro, 0, 1); River.SetFlow(flow);
        }
        public void Dispose() { Flies.Dispose(); Drift.Dispose(); }

        double Ground(double x, double z) => Bed.HeightAt((float)x, (float)z); double Level(double x, double z) => River.Sample((float)x, (float)z, now).Height; double Deep(double x, double z) => Level(x, z) - Ground(x, z);
        double Speed(double x, double z) => math.length(River.Sample(new float3((float)x, (float)(Ground(x, z) + 0.6 * Math.Max(0, Deep(x, z))), (float)z)).Flow);
        bool CanStand(double x, double z) { double d = Deep(x, z); return d < 0.85 && d > -0.5 && d * Speed(x, z) < 0.6; } // depth times speed is what knocks a wader over; 0.6 m2/s is a careful adult's limit [E]

        // ---- where to stand and where it lies ------------------------------------------------------------------------

        /// <summary>A place to wade with a good lie 11 to 15 m down and across, and swimming water in between. Another number, another place.</summary>
        public bool Find(uint seed, out double3 stand, out double3 lie, out double3 down)
        {
            var r = new System.Random((int)seed * 7919 + 13); stand = lie = down = 0;
            for (int n = 0; n < 60000; n++)
            {
                double x = r.NextDouble() * 90 - 45, z = r.NextDouble() * 70 - 40, d = Deep(x, z); if (d < 1.0 || d > 2.4) continue; float3 low = River.Sample(new float3((float)x, (float)(Ground(x, z) + 0.2), (float)z)).Flow, top = River.Sample(new float3((float)x, (float)(Level(x, z) - 0.1), (float)z)).Flow; if (math.length(low) > 0.55 || math.length(top) < 0.5 || math.length(top) > 1.0) continue;
                double3 dir = math.normalize(new double3(top.x, 0, top.z));
                foreach (int side in new[] { 1, -1 })
                {
                    double far = 11 + 4 * r.NextDouble(), a = side * math.radians(25 + 15 * r.NextDouble()); double3 back = -(dir * math.cos(a) + math.cross(new double3(0, 1, 0), dir) * math.sin(a)); double sx = x + back.x * far, sz = z + back.z * far, sd = Deep(sx, sz); if (sd < 0.3 || sd > 0.75 || !CanStand(sx, sz)) continue;
                    bool clear = true; for (double q = 3; q < far + 2; q += 1) if (Deep(sx - back.x * q, sz - back.z * q) < 0.35) clear = false; if (!clear) continue; stand = new double3(sx, Ground(sx, sz), sz); lie = new double3(x, Ground(x, z) + 0.2, z); down = dir; return true;
                }
            }
            return false;
        }

        // ---- the hands ------------------------------------------------------------------------------------------------

        public bool TryGetHands(uint angler, double time, float h, FlySim s, out FlyHands hands)
        {
            double3 shoulder = feet + new double3(0, 1.45, 0);
            if (!playing) { arms.Step(h, s, shoulder, out butt, out axis, out var line); if (Rod.HasFish) line = new LineHand { Grip = Newtons(0.3) }; else if (swings && s.Out > 8 && math.length(s.FlyVelocity) < 0.45) line.Strip = 0.4f; /* in slow water the hand keeps the fly alive */ hands = new FlyHands { Butt = butt, Axis = axis, Line = line }; return true; }
            double3 mouth = seen.Mouth, to = mouth - feet; to.y = 0; double far = math.length(to); to = math.normalizesafe(to, new double3(0, 0, -1)); double t = time - took; bool bow = airborne && Bows, runs = running == 1, near = calm > 0.8 && s.Out < 5.5 && !press, limp = !bow && s.FlyPull < 1 && math.distance(s.Tip, mouth) < s.Out - 0.3; // line out that nothing pulls on
            double aim = t < 0.8 ? 1.2 : bow ? 0.15 : near ? Lead(far) : 1.0, rate = bow || t < 0.8 ? 6 : 3; up += math.clamp(aim - up, -rate * h, rate * h); double3 want = to * math.cos(up) + new double3(0, math.sin(up), 0), b = feet + new double3(0, 1.2, 0) + to * 0.2;
            axis = math.normalize(axis + math.normalizesafe(want - axis) * math.min(math.distance(want, axis), rate * h)); butt += math.normalizesafe(b - butt) * math.min(math.distance(b, butt), 2 * h);
            double hold = Hold * (1 - 0.4 * math.saturate((s.Out - 20) / 30)); /* a long line drags through the water by itself, so the brake is eased */ var lineHand = new LineHand { Grip = Newtons(bow ? 2 : hold), Drag = (float)(hold / s.Setup.MaxDragN) }; bool hauls = !runs && !bow && !(near && s.Out < Shortest);
            if (limp && !(near && s.Out < Shortest)) lineHand.Strip = 2f; /* the fish comes this way: long pulls by hand, as fast as an arm goes */ else if (!ByReel) lineHand.Strip = hauls ? 0.9f : 0; else if (s.OnReel) { lineHand.Grip = 0; if (bow) lineHand.Drag = (float)(2 / s.Setup.MaxDragN); lineHand.Reel = hauls ? 0.9f : 0; } else { lineHand.Reel = 1.6f; lineHand.Strip = hauls && s.TipPull < 3 ? 0.9f : 0; } // the loose line goes on the reel first, while a finger holds the fish
            if (t < 0.8 && s.TipPull < 6) { lineHand.Reel = 0; lineHand.Strip = 3f; } // the strike: rod up and a long pull with the line hand
            hands = new FlyHands { Butt = butt, Axis = axis, Line = lineHand }; return true;
        }
        /// <summary>The fly line's end is at the tip by now; more would lift the fish out. A fish that hugs the bottom gets the last bit of line taken away.</summary>
        double Shortest => under > 0.35 ? 3.0 : 4.0; double under;
        /// <summary>How far back the rod goes to bring a tired fish up to the surface, 1.4 m in front of the feet.</summary>
        double Lead(double far) => math.clamp(lead += math.clamp(2 * (far - 1.4) + 2 * math.max(0, under - 0.35), -0.6, 0.6) / SimRates.MicroHz, 1.0, 2.3); double lead = 1.2, calm; bool press;
        float Newtons(double n) => (float)(n / Rod.Line.Setup.HandN);

        // ---- one trip -------------------------------------------------------------------------------------------------

        public Story Run(uint seed, float kg, float days, bool print)
        {
            var s = new Story { End = "still on", LeastOut = 99, Log = new List<string>() }; void Say(string m) { if (print) Console.WriteLine($"  {now,5:F0} s {m}"); }
            if (!Find(seed, out feet, out var lie, out var down)) { s.End = "no place"; return s; } Hold = math.clamp(9 + 1.2 * kg, 11, 15); /* heavier fish, firmer hand, but the line's own drag in the water can add 25 N on a run, and the leader bears 55 */ Fish.Populate(FishSpecies.AtlanticSalmon, 1, new float2((float)lie.x, (float)lie.z), 0.6f, kg, kg, kg, seed, days);
            double3 to = lie - feet; to.y = 0; double far = math.length(to); to /= far; double sideways = math.cross(down, to).y < 0 ? -1 : 1; double3 Turned(double deg) { double a = math.radians(deg) * sideways; return down * math.cos(a) + math.cross(new double3(0, 1, 0), down) * math.sin(a); }
            double over = math.length(River.Sample(new float3((float)lie.x, (float)Level(lie.x, lie.z) - 0.1f, (float)lie.z)).Flow), across = math.clamp(65 - 45 * (over - 0.6), 35, 75), pace = 0; Say($"stands at ({feet.x:F0}, {feet.z:F0}) in {Deep(feet.x, feet.z):F2} m, fish at ({lie.x:F0}, {lie.z:F0}) {far:F1} m off in {Deep(lie.x, lie.z):F1} m, water over it {math.length(River.Sample(new float3((float)lie.x, (float)Level(lie.x, lie.z) - 0.1f, (float)lie.z)).Flow):F2} m/s");
            arms.Cast(far, Turned(across)); arms.Step(0, Rod.Line, feet + new double3(0, 1.45, 0), out butt, out axis, out _); Rod.Line.LayOut(butt, axis, down - new double3(0, 0.1, 0), 11, 12); double fished = 0; bool wet = false; int hold = 0; double close = 99; string closest = ""; double limit = 900;
            while (now < limit)
            {
                Step(); var line = Rod.Line; if (playing && line.Strain > 0.5) Say($"hard: leader {line.Strain:P0} fly {line.FlyPull:F0} N tip {line.TipPull:F0} hand {line.HandPull:F0} N, out {line.Out:F1} loose {line.Loose:F2} running out {line.LineSpeed:F1} m/s, fish {math.length(seen.Velocity):F1} m/s up {seen.Velocity.y:F1}, state {running}, wet {seen.Wet:F1}, rod {math.degrees(up):F0}"); if (line.Parted) { s.End = playing ? "leader broke" : "leader broke in the cast"; break; }
                if (!playing)
                {
                    if (Rod.HasFish) { if (print && hold % 6 == 0 && Fish.TryGetCatch(1, out var m)) { var q = Core(m.FishId); Say($"held {q.Held:F2} s, patience {q.Patience:F2}, in mouth {q.InMouth:F2}, depth {q.Depth:F2}, pull {line.FlyPull:F2}, out {line.Out:F1}, tip to mouth {math.distance(line.Tip, (double3)m.Mouth):F1}"); } if (hold++ == 0) { s.Take = now; Say($"takes the fly, cast {s.Casts}, line out {line.Out:F1}, pull {line.FlyPull:F2} N"); } if (hold > 54) { playing = true; took = now; up = math.asin(math.clamp(axis.y, -1, 1)); Say($"lifts, pull {line.FlyPull:F1} N, loose {line.Loose:F1} m"); } continue; }
                    if (hold > 0) { Say("spat it out"); hold = 0; s.Hole++; }
                    if (arms.Busy) { wet = swings = false; continue; } swings = wet && now - fished > 1.5; if (!wet && line.FlyWet) { wet = true; fished = now; s.Casts++; }
                    { Span<FishAgentState> all = stackalloc FishAgentState[4]; if (Fish.CopyAgents(all) > 0) { double gap = math.distance((double3)all[0].Position, line.Fly); if (gap < close) { close = gap; if (math.distance(line.Fly.xz, lie.xz) < 2.5) pace = math.length(line.FlyVelocity); var o = River.Query((float3)line.Fly, all[0].Position); float3 seat = all[0].Position; var g = Rod.Rig; var se = Senses.Sight(FishSpecies.AtlanticSalmon, seat, (float3)line.Fly, o, River.Constants, -River.Sample(seat).Depth, Senses.BottomColour(SubstrateId.Gravel), g.SilhouetteAreaM2, g.Reflectance, 0.1f, g.LeaderDiameterMm, 0.1f, true); closest = $"sight {se.Ratio:F2} line {se.LineRatio:F2} T {o.Transmittance.x:F2} {o.Transmittance.y:F2} {o.Transmittance.z:F2} lux {o.DownwellingLux.x+o.DownwellingLux.y+o.DownwellingLux.z:F0}, fly passes {gap:F1} m from the fish at {math.length(line.FlyVelocity):F2} m/s, wake {line.WakeSpeed:F2}, {now - fished:F0} s after landing, line out {line.Out:F1}; fish at ({all[0].Position.x:F0}, {all[0].Position.y:F1}, {all[0].Position.z:F0}) {all[0].Activity}, water {River.Constants.SurfaceTempC:F0} C"; } } }
                    double3 f = line.Fly - feet; f.y = 0; double angle = math.degrees(math.acos(math.clamp(math.dot(math.normalizesafe(f), down), -1, 1))); if (!wet && !arms.Busy && now - fished < 40) continue;
                    if (now - fished > 25 || now - fished > 4 && angle < 6) { Say(closest); close = 99; if (s.Casts >= 6) { s.End = "no take"; break; } double extra = (s.Casts % 4) * 0.7 - 0.7; if (pace > 0.8) across = math.max(30, across - 10); else if (pace < 0.4) across = math.min(80, across + 8); pace = 0; arms.Cast(far + extra, Turned(across)); /* a good angler sees the fly race or crawl over the spot and casts more down or more across */ }
                    continue;
                }
                on = Fish.TryGetCatch(1, out seen); if (now < took + 3 && tick % 4 == 0) Say($"strike: patience {Core(seen.FishId).Patience:F2} in mouth {Core(seen.FishId).InMouth:F2} depth {Core(seen.FishId).Depth:F2} mouth ({seen.Mouth.x:F1}, {seen.Mouth.y:F1}, {seen.Mouth.z:F1}) out {line.Out:F1} tip to mouth {math.distance(line.Tip, (double3)seen.Mouth):F1} pull {line.FlyPull:F1} tip {line.TipPull:F1} rod {math.degrees(up):F0} axis {math.degrees(math.asin(axis.y)):F0} hand {line.HandPull:F1} loose {line.Loose:F1}"); if (caught != null) { s.End = "landed"; break; } if (!on || seen.Contact != HookContact.Hooked && now > took + 2) { s.End = now < took + 2.1 ? "never hooked" : "hook out"; break; }
                var core = Core(seen.FishId); while (Fish.TryTakeSurfaceBreak(out var b)) if (b.Out) s.Leaps++; airborne = core.Running == 3 && core.Pos.y > Level(core.Pos.x, core.Pos.z) - 0.6 || seen.Wet < 0.4f && Deep(seen.Middle.x, seen.Middle.z) > 0.25; if (core.Running == 1 && running != 1) s.Runs++; running = core.Running; under = Level(seen.Mouth.x, seen.Mouth.z) - seen.Mouth.y; calm = running == 1 || running == 3 ? 0 : calm + 1.0 / SimRates.MesoHz; beaten = core.White < 0.27f && core.Running != 1; if (beaten && s.Beaten == 0) s.Beaten = now - s.Take; s.LastRuns = core.LastRuns; s.Hole = core.Tear;
                double3 way = (double3)seen.Middle - feet; way.y = 0; double off = math.length(way); s.Far = Math.Max(s.Far, off); if (now > took + 0.6) { s.Strain = Math.Max(s.Strain, line.Strain); s.Slack = Math.Max(s.Slack, Rod.Fight.Tackle.SlackSeconds); s.Loose = Math.Max(s.Loose, line.Loose); } s.LeastOut = Math.Min(s.LeastOut, line.Out);
                press = calm > 1 && (press ? under > 0.3 && off < 7 : calm > 4 && under > 0.5 && off < 3.5); // it sulks on the bottom under the rod, where the bent rod can't pull hard: back away from it with the rod low, and lift it with the line
                Walk(press ? -way / Math.Max(0.1, off) : off > 9 ? way / off : calm > 0.8 && off > 1.8 && off < 10 ? way / off : 0); s.Fight = now - s.Take; if (tick % 300 == 0) Say($"{s.Fight,4:F0} s of fight: {off:F1} m off at ({seen.Middle.x:F0}, {seen.Middle.z:F0}) in {Deep(seen.Middle.x, seen.Middle.z):F1} m, line out {line.Out:F1}, loose {line.Loose:F1}, pull {line.FlyPull:F1} N, state {core.Running}, white {core.White:F2}, hole {core.Tear:F2}, rod {math.degrees(up):F0} deg, mouth {under:F1} under, net {(Net.TryGetNet(1, out var v) ? v.FishInside ? "full" : "out" : "in")}, angler in {Deep(feet.x, feet.z):F2} m");
            }
            foreach (var t in said.All) if (print) Console.WriteLine($"   told {t.Time:F1}: {t.Reason} by {t.Sense} {t.Signal:F2}/{t.Threshold:F2}");
            return s;
        }
        readonly byte[] packet = new byte[FishModule.PacketBytes]; FishCore Core(uint id) { Fish.Pack(id, 0, packet); return FishModule.Peek(packet); }

        /// <summary>Wades towards the fish when it gets far away, round what is too deep or too strong to stand in.</summary>
        void Walk(double3 way)
        {
            walk = 0; if (math.lengthsq(way) < 0.5) return; foreach (double a in new[] { 0, 0.6, -0.6, 1.2, -1.2 }) { double3 d = way * math.cos(a) + math.cross(new double3(0, 1, 0), way) * math.sin(a), p = feet + d * (0.7 / SimRates.MesoHz), look = feet + d * 0.5; if (!CanStand(look.x, look.z) || Math.Abs(Ground(look.x, look.z) - feet.y) > 0.6) continue; walk = d * 0.7; feet = new double3(p.x, Ground(p.x, p.z), p.z); return; }
        }

        /// <summary>Water, tackle, fish, landing, then four fine steps: the order of the game.</summary>
        void Step()
        {
            const float meso = 1f / SimRates.MesoHz, micro = 1f / SimRates.MicroHz; now = tick / (double)SimRates.MesoHz; if (tick % (SimRates.MesoHz / SimRates.MacroHz) == 0) Fish.Step(SimLoops.Macro, now, 1f / SimRates.MacroHz); if (tick % (SimRates.MesoHz / SimRates.OdorHz) == 0) River.Step(SimLoops.Odor, now, 1f / SimRates.OdorHz);
            River.Step(SimLoops.Meso, now, meso); Flies.Step(SimLoops.Meso, now, meso); Fish.Step(SimLoops.Meso, now, meso); Net.Step(SimLoops.Meso, now, meso); for (int k = 0; k < SimRates.MicroPerMeso; k++) Flies.Step(SimLoops.Micro, now + k / (double)SimRates.MicroHz, micro); tick++;
        }

        // ---- the world, as the game would hand it out -----------------------------------------------------------------

        readonly ITackleReadout tackle; public double ClockSeconds => 8 * 3600 + now; WeatherState ISkySource.Weather => WeatherState.Of(WeatherPreset.ClearDay); public WeatherSample Weather => River.Weather; public IWaterField Water => River; public ISurfaceField Surface => River; public IOpticalField Optics => River; public IOdorField Odor => River; public ISolidField Solids => River; public ITackleReadout Tackle => tackle; public IAnglerSource Anglers => this;
        public WorldSession Session => new WorldSession { WorldNumber = 1 }; IEventStream<OdorPuffEmit> IWaterContext.Odors => odors; IEventSink<AcousticImpulseEvent> IWaterContext.Sounds => sounds; IEventSink<OdorPuffEmit> IFishContext.Odors => odors; IEventStream<AcousticImpulseEvent> IFishContext.Sounds => sounds; IEventSink<OdorPuffEmit> ITackleContext.Odors => odors; IEventSink<AcousticImpulseEvent> ITackleContext.Sounds => sounds; public IEventSink<TactileTelemetryFrame> Touch { get; } = new Nowhere<TactileTelemetryFrame>(); public IEventSink<FishDiagnosticTrace> Trace => said;
        IFallingWater ITackleContext.Falls => River; IFallingWater IFishContext.Falls => River; public int CopyBoats(Span<BoatState> into) => 0; public bool TryGetInput(uint a, out AnglerControlInput i) { i = default; return false; } public bool TryGetHookedFish(uint a, out IHookedFishBody f) => Fish.TryGetHookedFish(a, out f); public bool TryGetNetInput(uint a, out NetInput i) { i = default; return false; } public bool TryGetHull(uint b, out HullShape h) { h = default; return false; }
        public bool TryGetPose(uint a, out AnglerPose p) { p = default; return false; }
        public int CopySeats(Span<AnglerSeat> into) { double3 look = playing ? (double3)seen.Middle - feet : axis; into[0] = new AnglerSeat { AnglerId = 1, BoatId = uint.MaxValue, BodyPosition = (float3)feet, BodyRotation = quaternion.LookRotationSafe(math.normalizesafe(new float3((float)look.x, 0, (float)look.z), new float3(0, 0, 1)), new float3(0, 1, 0)) }; return 1; }
        public int CopyAnglers(Span<AnglerPresence> into) { into[0] = new AnglerPresence { AnglerId = 1, HeadPosition = (float3)feet + new float3(0, 1.65f, 0), Velocity = (float3)walk, ShadowPoint = (float3)feet + new float3(0, 1, 0), StandingHeight = 1.8f }; return 1; }
    }

    static class Program
    {
        /// <summary>Arguments: kg, seed, flow, [print] [strip] [tight]</summary>
        static int Main(string[] a)
        {
            float kg = float.Parse(a[0]); uint seed = uint.Parse(a[1]); float flow = float.Parse(a[2]); bool Has(string w) => Array.IndexOf(a, w) >= 0; string root = Environment.GetEnvironmentVariable("TRIP_ROOT"), bed = Environment.GetEnvironmentVariable("TRIP_BED");
            using var t = new Trip(root + "/Assets/_Project/Resources/Water/", bed, flow) { ByReel = !Has("strip"), Bows = !Has("tight") }; var s = t.Run(seed, kg, 1, Has("print"));
            Console.WriteLine($"{kg,4} kg seed {seed} {flow} m3/s: {s.End}, take after {s.Take:F0} s and {s.Casts} casts, fight {s.Fight:F0} s (beaten at {s.Beaten:F0}), runs {s.Runs}, leaps {s.Leaps}, last runs {s.LastRuns}, hole {s.Hole:F2}, leader {s.Strain:P0}, slack {s.Slack:F1} s, far {s.Far:F0} m, loose {s.Loose:F1} m, least line {s.LeastOut:F1} m"); return 0;
        }
    }
}
