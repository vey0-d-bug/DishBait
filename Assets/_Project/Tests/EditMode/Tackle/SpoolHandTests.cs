using System;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Contracts;
using NUnit.Framework;
using Unity.Mathematics;

namespace Leviathan.Tackle.Tests
{
    /// <summary>The player's hand on the free spool: a drop that nobody slows can tangle, and one click on the way down prevents it.</summary>
    public class SpoolHandTests
    {
        struct Drop { public double Seconds, Turns; public bool Tangled, TangledFalling; public float Look; public double Speed; }
        static TackleSetup Rig(int kind) => kind > 0 ? TackleSetup.JerseyDrift(kind) : BaitTests.Jig(-kind, 1, -1);

        /// <summary>Lets the rig down the way ReefPlay does. clicks = seconds after the start, each for one frame. hand = false: the knob alone and a spool stopped at the touch, as before and as AI anglers do it.</summary>
        static Drop Down(int rig, float depth, float wave, bool hand, params double[] clicks)
        {
            var s = Rig(rig); var sea = new TestSea { DepthM = depth, WaveHeight = wave, Flow = new float3(0.3f, 0, 0) }; sea.Input.BrakeDial = s.Rig.BrakeDial; sea.Input.DragSetting = 0.28f; var m = new TackleModule(sea); m.Equip(1, s, false); sea.Run(m, 0.5); var rod = m.Find(1); var spool = new SpoolHand(); var d = new Drop(); bool open = true, touched = false;
            rod.Raised += (_, e) => { if (e == TackleEvent.Tangled) { d.Tangled = true; d.TangledFalling |= !touched; } if (e == TackleEvent.Bottom && open) { touched = true; if (!hand || spool.Bottom()) { open = false; spool.Shut(); } } };
            spool.Open(true); double start = sea.Now, end = double.MaxValue; int next = 0;
            while (sea.Now < start + 90 && sea.Now < end)
            {
                double t = sea.Now - start; bool click = next < clicks.Length && t >= clicks[next]; if (click) next++; if (open && t > 0 && hand) { if (spool.Step(click, false, false, 1 / 60f)) { open = false; spool.Shut(); } } sea.Input.FreeSpool = (byte)(open ? 1 : 0);
                if (hand) { var (thumb, brake) = spool.Press(s); sea.Input.ThumbPressure = open ? thumb : 0; sea.Input.BrakeDial = brake; } sea.Run(m, 1 / 60.0); d.Turns = math.max(d.Turns, rod.LooseTurns); if (!touched) d.Seconds = sea.Now - start; else if (end == double.MaxValue) end = sea.Now + 2;
            }
            m.Dispose(); Assert.IsTrue(touched, "never reached the bottom"); Assert.IsFalse(open, "the reel has to end up in gear"); return d;
        }

        static readonly float[] Depths = { 12, 15, 18 }; static readonly float[] Waves = { 0, 0.2f, 0.4f };

        [Test] public void A_drop_feels_as_before_until_the_bottom([Values(4, 6, 12, -2)] int rig)
        {
            var now = Down(rig, 15, 0, true); var before = Down(rig, 15, 0, false); TestContext.Out.WriteLine($"{before.Seconds:F2} s before, {now.Seconds:F2} s now"); Assert.AreEqual(before.Seconds, now.Seconds, 0.02 * before.Seconds); Assert.IsFalse(now.TangledFalling);
        }

        [Test] public void One_click_on_the_way_down_is_enough([Values(4, 6, 8, 12, -1, -2, -3)] int rig)
        {
            double worst = 0, longest = 0, free = Down(rig, 15, 0, true).Seconds; foreach (float w in Waves) foreach (double part in new[] { 0.15, 0.5, 0.9 }) { var d = Down(rig, 15, w, true, part * free); Assert.IsFalse(d.Tangled, $"tangled with waves of {w} m and a click after {part:P0}"); worst = math.max(worst, d.Turns); longest = math.max(longest, d.Seconds - free); }
            TestContext.Out.WriteLine($"{worst:F1} loose turns at most, up to {longest:F1} s longer"); Assert.Less(longest, 2.5);
        }

