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
        [Test, NonParallelizable] public void ThreeHundredFishFitTheirBudget()
        {
            foreach (int players in new[] { 1, 8, 1 })
            {
                var w = new FishLab(); for (int p = 0; p < players; p++)
                {
                    var at = new float2(p % 4 * 700, p / 4 * 700); w.Fish.Populate(FishSpecies.SummerFlounder, 304 / players, at, 60, 1.2f, 0.4f, 6, 40 + (uint)p); int k = p; w.People.Add(new AnglerPresence { HeadPosition = new float3(at.x, 2, at.y), ShadowPoint = new float3(at.x, 0, at.y) }); w.Boats.Add(new BoatState { Position = new float3(at.x, 0, at.y) });
                    w.Baits.Add(new Bait { Angler = (uint)p, Rig = Bait.Squid((uint)p + 1), Path = t => new float3(at.x - 8 + 0.3f * (float)(t % 60), -23.88f, at.y), Wobble = 1 });
                }
                w.Run(4); double brain = 0, meso = 0, macro = 0, worst = 0; int frames = 60 * 10, when = 0, over = 0; int odor = w.OdorAsked, optics = w.OpticsAsked; long before = GC.GetAllocatedBytesForCurrentThread(); long made = 0;
                for (int i = 0; i < frames; i++)
                {
                    double t = 10 + i / 60.0; w.Now = t; long a = Stopwatch.GetTimestamp(); w.Fish.Step(SimLoops.Meso, t, 1f / 60); long b = Stopwatch.GetTimestamp(); if (i % 3 == 0) w.Fish.Step(SimLoops.FishBrain, t, 1f / 20); long c = Stopwatch.GetTimestamp(); if (i % 60 == 0) w.Fish.Step(SimLoops.Macro, t, 1); long d = Stopwatch.GetTimestamp();
                    double ms = 1000.0 / Stopwatch.Frequency; meso += (b - a) * ms; brain += (c - b) * ms; macro += (d - c) * ms; if (i > 30 && (d - a) * ms > worst) { worst = (d - a) * ms; when = i; } if (i > 30 && (d - a) * ms > 2) over++;
                }
                made = GC.GetAllocatedBytesForCurrentThread() - before; double all = (brain + meso + macro) / frames; TestContext.WriteLine($"{w.Fish.Count} fish, {players} players: {all:F2} ms a tick on average (moving {meso / frames:F2}, thinking {brain / frames * 3:F2} each third tick, slow life {macro / frames * 60:F2} once a second), worst {worst:F2} at tick {when}, {over} ticks over 2 ms; per tick {(w.OpticsAsked - optics) / frames} sight lines and {(w.OdorAsked - odor) / frames} scent samples; {made / frames} bytes of garbage"); Assert.Less(all, 2.0);
            }
        }
        [Test, NonParallelizable] public void AHookedFishIsCheap()
        {
            var s = FishSpecies.SummerFlounder; SpineShape.Build(s, s.LengthFor(2), 2, out var b); var a = SpineState.At(new float3(0, -5, 0), new float3(1, 0, 0), new float3(0, 1, 0), default); var i = new SpineInput { Toward = new float3(1, 0, 0), Speed = 3, Strength = 1, BottomY = -20 }; for (int k = 0; k < 2000; k++) Spine.Step(ref a, b, i, 1f / 240);
            var t = Stopwatch.StartNew(); for (int k = 0; k < 4800; k++) Spine.Step(ref a, b, i, 1f / 240); double ms = t.Elapsed.TotalMilliseconds / 4800; TestContext.WriteLine($"one hooked fish: {ms * 1000:F0} microseconds a step, {ms * 4:F3} ms per 60 Hz tick, compiled by .NET and not yet by Burst"); Assert.Less(ms * 4, 0.7);
        }
    }
}
