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

        /// <summary>The right hand sits this far up the net's handle from where the simulation holds it. With more, the arm is too short for a net that reaches down into the water.</summary>
        public const float NetGrip = .20f;

        public static ArmGoal Bar(GripShape[] family, float radius, float3 point, float3 along, bool eitherWay, float[] fingers) { ArmSolver.Between(family, radius, fingers, out var at, out var way); return new ArmGoal { At = at, Way = way, Point = point, Along = along, EitherWay = eitherWay }; }
        public static ArmGoal Knob(float3 point, float3 axle, float[] fingers) { ArmData.Knob.Fingers.CopyTo(fingers, 0); return new ArmGoal { At = ArmData.Knob.At, Way = ArmData.Knob.Way, Point = point, Along = axle, Free = true }; }
        /// <summary>Behind the drift reel, with the thumb where it brakes the spool. spool: its middle. The hand may not turn round the handle, or the thumb would miss.</summary>
        public static ArmGoal Spool(float3 spool, float3 along, float3 up, float[] fingers) { var s = ArmData.Spool; s.Fingers.CopyTo(fingers, 0); return new ArmGoal { At = s.At, Way = s.Way, Side = s.Up, Point = spool - up * SeatHeight - along * ArmData.SpoolBehind, Along = along, Palm = up, Firm = 14 }; }
        /// <summary>How high the middle of the drift reel's spool lies over the middle of the handle.</summary>
        public const float SeatHeight = .0475f;
        /// <summary>Where the thumb is. hand: 0 off the spool, 1 on it. press: 0 for a thumb that only rides on the line, 1 for one that stops the spool. lever: 1 on the lever that lets the spool go.</summary>
        public static void Thumb(float[] fingers, float hand, float press, float lever) { var ride = ArmData.Spool.Fingers; for (int i = 0; i < 5; i++) fingers[i] = lerp(lerp(ArmData.ThumbLift[i], lerp(ride[i], ArmData.ThumbPress[i], press), hand), ArmData.ThumbLever[i], lever); }

        /// <summary>Thumb and two fingers on the drift reel's star wheel, inside of the handle.</summary>
        public static ArmGoal Star(float3 spool, float3 along, float3 up, float[] fingers) { float3 side = cross(up, along); return Knob(spool + side * .044f + up * -.0075f + along * -.0095f, side, fingers); }

        /// <summary>The lower jaw between thumb and index finger, the thumb in the mouth. Along points from the fingers to the thumb, Up along the jaw to its tip, Wide is half the thickness.</summary>
        public static ArmGoal Jaw(in FishPlace p, float[] fingers) { ArmSolver.Between(ArmData.Jaws, p.Wide, fingers, out var at, out var way, out var up); return new ArmGoal { At = at, Way = way, Side = up, Point = p.At, Along = p.Along, Palm = p.Up, Firm = p.Firm > 0 ? p.Firm : .4f }; }
        /// <summary>The hinge of the lower jaw on the models that these places were measured on, in fish lengths.</summary>
        public static float3 JawHinge(int species) => species == 8 ? new float3(0, -.0747f, .3836f) : new float3(-.0371f, 0, .3825f);
        /// <summary>
        /// Whether this fish is held up by the mouth, and where its lower jaw is taken then: on the model with the mouth shut, in fish lengths. Along points into the mouth and Up along the jaw to its tip, or where that side of the hand has to look.
        /// upright: it swims with its back up, so its left side looks at the player while it hangs. A flatfish shows its upper side.
        /// </summary>
        public static bool ByTheMouth(int species, out FishPlace jaw, out bool upright)
        {
            upright = species == 8; jaw = upright ? new FishPlace { At = new float3(-.0235f, -.0453f, .4865f), Along = normalize(new float3(.335f, .806f, -.488f)), Up = normalize(new float3(-.874f, .46f, .159f)), Wide = .0125f, High = .027f, Firm = 3 } // black sea bass
                : new FishPlace { At = new float3(-.0285f, .018f, .455f), Along = normalize(new float3(.82f, 0, -.57f)), Up = normalize(new float3(.57f, 0, .82f)), Wide = .0074f, High = .017f }; return species == 7 || upright; // summer flounder
        }

        /// <summary>
        /// A hand below a fish, its palm against the lowest point of the skin there. The fingers come after ArmSolver.Solve, from Wrap.
        /// turn: a fish is broad enough for the hand to lie across it at an angle, the way the forearm comes. Towards the head for a left hand, towards the tail for a right one.
        /// </summary>
        public static ArmGoal Below(float3 lowest, float3 along, float3 up, float turn, float clear, float[] fingers)
        {
            const float r = .05f; var g = Bar(ArmData.Cradles, r, lowest + up * (r - clear), rotate(Unity.Mathematics.quaternion.AxisAngle(up, turn), along), true, fingers); g.Palm = up; return g;
        }
        public const float BellyTurn = .5f, TailTurn = -.3f, /** How far the balls of the hand keep the palm off the fish. */ BellyClear = .003f, TailClear = .008f, FlatClear = .009f;

        public static void Wrap(ArmSolver arm, in FishPlace p, float[] f) => Wrap(arm, p.At + p.Up * p.High, p.Along, p.Up, p.Wide, p.High, f);
        /// <summary>
        /// Closes the fingers until each of them touches the fish. The fish is an endless bar here: its cross-section an ellipse, wide and high from its middle, and it runs along.
        /// The first joint closes until some part of the finger touches, then the middle one, then the last. The thumb looks for the nearest place beside the skin. About 0.1 ms, so once per grip and not in every frame.
        /// </summary>
        public static void Wrap(ArmSolver arm, float3 middle, float3 along, float3 up, float wide, float high, float[] f)
        {
            var hand = arm.Pose[ArmSolver.Hand]; var back = inverse(hand); float3 M(float3 v) => arm.Right ? new float3(-v.x, v.y, v.z) : v;
            float3 c = M(transform(back, middle)), across = M(rotate(back.rot, normalize(cross(along, up)))), high3 = M(rotate(back.rot, normalize(cross(cross(along, up), along)))); var p = new float3[4];
            float Off(float3 q) { q -= c; float u = dot(q, across), v = dot(q, high3), k = u * u / (wide * wide) + v * v / (high * high); return (k - 1) * .5f / max(1e-4f, sqrt(u * u / (wide * wide * wide * wide) + v * v / (high * high * high * high))) * (k > 1 ? 2 / (1 + 1 / sqrt(k)) : 1); }
            float Gap(int d, int from) { float least = 1; for (int j = from; j < 3; j++) for (int s = j == from ? 1 : 0; s < 5; s++) { float t = s / 4f; least = min(least, Off(lerp(p[j], p[j + 1], t)) - Flesh(d, j + t)); } return least; }
            for (int d = 1; d < 5; d++)
            {
                int i = 5 + (d - 1) * 4; f[i] *= .6f; float a = -.30f; void Set(float x, float y, float z) { f[i + 1] = x; f[i + 2] = y; f[i + 3] = z; ArmSolver.Finger(d, f, p); }
                float y0(float x) => .12f + .45f * max(0, x); float z0(float x) => .06f + .25f * max(0, x); Set(a, y0(a), z0(a)); while (a < 1.25f) { Set(a + .02f, y0(a + .02f), z0(a + .02f)); if (Gap(d, 0) < 0) break; a += .02f; }
                float y = y0(a), z = z0(a); while (y < 1.5f) { Set(a, y + .02f, z); if (Gap(d, 1) < 0) break; y += .02f; } while (z < .1f + .8f * y) { Set(a, y, z + .02f); if (Gap(d, 2) < 0) break; z += .02f; } Set(a, y, z);
            }
            // The thumb has five angles, so it goes downhill: out of the fish first, then close to its skin, and all that near to its open place.
            float3 q0 = new(f[0], f[1], f[2]); float2 q1 = new(f[3], f[4]); float Cost() { ArmSolver.Finger(0, f, p); float bad = 0; for (int j = 0; j < 3; j++) for (int s = 0; s < 4; s++) { float t = (s + 1) / 4f, o = Off(lerp(p[j], p[j + 1], t)) - Flesh(0, j + t); bad += o < 0 ? 4e6f * o * o : 0; if (s == 3 && j > 0) bad += 5e3f * o * o; } return bad + 3 * lengthsq(new float3(f[0], f[1], f[2]) - q0) + 2 * lengthsq(new float2(f[3], f[4]) - q1); }
            float now = Cost(); for (float by = .24f; by > .01f; by *= .5f) for (int round = 0; round < 8; round++) { bool better = false; for (int k = 0; k < 5; k++) for (int way = -1; way < 2; way += 2) { float was = f[k], lo = k < 2 ? -.9f : k == 2 ? -.3f : -.4f, hi = k < 2 ? .7f : .8f; f[k] = clamp(was + way * by, lo, hi); float then = Cost(); if (then < now - 1e-5f) { now = then; better = true; break; } f[k] = was; } if (!better) break; }
        }
        /// <summary>How far the skin on the palm side lies from the joints, measured on the hand along each finger: at the first joint, 0, to the tip, 3.</summary>
        static float Flesh(int finger, float at) { var m = flesh[finger]; return at < 1 ? lerp(m.x, m.y, at) : at < 2 ? lerp(m.y, m.z, at - 1) : lerp(m.z, m.w, at - 2); }
        static readonly float4[] flesh = { new(.0200f, .0180f, .0150f, .0090f), new(.0180f, .0162f, .0125f, .0075f), new(.0215f, .0165f, .0127f, .0075f), new(.0195f, .0145f, .0116f, .0073f), new(.0157f, .0117f, .0097f, .0073f) };

        /// <summary>
        /// Where hands take a landed fish, measured on the models, in fish lengths: how far ahead of the model's middle, how far below it the skin is there, and half its width.
        /// The left hand lies under the belly. The right one closes round the stem of the tail, or lies under the back half of a flatfish, whose stem is too thin and wide to close a hand round.
        /// </summary>
        public readonly struct FishHold
        {
            public readonly float Belly, BellyLow, BellyWide, Tail, TailLow, TailWide; public readonly bool Flat;
            public FishHold(float belly, float bellyLow, float bellyWide, float tail, float tailLow, float tailWide, bool flat = false) { Belly = belly; BellyLow = bellyLow; BellyWide = bellyWide; Tail = tail; TailLow = tailLow; TailWide = tailWide; Flat = flat; }
            /// <summary>Both places on a fish that lies there: its middle, its turn with z towards the head and y up, and its length.</summary>
            public void Places(float3 middle, quaternion turn, float length, out FishPlace belly, out FishPlace tail)
            {
                Spots(length, out var b, out var t); float3 along = -rotate(turn, new float3(0, 0, 1)), up = rotate(turn, new float3(0, 1, 0)); belly = new FishPlace { At = middle + rotate(turn, b * length), Along = along, Up = up, Wide = BellyWide * length, High = -BellyLow * length }; tail = new FishPlace { At = middle + rotate(turn, t * length), Along = along, Up = up, Wide = TailWide * length, High = -TailLow * length };
            }
            public ArmGoal Left(in FishPlace p, float[] fingers) => Below(p.At, p.Along, p.Up, BellyTurn, Flat ? FlatClear : BellyClear, fingers);
            public ArmGoal Right(in FishPlace p, float[] fingers) => Below(p.At, p.Along, p.Up, Flat ? -BellyTurn : TailTurn, Flat ? FlatClear : TailClear, fingers);
            /// <summary>Both places on a fish of this length, from the middle of the model: y up, z towards the head. On a small one the hands move apart, so that they have room beside each other.</summary>
            public void Spots(float length, out float3 belly, out float3 tail) { float more = max(0, HandRoom / length - (Belly - Tail)) * .5f; belly = new float3(0, BellyLow, Belly + more); tail = new float3(0, TailLow, Tail - (Flat ? more : 0)); if (!Flat) belly.z += more; }
        }
        /// <summary>One of the two places in the world or seen from the shoulders: the lowest point of the skin, the way the fish runs from head to tail, its upper side, and half its width and height there in metres.</summary>
        public struct FishPlace { public float3 At, Along, Up; public float Wide, High; /** How firmly the hand keeps its side to Up, for a jaw. Zero for the usual. */ public float Firm; }
        const float HandRoom = .115f;
        /// <summary>By the number of the species (SpeciesId). A new round fish does well enough with the salmon's numbers, a new flat one needs its own.</summary>
        public static FishHold Fish(int species) => species switch
        {
            0 => new(.10f, -.111f, .056f, -.29f, -.039f, .014f), // rainbow trout
            1 => new(.10f, -.086f, .050f, -.29f, -.037f, .017f), // grayling
            2 => new(.10f, -.120f, .066f, -.29f, -.047f, .022f), // chinook
            3 => new(.10f, -.095f, .056f, -.29f, -.038f, .019f), // lake char
            4 => new(.12f, -.125f, .069f, -.29f, -.029f, .016f), // cod
            5 => new(.13f, -.043f, .188f, -.14f, -.029f, .135f, true), // halibut
            6 => new(.10f, -.094f, .066f, -.29f, -.035f, .024f), // Leviathan
            7 => new(.13f, -.032f, .202f, -.14f, -.019f, .125f, true), // summer flounder
            8 => new(.10f, -.128f, .064f, -.29f, -.048f, .019f), // black sea bass
            10 => new(.08f, -.047f, .045f, -.29f, -.021f, .017f), // smooth dogfish
            11 => new(.12f, -.015f, .240f, -.08f, -.015f, .260f, true), // clearnose skate
            12 => new(.10f, -.114f, .061f, -.29f, -.031f, .014f), // bluefish
            _ => new(.10f, -.106f, .057f, -.29f, -.030f, .014f), // Atlantic salmon, and any other
        };

        /// <summary>How much of each simulated sleeve goes into this one: all of the one whose arm lay the same, and a share of the nearest otherwise. The shares add up to one.</summary>
        public static void Folds(float3 lie, float3[] known, float[] share)
        {
            float sum = 0; for (int i = 0; i < known.Length; i++) { float3 d = (lie - known[i]) / FoldScale; float w = 1 / (lengthsq(d) + 1e-4f); w *= w; share[i] = w; sum += w; } for (int i = 0; i < known.Length; i++) share[i] /= sum;
        }
        static readonly float3 FoldScale = new(.5f, .7f, .5f);
    }
}
