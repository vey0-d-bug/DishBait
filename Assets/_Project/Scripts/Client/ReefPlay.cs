using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.Core;
using Leviathan.Electronics;
using Leviathan.Feel;
using Leviathan.FishSim;
using Leviathan.Landing;
using Leviathan.Reef;
using Leviathan.Tackle;
using Leviathan.Water;
using Unity.Mathematics;
using UnityEngine;
using BoatState = Leviathan.Contracts.BoatState;
using FishState = Leviathan.Net.FishState;

namespace Leviathan.Client
{
    /// <summary>
    /// Connects the reef simulation to the player: hands and boat go in, and rod, line, fish, net, gauges and sound come out. It runs only on the Jersey reef,
    /// in the player's own world, while no other person is in it. In every other case the older fishing of the server runs, and the player is told why.
    /// </summary>
    public sealed class ReefPlay : IDisposable, ISkySource
    {
        static readonly bool wanted = Array.IndexOf(Environment.GetCommandLineArgs(), "-oldreef") < 0; const float FastCrank = 420, SlowCrank = 70, SeenFrom = 70, PingEvery = 1f / 30;
        readonly App app; readonly Transform root; readonly Bathymetry bed; readonly WaterGpu gpu; readonly NetHands netHands = new(); readonly FeelDevices devices; readonly DrawnSea sea = new(); readonly LandingNetModel net;
        readonly Dictionary<uint, FishView> drawn = new(); readonly List<uint> gone = new(); FishAgentState[] fish = new FishAgentState[512]; int fishCount; readonly float[] joints = new float[SpineShape.N];
        readonly Dictionary<ushort, (Vector3 At, Quaternion Turn)> boatWas = new(); readonly HashSet<ushort> hulls = new(); readonly BoatState[] boats = new BoatState[32]; readonly AnglerBody[] bodies = new AnglerBody[64]; readonly HashSet<Transform> screens = new();
        sealed class Other { public ReefAngler Mind; public float Yaw; public Vector3 Butt; public Quaternion Rod; public bool Seen; } readonly Dictionary<uint, Other> others = new(); uint born;
        LandedFish caught; FishState shown; bool open, pressed, hooked; uint me; Loadout? rigged; static uint rigs = 1; float ping, report, notedAt = -99; string told;

        public readonly ReefSim Sim; public ReplayView Replay { get; private set; } public FeelPanel Panel { get; } public LineMeter Meter { get; } = new();
        /// <summary>The new simulation runs the player's rod right now.</summary>
        public bool On { get; private set; }
        /// <summary>The fish on the catch screen, or null.</summary>
        public FishState? Caught => caught != null ? shown : null;
        /// <summary>The player holds the landing net: the mouse moves the hoop, not the view.</summary>
        public bool NetInHand => On && netHands.Now.Held;
        /// <summary>The reel's lever is on free spool.</summary>
        public bool FreeSpool => open;
        /// <summary>The thumb on the spool, for the drawn hand: 0 = off it, 0.15 = rests on it, 0.6 = slows it, 1 = stops it.</summary>
        public float Thumb => On ? spool.Look(open) : 0;
        /// <summary>How far the star wheel is turned: the drag, 0.05 to 1.</summary>
        public float Drag => drag;
        /// <summary>A hooked fish is close enough to lead it over the net.</summary>
        public bool FishBeside => hooked && Rod.State == RigState.Out && Rod.LineOut < 5;
        /// <summary>Where the hands want the net to be.</summary>
        public NetInput NetWish => netHands.Now;
        public TackleSim Rod => Sim.Rods.Find(me);
        public double ClockSeconds => app.Net.World.ClockSeconds; public WeatherState Weather => app.Net.World.Weather;

        public ReefPlay(App a, Bathymetry seabed)
        {
            app = a; bed = seabed; me = a.Net.Id; root = new GameObject("Reef simulation").transform; UnityEngine.Object.DontDestroyOnLoad(root.gameObject);
            Sim = new ReefSim(bed, this, a.Net.SeaSeed, a.Assets.Sonar, Helpers) { LocalAngler = me }; gpu = new WaterGpu(Sim.Sea); devices = FeelDevices.Create(Sim.Feel); Sim.Feel.Angler = me;
            if (a.Assets.HasNew("LandingNet")) { net = a.Assets.Spawn("LandingNet", root).GetComponent<LandingNetModel>(); net.Hide(); }
            Replay = new ReplayView(Sim.Feel, a.Hud.Root, "[Y] What happened?"); Panel = new FeelPanel(devices); a.Hud.AddReef(this); Sim.Net.Raised += OnNet; Sim.Net.Landed += OnLanded; Wrecks(); Stock();
        }

        static int Helpers { get { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "-rodhelpers"); return i >= 0 && i + 1 < a.Length && int.TryParse(a[i + 1], out int n) ? Mathf.Clamp(n, 0, 8) : 0; /* 17 rods take 1.15 ms a tick on one thread, within the limit of 1.5 */ } }

        // ---- when it runs --------------------------------------------------------------------------------------------------

        /// <summary>Null when the new fishing can run. Otherwise what to tell the player, or an empty text when there is nothing to tell.</summary>
        static string WhyNot(App a)
        {
            if (!wanted || a.Net.World.Sector != SectorId.JerseyReef || a.Shots != null || a.InBench) return ""; var g = a.Net.Profile.Gear;
            if (a.Server == null || a.Realm != null && a.Realm.Guest) return "You're in a friend's world. Everyone here fishes with the older rods and fish for now. The new ones are back when you're on your own.";
            if (a.Server.People > 1) return "A friend is in your world. Everyone here fishes with the older rods and fish for now. The new ones are back when you're on your own.";
            return g.Drifts ? null : "The new rod, line and fish need the Jersey drift outfit with a high-low rig and sinker, a bucktail or a jighead. With this tackle you fish the older way.";
        }

