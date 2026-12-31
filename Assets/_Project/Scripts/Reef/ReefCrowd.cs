using Leviathan.FishSim;
using Unity.Mathematics;

namespace Leviathan.Reef
{
    /// <summary>
    /// How many fish of a kind live round a wreck, and in which circles. These numbers set the pace of the fishing, because a bite only comes when a fish notices the bait. Tools/bites measures it, see docs/REEF.md.
    /// The game and that tool both read this table, so what is measured is what is played.
    /// </summary>
    public static class ReefCrowd
    {
        /// <summary>middle: the middle of the wrecks. turn: which way the patches and the school lie, from the world's seed. population: of a kind that has no circles of its own here.</summary>
        public static (int Count, float2 Centre, float Radius)[] Of(ushort kind, float2 middle, uint seaSeed, int population)
        {
            if (kind == FishSpecies.BlackSeaBassId) return new[] { (90, middle, 40f) };
            if (kind == FishSpecies.BluefishId) { float way = math.radians(seaSeed % 360); return new[] { (30, middle + 75 * new float2(math.cos(way), math.sin(way)), 8f) }; } // One school, close together from the start. It comes by the wrecks now and then: starting there, it took every bait within seconds.
            if (kind != FishSpecies.SummerFlounderId) return new[] { (population, middle, 130f) };
            // Most fish are at the wrecks. Four patches of flounder lie on the open sand, somewhere else in every world, and between them there is next to nothing, so it matters where the boat drifts.
            return new[] { (150, middle, 40f), (40, Patch(0), 30f), (40, Patch(1), 30f), (40, Patch(2), 30f), (40, Patch(3), 30f), (40, middle, 130f) };
            float2 Patch(int i) => PatchAt(middle, seaSeed, i);
        }
        public static float2 PatchAt(float2 middle, uint seaSeed, int i) { float a = math.radians(seaSeed % 90) + i * math.PI / 2; return middle + 65 * new float2(math.cos(a), math.sin(a)); }
    }
}
