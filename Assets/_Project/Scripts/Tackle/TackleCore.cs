using System.Runtime.InteropServices;
using Unity.Burst;
using Unity.Mathematics;

namespace Leviathan.Tackle
{
    /// <summary>How the spool may turn in this step.</summary>
    public enum SpoolMode : int { /** Holds, or follows the handle. */ Held, /** The drag slips, or free spool. */ Turning }

    /// <summary>
    /// Everything the solver reads and writes for one rod, in one block of plain memory so that Burst can run it.
    /// Line nodes are numbered from the bottom up: 0 sinker base, 1 sinker eye, 2 bait tail, 3 hook, 4..6 leader, 7 swivel, 8.. main line.
    /// Segment i joins node i to node Parent[i]. The segment above the top node is special: it runs from there through the tip and the guides to the reel.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct CoreData
    {
        public const int SinkerBase = 0, SinkerEye = 1, BaitTail = 2, Hook = 3, LeaderTop = 6, Swivel = 7, FirstLine = 8, MaxNodes = 160, MaxRod = 24, MaxGuides = 12, Band = 12;

        public double H, HistoryH; public int Top, RodCount, GuideCount, Iterations; public double Residual; /** Metres: a step is solved when nothing moves further than this in a round. */ public double Tolerance;

        // Line and rig nodes. X0 and V0 are one step back, X1 and V1 two.
        public double3* X, X0, X1, V0, V1, Flow; public double* PointMass, PointVolume, Wet, Radius; public int* Parent;
        // Segments, from node i to its parent.
        public double* SegL, SegEA, SegWidth, SegCd, SegAxial, SegMass, SegArea, SegAdded, SegTau, SegT;
        // Contact: a plane for the bottom and one for solid things, per node; and one for solid things where each segment comes closest to them, MidAt of the way along. Height over the plane = dot(N, x) - D.
        public double3* BedN, SolidN, MidN, BedAnchor, SolidAnchor; public double* BedD, SolidD, MidD, BedForce, SolidForce, MidForce, MidAt, MidGrip; public int* BedHeld, SolidHeld;
        public double BedK, BedMu, BedChi, SolidK, SolidMu, SolidChi;
        // A node held by a crevice or a fish's mouth.
        public double3* PinAt; public double* PinK;
        // Rod. Node 0 is where the grip ends; its place and direction are given.
        public double3* R, R0, R1, RV0, RV1, RAcc; public double* RodK, RodMass, RodStrain, RodOuter; public int* Guide;
        public double3 Axis, Axis0, Axis1, ReelPoint; public double RodSeg, RodAxialK, RodTau;
        // Reel. S is the line that has left the spool, all of it above the top node.
        public double S, S0, SpoolV, SpoolMass, SpoolFriction, SpoolTarget, TopEA, TopTau, GuideMu, LineSpeed; public SpoolMode Mode;
        // Results.
        public double TipTension, ReelTension, PathLength, FreeLength; public double3 HookPull, PinForce;
        // Scratch.
        public double3x3* Dg, Eg; public double3* Fg, Gg, Z1, Z2, MoveX, KeptF; public double* BandA, RodF, RodG, MoveR, KeptR; public double MoveS, KeptS, Downhill;

        public const double WaterRho = 1025, AirRho = 1.225, Gravity = 9.81;
    }

    /// <summary>
    /// One time step for rod, line, rig and spool together. Every spring is solved in the same system, so the light line, the heavy sinker and the stiff
    /// blank can't shake each other apart. Newton steps on the exact forces; the matrix is a tree (rig, leader, line) ending in a narrow band (rod), so the cost grows
    /// only with the number of nodes. Time stepping is BDF2, which leaves the swing of a rod tip alone and kills the ringing of braid.
    /// </summary>
    [BurstCompile(FloatMode = FloatMode.Default)]
    public static unsafe class TackleCore
    {
        [BurstCompile(FloatMode = FloatMode.Default)]
        public static void Step(CoreData* c)
        {
            double h = c->H; int nr = c->RodCount;
            if (math.abs(h - c->HistoryH) > 1e-12) Restart(c, h); // a new step length can't use the old spacing of the history
            for (int i = 0; i <= c->Top; i++) c->X[i] = c->PinK[i] > 1e7 ? c->PinAt[i] : c->X0[i] + h * c->V0[i];
            for (int i = 1; i <= nr; i++) c->R[i] = c->R0[i] + h * c->RV0[i];
            c->S = c->Mode == SpoolMode.Held ? c->SpoolTarget : c->S0 + h * c->SpoolV;
            int it = 0; double step = 1;
            for (; it < 40 && step > c->Tolerance; it++)
            {
                Assemble(c);
                // Line that goes taut and slack inside one step makes a full Newton move overshoot. Follow the last move back to where the forces along it balance.
                if (it > 0) { double lo = 0, hi = 1, at = 1, g0 = c->Downhill, g = Pulling(c); for (int k = 0; k < 8 && (g > 0.3 * -g0 || at < 1 && g < 0.5 * g0); k++) { if (g > 0) hi = at; else lo = at; double to = k < 3 && g > 0 && lo == 0 ? math.clamp(at * g0 / (g0 - g), 0.05 * at, 0.9 * at) : 0.5 * (lo + hi); Shift(c, to - at); at = to; Assemble(c); g = Pulling(c); } }
                step = Solve(c);
            }
            c->Iterations = it; c->Residual = step;
            Tensions(c);
        }

