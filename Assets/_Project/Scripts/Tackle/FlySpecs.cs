using System;
using Unity.Mathematics;

namespace Leviathan.Tackle
{
    /// <summary>
    /// A floating weight-forward fly line. The heavy head near the fly carries the cast; the thin running line behind it only follows.
    /// Lengths in metres from the leader end. [M] from the line-weight standard, [E] our estimate.
    /// </summary>
    [Serializable]
    public sealed class FlyLineSpec
    {
        public string Name = "WF8F";
        public double TipDiameter = 0.00105, BellyDiameter = 0.00154, RunningDiameter = 0.00105;                 // [E], checked against the standard's weight below
        public double FrontTaper = 2.4, Belly = 6.4, RearTaper = 2.6, Length = 30;                              // [E]
        /// <summary>Tiny glass bubbles in the coating make it lighter than water.</summary>
        public double Density = 860;                                                                            // [E]
        public double EA = 1400, InnerDamping = 0.004, BreakN = 130;                                            // [E]
        /// <summary>Weight of the first 30 feet that the standard asks of an 8-weight: 210 grains, give or take 8. [M]</summary>
        public const double StandardKg8 = 210 * 6.479891e-5, StandardSlackKg8 = 8 * 6.479891e-5;

        public double Diameter(double s)
        {
            if (s < FrontTaper) return math.lerp(TipDiameter, BellyDiameter, s / FrontTaper); s -= FrontTaper + Belly;
            if (s < 0) return BellyDiameter; return s < RearTaper ? math.lerp(BellyDiameter, RunningDiameter, s / RearTaper) : RunningDiameter;
        }
        public double MassPerMetre(double s) { double d = Diameter(s); return Density * math.PI_DBL / 4 * d * d; }
        public double Mass(double from, double to) { double m = 0, w = (to - from) / 200; for (int i = 0; i < 200; i++) m += MassPerMetre(from + (i + 0.5) * w) * w; return m; }
    }

    /// <summary>Nylon that gets thinner towards the fly, so the last of the energy turns the fly over.</summary>
    [Serializable]
    public sealed class LeaderSpec
    {
        public double Length = 3.4, ButtDiameter = 0.00055, TippetDiameter = 0.00028, TippetLength = 0.8, ButtLength = 1.4, Density = 1140, TippetBreakN = 55;
        /// <summary>s from the fly.</summary>
        public double Diameter(double s) => s < TippetLength ? TippetDiameter : math.lerp(TippetDiameter, ButtDiameter, math.saturate((s - TippetLength) / math.max(0.01, Length - TippetLength - ButtLength)));
    }

    [Serializable]
    public sealed class FlySpec
    {
        public string Name = "Bomber, size 6";
        public double Kg = 0.00020, Length = 0.030;
        /// <summary>Drag of the whole fly in air or water, as area times drag factor, m^2. A 1.5 cm ball with factor 0.4, as in Spolek 1986.</summary>
        public double DragArea = 0.4 * math.PI_DBL / 4 * 0.015 * 0.015;
        /// <summary>The most the surface film carries before the fly goes under, N. 0 for a wet fly that sinks at once. [E]</summary>
        public double FilmN = 0.012;
        /// <summary>kg/m^3 with the hook. Spun deer hair is full of air, so a bomber pulled under comes back up; a wet fly is about 2500 and stays down. [E]</summary>
        public double Density = 650;
        /// <summary>Share of light sent back in the 620, 530 and 450 nm bands: brown deer hair. [E]</summary>
        public float3 Reflectance = new float3(0.12f, 0.10f, 0.12f);
        /// <summary>From point to shank, mm, on a size 6 salmon dry-fly hook. [E]</summary>
        public float HookGapMm = 8.5f;
    }

    [Serializable]
    public sealed class FlySetup
    {
        public RodSpec Rod; public FlyLineSpec Line = new FlyLineSpec(); public LeaderSpec Leader = new LeaderSpec(); public FlySpec Fly = new FlySpec();
        /// <summary>The disc brake at its firmest, the pull at the line of a hand that holds as hard as it can, and what the turning spool weighs as felt at the line. [E]</summary>
        public double MaxDragN = 60, HandN = 45, SpoolKg = 0.08;
        /// <summary>m, to where the line lies on a large-arbor reel for an 8-weight: one turn of the handle takes up 25 cm. [E]</summary>
        public double ReelRadius = 0.04;

        /// <summary>
        /// A 9 ft 6 in single-hander for an 8-weight line. Tube sizes and stiffness follow the measured rod in Shock and Vibration 18 (2011) 839-855. Stiffness is then set so that
        /// 157 g at the tip, 63 US cents, pulls it down by a third of its length: that is what the Common Cents scale calls an 8-weight.
        /// </summary>
        public static FlySetup Salmon8() => new FlySetup
        {
            Rod = new RodSpec { Name = "Humber 9 ft 6 in, 8-weight", Length = 2.90, Handle = 0.27, ReelAt = 0.12, ButtRadius = 0.0055, TipRadius = 0.00095, WallRatio = 0.12, TaperPower = 0.95, BlankGPa = 73, Damping = 0.05, BreakStrain = 0.012, Guides = new[] { 0.24, 0.40, 0.54, 0.66, 0.77, 0.86, 0.94 } },
        };
    }
}
