using System;
using System.Collections.Generic;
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
        Dictionary<string, GameObject> p; Dictionary<string, Material> m; Dictionary<string, AudioClip> c;
        static Dictionary<string, T> Map<T>(T[] a, string prefix) where T : UnityEngine.Object { var d = new Dictionary<string, T>(); foreach (var x in a) if (x != null) d[prefix.Length > 0 && x.name.StartsWith(prefix) ? x.name[prefix.Length..] : x.name] = x; return d; }
        /// <summary>Newer models are stored as New + name. -oldmodels shows the first versions, for comparing.</summary>
        public static bool NewModels = Array.IndexOf(Environment.GetCommandLineArgs(), "-oldmodels") < 0;
        public bool HasNew(string n) => NewModels && (p ??= Map(Prefabs, "")).ContainsKey("New" + n);
        /// <summary>True for a model of either kind, old or new.</summary>
        public bool Has(string n) => HasNew(n) || (p ??= Map(Prefabs, "")).ContainsKey(n);
        public GameObject Prefab(string n) => (p ??= Map(Prefabs, "")).TryGetValue(HasNew(n) ? "New" + n : n, out var g) ? g : throw new ArgumentException("no prefab " + n);
        public Material Mat(string n) => (m ??= Map(Materials, "M_")).TryGetValue(n, out var g) ? g : throw new ArgumentException("no material " + n);
        public AudioClip Clip(string n) => (c ??= Map(Clips, "")).TryGetValue(n, out var g) ? g : throw new ArgumentException("no clip " + n);
        Dictionary<string, AudioClip[]> takes;
        /// <summary>All recordings of one sound: Gull gives Gull0, Gull1 and so on. A number at the end of the asked name is ignored.</summary>
        public AudioClip[] Sounds(string n)
        {
            if (takes == null) { var d = new SortedDictionary<string, List<AudioClip>>(StringComparer.Ordinal); foreach (var x in Clips) if (x != null) { string k = x.name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'); if (!d.TryGetValue(k, out var l)) d[k] = l = new List<AudioClip>(); l.Add(x); } takes = new Dictionary<string, AudioClip[]>(); foreach (var (k, l) in d) { l.Sort((a, b) => string.CompareOrdinal(a.name, b.name)); takes[k] = l.ToArray(); } }
            return takes.TryGetValue(n.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9'), out var g) ? g : throw new ArgumentException("no sound " + n);
        }
        public GameObject Spawn(string n, Transform parent = null) { var g = Instantiate(Prefab(n), parent, false); g.name = n; return g; }
    }
}
