using System;
using System.Threading;
using System.Threading.Tasks;
using Leviathan.FishSim;
using NUnit.Framework;

namespace Leviathan.Tests.Landing
{
    /// <summary>Smooth dogfish and clearnose skate on the real rod: hooked, brought up and netted.</summary>
    [Parallelizable(ParallelScope.Self | ParallelScope.Children)]
    public sealed class DogfishSkateLandingTests
    {
        [Test] public void Patient_hands_land_dogfish_and_skates()
        {
            var sizes = new[] { 0.8f, 1.7f, 2.6f, 0.8f, 1.7f, 2.6f }; int hooked = 0, landed = 0, resets = 0; var said = new string[12];
            Parallel.For(0, 12, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                var kind = i % 2 == 0 ? FishSpecies.SmoothDogfish : FishSpecies.ClearnoseSkate; float kg = sizes[i / 2]; using var s = new LandingSea { Heave = i < 6 ? 0 : 0.3f, Roll = i < 6 ? 0 : 6, Period = 5, Chew = kind.SettleSeconds > 0 ? 5 : 0 }; // a skate lies on the bait first
                s.Hook(kg, false, kind); if (!s.On) { said[i] = $"{kind.Name} {kg} kg: no hook-up"; return; }
                Interlocked.Increment(ref hooked); double bit = s.Now; s.BringUp(240); double up = s.Now; s.Net.Mate(1, true); s.Run(120, () => s.Caught.Count > 0 || !s.On, s.Lead); s.Run(0.05); Interlocked.Add(ref resets, s.Fish.Resets); if (s.Caught.Count > 0) { Interlocked.Increment(ref landed); Assert.AreEqual(kind.Id, s.Caught[0].Species); }
                said[i] = $"{kind.Name} {kg} kg: up in {up - bit:F0} s, {(s.Caught.Count > 0 ? "landed" : s.On ? "still on" : "lost")} after {s.Now - up:F0} s at the boat";
            });
            Console.WriteLine($"hooked {hooked} of 12, landed {landed}\n" + string.Join("\n", said)); Assert.GreaterOrEqual(hooked, 8); Assert.GreaterOrEqual(landed, hooked * 3 / 4); Assert.AreEqual(0, resets);
        }
    }
}
