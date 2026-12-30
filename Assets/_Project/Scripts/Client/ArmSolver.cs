using Unity.Mathematics;
using static Unity.Mathematics.math;
using Quat = Unity.Mathematics.quaternion;

namespace Leviathan.Client
{
    /// <summary>What a hand has to hold: how it closes, where the thing is, and which way it runs. All as seen from the middle of the shoulders at eye height, x right, y up, z ahead.</summary>
    public struct ArmGoal
    {
        /// <summary>How the thing lies in the hand, from the wrist, for a left hand.</summary>
        public float3 At, Way;
        /// <summary>Where it is, and the way it runs. Way points from the little finger to the thumb.</summary>
        public float3 Point, Along;
        /// <summary>A bar fixes the hand but for a turn about it. A knob spins, so the hand may lean any way it likes.</summary>
        public bool Free;
        /// <summary>The hand may close either way round.</summary>
        public bool EitherWay;
        /// <summary>The way the palm has to look, up for a hand under a fish. Zero when it does not matter.</summary>
        public float3 Palm;
        /// <summary>The side of the hand that has to look the way of Palm, on a resting left hand. Zero for the palm itself. And how firmly, zero for the usual weight.</summary>
        public float3 Side; public float Firm;
    }

    /// <summary>
    /// A real arm: shoulder, elbow hinge, a forearm that twists about its own axis, and a wrist, each with the limits of a person.
    /// Of all the ways to reach a thing it finds the one that strains the joints least, starting from the last frame, so it moves without jumps.
    /// It works on a left arm. For a right arm everything is mirrored on the way in and out. No Unity types, so it can be tested anywhere.
    /// </summary>
    public sealed class ArmSolver
    {
        public const int Upper = 0, Ulna = 1, Radius = 2, Hand = 3, Fingers = 4, Chest = 19, Between3 = 20, Bones = 28; // the last eight turn part of the way from chest to upper arm, to ulna, to radius
        /// <summary>What the joints read, in degrees. Twist + is palm down, Flex + is towards the palm, Tilt + is towards the little finger.</summary>
        public float ElbowBend, Twist, Flex, Tilt; /** How far the shoulder had to follow, in metres. */ public float Lean; public float Strain;
        public readonly RigidTransform[] Pose = new RigidTransform[Bones]; public float3 Wrist; public quaternion HandTurn = Quat.identity; public readonly bool Right; /** How far the elbow is lifted out from hanging straight down, in radians. */ public float Swing => swing;
        const int Most = 4, Rows = 18; float swing = .35f, phi = -1.2f; bool fresh = true; readonly float[] r0 = new float[Rows], r1 = new float[Rows], x = new float[Most], step = new float[Most]; readonly float[,] jac = new float[Rows, Most], a = new float[Most, Most + 1];
        static readonly float upper = length(ArmData.Elbow - ArmData.Shoulder), whole = Whole(); static readonly quaternion fromRest = conjugate(Look(ArmData.Along, ArmData.Palm)); static readonly float bias = degrees(acos(clamp(dot(normalize(ArmData.Elbow - ArmData.Shoulder), normalize(-ArmData.Elbow)), -1, 1)));

        public ArmSolver(bool right) { Right = right; }
        /// <summary>Forget the last pose, for a new grip or after a jump.</summary>
        public void Restart() => fresh = true;
        static float Whole() { float3 e = ArmData.Elbow - ArmData.Shoulder, f = -ArmData.Elbow; return length(e) + length(f); }
        static quaternion Look(float3 along, float3 up) { float3 b = normalize(up - along * dot(along, up)); return new quaternion(new float3x3(along, b, cross(along, b))); }
        static quaternion Turn(float3 axis, float angle) => Quat.AxisAngle(axis, angle);
        static float3 Mirror(float3 v) => new float3(-v.x, v.y, v.z); static quaternion Mirror(quaternion q) => new quaternion(q.value.x, -q.value.y, -q.value.z, q.value.w);

        struct Arm { public float3 Shoulder, Elbow; public quaternion Upper, Ulna, Radius; public float Bend, Phi, Twist, Flex, Tilt, Over, Follow; }

