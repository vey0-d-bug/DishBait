using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Water;
using Unity.Mathematics;

/// <summary>Tests of Big Falls against known answers, and of the file the game reads, always through the same questions the line, the fish and the picture ask.</summary>
public static class RiverChecks
{
    static int failed; static void Check(string what, bool ok, string found) { Console.WriteLine($"{(ok ? "pass" : "FAIL")}  {what}: {found}"); if (!ok) failed++; }
    static void Near(string what, double got, double want, double off, string unit = "") => Check(what, Math.Abs(got - want) <= off, $"{got:0.####}{unit}, expected {want:0.####} within {off:0.####}");
    static int End() { Console.WriteLine(failed == 0 ? "all passed" : $"{failed} FAILED"); return failed == 0 ? 0 : 1; }

    /// <summary>The method against formulas and measurements.</summary>
    public static int Method()
    {
        // A dam that vanishes, dry ground below it: Ritter 1892. At the dam the depth stays 4/9 and the flow 8/27 sqrt(g) h^1.5.
        { const int n = 800; var r = new Rapids(3, n, .5f, new float[3 * n]) { Roughness = 1e-12f }; for (int c = 3 * n / 2; c < 3 * n; c++) r.H[c] = 2; double t = 0; while (t < 15) t += r.Step(false); int d = (n / 2) * 3 + 1; Near("dam break, depth at the dam", .5 * (r.H[d] + r.H[d - 3]), 2 * 4 / 9.0, .02, " m"); Near("dam break, flow at the dam", -.5 * (r.Qz[d] + r.Qz[d - 3]), 8 / 27.0 * Math.Sqrt(9.81) * Math.Pow(2, 1.5), .06, " m2/s"); }
        // Still water over a rough bed with an island stays still.
        { var bed = new float[60 * 60]; var rng = new Random(1); for (int c = 0; c < bed.Length; c++) bed[c] = -2 + 1.5f * (float)rng.NextDouble(); for (int k = 25; k < 32; k++) for (int i = 25; i < 32; i++) bed[k * 60 + i] = 1; for (int i = 0; i < 60; i++) bed[i] = bed[60 + i] = 3; var r = new Rapids(60, 60, .5f, bed); for (int c = 0; c < bed.Length; c++) r.H[c] = Math.Max(0, -bed[c]); for (int n = 0; n < 2000; n++) r.Step(false); float fast = 0; for (int c = 0; c < bed.Length; c++) if (r.H[c] > .01f) fast = Math.Max(fast, Math.Abs(r.Qx[c]) + Math.Abs(r.Qz[c])); Check("still water stays still", fast < 1e-3f, $"at most {fast:0.0e0} m2/s"); }
        // A long even slope: weight of the water against the pull of the bed.
        { const int nx = 5, n = 600; var bed = new float[nx * n]; for (int k = 0; k < n; k++) for (int i = 0; i < nx; i++) bed[k * nx + i] = .01f * .5f * k; var r = new Rapids(nx, n, .5f, bed) { Inflow = 1.5f * nx * .5f, Share = new float[nx] }; Array.Fill(r.Share, 1 / (nx * .5f)); Array.Fill(r.H, .6f); double t = 0; while (t < 600) t += r.Step(false); double h = .6; for (int j = 0; j < 100; j++) h = Math.Pow(1.5 * 1.5 * Rapids.Drag((float)h, .008f) / (9.81 * .01), 1 / 3.0); Near("depth on an even 1% slope at 1.5 m2/s", r.H[300 * nx + 2], h, .01 * h, " m"); }
        // Over a lip water leaves at the critical flow for its energy: q = (2/3 E)^1.5 sqrt(g).
        { const int nx = 5, n = 200; var bed = new float[nx * n]; for (int k = 0; k < n; k++) for (int i = 0; i < nx; i++) bed[k * nx + i] = k < 60 ? 0 : 3; var r = new Rapids(nx, n, .5f, bed) { Inflow = .8f * nx * .5f, Share = new float[nx], Roughness = 1e-9f }; Array.Fill(r.Share, 1 / (nx * .5f)); for (int c = 0; c < bed.Length; c++) r.H[c] = bed[c] > 1 ? .7f : .3f; double t = 0; while (t < 600) t += r.Step(false); int up = 160 * nx + 2; double e = r.H[up] + Math.Pow(r.Qz[up] / r.H[up], 2) / (2 * 9.81); Near("energy of 0.8 m2/s on its way over a lip", e, 1.5 * Math.Pow(.8 * .8 / 9.81, 1 / 3.0), .02, " m"); }
        // A straight river in 3D: the log law.
        { const int nx = 12, nz = 160, ny = 12; var bed = new float[nx * nz]; var top = new float[nx * nz]; Array.Fill(top, 2.5f); for (int c = 0; c < bed.Length; c++) bed[c] = 0; var p = new Pool(nx, ny, nz, .5f, .25f, 0, bed, top); for (int i = 1; i <= nx; i++) for (int j = 1; j <= 10; j++) { p.Fix('w', p.At(i, j, nz + 1), -1, 1); p.Fix('w', p.At(i, j, 1), -1, 1); } p.Ready(); for (int c = 0; c < p.Count; c++) if (p.Wet[c]) p.W[c] = -1; while (p.Time < 250) p.Step(p.Time > 200); p.Average(); double worst = 0; string s = ""; int k = 60; for (int j = 2; j <= 9; j++) { double y = (j - .5) * .25, want = Math.Log(y / .008) / (Math.Log(2.5 / .008) - 1), got = -.5 * (p.W[p.At(6, j, k)] + p.W[p.At(7, j, k)]) ; double sum = 0; for (int q = 1; q <= 10; q++) sum -= .05 * (p.W[p.At(6, q, k)] + p.W[p.At(7, q, k)]); got /= sum; worst = Math.Max(worst, Math.Abs(got - want)); s += $" {got:0.00}/{want:0.00}"; } Check("speed from bed to surface in a straight river (found/log law)", worst < .06, s); }
        return End();
    }

