using System;
using System.Collections;
using System.Collections.Generic;
using Leviathan.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Leviathan.Client
{
    /// <summary>Everything the runtime spawns by name. Filled by ProjectBuilder.</summary>
    public sealed class GameAssets : ScriptableObject
    {
        public GameObject[] Prefabs; public Material[] Materials; public AudioClip[] Clips; public ComputeShader Ripples; public Shader Composite; public Material WaterDecal; public PanelSettings Panel; public Font Font; public Texture2D SoftParticle; /** Rays and picture of the bottom sonar, and the lit glass of its screen on the boat. */ public ComputeShader Sonar; public Material SonarGlow;
        /// <summary>Optional: a rigged humanoid used for the local player. Kept in Assets/_Private, never in the repository.</summary>
        public GameObject CustomBody;
        /// <summary>First versions that have a successor. Everything in the bank is loaded all the time, so they would only take up memory on the graphics card.</summary>
        public static GameObject[] WithoutSuperseded(GameObject[] all) { var names = new HashSet<string>(); foreach (var g in all) if (g != null) names.Add(g.name); return Array.FindAll(all, g => g != null && !names.Contains("New" + g.name)); }
        Dictionary<string, GameObject> p; Dictionary<string, Material> m; Dictionary<string, AudioClip> c;
        static Dictionary<string, T> Map<T>(T[] a, string prefix) where T : UnityEngine.Object { var d = new Dictionary<string, T>(); foreach (var x in a) if (x != null) d[prefix.Length > 0 && x.name.StartsWith(prefix) ? x.name[prefix.Length..] : x.name] = x; return d; }
        /// <summary>Names of the models that only some places need. They are loaded when such a place is entered, see PlaceModels.</summary>
        public string[] Shelf = Array.Empty<string>(); readonly Dictionary<string, GameObject> taken = new(); HashSet<string> shelf;
        bool OnShelf(string n) => (shelf ??= new HashSet<string>(Shelf ?? Array.Empty<string>())).Contains(n);
        /// <summary>Newer models are stored as New + name. Then the first version is not in the game any more, see WithoutSuperseded.</summary>
        public bool HasNew(string n) => (p ??= Map(Prefabs, "")).ContainsKey("New" + n) || OnShelf("New" + n);
        /// <summary>True for a model of either kind, old or new, loaded or not.</summary>
        public bool Has(string n) => HasNew(n) || (p ??= Map(Prefabs, "")).ContainsKey(n) || OnShelf(n);
        /// <summary>Everything that is in memory right now.</summary>
        public IEnumerable<GameObject> Loaded { get { foreach (var g in Prefabs) if (g != null) yield return g; foreach (var g in taken.Values) if (g != null) yield return g; } }
        public GameObject Prefab(string n)
        {
            string name = HasNew(n) ? "New" + n : n; if ((p ??= Map(Prefabs, "")).TryGetValue(name, out var g) || taken.TryGetValue(name, out g) && g != null) return g; if (!OnShelf(name)) throw new ArgumentException("no prefab " + n);
            // Not on the list of this place, for example a friend with other tackle, or the workbench. It is loaded at once, which can hold up the picture for a moment.
            float t = Time.realtimeSinceStartup; g = Fetch(Resources.Load<ShelfModel>(ShelfModel.Folder + "/" + name), name); Debug.Log($"[LVN] loaded late: {name}, {(Time.realtimeSinceStartup - t) * 1000:0} ms"); return g;
        }
        GameObject Fetch(ShelfModel m, string name) { if (m == null || m.Prefab == null) throw new ArgumentException("the shelf has no " + name); return taken[name] = m.Prefab; }
        /// <summary>Lets go of every model that the next place doesn't need. The memory is free after Resources.UnloadUnusedAssets, once nothing in the scene wears them any more.</summary>
        public void Leave(SectorId next) { foreach (var n in new List<string>(taken.Keys)) if (!PlaceModels.Here(n, next)) taken.Remove(n); }
        /// <summary>Loads everything a place needs, behind the loading screen.</summary>
        public IEnumerator Stock(SectorId place)
        {
            var ask = new List<(string Name, ResourceRequest Load)>(); foreach (var n in Shelf ?? Array.Empty<string>()) if (!taken.ContainsKey(n) && PlaceModels.Here(n, place)) ask.Add((n, Resources.LoadAsync<ShelfModel>(ShelfModel.Folder + "/" + n))); foreach (var (n, load) in ask) { yield return load; Fetch(load.asset as ShelfModel, n); }
        }
        public Material Mat(string n) => (m ??= Map(Materials, "M_")).TryGetValue(n, out var g) ? g : throw new ArgumentException("no material " + n);
        public AudioClip Clip(string n) => (c ??= Map(Clips, "")).TryGetValue(n, out var g) ? g : throw new ArgumentException("no clip " + n);
        public bool TryClip(string n, out AudioClip clip) => (c ??= Map(Clips, "")).TryGetValue(n, out clip);
        public GameObject Spawn(string n, Transform parent = null) { var g = Instantiate(Prefab(n), parent, false); g.name = n; return g; }
    }
}
