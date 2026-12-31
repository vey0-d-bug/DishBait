using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Feel;
using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Reef;
using Leviathan.Tackle;
using Leviathan.Water;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;
using BoatState = Leviathan.Contracts.BoatState;

namespace Leviathan.Tests.Reef
{
    /// <summary>The whole reef without pictures: water, tackle, fish, net and feel on one clock, with a player and sixteen AI anglers on four drifting boats.</summary>
    public class ReefSimTests
    {
        const float Frame = 1f / 60; const uint Me = 100;

        sealed class Trip : ISkySource, IDisposable
        {
            public double ClockSeconds { get; private set; } = 9 * 3600; public WeatherState Weather { get; } = new WeatherState { WindSpeed = 4, WindDirection = 200, Cloud = .3f, AirTemp = 22 };
            public readonly ReefSim Sim; public readonly List<LandedFish> Caught = new(); public readonly Dictionary<uint, ReefAngler> Minds = new(); public readonly List<TackleEvent> Told = new(); public RodHands Mine = new() { AnglerId = Me, FullCrankRpm = 420, DragSetting = .35f }; public float Raise = 43, Aside, Turned; public double Now;
            readonly BoatState[] boats = new BoatState[4]; readonly AnglerBody[] bodies; readonly int count;

            public Trip(int anglers, int fish)
            {
                string path = "Assets/StreamingAssets/World/jersey.lvh"; if (!File.Exists(path)) Assert.Ignore("the world isn't built on this PC"); count = anglers; bodies = new AnglerBody[anglers + 1];
                Sim = new ReefSim(Bathymetry.Load(path), this, 7, null) { LocalAngler = Me }; for (uint b = 0; b < 4; b++) Sim.SetHull(b, new HullShape { Length = WorldLayout.BoatLength, Beam = WorldLayout.BoatBeam, Gunwale = 1.37f, Keel = -.9f }); Stock(fish);
                Sim.Rods.Equip(Me, TackleSetup.JerseyDrift(6)); Sim.Rods.Find(Me).Raised += (_, e) => Told.Add(e); for (uint i = 1; i <= anglers; i++) { Sim.Rods.Equip(i, TackleSetup.JerseyDrift(6 + i % 3 * 2), true); Sim.Net.Mate(i, true); Minds[i] = new ReefAngler(i * 31); }
                Sim.Net.Landed += f => { Caught.Add(f); if (Minds.TryGetValue(f.AnglerId, out var m)) m.Rest(14); };
            }
            public void Stock(int fish) { if (fish > 0) Sim.Populate(new[] { new ReefStock { Kind = FishSpecies.SummerFlounder, Count = fish, TypicalKg = 1.5f, MinKg = .4f, MaxKg = 10 } }, default, 130, 5); }
            /// <summary>The same crowd as ReefPlay.Crowd: most at the wrecks, four patches of flounder on the sand, few elsewhere.</summary>
            public void Reef()
            {
                uint seed = 5; void Add(FishSpecies kind, int n, float x, float z, float radius) => Sim.Populate(new[] { kind == FishSpecies.SummerFlounder ? new ReefStock { Kind = kind, Count = n, TypicalKg = 1.5f, MinKg = .4f, MaxKg = 10 } : new ReefStock { Kind = kind, Count = n, TypicalKg = .9f, MinKg = .25f, MaxKg = 4.5f } }, new float2(x, z), radius, seed += 7717);
                Add(FishSpecies.SummerFlounder, 150, 4, 14, 40); Add(FishSpecies.SummerFlounder, 40, 69, 14, 30); Add(FishSpecies.SummerFlounder, 40, 4, 79, 30); Add(FishSpecies.SummerFlounder, 40, -61, 14, 30); Add(FishSpecies.SummerFlounder, 40, 4, -51, 30); Add(FishSpecies.SummerFlounder, 40, 4, 14, 130); Add(FishSpecies.BlackSeaBass, 90, 4, 14, 40);
            }
            public void Step()
            {
                Now += Frame; ClockSeconds += Frame; float t = (float)Now; var starts = WorldLayout.JerseyBoats;
                for (int i = 0; i < 4; i++) { Vector3 drift = new(.12f, 0, .05f); var turn = Quaternion.Euler(2.5f * Mathf.Sin(t * 1.3f + i), starts[i].Yaw, 4 * Mathf.Sin(t * 1.1f + i)); boats[i] = new BoatState { BoatId = (uint)i, Position = starts[i].Pos + drift * t + Vector3.up * (.25f * Mathf.Sin(t * 1.2f + i)), Rotation = turn, Velocity = drift + Vector3.up * (.3f * Mathf.Cos(t * 1.2f + i)) }; }
                bodies[0] = Body(Me, 0, 0, Raise); for (uint i = 1; i <= count; i++) bodies[i] = Body(i, (int)(i % 4), (int)(i / 4 % 4), Minds[i].Raise); Sim.SetBoats(boats); Sim.SetBodies(bodies); Sim.SetHands(Mine);
                foreach (var (id, m) in Minds) { var r = Sim.Rods.Find(id); m.Step(r, Sim.Fish.TryGetCatch(id, out var f) ? f.Mouth.y : -9, Frame); Sim.SetHands(new RodHands { AnglerId = id, FullCrankRpm = r.HasFish ? ReefAngler.Pace : 200, DragSetting = ReefAngler.Drag, Reel = m.Reel }); } Sim.Advance(Frame);
            }
            AnglerBody Body(uint id, int boat, int spot, float raise)
            {
                var b = boats[boat]; Vector3 feet = (Vector3)b.Position + (Quaternion)b.Rotation * WorldLayout.BoatDeckSpots[spot] + Vector3.right * Aside; var facing = Quaternion.Euler(0, ((Quaternion)b.Rotation).eulerAngles.y + (spot % 2 == 0 ? 90 : -90) + (id == Me ? Turned : 0), 0);
                return new AnglerBody { AnglerId = id, Player = 0, BoatId = (uint)boat, Feet = feet, Facing = facing, Head = feet + Vector3.up * 1.65f, HeadRotation = facing, RodButt = feet + facing * new Vector3(.1f, 1.1f, .3f), RodRotation = facing * Quaternion.Euler(-raise, 0, 0), HasPose = true };
            }
            public void Dispose() => Sim.Dispose();
        }

