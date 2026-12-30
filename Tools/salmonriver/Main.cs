using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.FishSim;
using Leviathan.Tests.FishSim;
using Leviathan.Tests.Landing;
using Leviathan.Water;
using Unity.Mathematics;

/// <summary>The salmon of FishSim in the water of RiverWater. See run.sh.</summary>
static class SalmonRiver
{
    sealed class Quiet<T> : IEventStream<T>, IEventSink<T> where T : unmanaged { public void Post(in T e) { } public int Read(ref long c, Span<T> into, out int missed) { missed = 0; return 0; } }
    sealed class World : IWaterContext, ISkySource { public IEventStream<OdorPuffEmit> Odors { get; } = new Quiet<OdorPuffEmit>(); public IEventSink<AcousticImpulseEvent> Sounds { get; } = new Quiet<AcousticImpulseEvent>(); public int CopyBoats(Span<BoatState> into) => 0; public WorldSession Session => new WorldSession { WorldNumber = 1 }; public double ClockSeconds { get; set; } = 9 * 3600; public WeatherState Weather { get; set; } = WeatherState.Of(WeatherPreset.ClearDay); }
    static Bathymetry bed; static RiverField field; static BottomMap bottom; static readonly FishSpecies S = FishSpecies.AtlanticSalmon;

    /// <summary>The falls in pieces 6 m wide that follow the lip, from the ground itself, and the lowest step of the ladder. The game can make its list the same way.</summary>
    static LeapSpot[] Spots(RiverWater river)
    {
        var all = new List<LeapSpot>(); for (float x = -40; x < 40; x += 6)
        {
            float mid = x + 3, lip = 99, nearest = 99; for (float q = x; q < x + 6; q += 0.5f) for (float z = 38; z < 52; z += 0.1f) if (bed.HeightAt(q, z) > 1.5f) { if (z < nearest) nearest = z; if (math.abs(q - mid) < 0.3f && z < lip) lip = z; break; }
            float from = nearest - 1.6f, low = river.Sample(mid, from, 0).Height, high = river.Sample(mid, lip + 1.5f, 0).Height; if (lip < 90 && high - low > 1f) all.Add(new LeapSpot { At = new float3(mid, low, from), Toward = new float3(0, 0, 1), Rise = high - low, Gap = nearest - from, Width = 6 });
        }
        float below = river.Sample(48.25f, 36.6f, 0).Height, above = river.Sample(48.25f, 37.75f, 0).Height; all.Add(new LeapSpot { At = new float3(48.25f, below, 36.6f), Toward = new float3(0, 0, 1), Rise = math.max(0.1f, above - below), Gap = 0.9f, Width = 1f }); return all.ToArray();
    }
    static FishLab Lab(float flow)
    {
        var world = new World(); var w = new FishLab(); var river = new RiverWater(world, world, bed, field, bottom, 7); river.SetFlow(flow); w.Sea = river; w.Sky = river.Weather; int n = 0; w.Before = () => { if (n++ == 0) river.Step(SimLoops.Meso, w.Now, 1 / 60f); }; river.Step(SimLoops.Meso, 0, 1 / 60f); w.Fish.SetLeaps(Spots(river)); return w;
    }
    static float Deep(FishLab w, float3 p) { var q = w.Water.Sample(p); return q.DissolvedOxygenMgL <= 0 ? -0.1f : q.Depth + w.Surface.Sample(p.x, p.z, w.Now).Height; } // no oxygen: dry land
    static List<FishAgentState> All(FishLab w) { var s = new FishAgentState[512]; int n = w.Fish.CopyAgents(s); return s.Take(n).ToList(); }
    static string Three(IEnumerable<float> v) { var s = v.OrderBy(x => x).ToList(); return s.Count == 0 ? "none" : $"{s[s.Count / 10]:F2} / {s[s.Count / 2]:F2} / {s[s.Count * 9 / 10]:F2}"; }

