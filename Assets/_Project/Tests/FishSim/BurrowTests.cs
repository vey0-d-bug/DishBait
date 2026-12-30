using System;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>A hooked sea bass by a wreck: a slab of steel with a back wall, open toward the angler, 24 m down.</summary>
    public class BurrowTests
    {
        const float Bed = -24f, Edge = -1.5f;
        static FishLab Cave() { var w = new FishLab { Tide = 0.05f }; w.Wrecks.Add((new float3(0, Bed + 1.1f, 0), new float3(1.5f, 0.05f, 3f))); w.Wrecks.Add((new float3(1.45f, Bed + 0.55f, 0), new float3(0.05f, 0.55f, 3f))); return w; }

        /// <summary>A fish takes a squid strip 1 m outside the edge. The angler's stand-in line pulls with at most this many N from the moment of the strike.</summary>
        static (FishLab w, uint id, FishLab.Line line) Hook(FishSpecies kind, double strikeAfter, float drag, float reel = 1.5f)
        {
            var w = Cave(); float3 at = new float3(Edge - 1f, Bed + 0.3f, 0.2f); w.Baits.Add(new Bait { Rig = Bait.Squid(), Path = t => at, Wobble = 1.5f, LineSeen = 0.1f, Smells = true }); var line = w.Lines[1] = new FishLab.Line { RodTip = new float3(-5, 2, 0), DragN = drag, StrikeN = 25, Reel = reel }; uint id = 0;
            for (uint seed = 1; seed < 60 && id == 0; seed++) { uint f = w.Fish.Add(kind, 0.9f, at + new float3(-0.6f, kind.Flat ? -0.25f : 0.1f, 0), seed); w.Run(6, () => w.Fish.TryGetHookedFish(1, out _)); if (w.Fish.TryGetHookedFish(1, out _)) id = f; else w.Fish.Remove(f); }
            Assert.AreNotEqual(0, id, "nothing bit"); line.StrikeAt = w.Now + strikeAfter; w.Run(strikeAfter + 1, () => w.Heard(TraceReason.Hooked)); Assert.IsTrue(w.Heard(TraceReason.Hooked), "no hook-up" + w.Story()); return (w, id, line);
        }
        static bool Under(float3 p) => p.x > Edge && p.y < Bed + 1.1f && math.abs(p.z) < 3f;

        [Test] public void TheSamePlaceGivesTheSameHole()
        {
            var w = Cave(); var f = new FishCore { Pos = new float3(-3.2f, Bed + 0.4f, 0.5f), Home = new float3(-2.2f, Bed + 0.3f, -1f), Kg = 0.9f, Length = FishSpecies.BlackSeaBass.LengthFor(0.9f) }; float3 was = default;
            for (int i = 0; i < 2; i++) { var b = new Burrow(); for (int k = 0; k < 60; k++) b.Look(FishSpecies.BlackSeaBass, f, w, Bed); Assert.IsTrue(b.Found && b.Open); Assert.IsTrue(Under(b.Hole), $"{b.Hole}"); if (i == 1) Assert.AreEqual(was, b.Hole); was = b.Hole; }
            var far = new Burrow(); f.Pos.x = f.Home.x = -30; for (int k = 0; k < 60; k++) far.Look(FishSpecies.BlackSeaBass, f, w, Bed); Assert.IsFalse(far.Found, "a hole 28 m off");
        }
        [Test] public void AQuickStrikeKeepsItOutAndALateOneFindsItInItsHole()
        {
            foreach (var (after, hidden) in new[] { (0.3, false), (3.0, true) })
            {
                var (w, id, _) = Hook(FishSpecies.BlackSeaBass, after, 22); double inside = 0; w.Run(4, () => { if (Under(w.Look(id).Position)) inside += 1.0 / 60; return false; }); TestContext.WriteLine($"strike after {after} s: under the slab for {inside:F1} s of the first 4, then {w.Look(id).Position.y - Bed:F1} m off the bottom"); if (hidden) Assert.Greater(inside, 3); else Assert.Less(inside, 0.5);
            }
        }
        [Test] public void ItTiresInItsHoleAndASlackLineLetsItSwimOut()
        {
            var (w, id, _) = Hook(FishSpecies.BlackSeaBass, 3, 16); double from = w.Now; w.Run(90, () => !Under(w.Look(id).Position)); double worn = w.Now - from; Assert.IsFalse(Under(w.Look(id).Position), "never came out under a steady pull");
            var (v, id2, line) = Hook(FishSpecies.BlackSeaBass, 3, 16); from = v.Now; line.SlackLine = true; v.Run(20, () => !Under(v.Look(id2).Position)); double free = v.Now - from; TestContext.WriteLine($"out after {worn:F1} s of steady pull, after {free:F1} s of slack line"); Assert.IsFalse(Under(v.Look(id2).Position), "never came out on a slack line"); Assert.Less(free, worn); Assert.That(free, Is.InRange(1.8, 10));
        }
    }
}
