using System;

namespace Leviathan.Water
{
    /// <summary>
    /// Tidal current from five tides that beat against each other, so springs, neaps and uneven days come out by themselves.
    /// Shares follow the usual mix on the Jersey coast, where the twice-a-day moon tide rules. Springs fall on new and full moon of WorldClock.MoonPhase.
    /// </summary>
    public static class Tide
    {
        // hours per cycle, share of the main tide: M2, S2, N2, K1, O1
        static readonly (double hours, double share)[] Parts = { (12.4206, 1), (12, .20), (12.6583, .23), (23.9345, .18), (25.8193, .13) };
        const double Sum = 1.74;

        /// <summary>-1 = strongest ebb, 0 = slack, +1 = strongest flood of the biggest spring tide. An ordinary tide peaks near 0.6.</summary>
        public static float Phase(double clockSeconds)
        {
            double h = clockSeconds / 3600, s = 0;
            foreach (var (hours, share) in Parts) s += share * Math.Sin(2 * Math.PI * (h % hours) / hours);
            return (float)(s / Sum);
        }
    }
}
