using System;
using UnityEngine;

namespace Leviathan.Core
{
    public enum LineMaterial : byte { Mono, Braid, Fluoro, Wire }

    [Serializable] public sealed class RodDef { public string Name; public float Length, ModulusGPa, ButtRadius, TipRadius, WallRatio, CastWeightMin, CastWeightMax, Sensitivity; public int Price; public Color Accent; /** Stiff grip in metres. */ public float Handle = 0.57f; }
    [Serializable] public sealed class ReelDef { public string Name; public bool Baitcaster; /** Conventional reel in free spool: the rig goes straight down instead of being cast. */ public bool Drops; public float MaxDragKg, RetrievePerTurn, GearRatio, Smoothness, SpoolCapacity; public int Price; public Color Accent; }
    [Serializable] public sealed class LineDef { public string Name; public LineMaterial Material; public float BreakKg, DiameterMm, StretchPercent, Visibility, AbrasionResistance, Density; public int Price; public Color Tint; }
    [Serializable] public sealed class LureDef { public string Name; public LureType Type; public float MassG, RunDepth, MaxDepth, Flash, Vibration, HookSharpness, SizeCm; public int Price; public Color Primary, Secondary; }
    [Serializable] public sealed class WeightDef { public string Name; public float Ounces; public int Price; public float Grams => Ounces * 28.35f; }

    /// <summary>A length of other line between the main line and the hook. An empty Line means the lure is tied straight on.</summary>
    [Serializable] public sealed class LeaderDef { public string Name; public float Length; public LineDef Line; public int Price; }

    /// <summary>Something soft for the hook of a Jersey rig. What it weighs, how it moves and how it smells is in Tackle/Baits.cs, in the same order.</summary>
    [Serializable] public sealed class BaitDef { public string Name; public int Price; /** Name of the model, or null where there is nothing of its own to draw. */ public string Model; /** Lies flat, so it ripples up and down instead of beating sideways. */ public bool Flat; }

