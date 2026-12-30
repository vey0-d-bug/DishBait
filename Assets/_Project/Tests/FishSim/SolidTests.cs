using System;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    /// <summary>Steel: fish stay out of it, feel it from about a body length, and can use its openings.</summary>
    public class SolidTests
    {
        static readonly FishSpecies F = FishSpecies.SummerFlounder; const float Bed = -24;
        static float Gap(FishLab w, float3 p) => ((ISolidField)w).Sample(p).Distance;
        /// <summary>A room of thin plates, 6 by 3 m and 2.5 m high, open at the bottom, with a doorway 1.2 m wide in the wall at +x.</summary>
        static void Room(FishLab w) { float y = Bed + 1.25f; void Plate(float x, float z, float hx, float hz) => w.Wrecks.Add((new float3(x, y, z), new float3(hx, 1.25f, hz))); Plate(-3, 0, 0.02f, 1.5f); Plate(0, 1.5f, 3, 0.02f); Plate(0, -1.5f, 3, 0.02f); Plate(3, 1.05f, 0.02f, 0.45f); Plate(3, -1.05f, 0.02f, 0.45f); }

        [Test] public void FrightenedFishNeverEndUpInSteel()
        {
            var w = new FishLab(); Room(w); w.Wrecks.Add((new float3(8, Bed + 1, 0), new float3(1, 1, 3))); w.People.Add(new AnglerPresence { HeadPosition = new float3(50, 2, 0), ShadowPoint = new float3(50, 0, 0) });
            for (uint i = 0; i < 24; i++) { float a = i * 2.4f, r = 1 + i * 0.4f; var p = new float3(4 + r * math.cos(a), Bed, r * math.sin(a)); if (Gap(w, p) > 0.4f) w.Fish.Add(F, 0.5f + 0.15f * i, p, 50 + i); }
            float least = 9; int n = 0; w.Watch = true; for (int k = 0; k < 8; k++) { w.SoundLog.Post(new AcousticImpulseEvent { Time = w.Now, Origin = new float3(4 * math.sin(k), Bed + 2, 4 * math.cos(k)), FreqHzBand = new float2(30, 400), SplDb = 185, DurationSeconds = 0.1f }); w.Run(8, () => { w.Watch = false; Span<FishAgentState> all = stackalloc FishAgentState[64]; n = w.Fish.CopyAgents(all); for (int i = 0; i < n; i++) least = math.min(least, Gap(w, all[i].Position)); w.Watch = true; return false; }); }
            TestContext.WriteLine($"{n} fish, {w.Said.All.Count(s => s.Reason == TraceReason.SpookedByNoise)} flights: closest middle to steel {least:F2} m, felt no farther than {w.FarthestFelt:F2} lengths"); Assert.IsTrue(w.Heard(TraceReason.SpookedByNoise)); Assert.Greater(least, 0f); Assert.Less(w.FarthestFelt, 1.7f, "that is a map, not a side line");
        }
        [Test] public void ItSwimsInThroughADoorway()
        {
            // The bait hangs inside. From where the fish lies it can see it through the door.
            var w = new FishLab { Tide = 0.1f }; Room(w); uint id = 0; for (uint seed = 1; id == 0; seed++) { uint n = w.Fish.Add(F, 1.2f, new float3(5.5f, Bed, 0.2f), seed); var bytes = new byte[FishModule.PacketBytes]; w.Fish.Pack(n, 0, bytes); var c = FishModule.Peek(bytes); if (c.Full < 0.25f && c.Boldness > 0.5f) id = n; else w.Fish.Remove(n); }
            w.Baits.Add(new Bait { Rig = Bait.Squid(), Path = t => new float3(0.5f, Bed + 0.12f, 0.2f), Wobble = 2, Smells = true }); w.Lines[1] = new FishLab.Line { RodTip = new float3(0.5f, 2, 0) }; float least = 9; w.Run(60, () => { least = math.min(least, Gap(w, w.Look(id).Position)); return w.Heard(TraceReason.Took); });
            TestContext.WriteLine($"{w.Story()}\nclosest to steel {least:F2} m"); Assert.IsTrue(w.Heard(TraceReason.Took)); Assert.Greater(least, 0f);
        }
        [TestCase(0.6f, 0.02f)] [TestCase(2.5f, 0.02f)] [TestCase(0.6f, 0.004f)]
        public void AHookedFishCantBePulledThroughAPlate(float kg, float half)
        {
            var s = F; var w = new FishLab(); w.Wrecks.Add((new float3(2, Bed + 2, 0), new float3(half, 2, 6))); uint id = 0; for (uint seed = 1; id == 0; seed++) { uint n = w.Fish.Add(F, kg, new float3(0, Bed, 0), seed); var bytes = new byte[FishModule.PacketBytes]; w.Fish.Pack(n, 0, bytes); var c = FishModule.Peek(bytes); if (c.Full < 0.25f && c.Boldness > 0.5f) id = n; else w.Fish.Remove(n); }
            w.Baits.Add(new Bait { Rig = Bait.Squid(1, 0.1f), Path = t => new float3(-3 + 0.3f * (float)t, Bed + 0.12f, 0.2f), Wobble = 1.5f, Smells = true }); var line = w.Lines[1] = new FishLab.Line { RodTip = new float3(1, 2, 0) }; w.Run(30, () => w.Heard(TraceReason.Took)); Assert.IsTrue(w.Heard(TraceReason.Took), w.Story()); w.Lines.Clear(); w.Fish.TryGetHookedFish(1, out var body);
            // The line runs level, straight at the plate and out of the other side.
            FishToTackle last = default; float least = 9, far = -9; bool started = false; for (int i = 0; i < 240 * 15; i++) { w.Now += 1 / 240.0; float pull = i < 120 ? 0.2f : i < 180 ? 20 : 14; last = body.StepMicro(new TackleToFish { Time = w.Now, AnglerId = 1, LineTensionN = pull, HookPointForceN = pull, LineDirection = started ? math.normalizesafe(new float3(9, Bed + 0.8f, 0) - last.MouthPosition) : new float3(1, 0, 0) }, 1f / 240); started = true; if (last.Contact == HookContact.Thrown || last.Contact == HookContact.Spat) break; least = math.min(least, Gap(w, last.MouthPosition)); far = math.max(far, last.MouthPosition.x); }
            TestContext.WriteLine($"{kg} kg: {last.Contact}, mouth got to x {far:F2} (plate {half * 2000:F0} mm thick at 2.00), closest {least:F3} m, resets {w.Fish.Resets}"); Assert.AreEqual(HookContact.Hooked, last.Contact); Assert.Greater(far, 1.6f, "never reached the plate"); Assert.Less(far, 2f - half, "went into the plate"); Assert.AreEqual(0, w.Fish.Resets);
        }
    }
}
