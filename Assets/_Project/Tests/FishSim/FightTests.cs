using System;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.FishSim
{
    public class FightTests
    {
        static readonly FishSpecies F = FishSpecies.SummerFlounder;
        static FishCore Core(FishLab w, uint id) { var bytes = new byte[FishModule.PacketBytes]; Assert.Greater(w.Fish.Pack(id, w.Player, bytes), 0); return FishModule.Peek(bytes); }
        /// <summary>A hungry fish and a bait that drifts past it, run until the fish has it in its mouth.</summary>
        static (FishLab w, uint id, FishLab.Line line, double took) Bitten(RigDescriptor rig, float kg = 1.5f, float depth = 24, float rest = 0.2f)
        {
            var w = new FishLab { DepthM = depth }; uint id = 0; for (uint seed = 1; id == 0; seed++) { uint n = w.Fish.Add(F, kg, new float3(0, -depth, 0), seed); var c = Core(w, n); if (c.Full < 0.25f && c.Boldness > 0.5f) id = n; else w.Fish.Remove(n); }
            w.Baits.Add(new Bait { Rig = rig, Path = t => new float3(-4 + 0.3f * (float)t, -depth + 0.12f, 0.3f), Wobble = 1.5f, Smells = Senses.IsFood(rig.Scent) }); var line = w.Lines[1] = new FishLab.Line { RodTip = new float3(3, 2, 0), Rest = rest };
            w.Run(60, () => w.Heard(TraceReason.Took)); Assert.IsTrue(w.Heard(TraceReason.Took), "no bite" + w.Story()); return (w, id, line, w.Now);
        }
        static string End(FishLab w) => w.Said.All.Last().Reason.ToString();

        [Test] public void ALongBaitPulledTooSoonComesBackAndWaitingHooks()
        {
            var ends = new System.Collections.Generic.Dictionary<float, HookContact>();
            foreach (float wait in new[] { 0.2f, 0.6f, 1.5f, 2.5f }) { var (w, id, line, t) = Bitten(Bait.Squid(1, 0.20f)); line.StrikeAt = t + wait; line.StrikeN = 22; w.Run(wait + 0.8); ends[wait] = line.Seen.Last(); TestContext.WriteLine($"20 cm strip, struck after {wait} s: {string.Join(" > ", line.Seen)} ({End(w)})"); }
            Assert.AreEqual(HookContact.Spat, ends[0.2f]); Assert.AreEqual(HookContact.Hooked, ends[2.5f]);
        }
        [Test] public void AHardLureIsSpatAtOnceAndSquidIsNot()
        {
            double Held(RigDescriptor rig) { var (w, id, line, t) = Bitten(rig, 1.5f, 24, 0.1f); w.Run(20, () => line.Seen.Contains(HookContact.Spat)); return w.Now - t; }
            double hard = Held(Bait.Hard()), squid = Held(Bait.Squid()); TestContext.WriteLine($"left alone, a hard lure is held {hard:F2} s and a squid strip {squid:F1} s"); Assert.That(hard, Is.InRange(0.12, 0.45)); Assert.Greater(squid, 2.5);
        }
        [Test] public void SlackThrowsAShallowHook()
        {
            HookContact After(float strike, float slack) { var (w, id, line, t) = Bitten(Bait.Squid()); line.StrikeAt = t + 0.6; line.StrikeN = strike; w.Run(1.2); Assert.AreEqual(HookContact.Hooked, line.Seen.Last(), "not hooked"); line.SlackLine = slack > 0; w.Run(slack > 0 ? slack : 6); TestContext.WriteLine($"strike {strike} N, slack for {slack} s: {line.Seen.Last()}, hold {line.Last.HookHoldIntegrity:F2}"); return line.Seen.Last(); }
            Assert.AreEqual(HookContact.Hooked, After(16, 0)); Assert.AreEqual(HookContact.Thrown, After(16, 8));
        }
        // skips: the reel is in free spool, so the next cast starts at once and nobody ever sees the old one closed.
        [TestCase(false, true)] [TestCase(true, true)] [TestCase(false, false)] [TestCase(true, false)]
        public void AResetLineFreesTheFishAndTheNextCastStartsClean(bool skips, bool hooked)
        {
            var (w, id, line, t) = Bitten(Bait.Squid()); line.StrikeAt = hooked ? t + 0.6 : 1e9; w.Run(hooked ? 2 : 0.3); Assert.AreEqual(hooked ? HookContact.Hooked : HookContact.Mouthed, line.Seen.Last()); Assert.IsTrue(w.Fish.TryGetHookedFish(1, out _)); var b = w.Baits[0]; var at = w.Look(id).Position;
            if (!skips) { b.CastOpen = false; b.InWater = false; w.Run(0.5); Assert.IsFalse(w.Fish.TryGetHookedFish(1, out _), "still on a line that is gone"); }
            double cast = w.Now; b.Cast++; b.CastOpen = b.InWater = true; line.StrikeAt = 1e9; b.Path = x => new float3(at.x + 12, -20, 3); w.Run(1 / 30.0); // the new rig lands 12 m away
            Assert.IsFalse(w.Fish.TryGetHookedFish(1, out _), "came along on the next cast"); Assert.IsFalse(w.Fish.TryTakeMouthing(out _, out _), "a fish that is off again must not be sent to another PC"); var c = Core(w, id); if (hooked) Assert.AreEqual(FishActivity.Flee, c.Activity); Assert.Greater(c.FearOf(0.12f, c.M0.Bright, 0, 1.5f, 1, w.Now), hooked ? 0.4f : 0.05f, "it remembers");
            w.Run(3); float moved = math.distance(at, w.Look(id).Position); TestContext.WriteLine($"{(hooked ? "hooked" : "mouthed")}, {(skips ? "cast again at once" : "reset first")}: swam {moved:F1} m in 3 s"); if (hooked) Assert.Greater(moved, 0.5f, "it hangs frozen"); Assert.AreEqual(0, w.Fish.Resets);
            // And that angler gets bites again, from another fish.
            uint other = 0; float3 spot = new float3(60, -w.DepthM, 0); for (uint seed = 1; other == 0; seed++) { uint n = w.Fish.Add(F, 1.5f, spot, seed); var o = Core(w, n); if (o.Full < 0.25f && o.Boldness > 0.5f) other = n; else w.Fish.Remove(n); }
            double from = w.Now; b.Path = x => new float3(56 + 0.3f * (float)(x - from), -w.DepthM + 0.12f, 0.3f); w.Run(40, () => w.Fish.TryGetHookedFish(1, out _)); Assert.IsTrue(w.Fish.TryGetHookedFish(1, out _), "no more bites for this angler"); var took = w.Said.All.Last(x => x.Reason == TraceReason.Took); Assert.AreEqual(other, took.FishId); Assert.AreEqual(b.Cast, took.CastId);
        }
        [Test] public void AFightTiresItAndItCanBeLanded()
        {
            foreach (float kg in new[] { 0.7f, 2.5f })
            {
                var (w, id, line, t) = Bitten(Bait.Squid(1, 0.1f), kg, 20); line.StrikeAt = t + 1; line.DragN = 18; line.Reel = 0.45f; double next = 0, landed = -1; float near = 99;
                w.Run(240, () => { float d = math.distance(line.RodTip, line.Last.MouthPosition); near = math.min(near, d); if (w.Now > next) { next = w.Now + 10; var c = Core(w, id); TestContext.WriteLine($"   {w.Now - t,5:F0} s  {d,5:F1} m of line, {c.Activity}, depth {-c.Pos.y:F1} m, speed {math.length(c.Vel):F2} m/s, line {line.Tension:F0} N, muscle {c.White:F2}, hold {line.Last.HookHoldIntegrity:F2}"); } if (line.Seen.Last() != HookContact.Hooked && w.Now > t + 2) return true; if (d < 2.6f) { landed = w.Now - t; return true; } return false; });
                TestContext.WriteLine($"{kg} kg: {line.Seen.Last()}, landed after {landed:F0} s, top speed {line.MaxSpeed:F1} m/s, resets {w.Fish.Resets}"); Assert.Greater(landed, 5, "never landed"); Assert.AreEqual(0, w.Fish.Resets); Assert.Less(Core(w, id).White, 0.6f, "it didn't tire"); Assert.Less(line.MaxSpeed, 9);
            }
        }
        [Test] public void AReleasedFishAvoidsTheSameBaitButNotADifferentOne()
        {
            var (w, id, line, t) = Bitten(Bait.Squid()); line.StrikeAt = t + 0.6; w.Run(3); w.Fish.Release(id, new float3(0, -10, 0), w.Now); w.Lines.Clear(); w.Baits.Clear(); w.Run(1); var c = Core(w, id); c.Fear = 0; c.White = 1;
            float Worth(RigDescriptor r, float wobble, float flash, double later) { var b = new BaitSensed { Ratio = 5, Length = r.LengthM, Bright = math.csum(r.Reflectance) / 3f, WobbleHz = wobble, Flash = flash, Velocity = new float3(0.3f, 0, 0), OffBottom = 0.1f }; var f = c; f.ScentAge = Senses.IsFood(r.Scent) ? 0 : 1000; return Mind.Value(F, f, b, new Sensed { TempC = 17, Oxygen = 7, Light = 10 }, w.Now + later, out _); }
            float same = Worth(Bait.Squid(), 1.5f, 0, 0), dayLater = Worth(Bait.Squid(), 1.5f, 0, 60 * Mind.ForgetSeconds / 20), other = Worth(Bait.Squid(1, 0.2f), 6, 0.6f, 0); TestContext.WriteLine($"worth of the same squid strip {same:F2}, long after {dayLater:F2}, of a longer, livelier, flashing one {other:F2}"); Assert.Less(same, Mind.Approach * 0.8f); Assert.Greater(dayLater, same * 1.5f); Assert.Greater(other, same * 1.5f);
        }
        [Test] public void AFishMovesBetweenPCsInTheMiddleOfAFightWithoutASeam()
        {
            // Once on one PC, once handed over right after the bite and back again in the fight. The guest's PC has its own copy of the sea.
            float3 Fight(bool move, out string log)
            {
                var (host, id, line, t) = Bitten(Bait.Squid()); var guest = new FishLab { DepthM = host.DepthM, Player = 3 }; var now = host; log = ""; Assert.IsTrue(host.Fish.TryTakeMouthing(out uint f, out uint angler)); Assert.AreEqual((id, 1u), (f, angler)); Assert.IsFalse(host.Fish.TryTakeMouthing(out _, out _)); var last = line.Last; bool shaking = false;
                void Give(FishLab a, FishLab b) { var bytes = new byte[FishModule.PacketBytes]; Assert.Greater(a.Fish.Pack(id, b.Player, bytes), 0); Assert.IsTrue(b.Fish.Unpack(bytes)); Assert.IsFalse(a.Fish.TryGetHookedFish(1, out _), "both PCs run it"); Assert.IsTrue(b.Fish.TryGetHookedFish(1, out _)); Assert.AreEqual(0, a.Fish.Pack(id, 0, bytes), "gave it away twice"); now = b; }
                for (int i = 0; i < 240 * 12; i++)
                {
                    if (move && i == 24) Give(host, guest); if (move && i == 240 * 7) Give(guest, host); Assert.IsTrue(now.Fish.TryGetHookedFish(1, out var body)); float pull = i < 120 ? 0.2f : i < 240 ? 20 : 9; shaking |= math.length(last.MouthVelocity) > 0.3f;
                    last = body.StepMicro(new TackleToFish { Time = t + i / 240.0, AnglerId = 1, LineTensionN = pull, HookPointForceN = pull, LineDirection = math.normalize(new float3(3, 2, 0) - last.MouthPosition) }, 1f / 240);
                }
                Assert.AreEqual(HookContact.Hooked, last.Contact); Assert.IsTrue(shaking); log = $"{last.MouthPosition.x} {last.MouthPosition.y} {last.MouthPosition.z}"; return last.MouthPosition;
            }
            Fight(false, out var a); Fight(true, out var b); TestContext.WriteLine($"stayed: {a}\nmoved:  {b}\npacket {FishModule.PacketBytes} bytes"); Assert.AreEqual(a, b); Assert.Less(FishModule.PacketBytes, 1200, "has to fit in one network packet");
        }
        [Test] public void OnlyWhoRunsAFishThinksForIt() { var w = new FishLab { Player = 2 }; uint id = w.Fish.Add(F, 1, new float3(0, -24, 0), 5); w.Baits.Add(new Bait { Rig = Bait.Squid(), Path = t => new float3(0, -23.9f, 0.3f) }); var p = w.Look(id); w.Run(10); Assert.AreEqual(0u, p.RunByPlayer); Assert.AreEqual(p.Position.x, w.Look(id).Position.x); Assert.IsEmpty(w.Said.All); }
        [Test] public void TwoFishDontShareOneHook()
        {
            var w = new FishLab(); for (uint i = 0; i < 12; i++) w.Fish.Add(F, 1.2f, new float3(i % 4 * 0.6f, -24, i / 4 * 0.6f), 200 + i); w.Baits.Add(new Bait { Rig = Bait.Squid(), Path = t => new float3(-3 + 0.2f * (float)t, -23.88f, 0.5f), Wobble = 1.5f }); w.Lines[1] = new FishLab.Line { RodTip = new float3(0, 2, 0) }; w.Run(40, () => { int on = 0; Span<FishAgentState> all = stackalloc FishAgentState[16]; for (int i = 0, n = w.Fish.CopyAgents(all); i < n; i++) { var c = Core(w, all[i].FishId).Contact; if (c == HookContact.Mouthed || c == HookContact.Hooked) on++; } Assert.LessOrEqual(on, 1); return false; }); Assert.IsTrue(w.Heard(TraceReason.Took));
        }
    }
}
