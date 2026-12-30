using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>Fish are solid to each other. Each body is a straight spindle with an oval section: thickest a third of the way back, thin at the snout and the tail.</summary>
    public static class Bodies
    {
        const int Rings = 6;
        /// <summary>Half the thickness at t (0 = snout, 1 = tip of the tail) toward a direction across the body, m.</summary>
        static float Thick(FishSpecies s, in FishCore f, float t, float3 way)
        {
            float round = math.sin(math.PI * math.pow(math.clamp(t, 0.02f, 1f), 0.6f)), up = math.dot(way, f.Up), side = math.dot(way, math.cross(f.Up, f.Forward)), high = s.Flat ? s.WidthShare : s.DepthShare, wide = s.Flat ? s.DepthShare : s.WidthShare;
            return 0.5f * f.Length * math.max(0f, round) * math.sqrt(up * up * high * high + side * side * wide * wide);
        }
        /// <summary>How deep two fish are in each other, m, and which way the first has to go to get out. 0 or less when they are clear.</summary>
        public static float Overlap(FishSpecies sa, in FishCore a, FishSpecies sb, in FishCore b, out float3 way)
        {
            way = default; float3 snout = b.Pos + b.Forward * (sb.NoseAt * b.Length), at = a.Pos + a.Forward * (sa.NoseAt * a.Length); float worst = 0f;
            for (int k = 0; k < Rings; k++)
            {
                float t = 0.04f + 0.16f * k; float3 p = at - a.Forward * (t * a.Length); float u = math.saturate(math.dot(snout - p, b.Forward) / b.Length); float3 d = p - (snout - b.Forward * (u * b.Length)); float far = math.length(d);
                // Two that are in the very same place go apart sideways, the older one to its right.
                float3 n = far > 1e-3f ? d / far : math.normalizesafe(math.cross(a.Up, a.Forward), new float3(1, 0, 0)) * (a.Id < b.Id ? 1f : -1f); float deep = Thick(sa, a, t, n) + Thick(sb, b, u, n) - far; if (deep > worst) { worst = deep; way = n; }
            }
            return worst;
        }
    }
}
