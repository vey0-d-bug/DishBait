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
        public float HalfLightNight;              // the same at night, for an eye that changes over; 0 = the same all day
        public float FieldDown;                   // sine of how far below its own plane it sees

        // Hearing: the movement of the water, and in fish with a bladder also some of the pressure
        public float HearAccel;                   // m/s2, at its best
        public float HearFlatTo, HearTop;         // Hz: equally good up to the first, deaf above the second
        public float HearPascal;                  // Pa, quietest pressure it hears through its bladder, 0 = none
        public float CalmDb;                      // how much louder than for a flounder a sound must be, above its threshold, before it frightens

        // Lateral line
        public float SkinFlow;                    // m/s, neuromasts on the skin
        public float CanalAccel;                  // m/s2, neuromasts in the canals

        // Smell, in units of OdorSample.Concentration
        public float SmellFed, SmellStarved;

        // Swimming, m/s
        public float Crawl, Shamble, Glide, Strike, Burst;
        public float StrikeRange;                 // m, a bait on the sand is taken from here

        // Cover. 0 for a fish of the open sand.
        public float Cover;                       // m: how far from its wreck it goes for food without a second thought
        public float Hover;                       // m: how high above the bottom it usually holds itself

        // Comfort
        public float TempOpt, TempWidth, MinOxygen;

        // Appetite
        public float BestPrey, LargestPrey;       // length of the prey as a share of its own
        public float MealShare;                   // stomach size as a share of body mass
        public float DigestHours;                 // to empty a full stomach at TempOpt
        public float LineShy = 1f;                // how much a line it can see puts it off, next to a flounder
        public float Curious;                     // 0..1: how much a still thing interests it, next to one that moves. For a fish that also scavenges
        public float Wariness;                    // 0..1, the middle of the species

        // Mouth and jaw
        public float GapeShare;                   // length of bait it takes with the first snap, as a share of its own length
        public float GrabRadius;                  // how far from the mouth the snap reaches, share of length
        public float JawN;                        // N per kg^(1/3): what the tissue at the lip carries before it tears

        // Fight
        public float ThrustN;                     // N per kg^(2/3) at full effort, only for a free fish. A hooked one gets its push from the water.
        public float RunsAt = 1.1f;               // how hard a steady pull sets off the next run, as a share of 6 N per kg^(2/3)
        public float WhiteSeconds;                // full effort until the fast muscle is empty
        public float RecoverSeconds;              // to refill it in water with plenty of oxygen
        public float TrophyKg;                    // a fish worth telling about. How long a hooked fish lasts goes by this, see Stamina

        // On the hook only. A small fish is beaten soon, a big one lasts: fast muscle grows with the body faster than the push it needs does. A free fish keeps WhiteSeconds, so bites don't change. [E]
        /// <summary>How long the muscles of a hooked fish last, as a share of WhiteSeconds.</summary>
        public float Stamina(float kg) => math.clamp(kg / (0.6f * TrophyKg), 0.35f, 1.9f);
        /// <summary>0 for a small fish, 1 for a trophy.</summary>
        public float Grown(float kg) => math.saturate((kg / TrophyKg - 0.3f) / 0.65f);
        /// <summary>How often it still runs from the boat or the net when it looks beaten: once if it is small, four times for a trophy.</summary>
        public int LastRuns(float kg) => 1 + (int)(3.01f * Grown(kg));
        /// <summary>What it has left for the first of those runs, as a share of its fast muscle.</summary>
        public float LastReserve(float kg) => math.lerp(0.25f, 0.6f, Grown(kg));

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
            ThrustN = 14f, WhiteSeconds = 28f, RecoverSeconds = 900f, TrophyKg = 4.5f, // [E]; New Jersey anglers call 10 lb a doormat
        };

        public const ushort BlackSeaBassId = 8;    // the same number as SpeciesId.BlackSeaBass in the game

        public static readonly FishSpecies BlackSeaBass = new FishSpecies
        {
            Id = BlackSeaBassId, Name = "Black sea bass",
            LengthCoeff = 13.3f,                                                     // [M] FishBase: 0.01148 g/cm^3.04, total length, as a cube law for 30 to 50 cm
            DepthShare = 0.29f, WidthShare = 0.145f, BladderShare = 0.057f, ExcessWeight = 0f, // [E] from photographs; [R] a bladder of 5 % of the body, as in most sea fish, which carries its weight
            ConePeakNm = new float2(485, 540), ConeWeight = new float2(1f, 1f),      // [M] Horodysky 2013, adults; how the two weigh against each other [E]
            HalfLight = 5.5f, HalfLightNight = 0.98f,                                // [M] K50 0.74 log cd/m2 by day, 0.75 log units more sensitive at night
            Acuity = 0.13f, BestContrast = 0.02f,                                    // [E] a little finer than flatfish; [R] cod
            HearAccel = 4e-5f, HearFlatTo = 200f, HearTop = 1000f, HearPascal = 0.014f, CalmDb = 22f, // [R] plaice; [M] Stanley 2020: best at 150 Hz, some answer at 1000 Hz, 77 to 90 dB re 1 uPa in fish of 28 to 41 cm; calm [E], so that about 150 dB frightens it
            SkinFlow = 4e-5f, CanalAccel = 1e-3f,                                    // as flounder [E], [R]
            SmellFed = 1.3e-4f, SmellStarved = 4.2e-8f,                              // [R] sablefish, three times duller [E]: it also scavenges
            Crawl = 0.08f, Shamble = 0.36f, Glide = 0.45f, Strike = 0.9f, StrikeRange = 0.15f, Burst = 1.9f, // [E]; it cruises at about one length a second, the slowest at which it swam steadily in a flume [M] Slesinger 2019
            Cover = 5f, Hover = 0.8f,                                                // [E]; it lives by structure [M] Fabrizio 2013, yet ranges over 14 to 736 ha in a summer [M] Fabrizio 2014
            TempOpt = 20f, TempWidth = 9f, MinOxygen = 1.7f,                         // [E]: its spare breath peaks at 24.4 C and is still two thirds of that at 12 C [M] Slesinger 2019, and off New Jersey it feeds well below the peak; critical oxygen 21 % at 17 C [M]
            BestPrey = 0.24f, LargestPrey = 0.45f,                                   // [E], for a large mouth: crabs, shrimp, small fish and squid [M] McMahan 2020
            MealShare = 0.045f, DigestHours = 14f, Wariness = 0.22f, Curious = 0.5f, LineShy = 0.4f, // [E]; that adults pick food off the bottom [M] Florida Museum
            GapeShare = 0.17f, GrabRadius = 0.08f, JawN = 27f,                       // [E]: a large mouth, and firmer jaws than a flounder's papery lip
            ThrustN = 16f, WhiteSeconds = 22f, RecoverSeconds = 800f, TrophyKg = 2.3f, RunsAt = 0.3f, // [E]: it answers every steady pull with another dig
        };

        public static FishSpecies Get(ushort id) => id == SummerFlounderId ? SummerFlounder : id == BlackSeaBassId ? BlackSeaBass : null;
    }
}
