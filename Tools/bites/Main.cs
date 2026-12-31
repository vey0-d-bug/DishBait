using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Threading.Tasks;
using Leviathan.Contracts; using Leviathan.Core; using Leviathan.Feel; using Leviathan.FishSim; using Leviathan.Landing; using Leviathan.Reef; using Leviathan.Tackle; using Leviathan.Water; using Unity.Mathematics; using UnityEngine;
using BoatState = Leviathan.Contracts.BoatState;

/// <summary>How long a drop waits for its first tap. Every drop is a world of its own: the real water, wrecks, rod, line, rig and fish of the game, without Unity. See README.md.</summary>
public static class Program
{
    static string Env(string k, string or) => Environment.GetEnvironmentVariable(k) ?? or;
    public static int Main(string[] a)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; string res = Env("SRC", ".") + "/Assets/_Project/Resources/"; Resources.Find = p => new TextAsset { bytes = File.ReadAllBytes(res + p + ".bytes") };
        int n = int.Parse(a[0]), first = int.Parse(Env("FIRST", "0")); var jobs = new List<(string, int)>(); foreach (var kind in a.Skip(1)) for (int i = 0; i < n; i++) jobs.Add((kind, first + i)); var bed = Bathymetry.Load(Env("HEIGHTS", "jersey.lvh"));
        foreach (var t in Env("TRY", "").Split(',', StringSplitOptions.RemoveEmptyEntries)) { var kv = t.Split(new[] { '=', '.' }, 3); var kind = typeof(FishSpecies).GetField(kv[0]).GetValue(null); typeof(FishSpecies).GetField(kv[1]).SetValue(kind, float.Parse(kv[2], CultureInfo.InvariantCulture)); }
        var got = new Drop[jobs.Count]; Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = int.Parse(Env("THREADS", Environment.ProcessorCount.ToString())) }, i => { using var d = new Drop(bed, jobs[i].Item1, jobs[i].Item2); d.Run(); got[i] = d; });
        if (Env("LIST", "") != "") foreach (var d in got) Console.WriteLine(d.Line());
        Console.WriteLine($"{"drop",-22} {"tap within 60 s",16} {"120 s",7} {"half by",9} {"none in " + Drop.Limit + " s",14}   s to the bottom, who tapped");
        foreach (var g in got.GroupBy(d => d.Kind)) { var t = g.Select(d => d.Tap < 0 ? 9999 : d.Tap).OrderBy(x => x).ToArray(); double Share(double s) => 100.0 * t.Count(x => x <= s) / t.Length; double mid = t[(t.Length - 1) / 2]; Console.WriteLine($"{g.Key,-22} {Share(60),14:0} % {Share(120),5:0} % {(mid > 9000 ? "never" : $"{mid:0} s"),9} {t.Count(x => x > 9000) * 100.0 / t.Length,12:0} %   {g.Where(d => d.Down >= 0).Select(d => d.Down).DefaultIfEmpty(-1).Average():0}, {string.Join(" ", g.Where(d => d.Tap >= 0).GroupBy(d => d.Who).OrderByDescending(x => x.Count()).Select(x => x.Key + " " + x.Count()))}"); }
        return 0;
    }
}

/// <summary>
/// One drop. The name says what is different from the plain good drop, joined with '+':
/// spawn = where the player's boat lies when the game starts; wreck = the bait goes down 2 to 8 m from steel; edge = 45 m from the middle; patch = on a patch of flounder on the sand; between = on the sand between two patches; far = 100 m out;
/// still = the rod is never moved; high = the rig hangs 3 m above the sand; busy = lifted every 2 s; rain, dusk, night; slack = no tide; crew = sixteen AI anglers on four boats fish too.
/// </summary>
public sealed class Drop : ISkySource, IDisposable
{
    public static readonly double Limit = double.Parse(Environment.GetEnvironmentVariable("LIMIT") ?? "300"); const uint Me = 100; const float Frame = 1f / 60;
    public readonly string Kind; public double Tap = -1, Down = -1, OnBottom; public string Who = "", How = ""; public int Seed; readonly HashSet<string> is_; readonly ReefSim sim; readonly Rng rng; readonly BoatState[] boats; readonly AnglerBody[] bodies; readonly Dictionary<uint, ReefAngler> minds = new(); readonly float2[] start; readonly float[] yaw;
    public double ClockSeconds { get; private set; } public WeatherState Weather { get; } double now; float raise = 43, want = 43; readonly Bathymetry bed; readonly float2 middle = new(4, 14);

