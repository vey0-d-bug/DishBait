using System;
using System.Threading.Tasks;
using Leviathan.FishSim;
using NUnit.Framework;

namespace Leviathan.Tests.Landing
{
    /// <summary>Bluefish on the real rod and the 0.5 mm fluorocarbon leader: struck quickly the leader lasts, a swallowed hook puts it across the teeth.</summary>
    [Parallelizable(ParallelScope.Self | ParallelScope.Children)]
    public sealed class BluefishLandingTests
    {
        [Test] public void A_quick_strike_saves_the_leader()
        {
            int[] hooked = new int[2], landed = new int[2], cut = new int[2]; int resets = 0, bigLate = 0, bigCut = 0; var through = new[] { new System.Collections.Generic.List<double>(), new System.Collections.Generic.List<double>() }; object key = new object(); var said = new string[18]; var sizes = new[] { 1.4f, 1.8f, 2.6f };
            Parallel.For(0, 18, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                int late = i < 6 ? 0 : 1; float kg = sizes[i % 3]; using var s = new LandingSea { Heave = i % 6 < 3 ? 0 : 0.3f, Roll = i % 6 < 3 ? 0 : 6, Period = 5, Chew = late == 1 ? 4 + 0.5f * (i / 6) : 0 }; s.Hook(kg, late == 0, FishSpecies.Bluefish); if (!s.On) { said[i] = $"{kg} kg {(late == 1 ? "late" : "quick")}: no hook-up"; return; }
                double bit = s.Now, bitten = 0; s.Run(240, () => !s.On || s.Rod.LineOut < 3.5 && s.Look().Mouth.y > -0.9f, () => { s.Fight(); bitten = Math.Max(bitten, s.Rod.Bitten); }); s.Crank = 0; s.Net.Mate(1, true); if (s.On) s.Run(120, () => s.Caught.Count > 0 || !s.On, () => { s.Lead(); bitten = Math.Max(bitten, s.Rod.Bitten); }); s.Run(0.05);
                lock (key) { hooked[late]++; through[late].Add(bitten); if (late == 1 && kg > 2) { bigLate++; if (s.Caught.Count == 0 && bitten > 0.5) bigCut++; } if (s.Caught.Count > 0) { landed[late]++; Assert.AreEqual(FishSpecies.BluefishId, s.Caught[0].Species); } else if (bitten > 0.5) cut[late]++; resets += s.Fish.Resets; } said[i] = $"{kg} kg {(late == 1 ? "late" : "quick")}: {(s.Caught.Count > 0 ? "landed" : s.On ? "still on" : "lost")} after {s.Now - bit:F0} s, leader {bitten:P0} through";
            });
            Console.WriteLine(string.Join("\n", said)); Assert.GreaterOrEqual(hooked[0], 4); Assert.GreaterOrEqual(landed[0], hooked[0] - 1); Assert.GreaterOrEqual(hooked[1], 4); Assert.GreaterOrEqual(bigLate, 2); Assert.AreEqual(bigLate, bigCut, "a big one that swallowed the hook got in"); through[0].Sort(); through[1].Sort(); Assert.Greater(through[1][through[1].Count / 2], 8 * through[0][through[0].Count / 2]); // a small one may come in before its teeth are through Assert.AreEqual(0, resets);
        }
    }
}
