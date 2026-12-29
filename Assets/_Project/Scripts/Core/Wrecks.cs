using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>The sunken cars and the locomotive as solid boxes, for line and lure contact. Same places as the models.</summary>
    public static class Wrecks
    {
        static readonly Vector3 Loco = new(1.35f, 2.05f, 5.75f), Car = new(1.33f, 1.38f, 7.8f);

        /// <summary>Metres to the nearest wreck, below zero inside one. Far away it returns a large number.</summary>
        public static float Distance(SectorId sector, Bathymetry bed, Vector3 p)
        {
            float best = 1000f; if (sector != SectorId.JerseyReef) return best;
            foreach (var (x, z, yaw, roll, kind) in WorldLayout.Reef)
            {
                float dx = p.x - x, dz = p.z - z; if (dx * dx + dz * dz > 144f) continue; Vector3 h = kind == 0 ? Loco : Car;
                Vector3 q = Quaternion.Inverse(Quaternion.Euler(0, yaw, roll)) * new Vector3(dx, p.y - bed.HeightAt(x, z) - h.y, dz); q = new Vector3(Mathf.Abs(q.x) - h.x, Mathf.Abs(q.y) - h.y, Mathf.Abs(q.z) - h.z);
                best = Mathf.Min(best, Vector3.Max(q, Vector3.zero).magnitude + Mathf.Min(0f, Mathf.Max(q.x, Mathf.Max(q.y, q.z))));
            }
            return best;
        }
    }
}
