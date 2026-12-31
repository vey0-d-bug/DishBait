using Leviathan.Client;
using NUnit.Framework;
using Unity.Mathematics;
using static Unity.Mathematics.math;
using Quat = Unity.Mathematics.quaternion;

namespace Leviathan.Tests
{
    /// <summary>The player's arms: they reach what they hold, stay within the joints of a person, and move without jumps.</summary>
    public sealed class ArmTests
    {
        static readonly float3 ahead = new(0, 0, 1), right = new(1, 0, 0);
        static quaternion Rod(float lift) => Quat.RotateX(-radians(lift));
        static float3 Knob(float lift, float crank) => ArmHold.Butt(lift) + rotate(Rod(lift), new float3(.0375f, .04f, .3605f) + rotate(Quat.RotateX(radians(crank)), new float3(.0405f, -.061f, 0))); // the crank of the drift reel
        static ArmGoal Handle(float lift, float[] f) { float3 way = rotate(Rod(lift), ahead); return ArmHold.Bar(ArmData.Bars, ArmHold.DriftRadius, ArmHold.Butt(lift) + way * ArmHold.DriftGrip, way, false, f); }
        static ArmGoal Net(float3 hoop, float[] f) { float3 grip = new(0, -.53f, 0), way = normalize(hoop - grip); return ArmHold.Bar(ArmData.Bars, ArmHold.NetRadius, grip + way * ArmHold.NetGrip, way, false, f); }
        static float3 M(float3 v, bool on) => on ? new float3(-v.x, v.y, v.z) : v;
        static float3 Held(ArmSolver a, in ArmGoal g) => transform(a.Pose[ArmSolver.Hand], M(g.At, a.Right));
        static void Person(ArmSolver a, string what) { Assert.That(a.ElbowBend, Is.InRange(0f, 145f), what + ", elbow"); Assert.That(a.Twist, Is.InRange(-85f, 85f), what + ", forearm"); Assert.That(a.Flex, Is.InRange(-70f, 80f), what + ", wrist"); Assert.That(a.Tilt, Is.InRange(-22f, 35f), what + ", wrist sideways"); }