    /// <summary>A cube on the floor of a channel twice its height, as for the reef's tool: behind it water turns round for 1.61 heights (Martinuzzi and Tropea 1993).</summary>
    public static int Cube(int h, float longest = .09f)
    {
        var clock = Stopwatch.StartNew(); int nx = 7 * h, nz = 10 * h, ny = 2 * h + 1; float d = 1f / h; var bed = new float[nx * nz]; var top = new float[nx * nz]; Array.Fill(top, 2f); int x0 = 3 * h, back = 6 * h; bool Block(int i, int j, int k) => i > x0 && i <= x0 + h && j <= h && k > back && k <= back + h; // water runs towards lower k
        var p = new Pool(nx, ny, nz, d, d, 0, bed, top, Block) { Roughness = 1e-4f, Longest = longest }; for (int i = 1; i <= nx; i++) for (int j = 1; j <= 2 * h; j++) { float a = Math.Min(j - .5f, 2 * h + .5f - j) / h, u = 1.14f * MathF.Pow(a, 1 / 7f); p.Fix('w', p.At(i, j, nz + 1), -u, 1); p.Fix('w', p.At(i, j, 1), -u, 1); } p.Ready(); for (int c = 0; c < p.Count; c++) if (p.Wet[c]) p.W[c] = -1; while (p.Time < 60) p.Step(p.Time > 25, .7f, .2f); p.Average();
        double At(int k) { double s = 0; for (int i = x0 + h / 2; i <= x0 + h / 2 + 1; i++) s += p.W[p.At(i, 1, k)]; return s; } double end = double.NaN; for (int k = back - 6 * h; k < back; k++) if (k > 1 && At(k) < 0 && At(k + 1) >= 0) { double a = At(k), b = At(k + 1); end = (back - (k - 1 + a / (a - b))) / h; }
        Console.WriteLine($"cube {h} cells high, mixing at most {longest} of the depth: water turns round for {end:0.00} heights behind it (measured 1.61), {clock.Elapsed.TotalSeconds:0} s"); return 0;
    }

    /// <summary>Water crossing a line from bank to bank, m3/s, counted by asking the river as the game does.</summary>
    public static double Crossing(RiverField f, Bathymetry bed, float z, float flow)
    {
        const float dx = .1f; const int n = 40; var part = new double[1200]; Parallel.For(0, part.Length, i => { float x = -60 + (i + .5f) * dx, g = bed.HeightAt(x, z); if (!f.Level(x, z, g, flow, out float top)) return; float deep = top - g; double s = 0; for (int j = 0; j < n; j++) s -= f.At(new float3(x, g + (j + .5f) / n * deep, z), g, flow, out _, out _).z; part[i] = s * deep / n * dx; }); double q = 0; foreach (double x in part) q += x; return q;
    }

