// The same formulas as csharp/WaterFormulas.cs. tests/run.sh compares the two.
#ifndef LEVIATHAN_FORMULAS
#define LEVIATHAN_FORMULAS

float3 LvnBeam(float3 a, float3 b) { return a + b; }

float3 LvnKd(float3 a, float3 b) { return sqrt(a * a + 0.255 * a * b); }

float3 LvnTransmittance(float3 perMetre, float metres) { return exp(-perMetre * metres); }

#define LVN_WATER_IOR 1.333

// Added in version 3. Water velocity at height y, from the baked map that the sign of flowScale picks.
float3 LvnCurrent(float3 baked, float flowScale, float driftEast, float driftNorth, float driftDepth, float y)
{
    float top = exp(min(0.0, y) / max(0.01, driftDepth));
    return baked * abs(flowScale) + float3(driftEast, 0.0, driftNorth) * top;
}

float3 LvnViewLoss(float3 a, float3 b, float directionY) { return max(1e-4, LvnBeam(a, b) - LvnKd(a, b) * directionY); }

float3 LvnContrast(float3 a, float3 b, float directionY, float metres) { return LvnTransmittance(LvnViewLoss(a, b, directionY), metres); }

float3 LvnSunInWater(float3 sunDirection)
{
    float x = sunDirection.x / LVN_WATER_IOR, z = sunDirection.z / LVN_WATER_IOR;
    return float3(x, -sqrt(1.0 - x * x - z * z), z);
}

float LvnPhase(float g, float cosine) { return (1.0 - g * g) / (12.5663706 * pow(max(1e-4, 1.0 + g * g - 2.0 * g * cosine), 1.5)); }

// The water's own glow. What goes in, what comes out and what is left out: see WaterFormulas.Glow.
float3 LvnGlow(float3 a, float3 b, float phaseG, float3 daylight, float3 sunDirection, float eyeDepth, float3 direction, float metres)
{
    float3 sun = LvnSunInWater(sunDirection), loss = LvnViewLoss(a, b, direction.y), share = b / max(1e-4, LvnBeam(a, b));
    share = share * share;
    float cosine = -dot(sun, direction);
    float3 phase = LvnPhase(phaseG, cosine) * (1.0 - share) + LvnPhase(0.56, cosine) * share;
    float3 path = 1.0 / loss;
    if (metres >= 0.0) path = path * (1.0 - exp(-loss * metres));
    return b * phase * daylight * LvnTransmittance(LvnKd(a, b), max(0.0, eyeDepth)) * path / -sun.y;
}

// Added in version 6. Soft shadows and light patterns under water. How to use them: see WaterFormulas.Scatterings.
float3 LvnScatterings(float3 a, float3 b, float3 sunDirection, float depth)
{
    float slant = -1.0 / LvnSunInWater(sunDirection).y;
    return max(0.0, (LvnBeam(a, b) * slant - LvnKd(a, b)) * max(0.0, depth));
}

float LvnScatterG(float phaseG, float times) { return times <= 0.0 ? 1.0 : max(0.42, pow(phaseG, 0.7 * times)); }

float LvnTurnCosine(float g, float u)
{
    if (g > 0.9999) return 1.0;
    if (g < 1e-3) return 2.0 * u - 1.0;
    float s = (1.0 - g * g) / (1.0 - g + 2.0 * g * u);
    return min(1.0, max(-1.0, (1.0 + g * g - s * s) / (2.0 * g)));
}

float LvnGlowTimes(float times, float cosineToSun) { return times * (1.0 - 0.7 * pow(max(0.0, cosineToSun), 12.0)); }

float LvnGlowBehind(float times, float cosineToSun) { return 0.72 / (1.0 + times / 12.0) * min(1.0, 2.0 * (1.0 - cosineToSun)); }

float3 LvnPatternLeft(float3 a, float3 b, float phaseG, float3 sunDirection, float depth, float size)
{
    float path = max(0.0, depth) / -LvnSunInWater(sunDirection).y, q = 6.2831853 * (1.0 - phaseG) / sqrt(phaseG) * path / max(1e-3, size);
    float still = path * (q < 1e-3 ? 1.0 - 0.5 * q : (1.0 - exp(-q)) / q);
    return exp(min(0.0, b * still - LvnScatterings(a, b, sunDirection, depth)));
}

float LvnTemperatureC(float depth, float surfaceC, float deepC, float thermoclineDepth, float thermoclineWidth)
{
    return surfaceC + (deepC - surfaceC) / (1.0 + exp(-(depth - thermoclineDepth) / (thermoclineWidth * 0.35)));
}
#endif
