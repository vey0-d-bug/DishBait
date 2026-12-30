using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Tackle
{
    /// <summary>A rod blank as the maker would describe it: a tapered carbon tube. Lengths in metres.</summary>
    [Serializable]
    public sealed class RodSpec
    {
        public string Name;
        public double Length = 2.13, Handle = 0.80, ButtRadius = 0.0085, TipRadius = 0.0024, WallRatio = 0.28, TaperPower = 0.85;
        /// <summary>Stiffness along the blank in GPa. The fibre itself is stiffer; resin and cross-laid cloth bring it down.</summary>
        public double BlankGPa = 95;
        /// <summary>Stretch of the outer fibres at which the blank breaks. Carbon pulls to well over 1 percent, but the squeezed side of a bent tube kinks sooner; 0.9 percent is an estimate.</summary>
        public double BreakStrain = 0.009;
        /// <summary>Share of critical damping of the first swing. A bare graphite blank has about 1 percent; the hands that hold it add the rest.</summary>
        public double Damping = 0.04;
        public double Density = 1550;
        /// <summary>Where the rings sit, as shares of the free blank from grip to tip. The tip ring is always there.</summary>
        public double[] Guides = { 0.19, 0.36, 0.51, 0.64, 0.76, 0.87 };
        /// <summary>Where the reel's line leaves the spool, metres from the butt.</summary>
        public double ReelAt = 0.55;
        public double Radius(double s) => math.lerp(ButtRadius, TipRadius, math.pow(math.saturate(s / Length), TaperPower));
        /// <summary>Bending stiffness, N m^2.</summary>
        public double EI(double s) { double o = Radius(s), i = o * (1 - 2 * WallRatio); return BlankGPa * 1e9 * math.PI_DBL / 4 * (o * o * o * o - i * i * i * i); }
        /// <summary>Blank, thread and epoxy, kg per metre.</summary>
        public double MassPerMetre(double s) { double o = Radius(s), i = o * (1 - 2 * WallRatio); return Density * math.PI_DBL * (o * o - i * i) + 0.004; }
    }

    /// <summary>A conventional (lever free spool, star drag) reel.</summary>
    [Serializable]
    public sealed class ReelSpec
    {
        public string Name;
        /// <summary>Radius of a full spool and width between the flanges.</summary>
        public double FullRadius = 0.0175, Width = 0.040;
        public double GearRatio = 6, Capacity = 280, MaxDragN = 88;
        /// <summary>Empty spool, kg m^2.</summary>
        public double SpoolInertia = 1.1e-5;
        /// <summary>Pull at which the washers let go, over the pull at which they keep slipping.</summary>
        public double StaticOverKinetic = 1.10;
        /// <summary>Drag of the bearings in free spool, and the most the side-plate knob can add. N m.</summary>
        public double BearingTorque = 2.5e-4, BrakeTorque = 0.03;
        /// <summary>The most a thumb can hold, N m, and the most a hand can turn on the handle, N m.</summary>
        public double ThumbTorque = 0.45, HandTorque = 4.0;
        public double GearEfficiency = 0.9;
        const double Packing = 0.75;
        double CoreRadius(double lineDiameter) => math.sqrt(math.max(1e-6, FullRadius * FullRadius - Wound(Capacity, lineDiameter)));
        double Wound(double metres, double d) => metres * d * d * math.PI_DBL / 4 / Packing / (math.PI_DBL * Width);
        /// <summary>The spool gets smaller as line leaves it, so a turn brings in less and the same drag pulls harder.</summary>
        public double Radius(double lineOut, double lineDiameter) { double c = CoreRadius(lineDiameter); return math.sqrt(c * c + Wound(math.clamp(Capacity - lineOut, 0, Capacity), lineDiameter)); }
        public double Inertia(double lineOut, LineSpec line) { double r = Radius(lineOut, line.Diameter), m = math.clamp(Capacity - lineOut, 0, Capacity) * line.MassPerMetre, c = CoreRadius(line.Diameter); return SpoolInertia + 0.5 * m * (r * r + c * c); }
    }

    public enum LineKind : byte { Nylon, Fluorocarbon, Braid, /* a single strand of stainless steel, for leaders */ Wire }

    [Serializable]
    public sealed class LineSpec
    {
        public string Name; public LineKind Kind;
        public double Diameter = 0.0002, BreakN = 118, StretchAtBreak = 0.035;
        /// <summary>0..1, how well it stands scraping.</summary>
        public double AbrasionResistance = 0.35;
        /// <summary>Share of the line's strength that the knot keeps.</summary>
        public double KnotStrength = 0.85;
        public double Density => Kind == LineKind.Nylon ? 1140 : Kind == LineKind.Fluorocarbon ? 1780 : Kind == LineKind.Wire ? 7900 : 970;
        public double RefractiveIndex => Kind == LineKind.Nylon ? 1.58 : Kind == LineKind.Fluorocarbon ? 1.42 : 1.54;
        /// <summary>Wet nylon is a third softer than dry.</summary>
        public double EA => BreakN / StretchAtBreak * (Kind == LineKind.Nylon ? 0.65 : 1);
        public double Area => math.PI_DBL / 4 * Diameter * Diameter;
        public double MassPerMetre => Density * Area;
        /// <summary>Seconds. How much the line itself soaks up when it is stretched quickly.</summary>
        public double InnerDamping => Kind == LineKind.Nylon ? 0.004 : Kind == LineKind.Fluorocarbon ? 0.003 : 0.0015;
        /// <summary>
        /// Newton-metres of teeth sliding over one spot, force times distance, that cut right through. In proportion to the area of the line, so twice as thick lasts four times as long.
        /// Steel is harder than a fish's teeth, so wire is only scratched. No measured values were found: 15 N m for fluorocarbon of 0.5 mm is a guess to tune, the others follow from how they feel under a knife. [E]
        /// </summary>
        public double ToothWork => Area * 1e6 * (Kind == LineKind.Nylon ? 55 : Kind == LineKind.Fluorocarbon ? 76 : Kind == LineKind.Wire ? 8000 : 90);
        /// <summary>A single-strand wire leader of 0.33 mm, 178 N, for fish with teeth. Any fish can see it. Its stiffness against bending is not simulated.</summary>
        public static LineSpec WireLeader => new LineSpec { Name = "Wire 18 kg", Kind = LineKind.Wire, Diameter = 0.00033, BreakN = 178, StretchAtBreak = 0.011, AbrasionResistance = 1.1, KnotStrength = 0.9 };
        /// <summary>0 = can't be seen in water, 1 = can't be missed. Clear line shows by how strongly it bends light, dyed braid and wire block it.</summary>
        public double Visibility { get { double body = Kind == LineKind.Braid || Kind == LineKind.Wire ? 1 : 1 - math.exp(-math.abs(RefractiveIndex - 1.333) / 0.18), mm = Diameter * 1000; return body * mm / (mm + 0.12); } }
    }

    /// <summary>The bottom rig: three-way swivel, sinker on a short dropper, bait on a leader.</summary>
    [Serializable]
    public sealed class RigSpec
    {
        public string Name;
        public double SinkerKg = 0.170, DropperLength = 0.20, LeaderLength = 1.0, SwivelKg = 0.004, HookKg = 0.0025;
        public LineSpec Dropper, Leader;
        /// <summary>Bait: a strip of squid with a spearing, pinned once so that the tail flutters.</summary>
        public double BaitLength = 0.12, BaitWidth = 0.022, BaitThickness = 0.004, BaitDensity = 1055;
        /// <summary>Force that pulls the hook straight, N.</summary>
        public double HookBendN = 160;
        public float3 Reflectance = new float3(0.62f, 0.60f, 0.55f);
        public CompoundProfile Scent = CompoundProfile.Squid; public MouthFeel Feel = MouthFeel.NaturalBait;
        /// <summary>How long the bait keeps giving off scent: time to fall to 37 percent, in still water.</summary>
        public double ScentSeconds = 1500;
        public const double LeadDensity = 11340;
        /// <summary>A bank sinker is a pear about 2.3 times as long as it is thick.</summary>
        public double SinkerThickness => math.pow(SinkerKg / LeadDensity / (2.3 * 0.55 * math.PI_DBL / 4), 1.0 / 3.0);
        public double SinkerLength => 2.3 * SinkerThickness;
        /// <summary>Set by Put. A head makes this a jig: no swivel, no sinker, the head at the end of the leader. Null parts = the strip described above.</summary>
        public LeadHead Head; public BaitPart Soft, Natural; public bool IsJig => Head != null; public double GapMm;
        /// <summary>Where an angler sets the spool brake for this much lead, 0..1. The setting for 6 oz would hold a 2 oz jig in the air, so it goes down with the weight, but slower than the weight, or a light spool overruns and tangles at the touch.</summary>
        public float BrakeDial => 0.3f * (float)math.min(1, ((Head?.Kg ?? SinkerKg) + 0.03) / 0.200);

        /// <summary>Puts baits on the hook of this rig, or on a lead head in place of its hook and sinker. The fields above then describe all of it together, which is what a fish sees and gets in its mouth.</summary>
        public RigSpec Put(LeadHead head, BaitPart soft, BaitPart natural)
        {
            Head = head; Soft = soft; Natural = natural; if (head == null && soft == null && natural == null) return this; double front = 0, bend = 0;
            if (head != null) { SinkerKg = head.Kg; SwivelKg = 0.0003; HookKg = 0.004; HookBendN = 300; GapMm = head.GapMm; front = head.Length; bend = head.Shank; }
            // The soft bait is pushed up the shank to the head. The natural one hangs from the bend of the hook by its lips or one end.
            double long_ = front + math.max(head?.Hair ?? 0, bend); if (soft != null) long_ = math.max(long_, front + soft.Length); if (natural != null) long_ = math.max(long_, front + bend + natural.Length);
            double area = 0, volume = 1e-7, kg = 1e-4; float3 light = 0; ScentSeconds = 1500; Scent = CompoundProfile.None; double strongest = 0; void Seen(double a, float3 colour) { area += a; light += colour * (float)a; }
            if (head != null) { Seen(head.Length * head.Thickness * 0.8, head.Reflectance); if (head.Hair > 0) Seen(head.Hair * head.HairWidth * 0.6, head.Reflectance); }
            foreach (var b in new[] { soft, natural }) if (b != null) { Seen(b.Area, b.Reflectance); volume += b.Volume; kg += b.Kg; if (b.ScentStrength > strongest) { strongest = b.ScentStrength; Scent = b.Scent; ScentSeconds = b.ScentSeconds; } }
            // It is felt from the back, where fish take it: flesh when that is all there is, else soft scented plastic, and a bare head is a lump of metal.
            BaitLength = long_; BaitWidth = area / long_; BaitThickness = volume / area; BaitDensity = kg / volume; Reflectance = light / (float)area; Feel = soft != null ? soft.Feel : natural != null ? natural.Feel : MouthFeel.HardLure; return this;
        }
        public double BaitKg => BaitLength * BaitWidth * BaitThickness * BaitDensity;
    }

    [Serializable]
    public sealed class TackleSetup
    {
        public uint RigId = 1; public RodSpec Rod; public ReelSpec Reel; public LineSpec Main; public RigSpec Rig;

        /// <summary>Milestone 1: a 7 ft drift rod, star-drag reel, 12 kg braid and a three-way fluke rig. The same numbers as the game's Barnegat Drifter, Drift 20 and MossBraid.</summary>
        public static TackleSetup JerseyDrift(double sinkerOunces = 6) => new TackleSetup
        {
            Rod = new RodSpec { Name = "Barnegat Drifter 7 ft" }, Reel = new ReelSpec { Name = "Drift 20 Star Drag" },
            Main = new LineSpec { Name = "MossBraid 12 kg", Kind = LineKind.Braid },
            Rig = new RigSpec
            {
                Name = "Three-way fluke rig", SinkerKg = sinkerOunces * 0.02835,
                Leader = new LineSpec { Name = "Fluoro 18 kg", Kind = LineKind.Fluorocarbon, Diameter = 0.0005, BreakN = 176, StretchAtBreak = 0.14, AbrasionResistance = 0.95, KnotStrength = 0.9 },
                // Weaker than the rest on purpose, as anglers tie it: a wedged sinker then costs the sinker, not the rig.
                Dropper = new LineSpec { Name = "Mono 6 kg", Kind = LineKind.Nylon, Diameter = 0.0003, BreakN = 59, StretchAtBreak = 0.24, AbrasionResistance = 0.6, KnotStrength = 0.9 },
            },
        };

        /// <summary>The same rod with a bucktail or jighead at the end of a 1.2 m leader. The Fisherman: 1 to 3 oz in light current, 3 to 6 oz in more, 4 ft of 30 lb fluorocarbon. [M]</summary>
        public static TackleSetup JerseyJig(LeadHead head, BaitPart soft, BaitPart natural = null)
        {
            var s = JerseyDrift(); s.Rig.Name = head.Name; s.Rig.Leader = new LineSpec { Name = "Fluoro 14 kg", Kind = LineKind.Fluorocarbon, Diameter = 0.00045, BreakN = 134, StretchAtBreak = 0.14, AbrasionResistance = 0.93, KnotStrength = 0.9 }; s.Rig.LeaderLength = 1.2; s.Rig.Put(head, soft, natural); return s;
        }
    }

    /// <summary>What each bottom does to a sinker. Sizes of the bumps are what a hand feels through the line.</summary>
    public readonly struct BottomFeel
    {
        /// <summary>N/m, friction, seconds of damping per metre, bump height and spacing in metres, wear per newton-metre of rubbing, share of an impact that turns into sound.</summary>
        public readonly double Stiffness, Friction, Damping, Bump, Spacing, Wear, Loudness;
        /// <summary>Share of 30 cm cells that hold a crevice, and the pull in newtons that tears a rig out of one.</summary>
        public readonly double Crevices, HoldMin, HoldMax;
        BottomFeel(double k, double mu, double damp, double bump, double spacing, double wear, double loud, double crevices, double min, double max) { Stiffness = k; Friction = mu; Damping = damp; Bump = bump; Spacing = spacing; Wear = wear; Loudness = loud; Crevices = crevices; HoldMin = min; HoldMax = max; }
        public static BottomFeel Of(SubstrateId s)
        {
            switch (s)
            {
                case SubstrateId.Silt: return new BottomFeel(900, 0.35, 5.0, 0, 1, 4e-6, 1e-8, 0, 0, 0);
                case SubstrateId.Gravel: return new BottomFeel(12000, 0.55, 1.0, 0.007, 0.045, 2e-4, 5e-6, 0.01, 6, 25);
                case SubstrateId.Cobble: return new BottomFeel(25000, 0.55, 0.6, 0.04, 0.17, 5e-4, 1.5e-5, 0.10, 15, 90);
                case SubstrateId.Bedrock: return new BottomFeel(30000, 0.50, 0.5, 0.02, 0.35, 8e-4, 2e-5, 0.06, 20, 160);
                case SubstrateId.Timber: return new BottomFeel(12000, 0.50, 1.0, 0.03, 0.25, 1.5e-4, 5e-6, 0.30, 20, 120);
                case SubstrateId.DenseWeed: return new BottomFeel(500, 0.80, 6.0, 0.02, 0.12, 1e-5, 1e-8, 0.30, 4, 18);
                case SubstrateId.ArtificialReef: return new BottomFeel(30000, 0.40, 0.4, 0.012, 0.07, 1e-2, 1e-4, 0.60, 25, 190);
                default: return new BottomFeel(8000, 0.50, 2.2, 0.012, 0.14, 4e-5, 1e-6, 0, 0, 0); // sand with ripples
            }
        }
    }

    /// <summary>
    /// The small shape of the bottom, finer than the shared depth map: bumps a sinker ticks over and crevices that catch it. It is part of the place, not of the moment.
    /// The same spot is always the same on every PC, and nothing here is rolled while fishing.
    /// </summary>
    public static class BottomDetail
    {
        static uint Hash(int x, int y, int z) { unchecked { uint h = (uint)x * 73856093u ^ (uint)y * 19349663u ^ (uint)z * 83492791u; h ^= h >> 16; h *= 0x7feb352du; h ^= h >> 15; h *= 0x846ca68bu; return h ^ h >> 16; } }
        static double Unit(ref uint h) { unchecked { h = h * 1664525u + 1013904223u; return (h >> 8) / 16777216.0; } }

        /// <summary>Height above the depth map, and its slope.</summary>
        public static double Height(in BottomFeel b, double x, double z, out double2 slope)
        {
            slope = 0; if (b.Bump <= 0) return 0; double u = x / b.Spacing, w = z / b.Spacing; int i = (int)math.floor(u), k = (int)math.floor(w); double fu = u - i, fw = w - k;
            double At(int a, int c) { uint h = Hash(a, 0, c); return Unit(ref h); }
            double a00 = At(i, k), a10 = At(i + 1, k), a01 = At(i, k + 1), a11 = At(i + 1, k + 1), su = fu * fu * (3 - 2 * fu), sw = fw * fw * (3 - 2 * fw), du = 6 * fu * (1 - fu), dw = 6 * fw * (1 - fw);
            double lower = math.lerp(a00, a10, su), upper = math.lerp(a01, a11, su); slope = new double2(math.lerp(a10 - a00, a11 - a01, sw) * du, (upper - lower) * dw) * (b.Bump / b.Spacing);
            return b.Bump * math.lerp(lower, upper, sw);
        }

        /// <summary>A crevice within reach of this point that opens towards the way the rig is being dragged.</summary>
        public static bool Catches(in BottomFeel b, double3 p, double3 normal, double3 moving, double reach, out double hold, out double3 opens)
        {
            hold = 0; opens = 0; if (b.Crevices <= 0) return false; const double cell = 0.3; int3 q = (int3)math.floor(p / cell); uint h = Hash(q.x, q.y, q.z); if (Unit(ref h) > b.Crevices) return false;
            double3 at = ((double3)q + new double3(Unit(ref h), Unit(ref h), Unit(ref h)) * 0.6 + 0.2) * cell, away = p - at; away -= normal * math.dot(normal, away); if (math.lengthsq(away) > reach * reach) return false;
            double yaw = Unit(ref h) * 2 * math.PI_DBL; double3 dir = new double3(math.cos(yaw), 0, math.sin(yaw)); if (math.abs(normal.y) < 0.7) dir = new double3(math.cos(yaw), math.sin(yaw), 0); dir = math.normalizesafe(dir - normal * math.dot(normal, dir));
            hold = math.lerp(b.HoldMin, b.HoldMax, Unit(ref h)); opens = -dir; return math.dot(math.normalizesafe(moving), dir) > 0.35;
        }
    }
}
