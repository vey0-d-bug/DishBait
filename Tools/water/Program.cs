using System;
using System.Diagnostics;

public static class Program
{
    public static int Main(string[] a)
    {
        switch (a.Length > 0 ? a[0] : "")
        {
            case "bake": Bake.Run(a[1], a[2], float.Parse(a[3]), float.Parse(a[4])); return 0;
            case "clarity": foreach (var (name, ntu, cloud) in new[] { ("clear day", Leviathan.Water.WaterLayers.DryNtu, .1f), ("murky day after a blow", 5f, .6f) }) { var x = Leviathan.Water.WaterClarity.Absorption(ntu); var y = Leviathan.Water.WaterClarity.Scattering(ntu); var k = Leviathan.Contracts.WaterFormulas.Kd(x, y); Console.WriteLine($"{name}, {ntu} NTU: a {x.x:0.0000} {x.y:0.0000} {x.z:0.0000}, b {y.x:0.0000} {y.y:0.0000} {y.z:0.0000}, Kd {k.x:0.000} {k.y:0.000} {k.z:0.000}, a diver sees a wreck from {4.8f / (.40f * (x.x + y.x) + .56f * (x.y + y.y) + .04f * (x.z + y.z)) * 3.2808f:0} ft, white disc to {Leviathan.Water.WaterClarity.SecchiDepth(x, y):0.0} m, noon light under the surface {Leviathan.Water.WaterClarity.SurfaceLux(46, cloud, 0, 0, .5f):0} lux"); } return 0;
            case "check": return Checks.Run(a[1], a[2]);
            case "resume": Console.WriteLine($"stopped and resumed against run in one go: {Bake.Resume()} apart"); return 0;
            case "box": var c = Stopwatch.StartNew(); int wide = int.Parse(a[2]); Console.WriteLine($"box {wide} times as wide as high, {a[1]} cells high: water turns round for {Bake.Car(int.Parse(a[1]), wide):0.00} heights behind it (measured {1.8 * wide / (1 + .24 * wide):0.00}), {c.Elapsed.TotalSeconds:0} s"); return 0;
            case "cube": var t = Stopwatch.StartNew(); Console.WriteLine($"cube: water turns round for {Bake.Cube(int.Parse(a[1])):0.00} heights behind it (measured 1.61), {t.Elapsed.TotalSeconds:0} s"); return 0;
            case "falls": FallsBake.Level(a[1], a[2], float.Parse(a[3]), float.Parse(a[4]), float.Parse(a[5])); return 0;
            case "falls-pack": FallsBake.Pack(a[1], a[2], Array.ConvertAll(a[3].Split(','), float.Parse), a[4]); return 0;
            case "falls-method": return RiverChecks.Method();
            case "falls-cube": return RiverChecks.Cube(int.Parse(a[1]), a.Length > 2 ? float.Parse(a[2]) : .09f);
            case "falls-dump": return RiverChecks.Dump(a[1], a[2], a[3], float.Parse(a[4]));
            case "falls-check": return RiverChecks.File(a[1], a[2]);
            default: Console.WriteLine("clarity | check <heights.lvh> <Resources/Water> | bake <heights.lvh> <out.bytes> <cell, m> <averaging, in passes of the water> | cube <cells> | box <cells high> <times as wide> | resume | falls <heights.lvh> <work> <m3/s> <settle, s> <average, s> | falls-pack <heights.lvh> <work> <40,70,100> <out.bytes> | falls-method | falls-cube <cells> | falls-check <heights.lvh> <Resources/Water>"); return 2;
        }
    }
}
