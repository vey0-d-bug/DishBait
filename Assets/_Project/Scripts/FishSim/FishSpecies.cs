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
        public bool Flat;                         // lies flat on the bottom
        public BodyPlan Plan;                     // outline and swimming for the skeleton
        public float BladderShare;                // swim bladder radius as a share of length, 0 = none
        public float ExcessWeight;                // share of its weight that the water does not carry
        public float NoseAt = 0.47f, MouthAt = 0.47f, EyeAt = 0.40f, AimAt = 0.45f; // how far ahead of its middle, as shares of length. Its middle is where its weight is: in a skate that is the disc. AimAt: the point it steers onto the bait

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
        public bool ByNose;                       // finds food by scent alone: slows down where it is strong and sweeps back when it has passed it

        // Swimming, m/s
        public float Crawl, Shamble, Glide, Strike, Burst;
        public float GlideFrom;                   // m: how high above the bottom it swims up before it glides down again. 0 = it doesn't travel that way
        public float StrikeRange;                 // m, a bait on the sand is taken from here

        // Cover. 0 for a fish of the open sand.
        public float Cover;                       // m: how far from its wreck it goes for food without a second thought
        public float Hover;                       // m: how high above the bottom it usually holds itself
        public float Roam;                        // m/s: a fish that never lies still goes about at this speed. 0 = it rests

        public float School;                      // m: the gap it keeps to its school mates by day. 0 = it lives alone. A school roams through open water, not along the bottom
        public float Range;                       // m: how far from its home waters a school wanders

        // Day and night
        public bool FeedsInDark;                  // goes looking for food without any light
        public float DayShare = 1f;               // what is left of its appetite in daylight

        // Comfort
        public float TempOpt, TempWidth, MinOxygen;

        // Appetite
        public float BestPrey, LargestPrey;       // length of the prey as a share of its own
        public float MealShare;                   // stomach size as a share of body mass
        public float DigestHours;                 // to empty a full stomach at TempOpt
        public float LineShy = 1f;                // how much a line it can see puts it off: 1 = as much as anything, 0 = not at all
        public float Curious;                     // 0..1: how much a still thing interests it, next to one that moves. For a fish that also scavenges
        public float Wariness;                    // 0..1, the middle of the species

        // Mouth and jaw
        public float GapeShare;                   // length of bait it takes with the first snap, as a share of its own length
        public float GrabRadius;                  // how far from the mouth the snap reaches, share of length
        public float JawN;                        // N per kg^(1/3): what the tissue at the lip carries before it tears

        public float Teeth;                       // 0..1: how well they cut. 0 = nothing that a line minds
        public float SettleSeconds;               // it lies down over a bait and holds it there this long before it eats. 0 = it doesn't
        public float Careless = 1f;               // how much harder a line may tug at the bait in its mouth before it minds
        public float CarryOff = 0.25f;            // lengths a second at which it moves off with a bait in its mouth

        // Fight
        public float Spin;                        // rad/s: it rolls about its long axis when it shakes its head
        public float ThrustN;                     // N per kg^(2/3) at full effort, only for a free fish. A hooked one gets its push from the water.
        public float RunsAt = 1.1f;               // how hard a steady pull sets off the next run, as a share of 6 N per kg^(2/3)
        public float Plods = 0.9f;                // lengths a second it still swims against the line between runs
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
            Id = SummerFlounderId, Name = "Summer flounder", Plan = BodyPlan.Flounder,
            LengthCoeff = 11f, DepthShare = 0.42f, WidthShare = 0.075f, Flat = true, BladderShare = 0f, ExcessWeight = 0.045f, // no bladder [M]; weight in water [R] flatfish
            ConePeakNm = new float2(449, 525), ConeWeight = new float2(0.83f, 1f),   // [M] Horodysky 2010
            HalfLight = 1.43f,                                                       // [M] K50 0.14 to 0.17 log cd/m2, day and night alike
            Acuity = 0.11f,                                                          // [R] three flatfish of 34 to 37 cm: 0.092 to 0.127
            BestContrast = 0.02f, FieldDown = -0.12f,                                // [R] cod; [E]
            HearAccel = 4e-5f, HearFlatTo = 100f, HearTop = 250f,                    // [R] plaice and dab: 4e-5 m/s2 from 0.1 to 100 Hz, hardly anything above 200 Hz
            SkinFlow = 4e-5f, CanalAccel = 1e-3f,                                    // [E] order of the values quoted for fish; [R] ruffe
            SmellFed = 4.4e-4f, SmellStarved = 1.4e-7f,                              // [R] sablefish 4.4e-8 M fed and 1.4e-11 M starved, taking 1 mM at the bait; ten times duller, because flounder hunt by eye [E]
            Crawl = 0.06f, Shamble = 0.40f, Glide = 0.50f, Strike = 0.45f, StrikeRange = 0.09f, GlideFrom = 1.8f, // [M] Olla 1972: 32 to 48, 34 to 64 and 40 to 50 cm/s, struck from 5 to 10 cm; crawl [E]
            Burst = 1.5f,                                                            // [E]
            TempOpt = 17f, TempWidth = 6f, MinOxygen = 2.0f,                         // [E]; critical oxygen 2.0 mg/L [M] Capossela 2013
            BestPrey = 0.25f, LargestPrey = 0.50f,                                   // [M] Staudinger 2010: 0.25 in choice trials, 0.51 was the largest it got down
            MealShare = 0.045f, DigestHours = 16f, Wariness = 0.35f, LineShy = 0.5f, // [E]
            GapeShare = 0.11f, GrabRadius = 0.07f, JawN = 22f,                       // [E]
            ThrustN = 14f, WhiteSeconds = 28f, RecoverSeconds = 900f, TrophyKg = 4.5f, // [E]; New Jersey anglers call 10 lb a doormat
        };

        public const ushort BlackSeaBassId = 8;    // the same number as SpeciesId.BlackSeaBass in the game

        public static readonly FishSpecies BlackSeaBass = new FishSpecies
        {
            Id = BlackSeaBassId, Name = "Black sea bass", Plan = BodyPlan.SeaBass,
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

        public const ushort SmoothDogfishId = 10, ClearnoseSkateId = 11; // 9 is the Atlantic salmon. The game's SpeciesId has to use the same numbers

        // Numbers and sources: "Smooth dogfish and clearnose skate" in docs/FISH_SENSES.md. Nothing was found for either about hearing, hook hold and muscle endurance: all [E].
        public static readonly FishSpecies SmoothDogfish = new FishSpecies
        {
            Id = SmoothDogfishId, Name = "Smooth dogfish", Plan = BodyPlan.Dogfish,
            LengthCoeff = 3.4f, DepthShare = 0.12f, WidthShare = 0.11f, BladderShare = 0f, ExcessWeight = 0.035f, // [M] FishBase: W = 0.00200 L^3.12, as a cube law at 80 cm; no bladder; [E]: its oily liver carries much of its weight
            NoseAt = 0.42f, MouthAt = 0.36f, EyeAt = 0.33f, AimAt = 0.35f,           // the mouth lies under the snout, 5.5 to 8 % of its length behind the tip [M]
            ConePeakNm = new float2(470, 470), ConeWeight = new float2(1f, 1f),      // [M] one pigment near 470 nm, so it sees no colours
            HalfLight = 0.05f, Acuity = 0.07f, BestContrast = 0.03f,                 // [E]: very sensitive in dim light and slow [M], which costs sharpness
            HearAccel = 4e-5f, HearFlatTo = 200f, HearTop = 800f, CalmDb = 8f,       // [E]; without a bladder it hears only the movement of the water
            SkinFlow = 4e-5f, CanalAccel = 1e-3f,                                    // as flounder [E]
            SmellFed = 4.4e-5f, SmellStarved = 1.4e-8f, ByNose = true,                              // [R] sablefish: a fish that hunts by nose
            Crawl = 0.15f, Shamble = 0.6f, Glide = 0.6f, Strike = 0.8f, StrikeRange = 0.12f, Burst = 2.0f, // [E]; sharks on a scent swam 0.5 to 0.8 lengths a second [R]
            Hover = 0.35f, Roam = 0.45f,                                             // [E]
            FeedsInDark = true, DayShare = 0.4f,                                     // feeds mostly at night [M]; how much less by day [E]
            TempOpt = 17f, TempWidth = 8f, MinOxygen = 2.0f,                         // [E], from 7.8 to 27.5 C where it is found
            BestPrey = 0.17f, LargestPrey = 0.35f,                                   // [E]: crabs, lobster, small fish and shellfish [M], and no teeth to cut with
            MealShare = 0.04f, DigestHours = 24f, Wariness = 0.12f, Curious = 0.6f, LineShy = 0.15f, // [E]
            GapeShare = 0.12f, GrabRadius = 0.07f, JawN = 36f, CarryOff = 0.2f, Careless = 5f,      // [E]: a tough, leathery mouth
            ThrustN = 15f, WhiteSeconds = 45f, RecoverSeconds = 1000f, TrophyKg = 4f, RunsAt = 0.8f, Spin = 9f, // [E]
        };

        public static readonly FishSpecies ClearnoseSkate = new FishSpecies
        {
            Id = ClearnoseSkateId, Name = "Clearnose skate", Plan = BodyPlan.Skate,
            LengthCoeff = 5.0f, DepthShare = 0.65f, WidthShare = 0.07f, Flat = true, BladderShare = 0f, ExcessWeight = 0.05f, // [M] FishBase: W = 0.00158 L^3.27, at 70 cm; [M] disc 0.48 to 0.52 m on a fish of 0.84; [E]
            NoseAt = 0.30f, MouthAt = 0.15f, EyeAt = 0.16f, AimAt = 0.15f,           // [M] 14 to 15 % of its length ahead of the eyes, mouth underneath
            ConePeakNm = new float2(500, 500), ConeWeight = new float2(1f, 1f),      // [E]: not found
            HalfLight = 0.08f, Acuity = 0.06f, BestContrast = 0.03f, FieldDown = -0.05f, // [E]: a night eye, on top of its head
            HearAccel = 4e-5f, HearFlatTo = 200f, HearTop = 800f, CalmDb = 6f,       // [E]
            SkinFlow = 4e-5f, CanalAccel = 1e-3f,                                    // as flounder [E]
            SmellFed = 6e-5f, SmellStarved = 2e-8f, ByNose = true,                                  // [R] sablefish, a little duller [E]
            Crawl = 0.07f, Shamble = 0.35f, Glide = 0.40f, Strike = 0.35f, StrikeRange = 0.05f, Burst = 1.2f, // [R] little skate: about one disc length a second; [E]
            FeedsInDark = true,                                                      // day and night [E]
            TempOpt = 16f, TempWidth = 6f, MinOxygen = 1.6f,                         // [M] 10 to 21 C; [M] 32 mmHg at 20 C
            BestPrey = 0.17f, LargestPrey = 0.32f,                                   // [E]: shrimp, crabs, shellfish, squid, small fish [M]
            MealShare = 0.04f, DigestHours = 30f, Wariness = 0.15f, Curious = 0.7f, LineShy = 0.1f, // [E]
            GapeShare = 0.09f, GrabRadius = 0.09f, JawN = 34f, SettleSeconds = 3.5f, CarryOff = 0.15f, Careless = 3f, // [R] little skate covers its food with its disc and then sucks it in; [E]
            ThrustN = 11f, WhiteSeconds = 14f, Plods = 0.2f, RecoverSeconds = 1200f, TrophyKg = 2.6f, // [E]
        };

        public const ushort BluefishId = 12;

        // Sources: "Bluefish" in docs/FISH_SENSES.md.
        public static readonly FishSpecies Bluefish = new FishSpecies
        {
            Id = BluefishId, Name = "Bluefish", Plan = BodyPlan.Bluefish,
            LengthCoeff = 9.5f, DepthShare = 0.235f, WidthShare = 0.12f, BladderShare = 0.03f, ExcessWeight = 0.005f, // [M] FishBase: W = 0.01072 L^2.97; depth and head from the shares of standard length [M]; it has a small bladder, size [E]
            ConePeakNm = new float2(435, 527), ConeWeight = new float2(0.8f, 1f),    // [M] four pigments near 433, 438, 507 and 547 nm; put into two channels [E]
            HalfLight = 6f, Acuity = 0.16f, BestContrast = 0.02f,                    // [E]: a day eye that needs bright light and loses out in murk [M]
            HearAccel = 4e-5f, HearFlatTo = 200f, HearTop = 1000f, HearPascal = 0.02f, CalmDb = 22f, // [E], from the sea bass
            SkinFlow = 4e-5f, CanalAccel = 1e-3f,                                    // as flounder [E]
            SmellFed = 4e-4f, SmellStarved = 1.3e-7f,                                // [E]: it hunts by eye, yet comes to chum
            Crawl = 0.4f, Shamble = 1.2f, Glide = 1.2f, Strike = 2.2f, StrikeRange = 0.3f, Burst = 4.5f, // [E]
            Hover = 3f, Roam = 0.9f, School = 0.7f, Range = 140f,                    // [E]: fish of 16 to 33 cm swam 0.47 m/s by day and 0.31 at night [M], bigger ones faster; tight schools by day, loose ones at night [M]
            DayShare = 1f,
            TempOpt = 20.5f, TempWidth = 5f, MinOxygen = 2.5f,                       // [M] wants 19 to 22 C, stressed at 11.9 and 29.2; [E]
            BestPrey = 0.24f, LargestPrey = 0.55f,                                   // [M] juveniles swallow prey of up to 0.35 of their length whole and bite pieces off anything bigger
            MealShare = 0.06f, DigestHours = 10f, Wariness = 0.15f, LineShy = 0.5f,  // [E]
            GapeShare = 0.20f, GrabRadius = 0.09f, JawN = 38f, CarryOff = 0.8f, Careless = 5f, Teeth = 1f, // [E]
            ThrustN = 30f, WhiteSeconds = 30f, RecoverSeconds = 700f, TrophyKg = 4.5f, RunsAt = 0.6f, // [E]
        };

        static readonly FishSpecies[] all = { SummerFlounder, BlackSeaBass, SmoothDogfish, ClearnoseSkate, Bluefish };
        public static FishSpecies Get(ushort id) { foreach (var s in all) if (s.Id == id) return s; return null; }
    }
}
