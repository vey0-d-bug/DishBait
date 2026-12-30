namespace Leviathan.FishSim
{
    /// <summary>
    /// The shape of one kind of fish for the skeleton: outlines from nose to tail tip, as shares of length, and how it moves them. Side outline: the size of the body and its fins in the plane it does not bend in,
    /// so from back to belly for most fish and from wing tip to wing tip for one that lies flat. Thickness is scaled so that the mass comes out right.
    /// </summary>
    public sealed class BodyPlan
    {
        public double[] DeepAt, Deep, ThickAt, Thick;
        public double Fins = .06;                  // how strongly the fins turn it
        public double Sweep = 4;                   // how much harder the tail grips the water when it beats to and fro than when it is dragged steadily [E]
        public double Wave = .95, C0 = .02, C1 = -.0825, C2 = .1625; // length of the body wave, and its size along the body: C0 + C1 u + C2 u^2
        public double FreeWave;                    // the wave of a fish that swims without a line, when it isn't Wave. Only for the picture
        public float Easy = .85f, Hard = 1;        // size of its tail beat at an easy pace and in a sprint, as a share of the wave above
        double[] amp, phase;
        /// <summary>Bend of each joint of a free fish, radians: one wave from head to tail, plus an even bend. The same sum as for a hooked fish in SpineShape.Build.</summary>
        public void Pose(float swing, float phaseNow, float bend, System.Span<float> into)
        {
            if (amp == null) { var a = new double[SpineShape.N]; var p = new double[SpineShape.N]; SpineShape.WaveOf(this, FreeWave > 0 ? FreeWave : Wave, a, p); phase = p; amp = a; }
            into[0] = 0; for (int i = 1; i < SpineShape.N; i++) into[i] = (float)(swing * amp[i] * System.Math.Cos(phaseNow + phase[i])) + (i < SpineShape.N - 1 ? bend / (SpineShape.N - 2) : 0);
        }
        /// <summary>How far the head swings to the other side against the tail, radians, so that the middle of the body keeps its course. In a C half of the bend goes to the head.</summary>
        public float Head(float swing, float phaseNow, float bend)
        {
            const double u = .2; double k = 2 * System.Math.PI / (FreeWave > 0 ? FreeWave : Wave), x = phaseNow - k * u; return (float)(swing * ((C1 + 2 * C2 * u) * System.Math.Cos(x) + (C0 + C1 * u + C2 * u * u) * k * System.Math.Sin(x))) - 0.5f * bend;
        }
        public double WaveEnd = 1;                 // behind this the body only trails
        public double Muscle = 1;                  // strength of its bending next to a fish that is all trunk muscle
        public int Steps = 4;                      // substeps of a 240 Hz step. A wide light body carries much water with it and needs more
        public double MaxBeat = 6.5;               // fastest tail beat of a fish of half a metre, Hz
        public bool Wings;                         // the water leaves at the rear edge of the disc, not at the tail
        public double MouthBack;                   // how far the mouth lies behind the tip of the nose

        // Summer flounder from above, fins included. [E] from photographs. It keeps Sweep 1, so that its tested fights stay as they are.
        public static readonly BodyPlan Flounder = new BodyPlan
        {
            DeepAt = new[] { 0, .04, .10, .20, .32, .45, .58, .70, .80, .87, .93, 1 }, Deep = new[] { .03, .13, .24, .36, .44, .46, .41, .30, .17, .105, .15, .23 },
            ThickAt = new[] { 0, .05, .12, .22, .35, .50, .65, .78, .88, .92, 1 }, Thick = new[] { .015, .040, .062, .074, .078, .070, .052, .034, .020, .008, .003 }, Fins = .035, Sweep = 1, FreeWave = .74, Easy = 1, Hard = 1.5f // [R] plaice, Webb 2002: wave of 0.74 lengths, tail tip 0.12 lengths from side to side
        };
        // Black sea bass from the side, and its thickness from above. It has large spread fins. [E] from photographs
        public static readonly BodyPlan SeaBass = new BodyPlan
        {
            DeepAt = new[] { 0, .05, .12, .20, .30, .40, .52, .64, .74, .82, .88, 1 }, Deep = new[] { .03, .10, .18, .25, .29, .285, .26, .21, .15, .105, .11, .20 },
            ThickAt = new[] { 0, .05, .12, .20, .30, .42, .55, .68, .80, .88, 1 }, Thick = new[] { .03, .075, .115, .140, .145, .135, .105, .070, .038, .018, .004 }
        };
        // Smooth dogfish: long and slender, two large back fins, a tail that hardly rises. The whole body bends. Positions from the FAO and VIMS descriptions in docs/FISH_SENSES.md, sizes [E]
        public static readonly BodyPlan Dogfish = new BodyPlan
        {
            DeepAt = new[] { 0, .05, .12, .20, .29, .36, .44, .54, .62, .70, .78, .85, .93, 1 }, Deep = new[] { .02, .055, .085, .10, .115, .185, .13, .10, .135, .07, .05, .11, .155, .09 },
            ThickAt = new[] { 0, .05, .12, .20, .35, .50, .65, .80, .90, 1 }, Thick = new[] { .03, .07, .10, .11, .11, .09, .06, .03, .012, .004 }, Fins = .05, C1 = -.06
        };
        // Bluefish: sturdy, moderately flattened from the sides, deepest at the front, two long low fins at the back and a forked tail. From the measures in docs/FISH_SENSES.md; they are shares of the length without the tail, so the values here are smaller [E]
        public static readonly BodyPlan Bluefish = new BodyPlan
        {
            DeepAt = new[] { 0, .05, .12, .20, .30, .40, .50, .60, .70, .78, .85, .92, 1 }, Deep = new[] { .03, .10, .17, .215, .235, .235, .245, .24, .17, .08, .06, .16, .25 },
            ThickAt = new[] { 0, .05, .12, .20, .32, .45, .58, .70, .80, .88, 1 }, Thick = new[] { .025, .06, .095, .115, .12, .11, .085, .055, .03, .014, .003 }, MaxBeat = 9
        };
        // Clearnose skate from above: a diamond of a disc over the front half, then a thin tail. Its wings carry the wave and the tail only trails. [E] from the measures in docs/FISH_SENSES.md
        public static readonly BodyPlan Skate = new BodyPlan
        {
            DeepAt = new[] { 0, .05, .12, .20, .28, .34, .40, .46, .50, .55, .60, .70, .85, .93, 1 }, Deep = new[] { .02, .11, .22, .34, .44, .46, .40, .29, .20, .15, .07, .04, .035, .04, .02 },
            ThickAt = new[] { 0, .05, .12, .20, .30, .40, .50, .60, .70, .85, 1 }, Thick = new[] { .01, .03, .055, .07, .07, .055, .035, .025, .02, .015, .004 },
            Fins = .08, Wave = .5, C0 = .004, C1 = .03, C2 = 0, WaveEnd = .6, Muscle = .7, Steps = 12, Wings = true, MouthBack = .15
        };
    }
}