        /// <summary>Everything from the shoulder down for a wanted wrist and hand.</summary>
        Arm Reach(float3 wrist, quaternion hand, float swing, float phi)
        {
            var o = new Arm(); float3 sh = Mirror(ArmData.ShoulderAt) + new float3(.01f, 0, .015f), e = ArmData.Elbow - ArmData.Shoulder, axis = ArmData.ElbowAxis; float3 d = wrist - sh; float far = length(d);
            // The shoulder blade slides after the hand by up to 5 cm before the arm is straight, and leans further if it must.
            o.Follow = .05f * smoothstep(.78f, .99f, far / whole); sh += d / max(far, 1e-4f) * o.Follow; d = wrist - sh; far = length(d); float3 u = d / max(far, 1e-4f);
            float3 w1 = default, w = default; float turn = 0;
            for (int i = 0; i < 8; i++)
            {
                w = ArmData.RadiusHead + rotate(Turn(ArmData.PronationAxis, phi), -ArmData.RadiusHead); float3 v = w - ArmData.Elbow; float ea = dot(e, axis), va = dot(v, axis), A = lengthsq(e) + lengthsq(v) + 2 * ea * va, B = 2 * (dot(e, v) - ea * va), C = 2 * dot(e, cross(axis, v)), H = length(new float2(B, C)), top = sqrt(max(0, A + H)); o.Over = max(0, far - top * .9995f);
                turn = max(.02f, atan2(C, B) + acos(clamp((far * far - A) / H, -1, 1))); w1 = e + rotate(Turn(axis, turn), v); float reach = length(w1), along = dot(e, w1) / reach, side = sqrt(max(0, upper * upper - along * along));
                float3 down = new float3(0, -1, 0); down = normalize(down - u * dot(down, u)); float3 el = u * along + rotate(Turn(u, cross(u, down).x > 0 ? -swing : swing), down) * side; // a positive swing lifts the left elbow outwards
                o.Upper = mul(Look(u, el), conjugate(Look(w1 / reach, e))); o.Ulna = mul(o.Upper, Turn(axis, turn)); o.Radius = mul(o.Ulna, Turn(ArmData.PronationAxis, phi)); o.Elbow = sh + rotate(o.Upper, e);
                float4 q = mul(conjugate(o.Radius), hand).value; if (q.w < 0) q = -q; float twist = 2 * atan2(dot(q.xyz, ArmData.PronationAxis), q.w); twist -= 2 * PI * round(twist / (2 * PI)); phi += .8f * twist; if (abs(twist) < 1e-4f) break;
            }
            sh += u * o.Over; o.Elbow += u * o.Over; o.Shoulder = sh; o.Phi = phi; o.Bend = degrees(turn) + bias; float t = 90 - degrees(phi); o.Twist = t - 360 * floor(t / 360) - 175;
            float3 f = normalize(-ArmData.Elbow), hl = rotate(conjugate(o.Radius), rotate(hand, ArmData.Along)), p = normalize(ArmData.Palm - f * dot(ArmData.Palm, f)); o.Flex = degrees(atan2(dot(hl, p), dot(hl, f))); o.Tilt = degrees(asin(clamp(dot(hl, ArmData.ThumbSide), -1, 1))); return o;
        }

        static float Past(float v, float lo, float hi) => max(0, max(lo + 5 - v, v - hi + 5)) * .4472f;
        /// <summary>What each joint feels. The sum of the squares is the strain: nothing in the middle of a joint's range, and a lot past its limit.</summary>
        void Feel(in ArmGoal g, float3 way, quaternion hand, float swing, float[] r, out Arm o)
        {
            float3 wrist = g.Point - rotate(hand, g.At); o = Reach(wrist, hand, swing, phi); int k = 0;
            r[k++] = (o.Bend - 85) / 45; r[k++] = (o.Twist - 5) / 38; r[k++] = (o.Flex + 18) / 28; r[k++] = (o.Tilt - 6) / 14; r[k++] = Past(o.Bend, 0, 145); r[k++] = Past(o.Twist, -80, 80); r[k++] = Past(o.Flex, -65, 75); r[k++] = Past(o.Tilt, -20, 32);
            r[k++] = o.Over * 100; r[k++] = .8f * (swing - .35f); r[k++] = 1.6f * max(0, swing - .8f); r[k++] = 3 * max(0, .1f - swing);
            float3 lean = g.Free ? .9f * cross(rotate(hand, g.Way), way) : default; r[k++] = lean.x; r[k++] = lean.y; r[k++] = lean.z;
            float3 off = dot(g.Palm, g.Palm) > 0 ? (g.Firm > 0 ? g.Firm : 2.2f) * (rotate(hand, dot(g.Side, g.Side) > 0 ? g.Side : ArmData.Palm) - g.Palm) : default; r[k++] = off.x; r[k++] = off.y; r[k] = off.z;
        }
        static float Sum(float[] r) { float s = 0; for (int i = 0; i < Rows; i++) s += r[i] * r[i]; return s; }

