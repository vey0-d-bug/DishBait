using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>Positions the server and the scene builder both need. Water is y = 0, +Z is north.</summary>
    public static class WorldLayout
    {
        public struct Spot { public Vector3 Pos; public float Yaw; public Spot(float x, float y, float z, float yaw) { Pos = new Vector3(x, y, z); Yaw = yaw; } }
        public struct Dock { public Vector3 A, B; public float Width; public Dock(Vector3 a, Vector3 b, float w) { A = a; B = b; Width = w; } }

        public const float DockTop = 0.62f, DeckTop = 1.05f;

        public static readonly Dock[] AlpineDocks =
        {
            new(new Vector3(-10.6f, DockTop, 11.6f), new Vector3(5.2f, DockTop, 21.4f), 2.5f),
            new(new Vector3(-26f, DockTop, 44f), new Vector3(-6f, DockTop, 48f), 2.2f),
        };

        /// <summary>Where anglers stand and fish, by sector.</summary>
        public static readonly Spot[][] Fishing =
        {
            new Spot[] { new(4.4f, DockTop, 20.6f, 70), new(-3.6f, DockTop, 15.6f, 20), new(-8f, DockTop, 47.4f, 40), new(-15f, DockTop, 46.4f, 10), new(-0.4f, DockTop, 18.2f, 120), new(1.6f, DockTop, 19.6f, 150) },
            new Spot[] { new(7.2f, DeckTop, 9f, 95), new(7.2f, DeckTop, 25f, 80), new(26f, DeckTop, 33.4f, 160), new(31f, DeckTop, 33.4f, 175), new(20f, DeckTop, 33.4f, 175) },
            new Spot[] { },
            new Spot[] { new(-6.4f, 0.35f, 4f, 60), new(-7f, 0.4f, 22f, 95), new(8.4f, 0.4f, 30f, 260) },
        };
        /// <summary>Where a new player appears.</summary>
        public static readonly Spot[] Spawn = { new(2.8f, DockTop, 20.0f, 45), new(-2f, DeckTop, 8f, 15), new(0, 1.0f, -1.6f, 40), new(-5.8f, 0.35f, 0f, 30) };
        public static readonly Spot WeighIn = new(3.2f, DeckTop, 14.2f, 20);
        public static readonly Spot[] Social = { new(-4.4f, DeckTop, 15.2f, 80), new(-3.2f, DeckTop, 14.4f, 0), new(-2.1f, DeckTop, 15.4f, 260), new(1.8f, DeckTop, 11.6f, 30), new(5.0f, DeckTop, 11.4f, 330), new(-8.6f, DeckTop, 17.5f, 170), new(-11.5f, DeckTop, 25f, 160), new(-2.6f, DeckTop, 16.4f, 200) };

        /// <summary>Start places of the boats that sail the fjord. Boat 0 carries players.</summary>
        public static readonly Spot[] FjordBoats = { new(0, 0, 0, 12), new(27, 0, 74, 300), new(66, 0, 52, 262), new(-18, 0, 150, 200), new(120, 0, 190, 230) };
        /// <summary>Standing places on a boat deck, in boat space.</summary>
        public static readonly Vector3[] BoatDeckSpots = { new(0.35f, 0.62f, -1.75f), new(-0.75f, 0.62f, -2.5f), new(0.95f, 0.62f, -3.1f), new(0f, 0.62f, 0.15f) };
        public const float BoatMass = 3600, BoatLength = 9.6f, BoatBeam = 3.0f, BoatThrust = 26000;
    }
}
