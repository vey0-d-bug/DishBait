using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Water;
using Unity.Mathematics;
using UnityEngine;

/// <summary>Tests of the reef's water against known answers. No Unity needed. Every number compared with comes from a formula or a source, not from an earlier run.</summary>
public static class Checks
{
    sealed class Stream<T> : IEventStream<T> where T : unmanaged
    {
        readonly List<T> all = new(); public void Post(in T e) => all.Add(e);
        public int Read(ref long cursor, Span<T> into, out int missed) { missed = 0; int n = Math.Min(into.Length, all.Count - (int)cursor); for (int i = 0; i < n; i++) into[i] = all[(int)cursor + i]; cursor += n; return n; }
    }
    sealed class World : IWaterContext, ISkySource
    {
        public Stream<OdorPuffEmit> Mail = new(); public IEventStream<OdorPuffEmit> Odors => Mail; public IEventSink<AcousticImpulseEvent> Sounds { get; } = new Stream<AcousticImpulseEvent>(); public int CopyBoats(Span<BoatState> into) => 0;
        public WorldSession Session => new WorldSession { WorldNumber = Number }; public uint Number = 1; public double ClockSeconds { get; set; } = 9 * 3600; public WeatherState Weather { get; set; } = WeatherState.Of(WeatherPreset.ClearDay);
    }

