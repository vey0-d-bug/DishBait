using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>Everything sunk on the reef as solid boxes, for line and lure contact. Same places as the models.</summary>
    public static class Wrecks
    {
        static readonly Vector3 Loco = new(1.35f, 2.05f, 5.75f), Car = new(1.33f, 1.38f, 7.8f);
        static readonly Vector3[] halves = Halves();
        static Vector3[] Halves()
        {
            var h = new Vector3[Sunken.First + Sunken.Names.Length]; for (int k = 0; k < h.Length; k++)
            {
                if (k < Sunken.First) { h[k] = k == 0 ? Loco : Car; continue; }
                var b = Sunken.Shape(k); for (int i = 0; i < b.Length; i += 6) h[k] = Vector3.Max(h[k], new Vector3(Mathf.Abs(b[i]) + b[i + 3] / 2, (b[i + 1] + b[i + 4] / 2) / 2, Mathf.Abs(b[i + 2]) + b[i + 5] / 2));
            }
            return h;
        }

        /// <summary>Metres to the nearest wreck, below zero inside one. Far away it returns a large number.</summary>
        public static float Distance(SectorId sector, Bathymetry bed, Vector3 p)
        {
            float best = 1000f; if (sector != SectorId.JerseyReef) return best;
            foreach (int i in Sunken.Near(p.x, p.z))
            {
                ref readonly var t = ref Sunken.All[i]; float dx = p.x - t.X, dz = p.z - t.Z; if (dx * dx + dz * dz > 484f) continue; Vector3 h = halves[t.Kind];
                Vector3 q = Quaternion.Inverse(Quaternion.Euler(0, t.Yaw, t.Roll)) * new Vector3(dx, p.y - bed.HeightAt(t.X, t.Z) - h.y, dz); q = new Vector3(Mathf.Abs(q.x) - h.x, Mathf.Abs(q.y) - h.y, Mathf.Abs(q.z) - h.z);
                best = Mathf.Min(best, Vector3.Max(q, Vector3.zero).magnitude + Mathf.Min(0f, Mathf.Max(q.x, Mathf.Max(q.y, q.z))));
            }
            return best;
        }
    }
}