        [Test] public void A_player_drops_the_rig_to_the_bottom_and_winds_it_back()
        {
            using var t = new Trip(0, 0); var rod = t.Sim.Rods.Find(Me); for (int i = 0; i < 60; i++) t.Step(); Assert.AreEqual(RigState.AtRod, rod.State); t.Mine.Reel = new ReelHands { FreeSpool = true };
            while (t.Now < 40 && !rod.OnBottom) t.Step(); double down = t.Now - 1; Assert.IsTrue(rod.OnBottom, "never reached the bottom"); float depth = -rod.Sinker.y; Assert.That(depth, Is.InRange(12f, 24f)); t.Mine.Reel = new ReelHands { Crank = 1 }; double from = t.Now;
            while (t.Now < from + 60 && rod.State == RigState.Out) t.Step(); double up = t.Now - from; TestContext.WriteLine($"{depth * 3.28f:0} ft: down in {down:0.0} s, up in {up:0.0} s; {string.Join(" ", t.Told)}"); Assert.AreEqual(RigState.AtRod, rod.State, "never came back"); Assert.Less(up, 20, "the wait for the rig has to stay short");
        }

        [Test] public void Fish_are_there_again_after_a_change_of_world()
        {
            using var t = new Trip(0, 40); for (int i = 0; i < 30; i++) t.Step(); int before = t.Sim.Fish.Count; Assert.Greater(before, 25); t.Sim.NewWorld(); t.Stock(40); for (int i = 0; i < 30; i++) t.Step(); Assert.AreEqual(before, t.Sim.Fish.Count);
        }