        [Test] public void Without_a_click_a_heavy_rig_can_tangle()
        {
            var said = new List<string>(); int heavy = 0, light = 0, n = 0; foreach (int rig in new[] { 4, 6, 8, 12, -1, -2, -3 }) { int k = 0; double most = 0; foreach (float depth in Depths) foreach (float w in Waves) { var d = Down(rig, depth, w, true); Assert.IsFalse(d.TangledFalling); if (d.Tangled) k++; most = math.max(most, d.Turns); } said.Add($"{(rig > 0 ? "sinker" : "jig")} {math.abs(rig)} oz: {k} of 9, {most:F1} turns"); if (rig >= 6) { heavy += k; n += 9; } else if (rig == -1) light += k; }
            TestContext.Out.WriteLine(string.Join("\n", said)); Assert.Greater(heavy, n / 3); Assert.AreEqual(0, light, "a 1 oz jig turns the spool too slowly for that");
        }

        [Test] public void A_longer_press_stops_the_spool_and_puts_the_reel_in_gear()
        {
            var h = new SpoolHand(); h.Open(true); Assert.IsFalse(h.Slowed); Assert.IsFalse(h.Step(true, true, false, 1 / 60f)); Assert.IsTrue(h.Slowed); int frames = 0; while (!h.Step(false, true, false, 1 / 60f)) Assert.Less(++frames, 25); Assert.Greater(frames, 15); h.Shut(); Assert.AreEqual(1, h.Look(false)); h.Rest(0.5f); Assert.AreEqual(0, h.Look(false));
            h.Open(true); Assert.IsTrue(h.Step(true, true, true, 1 / 60f), "with a fish at the bait or the rod going up nothing may wait"); h.Open(true); Assert.IsFalse(h.Bottom()); Assert.IsTrue(h.RunsOn); Assert.IsTrue(h.Step(true, false, false, 1 / 60f), "a click catches a spool that runs on"); h.Open(false); Assert.IsTrue(h.Bottom(), "a rig that is let down again falls with the hand on the spool");
        }

        /// <summary>A frame of a second sees the button go down but not that it was down. Such a click still slows the drop, and it doesn't count as a long press.</summary>
        [Test] public void A_quick_click_in_a_slow_frame_counts()
        {
            var h = new SpoolHand(); h.Open(true); Assert.IsFalse(h.Step(true, false, false, 1)); Assert.IsTrue(h.Slowed && h.Slowing); Assert.IsFalse(h.Step(false, false, false, 1)); Assert.IsTrue(h.Bottom());
            h.Open(true); Assert.IsFalse(h.Step(true, true, false, 1)); Assert.IsFalse(h.Step(false, true, false, 1), "one slow frame isn't a long press"); Assert.IsFalse(h.Step(false, false, false, 1)); Assert.IsTrue(h.Slowed);
        }

        [Test] public void The_hand_on_the_spool_presses_harder_while_it_slows([Values(4, 12, -1)] int rig)
        {
            var s = Rig(rig); var h = new SpoolHand(); h.Open(true); var (rest, knob) = h.Press(s); Assert.AreEqual(s.Rig.BrakeDial * s.Reel.BrakeTorque, rest * s.Reel.ThumbTorque + knob * s.Reel.BrakeTorque, 1e-6); Assert.AreEqual(0.15f, h.Look(true)); h.Step(true, false, false, 1 / 60f); var (slow, _) = h.Press(s); Assert.Greater(slow, rest); Assert.AreEqual(0.6f, h.Look(true)); for (int i = 0; i < 60; i++) h.Step(false, false, false, 1 / 60f); Assert.AreEqual(rest, h.Press(s).Thumb); h.Open(true); h.Bottom(); Assert.AreEqual(0, h.Press(s).Thumb);
        }
    }
}