    public static class TackleCatalog
    {
        /// <summary>Lures that can carry a soft bait and a natural bait: bucktail, high-low rig and jighead. On the two jigs the weight is the lead head itself.</summary>
        public const int Bucktail = 7, HiLo = 8, Jighead = 9;
        public static bool TakesBait(int lure) => lure is Bucktail or HiLo or Jighead; public static bool IsJig(int lure) => lure is Bucktail or Jighead;
        /// <summary>Models that this build has, told by the client when it starts. A bait or head without one isn't sold, lent or given to an AI angler, so nobody fishes with something that can't be seen.</summary>
        public static readonly System.Collections.Generic.HashSet<string> Models = new();
        public static bool Offered(int slot, int i) => slot switch { 3 => i != Jighead || Models.Contains("LureJighead"), 6 => SoftBaits[i].Model == null || Models.Contains(SoftBaits[i].Model), 8 => NaturalBaits[i].Model == null || Models.Contains(NaturalBaits[i].Model), _ => true };
        public static readonly BaitDef[] SoftBaits =
        {
            new() { Name = "No soft bait" }, new() { Name = "Brinekick swimming mullet 4 in", Price = 9, Model = "BaitMullet4" }, new() { Name = "Brinekick swimming mullet 5 in", Price = 10, Model = "BaitMullet5" },
            new() { Name = "Brinekick jerk shad 4 in", Price = 9, Model = "BaitJerkShad4" }, new() { Name = "Brinekick jerk shad 5 in", Price = 10, Model = "BaitJerkShad5" }, new() { Name = "Brinekick grub 6 in", Price = 10, Model = "BaitGrub6" },
        };
        public static readonly BaitDef[] BaitColours = { new() { Name = "Pearl white" }, new() { Name = "Chartreuse" }, new() { Name = "Pink shine" }, new() { Name = "Old copper" } };
        public static readonly Color[] BaitTints = { new(0.90f, 0.90f, 0.86f), new(0.62f, 0.90f, 0.18f), new(0.94f, 0.48f, 0.62f), new(0.46f, 0.25f, 0.13f) };
        public static readonly BaitDef[] NaturalBaits = { new() { Name = "No natural bait" }, new() { Name = "Squid strip", Price = 5, Model = "BaitSquidStrip", Flat = true }, new() { Name = "Spearing", Price = 6, Model = "BaitSpearing" }, new() { Name = "Live killie", Price = 12, Model = "BaitKillie" } };
        public static readonly LeaderDef[] Leaders =
        {
            new() { Name = "No leader, tied direct" },
            new() { Name = "Fluoro leader 1 m, 9 kg", Length = 1f, Price = 30, Line = new() { Name = "Fluoro leader 9 kg", Material = LineMaterial.Fluoro, BreakKg = 9, DiameterMm = 0.33f, StretchPercent = 14, Visibility = 0.12f, AbrasionResistance = 0.9f, Density = 1.78f } },
            new() { Name = "Fluoro leader 1.5 m, 18 kg", Length = 1.5f, Price = 60, Line = new() { Name = "Fluoro leader 18 kg", Material = LineMaterial.Fluoro, BreakKg = 18, DiameterMm = 0.50f, StretchPercent = 14, Visibility = 0.2f, AbrasionResistance = 0.95f, Density = 1.78f } },
            new() { Name = "Mono shock leader 3 m, 36 kg", Length = 3f, Price = 90, Line = new() { Name = "Mono shock leader 36 kg", Material = LineMaterial.Mono, BreakKg = 36, DiameterMm = 0.90f, StretchPercent = 22, Visibility = 0.6f, AbrasionResistance = 1f, Density = 1.14f } },
            // Against the teeth of bluefish. Its strength, thickness and stretch are those of LineSpec.WireLeader.
            new() { Name = "Wire leader 45 cm, 18 kg", Length = .45f, Price = 45, Line = new() { Name = "Wire leader 18 kg", Material = LineMaterial.Wire, BreakKg = 18, DiameterMm = 0.33f, StretchPercent = 1.1f, Visibility = 0.7f, AbrasionResistance = 1.1f, Density = 7.9f } },
        };
        public static readonly RodDef[] Rods =
        {
            new() { Name = "Cedar Creek 2.1 m Light", Length = 2.1f, ModulusGPa = 210, ButtRadius = 0.0052f, TipRadius = 0.0008f, WallRatio = 0.24f, CastWeightMin = 3, CastWeightMax = 14, Sensitivity = 0.9f, Price = 0, Accent = new Color(0.55f, 0.35f, 0.14f) },
            new() { Name = "Alpine Carbon 2.4 m Medium", Length = 2.4f, ModulusGPa = 265, ButtRadius = 0.0063f, TipRadius = 0.0010f, WallRatio = 0.24f, CastWeightMin = 7, CastWeightMax = 35, Sensitivity = 0.8f, Price = 420, Accent = new Color(0.08f, 0.16f, 0.32f) },
            new() { Name = "Salmon Runner 2.7 m Heavy", Length = 2.7f, ModulusGPa = 290, ButtRadius = 0.0078f, TipRadius = 0.0014f, WallRatio = 0.26f, CastWeightMin = 15, CastWeightMax = 80, Sensitivity = 0.65f, Price = 980, Accent = new Color(0.4f, 0.05f, 0.05f) },
            new() { Name = "Fjord Titan 2.2 m Boat", Length = 2.2f, ModulusGPa = 240, ButtRadius = 0.0115f, TipRadius = 0.0028f, WallRatio = 0.32f, CastWeightMin = 60, CastWeightMax = 500, Sensitivity = 0.45f, Handle = 0.77f, Price = 1900, Accent = new Color(0.45f, 0.06f, 0.08f) },
            new() { Name = "Barnegat Drifter 7 ft", Length = 2.13f, ModulusGPa = 250, ButtRadius = 0.0085f, TipRadius = 0.0024f, WallRatio = 0.28f, CastWeightMin = 55, CastWeightMax = 350, Sensitivity = 0.85f, Handle = 0.80f, Price = 0, Accent = new Color(0.10f, 0.20f, 0.32f) },
        };
        public static readonly ReelDef[] Reels =
        {
            new() { Name = "Silverline 2500 Spinning", MaxDragKg = 8, RetrievePerTurn = 0.73f, GearRatio = 5.2f, Smoothness = 0.7f, SpoolCapacity = 180, Price = 0, Accent = new Color(0.62f, 0.62f, 0.64f) },
            new() { Name = "Copperhead 4000 Spinning", MaxDragKg = 12, RetrievePerTurn = 0.92f, GearRatio = 5.8f, Smoothness = 0.85f, SpoolCapacity = 260, Price = 560, Accent = new Color(0.62f, 0.33f, 0.16f) },
            new() { Name = "Obsidian LP Baitcaster", Baitcaster = true, MaxDragKg = 14, RetrievePerTurn = 0.8f, GearRatio = 7.1f, Smoothness = 0.9f, SpoolCapacity = 200, Price = 760, Accent = new Color(0.07f, 0.07f, 0.08f) },
            new() { Name = "Kraken 30 Offshore", Baitcaster = true, MaxDragKg = 42, RetrievePerTurn = 0.95f, GearRatio = 4.1f, Smoothness = 0.95f, SpoolCapacity = 700, Drops = true, Price = 2400, Accent = new Color(0.72f, 0.55f, 0.2f) },
            new() { Name = "Drift 20 Star Drag", Baitcaster = true, Drops = true, MaxDragKg = 9, RetrievePerTurn = 0.66f, GearRatio = 6.0f, Smoothness = 0.93f, SpoolCapacity = 280, Price = 0, Accent = new Color(0.72f, 0.72f, 0.74f) },
        };
        public static readonly LineDef[] Lines =
        {
            new() { Name = "ClearFlex Mono 6 kg", Material = LineMaterial.Mono, BreakKg = 6, DiameterMm = 0.30f, StretchPercent = 24, Visibility = 0.45f, AbrasionResistance = 0.6f, Density = 1.14f, Price = 0, Tint = new Color(0.85f, 0.9f, 0.88f) },
            new() { Name = "MossBraid 12 kg", Material = LineMaterial.Braid, BreakKg = 12, DiameterMm = 0.20f, StretchPercent = 3.5f, Visibility = 0.85f, AbrasionResistance = 0.35f, Density = 0.97f, Price = 160, Tint = new Color(0.26f, 0.33f, 0.18f) },
            new() { Name = "GhostFluoro 9 kg", Material = LineMaterial.Fluoro, BreakKg = 9, DiameterMm = 0.33f, StretchPercent = 14, Visibility = 0.12f, AbrasionResistance = 0.9f, Density = 1.78f, Price = 220, Tint = new Color(0.92f, 0.94f, 0.95f) },
            new() { Name = "DeepSea Braid 45 kg", Material = LineMaterial.Braid, BreakKg = 45, DiameterMm = 0.42f, StretchPercent = 3, Visibility = 0.9f, AbrasionResistance = 0.5f, Density = 0.97f, Price = 480, Tint = new Color(0.75f, 0.6f, 0.1f) },
        };
        public static readonly WeightDef[] Weights =
        {
            new() { Name = "No weight" }, new() { Name = "1 oz bank sinker", Ounces = 1 }, new() { Name = "2 oz bank sinker", Ounces = 2 }, new() { Name = "4 oz bank sinker", Ounces = 4 },
            new() { Name = "6 oz bank sinker", Ounces = 6, Price = 12 }, new() { Name = "8 oz bank sinker", Ounces = 8, Price = 16 }, new() { Name = "12 oz bank sinker", Ounces = 12, Price = 24 }, new() { Name = "3 oz bank sinker", Ounces = 3 },
        };
        public static readonly LureDef[] Lures =
        {
            new() { Name = "Perch Crank 7", Type = LureType.Crankbait, MassG = 12, RunDepth = 1.6f, MaxDepth = 3, Flash = 0.6f, Vibration = 0.8f, HookSharpness = 0.8f, SizeCm = 7, Price = 0, Primary = new Color(0.55f, 0.62f, 0.12f), Secondary = new Color(0.9f, 0.32f, 0.08f) },
            new() { Name = "Quicksilver Spinner", Type = LureType.Spinner, MassG = 8, RunDepth = 1f, MaxDepth = 4, Flash = 0.95f, Vibration = 0.7f, HookSharpness = 0.85f, SizeCm = 4, Price = 45, Primary = new Color(0.85f, 0.85f, 0.88f), Secondary = new Color(0.8f, 0.1f, 0.1f) },
            new() { Name = "Glacier Spoon 28", Type = LureType.Spoon, MassG = 28, RunDepth = 4, MaxDepth = 18, Flash = 1f, Vibration = 0.5f, HookSharpness = 0.8f, SizeCm = 8, Price = 60, Primary = new Color(0.75f, 0.8f, 0.85f), Secondary = new Color(0.12f, 0.35f, 0.7f) },
            new() { Name = "Mayfly Emerger", Type = LureType.Fly, MassG = 4, RunDepth = 0.2f, MaxDepth = 1, Flash = 0.15f, Vibration = 0.1f, HookSharpness = 0.95f, SizeCm = 2, Price = 35, Primary = new Color(0.45f, 0.36f, 0.22f), Secondary = new Color(0.9f, 0.9f, 0.85f) },
            new() { Name = "Ghost Shad 12", Type = LureType.SoftShad, MassG = 24, RunDepth = 3, MaxDepth = 25, Flash = 0.35f, Vibration = 0.6f, HookSharpness = 0.9f, SizeCm = 12, Price = 70, Primary = new Color(0.8f, 0.82f, 0.78f), Secondary = new Color(0.25f, 0.4f, 0.3f) },
            new() { Name = "Ironhead Jig 40", Type = LureType.Jig, MassG = 40, RunDepth = 12, MaxDepth = 60, Flash = 0.3f, Vibration = 0.4f, HookSharpness = 0.9f, SizeCm = 9, Price = 80, Primary = new Color(0.2f, 0.45f, 0.2f), Secondary = new Color(0.85f, 0.75f, 0.2f) },
            new() { Name = "Abyssal Rig 300", Type = LureType.DeepRig, MassG = 300, RunDepth = 60, MaxDepth = 180, Flash = 0.5f, Vibration = 0.5f, HookSharpness = 0.85f, SizeCm = 22, Price = 190, Primary = new Color(0.9f, 0.35f, 0.4f), Secondary = new Color(0.2f, 0.9f, 0.7f) },
            new() { Name = "Bucktail Jig", Type = LureType.Jig, MassG = 85, RunDepth = 18, MaxDepth = 70, Flash = 0.4f, Vibration = 0.45f, HookSharpness = 0.92f, SizeCm = 12, Price = 40, Primary = new Color(0.92f, 0.92f, 0.86f), Secondary = new Color(0.35f, 0.75f, 0.2f) },
            new() { Name = "Fluke Hi-Lo Squid Rig", Type = LureType.SoftShad, MassG = 18, RunDepth = 14, MaxDepth = 90, Flash = 0.5f, Vibration = 0.5f, HookSharpness = 0.95f, SizeCm = 13, Price = 25, Primary = new Color(0.95f, 0.8f, 0.8f), Secondary = new Color(0.9f, 0.3f, 0.5f) },
            new() { Name = "Ball Jighead", Type = LureType.Jig, MassG = 85, RunDepth = 18, MaxDepth = 70, Flash = 0.35f, Vibration = 0.45f, HookSharpness = 0.92f, SizeCm = 13, Price = 15, Primary = new Color(0.92f, 0.92f, 0.86f), Secondary = new Color(0.92f, 0.92f, 0.86f) },
        };
    }