    static void Life(float flow, bool watched)
    {
        var w = Lab(flow); if (watched) w.People.Add(new AnglerPresence { HeadPosition = new float3(-22, 1.8f, -36), ShadowPoint = new float3(-22, 0, -36) }); w.Fish.Populate(S, 60, new float2(0, 0), 48, 2.4f, 1.4f, 10, 3); foreach (var q in Spots((RiverWater)w.Sea)) if (watched) Console.WriteLine($"  leap spot ({q.At.x:F1}, {q.At.y:F2}, {q.At.z:F1}) rise {q.Rise:F2} gap {q.Gap:F1} width {q.Width}"); int put = All(w).Count, leaps = 0, falls = 0, ladder = 0, up = 0; float high = -9; var odd = new Dictionary<string, int>(); var spots = new HashSet<string>(); var clock = System.Diagnostics.Stopwatch.StartNew();
        var flowAt = new List<float>(); var deep = new List<float>(); var last = new List<string>(); int still = 0, looks = 0, nose = 0;
        w.Run(900, () =>
        {
            while (w.Fish.TryTakeSurfaceBreak(out var b)) { if (b.Out) { leaps++; if (b.Position.z > 40) { if (b.Position.x > 43.5f) ladder++; else falls++; } } if (b.Climbed) { up++; Console.WriteLine($"  climbed at ({b.Position.x:F0}, {b.Position.y:F1}, {b.Position.z:F0})"); } }
            if ((int)(w.Now * 60 + .5) % 300 != 0) return false; foreach (var a in All(w))
            {
                var c = SalmonTests.Core(w, a.FishId); high = math.max(high, a.Position.y); void Odd(string s) { odd.TryGetValue(s, out int n); odd[s] = n + 1; if (n < 3) Console.WriteLine($"  odd: {s} at {w.Now:F0} s, fish {a.FishId} at ({a.Position.x:F1}, {a.Position.y:F2}, {a.Position.z:F1}), depth there {Deep(w, a.Position):F2}"); }
                float d = Deep(w, a.Position); if (float.IsNaN(a.Position.x)) Odd("not a number"); if (d < 0.25f) Odd("almost dry"); if (w.Water.Sample(a.Position).Depth < -0.3f) Odd("above the falls"); if (a.Position.z < -70) Odd("far down the riffle"); if (c.Leap != LeapStage.None) continue;
                if (w.Now < 300) continue; looks++; if (a.Activity != FishActivity.Rest) continue; still++; var q = w.Water.Sample(a.Position); float v = math.length(q.Flow); flowAt.Add(v); deep.Add(d); if (v > 0.05f && math.dot(c.Forward, -q.Flow / v) > 0.8f) nose++;
            }
            return false;
        });
        Console.WriteLine($"{flow} m3/s, {(watched ? "an angler at the tail" : "nobody near")}: {put} salmon, 15 minutes in {clock.Elapsed.TotalSeconds:F0} s ({clock.Elapsed.TotalMilliseconds / 54000:F2} ms a tick); {leaps} leaps, {falls} at the falls, {ladder} at the ladder, {up} went up; {All(w).Count} left; highest looked at {high:F2} m");
        Console.WriteLine($"  still {still} of {looks} looks, nose to the current {nose}; current there {Three(flowAt)} m/s, depth {Three(deep)} m (10, 50, 90 %)"); Console.WriteLine("  odd: " + (odd.Count == 0 ? "nothing" : string.Join(", ", odd.Select(k => $"{k.Key} {k.Value}"))));
        for (float z = 40; z > -72; z -= 8) { var row = ""; for (float x = -44; x < 48; x += 4) { int n = All(w).Count(a => a.Position.x >= x && a.Position.x < x + 4 && a.Position.z <= z && a.Position.z > z - 8); float d = Deep(w, new float3(x + 2, 0, z - 4)); row += n > 0 ? $"{n,2}" : d < 0.1f ? " ." : d < 1.1f ? " -" : "  "; } Console.WriteLine($"  z {z,4}: {row}"); }
    }

