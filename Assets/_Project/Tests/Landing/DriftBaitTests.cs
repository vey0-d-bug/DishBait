using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Leviathan.Contracts;
using Leviathan.FishSim;
using Leviathan.Tackle;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.Landing
{
    /// <summary>Real fish and real rods with the Jersey drift baits. No bait is known to the fish by name, so whatever differs here comes from size, colour, motion and scent.</summary>
    public class DriftBaitTests
    {
        static TackleSetup Jig(bool hair, double oz, int soft, int nat, int colour = 0) => TackleSetup.JerseyJig(hair ? Baits.Bucktail(oz) : Baits.Jighead(oz), soft < 0 ? null : Baits.Soft[soft].Dyed(Baits.Colours[colour]), nat < 0 ? null : Baits.Natural[nat]);
        static TackleSetup Sold() => TackleSetup.JerseyDrift(); static TackleSetup OnRig(int soft, int nat) { var s = TackleSetup.JerseyDrift(); s.Rig.Put(null, soft < 0 ? null : Baits.Soft[soft].Dyed(Baits.Colours[0]), nat < 0 ? null : Baits.Natural[nat]); return s; }

        static readonly object all = new object(); const float Depth = 14;
        /// <summary>One flounder at a time, 1.5 m from the bait. worked = the rod goes slowly up and down, as anglers do; otherwise it is held still.</summary>
        static (int Took, double Wait) Offer(Func<TackleSetup> make, bool worked, int fish = 10, double seconds = 60, float scentless = 0)
        {
            int took = 0; double wait = 0; string told = ""; for (int i = 0; i < fish; i++)
            {
                using var sea = new LandingSea(); var s = make(); s.RigId = 7; if (scentless > 0) { foreach (var b in new[] { s.Rig.Soft, s.Rig.Natural }) if (b != null) b.ScentStrength = 0; } Assert.IsTrue(sea.Rods.Equip(1, s, true)); sea.Lab.DepthM = Depth; sea.Lab.Murk = 3; sea.Raise = 30; sea.FreeSpool = true; sea.Run(30, () => sea.Rod.OnBottom); sea.FreeSpool = false; sea.Raise = 24; sea.Run(1); sea.Crank = 60; sea.Run(12, () => sea.Rod.Bait.y > 0.2f - Depth); sea.Crank = 0;
                float a = i * 2.4f; var at = sea.Rod.Bait; sea.Fish.Add(FishSpecies.SummerFlounder, 1.2f, new float3(at.x + 1.5f * math.cos(a), 0.1f - Depth, at.z + 1.5f * math.sin(a)), (uint)(i * 131 + 17)); double from = sea.Now; bool bit = false;
                sea.Run(seconds, () => bit = sea.Fish.TryGetCatch(1, out _), () => { if (worked) sea.Raise = 34 + 10 * math.sin((float)sea.Now * 1.6f); }); if (bit) { took++; wait += sea.Now - from; } told += "\n--" + sea.Lab.Story();
            }
            if (took == 0) lock (all) TestContext.Progress.WriteLine(told); return (took, wait / math.max(1, took));
        }

        [Test]
        public void FlounderTakeEveryBaitForWhatItIs()
        {
            var tries = new (string Name, Func<TackleSetup> Make, bool Worked)[]
            {
                ("three-way rig as sold, worked", Sold, true), ("bucktail and 5 in mullet, worked", () => Jig(true, 3, 1, -1), true), ("the same, held still", () => Jig(true, 3, 1, -1), false), ("jighead and 5 in jerk shad, worked", () => Jig(false, 3, 3, -1), true),
                ("bucktail, 6 in grub and squid strip, worked", () => Jig(true, 3, 4, 0), true), ("jighead, 4 in mullet and spearing, worked", () => Jig(false, 3, 0, 1), true), ("bucktail, 5 in mullet and live killie, worked", () => Jig(true, 3, 1, 2), true),
                ("three-way rig with a live killie, held still", () => OnRig(-1, 2), false), ("three-way rig with a spearing, held still", () => OnRig(-1, 1), false), ("bare jighead, held still", () => Jig(false, 3, -1, -1), false), ("bare jighead, worked", () => Jig(false, 3, -1, -1), true), ("bucktail and copper 5 in mullet, worked", () => Jig(true, 3, 1, -1, 3), true),
            };
            var got = new (int Took, double Wait)[tries.Length]; Parallel.For(0, tries.Length, i => got[i] = Offer(tries[i].Make, tries[i].Worked)); for (int i = 0; i < tries.Length; i++) TestContext.Out.WriteLine($"{tries[i].Name}: {got[i].Took} of 10, after {got[i].Wait:F1} s");
            int Sum(params int[] of) => of.Sum(i => got[i].Took); foreach (int i in new[] { 1, 3, 4, 5, 6 }) Assert.GreaterOrEqual(got[i].Took, 2, tries[i].Name); // of 10
            Assert.Greater(Sum(1, 3, 4, 5, 6) / 50f, 3 * Sum(9, 10) / 20f, "a dressed jig beats bare lead"); Assert.Greater(got[1].Took, got[2].Took, "a jig is worked, not left lying"); Assert.Greater(Sum(7, 8), 0, "natural bait takes fish without any work");
        }
    }
}
