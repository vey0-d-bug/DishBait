using System;
using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>Sizes and strengths of one fish's bones. Worked out once from its length and species.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct SpineShape
    {
        public const int N = 12, K = 2;           // a head, ten trunk groups, a tail fin; two water slices on each
        public int Steps;                         // substeps of a 240 Hz step
        public double L, Mass, Muscle, Weight, Upright, Fins, Sweep, MaxBeat, MouthBack, PullAt; // MouthBack: the mouth behind the nose, m. PullAt: where the line pulls. Upright: 1 for a fish that swims back up, 0 for a flatfish. Fins: how strongly the fins turn it. Sweep: how much harder the tail grips the water when it beats to and fro than when it is dragged steadily. Weight: share of its weight that the water doesn't carry
        public fixed double Len[N], M[N], Com[N], I[N * 3], EdgeZ[N + 1], EdgeY[N + 1], TauMax[N], Stiff[N], Damp[N], WaveAmp[N], WavePhase[N], SX[N * K], SH[N * K], SW[N * K], SMz[N * K], SMy[N * K], SPer[N * K], SDs[N * K], Keeps[N]; // Keeps: share of the water carried along that stays with the body past this bone

        static readonly double[] Edges = { 0, .20, .27, .34, .41, .48, .55, .62, .69, .76, .83, .90, 1 };
        static double At(double[] x, double[] y, double s) { if (s <= x[0]) return y[0]; for (int i = 1; i < x.Length; i++) if (s <= x[i]) return y[i - 1] + (y[i] - y[i - 1]) * (s - x[i - 1]) / (x[i] - x[i - 1]); return y[y.Length - 1]; }

        /// <summary>Size and phase of the bend at each joint for one body wave that grows from head to tail.</summary>
        internal static void WaveOf(BodyPlan plan, double wave, double[] amp, double[] phase)
        {
            double kw = 2 * Math.PI / wave, c0 = plan.C0, c1 = plan.C1, c2 = plan.C2;
            for (int i = 1; i < N; i++) { double u = Edges[i], a = c0 + c1 * u + c2 * u * u, da = c1 + 2 * c2 * u, re = 2 * c2 - kw * kw * a, im = 2 * kw * da; amp[i] = u > plan.WaveEnd ? 0 : Math.Sqrt(re * re + im * im) * (Edges[i + 1] - Edges[i - 1]) / 2; phase[i] = Math.Atan2(-im, re) - kw * u; }
        }

        public static void Build(FishSpecies s, float length, float kg, out SpineShape b)
        {
            var plan = s.Plan; b = default; b.Steps = plan.Steps; b.L = length; b.Weight = s.ExcessWeight; b.Upright = s.Flat ? 0 : 1; b.Fins = plan.Fins; b.Sweep = plan.Sweep; b.MaxBeat = plan.MaxBeat; b.MouthBack = plan.MouthBack * length; b.PullAt = Math.Max(.02 * length, b.MouthBack);
            double[] ds0 = plan.DeepAt, dv0 = plan.Deep, ws0 = plan.ThickAt, wv0 = plan.Thick; const double Rho = Spine.Rho; double raw = 0; const int Q = 24;
            for (int i = 0; i < N; i++) for (int k = 0; k < Q; k++) { double u = Edges[i] + (k + .5) / Q * (Edges[i + 1] - Edges[i]); raw += Rho * Math.PI / 4 * At(ds0, dv0, u) * length * At(ws0, wv0, u) * length * (Edges[i + 1] - Edges[i]) * length / Q; }
            double thick = kg / raw; // the skeleton weighs exactly what the fish weighs
            for (int i = 0; i <= N; i++) { double h = At(ds0, dv0, Edges[i]) * length, w = At(ws0, wv0, Edges[i]) * length * thick; b.EdgeZ[i] = i > 0 ? Rho * Math.PI / 4 * h * h : 0; b.EdgeY[i] = i > 0 ? Rho * Math.PI / 4 * w * w : 0; }
            double peak = 0;
            for (int i = 0; i < N; i++)
            {
                double s0 = Edges[i], s1 = Edges[i + 1], l = b.Len[i] = (s1 - s0) * length, m = 0, mx = 0, ix = 0, iy = 0, iz = 0;
                for (int k = 0; k < Q; k++) { double u = s0 + (k + .5) / Q * (s1 - s0), h = At(ds0, dv0, u) * length, w = Math.Max(At(ws0, wv0, u) * length * thick, .0015), dm = Rho * Math.PI / 4 * h * w * l / Q, x = -(k + .5) / Q * l; m += dm; mx += dm * x; ix += dm * (h * h + w * w) / 16; iy += dm * (x * x + w * w / 16); iz += dm * (x * x + h * h / 16); }
                b.M[i] = m; b.Com[i] = mx / m; b.I[i * 3] = ix; b.I[i * 3 + 1] = iy; b.I[i * 3 + 2] = iz; b.Mass += m;
                for (int k = 0; k < K; k++) { double u = s0 + (k + .5) / K * (s1 - s0), h = At(ds0, dv0, u) * length, w = At(ws0, wv0, u) * length * thick, ds = l / K; int j = i * K + k; b.SX[j] = -(k + .5) / K * l; b.SDs[j] = ds; b.SH[j] = h; b.SW[j] = w; b.SMz[j] = Rho * Math.PI / 4 * h * h * ds; b.SMy[j] = Rho * Math.PI / 4 * w * w * ds; b.SPer[j] = Math.PI * Math.Sqrt((h * h + w * w) / 2); }
                // Muscle: under half of the cross-section on one side, 190 kPa, pulling at 0.4 of the thickness from the spine.
                { double h = At(ds0, dv0, s0) * length, w = At(ws0, wv0, s0) * length * thick; b.TauMax[i] = i > 0 ? .45 * Math.PI / 4 * h * w * 190e3 * .4 * w * plan.Muscle : 0; peak = Math.Max(peak, b.TauMax[i]); }
            }
            for (int i = 5; i < N - 1; i++) b.TauMax[i] = Math.Max(b.TauMax[i], peak * (1 - .13 * (i - 4))); // tendons carry the trunk's pull to the narrow tail
            b.TauMax[N - 1] = 0; b.Muscle = peak;
            for (int i = 1; i < N; i++) { b.Stiff[i] = i == N - 1 ? .35 * peak : .25 * b.TauMax[i]; b.Damp[i] = b.Stiff[i] * .012; }
            // One body wave runs from head to tail and grows on the way. Bending is its second derivative, which gives each joint a size and a phase.
            double[] waveAmp = new double[N], wavePhase = new double[N]; WaveOf(plan, plan.Wave, waveAmp, wavePhase); for (int i = 1; i < N; i++) { b.WaveAmp[i] = waveAmp[i]; b.WavePhase[i] = wavePhase[i]; }
            for (int i = 0; i < N; i++) b.Keeps[i] = plan.Wings && i < N - 1 ? Math.Min(1, b.EdgeZ[i + 2] / b.EdgeZ[i + 1]) : 1;
        }
    }

    /// <summary>Pose and motion of one skeleton. Bone axes: x toward the head, y toward the back, z out of the side that is up when a flatfish lies down, and to the right in a fish that swims back up. The spine bends about y: up and down in a flatfish, sideways in the other.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct SpineState
    {
        public double3 Pos; public double Qx, Qy, Qz, Qw; // the nose
        public fixed double V[6], Q[SpineShape.N], Qd[SpineShape.N];
        public double Phase, Beat, Swing, Bend, Drive, Speed, TurnRate; public double3 Heading;

        public static SpineState At(float3 mouth, float3 forward, float3 up, float3 velocity, bool upright = false)
        {
            float3 x = math.normalizesafe(forward, new float3(0, 0, 1)), z = math.normalizesafe(up - x * math.dot(up, x), new float3(0, 1, 0)), y = math.cross(z, x); if (upright) { y = z; z = math.cross(x, y); }
            var s = default(SpineState); s.Pos = mouth; s.Heading = x; double t = x.x + y.y + z.z; // matrix columns x, y, z to a quaternion
            if (t > 0) { double r = Math.Sqrt(1 + t) * 2; s.Qw = r / 4; s.Qx = (y.z - z.y) / r; s.Qy = (z.x - x.z) / r; s.Qz = (x.y - y.x) / r; }
            else if (x.x > y.y && x.x > z.z) { double r = Math.Sqrt(1.0 + x.x - y.y - z.z) * 2; s.Qw = (y.z - z.y) / r; s.Qx = r / 4; s.Qy = (y.x + x.y) / r; s.Qz = (z.x + x.z) / r; }
            else if (y.y > z.z) { double r = Math.Sqrt(1.0 + y.y - x.x - z.z) * 2; s.Qw = (z.x - x.z) / r; s.Qx = (y.x + x.y) / r; s.Qy = r / 4; s.Qz = (z.y + y.z) / r; }
            else { double r = Math.Sqrt(1.0 + z.z - x.x - y.y) * 2; s.Qw = (x.y - y.x) / r; s.Qx = (z.x + x.z) / r; s.Qy = (z.y + y.z) / r; s.Qz = r / 4; }
            s.V[3] = math.dot(velocity, x); s.V[4] = math.dot(velocity, y); s.V[5] = math.dot(velocity, z); return s;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SpineInput
    {
        public float3 LineN, Flow, Toward; public float Speed;   // wanted speed, body lengths per second
        public float Strength, Shake, Roll;                      // muscle left; extra swing for a head shake; rad/s it wants to roll about its long axis
        public float SurfaceY, BottomY;
        public float4 Wall0, Wall1, Wall2; public float Room, Swallow; public float3 Moves;    // solid surfaces at head, middle and tail: normal and offset, so that dot(normal, point) + offset is the distance to it. Swallow: how much more of a blow it takes up than steel, 1/s. Moves: how fast it moves itself
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct SpineOutput { public float3 Centre, Velocity, Forward, Up, Mouth, MouthVelocity, WaterForce; public float MusclePower, HeadSideSpeed, Wet; }

    /// <summary>
    /// The body of a hooked fish: 12 rigid bones, 11 muscle-driven joints, free in all six directions. Ported from the trout demo. A flatfish bends up and down, a sea bass sideways.
    /// Solver: Featherstone's articulated-body algorithm. Water: Lighthill's elongated-body theory plus cross-flow drag and skin friction.
    /// Nothing here sets a speed. Muscles bend the spine, the body throws water back, and the line pulls on the mouth.
    /// </summary>
    [BurstCompile]
    public static unsafe class Spine
    {
        public const double Rho = 1025, G = 9.81;
        const int N = SpineShape.N, K = SpineShape.K;

        public static SpineOutput Step(ref SpineState s, in SpineShape b, in SpineInput i, float dt)
        {
            SpineOutput o; fixed (SpineState* ps = &s) fixed (SpineShape* pb = &b) fixed (SpineInput* pi = &i) Run(ps, pb, pi, &o, dt); return o;
        }

        /// <summary>Shifts the whole skeleton along n and takes away the speed against it. For the rare step in which a hard yank beats the springy contact with a wall.</summary>
        public static void Shift(ref SpineState s, float3 n, float metres)
        {
            double* R = stackalloc double[9]; fixed (SpineState* p = &s) { Turn(p, R); p->Pos += (double3)n * metres; double x = R[0] * n.x + R[3] * n.y + R[6] * n.z, y = R[1] * n.x + R[4] * n.y + R[7] * n.z, z = R[2] * n.x + R[5] * n.y + R[8] * n.z, into = p->V[3] * x + p->V[4] * y + p->V[5] * z; if (into < 0) { p->V[3] -= into * x; p->V[4] -= into * y; p->V[5] -= into * z; } }
        }

        [BurstCompile]
        internal static void Run(SpineState* s, SpineShape* b, SpineInput* input, SpineOutput* o, float dt)
        {
            *o = default; int steps = b->Steps; double h = dt / (double)steps; double* R = stackalloc double[N * 9], P = stackalloc double[N * 3], v = stackalloc double[N * 6], f = stackalloc double[N * 3];
            for (int k = 0; k < steps; k++) { double2 fins = Steer(s, b, input, R, P, h); Sub(s, b, input, o, R, P, v, f, fins, h); }
            Kinematics(s, b, R, P); Velocities(s, b, v);
            double3 c = default, cv = default, F = default; for (int i = 0; i < N; i++) { double w = b->M[i] / b->Mass, x = b->Com[i]; double* r = R + i * 9, p = P + i * 3, u = v + i * 6; c += new double3(p[0] + r[0] * x, p[1] + r[3] * x, p[2] + r[6] * x) * w; double a1 = u[4] + u[2] * x, a2 = u[5] - u[1] * x; cv += new double3(r[0] * u[3] + r[1] * a1 + r[2] * a2, r[3] * u[3] + r[4] * a1 + r[5] * a2, r[6] * u[3] + r[7] * a1 + r[8] * a2) * w; F += new double3(f[i * 3], f[i * 3 + 1], f[i * 3 + 2]); }
            o->Centre = (float3)c; o->Velocity = (float3)cv; o->WaterForce = (float3)F; o->Forward = new float3((float)R[0], (float)R[3], (float)R[6]); o->Up = b->Upright > 0 ? new float3((float)R[1], (float)R[4], (float)R[7]) : new float3((float)R[2], (float)R[5], (float)R[8]);
            o->Mouth = (float3)s->Pos; o->MouthVelocity = new float3((float)(R[0] * v[3] + R[1] * v[4] + R[2] * v[5]), (float)(R[3] * v[3] + R[4] * v[4] + R[5] * v[5]), (float)(R[6] * v[3] + R[7] * v[4] + R[8] * v[5])); o->HeadSideSpeed = (float)v[5];
            if (b->MouthBack > 0) { double x = -b->MouthBack, a1 = v[4] + v[2] * x, a2 = v[5] - v[1] * x; o->Mouth = (float3)(s->Pos + new double3(R[0], R[3], R[6]) * x); o->MouthVelocity = new float3((float)(R[0] * v[3] + R[1] * a1 + R[2] * a2), (float)(R[3] * v[3] + R[4] * a1 + R[5] * a2), (float)(R[6] * v[3] + R[7] * a1 + R[8] * a2)); }
        }

        static double Clamp(double x, double a, double b) => x < a ? a : x > b ? b : x;

        /// <summary>The nerves: turn "that way, this fast" into a beat rate, a bend of the spine and small fin torques. A flatfish banks first and then bends, because its spine only bends one way.</summary>
        static double2 Steer(SpineState* s, SpineShape* b, SpineInput* i, double* R, double* P, double dt)
        {
            Kinematics(s, b, R, P); double3 x = default, y = default; for (int k = 0; k < N; k++) { double w = b->M[k] / b->Mass; double* r = R + k * 9; x += new double3(r[0], r[3], r[6]) * w; y += new double3(r[1], r[4], r[7]) * w; }
            x = Unit(x); double soft = 1 - Math.Exp(-dt * (3 + 1.4 * s->Beat)); s->Heading = Unit(s->Heading + (x - s->Heading) * soft); double3 a = s->Heading, d = Unit((double3)i->Toward); y = Unit(y - a * math.dot(y, a)); double3 z = math.cross(a, y);
            double3 e = math.cross(a, d); double sin = math.length(e), cos = math.dot(a, d), angle = Math.Atan2(sin, cos); e = sin > 1e-6 ? e * (angle / sin) : cos < 0 ? y * Math.PI : default;
            double ey = math.dot(e, y), ez = math.dot(e, z); s->TurnRate += (s->V[1] - s->TurnRate) * soft;
            double bend = -Clamp(1.6 * ey - .22 * s->TurnRate, -1.3, 1.3); s->Bend += (bend - s->Bend) * (1 - Math.Exp(-dt * 9));
            double3 up = new double3(0, 1, 0), want = up; if (angle > .2) { double3 side = math.cross(a, Unit(e)); if (math.dot(side, up) < 0) side = -side; double k = Clamp((angle - .2) / .6, 0, .85); want = Unit(up * (1 - k) + side * k); }
            double roll = math.dot(math.cross(z, want), a), T = b->Mass * b->L * G * b->Fins; // the fin fringe: weak, for posture and small corrections [E]
            if (b->Upright > 0) { want = up; if (angle > .2) { double3 axis = Unit(e); if (math.dot(axis, y) < 0) axis = -axis; double k = Clamp((angle - .2) / .8, 0, .6); want = Unit(up * (1 - k) + axis * k); } roll = math.dot(math.cross(y, want), a); } // back up; it leans over only to turn up or down harder than its fins can
            var fins = new double2(T * Clamp(3 * roll - .6 * s->V[0], -1, 1), T * Clamp(3 * ez - .8 * s->V[2], -1, 1)); if (i->Roll != 0) fins.x = 3 * T * i->Strength * Clamp(.4 * (i->Roll - s->V[0]), -1, 1); // it twists with its whole body [E]
            double3 vel = new double3(R[0] * s->V[3] + R[1] * s->V[4] + R[2] * s->V[5], R[3] * s->V[3] + R[4] * s->V[4] + R[5] * s->V[5], R[6] * s->V[3] + R[7] * s->V[4] + R[8] * s->V[5]) - (double3)i->Flow; double maxBeat = b->MaxBeat * Math.Sqrt(.5 / b->L);
            s->Speed += (math.dot(vel, a) / b->L - s->Speed) * (1 - Math.Exp(-dt * 6)); s->Drive = Clamp(s->Drive + Clamp(i->Speed - s->Speed, -1, 1) * dt * 2.5, 0, maxBeat);
            double beat = i->Speed < .05 && angle < .3 ? 0 : Clamp(s->Drive + Math.Min(1, angle) * 1.2 + (i->Speed - s->Speed) * .8, 0, maxBeat); beat = Math.Max(beat * (.35 + .65 * i->Strength), i->Shake * 4.0 * Math.Sqrt(.5 / b->L));
            s->Beat += (beat - s->Beat) * (1 - Math.Exp(-dt * 8)); double amp = Clamp(beat / 1.2, 0, 1) * (.60 + .25 * Clamp((beat - 2) / 2.5, 0, 1) + .15 * Clamp((beat - 4) / 2, 0, 1) + .5 * i->Shake); s->Swing += (amp - s->Swing) * (1 - Math.Exp(-dt * 7)); s->Phase += 2 * Math.PI * s->Beat * dt; if (s->Phase > 1e4) s->Phase -= 2 * Math.PI * 1500;
            return fins;
        }
        static double3 Unit(double3 a) { double m = math.length(a); return m > 1e-9 ? a / m : new double3(1, 0, 0); }

        static void Turn(SpineState* s, double* R)
        {
            double x = s->Qx, y = s->Qy, z = s->Qz, w = s->Qw; R[0] = 1 - 2 * (y * y + z * z); R[1] = 2 * (x * y - z * w); R[2] = 2 * (x * z + y * w); R[3] = 2 * (x * y + z * w); R[4] = 1 - 2 * (x * x + z * z); R[5] = 2 * (y * z - x * w); R[6] = 2 * (x * z - y * w); R[7] = 2 * (y * z + x * w); R[8] = 1 - 2 * (x * x + y * y);
        }
        static void Kinematics(SpineState* s, SpineShape* b, double* R, double* P)
        {
            Turn(s, R);
            P[0] = s->Pos.x; P[1] = s->Pos.y; P[2] = s->Pos.z;
            for (int i = 1; i < N; i++) { double* A = R + i * 9 - 9, B = A + 9; double l = b->Len[i - 1], c = Math.Cos(s->Q[i]), n = Math.Sin(s->Q[i]); for (int r = 0; r < 3; r++) { P[i * 3 + r] = P[i * 3 - 3 + r] - A[r * 3] * l; B[r * 3] = A[r * 3] * c - A[r * 3 + 2] * n; B[r * 3 + 1] = A[r * 3 + 1]; B[r * 3 + 2] = A[r * 3] * n + A[r * 3 + 2] * c; } }
        }
        static void Velocities(SpineState* s, SpineShape* b, double* v)
        {
            for (int k = 0; k < 6; k++) v[k] = s->V[k];
            for (int i = 1; i < N; i++) { double* p = v + i * 6 - 6, u = p + 6; double l = b->Len[i - 1], c = Math.Cos(s->Q[i]), n = Math.Sin(s->Q[i]), lx = p[3], ly = p[4] - p[2] * l, lz = p[5] + p[1] * l; u[0] = c * p[0] - n * p[2]; u[1] = p[1] + s->Qd[i]; u[2] = n * p[0] + c * p[2]; u[3] = c * lx - n * lz; u[4] = ly; u[5] = n * lx + c * lz; }
        }

        static void Sub(SpineState* s, SpineShape* b, SpineInput* input, SpineOutput* o, double* R, double* P, double* v, double* force, double2 fins, double dt)
        {
            double* IA = stackalloc double[N * 36], pA = stackalloc double[N * 6], U = stackalloc double[N * 6], D = stackalloc double[N], uu = stackalloc double[N], cc = stackalloc double[N * 6], acc = stackalloc double[N * 6], wet = stackalloc double[N];
            double* h = stackalloc double[6]; Velocities(s, b, v); double3 flow = input->Flow; double burst = Clamp((s->Beat * Math.Sqrt(b->L / .5) - 3) / 2.5, 0, 1), strength = input->Strength * (1 + .8 * burst), allWet = 0;
            for (int k = 0; k < N * 6; k++) cc[k] = 0; for (int k = 0; k < N; k++) wet[k] = 0;
            for (int i = 1; i < N; i++) { double* u = v + i * 6, c = cc + i * 6; double w = s->Qd[i]; c[0] = -u[2] * w; c[2] = u[0] * w; c[3] = -u[5] * w; c[5] = u[3] * w; }
            // 1. Every force on every bone.
            for (int i = 0; i < N; i++)
            {
                double* I = IA + i * 36, p = pA + i * 6, u = v + i * 6, r = R + i * 9, at = P + i * 3; double m = b->M[i], cx = b->Com[i], mc = m * cx;
                for (int k = 0; k < 36; k++) I[k] = 0; I[0] = b->I[i * 3]; I[7] = b->I[i * 3 + 1]; I[14] = b->I[i * 3 + 2]; I[11] = -mc; I[31] = -mc; I[16] = mc; I[26] = mc; I[21] = I[28] = I[35] = m;
                for (int q = 0; q < 6; q++) { double t = 0; for (int k = 0; k < 6; k++) t += I[q * 6 + k] * u[k]; h[q] = t; }
                double a = u[0], bb = u[1], c = u[2], x = u[3], y = u[4], z = u[5];
                p[0] = bb * h[2] - c * h[1] + y * h[5] - z * h[4]; p[1] = c * h[0] - a * h[2] + z * h[3] - x * h[5]; p[2] = a * h[1] - bb * h[0] + x * h[4] - y * h[3]; p[3] = bb * h[5] - c * h[4]; p[4] = c * h[3] - a * h[5]; p[5] = a * h[4] - bb * h[3];
                double fx = 0, fy = 0, fz = 0, wx = 0, wy = 0, wz = 0, tx = 0, ty = 0, tz = 0, gx = -r[3] * G, gy = -r[4] * G, gz = -r[5] * G, lift = m / K * (1 - b->Weight), fr = r[0] * flow.x + r[3] * flow.y + r[6] * flow.z, fu = r[1] * flow.x + r[4] * flow.y + r[7] * flow.z, fs = r[2] * flow.x + r[5] * flow.y + r[8] * flow.z;
                for (int k = 0; k < K; k++)
                {
                    int j = i * K + k; double sx = b->SX[j], sh = b->SH[j], sw = b->SW[j], ds = b->SDs[j], py = at[1] + r[3] * sx, half = sh * .5 * Math.Abs(r[4]) + sw * .5 * Math.Abs(r[5]) + .004, w = Clamp((input->SurfaceY - py + half) / (2 * half), 0, 1); wet[i] += w / K;
                    double bx = -gx * lift * w, by = -gy * lift * w, bz = -gz * lift * w; fx += bx; fy += by; fz += bz; ty -= sx * bz; tz += sx * by; // the water carries most of its weight
                    double deep = input->BottomY + half - py; if (deep > 0)
                    {   // Lying on or dragging over the bottom: a springy push up, and friction.
                        double vy0 = r[3] * x + r[4] * (y + c * sx) + r[5] * (z - bb * sx), push = Math.Max(0, m / K * (6e3 * Math.Min(deep, .05) - 90 * vy0)), vx0 = r[0] * x + r[1] * (y + c * sx) + r[2] * (z - bb * sx), vz0 = r[6] * x + r[7] * (y + c * sx) + r[8] * (z - bb * sx), slide = Math.Sqrt(vx0 * vx0 + vz0 * vz0) + .02, rub = -.5 * push / slide;
                        double X = rub * vx0, Z = rub * vz0, lx = r[0] * X + r[3] * push + r[6] * Z, ly = r[1] * X + r[4] * push + r[7] * Z, lz = r[2] * X + r[5] * push + r[8] * Z; fx += lx; fy += ly; fz += lz; ty -= sx * lz; tz += sx * ly;
                    }
                    if (input->Room > 0)
                    {   // Steel, felt the same way.
                        float4 wall = i < 3 ? input->Wall0 : i < 8 ? input->Wall1 : input->Wall2; double px = at[0] + r[0] * sx, pz = at[2] + r[6] * sx, sunk = input->Room - (wall.x * px + wall.y * py + wall.z * pz + wall.w);
                        if (sunk > 0)
                        {
                            double wny = r[1] * wall.x + r[4] * wall.y + r[7] * wall.z, wnz = r[2] * wall.x + r[5] * wall.y + r[8] * wall.z, wnx = r[0] * wall.x + r[3] * wall.y + r[6] * wall.z, vy1 = y + c * sx, vz1 = z - bb * sx, vn = x * wnx + vy1 * wny + vz1 * wnz, push = Math.Max(0, m / K * (6e3 * Math.Min(sunk, .1) - (90 + input->Swallow) * (vn - wall.x * input->Moves.x - wall.y * input->Moves.y - wall.z * input->Moves.z)));
                            double sxv = x - vn * wnx, syv = vy1 - vn * wny, szv = vz1 - vn * wnz, rub = .5 * push / (Math.Sqrt(sxv * sxv + syv * syv + szv * szv) + .02), lx = push * wnx - rub * sxv, ly = push * wny - rub * syv, lz = push * wnz - rub * szv; fx += lx; fy += ly; fz += lz; ty -= sx * lz; tz += sx * ly;
                        }
                    }
                    if (w <= 0) continue;
                    if (w < 1)
                    {   // A part that dives in sets the water beside it moving. That costs it speed; otherwise it would get the water's motion for nothing.
                        double fall = -(r[3] * x + r[4] * (y + c * sx) + r[5] * (z - bb * sx)), more = Math.Max(0, fall) / (2 * half) * dt, ez1 = b->SMz[j] * more, ey1 = b->SMy[j] * more, vy1 = y + c * sx - fu, vz1 = z - bb * sx - fs; fy -= ey1 / dt * vy1; fz -= ez1 / dt * vz1; ty += sx * ez1 / dt * vz1; tz -= sx * ey1 / dt * vy1;
                        I[7] += ez1 * sx * sx; I[11] -= ez1 * sx; I[31] -= ez1 * sx; I[35] += ez1; I[14] += ey1 * sx * sx; I[16] += ey1 * sx; I[26] += ey1 * sx; I[28] += ey1;
                    }
                    double uu0 = x - fr, vy = y + c * sx - fu, vz = z - bb * sx - fs, mz = b->SMz[j] * w, my = b->SMy[j] * w;
                    // Water that has to move aside with the body joins its inertia.
                    I[0] += Rho * Math.PI / 8 * Math.Pow(sh * .5, 4) * ds * w; I[7] += mz * sx * sx; I[11] -= mz * sx; I[31] -= mz * sx; I[35] += mz; I[14] += my * sx * sx; I[16] += my * sx; I[26] += my * sx; I[28] += my;
                    double ez = mz * vz, ey = my * vy, Fx = -(ez * bb - ey * c), Fy = ez * a, Fz = -ey * a, cr = Math.Sqrt(vy * vy + vz * vz), kd = .5 * Rho * 1.1 * (i >= 9 ? b->Sweep : 1) * ds * w * cr; Fz -= kd * sh * vz; Fy -= kd * sw * vy;
                    { double dz = kd * sh * dt, dy = kd * sw * dt; I[7] += dz * sx * sx; I[11] -= dz * sx; I[31] -= dz * sx; I[35] += dz; I[14] += dy * sx * sx; I[16] += dy * sx; I[26] += dy * sx; I[28] += dy; } // the drag as it will be at the end of the step, which keeps hard yanks stable
                    Fx -= .5 * Rho * .018 * b->SPer[j] * ds * w * Math.Sqrt(uu0 * uu0 + vy * vy + vz * vz) * uu0; tx -= .5 * Rho * 1.2 * ds * w * Math.Pow(sh * .5, 4) * .5 * (Math.Abs(a) + .5) * a;
                    fx += Fx; fy += Fy; fz += Fz; wx += Fx; wy += Fy; wz += Fz; ty -= sx * Fz; tz += sx * Fy;
                }
                allWet += wet[i] * m / b->Mass; fx += m * gx; fy += m * gy; fz += m * gz; ty -= cx * m * gz; tz += cx * m * gy;
                if (i == 0)
                {   // The line pulls at the corner of the mouth.
                    double3 F = input->LineN; double lx = r[0] * F.x + r[3] * F.y + r[6] * F.z, ly = r[1] * F.x + r[4] * F.y + r[7] * F.z, lz = r[2] * F.x + r[5] * F.y + r[8] * F.z, mx = -b->PullAt; fx += lx; fy += ly; fz += lz; ty -= mx * lz; tz += mx * ly; tx += fins.x * wet[0]; tz += fins.y * wet[0];
                }
                p[0] -= tx; p[1] -= ty; p[2] -= tz; p[3] -= fx; p[4] -= fy; p[5] -= fz; force[i * 3] = r[0] * wx + r[1] * wy + r[2] * wz; force[i * 3 + 1] = r[3] * wx + r[4] * wy + r[5] * wz; force[i * 3 + 2] = r[6] * wx + r[7] * wy + r[8] * wz;
            }
            // Lighthill: water gathered along the body is let go at the tail.
            double q0 = 0, q1 = 0, q2 = 0;
            for (int i = 0; i < N; i++)
            {
                double* u = v + i * 6, r = R + i * 9, p = pA + i * 6; double l = b->Len[i], along = u[3] - (r[0] * flow.x + r[3] * flow.y + r[6] * flow.z), wy = u[4] - u[2] * l - (r[1] * flow.x + r[4] * flow.y + r[7] * flow.z), wz = u[5] + u[1] * l - (r[2] * flow.x + r[5] * flow.y + r[8] * flow.z), up = Math.Max(0, along), k2 = (wy * wy + wz * wz) / (4 * (up * up + .25)), on = up / (up + .08), k3 = (up * up + wy * wy + wz * wz) / 16, held = wet[i] / (1 + k2 * k2 + k3 * k3), mz = b->EdgeZ[i + 1] * held, my = b->EdgeY[i + 1] * held; // the theory needs water that follows the body; broadside, past about 60 degrees, or when a yank throws it faster than 4 m/s, it breaks away and only drag is left [E]
                double o0 = .5 * (mz * wz * wz + my * wy * wy) * on, o1 = -my * up * wy, o2 = -mz * up * wz, ax = 0, ay = 0, az = 0; if (i > 0) { double c = Math.Cos(s->Q[i]), n = Math.Sin(s->Q[i]); ax = c * q0 - n * q2; ay = q1; az = n * q0 + c * q2; }
                double Fx = o0 - ax, Fy = o1 - ay, Fz = o2 - az, xm = -l / 2; p[3] -= Fx; p[4] -= Fy; p[5] -= Fz; p[1] += xm * Fz; p[2] -= xm * Fy; force[i * 3] += r[0] * Fx + r[1] * Fy + r[2] * Fz; force[i * 3 + 1] += r[3] * Fx + r[4] * Fy + r[5] * Fz; force[i * 3 + 2] += r[6] * Fx + r[7] * Fy + r[8] * Fz; double keep = b->Keeps[i]; q0 = o0 * keep; q1 = o1 * keep; q2 = o2 * keep;
            }
            // 2. Tail to head: gather inertia and forces.
            double power = 0; double* Ia = stackalloc double[36], T = stackalloc double[36], X6 = stackalloc double[36], pa = stackalloc double[6];
            for (int i = N - 1; i > 0; i--)
            {
                double* I = IA + i * 36, p = pA + i * 6, u = U + i * 6, c = cc + i * 6; for (int r = 0; r < 6; r++) u[r] = I[r * 6 + 1]; double qi = s->Q[i], qd = s->Qd[i], t = 0, tv = 0;
                if (i < N - 1) { double ph = s->Phase + b->WavePhase[i], A = s->Swing * b->WaveAmp[i]; t = A * Math.Cos(ph) + s->Bend / (N - 2); tv = -A * 2 * Math.PI * s->Beat * Math.Sin(ph); }
                double kp = b->TauMax[i] * 9, kd = kp * .03, tau = kp * (t - qi - dt * qd) + kd * (tv - qd), soft = kd * dt + kp * dt * dt, lim = b->TauMax[i] * strength * Math.Max(.15, 1 - Math.Max(0, Math.Sign(tau) * qd) / 22); // Hill: muscle weakens as it shortens faster
                if (Math.Abs(tau) > lim) { double k = lim / Math.Abs(tau); tau *= k; soft *= k; }
                power += Math.Max(0, tau * qd); tau += -b->Stiff[i] * (qi + dt * qd) - b->Damp[i] * qd; soft += b->Damp[i] * dt + b->Stiff[i] * dt * dt;
                double over = Math.Abs(qi) - .42; if (over > 0) { double k = 60 * (b->TauMax[i] + .02); tau -= Math.Sign(qi) * k * over + k * .01 * qd; soft += k * .01 * dt + k * dt * dt; }
                D[i] = u[1] + soft; uu[i] = tau - p[1]; for (int r = 0; r < 6; r++) for (int k = 0; k < 6; k++) Ia[r * 6 + k] = I[r * 6 + k] - u[r] * u[k] / D[i];
                for (int r = 0; r < 6; r++) { double w = p[r] + u[r] * uu[i] / D[i]; for (int k = 0; k < 6; k++) w += Ia[r * 6 + k] * c[k]; pa[r] = w; }
                ToParent(Ia, pa, Math.Cos(qi), Math.Sin(qi), b->Len[i - 1], IA + i * 36 - 36, pA + i * 6 - 6, X6, T);
            }
            Solve(IA, pA, acc);
            for (int i = 1; i < N; i++)
            {
                double* p = acc + i * 6 - 6, a = p + 6, c = cc + i * 6, u = U + i * 6; double l = b->Len[i - 1], cs = Math.Cos(s->Q[i]), sn = Math.Sin(s->Q[i]), lx = p[3], ly = p[4] - p[2] * l, lz = p[5] + p[1] * l;
                a[0] = cs * p[0] - sn * p[2] + c[0]; a[1] = p[1]; a[2] = sn * p[0] + cs * p[2] + c[2]; a[3] = cs * lx - sn * lz + c[3]; a[4] = ly; a[5] = sn * lx + cs * lz + c[5]; double w = uu[i]; for (int k = 0; k < 6; k++) w -= u[k] * a[k]; double qdd = w / D[i]; a[1] += qdd; s->Qd[i] += qdd * dt; s->Q[i] += s->Qd[i] * dt;
            }
            // 3. Move.
            // The nose's speed is carried in world axes, because turning it along with a spinning head in small steps would add speed from nowhere.
            double wx0 = s->V[0], wy0 = s->V[1], wz0 = s->V[2], ux = s->V[3] + (acc[3] + wy0 * s->V[5] - wz0 * s->V[4]) * dt, uy = s->V[4] + (acc[4] + wz0 * s->V[3] - wx0 * s->V[5]) * dt, uz = s->V[5] + (acc[5] + wx0 * s->V[4] - wy0 * s->V[3]) * dt;
            double3 go = new double3(R[0] * ux + R[1] * uy + R[2] * uz, R[3] * ux + R[4] * uy + R[5] * uz, R[6] * ux + R[7] * uy + R[8] * uz); s->Pos += go * dt;
            for (int k = 0; k < 3; k++) s->V[k] += acc[k] * dt; { double spin = s->V[0] * s->V[0] + s->V[1] * s->V[1] + s->V[2] * s->V[2], lose = 1 / (1 + dt * spin / 1000); for (int k = 0; k < 3; k++) s->V[k] *= lose; } // flesh and slime eat a wild spin; at 10 rad/s it is a tenth per second [E]
            double hx = s->V[0] * dt / 2, hy = s->V[1] * dt / 2, hz = s->V[2] * dt / 2, Qx = s->Qx, Qy = s->Qy, Qz = s->Qz, Qw = s->Qw, nx = Qx + Qw * hx + Qy * hz - Qz * hy, ny = Qy + Qw * hy + Qz * hx - Qx * hz, nz = Qz + Qw * hz + Qx * hy - Qy * hx, nw = Qw - Qx * hx - Qy * hy - Qz * hz, len = Math.Sqrt(nx * nx + ny * ny + nz * nz + nw * nw); s->Qx = nx / len; s->Qy = ny / len; s->Qz = nz / len; s->Qw = nw / len;
            Turn(s, R); s->V[3] = R[0] * go.x + R[3] * go.y + R[6] * go.z; s->V[4] = R[1] * go.x + R[4] * go.y + R[7] * go.z; s->V[5] = R[2] * go.x + R[5] * go.y + R[8] * go.z;
            o->MusclePower += (float)(power / b->Steps); o->Wet = (float)allWet;
        }

        /// <summary>Carries a bone's inertia and forces to the one before it.</summary>
        static void ToParent(double* I, double* p, double c, double s, double l, double* Ip, double* pp, double* X, double* T)
        {
            for (int k = 0; k < 36; k++) X[k] = 0; X[0] = c; X[2] = -s; X[7] = 1; X[12] = s; X[14] = c; X[21] = c; X[23] = -s; X[28] = 1; X[33] = s; X[35] = c; X[19] = -s * l; X[26] = -l; X[31] = c * l;
            for (int r = 0; r < 6; r++) for (int k = 0; k < 6; k++) { double t = 0; for (int j = 0; j < 6; j++) t += I[r * 6 + j] * X[j * 6 + k]; T[r * 6 + k] = t; }
            for (int r = 0; r < 6; r++) { for (int k = 0; k < 6; k++) { double t = 0; for (int j = 0; j < 6; j++) t += X[j * 6 + r] * T[j * 6 + k]; Ip[r * 6 + k] += t; } double w = 0; for (int j = 0; j < 6; j++) w += X[j * 6 + r] * p[j]; pp[r] += w; }
        }
        /// <summary>a = -I^-1 p, by Cholesky.</summary>
        static void Solve(double* I, double* p, double* a)
        {
            double* C = stackalloc double[36]; for (int k = 0; k < 36; k++) C[k] = 0;
            for (int i = 0; i < 6; i++) for (int j = 0; j <= i; j++) { double s = I[i * 6 + j]; for (int k = 0; k < j; k++) s -= C[i * 6 + k] * C[j * 6 + k]; C[i * 6 + j] = i == j ? Math.Sqrt(Math.Max(s, 1e-12)) : s / C[j * 6 + j]; }
            for (int i = 0; i < 6; i++) { double s = -p[i]; for (int k = 0; k < i; k++) s -= C[i * 6 + k] * a[k]; a[i] = s / C[i * 6 + i]; }
            for (int i = 5; i >= 0; i--) { double s = a[i]; for (int k = i + 1; k < 6; k++) s -= C[k * 6 + i] * a[k]; a[i] = s / C[i * 6 + i]; }
        }
    }
}
