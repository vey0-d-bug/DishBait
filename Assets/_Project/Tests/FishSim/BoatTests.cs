using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>A boat overhead, in the reef's own water. Nothing hides the boat from the fish: what counts is whether it makes it out, and whether what it sees is sudden.</summary>
    public class BoatTests
    {
        static readonly FishSpecies F = FishSpecies.SummerFlounder; public const float ClearDay = 1.1f, MurkyDay = 3.3f, Glass = 0; // ClearDay: WaterLayers.DryNtu of workstream 01, 1.5 until 30 December 2026. Glass: the test sea's own water, in which a landing test first saw flounder flee at 9 m

        /// <summary>40 different sea bass, one at a time, beside a block as big as a subway car. The rig comes past it at a distance from its side, under a boat or under nothing.</summary>
        static (int took, int spooked, float seen) DriftBass(float depth, float ntu, bool boat, float off = 1.5f, float speed = 0.3f)
        {
            var B = FishSpecies.BlackSeaBass; int took = 0, spooked = 0; float most = 0;
            for (uint i = 0; i < 40; i++)
            {
                var w = new FishLab { DepthM = depth, JerseyNtu = ntu, Tide = 0.15f }; w.Wrecks.Add((new float3(0, -depth + 1.35f, 0), new float3(1.33f, 1.38f, 7.8f))); w.Fish.Add(B, 0.4f + 0.04f * i, new float3(2.4f, -depth + 0.6f + 0.04f * i, 0), 1000 + i * 17); float x = 1.33f + off;
                w.Baits.Add(new Bait { Rig = Bait.Squid(), Path = t => new float3(x, -depth + 0.3f, -8 + speed * (float)t), Wobble = 1.2f, LineSeen = 0.15f, Smells = true }); w.Lines[1] = new FishLab.Line { RodTip = new float3(x, 2, 0) };
                void Move() { float z = -8 + speed * (float)w.Now, heave = 0.2f * math.sin((float)w.Now * 1.5f); var v = new float3(0, 0.3f * math.cos((float)w.Now * 1.5f), speed); w.Boats.Clear(); w.People.Clear(); w.Boats.Add(new BoatState { Position = new float3(x, heave, z), Velocity = v }); w.People.Add(new AnglerPresence { HeadPosition = new float3(x + 0.8f, 2.4f + heave, z), Velocity = v, ShadowPoint = new float3(x + 0.7f, 0, z + 1.3f), OnBoat = 1 }); }
                if (boat) Move(); w.Run(18 / speed, () => { if (boat) Move(); return w.Heard(TraceReason.Took); });
                if (w.Heard(TraceReason.Took)) took++; var fright = w.Said.All.Where(s => s.Reason == TraceReason.SpookedByBoat || s.Reason == TraceReason.SpookedByShadow).ToList(); if (fright.Count > 0) { spooked++; most = math.max(most, fright.Max(s => s.Signal)); }
            }
            return (took, spooked, most);
        }
        [Test] public void SeaBassBiteUnderADriftingBoat()
        {
            var cells = new List<(float depth, float ntu, bool boat)>(); foreach (float ntu in new[] { ClearDay, MurkyDay }) foreach (float depth in new[] { 12f, 15f, 20f }) foreach (bool boat in new[] { false, true }) cells.Add((depth, ntu, boat));
            var got = new (int took, int spooked, float seen)[cells.Count]; System.Threading.Tasks.Parallel.For(0, cells.Count, i => got[i] = DriftBass(cells[i].depth, cells[i].ntu, cells[i].boat));
            for (int i = 0; i < cells.Count; i += 2) { TestContext.WriteLine($"sea bass, {cells[i].ntu} NTU, {cells[i].depth} m: no boat {got[i].took,2} of 40, under a boat {got[i + 1].took,2}, frightened {got[i + 1].spooked,2} (boat up to {got[i + 1].seen:F1} times what it needs to see)"); Assert.Greater(got[i + 1].took, 20); Assert.GreaterOrEqual(got[i + 1].took, got[i].took - 2); }
        }

        /// <summary>40 different flounder, one at a time. A boat drifts over each with a squid strip straight below it, an angler standing on deck.</summary>
        static (int took, int spooked, float seen) Drift(float depth, float ntu, bool boat, float speed = 0.3f, int fish = 40)
        {
            int took = 0, spooked = 0; float most = 0;
            for (uint i = 0; i < fish; i++)
            {
                var w = new FishLab { DepthM = depth, JerseyNtu = ntu }; uint id = w.Fish.Add(F, 0.7f + 0.06f * i, default, 1000 + i * 17); float from = -7; var b = new Bait { Rig = Bait.Squid(), Path = t => new float3(from + speed * (float)t, -depth + 0.12f, 0.4f), Wobble = 1.2f, LineSeen = 0.15f, Smells = true }; w.Baits.Add(b); w.Lines[1] = new FishLab.Line { RodTip = new float3(from, 2, 0.4f) };
                void Move() { float x = from + speed * (float)w.Now, heave = 0.2f * math.sin((float)w.Now * 1.5f); var v = new float3(speed, 0.3f * math.cos((float)w.Now * 1.5f), 0); w.Boats.Clear(); w.People.Clear(); w.Boats.Add(new BoatState { Position = new float3(x, heave, 0), Velocity = v }); w.People.Add(new AnglerPresence { HeadPosition = new float3(x, 2.4f + heave, 0.8f), Velocity = v, ShadowPoint = new float3(x + 0.7f, 0, 1.3f), OnBoat = 1 }); }
                if (boat) Move(); w.Run(math.min(55, 24 / speed), () => { if (boat) Move(); return w.Heard(TraceReason.Took); });
                if (w.Heard(TraceReason.Took)) took++; var fright = w.Said.All.Where(s => s.Reason == TraceReason.SpookedByBoat || s.Reason == TraceReason.SpookedByShadow).ToList(); if (fright.Count > 0) { spooked++; most = math.max(most, fright.Max(s => s.Signal)); }
            }
            return (took, spooked, most);
        }

        /// <summary>A boat passes straight over a flounder that lies still, silently, so that only its eyes can tell it.</summary>
        static (FishLab w, uint id) Pass(float depth, float ntu, float speed, float lux = 60000)
        {
            var w = new FishLab { DepthM = depth, JerseyNtu = ntu, Lux = lux }; uint id = w.Fish.Add(F, 1.5f, default, 7); void Move() { w.Boats.Clear(); w.Boats.Add(new BoatState { Position = new float3(-20 + speed * (float)w.Now, 0, 0), Velocity = new float3(speed, 0, 0) }); } Move(); w.Run(40 / speed, () => { Move(); return false; }); return (w, id);
        }
        [Test] public void AFastBoatInShallowClearWaterFrightensAndASlowOneDoesnt()
        {
            foreach (var (depth, ntu, speed, lux, scared) in new[] { (3f, ClearDay, 5f, 60000f, true), (3f, ClearDay, 0.3f, 60000f, false), (15f, ClearDay, 5f, 60000f, false), (3f, ClearDay, 5f, 0.0001f, false) })
            {
                var (w, id) = Pass(depth, ntu, speed, lux); bool was = w.Heard(TraceReason.SpookedByBoat); TestContext.WriteLine($"{depth} m, boat at {speed} m/s, {lux} lux: {(was ? "frightened" : "calm")}{w.Story()}"); Assert.AreEqual(scared, was, $"{depth} m, {speed} m/s, {lux} lux");
            }
        }
        [Test] public void ASuddenSightMakesItLieRigidThenSlipAwayAndBury()
        {
            var w = new FishLab { DepthM = 3, JerseyNtu = ClearDay }; uint id = w.Fish.Add(F, 1.5f, default, 7); double t0 = -1; float3 at = default; float still = 0, far = 0; void Move() { w.Boats.Clear(); w.Boats.Add(new BoatState { Position = new float3(-20 + 5 * (float)w.Now, 0, 0), Velocity = new float3(5, 0, 0) }); } Move();
            w.Run(25, () => { Move(); if (t0 < 0 && w.Heard(TraceReason.SpookedByBoat)) { t0 = w.Now; at = w.Look(id).Position; } if (t0 >= 0) { float d = math.distance(at, w.Look(id).Position); if (w.Now < t0 + 1.4) still = math.max(still, d); far = math.max(far, d); } return false; });
            w.Fish.TryGetDetail(id, out var end); TestContext.WriteLine($"moved {still:F2} m in the first 1.4 s, {far:F1} m in all, then {end.Bury * 100:F0} % buried"); Assert.Greater(t0, 0); Assert.Less(still, 0.15f); Assert.That(far, Is.InRange(1f, 3f)); Assert.Greater(end.Bury, 0.9f);
        }

        [Test] public void FlounderBiteUnderADriftingBoat()
        {
            var cells = new List<(float depth, float ntu, bool boat)>(); foreach (float ntu in new[] { Glass, ClearDay, MurkyDay }) foreach (float depth in new[] { 5f, 9f, 12f, 15f, 20f }) foreach (bool boat in new[] { false, true }) cells.Add((depth, ntu, boat));
            var got = new (int took, int spooked, float seen)[cells.Count]; System.Threading.Tasks.Parallel.For(0, cells.Count, i => got[i] = Drift(cells[i].depth, cells[i].ntu, cells[i].boat));
            for (int i = 0; i < cells.Count; i += 2) TestContext.WriteLine($"{(cells[i].ntu == Glass ? "plain clear water" : cells[i].ntu == ClearDay ? "clear day" : "murky day")} {cells[i].depth,2} m: no boat {got[i].took,2} of 40, under a boat {got[i + 1].took,2}, frightened {got[i + 1].spooked,2} (boat up to {got[i + 1].seen:F1} times what it needs to see)");
            for (int i = 0; i < cells.Count; i += 2) { Assert.Greater(got[i + 1].took, 20, $"{cells[i]}"); if (cells[i].depth >= 9) Assert.GreaterOrEqual(got[i + 1].took, got[i].took - 2, $"{cells[i]}"); /* at 5 m in glass-clear water a heaving hull may cost a few bites */ }
        }
    }
}