    [Serializable]
    public struct Loadout : IEquatable<Loadout>
    {
        public byte Rod, Reel, Line, Lure, Weight, Leader, Soft, Colour, Natural;
        public Loadout(int rod, int reel, int line, int lure, int weight = 0, int leader = 0, int soft = 0, int colour = 0, int natural = 0) { Soft = (byte)soft; Colour = (byte)colour; Natural = (byte)natural; Leader = (byte)leader; Rod = (byte)rod; Reel = (byte)reel; Line = (byte)line; Lure = (byte)lure; Weight = (byte)weight; }
        public LeaderDef LeaderDef => TackleCatalog.Leaders[Leader];
        /// <summary>The line at the hook: the leader if there is one.</summary>
        public LineDef HookLine => LeaderDef.Line ?? LineDef;
        /// <summary>How well a fish at the lure can see the line. A longer leader hides more of a bright main line.</summary>
        public float Visibility => Mathf.Lerp(LineDef.Visibility, HookLine.Visibility, 1f - Mathf.Exp(-LeaderDef.Length / 0.7f));
        public WeightDef WeightDef => TackleCatalog.Weights[Weight];
        /// <summary>A bucktail or jighead: its lead head is the weight, 3 oz unless another one is picked.</summary>
        public bool IsJig => TackleCatalog.IsJig(Lure); public float LeadOunces => IsJig && Weight == 0 ? 3 : WeightDef.Ounces;
        /// <summary>What the weight is called on this rig.</summary>
        public string WeightName => IsJig ? $"{LeadOunces:0} oz head" : WeightDef.Name;
        /// <summary>Can go to the bottom on the Jersey drift outfit.</summary>
        public bool Drifts => Rod == 4 && Reel == 4 && TackleCatalog.TakesBait(Lure) && LeadOunces > 0;
        /// <summary>Lure and sinker together, in grams.</summary>
        public float RigGrams => IsJig ? LeadOunces * 28.35f : LureDef.MassG + WeightDef.Grams;
        public RodDef RodDef => TackleCatalog.Rods[Rod];
        public ReelDef ReelDef => TackleCatalog.Reels[Reel];
        public LineDef LineDef => TackleCatalog.Lines[Line];
        public LureDef LureDef => TackleCatalog.Lures[Lure];
        public bool Valid => Rod < TackleCatalog.Rods.Length && Reel < TackleCatalog.Reels.Length && Line < TackleCatalog.Lines.Length && Lure < TackleCatalog.Lures.Length && Weight < TackleCatalog.Weights.Length && Leader < TackleCatalog.Leaders.Length && Soft < TackleCatalog.SoftBaits.Length && Colour < TackleCatalog.BaitColours.Length && Natural < TackleCatalog.NaturalBaits.Length;
        public bool Equals(Loadout o) => Rod == o.Rod && Reel == o.Reel && Line == o.Line && Lure == o.Lure && Weight == o.Weight && Leader == o.Leader && Soft == o.Soft && Colour == o.Colour && Natural == o.Natural;
        public static Loadout Starter => new(1, 0, 1, 0);
        /// <summary>What a Jersey boat hands you for fluke: 7 ft boat rod, conventional reel, braid, high-low rig, 6 oz, fluoro leader.</summary>
        public static Loadout FlukeDrift => new(4, 4, 1, 8, 4, 2);
        public static Loadout Offshore => new(3, 3, 3, 6);
    }