        /// <summary>A few steps downhill from where the hand is now.</summary>
        float Settle(in ArmGoal g, float3 way, ref quaternion hand, ref float swing, int steps, out Arm arm)
        {
            bool free = g.Free; int n = free ? 4 : 2; Feel(g, way, hand, swing, r0, out arm); float now = Sum(r0), damp = .02f;
            quaternion Moved(quaternion q, float[] by) => normalize(mul(free ? Quat.EulerXYZ(by[1], by[2], by[3]) : Turn(way, by[1]), q));
            for (int s = 0; s < steps; s++)
            {
                const float h = .004f; for (int j = 0; j < n; j++) { for (int i = 0; i < n; i++) x[i] = i == j ? h : 0; Feel(g, way, Moved(hand, x), swing + x[0], r1, out _); for (int i = 0; i < Rows; i++) jac[i, j] = (r1[i] - r0[i]) / h; }
                for (int j = 0; j < n; j++) { for (int k = 0; k < n; k++) { float m = 0; for (int i = 0; i < Rows; i++) m += jac[i, j] * jac[i, k]; a[j, k] = m; } a[j, j] += damp * (1 + a[j, j]); float b = 0; for (int i = 0; i < Rows; i++) b -= jac[i, j] * r0[i]; a[j, n] = b; }
                for (int j = 0; j < n; j++) { float p = a[j, j]; for (int k = j; k <= n; k++) a[j, k] /= p; for (int i = 0; i < n; i++) if (i != j) { float m = a[i, j]; for (int k = j; k <= n; k++) a[i, k] -= m * a[j, k]; } }
                float big = 0; for (int j = 0; j < n; j++) { step[j] = clamp(a[j, n], -.5f, .5f); big = max(big, abs(step[j])); } if (big < 2e-4f) break;
                var next = Moved(hand, step); Feel(g, way, next, swing + step[0], r1, out var there); float then = Sum(r1); if (then < now) { hand = next; swing += step[0]; phi = there.Phi; arm = there; now = then; damp *= .3f; for (int i = 0; i < Rows; i++) r0[i] = r1[i]; } else { damp = damp * 8 + .01f; if (damp > 1e4f) break; }
            }
            return now;
        }

        /// <summary>Finds the easiest way to hold the thing and sets Pose, the place and turn of every bone from its rest.</summary>
        public void Solve(ArmGoal g)
        {
            if (Right) { g.Point = Mirror(g.Point); g.Along = Mirror(g.Along); g.Palm = Mirror(g.Palm); } float3 way = normalizesafe(g.Along, new float3(0, 0, 1)); Arm arm;
            if (fresh)
            {
                float best = float.MaxValue; quaternion hand = default; float sw = 0, ph = 0; int turns = g.Free || g.EitherWay ? 2 : 1;
                for (int t = 0; t < turns; t++)
                {
                    float3 to = t == 0 ? way : -way, side = normalizesafe(cross(to, new float3(0, 1, 0)), new float3(1, 0, 0)), palm = normalize(ArmData.Palm - g.Way * dot(ArmData.Palm, g.Way)); quaternion lie = conjugate(Look(g.Way, palm));
                    for (int i = 0; i < 6; i++) { var q = mul(Look(to, rotate(Turn(to, i * PI / 3), side)), lie); float s = .35f; phi = -1.2f; float c = Settle(g, to, ref q, ref s, 25, out var o); if (c < best) { best = c; hand = q; sw = s; ph = o.Phi; } }
                }
                HandTurn = hand; swing = sw; phi = ph; fresh = false;
            }
            float3 was = rotate(HandTurn, g.Way); if (dot(was, way) < 0 && (g.Free || g.EitherWay)) way = -way; if (!g.Free) HandTurn = normalize(mul(Between(was, way), HandTurn));
            Strain = Settle(g, way, ref HandTurn, ref swing, 4, out arm); Lay(g.Point - rotate(HandTurn, g.At), HandTurn, arm);
        }
        static quaternion Between(float3 from, float3 to) { float d = dot(from, to); if (d < -.9999f) return Turn(normalize(cross(from, abs(from.x) < .9f ? new float3(1, 0, 0) : new float3(0, 1, 0))), PI); return normalize(new quaternion(new float4(cross(from, to), 1 + d))); }

        /// <summary>The arm behind a hand whose place and elbow are already known, for the moment between two grips. Hand as Pose holds it.</summary>
        public void Follow(float3 wrist, quaternion hand, float swing) { if (Right) { wrist = Mirror(wrist); hand = Mirror(hand); } Lay(wrist, hand, Reach(wrist, hand, swing, phi)); }

