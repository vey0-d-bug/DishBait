using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// Two boats side by side: hulls that bump instead of passing through each other, and a bow and a stern line that hold them together.
    /// Both work on speed at the point of contact, so they stay calm in a storm at any step length.
    /// </summary>
    public sealed class Mooring
    {
        public const float Reach = 3f, MaxClosing = 1.6f, Slack = .55f, HaulSpeed = .5f; const float Pull = 1.6f, MaxRopeForce = 26000f;
        public readonly BoatBody A, B; readonly Vector3[] onA = new Vector3[2], onB = new Vector3[2]; readonly float[] length = new float[2];
        public Vector3 EndA(int line) => A.Pos + A.Rot * onA[line]; public Vector3 EndB(int line) => B.Pos + B.Rot * onB[line]; public float Length(int line) => length[line];

        Mooring(BoatBody a, BoatBody b)
        {
            A = a; B = b; Cleats(a.Pos, a.Rot, b.Pos, b.Rot, onA, onB); for (int i = 0; i < 2; i++) length[i] = Mathf.Max(Slack, Vector3.Distance(EndA(i), EndB(i)));
        }

        /// <summary>Where the bow and stern line are made fast, in each boat's own space: on the sides that face each other. The drawn ropes use the same places.</summary>
        public static void Cleats(Vector3 posA, Quaternion rotA, Vector3 posB, Quaternion rotB, Vector3[] onA, Vector3[] onB)
        {
            const float L = WorldLayout.BoatLength, W = WorldLayout.BoatBeam * .46f, H = .75f; float sideA = Mathf.Sign(Vector3.Dot(posB - posA, rotA * Vector3.right)), sideB = Mathf.Sign(Vector3.Dot(posA - posB, rotB * Vector3.right)); bool facing = Vector3.Dot(rotA * Vector3.forward, rotB * Vector3.forward) < 0;
            for (int i = 0; i < 2; i++) { onA[i] = new Vector3(sideA * W, H, L * (i == 0 ? .30f : -.36f)); onB[i] = new Vector3(sideB * W, H, L * (i == 0 != facing ? .30f : -.36f)); }
        }

        /// <summary>Ties up when the hulls are close and nearly still against each other. Otherwise says why not.</summary>
        public static Mooring TryTie(BoatBody a, BoatBody b, out string why)
        {
            why = null; float gap = Gap(a, b, out _, out _, out _); if (gap > Reach) { why = "Come closer to tie up."; return null; }
            Vector3 v = a.Vel - b.Vel; v.y = 0; if (v.magnitude > MaxClosing) { why = "Slow down to tie up."; return null; }
            return new Mooring(a, b);
        }

        public void Step(float dt)
        {
            for (int i = 0; i < 2; i++)
            {
                length[i] = Mathf.Max(Slack, length[i] - HaulSpeed * dt); // the crew hauls in until the boats lie alongside
                Vector3 pa = EndA(i), pb = EndB(i), d = pb - pa; float l = d.magnitude; if (l <= length[i] || l < 1e-4f) continue; Vector3 n = d / l;
                float apart = Vector3.Dot(Speed(B, pb) - Speed(A, pa), n), j = (apart + Pull * (l - length[i])) * Share(A, pa, B, pb, n) * .5f; if (j <= 0) continue; // a rope only pulls
                j = Mathf.Min(j, MaxRopeForce * dt); Push(A, pa, n * j); Push(B, pb, n * -j);
            }
        }

        /// <summary>Fenders. Call once a step for every pair of boats, tied or not.</summary>
        public static bool Bump(BoatBody a, BoatBody b)
        {
            if (Mathf.Abs(a.Pos.x - b.Pos.x) > a.Length + b.Length || Mathf.Abs(a.Pos.z - b.Pos.z) > a.Length + b.Length) return false;
            float gap = Gap(a, b, out var pa, out var pb, out var n); if (gap >= 0) return false; Vector3 p = (pa + pb) * .5f;
            float closing = Vector3.Dot(Speed(a, p) - Speed(b, p), n), j = (closing + 1.5f * -gap) * Share(a, p, b, p, n); if (j > 0) { Push(a, p, n * -j); Push(b, p, n * j); } return true;
        }

        /// <summary>Distance between two hulls on the water, below zero when they overlap. A hull is a line down the middle with half a beam of width round it.</summary>
        public static float Gap(BoatBody a, BoatBody b, out Vector3 onA, out Vector3 onB, out Vector3 normal)
        {
            Vector3 u = Flat(a.Rot * Vector3.forward).normalized, v = Flat(b.Rot * Vector3.forward).normalized, w = Flat(a.Pos - b.Pos); float ha = (a.Length - a.Beam) * .5f, hb = (b.Length - b.Beam) * .5f, k = Vector3.Dot(u, v), d = Vector3.Dot(u, w), e = Vector3.Dot(v, w), den = 1 - k * k;
            // Parallel boats touch all along the side: take the middle of the overlap, so a bump does not spin them.
            float s, t; if (den < .01f) { float mid = -d, r = hb; float lo = Mathf.Max(-ha, mid - r), hi = Mathf.Min(ha, mid + r); s = lo <= hi ? (lo + hi) * .5f : Mathf.Clamp(mid, -ha, ha); } else s = Mathf.Clamp((k * e - d) / den, -ha, ha);
            t = Mathf.Clamp(e + s * k, -hb, hb); s = Mathf.Clamp(t * k - d, -ha, ha); if (den < .01f) { float lo = Mathf.Max(-ha, -d - hb), hi = Mathf.Min(ha, -d + hb); if (lo <= hi) { s = (lo + hi) * .5f; t = Mathf.Clamp(e + s * k, -hb, hb); } }
            Vector3 pa = Flat(a.Pos) + u * s, pb = Flat(b.Pos) + v * t, c = pb - pa; float l = c.magnitude; normal = l > 1e-3f ? c / l : Flat(a.Rot * Vector3.right).normalized; onA = pa + normal * (a.Beam * .5f); onB = pb - normal * (b.Beam * .5f); onA.y = a.Pos.y; onB.y = b.Pos.y; return l - (a.Beam + b.Beam) * .5f;
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0, v.z);
        static Vector3 Speed(BoatBody b, Vector3 p) => b.Vel + Vector3.Cross(b.AngVel, p - b.Pos);
        /// <summary>Turning about the upright axis only: ropes and fenders sit near the waterline, and the water sets heel and pitch.</summary>
        static float Yaw(BoatBody b) => b.Mass / 12f * (b.Length * b.Length + b.Beam * b.Beam);
        static float Share(BoatBody a, Vector3 pa, BoatBody b, Vector3 pb, Vector3 n) { float ta = Vector3.Cross(pa - a.Pos, n).y, tb = Vector3.Cross(pb - b.Pos, n).y; return 1f / (1f / a.Mass + 1f / b.Mass + ta * ta / Yaw(a) + tb * tb / Yaw(b)); }
        static void Push(BoatBody b, Vector3 p, Vector3 j) { b.Vel += new Vector3(j.x, j.y * .3f, j.z) / b.Mass; b.AngVel += Vector3.up * (Vector3.Cross(p - b.Pos, j).y / Yaw(b)); }
    }
}
