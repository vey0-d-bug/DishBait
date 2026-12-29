using System;
using System.Collections.Generic;
using System.IO;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Net
{
    public sealed class ServerBoat
    {
        public ushort Id; public BoatBody Body; public uint Pilot; public Vector3 Waypoint; public float WaypointTimer; /** Changing spots: the crew keeps its lines in. */ public bool Relocating; public readonly BoatAnchor Anchor = new();
        public Vector3 DeckToWorld(Vector3 local) => Body.Pos + Body.Rot * local;
    }

    public sealed class ServerPlayer
    {
        public uint Id; public PlayerProfile Profile; public bool IsBot; public FishingSession Session; public AnglerBot Bot;
        public SectorId Sector; public Vector3 Pos; public float Yaw; public bool Moving; public short BoatId = -1; public Vector3 DeckPos;
        public AnglerInput Input; public ushort Party; public byte Palette; public float Throttle, Steer; public string Token; public bool Dirty = true;
        /// <summary>Strike presses that arrived between two server steps. They are used once.</summary>
        public bool StrikeLatch; public float DragLatch;
        public string Name => Profile.Name;
    }

    public sealed class SectorSim
    {
        public SectorId Id; public Bathymetry Bed; public Hydrology Water; public WeatherSim Weather; public Ecosystem Eco; public OceanFft Sea;
        public readonly List<ServerBoat> Boats = new(); public readonly List<FishingSession> Sessions = new();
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
            string baseName = Clean(profile.Name); profile.Name = baseName; int n = 2;
            while (NameTaken(profile.Name)) profile.Name = $"{baseName}_{n++}";
            p.Session = new FishingSession(p.Id, p.Name, Sectors[(int)sector].Eco, profile.Gear, rng.Next());
            p.Session.Raised += (s, e) => OnSession(p, e);
            Players[p.Id] = p; Place(p, sector); return p;
        }

        static string Clean(string s) { var b = new System.Text.StringBuilder(); foreach (char c in s ?? "") if ((char.IsLetterOrDigit(c) || c is '_' or '-') && b.Length < 16) b.Append(c); return b.Length == 0 ? "Angler" : b.ToString(); }
        bool NameTaken(string n) { foreach (var o in Players.Values) if (string.Equals(o.Name, n, StringComparison.OrdinalIgnoreCase)) return true; return false; }

        public void Leave(uint id) { if (!Players.Remove(id, out var p)) return; Sectors[(int)p.Sector].Sessions.Remove(p.Session); p.Session.Abort(); foreach (var q in Sectors) foreach (var b in q.Boats) if (b.Pilot == id) b.Pilot = 0; }

        public void Place(ServerPlayer p, SectorId sector, WorldLayout.Spot? at = null)
        {
            Sectors[(int)p.Sector].Sessions.Remove(p.Session);
            foreach (var q in Sectors) foreach (var b in q.Boats) if (b.Pilot == p.Id) b.Pilot = 0;
            p.Sector = sector; var s = Sectors[(int)sector]; p.Session.MoveTo(s.Eco); if (!p.IsBot) { p.Profile.Arrive(sector); p.Session.Equip(p.Profile.Gear); } p.Session.Surface = s.Sea != null ? s.Surface : null; s.Sessions.Add(p.Session);
            var spot = at ?? WorldLayout.Spawn[(int)sector]; p.Pos = spot.Pos; p.Yaw = spot.Yaw; p.BoatId = -1;
            if (s.Boats.Count > 0) { int boat = p.IsBot ? 1 + (int)(p.Id % (uint)(s.Boats.Count - 1)) : 0; int aboard = 0; foreach (var o in Players.Values) if (o != p && o.Sector == sector && o.BoatId == boat) aboard++; p.BoatId = (short)boat; p.DeckPos = WorldLayout.BoatDeckSpots[aboard % WorldLayout.BoatDeckSpots.Length]; if (s.Boats[boat].Pilot == 0) s.Boats[boat].Pilot = p.Id; }
            p.Input = new AnglerInput { Aim = Quaternion.Euler(0, p.Yaw, 0) * Vector3.forward }; p.Dirty = true;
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

        public CatchRecord ResolveCatch(ServerPlayer p, bool keep)
        {
            if (p.Session.State != AnglerState.TrophyReveal) return null;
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
            SimTime += dt; Clock.Step(dt); Market.Step(dt);
            foreach (var s in Sectors)
            {
                s.Weather.Step(dt); s.Water.Step(dt, Clock, s.Weather.Now); s.Eco.Now = Clock.Seconds; s.Eco.Solunar = Clock.Solunar;
                if (s.Sea != null) { s.Sea.Evaluate(SimTime); foreach (var b in s.Boats) StepBoat(s, b, dt); }
            }
            foreach (var p in Players.Values)
            {
                p.Bot?.Step(this, p, dt); // may travel, so the sector is read afterwards
                var s = Sectors[(int)p.Sector];
                if (p.BoatId >= 0) p.Pos = s.Boats[p.BoatId].DeckToWorld(p.DeckPos);
                var i = p.Input; i.Strike |= p.StrikeLatch; i.DragDelta += p.DragLatch; p.StrikeLatch = false; p.DragLatch = 0;
                if (i.Aim.sqrMagnitude < 0.01f) i.Aim = Quaternion.Euler(0, p.Yaw, 0) * Vector3.forward;
                Vector3 flat = new Vector3(i.Aim.x, 0, i.Aim.z).normalized, side = Vector3.Cross(Vector3.up, flat);
                i.Butt = p.Pos + Vector3.up * 1.12f + flat * 0.32f + side * 0.16f;
                p.Session.Wind = s.Weather.Now.WindVector * 0.6f; p.Session.Current = Clock.Tide(s.Id);
                p.Session.Step(dt, i);
            }
            foreach (var s in Sectors) s.Eco.Step(dt, s.Weather.PressureTrend, s.Sessions);
            if (Clock.Seconds - lastGrowth > WorldClock.SecondsPerDay / 24) { float days = lastGrowth == 0 ? 0 : (float)((Clock.Seconds - lastGrowth) / WorldClock.SecondsPerDay); lastGrowth = Clock.Seconds; foreach (var s in Sectors) s.Eco.GrowDays(days); }
        }

        /// <summary>The person at the helm drops the anchor, or hauls it back up.</summary>
        public bool ToggleAnchor(ServerPlayer p) { if (p.BoatId < 0) return false; var s = Sectors[(int)p.Sector]; var b = s.Boats[p.BoatId]; return b.Pilot == p.Id && b.Anchor.Toggle(b.Body, s.Bed.HeightAt); }

        /// <summary>True while the boat under this angler is changing spots.</summary>
        public bool Relocating(ServerPlayer p) => p.BoatId > 0 && Sectors[(int)p.Sector].Boats[p.BoatId].Relocating;
        void StepBoat(SectorSim s, ServerBoat b, float dt)
        {
            float throttle = 0, steer = 0; Players.TryGetValue(b.Pilot, out var pilot);
            if (pilot != null && !pilot.IsBot) { throttle = pilot.Throttle; steer = pilot.Steer; if (b.Anchor.State != AnchorState.Up) throttle = steer = 0; }
            else if (b.Id != 0)
            {
                // Lie to and drift while lines are out. After some minutes the crew reels in, and the boat runs to another spot in one steady line.
                bool fishing = false; foreach (var p in Players.Values) if (p.Sector == s.Id && p.BoatId == b.Id && p.Session.State is not AnglerState.Idle) fishing = true;
                b.WaypointTimer -= dt; Vector3 to = b.Waypoint - b.Body.Pos; to.y = 0; Vector3 fwd = b.Body.Rot * Vector3.forward; fwd.y = 0; float turning = b.Body.AngVel.y;
                if (!b.Relocating && b.WaypointTimer <= 0)
                {
                    b.Relocating = true; b.WaypointTimer = 90; var home = WorldLayout.Boats(s.Id)[b.Id].Pos; b.Waypoint = home;
                    for (int k = 0; k < 20; k++) { var c = home + Quaternion.Euler(0, rng.Range(0, 360), 0) * Vector3.forward * rng.Range(20f, 60f); bool clear = s.Bed.DepthAt(c.x, c.z) > 12f && (c - b.Body.Pos).magnitude > 30; foreach (var o in s.Boats) if (o != b && ((o.Body.Pos - c).magnitude < 28 || (o.Waypoint - c).magnitude < 28)) clear = false; if (clear) { b.Waypoint = c; break; } } to = b.Waypoint - b.Body.Pos; to.y = 0;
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
            if (b.Id != 0 && (pilot == null || pilot.IsBot)) foreach (var o in s.Boats) { if (o == b) continue; Vector3 off = b.Body.Pos - o.Body.Pos; off.y = 0; float gap = off.magnitude; if (gap < 13f && gap > .01f) b.Body.Vel += off / gap * ((13f - gap) * .35f * dt); } // AI skippers keep clear
            if (s.Bed.DepthAt(b.Body.Pos.x, b.Body.Pos.z) < 3f) { Vector3 n = s.Bed.NormalAt(b.Body.Pos.x, b.Body.Pos.z); n.y = 0; b.Body.Vel += n.normalized * dt * 6f; }
        }
    }
}
