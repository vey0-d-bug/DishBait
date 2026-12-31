using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Leviathan.Core
{
    public enum SpeciesId : byte { RainbowTrout, AlpineGrayling, ChinookSalmon, LakeChar, GiantFjordCod, AtlanticHalibut, Leviathan, SummerFlounder, BlackSeaBass, /* 9 is kept for the Atlantic salmon */ SmoothDogfish = 10, ClearnoseSkate, Bluefish }
    public enum LureType : byte { Crankbait, Spinner, Spoon, Fly, SoftShad, Jig, DeepRig }

    public sealed class SpeciesDef
    {
        public SpeciesId Id; public string Name; public SectorId[] Sectors;
        public float MinKg, TypicalKg, MaxKg, TrophyKg;
        public float LengthCoeff;              // kg = LengthCoeff * metres^3
        public float TempOpt, TempWidth, MinOxygen;
        public float DepthMin, DepthMax;
        public float Strength;                 // peak thrust, newtons per kg^(2/3)
        public float Endurance;                // 0..1
        public float Wariness, Aggression;     // 0..1
        public float LightPreference;          // 0 deep dark .. 1 bright shallows
        public float HatchFeeding, JumpChance;
        public float BasePrice;                // credits per kg
        public int Population;
        public Dictionary<LureType, float> LureAffinity;
        public float LengthFor(float kg) => Mathf.Pow(kg / LengthCoeff, 1f / 3f);
        /// <summary>Lies on the sand and feeds there.</summary>
        public bool Bottom;
        public bool IsBoss => Id == SpeciesId.Leviathan;
    }

    public static class Species
    {
        static Dictionary<LureType, float> A(float crank, float spin, float spoon, float fly, float shad, float jig, float deep) => new()
        { { LureType.Crankbait, crank }, { LureType.Spinner, spin }, { LureType.Spoon, spoon }, { LureType.Fly, fly }, { LureType.SoftShad, shad }, { LureType.Jig, jig }, { LureType.DeepRig, deep } };
        static readonly SectorId[] Fresh = { SectorId.AlpineLake, SectorId.TimberlineMarina, SectorId.ChinookRun };
        static readonly SectorId[] Sea = { SectorId.NordicFjord };

        public static readonly SpeciesDef[] All =
        {
            new() { Id = SpeciesId.RainbowTrout, Name = "Rainbow Trout", Sectors = Fresh, MinKg = 0.3f, TypicalKg = 1.6f, MaxKg = 11f, TrophyKg = 5f, LengthCoeff = 12.5f, TempOpt = 12, TempWidth = 5, MinOxygen = 6,
                DepthMin = 0.6f, DepthMax = 9, Strength = 17, Endurance = 0.55f, Wariness = 0.55f, Aggression = 0.6f, LightPreference = 0.7f, HatchFeeding = 0.8f, JumpChance = 0.5f, BasePrice = 14, Population = 46,
                LureAffinity = A(1f, 0.95f, 0.7f, 0.9f, 0.6f, 0.4f, 0.05f) },
            new() { Id = SpeciesId.AlpineGrayling, Name = "Alpine Grayling", Sectors = Fresh, MinKg = 0.15f, TypicalKg = 0.7f, MaxKg = 2.9f, TrophyKg = 1.8f, LengthCoeff = 9.5f, TempOpt = 10, TempWidth = 4, MinOxygen = 7,
                DepthMin = 0.5f, DepthMax = 6, Strength = 13, Endurance = 0.4f, Wariness = 0.65f, Aggression = 0.45f, LightPreference = 0.85f, HatchFeeding = 1f, JumpChance = 0.25f, BasePrice = 19, Population = 40,
                LureAffinity = A(0.25f, 0.8f, 0.35f, 1f, 0.2f, 0.35f, 0.02f) },
            new() { Id = SpeciesId.ChinookSalmon, Name = "Chinook Salmon", Sectors = new[] { SectorId.AlpineLake, SectorId.TimberlineMarina, SectorId.NordicFjord, SectorId.ChinookRun }, MinKg = 3f, TypicalKg = 9.5f, MaxKg = 45f, TrophyKg = 20f, LengthCoeff = 13f, TempOpt = 10, TempWidth = 4, MinOxygen = 6.5f,
                DepthMin = 2, DepthMax = 26, Strength = 23, Endurance = 0.85f, Wariness = 0.45f, Aggression = 0.65f, LightPreference = 0.45f, HatchFeeding = 0.1f, JumpChance = 0.35f, BasePrice = 24, Population = 22,
                LureAffinity = A(0.8f, 0.7f, 1f, 0.3f, 0.75f, 0.5f, 0.3f) },
            new() { Id = SpeciesId.LakeChar, Name = "Lake Char", Sectors = new[] { SectorId.AlpineLake, SectorId.TimberlineMarina }, MinKg = 0.8f, TypicalKg = 3.4f, MaxKg = 28f, TrophyKg = 10f, LengthCoeff = 11.5f, TempOpt = 7, TempWidth = 3.5f, MinOxygen = 6,
                DepthMin = 7, DepthMax = 60, Strength = 15, Endurance = 0.7f, Wariness = 0.5f, Aggression = 0.5f, LightPreference = 0.15f, HatchFeeding = 0.05f, JumpChance = 0.02f, BasePrice = 21, Population = 24,
                LureAffinity = A(0.5f, 0.35f, 0.95f, 0.05f, 0.8f, 1f, 0.5f) },
            new() { Id = SpeciesId.GiantFjordCod, Name = "Giant Fjord Cod", Sectors = Sea, MinKg = 4f, TypicalKg = 13f, MaxKg = 48f, TrophyKg = 26f, LengthCoeff = 11f, TempOpt = 6.5f, TempWidth = 3.5f, MinOxygen = 5,
                DepthMin = 18, DepthMax = 140, Strength = 13, Endurance = 0.5f, Wariness = 0.25f, Aggression = 0.75f, LightPreference = 0.1f, HatchFeeding = 0, JumpChance = 0, BasePrice = 11, Population = 44,
                LureAffinity = A(0.2f, 0.1f, 0.5f, 0, 0.85f, 1f, 0.9f) },
            new() { Id = SpeciesId.AtlanticHalibut, Name = "Monster Atlantic Halibut", Sectors = Sea, MinKg = 12f, TypicalKg = 48f, MaxKg = 260f, TrophyKg = 110f, LengthCoeff = 13.5f, TempOpt = 6, TempWidth = 3, MinOxygen = 5,
                DepthMin = 35, DepthMax = 180, Strength = 19, Endurance = 0.9f, Wariness = 0.4f, Aggression = 0.55f, LightPreference = 0.05f, HatchFeeding = 0, JumpChance = 0, BasePrice = 31, Population = 12,
                LureAffinity = A(0.05f, 0.02f, 0.3f, 0, 0.8f, 0.8f, 1f) },
            new() { Id = SpeciesId.Leviathan, Name = "Apex Leviathan", Sectors = Sea, MinKg = 900f, TypicalKg = 1400f, MaxKg = 2600f, TrophyKg = 900f, LengthCoeff = 6.5f, TempOpt = 6, TempWidth = 9, MinOxygen = 3,
                DepthMin = 25, DepthMax = 170, Strength = 17, Endurance = 1f, Wariness = 0.1f, Aggression = 0.9f, LightPreference = 0.05f, HatchFeeding = 0, JumpChance = 0.05f, BasePrice = 60, Population = 1,
                LureAffinity = A(0.05f, 0, 0.2f, 0, 0.5f, 0.6f, 1f) },
            new() { Id = SpeciesId.SummerFlounder, Name = "Summer Flounder", Sectors = new[] { SectorId.JerseyReef }, MinKg = 0.4f, TypicalKg = 1.5f, MaxKg = 10f, TrophyKg = 4.5f, LengthCoeff = 11f, TempOpt = 14, TempWidth = 5, MinOxygen = 4.5f, Bottom = true,
                DepthMin = 5, DepthMax = 45, Strength = 14, Endurance = 0.5f, Wariness = 0.35f, Aggression = 0.7f, LightPreference = 0.2f, HatchFeeding = 0, JumpChance = 0, BasePrice = 26, Population = 44,
                LureAffinity = A(0.1f, 0.1f, 0.45f, 0, 1f, 1f, 0.6f) },
            new() { Id = SpeciesId.BlackSeaBass, Name = "Black Sea Bass", Sectors = new[] { SectorId.JerseyReef }, MinKg = 0.25f, TypicalKg = 0.9f, MaxKg = 4.5f, TrophyKg = 2.3f, LengthCoeff = 13.3f, TempOpt = 14, TempWidth = 5, MinOxygen = 4.5f,
                DepthMin = 7, DepthMax = 38, Strength = 17, Endurance = 0.45f, Wariness = 0.3f, Aggression = 0.85f, LightPreference = 0.25f, HatchFeeding = 0, JumpChance = 0, BasePrice = 18, Population = 48,
                LureAffinity = A(0.2f, 0.2f, 0.6f, 0, 0.7f, 1f, 0.7f) },
            // Sizes and body measures of these three are those of FishSpecies, where the sources stand.
            new() { Id = SpeciesId.SmoothDogfish, Name = "Smooth Dogfish", Sectors = new[] { SectorId.JerseyReef }, MinKg = 0.5f, TypicalKg = 2.4f, MaxKg = 9f, TrophyKg = 4f, LengthCoeff = 3.4f, TempOpt = 17, TempWidth = 8, MinOxygen = 2, Bottom = true,
                DepthMin = 5, DepthMax = 45, Strength = 15, Endurance = 0.7f, Wariness = 0.12f, Aggression = 0.6f, LightPreference = 0.1f, HatchFeeding = 0, JumpChance = 0, BasePrice = 5, Population = 14,
                LureAffinity = A(0.02f, 0, 0.05f, 0, 0.3f, 0.5f, 1f) },
            new() { Id = SpeciesId.ClearnoseSkate, Name = "Clearnose Skate", Sectors = new[] { SectorId.JerseyReef }, MinKg = 0.3f, TypicalKg = 1.5f, MaxKg = 3.6f, TrophyKg = 2.6f, LengthCoeff = 5f, TempOpt = 16, TempWidth = 6, MinOxygen = 1.6f, Bottom = true,
                DepthMin = 5, DepthMax = 45, Strength = 11, Endurance = 0.35f, Wariness = 0.15f, Aggression = 0.5f, LightPreference = 0.1f, HatchFeeding = 0, JumpChance = 0, BasePrice = 4, Population = 16,
                LureAffinity = A(0.02f, 0, 0.05f, 0, 0.35f, 0.5f, 1f) },
            new() { Id = SpeciesId.Bluefish, Name = "Bluefish", Sectors = new[] { SectorId.JerseyReef }, MinKg = 0.3f, TypicalKg = 1.8f, MaxKg = 14f, TrophyKg = 4.5f, LengthCoeff = 9.5f, TempOpt = 20.5f, TempWidth = 5, MinOxygen = 2.5f,
                DepthMin = 2, DepthMax = 30, Strength = 30, Endurance = 0.7f, Wariness = 0.15f, Aggression = 1f, LightPreference = 0.7f, HatchFeeding = 0, JumpChance = 0.3f, BasePrice = 9, Population = 24,
                LureAffinity = A(0.9f, 0.7f, 1f, 0.2f, 0.9f, 0.8f, 0.4f) },
        };
        /// <summary>One more than the highest number of a species. The numbers have gaps, so this, not the length of the list, is the size of a table with one place per species.</summary>
        public static readonly int Places = All.Max(d => (int)d.Id) + 1; static readonly SpeciesDef[] byId = Table();
        static SpeciesDef[] Table() { var t = new SpeciesDef[Places]; foreach (var d in All) t[(int)d.Id] = d; return t; }
        public static SpeciesDef Get(SpeciesId id) => byId[(int)id] ?? throw new System.ArgumentException("no species " + (int)id);
    }
}