        /// <summary>Once a frame, before the player moves. Makes, pauses and resumes the simulation, and puts its rod and line where the game looks for them.</summary>
        public static void Begin(App a, ref ReefPlay reef)
        {
            if (!a.Net.Ready) return; if (reef != null && (a.Net.World.Sector != SectorId.JerseyReef || a.Net.Id != reef.me && reef.caught == null)) { reef.Dispose(); reef = null; }
            string why = WhyNot(a); if (reef == null) { if (why == null && a.Bed(SectorId.JerseyReef) is { } bed) reef = new ReefPlay(a, bed); else { if (why is { Length: > 0 }) Tell(a, ref lastTold, why); return; } }
            bool busy = reef.caught != null || a.Net.Self.State == AnglerState.TrophyReveal; if (why == null && !reef.On && !busy) reef.Start(); else if (why != null && reef.On && !busy) reef.Stop(); if (why is { Length: > 0 }) Tell(a, ref reef.told, why); if (reef.On) reef.Overlay(ref a.Net.Self);
        }
        static string lastTold; static void Tell(App a, ref string last, string text) { if (last == text) return; last = text; a.Hud.Banner(text); a.Hud.Note(text, 9); }

        void Start()
        {
            if (told != null) { app.Hud.Note("The new rod, line and fish are back.", 5); Sim.NewWorld(); Stock(); } told = null; lastTold = null; On = true; calm = 2; BoatDrift.Stream = Sim.Sea.Stream; open = pressed = hooked = false; boatWas.Clear(); Gear(true); uint id = me; app.Server.Run(w => { if (w.Players.TryGetValue(id, out var p)) p.Session.RunElsewhere(true); });
        }
        void Stop()
        {
            On = false; BoatDrift.Stream = null; ReefHaze.NoWater(); open = hooked = false; netHands.Read(default, 0); Sim.SetNet(me, default); Rod?.ResetLine(); foreach (var id2 in new List<uint>(others.Keys)) Leave(id2); if (net != null) net.Hide(); foreach (var f in drawn.Values) if (f != null) UnityEngine.Object.Destroy(f.gameObject); drawn.Clear(); if (app.Player != null) app.Player.LineOff(); uint id = me; app.Server?.Run(w => { if (w.Players.TryGetValue(id, out var p)) p.Session.RunElsewhere(false); });
        }
        public void Dispose()
        {
            if (On) Stop(); InstancedScatter.Ground = null; if (app.Hud != null) app.Hud.RemoveReef(this); gpu.Dispose(); sea.Dispose(); if (devices != null) UnityEngine.Object.Destroy(devices.gameObject); Sim.Dispose(); if (root != null) UnityEngine.Object.Destroy(root.gameObject);
        }