    public Drop(Bathymetry bed, string kind, int seed)
    {
        Kind = kind; Seed = seed; this.bed = bed; is_ = new HashSet<string>(kind.Split('+')); rng = new Rng((ulong)seed * 7919 + 5); uint sea = (uint)(1000 + seed * 137); Weather = WeatherState.Of(is_.Contains("rain") ? WeatherPreset.Rain : WeatherPreset.ClearDay);
        double hour = is_.Contains("night") ? 23 + rng.Range(0f, 2f) : is_.Contains("dusk") ? 19 : is_.Contains("slack") ? 12.42 : is_.Contains("spawn") ? 7.7 + rng.Range(0f, 2f) : rng.Range(7f, 17f); ClockSeconds = hour * 3600;
        sim = new ReefSim(bed, this, sea, null, 0) { LocalAngler = Me }; bool crew = is_.Contains("crew"); int nb = crew ? 4 : 1; boats = new BoatState[nb]; start = new float2[nb]; yaw = new float[nb]; bodies = new AnglerBody[crew ? 17 : 1];
        for (int b = 0; b < nb; b++) { var s = WorldLayout.JerseyBoats[b]; start[b] = new float2(s.Pos.x, s.Pos.z); yaw[b] = s.Yaw; sim.SetHull((uint)b, new HullShape { Length = WorldLayout.BoatLength, Beam = WorldLayout.BoatBeam, Gunwale = 1.37f, Keel = -.9f }); }
        if (!is_.Contains("spawn")) { yaw[0] = rng.Range(0f, 360f); start[0] = Place(sea); }
        // The same fish as in ReefPlay.Stock.
        foreach (var d in Species.All) if (Array.IndexOf(d.Sectors, SectorId.JerseyReef) >= 0 && FishSpecies.Get((ushort)d.Id) is { } k) { uint s = (sea ^ 0x51AB1Eu) + (uint)d.Id * 977; foreach (var (count, centre, radius) in ReefCrowd.Of(k.Id, middle, sea, d.Population)) sim.Populate(new[] { new ReefStock { Kind = k, Count = (int)math.round(count * Times(k)), TypicalKg = d.TypicalKg, MinKg = d.MinKg, MaxKg = d.MaxKg } }, centre, radius, s += 7717); }
        sim.Rods.Equip(Me, Rig()); for (uint i = 1; i < bodies.Length; i++) { sim.Rods.Equip(i, TackleSetup.JerseyDrift(6 + i % 3 * 2), true); sim.Net.Mate(i, true); minds[i] = new ReefAngler(i * 31 + (ulong)seed); } sim.Net.Landed += f => { if (minds.TryGetValue(f.AnglerId, out var m)) m.Rest(14); };
    }
    TackleSetup Rig() => is_.Contains("jig") ? TackleSetup.JerseyJig(Baits.Bucktail(3), Baits.Soft[4], null) : TackleSetup.JerseyDrift(6);

    static float Times(FishSpecies k) { foreach (var t in (Environment.GetEnvironmentVariable("MORE") ?? "").Split(',')) { var kv = t.Split('='); if (kv.Length == 2 && ReferenceEquals(typeof(FishSpecies).GetField(kv[0])?.GetValue(null), k)) return float.Parse(kv[1], CultureInfo.InvariantCulture); } return 1; }

