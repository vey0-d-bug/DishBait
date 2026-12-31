using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.FishSim;
using Leviathan.Net;
using Leviathan.Reef;
using Leviathan.Tackle;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.Friends
{
    /// <summary>Friends on the Jersey reef, each with the whole simulation on their own PC, over the real server and client.</summary>
    public class FriendsTests
    {
        /// <summary>Every fish is run by one PC. For the moment that it is on its way it is run by none, never by two.</summary>
        static void OneOwner(Bay b) { var seen = new Dictionary<uint, string>(); foreach (var p in b.Pcs) if (!p.Stopped && p.On) foreach (var f in p.Run()) { Assert.IsFalse(seen.TryGetValue(f.Id, out var who), $"fish {f.Id} is run by {who} and by {p.Name}"); seen[f.Id] = p.Name; } }

        [Test] public void Alone_it_is_the_same_reef_and_nothing_is_sent()
        {
            using var b = new Bay(4); var a = b.Join("Ada", 0, 0); b.Settle(); Assert.IsTrue(a.Friends.IsKeeper); Assert.AreEqual(0u, a.Sim.Session.LocalPlayer); Assert.AreEqual(1, a.Stocked); Assert.Greater(a.Run().Length, 250); var out_ = b.World.Players.Values.Where(p => p.IsBot && p.Sector == SectorId.JerseyReef && p.BoatId >= 0).ToArray(); Assert.Greater(out_.Length, 0, "no AI angler came along"); foreach (var p in out_) Assert.IsTrue(p.Session.Elsewhere, $"the rod of {p.Name} doesn't run on the player's PC");
            long safe = a.Link.Safe; b.For(5); Assert.LessOrEqual(a.Link.Safe - safe, 2, "nobody is there to be told anything"); Assert.AreEqual(a.Sim.Fish.Count, a.Run().Length);
        }

        [Test] public void A_friend_sees_the_same_fish_and_the_same_water()
        {
            using var b = new Bay(); var a = b.Join("Ada", 0, 0); b.For(20); /* alone for longer than the server waits for a silent keeper */ var c = b.Join("Bo", .05, .01, .02); b.Settle(); Assert.AreEqual(a, b.Keeper); Assert.AreEqual(c.Me, c.Sim.Session.LocalPlayer); Assert.AreEqual(0, c.Stocked, "a guest doesn't fill the reef again"); Assert.AreEqual(0, c.Run().Length); b.For(20); Assert.AreEqual(a, b.Keeper, "the one who was here first isn't the keeper any more");
            var here = a.Run().ToDictionary(f => f.Id); var there = c.All(); float3 head = c.Sim.Rods.Find(c.Me).RodTip; int near = here.Values.Count(f => math.distance(f.Pos.xz, head.xz) < 25), shown = there.Count(f => math.distance(f.Position.xz, head.xz) < 25); Assert.Greater(near, 10); Assert.That(shown, Is.InRange(near * .93, near * 1.07));
            double worst = 0, sum = 0; int n = 0; foreach (var f in there) if (here.TryGetValue(f.FishId, out var g) && math.distance(f.Position.xz, head.xz) < 25) { double d = math.distance(f.Position, g.Pos); worst = Math.Max(worst, d); sum += d; n++; Assert.AreEqual(g.Species, f.Species); Assert.AreEqual(FishSpecies.Get(g.Species).LengthFor(g.Kg), f.LengthM, .01f); }
            TestContext.WriteLine($"{n} fish within 25 m, on average {sum / n * 100:0.0} cm from where the keeper has them, at worst {worst * 100:0} cm; {there.Length} shown in all"); Assert.Less(sum / n, .05); Assert.Less(worst, .6);
            var wa = a.Sim.Sea.State; var wc = c.Sim.Sea.State; Assert.AreEqual(wa.SurfaceTempC, wc.SurfaceTempC, .05f); Assert.AreEqual(wa.ThermoclineDepth, wc.ThermoclineDepth, .1f); Assert.AreEqual(wa.Ntu, wc.Ntu, .05f); var p = new float3(10, -8, 10); Assert.Less(math.distance(a.Sim.Sea.Sample(p).Flow, c.Sim.Sea.Sample(p).Flow), .02f); OneOwner(b);
        }

        /// <summary>The whole way: a free fish on the keeper's PC finds the guest's bait, the guest feels it, fights it, nets it, and it stands in the guest's logbook.</summary>
        [TestCase(.03, .005, 0.0, 1, TestName = "A_guest_catches_a_fish_on_a_good_connection")] [TestCase(.12, .04, .1, 1, TestName = "A_guest_catches_a_fish_on_a_poor_connection")] public void A_guest_catches_a_fish(double delay, double jitter, double loss, int crowd)
        {
            using var b = new Bay(); var a = b.Join("Ada", 0, 0, 0, crowd); b.For(1); var c = b.Join("Bo", delay, jitter, loss, crowd); b.Settle(); int fish = a.Run().Length; bool fighting = false, net = false, inNet = false; int drawnFar = 0, frames = 0; double off = 0;
            bool got = b.Until(() => c.Caught.Count > 0, 900, () =>
            {
                b.Tempt(c); if (((int)(b.Now * 60)) % 30 == 0) OneOwner(b); if (!c.HasFish) return; fighting |= b.World.Players[c.Me].Session.State == AnglerState.Fighting && a.Net.Players[c.Me].B.State == AnglerState.Fighting; net |= a.Friends.Share.TryGetNet(c.Me, out _, out bool has, out _); inNet |= has;
                c.Sim.Fish.TryGetCatch(c.Me, out var v); var seen = a.All().FirstOrDefault(f => f.FishId == v.FishId); if (seen.FishId == 0) { drawnFar++; return; } frames++; off += math.distance(seen.Position, v.Middle);
            });
            TestContext.WriteLine($"after {b.Now:0} s: {b.Tempted} flounder put near the bait, {a.Friends.Share.BitesOut} bites handed over, {c.Friends.Share.BitesIn} felt, {c.Friends.Share.BitesLate} too late, {c.Hooks} hooked, {c.Caught.Count} landed; the keeper saw the hooked fish {off / Math.Max(1, frames) * 100:0} cm from where it was; {c.Link.Bytes / b.Now / 1000:0.0} kB/s from the guest"); Assert.IsTrue(got, "the guest caught nothing in 15 minutes: " + b.How(c));
            Assert.IsTrue(fighting, "nobody else saw the fight"); Assert.IsTrue(net, "nobody else saw the net"); Assert.IsTrue(inNet, "nobody else saw the fish in the net"); Assert.AreEqual(0, drawnFar, "the keeper lost sight of the fish"); Assert.Less(off / frames, .5);
            uint id = c.Caught[0].FishId; b.For(3); Assert.IsFalse(a.Sim.Fish.Knows(id), "the landed fish still swims on the keeper's PC"); Assert.AreEqual(1, b.World.Players[c.Me].Profile.Logbook.Count); Assert.AreEqual(c.Booked[0].Kg, b.World.Players[c.Me].Profile.Logbook[0].Kg, .01f); Assert.AreEqual(1, a.Net.Feed.Count(f => f.Angler == "Bo")); Assert.AreEqual(1, a.Newcomers - a.Caught.Count, "another fish may come for the kept one"); Assert.AreEqual(0, a.Friends.Share.Bad + c.Friends.Share.Bad); Assert.AreEqual(fish + b.Tempted - 1 - a.Caught.Count, a.Run().Length + c.Run().Length); OneOwner(b);
        }

        [Test] public void A_fish_that_gets_off_swims_on_with_the_keeper()
        {
            using var b = new Bay(); var a = b.Join("Ada", 0, 0); b.For(30); var c = b.Join("Bo", .06, .02, .05); b.Settle(); a.Rod.ResetLine(); Assert.IsTrue(b.Until(() => c.HasFish, 600, () => b.Tempt(c)), "no fish: " + b.How(c)); double bit = a.Sim.Time; Assert.Greater(bit - c.Sim.Time, 20, "this test wants two clocks that differ"); c.Sim.Fish.TryGetCatch(c.Me, out var f); uint id = f.FishId; Assert.IsFalse(a.Sim.Fish.Runs(id)); b.For(2); Assert.IsTrue(c.Sim.Fish.Runs(id), $"it got off by itself, or the keeper took it: a runs {a.Sim.Fish.Runs(id)}, c runs {c.Sim.Fish.Runs(id)}, {b.How(c)}"); c.Rod.ResetLine(); Assert.IsTrue(b.Until(() => a.Sim.Fish.Runs(id), 3), $"the fish that got off never came back: it is {string.Join("; ", c.Run().Where(x => x.Id == id).Select(x => $"{x.Activity} {x.Contact} bones {x.HasBones} at {x.Pos}"))} with the guest, whose bait is at {c.Rod.Bait}; the keeper knows it {a.Sim.Fish.Knows(id)}, bad {a.Friends.Share.Bad}"); Assert.IsFalse(c.Sim.Fish.Runs(id));
            var p = new byte[FishModule.PacketBytes]; a.Sim.Fish.Pack(id, 0, p); var core = FishModule.Peek(p); Assert.Greater(core.M0.Fear, 0, "it forgot the hook"); double last = 0; foreach (var m in core.Memories) last = Math.Max(last, m.When); Assert.That(last, Is.InRange(bit - 5, a.Sim.Time + .1), "its memory is on another clock"); Assert.Less(core.White, 1f); OneOwner(b);
        }


        [Test] public void A_fish_that_is_let_go_swims_on_with_the_keeper()
        {
            using var b = new Bay(); var a = b.Join("Ada", 0, 0); b.For(1); var c = b.Join("Bo", .06, .02, .05); c.Keep = false; b.Settle(); var heard = new List<(bool Landed, float3 At, float Kg)>(); a.Friends.Share.Moment += (l, at, kg) => heard.Add((l, at, kg)); a.Rod.ResetLine();
            Assert.IsTrue(b.Until(() => c.Caught.Count > 0, 900, () => b.Tempt(c)), "nothing landed: " + b.How(c)); uint id = c.Caught[0].FishId; Assert.IsTrue(b.Until(() => a.Sim.Fish.Runs(id), 6), "the fish that was let go never came back"); b.For(.5); Assert.IsTrue(c.All().Any(x => x.FishId == id), $"the guest doesn't see the fish swim off: {string.Join("; ", a.Run().Where(x => x.Id == id).Select(x => $"{x.Pos} {x.Vel} {x.Activity} bones {x.HasBones}"))}, the guest at {c.Rod.RodTip}, knows {c.Sim.Fish.Knows(id)}, runs {c.Sim.Fish.Runs(id)}, sees {c.All().Length}, bad {c.Friends.Share.Bad}"); Assert.AreEqual(2, heard.Count); Assert.IsTrue(heard[0].Landed); Assert.IsFalse(heard[1].Landed); Assert.AreEqual(c.Caught[0].Kg, heard[0].Kg, .001f); Assert.Less(math.distance(heard[0].At.xz, c.Rod.RodTip.xz), 6); Assert.AreEqual(0, heard[1].At.y); Assert.AreEqual(0, a.Newcomers - a.Caught.Count); OneOwner(b);
        }

        [Test] public void When_the_keeper_stops_the_next_one_gets_every_fish()
        {
            using var b = new Bay(6); var a = b.Join("Ada", .02, .01, .02); b.For(1); var c = b.Join("Bo", .04, .01, .02); var d = b.Join("Cy", .06, .02, .02); b.Settle(); b.For(30); var before = a.Run().ToDictionary(f => f.Id); a.Stop(); Assert.IsTrue(b.Until(() => c.Friends.IsKeeper, 3)); b.For(1); Assert.AreEqual(0, c.Stocked, "the reef was filled again"); var after = c.Run().Concat(d.Run()).ToDictionary(f => f.Id);
            Assert.AreEqual(before.Count, before.Keys.Count(after.ContainsKey), "fish were lost"); Assert.AreEqual(before.Count, after.Count); int far = before.Values.Count(f => math.distance(after[f.Id].Pos, f.Pos) > 4); Assert.AreEqual(0, far, "fish jumped"); Assert.AreEqual(1, c.Fresh, "the new keeper's own cast was thrown away"); Assert.AreEqual(c.Me, d.Friends.Share.KeeperId); Assert.AreEqual(0u, c.Sim.Session.LocalPlayer);
            b.For(5); Assert.Greater(b.World.Players.Values.Count(p => p.IsBot && p.Session.Elsewhere), 0, "the AI anglers' rods didn't move along"); Assert.Greater(d.All().Length, 20); a.Fishing = true; Assert.IsTrue(b.Until(() => a.On && a.Friends.In, 5)); b.For(3); Assert.IsFalse(a.Friends.IsKeeper); Assert.AreEqual(0, a.Run().Length); Assert.Greater(a.All().Length, 20); OneOwner(b); Assert.AreEqual(0, a.Friends.Share.Bad + c.Friends.Share.Bad + d.Friends.Share.Bad);
        }

        [Test] public void When_the_keepers_PC_dies_the_fish_in_sight_stay()
        {
            using var b = new Bay(); var a = b.Join("Ada", .02); b.For(1); var c = b.Join("Bo", .04, .01); b.Settle(); b.For(10); int was = a.Run().Length; var near = c.All().ToDictionary(f => f.FishId); a.Stopped = true; a.Link.Dead = true; Assert.IsTrue(b.Until(() => c.Friends.IsKeeper, 12), "nobody took over"); b.For(.1);
            var now = c.Run(); Assert.AreEqual(1, c.Stocked); Assert.That(now.Length, Is.InRange(was - 25, was + 25)); Assert.AreEqual(now.Length, now.Select(f => f.Id).Distinct().Count()); TestContext.WriteLine($"{near.Count} were in sight, {now.Count(f => near.ContainsKey(f.Id))} of them are still there, {now.Length} fish in all"); Assert.GreaterOrEqual(now.Count(f => near.ContainsKey(f.Id)), near.Count * .85); b.For(5); Assert.IsTrue(c.On);
        }

        [Test] public void When_a_guest_is_cut_off_the_fish_comes_back()
        {
            using var b = new Bay(); var a = b.Join("Ada", 0, 0); b.For(1); var c = b.Join("Bo", .04, .01); b.Settle(); Assert.IsTrue(b.Until(() => c.HasFish, 600, () => b.Tempt(c)), "no fish: " + b.How(c)); c.Sim.Fish.TryGetCatch(c.Me, out var f); b.For(1); c.Stopped = true; c.Link.Close(); Assert.IsTrue(b.Until(() => a.Sim.Fish.Runs(f.FishId), 3), "the fish is gone with the guest"); Assert.IsFalse(a.Friends.Company); b.For(2); Assert.IsFalse(a.Sim.Lines.IsFar(c.Me));
        }

        [Test] public void Three_friends_and_AI_anglers_fish_for_five_minutes()
        {
            using var b = new Bay(8); var a = b.Join("Ada", 0, 0); b.For(1); var c = b.Join("Bo", .04, .01, .02); var d = b.Join("Cy", .09, .03, .05); b.Settle(); double from = b.Now; long up = c.Link.Bytes, all = 0; int t = 0; b.For(300, () => { b.Tempt(c, false); b.Tempt(d, false); if (++t % 60 == 0) { OneOwner(b); all = Math.Max(all, a.Run().Length); } }); double s = b.Now - from;
            TestContext.WriteLine($"bites handed over {a.Friends.Share.BitesOut}, felt {c.Friends.Share.BitesIn} and {d.Friends.Share.BitesIn}, late {c.Friends.Share.BitesLate + d.Friends.Share.BitesLate}; hooked {a.Hooks} {c.Hooks} {d.Hooks}; landed {a.Caught.Count} {c.Caught.Count} {d.Caught.Count}, AI {a.Booked.Count - a.Caught.Count}; guest sends {(c.Link.Bytes - up) / s / 1000:0.0} kB/s; slowest frame {a.Slowest:0.0} {c.Slowest:0.0} {d.Slowest:0.0} ms");
            Assert.AreEqual(0, a.Friends.Share.Bad + c.Friends.Share.Bad + d.Friends.Share.Bad); Assert.AreEqual(0, a.Sim.Fish.Resets + c.Sim.Fish.Resets + d.Sim.Fish.Resets); Assert.Greater(a.Friends.Share.BitesOut, 0, "no fish took a guest's bait");
        }

        [Test] public void Over_real_sockets_to_a_server_of_its_own()
        {
            using var b = new Bay(); var a = b.Dial("Ada"); var c = b.Dial("Bo"); Assert.IsTrue(b.Until(() => a.On && c.On && a.Net.UsingUdp && c.Net.UsingUdp, 20, () => System.Threading.Thread.Sleep(1)), "didn't get in"); b.For(5, () => System.Threading.Thread.Sleep(1)); var k = b.Keeper; var g = k == a ? c : a; Assert.Greater(g.All().Length, 20); Assert.AreEqual(0, g.Run().Length); Assert.IsTrue(k.Sim.Lines.IsFar(g.Me)); Assert.AreEqual(0, k.Friends.Share.Bad + g.Friends.Share.Bad); OneOwner(b);
        }

        [Test] public void The_server_lets_nobody_speak_for_another()
        {
            using var b = new Bay(2); var a = b.Join("Ada", 0, 0); b.For(1); var c = b.Join("Bo", 0, 0); b.Settle(); uint bot = b.World.Players.Values.First(p => p.IsBot).Id; c.Net.ReefRun(a.Me, false); c.Net.ReefRun(bot, false); c.Net.ReefCatch(a.Me, SpeciesId.SummerFlounder, 3); c.Net.ReefCatch(bot, SpeciesId.SummerFlounder, 3); c.Net.ReefCatch(c.Me, SpeciesId.Leviathan, 3000); b.For(.2);
            Assert.IsTrue(a.Friends.In); Assert.IsTrue(b.World.Players[bot].Session.Elsewhere); foreach (uint id in new[] { a.Me, bot, c.Me }) Assert.AreNotEqual(AnglerState.TrophyReveal, b.World.Players[id].Session.State); c.Net.ReefCatch(c.Me, SpeciesId.SummerFlounder, 9999); b.For(.2); Assert.AreEqual(Species.Get(SpeciesId.SummerFlounder).MaxKg, b.World.Players[c.Me].Session.Hooked.Kg, .01f);
        }

        [Test] public void Broken_messages_do_no_harm()
        {
            using var b = new Bay(); var a = b.Join("Ada", 0, 0); b.For(1); var c = b.Join("Bo", 0, 0); b.Settle(); var dice = new System.Random(4); int fish = a.Run().Length;
            foreach (var (to, from) in new[] { (a, c), (c, a) }) for (int i = 0; i < 20000; i++) { var data = new byte[dice.Next(0, 1300)]; dice.NextBytes(data); if (data.Length > 0) data[0] = (byte)(dice.Next(0, 14) is var d && d == 13 ? 14 : d); to.Friends.Share.Hear(from.Me, data); } // all but the handing over of all fish, which only a keeper that leaves sends
            b.For(3); foreach (var p in new[] { a, c }) { Assert.IsTrue(math.all(math.isfinite(p.Rod.Bait)) && math.all(math.isfinite(p.Rod.RodTip))); foreach (var f in p.All()) Assert.IsTrue(math.all(math.isfinite(f.Position))); } Assert.AreEqual(fish, a.Run().Length);
        }
    }
}
