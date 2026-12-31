using System;

namespace Leviathan.Core
{
    /// <summary>A pair of outboards for the player's boat. Model is null for the pair that is part of the boat itself.</summary>
    [Serializable] public sealed class OutboardDef { public string Name, About, Model; }

    /// <summary>The outboards a player can hang on the boat. They cost nothing and drive the same, so the choice is only one of looks.</summary>
    public static class Outboards
    {
        public static readonly OutboardDef[] All =
        {
            new() { Name = "SALTLINE", About = "The pair the boat comes with" },
            new() { Name = "NAMIRO", About = "Black cowling, 300 hp, 4.0 L V6", Model = "Outboard2" },
        };
        /// <summary>A number from a save or from the network, or the first pair when there is no such engine.</summary>
        public static byte Clean(int i) => i >= 0 && i < All.Length ? (byte)i : (byte)0;
    }
}
