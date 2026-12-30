using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Tackle
{
    /// <summary>
    /// One thing on the hook, as it is: size, weight, colour, shine, scent and how it moves. Fish are never told its name.
    /// Lengths of the soft baits are the sizes they are sold in; lengths and weights of the small fish are from FishBase. Weights of the soft baits aren't published and follow from their volume. [E]
    /// </summary>
    [Serializable]
    public sealed class BaitPart
    {
        public string Name;
        /// <summary>Metres, tail included. Width is the larger of the two cross sizes.</summary>
        public double Length, Width, Thickness;
        /// <summary>Share of the box Length x Width x Thickness that is filled, and share of Length x Width that is seen from the side.</summary>
        public double Fill = 1, Outline = 1;
        public double Density = 1055;
        /// <summary>Share of light sent back in the 620, 530 and 450 nm bands, and how much of it comes as a glint, 0..1.</summary>
        public float3 Reflectance; public double Shine;
        /// <summary>Scent: what it is, how strong next to the squid strip of the fluke rig, and the time to fall to 37 percent in still water.</summary>
        public CompoundProfile Scent; public double ScentStrength = 1, ScentSeconds = 1500; public MouthFeel Feel;
        /// <summary>A tail beats Strouhal times for every Sweep metres that the water passes, once it passes faster than StartSpeed. [R] about 0.2 to 0.3 for anything that swings in a stream.</summary>
        public double Strouhal = 0.25, Sweep, StartSpeed;
        /// <summary>Stretch stiffness, N. Low for flesh and soft plastic, high for a body with a backbone.</summary>
        public double EA = 40;
        /// <summary>A living fish: metres a second in a burst. 0 = dead or never alive.</summary>
        public double SwimSpeed;
        public bool Alive => SwimSpeed > 0;
        public double Volume => Length * Width * Thickness * Fill; public double Kg => Volume * Density; public double Area => Length * Width * Outline;
        /// <summary>Beats a second when the water passes at this speed.</summary>
        public double Beat(double speed) => Sweep <= 0 || speed <= StartSpeed ? 0 : math.min(14, Strouhal * speed / Sweep);
        public BaitPart Dyed(float3 colour) { var b = (BaitPart)MemberwiseClone(); b.Reflectance = colour; return b; }
    }

    /// <summary>A lead head cast on its hook. It is the only weight, and the line is tied to an eye on top of it.</summary>
    [Serializable]
    public sealed class LeadHead
    {
        public string Name; public double Kg = 0.085;
        /// <summary>How much longer than thick the head is.</summary>
        public double Slender = 1;
        /// <summary>Length of deer hair behind the head, and the width it fans out to. 0 = bare.</summary>
        public double Hair, HairWidth;
        public float3 Reflectance = new float3(0.75f, 0.75f, 0.70f);
        /// <summary>Metres from the back of the head to the bend of the hook, and from the point to the shank.</summary>
        public double Shank => 0.034 + 0.010 * math.saturate(Kg / 0.11); public double GapMm => 16 + 8 * math.saturate(Kg / 0.11);
        public double Thickness => math.pow(Kg / RigSpec.LeadDensity / (math.PI_DBL / 6 * Slender), 1.0 / 3.0); public double Length => Thickness * Slender;
        /// <summary>Area times drag coefficient of head and hair, m^2, swimming ahead and falling flat.</summary>
        public double AheadDrag => 0.47 * math.PI_DBL / 4 * Thickness * Thickness + 0.10 * Hair * HairWidth; public double FlatDrag => 0.47 * Length * Thickness + 0.8 * Hair * HairWidth;
    }

    /// <summary>What the shop sells for Jersey drifting. The order is the order of SoftBaits, BaitColours and NaturalBaits in Core/Tackle.cs; entry 0 there is "none".</summary>
    public static class Baits
    {
        const double In = 0.0254;
        static BaitPart Plastic(string name, double inches, double width, double thick, double fill, double outline, double sweep, double strouhal, double start, double smell) => new BaitPart
        {
            Name = name, Length = inches * In, Width = width, Thickness = thick, Fill = fill, Outline = outline, Density = 1100, Sweep = sweep, Strouhal = strouhal, StartSpeed = start, Shine = 0.35,
            Scent = CompoundProfile.ScentedPlastic, ScentStrength = smell, ScentSeconds = 2700, Feel = MouthFeel.ScentedPlastic // water-based, so it gives its scent to the water like flesh does; strength and time are [E]
        };
        /// <summary>Swimming mullets and the grub have a thin curled tail that works at a crawl. The jerk shad has a straight one and only quivers; it lives from the rod.</summary>
        public static readonly BaitPart[] Soft =
        {
            Plastic("Swimming mullet 4 in", 4, 0.0145, 0.012, 0.36, 0.70, 0.022, 0.25, 0.06, 0.55), Plastic("Swimming mullet 5 in", 5, 0.017, 0.014, 0.36, 0.70, 0.028, 0.25, 0.06, 0.80),
            Plastic("Jerk shad 4 in", 4, 0.0115, 0.009, 0.50, 0.75, 0.060, 0.12, 0.15, 0.50), Plastic("Jerk shad 5 in", 5, 0.014, 0.011, 0.50, 0.75, 0.075, 0.12, 0.15, 0.75),
            Plastic("Grub 6 in", 6, 0.016, 0.014, 0.35, 0.65, 0.036, 0.25, 0.04, 0.90),
        };
        /// <summary>Pearl white, chartreuse, pink, copper brown. Red light doesn't get far down in green water, so pink and copper turn dark there without anyone saying so. [E] read off pictures</summary>
        public static readonly float3[] Colours = { new float3(0.78f, 0.78f, 0.74f), new float3(0.55f, 0.85f, 0.15f), new float3(0.85f, 0.40f, 0.55f), new float3(0.36f, 0.20f, 0.10f) };
        public static readonly BaitPart[] Natural =
        {
            new BaitPart { Name = "Squid strip", Length = 0.10, Width = 0.015, Thickness = 0.003, Reflectance = new float3(0.62f, 0.60f, 0.55f), Shine = 0.59, Scent = CompoundProfile.Squid, ScentStrength = 0.6, ScentSeconds = 1500, Feel = MouthFeel.NaturalBait, Sweep = 0.025 },
            // Atlantic silverside, 0.00537 L^3.08 grams in cm [M] FishBase. Frozen and thawed, soft, with a bright silver stripe.
            new BaitPart { Name = "Spearing", Length = 0.10, Width = 0.016, Thickness = 0.010, Fill = 0.38, Outline = 0.65, Density = 1060, Reflectance = new float3(0.50f, 0.54f, 0.50f), Shine = 0.80, Scent = CompoundProfile.CutFish, ScentStrength = 0.9, ScentSeconds = 1500, Feel = MouthFeel.NaturalBait, Sweep = 0.05, Strouhal = 0.12, StartSpeed = 0.1, EA = 400 },
            // Mummichog of the usual 8.9 cm, 0.00933 L^3.17 grams [M] FishBase. Its bladder keeps it afloat in mid-water. Hooked through the lips. Speed: four lengths a second [E].
            new BaitPart { Name = "Live killie", Length = 0.089, Width = 0.020, Thickness = 0.014, Fill = 0.38, Outline = 0.65, Density = 1025, Reflectance = new float3(0.22f, 0.22f, 0.16f), Shine = 0.40, Scent = CompoundProfile.LiveBait, ScentStrength = 0.3, ScentSeconds = 1500, Feel = MouthFeel.NaturalBait, Sweep = 0.05, Strouhal = 0.12, StartSpeed = 0.1, EA = 2000, SwimSpeed = 0.36 },
        };
        public static LeadHead Bucktail(double ounces) => new LeadHead { Name = "Bucktail", Kg = ounces * 0.02835, Slender = 1.35, Hair = 0.085, HairWidth = 0.020 };
        public static LeadHead Jighead(double ounces) => new LeadHead { Name = "Ball jighead", Kg = ounces * 0.02835 };
    }

    /// <summary>
    /// The small life of a killie on a hook. It swims in bursts that empty its muscles and rests until they are full again; a tug sets it off early. It wears out over most of an hour, and much faster in the air or when it is hauled about.
    /// Nothing is rolled. All times [E]; killies are known for lasting long.
    /// </summary>
    public sealed class LiveBait
    {
        public double Life { get; private set; } = 1; public double Muscle { get; private set; } = 1; public bool Bursting { get; private set; } double hand = 1, pullWas;
        public bool Dead => Life <= 0;
        public void Fresh() { Life = Muscle = 1; Bursting = false; hand = 1; pullWas = 0; }
        /// <summary>Speed that it swims with through the water, m/s, and where to. nose and tail are where its body is, pull is the force on its lips, through is the speed of the water past it.</summary>
        public double3 Step(BaitPart b, double3 nose, double3 tail, double3 hook, double pull, double through, bool wet, double dt)
        {
            if (Dead) return 0; Life -= dt * (wet ? (Bursting ? 2.0 : 0.7) / 2700 + math.max(0, through - 0.8) / 150 : 1.0 / 180); if (!wet) { Bursting = false; return 0; }
            bool tug = pull - pullWas > 0.15; pullWas += (pull - pullWas) * math.min(1, dt * 4);
            if (Bursting) { Muscle -= dt / 5; if (Muscle < 0.15) Bursting = false; } else { Muscle = math.min(1, Muscle + dt / 12 * (0.4 + 0.6 * Life)); if (Muscle > 0.95 || tug && Muscle > 0.4) { Bursting = true; hand = -hand; } }
            double3 ahead = math.normalizesafe(nose - tail, new double3(0, 0, 1)), off = math.normalizesafe(0.5 * (nose + tail) - hook, -ahead), round = math.normalizesafe(math.cross(new double3(0, 1, 0), off), ahead) * hand;
            double3 want = round + 0.4 * off + new double3(0, -0.35, 0); // round the thing that holds it, away from it, and down to the sand, where killies feel safe
            return math.normalizesafe(ahead + 1.2 * math.normalizesafe(want), ahead) * (b.SwimSpeed * (Bursting ? 0.5 + 0.5 * Muscle : 0.08) * math.sqrt(math.max(0.1, Life)));
        }
        /// <summary>Tail beats a second: a small fish moves about 0.65 of its length with each. [R] Bainbridge 1958</summary>
        public double Beat(BaitPart b) => Dead ? 0 : Bursting ? b.SwimSpeed * (0.5 + 0.5 * Muscle) / (0.65 * b.Length) : 1;
    }

    /// <summary>The baits that are there, one after the other, without making garbage.</summary>
    readonly struct BaitPair { readonly BaitPart a, b; public BaitPair(BaitPart a, BaitPart b) { this.a = a; this.b = b; } public Walk GetEnumerator() => new Walk(a, b); public struct Walk { readonly BaitPart a, b; int at; public Walk(BaitPart a, BaitPart b) { this.a = a; this.b = b; at = 0; } public BaitPart Current => at == 1 ? a : b; public bool MoveNext() { at++; if (at == 1 && a == null) at++; if (at == 2 && b == null) at++; return at < 3; } } }

    /// <summary>Everything a picture of the baited hook needs. Directions are unit vectors.</summary>
    public struct BaitLook
    {
        /// <summary>The eye the line is tied to; the way the hook's shank runs back from it; and the way from the middle of the head to the eye.</summary>
        public float3 Eye, Back, Up;
        /// <summary>The way the back half of the bait trails.</summary>
        public float3 Trail;
        public float3 Nose, Tail;
        /// <summary>Where in its beat each tail is, radians, and how wide it swings to each side, radians. x is the soft bait, y the natural one.</summary>
        public float2 Phase, Swing; public bool Alive;
    }
}
