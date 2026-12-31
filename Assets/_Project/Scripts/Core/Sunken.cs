using System;
using System.Collections.Generic;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// Everything that lies on the Jersey reef: the ten things of WorldLayout.Reef in the middle, and round them what the state of New Jersey sank there, at the places it gives (Sunken.g.cs).
    /// The scene, the shapes that fish and current meet, the line and the sonar all ask here where each one rests.
    /// </summary>
    public static partial class Sunken
    {
        /// <summary>The first kind that isn't one of the cars or the locomotive.</summary>
        public const int First = 4;
        public readonly struct Thing { public readonly float X, Z, Yaw, Roll; public readonly int Kind; public Thing(float x, float z, float yaw, float roll, int kind) { X = x; Z = z; Yaw = yaw; Roll = roll; Kind = kind; } }

        /// <summary>The ten of the middle come first, in their old order.</summary>
        public static readonly Thing[] All;
        /// <summary>Largest distance from which Near still finds everything.</summary>
        public const float Sight = 12;
        const float Cell = 16; static readonly Dictionary<(int, int), int[]> near = new(); static readonly int[] none = Array.Empty<int>();

        static Sunken()
        {
            var a = new List<Thing>(); foreach (var (x, z, yaw, roll, kind) in WorldLayout.Reef) a.Add(new Thing(x, z, yaw, roll, kind)); for (int i = 0; i < Lies.Length; i += 5) a.Add(new Thing(Lies[i], Lies[i + 1], Lies[i + 2], Lies[i + 3], (int)Lies[i + 4])); All = a.ToArray();
            var lists = new Dictionary<(int, int), List<int>>(); for (int n = 0; n < All.Length; n++)
            {
                var t = All[n]; float r = Reach(t.Kind) + Sight; for (int j = Of(t.Z - r); j <= Of(t.Z + r); j++) for (int i = Of(t.X - r); i <= Of(t.X + r); i++) { float dx = Mathf.Max(0, Mathf.Abs(t.X - (i + .5f) * Cell) - Cell / 2), dz = Mathf.Max(0, Mathf.Abs(t.Z - (j + .5f) * Cell) - Cell / 2); if (dx * dx + dz * dz > r * r) continue; if (!lists.TryGetValue((i, j), out var l)) lists[(i, j)] = l = new List<int>(); l.Add(n); }
            }
            foreach (var (k, l) in lists) near[k] = l.ToArray();
        }
        static int Of(float v) => Mathf.FloorToInt(v / Cell);
        /// <summary>Numbers of the things with any part within Sight metres of a point, and perhaps a few more. Makes no garbage.</summary>
        public static int[] Near(float x, float z) => near.TryGetValue((Of(x), Of(z)), out var a) ? a : none;

        /// <summary>Boxes of a kind from First on: middle and size, six numbers each.</summary>
        public static float[] Shape(int kind) => Boxes[kind - First];
        /// <summary>What sound makes of it, in MRayl: steel 46, concrete 8.</summary>
        public static float Sound(int kind) => kind < First ? 46 : Sounds[kind - First];
        /// <summary>Metres from the middle to the farthest corner on the map, at most.</summary>
        static float Reach(int kind) { if (kind < First) return 8.6f; float r = 0; var b = Boxes[kind - First]; for (int i = 0; i < b.Length; i += 6) { float x = Mathf.Abs(b[i]) + b[i + 3] / 2 + .35f * (b[i + 1] + b[i + 4] / 2), z = Mathf.Abs(b[i + 2]) + b[i + 5] / 2; r = Mathf.Max(r, Mathf.Sqrt(x * x + z * z)); } return r; }
        static float HalfLength(int kind) { if (kind < First) return 7; float r = 0; var b = Boxes[kind - First]; for (int i = 0; i < b.Length; i += 6) r = Mathf.Max(r, Mathf.Abs(b[i + 2]) + b[i + 5] / 2); return r; }

        /// <summary>Where it rests: on the lowest ground along its length, sunk in a little, and tilted.</summary>
        public static void Rest(in Thing t, Func<float, float, float> ground, out Vector3 at, out Quaternion turn)
        {
            float y = float.MaxValue, half = HalfLength(t.Kind); Vector3 along = Quaternion.Euler(0, t.Yaw, 0) * Vector3.forward; int steps = Mathf.Max(1, Mathf.RoundToInt(half)); for (int i = -steps; i <= steps; i++) { Vector3 q = along * (half * i / steps); y = Mathf.Min(y, ground(t.X + q.x, t.Z + q.z)); }
            at = new Vector3(t.X, y + (t.Kind == 0 ? -.05f : t.Kind < First ? .02f : -Sinks[t.Kind - First]), t.Z); turn = Quaternion.Euler(t.Kind == 0 ? -1.5f : t.Kind < First ? 1.2f : 0, t.Yaw, t.Roll);
        }
    }
}