        /// <summary>Force along the last move: below zero while moving on still helps.</summary>
        static double Pulling(CoreData* c) { double g = SpoolForce(c) * c->MoveS; for (int i = 0; i <= c->Top; i++) g += math.dot(c->Fg[i], c->MoveX[i]); for (int i = 0; i < 3 * c->RodCount; i++) g += c->RodF[i] * c->MoveR[i]; return g; }
        static void Shift(CoreData* c, double by) { c->S += c->MoveS * by; for (int i = 0; i <= c->Top; i++) c->X[i] += c->MoveX[i] * by; for (int i = 1; i <= c->RodCount; i++) { double* m = c->MoveR + 3 * (i - 1); c->R[i] += new double3(m[0], m[1], m[2]) * by; } }
        static double SpoolForce(CoreData* c) => c->Mode == SpoolMode.Held ? 0 : c->SpoolMass / (c->H * c->H) * (c->S - c->S0 - c->H * c->SpoolV) + c->SpoolFriction - c->ReelTension;

        /// <summary>Keeps the step: contact points that slid move along, and the history shifts.</summary>
        [BurstCompile(FloatMode = FloatMode.Default)]
        public static void Accept(CoreData* c)
        {
            double h = c->H, k = 1.5 / h;
            for (int i = 0; i <= c->Top; i++)
            {
                double3 v = k * c->X[i] - (2 * c->X0[i] - 0.5 * c->X1[i]) / h, scrapF = 0; double3x3 scrapD = double3x3.zero;
                c->BedForce[i] = Contact(ref scrapF, ref scrapD, c->X[i], v, k, c->BedN[i], c->BedD[i], c->Radius[i], c->BedK, c->BedMu * c->BedForce[i], c->BedChi, ref c->BedAnchor[i], ref c->BedHeld[i], true);
                c->SolidForce[i] = Contact(ref scrapF, ref scrapD, c->X[i], v, k, c->SolidN[i], c->SolidD[i], c->Radius[i], c->SolidK, c->SolidMu * c->SolidForce[i], c->SolidChi, ref c->SolidAnchor[i], ref c->SolidHeld[i], true);
                c->MidGrip[i] = i < c->Top ? 0.3 * c->MidForce[i] : 0; c->V1[i] = c->V0[i]; c->V0[i] = v; c->X1[i] = c->X0[i]; c->X0[i] = c->X[i];
            }
            for (int i = 0; i <= c->RodCount; i++)
            {
                double3 v = k * c->R[i] - (2 * c->R0[i] - 0.5 * c->R1[i]) / h;
                c->RAcc[i] = (1.5 * v - 2 * c->RV0[i] + 0.5 * c->RV1[i]) / h;
                c->RV1[i] = c->RV0[i]; c->RV0[i] = v; c->R1[i] = c->R0[i]; c->R0[i] = c->R[i];
            }
            c->Axis1 = c->Axis0; c->Axis0 = c->Axis;
            c->SpoolV = (c->S - c->S0) / h; c->S0 = c->S;
        }