    /// <summary>Where the boat starts so that the bait goes down at the wanted place.</summary>
    float2 Place(uint sea)
    {
        float2 rail = Out(new float3(2.2f, 0, 0)), at = middle;
        if (is_.Contains("edge")) at = middle + 45 * Way(); else if (is_.Contains("far")) at = middle + 100 * Way(); else if (is_.Contains("patch")) at = ReefCrowd.PatchAt(middle, sea, rng.Int(0, 4)) + 15 * math.sqrt(rng.Range(0f, 1f)) * Way(); else if (is_.Contains("between")) at = middle + 65 * Turned(sea);
        else for (int i = 0; i < 4000; i++) { at = middle + 40 * math.sqrt(rng.Range(0f, 1f)) * Way(); float d = Leviathan.Core.Wrecks.Distance(SectorId.JerseyReef, bed, new Vector3(at.x, bed.HeightAt(at.x, at.y) + 1, at.y)); if (d is > 2 and < 8) break; }
        return at - rail;
    }
    float2 Way() { float w = rng.Range(0f, 6.2832f); return new float2(math.cos(w), math.sin(w)); }
    static float2 Turned(uint sea) { float w = math.radians(sea % 90 + 45); return new float2(math.cos(w), math.sin(w)); }
    float2 Out(float3 deck) { Vector3 v = Quaternion.Euler(0, yaw[0], 0) * (Vector3)deck; return new float2(v.x, v.z); }

    void Step(ReelHands reel, float dt = Frame)
    {
        now += dt; ClockSeconds += dt * 30; float t = (float)now; Vector3 tide = is_.Contains("slack") ? default : WorldClock.TideAt(SectorId.JerseyReef, ClockSeconds), drift = BoatDrift.Velocity(tide, Weather.WindVector); moved += new float2(drift.x, drift.z) * dt;
        for (int i = 0; i < boats.Length; i++) boats[i] = new BoatState { BoatId = (uint)i, Position = new Vector3(start[i].x + moved.x, .25f * Mathf.Sin(t * 1.2f + i), start[i].y + moved.y), Rotation = Quaternion.Euler(2.5f * Mathf.Sin(t * 1.3f + i), yaw[i], 4 * Mathf.Sin(t * 1.1f + i)), Velocity = drift + Vector3.up * (.3f * Mathf.Cos(t * 1.2f + i)) };
        raise += math.clamp(want - raise, -90 * dt, 90 * dt); bodies[0] = Body(Me, 0, 0, raise); for (uint i = 1; i < bodies.Length; i++) bodies[i] = Body(i, (int)(i % 4), (int)(i / 4 % 4), minds[i].Raise);
        sim.SetBoats(boats); sim.SetBodies(bodies); var rod = sim.Rods.Find(Me); var (thumb, brake) = spool.Press(rod.Setup); reel.Thumb = open ? thumb : 0; reel.Brake = brake; reel.FreeSpool = open; sim.SetHands(new RodHands { AnglerId = Me, FullCrankRpm = 420, DragSetting = .28f, Reel = reel });
        foreach (var (id, m) in minds) { var r = sim.Rods.Find(id); m.Step(r, sim.Fish.TryGetCatch(id, out var f) ? f.Mouth.y : -9, dt); sim.SetHands(new RodHands { AnglerId = id, FullCrankRpm = r.HasFish ? ReefAngler.Pace : 200, DragSetting = ReefAngler.Drag, Reel = m.Reel }); } sim.Advance(dt);
    }
    float2 moved; bool open; readonly SpoolHand spool = new();
    AnglerBody Body(uint id, int boat, int spot, float up)
    {
        var b = boats[boat]; Vector3 feet = (Vector3)b.Position + (Quaternion)b.Rotation * WorldLayout.BoatDeckSpots[spot]; var facing = Quaternion.Euler(0, yaw[boat] + (spot % 2 == 0 ? 90 : -90), 0);
        return new AnglerBody { AnglerId = id, Player = 0, BoatId = (uint)boat, Feet = feet, Facing = facing, Head = feet + Vector3.up * 1.65f, HeadRotation = facing, RodButt = feet + facing * new Vector3(.1f, 1.1f, .3f), RodRotation = facing * Quaternion.Euler(-up, 0, 0), HasPose = true };
    }

