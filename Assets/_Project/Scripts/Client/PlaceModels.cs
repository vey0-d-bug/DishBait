using System;
using System.Linq;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// Which models belong to which place. A model that isn't needed everywhere stays on the shelf, outside the memory of the graphics card, until a place that needs it is entered. Whatever this list doesn't know counts as needed
    /// everywhere: that costs memory, but never a stutter.
    /// </summary>
    public static class PlaceModels
    {
        /// <summary>Tackle for drifting over the wrecks, and tackle for casting anywhere else.</summary>
        static readonly string[] Drift = { "LandingNet", "LureJighead", "LureBucktail", "LureHiLo", "LureRig" }, Cast = { "HandleSpin", "HandleBoat", "SpinBody", "SpinRotor", "SpinSpool", "SpinHandle", "SpinLineBraid", "SpinLineClear", "BaitBody", "BaitHandle", "BoatReel", "BoatCrank", "Bobber", "TipTop", "LureCrank", "LureSpinner", "LureSpoon", "LureFly", "LureShad", "LureJig" };
        /// <summary>The player's outboards. The other ones stay on the shelf until they are picked, or until a friend comes along with them.</summary>
        public static int Engine;
        public static readonly SectorId[] Places = (SectorId[])Enum.GetValues(typeof(SectorId));
        public static string Plain(string model) => model.StartsWith("New") ? model[3..] : model;
        public static bool Here(string model, SectorId place)
        {
            string n = Plain(model); bool fish = false; foreach (var s in Species.All) if (FishView.ModelOf(s.Id) == n) { fish = true; if (s.Sectors != null && Array.IndexOf(s.Sectors, place) >= 0) return true; } if (fish) return false;
            for (int i = 0; i < Outboards.All.Length; i++) if (Outboards.All[i].Model == n) return i == Engine && SectorInfo.IsSea(place); if (n == "Storm") return place == SectorId.NordicFjord; bool reef = place == SectorId.JerseyReef; if (Array.IndexOf(Drift, n) >= 0 || n.StartsWith("Drift") || TackleCatalog.SoftBaits.Concat(TackleCatalog.NaturalBaits).Any(b => b.Model == n)) return reef;
            return Array.IndexOf(Cast, n) < 0 && !(n.Length == 6 && n.StartsWith("Guide")) || !reef;
        }
        public static bool Everywhere(string model) => Array.TrueForAll(Places, p => Here(model, p));
    }
}