        /// <summary>Makes the history look like steady motion at step length h.</summary>
        static void Restart(CoreData* c, double h)
        {
            for (int i = 0; i <= c->Top; i++) { c->X1[i] = c->X0[i] - h * c->V0[i]; c->V1[i] = c->V0[i]; }
            for (int i = 0; i <= c->RodCount; i++) { c->R1[i] = c->R0[i] - h * c->RV0[i]; c->RV1[i] = c->RV0[i]; }
            if (c->HistoryH > 0) c->Axis1 = c->Axis0 - (c->Axis0 - c->Axis1) * (h / c->HistoryH);
            c->HistoryH = h;
        }

        // ---- small matrix helpers ------------------------------------------------------------------------------------

        static double3x3 Outer(double3 a, double3 b) => new double3x3(a * b.x, a * b.y, a * b.z);
        static double3x3 Scaled(double s) => new double3x3(s, 0, 0, 0, s, 0, 0, 0, s);
        /// <summary>s along everything, plus a along the unit vector t.</summary>
        static double3x3 Along(double s, double a, double3 t) => Scaled(s) + Outer(t * a, t);
        static double3x3 Inverse(in double3x3 m)
        {
            double3 a = math.cross(m.c1, m.c2), b = math.cross(m.c2, m.c0), d = math.cross(m.c0, m.c1); double det = 1.0 / math.dot(m.c0, a);
            return math.transpose(new double3x3(a * det, b * det, d * det));
        }

        // ---- forces --------------------------------------------------------------------------------------------------

        /// <summary>Stretch, as a share of the length, that beds the strands in; and the metres a held point gives before it slides.</summary>
        const double Toe = 3e-4, Give = 1e-4;

        /// <summary>
        /// A surface pushes back like a damped spring, and holds sideways with an elastic grip that slides once the pull passes friction.
        /// A resting sinker therefore truly rests: it doesn't creep and it doesn't shiver.
        /// </summary>
        static double Contact(ref double3 f, ref double3x3 d, double3 x, double3 v, double k, double3 n, double plane, double radius, double stiff, double grip, double chi, ref double3 anchor, ref int held, bool keep)
        {
            double pen = radius - (math.dot(n, x) - plane), force = 0;
            if (pen > 0)
            {
                double damp = 1 - chi * math.dot(n, v), factor = math.clamp(damp, 0, 4); force = stiff * pen * factor;
                f -= n * force; double slope = stiff * factor + (damp > 0 && damp < 4 ? stiff * pen * chi * k : 0); d += Outer(n * slope, n);
            }
            // The most that friction holds comes from the load one step ago, 4 ms back. With the load of this very step the solver would chase two unknowns that feed each other.
            if (held != 0 && grip > 0)
            {
                double3 away = x - anchor; away -= n * math.dot(n, away); double reach = math.length(away), give = math.max(grip / stiff, Give), k1 = grip / give;
                if (reach <= give) { f += away * k1; d += Along(k1, -k1, n); if (keep) anchor = x - away; }
                else
                {
                    double3 dir = away / reach; f += dir * grip; d += Scaled(grip / reach) + Outer(n * (-grip / reach), n) + Outer(dir * (-grip / reach), dir);
                    if (keep) anchor = x - dir * give;
                }
            }
            else if (keep) anchor = x;
            if (keep) held = force > 0 ? 1 : 0;
            return force;
        }

        /// <summary>Water or air pushing on half a segment: across it like on a cylinder, along it as skin friction.</summary>
        static void Drag(ref double3 f, ref double3x3 d, double3 v, double k, double3 t, double3 flow, double wet, double width, double half, double cd, double axial)
        {
            double rho = math.lerp(CoreData.AirRho, CoreData.WaterRho, wet), nu = math.lerp(1.5e-5, 1.2e-6, wet); double3 rel = v - flow; double along = math.dot(rel, t); double3 side = rel - t * along; double s = math.length(side);
            if (s > 1e-9)
            {
                double grow = 1; if (cd <= 0) { double small = 10 * math.pow(math.max(1e-3, s * width / nu), -2.0 / 3.0); cd = 1 + small; grow = (1 + small / 3) / cd; } // White's fit for a cylinder
                double q = 0.5 * rho * cd * width * half * s; f += side * q; double3 u = side / s;
                d += Scaled(q * k) + Outer(t * (-q * k), t) + Outer(u * (q * k * grow), u);
            }
            double qa = 0.25 * rho * axial * math.abs(along); f += t * (qa * along); d += Outer(t * (2 * qa * k), t);
        }