    /// <summary>Numbers that follow from the four parts together.</summary>
    public readonly struct GearStats
    {
        public readonly float CastSpeed, CastDistanceIndex, MaxDragN, BreakN, Stiffness, RetrieveSpeed, Stealth, Sensitivity, HookPower;
        public GearStats(Loadout l)
        {
            var r = l.RodDef; var e = l.ReelDef; var n = l.LineDef; var u = l.LureDef;
            // A rod throws best inside its rated casting weight.
            float g = l.RigGrams; float match = g < r.CastWeightMin ? Mathf.Lerp(0.45f, 1f, g / r.CastWeightMin) : g > r.CastWeightMax ? Mathf.Lerp(1f, 0.4f, Mathf.Clamp01((g - r.CastWeightMax) / (r.CastWeightMax * 1.5f))) : 1f;
            CastSpeed = (17f + 5.2f * r.Length) * match * (e.Baitcaster ? 1.03f : 1f) * Mathf.Lerp(1.05f, 0.9f, Mathf.InverseLerp(0.15f, 0.45f, n.DiameterMm));
            CastDistanceIndex = CastSpeed * CastSpeed / 9.81f;
            MaxDragN = e.MaxDragKg * 9.81f; BreakN = n.BreakKg * 9.81f;
            Stiffness = RodFlex.TipStiffness(r);
            RetrieveSpeed = e.RetrievePerTurn * 1.9f;
            Stealth = 1f - l.Visibility;
            Sensitivity = Mathf.Clamp01(r.Sensitivity * Mathf.Lerp(1.1f, 0.7f, n.StretchPercent / 25f) * Mathf.Lerp(1f, 0.6f, Mathf.Clamp01(l.WeightDef.Grams / 340f)));
            HookPower = Mathf.Clamp01(u.HookSharpness * Mathf.Lerp(1.05f, 0.72f, n.StretchPercent / 25f) * Mathf.Lerp(0.85f, 1.05f, Mathf.InverseLerp(200, 300, r.ModulusGPa)));
        }
    }

