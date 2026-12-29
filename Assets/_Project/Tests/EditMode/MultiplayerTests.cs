using System.Collections.Generic;
using System.Linq;
using Leviathan.Core;
using Leviathan.Net;
using NUnit.Framework;
using UnityEngine;

namespace Leviathan.Tests
{
    public class MultiplayerTests
    {
        static Beacon World(ulong id, ulong host, int people, long since, SectorId map = SectorId.JerseyReef, int version = 7) => new() { Id = id, Host = host, Map = map, People = people, Since = since, Version = version };
        static BoatBody Boat(float x, float z, float yaw) => new(WorldLayout.BoatMass, WorldLayout.BoatLength, WorldLayout.BoatBeam, WorldLayout.BoatThrust) { Pos = new Vector3(x, 0, z), Rot = Quaternion.Euler(0, yaw, 0) };

        [Test] public void OnlyOneOfTwoFriendsMoves()
        {
            var a = World(1, 1, 1, 100); var b = World(2, 2, 1, 50); Assert.AreEqual(2, MergeRule.Pick(a, new[] { b })); Assert.AreEqual(0, MergeRule.Pick(b, new[] { a }));
            b.Since = 100; Assert.AreEqual(0, MergeRule.Pick(a, new[] { b })); Assert.AreEqual(1, MergeRule.Pick(b, new[] { a }));
        }
        [Test] public void MoreCompanyWinsAndOtherMapsVersionsAndFullWorldsDoNot()
        {
            var a = World(1, 1, 1, 0); Assert.AreEqual(2, MergeRule.Pick(a, new[] { World(2, 2, 2, 100) })); Assert.AreEqual(0, MergeRule.Pick(a, new[] { World(2, 2, 2, 100, SectorId.NordicFjord) }));
            Assert.AreEqual(0, MergeRule.Pick(a, new[] { World(2, 2, 2, 100, version: 8) })); Assert.AreEqual(0, MergeRule.Pick(a, new[] { World(2, 2, MergeRule.MaxPeople, 100) }));
        }
        [Test] public void DamagedBeaconsAreIgnored()
        {
            Assert.IsTrue(Beacon.TryParse(5, World(5, 9, 3, 77).ToString(), out var b)); Assert.AreEqual(World(5, 9, 3, 77), b);
            foreach (var s in new[] { null, "", "1;2;3", "7;5;99;1;1", "7;5;1;0;1", "7;0;1;1;1", "a;b;c;d;e", "7;5;-1;1;1" }) Assert.IsFalse(Beacon.TryParse(5, s, out _), s);
        }
        [Test] public void LinkKeepsEventsInOrderAndMayDropPositions()
        {
            var (a, b) = MemoryLink.Pair(1, 2, .3); for (int i = 0; i < 500; i++) { int k = i; a.Send(Msg.Feed, w => w.Write(k)); a.SendFast(Msg.World, w => w.Write(k)); }
            var seen = new List<int>(); int fast = 0; b.Poll((m, r) => { if (m == Msg.Feed) seen.Add(r.ReadInt32()); else fast++; }); Assert.IsTrue(seen.SequenceEqual(Enumerable.Range(0, 500))); Assert.Less(fast, 450); Assert.Greater(fast, 250);
        }
        [TestCase(0f)] [TestCase(180f)] [TestCase(30f)] public void TiedBoatsStayAlongsideInAStorm(float yaw)
        {
            var w = WeatherState.Of(WeatherPreset.Cat4Storm); var sea = new OceanFft(9, w.WindSpeed, w.WindDirection); BoatBody a = Boat(0, 0, 0), b = Boat(4.6f, 1, yaw); var m = Mooring.TryTie(a, b, out var why); Assert.IsNotNull(m, why);
            for (int i = 0; i < 60 * 40; i++) { sea.Evaluate(i / 60.0); a.Step(1 / 60f, sea.HeightAt); b.Step(1 / 60f, sea.HeightAt); m.Step(1 / 60f); Mooring.Bump(a, b); if (i > 1200) Assert.That(Mooring.Gap(a, b, out _, out _, out _), Is.InRange(-.6f, 2f)); }
        }
        [Test] public void BoatsBumpInsteadOfPassingThrough()
        {
            BoatBody a = Boat(0, -25, 0), b = Boat(.5f, 5, 90); a.Throttle = 1; for (int i = 0; i < 1200; i++) { a.Step(1 / 60f, (_, _) => 0); b.Step(1 / 60f, (_, _) => 0); Mooring.Bump(a, b); Assert.Greater(Mooring.Gap(a, b, out _, out _, out _), -1f); }
        }
        [Test] public void TyingUpNeedsToBeCloseAndSlow() { Assert.IsNull(Mooring.TryTie(Boat(0, 0, 0), Boat(12, 0, 0), out _)); var b = Boat(4, 0, 0); b.Vel = new Vector3(3, 0, 0); Assert.IsNull(Mooring.TryTie(Boat(0, 0, 0), b, out _)); }
    }
}
