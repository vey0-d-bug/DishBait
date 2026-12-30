using System; using System.Diagnostics; using System.Globalization; using System.IO; using System.Text; using Leviathan.Client; using Unity.Mathematics; using static Unity.Mathematics.math; using Quat = Unity.Mathematics.quaternion;
static class Program
{
    /// <summary>The knob of the drift reel for a rod held at this angle, with the crank turned.</summary>
    public static float3 Knob(float lift, float crank) { quaternion rod = Quat.RotateX(-radians(lift)); float3 k = new float3(0, .0475f, .37f) + new float3(.0375f, -.0075f, -.0095f) + rotate(Quat.RotateX(radians(crank)), new float3(.0405f, -.061f, 0)); return ArmHold.Butt(lift) + rotate(rod, k); }
    /// <summary>The places on a landed fish as PlayerRig shows it: across the view, head to the left, 14 degrees below the eye.</summary>
    public static void Fish(int species, float length, out ArmHold.FishPlace belly, out ArmHold.FishPlace tail)
    {
        quaternion view = Quat.RotateX(radians(14)), turn = mul(view, mul(Quat.LookRotation(new float3(-1, 0, 0), new float3(0, 1, 0)), Quat.RotateX(radians(-4)))); ArmHold.Fish(species).Places(rotate(view, new float3(0, -.10f, .48f + .06f * clamp(length, .3f, 1.05f))), turn, length, out belly, out tail);
    }
    /// <summary>A flounder that hangs still from the hand, and its lower jaw where the hand has it, open by 21 degrees.</summary>
    public static void Hang(int species, float length, out float3 middle, out quaternion turn, out ArmHold.FishPlace jaw)
    {
        ArmHold.ByTheMouth(species, out jaw, out bool upright); float3 pivot = upright ? new(0, -.0617f, .3855f) : new(-.0371f, 0, .3825f); quaternion open = upright ? Quat.RotateX(radians(27)) : Quat.RotateY(-radians(21)); jaw.At = pivot + rotate(open, jaw.At - pivot); turn = new FishHang().Pose(jaw.At, upright); middle = FishHang.At(length) - rotate(turn, jaw.At * length); jaw = new ArmHold.FishPlace { At = FishHang.At(length), Along = rotate(mul(turn, open), jaw.Along), Up = rotate(mul(turn, open), jaw.Up), Wide = jaw.Wide * length, High = jaw.High * length };
    }
    static int Main(string[] a)
    {
        if (a.Length < 2 || a[0] != "--poses") return new NUnitLite.AutoRun(typeof(Program).Assembly).Execute(a.Length == 0 ? new[] { "--noresult", "--noheader" } : a);
        var o = new StringBuilder(); var f = new float[21]; CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        void Say(string name, ArmSolver s) { Console.WriteLine($"{name,-14} strain {s.Strain,6:0.00} elbow {s.ElbowBend,4:0} twist {s.Twist,4:0} flex {s.Flex,4:0} tilt {s.Tilt,4:0} lean {s.Lean * 100,4:0.0} cm lie {s.Lie.x:0.00} {s.Lie.y:0.00} {s.Lie.z:0.00}"); o.Append(name); for (int i = 0; i < 19; i++) { var p = s.Pose[i]; o.Append($" {p.rot.value.x:R} {p.rot.value.y:R} {p.rot.value.z:R} {p.rot.value.w:R} {p.pos.x:R} {p.pos.y:R} {p.pos.z:R}"); } o.AppendLine(); }
        var left = new ArmSolver(false); foreach (float lift in new[] { 15f, 29, 43, 60, 78 }) { quaternion rod = Quat.RotateX(-radians(lift)); float3 z = rotate(rod, new float3(0, 0, 1)); left.Restart(); left.Solve(ArmHold.Bar(ArmData.Bars, ArmHold.DriftRadius, ArmHold.Butt(lift) + z * ArmHold.DriftGrip, z, false, f)); left.Close(f); Say("L_rod" + lift, left); }
        var right = new ArmSolver(true); foreach (float lift in new[] { 15f, 43, 78 }) foreach (float c in new[] { 0f, 90, 180, 270 }) { right.Restart(); right.Solve(ArmHold.Knob(Knob(lift, c), new float3(-1, 0, 0), f)); right.Close(f); Say($"R_knob{lift}_{c}", right); }
        // The net's handle starts at the feet plus 1.1 m, which is .53 m below the eye.
        foreach (var (n, hoop) in new[] { ("near", new float3(.3f, -1.4f, 1.2f)), ("far", new float3(.5f, -1.2f, 2.0f)), ("side", new float3(1.2f, -1.4f, .9f)), ("lift", new float3(.4f, -.7f, 1.3f)) }) { float3 grip = new float3(0, -.53f, 0), way = normalize(hoop - grip); right.Restart(); right.Solve(ArmHold.Bar(ArmData.Bars, ArmHold.NetRadius, grip + way * .42f, way, false, f)); right.Close(f); Say("R_net" + n, right); }
        if (a.Length > 2)
        {
            // Spinning and boat rods: GripPos and GripDir of PlayerRig, seen with the view 9 degrees down.
            float3 up0 = new(-.62f, .50f, -.30f); foreach (var dir0 in new[] { new float3(.31f, .78f, .54f), new float3(.20f, .72f, .66f), new float3(.12f, .68f, .72f) }) foreach (float x in new[] { -.26f, -.2f, -.14f, -.08f }) foreach (float y in new[] { -.455f, -.52f, -.58f }) foreach (float zz in new[] { .06f, .12f, .2f, .3f })
            {
                float worst = 0, tilt = 0; var line = new StringBuilder(); foreach (float pitch in new[] { 9f, -15, 35 }) { quaternion body = Quat.RotateX(radians(pitch)); float3 d = normalize(dir0), b = rotate(body, new float3(x, y, zz)); quaternion rod = mul(body, Quat.LookRotation(d, up0)); left.Restart(); left.Solve(ArmHold.Bar(ArmData.Bars, .014f, b + rotate(rod, new float3(0, 0, .419f)), rotate(rod, new float3(0, 0, 1)), false, f)); right.Restart(); right.Solve(ArmHold.Knob(b + rotate(rod, new float3(.08f, -.0745f, .384f)), rotate(rod, new float3(1, 0, 0)), f)); worst = max(worst, max(left.Strain, right.Strain)); line.Append($" {pitch}: {left.Strain:0.0}/{right.Strain:0.0}"); }
                Console.WriteLine($"{worst,7:0.00} dir {dir0.x} {dir0.y} {dir0.z} at {x} {y} {zz} {line}");
            }
            return 0;
        }
        // Under a round belly and round a tail, only for the sleeves: these poses, and the net's above, are the ones the cloth was simulated with. The game lays the hands by ArmHold.Fish.
        ArmGoal Old(GripShape[] family, float3 lowest, float turn, float radius) { float3 up = new float3(0, 1, 0); var g = ArmHold.Bar(family, radius, lowest + up * radius, rotate(Quat.AxisAngle(up, turn), new float3(1, 0, 0)), true, f); g.Palm = up; return g; }
        foreach (float L in new[] { .55f, .35f, 1.05f }) { quaternion view = Quat.RotateX(radians(14)); float3 at = rotate(view, new float3(0, -.10f, .48f + .06f * L)), x = new float3(1, 0, 0), up = new float3(0, 1, 0); string n = L == .55f ? "" : L < .5f ? "small" : "big"; left.Restart(); left.Solve(Old(ArmData.Cradles, at + rotate(view, new float3(-.10f, -.112f, -.005f) * L), .5f, .10f * L)); left.Close(f); Say("L_cradle" + n, left); right.Restart(); right.Solve(Old(ArmData.Bars, at + rotate(view, new float3(.385f * L, 0, 0)) - up * clamp(.04f * L, .012f, .026f), -.3f, clamp(.04f * L, .012f, .026f))); right.Close(f); Say("R_tail" + n, right); }
        // The game's own way: every fish, as PlayerRig holds it. The fingers of a sea bass and of a flounder become shapes of the hand (export.py).
        var close = new StringBuilder(); foreach (var (sp, L) in new[] { (8, .43f), (7, .56f), (0, .58f), (10, .89f), (11, .67f), (12, .57f), (2, 1.05f), (5, 1.05f), (6, 1.05f), (7, .33f), (8, .25f) })
        {
            Fish(sp, L, out var belly, out var tail); var h = ArmHold.Fish(sp); string n = $"_{sp}_{(int)round(L * 100)}"; void Fingers() { close.AppendLine(string.Join(" ", f)); }
            left.Restart(); left.Solve(h.Left(belly, f)); ArmHold.Wrap(left, belly, f); left.Close(f); Say("L" + n, left); close.Append("L" + n + " "); Fingers(); right.Restart(); right.Solve(h.Right(tail, f)); ArmHold.Wrap(right, tail, f); right.Close(f); Say("R" + n, right); close.Append("R" + n + " "); Fingers();
        }
        // A flounder by its lower jaw, the mouth open, and the hand behind the reel with its thumb riding, pressing, lifted and on the lever.
        foreach (var (sp, L) in new[] { (7, .56f), (7, .33f), (7, .8f), (8, .43f), (8, .28f), (8, .6f) })
        {
            Hang(sp, L, out var middle, out var turn, out var jaw); string n = $"_{(sp == 8 ? "bassjaw" : "jaw")}{(int)round(L * 100)}"; left.Restart(); left.Solve(ArmHold.Jaw(jaw, f)); left.Close(f); Say("L" + n, left); close.Append("L" + n + " "); Fingers2(); Console.WriteLine($"{(sp == 8 ? "bass" : "fish")} {L} {middle.x:R} {middle.y:R} {middle.z:R} {turn.value.x:R} {turn.value.y:R} {turn.value.z:R} {turn.value.w:R}");
        }
        foreach (float lift in new[] { 43f, 15, 78 }) foreach (var (n, on, press, lever) in new[] { ("ride", 1f, 0f, 0f), ("press", 1, 1, 0), ("off", 0, 0, 0), ("lever", 1, 0, 1) }) { quaternion rod = Quat.RotateX(-radians(lift)); right.Restart(); right.Solve(ArmHold.Spool(ArmHold.Butt(lift) + rotate(rod, new float3(0, .0475f, .37f)), rotate(rod, new float3(0, 0, 1)), rotate(rod, new float3(0, 1, 0)), f)); ArmHold.Thumb(f, on, press, lever); right.Close(f); Say($"R_{n}{lift}", right); close.Append($"R_{n}{lift} "); Fingers2(); }
        // Thumb, index and middle finger on the star wheel that sets the drag.
        foreach (float lift in new[] { 43f, 15, 78 }) { quaternion rod = Quat.RotateX(-radians(lift)); right.Restart(); right.Solve(ArmHold.Star(ArmHold.Butt(lift) + rotate(rod, new float3(0, .0475f, .37f)), rotate(rod, new float3(0, 0, 1)), rotate(rod, new float3(0, 1, 0)), f)); right.Close(f); Say($"R_star{lift}", right); }
        void Fingers2() => close.AppendLine(string.Join(" ", f));
        File.WriteAllText(a[1] + ".fingers", close.ToString());
        foreach (var (n, hoop) in new[] { ("deep", new float3(.4f, -2.85f, 1.5f)), ("up", new float3(.4f, -1.2f, 1.5f)), ("aside", new float3(1.2f, -2.7f, 1.4f)) }) { float3 grip = new float3(0, -.53f, 0), way = normalize(hoop - grip); right.Restart(); right.Solve(ArmHold.Bar(ArmData.Bars, ArmHold.NetRadius, grip + way * ArmHold.NetGrip, way, false, f)); right.Close(f); Say("R_own" + n, right); }
        // One whole sweep of the rod and ten turns of the crank, frame by frame at 60 per second: how far does the hand or the elbow jump?
        var w = Stopwatch.StartNew(); float jumpL = 0, jumpR = 0; float3 eL = default, eR = default; left.Restart(); right.Restart(); for (int i = 0; i < 1200; i++) { float lift = 46.5f - 31.5f * cos(i / 120f * PI); quaternion rod = Quat.RotateX(-radians(lift)); float3 z = rotate(rod, new float3(0, 0, 1)); left.Solve(ArmHold.Bar(ArmData.Bars, ArmHold.DriftRadius, ArmHold.Butt(lift) + z * ArmHold.DriftGrip, z, false, f)); left.Close(f); right.Solve(ArmHold.Knob(Knob(lift, i * 12), new float3(-1, 0, 0), f)); right.Close(f); float3 L = left.Pose[1].pos + rotate(left.Pose[1].rot, ArmData.Elbow), R = right.Pose[1].pos + rotate(right.Pose[1].rot, ArmData.Elbow * new float3(-1, 1, 1)); if (i > 0) { jumpL = max(jumpL, distance(L, eL)); jumpR = max(jumpR, distance(R, eR)); } eL = L; eR = R; }
        Console.WriteLine($"both arms {w.Elapsed.TotalMilliseconds / 1200:0.000} ms a frame, biggest elbow step left {jumpL * 100:0.0} cm, right {jumpR * 100:0.0} cm"); File.WriteAllText(a[1], o.ToString()); return 0;
    }
}
