using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Says in the window's title which automatic test is running and that it closes by itself, so that nobody takes it for the game. Without a test the title stays as it is.</summary>
    public static class TestWindow
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SetWindowTextW(IntPtr window, string text); static bool done;
        /// <summary>What the switches on the command line ask for, or null for a normal game.</summary>
        public static string Name(string[] args)
        {
            bool Has(string s) => Array.IndexOf(args, s) >= 0;
            if (Has("-reeftest")) return Has("-armlook") ? "pictures of the hands with every fish" : Has("-boatlook") ? "pictures of the boat" : Has("-swimlook") ? "films of flounder swimming and startled" : Has("-fishlook") ? "pictures of fish and baits from close up" : Has("-reefperf") ? "how fast the game runs with everybody fishing" : Has("-oldreef") ? "how fast the older fishing runs" : Has("-smallcam") ? "a whole fishing trip with the small camera" : "a whole fishing trip with the big camera";
            return Has("-shots") ? "pictures of the places" : Has("-bodytest") ? "walking and swimming" : Has("-menutest") ? "the menus" : Has("-talktest") ? "talking at the marina" : Has("-motiontest") ? "smooth movement" : Has("-stereotest") ? "the boat stereo" : null;
        }
        /// <summary>Called every frame until the window is there.</summary>
        public static void Tick()
        {
            if (done || Application.isEditor || Application.isBatchMode) return; string what = Name(Environment.GetCommandLineArgs()); if (what == null) { done = true; return; }
            var window = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle; if (window == IntPtr.Zero) return; done = SetWindowTextW(window, $"LEVIATHAN TEST: {what} (closes by itself, no need to do anything)");
        }
    }
}
