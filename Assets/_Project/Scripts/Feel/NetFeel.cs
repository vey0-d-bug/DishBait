using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Feel
{
    /// <summary>Metres from a point to the hull's skin, negative inside. The point is in the boat's space. The game knows the shape of its boats; the contracts don't carry it.</summary>
    public delegate float HullDistance(uint boatId, float3 inBoat);

    /// <summary>A knock of the hoop in the world, for the ears.</summary>
    public struct NetSound { public CueKind Kind; public float3 At; public float Speed; }

    /// <summary>
    /// Turns the landing net into cues. It reads where the hoop really is, what hangs in the mesh and what the fish on the line does, and nothing else: no event says "splash" or "kick".
    /// Weight is LoadN. A kick is the push of the fish's own head and body, HeadshakeImpulse of the fight, and only while that fish hangs in this net. The hoop touches water where the surface is, and a hull where the game says it is.
    /// </summary>
    public sealed class NetFeel
    {
        /// <summary>Radius of the hoop in metres. Must be that of the landing code, LandingNetBody.Radius.</summary>
        public float HoopRadius = .32f; /** Null until the game connects it, and then the hoop never knocks on a hull. */ public HullDistance Hull;
        /// <summary>False while somebody else holds the net for this angler. The player then hears the net and feels nothing of it.</summary>
        public bool InOwnHand = true;

        sealed class Track { public uint Id; public float3 At; public double Time; public bool Known, Wet, Touching, Seen; public float WetFor, DryFor, SinceHull; }
        readonly List<Track> tracks = new(); readonly LandingNetState[] nets = new LandingNetState[64]; readonly AnglerSeat[] seats = new AnglerSeat[64]; readonly BoatState[] boats = new BoatState[64];
        readonly Cue[] waiting = new Cue[16]; int waits; float loadWas, creak, blow, sinceKick; Beat kick; double fightTime = -1; bool hangs;

        /// <summary>What the net does now, for whoever draws or records it. Known is false without a net in the hand.</summary>
        public bool Known { get; private set; } public LandingNetState Now { get; private set; } public float3 Hoop { get; private set; } public quaternion Turn { get; private set; }
        public void Clear() { tracks.Clear(); Rest(); }
        void Rest() { waits = 0; loadWas = creak = blow = sinceKick = 0; kick = default; fightTime = -1; hangs = Known = false; Now = default; push = scrape = 0; }
        float push, scrape;

        /// <summary>60 times a second, after landing. Other anglers' nets are heard, only one's own is felt.</summary>
        public void Meso(IFeedbackContext w, IAnglerSource anglers, uint me, double time, float dt, SoundSynth sound, in Ears ears)
        {
            foreach (var t in tracks) t.Seen = false; bool mine = false; push = scrape = 0; int count = w.Nets?.CopyNets(nets) ?? 0, people = count > 0 && anglers != null ? anglers.CopySeats(seats) : 0, afloat = people > 0 ? w.CopyBoats(boats) : 0;
            for (int i = 0; i < count; i++)
            {
                ref readonly var n = ref nets[i]; if (n.InHand == 0 || !Place(n, people, afloat, out var at, out var turn)) continue; bool own = n.AnglerId == me; if (own) { if (!Known) Rest(); mine = Known = true; Now = n; Hoop = at; Turn = turn; }
                var k = Of(n.AnglerId); k.Seen = true; if (Touch(w, k, at, turn, afloat, time, own, out var s)) sound.Hear(s, ears);
            }
            if (!mine && Known) Rest(); for (int i = tracks.Count - 1; i >= 0; i--) if (!tracks[i].Seen) tracks.RemoveAt(i);
        }
        Track Of(uint id) { foreach (var t in tracks) if (t.Id == id) return t; var made = new Track { Id = id }; tracks.Add(made); return made; }

        bool Place(in LandingNetState n, int people, int afloat, out float3 at, out quaternion turn)
        {
            at = default; turn = default; for (int i = 0; i < people; i++)
            {
                if (seats[i].AnglerId != n.AnglerId) continue; BoatState boat = default; bool found = seats[i].BoatId == uint.MaxValue; for (int b = 0; b < afloat && !found; b++) if (boats[b].BoatId == seats[i].BoatId) { boat = boats[b]; found = true; } if (!found) return false;
                SpaceFormulas.Body(seats[i], boat, out var feet, out var body); at = SpaceFormulas.Out(feet, body, n.HoopPosition); turn = SpaceFormulas.Turn(body, n.HoopRotation); return true;
            }
            return false;
        }

        bool Touch(IFeedbackContext w, Track k, float3 at, quaternion turn, int afloat, double time, bool own, out NetSound s)
        {
            s = default; float dt = (float)(time - k.Time); bool moved = k.Known && dt > 1e-4f && dt < .2f; float3 v = moved ? new float3((at.x - k.At.x) / dt, (at.y - k.At.y) / dt, (at.z - k.At.z) / dt) : default; if (!moved && k.Known && dt <= 1e-4f) return false; k.At = at; k.Time = time; bool first = !k.Known; k.Known = true; k.SinceHull += dt;
            // A swing of the whole world is no movement of the net.
            if (v.x * v.x + v.y * v.y + v.z * v.z > 900) v = default; float3 up = SpaceFormulas.Turn(turn, new float3(0, 1, 0)); float rim = HoopRadius * (float)Math.Sqrt(Math.Max(0, 1 - up.y * up.y)); bool told = false;

            var sea = w.Surface?.Sample(at.x, at.z, time) ?? default; bool wet = w.Surface != null && at.y - rim < sea.Height + (k.Wet ? .02f : 0);
            if (wet)
            {
                float3 past = new(v.x - sea.OrbitalVelocity.x, v.y - sea.OrbitalVelocity.y, v.z - sea.OrbitalVelocity.z); if (!k.Wet && !first && k.DryFor > .1f) { float hit = -(past.x * sea.Normal.x + past.y * sea.Normal.y + past.z * sea.Normal.z); if (hit > .05f) { if (own) Wait(CueKind.NetWater, Strength(hit, 4), 48, .030f, time); s = new NetSound { Kind = CueKind.NetWater, At = at, Speed = hit }; told = true; } }
                if (own) { var flow = w.Water?.Sample(new float3(at.x, Math.Min(at.y, -.1f), at.z)).Flow ?? default; float x = v.x - flow.x, y = v.y - flow.y, z = v.z - flow.z, share = rim < .02f ? 1 : Math.Clamp((sea.Height - at.y + rim) / (2 * rim), 0, 1); push = share * Math.Min(1, (x * x + y * y + z * z) / 9); }
            }
            // It comes out: the water in the mesh runs back, more the faster it is lifted.
            else if (k.Wet && k.WetFor > .1f && v.y > .1f) { s = new NetSound { Kind = CueKind.NetDrain, At = new float3(at.x, sea.Height, at.z), Speed = v.y }; told = true; }
            k.WetFor = wet ? k.WetFor + dt : 0; k.DryFor = wet ? 0 : k.DryFor + dt; k.Wet = wet;

            if (Hull == null) return told; float near = float.MaxValue; int which = -1; float3 spot = default; Span<float3> ring = stackalloc float3[8]; for (int i = 0; i < 8; i++) { float a = i * (float)Math.PI / 4; ring[i] = SpaceFormulas.Out(at, turn, new float3(HoopRadius * (float)Math.Cos(a), 0, HoopRadius * (float)Math.Sin(a))); }
            for (int b = 0; b < afloat; b++) { float dx = boats[b].Position.x - at.x, dz = boats[b].Position.z - at.z; if (dx * dx + dz * dz > 400) continue; foreach (var p in ring) { float d = Hull(boats[b].BoatId, SpaceFormulas.In(boats[b].Position, boats[b].Rotation, p)); if (d < near) { near = d; which = b; spot = p; } } }
            bool touching = which >= 0 && near < (k.Touching ? .015f : 0);
            if (touching)
            {
                var b = boats[which]; float rx = spot.x - b.Position.x, ry = spot.y - b.Position.y, rz = spot.z - b.Position.z; var o = b.AngularVelocity; float3 rel = new(v.x - b.Velocity.x - (o.y * rz - o.z * ry), v.y - b.Velocity.y - (o.z * rx - o.x * rz), v.z - b.Velocity.z - (o.x * ry - o.y * rx)); float speed = (float)Math.Sqrt(rel.x * rel.x + rel.y * rel.y + rel.z * rel.z);
                if (!k.Touching && !first && k.SinceHull > .06f && speed > .05f) { if (own) Wait(CueKind.NetHull, Strength(speed, 3), 165, .012f, time); s = new NetSound { Kind = CueKind.NetHull, At = spot, Speed = speed }; told = true; } else if (own && k.Touching) scrape = Math.Min(1, speed / 1.5f); k.SinceHull = 0;
            }
            k.Touching = touching; return told;
        }
        /// <summary>The energy of a blow grows with the square of its speed, and the hand feels the root of a push.</summary>
        static float Strength(float speed, float full) => Math.Clamp(speed / full, .05f, 1);

        /// <summary>240 times a second: what waited since the last tick, the fish's own kicks, and the weight. Call it after the touch frames were read, because it adds to the same cues.</summary>
        public void Micro(IFeedbackContext w, uint me, TouchReader touch, double time, float dt, SoundSynth sound)
        {
            void Say(in Cue c, TouchReader r) { sound.Net(c); if (InOwnHand) r.Add(c); }
            ref var l = ref touch.Levels; l.NetHeld = Known && InOwnHand; l.NetLoadN = 0; l.NetPush = l.NetScrape = 0; l.NetFish = Known && Now.FishInside != uint.MaxValue; if (!Known) return; float load = Math.Max(0, Now.LoadN); l.NetLoadN = load; l.NetPush = push; l.NetScrape = scrape;
            for (int i = 0; i < waits; i++) if (InOwnHand) touch.Add(waiting[i]); waits = 0;

            // The handle bends as weight comes on or off, and ticks as it does: one tick for every 4 N.
            creak += Math.Abs(load - loadWas); loadWas = load; if (creak >= 4) { Say(new Cue { Kind = CueKind.NetCreak, Strength = .10f + .35f * Heavy(Math.Max(load, creak)), Hz = 115, Decay = .010f, Time = time }, touch); creak %= 4; }

            bool caught = w.TryGetFight(me, out var f) && f.Fish.Contact == HookContact.Hooked && (load > 0 || Now.FishInside == f.Fish.FishId); if (!caught) { hangs = false; kick = default; blow = 0; return; } if (!hangs) { hangs = true; fightTime = f.Fish.Time; return; } if (f.Fish.Time <= fightTime) return; float past = Math.Min(.05f, (float)(f.Fish.Time - fightTime)); fightTime = f.Fish.Time;
            // Mesh and rail jolt a fish in single fine steps. A body that throws itself about takes longer, so the push is evened out over 15 ms, and two kicks can't be closer than 80 ms.
            blow += (f.Fish.HeadshakeImpulse - blow) * (1 - (float)Math.Exp(-past / .015f)); sinceKick += past; if (kick.Step(blow, Least, past, out float peak) && sinceKick > .08f) { sinceKick = 0; Say(new Cue { Kind = CueKind.NetKick, Strength = Size(peak), Hz = 95 - 45 * Heavy(f.Fish.MassKg * 9.81f), Decay = .022f, Time = time }, touch); }
        }
        const float Least = .010f; // N s in one fine step
        /// <summary>.3 N s in one fine step is a 3 kg fish throwing its head as hard as it can.</summary>
        static float Size(float ns) => (float)Math.Sqrt(Math.Clamp(ns / .3f, 0, 1));
        /// <summary>0..1: heavier always feels heavier. 14 N, a flounder of 1.4 kg, gives a third.</summary>
        public static float Heavy(float newtons) => 1 - (float)Math.Exp(-Math.Max(0, newtons) / 35);
        void Wait(CueKind kind, float strength, float hz, float decay, double time) { if (waits < waiting.Length) waiting[waits++] = new Cue { Kind = kind, Strength = strength, Hz = hz, Decay = decay, Time = time }; }
    }
}
