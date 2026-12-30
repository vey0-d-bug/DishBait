using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Tackle;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.Landing
{
    /// <summary>Mike's pick of 2026-12-30: short, busy fights with small fish, and a battle with a trophy. Whole fights on the real reef water are in Tools/fightbench.</summary>
    [Parallelizable(ParallelScope.Self | ParallelScope.Children)]
    public sealed class FightPaceTests
    {
        [Test] public void A_big_fish_lasts_longer_and_runs_from_the_boat_more_often()
        {
            foreach (var s in new[] { FishSpecies.SummerFlounder, FishSpecies.BlackSeaBass })
            {
                Assert.AreEqual(1, s.LastRuns(0.25f * s.TrophyKg)); Assert.AreEqual(4, s.LastRuns(s.TrophyKg)); Assert.AreEqual(4, s.LastRuns(4 * s.TrophyKg));
                for (float kg = 0.2f; kg < 2 * s.TrophyKg; kg += 0.1f) { Assert.GreaterOrEqual(s.Stamina(kg + 0.1f), s.Stamina(kg)); Assert.GreaterOrEqual(s.LastRuns(kg + 0.1f), s.LastRuns(kg)); Assert.GreaterOrEqual(s.LastReserve(kg + 0.1f), s.LastReserve(kg)); }
                Assert.Greater(s.Stamina(s.TrophyKg), 3 * s.Stamina(0.25f * s.TrophyKg));
            }
        }

        [TestCase(true)] [TestCase(false)]
        public void A_held_reel_button_leaves_line_for_the_net(bool help)
        {
            using var s = new LandingSea(); if (!help) s.Rod.Assist &= ~TackleAssist.StopForNet; Assert.AreNotEqual(0, s.Hook(1.4f)); float least = 99;
            s.Raise = 45; s.Crank = 200; s.Run(45, () => !s.On, () => { if (s.On) least = math.min(least, (float)s.Rod.LineOut); });
            double net = TackleSim.NetLine * s.Rod.Setup.Rod.Length; if (help) Assert.Greater(least, net - 0.1); else Assert.Less(least, net - 0.3);
        }
    }
}
