using System.Linq;
using Leviathan.Client;
using Leviathan.Core;
using NUnit.Framework;

namespace Leviathan.Tests
{
    public class PlaceModelTests
    {
        [Test] public void EveryFishIsThereWhereItLives()
        {
            foreach (var s in Species.All) { string m = FishView.ModelOf(s.Id); Assert.IsNotNull(m, s.Name); foreach (var place in s.Sectors) { Assert.IsTrue(PlaceModels.Here(m, place), $"{s.Name} in {place}"); Assert.IsTrue(PlaceModels.Here("New" + m, place), $"the new {s.Name} in {place}"); } }
        }
        [Test] public void FishOfOtherPlacesStayOnTheShelf()
        {
            foreach (var n in new[] { "NewTrout", "Chinook", "Halibut", "Cod", "Char", "Grayling", "Leviathan", "Storm", "NewSpinBody", "NewLureCrank", "NewGuide3", "NewTipTop" }) Assert.IsFalse(PlaceModels.Here(n, SectorId.JerseyReef), n + " at the reef");
            foreach (var n in new[] { "NewFlounder", "SeaBass", "NewSkate", "NewDogfish", "NewBluefish", "NewDriftBody", "NewDriftGuide7", "NewLandingNet" }) Assert.IsFalse(PlaceModels.Here(n, SectorId.AlpineLake), n + " at the lake");
        }
        [Test] public void TheReefHasAllItsBaitsAndDriftTackle()
        {
            foreach (var b in TackleCatalog.SoftBaits.Concat(TackleCatalog.NaturalBaits)) if (b.Model != null) Assert.IsTrue(PlaceModels.Here("New" + b.Model, SectorId.JerseyReef), b.Name);
            foreach (var n in new[] { "NewDriftRodHandle", "NewDriftBody", "NewDriftSpool", "NewDriftTipTop", "LureJighead", "LureBucktail", "NewLureHiLo", "Sinker", "LandingNet" }) Assert.IsTrue(PlaceModels.Here(n, SectorId.JerseyReef), n);
        }
        [Test] public void WhatTheListDoesNotKnowIsLoadedEverywhere() { foreach (var n in new[] { "AnglerA", "BoatPlayer", "PlayerArmR", "Stereo", "Grapnel", "SomethingNew" }) Assert.IsTrue(PlaceModels.Everywhere(n), n); }
    }
}
