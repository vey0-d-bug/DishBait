using System.IO;
using System.Linq;
using Leviathan.Core;
using Leviathan.Net;
using Leviathan.Tackle;
using NUnit.Framework;
using UnityEngine;

namespace Leviathan.Tests
{
    /// <summary>The ruler, New Jersey's limits, the outboards of the boat menu and the wire leader.</summary>
    public class LimitTests
    {
        const float Inch = FishRuler.Inch;
        static float KgFor(SpeciesId s, float inches) { float m = inches * Inch; return Species.Get(s).LengthCoeff * m * m * m; }

        [Test] public void TheRulerReadsDownToTheLastFullEighth()
        {
            Assert.AreEqual("18 in", FishRuler.Text(18 * Inch)); Assert.AreEqual("17 7/8 in", FishRuler.Text(17.99f * Inch)); Assert.AreEqual("12 1/2 in", FishRuler.Text(12.5f * Inch)); Assert.AreEqual("12 1/4 in", FishRuler.Text(12.3f * Inch)); Assert.AreEqual("3/4 in", FishRuler.Text(.8f * Inch)); Assert.AreEqual("0 in", FishRuler.Text(0));
            for (int e = 1; e < 400; e++) Assert.AreEqual(e, FishRuler.Eighths(e / 8f * Inch), $"{e} eighths");
        }
        [Test] public void AFishOfExactlyTheLimitMayBeKept()
        {
            Assert.AreEqual(CatchVerdict.Keep, JerseyLimits.Judge(SpeciesId.SummerFlounder, 18 * Inch, 0)); Assert.AreEqual(CatchVerdict.Short, JerseyLimits.Judge(SpeciesId.SummerFlounder, 17.8f * Inch, 0)); Assert.AreEqual(CatchVerdict.Keep, JerseyLimits.Judge(SpeciesId.BlackSeaBass, 12.5f * Inch, 0)); Assert.AreEqual(CatchVerdict.Short, JerseyLimits.Judge(SpeciesId.BlackSeaBass, 12.3f * Inch, 0));
            // The length comes from the weight, and that way round must not cost the fish an eighth.
            foreach (var r in JerseyLimits.Rules) if (r.MinInches > 0) Assert.AreEqual(CatchVerdict.Keep, JerseyLimits.Judge(r.Species, Species.Get(r.Species).LengthFor(KgFor(r.Species, r.MinInches)), 0), r.Species.ToString());
        }
        [Test] public void TheDaysNumberFollowsTheDate()
        {
            int Bag(SpeciesId s, int date) => JerseyLimits.Bag(JerseyLimits.For(s), date); Assert.AreEqual(3, Bag(SpeciesId.SummerFlounder, JerseyLimits.GameDate)); Assert.AreEqual(10, Bag(SpeciesId.BlackSeaBass, JerseyLimits.GameDate)); Assert.AreEqual(5, Bag(SpeciesId.Bluefish, JerseyLimits.GameDate));
            Assert.AreEqual(1, Bag(SpeciesId.BlackSeaBass, 622)); Assert.AreEqual(10, Bag(SpeciesId.BlackSeaBass, 923)); Assert.AreEqual(15, Bag(SpeciesId.BlackSeaBass, 1231)); Assert.AreEqual(0, Bag(SpeciesId.BlackSeaBass, 514)); Assert.AreEqual(0, Bag(SpeciesId.SummerFlounder, 926)); Assert.AreEqual(CatchVerdict.Closed, JerseyLimits.Judge(SpeciesId.SummerFlounder, 1, 0, 926));
            Assert.AreEqual(CatchVerdict.BagFull, JerseyLimits.Judge(SpeciesId.Bluefish, .1f, 5)); Assert.AreEqual(CatchVerdict.Keep, JerseyLimits.Judge(SpeciesId.SmoothDogfish, .5f, 99)); Assert.AreEqual(CatchVerdict.Keep, JerseyLimits.Judge(SpeciesId.ClearnoseSkate, .3f, 99));
        }
        [Test] public void EveryFishOfTheReefHasARuleAndAnAnswer()
        {
            foreach (var s in Species.All.Where(s => s.Sectors.Contains(SectorId.JerseyReef))) { Assert.IsNotNull(JerseyLimits.For(s.Id), s.Name); foreach (CatchVerdict v in System.Enum.GetValues(typeof(CatchVerdict))) Assert.AreEqual(v == CatchVerdict.Keep, JerseyLimits.Why(v, s.Id, .3f) == null); }
            StringAssert.Contains("17 7/8 in", JerseyLimits.Why(CatchVerdict.Short, SpeciesId.SummerFlounder, 17.99f * Inch)); StringAssert.Contains("18 in", JerseyLimits.Why(CatchVerdict.Short, SpeciesId.SummerFlounder, 17.99f * Inch));
        }
        /// <summary>The game must stay playable with the limits on: enough fish of ordinary size are long enough.</summary>
        [Test] public void AnOrdinaryFishOfEachKindIsLongEnough() { foreach (var r in JerseyLimits.Rules) { var d = Species.Get(r.Species); Assert.Greater(d.LengthFor(d.TypicalKg) / Inch, r.MinInches, d.Name); } }