        static void Assemble(CoreData* c)
        {
            double h = c->H, k = 1.5 / h; int top = c->Top, nr = c->RodCount;
            for (int i = 0; i <= top; i++) { c->Dg[i] = double3x3.zero; c->Eg[i] = double3x3.zero; c->Fg[i] = 0; c->Gg[i] = 0; }
            int n = 3 * nr; for (int i = 0; i < n * CoreData.Band; i++) c->BandA[i] = 0; for (int i = 0; i < n; i++) { c->RodF[i] = 0; c->RodG[i] = 0; }

            // Each node: inertia, weight, contact, pins.
            double freeRest = math.max(0.02, c->S - c->PathLength);
            for (int i = 0; i <= top; i++)
            {
                double3 x = c->X[i], v = k * x - (2 * c->X0[i] - 0.5 * c->X1[i]) / h, a = (1.5 * v - 2 * c->V0[i] + 0.5 * c->V1[i]) / h; double rho = math.lerp(CoreData.AirRho, CoreData.WaterRho, c->Wet[i]);
                double m = c->PointMass[i], vol = c->PointVolume[i]; double3 f = 0; double3x3 d = double3x3.zero;
                double half = 0.5 * (i < top ? c->SegL[i] : freeRest); m += c->SegMass[i] * half; vol += c->SegArea[i] * half;
                // Halves of the segments below are added by those segments.
                f += a * m; d += Scaled(m * k * k); f.y += (m - rho * vol) * CoreData.Gravity;
                Contact(ref f, ref d, x, v, k, c->BedN[i], c->BedD[i], c->Radius[i], c->BedK, c->BedMu * c->BedForce[i], c->BedChi, ref c->BedAnchor[i], ref c->BedHeld[i], false);
                Contact(ref f, ref d, x, v, k, c->SolidN[i], c->SolidD[i], c->Radius[i], c->SolidK, c->SolidMu * c->SolidForce[i], c->SolidChi, ref c->SolidAnchor[i], ref c->SolidHeld[i], false);
                if (c->PinK[i] > 0) { f += (x - c->PinAt[i]) * c->PinK[i]; d += Scaled(c->PinK[i]); }
                c->Fg[i] += f; c->Dg[i] += d;
            }

            // Each segment: stretch, its push through the water at both ends, and contact at its middle.
            for (int i = 0; i < top; i++)
            {
                int p = c->Parent[i]; double3 e = c->X[p] - c->X[i]; double len = math.max(1e-6, math.length(e)); double3 t = e / len;
                double3 vi = k * c->X[i] - (2 * c->X0[i] - 0.5 * c->X1[i]) / h, vp = k * c->X[p] - (2 * c->X0[p] - 0.5 * c->X1[p]) / h;
                double L = c->SegL[i], stiff = c->SegEA[i] / L, tau = c->SegTau[i], T = Pull(stiff, tau, L, len - L, math.dot(vp - vi, t), i == CoreData.SinkerBase, k, out double slope); c->SegT[i] = T;
                c->Fg[i] -= t * T; c->Fg[p] += t * T;
                double3x3 K = Along(math.max(0, T) / len, slope - math.max(0, T) / len, t);
                // The spot of the segment that is closest to something solid. Friction uses the load of the last step, as at the nodes.
                double part = c->MidAt[i], rest = 1 - part; double3 mn = c->MidN[i]; double pen = 0.0005 - (math.dot(mn, rest * c->X[i] + part * c->X[p]) - c->MidD[i]), grip = c->MidGrip[i]; c->MidForce[i] = 0; double3x3 Km = double3x3.zero; double3 push = 0;
                if (pen > 0) { double N = c->MidForce[i] = c->SolidK * pen; push = -mn * N; Km = Outer(mn * c->SolidK, mn); }
                if (grip > 0)
                {
                    double3 vm = rest * vi + part * vp; vm -= mn * math.dot(vm, mn); double reg = math.sqrt(math.lengthsq(vm) + 1e-4), mu = grip / reg; push += vm * mu;
                    Km += (Along(1, -1, mn) - Outer(vm / reg, vm / reg)) * (mu * k);
                }
                c->Fg[i] += push * rest; c->Fg[p] += push * part;
                c->Dg[i] += K + Km * (rest * rest); c->Dg[p] += K + Km * (part * part); c->Eg[i] = Km * (rest * part) - K;
                // Mass of the half that belongs to the parent, and added mass across the segment for both ends.
                double3 ap = (1.5 * vp - 2 * c->V0[p] + 0.5 * c->V1[p]) / h, ai = (1.5 * vi - 2 * c->V0[i] + 0.5 * c->V1[i]) / h; double mp = c->SegMass[i] * L * 0.5, rhoP = math.lerp(CoreData.AirRho, CoreData.WaterRho, c->Wet[p]);
                c->Fg[p] += ap * mp; c->Fg[p].y += (mp - rhoP * c->SegArea[i] * L * 0.5) * CoreData.Gravity; c->Dg[p] += Scaled(mp * k * k);
                // Slack line folds, and its two ends can meet. It is a loose loop then and has no direction for the water to tell across from along.
                double3 w = e / math.max(len, 0.25 * L);
                double add = c->SegAdded[i] * L * 0.5 * CoreData.WaterRho, addI = add * c->Wet[i], addP = add * c->Wet[p];
                c->Fg[i] += (ai - w * math.dot(ai, w)) * addI; c->Dg[i] += Along(addI * k * k, -addI * k * k, w); c->Fg[p] += (ap - w * math.dot(ap, w)) * addP; c->Dg[p] += Along(addP * k * k, -addP * k * k, w);
                Drag(ref c->Fg[i], ref c->Dg[i], vi, k, w, c->Flow[i], c->Wet[i], c->SegWidth[i], L * 0.5, c->SegCd[i], c->SegAxial[i] * L);
                Drag(ref c->Fg[p], ref c->Dg[p], vp, k, w, c->Flow[p], c->Wet[p], c->SegWidth[i], L * 0.5, c->SegCd[i], c->SegAxial[i] * L);
            }

            Rod(c, k, h);
            TopLine(c, k, h);
        }

