using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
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
        /// <summary>One flounder at a time, 1.5 m from the bait unless told otherwise. worked = the rod goes slowly up and down, as anglers do; otherwise it is held still.</summary>
        static (int Took, double Wait) Offer(Func<TackleSetup> make, bool worked, int fish = 10, double seconds = 60, float scentless = 0, float away = 1.5f, int first = 0)
        {
            int took = 0; double wait = 0; string told = ""; for (int i = first; i < first + fish; i++)
            {
                using var sea = new LandingSea(); var s = make(); s.RigId = 7; if (scentless > 0) { foreach (var b in new[] { s.Rig.Soft, s.Rig.Natural }) if (b != null) b.ScentStrength = 0; } Assert.IsTrue(sea.Rods.Equip(1, s, true)); sea.Lab.DepthM = Depth; sea.Lab.Murk = 3; sea.Raise = 30; sea.FreeSpool = true; sea.Run(30, () => sea.Rod.OnBottom); sea.FreeSpool = false; sea.Raise = 24; sea.Run(1); sea.Crank = 60; sea.Run(12, () => sea.Rod.Bait.y > 0.2f - Depth); sea.Crank = 0;
                float a = i * 2.4f; var at = sea.Rod.Bait; sea.Fish.Add(FishSpecies.SummerFlounder, 1.2f, new float3(at.x + away * math.cos(a), 0.1f - Depth, at.z + away * math.sin(a)), (uint)(i * 131 + 17)); double from = sea.Now; bool bit = false;
                sea.Run(seconds, () => bit = sea.Fish.TryGetCatch(1, out _), () => { if (worked) sea.Raise = 34 + 10 * math.sin((float)sea.Now * 1.6f); }); if (bit) { took++; wait += sea.Now - from; } told += "\n--" + sea.Lab.Story();
            }
            if (took == 0 && fish > 1) lock (all) TestContext.Progress.WriteLine(told); return (took, wait / math.max(1, took));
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
            // Ten fish a rig are too few to hold each rig to a number, so the kinds are counted together: dressed jigs that are worked, 60 fish, against bare lead, 20.
            int Sum(params int[] of) => of.Sum(i => got[i].Took); int dressed = Sum(1, 3, 4, 5, 6, 11), bare = Sum(9, 10); Assert.GreaterOrEqual(dressed, 7); Assert.Greater(dressed / 60f, 3 * bare / 20f, "a dressed jig that is worked beats bare lead"); Assert.Greater(Sum(7, 8), 0, "natural bait takes fish without any work");
        }

        /// <summary>A jig that hangs still takes flounder too, and right beside one it does as well as a worked one. Working it is what brings them from farther away.</summary>
        [Test]
        public void WorkingAJigDrawsFlounderFromFartherAway()
        {
            var jigs = new Func<TackleSetup>[] { () => Jig(true, 3, 1, -1), () => Jig(false, 3, 3, -1), () => Jig(true, 3, 4, 0) }; const int Fish = 60; var took = new int[2, jigs.Length]; Parallel.For(0, 2 * jigs.Length * Fish, k => { int still = k / Fish / jigs.Length, jig = k / Fish % jigs.Length; Interlocked.Add(ref took[still, jig], Offer(jigs[jig], still == 0, 1, away: 3.5f, first: k % Fish).Took); });
            int worked = 0, held = 0; for (int i = 0; i < jigs.Length; i++) { worked += took[0, i]; held += took[1, i]; } TestContext.Out.WriteLine($"3.5 m away, three jigs, {Fish} fish each: worked {took[0, 0]} {took[0, 1]} {took[0, 2]}, held still {took[1, 0]} {took[1, 1]} {took[1, 2]}"); Assert.Greater(worked, held);
        }

        /// <summary>A fish takes a long soft bait by its middle while the rod lifts it. The hook has to come into its mouth without a jerk that pulls the bait out in the same moment.</summary>
        [Test]
        public void AJigOnItsWayUpIsNotJerkedOutOfTheMouth()
        {
            int took = 0, lost = 0; float worst = 0; var key = new object(); Parallel.For(0, 40, i =>
            {
                using var sea = new LandingSea(); var s = Jig(true, 3, 1, i % 2 == 0 ? 0 : -1); s.RigId = 7; Assert.IsTrue(sea.Rods.Equip(1, s, true)); sea.Lab.DepthM = Depth; sea.Lab.Murk = 3; sea.Raise = 30; sea.FreeSpool = true; sea.Run(30, () => sea.Rod.OnBottom); sea.FreeSpool = false; sea.Raise = 24; sea.Run(1); sea.Crank = 60; sea.Run(12, () => sea.Rod.Bait.y > 0.2f - Depth); sea.Crank = 0;
                float a = i * 2.4f; var at = sea.Rod.Bait; sea.Fish.Add(FishSpecies.SummerFlounder, 1.2f, new float3(at.x + 1.5f * math.cos(a), 0.1f - Depth, at.z + 1.5f * math.sin(a)), (uint)(i * 131 + 17));
                sea.Run(60, () => sea.Fish.TryGetCatch(1, out _), () => sea.Raise = 34 + 10 * math.sin((float)sea.Now * 1.6f)); bool has = sea.Fish.TryGetCatch(1, out _); float most = 0; if (has) sea.Run(0.2, null, () => most = math.max(most, sea.Rod.Fight.Tackle.LineTensionN));
                int all = sea.Lab.Said.All.Count(x => x.Reason == TraceReason.Took); lock (key) { took += all; lost += all - (has ? 1 : 0); worst = math.max(worst, most); }
            });
            TestContext.Out.WriteLine($"taken {took} times, {lost} lost in the same moment, hardest pull in the first 0.2 s {worst:F1} N"); Assert.Greater(took, 8); Assert.AreEqual(0, lost);
        }

        /// <summary>A fish lets go of the bait. The drop that follows by itself must not open the spool between two strokes of a jig, and must still bring a jig down that is left hanging.</summary>
        [Test]
        public void LettingDownAfterALostBiteLeavesJiggingAlone()
        {
            foreach (bool jig in new[] { true, false })
            {
                using var sea = new LandingSea(); var s = jig ? Jig(true, 3, 1, 0) : Sold(); s.RigId = 7; Assert.IsTrue(sea.Rods.Equip(1, s, true)); sea.Lab.DepthM = Depth; sea.Raise = 30; sea.FreeSpool = true; sea.Run(30, () => sea.Rod.OnBottom); sea.FreeSpool = false; sea.Raise = 24; sea.Run(1); sea.Crank = 60; float High() => (jig ? sea.Rod.Bait : sea.Rod.Sinker).y + Depth; sea.Run(15, () => High() > 0.8f); sea.Crank = 0; sea.Run(0.5);
                var rule = new DropBack(); int opened = 0; bool open = false; double start = sea.Now, since; const float Dt = 1 / 60f; Assert.IsFalse(sea.Rod.OnBottom, "it hangs just off the sand");
                void Frame(bool busy, bool bite, bool raising = false) { if (rule.Step(sea.Rod, bite, false, busy, !sea.Rod.OnBottom, High(), Dt)) { opened++; open = true; } else if (rule.Stop(sea.Rod, raising)) open = false; if (open && sea.Rod.OnBottom) open = false; sea.FreeSpool = open; }
                if (jig)
                {
                    // half a second up, up to two seconds of rest, and a fish that has it for a moment every five seconds. The jig stays clear of the sand, so nothing but the waiting time holds the rule back
                    since = sea.Now; sea.Run(30, null, () => { double t = sea.Now - since, beat = t % 2.5; bool up = beat < 0.5; sea.Raise = up ? 45 : 30; Frame(up, t % 5 > 4.6, up); }); Assert.AreEqual(0, opened, "the spool stays shut while the jig is worked");
                }
                Frame(true, true); Frame(true, false); since = sea.Now; double at = 0; sea.Run(4, () => opened > 0, () => Frame(false, false)); at = sea.Now - since; Assert.AreEqual(1, opened, "left alone it goes down"); if (jig) Assert.Greater(at, 2.3); else Assert.Less(at, 0.2);
                if (jig) { Frame(true, false, true); Assert.IsFalse(open, "a stroke puts the reel back in gear"); Frame(true, true); sea.Run(4, () => opened > 1, () => Frame(false, false)); Assert.AreEqual(2, opened); }
                sea.Run(15, () => sea.Rod.OnBottom, () => Frame(false, false)); Assert.IsTrue(sea.Rod.OnBottom, "and reaches the sand");
            }
        }
    }
}
