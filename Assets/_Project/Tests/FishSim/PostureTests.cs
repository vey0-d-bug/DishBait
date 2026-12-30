using System;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>How a fish holds itself while it takes a bait and chews.</summary>
    public class PostureTests
    {
        [TestCase(FishSpecies.SummerFlounderId)] [TestCase(FishSpecies.BlackSeaBassId)] [TestCase(FishSpecies.SmoothDogfishId)] [TestCase(FishSpecies.ClearnoseSkateId)] [TestCase(FishSpecies.BluefishId)]
        public void AFishThatChewsDoesNotStandOnItsHead(ushort id)
        {
            var kind = FishSpecies.Get(id); int took = 0; float before = 0, worst = 0, deepest = 0; var steep = new System.Collections.Generic.List<float>();
            for (uint seed = 1; seed < 60 && took < 8; seed++)
            {
                float bait = kind.School > 0 ? -6 : -13.95f; var w = new FishLab { DepthM = 14, Tide = 0.12f, Temp = kind.TempOpt }; uint fish = w.Fish.Add(kind, 1.3f, new float3(-1.5f, kind.School > 0 ? -6 : -13.9f, 0), seed);
                w.Baits.Add(new Bait { Rig = Bait.Squid(), Path = t => new float3(0.1f * (float)t, bait, 0), Wobble = 1.5f, Smells = true }); w.Lines[1] = new FishLab.Line { RodTip = new float3(8, 2, 0), Rest = 0.2f };
                FishAgentState Me() { var s = new FishAgentState[4]; int n = w.Fish.CopyAgents(s); return s.Take(n).First(a => a.FishId == fish); } float Down(FishAgentState a) => (float)(Math.Asin(math.clamp(-new float3x3(a.Rotation).c2.y, -1f, 1f)) * 180 / Math.PI);
                w.Run(40, () => { if (w.Heard(TraceReason.Took)) return true; before = math.max(before, Down(Me())); return false; }); if (!w.Heard(TraceReason.Took)) continue; took++; float most = -90;
                w.Run(6, () => { if (w.Lines[1].Last.Contact != HookContact.Mouthed && w.Lines[1].Last.FishId != 0) return true; var a = Me(); most = math.max(most, Down(a)); var nose = a.Position + new float3x3(a.Rotation).c2 * (kind.NoseAt * a.LengthM); deepest = math.max(deepest, -14 - nose.y); return false; }); steep.Add(most); worst = math.max(worst, most);
            }
            TestContext.WriteLine($"{kind.Name}: {took} bites, steepest nose-down while chewing {string.Join(" ", steep.Select(x => x.ToString("F0")))} degrees, before the bite {before:F0}; nose up to {deepest * 100:F0} cm under the sand"); Assert.GreaterOrEqual(took, 4); Assert.Less(worst, kind.Flat ? 25f : 45f); Assert.Less(deepest, 0.06f);
        }

        [TestCase(FishSpecies.SummerFlounderId)] [TestCase(FishSpecies.BlackSeaBassId)] [TestCase(FishSpecies.SmoothDogfishId)] [TestCase(FishSpecies.ClearnoseSkateId)]
        public void AFishThatTurnsRoundGoesSideways(ushort id)
        {
            var kind = FishSpecies.Get(id); var w = new FishLab { DepthM = 14, Temp = kind.TempOpt }; float steepest = 0; int turns = 0; w.Fish.Populate(kind, 12, default, 6, 1.4f, 0.6f, 4f, 5); var was = new System.Collections.Generic.Dictionary<uint, float3>(); int t = 0;
            for (int k = 0; k < 6; k++) { float at = 20 * k; w.Baits.Add(new Bait { Angler = (uint)k + 1, Rig = Bait.Hard((uint)k + 1), Path = q => new float3(5 * (float)Math.Sin(q * 0.4 + at), -13.7f, 5 * (float)Math.Cos(q * 0.3 + at)), Wobble = 3, Flash = 0.2f, CastOpen = false }); }
            w.Run(180, () => { if (++t % 30 != 0) return false; var s = new FishAgentState[32]; int n = w.Fish.CopyAgents(s); foreach (var a in s.Take(n)) { var f = new float3x3(a.Rotation).c2; steepest = math.max(steepest, math.abs((float)(Math.Asin(math.clamp(f.y, -1f, 1f)) * 180 / Math.PI))); if (was.TryGetValue(a.FishId, out var old) && f.x * old.x + f.z * old.z < 0) turns++; if (t % 120 == 0) was[a.FishId] = f; } return false; });
            TestContext.WriteLine($"{kind.Name}: {turns} times turned round, steepest {steepest:F0} degrees"); Assert.Greater(turns, 5); Assert.Less(steepest, kind.Flat ? 32f : 52f);
        }

        [TestCase(FishSpecies.SummerFlounderId)] [TestCase(FishSpecies.ClearnoseSkateId)]
        public void NoFishLiesThroughScrap(ushort id)
        {
            var kind = FishSpecies.Get(id); int[] on = new int[2], all = new int[2]; float slowest = 0;
            for (int with = 0; with < 2; with++)
            {
                var w = new FishLab { DepthM = 14, Temp = kind.TempOpt }; var r = new System.Random(4); var scrap = Enumerable.Range(0, 60).Select(_ => new float3((float)r.NextDouble() * 24 - 12, (float)r.NextDouble() * 24 - 12, 0.2f + 0.25f * (float)r.NextDouble())).ToArray(); if (with == 1) w.Fish.SetClutter(scrap);
                w.Fish.Populate(kind, 40, default, 12, 1.4f, 0.6f, 4f, 9); int t = 0; bool Through(FishAgentState a) { var f = new float3x3(a.Rotation).c2; return scrap.Any(c => Enumerable.Range(-4, 9).Any(k => math.distance(a.Position.xz + f.xz * (0.1f * k * a.LengthM), new float2(c.x, c.y)) < c.z)); }
                w.Run(400, () => { if (++t % 120 != 0 || t < 1800) return false; var s = new FishAgentState[64]; int n = w.Fish.CopyAgents(s); foreach (var a in s.Take(n)) if (math.length(a.Velocity) < 0.02f) { all[with]++; if (Through(a)) on[with]++; } return false; });
            }
            {   // one that is put down on a piece leaves it
                var w = new FishLab { DepthM = 14, Temp = kind.TempOpt }; w.Fish.SetClutter(new[] { new float3(0, 0, 0.35f) }); for (uint k = 0; k < 8; k++) { uint fish = w.Fish.Add(kind, 1.4f, new float3(0.1f, -14, 0.05f), 40 + k); double t0 = w.Now; w.Run(60, () => { var s = new FishAgentState[8]; int n = w.Fish.CopyAgents(s); return math.length(s.Take(n).First(a => a.FishId == fish).Position.xz) > 0.35f + 0.15f; }); slowest = math.max(slowest, (float)(w.Now - t0)); w.Fish.Remove(fish); }
            }
            TestContext.WriteLine($"{kind.Name}: lying through a piece {on[0]} of {all[0]} looks without the list, {on[1]} of {all[1]} with it; off a piece within {slowest:F0} s"); Assert.Greater(on[0], 10); Assert.LessOrEqual(on[1], all[1] / 200); Assert.Less(slowest, 30f);
        }
    }
}