    static int failed; static void Check(string what, bool ok, string found) { Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {what}: {found}"); if (!ok) failed++; }
    static void Near(string what, double got, double want, double off, string unit = "") => Check(what, Math.Abs(got - want) <= off, $"{got:0.####}{unit}, expected {want:0.####} within {off:0.####}");

    public static int Run(string heights, string resources)
    {
        var bed = Bathymetry.Load(heights); var flow = FlowField.Load(File.ReadAllBytes(Path.Combine(resources, "jersey_flow.bytes"))); var bottom = BottomMap.Load(File.ReadAllBytes(Path.Combine(resources, "jersey_bottom.bytes")));
        var w = new World(); var sea = new ReefWater(w, w, bed, flow, bottom, 7); Tides(); Formulas(); WavesTest(bed, sea.Depth); Light(w, sea); Currents(w, sea, bed); Smell(w, sea); Shapes(sea); Place(w, sea, bed); Swap(w, sea); Weathers(w, sea); Speed(w, sea);
        Console.WriteLine(failed == 0 ? "all passed" : $"{failed} FAILED"); return failed == 0 ? 0 : 1;
    }

    static void Run(World w, ReefWater sea, double from, double seconds, Action<double> each = null)
    {
        for (int t = 0; t < seconds * 60; t++) { double now = from + t / 60.0; w.ClockSeconds += 30 / 60.0; if (t % 60 == 0) sea.Step(SimLoops.Macro, now, 1); if (t % 6 == 0) { each?.Invoke(now); sea.Step(SimLoops.Odor, now, .1f); } sea.Step(SimLoops.Meso, now, 1 / 60f); }
    }

    static void Tides()
    {
        int turns = 0; float last = Tide.Phase(1), top = 0; double days = 59; for (double t = 600; t < days * 86400; t += 300) { float p = Tide.Phase(t); if (p > 0 != last > 0) turns++; last = p; top = Math.Max(top, Math.Abs(p)); }
        Near("hours between slack waters", days * 24 / turns, 6.21, .05); Check("tide never passes full flood or ebb", top <= 1 && top > .8, $"{top:0.00}");
        float Biggest(double day) { float m = 0; for (double h = -13; h < 13; h += .1) m = Math.Max(m, Math.Abs(Tide.Phase((day * 24 + h) * 3600))); return m; }
        Check("springs are stronger than neaps", Biggest(0) + Biggest(14.8) > 1.2f * (Biggest(7.4) + Biggest(22.1)), $"new moon {Biggest(0):0.00}, half {Biggest(7.4):0.00}, full {Biggest(14.8):0.00}, half {Biggest(22.1):0.00}");
    }

    static void Formulas()
    {
        Near("oxygen in sea water at 10 degrees and 35 ppt (Garcia and Gordon's check value, 274.6 micromol/kg)", SeaFormulas.OxygenSaturation(10, 35), 274.61 * 1.025 * .031998, .02, " mg/l");
        Near("speed of sound at 10 degrees, 35 ppt", SeaFormulas.SoundSpeed(10, 35, 0), 1489.8, 1, " m/s"); Near("sound soaked up at 200 kHz, 10 degrees, 35 ppt", SeaFormulas.SoundAbsorption(200000, 10, 35, 10), 54, 6, " dB/km");
        Near("sound at 1 m loses nothing", SeaFormulas.SoundLoss(1, 200, 15, 31, 23), 0, .01); Near("sound at 10 m loses 20 dB", SeaFormulas.SoundLoss(10, 200, 15, 31, 23), 20, .1); Near("ten times the distance costs 10 dB in shallow water", SeaFormulas.SoundLoss(1000, 200, 15, 31, 23) - SeaFormulas.SoundLoss(100, 200, 15, 31, 23), 10, .1);
        float k = SeaFormulas.WaveNumber(2 * Mathf.PI / 8, 23.5f); Near("wave formula holds for an 8 s swell", 9.81 * k * Math.Tanh(k * 23.5), Math.Pow(2 * Math.PI / 8, 2), 1e-5); Near("bottom drag", SeaFormulas.BedDrag(23.5f), .003, .0006);
        double mean = 0; for (int i = 0; i < 4000; i++) mean += SeaFormulas.Profile((i + .5f) / 4000 * 23.5f, 23.5f) / 4000; Near("speed profile averages to the depth average", mean, 1, .01);
        Near("absorption of pure water is in the total, red", WaterClarity.Absorption(0).x - .2755, .05, .05); Near("surface throws back 2% straight down", WaterClarity.Fresnel(1), .0204, .0003); Near("and everything at a grazing angle", WaterClarity.Fresnel(0), 1, 1e-4);
        var swirl = new Turbulence(5); double sq = 0, div = 0; var r = new Rng(9); for (int i = 0; i < 20000; i++) { var p = new float3(r.Range(-80, 80), r.Range(-80, 80), r.Range(-80, 80)); var v = swirl.At(p, r.Range(0, 200)); sq += (v.x * v.x + v.y * v.y + v.z * v.z) / 3 / 20000; }
        for (int i = 0; i < 200; i++) { var p = new float3(r.Range(-9, 9), r.Range(-9, 9), r.Range(-9, 9)); const float e = .01f; div = Math.Max(div, Math.Abs(swirl.At(new float3(p.x + e, p.y, p.z), 1).x - swirl.At(new float3(p.x - e, p.y, p.z), 1).x + swirl.At(new float3(p.x, p.y + e, p.z), 1).y - swirl.At(new float3(p.x, p.y - e, p.z), 1).y + swirl.At(new float3(p.x, p.y, p.z + e), 1).z - swirl.At(new float3(p.x, p.y, p.z - e), 1).z) / (2 * e)); }
        Near("swirls have the strength asked for", Math.Sqrt(sq), 1, .05); Check("swirls never squeeze the water", div < .01, $"{div:0.0000} per second");
    }

    static void WavesTest(Bathymetry bed, float deep)
    {
        var a = new WaveField(3, bed, deep); var b = new WaveField(3, bed, deep); a.SetWind(new float2(-7, 0)); b.SetWind(new float2(-7, 0)); double sq = 0, m = 0, sway = 0, slope = 0; int n = 0; var r = new Rng(4);
        for (int k = 0; k < 30; k++) { double t = k * 37.3; for (int i = 0; i < 300; i++) { var s = a.Sample(r.Range(-200, 700), r.Range(-500, 500), t); sq += s.Height * s.Height; m += s.Height; sway += s.OrbitalVelocity.x * s.OrbitalVelocity.x + s.OrbitalVelocity.z * s.OrbitalVelocity.z; n++; } }
        Near("wave height found on the surface against the spectrum", 4 * Math.Sqrt(sq / n) / a.SignificantHeight, 1, .12); Near("sideways water speed at the surface against the spectrum", Math.Sqrt(sway / n / 2) / a.Surge(0), 1, .15); Near("mean level", m / n, 0, .06, " m");
        // Shore Protection Manual, JONSWAP: Hs = 0.0016 sqrt(gF/U^2) U^2/g, with the swell added by energy.
        double sea = .0016 * Math.Sqrt(9.81 * 75000) * 7 / 9.81; Console.WriteLine($"      onshore wind of 7 m/s: {a.SignificantHeight:0.00} m waves");
        double worstN = 0, worstV = 0, worstT = 0; for (int i = 0; i < 300; i++)
        {
            float x = r.Range(-100, 100), z = r.Range(-100, 100); double t = r.Range(0, 500); const float e = .13f; var s = a.Sample(x, z, t); float hx = (a.Sample(x + e, z, t).Height - a.Sample(x - e, z, t).Height) / (2 * e), hz = (a.Sample(x, z + e, t).Height - a.Sample(x, z - e, t).Height) / (2 * e);
            worstN += Math.Abs(-s.Normal.x / s.Normal.y - hx) + Math.Abs(-s.Normal.z / s.Normal.y - hz); double dt = .02, rise = (a.Sample(x, z, t + dt).Height - a.Sample(x, z, t - dt).Height) / (2 * dt); worstV += Math.Abs(s.OrbitalVelocity.y - s.OrbitalVelocity.x * hx - s.OrbitalVelocity.z * hz - rise); worstT = Math.Max(worstT, Math.Abs(s.Height - b.Sample(x, z, t).Height)); slope += Math.Abs(hx) + Math.Abs(hz);
        }
        Check("normals fit the surface", worstN / slope < .15, $"{100 * worstN / slope:0.0}% of the slope off"); Check("water on the surface stays on the surface", worstV / 300 < .03, $"{worstV / 300:0.000} m/s off"); Check("two PCs see the same waves", worstT == 0, $"{worstT} m apart");
        // A single long wave has to travel at the speed of the wave formula: follow the swell's phase by asking 8 s later.
        var calm = new WaveField(3, bed, deep); double now = 0, half = 0, full = 0; for (int i = 0; i < 4000; i++) { float x = r.Range(0, 500), z = r.Range(-500, 500); double t = r.Range(0, 900); double h = calm.Sample(x, z, t).Height; now += h * h; half += h * calm.Sample(x, z, t + 4).Height; full += h * calm.Sample(x, z, t + 8).Height; }
        Check("on a calm day the swell comes back after 8 seconds and is opposite after 4", full / now > .6 && half / now < -.6, $"{full / now:0.00} and {half / now:0.00}"); Near("swell height with no wind", calm.SignificantHeight, .6, .08, " m");
        a.SetWind(new float2(7, 0)); float off = a.SignificantHeight; a.SetWind(new float2(-7, 0)); Check("wind off the beach raises smaller waves than wind off the ocean", off < .8f * a.SignificantHeight, $"{off:0.00} and {a.SignificantHeight:0.00} m");
        a.SetWind(new float2(-20, 0)); Check("a gale makes waves of several metres", a.SignificantHeight > 2.5f && a.SignificantHeight < 7, $"{a.SignificantHeight:0.0} m"); float shore = 0; for (int i = 0; i < 400; i++) shore = Math.Max(shore, a.Sample(-5610 + i % 5, r.Range(2990, 3010), i).Height); float d = bed.DepthAt(-5608, 3000); Check("waves shrink where the beach is shallow", shore < .8f * d + .3f, $"crest {shore:0.0} m in {d:0.0} m of water");
        Check("long waves sway the bottom in a gale", a.Surge(deep) > .15f && a.Surge(deep) < a.Surge(5), $"{a.Surge(deep):0.00} m/s at the bottom, {a.Surge(5):0.00} at 5 m");
    }

    static void Light(World w, ReefWater sea)
    {
        w.ClockSeconds = 12 * 3600; Run(w, sea, 0, 2); var c = sea.Constants; float3 A = c.AbsorptionPerMetre, B = c.ScatteringPerMetre, kd = WaterFormulas.Kd(A, B);
        Console.WriteLine($"      clear day at noon: a {A.x:0.000} {A.y:0.000} {A.z:0.000}, b {B.x:0.00} {B.y:0.00} {B.z:0.00}, {c.TurbidityNtu:0.0} NTU, white disc to {WaterClarity.SecchiDepth(A, B):0.0} m, {c.SurfaceLux:0} lux under the surface, {c.SurfaceLux * WaterClarity.LuxShare.y * Math.Exp(-kd.y * sea.Depth):0} at the bottom, {sea.Depth:0.0} m down");
        var o = sea.Query(new float3(100, -10, 100), new float3(104, -10, 100)); Near("light left after 4 m, green", o.Transmittance.y, Math.Exp(-4 * (A.y + B.y)), 1e-4); Near("contrast left after 4 m", o.ContrastRatio, Math.Exp(-4 * (A.y + B.y)), 1e-3);
        var d1 = sea.Query(new float3(100, -5, 100), new float3(100, -6, 100)).DownwellingLux; var d2 = sea.Query(new float3(100, -11, 100), new float3(100, -12, 100)).DownwellingLux; Near("daylight fades by the same law, green", Math.Log(d1.y / d2.y) / 6, kd.y, 1e-3); Check("red goes first", d2.x / d1.x < d2.z / d1.z && d2.z / d1.z < d2.y / d1.y, $"{d2.x / d1.x:0.000} red, {d2.z / d1.z:0.000} blue, {d2.y / d1.y:0.000} green left over 6 m");
        // Through the surface. A man 2 m up and 5 m away from a fish 3 m down: the ray must obey Snell where it crosses.
        var up = sea.Query(new float3(5, 2, 0), new float3(0, -3, 0)); Check("a man on deck is inside the window seen from below", up.InsideSnellsWindow == 1 && up.Transmittance.y > 0, $"{up.Transmittance.y:0.000} of the light"); Check("a buoy at the horizon isn't", sea.Query(new float3(160, .5f, 0), new float3(0, -2, 0)).InsideSnellsWindow == 0, "light at a grazing angle is thrown back");
        double lo = 0, hi = 5; for (int i = 0; i < 60; i++) { double m = (lo + hi) / 2; if (m / Math.Sqrt(m * m + 4) < 1.333 * (5 - m) / Math.Sqrt((5 - m) * (5 - m) + 9)) lo = m; else hi = m; } double way = Math.Sqrt((5 - lo) * (5 - lo) + 9), cos = 2 / Math.Sqrt(lo * lo + 4); Near("and the bent path has the right length", up.Transmittance.y, Math.Exp(-way * (A.y + B.y)) * (1 - WaterClarity.Fresnel((float)cos)), 2e-3);
        float night = WaterClarity.SurfaceLux(-40, 0, 0, .5f, .5f), noon = WaterClarity.SurfaceLux(46, 0, 0, 0, .5f), grey = WaterClarity.SurfaceLux(46, 1, 0, 0, .5f); Check("noon, overcast and full moon", noon > 75000 && noon < 105000 && grey > .15f * noon && grey < .35f * noon && night > .1f && night < .3f, $"{noon:0}, {grey:0} and {night:0.00} lux");
        float Share(float height, float cloud) { WaterClarity.SurfaceLux(height, cloud, 0, 0, .5f, out float share); return share; }
        Near("straight sun's share of clear noon light", Share(46, 0), .84, .01); Near("and under a closed grey sky", Share(46, 1), .04, .01); Check("less of it when the sun is low, none after sunset or by moonlight", Share(10, 0) < Share(46, 0) && Share(10, 0) > 0 && Share(-1, 0) == 0 && Share(-40, 0) == 0, $"{Share(10, 0):0.00} at 10 degrees"); Near("and the graphics card is told the share of this moment", c.SunShare, Share(46, w.Weather.Cloud), .01);
        // Wrecks and bottom hide things; doorways don't.
        var car = sea.Wrecks.All[1]; float3 In(float x, float y, float z) { Vector3 p = car.Position + car.Rotation * new Vector3(x, y, z); return new float3(p.x, p.y, p.z); }
        var hid = sea.Query(In(-4, .5f, -2.8f), In(4, .5f, -2.8f)); Check("a car's side hides a bait", hid.Transmittance.x == 0 && hid.Transmittance.y == 0 && hid.Transmittance.z == 0 && hid.ContrastRatio == 0, $"{hid.Transmittance.y}"); Check("an open doorway doesn't", sea.Query(In(-4, 1, 0), In(4, 1, 0)).Transmittance.y > 0, "seen straight through the car"); Check("nor do the windows", sea.Query(In(-3, 1.4f, 1.345f), In(0, 1.4f, 1.345f)).Transmittance.y > 0, "seen from outside");
        Check("murk alone is never exactly zero", sea.Query(new float3(-300, -8, 0), new float3(300, -8, 0)).Transmittance.x > 0, "600 m apart"); var far = sea.Query(new float3(60, sea.Bed.HeightAt(60, 60) + .03f, 60), new float3(60.6f, sea.Bed.HeightAt(60.6f, 60) + .03f, 60)); Check("a flounder sees a bait on the sand next to it", far.Transmittance.y > 0, $"{far.Transmittance.y:0.00}");
        Check("the bottom hides things", sea.Query(new float3(60, sea.Bed.HeightAt(60, 60) + 1, 60), new float3(90, sea.Bed.HeightAt(90, 60) - .5f, 60)).Transmittance.y == 0, "a ray that ends under the sand");
    }

    static void Currents(World w, ReefWater sea, Bathymetry bed)
    {
        Near("map grid is the big depth map's size", sea.Constants.MapSize, bed.Coast.Size, .01); Near("and its texels fill it", MathF.Round(sea.Constants.MapSize / sea.Constants.MapTexel) * sea.Constants.MapTexel, sea.Constants.MapSize, .01); var f = sea.Currents; double worst = 0, size = 0; int n = 0; float top = -100; var middle = sea.Wrecks.All[..10]; foreach (var wreck in middle) top = Math.Max(top, wreck.Position.y + wreck.Height); float under = -sea.Depth - .5f;
        // Water can't pile up. Compare what flows into 6 m blocks of open water in the box with what flows out.
        for (float x = f.Origin.x + 12; x < f.Origin.x + f.Size.x - 18; x += 6) for (float z = f.Origin.z + 12; z < f.Origin.z + f.Size.z - 18; z += 6)
            {
                const float L = 6; float y0 = MathF.Round((top + 1.5f) * 2) / 2, y1 = y0 + 1.5f; double net = 0, all = 0; for (int i = 0; i < 6; i++) for (int j = 0; j < 3; j++) { float a = i + .5f, y = y0 + (j + .5f) * .5f; double e = f.At(new float3(x + L, y, z + a), under, true, out _).x, g = f.At(new float3(x, y, z + a), under, true, out _).x, h = f.At(new float3(x + a, y, z + L), under, true, out _).z, k = f.At(new float3(x + a, y, z), under, true, out _).z; net += (e - g + h - k) * .5; all += Math.Abs(h) * .5; }
                for (int i = 0; i < 6; i++) for (int k = 0; k < 6; k++) net += f.At(new float3(x + i + .5f, y1, z + k + .5f), under, true, out _).y - f.At(new float3(x + i + .5f, y0, z + k + .5f), under, true, out _).y; worst += Math.Abs(net); size += all; n++;
            }
        Check("as much water leaves a block as enters it", worst / size < .03, $"{100 * worst / size:0.0}% apart on average");
        double open = f.At(new float3(-50, top + 2, -40), bed.HeightAt(-50, -40), true, out _).z, behind = 0, turb = 0, still = 1; foreach (var wreck in middle) { var p = wreck.Position; float lee = p.z; while (sea.Wrecks.Covers(p.x, lee)) lee += .25f; lee += 1.5f; var v = f.At(new float3(p.x, p.y + 1.2f, lee), bed.HeightAt(p.x, lee), true, out float t); behind += v.z / 10; turb += t / 10; still = Math.Min(still, v.z); }
        double free = f.At(new float3(-50, bed.HeightAt(-50, -40) + 1.2f, -40), bed.HeightAt(-50, -40), true, out float quiet).z; Check("slack water behind the wrecks", behind < .6 * free, $"{100 * behind:0} cm/s on average, {100 * still:0} at the slackest, against {100 * free:0} in the open and {100 * open:0} higher up"); Check("and rougher water", turb > 1.3 * quiet, $"{100 * turb:0.0} against {100 * quiet:0.0} cm/s");
        double jump = 0; for (float z = -40; z < 70; z += 5) foreach (float e in new[] { f.Origin.x + .5f, f.Origin.x + f.Size.x - .5f }) { var i = f.At(new float3(e + .001f * Math.Sign(-e), top + 1, z), bed.HeightAt(e, z), true, out _); var o = f.At(new float3(e - .001f * Math.Sign(-e), top + 1, z), bed.HeightAt(e, z), true, out _); jump = Math.Max(jump, Math.Abs(i.z - o.z)); } Check("no seam at the edge of the box", jump < .01, $"{100 * jump:0.0} cm/s");
        // One formula: what the graphics card works out from the constants and the baked box is what everybody is told.
        w.ClockSeconds = 3.1 * 3600; Run(w, sea, 0, 1); var c = sea.Constants; double off = 0; var r = new Rng(2); for (int i = 0; i < 500; i++) { var p = new float3(r.Range(-55, 60), r.Range(-sea.Depth, -.5f), r.Range(-45, 70)); var s = sea.Sample(p).Flow; var q = WaterFormulas.Current(f.At(p, bed.HeightAt(p.x, p.z), c.FlowScale >= 0, out _), c.FlowScale, c.SurfaceDrift, c.SurfaceDriftDepth, p.y); off = Math.Max(off, Math.Abs(s.x - q.x) + Math.Abs(s.y - q.y) + Math.Abs(s.z - q.z)); } Check("everybody is told the shared formula's current", off < 1e-6, $"{off} m/s apart");
        // A mooring in 24 m of water off Tuckerton, July 2000: 15 cm/s on average, 44 at most.
        double sum = 0, peak = 0; int m = 0; var winds = new[] { WeatherPreset.ClearDay, WeatherPreset.GoldenDawn, WeatherPreset.Overcast, WeatherPreset.Rain }; for (int day = 0; day < 12; day++) { w.Weather = WeatherState.Of(winds[day % 4]); for (int h = 0; h < 96; h++) { w.ClockSeconds += 900; sea.Step(SimLoops.Macro, 0, 1); var v = sea.Sample(new float3(300, -5, 0)).Flow; double s = Math.Sqrt(v.x * v.x + v.z * v.z); sum += s; m++; peak = Math.Max(peak, s); } }
        Check("current 5 m down over 12 days against the measured 15 cm/s average and 44 top", sum / m > .08 && sum / m < .22 && peak < .5, $"{100 * sum / m:0} on average, {100 * peak:0} at most"); w.Weather = WeatherState.Of(WeatherPreset.ClearDay);
    }

    /// <summary>A moment close to the strongest ebb of the first spring tide, when the usual wind and the tide pull the same way.</summary>
    static double Strong() { double best = 0; for (double t = 0; t < 86400; t += 600) if (Tide.Phase(t) < Tide.Phase(best)) best = t; return best; }

    static void Smell(World w, ReefWater sea)
    {
        w.Number++; IOdorField nose = sea; var bait = new float3(48, sea.Bed.HeightAt(48, -30) + .3f, -30); void Emit(double t) { w.Mail.Post(new OdorPuffEmit { Time = t, Origin = bait, Concentration = 1, DecayRate = .002f, Compound = CompoundProfile.Squid }); }
        w.Weather = WeatherState.Of(WeatherPreset.ClearDay); w.ClockSeconds = Strong(); Run(w, sea, 1000, 240, Emit); var u = sea.Sample(bait).Flow; float s = Mathf.Sqrt(u.x * u.x + u.z * u.z), ax = u.x / s, az = u.z / s; Console.WriteLine($"      {sea.Scent.Count} puffs in {100 * s:0} cm/s near the bottom");
        // Along the plume: the strongest scent on any strand at that distance, averaged over seven minutes, because swirls let it go in bursts.
        float[] at = { -4, 2, 6, 14 }; var strong = new double[4]; double share = 0, hz = 0; const int looks = 60;
        for (int k = 0; k < looks; k++)
        {
            w.ClockSeconds = Strong(); Run(w, sea, 1240 + 7 * k, 7, Emit); // the world's clock runs 30 times as fast, so hold the tide still
            for (int d = 0; d < 4; d++) { float best = 0; foreach (var p in sea.Scent.Puffs) if (Math.Abs((p.At.x - bait.x) * ax + (p.At.z - bait.z) * az - at[d]) < .75f) { var o = nose.Sample(p.At); best = Math.Max(best, o.Concentration); if (d == 1) hz = Math.Max(hz, o.FilamentHz); } strong[d] += best / looks; }
            var there = new List<float>(); for (float a = -3; a <= 3; a += .3f) for (float y = .05f; y < 2; y += .3f) there.Add(nose.Sample(new float3(bait.x + ax * 6 - az * a, bait.y - .3f + y, bait.z + az * 6 + ax * a)).Concentration); there.Sort(); share += there.FindAll(c => c > .1f * there[^1]).Count / (double)there.Count / looks;
        }
        Check("scent thins out down the current", strong[1] > strong[2] && strong[2] > strong[3] && strong[3] > 0, $"{strong[1]:0.0000} at 2 m, {strong[2]:0.0000} at 6 m, {strong[3]:0.0000} at 14 m"); Check("nothing up the current", strong[0] < 1e-3 * strong[1], $"{strong[0]:0.0e0}"); Check("strands with clean water between", share > .02 && share < .6, $"{100 * share:0}% of the space at 6 m has a tenth of the strongest smell there"); Check("strands pass the nose", hz > .02f && hz < 10, $"{hz:0.00} a second at 2 m"); Check("and it smells of squid", nose.Sample(sea.Scent.Puffs[0].At).Compound == CompoundProfile.Squid, "strongest compound");
        int inside = 0; foreach (var p in sea.Scent.Puffs) if (p.At.y < sea.Bed.HeightAt(p.At.x, p.At.z) || p.At.y > 0) inside++; Check("no scent inside the sand or the air", inside == 0, $"{inside} puffs");
        // The mean of many puffs keeps pace with the water.
        w.Number++; w.ClockSeconds = Strong(); Run(w, sea, 5000, 40, t => { if (t < 5001) Emit(t); }); double run = 0; foreach (var p in sea.Scent.Puffs) run += ((p.At.x - bait.x) * ax + (p.At.z - bait.z) * az) / sea.Scent.Count; double went = 0; var q = bait; for (int i = 0; i < 390; i++) { var v = sea.Sample(q).Flow; q = new float3(q.x + v.x * .1f, q.y, q.z + v.z * .1f); went += (v.x * ax + v.z * az) * .1; } Check("a cloud of scent drifts as far as the water does", Math.Abs(run - went) < .45 * went, $"{run:0.0} m against {went:0.0}");
        for (int i = 0; i < 4; i++) { bait = new float3(-13, sea.Bed.HeightAt(-13, 6) + 1, 2); Run(w, sea, 6000 + 20 * i, 20, t => { for (int k = 0; k < 4; k++) Emit(t); }); } int steel = 0; foreach (var p in sea.Scent.Puffs) if (sea.Wrecks.Distance(new Vector3(p.At.x, p.At.y, p.At.z), 1) < 0) steel++; Check("no scent inside steel, and never more puffs than planned", steel == 0 && sea.Scent.Count <= ScentPlume.Capacity, $"{steel} in steel, {sea.Scent.Count} puffs");
    }

    static void Shapes(ReefWater sea)
    {
        var p = new AcousticSceneProxy[1024]; int n = sea.WriteProxies(p); Check("everything sunk is there for the sonar", n == Sunken.All.Length && n > 600 && p[0].MeshId == ProxyShape.Locomotive && p[0].ImpedanceMRayl == 46 && p[0].SwimBladderRadius == 0, $"{n}, the first is mesh {p[0].MeshId}");
        ISolidField solid = sea; var r = new Rng(6); double worst = 0, over = 0; for (int i = 0; i < 4000; i++) { var c = sea.Wrecks.All[i % 3 == 0 ? (int)r.Range(10, sea.Wrecks.All.Length - .01f) : i % 10]; Vector3 q = c.Position + c.Rotation * new Vector3(r.Range(-3, 3), r.Range(0, 4), r.Range(-9, 9)); var s = solid.Sample(new float3(q.x, q.y, q.z)); if (s.Distance < .01f || s.Distance > 5) continue; Vector3 e = q - new Vector3(s.Normal.x, s.Normal.y, s.Normal.z) * s.Distance; float at = solid.Sample(new float3(e.x, e.y, e.z)).Distance; worst = Math.Max(worst, Math.Abs(at)); Vector3 step = new Vector3(r.Gaussian(), r.Gaussian(), r.Gaussian()).normalized * .2f; float other = solid.Sample(new float3(q.x + step.x, q.y + step.y, q.z + step.z)).Distance; over = Math.Max(over, Math.Abs(other - s.Distance) - .2); }
        Check("following the normal by the distance ends on the steel", worst < .05, $"{100 * worst:0.0} cm off at worst"); Check("distance is never more than the true one", over < 1e-3, $"{over:0.0e0} m over");
        int wrong = 0; for (int i = 0; i < 3000; i++) { var c = sea.Wrecks.All[i % 3 == 0 ? (int)r.Range(10, sea.Wrecks.All.Length - .01f) : i % 10]; Vector3 a = c.Position + new Vector3(r.Range(-9, 9), r.Range(.5f, 5), r.Range(-9, 9)), b = a + new Vector3(r.Gaussian(), r.Gaussian() * .4f, r.Gaussian()) * 3; bool hit = sea.Wrecks.Blocks(a, b, 0), found = false; for (int k = 0; k <= 600 && !found; k++) found = sea.Wrecks.Distance(Vector3.Lerp(a, b, k / 600f), 1) < 0; if (found && !hit) wrong++; if (hit && !found) { bool close = false; for (int k = 0; k <= 600 && !close; k++) close = sea.Wrecks.Distance(Vector3.Lerp(a, b, k / 600f), 1) < .02f; if (!close) wrong++; } } Check("sight and touch agree on what is steel", wrong == 0, $"{wrong} of 3000 lines differ");
        var car = sea.Wrecks.All[1].Position; Check("the map says wreck where a wreck lies", sea.Sample(new float3(car.x, car.y, car.z)).Substrate == SubstrateId.ArtificialReef && sea.Sample(new float3(car.x, car.y, car.z - 12)).Substrate != SubstrateId.ArtificialReef, "and sand or gravel beside it");
    }

    /// <summary>The real place: reef, open water, inlet and beach, and the way between them.</summary>
    static void Place(World w, ReefWater sea, Bathymetry bed)
    {
        // From the reef past the ends of the jetties and through the inlet into the bay, in a boat that keeps to the deepest water within 60 m of the straight line.
        var way = new[] { new Vector2(0, 0), new Vector2(-5300, 0), new Vector2(-5700, 250), new Vector2(-6300, 750) }; float shallow = 99, where = 0; for (int leg = 1; leg < way.Length; leg++) { Vector2 a = way[leg - 1], b = way[leg], side = new Vector2(a.y - b.y, b.x - a.x).normalized; int n = (int)((b - a).magnitude / 20); for (int i = 0; i <= n; i++) { Vector2 p = a + (b - a) * ((float)i / n); float d = 0; for (int k = -15; k <= 15; k++) { Vector2 q = p + side * (4 * k); d = Math.Max(d, bed.DepthAt(q.x, q.y)); } if (d < shallow) { shallow = d; where = p.x; } } }
        Check("a boat has 10 ft of water from the reef into the inlet", shallow > 2.9f, $"{3.28084f * shallow:0.0} ft at the shallowest, {-where / 1852:0.0} nautical miles west of the reef");
        double seam = 0, sand = 0; for (int i = -1195; i <= 1195; i += 5) foreach (var (x, z, ox, oz) in new (float, float, float, float)[] { (i, 1199.9f, 0f, .2f), (i, -1199.9f, 0f, -.2f), (1199.9f, i, .2f, 0f), (-1199.9f, i, -.2f, 0f) }) seam = Math.Max(seam, Math.Abs(bed.HeightAt(x, z) - bed.HeightAt(x + ox, z + oz))); Check("no step in the bottom where the fine map ends", seam < .25, $"{100 * seam:0} cm at worst");
        w.ClockSeconds = 0; float most = 0, reef = 0; for (int t = 0; t < 60; t++) { w.ClockSeconds = t * 1500; sea.Step(SimLoops.Macro, 0, 1); var v = sea.Sample(new float3(-6250, -2, 700)).Flow; most = Math.Max(most, MathF.Sqrt(v.x * v.x + v.z * v.z)); v = sea.Sample(new float3(200, -5, 200)).Flow; reef = Math.Max(reef, MathF.Sqrt(v.x * v.x + v.z * v.z)); } Check("the inlet runs hard and the reef doesn't", most > .9f && most < 2.4f && reef < .5f, $"{1.94384f * most:0.0} knots in the inlet, {1.94384f * reef:0.0} on the reef");
        // The list by place has to find what a look at everything finds, and nothing may hang in the water or lie buried.
        var r = new Rng(12); int missed = 0, odd = 0; for (int i = 0; i < 4000; i++) { var c = Sunken.All[(int)r.Range(0, Sunken.All.Length - .01f)]; float x = c.X + r.Range(-9, 9), z = c.Z + r.Range(-9, 9); var p = new Vector3(x, bed.HeightAt(x, z) + r.Range(0, 3), z); float near = sea.Wrecks.Distance(p, 5), all = sea.Wrecks.Distance(p, 40); if (all < 4.9f && Math.Abs(near - all) > 1e-3f) missed++; }
        foreach (var c in Sunken.All) { Sunken.Rest(c, bed.HeightAt, out var at, out _); float g = bed.HeightAt(c.X, c.Z); if (g > -9 || at.y > g + .05f || at.y < g - 1.5f) odd++; }
        Check("looking near a wreck finds the same as looking at them all", missed == 0, $"{missed} of 4000 differ"); Check("everything sunk rests on the bottom", odd == 0, $"{odd} of {Sunken.All.Length} don't");
    }

    static void Swap(World w, ReefWater sea)
    {
        w.Mail.Post(new OdorPuffEmit { Time = 99999, Concentration = 1, Origin = new float3(0, -20, 0) }); w.Number++; w.ClockSeconds = 40 * 86400; sea.Step(SimLoops.Odor, 12, .1f); int old = sea.Scent.Count;
        w.Mail.Post(new OdorPuffEmit { Time = 12.1, Concentration = 1, Origin = new float3(0, -20, 0) }); w.Number++; sea.Step(SimLoops.Odor, 12.2, .1f); int near = sea.Scent.Count; w.Mail.Post(new OdorPuffEmit { Time = 12.3, Concentration = 1, Origin = new float3(0, -20, 0) }); sea.Step(SimLoops.Odor, 12.3, .1f);
        Check("a new world starts without the old one's scent, even with nearly the same clock, and smells its own", old == 0 && near == 0 && sea.Scent.Count == 1, $"{old}, {near} and {sea.Scent.Count} puffs");
        var host = new World { Weather = WeatherState.Of(WeatherPreset.Rain), ClockSeconds = 5e5 }; var a = new ReefWater(host, host, sea.Bed, sea.Currents, sea.Bottom, 7); Run(host, a, 0, 60); var guest = new World { Weather = host.Weather, ClockSeconds = host.ClockSeconds, Number = 9 }; var b = new ReefWater(guest, guest, sea.Bed, sea.Currents, sea.Bottom, 7); b.Restore(a.State); a.Step(SimLoops.Meso, 60, .016f); b.Step(SimLoops.Meso, 60, .016f);
        var p = new float3(5, 4 - sea.Depth, 9); var s = a.Sample(p); var t = b.Sample(p); Check("a guest who gets the host's state has the host's water", s.Flow.z == t.Flow.z && s.TempC == t.TempC && a.Constants.ScatteringPerMetre.y == b.Constants.ScatteringPerMetre.y && a.Sample(3, 4, 77.7).Height == b.Sample(3, 4, 77.7).Height, "current, warmth, clarity and waves are identical");
    }

    static void Weathers(World w, ReefWater sea)
    {
        foreach (var p in new[] { WeatherPreset.ClearDay, WeatherPreset.Rain, WeatherPreset.Cat4Storm })
        {
            w.Weather = WeatherState.Of(p); w.Number++; for (int i = 0; i < 96; i++) { w.ClockSeconds += 900; sea.Step(SimLoops.Macro, 0, 1); } var c = sea.Constants; var top = sea.Sample(new float3(200, -1, 0)); var low = sea.Sample(new float3(200, .5f - sea.Bed.DepthAt(200, 0), 0));
            Console.WriteLine($"      {p}, after a day: {sea.Waves.SignificantHeight:0.0} m waves, {c.TurbidityNtu:0.0} NTU, white disc to {WaterClarity.SecchiDepth(c.AbsorptionPerMetre, c.ScatteringPerMetre):0.0} m, {top.TempC:0.0} over {low.TempC:0.0} degrees, change at {c.ThermoclineDepth:0.0} m, oxygen {top.DissolvedOxygenMgL:0.0} over {low.DissolvedOxygenMgL:0.0} mg/l, wind current {100 * sea.State.WindCurrent:0} cm/s, a {c.AbsorptionPerMetre.x:0.000} {c.AbsorptionPerMetre.y:0.000} {c.AbsorptionPerMetre.z:0.000}, b {c.ScatteringPerMetre.x:0.00} {c.ScatteringPerMetre.y:0.00} {c.ScatteringPerMetre.z:0.00}");
            float sight = 4.8f / (.40f * (c.AbsorptionPerMetre.x + c.ScatteringPerMetre.x) + .56f * (c.AbsorptionPerMetre.y + c.ScatteringPerMetre.y) + .04f * (c.AbsorptionPerMetre.z + c.ScatteringPerMetre.z)) * 3.2808f; // Davies-Colley 1988, as in Zaneveld and Pegau 2003
            var (least, most) = p == WeatherPreset.ClearDay ? (24, 27) : p == WeatherPreset.Rain ? (8, 11) : (3, 6); Check("a diver sees a wreck from as far as asked for", sight > least && sight < most, $"{sight:0.0} ft at {c.TurbidityNtu:0.0} NTU, asked for {least} to {most}");
            Check("warmth, layers and oxygen stay in the measured range", top.TempC < 26 && low.TempC > 11.9f && low.TempC <= top.TempC && c.ThermoclineDepth > 4 && c.ThermoclineDepth < 22 && low.DissolvedOxygenMgL > 4 && top.DissolvedOxygenMgL < 9, "12 to 26 degrees, change between 4 and 22 m");
        }
        // The same breeze for two days, up the coast and down the coast.
        float Bottom(float toward, out float change) { var v = WeatherState.Of(WeatherPreset.ClearDay); v.WindSpeed = 5; v.WindDirection = toward; w.Weather = v; w.Number++; for (int i = 0; i < 192; i++) { w.ClockSeconds += 900; sea.Step(SimLoops.Macro, 0, 1); } change = sea.State.ThermoclineDepth; return sea.Sample(new float3(4, .5f - sea.Bed.DepthAt(4, 14), 14)).TempC; }
        float a = 0, b = 180; { var v = w.Weather; v.WindDirection = a; if (v.WindVector.z < 0) (a, b) = (b, a); } float up = Bottom(a, out float shallow), down = Bottom(b, out float deep);
        Check("wind up the coast brings cold water in, wind down the coast keeps it out", up <= down && shallow > 4.5f && deep < 14.5f && deep - shallow > 3, $"{up:0.0} and {down:0.0} degrees on the reef's bottom, change at {shallow:0.0} and {deep:0.0} m");
    }

    static void Speed(World w, ReefWater sea)
    {
        var car = sea.Wrecks.All[1].Position;         w.Number++; w.Weather = WeatherState.Of(WeatherPreset.ClearDay); var r = new Rng(8); var at = new float3[2300]; for (int i = 0; i < at.Length; i++) at[i] = new float3(r.Range(-100, 100), r.Range(-sea.Depth, 0), r.Range(-100, 100)); var got = new WaterColumnSample[at.Length]; var from = 100.0;
        void Load(double t) { for (int k = 0; k < 2; k++) w.Mail.Post(new OdorPuffEmit { Time = t, Origin = new float3(-6 + 9 * k, sea.Bed.HeightAt(-6 + 9 * k, 0) + .2f, 0), Concentration = 1, Compound = CompoundProfile.Squid }); } Run(w, sea, from, 60, Load);
        var clock = Stopwatch.StartNew(); Run(w, sea, from + 60, 10, Load); double own = clock.Elapsed.TotalMilliseconds / 600; clock.Restart(); for (int k = 0; k < 60; k++) sea.Sample(at, got); double all = clock.Elapsed.TotalMilliseconds / 60; clock.Restart(); double t0 = 500; for (int k = 0; k < 120; k++) for (int i = 0; i < 112; i++) sea.Sample(i % 12, i / 12, t0 + k / 60.0); double waves = clock.Elapsed.TotalMilliseconds / 120; clock.Restart(); for (int k = 0; k < 3000; k++) sea.Query(at[k % 2300], at[(k * 7 + 1) % 2300]); double see = clock.Elapsed.TotalMilliseconds; clock.Restart(); ISolidField solid = sea; for (int k = 0; k < 20; k++) for (int i = 0; i < 150; i++) solid.Sample(new float3(-13 + i % 12, car.y + 1, 6 + i / 12)); double touch = clock.Elapsed.TotalMilliseconds / 20;
        double Cost(Func<int, float3> where) { const int n = 60000; var p = new float3[256]; for (int i = 0; i < 256; i++) p[i] = where(i); var c = Stopwatch.StartNew(); for (int i = 0; i < n; i++) solid.Sample(p[i & 255]); return c.Elapsed.TotalMilliseconds * 1000 / n; }
        for (int i = 0; i < 3; i++) Cost(_ => new float3(car.x, car.y, car.z)); Console.WriteLine($"      one touch question: {Cost(_ => new float3(car.x + r.Range(-2f, 2), car.y + r.Range(0f, 3), car.z + r.Range(-2f, 2))):0.00} us inside a car, {Cost(_ => new float3(r.Range(-20f, 30), r.Range(-sea.Depth, 5 - sea.Depth), r.Range(-15f, 40))):0.00} us anywhere among the wrecks, {Cost(_ => new float3(200 + r.Range(0f, 50), -20, 0)):0.00} us far away");
        Console.WriteLine($"      per 60 Hz tick on this machine: own work {own:0.00} ms with {sea.Scent.Count} puffs, 2,300 fish asking for water {all:0.00} ms, 112 hull points on the waves {waves:0.00} ms, 100 sight lines {see / 30:0.00} ms, 150 touch points at a wreck {touch:0.00} ms");
        Check("own work stays inside its 0.5 ms", own < .5, $"{own:0.00} ms");
    }
}
