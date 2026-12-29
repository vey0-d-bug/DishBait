using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Marks a lamp that burns only at night or in heavy weather.</summary>
    [RequireComponent(typeof(Light))]
    public sealed class NightLight : MonoBehaviour { Light l; void OnEnable() { l = GetComponent<Light>(); SectorRig.NightLights.Add(l); } void OnDisable() => SectorRig.NightLights.Remove(l); }
}