    static void Fights(float flow)
    {
        var sizes = new[] { 2f, 4f, 6f, 10f }; const int each = 5; bool dbg = true; var all = new (string, SalmonFlyTests.Story, float3, float3)[2, 4, each];
        var jobs = (from b in new[] { 0, 1 } from k in Enumerable.Range(0, 4) from i in Enumerable.Range(0, each) orderby -sizes[k] select (b, k, i)).ToArray();
        Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(jobs, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = 4 }, j =>
        {
            var w = Lab(flow); w.Fish.SetLeaps(default); float kg = sizes[j.k]; for (uint n = 0; n < 40; n++)
            {   // a lie in the run past the boulder, and somewhere to stand 14 m off on the bar or the shelf west of it, no deeper than the waist
                w.Fish.Clear(); w.Fish.Populate(S, 1, new float2(-1, -12), 15, kg, kg, kg, 100u + (uint)j.i * 997 + n * 31, 0.3f); var one = All(w); if (one.Count == 0) continue; uint id = one[0].FishId; w.Run(4); float3 lie = w.Look(id).Position, run = w.Water.Sample(new float3(lie.x, lie.y + 0.6f, lie.z)).Flow; run.y = 0; if (math.length(run) < 0.1f) continue; run = math.normalize(run); if (SalmonTests.Core(w, id).Boldness < 0.6f) continue;
                float3 stand = default; float best = -9; for (int k = 0; k < 72; k++) { float an = k / 72f * 2 * math.PI; var p = lie + new float3(math.cos(an), 0, math.sin(an)) * 14; float d = Deep(w, p), ground = -w.Water.Sample(p).Depth, up = -math.dot(math.normalize(new float3(p.x - lie.x, 0, p.z - lie.z)), run); if (d > 1f || ground > 1.2f || up < 0f || p.x > lie.x - 6) continue; float v = -math.abs(up - 0.6f); if (v > best) { best = v; stand = p; } } if (best < -5) continue;
                var s = SalmonFlyTests.Fight(w, id, lie, run, stand, j.b == 0); if (s.End == "no take") continue; all[j.b, j.k, j.i] = (s.End, s, lie, stand); if (dbg) Console.WriteLine($"   {kg} {j.b} lie {lie.x:F1},{lie.y:F1},{lie.z:F1} run {run.x:F2},{run.z:F2} stand {stand.x:F1},{stand.z:F1} deep {Deep(w, stand):F2} {s.End} {s.Seconds:F0} pull {s.Pull:F1} slack {s.Slack:F1} far {s.Far:F0} takes {w.Said.All.FindAll(q => q.Reason == TraceReason.Took).Count} last {w.Said.All[w.Said.All.Count - 1].Reason}"); return;
            }
            all[j.b, j.k, j.i] = ("found no fish that takes", default, default, default);
        });
        for (int b = 0; b < 2; b++) for (int k = 0; k < 4; k++) { var r = Enumerable.Range(0, each).Select(i => all[b, k, i]).ToList(); Console.WriteLine($"{(b == 0 ? "bows " : "tight")} {sizes[k],4} kg: {string.Join(", ", r.Select(x => $"{x.Item1} {x.Item2.Seconds:F0} s"))}; leaps {string.Join(" ", r.Select(x => x.Item2.Leaps))}; down {string.Join(" ", r.Select(x => x.Item2.Down.ToString("F0")))}; far {r.Max(x => x.Item2.Far):F0} m; quiet {r.Max(x => x.Item2.Quiet):F0} s; hole {string.Join(" ", r.Select(x => x.Item2.Hole.ToString("F2")))}; lies {string.Join(" ", r.Select(x => $"({x.Item3.x:F0},{x.Item3.z:F0})"))}"); }
    }

    static int Main(string[] a) => Go(a);
    static int Go(string[] a)
    {
        bed = Bathymetry.Load(a[0]); field = RiverField.Load(File.ReadAllBytes(Path.Combine(a[1], "bigfalls_river.bytes"))); bottom = BottomMap.Load(File.ReadAllBytes(Path.Combine(a[1], "bigfalls_bottom.bytes")));
        if (a.Length > 2 && a[2] == "one") { var w = Lab(70); w.Fish.SetLeaps(default); NUnit.Framework.TestContext.Out.Flush(); for (uint n = 0; n < 60; n++) { w.Fish.Clear(); float kg = float.Parse(a[3]); w.Fish.Populate(S, 1, new float2(-1, -12), 15, kg, kg, kg, 100u + 997 * uint.Parse(a[4]) + n * 31, 0.3f); var one = All(w); if (one.Count == 0) continue; uint id = one[0].FishId; w.Run(4); float3 lie = w.Look(id).Position, run = w.Water.Sample(new float3(lie.x, lie.y + 0.6f, lie.z)).Flow; run.y = 0; if (math.length(run) < 0.1f || SalmonTests.Core(w, id).Boldness < 0.6f) continue; SalmonFlyTests.Say = Console.WriteLine; var s = SalmonFlyTests.Fight(w, id, lie, math.normalize(run), lie + new float3(-11, 0, 8), true, 13, true); if (s.End == "no take") continue; Console.WriteLine($"{s.End} {s.Seconds:F0}"); return 0; } } //DBG
        float flow = a.Length > 3 ? float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture) : 70; if (a.Length > 2 && a[2] == "fights") Fights(flow); else { Life(flow, true); Life(flow, false); } return 0;
    }
}