        /// <summary>Pull of a stretched piece. Line never pushes; the sinker's body does both. The line's inner damping grows with its stretch, so that the pull starts from zero when it comes taut.</summary>
        static double Pull(double stiff, double tau, double length, double stretch, double rate, bool solid, double k, out double slope)
        {
            if (solid) { slope = stiff * (1 + tau * k); return stiff * (stretch + tau * rate); }
            if (stretch <= 0) { slope = 0; return 0; }
            double usual = 0.003 * length, more = tau * rate / usual, held = math.clamp(more, -0.5, 1); // The first bit of stretch only beds the strands in, so stiffness grows from nothing instead of jumping. It also spares the solver from finding out one piece at a time which parts are taut.
            double toe = Toe * length, share = math.min(1, stretch / toe), force = stiff * (stretch < toe ? 0.5 * stretch * share : stretch - 0.5 * toe); slope = stiff * share * (1 + held) + (more == held ? force * tau * k / usual : 0); return force * (1 + held);
        }

        static void AddRod(CoreData* c, int a, int b, in double3x3 m)
        {
            if (a < 1 || b < 1) return; if (a < b) { AddRod(c, b, a, math.transpose(m)); return; } // only the lower half is stored
            int r0 = 3 * (a - 1), c0 = 3 * (b - 1); for (int j = 0; j < 3; j++) for (int i = 0; i < 3; i++) { int r = r0 + i, q = c0 + j; if (r >= q) c->BandA[r * CoreData.Band + (r - q)] += m[j][i]; }
        }
        static void AddRodF(CoreData* c, int a, double3 f) { if (a < 1) return; double* p = c->RodF + 3 * (a - 1); p[0] += f.x; p[1] += f.y; p[2] += f.z; }
        static void AddRodG(CoreData* c, int a, double3 f) { if (a < 1) return; double* p = c->RodG + 3 * (a - 1); p[0] += f.x; p[1] += f.y; p[2] += f.z; }
        static double3 RodVel(CoreData* c, int i, double k, double h) => k * c->R[i] - (2 * c->R0[i] - 0.5 * c->R1[i]) / h;