        void Lay(float3 wrist, quaternion hand, in Arm o)
        {
            phi = o.Phi; ElbowBend = o.Bend; Twist = o.Twist; Flex = o.Flex; Tilt = o.Tilt; Lean = o.Over; Wrist = Right ? Mirror(wrist) : wrist;
            Set(Upper, o.Upper, ArmData.Shoulder, o.Shoulder); Set(Ulna, o.Ulna, ArmData.Elbow, o.Elbow); Set(Radius, o.Radius, ArmData.RadiusHead, o.Elbow + rotate(o.Ulna, ArmData.RadiusHead - ArmData.Elbow)); Set(Hand, hand, default, wrist); Set(Chest, Quat.identity, ArmData.Shoulder, o.Shoulder);
            Part(Between3, 3, Chest, Upper, ArmData.Shoulder); Part(Between3 + 3, 3, Upper, Ulna, ArmData.Elbow); Part(Between3 + 6, 2, Ulna, Radius, ArmData.RadiusHead);
        }
        /// <summary>Cloth that bends over a joint follows bones that turn only part of the way, so it keeps its width.</summary>
        void Part(int first, int count, int from, int to, float3 joint) { if (Right) joint = Mirror(joint); var a = Pose[from]; var b = Pose[to]; float3 at = transform(a, joint); for (int i = 0; i < count; i++) { quaternion q = slerp(a.rot, b.rot, (i + 1f) / (count + 1)); Pose[first + i] = new RigidTransform(q, at - rotate(q, joint)); } }
        /// <summary>How the arm lies, for choosing the folds of the sleeve: bend of the elbow, turn of the forearm and height of the upper arm, in radians.</summary>
        public float3 Lie
        {
            get
            {
                float4 e = mul(conjugate(Pose[Upper].rot), Pose[Ulna].rot).value, t = mul(conjugate(Pose[Ulna].rot), Pose[Radius].rot).value; float3 axis = Right ? new float3(ArmData.PronationAxis.x, -ArmData.PronationAxis.y, -ArmData.PronationAxis.z) : ArmData.PronationAxis;
                float turn = 2 * atan2(dot(t.xyz, axis), t.w); if (turn > 0) turn -= 2 * PI; float3 u = normalize(ArmData.Elbow - ArmData.Shoulder); if (Right) u = Mirror(u); return new float3(2 * acos(min(1, abs(e.w))), turn, asin(clamp(rotate(Pose[Upper].rot, u).y, -1, 1)));
            }
        }
        /// <summary>Turns a bone about its joint. Pose maps a point of the resting arm to where it is now.</summary>
        void Set(int bone, quaternion q, float3 joint, float3 to) { if (Right) { q = Mirror(q); joint = Mirror(joint); to = Mirror(to); } Pose[bone] = new RigidTransform(q, to - rotate(q, joint)); }

        /// <summary>Closes the fingers. Angles as in GripShape. Call after Solve or Follow.</summary>
        public void Close(float[] f)
        {
            var hand = Pose[Hand]; for (int d = 0; d < 5; d++)
            {
                var at = hand; for (int j = 0; j < 3; j++)
                {
                    float3 p = ArmData.Joints[d * 4 + j]; quaternion q = Joint(d, j, f);
                    if (Right) { q = Mirror(q); p = Mirror(p); } at = mul(at, new RigidTransform(q, p - rotate(q, p))); Pose[Fingers + d * 3 + j] = at;
                }
            }
        }

        /// <summary>The joints and the tip of one finger, 0 for the thumb, on a resting left hand.</summary>
        public static void Finger(int d, float[] f, float3[] points)
        {
            var at = new RigidTransform(Quat.identity, default); for (int j = 0; j < 3; j++) { float3 p = ArmData.Joints[d * 4 + j]; points[j] = transform(at, p); quaternion q = Joint(d, j, f); at = mul(at, new RigidTransform(q, p - rotate(q, p))); } points[3] = transform(at, ArmData.Joints[d * 4 + 3]);
        }
        static quaternion Joint(int d, int j, float[] f)
        {
            if (d == 0) return j == 0 ? mul(mul(Turn(ArmData.ThumbOut, f[1]), Turn(ArmData.ThumbAcross, f[0])), Turn(ArmData.ThumbRoll, f[2])) : Turn(ArmData.ThumbBend, f[2 + j]); int i = 5 + (d - 1) * 4; var q = Turn(ArmData.Bend[d - 1], f[i + 1 + j]); return j == 0 ? mul(Turn(ArmData.Spread, f[i]), q) : q;
        }

        /// <summary>The grip for a bar of this thickness, between the two that were worked out nearest to it. fingers has room for 21 angles.</summary>
        public static void Between(GripShape[] family, float radius, float[] fingers, out float3 at, out float3 way) => Between(family, radius, fingers, out at, out way, out _);
        public static void Between(GripShape[] family, float radius, float[] fingers, out float3 at, out float3 way, out float3 up)
        {
            int i = 0; while (i < family.Length - 2 && family[i + 1].Radius < radius) i++; var a = family[i]; var b = family[min(i + 1, family.Length - 1)]; float t = b.Radius > a.Radius ? saturate((radius - a.Radius) / (b.Radius - a.Radius)) : 0; for (int k = 0; k < fingers.Length; k++) fingers[k] = lerp(a.Fingers[k], b.Fingers[k], t); at = lerp(a.At, b.At, t); way = normalize(lerp(a.Way, b.Way, t)); up = normalizesafe(lerp(a.Up, b.Up, t));
        }
    }
}