        [Test] public void A_rod_survives_an_angler_who_is_suddenly_somewhere_else()
        {
            foreach (float far in new[] { .5f, 2f, 10f, 60f })
            {
                using var t = new Trip(0, 0); for (int i = 0; i < 120; i++) t.Step(); t.Aside = far; for (int i = 0; i < 180; i++) t.Step(); Assert.IsFalse(t.Sim.Rods.Find(Me).RodBroken, $"the rod broke after a jump of {far} m"); Assert.IsFalse(t.Told.Contains(TackleEvent.RigLost) || t.Told.Contains(TackleEvent.SinkerLost), $"the rig was lost after a jump of {far} m");
            }
        }

        /// <summary>As when the game stands still for a moment while the player looks about: the turn that belongs to the lost time arrives in a single frame.</summary>
        [Test] public void A_quick_turn_in_a_stutter_does_not_fling_the_hanging_rig_off()
        {
            foreach (float turn in new[] { 60f, 150f, 180f })
            {
                using var t = new Trip(0, 0); for (int i = 0; i < 120; i++) t.Step(); Assert.AreEqual(RigState.AtRod, t.Sim.Rods.Find(Me).State);
                for (int swing = 0; swing < 6; swing++) { t.Turned = swing % 2 == 0 ? turn : 0; for (int i = 0; i < 27; i++) t.Step(); } for (int i = 0; i < 120; i++) t.Step();
                Assert.IsFalse(t.Told.Contains(TackleEvent.SinkerLost) || t.Told.Contains(TackleEvent.RigLost), $"the rig was flung off by turns of {turn} degrees"); Assert.AreEqual(RigState.AtRod, t.Sim.Rods.Find(Me).State, $"after turns of {turn} degrees");
            }
        }

        [Test] public void Seventeen_rods_fish_for_ten_minutes()
        {
            using var t = new Trip(16, 0); t.Reef(); var ms = new List<double>(); var bottomed = new HashSet<uint>(); var hooked = new HashSet<uint>(); var tapped = new HashSet<uint>(); t.Mine.Reel = new ReelHands { FreeSpool = true };
            while (t.Now < 600)
            {
                t.Step(); ms.Add(t.Sim.LastMs); if (t.Sim.Rods.Find(Me).OnBottom) t.Mine.Reel = default;
                foreach (var id in t.Minds.Keys) { var r = t.Sim.Rods.Find(id); Assert.IsTrue(math.all(math.isfinite(r.Bait)) && math.all(math.isfinite(r.RodTip)), $"angler {id} broke at {t.Now:0.0} s, {t.Minds[id].Now}"); if (r.State == RigState.Out && r.OnBottom) bottomed.Add(id); if (r.Fight.Fish.Contact == HookContact.Mouthed) tapped.Add(id); if (r.Fight.Fish.Contact == HookContact.Hooked) hooked.Add(id); }
            }
            ms.Sort(); TestContext.WriteLine($"one frame: {ms.Average():0.00} ms on average, {ms[(int)(ms.Count * .99)]:0.00} ms at the 99th percentile, {ms[^1]:0.00} ms at worst; {bottomed.Count} of 16 reached the bottom, {tapped.Count} felt a tap, {hooked.Count} hooked a fish, {t.Caught.Count} landed; now {string.Join(" ", t.Minds.Values.GroupBy(m => m.Now).Select(g => g.Key + " " + g.Count()))}");
            Assert.AreEqual(16, bottomed.Count, "every AI angler has to get its rig to the bottom"); Assert.GreaterOrEqual(tapped.Count, 8, "too few anglers get a tap in ten minutes"); Assert.Greater(hooked.Count, 0, "nobody hooked a fish in ten minutes");
        }
    }
}