        /// <summary>The blank: stiff links with a bending spring at every joint, exact for large bends. No twist: line and guides are taken to run along its axis.</summary>
        static void Rod(CoreData* c, double k, double h)
        {
            int nr = c->RodCount; double l = c->RodSeg;
            for (int i = 1; i <= nr; i++)
            {
                double m = c->RodMass[i]; double3 a = (1.5 * RodVel(c, i, k, h) - 2 * c->RV0[i] + 0.5 * c->RV1[i]) / h; a.y += CoreData.Gravity; AddRodF(c, i, a * m); AddRod(c, i, i, Scaled(m * k * k));
                double3 e = c->R[i] - c->R[i - 1]; double len = math.max(1e-6, math.length(e)); double3 t = e / len; double T = c->RodAxialK * (len - l);
                double3x3 K = Along(T > 0 ? T / len : 0, c->RodAxialK - (T > 0 ? T / len : 0), t); AddRodF(c, i, t * T); AddRodF(c, i - 1, -t * T); AddRod(c, i, i, K); AddRod(c, i - 1, i - 1, K); AddRod(c, i, i - 1, -K);
            }
            for (int j = 0; j < nr; j++)
            {
                // Joint j sits at node j, between link j (the grip for j = 0) and link j + 1. Its energy is K (1 - cos bend).
                double K = c->RodK[j]; double3 e2 = c->R[j + 1] - c->R[j]; double l2 = math.max(1e-6, math.length(e2)); double3 t2 = e2 / l2, v2 = (RodVel(c, j + 1, k, h) - RodVel(c, j, k, h)); double3 t1, rate1; double l1 = 1;
                if (j == 0) { t1 = c->Axis; rate1 = (1.5 * c->Axis - 2 * c->Axis0 + 0.5 * c->Axis1) / h; }
                else { double3 e1 = c->R[j] - c->R[j - 1]; l1 = math.max(1e-6, math.length(e1)); t1 = e1 / l1; double3 v1 = RodVel(c, j, k, h) - RodVel(c, j - 1, k, h); rate1 = (v1 - t1 * math.dot(t1, v1)) / l1; }
                double3 rate2 = (v2 - t2 * math.dot(t2, v2)) / l2, bend = rate2 - rate1; double cos = math.dot(t1, t2), damp = c->RodTau * K;
                double3 p1 = t2 - t1 * cos, p2 = t1 - t2 * cos;
                // Gradients by the two links, spring plus damping.
                double3 g2 = (-K * p2 + damp * (bend - t2 * math.dot(t2, bend))) / l2, g1 = (-K * p1 - damp * (bend - t1 * math.dot(t1, bend))) / l1; double kd = K + damp * k; double c1 = math.max(cos, 0);
                double3x3 P1 = Along(1, -1, t1), P2 = Along(1, -1, t2);
                double3x3 H22 = (P2 * (K * c1 + damp * k) + (Outer(p2, t2) + Outer(t2, p2)) * K) * (1 / (l2 * l2));
                AddRodF(c, j + 1, g2); AddRodF(c, j, -g2); AddRod(c, j + 1, j + 1, H22); AddRod(c, j, j, H22); AddRod(c, j + 1, j, -H22);
                if (j == 0) continue;
                double3x3 H11 = (P1 * (K * c1 + damp * k) + (Outer(p1, t1) + Outer(t1, p1)) * K) * (1 / (l1 * l1)), H21 = math.mul(P2, P1) * (-kd / (l1 * l2)), H12 = math.transpose(H21);
                AddRodF(c, j, g1); AddRodF(c, j - 1, -g1); AddRod(c, j, j, H11); AddRod(c, j - 1, j - 1, H11); AddRod(c, j, j - 1, -H11);
                // Link 2 is node j+1 minus j, link 1 is node j minus j-1.
                AddRod(c, j + 1, j, H21); AddRod(c, j + 1, j - 1, -H21); AddRod(c, j, j, -H21 - H12); AddRod(c, j, j - 1, H21);
            }
        }

