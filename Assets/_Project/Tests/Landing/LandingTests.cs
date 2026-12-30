using System;
using System.Linq;
using Leviathan.Contracts;
using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Tackle;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tests.Landing
{
    /// <summary>The whole way from the bite to the boat, with the real rod and the real fish.</summary>
    [Parallelizable(ParallelScope.Self | ParallelScope.Children)]
    public sealed class LandingTests
    {
        static string Tell(LandingSea s) => string.Join(" ", s.Told) + s.Lab.Story();
        static LandingSea Beside(float kg = 1.4f, float heave = 0, uint player = 0)
        {
            var s = new LandingSea { Heave = heave, Roll = heave * 20 }; s.Lab.Player = player; s.Seat.Player = player; return s;
        }

        [TestCase(0.6f, 0f)] [TestCase(1.4f, 0f)] [TestCase(3f, 0f)] [TestCase(0.6f, 0.35f)] [TestCase(1.4f, 0.35f)] [TestCase(3f, 0.35f)]
        public void A_mate_nets_what_the_angler_leads_on_a_still_and_a_rocking_boat(float kg, float heave)
        {
            using var s = Beside(kg, heave); uint id = s.Hook(kg); Assert.IsTrue(s.On, Tell(s)); s.BringUp(); Assert.IsTrue(s.On, Tell(s)); Assert.AreEqual(0, s.Caught.Count, "nothing lands without a net"); s.Net.Mate(1, true);
            s.Run(150, () => s.Caught.Count > 0 || !s.On, s.Lead); if (s.Caught.Count == 0) s.Run(0.05); Console.WriteLine($"{kg} kg, heave {heave}: {s.Now:F0} s, caught {s.Caught.Count}, {string.Join(" ", s.Told)}");
            Assert.AreEqual(0, s.Fish.Resets); if (s.Caught.Count == 0) { Assert.IsTrue(s.Told.Contains(LandingEvent.Lost), "neither landed nor lost after 150 s\n" + Tell(s)); Assert.IsTrue(s.Rod.State == RigState.Lost || s.Lab.Said.All.Any(t => t.Reason == TraceReason.HookThrown), "lost without a reason"); return; }
            var c = s.Caught[0]; Assert.AreEqual(id, c.FishId); Assert.AreEqual(kg, c.Kg, 1e-4f); Assert.AreEqual(0, s.Fish.Count, "it left the water"); Assert.IsFalse(s.Rod.CastOpen); s.Run(1); Assert.IsFalse(s.Rod.HasFish); Assert.AreEqual(1, s.Told.Count(e => e == LandingEvent.Landed)); Assert.IsFalse(s.Told.Contains(LandingEvent.Lost));
        }

        /// <summary>Scripted hands on mouse and buttons, through the same NetHands the game uses. The hands see only where fish and hoop are.</summary>
        static void Player(LandingSea s, bool pad, bool lift = true)
        {
            var f = s.Look(); bool ready = s.Net.TryGetNet(1, out var n); float3 to = f.Middle + f.Velocity * 0.25f - s.Feet; bool near = to.z > 0.2f && to.z < 2.9f && math.abs(to.x) < 1.8f && f.Middle.y > -1.4f; bool hold = near && (!f.Running || s.Want.Held) || f.Hold.Any;
            float2 off = new float2(math.dot(to, s.Right) - s.Hands.Now.Side, math.dot(to, s.Ahead) - s.Hands.Now.Out); bool over = ready && math.length((f.Middle - n.Hoop).xz) < 0.2f && math.min(f.Mouth.y, f.Middle.y) > n.Hoop.y; if (over) lifting = 0.8; lifting -= 1.0 / 60;
            var b = new NetButtons { Net = hold, Lift = lift && (lifting > 0 || f.Hold.Any) ? 1 : 0 }; if (pad) b.Stick = math.clamp(off * 6f, -1f, 1f); else b.Mouse = math.clamp(off / NetHands.MetresPerPixel * 0.3f, -40f, 40f); s.Want = s.Hands.Read(b, 1f / 60); s.Lead();
        }
        [ThreadStatic] static double lifting;

        [TestCase(false)] [TestCase(true)]
        public void A_player_can_land_a_fish_with_one_hand_on_the_rod(bool pad)
        {
            using var s = Beside(); lifting = 0; s.Hook(); s.BringUp(); Assert.IsTrue(s.On, Tell(s)); s.Run(150, () => s.Caught.Count > 0 || !s.On, () => Player(s, pad)); Console.WriteLine($"pad {pad}: {s.Now:F0} s, {string.Join(" ", s.Told)}"); Assert.AreEqual(1, s.Caught.Count, Tell(s));
        }

        /// <summary>A fish that lies flat across the hoop goes in with all its parts at nearly the same moment. The net once took that for a miss and threw it out through the mesh, 20 cm in one step, which snapped a sound line.</summary>
        [Test] public void The_net_never_throws_a_fish_or_snaps_a_sound_line() => NeverThrown(Enumerable.Range(0, 12).ToArray());
        /// <summary>Slightly other fish on slightly other waves. In each of these a fish that lay folded in the bag once jumped 13 cm or more, because the mesh put it right all at once or threw it about as hard as steel.</summary>
        [Test] public void A_fish_that_lies_folded_in_the_bag_is_not_thrown_about() => NeverThrown(new[] { 46, 47, 102, 175, 179, 213, 215, 262 });
        static void NeverThrown(int[] fights)
        {
            var said = new string[fights.Length]; System.Threading.Tasks.Parallel.For(0, fights.Length, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, k =>
            {
                int i = fights[k] % 12, other = fights[k] / 12; using var s = Beside(1, 0.35f); s.Period = 3.5f + i % 4 * 0.5f + 0.013f * other; lifting = 0; bool snapped = false; s.Rod.Raised += (_, e) => snapped |= e == TackleEvent.RigLost; s.Hook(new[] { 0.9f, 1.4f, 2.3f }[i / 4] * (1 + 0.004f * other), i % 2 == 0, i / 4 == 0 ? FishSpecies.BlackSeaBass : FishSpecies.SummerFlounder); if (!s.On) return; s.BringUp();
                float worst = 0; float3 was = s.Look().Mouth; s.Run(120, () => s.Caught.Count > 0 || !s.On, () => { Player(s, false); var now = s.Look().Mouth; if (s.On && s.Look().Touched | s.Look().Hold.Any) worst = math.max(worst, math.distance(now, was)); was = now; }); if (snapped || worst > 0.12f) said[k] = $"fight {fights[k]}: {(snapped ? "the line snapped, " : "")}{worst:F2} m in a sixtieth of a second";
            });
            Assert.IsEmpty(string.Join("\n", said.Where(x => x != null)));
        }

        [Test] public void Without_the_net_no_fish_is_ever_landed()
        {
            using var s = Beside(); s.Hook(); s.BringUp(); s.Run(40, () => !s.On, s.Lead); Assert.AreEqual(0, s.Caught.Count); Assert.IsFalse(s.Told.Contains(LandingEvent.NetOut));
        }

        [Test] public void A_tired_fish_that_sees_the_boat_runs_once_more_and_a_blind_one_does_not()
        {
            float Speed()
            {
                using var s = Beside(); s.Hook(); s.Run(120, () => !s.On || s.Told.Contains(LandingEvent.LastRun), s.Fight); // a small fish has one, often before it is beside the boat
                Assert.IsTrue(s.On && s.Told.Contains(LandingEvent.LastRun), Tell(s)); Assert.IsTrue(s.Lab.Heard(TraceReason.SpookedByBoat) || s.Lab.Heard(TraceReason.SpookedByShadow)); float fast = 0; bool ran = false; s.Run(3, () => !s.On, () => { s.Lead(); fast = math.max(fast, math.length(s.Look().Velocity)); ran |= s.Look().Running; }); Assert.IsTrue(ran); return fast;
            }
            Assert.Greater(Speed(), 0.8f);
            using var dark = Beside(); dark.Hook(); dark.Lab.Lux = 0.0001f; dark.BringUp(); dark.Run(30, () => !dark.On, dark.Lead); Assert.IsFalse(dark.Told.Contains(LandingEvent.LastRun), "nothing to see in the dark: " + Tell(dark));
        }

        [Test] public void The_net_put_down_with_a_fish_in_it_gives_the_fish_back_to_the_line()
        {
            using var s = Beside(); s.Hook(); s.BringUp(); s.Net.Mate(1, true); s.Run(150, () => s.Told.Contains(LandingEvent.InTheBag) || !s.On, s.Lead); Assert.IsTrue(s.On, Tell(s)); s.Net.Mate(1, false); s.Run(0.1); Assert.IsTrue(s.Told.Contains(LandingEvent.SlippedOut)); Assert.IsFalse(s.Look().Hold.Any); s.Run(2, () => !s.On, s.Lead); Assert.AreEqual(0, s.Caught.Count);
        }

        [Test] public void A_line_reset_beside_the_boat_loses_the_fish_and_never_lands_it()
        {
            using var s = Beside(); uint id = s.Hook(); s.BringUp(); s.Net.Mate(1, true); s.Rod.ResetLine(); s.Run(5, null, () => { }); Assert.IsTrue(s.Told.Contains(LandingEvent.Lost), Tell(s)); Assert.AreEqual(0, s.Caught.Count); Assert.AreEqual(1, s.Fish.Count); Assert.IsFalse(s.Fish.TryGetHookedFish(1, out _)); Assert.AreEqual(id, s.Lab.Look(id).FishId);
        }

        /// <summary>24 fights on a rocking boat, sizes and swells mixed, with a mate at the net. Netting has to work as a rule and must not be certain.</summary>
        [Test] public void Most_fish_come_aboard_with_patient_hands()
        {
            var sizes = new[] { 0.6f, 1f, 1.4f, 2.2f, 3f, 4f }; var swells = new[] { 3.5f, 4f, 5f, 6f }; int landed = 0, lost = 0, open = 0; float fastest = 0, longest = 0; var said = new string[24];
            System.Threading.Tasks.Parallel.For(0, 24, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
            {
                using var s = Beside(1, 0.35f); s.Period = swells[i % 4]; s.Hook(sizes[i / 4], i % 2 == 0); if (!s.On) { said[i] = "no hook-up"; return; } s.BringUp(); double up = s.Now; s.Net.Mate(1, true); float hung = 0;
                s.Run(120, () => s.Caught.Count > 0 || !s.On, () => { s.Lead(); if (!s.Net.TryGetNet(1, out var v)) return; float3 deck = s.Lab.Boats[0].Velocity; lock (said) fastest = math.max(fastest, math.length(v.Velocity - deck)); hung = s.Look().Hold.Any && v.Hoop.y > 0.3f ? hung + 1f / 60 : 0; lock (said) longest = math.max(longest, hung); }); s.Run(0.05);
                if (s.Caught.Count > 0) System.Threading.Interlocked.Increment(ref landed); else if (!s.On) System.Threading.Interlocked.Increment(ref lost); else System.Threading.Interlocked.Increment(ref open); said[i] = $"{sizes[i / 4]} kg, {(i % 2 == 0 ? "lip" : "deep")}, swell {swells[i % 4]} s: {(s.Caught.Count > 0 ? "landed" : s.On ? "still on" : "lost")} after {s.Now - up:F0} s at the boat, runs {s.Told.Count(e => e == LandingEvent.LastRun)}";
            });
            Console.WriteLine($"landed {landed}, lost {lost}, still on {open}; net at most {fastest:F1} m/s past the deck; longest a fish hung in a raised net {longest:F1} s\n" + string.Join("\n", said)); Assert.GreaterOrEqual(landed, 16); Assert.Less(fastest, 3.5f); Assert.Less(longest, 5f, "it comes aboard or falls out");
        }

        /// <summary>The same fish, handled badly: hauled up on a locked drag without a net, or the net swept at it. A swept net costs the fish mostly because it never goes in; the hook comes out of a lip in about 1 fight in 4 (6 of 19 here), so that needs many fights to tell.</summary>
        [TestCase("haul", 6, 2)] [TestCase("stab", 24, 2)] public void Bad_handling_loses_fish(string how, int fights, int least)
        {
            var sizes = new[] { 0.6f, 1.4f, 3f }; var swells = new[] { 3.5f, 5f, 4f, 6f, 3.25f, 4.5f, 5.5f, 3.75f }; int landed = 0, lost = 0; var said = new string[fights];
            System.Threading.Tasks.Parallel.For(0, fights, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, i =>
            {
                using var s = Beside(1, 0.35f); s.Period = swells[i / 6 * 2 + i % 2]; s.Hook(sizes[i % 6 / 2], true); if (how == "haul") s.Rod.Assist &= ~TackleAssist.StopForNet; s.BringUp(); double up = s.Now; // with the help on, the reel won't haul a fish out of the water
                s.Run(120, () => s.Caught.Count > 0 || !s.On, () =>
                {
                    s.Lead(); if (how == "haul") { s.Drag = 1; s.Crank = 70; s.Raise = 80; }
                    if (how == "stab") { var f = s.Look(); float beat = (float)(s.Now % 1.2); s.HasNet = true; s.Want = new NetInput { Held = true, Side = math.clamp(math.dot(f.Mouth - s.Feet, s.Right) + (beat < 0.6f ? 0.6f : -0.6f), -1.4f, 1.4f), Out = math.clamp(math.dot(f.Mouth - s.Feet, s.Ahead), 0.6f, 2.3f), Lift = 0.45f }; }
                });
                if (s.Caught.Count > 0) System.Threading.Interlocked.Increment(ref landed); else if (!s.On && s.Now - up > 1) System.Threading.Interlocked.Increment(ref lost); said[i] = $"  bad {how} {sizes[i % 6 / 2]} kg {(s.Caught.Count > 0 ? "landed" : s.On ? "still on" : "lost")} after {s.Now - up:F0} s";
            });
            Console.WriteLine($"landed {landed} lost {lost} handled badly: {how}\n" + string.Join("\n", said)); Assert.AreEqual(0, landed, "a fish handled like this never comes aboard"); Assert.GreaterOrEqual(lost, least);
        }

        [TestCase(false)] [TestCase(true)] public void A_fish_in_the_bag_stays_there_when_the_line_goes(bool recast)
        {
            // This is about what comes after the bag. In a 4 s swell this very fish gets off before it: about 1 in 24 does.
            using var s = Beside(1.4f, 0.35f); s.Period = 5; uint id = s.Hook(); s.BringUp(); s.Net.Mate(1, true); s.Run(150, () => s.Told.Contains(LandingEvent.InTheBag) || !s.On, s.Lead); Assert.IsTrue(s.On, Tell(s));
            s.Rod.ResetLine(); if (recast) { s.Raise = 20; s.FreeSpool = true; } s.Run(0.1); Assert.IsFalse(s.Fish.TryGetHookedFish(1, out _), "the rod has nothing on"); Assert.IsTrue(s.On, "the net has"); if (recast) Assert.IsTrue(s.Rod.State != RigState.AtRod);
            s.Run(5, () => s.Caught.Count > 0); Assert.AreEqual(1, s.Caught.Count, Tell(s)); Assert.AreEqual(id, s.Caught[0].FishId); Assert.AreEqual(0, s.Fish.Count); if (recast) Assert.IsTrue(s.Rod.State != RigState.AtRod, "landing it doesn't pull in the next cast");
        }
        [Test] public void A_fish_whose_line_is_gone_swims_off_when_the_net_is_dropped()
        {
            using var s = Beside(); s.Hook(); s.BringUp(); s.Net.Mate(1, true); s.Run(150, () => s.Told.Contains(LandingEvent.InTheBag) || !s.On, s.Lead); s.Rod.ResetLine(); s.Run(0.05); s.Net.Mate(1, false); s.Run(1); Assert.IsFalse(s.On); Assert.AreEqual(0, s.Caught.Count); Assert.AreEqual(1, s.Told.Count(e => e == LandingEvent.Lost));
        }

        [Test] public void The_hoop_stays_out_of_the_boat_and_still_lands_fish()
        {
            using var s = Beside(1.4f, 0.35f); s.ToTheSide(); s.Hook(); s.BringUp(); Assert.IsTrue(s.On, Tell(s)); s.Net.Mate(1, true); float deepest = 0;
            var nets = new LandingNetState[1];
            void Check() { if (s.Net.CopyNets(new Span<LandingNetState>(nets)) == 0 || nets[0].InHand == 0) return; var v = nets[0]; for (int k = 0; k < 24; k++) { float a = k * math.PI / 12; var body = v.HoopPosition + SpaceFormulas.Turn(v.HoopRotation, 0.32f * new float3(math.sin(a), 0, math.cos(a))); deepest = math.max(deepest, math.length(s.Hull.Value.WayOut(SpaceFormulas.Out(s.Seat.BodyPosition, s.Seat.BodyRotation, body)))); } }
            s.Run(150, () => s.Caught.Count > 0 || !s.On, () => { s.Lead(); Check(); }); Assert.AreEqual(1, s.Caught.Count, Tell(s)); s.Net.Mate(1, false); int t = 0;
            s.Run(12, null, () => { t++; s.Want = new NetInput { Held = true, Side = 1.4f * math.sin(t * 0.05f), Out = 0.85f + 0.5f * math.sin(t * 0.07f), Lift = 0.5f + 0.5f * math.sin(t * 0.031f) }; Check(); }); Console.WriteLine($"hoop at most {deepest * 1000:F0} mm into the hull"); Assert.Less(deepest, 0.02f); Assert.IsTrue(s.Told.Contains(LandingEvent.Knock));
        }

        [Test] public void Tells_the_others_where_the_net_is()
        {
            using var s = Beside(1.4f, 0.35f); s.Roll = 5; Assert.IsTrue(s.Net is ILandingNetSource); var nets = new LandingNetState[4]; s.Want = new NetInput { Held = true, Side = 0.4f, Out = 1.5f }; s.Run(2); int n = s.Net.CopyNets(new Span<LandingNetState>(nets)); Assert.AreEqual(1, n); var a = nets[0]; Assert.AreEqual(1, a.InHand); Assert.AreEqual(1u, a.AnglerId); Assert.AreEqual(uint.MaxValue, a.FishInside);
            s.Net.TryGetNet(1, out var v); SpaceFormulas.Body(s.Seat, s.Lab.Boats[0], out var feet, out var turn); Assert.Less(math.distance(v.Hoop, SpaceFormulas.Out(feet, turn, a.HoopPosition)), 1e-4f); Assert.Less(math.distance(v.Grip, SpaceFormulas.Out(feet, turn, a.GripPosition)), 1e-4f); Assert.Less(math.distance(SpaceFormulas.Turn(v.Rotation, new float3(1, 2, 3)), SpaceFormulas.Turn(turn, SpaceFormulas.Turn(a.HoopRotation, new float3(1, 2, 3)))), 1e-4f);
            s.Run(1.0 / 60); s.Net.CopyNets(new Span<LandingNetState>(nets)); Assert.Less(math.distance(a.HoopPosition + nets[0].HoopVelocity / 60, nets[0].HoopPosition), 1e-4f);
            s.Want = default; s.Run(1.0 / 60); Assert.AreEqual(1, s.Net.CopyNets(new Span<LandingNetState>(nets))); Assert.AreEqual(0, nets[0].InHand, "told once that it is put away"); s.Run(1.0 / 60); Assert.AreEqual(0, s.Net.CopyNets(new Span<LandingNetState>(nets)));
        }

        [Test] public void Works_for_a_guest_on_a_boat_that_the_host_runs()
        {
            using var host = Beside(0.6f, 0.35f); uint id = host.Hook(0.6f); host.BringUp(); Assert.IsTrue(host.On); var bytes = new byte[FishModule.PacketBytes]; Assert.Greater(host.Fish.Pack(id, 3, bytes), 0);
            host.Lab.Player = 3; host.Seat.Player = 3; Assert.IsTrue(host.Fish.Unpack(bytes)); host.Net.Mate(1, true); host.Run(150, () => host.Caught.Count > 0 || !host.On, host.Lead); Assert.AreEqual(1, host.Caught.Count, Tell(host));
            host.Seat.Player = 0; int told = host.Told.Count; host.Want = new NetInput { Held = true, Out = 1 }; host.Net.Mate(1, false); host.Run(1); Assert.IsFalse(host.Told.Skip(told).Contains(LandingEvent.NetOut), "another player's net is theirs to run");
        }

        [Test] public void A_landed_fish_can_go_back_tired_and_wiser()
        {
            using var s = Beside(); uint id = s.Hook(); s.BringUp(); s.Net.Mate(1, true); s.Run(150, () => s.Caught.Count > 0 || !s.On, s.Lead); Assert.AreEqual(1, s.Caught.Count, Tell(s)); s.Net.Mate(1, false); var c = s.Caught[0];
            Assert.IsTrue(LandingModule.LetGo(s.Fish, c, new float3(0, -0.3f, 2), s.Now)); Assert.AreEqual(1, s.Fish.Count); Assert.IsFalse(s.Fish.TryGetHookedFish(1, out _)); s.Run(20); Assert.Less(s.Lab.Look(id).Position.y, -1f, "it swims down"); Assert.IsFalse(LandingModule.LetGo(s.Fish, new LandedFish { FishId = 9, Packed = new byte[40] }, default, s.Now));
        }

        [Test] public void A_new_world_forgets_the_net()
        {
            using var s = Beside(); s.Want = new NetInput { Held = true, Out = 1.5f }; s.Run(1); Assert.IsTrue(s.Net.TryGetNet(1, out _)); s.Want = default; s.Lab.World++; s.Run(0.1); Assert.IsFalse(s.Net.TryGetNet(1, out _));
        }
    }

    /// <summary>The net alone.</summary>
    [Parallelizable(ParallelScope.Self | ParallelScope.Children)]
    public sealed class NetTests
    {
        static readonly float3 Up = new float3(0, 1, 0), X = new float3(1, 0, 0), Z = new float3(0, 0, 1), Feet = new float3(0, 0.7f, 0); const float Dt = 1f / 60;
        static LandingNetBody Taken() { var n = new LandingNetBody(); n.Take(Feet, Up, Z, default); return n; }
        static void Hold(ref LandingNetBody n, NetInput w, float seconds, float load = 0) { for (int i = 0; i < seconds * 60; i++) n.Step(w, Feet, Up, X, Z, default, 0, default, load, Dt); }

        [Test] public void Goes_where_the_hand_wants_and_never_past_the_arm()
        {
            var n = Taken(); Hold(ref n, new NetInput { Held = true, Side = 0.5f, Out = 1.4f }, 3); Assert.AreEqual(0.5f, n.Position.x, 0.05f); Assert.AreEqual(1.4f, n.Position.z, 0.1f); Assert.AreEqual(-0.6f, n.Position.y, 0.06f); Assert.Less(math.length(n.Velocity), 0.02f);
            Hold(ref n, new NetInput { Held = true, Side = 0f, Out = 2.3f }, 3); Assert.AreEqual(2.3f, n.Position.z, 0.1f); Assert.Greater(n.Position.y, -0.3f, "further out means less deep"); Assert.LessOrEqual(math.length(n.Position - n.Grip), LandingNetBody.Reach + 1e-3f); Hold(ref n, new NetInput { Held = true, Out = 1.2f, Lift = 1 }, 3); Assert.AreEqual(Feet.y + LandingNetBody.RailHeight, n.Position.y, 0.05f);
        }
        [Test] public void Water_and_weight_slow_it_down()
        {
            float Rise(float surface, float load) { var n = Taken(); for (int i = 0; i < 180; i++) n.Step(new NetInput { Held = true, Out = 1.2f, Lift = 0.3f }, Feet, Up, X, Z, default, surface, default, 0, Dt); float y = n.Position.y; for (int i = 0; i < 12; i++) n.Step(new NetInput { Held = true, Out = 1.2f, Lift = 1 }, Feet, Up, X, Z, default, surface, default, load, Dt); return n.Position.y - y; }
            Assert.Less(Rise(0.5f, 0), 0.92f * Rise(-1.2f, 0), "through water"); Assert.Less(Rise(-1.2f, 70), 0.85f * Rise(-1.2f, 0), "with 7 kg"); Assert.LessOrEqual(Rise(-1.2f, 200), 0.01f, "20 kg is too much for one arm");
        }
        [Test] public void Hands_have_a_top_speed()
        {
            var n = Taken(); Hold(ref n, new NetInput { Held = true, Side = -1.4f, Out = 1.2f, Lift = 1 }, 2); float fast = 0; for (int i = 0; i < 120; i++) { n.Step(new NetInput { Held = true, Side = 1.4f, Out = 1.2f, Lift = 1 }, Feet, Up, X, Z, default, 0, default, 0, Dt); fast = math.max(fast, math.length(n.Velocity)); } Assert.Less(fast, 1.25f * LandingNetBody.HandSpeed); Assert.AreEqual(1.4f, n.Position.x, 0.05f);
        }
        [Test] public void The_opening_faces_the_fish_when_the_handle_reaches_down()
        {
            var n = Taken(); n.Position = n.Grip + new float3(0, -2, 1.5f); Assert.Less(n.Axis.z, -0.5f, "the bag trails back towards the boat"); Assert.Less(n.Axis.y, -0.3f); n.Position = n.Grip + new float3(0, 0, 2.5f); Assert.Less(n.Axis.y, -0.99f, "held level, it hangs"); Assert.AreEqual(0, math.dot(n.Axis, math.normalize(n.Position - n.Grip)), 1e-4f);
        }
        [Test] public void Rides_with_a_heaving_deck()
        {
            var n = Taken(); float worst = 0; var w = new NetInput { Held = true, Out = 1.2f, Lift = 1 }; for (int i = 0; i < 600; i++) { float t = i * Dt, a = 0.35f, k = 1.57f; var feet = Feet + Up * (a * math.sin(k * t)); var v = Up * (a * k * math.cos(k * t)); n.Step(w, feet, Up, X, Z, v, 0, default, 0, Dt); if (i > 120) worst = math.max(worst, math.abs(n.Position.y - feet.y - LandingNetBody.RailHeight)); } Assert.Less(worst, 0.05f);
        }

        static NetHoop Hoop(float3 velocity = default) => new NetHoop { Axis = new float3(0, -1, 0), Radius = 0.32f, Depth = 0.75f, Velocity = velocity };
        [Test] public void In_through_the_hoop_only_and_out_the_same_way()
        {
            bool inside = false, touched = false; LandingNet.Meet(Hoop(), new float3(0, 0.05f, 0), new float3(0, -0.05f, 0), Dt, 0.05f, ref inside, ref touched); Assert.IsTrue(inside); var side = LandingNet.Meet(Hoop(), new float3(0.2f, -0.3f, 0), new float3(0.22f, -0.3f, 0), Dt, 0.05f, ref inside, ref touched); Assert.Less(side.x, -0.9f, "the mesh pushes back in"); Assert.Less(LandingNet.Gap(side, new float3(0.22f, -0.3f, 0)), 0.06f); Assert.IsFalse(touched);
            LandingNet.Meet(Hoop(), new float3(0, -0.05f, 0), new float3(0, 0.05f, 0), Dt, 0.05f, ref inside, ref touched); Assert.IsFalse(inside); LandingNet.Meet(Hoop(), new float3(0.5f, -0.3f, 0), new float3(0.27f, -0.3f, 0), Dt, 0.05f, ref inside, ref touched); Assert.IsFalse(inside, "not through the mesh"); Assert.IsTrue(touched);
            touched = false; LandingNet.Meet(Hoop(), new float3(0.6f, 0.05f, 0), new float3(0.6f, -0.05f, 0), Dt, 0.05f, ref inside, ref touched); Assert.IsFalse(inside, "past the hoop is not in it"); Assert.IsFalse(touched);
        }
        [Test] public void A_net_that_rises_under_a_still_fish_catches_it()
        {
            bool inside = false, touched = false; var h = Hoop(new float3(0, 6, 0)); h.Centre = new float3(0, 0.05f, 0); LandingNet.Meet(h, default, default, Dt, 0.05f, ref inside, ref touched); Assert.IsTrue(inside);
        }
        [Test] public void A_hoop_that_tilts_under_a_fish_catches_it()
        {
            // The point lies still, 2.5 cm above the middle of the hoop and 20 cm to the side. The hoop tilts from 6 to 11 degrees, and that alone puts the point behind it.
            bool inside = false, touched = false; var at = new float3(0.2f, 0.025f, 0); var before = Hoop(); before.Axis = math.normalize(new float3(0.1f, -1, 0)); var now = Hoop(); now.Axis = math.normalize(new float3(0.2f, -1, 0));
            Assert.Less(math.dot(at, before.Axis), 0); Assert.Greater(math.dot(at, now.Axis), 0); LandingNet.Meet(now, before, at, at, 0.05f, ref inside, ref touched); Assert.IsTrue(inside);
        }
        [Test] public void One_hand_cannot_reel_and_letting_go_puts_the_net_away()
        {
            var hands = new NetHands(); var w = hands.Read(new NetButtons { Net = true, Mouse = new float2(100, -100) }, Dt); Assert.IsTrue(w.Held); Assert.AreEqual(0.62f, w.Side, 1e-3f); Assert.AreEqual(1.28f, w.Out, 1e-3f); for (int i = 0; i < 600; i++) w = hands.Read(new NetButtons { Net = true, Stick = new float2(1, 1), Lift = 3 }, Dt); Assert.AreEqual(LandingNetBody.MostSide, w.Side); Assert.AreEqual(LandingNetBody.MostOut, w.Out); Assert.AreEqual(1, w.Lift);
            Assert.IsFalse(hands.Read(default, Dt).Held); var rod = new AnglerControlInput { CrankRpm = 90, ThumbPressure = 0.5f }; NetHands.OneHanded(ref rod); Assert.AreEqual(0, rod.CrankRpm); Assert.AreEqual(0.5f, rod.ThumbPressure);
        }
    }
}
