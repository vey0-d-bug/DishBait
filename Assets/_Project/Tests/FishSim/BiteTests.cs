using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    public class BiteTests
    {
        static readonly FishSpecies F = FishSpecies.SummerFlounder;
        /// <summary>A hungry fish of 1.5 kg at the origin. Seeds are searched for the wanted character, so tests don't depend on one lucky fish.</summary>
        static uint Hungry(FishLab w, float kg = 1.5f, float3 at = default, Func<FishCore, bool> like = null)
        {
            at.y = -w.DepthM; for (uint seed = 1; seed < 5000; seed++) { uint id = w.Fish.Add(F, kg, at, seed); var c = Core(w, id); if (c.Full < 0.35f && c.Boldness > 0.45f && (like == null || like(c))) return id; w.Fish.Remove(id); } throw new Exception("no such fish");
        }
        static FishCore Core(FishLab w, uint id) { var bytes = new byte[FishModule.PacketBytes]; Assert.Greater(w.Fish.Pack(id, w.Player, bytes), 0); return FishModule.Peek(bytes); }
        static Bait Drift(FishLab w, RigDescriptor rig, float z = 0.4f, float up = 0.12f, float speed = 0.3f, float from = -9) { var b = new Bait { Rig = rig, Path = t => new float3(from + speed * (float)t, -w.DepthM + up, z), Wobble = 1.2f, LineSeen = 0.15f }; w.Baits.Add(b); w.Lines[1] = new FishLab.Line { RodTip = new float3(from, 2, z) }; return b; }

        [Test] public void AFlounderSeesFollowsAndTakesADriftedSquidStrip()
        {
            var w = new FishLab(); Hungry(w); Drift(w, Bait.Squid()); w.Run(70, () => w.Heard(TraceReason.Took)); TestContext.WriteLine(w.Story()); var order = w.Said.All.Select(s => s.Reason).ToList();
            Assert.IsTrue(order.Contains(TraceReason.Took), "never took it"); Assert.Less(order.IndexOf(TraceReason.Detected), order.IndexOf(TraceReason.Approached)); Assert.Less(order.IndexOf(TraceReason.Approached), order.IndexOf(TraceReason.Took)); foreach (var s in w.Said.All.Where(s => s.Reason == TraceReason.Detected || s.Reason == TraceReason.Took)) Assert.Greater(s.Signal, s.Threshold);
        }

        /// <summary>An angler lifts the bait and lets it lie. The fish that saw it move keeps that in mind for a while, so more of them take it than one that never moved, and a pause of half a minute costs bites.</summary>
        [Test] public void AFishRemembersThatTheBaitMoved()
        {
            int Took(Func<double, float> x)
            {
                var took = new int[24]; System.Threading.Tasks.Parallel.For(0, took.Length, i => { var w = new FishLab { Tide = 0.05f }; w.Fish.Add(F, 0.8f + 0.06f * i, default, 3000 + (uint)i * 17); w.Baits.Add(new Bait { Rig = Bait.Squid(), Path = t => new float3(x(t), -w.DepthM + 0.05f, 0.4f), LineSeen = 0.15f }); w.Lines[1] = new FishLab.Line { RodTip = new float3(3, 2, 0.4f) }; w.Run(60, () => w.Heard(TraceReason.Took)); took[i] = w.Heard(TraceReason.Took) ? 1 : 0; }); return took.Sum();
            }
            float Hops(double t, double every) { double k = Math.Floor(t / every), u = Math.Min(1, (t - k * every) / 0.8); return 3f - 0.25f * (float)(k + u); } // 25 cm in 0.8 s, then it lies still
            int still = Took(t => 3f), often = Took(t => Hops(t, 6)), seldom = Took(t => Hops(t, 30)); TestContext.WriteLine($"of 24: lying still {still}, hopped every 6 s {often}, every 30 s {seldom}"); Assert.Greater(often, still + 3); Assert.Less(seldom, often);
        }

        [Test] public void ABaitBehindAWreckCantBeSeenButCanBeSmelled()
        {
            // The bait hangs still 6 m up-current, behind a wreck too tall and wide to look over. The first fish has the scent switched off.
            foreach (bool smells in new[] { false, true })
            {
                var w = new FishLab { Tide = 0.4f }; uint id = Hungry(w, 1.5f, new float3(4, 0, 0)); w.Wrecks.Add((new float3(-1, -w.DepthM + 1.5f, 0), new float3(0.6f, 1.6f, 2.5f)));
                w.Baits.Add(new Bait { Rig = Bait.Squid(), Path = t => new float3(-3, -w.DepthM + 0.15f, 0.3f), Smells = smells, LineSeen = 0.1f }); w.Lines[1] = new FishLab.Line { RodTip = new float3(-3, 2, 0) };
                bool sawThrough = false, inSteel = false; w.Run(240, () => { var a = w.Look(id); if (w.Said.All.Any(s => s.Reason == TraceReason.Detected && s.Sense == SenseChannel.Sight) && w.Blocked(a.Position + new float3(0, .05f, 0), w.Baits[0].At(w.Now))) sawThrough = w.Said.All.Any(s => s.Reason == TraceReason.Detected && s.Sense == SenseChannel.Sight && s.Time > w.Now - 0.02); foreach (var k in w.Wrecks) inSteel |= math.abs(a.Position.x - k.Centre.x) < k.Half.x && math.abs(a.Position.z - k.Centre.z) < k.Half.z; return w.Heard(TraceReason.Took); });
                TestContext.WriteLine((smells ? "with scent" : "without scent") + w.Story()); Assert.IsFalse(sawThrough, "saw it through the wreck"); Assert.IsFalse(inSteel, "swam through the wreck"); bool nose = w.Said.All.Any(s => s.Sense == SenseChannel.Smell && s.Reason == TraceReason.Detected);
                Assert.AreEqual(smells, nose); if (smells) { Assert.IsTrue(w.Heard(TraceReason.Took), "never found it by smell"); Assert.Less(w.Said.All.First(s => s.Sense == SenseChannel.Smell).Time, w.Said.All.First(s => s.Reason == TraceReason.Took).Time); }
            }
        }

        [Test] public void TheSameSeaGivesTheSameStory()
        {
            string Tale() { var w = new FishLab(); w.Fish.Populate(F, 20, default, 15, 1.2f, 0.4f, 6, 9); Drift(w, Bait.Squid()).Smells = true; w.Run(60); return w.Story() + w.Look(1).Position.x; } var a = Tale(); Assert.AreEqual(a, Tale()); Assert.IsTrue(a.Contains("fish"));
        }

        [Test] public void NoFishBitesInPitchDarkStillWaterWithNoScent()
        {
            var w = new FishLab { Lux = 0, Tide = 0 }; for (uint i = 0; i < 60; i++) w.Fish.Add(F, 1.2f, new float3(i % 10 - 5, 0, i / 10 - 3), 100 + i); w.Baits.Add(new Bait { Rig = Bait.Hard(), Path = t => new float3(0.3f, -w.DepthM + 2f, 0.2f) }); w.Run(120); Assert.IsFalse(w.Heard(TraceReason.Took), w.Story()); Assert.IsFalse(w.Heard(TraceReason.Approached), w.Story());
        }

        static (int took, Dictionary<TraceReason, int> no) Crowd(Action<FishLab, Bait> change, RigDescriptor rig, float up = 0.12f, float speed = 0.3f, int fish = 40, double seconds = 55)
        {
            int took = 0; var no = new Dictionary<TraceReason, int>(); // one fish at a time, so that they don't race each other to the bait
            for (uint i = 0; i < fish; i++) { var w = new FishLab(); w.Fish.Add(F, 0.7f + 0.06f * i, new float3(0, 0, 0), 1000 + i * 17); var b = Drift(w, rig, 0.4f, up, speed, speed > 0.6f ? -12 : -7); b.Smells = rig.Scent != CompoundProfile.None; change?.Invoke(w, b); w.Run(math.min(seconds, 24 / speed), () => w.Heard(TraceReason.Took)); if (w.Heard(TraceReason.Took)) took++; else foreach (var s in w.Said.All) if ((int)s.Reason >= 20) { no.TryGetValue(s.Reason, out int n); no[s.Reason] = n + 1; } }
            return (took, no);
        }
        static string Show((int took, Dictionary<TraceReason, int> no) r) => $"{r.took,2} of 40 took it. Against: " + string.Join(", ", r.no.OrderByDescending(k => k.Value).Select(k => k.Key + " " + k.Value));

        [Test] public void PresentationDecides()
        {
            var rows = new (string name, Func<(int, Dictionary<TraceReason, int>)> run)[] {
                ("squid strip drifted on the bottom", () => Crowd(null, Bait.Squid())), ("the same, 3 m off the bottom", () => Crowd(null, Bait.Squid(), 3f)), ("the same, reeled in at 1.6 m/s", () => Crowd(null, Bait.Squid(), 0.12f, 1.6f)), ("a bait as long as 35 cm", () => Crowd(null, Bait.Squid(1, 0.35f))),
                ("thick, easily seen line", () => Crowd((w, b) => { b.LineSeen = 1; b.Rig.LeaderDiameterMm = 1.2f; }, Bait.Squid())), ("hard lure, no smell", () => Crowd(null, Bait.Hard())), ("6 degree water", () => Crowd((w, b) => w.Temp = 6, Bait.Squid())), ("murk, slow drift, scent washed out", () => Crowd((w, b) => { w.Murk = 6; b.Smells = false; }, Bait.Squid(), 0.12f, 0.08f, 40, 100)), ("murk, slow drift, bait that smells", () => Crowd((w, b) => { w.Murk = 6; b.Smells = true; }, Bait.Squid(), 0.12f, 0.08f, 40, 100)),
                ("1 m off the bottom", () => Crowd(null, Bait.Squid(), 1f)), ("water with little oxygen", () => Crowd((w, b) => w.Oxygen = 2.6f, Bait.Squid())) };
            var got = new (int took, Dictionary<TraceReason, int> no)[rows.Length]; System.Threading.Tasks.Parallel.For(0, rows.Length, i => got[i] = rows[i].run()); for (int i = 0; i < rows.Length; i++) TestContext.WriteLine($"{rows[i].name,-36} {Show(got[i])}");
            Assert.Greater(got[0].took, 12, "hardly anything takes a good bait"); Assert.Less(got[0].took, 38, "everything bites"); for (int i = 1; i <= 7; i++) Assert.Less(got[i].took, got[0].took, rows[i].name); Assert.LessOrEqual(got[2].took, 4, "a fast reeled bait should be left alone"); Assert.IsTrue(got[2].no.ContainsKey(TraceReason.TooFast)); Assert.IsTrue(got[1].no.ContainsKey(TraceReason.OffBottom)); Assert.IsTrue(got[3].no.ContainsKey(TraceReason.TooLarge)); Assert.Greater(got[8].took, got[7].took, "scent should help in murk"); Assert.That(got[9].took, Is.InRange(got[1].took, got[0].took)); Assert.Less(got[10].took, got[0].took / 2); Assert.IsTrue(got[10].no.ContainsKey(TraceReason.LowOxygen));
        }

        [Test] public void ANoisyBoatScaresAndQuietOneDoesnt()
        {
            foreach (var (db, flee) in new[] { (185f, true), (120f, false) }) { var w = new FishLab { DepthM = 6 }; uint id = Hungry(w); w.People.Add(new AnglerPresence { HeadPosition = new float3(50, 2, 0), ShadowPoint = new float3(50, 0, 0) }); w.Run(3); for (int i = 0; i < 3; i++) { w.SoundLog.Post(new AcousticImpulseEvent { Time = w.Now, Origin = new float3(3, -0.5f, 0), FreqHzBand = new float2(30, 400), SplDb = db, DurationSeconds = 0.1f, Type = ImpulseType.HullBang }); w.Run(0.5); } w.Run(4); TestContext.WriteLine($"{db} dB: {20 * math.log10(Senses.Hearing(F, w.SoundLog.All[0], math.length(w.SoundLog.All[0].Origin - new float3(0, -6, 0)), 3)):F0} dB over its threshold, moved {math.distance(w.Look(id).Position, new float3(0, -w.DepthM, 0)):F1} m{w.Story()}"); Assert.AreEqual(flee, w.Heard(TraceReason.SpookedByNoise)); }
        }

        [Test] public void AWorldSwapForgetsEverything() { var w = new FishLab(); Hungry(w); Drift(w, Bait.Squid()); w.Run(20); w.World = 2; w.Run(0.1); Assert.AreEqual(0, w.Fish.Count); uint id = w.Fish.Add(F, 1, new float3(0, 0, 0), 4); Assert.AreEqual(1, id); w.Run(5); }

        [Test] public void WhoSoundsCameFromIsNeverRead() { string dir = System.IO.Path.GetDirectoryName(Here()) + "/../../Scripts/FishSim"; foreach (var file in System.IO.Directory.GetFiles(dir, "*.cs")) { string s = System.IO.File.ReadAllText(file); foreach (var bad in new[] { ".Source", "SourceTag", "ImpulseType", "AnglerSeat", "AnglerPose", "BoatMooring", "System.Random", "AnglerControlInput" }) Assert.IsFalse(s.Contains(bad), $"{file} reads {bad}"); } }
        static string Here([System.Runtime.CompilerServices.CallerFilePath] string p = "") => p;
    }
}
