using System;
using System.Diagnostics;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>Processor time of the fish alone. The first round also pays for .NET compiling the code while it runs, so one player is timed again at the end. The test sea's own answers are timed separately and shown, because the real water, light and scent are paid for by workstream 01.</summary>
    public class CostTests
    {
        [Test, Parallelizable(ParallelScope.None)] public void ThreeHundredFishFitTheirBudget()
        {
            foreach (int players in new[] { 1, 8, 1 })
            {
                var w = new FishLab(); for (int p = 0; p < players; p++)
                {
                    var at = new float2(p % 4 * 700, p / 4 * 700); w.Fish.Populate(FishSpecies.SummerFlounder, 304 / players, at, 60, 1.2f, 0.4f, 6, 40 + (uint)p); int k = p; w.People.Add(new AnglerPresence { HeadPosition = new float3(at.x, 2, at.y), ShadowPoint = new float3(at.x, 0, at.y) }); w.Boats.Add(new BoatState { Position = new float3(at.x, 0, at.y) });
                    w.Baits.Add(new Bait { Angler = (uint)p, Rig = Bait.Squid((uint)p + 1), Path = t => new float3(at.x - 8 + 0.3f * (float)(t % 60), -23.88f, at.y), Wobble = 1 });
                }
                w.Run(4); double meso = 0, macro = 0, worst = 0; int frames = 60 * 10, when = 0, over = 0; int odor = w.OdorAsked, optics = w.OpticsAsked; long before = GC.GetAllocatedBytesForCurrentThread(); long made = 0;
                for (int i = 0; i < frames; i++)
                {
                    double t = 10 + i / 60.0; w.Now = t; long a = Stopwatch.GetTimestamp(); w.Fish.Step(SimLoops.Meso, t, 1f / 60); long b = Stopwatch.GetTimestamp(); if (i % 60 == 0) w.Fish.Step(SimLoops.Macro, t, 1); long d = Stopwatch.GetTimestamp();
                    double ms = 1000.0 / Stopwatch.Frequency; meso += (b - a) * ms; macro += (d - b) * ms; if (i > 30 && (d - a) * ms > worst) { worst = (d - a) * ms; when = i; } if (i > 30 && (d - a) * ms > 2) over++;
                }
                made = GC.GetAllocatedBytesForCurrentThread() - before; double all = (meso + macro) / frames; TestContext.WriteLine($"{w.Fish.Count} fish, {players} players: {all:F2} ms a tick on average (moving and thinking {meso / frames:F2}, slow life {macro / frames * 60:F2} once a second), worst {worst:F2} at tick {when}, {over} ticks over 2 ms; per tick {(w.OpticsAsked - optics) / frames} sight lines and {(w.OdorAsked - odor) / frames} scent samples; {made / frames} bytes of garbage"); Assert.Less(all, 2.0);
            }
        }
        /// <summary>The reef as the game fills it, 44 flounder and 48 sea bass, against the flounder alone, with six cars for the sea bass to live by.</summary>
        [Test, Parallelizable(ParallelScope.None)] public void SeaBassCostLittleMore()
        {
            double Time(int flounder, int bass)
            {
                var w = new FishLab { DepthM = 16 }; for (int k = 0; k < 6; k++) w.Wrecks.Add((new float3(k % 3 * 22 - 22, -14.6f, k / 3 * 24 - 12), new float3(1.33f, 1.38f, 7.8f))); w.Fish.Populate(FishSpecies.SummerFlounder, flounder, default, 45, 1.4f, 0.4f, 6, 9); w.Fish.Populate(FishSpecies.BlackSeaBass, bass, default, 45, 0.9f, 0.3f, 4, 10);
                w.People.Add(new AnglerPresence { HeadPosition = new float3(0, 2, 0) }); w.Boats.Add(new BoatState()); for (int k = 0; k < 4; k++) { float x = k * 6 - 9; w.Baits.Add(new Bait { Angler = (uint)k, Rig = Bait.Hard((uint)k + 1), Path = t => new float3(x, -14f, 0.2f * math.sin((float)t)), Wobble = 1 }); } w.Run(3);
                double sum = 0; const int N = 900; for (int i = 0; i < N; i++) { double t = 10 + i / 60.0; w.Now = t; long a = Stopwatch.GetTimestamp(); w.Fish.Step(SimLoops.Meso, t, 1f / 60); if (i % 60 == 0) w.Fish.Step(SimLoops.Macro, t, 1); sum += (Stopwatch.GetTimestamp() - a) * 1000.0 / Stopwatch.Frequency; } return sum / N;
            }
            Time(44, 48); double before = Time(44, 0), after = Time(44, 48), only = Time(0, 48); TestContext.WriteLine($"44 flounder {before:F3} ms a tick; with 48 sea bass {after:F3} ms; 48 sea bass alone {only:F3} ms"); Assert.Less(after, 1.0);
        }
        static FishLab Crowd(int fish, int baits)
        {
            var w = new FishLab(); w.Fish.Populate(FishSpecies.SummerFlounder, fish, default, 45, 1.2f, 0.4f, 6, 9);
            for (int k = 0; k < baits; k++) { float a = k * 2.4f, r = 6 * math.sqrt(k); w.Baits.Add(new Bait { Angler = (uint)k, Rig = Bait.Hard((uint)k + 1), Path = t => new float3(r * math.cos(a) + 0.2f * math.sin((float)t), -22f, r * math.sin(a)), Wobble = 1 }); }
            w.Run(2); return w;
        }
        [Test, Parallelizable(ParallelScope.None)] public void ACrowdRoundManyBaitsThinksInTurns()
        {
            foreach (int round in new[] { 0, 1 })
            {   // the first round only warms .NET up
                var w = Crowd(300, 24); int most = 0, least = int.MaxValue, all = 0; var ms = new double[600]; for (int i = 0; i < 600; i++) { int before = w.OpticsAsked; double t = 10 + i / 60.0; w.Now = t; long a = Stopwatch.GetTimestamp(); w.Fish.Step(SimLoops.Meso, t, 1f / 60); ms[i] = (Stopwatch.GetTimestamp() - a) * 1000.0 / Stopwatch.Frequency; int n = w.OpticsAsked - before; most = math.max(most, n); least = math.min(least, n); all += n; }
                Array.Sort(ms); double sum = 0; foreach (var m in ms) sum += m; if (round == 0) continue; TestContext.WriteLine($"{w.Fish.Count} fish round 24 baits: {sum / 600:F2} ms a tick, 99 % under {ms[593]:F2}, worst {ms[599]:F2}; sight lines a tick {least} to {most}, average {all / 600}"); Assert.Less(most, 1.6f * all / 600, "too many think in the same tick"); Assert.Less(sum / 600, 2.0);
            }
        }
        [Test] public void EveryFishNearABaitThinksTwentyTimesASecond()
        {   // A fish asks for one sight line per bait and per thought, so one fish and one bait count its thoughts.
            for (uint id = 1; id <= 3; id++) { var w = new FishLab(); for (uint k = 1; k < id; k++) w.Fish.Add(FishSpecies.SummerFlounder, 1, new float3(500, -24, 0), k); w.Fish.Add(FishSpecies.SummerFlounder, 1, new float3(0, -24, 0), 9); w.Baits.Add(new Bait { Rig = Bait.Hard(), Path = t => new float3(3, -21, 0) }); w.Run(1); int from = w.OpticsAsked; w.Run(3); Assert.That(w.OpticsAsked - from, Is.InRange(59, 61)); }
        }
        [Test] public void NoSightLineIsAskedForABaitThatNoEyeCouldFind() { var w = new FishLab { Murk = 6 }; w.Fish.Add(FishSpecies.SummerFlounder, 1, new float3(0, -24, 0), 9); w.Baits.Add(new Bait { Rig = Bait.Hard(), Path = t => new float3(15, -22, 0) }); w.Run(3); Assert.AreEqual(0, w.OpticsAsked); }
        [Test, Parallelizable(ParallelScope.None)] public void AHookedFishIsCheap()
        {
            var s = FishSpecies.SummerFlounder; SpineShape.Build(s, s.LengthFor(2), 2, out var b); var a = SpineState.At(new float3(0, -5, 0), new float3(1, 0, 0), new float3(0, 1, 0), default); var i = new SpineInput { Toward = new float3(1, 0, 0), Speed = 3, Strength = 1, BottomY = -20 }; for (int k = 0; k < 2000; k++) Spine.Step(ref a, b, i, 1f / 240);
            var t = Stopwatch.StartNew(); for (int k = 0; k < 4800; k++) Spine.Step(ref a, b, i, 1f / 240); double ms = t.Elapsed.TotalMilliseconds / 4800; TestContext.WriteLine($"one hooked fish: {ms * 1000:F0} microseconds a step, {ms * 4:F3} ms per 60 Hz tick, compiled by .NET and not yet by Burst"); Assert.Less(ms * 4, 0.7);
        }
    }
}
