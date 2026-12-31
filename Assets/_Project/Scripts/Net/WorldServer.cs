using System;
using System.Collections.Generic;
using System.IO;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Net
{
    public sealed class ServerBoat
    {
        public ushort Id; public BoatBody Body; public uint Pilot; public Vector3 Waypoint; public float WaypointTimer; /** Changing spots: the crew keeps its lines in. */ public bool Relocating; public BoatAnchor Anchor = new();
        /// <summary>The player whose boat this is. Boat 0 waits for the first one, and is not there for anybody until then.</summary>
        public uint Owner; public bool Crewed => Owner != 0 || Id is > 0 and < FirstExtra; public const ushort FirstExtra = 100;
        public Vector3 DeckToWorld(Vector3 local) => Body.Pos + Body.Rot * local;
    }

    public sealed class ServerPlayer
    {
        public uint Id; public PlayerProfile Profile; public bool IsBot; public FishingSession Session; public AnglerBot Bot;
        public SectorId Sector; public Vector3 Pos; public float Yaw; public bool Moving; public short BoatId = -1; public Vector3 DeckPos;
        public AnglerInput Input; public ushort Party; public byte Palette; public float Throttle, Steer; public string Token; public bool Dirty = true;
        /// <summary>Strike presses that arrived between two server steps. They are used once.</summary>
        public bool StrikeLatch; public float DragLatch;
        /// <summary>Where the rod butt is, from the feet and turned with the body. Butt is what the player sent, if they did, Held is what is used.</summary>
        public Vector3? Butt; public Vector3 Held;
        public string Name => Profile.Name;
    }

    public sealed class SectorSim
    {
        public SectorId Id; public Bathymetry Bed; public Hydrology Water; public WeatherSim Weather; public Ecosystem Eco; public OceanFft Sea;
        public readonly List<ServerBoat> Boats = new(); public readonly List<Tie> Ties = new(); public sealed class Tie { public Mooring Ropes; public ServerBoat A, B; }
        public ServerBoat Boat(int id) { foreach (var b in Boats) if (b.Id == id) return b; return null; }
        /// <summary>The boat this one has its ropes on. The pair is told once, on the boat that tied up.</summary>
        public ushort TiedTo(ServerBoat b) { foreach (var t in Ties) if (t.A == b) return t.B.Id; return Wire.NoBoat; }
        public readonly List<FishingSession> Sessions = new();
        public float Surface(float x, float z) => Sea != null ? Sea.HeightAt(x, z) : 0f;
    }

    /// <summary>The whole game world. Knows nothing about sockets, so tests can run it directly.</summary>
    public sealed class WorldServer
    {
        public readonly WorldClock Clock; public readonly SectorSim[] Sectors = new SectorSim[SectorInfo.Count];
        public readonly Dictionary<uint, ServerPlayer> Players = new();
        public readonly FishMarket Market; public readonly Leaderboard Board = new();
        public readonly List<CatchRecord> Feed = new(); public readonly uint SeaSeed; public double SimTime { get; private set; }
        public event Action<CatchRecord, bool> Caught; public event Action<ServerPlayer, SessionEvent> PlayerEvent; public event Action<string> Announce; public event Action<SectorId, Vector3, uint> Lightning; public event Action<Bounty> BountyPosted;
        readonly Rng rng; uint nextPlayer = 1; double lastGrowth;

        public WorldServer(Func<SectorId, Bathymetry> loadBed, ulong seed = 20261228, float startHour = 7.7f, float population = 1f)
        {
            rng = new Rng(seed); Clock = new WorldClock(startHour); Market = new FishMarket(seed + 1); SeaSeed = (uint)(seed & 0xFFFFFF) + 7;
            WeatherPreset[] start = { WeatherPreset.GoldenDawn, WeatherPreset.BlueHour, WeatherPreset.Cat4Storm, WeatherPreset.GoldenDawn, WeatherPreset.ClearDay };
            for (int i = 0; i < Sectors.Length; i++)
            {
                var id = (SectorId)i; var s = Sectors[i] = new SectorSim { Id = id, Bed = loadBed(id), Water = new Hydrology(id), Weather = new WeatherSim(start[i], seed + 10 + (ulong)i) };
                s.Eco = new Ecosystem(id, s.Bed, s.Water, seed + 100 + (ulong)i, (uint)(1 + i * 1000000), population);
                s.Weather.Lightning += (p, sd) => Lightning?.Invoke(id, p, sd);
                // Fish gather in the waters that anglers can reach.
                (s.Eco.Home, s.Eco.HomeRadius) = id switch { SectorId.AlpineLake => (new Vector2(28, 52), 82f), SectorId.TimberlineMarina => (new Vector2(52, 40), 85f), SectorId.ChinookRun => (new Vector2(0, 14), 60f), SectorId.JerseyReef => (new Vector2(4, 12), 75f), _ => (new Vector2(45, 95), 260f) }; s.Eco.HomeRadius = Mathf.Min(s.Eco.HomeRadius, s.Bed.Size * 0.45f); s.Eco.Gather();
                var fleet = WorldLayout.Boats(id); if (fleet.Length == 0) continue;
                RebuildSea(s);
                for (int b = 0; b < fleet.Length; b++)
                {
                    var spot = fleet[b];
                    s.Boats.Add(new ServerBoat { Id = (ushort)b, Body = new BoatBody(WorldLayout.BoatMass, WorldLayout.BoatLength, WorldLayout.BoatBeam, WorldLayout.BoatThrust) { Pos = spot.Pos, Rot = Quaternion.Euler(0, spot.Yaw, 0) }, Waypoint = spot.Pos, WaypointTimer = 60 + 75 * b });
                }
            }
        }

        public static WorldServer FromStreamingAssets(string root, float population = 1f) => new(id => Bathymetry.Load(Path.Combine(root, "World", SectorInfo.HeightFiles[(int)id])), population: population);

        void RebuildSea(SectorSim s) { var w = WeatherState.Of(s.Weather.Preset); s.Sea = new OceanFft(SeaSeed, w.WindSpeed, w.WindDirection); s.Sea.Evaluate(SimTime); }

        public ServerPlayer Join(PlayerProfile profile, SectorId sector, bool bot = false, string token = null)
        {
            var p = new ServerPlayer { Id = nextPlayer++, Profile = profile, IsBot = bot, Token = token, Palette = (byte)rng.Int(0, 8) };
            profile.Name = FreeName(profile.Name);
            p.Session = new FishingSession(p.Id, p.Name, Sectors[(int)sector].Eco, profile.Gear, rng.Next());
            p.Session.Raised += (s, e) => OnSession(p, e);
            Players[p.Id] = p; Place(p, sector); return p;
        }

        string FreeName(string wish) { string b = Clean(wish), s = b; int n = 2; while (NameTaken(s)) s = $"{b}_{n++}"; return s; }
        public void Rename(uint id, string name) { if (!Players.TryGetValue(id, out var p) || p.Name == Clean(name)) return; p.Profile.Name = FreeName(name); p.Dirty = true; }
        static string Clean(string s) { var b = new System.Text.StringBuilder(); foreach (char c in s ?? "") if ((char.IsLetterOrDigit(c) || c is '_' or '-') && b.Length < 16) b.Append(c); return b.Length == 0 ? "Angler" : b.ToString(); }
        bool NameTaken(string n) { foreach (var o in Players.Values) if (string.Equals(o.Name, n, StringComparison.OrdinalIgnoreCase)) return true; return false; }

        public void Leave(uint id) { if (!Players.Remove(id, out var p)) return; Sectors[(int)p.Sector].Sessions.Remove(p.Session); p.Session.Abort(); LeaveBoat(p); }

        public void Place(ServerPlayer p, SectorId sector, WorldLayout.Spot? at = null)
        {
            Sectors[(int)p.Sector].Sessions.Remove(p.Session);
            LeaveBoat(p);
            p.Sector = sector; var s = Sectors[(int)sector]; p.Session.MoveTo(s.Eco); if (!p.IsBot) { p.Profile.Arrive(sector); p.Session.Equip(p.Profile.Gear); } p.Session.Surface = s.Sea != null ? s.Surface : null; s.Sessions.Add(p.Session);
            var spot = at ?? WorldLayout.Spawn[(int)sector]; p.Pos = spot.Pos; p.Yaw = spot.Yaw; p.BoatId = -1;
            if (s.Boats.Count > 0) { int boat = p.IsBot ? 1 + (int)(p.Id % (uint)(WorldLayout.Boats(sector).Length - 1)) : BoatFor(p, s).Id; int aboard = 0; foreach (var o in Players.Values) if (o != p && o.Sector == sector && o.BoatId == boat) aboard++; p.BoatId = (short)boat; p.DeckPos = WorldLayout.BoatDeckSpots[aboard % WorldLayout.BoatDeckSpots.Length]; var mine = s.Boat(boat); if (mine.Pilot == 0) mine.Pilot = p.Id; }
            p.Input = new AnglerInput { Aim = Quaternion.Euler(0, p.Yaw, 0) * Vector3.forward }; p.Dirty = true;
        }

        void LeaveBoat(ServerPlayer p)
        {
            foreach (var q in Sectors) for (int i = q.Boats.Count - 1; i >= 0; i--) { var b = q.Boats[i]; if (b.Pilot == p.Id) b.Pilot = 0; if (b.Owner != p.Id) continue; b.Owner = 0; q.Ties.RemoveAll(t => t.A == b || t.B == b); if (b.Id >= ServerBoat.FirstExtra) q.Boats.RemoveAt(i); }
        }

        /// <summary>Every player has a boat of their own. The first on a map takes boat 0, and more are launched nearby.</summary>
        ServerBoat BoatFor(ServerPlayer p, SectorSim s)
        {
            var b = s.Boats[0]; if (b.Owner == 0) { b.Owner = p.Id; if (Crowded(s, b, b.Body.Pos, .5f)) Launch(s, b, b.Body.Pos, b.Body.Rot.eulerAngles.y); return b; }
            var home = WorldLayout.Boats(s.Id)[0]; ushort id = ServerBoat.FirstExtra; while (s.Boat(id) != null) id++;
            b = new ServerBoat { Id = id, Owner = p.Id, Body = new BoatBody(WorldLayout.BoatMass, WorldLayout.BoatLength, WorldLayout.BoatBeam, WorldLayout.BoatThrust) }; s.Boats.Add(b); Launch(s, b, s.Boats[0].Body.Pos, home.Yaw); return b;
        }

        static bool Crowded(SectorSim s, ServerBoat b, Vector3 at, float room)
        {
            Vector3 was = b.Body.Pos; b.Body.Pos = at; bool hit = false; foreach (var o in s.Boats) if (o != b && o.Crewed && Mooring.Gap(b.Body, o.Body, out _, out _, out _) < room) { hit = true; break; } b.Body.Pos = was; return hit;
        }

        /// <summary>Puts a boat at a place, or at the nearest clear water when another one lies there.</summary>
        static void Launch(SectorSim s, ServerBoat b, Vector3 at, float yaw)
        {
            b.Body.Vel = b.Body.AngVel = Vector3.zero; b.Body.Rot = Quaternion.Euler(0, yaw, 0); b.Anchor = new BoatAnchor(); Vector3 best = at; bool found = !Crowded(s, b, at, .5f) && s.Bed.DepthAt(at.x, at.z) > 3;
            for (int ring = 1; ring <= 12 && !found; ring++) for (int k = 0; k < 12 && !found; k++) { Vector3 c = at + Quaternion.Euler(0, yaw + 90 + k * 30, 0) * Vector3.forward * (ring * 8f); if (s.Bed.DepthAt(c.x, c.z) > 3 && !Crowded(s, b, c, 3)) { best = c; found = true; } }
            b.Body.Pos = new Vector3(best.x, s.Surface(best.x, best.z), best.z);
        }

        /// <summary>Carries on from where a player stood in another world: same spot, same boat, same anchor, and the same fish on the line.</summary>
        public void Settle(ServerPlayer p, Arrival a)
        {
            if (!a.HasPlace) return; var s = Sectors[(int)p.Sector]; float half = s.Bed.Size * .5f; p.Yaw = a.Yaw; bool Inside(Vector3 v) => Mathf.Abs(v.x) < half && Mathf.Abs(v.z) < half;
            if (p.BoatId >= 0)
            {
                if (!a.OnBoat || !Inside(a.BoatPos)) return; var b = s.Boat(p.BoatId); Launch(s, b, a.BoatPos, a.BoatYaw); Vector3 moved = b.Body.Pos - a.BoatPos; moved.y = 0; p.DeckPos = DeckShape.Clear(a.Deck); p.Pos = b.DeckToWorld(p.DeckPos);
                if (a.Anchored) { Vector3 at = a.AnchorAt + moved; at.y = s.Bed.HeightAt(at.x, at.z) + .1f; if (BoatAnchor.CanReach(at.y)) b.Anchor.Hold(at); }
            }
            else if (Inside(a.Pos)) { float g = s.Bed.HeightAt(a.Pos.x, a.Pos.z); if (a.Pos.y > Mathf.Max(g - .5f, -2f) && a.Pos.y < g + 8f) p.Pos = a.Pos; }
            p.Input.Aim = Quaternion.Euler(0, p.Yaw, 0) * Vector3.forward; if (!a.HasFight || Vector3.Distance(a.FishPos, p.Pos) > 400) return;
            var d = Species.Get(a.Species); if (d.IsBoss) return; var f = s.Eco.Spawn(d, new FishGenome { Growth = 1, Boldness = .5f, Metabolism = 1, Hue = Mathf.Clamp(a.Hue, -1, 1), Spots = .5f, Vigour = 1 }, Mathf.Clamp(a.Kg, d.MinKg, d.MaxKg));
            f.Pos = a.FishPos; f.Stamina = Mathf.Clamp01(a.Stamina); p.Session.ForceHook(f, Mathf.Clamp(a.LineOut, 1, 400));
        }

        /// <summary>Ties the player's boat to the nearest friend's, or casts off. Returns what to tell the player.</summary>
        public string ToggleTie(ServerPlayer p)
        {
            var s = Sectors[(int)p.Sector]; var b = p.BoatId >= 0 ? s.Boat(p.BoatId) : null; if (b == null || b.Pilot != p.Id) return "You can only tie up from your own boat."; if (s.Ties.RemoveAll(t => t.A == b || t.B == b) > 0) return "Ropes off. You're free.";
            ServerBoat near = null; float gap = 20; foreach (var o in s.Boats) if (o != b && o.Owner != 0) { float g = Mooring.Gap(b.Body, o.Body, out _, out _, out _); if (g < gap) { gap = g; near = o; } }
            if (near == null) return "No friend's boat is close enough to tie up to."; var m = Mooring.TryTie(b.Body, near.Body, out string why); if (m == null) return why; s.Ties.Add(new SectorSim.Tie { Ropes = m, A = b, B = near }); return $"Tied up to {(Players.TryGetValue(near.Owner, out var q) ? q.Name : "the other boat")}.";
        }

        /// <summary>How many AI anglers keep a single player company. Each friend takes the place of one. Below zero leaves them alone.</summary>
        public int BotGoal = -1; double nextCount;
        void BalanceBots()
        {
            if (BotGoal < 0 || SimTime < nextCount) return; nextCount = SimTime + 1; int people = 0, bots = 0; foreach (var p in Players.Values) if (p.IsBot) bots++; else people++; int want = Mathf.Max(0, BotGoal - Mathf.Max(0, people - 1));
            if (bots < want) AnglerBot.AddOne(this, rng.Int(0, 1000), rng); if (bots <= want) return;
            // The one who goes should not vanish in front of anybody: off the players' maps if possible, else the farthest that has its line in.
            ServerPlayer go = null; float far = -1; foreach (var p in Players.Values) { if (!p.IsBot || p.Session.State != AnglerState.Idle) continue; float d = 1e6f; foreach (var q in Players.Values) if (!q.IsBot && q.Sector == p.Sector) d = Mathf.Min(d, Vector3.Distance(p.Pos, q.Pos)); if (d > far) { far = d; go = p; } }
            if (go != null && far > 25) Leave(go.Id);
        }

        public void SetWeather(SectorId sector, WeatherPreset w) { var s = Sectors[(int)sector]; if (s.Weather.Preset == w) return; s.Weather.SetPreset(w); if (s.Sea != null) RebuildSea(s); }

        public bool SetGear(ServerPlayer p, Loadout g) { if (!p.Profile.Owns(g)) return false; if (p.Session.State != AnglerState.Idle) p.Session.Abort(); if (!p.Session.Equip(g)) return false; p.Profile.Gear = g; p.Dirty = true; return true; }

        /// <summary>Moves a player on foot. The server checks speed and ground, the client only asks.</summary>
        public void MoveRequest(ServerPlayer p, Vector3 pos, float yaw, float dt)
        {
            p.Yaw = yaw; if (p.BoatId >= 0)
            {
                Vector3 l = pos; Vector3 st = Vector3.ClampMagnitude(l - p.DeckPos, 5.5f * dt + 0.05f); p.Moving = st.sqrMagnitude > 1e-5f; p.DeckPos = DeckShape.Slide(p.DeckPos, st); return;
            }
            Vector3 step = pos - p.Pos; float up = Mathf.Clamp(step.y, -8f * dt - 0.05f, 4f * dt + 0.05f); step.y = 0; step = Vector3.ClampMagnitude(step, 6.5f * dt + 0.05f);
            Vector3 q = p.Pos + step; q.y = p.Pos.y + up; float ground = Sectors[(int)p.Sector].Bed.HeightAt(q.x, q.z);
            if (q.y < ground - 0.35f) q.y = ground; if (q.y < -2f) return; // swimmers float higher than this
            p.Moving = step.sqrMagnitude > 1e-5f; p.Pos = q;
        }

        /// <summary>Lets an angler near a boss fight put a hook into the same fish.</summary>
        public bool AssistBoss(ServerPlayer p)
        {
            if (p.Session.State is not (AnglerState.Idle or AnglerState.LureInWater)) return false;
            foreach (var f in Sectors[(int)p.Sector].Eco.Fish)
                if (f.Def.IsBoss && f.HookedBy.Count > 0 && Vector3.Distance(f.Pos, p.Pos) < 120f) { p.Session.ForceHook(f, Vector3.Distance(p.Session.RodTip, f.Pos)); return true; }
            return false;
        }

        /// <summary>The boat menu: outboards, and whether the size and catch limits hold for this angler.</summary>
        public void SetBoat(ServerPlayer p, int engine, bool noLimits) { p.Profile.Engine = Outboards.Clean(engine); p.Profile.NoLimits = noLimits; p.Dirty = true; }
        /// <summary>The outboards of a boat are those its owner picked. Crews of the computer have the ones that belong to the boat.</summary>
        public byte EngineOf(ServerBoat b) => b.Owner != 0 && Players.TryGetValue(b.Owner, out var p) ? p.Profile.Engine : (byte)0;

        /// <summary>Keeps or releases the landed fish. One that the limits protect goes back even when the angler wanted to keep it: see Kept of the record.</summary>
        public CatchRecord ResolveCatch(ServerPlayer p, bool keep)
        {
            if (p.Session.State != AnglerState.TrophyReveal) return null;
            if (keep && p.Session.Hooked is { } held) keep = p.Profile.Judge(held.Def.Id, held.Length, p.Sector, Clock.Seconds) == CatchVerdict.Keep;
            var f = p.Session.Resolve(keep, out int bounty); if (f == null) return null;
            var r = p.Profile.Book(f, p.Sector, keep, bounty, Market, Clock.Seconds); p.Dirty = true;
            Feed.Add(r); if (Feed.Count > 32) Feed.RemoveAt(0);
            bool trophy = f.IsTrophy; Caught?.Invoke(r, trophy);
            if (trophy) Announce?.Invoke(f.Def.IsBoss ? $"{p.Name} and crew have beaten THE LEVIATHAN! {r.Kg:0} kg" : $"TROPHY! {p.Name} landed {(f.Name != null ? f.Name + ", a" : "a")} {r.Kg:0.0} kg {f.Def.Name}");
            int rank = Board.Submit(r); if (rank == 1 && Feed.Count > 1) Announce?.Invoke($"{p.Name} leads the Timberline leaderboard with a {r.Kg:0.0} kg {f.Def.Name}");
            return r;
        }

        void OnSession(ServerPlayer p, SessionEvent e)
        {
            PlayerEvent?.Invoke(p, e);
            if (e == SessionEvent.LineSnapped && p.Session.LastBounty != null) { BountyPosted?.Invoke(p.Session.LastBounty); Announce?.Invoke($"BOUNTY {p.Session.LastBounty.Reward} cr: {p.Session.LastBounty.FishName}, {p.Session.LastBounty.Kg:0.0} kg, broke off {p.Name}"); }
        }

        public void Step(float dt)
        {
            SimTime += dt; Clock.Step(dt); Market.Step(dt); BalanceBots();
            foreach (var s in Sectors)
            {
                s.Weather.Step(dt); s.Water.Step(dt, Clock, s.Weather.Now); s.Eco.Now = Clock.Seconds; s.Eco.Solunar = Clock.Solunar;
                if (s.Sea != null) { s.Sea.Evaluate(SimTime); foreach (var b in s.Boats) StepBoat(s, b, dt); foreach (var t in s.Ties) t.Ropes.Step(dt); for (int i = 0; i < s.Boats.Count; i++) for (int j = i + 1; j < s.Boats.Count; j++) if (s.Boats[i].Crewed && s.Boats[j].Crewed) Mooring.Bump(s.Boats[i].Body, s.Boats[j].Body); }
            }
            foreach (var p in Players.Values)
            {
                p.Bot?.Step(this, p, dt); // may travel, so the sector is read afterwards
                var s = Sectors[(int)p.Sector];
                if (p.BoatId >= 0) p.Pos = s.Boat(p.BoatId).DeckToWorld(p.DeckPos);
                var i = p.Input; i.Strike |= p.StrikeLatch; i.DragDelta += p.DragLatch; p.StrikeLatch = false; p.DragLatch = 0;
                if (i.Aim.sqrMagnitude < 0.01f) i.Aim = Quaternion.Euler(0, p.Yaw, 0) * Vector3.forward;
                Vector3 flat = new Vector3(i.Aim.x, 0, i.Aim.z).normalized, side = Vector3.Cross(Vector3.up, flat);
                Quaternion body = Quaternion.Euler(0, p.Yaw, 0); i.Butt = p.Butt is { } held ? p.Pos + body * held : p.Pos + Vector3.up * 1.12f + flat * 0.32f + side * 0.16f; p.Held = Quaternion.Inverse(body) * (i.Butt - p.Pos);
                p.Session.Wind = s.Weather.Now.WindVector * 0.6f; p.Session.Current = Clock.Tide(s.Id);
                p.Session.Step(dt, i);
            }
            foreach (var s in Sectors) s.Eco.Step(dt, s.Weather.PressureTrend, s.Sessions);
            if (Clock.Seconds - lastGrowth > WorldClock.SecondsPerDay / 24) { float days = lastGrowth == 0 ? 0 : (float)((Clock.Seconds - lastGrowth) / WorldClock.SecondsPerDay); lastGrowth = Clock.Seconds; foreach (var s in Sectors) s.Eco.GrowDays(days); }
        }

        /// <summary>The person at the helm drops the anchor, or hauls it back up.</summary>
        public bool ToggleAnchor(ServerPlayer p) { if (p.BoatId < 0) return false; var s = Sectors[(int)p.Sector]; var b = s.Boat(p.BoatId); return b.Pilot == p.Id && b.Anchor.Toggle(b.Body, s.Bed.HeightAt); }

        /// <summary>True while the boat under this angler is changing spots.</summary>
        public bool Relocating(ServerPlayer p) => p.BoatId > 0 && Sectors[(int)p.Sector].Boat(p.BoatId).Relocating;
        void StepBoat(SectorSim s, ServerBoat b, float dt)
        {
            float throttle = 0, steer = 0; Players.TryGetValue(b.Pilot, out var pilot);
            if (pilot != null && !pilot.IsBot) { throttle = pilot.Throttle; steer = pilot.Steer; if (b.Anchor.State != AnchorState.Up) throttle = steer = 0; }
            else if (b.Id is > 0 and < ServerBoat.FirstExtra)
            {
                // Lie to and drift while lines are out. After some minutes the crew reels in, and the boat runs to another spot in one steady line.
                bool fishing = false; foreach (var p in Players.Values) if (p.Sector == s.Id && p.BoatId == b.Id && p.Session.State is not AnglerState.Idle) fishing = true;
                b.WaypointTimer -= dt; Vector3 to = b.Waypoint - b.Body.Pos; to.y = 0; Vector3 fwd = b.Body.Rot * Vector3.forward; fwd.y = 0; float turning = b.Body.AngVel.y;
                if (!b.Relocating && b.WaypointTimer <= 0)
                {
                    b.Relocating = true; b.WaypointTimer = 90; var home = WorldLayout.Boats(s.Id)[b.Id].Pos; b.Waypoint = home;
                    for (int k = 0; k < 20; k++) { var c = home + Quaternion.Euler(0, rng.Range(0, 360), 0) * Vector3.forward * rng.Range(20f, 60f); bool clear = s.Bed.DepthAt(c.x, c.z) > 9f && (c - b.Body.Pos).magnitude > 30; foreach (var o in s.Boats) if (o != b && ((o.Body.Pos - c).magnitude < 28 || (o.Waypoint - c).magnitude < 28)) clear = false; if (clear) { b.Waypoint = c; break; } } to = b.Waypoint - b.Body.Pos; to.y = 0;
                }
                if (b.Relocating && !fishing)
                {
                    float err = Vector3.SignedAngle(fwd, to, Vector3.up); steer = Mathf.Clamp(err / 45f - turning * 1.6f, -.6f, .6f); throttle = Mathf.Lerp(.42f, .14f, Mathf.Clamp01(Mathf.Abs(err) / 60f)) * Mathf.Clamp(to.magnitude / 25f, .35f, 1);
                    if (to.magnitude < 9f || b.WaypointTimer <= 0) { b.Relocating = false; b.WaypointTimer = rng.Range(200f, 420f); throttle = steer = 0; }
                }
                else steer = Mathf.Clamp(-turning * 1.5f, -.2f, .2f);
            }
            b.Body.Throttle = throttle; b.Body.Steer = steer; b.Body.Step(dt, s.Surface); b.Anchor.Step(dt, b.Body, s.Bed.HeightAt);
            // In the fjord a sea anchor keeps an unattended boat off the cliffs. Off Jersey the whole fleet drifts with the tide and, more so, the wind.
            if (Mathf.Abs(throttle) < 0.01f) { Vector3 v = b.Body.Vel, set = s.Id == SectorId.JerseyReef ? BoatDrift.Velocity(Clock.Tide(s.Id), s.Weather.Now.WindVector) : Vector3.zero; float k = Mathf.Exp(-dt * 0.8f); b.Body.Vel = new Vector3(Mathf.Lerp(set.x, v.x, k), v.y, Mathf.Lerp(set.z, v.z, k)); bool crewed = pilot != null && !pilot.IsBot; if ((crewed || b.Id == 0) && b.Anchor.State != AnchorState.Holding && set != Vector3.zero) BoatDrift.Swing(b.Body, s.Weather.Now.WindVector, dt); }
            if (b.Id is > 0 and < ServerBoat.FirstExtra && (pilot == null || pilot.IsBot)) foreach (var o in s.Boats) { if (o == b || !o.Crewed) continue; Vector3 off = b.Body.Pos - o.Body.Pos; off.y = 0; float gap = off.magnitude; if (gap < 13f && gap > .01f) b.Body.Vel += off / gap * ((13f - gap) * .35f * dt); } // AI skippers keep clear
            if (s.Bed.DepthAt(b.Body.Pos.x, b.Body.Pos.z) < 3f) { Vector3 n = s.Bed.NormalAt(b.Body.Pos.x, b.Body.Pos.z); n.y = 0; b.Body.Vel += n.normalized * dt * 6f; }
        }
    }
}
