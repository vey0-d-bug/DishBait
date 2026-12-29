using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>
    /// What one species can sense and do. There is no lure list here and there must never be one: which baits work has to come out of these numbers.
    /// [M] measured in this species, [R] measured in a related or stand-in species, [D] from design document 03, [E] our estimate, to be tuned with the replay.
    /// Sources are in docs/FISH_SENSES.md.
    /// </summary>
    public sealed class FishSpecies
    {
        public ushort Id; public string Name;

        // Body
        public float LengthCoeff;                 // kg = LengthCoeff * metres^3
        public float DepthShare, WidthShare;      // back-to-belly and side-to-side size as a share of length
        public bool Flat;                         // lies on its side on the bottom
        public float BladderShare;                // swim bladder radius as a share of length, 0 = none
        public float ExcessWeight;                // share of its weight that the water does not carry

        // Sight
        public float2 ConePeakNm, ConeWeight;     // the two colour channels
        public float Acuity;                      // 1 / arc minutes it can just tell apart
        public float BestContrast;                // smallest contrast seen in good light
        public float HalfLight;                   // background light, cd/m2, where the eye works at half strength
        public float FieldDown;                   // sine of how far below its own plane it sees

        // Hearing: only the movement of the water, as in all fish without a bladder near the ear
        public float HearAccel;                   // m/s2, at its best
        public float HearFlatTo, HearTop;         // Hz: equally good up to the first, deaf above the second

        // Lateral line
        public float SkinFlow;                    // m/s, neuromasts on the skin
        public float CanalAccel;                  // m/s2, neuromasts in the canals

        // Smell, in units of OdorSample.Concentration
        public float SmellFed, SmellStarved;

        // Swimming, m/s
        public float Crawl, Shamble, Glide, Strike, Burst;
        public float StrikeRange;                 // m, a bait on the sand is taken from here

        // Comfort
        public float TempOpt, TempWidth, MinOxygen;

        // Appetite
        public float BestPrey, LargestPrey;       // length of the prey as a share of its own
        public float MealShare;                   // stomach size as a share of body mass
        public float DigestHours;                 // to empty a full stomach at TempOpt
        public float Wariness;                    // 0..1, the middle of the species

        // Mouth and jaw
        public float GapeShare;                   // length of bait it takes with the first snap, as a share of its own length
        public float GrabRadius;                  // how far from the mouth the snap reaches, share of length
        public float JawN;                        // N per kg^(1/3): what the tissue at the lip carries before it tears

        // Fight
        public float ThrustN;                     // N per kg^(2/3) at full effort, only for a free fish. A hooked one gets its push from the water.
        public float WhiteSeconds;                // full effort until the fast muscle is empty
        public float RecoverSeconds;              // to refill it in water with plenty of oxygen

        public float LengthFor(float kg) => math.pow(kg / LengthCoeff, 1f / 3f);
        float3 bandsA, bandsB;
        /// <summary>How much each colour channel takes from the 620, 530 and 450 nm bands.</summary>
        public float3 BandsA { get { if (bandsA.y == 0) bandsA = Senses.ConeBands(ConePeakNm.x); return bandsA; } }
        public float3 BandsB { get { if (bandsB.y == 0) bandsB = Senses.ConeBands(ConePeakNm.y); return bandsB; } }
        public float KgFor(float length) => LengthCoeff * length * length * length;

        public const ushort SummerFlounderId = 7;  // the same number as SpeciesId.SummerFlounder in the game

        public static readonly FishSpecies SummerFlounder = new FishSpecies
        {
            Id = SummerFlounderId, Name = "Summer flounder",
            LengthCoeff = 11f, DepthShare = 0.42f, WidthShare = 0.075f, Flat = true, BladderShare = 0f, ExcessWeight = 0.045f, // no bladder [M]; weight in water [R] flatfish
            ConePeakNm = new float2(449, 525), ConeWeight = new float2(0.83f, 1f),   // [M] Horodysky 2010
            HalfLight = 1.43f,                                                       // [M] K50 0.14 to 0.17 log cd/m2, day and night alike
            Acuity = 0.11f,                                                          // [R] three flatfish of 34 to 37 cm: 0.092 to 0.127
            BestContrast = 0.02f, FieldDown = -0.12f,                                // [R] cod; [E]
            HearAccel = 4e-5f, HearFlatTo = 100f, HearTop = 250f,                    // [R] plaice and dab: 4e-5 m/s2 from 0.1 to 100 Hz, hardly anything above 200 Hz
            SkinFlow = 4e-5f, CanalAccel = 1e-3f,                                    // [E] order of the values quoted for fish; [R] ruffe
            SmellFed = 4.4e-4f, SmellStarved = 1.4e-7f,                              // [R] sablefish 4.4e-8 M fed and 1.4e-11 M starved, taking 1 mM at the bait; ten times duller, because flounder hunt by eye [E]
            Crawl = 0.06f, Shamble = 0.40f, Glide = 0.50f, Strike = 0.45f, StrikeRange = 0.09f, // [M] Olla 1972: 32 to 48, 34 to 64 and 40 to 50 cm/s, struck from 5 to 10 cm; crawl [E]
            Burst = 1.5f,                                                            // [E]
            TempOpt = 17f, TempWidth = 6f, MinOxygen = 2.0f,                         // [E]; critical oxygen 2.0 mg/L [M] Capossela 2013
            BestPrey = 0.25f, LargestPrey = 0.50f,                                   // [M] Staudinger 2010: 0.25 in choice trials, 0.51 was the largest it got down
            MealShare = 0.045f, DigestHours = 16f, Wariness = 0.35f,                 // [E]
            GapeShare = 0.11f, GrabRadius = 0.07f, JawN = 22f,                       // [E]
            ThrustN = 14f, WhiteSeconds = 28f, RecoverSeconds = 900f,                // [E]
        };

        public static FishSpecies Get(ushort id) => id == SummerFlounderId ? SummerFlounder : null;
    }
}
