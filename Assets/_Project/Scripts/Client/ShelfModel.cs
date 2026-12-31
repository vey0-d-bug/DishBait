using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Points at one model. It lies in a Resources folder, so that the model can be loaded by its name and let go again. ProjectBuilder makes them.</summary>
    public sealed class ShelfModel : ScriptableObject { public const string Folder = "Models"; public GameObject Prefab; }
}
