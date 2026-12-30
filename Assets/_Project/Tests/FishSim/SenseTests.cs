using System;
using System.Linq;
using System.Reflection;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    public class SenseTests
    {
        static readonly FishSpecies F = FishSpecies.SummerFlounder;
        static float SightAt(FishLab w, float metres, float3 colour, float up = 0.3f, bool moving = true) { float3 eye = new float3(0, -w.DepthM + 0.05f, 0), at = eye + new float3(metres, up, 0); return Senses.Sight(F, eye, at, w.Query(at, eye), w.Constants, -w.DepthM, Senses.BottomColour(SubstrateId.Sand), 0.0034f, colour, 0, 0.5f, 0, moving).Ratio; }
        static float Range(Func<float, float> ratio) { float far = 0; for (float r = 0.05f; r < 300; r *= 1.02f) if (ratio(r) > 1) far = r; return far; } // the farthest: close up a thing can match its background and stand out again further off

        [Test] public void MurkShortensSight()
        {
            var white = new float3(0.7f, 0.7f, 0.65f); float last = 99; foreach (float murk in new[] { 0.3f, 1f, 4f }) { var w = new FishLab { Murk = murk }; float r = Range(m => SightAt(w, m, white)); TestContext.WriteLine($"murk {murk}: sees a squid strip from {r:F1} m"); Assert.Less(r, last); last = r; var c = w.Constants; float beam = WaterFormulas.Beam(c.AbsorptionPerMetre, c.ScatteringPerMetre).y; Assert.That(r * beam, Is.InRange(2f, 4.8f), "a diver sees a black disc from 4.8 beam lengths, and a flounder with its coarser eyes can't do better"); }
        }
        [Test] public void DarknessShortensSight() { var w = new FishLab(); var white = new float3(0.7f, 0.7f, 0.65f); float day = Range(m => SightAt(w, m, white)); w.Lux = 5; float dusk = Range(m => SightAt(w, m, white)); w.Lux = 0.002f; float night = Range(m => SightAt(w, m, white)); TestContext.WriteLine($"day {day:F1} m, dusk {dusk:F1} m, night {night:F2} m"); Assert.Less(dusk, day); Assert.Less(night, dusk); Assert.Less(night, 0.8f); }
        [Test] public void RedLooksLikeAlmostNothingDeepDown() { var w = new FishLab(); foreach (float d in new[] { 3f, 24f }) { w.DepthM = d; TestContext.WriteLine($"{d} m deep: white {Range(m => SightAt(w, m, new float3(.7f, .7f, .7f))):F1} m, green {Range(m => SightAt(w, m, new float3(.1f, .7f, .2f))):F1} m, red {Range(m => SightAt(w, m, new float3(.7f, .05f, .05f))):F1} m, black {Range(m => SightAt(w, m, new float3(.05f, .05f, .05f))):F1} m"); } float3 eye = new float3(0, -23.95f, 0), at = eye + new float3(2, .3f, 0); Assert.Less(w.Query(at, eye).DownwellingLux.x, 0.02f * w.Query(at, eye).DownwellingLux.y); }
        [Test] public void ConesPeakWhereTheyWereMeasured() { foreach (float peak in new[] { 449f, 525f }) { float best = 0, where = 0; for (float nm = 380; nm < 700; nm++) { float v = Senses.Cone(peak, nm); if (v > best) { best = v; where = nm; } } Assert.AreEqual(peak, where, 4); } }
        [Test] public void HearingFollowsTheMeasuredCurve() { Assert.AreEqual(4e-5f, Senses.HearingThreshold(F, 30), 1e-7f); Assert.AreEqual(4e-5f, Senses.HearingThreshold(F, 100), 1e-7f); Assert.Greater(Senses.HearingThreshold(F, 250), 3e-3f); }
        [Test] public void ItHearsAThudButNotAPing()
        {
            var thud = new AcousticImpulseEvent { FreqHzBand = new float2(40, 300), SplDb = 130, DurationSeconds = 0.03f }; var ping = new AcousticImpulseEvent { FreqHzBand = new float2(150000, 250000), SplDb = 210, DurationSeconds = 0.1f }; var hull = new AcousticImpulseEvent { FreqHzBand = new float2(30, 400), SplDb = 172, DurationSeconds = 0.1f }; float3 x = default;
            TestContext.WriteLine($"sinker on sand {Range(m => Senses.Hearing(F, thud, m, 4)):F1} m, bang on the hull {Range(m => Senses.Hearing(F, hull, m, 4)):F0} m, sonar {Senses.Hearing(F, ping, 5, 4):G2} at 5 m"); Assert.Greater(Senses.Hearing(F, thud, 3, 4), 1); Assert.Less(Senses.Hearing(F, thud, 60, 4), 1); Assert.Less(Senses.Hearing(F, ping, 5, 4), 1); _ = x;
        }
        [Test] public void TheLateralLineOnlyReachesAboutABodyLength() { float r = Range(m => Senses.LateralLine(F, 0.02f / 1080 + 0.17f / 11340, 0.4f, 0, 0, m, 0.03f, 0)); TestContext.WriteLine($"feels a bait and sinker from {r:F2} m"); Assert.That(r, Is.InRange(0.15f, 1.0f)); }
        [Test] public void HungerSharpensSmellAsMeasured() { Assert.AreEqual(3143, Senses.SmellThreshold(F, 0) / Senses.SmellThreshold(F, 1), 60); }
    }

    public class HonestyTests
    {
        [Test] public void NoDecisionCodeHoldsADie()
        {
            foreach (var t in new[] { typeof(Mind), typeof(Senses), typeof(Mouth), typeof(Fight), typeof(FreeBody), typeof(Spine), typeof(FishCore), typeof(Sensed), typeof(BaitSensed), typeof(FishSpecies) })
            {
                var all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance; var used = t.GetFields(all).Select(f => f.FieldType).Concat(t.GetMethods(all).SelectMany(m => m.GetParameters().Select(p => p.ParameterType).Concat(m.GetMethodBody()?.LocalVariables.Select(v => v.LocalType) ?? Array.Empty<Type>())));
                Assert.IsFalse(used.Any(u => u.Name.Contains("Random") || u.Name == "Rng"), t.Name + " uses a random number generator");
            }
        }
        [Test] public void TheMindIsHandedOnlyWhatWasSensed()
        {
            var given = typeof(Mind).GetMethod("Decide").GetParameters().Select(p => p.ParameterType.IsByRef ? p.ParameterType.GetElementType() : p.ParameterType).Where(t => t.IsInterface || t.Namespace == "Leviathan.Contracts").ToArray(); Assert.IsEmpty(given);
        }
        [Test] public void TheSpeciesFileHasNoLureList() { foreach (var f in typeof(FishSpecies).GetFields()) { string n = f.Name.ToLowerInvariant(); Assert.IsFalse(n.Contains("lure") || n.Contains("affinity") || n.Contains("chance"), f.Name); } }
        [Test] public void NothingThatWentUnnoticedReachesTheMind()
        {   // Far too murky and dark to see. The bait's details must not leak through, or a later change could use them.
            var s = FishSpecies.SummerFlounder; var f = new FishCore { Kg = 1.5f, Length = s.LengthFor(1.5f), Boldness = 1, Full = 0, White = 1, Red = 1, ScentAge = 1000, Emerging = 1, Forward = new float3(1, 0, 0), Hand = 1 }; Span<Verdict> said = stackalloc Verdict[6]; Span<BaitSensed> b = stackalloc BaitSensed[1]; b[0] = new BaitSensed { Token = 5, Ratio = 0.99f, Length = 0.13f, Velocity = new float3(0.2f, 0, 0), At = new float3(1, 0, 0), Bright = 1, Flash = 1 };
            for (int i = 0; i < 2000; i++) { var w = Mind.Decide(s, ref f, new Sensed { TempC = 17, Oxygen = 7, Light = 10 }, b, i * .05, .05f, said, out int n); Assert.IsFalse(w.Activity == FishActivity.Follow || w.Activity == FishActivity.Strike || w.Activity == FishActivity.Investigate); }
        }
    }
}