    /// <summary>
    /// Rod blank as a chain of rigid segments joined by springs. Each joint bends by moment * length / (E * I),
    /// where I comes from the tapered tube, and the shape is iterated because the load lever changes as it bends.
    /// </summary>
    public static class RodFlex
    {
        public const int Segments = 24;

        static float EI(RodDef r, float t)
        {
            float ro = Mathf.Lerp(r.ButtRadius, r.TipRadius, Mathf.Pow(t, 0.85f)), ri = ro * (1f - r.WallRatio * 2f);
            return r.ModulusGPa * 1e9f * 0.38f * Mathf.PI / 4f * (ro * ro * ro * ro - ri * ri * ri * ri) * (t * r.Length < r.Handle ? 60f : 1f);
        }

        /// <summary>Fills points (Segments + 1) from butt to tip. The load is a world-space force on the tip, in newtons.</summary>
        public static void Solve(RodDef rod, Vector3 butt, Vector3 dir, Vector3 load, Vector3[] points)
        {
            dir.Normalize();
            float seg = rod.Length / Segments, mag = load.magnitude;
            for (int i = 0; i <= Segments; i++) points[i] = butt + dir * (seg * i);
            if (mag < 1e-3f) return;
            Vector3 f = load / mag, axis = Vector3.Cross(dir, f);
            if (axis.sqrMagnitude < 1e-8f) return;
            axis.Normalize();
            float limit = Vector3.Angle(dir, f) * Mathf.Deg2Rad;
            Span<float> ang = stackalloc float[Segments];
            for (int it = 0; it < 14; it++)
            {
                Vector3 tip = points[Segments]; float total = 0;
                for (int i = 0; i < Segments; i++)
                {
                    float moment = Vector3.Dot(Vector3.Cross(tip - points[i], load), axis);
                    float a = Mathf.Clamp(moment * seg / EI(rod, (i + 0.5f) / Segments), 0, 0.5f);
                    ang[i] = Mathf.Lerp(ang[i], a, 0.5f);
                    total = Mathf.Min(limit, total + ang[i]); // the tip can point along the load, never past it
                    points[i + 1] = points[i] + Quaternion.AngleAxis(total * Mathf.Rad2Deg, axis) * dir * seg;
                }
            }
        }