        /// <summary>Line from the top node through the tip and guides to the reel: one spring over the whole path, with less pull behind every guide it rubs on.</summary>
        static void TopLine(CoreData* c, double k, double h)
        {
            int top = c->Top, nr = c->RodCount, ng = c->GuideCount; double3 tip = c->R[nr], x = c->X[top];
            // Path length and speed first, then the pull, then where it acts.
            double3* pts = stackalloc double3[CoreData.MaxGuides + 2]; int* at = stackalloc int[CoreData.MaxGuides + 2]; pts[0] = c->ReelPoint; at[0] = 0; for (int g = 0; g < ng; g++) { at[g + 1] = c->Guide[g]; pts[g + 1] = c->R[c->Guide[g]]; }
            double3 eo = x - tip; double lo = math.max(1e-6, math.length(eo)); double3 uo = eo / lo; double path = 0; for (int g = 0; g < ng; g++) path += math.distance(pts[g], pts[g + 1]);
            double rest = c->S, stiff = c->TopEA / math.max(0.3, rest), len = path + lo; double3 vx = k * x - (2 * c->X0[top] - 0.5 * c->X1[top]) / h, vt = RodVel(c, nr, k, h);
            double T = Pull(stiff, c->TopTau, math.max(0.3, rest), len - rest, math.dot(vx - vt, uo) - (c->S - c->S0) / h, false, k, out double slope);
            c->PathLength = path; c->FreeLength = lo; c->TipTension = T; c->SegT[top] = T;
            c->Fg[top] += uo * T; c->Gg[top] = uo; double3x3 K = Along(T / lo, -T / lo, uo); c->Dg[top] += K; c->Eg[top] = -K; AddRod(c, nr, nr, K);
            double3 outward = uo; double w = 1, sense = math.tanh(c->LineSpeed / 0.02);
            for (int g = ng; g >= 1; g--)
            {
                double3 e = pts[g] - pts[g - 1]; double l = math.max(1e-6, math.length(e)); double3 u = e / l; double wIn = w * math.exp(-sense * c->GuideMu * math.acos(math.clamp(math.dot(u, outward), -1, 1)));
                double3 gf = u * wIn - outward * w; AddRodF(c, at[g], gf * T); AddRodG(c, at[g], gf);
                double3x3 Kg = Along(T * wIn / l, -T * wIn / l, u); AddRod(c, at[g], at[g], Kg); if (g > 1) { AddRod(c, at[g - 1], at[g - 1], Kg); AddRod(c, at[g], at[g - 1], -Kg); }
                outward = u; w = wIn;
            }
            c->ReelTension = T * w; c->Residual = slope; // Solve needs the slope
            // Water and air on the free part, half to the top node; the tip feels nothing worth counting.
            double free = math.max(0.02, math.min(lo, rest - path)); Drag(ref c->Fg[top], ref c->Dg[top], vx, k, uo, c->Flow[top], c->Wet[top], c->SegWidth[top], free * 0.5, c->SegCd[top], c->SegAxial[top] * free);
        }

        // ---- the linear system ---------------------------------------------------------------------------------------