    sealed class Quiet<T> : IEventStream<T> where T : unmanaged { public void Post(in T e) { } public int Read(ref long cursor, Span<T> into, out int missed) { missed = 0; return 0; } }
    sealed class World : IWaterContext, ISkySource { public IEventStream<OdorPuffEmit> Odors { get; } = new Quiet<OdorPuffEmit>(); public IEventSink<AcousticImpulseEvent> Sounds { get; } = new Quiet<AcousticImpulseEvent>(); public int CopyBoats(Span<BoatState> into) => 0; public WorldSession Session => new WorldSession { WorldNumber = 1 }; public double ClockSeconds { get; set; } = 9 * 3600; public WeatherState Weather { get; set; } = WeatherState.Of(WeatherPreset.ClearDay); }

    /// <summary>The finished file.</summary>
    public static int File(string heights, string resources)
    {
        var bed = Bathymetry.Load(heights); var f = RiverField.Load(System.IO.File.ReadAllBytes(Path.Combine(resources, "bigfalls_river.bytes"))); var bottom = BottomMap.Load(System.IO.File.ReadAllBytes(Path.Combine(resources, "bigfalls_bottom.bytes")));
        foreach (float flow in new[] { 40f, 70f, 100f, 50f, 85f }) { double worst = 0; string s = ""; foreach (float z in new[] { 85f, 65f, 52f, 40f, 30f, 15f, 0f, -20f, -40f, -58f, -66f, -80f, -95f }) { double q = Crossing(f, bed, z, flow); if (Math.Abs(q / flow - 1) > Math.Abs(worst)) worst = q / flow - 1; s += $" {q:0.0}"; } Check($"{flow} m3/s crosses every line from above the falls to the riffle, within 1%", Math.Abs(worst) <= .01, $"worst {worst * 100:+0.00;-0.00}%;{s}"); }
        foreach (float flow in new[] { 40f, 70f, 100f }) { double q = 0; for (int i = 0; i < f.Nx; i++) q += f.FallAt(i, flow).Flow; Console.WriteLine($"      {flow} m3/s: {q:0.0} over the falls, {flow - q:0.0} down the ladder"); }
        var w = new World(); var river = new RiverWater(w, w, bed, f, bottom, 7); river.SetFlow(70);
        // One water for everybody.
        {
            var box = new float4[RiverWater.BoxX * RiverWater.BoxY * RiverWater.BoxZ]; var t = Stopwatch.StartNew(); river.FillBox(70, box, 0, RiverWater.BoxZ); double ms = t.Elapsed.TotalMilliseconds; float off = 0; var rng = new Random(5); for (int n = 0; n < 20000; n++) { int i = rng.Next(RiverWater.BoxX), j = rng.Next(RiverWater.BoxY), k = rng.Next(RiverWater.BoxZ); var p = new float3(RiverWater.BoxOrigin.x + (i + .5f) * RiverWater.BoxSize.x / RiverWater.BoxX, RiverWater.BoxOrigin.y + (j + .5f) * RiverWater.BoxSize.y / RiverWater.BoxY, RiverWater.BoxOrigin.z + (k + .5f) * RiverWater.BoxSize.z / RiverWater.BoxZ); var a = ((IWaterField)river).Sample(p).Flow; var b = box[(k * RiverWater.BoxY + j) * RiverWater.BoxX + i]; off = Math.Max(off, Math.Abs(a.x - b.x) + Math.Abs(a.y - b.y) + Math.Abs(a.z - b.z)); } Check("the picture's current is the line's and the fish's current", off == 0, $"largest difference {off} m/s; filling the box takes {ms:0} ms on one thread");
            var one = river.Sample(new float3(5, -.5f, 0)); float ground = bed.HeightAt(5, 0); Near("depth gives the height of the bed", -one.Depth, ground, 1e-5);
            float bar = bed.HeightAt(-32, 0); var dry = river.Sample(new float3(-32, bar, 0)); Near("and on the dry gravel bar too, with the surface 0.1 m under the stones", -dry.Depth, bar, 1e-5); Near("SurfaceY there is the ground", dry.SurfaceY, bar, 1e-5); Near("the surface for floating things there", river.Sample(-32, 0, 0).Height, bar - .1f, 1e-5); if (bar <= 0) throw new Exception("the bar should stand above the pool");
            foreach (float q in new[] { 40f, 70f, 100f }) { river.SetFlow(q); int wetAt = 0, dryAt = 0, bad = 0; for (int n = 0; n < 60000; n++) { float x = (float)rng.NextDouble() * 119 - 59.5f, z = (float)rng.NextDouble() * 190 - 99, g = bed.HeightAt(x, z); var c = river.Sample(new float3(x, g + .1f, z)); if (c.Depth != -g) bad++; if (f.Level(x, z, g, q, out float top)) { wetAt++; if (c.SurfaceY != top || c.SurfaceY != river.Sample(x, z, 0).Height) bad++; } else { dryAt++; if (c.SurfaceY + c.Depth != 0 || c.Flow.z != 0) bad++; } } Check($"SurfaceY + Depth is the water's depth everywhere at {q} m3/s, and 0 on land", bad == 0 && wetAt > 9000 && dryAt > 9000, $"{wetAt} wet and {dryAt} dry points, {bad} wrong"); } river.SetFlow(70);
        }
        Check("the pool stands at 0 at normal water", Math.Abs(river.Sample(0, 0, 0).Height) < .03, $"{river.Sample(0, 0, 0).Height:0.000} m"); float fall = river.Sample(0, 52, 0).Height - river.Sample(0, 30, 0).Height; Check("the falls are about 3 m high", fall > 2.7f && fall < 3.5f, $"{fall:0.00} m from surface to surface");
        float[] levels = new float[3]; for (int l = 0; l < 3; l++) { river.SetFlow(f.Flows[l]); levels[l] = river.Sample(0, 0, 0).Height; } Check("the pool rises with the river", levels[0] < levels[1] && levels[1] < levels[2], $"{levels[0]:0.00}, {levels[1]:0.00}, {levels[2]:0.00} m"); river.SetFlow(70);
        { // The falls, only through what the others get: the strips and the question.
            IFallingWater falls = river; var strips = new FallStrip[f.Nx]; int count = river.CopyStrips(strips), inside = 0, wet = 0, stray = 0; float worst = 0, off = 0; double carried = 0;
            foreach (var s in strips) { carried += s.Flow; if (s.Flow <= 0) continue; wet++; float fallen = MathF.Sqrt(2 * Math.Max(0, s.Lip.y + s.Depth / 2 - s.Landing.y) / 9.81f); off = Math.Max(off, Math.Abs(s.Lip.z + s.LipSpeed.y * fallen - s.Landing.z)); if (s.Flow < .1f) continue; const float t = .3f; var p = new float3(s.Lip.x + s.LipSpeed.x * t, s.Lip.y + s.Depth / 2 - 4.905f * t * t, s.Lip.z + s.LipSpeed.y * t); if (p.y < s.Landing.y) continue; var a = falls.Sample(p); if (a.Share > 0) { inside++; worst = Math.Max(worst, Math.Abs(a.Velocity.y + 9.81f * t) + Math.Abs(a.Velocity.z - s.LipSpeed.y)); } else worst = 9; }
            Check("the strips and the question give the same curtain, falling as a stone does", count == f.Nx && inside > 150 && worst < .02f, $"{inside} strips, worst {worst:0.000} m/s"); Check("the strips carry what goes over the falls", Math.Abs(carried - 69.1) < .7, $"{carried:0.0} m3/s in {wet} strips, landing at most {off:0.00} m from the free fall");
            for (int n = 0; n < 40000; n++) { var a = falls.Sample(new float3(-55 + n % 200 * .55f, -1 + n / 200 % 10 * .5f, -80 + n / 2000 * 6f)); if (a.Share != 0 || a.Velocity.y != 0) stray++; } Check("and falls nowhere else", stray == 0, $"{stray} points down the pool");
            var some = new float3[] { new float3(0, 1, 45), new float3(5, 1.5f, 44.8f), new float3(0, 5, 0) }; var many = new FallingWaterSample[3]; falls.Sample(some, many); bool same = true; for (int n = 0; n < 3; n++) same &= many[n].Share == falls.Sample(some[n]).Share; Check("asking for many points gives the same", same, "3 points");
        }
        // Places on the plan. Depth at the stands, and somewhere to rest for the salmon.
        foreach (var (name, x, z) in new[] { ("stand 1, gravel bar", -26f, 2.7f), ("stand 2, ledge", 39.3f, 22.7f), ("stand 3, tail", -14.8f, -35.5f), ("edge of the foam", -11.3f, 23.1f), ("behind the boulder", -4.9f, -3f), ("ladder mouth", 32.9f, 39.4f), ("tail of the pool", 10.2f, -26f), ("middle of the pool", 8f, 5f) })
        { string s = $"      {name,-20}"; foreach (float q in new[] { 40f, 70f, 100f }) { float g = bed.HeightAt(x, z); if (!f.Level(x, z, g, q, out float top)) { s += $" | {q}: dry"; continue; } var low = f.At(new float3(x, g + .3f, z), g, q, out float c, out _); var hi = f.At(new float3(x, top - .05f, z), g, q, out _, out _); s += $" | {q}: {top - g:0.00} m deep, {Length(low):0.00} m/s near the bed, {Length(hi):0.00} on top, swirl {c:0.00}"; } Console.WriteLine(s); }
        { var sight = river.Query(new float3(5, -1, 14), new float3(8, -1, 14)); var wall = river.Query(new float3(-5.7f, -1.2f, 8), new float3(-5.7f, -1.2f, 0)); Check("a fish sees three metres through the pool, and not through the boulder", sight.ContrastRatio > .1f && wall.ContrastRatio == 0, $"{sight.ContrastRatio:0.00} and {wall.ContrastRatio:0.00}"); }
        { // Rain brings it up.
            w.Weather = WeatherState.Of(WeatherPreset.Rain); river.Step(SimLoops.Macro, 0, 1); w.ClockSeconds += 3600; float before = river.State.Flow; river.Step(SimLoops.Macro, 1, 1); float hour = river.State.Flow; for (int h = 0; h < 6; h++) { w.ClockSeconds += 3600; river.Step(SimLoops.Macro, 2 + h, 1); } Check("rain raises the river over an hour or so", hour > before + 5 && river.State.Flow > hour, $"{before:0} m3/s, {hour:0} after an hour, {river.State.Flow:0} after seven"); river.SetFlow(70); }
        { var p = new float3[4096]; var o = new WaterColumnSample[4096]; var rng = new Random(2); for (int i = 0; i < p.Length; i++) p[i] = new float3(-30 + 60 * (float)rng.NextDouble(), -1.5f * (float)rng.NextDouble(), -45 + 85 * (float)rng.NextDouble()); for (int n = 0; n < 40; n++) river.Sample(p, o); var t = Stopwatch.StartNew(); for (int n = 0; n < 40; n++) river.Sample(p, o); double us = t.Elapsed.TotalMilliseconds * 1000 / (40 * p.Length); Check("asking for the current is quick", us < 1, $"{us:0.00} microseconds each"); }
        return End();
    }
    /// <summary>What the game would read, for a picture of it: for each level the surface, then the current just under it and near the bed on a 25 cm grid, and a cut along x. Raw floats.</summary>
    public static int Dump(string heights, string river, string output, float cut)
    {
        var bed = Bathymetry.Load(heights); var f = RiverField.Load(System.IO.File.ReadAllBytes(river)); using var w = new BinaryWriter(System.IO.File.Create(output));
        foreach (float q in f.Flows)
        {
            for (int k = 0; k < 640; k++) for (int i = 0; i < 448; i++) { float x = -56 + i * .25f, z = -90 + k * .25f, g = bed.HeightAt(x, z); bool wet = f.Level(x, z, g, q, out float top); var a = f.At(new float3(x, top - .03f, z), g, q, out float t, out _); var b = f.At(new float3(x, g + .25f, z), g, q, out _, out _); foreach (float v in new[] { g, wet ? top : float.NaN, a.x, a.z, b.x, b.z, t }) w.Write(v); }
            for (int k = 0; k < 640; k++) for (int j = 0; j < 90; j++) { float z = -90 + k * .25f, y = -4 + j * .1f, g = bed.HeightAt(cut, z); bool wet = f.Level(cut, z, g, q, out float top) && y > g && y < top; var a = f.At(new float3(cut, y, z), g, q, out _, out _); bool fall = f.Falling(new float3(cut, y, z), q, out var d, out _); if (fall && !wet) a = d; foreach (float v in new[] { wet || fall ? a.y : float.NaN, wet || fall ? a.z : float.NaN }) w.Write(v); }
        }
        return 0;
    }
    static float Length(float3 v) => MathF.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z);
}
