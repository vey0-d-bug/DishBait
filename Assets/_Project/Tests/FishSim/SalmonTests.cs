using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>Atlantic salmon in a river pool: why one takes a fly, where they lie, and how they leap. The current runs along +x.</summary>
    public class SalmonTests
    {
        static readonly FishSpecies S = FishSpecies.AtlanticSalmon;
        public static FishCore Core(FishLab w, uint id) { var bytes = new byte[FishModule.PacketBytes]; Assert.Greater(w.Fish.Pack(id, w.Player, bytes), 0); return FishModule.Peek(bytes); }
        public static RigDescriptor Fly(uint id = 1, float length = 0.035f) => new RigDescriptor { RigId = id, LengthM = length, SilhouetteAreaM2 = length * length * 0.35f, MassKg = 0.0005f, LeaderDiameterMm = 0.28f, Reflectance = new float3(0.12f, 0.10f, 0.12f), Scent = CompoundProfile.None, Feel = MouthFeel.Fly, HookGapMm = 9 };
        /// <summary>A run 1.8 m deep, slower near the bottom.</summary>
        static FishLab Run(float speed = 0.7f) { var w = new FishLab { Murk = 0.5f, Temp = 13, Oxygen = 10, Lux = 20000 }; w.Shape = p => (1.8f, new float3(speed * math.pow(math.saturate(math.max(0.02f, p.y + 1.8f) / 1.8f), 0.3f), 0, 0), 0.05f); return w; }

        /// <summary>40 salmon, one at a time, each passed by a fly on a tight line. Returns how many had taken it after each pass.</summary>
        static int[] Pool(int passes, float days, float pace = 0.6f, float length = 0.035f, float ahead = 0.6f, float down = 0f, float rest = 20, Action<FishLab, int> change = null, int swapAt = 99, Dictionary<TraceReason, int> no = null)
        {
            var took = new int[passes]; object key = new object();
            Parallel.For(0, 40, i =>
            {
                var w = Run(); w.Fish.Populate(S, 1, default, 0.1f, 1.6f + 0.15f * i, 1.4f, 9, 500 + (uint)i * 13, days); uint id = 1; float3 lie = w.Look(id).Position; change?.Invoke(w, 0); double t0 = 0; bool drift = down > 0;
                var b = new Bait { Rig = Fly(1, length), Wobble = 2f, Flash = 0.1f, LineSeen = 0.1f, Path = t => drift ? new float3(lie.x - 5 + down * (float)(t - t0), -0.03f, lie.z + 0.3f) : new float3(lie.x - ahead + 0.12f * (float)(t - t0) * pace, -0.05f, lie.z - 5 + pace * (float)(t - t0)) }; w.Lines[1] = new FishLab.Line { RodTip = lie + new float3(-14, 4, 10) }; w.People.Add(new AnglerPresence { HeadPosition = lie + new float3(-14, 3, 10), ShadowPoint = lie + new float3(-14, 0, 12) });
                for (int n = 0; n < passes; n++) { b.InWater = false; if (w.Baits.Count == 0) w.Baits.Add(b); w.Run(n == 0 ? 3 : rest); t0 = w.Now; b.Cast++; if (n == swapAt) b.Rig = Fly(2, 0.05f); b.InWater = true; if (n > 0) change?.Invoke(w, n); w.Run(10 / (drift ? down : pace), () => w.Heard(TraceReason.Took)); if (w.Heard(TraceReason.Took)) { lock (key) for (int k = n; k < passes; k++) took[k]++; return; } }
                if (no != null) lock (key) foreach (var r in w.Said.All.Select(x => x.Reason).Distinct()) { no.TryGetValue(r, out int c); no[r] = c + 1; }
            });
            return took;
        }
        static int Row(string name, int[] r, Dictionary<TraceReason, int> no = null) { TestContext.WriteLine($"{name,-46} {string.Join(" ", r.Select(x => $"{x,2}"))} of 40" + (no == null ? "" : "   " + string.Join(", ", no.OrderByDescending(k => k.Value).Select(k => k.Key + " " + k.Value)))); return r.Last(); }

        [Test] public void MoodAndPresentationDecide()
        {
            int Cell(string name, float days, float pace = 0.6f, float length = 0.035f, float ahead = 0.6f, float down = 0f, Action<FishLab, int> change = null) { var no = new Dictionary<TraceReason, int>(); return Row(name, Pool(1, days, pace, length, ahead, down, 20, change, 99, no), no); }
            int fresh = Cell("fresh from the sea, fly swung past", 0.3f), week = Cell("a week in the pool", 7), old = Cell("three weeks in the pool", 21), warm = Cell("fresh, 20 degree water", 0.3f, change: (w, n) => w.Temp = 20), cold = Cell("fresh, 4 degree water", 0.3f, change: (w, n) => w.Temp = 4), dusk = Cell("a week in the pool, dusk", 7, change: (w, n) => w.Lux = 300), sun = Cell("a week in the pool, noon sun", 7, change: (w, n) => w.Lux = 90000);
            int slow = Cell("fresh, fly crawls at 0.12 m/s", 0.3f, 0.12f), fast = Cell("fresh, fly races at 2.2 m/s", 0.3f, 2.2f), dead = Cell("fresh, fly drifts down with the current", 0.3f, down: 0.65f), big = Cell("fresh, 12 cm fly", 0.3f, length: 0.12f), far = Cell("fresh, fly passes 4.5 m upstream", 0.3f, ahead: 4.5f);
            Assert.That(fresh, Is.InRange(20, 38)); Assert.Less(week, fresh); Assert.Less(old, week); Assert.Greater(dusk, week); Assert.LessOrEqual(sun, week); Assert.Less(warm, fresh / 3); Assert.Less(cold, fresh / 3); foreach (int n in new[] { slow, fast, dead, big, far }) Assert.Less(n, fresh / 3);
        }
        [Test] public void PassAfterPass()
        {
            var fresh = Pool(12, 0.3f); var week = Pool(12, 7); var swap = Pool(12, 7, swapAt: 6); Row("fresh, same fly, 20 s between casts", fresh); Row("a week in the pool, the same", week); Row("a week in the pool, 5 cm fly from cast 7", swap);
            Assert.Greater(week[2], week[0], "a second pass can do what the first did not"); Assert.AreEqual(week[5], week[11], "the same fly over and over gets nothing more"); Assert.Greater(swap[8], week[8], "another fly wakes them up");
        }

        /// <summary>A pool below a fall of 3 m at x = -40: 3 m deep there and 0.7 m at the tail, fastest in the middle, with 14 boulders and a ladder of low steps on the left.</summary>
        public static FishLab Falls(bool ladder = true)
        {
            var w = new FishLab { Murk = 0.5f, Temp = 13, Oxygen = 10, Lux = 20000 };
            w.Shape = p => { float along = math.saturate((p.x + 40) / 90f), depth = math.abs(p.z) > 22 ? 0.1f : math.lerp(3.2f, 0.7f, along) * (1f - 0.5f * math.pow(p.z / 22f, 2)), up = math.saturate((p.y + depth) / depth), fast = 0.95f * (1f - 0.7f * math.pow(p.z / 22f, 2)) * math.lerp(0.6f, 1f, along) * math.pow(math.max(0.02f, up), 0.3f); return (depth, new float3(fast, 0, 0), 0.04f + 0.7f * math.exp(-(p.x + 40) / 4f)); };
            for (int i = 0; i < 14; i++) { float x = -28 + i * 5.3f, z = 13f * math.sin(i * 2.4f), d = w.Shape(new float3(x, 0, z)).Depth; w.Wrecks.Add((new float3(x, -d + 0.35f, z), new float3(0.5f, 0.45f, 0.5f))); }
            w.Wrecks.Add((new float3(-42, 0, 0), new float3(1.5f, 3f, 30))); w.Fish.SetLeaps(ladder ? new[] { new LeapSpot { At = new float3(-39, 0, 0), Toward = new float3(-1, 0, 0), Rise = 3, Gap = 1.4f, Width = 30 }, new LeapSpot { At = new float3(-39, 0, -18), Toward = new float3(-1, 0, 0), Rise = 0.7f, Gap = 0.6f, Width = 1 } } : new[] { new LeapSpot { At = new float3(-39, 0, 0), Toward = new float3(-1, 0, 0), Rise = 3, Gap = 1.4f, Width = 30 } }); return w;
        }
        static List<FishAgentState> All(FishLab w) { var s = new FishAgentState[512]; int n = w.Fish.CopyAgents(s); return s.Take(n).ToList(); }

        [Test] public void TheyLieInAGentleCurrentFacingItWithRoomBetween()
        {
            var w = Falls(); w.People.Add(new AnglerPresence { HeadPosition = new float3(10, 1.5f, 40), ShadowPoint = new float3(10, 0, 40) }); w.Fish.Populate(S, 40, default, 45, 2.4f, 1.4f, 10, 3); w.Run(300); var flow = new List<float>(); var deep = new List<float>(); var stone = new List<float>(); var gap = new List<float>(); int nose = 0, still = 0, n = 0;
            w.Run(60, () => { if ((int)(w.Now * 60 + .5) % 300 != 0) return false; var all = All(w); foreach (var a in all) { n++; var c = Core(w, a.FishId); if (c.Leap != LeapStage.None || a.Activity != FishActivity.Rest) continue; still++; var x = w.Sample(a.Position); flow.Add(math.length(x.Flow)); deep.Add(x.Depth); stone.Add(((ISolidField)w).Sample(a.Position).Distance); if (c.Forward.x < -0.9f) nose++; gap.Add(all.Where(o => o.FishId != a.FishId).Min(o => math.distance(o.Position.xz, a.Position.xz))); } return false; });
            foreach (var l in new[] { flow, deep, stone, gap }) l.Sort(); float P(List<float> v, float q) => v[(int)(q * (v.Count - 1))]; TestContext.WriteLine($"{still} of {n} looks at a fish found it holding still, {nose} of those nose into the current. Current {P(flow, .1f):F2}, {P(flow, .5f):F2}, {P(flow, .9f):F2} m/s; depth {P(deep, .1f):F1}, {P(deep, .5f):F1}, {P(deep, .9f):F1} m; to a stone {P(stone, .1f):F1}, {P(stone, .5f):F1}, {P(stone, .9f):F1} m; to the next fish {P(gap, .02f):F1}, {P(gap, .5f):F1} m (2, 50 %)");
            Assert.Greater(still, n * 0.8); Assert.Greater(nose, still * 0.95); Assert.That(P(flow, .5f), Is.InRange(0.1f, 0.5f)); Assert.Greater(P(deep, .1f), 0.7f); Assert.Less(P(stone, .5f), 2f); Assert.Greater(P(gap, .02f), 0.4f);
        }
        [Test] public void MostFallBackFromTheFallsAndTheLadderTakesThem()
        {
            var w = Falls(); w.Run(0.1); w.Fish.Populate(S, 60, default, 45, 2.4f, 1.4f, 10, 3); w.People.Add(new AnglerPresence { HeadPosition = new float3(10, 1.5f, 40), ShadowPoint = new float3(10, 0, 40) }); int outs = 0, climbed = 0, high = 0, wall = 0; float best = 0, fast = 0; var by = new Dictionary<uint, float>(); var per = new List<double>();
            w.Run(900, () => { while (w.Fish.TryTakeSurfaceBreak(out var b)) { if (b.Out) { outs++; per.Add(b.Time); fast = math.max(fast, math.length(b.Velocity)); if (b.Position.x < -38) wall++; } if (b.Climbed) { climbed++; if (b.Position.y > 2f) high++; } } foreach (var a in All(w)) best = math.max(best, a.Position.y); return false; });
            TestContext.WriteLine($"60 salmon, 15 minutes: {outs} leaps, one every {900.0 / outs:F0} s, {wall} of them at the falls; {climbed} went up, {high} of those over the 3 m fall; highest {best:F2} m, fastest {fast:F1} m/s, {w.Fish.Count} left"); Assert.AreEqual(60 - climbed, w.Fish.Count); Assert.Greater(outs, 60); Assert.AreEqual(0, high); Assert.Greater(climbed, 0); Assert.That(best, Is.InRange(0.5f, 2f));
            foreach (var a in All(w)) Assert.Greater(a.Position.x, -41f, "inside the rock");
        }
        [Test] public void HeightFollowsFromSpeed()
        {
            foreach (float kg in new[] { 1.6f, 4f, 9f })
            {
                float L = S.LengthFor(kg); var f = new FishCore { Species = S.Id, Kg = kg, Length = L, Vigour = 1, White = 1, Forward = new float3(-1, 0, 0), Up = new float3(0, 1, 0), Leap = LeapStage.Sprints, LeapAt = default, LeapGo = math.normalize(new float3(-0.5f, 1, 0)) }; f.Pos = -f.LeapGo * 2f; var w = Run(); float top = 0, v = 0, t = 0;
                while (f.Leap != LeapStage.None && t < 5) { if (River.Leap(S, ref f, default, 0, w, 1f / 60, out var e) && e.Out) v = math.length(e.Velocity); top = math.max(top, f.Pos.y); t += 1f / 60; } float theory = v * v * f.LeapGo.y * f.LeapGo.y / 19.62f; TestContext.WriteLine($"{kg} kg, {L * 100:F0} cm: leaves the water at {v:F1} m/s and gets {top:F2} m up, {theory:F2} by the formula; a tired one gets less"); Assert.That(top, Is.InRange(theory - 0.1f, theory + 0.1f)); Assert.Less(top, 2f);
            }
        }
        [Test] public void TheSameRiverGivesTheSameStory() { string Tale() { var w = Falls(); w.Fish.Populate(S, 20, default, 30, 2.4f, 1.4f, 10, 3); w.Baits.Add(new Bait { Rig = Fly(), Wobble = 2, Path = t => new float3(0, -0.05f, -12 + 0.6f * (float)(t % 40)) }); w.Run(120); return w.Story() + string.Join(" ", All(w).Select(a => a.Position.x)); } var x = Tale(); Assert.AreEqual(x, Tale()); Assert.IsTrue(x.Contains("fish")); }

        static SpineOutput Swim(float kg, float speed, float seconds, out float3 half, out float top)
        {
            float L = S.LengthFor(kg); SpineShape.Build(S, L, kg, out var b); var a = SpineState.At(new float3(0, -10, 0), new float3(1, 0, 0), new float3(0, 1, 0), default, true); SpineOutput o = default; half = default; top = 0; int n = (int)(seconds * 240);
            for (int i = 0; i < n; i++) { o = Spine.Step(ref a, b, new SpineInput { Toward = new float3(1, 0, 0), Speed = speed / L, Strength = 1, SurfaceY = 0, BottomY = -40 }, 1f / 240); top = math.max(top, math.length(o.Velocity)); if (i == n / 2) half = o.Centre; } return o;
        }
        [TestCase(1.6f)] [TestCase(4f)] [TestCase(9f)]
        public void TheHookedBodySwimsLikeASalmon(float kg)
        {
            foreach (float want in new[] { 0.8f, 1.6f }) { var o = Swim(kg, want, 10, out var h, out _); float v = math.length(o.Centre - h) / 5; TestContext.WriteLine($"{kg} kg wants {want} m/s, swims {v:F2}, back up {o.Up.y:F2}"); Assert.That(v, Is.InRange(want * 0.7f, want * 1.3f)); Assert.Greater(o.Up.y, 0.8f); }
            var f = Swim(kg, 9, 8, out var g, out float top); TestContext.WriteLine($"   flat out {math.length(f.Centre - g) / 4:F2} m/s, top {top:F2}, free fish {S.BurstFor(S.LengthFor(kg)):F2}");
        }

        /// <summary>The pool with one salmon in its lie, fresh from the sea and bold.</summary>
        public static FishLab Fresh(uint seed, float kg, out uint id, out float3 lie)
        {
            var w = Falls(false); w.Fish.SetLeaps(default); id = w.Fish.Add(S, kg, new float3(0, -1.6f, -4), seed); w.Run(2); lie = w.Look(id).Position; w.Fish.Remove(id); id = 0; for (uint k = seed * 100; id == 0; k++) { uint n = w.Fish.Add(S, kg, lie, k); if (Core(w, n).Boldness > 0.6f && Core(w, n).Days < 3) id = n; else w.Fish.Remove(n); }
            return w;
        }
        /// <summary>One fight against a scripted fly fisher on the bank with a soft rod. They follow on foot, wind when it rests, and lower the rod when it leaps, or not.</summary>
        static (string end, double seconds, int leaps, int runs, float longest, float high, float down, float tear, bool hooked) Fight(uint seed, float kg, bool bows = true, float drag = 13, bool print = false)
        {
            var w = Fresh(seed, kg, out uint id, out float3 lie);
            double t0 = w.Now; w.Baits.Add(new Bait { Rig = Fly(), Wobble = 2, Flash = .1f, LineSeen = .1f, Path = t => new float3(lie.x - 0.6f + 0.07f * (float)(t - t0), -0.05f, lie.z - 5 + 0.6f * (float)(t - t0)) }); var line = w.Lines[1] = new FishLab.Line { RodTip = lie + new float3(-12, 3, 14), DragN = drag, StrikeN = 12, Belly = 1.2f }; for (int n = 0; n < 4 && !w.Heard(TraceReason.Took); n++) { t0 = w.Now; w.Baits[0].Cast++; w.Run(17, () => w.Heard(TraceReason.Took)); } if (!w.Heard(TraceReason.Took)) return ("no take", 0, 0, 0, 0, 0, 0, 0, false);
            double bit = w.Now; line.StrikeAt = bit + 1.1; w.Run(1.5); if (line.Seen.Last() != HookContact.Hooked) return ("not hooked: " + line.Seen.Last(), 0, 0, 0, 0, 0, 0, 0, false);
            int leaps = 0, runs = 0, was = 0; float high = -9, longest = 0, quiet = 0; double next = 0; string end = "still on"; float3 feet = line.RodTip; w.Run(300, () =>
            {
                var c = Core(w, id); while (w.Fish.TryTakeSurfaceBreak(out var b)) if (b.Out) leaps++; bool air = c.Running == 3 || w.Fish.TryGetCatch(1, out var v) && v.Wet < 0.4f; if (c.Running == 1 && was != 1) runs++; if (c.Running != 0 && c.Running != was) { longest = math.max(longest, quiet); quiet = 0; } else quiet += 1f / 60; was = c.Running; high = math.max(high, c.Pos.y);
                line.DragN = air && bows ? 2f : drag; line.Belly = air && !bows ? 0.7f * drag : 1.2f; line.Reel = c.Running == 1 || air && bows ? 0 : 0.9f; float ahead = c.Pos.x - 2 - feet.x; feet.x += math.clamp(ahead, -1.2f / 60, 1.2f / 60); feet.z += math.clamp(c.Pos.z + 5 - feet.z, -0.6f / 60, 0.6f / 60); line.RodTip = feet; float d = math.distance(feet, c.Pos);
                if (print && w.Now > next) { next = w.Now + 5; TestContext.WriteLine($"  {w.Now - bit,4:F0} s at ({c.Pos.x:F0}, {c.Pos.y:F1}, {c.Pos.z:F0}) line {d:F0} m {line.Tension:F0} N, state {c.Running}, speed {math.length(c.Vel):F1}, white {c.White:F2} red {c.Red:F2} tear {c.Tear:F2} depth {c.Depth:F1}"); }
                if (line.Seen.Last() != HookContact.Hooked) { end = "lost"; return true; } if (d < 4.2f && c.Beaten != 0 && c.Running != 1) { end = "landed"; return true; } if (c.Pos.x > lie.x + 45) { end = "left the pool"; return true; } return false;
            }); var z = Core(w, id); Assert.AreEqual(0, w.Fish.Resets); return (end, w.Now - bit, leaps, runs, longest, high, z.Pos.x - lie.x, z.Tear, true);
        }
        [Test] public void FightLengths()
        {
            var sizes = new[] { 1.5f, 2f, 2.5f, 4f, 6f, 10f }; var all = new (string end, double seconds, int leaps, int runs, float longest, float high, float down, float tear, bool hooked)[2, sizes.Length, 8]; Parallel.For(0, 96, i => all[i / 48, i / 8 % 6, i % 8] = Fight((uint)(i % 8 + 1), sizes[i / 8 % 6], i < 48));
            for (int b = 0; b < 2; b++) for (int k = 0; k < sizes.Length; k++) { var r = Enumerable.Range(0, 8).Select(i => all[b, k, i]).ToList(); var h = r.Where(x => x.hooked).ToList(); var l = h.Where(x => x.end == "landed").Select(x => x.seconds).OrderBy(x => x).ToList(); TestContext.WriteLine($"{(b == 0 ? "rod lowered" : "rod held up")} {sizes[k],4} kg: {string.Join(", ", r.GroupBy(x => x.end).Select(g => g.Count() + " " + g.Key))}; landed after {string.Join(" ", l.Select(x => x.ToString("F0")))} s; leaps {string.Join(" ", h.Select(x => x.leaps))}; runs {string.Join(" ", h.Select(x => x.runs))}; quiet for up to {(h.Count > 0 ? h.Max(x => x.longest) : 0):F0} s; highest {(h.Count > 0 ? h.Max(x => x.high) : 0):F2} m; went down {(h.Count > 0 ? h.Average(x => x.down) : 0):F0} m; hole {string.Join(" ", h.Select(x => x.tear.ToString("F2")))}");
                if (b == 0) { Assert.GreaterOrEqual(l.Count, 7, "with the rod lowered nearly all come in"); double mid = l[l.Count / 2]; if (sizes[k] < 3) Assert.That(mid, Is.InRange(30, 60)); else if (sizes[k] < 5) Assert.That(mid, Is.InRange(70, 180)); else Assert.That(mid, Is.InRange(120, 240)); } else if (sizes[k] > 5) Assert.Less(l.Count, 4, "a tight line on every leap loses most big ones"); }
        }
        [Test] public void ACarefulLiftWaitsUntilItHasTurned()
        {
            var ends = new Dictionary<float, int>(); foreach (float wait in new[] { 0.1f, 0.3f, 0.9f, 1.5f, 4f }) { int on = 0; Parallel.For(0, 8, i => { if (Take((uint)i + 1, 2f, wait)) System.Threading.Interlocked.Increment(ref on); }); ends[wait] = on; TestContext.WriteLine($"lifted {wait} s after the take: {on} of 8 hooked"); }
            Assert.LessOrEqual(ends[0.1f], 1); Assert.GreaterOrEqual(ends[0.9f], 7); Assert.LessOrEqual(ends[4f], 1);
        }
        static bool Take(uint seed, float kg, float wait)
        {
            var w = Run(); uint id = 0; for (uint k = seed * 100; id == 0; k++) { uint n = w.Fish.Add(S, kg, new float3(0, -1.5f, 0), k); if (Core(w, n).Boldness > 0.6f && Core(w, n).Days < 3) id = n; else w.Fish.Remove(n); }
            w.Baits.Add(new Bait { Rig = Fly(), Wobble = 2, Flash = .1f, LineSeen = .1f, Path = t => new float3(-0.6f + 0.07f * (float)t, -0.05f, -5 + 0.6f * (float)t) }); var line = w.Lines[1] = new FishLab.Line { RodTip = new float3(-12, 3, 14), DragN = 13, StrikeN = 12, Rest = 0.3f }; w.Run(17, () => w.Heard(TraceReason.Took)); if (!w.Heard(TraceReason.Took)) return false; line.StrikeAt = w.Now + wait; w.Run(wait + 0.4); return line.Seen.Contains(HookContact.Hooked);
        }
        [Test] public void AHardBangSpoilsTheLieAndWhiteWaterHidesIt()
        {
            int Took(float db, float turbulence) { int took = 0; Parallel.For(0, 20, i => { var w = Run(); var was = w.Shape; w.Shape = p => (was(p).Depth, was(p).Flow, turbulence); w.Fish.Populate(S, 1, default, 0.1f, 2.4f, 1.4f, 9, 900 + (uint)i * 7, 0.3f); w.People.Add(new AnglerPresence { HeadPosition = new float3(-14, 3, 10), ShadowPoint = new float3(-14, 0, 12) }); w.Run(2); for (int k = 0; k < 3 && db > 0; k++) { w.SoundLog.Post(new AcousticImpulseEvent { Time = w.Now, Origin = new float3(-6, -0.8f, 4), FreqHzBand = new float2(60, 500), SplDb = db, DurationSeconds = 0.08f }); w.Run(0.5); } double t0 = w.Now; w.Baits.Add(new Bait { Rig = Fly(), Wobble = 2, Flash = .1f, LineSeen = .1f, Path = t => new float3(-0.6f + 0.07f * (float)(t - t0), -0.05f, -5 + 0.6f * (float)(t - t0)) }); w.Lines[1] = new FishLab.Line { RodTip = new float3(-12, 3, 14) }; w.Run(17, () => w.Heard(TraceReason.Took)); if (w.Heard(TraceReason.Took)) System.Threading.Interlocked.Increment(ref took); }); return took; }
            int quiet = Took(0, 0.05f), knock = Took(158, 0.05f), bang = Took(188, 0.05f), roar = Took(188, 0.4f); // source levels are test inputs, not measured wading noise
            TestContext.WriteLine($"of 20 fresh salmon: {quiet} took it, {knock} after a mild knock (158 dB) 7 m away, {bang} after a hard bang (188 dB), {roar} after the same bang where white water roars"); Assert.GreaterOrEqual(knock, quiet - 2, "a mild knock is no reason to stop"); Assert.Less(bang, quiet / 3); Assert.Greater(roar, bang + 5);
        }
        [Test] public void ItTurnsFromSilverToItsSpawningLook()
        {
            var all = new List<(float day, float spawn)>(); foreach (float day in new[] { 0f, 7, 21, 45, 70, 100, 120 }) { var w = Run(); w.Fish.Populate(S, 40, default, 20, 2.4f, 1.4f, 10, 3, day); var a = new FishAgentState[64]; int n = w.Fish.CopyAgents(a); var v = Enumerable.Range(0, n).Select(i => { Assert.IsTrue(w.Fish.TryGetDetail(a[i].FishId, out var d)); return d.Spawn; }).ToList(); all.Add((day, v.Average())); TestContext.WriteLine($"day {day,3}: spawning look {v.Min():F2} to {v.Max():F2}, mean {v.Average():F2}"); }
            for (int i = 1; i < all.Count; i++) Assert.GreaterOrEqual(all[i].spawn, all[i - 1].spawn); Assert.AreEqual(0, all[0].spawn); Assert.Less(all[2].spawn, 0.15f, "three weeks bring the first colour"); Assert.Greater(all[5].spawn, 0.9f);
            var p = Run(); int[] fish = new int[2], hens = new int[2]; int late = 0; for (uint i = 1; i <= 2000; i++) { uint id = p.Fish.Add(S, i % 2 == 0 ? 1.8f : 5f, new float3(0, -1, 0), i * 7919); var c = Core(p, id); int big = c.Length < 0.63f ? 0 : 1; fish[big]++; if (c.Male == 0) hens[big]++; p.Fish.TryGetDetail(id, out var d); if (d.Spawn > 0.1f) late++; p.Fish.Remove(id); }
            TestContext.WriteLine($"females: {100f * hens[0] / fish[0]:F0} % below 63 cm, {100f * hens[1] / fish[1]:F0} % above; {late / 20f:F0} % of a mixed run show their spawning look"); Assert.That((float)hens[0] / fish[0], Is.InRange(0.55f, 0.65f)); Assert.That((float)hens[1] / fish[1], Is.InRange(0.64f, 0.74f)); Assert.That(late, Is.InRange(200, 600));
            var one = Run(); uint x = one.Fish.Add(S, 3, new float3(0, -1, 0), 77), y = one.Fish.Add(S, 3, new float3(2, -1, 0), 77); Assert.AreEqual(Core(one, x).Male, Core(one, y).Male, "no dice: the same fish is always the same sex");
        }
        [Test] public void ItMovesToAnotherPcWithItsMood() { var w = Falls(); w.Fish.Populate(S, 5, default, 20, 2.4f, 1.4f, 10, 3); w.Run(30); var other = Falls(); var bytes = new byte[FishModule.PacketBytes]; var c = Core(w, 2); w.Fish.Pack(2, 0, bytes); Assert.IsTrue(other.Fish.Unpack(bytes)); var d = Core(other, 2); Assert.AreEqual(c.Days, d.Days); Assert.AreEqual(c.LeapTimer, d.LeapTimer); Assert.AreEqual(c.Male, d.Male); Assert.AreEqual(S.Id, d.Species); Assert.Less(FishModule.PacketBytes, 1200); }
        [Test] public void SixtySalmonAreCheap()
        {
            var w = Falls(); w.Fish.Populate(S, 60, default, 45, 2.4f, 1.4f, 10, 3); w.People.Add(new AnglerPresence { HeadPosition = new float3(10, 1.5f, 40), ShadowPoint = new float3(10, 0, 40) }); for (uint i = 0; i < 4; i++) { float z = i * 4f - 6; w.Baits.Add(new Bait { Angler = i + 1, Rig = Fly(i + 1), Wobble = 2, Path = t => new float3(z, -0.05f, -12 + 0.6f * (float)(t % 40)) }); } w.Run(10); var c = System.Diagnostics.Stopwatch.StartNew(); w.Run(60); double ms = c.Elapsed.TotalMilliseconds / 3600; TestContext.WriteLine($"60 salmon and 4 flies: {ms:F3} ms a tick, test river included"); Assert.Less(ms, 2);
        }
    }
}