        static (WorldServer, ServerPlayer) Reef() { var w = TestWorld.Server(); return (w, w.Join(new PlayerProfile { Name = "Kari" }, SectorId.JerseyReef)); }
        static CatchRecord Land(WorldServer w, ServerPlayer p, SpeciesId s, float inches, bool keep = true) { p.Session.RunElsewhere(true); p.Session.LandElsewhere(Ecosystem.Guest(Species.Get(s), KgFor(s, inches))); return w.ResolveCatch(p, keep); }

        [Test] public void AShortFishGoesBackAndEarnsNothing()
        {
            var (w, p) = Reef(); int before = p.Profile.Credits; var r = Land(w, p, SpeciesId.SummerFlounder, 16); Assert.IsFalse(r.Kept); Assert.AreEqual(0, r.Value); Assert.AreEqual(before, p.Profile.Credits); Assert.AreEqual(AnglerState.Idle, p.Session.State); Assert.IsTrue(Land(w, p, SpeciesId.SummerFlounder, 19).Kept); Assert.Greater(p.Profile.Credits, before);
        }
        [Test] public void TheFourthFlounderGoesBackUntilTheNextDay()
        {
            var (w, p) = Reef(); for (int i = 0; i < 3; i++) Assert.IsTrue(Land(w, p, SpeciesId.SummerFlounder, 19).Kept); Assert.IsFalse(Land(w, p, SpeciesId.SummerFlounder, 22).Kept); Assert.IsTrue(Land(w, p, SpeciesId.BlackSeaBass, 14).Kept, "another kind has a count of its own");
            w.Clock.Seconds += WorldClock.SecondsPerDay; Assert.IsTrue(Land(w, p, SpeciesId.SummerFlounder, 19).Kept); Assert.AreEqual(1, p.Profile.Today.Kept.Count);
        }
        [Test] public void SwitchedOffEverythingMayBeKeptAndIsStillCounted()
        {
            var (w, p) = Reef(); w.SetBoat(p, 0, true); for (int i = 0; i < 4; i++) Assert.IsTrue(Land(w, p, SpeciesId.SummerFlounder, 12).Kept); w.SetBoat(p, 0, false); Assert.IsFalse(Land(w, p, SpeciesId.SummerFlounder, 19).Kept, "four are in the box already");
        }
        [Test] public void OtherPlacesHaveNoLimits() { var p = new PlayerProfile(); Assert.AreEqual(CatchVerdict.Keep, p.Judge(SpeciesId.SummerFlounder, .1f, SectorId.AlpineLake, 0)); Assert.AreEqual(CatchVerdict.Short, p.Judge(SpeciesId.SummerFlounder, .1f, SectorId.JerseyReef, 0)); }

