using System.IO;
using System.Linq;
using Leviathan.Core;
using Leviathan.Net;
using Leviathan.Tackle;
using NUnit.Framework;

namespace Leviathan.Tests
{
    /// <summary>The Jersey drift baits in the shop, the tackle box and the messages.</summary>
    public class DriftTackleTests
    {
        string[] before; [SetUp] public void Keep() { before = TackleCatalog.Models.ToArray(); TackleCatalog.Models.Clear(); }
        [TearDown] public void Back() { TackleCatalog.Models.Clear(); foreach (string m in before) TackleCatalog.Models.Add(m); }
        static void AllModels() { TackleCatalog.Models.Add("LureJighead"); foreach (var b in TackleCatalog.SoftBaits.Concat(TackleCatalog.NaturalBaits)) if (b.Model != null) TackleCatalog.Models.Add(b.Model); }

        [Test] public void TheShopAndTheRigTalkAboutTheSameBaits()
        {
            Assert.AreEqual(Baits.Soft.Length + 1, TackleCatalog.SoftBaits.Length); Assert.AreEqual(Baits.Natural.Length + 1, TackleCatalog.NaturalBaits.Length); Assert.AreEqual(Baits.Colours.Length, TackleCatalog.BaitColours.Length); Assert.AreEqual(Baits.Colours.Length, TackleCatalog.BaitTints.Length);
            for (int i = 0; i < Baits.Soft.Length; i++) StringAssert.EndsWith(Baits.Soft[i].Name.ToLowerInvariant(), TackleCatalog.SoftBaits[i + 1].Name.ToLowerInvariant()); for (int i = 0; i < Baits.Natural.Length; i++) Assert.AreEqual(Baits.Natural[i].Name, TackleCatalog.NaturalBaits[i + 1].Name);
        }
        [Test] public void ABaitWithoutAModelIsNotSoldOrLent()
        {
            var p = new PlayerProfile { Credits = 1000 }; p.Arrive(SectorId.JerseyReef); Assert.IsFalse(p.Buy(6, 1)); Assert.IsFalse(p.Buy(8, 3)); Assert.IsFalse(p.OwnedLures.Contains(TackleCatalog.Jighead)); CollectionAssert.AreEqual(new[] { 0 }, p.OwnedSoft); Assert.AreEqual(1000, p.Credits); Assert.IsTrue(p.OwnedLures.Contains(TackleCatalog.Bucktail), "the bucktail has its model already");
            AllModels(); Assert.IsTrue(p.Buy(6, 1)); Assert.IsTrue(p.Buy(8, 3)); Assert.IsFalse(p.Buy(8, 3)); Assert.AreEqual(1000 - TackleCatalog.SoftBaits[1].Price - TackleCatalog.NaturalBaits[3].Price, p.Credits);
        }
        [Test] public void JerseyLendsAReadyJig()
        {
            AllModels(); var p = new PlayerProfile(); p.Arrive(SectorId.JerseyReef); foreach (int head in new[] { TackleCatalog.Bucktail, TackleCatalog.Jighead }) { var g = new Loadout(4, 4, 1, head, 7, 1, 2, 3, 1); Assert.IsTrue(p.Owns(g)); Assert.IsTrue(g.Drifts && g.IsJig); Assert.AreEqual(3, g.LeadOunces); }
            Assert.IsFalse(p.Owns(new Loadout(4, 4, 1, TackleCatalog.Bucktail, 7, 1, 5)), "a grub has to be bought");
        }
        [Test] public void TheWholeTackleBoxGoesThroughTheWire()
        {
            var g = new Loadout(4, 4, 1, 9, 7, 1, 5, 3, 3); using var m = new MemoryStream(); using (var w = new BinaryWriter(m, System.Text.Encoding.UTF8, true)) w.Put(g); m.Position = 0; Assert.AreEqual(g, new BinaryReader(m).Gear()); Assert.AreEqual(m.Length, m.Position); Assert.IsTrue(g.Valid);
            Assert.IsFalse(new Loadout(4, 4, 1, 9, 7, 1, 6).Valid); Assert.IsFalse(new Loadout(4, 4, 1, 9, 7, 1, 0, 4).Valid); Assert.IsFalse(new Loadout(4, 4, 1, 9, 7, 1, 0, 0, 4).Valid);
        }
        [Test] public void AnOldSaveStillLoads()
        {
            var p = PlayerProfile.FromGuest("{\"Name\":\"Kari\",\"Credits\":50,\"OwnedRods\":[0,1,4],\"OwnedReels\":[0,4],\"OwnedLines\":[0,1],\"OwnedLures\":[0,8],\"OwnedWeights\":[0,3],\"OwnedLeaders\":[0,1],\"Gear\":{\"Rod\":4,\"Reel\":4,\"Line\":1,\"Lure\":8,\"Weight\":3,\"Leader\":1}}");
            Assert.AreEqual(50, p.Credits); Assert.AreEqual(new Loadout(4, 4, 1, 8, 3, 1), p.Gear); CollectionAssert.Contains(p.OwnedSoft, 0); CollectionAssert.Contains(p.OwnedNatural, 0);
        }
    }
}