    /// <summary>A person's hands: let go, slow the drop once, stop it on the bottom, then a lazy lift every few seconds. When the boat drifts off and the sinker hangs, more line; when it sticks, shake, and in the end a new rig.</summary>
    public void Run()
    {
        var rod = sim.Rods.Find(Me); bool still = is_.Contains("still"), high = is_.Contains("high"), busy = is_.Contains("busy"); for (int i = 0; i < 120; i++) { if (i < 100) rod.ForgetWorld(); Step(default); }
        double from = now, slow = 0, off = 0, stuck = 0, lift = rng.Range(2f, 5f); float lifting = 0; int falls = 0; open = true; spool.Open(true); bool down = false; double opened = now, wind = 0;
        while (now - from < Limit)
        {
            var reel = new ReelHands(); if (open) { bool click = now - opened > 3 && slow == 0; if (click) slow = now; if (spool.Step(click, false, false, Frame)) { open = false; spool.Shut(); } else if (rod.OnBottom && spool.Bottom()) { open = false; spool.Shut(); } } else spool.Rest(Frame);
            if (rod.OnBottom) { OnBottom += Frame; if (!down) { down = true; Down = now - from; if (high) wind = 1; } off = 0; } else if (!open && rod.State == RigState.Out && rod.TangleTurns <= 0) off += Frame;
            if (high) { if (down && !open) { float h = rod.Sinker.y - bed.HeightAt((float)rod.Sinker.x, (float)rod.Sinker.z); if (h < 2.8f && rod.State == RigState.Out) reel.Crank = 1; } }
            else if (down && !open && off > 2.5 && lifting <= 0) { open = true; spool.Open(false); off = 0; opened = now; slow = now; }
            stuck = rod.Snagged ? stuck + Frame : math.max(0, stuck - Frame); if (stuck > 25 || rod.State == RigState.Lost || rod.SinkerGone || rod.RodBroken) { rod.ResetLine(); falls++; for (int i = 0; i < 480; i++) Step(default); open = true; spool.Open(true); opened = now; slow = 0; stuck = 0; down = false; continue; }
            if (!still) { lift -= Frame; if (lift <= 0 && !open) { lifting = .9f; lift = busy ? 2 : rng.Range(4f, 9f); } lifting -= Frame; want = lifting > 0 || stuck > 1 && now % 1 < .5 ? 68 : 43; }
            Step(reel); var c = rod.Fight.Fish.Contact; if (c is HookContact.Mouthed or HookContact.Hooked) { Tap = now - from; uint id = rod.Fight.Fish.FishId; var all = new FishAgentState[sim.Fish.Count]; int n = sim.Fish.CopyAgents(all); for (int i = 0; i < n; i++) if (all[i].FishId == id) Who = FishSpecies.Get(all[i].Species).Name.Split(' ').Last(); break; }
        }
        How = $"{falls} rigs lost";
        if (Environment.GetEnvironmentVariable("WHY") != null) { long cur = 0; var into = new FishDiagnosticTrace[8192]; int k = ((IFeedbackContext)sim).Trace.Read(ref cur, into, out _); if (Environment.GetEnvironmentVariable("WHY") == "2") foreach (var t in into.Take(k).Where(t => t.AnglerId == Me)) How += $"\n    {t.Time - from,6:0.0} s fish {t.FishId} {FishSpecies.Get(Kinds().GetValueOrDefault(t.FishId))?.Name} {t.Reason} by {t.Sense}, {t.DistanceM:0.0} m, {t.Signal:0.00} of {t.Threshold:0.00}"; foreach (var g in into.Take(k).Where(t => t.AnglerId == Me).GroupBy(t => FishSpecies.Get(Kinds().GetValueOrDefault(t.FishId))?.Name + " " + t.Reason).OrderBy(g => g.Key)) How += $"\n        {g.Key} {g.Select(t => t.FishId).Distinct().Count()} fish"; }
    }
    Dictionary<uint, ushort> kinds; Dictionary<uint, ushort> Kinds() { if (kinds != null) return kinds; kinds = new(); var all = new FishAgentState[sim.Fish.Count]; int n = sim.Fish.CopyAgents(all); for (int i = 0; i < n; i++) kinds[all[i].FishId] = all[i].Species; return kinds; }
    public string Line() => $"{Kind} {Seed}: tap {Tap:0} s {Who}, bottom after {Down:0} s and for {OnBottom:0} s, {How}";
    public void Dispose() => sim.Dispose();
}
