using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Leviathan.Contracts;
using Leviathan.FishSim;
using Leviathan.Landing;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.Landing
{
    /// <summary>Black sea bass on the real rod: hooked, brought up and netted, alone and in a mixed group round a wreck.</summary>
    [Parallelizable(ParallelScope.Self | ParallelScope.Children)]
    public sealed class SeaBassLandingTests
    {
        [Test] public void Patient_hands_land_sea_bass()
        {
            var sizes = new[] { 0.4f, 0.9f, 2.3f, 4f }; int landed = 0, lost = 0, resets = 0; var said = new string[12];
            Parallel.For(0, 12, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                using var s = new LandingSea { Heave = i % 3 == 0 ? 0 : 0.35f, Roll = i % 3 == 0 ? 0 : 7, Period = 5 }; float kg = sizes[i / 3]; s.Hook(kg, i % 3 == 1, FishSpecies.BlackSeaBass); if (!s.On) { said[i] = $"{kg} kg: no hook-up, {s.Lab.Said.All.Count} thoughts, last {(s.Lab.Said.All.Count > 0 ? s.Lab.Said.All.Last().Reason.ToString() : "none")}"; return; }
                double bit = s.Now; float pull = 0; s.Run(120, () => !s.On || s.Rod.LineOut < 3.5 && s.Look().Mouth.y > -0.9f, () => { s.Fight(); pull = math.max(pull, (float)s.Rod.TensionN); }); s.Crank = 0; double up = s.Now; float high = s.On ? s.Look().HalfHigh / s.Look().HalfWide : 0; s.Net.Mate(1, true); s.Run(120, () => s.Caught.Count > 0 || !s.On, s.Lead); s.Run(0.05); Interlocked.Add(ref resets, s.Fish.Resets);
                if (s.Caught.Count > 0) { Interlocked.Increment(ref landed); Assert.AreEqual(FishSpecies.BlackSeaBassId, s.Caught[0].Species); } else if (!s.On) Interlocked.Increment(ref lost); said[i] = $"{kg} kg {(i % 3 == 1 ? "lip" : "deep")}: up in {up - bit:F0} s, pull up to {pull:F0} N, {(s.Caught.Count > 0 ? "landed" : s.On ? "still on" : "lost")} after {s.Now - up:F0} s at the boat, last runs {s.Told.Count(e => e == LandingEvent.LastRun)}, {high:F1} times as high as wide";
            });
            Console.WriteLine($"sea bass: landed {landed}, lost {lost}\n" + string.Join("\n", said)); Assert.GreaterOrEqual(landed, 7); Assert.AreEqual(0, resets);
        }
        [Test] public void Both_species_bite_and_come_aboard_round_a_wreck()
        {
            int bass = 0, flounder = 0, landed = 0, resets = 0; var said = new string[12];
            Parallel.For(0, 12, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                using var s = new LandingSea { Heave = 0.2f, Roll = 4, Period = 5 }; float gap = new[] { 1.5f, 5f, 18f }[i % 3]; s.Lab.Wrecks.Add((new float3(1.33f + gap, -14 + 1.35f, 1.5f), new float3(1.33f, 1.38f, 7.8f))); // the rig comes down 1.5, 5 or 18 m from its side
                s.Fish.Populate(FishSpecies.BlackSeaBass, 20, default, 24, 0.9f, 0.3f, 3f, 50 + (uint)i); s.Fish.Populate(FishSpecies.SummerFlounder, 40, default, 24, 1.4f, 0.5f, 4f, 90 + (uint)i); uint id = s.WaitAndStrike(150); if (id == 0) { said[i] = $"{gap} m from the wreck: no hook-up, last {(s.Lab.Said.All.Count > 0 ? s.Lab.Said.All.Last().Reason.ToString() : "none")}"; return; }
                var f = s.Look(); bool isBass = f.Species == FishSpecies.BlackSeaBassId; if (isBass) Interlocked.Increment(ref bass); else Interlocked.Increment(ref flounder); double bit = s.Now; s.BringUp(); s.Net.Mate(1, true); s.Run(120, () => s.Caught.Count > 0 || !s.On, s.Lead); s.Run(0.05); Interlocked.Add(ref resets, s.Fish.Resets); if (s.Caught.Count > 0) { Interlocked.Increment(ref landed); Assert.AreEqual(f.Species, s.Caught[0].Species); Assert.AreEqual(59, s.Fish.Count); }
                said[i] = $"{gap} m from the wreck: {f.Kg:F1} kg {(isBass ? "sea bass" : "flounder")}, {(s.Caught.Count > 0 ? "landed" : s.On ? "still on" : "lost")} {s.Now - bit:F0} s after the strike";
            });
            Console.WriteLine($"hooked {bass} sea bass and {flounder} flounder, landed {landed}\n" + string.Join("\n", said)); Assert.Greater(bass, 0); Assert.Greater(flounder, 0); Assert.Greater(landed, (bass + flounder) / 2); Assert.AreEqual(0, resets);
        }
    }
}
