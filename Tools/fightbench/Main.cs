using System; using System.Collections.Generic; using System.Linq; using Leviathan.Contracts; using Leviathan.Core; using Leviathan.FishSim; using Leviathan.Landing; using Leviathan.Tackle; using Unity.Mathematics;
public static unsafe class P
{
    // style: patient (70 rpm, eases above 25 N, a mate nets) | player (420 rpm, lets go of the button when the drag slips, nets with own hands) | holder (never lets go, own net)
    public static int Main(string[] a)
    {
        string style = a[0]; var kind = a[1] == "bass" ? FishSpecies.BlackSeaBass : FishSpecies.SummerFlounder; float kg = float.Parse(a[2]); int from = int.Parse(a[3]), to = int.Parse(a[4]); bool verbose = a.Length > 5;
        for (int k = from; k < to; k++) One(style, kind, kg, k, verbose); return 0;
    }
    static void One(string style, FishSpecies kind, float kg, int k, bool verbose)
    {
        float stopAt = float.Parse(Environment.GetEnvironmentVariable("STOP") ?? "2.8"); bool own = style != "patient"; float full = own ? 420 : 70, drag = .35f; if (style == "rough") drag = .6f; else if (Environment.GetEnvironmentVariable("DRAG") is string ds) drag = float.Parse(ds);
        var s = new Sea(9 + k % 5, k % 3 == 2 ? WeatherPreset.Rain : WeatherPreset.ClearDay, (uint)k + 1) { ClockRate = 1 }; s.Run(.05);
        var way0 = new float2(.8f, .6f); var start = new float2(70 + 9 * (k % 6), -60 - 5 * (k % 7)); if (Environment.GetEnvironmentVariable("WRECK") != null) { var w = new[] { new float2(15, 24), new float2(24, 4), new float2(-24, 26), new float2(9, 42), new float2(34, 30), new float2(13, -16) }[k % 6]; start = w - way0 * (9f + k % 4) + new float2(-way0.y, way0.x) * ((k % 5) - 2) * .8f; } var way = new float2(.8f, .6f); float drift = .32f; s.Rods.Equip(1, TackleSetup.JerseyDrift(6)); var r = s.Rods.Find(1);
        s.Boats.Add(default); s.People.Add(default); s.Seats.Add(new AnglerSeat { AnglerId = 1, BoatId = 5, Player = 0, BodyPosition = new float3(0, .7f, 0), BodyRotation = quaternion.identity });
        float raise = 25, now = 25, want = 0, crank = 0; byte free = 1; float3 feet = default, right = default, front = default; bool oneHand = false; int mode = 0;
        BoatState Boat(double t)
        {
            var c = start + way * (float)(drift * t); float H(float x, float z, double q) => s.W.Sample(x, z, q).Height; float Y(double q) => (H(c.x + 1.5f, c.y, q) + H(c.x - 1.5f, c.y, q) + H(c.x, c.y + 1.5f, q) + H(c.x, c.y - 1.5f, q)) / 4;
            quaternion Q(double q) => quaternion.LookRotationSafe(math.normalize(new float3(-way.x, (H(c.x - way.x * 1.5f, c.y - way.y * 1.5f, q) - H(c.x + way.x * 1.5f, c.y + way.y * 1.5f, q)) / 3, -way.y)), math.normalize(new float3(-(H(c.x + 1, c.y, q) - H(c.x - 1, c.y, q)) / 2, 1, -(H(c.x, c.y + 1, q) - H(c.x, c.y - 1, q)) / 2)));
            var q0 = Q(t); var q1 = Q(t + .02); var d = math.mul(q1, math.inverse(q0)).value; if (d.w < 0) d = -d; return new BoatState { BoatId = 5, Position = new float3(c.x, Y(t), c.y), Velocity = new float3(way.x * drift, (Y(t + .02) - Y(t - .02)) / .04f, way.y * drift), Rotation = q0, AngularVelocity = d.xyz * 2 / .02f };
        }
        HookedView Look() { s.Fish.TryGetCatch(1, out var v); return v; } bool On() => Look().Contact == HookContact.Hooked; float Down(float3 p) => p.y - s.W.Sample(p.x, p.z, s.Now).Height;
        var hands = new NetHands(); double away = 9, lifting = 0, slipFor = 0, calmFor = 0; bool pressing = true; LandedFish caught = null; double t0 = 0, lastNews = 0, dull = 0, dullAt = 0; var told = new List<string>(); int was = 0; bool slipping = false; int runs = 0, lasts = 0, touched = 0;
        void News(string what) { if (t0 == 0) return; if (s.Now - lastNews > dull) { dull = s.Now - lastNews; dullAt = s.Now - t0; } lastNews = s.Now; told.Add($"{s.Now - t0:0}:{what}"); }
        s.Net.Raised += (q, e) => { if (e.ToString() == "LastRun") lasts++; if (e.ToString() == "Touched") touched++; News(e.ToString()); }; s.Net.Landed += c => caught = c;
        void Fight()
        {
            var f = Look(); if (!On()) return; float y = Down(f.Mouth); bool beside = r.LineOut < 3.5 && y > -.9f; if (r.LineOut < 3.5 || mode == 1) { mode = 1; if (r.LineOut > 6) mode = 0; }
            if (Environment.GetEnvironmentVariable("TR") != null && s.Tick % 120 == 0) { var c = s.Core(f.FishId); var q = f.Middle - feet; Console.WriteLine($"  {s.Now - t0:0} side {math.dot(q, right):0.0} out {math.dot(q, front):0.0} mid {Down(f.Middle):0.00} mouth {Down(f.Mouth):0.00} line {r.LineOut:0.0} T {r.TensionN:0} raise {now:0} white {c.White:0.00} red {c.Red:0.00} run {c.Running} net {oneHand} speed {math.length(f.Velocity):0.0} crank {crank:0}"); }  if (f.Running && was == 0) { runs++; News("run"); } was = f.Running ? 1 : 0; bool sl = r.DragSlip > .15; if (sl && !slipping) News("drag"); slipping = sl;
            if (!own && mode == 1) s.Net.Mate(1, true); if (!own) want = r.TensionN > 25 ? 0 : mode == 0 ? full : y < -.7f || r.LineOut > 2.2 ? full : 0;
            else { if (r.DragSlip > .1 || r.TensionN > 30) { slipFor += 1 / 60.0; calmFor = 0; } else { calmFor += 1 / 60.0; slipFor = 0; } if (style == "rough") pressing = true; else { if (slipFor > .35) pressing = false; if (calmFor > .4) pressing = true; } want = pressing && (mode == 0 || y < -.7f || r.LineOut > stopAt) ? full : 0; if (style == "held") want = oneHand ? 0 : full; else if (mode == 1 && r.LineOut <= stopAt) want = 0; }
            if (mode == 0) raise = 45; else if (own) { float pz = math.dot(f.Middle - feet, front); if (y > .3f) raise = math.max(15, raise - .6f); else if (y < -.25f || pz > 1.9f) raise = math.min(80, raise + .6f); else if (pz < 1.2f) raise = math.max(15, raise - .3f); } else if (y > .05f) raise = math.max(15, raise - .5f); else if (y < -.25f) raise = math.min(75, raise + .5f);
            if (own && mode == 1)
            {
                bool ready = s.Net.TryGetNet(1, out var n); float3 to = f.Middle + f.Velocity * .25f - feet; float px = math.dot(to, right), pz = math.dot(to, front); bool near = pz > .2f && pz < 2.9f && math.abs(px) < 1.8f && Down(f.Middle) > -1.4f; if (near) away = 0; else away += 1 / 60.0; bool hold = near && (!f.Running || oneHand) || oneHand && away < 1.2 || f.Hold.Any;
                float2 off = new float2(px - hands.Now.Side, pz - hands.Now.Out); bool over = ready && math.length((f.Middle - n.Hoop).xz) < .2f && math.min(f.Mouth.y, f.Middle.y) > n.Hoop.y; if (over) lifting = .8; lifting -= 1 / 60.0;
                var b = new NetButtons { Net = hold, Lift = lifting > 0 || f.Hold.Any ? 1 : 0, Mouse = math.clamp(off / NetHands.MetresPerPixel * .3f, -40f, 40f) }; var w = hands.Read(b, 1 / 60f); oneHand = w.Held; s.Nets[1] = w;
            }
        }
        bool fighting = false;
        s.Before = () =>
        {
            var real = Boat(s.Now); s.Boats[0] = real; SpaceFormulas.Body(s.Seats[0], real, out feet, out var turn); right = SpaceFormulas.Turn(turn, new float3(1, 0, 0)); front = SpaceFormulas.Turn(turn, new float3(0, 0, 1)); s.People[0] = new AnglerPresence { AnglerId = 1, HeadPosition = feet + new float3(0, 1.65f, 0), Velocity = real.Velocity, StandingHeight = 1.8f, OnBoat = 1 };
            if (fighting) Fight(); now += math.clamp(raise - now, -1.2f, 1.2f); crank += math.clamp(want - crank, -full * 8 / 60, full * 3 / 60);
            s.Hands[1] = new AnglerControlInput { RodButt = feet + SpaceFormulas.Turn(turn, new float3(.25f, 1.05f, .3f)), RodRotation = SpaceFormulas.Turn(turn, quaternion.RotateX(-math.radians(now))), RodVelocity = real.Velocity, DragSetting = drag, BrakeDial = .3f, FreeSpool = free, CrankRpm = oneHand ? 0 : crank };
        };
        bool Bite() { free = 1; raise = 25; want = 0; s.Run(60, () => r.OnBottom); free = 0; s.Run(3); for (int n = 0; n < 7; n++) { var b = r.Bait; var p = new float3(b.x + way.x * 1.5f + (n % 2 == 0 ? .2f : -.2f), 0, b.z + way.y * 1.5f); p.y = Sea.Bed.HeightAt(p.x, p.z) + (kind.Flat ? 0 : .6f); s.Hungry(kind, kg, p); s.Run(14, () => r.HasFish); if (r.HasFish) return true; } return false; }
        for (int go = 0; go < 4 && !On(); go++) { if (r.State != RigState.AtRod) { r.ResetLine(); s.Run(1); } if (!Bite()) continue; want = 60; s.Run(6, () => r.TensionN > 4); raise = 75; s.Run(3, () => On() || !r.HasFish); } if (!On()) { Console.WriteLine($"R {style} {kind.Id} {kg} {k} nohook"); return; }
        uint id = Look().FishId; t0 = lastNews = s.Now; float depth = -Look().Mouth.y; fighting = true; double up = 0; s.Run(260, () => { if (up == 0 && mode == 1 && Down(Look().Mouth) > -.9f) up = s.Now - t0; return caught != null || !On(); });
        double all = s.Now - t0; News("end"); var core = caught == null && s.Agents().ToArray().Any(f => f.FishId == id) ? s.Core(id) : default; string end = caught != null ? "landed" : On() ? "still-on" : "lost";
        Console.WriteLine($"R {style} {kind.Id} {kg} {k} {end} depth {depth:0} up {up:0} total {all:0} runs {runs} last {lasts} touched {touched} dull {dull:0} at {dullAt:0} tear {core.Tear:0.00} hookdepth {core.Depth:0.0} deep {core.Deep} state {r.State} resets {s.Fish.Resets}"); if (verbose) Console.WriteLine("   " + string.Join(" ", told));
    }
}