        /// <summary>The kinds of fish that have the new senses. Another kind is one more line here and in FishSpecies.</summary>
        static bool IsNew(SpeciesId s) => FishSpecies.Get((ushort)s) != null;
        /// <summary>An old fish that the new simulation has taken over isn't drawn, unless an AI angler has it on the line.</summary>
        public bool Replaces(in FishState f) => On && IsNew(f.Species) && f.Mode != FishMode.Hooked;
        /// <summary>
        /// How many of a kind, and in which circles. These numbers set the pace of the fishing. Most fish are at the wrecks. Four patches of flounder lie on the open sand, somewhere else in every world, and between them
        /// there is next to nothing, so it matters where the boat drifts. Measured, see docs/REEF.md. -reeffish 2 doubles them, for trying out.
        /// </summary>
        (int Count, float2 Centre, float Radius)[] Crowd(SpeciesDef d)
        {
            var wrecks = stocked; if (d.Id == SpeciesId.BlackSeaBass) return new[] { (More(90), wrecks, 40f) }; if (d.Id == SpeciesId.Bluefish) { float way = (app.Net.SeaSeed % 360) * Mathf.Deg2Rad; return new[] { (More(30), wrecks + 75 * new float2(Mathf.Cos(way), Mathf.Sin(way)), 8f) }; } /* One school, close together from the start. It comes by the wrecks now and then: starting there, it took every bait within seconds. */ if (d.Id != SpeciesId.SummerFlounder) return new[] { (More(d.Population), wrecks, 130f) };
            float turn = app.Net.SeaSeed % 90 * Mathf.Deg2Rad; float2 Patch(int i) => wrecks + 65 * new float2(Mathf.Cos(turn + i * Mathf.PI / 2), Mathf.Sin(turn + i * Mathf.PI / 2));
            return new[] { (More(150), wrecks, 40f), (More(40), Patch(0), 30f), (More(40), Patch(1), 30f), (More(40), Patch(2), 30f), (More(40), Patch(3), 30f), (More(40), wrecks, 130f) };
        }
        static int More(int n) { var a = Environment.GetCommandLineArgs(); int i = Array.IndexOf(a, "-reeffish"); return i >= 0 && i + 1 < a.Length && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float k) ? Mathf.Clamp(Mathf.RoundToInt(n * k), 0, 1000) : n; }
        static readonly float2 Middle = new(4, 14); float2 stocked = Middle; float look = 2; readonly Queue<SpeciesDef> moving = new();
        /// <summary>
        /// The map is 10 km wide, and fish that nobody can meet cost time all the same. So they are where the player's boat is: when it slows down somewhere else, those left behind go and others live there, on the nearest
        /// wreck if there is one. In water with 25 ft of sight nobody sees them come. One kind a frame, so that no frame gets long.
        /// </summary>
        void Crowds(float dt)
        {
            if (moving.Count > 0) { Settle(moving.Dequeue()); return; } look -= dt; if (look > 0) return; look = 2; if (caught != null || hooked || app.Player.Boat == null || !boatNow.TryGetValue(app.Player.Boat.Id, out var b)) return;
            var at = new float2(b.Position.x, b.Position.z); if (math.distancesq(at, stocked) < 200 * 200 || math.lengthsq(b.Velocity) > 25 || bed.DepthAt(at.x, at.y) < 1.2f) return;
            float2 to = at; float best = 140 * 140; if (math.distancesq(at, Middle) < 200 * 200) to = Middle; else foreach (var t in Sunken.All) { float2 q = new(t.X, t.Z); float far = math.distancesq(q, at); if (far < best) { best = far; to = q; } }
            if (math.distancesq(to, stocked) < 1) return; stocked = to; foreach (var d in Species.All) if (Array.IndexOf(d.Sectors, SectorId.JerseyReef) >= 0 && FishSpecies.Get((ushort)d.Id) != null) moving.Enqueue(d);
            if (Sim.Fish.Count > fish.Length) fish = new FishAgentState[Sim.Fish.Count + 64]; fishCount = Sim.Fish.CopyAgents(fish); int left = 0; for (int i = 0; i < fishCount; i++) if (fish[i].Activity != FishActivity.Hooked && math.distancesq(new float2(fish[i].Position.x, fish[i].Position.z), at) > 60 * 60) { Sim.Fish.Remove(fish[i].FishId); left++; } fishCount = 0; Debug.Log($"[LVN] reef: the boat is at {at.x:0}, {at.y:0}; {left} fish left behind, the new ones live round {to.x:0}, {to.y:0}");
        }
        void Settle(SpeciesDef d) { uint seed = (app.Net.SeaSeed ^ 0x51AB1Eu) + (uint)d.Id * 977 + (uint)(int)math.floor(stocked.x) * 73856093u ^ (uint)(int)math.floor(stocked.y) * 19349663u; if (math.distancesq(stocked, Middle) < 1) seed = (app.Net.SeaSeed ^ 0x51AB1Eu) + (uint)d.Id * 977; var kind = FishSpecies.Get((ushort)d.Id); foreach (var (count, centre, radius) in Crowd(d)) Sim.Populate(new[] { new ReefStock { Kind = kind, Count = count, TypicalKg = d.TypicalKg, MinKg = d.MinKg, MaxKg = d.MaxKg } }, centre, radius, seed += 7717); }
        readonly Dictionary<uint, BoatState> boatNow = new();

        void Stock()
        {
            stocked = Middle; moving.Clear();
            // Where steel scrap lies on the sand: nobody settles down on it. Items hold x, height, z and scale.
            var scrap = new List<float3>(); foreach (var s in UnityEngine.Object.FindObjectsByType<InstancedScatter>(FindObjectsInactive.Include, FindObjectsSortMode.None)) if (s.Data != null && s.name.StartsWith("Instanced SteelScrap")) { float wide = s.name[^1] switch { '0' => .33f, '1' => .48f, _ => .25f }; foreach (var i in s.Data.Items) scrap.Add(new float3(i.x, i.z, wide * i.w)); }
            Sim.Fish.SetClutter(scrap.ToArray()); Debug.Log($"[LVN] reef: {scrap.Count} pieces of scrap to lie clear of");
            foreach (var d in Species.All) if (Array.IndexOf(d.Sectors, SectorId.JerseyReef) >= 0 && FishSpecies.Get((ushort)d.Id) != null) Settle(d);
        }

        // ---- the frame -----------------------------------------------------------------------------------------------------

        /// <summary>Once a frame, after boats and player have moved.</summary>
        public void Tick(float dt)
        {
            if (!On || dt <= 0) return; var c = app.Player.Controls; Gear(false); Boats(dt); Bodies(dt); Hands(c, dt); Think(dt);
            Sim.Advance(dt); gpu.Follow(app.Cam.transform.position.x, app.Cam.transform.position.z); gpu.Upload(); Crowds(dt); float ntu = Sim.Sea.State.Ntu; ReefHaze.FromWater(WaterClarity.DiverSight(ntu), ntu); ping += dt; if (ping >= PingEvery) { Sim.Ping(ping); ping = 0; }
            var rod = Rod; var hub = Sim.Feel; hub.RodTip = rod.RodTip; hub.RodRight = app.Player.RodTurn * Vector3.right; hub.FreeSpool = open; var ear = app.Cam.transform; hub.Ears = new Ears { Position = ear.position, Rotation = ear.rotation, UnderWater = app.Rig != null && app.Rig.Underwater > .5f };
            InstancedScatter.Ground = bed; InstancedScatter.Clock = Sim.Time + Sim.Behind; Fight(rod); DrawFish(dt); DrawNet(dt); if (caught == null) { if (c.Why) Replay.Toggle(); Replay.Tick(); } /* the catch screen comes first */ Meter.Tick(hub.Line); Report(dt, rod);
        }

        void Gear(bool force)
        {
            var g = app.Net.Profile.Gear; if (!g.Drifts || !force && rigged is { } had && had.Equals(g)) return; var old = Rod; if (old != null && old.State != RigState.AtRod) old.ResetLine();
            var s = Setup(g); s.Main = Line(g.LineDef); if (g.LeaderDef.Line != null) { s.Rig.Leader = Line(g.LeaderDef.Line); s.Rig.LeaderLength = Mathf.Max(.4f, g.LeaderDef.Length); }
            if (!Sim.Rods.Equip(me, s)) return; rigged = g; var now = Rod; now.Raised -= OnTackle; now.Raised += OnTackle;
            Sim.Feel.Gear = new GearFeel { Line = g.LineDef.Material == LineMaterial.Braid ? Feel.LineKind.Braid : g.LineDef.Material == LineMaterial.Fluoro ? Feel.LineKind.Fluoro : Feel.LineKind.Mono, LineDiameterMm = g.LineDef.DiameterMm, LineDensity = g.LineDef.Density, StretchPercent = g.LineDef.StretchPercent, RodSensitivity = g.RodDef.Sensitivity, DragClicksPerTurn = GearFeel.Default.DragClicksPerTurn, WhinePerTurn = GearFeel.Default.WhinePerTurn };
        }
        /// <summary>Rod, rig and whatever hangs on the hook, as the simulation knows them. Every rig gets a number of its own, because fish look it up by that.</summary>
        static TackleSetup Setup(in Loadout g)
        {
            var soft = g.Soft > 0 ? Baits.Soft[g.Soft - 1].Dyed(Baits.Colours[g.Colour]) : null; var natural = g.Natural > 0 ? Baits.Natural[g.Natural - 1] : null; TackleSetup s;
            if (g.IsJig) s = TackleSetup.JerseyJig(g.Lure == TackleCatalog.Bucktail ? Baits.Bucktail(g.LeadOunces) : Baits.Jighead(g.LeadOunces), soft, natural); else { s = TackleSetup.JerseyDrift(g.LeadOunces); s.Rig.Put(null, soft, natural); } s.RigId = ++rigs; return s;
        }
        static LineSpec Line(LineDef d) => new() { Name = d.Name, Kind = d.Material == LineMaterial.Braid ? Tackle.LineKind.Braid : d.Material == LineMaterial.Fluoro ? Tackle.LineKind.Fluorocarbon : Tackle.LineKind.Nylon, Diameter = d.DiameterMm * .001, BreakN = d.BreakKg * 9.81, StretchAtBreak = d.StretchPercent * .01, AbrasionResistance = d.AbrasionResistance };

        void Boats(float dt)
        {
            int n = 0; foreach (var (id, v) in app.Boats)
            {
                if (n >= boats.Length) break; Vector3 at = v.transform.position; Quaternion q = v.transform.rotation; var b = new BoatState { BoatId = id, Position = at, Rotation = q };
                if (boatWas.TryGetValue(id, out var was) && (at - was.At).sqrMagnitude < 25) { b.Velocity = (at - was.At) / dt; (q * Quaternion.Inverse(was.Turn)).ToAngleAxis(out float deg, out var axis); if (deg > 180) deg -= 360; if (float.IsFinite(axis.x)) b.AngularVelocity = axis * (deg * Mathf.Deg2Rad / dt); }
                boatWas[id] = (at, q); boatNow[id] = b; boats[n++] = b; if (hulls.Add(id)) Sim.SetHull(id, new HullShape { Length = WorldLayout.BoatLength, Beam = WorldLayout.BoatBeam, Gunwale = WorldLayout.BoatDeckSpots[0].y + LandingNetBody.RailHeight, Keel = -.9f });
                if (Sim.Screen != null && app.Assets.SonarGlow != null && id == Boat && screens.Add(v.transform)) SonarScreen.AddTo(v.transform, id, Sim.Screen, app.Assets.SonarGlow);
            }
            Sim.Sea.Drawn = sea.Refresh(app.Rig != null ? app.Rig.Water : null, boats.AsSpan(0, n), Sim.Time + Sim.Behind + dt) ? sea : null; Cost(dt); Sim.SetBoats(boats.AsSpan(0, n)); Sim.LocalBoat = Boat;
        }
        uint Boat => app.Player.Boat != null ? app.Player.Boat.Id : uint.MaxValue;

        float costT = 10; double simSum; int simN;
        /// <summary>One line in the log every half minute: what the simulation and the lookup of the drawn sea cost.</summary>
        void Cost(float dt) { simSum += Sim.LastMs; simN++; costT -= dt; if (costT > 0) return; costT = 30; Debug.Log($"[LVN] reef: {Sim.TakeCosts()}; {simSum / simN:0.00} ms a frame on average, slowest tick {Sim.TakeWorst():0.00} ms, drawn sea {sea.AverageMs:0.000} ms, {Sim.Fish.Count} fish, {drawn.Count} drawn, {others.Count + 1} rods"); simSum = 0; simN = 0; }

        float calm; readonly Dictionary<uint, float3> lastButt = new(); readonly Dictionary<uint, float> held = new();
        void Bodies(float dt)
        {
            var p = app.Player; int n = 0; var cam = app.Cam.transform; Vector3 eyes = p.Pos + Vector3.up * PersonBody.Eye; bodies[n++] = new AnglerBody { AnglerId = me, Player = 0, BoatId = Boat, Feet = p.Pos, Facing = Quaternion.Euler(0, p.Heading, 0), Head = eyes, HeadRotation = p.LureCam ? Quaternion.Euler(0, p.Yaw, 0) : cam.rotation, RodButt = p.RodButt, RodRotation = p.RodTurn, HasPose = true };
            // AI anglers with the drift outfit fish with the same rods as the player. Anyone else is only seen by the fish.
            foreach (var o in others.Values) o.Seen = false; double rt = app.Net.RenderTime; foreach (var (id, t) in app.Net.Players)
            {
                if (id == me || n >= bodies.Length) continue; float k = t.Blend(rt); bool aboard = t.B.Boat >= 0 && app.Boats.TryGetValue((ushort)t.B.Boat, out _); Vector3 at = aboard ? app.Boats[(ushort)t.B.Boat].transform.TransformPoint(t.B.DeckPos) : Vector3.LerpUnclamped(t.A.Pos, t.B.Pos, k); var q = Quaternion.Euler(0, t.B.Yaw, 0);
                bool fishes = aboard && t.B.Gear.Drifts; Other me2 = null; if (fishes) { me2 = Join(id, t.B); me2.Seen = true; me2.Yaw = Mathf.LerpAngle(t.A.Yaw, t.B.Yaw, k); q = Quaternion.Euler(0, me2.Yaw, 0); me2.Butt = at + q * t.B.Butt; me2.Rod = q * Quaternion.Euler(-me2.Mind.Raise, 0, 0); }
                bodies[n++] = new AnglerBody { AnglerId = id, Player = fishes ? 0 : id, BoatId = aboard ? (uint)t.B.Boat : uint.MaxValue, Feet = at, Facing = q, Head = at + Vector3.up * PersonBody.Eye, HeadRotation = q, HasPose = fishes, RodButt = fishes ? me2.Butt : default, RodRotation = fishes ? me2.Rod : quaternion.identity };
            }
            gone.Clear(); foreach (var (id, o) in others) if (!o.Seen) gone.Add(id); foreach (var id in gone) Leave(id);
            // While somebody is put on a boat or carried far in one step, their rig is held still. Being torn along would cost the sinker before the first cast.
            for (int i = 0; i < n; i++) { ref var b = ref bodies[i]; if (!b.HasPose) continue; bool far = !lastButt.TryGetValue(b.AnglerId, out var was) || math.distancesq(was, b.RodButt) > 1; if (far && b.AnglerId != me) held[b.AnglerId] = 1; else if (far) calm = Mathf.Max(calm, 1); lastButt[b.AnglerId] = b.RodButt; }
            calm -= dt; if (calm > 0) { open = false; Rod.ForgetWorld(); } gone.Clear(); foreach (var id in held.Keys) gone.Add(id); foreach (var id in gone) { held[id] -= dt; if (held[id] <= 0) held.Remove(id); else Sim.Rods.Find(id)?.ForgetWorld(); }
            Sim.SetBodies(bodies.AsSpan(0, n));
        }

        /// <summary>From now on this PC runs the rod of an AI angler, on fewer pieces than the player's, and a mate nets the fish.</summary>
        Other Join(uint id, in Net.PlayerState p)
        {
            if (others.TryGetValue(id, out var o)) return o; others[id] = o = new Other { Mind = new ReefAngler(id * 7919UL + 13), Rod = Quaternion.identity }; Sim.Rods.Equip(id, Setup(p.Gear), true); Sim.Net.Mate(id, true); app.Server.Run(w => { if (w.Players.TryGetValue(id, out var q)) q.Session.RunElsewhere(true); }); return o;
        }
        void Leave(uint id) { if (!others.Remove(id)) return; Sim.Rods.Remove(id); app.Server?.Run(w => { if (w.Players.TryGetValue(id, out var q)) q.Session.RunElsewhere(false); }); }
        void Think(float dt)
        {
            foreach (var (id, o) in others) { var r = Sim.Rods.Find(id); if (r == null) continue; o.Mind.Step(r, Sim.Fish.TryGetCatch(id, out var f) ? f.Mouth.y : -9, dt); Sim.SetHands(new RodHands { AnglerId = id, FullCrankRpm = r.HasFish ? ReefAngler.Pace : 200, DragSetting = ReefAngler.Drag, Reel = o.Mind.Reel }); }
        }

        float drag = .28f;
        /// <summary>Left button: with the rig at the rod it lets go. On the way down a click slows the drop, and a longer press stops it, puts the reel in gear and winds. See SpoolHand.</summary>
        float pressedFor; bool stopped; readonly DropBack back = new(); readonly SpoolHand spool = new(); int drops;
        /// <summary>
        /// Letting the rig down again while it's out. A short tap on the reel does it, for when the boat drifts over deeper water. After a missed strike it happens by itself, see DropBack.
        /// </summary>
        void LetDown(in PlayerControls c, float dt, bool still)
        {
            var rod = Rod; bool can = rod.State == RigState.Out && rod.Fight.Fish.Contact is not (HookContact.Hooked or HookContact.Mouthed) && !rod.OnBottom && caught == null && !still && !NetInHand;
            Vector3 at = rod.Setup.Rig.IsJig ? rod.Bait : rod.Sinker; if (back.Step(rod, Biting, hooked, c.Reel || c.Pump || c.Lower && rod.Setup.Rig.IsJig, can, at.y - Sim.Sea.Bed.HeightAt(at.x, at.z), dt)) { open = true; spool.Open(false); Say("It let go. Dropping back down.", 2); } else if (back.Stop(rod, c.Pump)) open = false;
            if (c.Reel) { pressedFor += Mathf.Min(dt, .05f); /* a click during a stall is still a short one */ return; } if (pressedFor > 0 && pressedFor < .2f && !stopped && can && !open) { open = true; spool.Open(false); Say("Letting line out. Hold to stop.", 1.5f); } pressedFor = 0; stopped = false;
        }
        void Hands(in PlayerControls c, float dt)
        {
            var rod = Rod; bool was = open, modal = app.Hud.ModalOpen, still = app.Player.Body.Swimming || app.Player.Mover.Climbing, press = c.Reel && !pressed && !modal; pressed = c.Reel; drag = Mathf.Clamp(drag + c.Drag * .05f, .05f, 1);
            if (press && caught == null && !still) { if (rod.State == RigState.AtRod) { if (NeedsRig) { rod.ResetLine(); app.Hud.Note("You tied on a new rig", 2); } open = stopped = true; spool.Open(true); if (drops++ < 3) Say("Click on the way down to slow the spool, or it can tangle.", 4); } else { stopped = open; back.Forget(); } } if (rod.State == RigState.Lost && press) { rod.ResetLine(); open = false; app.Hud.Note("You tied on a new rig", 2); }
            if (open && was) { bool late = spool.RunsOn; if (spool.Step(press && caught == null && !still, c.Reel && !modal && !still, Biting || c.Pump, dt)) { open = false; stopped = true; spool.Shut(); if (late && rod.TangleTurns <= 0) Say(Down, 3); } } else if (!open) spool.Rest(dt);
            LetDown(c, dt, still || modal); var (thumb, brake) = spool.Press(rod.Setup); Sim.SetHands(new RodHands { AnglerId = me, DragSetting = drag, FullCrankRpm = app.Player.LureCam && !c.Pump ? SlowCrank : FastCrank /* raising the rod to strike always winds fast */, Reel = new ReelHands { Crank = c.Reel && !open && !still && caught == null && rod.State == RigState.Out ? 1 : 0, FreeSpool = open, Thumb = open ? thumb : 0, Brake = brake } });
            Sim.SetNet(me, netHands.Read(new NetButtons { Net = c.Net && !modal && !still && caught == null, Mouse = c.Mouse, Lift = c.NetLift }, dt));
        }

        /// <summary>Something is missing at the end of the line, or the rod is broken.</summary>
        public bool NeedsRig => On && (Rod.SinkerGone || Rod.RodBroken || Rod.State == RigState.Lost);
        /// <summary>Q. With a fish on, the player has already held the key long enough.</summary>
        public void ResetLine() { Rod.ResetLine(); open = false; app.Hud.Note("Line reset, with a sound rig", 1.6f); }

        // ---- what the rest of the game reads -------------------------------------------------------------------------------

        /// <summary>The older parts of the game read rod and line from one record. While the simulation runs, that record says what it says.</summary>
        void Overlay(ref Net.SelfState s)
        {
            if (caught != null) { s.State = AnglerState.TrophyReveal; s.LureWet = false; s.TensionN = 0; s.DragSlip = 0; return; } var r = Rod; Sim.Rods.TryGetLure(me, out var lure); s.State = StateOf(r); s.Charge = 0; s.Lure = r.Bait; s.Tip = r.RodTip; s.LureWet = r.State == RigState.Out && r.Bait.y < 0; s.OnBottom = r.State == RigState.Out && r.OnBottom;
            s.LineOut = (float)r.LineOut; s.LineDepth = Mathf.Max(0, -r.Bait.y); s.TensionN = (float)r.TensionN; s.BreakN = r.Strain > .01 ? (float)(r.TensionN / r.Strain) : (float)(r.Setup.Main.BreakN * r.Setup.Main.KnotStrength); s.DragN = (float)r.DragN; s.Wear = (float)r.Wear; s.DragSlip = (float)r.DragSlip; s.LureSpeed = math.length(lure.Velocity); s.Fish = Sim.Fish.TryGetCatch(me, out var f) && f.Contact == HookContact.Hooked ? f.FishId : 0;
        }
        static AnglerState StateOf(TackleSim r) => r.State != RigState.Out ? AnglerState.Idle : r.Fight.Fish.Contact == HookContact.Hooked ? AnglerState.Fighting : r.Bait.y < 0 ? AnglerState.LureInWater : AnglerState.Flight;

        /// <summary>Fish near a point, for the lure cameras.</summary>
        public void Near(Vector3 at, float within, List<(uint Id, Vector3 At)> into) { for (int i = 0; i < fishCount; i++) if (math.distancesq(fish[i].Position, at) < within * within) into.Add((fish[i].FishId, fish[i].Position)); }

        /// <summary>The server hears about the rod ten times a second, so that avatars, party list and boats go on working.</summary>
        void Report(float dt, TackleSim r)
        {
            report -= dt; if (report > 0) return; report = .1f; if (caught == null) Report(me, r, app.Player.RodButt, app.Player.RodTurn); foreach (var (id, o) in others) { var q = Sim.Rods.Find(id); if (q != null) Report(id, q, o.Butt, o.Rod); }
        }
        void Report(uint id, TackleSim r, Vector3 butt, Quaternion turn)
        {
            Sim.Rods.TryGetLure(id, out var lure); var say = new RodReport { State = StateOf(r), Lure = r.Bait, LureVel = lure.Velocity, Tip = r.RodTip, Butt = butt, RodDir = turn * Vector3.forward, LineOut = (float)r.LineOut, TensionN = (float)r.TensionN, DragSlip = (float)r.DragSlip, Wet = r.State == RigState.Out && r.Bait.y < 0, OnBottom = r.OnBottom }; app.Server.Run(w => { if (w.Players.TryGetValue(id, out var p)) p.Session.Repeat(say); });
        }

        // ---- what happens --------------------------------------------------------------------------------------------------

        const string Down = "On the bottom. Raise and lower the rod to work the bait.";
        void Say(string text, float seconds = 3) => app.Hud.Note(text, seconds);
        void OnTackle(TackleSim r, TackleEvent e)
        {
            switch (e)
            {
                case TackleEvent.Splash: Vector3 at = r.Sinker; at.y = 0; app.Audio.At("Plop1", at, 1); app.Ripples?.Splash(at, .16f, .075f, .5f); app.Fx.Spray(at + Vector3.up * .03f, Vector3.up * 1.7f, 26, .05f, .45f); break;
                case TackleEvent.Bottom: if (open && spool.Bottom()) { open = false; spool.Shut(); Say(Down, 3); } break;
                case TackleEvent.Snagged: Say("Hung up. Work the rod up and down to shake it loose, or drive back over it.", 4); break;
                case TackleEvent.Freed: Say("It came free.", 2); break;
                case TackleEvent.SinkerLost: Say("The sinker is gone. Press Q for a new one.", 4); break;
                case TackleEvent.RigLost: open = false; app.Audio.At("LineSnap", app.Player.Pos + Vector3.up, 1); Say("The line parted and the rig is gone. Click to tie on a new one.", 4); break;
                case TackleEvent.RodBroke: open = false; app.Audio.At("LineSnap", app.Player.Pos + Vector3.up, 1); Say("The rod broke. Press Q for the spare.", 5); break;
                case TackleEvent.Tangled: Say("The spool ran on and the line is in a knot. It takes a few seconds to pick out. Next time, click on the way down to slow it.", 5); break;
                case TackleEvent.TangleCleared: Say("The knot is out.", 2); break;
                case TackleEvent.Back: open = false; break;
            }
        }
        /// <summary>A fish has the bait in its mouth right now, so raising the rod can set the hook. The same state that the strike itself goes by.</summary>
        public bool Biting => On && caught == null && Rod.State == RigState.Out && Rod.Fight.Fish.Contact == HookContact.Mouthed;
        void Fight(TackleSim r)
        {
            if (Biting) Say("BITE!  Raise the rod and reel", .5f);
            bool on = r.State == RigState.Out && r.Fight.Fish.Contact == HookContact.Hooked; if (on && !hooked) { open = false; Say("Fish on!", 2); } hooked = on;
            if (on && r.Bait.y > -3.5f && !NetInHand && Time.time - notedAt > 25) { notedAt = Time.time; Say("Hold F for the net. Move it with the mouse, and lift with the left button.", 5); }
        }
        void OnNet(uint angler, LandingEvent e)
        {
            if (angler != me) return; switch (e) { case LandingEvent.LastRun: Say("It's running again. Let it go.", 2.5f); break; case LandingEvent.InTheBag: Say("It's in the net. Lift!", 2); break; case LandingEvent.SlippedOut: Say("It slipped out of the net.", 2); break; case LandingEvent.Lost: Say("It got off.", 3); break; }
        }
        void OnLanded(LandedFish f)
        {
            var species = (SpeciesId)f.Species; if (f.AnglerId != me) { if (others.TryGetValue(f.AnglerId, out var o)) o.Mind.Rest(14); Book(f.AnglerId, species, f.Kg); Newcomer(species); return; } caught = f; open = hooked = false; shown = new FishState { Id = f.FishId, Species = species, Kg = f.Kg, Pos = app.Player.Pos, Mode = FishMode.Hooked, Stamina = .2f };
            Book(me, species, f.Kg);
        }
        void Book(uint id, SpeciesId species, float kg) => app.Server.Run(w => { if (w.Players.TryGetValue(id, out var p)) p.Session.LandElsewhere(Ecosystem.Guest(Species.Get(species), kg)); });
        /// <summary>One comes for every one that is taken, so the reef doesn't empty. Over time each circle gets its share.</summary>
        void Newcomer(SpeciesId s) { var d = Species.Get(s); var crowd = Crowd(d); int all = 0; foreach (var c in crowd) all += c.Count; if (all == 0) return; int turn = (int)((born + 1) * 37 % (uint)all), at = 0; while (turn >= crowd[at].Count) turn -= crowd[at++].Count; Sim.Fish.Populate(FishSpecies.Get((ushort)s), 1, crowd[at].Centre, crowd[at].Radius, d.TypicalKg, d.MinKg, d.MaxKg, app.Net.SeaSeed + ++born * 6151); }
        /// <summary>Keep or let go. True when the fish was one of ours.</summary>
        public bool Resolve(bool keep)
        {
            if (caught == null) return false; if (!keep) { Vector3 at = app.Player.Pos + app.Player.Flat * 2.2f; at.y = -.4f; LandingModule.LetGo(Sim.Fish, caught, at, Sim.Time); } else Newcomer((SpeciesId)caught.Species); caught = null; uint id = me; app.Server.Run(w => { if (w.Players.TryGetValue(id, out var p)) w.ResolveCatch(p, keep); }); return true;
        }

        // ---- pictures ------------------------------------------------------------------------------------------------------

        void DrawFish(float dt)
        {
            if (Sim.Fish.Count > fish.Length) fish = new FishAgentState[Sim.Fish.Count + 64]; fishCount = Sim.Fish.CopyAgents(fish); float late = (float)Sim.Behind; Vector3 cam = app.Cam.transform.position, lure = Rod.Bait; bool wet = Rod.State == RigState.Out && lure.y < 0; gone.Clear(); foreach (var id in drawn.Keys) gone.Add(id);
            for (int i = 0; i < fishCount; i++)
            {
                ref var f = ref fish[i]; f.Position += f.Velocity * late; Vector3 at = f.Position;
                // One sees about 20 ft down there, so a deep fish is only drawn near the camera or the bait. The second number keeps a fish at the edge from coming and going.
                float seen = at.y > -4 ? SeenFrom : drawn.ContainsKey(f.FishId) ? 18 : 15; if ((at - cam).sqrMagnitude > seen * seen && (!wet || (at - lure).sqrMagnitude > seen * seen)) continue;
                if (!drawn.TryGetValue(f.FishId, out var v)) { v = FishView.Create(app.Assets, (SpeciesId)f.Species, Species.Get((SpeciesId)f.Species).TypicalKg, root); drawn[f.FishId] = v; } gone.Remove(f.FishId); Quaternion turn = f.Rotation; v.OnTheSand(Sim.Sea.Bed, Sim.Sea.Bottom, ref at, ref turn, f.LengthM, dt); v.transform.SetPositionAndRotation(at, turn); v.transform.localScale = Vector3.one * f.LengthM;
                Sim.Fish.TryGetDetail(f.FishId, out var d); v.Phase = d.TailPhase; v.Speed = f.Activity is FishActivity.Hooked ? Mathf.Clamp01(math.length(f.Velocity) / (f.LengthM * 3)) : d.Swing; v.HeadTurn = f.Activity is FishActivity.Hooked ? float.NaN : d.Head; float going = math.length(f.Velocity); v.Fins = going < .02f ? 0 : going < .25f ? 1 : .25f + .25f * Mathf.Clamp01(d.Swing); v.Bend = 0; v.Limp = 0; v.Mouth = d.Jaw; v.Joints(joints, Sim.Fish.CopyJoints(f.FishId, joints));
                v.Sense = new FishSense { Mode = ModeOf(f.Activity), Stamina = d.Stamina, Light = Mathf.Clamp01(app.Rig.SunElevation / 25f + .02f) * Mathf.Exp(at.y * .08f), HasTarget = d.HasGaze, Target = d.Gaze };
            }
            foreach (var id in gone) { UnityEngine.Object.Destroy(drawn[id].gameObject); drawn.Remove(id); }
        }
        static FishMode ModeOf(FishActivity a) => a switch { FishActivity.Rest or FishActivity.Buried => FishMode.Rest, FishActivity.Forage => FishMode.Feed, FishActivity.Investigate => FishMode.Investigate, FishActivity.Follow => FishMode.Stalk, FishActivity.Strike => FishMode.Strike, FishActivity.Hooked => FishMode.Hooked, FishActivity.Flee => FishMode.Flee, _ => FishMode.Cruise };

        void DrawNet(float dt)
        {
            if (net == null) return; bool out_ = Sim.Net.TryGetNet(me, out var v); if (!app.Player.NetMoves(ref v, out_, dt)) { net.Hide(); return; } bool has = Sim.Fish.TryGetCatch(me, out var f) && f.Hold.Any; net.Show(v, has, f, Sim.Sea.Sample(v.Hoop.x, v.Hoop.z, Sim.Time).Height, RodView.Tide, dt);
        }

        /// <summary>The sonar meets the real steel of the wrecks: their plates without the growth on them.</summary>
        void Wrecks()
        {
            if (Sim.Screen == null || app.Rig == null) return; var done = new HashSet<int>();
            foreach (var s in app.Rig.GetComponentsInChildren<InstancedScatter>(true))
            {
                int k = s.name.StartsWith("Instanced ") ? Array.IndexOf(Sunken.Names, s.name[10..]) : -1; if (k < 0 || !s.Lods[^1].isReadable || !done.Add(Sunken.First + k)) continue; var m = s.Lods[^1]; var p = new List<float3>(); foreach (var v in m.vertices) p.Add(v); Sim.Screen.Shapes.Register((uint)(ProxyShape.Locomotive + Sunken.First + k), p.ToArray(), m.triangles);
            }
            foreach (var t in app.Rig.GetComponentsInChildren<Transform>(true))
            {
                int kind = t.name == "Locomotive" ? 0 : t.name.StartsWith("SubwayCar") && t.name.Length == 10 ? t.name[9] - '0' + 1 : Array.IndexOf(Sunken.Names, t.name) is >= 0 and var k ? Sunken.First + k : -1; if (kind < 0 || !done.Add(kind)) continue; var points = new List<float3>(); var corners = new List<int>();
                foreach (var r in t.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name.Contains("_LOD") && !r.name.EndsWith(kind < Sunken.First ? "_LOD0" : "_LOD1")) continue; /* the simple model of the many small ones has all their steel */ var m = r.GetComponent<MeshFilter>().sharedMesh; if (m == null) continue; if (!m.isReadable) { Debug.LogWarning($"[LVN] sonar: the mesh {m.name} can't be read, so that wreck stays invisible to it"); continue; }
                    var mats = r.sharedMaterials; var place = t.worldToLocalMatrix * r.transform.localToWorldMatrix; int first = points.Count; bool any = false; for (int s = 0; s < m.subMeshCount && s < mats.Length; s++) if (mats[s] != null && (mats[s].name.Contains("ReefIron") || mats[s].name.Contains("ReefSteel") || mats[s].name.Contains("ReefConcrete"))) { any = true; foreach (int i in m.GetTriangles(s)) corners.Add(first + i); } if (any) foreach (var p in m.vertices) points.Add(place.MultiplyPoint3x4(p));
                }
                if (corners.Count > 0) Sim.Screen.Shapes.Register((uint)(ProxyShape.Locomotive + kind), points.ToArray(), corners.ToArray()); else Debug.LogWarning($"[LVN] sonar: no steel found on {t.name}");
            }
        }
    }
}