        public static float Deflection(RodDef rod, float loadN)
        {
            var p = new Vector3[Segments + 1];
            Solve(rod, Vector3.zero, Vector3.up, Vector3.right * loadN, p);
            return Vector3.Distance(p[Segments], Vector3.up * rod.Length);
        }

        /// <summary>Small-load tip stiffness in N/m.</summary>
        public static float TipStiffness(RodDef rod) { float seg = rod.Length / Segments, d = 0; for (int i = 0; i < Segments; i++) { float x = rod.Length - seg * (i + 0.5f); d += x * x * seg / EI(rod, (i + 0.5f) / Segments); } return 1f / d; }
    }

    /// <summary>What a sinker does in moving water.</summary>
    public static class BottomRig
    {
        /// <summary>Terminal sink speed in m/s: weight against drag, so it grows with the square root of the mass.</summary>
        public static float SinkSpeed(float grams) => Mathf.Clamp(0.17f * Mathf.Sqrt(grams), 0.25f, 3.2f);
        /// <summary>Push of the current on the line in newtons: half the water density, times the drag of a cylinder, the width, the wetted length and the speed squared.</summary>
        public static float LineDragN(float length, float current, LineDef line) => 0.5f * 1025f * 1.1f * line.DiameterMm * 0.001f * length * current * current;
        /// <summary>Grams needed to hold bottom: enough to beat the push on the line, with a little for the sinker itself.</summary>
        public static float HoldGrams(float depth, float current, LineDef line) => 14f + 92f * LineDragN(depth, current, line);
        /// <summary>Thin line cuts through the water, so a diving lure gets deeper on it. Heavy fluoro helps a little too.</summary>
        public static float DiveFactor(LineDef line) => Mathf.Pow(0.25f / line.DiameterMm, 0.22f) * (1f + 0.12f * (line.Density - 1f));
        /// <summary>1 = stays put, 0 = swept along.</summary>
        public static float Hold(float grams, float depth, float current, LineDef line) => Mathf.Clamp01(grams / HoldGrams(depth, current, line));
    }

    public static class CastBallistics
    {
        public const float Gravity = 9.81f;
        /// <summary>Air drag plus the pull of line leaving the spool, as one deceleration factor (1/m).</summary>
        public static float DragFactor(LureDef l, LineDef line)
        {
            float m = l.MassG * 0.001f, area = Mathf.PI * Mathf.Pow(l.SizeCm * 0.01f * 0.22f, 2);
            return (0.5f * 1.225f * 0.7f * area + 0.0000045f * (line.DiameterMm / 0.2f)) / m;
        }
        public static Vector3 LaunchVelocity(in GearStats g, float power, Vector3 aim)
        {
            Vector3 flat = new Vector3(aim.x, 0, aim.z).normalized;
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(aim.normalized.y, -1, 1)) + 0.62f, 0.2f, 1.1f);
            return (flat * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch)) * (g.CastSpeed * Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(power)));
        }
        public static void Step(ref Vector3 p, ref Vector3 v, Vector3 wind, float k, float dt)
        {
            Vector3 rel = v - wind;
            v += (Vector3.down * Gravity - rel * (rel.magnitude * k)) * dt;
            p += v * dt;
        }
    }
}
