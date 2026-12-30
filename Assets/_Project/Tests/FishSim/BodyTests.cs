using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>Fish are solid to each other, also when a whole school wants the same bait.</summary>
    public class BodyTests
    {
        static FishCore Core(FishLab w, uint id) { var b = new byte[FishModule.PacketBytes]; w.Fish.Pack(id, 0, b); return FishModule.Peek(b); }
        /// <summary>Schools of 12 round one bait that can't be taken, so that they stay at it. Returns the share of the looks at two fish near each other in which they are more than 2 cm in each other, and the deepest.</summary>
        static (float Share, float Deepest, int Near, int Snaps) Crowd(bool solid)
        {
            int near = 0, inside = 0, snaps = 0; float deepest = 0; var key = new object(); var kind = FishSpecies.Get(12);
            System.Threading.Tasks.Parallel.For(0, 8, i =>
            {
                var w = new FishLab { DepthM = 15, Temp = 20 }; w.Fish.Solid = solid; w.Fish.Populate(kind, 12, new float2(-5, 0), 3, 2.6f, 1.8f, 4.5f, 100 + (uint)i * 31); w.Baits.Add(new Bait { Rig = Bait.Squid(1, 0.12f), Path = t => new float3(0.1f * (float)t, -6, 0), Wobble = 1.5f, CastOpen = false, LineSeen = 0.1f });
                Span<FishAgentState> all = stackalloc FishAgentState[64]; var cores = new List<FishCore>(); int n1 = 0, n2 = 0, n3 = 0; float d = 0;
                for (int k = 0; k < 160; k++)
                {
                    w.Run(0.25); if (k < 8) continue; cores.Clear(); int n = w.Fish.CopyAgents(all); for (int q = 0; q < n; q++) { cores.Add(Core(w, all[q].FishId)); if (all[q].Activity == FishActivity.Strike) n3++; }
                    for (int a = 0; a < n; a++) for (int b = a + 1; b < n; b++) { if (math.distance(cores[a].Pos, cores[b].Pos) > 0.5f) continue; n1++; float deep = Bodies.Overlap(kind, cores[a], kind, cores[b], out _); d = math.max(d, deep); if (deep > 0.02f) n2++; }
                }
                lock (key) { near += n1; inside += n2; snaps += n3; deepest = math.max(deepest, d); }
            });
            return (inside / (float)math.max(1, near), deepest, near, snaps);
        }
        [Test] public void ASchoolRoundOneBaitDoesntSwimThroughItself()
        {
            var before = Crowd(false); var now = Crowd(true); TestContext.WriteLine($"pairs within half a metre: {before.Share:P1} of {before.Near} in each other without bodies, deepest {before.Deepest * 100:F0} cm, {before.Snaps} strikes; with bodies {now.Share:P1} of {now.Near}, deepest {now.Deepest * 100:F0} cm, {now.Snaps} strikes");
            Assert.Greater(before.Share, 0.1f, "the test shows nothing"); Assert.Less(now.Share, 0.08f); Assert.Greater(now.Snaps, before.Snaps / 2);
        }
        /// <summary>A plate that stands on the sand, and a line that pulls straight through it. The sand gives way under the fish, so once in a while the head slipped through below the edge.</summary>
        [Test] public void NoFishIsPulledUnderAPlateThatStandsOnTheSand()
        {
            int under = 0, all = 0; var key = new object(); System.Threading.Tasks.Parallel.For(0, 60, k =>
            {
                float kg = 0.5f + 0.02f * (k % 20), half = k % 3 == 0 ? 0.004f : k % 3 == 1 ? 0.02f : 0.001f, z = 0.002f * (k / 20); const float Bed = -24; var F = FishSpecies.SummerFlounder; var w = new FishLab(); w.Wrecks.Add((new float3(2, Bed + 2, 0), new float3(half, 2, 6)));
                uint id = 0; for (uint seed = 1; id == 0; seed++) { uint n = w.Fish.Add(F, kg, new float3(0, Bed, z), seed + (uint)k); var c = Core(w, n); if (c.Full < 0.25f && c.Boldness > 0.5f) id = n; else w.Fish.Remove(n); }
                w.Baits.Add(new Bait { Rig = Bait.Squid(1, 0.1f), Path = t => new float3(-3 + 0.3f * (float)t, Bed + 0.12f, 0.2f), Wobble = 1.5f, Smells = true }); w.Lines[1] = new FishLab.Line { RodTip = new float3(1, 2, 0) }; w.Run(30, () => w.Heard(TraceReason.Took)); if (!w.Fish.TryGetHookedFish(1, out var body)) return; w.Lines.Clear();
                float3 way = new float3(1, 0, 0); float far = -9; for (int i = 0; i < 240 * 15; i++) { w.Now += 1 / 240.0; float pull = i < 120 ? 0.2f : i < 180 ? 20 : 14; var last = body.StepMicro(new TackleToFish { Time = w.Now, AnglerId = 1, LineTensionN = pull, HookPointForceN = pull, LineDirection = way }, 1f / 240); if (last.Contact == HookContact.Thrown || last.Contact == HookContact.Spat) break; way = math.normalizesafe(new float3(9, Bed + 0.8f, 0) - last.MouthPosition); far = math.max(far, last.MouthPosition.x); }
                lock (key) { all++; if (far > 2 - half) under++; }
            });
            TestContext.WriteLine($"{under} of {all} got to the other side"); Assert.Greater(all, 50); Assert.AreEqual(0, under);
        }
    }
}
