using Unity.Mathematics;
using static Unity.Mathematics.math;

namespace Leviathan.Client
{
    /// <summary>
    /// Where the player's own hands go while they fish, from the middle of the shoulders at eye height: x right, y up, z ahead of the body.
    /// The rod's end rests low against the belly. The lower the rod points, the higher its end comes up under the arm, or no arm could reach the grip.
    /// </summary>
    public static class ArmHold
    {
        public const float LowRod = 15, HighRod = 78;
        static readonly float3 low = new(-.08f, -.50f, .05f), rest = new(-.10f, -.58f, .13f), high = new(-.10f, -.66f, .27f); const float RestAt = 43;
        /// <summary>The end of the rod's handle for a rod that points this many degrees up. A smooth curve through three poses that were tried on the skeleton.</summary>
        public static float3 Butt(float lift)
        {
            float t = clamp(lift, LowRod - 10, HighRod + 8); // Newton's form of the parabola through the three
            float3 a = (rest - low) / (RestAt - LowRod), b = ((high - rest) / (HighRod - RestAt) - a) / (HighRod - LowRod); return low + (t - LowRod) * (a + (t - RestAt) * b);
        }
        /// <summary>The left hand sits this far up the handle.</summary>
        public const float DriftGrip = .47f; public const float DriftRadius = .0160f, BoatRadius = .0200f, SpinRadius = .0140f, NetRadius = .0208f;

        public static ArmGoal Bar(GripShape[] family, float radius, float3 point, float3 along, bool eitherWay, float[] fingers) { ArmSolver.Between(family, radius, fingers, out var at, out var way); return new ArmGoal { At = at, Way = way, Point = point, Along = along, EitherWay = eitherWay }; }
        public static ArmGoal Knob(float3 point, float3 axle, float[] fingers) { ArmData.Knob.Fingers.CopyTo(fingers, 0); return new ArmGoal { At = ArmData.Knob.At, Way = ArmData.Knob.Way, Point = point, Along = axle, Free = true }; }
        /// <summary>An open hand below something broad, its middle this far above the palm.</summary>
        public static ArmGoal Under(float3 lowest, float3 along, float radius, float3 up, float[] fingers) { var g = Bar(ArmData.Cradles, radius, lowest + up * radius, rotate(Unity.Mathematics.quaternion.AxisAngle(up, CradleTurn), along), true, fingers); g.Palm = up; return g; }
        /// <summary>Round the narrow part before a fish's tail, from below.</summary>
        public static ArmGoal Tail(float3 point, float3 along, float radius, float3 up, float[] fingers) { var g = Bar(ArmData.Bars, radius, point, rotate(Unity.Mathematics.quaternion.AxisAngle(up, -TailTurn), along), true, fingers); g.Palm = up; return g; }
        public const float TailTurn = .3f;
        /// <summary>A belly is broad enough for the hand to lie across it at an angle, the way the forearm comes.</summary>
        public const float CradleTurn = .5f;

        /// <summary>How much of each simulated sleeve goes into this one: all of the one whose arm lay the same, and a share of the nearest otherwise. The shares add up to one.</summary>
        public static void Folds(float3 lie, float3[] known, float[] share)
        {
            float sum = 0; for (int i = 0; i < known.Length; i++) { float3 d = (lie - known[i]) / FoldScale; float w = 1 / (lengthsq(d) + 1e-4f); w *= w; share[i] = w; sum += w; } for (int i = 0; i < known.Length; i++) share[i] /= sum;
        }
        static readonly float3 FoldScale = new(.5f, .7f, .5f);
    }
}