        [Test] public void The_left_hand_holds_the_rod_at_every_angle_without_leaning()
        {
            var f = new float[21]; var a = new ArmSolver(false); for (float lift = 15; lift <= 78; lift += 3) { a.Restart(); var g = Handle(lift, f); a.Solve(g); Assert.Less(distance(Held(a, g), g.Point), .001f, "at " + lift); Assert.Greater(dot(rotate(a.HandTurn, g.Way), normalize(g.Along)), .9999f, "at " + lift); Assert.Less(a.Lean, .001f, "at " + lift); Person(a, "rod at " + lift); }
        }
        [Test] public void The_right_hand_follows_the_crank_all_the_way_round()
        {
            var f = new float[21]; var a = new ArmSolver(true); foreach (float lift in new[] { 15f, 43, 78 }) { a.Restart(); for (int c = 0; c < 720; c += 12) { var g = ArmHold.Knob(Knob(lift, c), right, f); a.Solve(g); Assert.Less(distance(Held(a, g), g.Point), .001f); Assert.Less(a.Lean, .001f); Person(a, $"crank at {c}, rod at {lift}"); } }
        }
        [Test] public void The_net_is_in_reach_from_the_rail_to_deep_in_the_water()
        {
            var f = new float[21]; var a = new ArmSolver(true); foreach (var hoop in new[] { new float3(.4f, -2.85f, 1.5f), new float3(.4f, -2.7f, 2.1f), new float3(1.2f, -2.7f, 1.4f), new float3(.4f, -1.2f, 1.5f), new float3(1.2f, -1.4f, .9f), new float3(.4f, -.7f, 1.3f) }) { a.Restart(); var g = Net(hoop, f); a.Solve(g); Assert.Less(distance(Held(a, g), g.Point), .001f); Assert.Less(a.Lean, .01f, "net at " + hoop); Person(a, "net at " + hoop); }
        }
        [Test] public void Both_hands_touch_every_landed_fish_and_no_finger_goes_into_it([Values(0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12)] int species, [Values(.25f, .55f, 1.05f)] float size)
        {
            var f = new float[21]; quaternion view = Quat.RotateX(radians(14)), turn = mul(view, mul(Quat.LookRotation(-right, new float3(0, 1, 0)), Quat.RotateX(radians(-4)))); var h = ArmHold.Fish(species); h.Places(rotate(view, new float3(0, -.10f, .48f + .06f * clamp(size, .3f, 1.05f))), turn, size, out var belly, out var tail);
            Assert.Greater(distance(belly.At, tail.At), .10f, "room for two hands");
            foreach (bool r in new[] { false, true })
            {
                var p = r ? tail : belly; var a = new ArmSolver(r); var g = r ? h.Right(p, f) : h.Left(p, f); a.Solve(g); ArmHold.Wrap(a, p, f); a.Close(f); string what = $"{(r ? "right" : "left")} hand, species {species}, {size} m"; Person(a, what); Assert.Less(a.Lean, .01f, what); Assert.Less(distance(Held(a, g), g.Point), .001f, what); Assert.Greater(dot(rotate(a.HandTurn, ArmData.Palm) * (r ? new float3(-1, 1, 1) : 1), p.Up), .7f, what + ": the palm lies below the fish");
                int near = 0; for (int d = 0; d < 5; d++) { float3 tip = transform(a.Pose[ArmSolver.Fingers + d * 3 + 2], M(ArmData.Joints[d * 4 + 3], r)) - p.At - p.Up * p.High; float u = dot(tip, normalize(cross(p.Along, p.Up))) / p.Wide, v = dot(tip, p.Up) / p.High; Assert.Greater(u * u + v * v, 1, what + ", finger " + d); if ((sqrt(u * u + v * v) - 1) * min(p.Wide, p.High) < .03f) near++; }
                Assert.GreaterOrEqual(near, 3, what + ": fingers at the skin");
            }
        }
        [Test] public void The_thumb_finds_the_spool_and_the_lever_at_every_angle_of_the_rod()
        {
            var f = new float[21]; var a = new ArmSolver(true); for (float lift = 15; lift <= 78; lift += 7)
            {
                quaternion q = Rod(lift); float3 spool = ArmHold.Butt(lift) + rotate(q, new float3(0, ArmHold.SeatHeight, .37f)); a.Restart(); var g = ArmHold.Spool(spool, rotate(q, ahead), rotate(q, new float3(0, 1, 0)), f); a.Solve(g); Assert.Less(distance(Held(a, g), g.Point), .001f); Assert.Less(a.Lean, .001f); Person(a, "behind the reel at " + lift);
                float3 Tip(float on, float press, float lever) { ArmHold.Thumb(f, on, press, lever); a.Close(f); return rotate(conjugate(q), transform(a.Pose[ArmSolver.Fingers + 2], M(ArmData.Joints[3], true)) - spool); } float Off(float3 p) => length(p.yz);
                float3 ride = Tip(1, 0, 0), press = Tip(1, 1, 0), off = Tip(0, 0, 0), push = Tip(1, 0, 1); Assert.Less(abs(ride.x), .0155f, "over the line"); Assert.That(Off(ride), Is.InRange(.024f, .040f), "rides"); Assert.Less(Off(press), Off(ride), "presses"); Assert.Greater(Off(off), Off(ride) + .005f, "lifted"); Assert.Greater(push.x, .015f, "the lever is on the right"); Assert.Less(distance(push, new float3(.0305f, .030f, -.024f)), .025f, "at the lever");
            }
        }
        [Test] public void The_star_wheel_is_in_reach_at_every_angle_of_the_rod()
        {
            var f = new float[21]; var a = new ArmSolver(true); for (float lift = 15; lift <= 78; lift += 7) { quaternion q = Rod(lift); a.Restart(); var g = ArmHold.Star(ArmHold.Butt(lift) + rotate(q, new float3(0, ArmHold.SeatHeight, .37f)), rotate(q, ahead), rotate(q, new float3(0, 1, 0)), f); a.Solve(g); Assert.Less(distance(Held(a, g), g.Point), .001f); Assert.Less(a.Lean, .001f); Assert.Less(a.Strain, 8f); Person(a, "star wheel at " + lift); Assert.Greater(transform(a.Pose[ArmSolver.Hand], new float3()).x, g.Point.x, "the hand comes from the right"); }
        }
        [Test] public void Flounder_and_sea_bass_hang_by_the_jaw_in_easy_reach([Values(7, 8)] int species, [Values(.30f, .45f, .6f, .8f, 1.05f)] float size)
        {
            var f = new float[21]; Assert.IsTrue(ArmHold.ByTheMouth(species, out var jaw, out bool upright)); if (upright) size = min(size, .66f); /* the record black sea bass is about this long, and the jaw of a longer one would be too thick for the grips */ quaternion turn = new FishHang().Pose(jaw.At, upright); var a = new ArmSolver(false); var p = new ArmHold.FishPlace { At = FishHang.At(size), Along = rotate(turn, jaw.Along), Up = rotate(turn, jaw.Up), Wide = jaw.Wide * size, Firm = jaw.Firm }; var g = ArmHold.Jaw(p, f); a.Solve(g); a.Close(f); Assert.Less(distance(Held(a, g), g.Point), .001f); Assert.Less(a.Lean, .001f); Person(a, "jaw of " + size);
            Assert.Greater(rotate(turn, ahead).y, .95f, "head up"); Assert.Less(rotate(turn, upright ? new float3(-1, 0, 0) : new float3(0, 1, 0)).z, upright ? -.7f : -.8f, "its broad side looks at the player"); float3 Tip(int d) => transform(a.Pose[ArmSolver.Fingers + d * 3 + 2], ArmData.Joints[d * 4 + 3]) - p.At; Assert.Greater(dot(Tip(0), p.Along), p.Wide, "the thumb is in the mouth"); Assert.Less(dot(Tip(1), p.Along), -.95f * min(p.Wide, .011f) /* the widest grip, so a jaw thicker than that is pressed in a little */, "the finger is outside");
        }
        [Test] public void A_hanging_fish_swings_and_comes_to_rest_below_the_hand()
        {
            var h = new FishHang(); float3 at = new(0, 1, .4f); float most = 0; for (int i = 0; i < 60 * 60; i++) { float t = i / 60f; at.x = t < .5f ? .4f * smoothstep(0, .5f, t) : .4f; h.Step(at, .56f, 1 / 60f); if (t < 1) most = max(most, abs(h.Lean.x)); Assert.Less(length(h.Lean), t < 5 ? 1f : .35f, "at " + t); Assert.Less(abs(h.Turn), .6f); } Assert.Greater(most, .1f, "it lags behind the hand");
            var one = new FishHang(); var two = new FishHang(); for (int i = 0; i < 40; i++) one.Step(at, .56f, 1 / 40f); for (int i = 0; i < 200; i++) two.Step(at, .56f, 1 / 200f); Assert.Less(distance(one.Lean, two.Lean), .02f, "the same at any frame rate");
        }
        [Test] public void Bones_keep_their_length_and_meet_at_the_joints()
        {
            var f = new float[21]; foreach (bool r in new[] { false, true }) { var a = new ArmSolver(r); a.Solve(r ? ArmHold.Knob(Knob(43, 60), right, f) : Handle(43, f)); a.Close(f); var p = a.Pose; void Meet(int x, int y, float3 joint) { joint = M(joint, r); Assert.Less(distance(transform(p[x], joint), transform(p[y], joint)), .0005f, $"bones {x} and {y}"); }
                Meet(0, 1, ArmData.Elbow); Meet(1, 2, ArmData.RadiusHead); Meet(2, 3, default); Meet(ArmSolver.Chest, 0, ArmData.Shoulder); for (int d = 0; d < 5; d++) { Meet(3, 4 + d * 3, ArmData.Joints[d * 4]); for (int j = 0; j < 2; j++) Meet(4 + d * 3 + j, 5 + d * 3 + j, ArmData.Joints[d * 4 + j + 1]); }
                for (int i = 0; i < ArmSolver.Bones; i++) Assert.AreEqual(1, length(p[i].rot.value), 1e-4f, "bone " + i); }
        }
        [Test] public void Nothing_jumps_while_the_rod_sweeps_and_the_crank_turns()
        {
            var f = new float[21]; var l = new ArmSolver(false); var r = new ArmSolver(true); float3 el = default, er = default, wl = default; for (int i = 0; i < 960; i++)
            {
                float lift = 46.5f - 31.5f * cos(i / 60f * PI); l.Solve(Handle(lift, f)); r.Solve(ArmHold.Knob(Knob(lift, i * 12), right, f)); float3 a = transform(l.Pose[1], ArmData.Elbow), b = transform(r.Pose[1], M(ArmData.Elbow, true)); if (i > 0) { Assert.Less(distance(a, el), .02f, "left elbow, frame " + i); Assert.Less(distance(b, er), .03f, "right elbow, frame " + i); Assert.Less(distance(l.Wrist, wl), .03f, "left wrist, frame " + i); } el = a; er = b; wl = l.Wrist;
            }
        }
        [Test] public void Both_arms_are_mirror_images()
        {
            var f = new float[21]; var l = new ArmSolver(false); var r = new ArmSolver(true); var g = Handle(43, f); l.Solve(g); l.Close(f); g.Point.x *= -1; g.Along.x *= -1; r.Solve(g); r.Close(f); for (int i = 0; i < ArmSolver.Bones; i++) foreach (var q in new[] { new float3(), new float3(.03f, -.02f, .05f) }) Assert.Less(distance(transform(l.Pose[i], q), M(transform(r.Pose[i], M(q, true)), true)), .0005f, "bone " + i);
        }
        [Test] public void Changing_the_grip_ends_where_the_new_grip_begins()
        {
            var f = new float[21]; var a = new ArmSolver(true); a.Solve(ArmHold.Knob(Knob(43, 0), right, f)); var from = a.Pose[ArmSolver.Hand]; float swing = a.Swing; a.Restart(); var g = Net(new float3(.5f, -1.2f, 2f), f); a.Solve(g); var to = a.Pose[ArmSolver.Hand]; float then = a.Swing; float3 was = default;
            for (int i = 0; i <= 17; i++) { float t = smoothstep(0, 1, i / 17f); a.Follow(lerp(from.pos, to.pos, t), slerp(from.rot, to.rot, t), lerp(swing, then, t)); float3 e = transform(a.Pose[1], M(ArmData.Elbow, true)); if (i > 0) Assert.Less(distance(e, was), .09f, "elbow, step " + i); was = e; } Assert.Less(distance(a.Pose[ArmSolver.Hand].pos, to.pos), 1e-4f); a.Solve(g); Assert.Less(distance(Held(a, g), g.Point), .001f);
        }
        [Test] public void Fingers_close_on_thin_and_thick_handles_and_stay_human()
        {
            var f = new float[21]; for (float r = .010f; r < .030f; r += .001f) { ArmSolver.Between(ArmData.Bars, r, f, out var at, out var way); Assert.AreEqual(1, length(way), 1e-3f); Assert.That(length(at), Is.InRange(.05f, .12f)); for (int d = 1; d < 5; d++) for (int j = 1; j < 4; j++) Assert.That(degrees(f[5 + (d - 1) * 4 + j]), Is.InRange(-15f, 115f), $"finger {d}, joint {j}, radius {r}"); }
        }
        [Test] public void The_folds_of_the_sleeve_add_up_and_pass_through_every_simulation()
        {
            var known = new[] { new float3(.55f, -.17f, -.44f), new float3(.87f, -.58f, -.48f), new float3(1.29f, -1.07f, -.74f), new float3(.96f, -1.71f, -.68f) }; var w = new float[4]; for (int i = 0; i < 4; i++) { ArmHold.Folds(known[i], known, w); Assert.Greater(w[i], .99f); } ArmHold.Folds(new float3(1, -.8f, -.6f), known, w); Assert.AreEqual(1, w[0] + w[1] + w[2] + w[3], 1e-4f);
        }
    }
}