        [Test] public void TheChoiceSurvivesASaveAndTheDaysCountDoesNot()
        {
            string path = Path.Combine(Path.GetTempPath(), "lvn_limits_" + System.Guid.NewGuid().ToString("N"), "a.json"); try
            {
                var p = new PlayerProfile { Engine = 1, NoLimits = true }; p.Today.Add(SpeciesId.Bluefish, 0); p.Save(path); var q = PlayerProfile.Load(path); Assert.AreEqual(1, q.Engine); Assert.IsTrue(q.NoLimits); Assert.AreEqual(0, q.Today.Kept.Count);
            }
            finally { Directory.Delete(Path.GetDirectoryName(path), true); }
            var guest = PlayerProfile.FromGuest("{\"Engine\":200}"); Assert.AreEqual(0, guest.Engine); Assert.IsFalse(guest.NoLimits); Assert.IsNotNull(guest.Today.Kept);
        }

        [Test] public void ABoatWearsTheOutboardsOfItsOwner()
        {
            var w = TestWorld.Server(); var a = w.Join(new PlayerProfile { Name = "A" }, SectorId.JerseyReef); var b = w.Join(new PlayerProfile { Name = "B" }, SectorId.JerseyReef); var s = w.Sectors[(int)SectorId.JerseyReef]; w.SetBoat(b, 1, false); Assert.AreEqual(0, w.EngineOf(s.Boat(a.BoatId))); Assert.AreEqual(1, w.EngineOf(s.Boat(b.BoatId))); w.SetBoat(b, 77, false); Assert.AreEqual(0, w.EngineOf(s.Boat(b.BoatId)));
            foreach (var x in s.Boats) if (x.Owner == 0) Assert.AreEqual(0, w.EngineOf(x));
        }
        [Test] public void TheBoatMenuReachesTheServerAndTheBoat()
        {
            using var server = new NetServer(TestWorld.Server(), 0); using var c = new NetClient("127.0.0.1", server.Port, "Kari", new string('k', 32), SectorId.JerseyReef);
            void Run(int n) { for (int i = 0; i < n; i++) { server.Step(NetServer.Tick); c.Update(NetServer.Tick); System.Threading.Thread.Sleep(1); } }
            for (int i = 0; i < 400 && !(c.Ready && c.Boats.Count > 0); i++) Run(1); Assert.IsTrue(c.Ready, c.Error); c.SetBoat(1, true); Run(60); Assert.AreEqual(1, c.Profile.Engine); Assert.IsTrue(c.Profile.NoLimits); Assert.IsTrue(c.Boats.Values.Any(t => t.B.Owner == c.Id && t.B.Engine == 1)); Assert.IsTrue(c.Boats.Values.Where(t => t.B.Owner != c.Id).All(t => t.B.Engine == 0));
        }

        [Test] public void TheWireLeaderOfTheShopIsTheOneOfTheRodSimulation()
        {
            int i = System.Array.FindIndex(TackleCatalog.Leaders, l => l.Line?.Material == LineMaterial.Wire); Assert.Greater(i, 0); var shop = TackleCatalog.Leaders[i]; var sim = LineSpec.WireLeader; Assert.AreEqual(sim.Diameter * 1000, shop.Line.DiameterMm, 1e-4); Assert.AreEqual(sim.BreakN, shop.Line.BreakKg * 9.81, 2); Assert.AreEqual(sim.StretchAtBreak * 100, shop.Line.StretchPercent, 1e-3); Assert.AreEqual(sim.AbrasionResistance, shop.Line.AbrasionResistance, 1e-4);
            var p = new PlayerProfile { Credits = shop.Price }; Assert.IsTrue(p.Buy(5, i)); Assert.AreEqual(0, p.Credits); Assert.IsTrue(p.Owns(new Loadout(4, 4, 1, 8, 3, i))); Assert.IsFalse(new Loadout(4, 4, 1, 8, 3, TackleCatalog.Leaders.Length).Valid);
        }
    }
}
