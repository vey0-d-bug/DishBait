using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Leviathan.Contracts;
using Leviathan.FishSim;
using Leviathan.Tackle;
using Leviathan.Tests.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.Landing
{
    /// <summary>
    /// Whole fights between the salmon and the real fly rod, line and leader, 240 steps a second, in the test pool of SalmonTests. The angler is a script: they hold a loose loop so that the fish can turn, lift 1.1 s after the take,
    /// strip line when the fish rests, let it run against the hand, walk along the bank, tip the rod back to bring a beaten fish within reach, and bow to a leap or not.
    /// </summary>
    public class SalmonFlyTests
    {
        public static Action<string> Say;
        public struct Story { public string End; public double Seconds, Strain, Pull, Slack; public int Leaps, Runs; public float Quiet, Down, Hole, Far; }

        public static Story Fight(uint seed, float kg, bool bows, float hold = 13, bool print = false) { var w = SalmonTests.Fresh(seed, kg, out uint id, out float3 lie); return Fight(w, id, lie, new float3(1, 0, 0), lie + new float3(-9, 0, 11), bows, hold, print); }
        /// <summary>down = the way the river runs at the lie, stand = where the angler stands. They follow the fish, but only where they can wade.</summary>
        public static Story Fight(FishLab w, uint id, float3 lie, float3 down, float3 stand, bool bows, float hold = 13, bool print = false)
        {
            float3 across = math.cross(new float3(0, 1, 0), down); if (math.dot(across, stand - lie) < 0) across = -across; float Top(float3 p) => w.Surface.Sample(p.x, p.z, w.Now).Height; float level = Top(lie); double t0 = w.Now; w.Baits.Add(new Bait { Rig = SalmonTests.Fly(), Wobble = 2, Flash = .1f, LineSeen = .1f, Path = t => new float3(lie.x, level - 0.05f, lie.z) + down * (-0.6f + 0.07f * (float)(t - t0)) + across * (-5 + 0.6f * (float)(t - t0)) });
            using var rod = new FlySim(FlySetup.Salmon8()); float grip(float n) => n / (float)rod.Setup.HandN; double3 feet = stand; feet.y = 0; double hand = 1.2; double up = 0.35, bit = 0, slack = 0, next = 0; int step = 0, was = 0; bool air = false, beaten = false, laid = false; var s = new Story { End = "still on" }; float quiet = 0;
            double3 Butt() => feet + new double3(0, hand, 0); double3 Axis(double3 fish) { double3 to = fish - feet; to.y = 0; to = math.normalizesafe(to, new double3(0, 0, -1)); return to * math.cos(up) + new double3(0, math.sin(up), 0); }
            var line = w.Lines[1] = new FishLab.Line(); line.Rod = (t, fish) =>
            {
                var none = new TackleToFish { Time = t, AnglerId = 1, LineDirection = new float3(0, 1, 0) }; if (fish.Time <= 0) return none; double3 mouth = fish.MouthPosition; const double h = 1.0 / 240;
                if (!laid) { laid = true; bit = t; double3 tip = Butt() + Axis(mouth) * rod.Setup.Rod.Length; rod.LayOut(Butt(), Axis(mouth), mouth - tip, math.distance(mouth, tip), 3); } // three metres of loose line in the hand: the loop that lets it turn
                bool struck = t > bit + 1.1, bow = struck && air && bows, runs = was == 1; double aim = !struck ? 0.35 : bow ? 0.15 : beaten && rod.Out < 5 ? 1.95 : 1.0, rate = bow ? 6 : struck && t < bit + 1.5 ? 4 : 3; up += math.clamp(aim - up, -rate * h, rate * h);
                if (step++ % 4 == 0) rod.Sense(w.Water, w.Surface, 0, t); rod.Step(h, Butt(), Axis(mouth), new LineHand { Grip = grip(!struck ? 0.3f : bow ? 2f : hold), Strip = struck && !runs && !bow ? 0.9f : 0, Drag = grip(hold) }, mouth);
                float pull = (float)rod.FlyPull; slack = pull < 0.1f ? slack + h : 0; if (struck) { s.Strain = math.max(s.Strain, rod.Strain); s.Pull = math.max(s.Pull, pull); s.Slack = math.max(s.Slack, slack); }
                if (rod.Parted) return none; return new TackleToFish { Time = t, AnglerId = 1, LineTensionN = pull, LineDirection = (float3)math.normalizesafe(rod.Node(FlySim.FirstLeader) - rod.Node(FlySim.Eye), new double3(0, 1, 0)), HookPointForceN = pull, SlackSeconds = (float)slack };
            };
            for (int n = 0; n < 4 && !w.Heard(TraceReason.Took); n++) { t0 = w.Now; w.Baits[0].Cast++; w.Run(17, () => w.Heard(TraceReason.Took)); }
            if (!w.Heard(TraceReason.Took)) { s.End = "no take"; return s; } w.Run(1.9); if (line.Seen.Count == 0 || line.Seen.Last() != HookContact.Hooked) { s.End = "not hooked"; return s; }
            w.Run(300, () =>
            {
                var c = SalmonTests.Core(w, id); while (w.Fish.TryTakeSurfaceBreak(out var b)) if (b.Out) s.Leaps++; air = c.Running == 3 && c.Pos.y > -0.6f || w.Fish.TryGetCatch(1, out var v) && v.Wet < 0.4f; if (c.Running == 1 && was != 1) s.Runs++; if (c.Running != 0 && c.Running != was) { s.Quiet = math.max(s.Quiet, quiet); quiet = 0; } else quiet += 1f / 60; was = c.Running; beaten = c.White < 0.2f && c.Running != 1;
                var gap = (double3)c.Pos - feet; double3 go = (double3)down * math.clamp(math.dot(gap, down) - 2, -1.2 / 60, 1.2 / 60) + (double3)across * math.clamp(math.dot(gap, across) + 5, -0.6 / 60, 0.6 / 60);
                foreach (var move in new[] { go, (double3)down * math.dot(go, down), (double3)across * math.dot(go, across) }) { var to = (float3)(feet + move); var q = w.Water.Sample(to); float top = Top(to), bed = q.DissolvedOxygenMgL <= 0 ? top + 0.1f : -q.Depth; if (w.Sea != null && (top - bed > 1.1f || bed > 1.5f)) continue; feet += move; hand = w.Sea == null ? 1.2 : math.max(bed + 1.2, top + 0.6); break; } float far = (float)math.length(((double3)c.Pos - feet).xz); s.Far = math.max(s.Far, far); s.Seconds = w.Now - bit; s.Down = math.dot(c.Pos - lie, down); s.Hole = c.Tear;
                if (print && w.Now > next) { next = w.Now + 5; (Say ?? TestContext.WriteLine)($"  {s.Seconds,4:F0} s at ({c.Pos.x:F0}, {c.Pos.y:F1}, {c.Pos.z:F0}) {far:F0} m off, line out {rod.Out:F1} pull {rod.FlyPull:F1} N, state {c.Running}, speed {math.length(c.Vel):F1}, white {c.White:F2} tear {c.Tear:F2} hold {c.Depth:F1}, nodes {rod.Nodes}, feet {feet.x:F0} {feet.z:F0}, tip pull {rod.TipPull:F1}, wet {(w.Fish.TryGetCatch(1, out var vv) ? vv.Wet : 0):F1}"); }
                if (rod.Parted) { s.End = "leader broke"; return true; } if (line.Seen.Last() != HookContact.Hooked) { s.End = "hook out"; return true; } if (far < 4.2f && c.White < 0.2f && c.Running != 1) { s.End = "landed"; return true; } if (s.Down > (w.Sea == null ? 45 : 60)) { s.End = "left the pool"; return true; } return false;
            }); return s;
        }

        /// <summary>Small fish come in within a minute, big ones take 2 to 4, and lowering the rod for a leap saves big fish. 8 fish of each size, 1.5 to 10 kg, are in docs/FISH_SENSES.md; this is a part of them.</summary>
        [Test] public void TheRealFlyRodGivesTheSameFightLengths()
        {
            var sizes = new[] { 2f, 4f, 6f, 10f }; var count = new[] { 2, 2, 4, 4 }; var all = new Story[2, 4, 4]; var jobs = (from b in new[] { 0, 1 } from k in Enumerable.Range(0, 4) from i in Enumerable.Range(0, count[k]) orderby -sizes[k] select (b, k, i)).ToArray();
            Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(jobs, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering), new ParallelOptions { MaxDegreeOfParallelism = 4 }, j => all[j.b, j.k, j.i] = Fight((uint)j.i + 1, sizes[j.k], j.b == 0)); var lost = new int[2]; var hole = new float[2];
            for (int b = 0; b < 2; b++) for (int k = 0; k < 4; k++)
            {
                var r = Enumerable.Range(0, count[k]).Select(i => all[b, k, i]).ToList(); TestContext.WriteLine($"{(b == 0 ? "bows " : "tight")} {sizes[k],4} kg: {string.Join(", ", r.Select(x => $"{x.End} {x.Seconds:F0} s"))}; leaps {string.Join(" ", r.Select(x => x.Leaps))}; runs {string.Join(" ", r.Select(x => x.Runs))}; quiet {r.Max(x => x.Quiet):F0} s; far {r.Max(x => x.Far):F0} m; hole {string.Join(" ", r.Select(x => x.Hole.ToString("F2")))}; leader {string.Join(" ", r.Select(x => x.Strain.ToString("P0")))}; slack {r.Max(x => x.Slack):F1} s");
                Assert.IsTrue(r.All(x => x.Runs > 0), "every one was hooked and ran"); if (k > 1) { lost[b] += r.Count(x => x.End != "landed"); hole[b] += r.Average(x => x.Hole); } if (b == 1) continue; var l = r.Where(x => x.End == "landed").Select(x => x.Seconds).ToList(); Assert.GreaterOrEqual(l.Count, count[k] / 2); foreach (double t in l) if (k == 0) Assert.Less(t, 60); else if (k == 1) Assert.That(t, Is.InRange(75, 180)); else Assert.That(t, Is.InRange(110, 250));
            }
            Assert.Greater(lost[1], lost[0], "a tight line on every leap loses more big fish"); Assert.Greater(hole[1], 2 * hole[0]);
        }
    }
}