        /// <summary>One Newton step. Returns the largest move of any node in metres.</summary>
        static double Solve(CoreData* c)
        {
            int top = c->Top, nr = c->RodCount, n = 3 * nr; double slope = c->Residual, h = c->H; const int B = CoreData.Band;
            for (int i = 0; i <= top; i++) c->KeptF[i] = c->Fg[i]; for (int i = 0; i < n; i++) c->KeptR[i] = c->RodF[i]; c->KeptS = SpoolForce(c);
            // Up the tree: every node hands its share to the one above it.
            for (int i = 0; i <= top; i++)
            {
                double3x3 inv = Inverse(c->Dg[i]); double3x3 E = c->Eg[i], W = math.mul(inv, E), Et = math.transpose(E), S = math.mul(Et, W); double3 zf = math.mul(inv, c->Fg[i]), zg = math.mul(inv, c->Gg[i]);
                c->Dg[i] = inv; double3 pf = math.mul(Et, zf), pg = math.mul(Et, zg);
                if (i < top) { int p = c->Parent[i]; c->Dg[p] -= S; c->Fg[p] -= pf; c->Gg[p] -= pg; } else { AddRod(c, nr, nr, -S); AddRodF(c, nr, -pf); AddRodG(c, nr, -pg); }
            }
            // The rod: a banded LDL'.
            double* A = c->BandA;
            for (int j = 0; j < n; j++)
            {
                double dj = A[j * B]; if (dj < 1e-9) dj = A[j * B] = 1e-9; int end = math.min(n - 1, j + B - 1);
                for (int r = j + 1; r <= end; r++) { double lr = A[r * B + r - j] / dj; if (lr == 0) continue; for (int q = j + 1; q <= r; q++) A[r * B + r - q] -= lr * A[q * B + q - j]; }
                for (int r = j + 1; r <= end; r++) { double lr = A[r * B + r - j] / dj; A[r * B + r - j] = lr; c->RodF[r] -= lr * c->RodF[j]; c->RodG[r] -= lr * c->RodG[j]; }
            }
            for (int j = n - 1; j >= 0; j--)
            {
                double f = c->RodF[j] / A[j * B], g = c->RodG[j] / A[j * B]; int end = math.min(n - 1, j + B - 1); for (int r = j + 1; r <= end; r++) { double lr = A[r * B + r - j]; f -= lr * c->RodF[r]; g -= lr * c->RodG[r]; }
                c->RodF[j] = f; c->RodG[j] = g;
            }
            // Down the tree again.
            for (int i = top; i >= 0; i--)
            {
                double3 xf, xg; if (i == top) { double* f = c->RodF + 3 * (nr - 1), g = c->RodG + 3 * (nr - 1); xf = new double3(f[0], f[1], f[2]); xg = new double3(g[0], g[1], g[2]); } else { int p = c->Parent[i]; xf = c->Z1[p]; xg = c->Z2[p]; }
                c->Z1[i] = math.mul(c->Dg[i], c->Fg[i] - math.mul(c->Eg[i], xf)); c->Z2[i] = math.mul(c->Dg[i], c->Gg[i] - math.mul(c->Eg[i], xg));
            }
            // The path through the guides ties many nodes to one length. That is a single extra direction, so it is put back in by hand, together with the spool.
            double3 uo = math.normalizesafe(c->X[top] - c->R[nr]); double gz1 = math.dot(uo, c->Z1[top]), gz2 = math.dot(uo, c->Z2[top]);
            double3 before = c->ReelPoint; for (int g = 0; g < c->GuideCount; g++)
            {
                int at = c->Guide[g]; double3 u = math.normalizesafe(c->R[at] - before), next = g + 1 < c->GuideCount ? math.normalizesafe(c->R[c->Guide[g + 1]] - c->R[at]) : uo, gl = u - next; double* f = c->RodF + 3 * (at - 1), q = c->RodG + 3 * (at - 1);
                gz1 += gl.x * f[0] + gl.y * f[1] + gl.z * f[2]; gz2 += gl.x * q[0] + gl.y * q[1] + gl.z * q[2]; before = c->R[at];
            }
            gz1 = -gz1; double along, ds = 0; // Z1 holds +inverse(B) F, the step is its negative
            if (c->Mode == SpoolMode.Held) along = gz1 / (1 + slope * gz2);
            else
            {
                double ms = c->SpoolMass / (h * h), w = c->TipTension > 1e-12 ? c->ReelTension / c->TipTension : 1, rs = ms * (c->S - c->S0 - h * c->SpoolV) + c->SpoolFriction - c->ReelTension;
                along = (gz1 + rs / ms) / (1 + slope * gz2 + w * slope / ms); ds = (-rs + w * slope * along) / ms;
            }
            double back = slope * along, most = math.abs(ds); for (int i = 0; i <= top; i++) most = math.max(most, math.length(c->Z1[i] + c->Z2[i] * back));
            for (int i = 0; i < n; i++) most = math.max(most, math.abs(c->RodF[i] + c->RodG[i] * back));
            double scale = math.min(1, 1.0 / math.max(1e-12, most)), down = c->KeptS * ds * scale;
            for (int i = 0; i <= top; i++) { double3 m = c->MoveX[i] = -(c->Z1[i] + c->Z2[i] * back) * scale; down += math.dot(m, c->KeptF[i]); }
            for (int i = 0; i < n; i++) { double m = c->MoveR[i] = -(c->RodF[i] + c->RodG[i] * back) * scale; down += m * c->KeptR[i]; }
            c->MoveS = ds * scale; c->Downhill = math.min(down, -1e-18); Shift(c, 1); return most;
        }

        /// <summary>Forces at the solution, for everybody who reads them.</summary>
        static void Tensions(CoreData* c)
        {
            double last = c->Residual; Assemble(c); c->Residual = last; int hook = CoreData.Hook; double3 e = c->X[c->Parent[hook]] - c->X[hook]; c->HookPull = math.normalizesafe(e) * c->SegT[hook];
            double3 pin = 0; for (int i = 0; i <= c->Top; i++) if (c->PinK[i] > 0) pin += (c->X[i] - c->PinAt[i]) * c->PinK[i]; c->PinForce = pin;
            for (int j = 0; j < c->RodCount; j++)
            {
                double3 t2 = math.normalizesafe(c->R[j + 1] - c->R[j]), t1 = j == 0 ? c->Axis : math.normalizesafe(c->R[j] - c->R[j - 1]);
                c->RodStrain[j] = math.distance(t1, t2) / (j == 0 ? 0.5 * c->RodSeg : c->RodSeg) * c->RodOuter[j];
            }
        }
    }
}
