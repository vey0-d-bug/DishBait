using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>A hooked fish near the boat, for the landing module and for drawing. Tail is the point as far behind the middle as the mouth is before it. HalfWide is across Up and the length, HalfHigh along Up.</summary>
    public struct HookedView { public uint FishId; public ushort Species; public float Kg, LengthM, Wet, HalfWide, HalfHigh; public float3 Mouth, Middle, Tail, Velocity, Up; public HookContact Contact; public NetHold Hold; public int LastRuns; public bool Running, Touched, LineGone; }

    /// <summary>What a drawn fish needs beyond FishAgentState.</summary>
    public struct FishDetail { public float3 Gaze; public bool HasGaze; public float Jaw, Bury, TailPhase, Stamina, Swing, Bend; /// <summary>Salmon only: 0 = silver, 1 = full spawning look. Drives SpawnMale or SpawnFemale of the model, whichever Male says.</summary>
        public float Spawn; public bool Male; }

    /// <summary>
    /// Workstream 03. Asks the world what reaches each fish, lets Mind decide on that alone, and moves the bodies.
    /// This class is the only one here that sees the shared context, so everything a fish can know passes through Feel().
    /// </summary>
    public sealed class FishModule : ISimModule, IFishReadout, IFishHandover, IAcousticProxySource, IRenderInstanceSource
    {
        public const float SenseRange = 100f;      // decision Bio-2: beyond this a fish only lives its simple life
        const float LureRange = 25f, HullArea = 22f, PersonArea = 0.45f, DaySpeed = 30f; // hull and person sizes [E]; the game's day takes 48 minutes
        const float HullSize = 5.3f, PersonSize = 0.76f; // width of a disc of that area, m
        const int MaxLures = 32, MaxAnglers = 32, MaxBoats = 32, Heard = 64;

        sealed class Agent : IHookedFishBody
        {
            public FishModule Home; public FishSpecies Kind; public FishCore F; public Intent Want; public SpineShape Shape; public SpineState Bones; public bool HasBones, Near; public double Thought; public SpineOutput Last; public WaterColumnSample Here; public int Micro; public long HeardTo; public NetHoop Net, NetWas; public double NetTime; public float Turned; public bool HasNet, SawBoat, NetTouch, TouchTold, Touching; public NetHold Hold, In; public bool Netted; /* its line is gone, but it lies in the bag */ public float Knocked; public float3 HeadWas, MiddleWas, TailWas; public float3x4 Pose, PosePrev;
            public FishToTackle StepMicro(in TackleToFish pull, float dt) => Home.Micro(this, pull, dt);
        }

        readonly IFishContext world; readonly List<Agent> fish = new List<Agent>(); readonly Dictionary<uint, Agent> byId = new Dictionary<uint, Agent>(); readonly Queue<(uint Fish, uint Angler)> mouthed = new Queue<(uint, uint)>();
        readonly LureTelemetryState[] lures = new LureTelemetryState[MaxLures]; readonly RigDescriptor[] rigs = new RigDescriptor[MaxLures]; readonly bool[] rigKnown = new bool[MaxLures]; int lureCount;
        readonly AnglerPresence[] anglers = new AnglerPresence[MaxAnglers]; readonly BoatState[] boats = new BoatState[MaxBoats]; int anglerCount, boatCount;
        readonly AcousticImpulseEvent[] sounds = new AcousticImpulseEvent[Heard]; int soundCount; long soundSeen; readonly AcousticImpulseEvent[] fresh = new AcousticImpulseEvent[Heard]; long soundCursor;
        readonly List<LeapSpot> leaps = new List<LeapSpot>(); readonly Queue<SurfaceBreak> breaks = new Queue<SurfaceBreak>(); readonly List<uint> gone = new List<uint>();
        uint worldNumber, nextId = 1; bool begun; int tick, macroTick; double last;

        public FishModule(IFishContext context) { world = context; }
        /// <summary>Not FishBrain: each fish near something thinks 20 times a second, but a third of them on each 60 Hz tick, so that no tick carries them all.</summary>
        public SimLoops Loops => SimLoops.Meso | SimLoops.Macro | SimLoops.Frame;
        public int Count => fish.Count;
        /// <summary>Times a skeleton had to be put back because its numbers ran away. Should stay 0.</summary>
        public int Resets { get; private set; }

        // ---- the population. The game decides which fish exist; growth, prices and names stay with it. ------------------

        /// <summary>Adds a fish and returns its id. Seed fixes its character. Give id 0 to get the next free one.</summary>
        public uint Add(FishSpecies kind, float kg, float3 position, uint seed, uint id = 0)
        {
            if (kind == null) throw new ArgumentNullException(nameof(kind)); if (id == 0) { while (byId.ContainsKey(nextId)) nextId++; id = nextId++; } else if (byId.ContainsKey(id)) throw new ArgumentException("fish " + id + " already exists");
            float a = Hash(seed, 1), b = Hash(seed, 2), c = Hash(seed, 3), d = Hash(seed, 4), e = Hash(seed, 5) * 2f * math.PI; var w = world.Water.Sample(position);
            var g = new Agent { Home = this, HeardTo = soundSeen, Kind = kind, F = new FishCore { Id = id, Species = kind.Id, Kg = kg, Length = kind.LengthFor(kg), Boldness = a, Metabolism = 0.75f + 0.5f * b, Vigour = 0.8f + 0.4f * c, Hand = d < 0.5f ? -1f : 1f, Full = 0.1f + 0.8f * Hash(seed, 6), White = 1, Red = 1, Pos = position, Home = position, Goal = position, Forward = new float3(math.sin(e), 0, math.cos(e)), Up = new float3(0, 1, 0), Activity = FishActivity.Rest, ScentAge = 1000, GoalTimer = 20f * Hash(seed, 7), Wander = seed } };
            if (kind.Flat) g.F.Pos.y = -w.Depth + kind.WidthShare * g.F.Length * 0.5f; if (kind.Cover > 0f) { g.F.Pos.y = math.max(position.y, 0.3f - w.Depth); g.F.Home.y = 0.3f - w.Depth; g.F.Goal = g.F.Pos; } if (kind.River) { g.F.Full = 1f; g.F.Pos.y = math.max(position.y, 0.35f * g.F.Length - w.Depth); g.F.Home = g.F.Goal = g.F.Pos; g.F.Forward = math.normalizesafe(new float3(-w.Flow.x, 0, -w.Flow.z), g.F.Forward); g.F.Days = Hash(seed, 12) < 0.25f ? 20f + 80f * Hash(seed, 8) : 14f * Hash(seed, 8) * Hash(seed, 9); g.F.Male = (byte)(Hash(seed, 11) < (g.F.Length < 0.63f ? kind.Females : kind.FemalesLarge) ? 0 : 1); g.F.LeapTimer = 200f * Hash(seed, 10); }
            fish.Add(g); byId[id] = g; g.Pose = g.PosePrev = PoseOf(g); return id;
        }

        /// <summary>Spreads fish over the water around a point, off the wrecks and in places that suit them. Sizes follow the usual long tail.</summary>
        public void Populate(FishSpecies kind, int count, float2 centre, float radius, float typicalKg, float minKg, float maxKg, uint seed, float days = -1f)
        {
            for (int i = 0; i < count; i++)
            {
                uint s = Mix(seed + (uint)i * 7919u); float3 best = default; float score = float.MinValue;
                for (int k = 0; k < (kind.Cover > 0f || kind.River ? 96 : 12); k++) { float r = radius * math.sqrt(Hash(s, 20 + k * 2)), a = Hash(s, 21 + k * 2) * 2f * math.PI; var p = new float3(centre.x + r * math.cos(a), 0, centre.y + r * math.sin(a)); p.y = -world.Water.Sample(p).Depth + 0.05f; if (kind.Cover > 0f) p.y += 0.25f + 2f * kind.Hover * Hash(s, 200 + k); float v = Suits(kind, p) + 0.3f * Hash(s, 60 + k); if (world.Solids.Sample(p).Distance < 0.5f) v = -5f; if (v > score) { score = v; best = p; } }
                if (score < -1f) continue; float g = math.sqrt(-2f * math.log(math.max(1e-6f, Hash(s, 80)))) * math.cos(2f * math.PI * Hash(s, 81)); uint id = Add(kind, math.clamp(typicalKg * math.exp((kind.River ? 0.6f : 0.5f) * g), minKg, maxKg), best, s); if (kind.River && days >= 0f) byId[id].F.Days = days;
            }
        }
        /// <summary>Where salmon can try to go up. The map sets this once; without it they only show themselves over their lies.</summary>
        public void SetLeaps(ReadOnlySpan<LeapSpot> spots) { leaps.Clear(); foreach (var s in spots) leaps.Add(new LeapSpot { At = s.At, Toward = math.normalizesafe(new float3(s.Toward.x, 0, s.Toward.z), new float3(0, 0, 1)), Rise = s.Rise, Gap = math.max(0.1f, s.Gap), Width = s.Width }); }
        /// <summary>The next fish that broke the surface, for splash and sound. The host turns it into an AcousticImpulseEvent. A fish that climbed has already been removed.</summary>
        public bool TryTakeSurfaceBreak(out SurfaceBreak b) => breaks.TryDequeue(out b);

        public bool Remove(uint id) { if (!byId.TryGetValue(id, out var a)) return false; fish.Remove(a); byId.Remove(id); return true; }

        /// <summary>The angler lets a landed fish go. It is tired and won't forget what it was caught on.</summary>
        public bool Release(uint id, float3 at, double now)
        {
            if (!byId.TryGetValue(id, out var a)) return false; a.F.Remember(0.75f, now); a.F.Contact = HookContact.None; a.HasBones = a.Netted = false; a.F.AnglerId = 0; a.F.Pos = at; a.F.Vel = default; a.F.White = math.min(a.F.White, 0.1f); a.F.Fear = 1; a.F.FleeWhy = TraceReason.Hooked; a.F.FleeDir = a.F.Forward; a.F.FleeTimer = 4; a.F.Activity = FishActivity.Flee; a.Want = new Intent { Activity = FishActivity.Flee, Toward = a.F.Forward, Speed = a.Kind.Shamble, HugBottom = true }; return true;
        }
        /// <summary>A new world after a merge or split: nothing from the old one may live on.</summary>
        public void Clear() { fish.Clear(); byId.Clear(); mouthed.Clear(); breaks.Clear(); leaps.Clear(); lureCount = anglerCount = boatCount = soundCount = 0; soundCursor = 0; nextId = 1; tick = macroTick = 0; last = 0; SkipOldSounds(); }

        /// <summary>The fish on this angler's hook, from the first mouthing on. The composition root hands it to workstream 02.</summary>
        public bool TryGetHookedFish(uint anglerId, out IHookedFishBody body)
        {
            foreach (var a in fish) if (a.HasBones && a.F.AnglerId == anglerId && Mine(a) && !a.Netted && OnHook(a.F.Contact)) { body = a; return true; }
            body = null; return false;
        }
        /// <summary>For the network: a fish has just taken this angler's bait and may have to move to that angler's PC.</summary>
        public bool TryTakeMouthing(out uint fishId, out uint anglerId) 
        {
            while (mouthed.Count > 0) { var m = mouthed.Dequeue(); if (!byId.TryGetValue(m.Fish, out var a) || !a.HasBones || a.F.AnglerId != m.Angler) continue; fishId = m.Fish; anglerId = m.Angler; return true; } // not one that is off again already
            fishId = anglerId = 0; return false;
        }

        // ---- the loops ---------------------------------------------------------------------------------------------------

        public void Step(SimLoops loop, double time, float dt)
        {
            uint n = world.Session.WorldNumber; if (!begun) { begun = true; worldNumber = n; SkipOldSounds(); } else if (n != worldNumber) { worldNumber = n; Clear(); }
            switch (loop) { case SimLoops.Macro: Macro(dt); break; case SimLoops.Meso: Move(time, dt); Think(time); break; case SimLoops.Frame: foreach (var a in fish) { a.PosePrev = a.Pose; a.Pose = PoseOf(a); } break; }
            last = time;
        }
        void SkipOldSounds() { Span<AcousticImpulseEvent> s = fresh; while (world.Sounds.Read(ref soundCursor, s, out _) > 0) { } }
        bool Mine(Agent a) => a.F.RunByPlayer == world.Session.LocalPlayer;
        static bool OnHook(HookContact c) => c == HookContact.Mouthed || c == HookContact.Hooked;

        void ReadWorld()
        {
            Span<LureTelemetryState> into = lures; lureCount = world.Tackle.CopyLures(into); int keep = 0;
            for (int i = 0; i < lureCount; i++) if (lures[i].InWater != 0) { lures[keep] = lures[i]; rigKnown[keep] = world.Tackle.TryGetRig(lures[keep].RigId, out rigs[keep]); keep++; }
            lureCount = keep;
        }

        void Think(double time)
        {
            tick++; const int Slices = SimRates.MesoHz / SimRates.FishBrainMaxHz; const float dt = 1f / SimRates.FishBrainMaxHz; anglerCount = world.CopyAnglers(anglers); boatCount = world.CopyBoats(boats);
            Span<AcousticImpulseEvent> box = fresh; int n; while ((n = world.Sounds.Read(ref soundCursor, box, out _)) > 0) for (int i = 0; i < n; i++) { if (soundCount == Heard) { Array.Copy(sounds, 1, sounds, 0, Heard - 1); soundCount--; } sounds[soundCount++] = fresh[i]; soundSeen++; } // the last 64, because a fish that thinks less often still has to hear what came since
            var constants = world.Water.Constants; Span<BaitSensed> baits = stackalloc BaitSensed[MaxLures]; Span<Verdict> said = stackalloc Verdict[6];
            for (int i = 0; i < fish.Count; i++)
            {
                var a = fish[i]; uint turn = (uint)tick + a.F.Id; if (turn % Slices != 0 || !Mine(a) || a.HasBones || a.F.Leap >= LeapStage.Sprints) continue; float2 at = a.F.Pos.xz; float lure = float.MaxValue, any = float.MaxValue;
                for (int k = 0; k < lureCount; k++) lure = math.min(lure, math.distancesq(at, lures[k].Position.xz)); for (int k = 0; k < anglerCount; k++) any = math.min(any, math.distancesq(at, anglers[k].HeadPosition.xz)); for (int k = 0; k < boatCount; k++) any = math.min(any, math.distancesq(at, boats[k].Position.xz));
                any = math.min(any, lure); a.Near = any < SenseRange * SenseRange; int every = lure < LureRange * LureRange || a.F.Activity == FishActivity.Flee ? 1 : a.Near ? 4 : 20;
                if (turn / Slices % (uint)every != 0) continue; float step = (float)math.clamp(time - a.Thought, dt, 1.0); if (a.Thought == 0) step = dt; a.Thought = time;
                Feel(a, constants, baits, out var w, out int bn);
                a.Want = Mind.Decide(a.Kind, ref a.F, w, baits.Slice(0, bn), time, step, said, out int sn); a.F.Activity = a.Want.Activity; a.F.Clock = time;
                for (int k = 0; k < sn; k++) Tell(a, said[k], time);
            }
        }

        /// <summary>Everything that reaches this fish, and nothing more. The numbers behind a sense are used here to work out its strength, and go on only when it is strong enough to notice.</summary>
        void Feel(Agent a, in WaterGpuConstants light, Span<BaitSensed> baits, out Sensed w, out int n)
        {
            ref var f = ref a.F; var s = a.Kind; w = default; n = 0; var here = a.Here = world.Water.Sample(f.Pos); float bed = -here.Depth; float3 eye = f.Pos + f.Forward * (0.40f * f.Length) + f.Up * (s.Flat ? 0.05f * f.Length : 0), nose = f.Pos + f.Forward * (0.47f * f.Length), tail = f.Pos - f.Forward * (0.5f * f.Length);
            w.TempC = here.TempC; w.Oxygen = here.DissolvedOxygenMgL; w.Flow = here.Flow; w.Bottom = here.Substrate; w.HeightOffBottom = f.Pos.y - bed;
            var kd = WaterFormulas.Kd(light.AbsorptionPerMetre, light.ScatteringPerMetre); w.Light = light.SurfaceLux * WaterFormulas.Transmittance(kd, math.max(0f, -f.Pos.y)).y;
            if (!a.Near) { a.HeardTo = soundSeen; return; } float3 ground = Senses.BottomColour(FreeBody.Solid(here.Substrate) ? SubstrateId.Sand : here.Substrate);

            float3 lost = WaterFormulas.Beam(light.AbsorptionPerMetre, light.ScatteringPerMetre); float beam = math.min(lost.x, math.min(lost.y, lost.z)); // of the colour that gets farthest
            for (int i = 0; i < lureCount; i++)
            {
                ref var l = ref lures[i]; float3 to = l.Position - eye; float d = math.length(to); if (d > LureRange || !rigKnown[i]) continue; ref var rig = ref rigs[i];
                var b = new BaitSensed { Token = l.AnglerId * 2654435761u ^ l.CastId * 40503u | 1u, At = l.Position, Velocity = l.Velocity, OffBottom = l.Position.y - bed, Length = rig.LengthM, Bright = math.csum(rig.Reflectance) / 3f, Flash = l.FlashIntensity, WobbleHz = l.WobbleHz };
                bool inField = s.Flat ? math.dot(to, f.Up) > s.FieldDown * d : math.dot(to, f.Forward) > -0.85f * d; float sight = 0;
                if (inField && d * beam < 9f) // past that, a ten-thousandth of the light is left and no eye finds anything, so the water isn't asked
                {
                    bool moving = math.length(l.Velocity) > 0.02f || l.WobbleHz > 0.5f; var o = world.Optics.Query(l.Position, eye);
                    var seen = Senses.Sight(s, eye, l.Position, o, light, bed, ground, rig.SilhouetteAreaM2, rig.Reflectance, l.FlashIntensity, rig.LeaderDiameterMm, l.LineVisibilityIndex, moving); sight = seen.Ratio; b.Blocked = seen.Blocked; b.LineRatio = seen.LineRatio;
                }
                float along = math.saturate(math.dot(l.Position - tail, nose - tail) / math.lengthsq(nose - tail)), near = math.distance(l.Position, math.lerp(tail, nose, along)); // felt all along the flank
                float touch = near > 4f * f.Length + 1f ? 0 : Senses.LateralLine(s, rig.MassKg / 1080f + rig.SinkerMassKg / 11340f, math.length(l.Velocity - here.Flow), l.WobbleHz, 0.08f * rig.LengthM, near, here.Turbulence, math.length(f.Vel - here.Flow));
                b.Seen = sight > 1f; b.Felt = touch > 1f; b.By = b.Seen && sight >= touch || !b.Felt ? SenseChannel.Sight : SenseChannel.LateralLine; b.Ratio = math.max(sight, touch);
                if (!b.Seen) { b.LineRatio = 0; b.Flash = 0; b.Bright = 0.1f; } if (!b.Seen && !b.Felt) { b.At = default; b.Velocity = default; b.Length = 0; b.WobbleHz = 0; b.OffBottom = 0; } // nothing got through, so nothing is passed on
                baits[n++] = b;
            }

            var odor = world.Odor.Sample(nose); w.Smell = odor.Concentration / Senses.SmellThreshold(s, f.Hunger); w.Compound = odor.Compound; w.FilamentHz = odor.FilamentHz; w.FlowDir = math.normalizesafe(math.lengthsq(odor.FlowDirection) > 0.01f ? odor.FlowDirection : here.Flow);

            float wind = math.length(world.Weather.Wind) + (s.River ? math.min(30f, 80f * here.Turbulence) : 0f); // white water is loud and hides a careless step [E]
            for (int i = (int)math.max(0, soundCount - (int)Math.Min(soundSeen - a.HeardTo, (long)Heard)); i < soundCount; i++)
            {
                ref var e = ref sounds[i]; float r = Senses.Hearing(s, e, math.distance(e.Origin, f.Pos), wind); if (r <= w.Sound) continue;
                w.Sound = r; w.SoundDir = math.normalizesafe(e.Origin - f.Pos); w.SoundIsBrief = e.DurationSeconds < 0.1f;
            }

            a.HeardTo = soundSeen;

            float depth = math.max(0f, -eye.y); if (depth * beam > 9f) return; // no outline of anything at the surface is left down here
            for (int i = 0; i < boatCount; i++) { float3 hull = boats[i].Position + new float3(0, -0.35f, 0); float r = math.distance(hull, eye); if (r * beam > 9f) continue; float v = Senses.Silhouette(s, world.Optics.Query(hull, eye), r, HullArea, false); if (v > w.Boat) { w.Boat = v; w.BoatRate = Senses.Suddenness(hull - eye, boats[i].Velocity, HullSize); if (v > w.Person) w.OverheadDir = math.normalizesafe(hull - eye); } }
            for (int i = 0; i < anglerCount; i++)
            {
                float3 head = anglers[i].HeadPosition; float r = math.distance(head, eye); if (depth * beam > 9f || r > 60f) continue; float v = Senses.Silhouette(s, world.Optics.Query(head, eye), r, PersonArea, true); if (v > w.Person) { w.Person = v; w.PersonRate = Senses.Suddenness(head - eye, anglers[i].Velocity, PersonSize); if (v > w.Boat) w.OverheadDir = math.normalizesafe(head - eye); }
                float3 sun = WaterFormulas.SunInWater(light.SunDirection), under = anglers[i].ShadowPoint + sun * (depth / -sun.y); if (math.distance(under.xz, eye.xz) < 0.7f + 0.5f * f.Length) { float dark = (1f - world.Weather.Cloud) * math.exp(-beam * depth) * 0.5f / Senses.NeededContrast(s, w.Light / math.PI); if (dark > w.Shadow) { w.Shadow = dark; w.ShadowRate = 0.43f * math.length(anglers[i].Velocity) / (0.7f + 0.5f * f.Length); /* full alarm when it goes dark within a second [E] */ if (dark > w.Person && dark > w.Boat) w.OverheadDir = math.normalizesafe(anglers[i].ShadowPoint - eye); } }
            }
        }

        void Move(double time, float dt)
        {
            ReadWorld(); foreach (var a in fish)
            {
                if (!a.HasBones || !Mine(a)) continue; bool inBag = a.HasNet && a.Hold.Bagged && a.F.Contact == HookContact.Hooked;
                if (!a.Netted) { if (world.Tackle.TryGetLure(a.F.AnglerId, out var line) && line.CastOpen != 0 && line.CastId == a.F.CastId) continue; if (inBag) a.Netted = true; }
                if (!inBag) { LetGo(a, time); continue; }
                for (int k = 0; k < SimRates.MicroPerMeso; k++) Micro(a, new TackleToFish { Time = time + k / (double)SimRates.MicroHz, AnglerId = a.F.AnglerId }, 1f / SimRates.MicroHz); // no line moves it any more, only the net and itself
            }
            foreach (var a in fish)
            {
                if (!Mine(a) || a.HasBones) continue; ref var f = ref a.F; float top = a.Kind.River ? world.Surface.Sample(f.Pos.x, f.Pos.z, time).Height : 0f;
                if (a.Kind.River && Leaping(a, top, time, dt)) continue;
                if (!a.Near && f.Activity != FishActivity.Flee && (tick + (int)f.Id) % 4 != 0) { if (a.Want.Speed > 0 && (!a.Kind.River || !Uphill(f, f.Pos + f.Vel * dt, top, time) && FreeBody.Room(a.Kind, world.Water.Sample(f.Pos + f.Vel * dt)) > math.min(0.3f - top, world.Water.Sample(f.Pos).Depth - 0.03f))) { f.Pos = FreeBody.Outside(world.Solids, f.Pos + f.Vel * dt, f.Forward, f.Length, FreeBody.Girth(a.Kind, f.Length), ref f.Vel); { float low = -world.Water.Sample(f.Pos).Depth + 0.05f; f.Pos.y = a.Kind.River ? math.max(f.Pos.y, low - 0.05f + 0.3f * f.Length) : a.Kind.Cover > 0f ? math.max(f.Pos.y, low + 0.1f) : low; } } continue; } // out of everyone's reach
                var here = a.Here = world.Water.Sample(f.Pos); float3 before = f.Pos + f.Forward * (0.47f * f.Length); float3 old = f.Pos; FreeBody.Step(a.Kind, ref f, a.Want, world.Water, world.Solids, here, dt, top); if (a.Kind.River && Uphill(f, f.Pos, top, time)) { f.Pos = old; f.Vel = default; }
                if (!a.Want.Snap) continue; float3 after = f.Pos + f.Forward * (0.47f * f.Length); float reach = a.Kind.GrabRadius * f.Length;
                for (int i = 0; i < lureCount; i++)
                {   // Did the open mouth really meet the bait? Both moved during this tick.
                    if (!rigKnown[i] || lures[i].CastOpen == 0) continue; float3 p = before - (lures[i].Position - lures[i].Velocity * dt), q = after - lures[i].Position, d = q - p; float t = math.saturate(-math.dot(p, d) / math.max(1e-9f, math.lengthsq(d))); if (math.length(p + d * t) > reach || Taken(lures[i].AnglerId)) continue;
                    f.AnglerId = lures[i].AnglerId; f.CastId = lures[i].CastId; Mouth.Begin(a.Kind, ref f, rigs[i], lures[i].FlashIntensity, lures[i].WobbleHz, time);
                    Tell(a, new Verdict { Reason = TraceReason.Took, Sense = f.BaitSense, Signal = f.Belief, Threshold = Mind.Take, Token = f.BaitToken }, time); f.Activity = FishActivity.Strike;
                    SpineShape.Build(a.Kind, f.Length, f.Kg, out a.Shape); a.Bones = SpineState.At(after, f.Forward, f.Up, f.Vel, !a.Kind.Flat); a.HasBones = true; a.Micro = 0; a.Netted = a.HasNet = a.SawBoat = a.NetTouch = a.TouchTold = false; a.Hold = default; a.Last = new SpineOutput { Mouth = after, MouthVelocity = f.Vel, Centre = f.Pos, Velocity = f.Vel, Forward = f.Forward, Up = f.Up, Wet = 1 }; mouthed.Enqueue((f.Id, f.AnglerId)); break;
                }
            }
            foreach (uint id in gone) Remove(id); gone.Clear();
        }

        /// <summary>Nothing swims up a waterfall: is the water there higher than here, and higher than its own pool?</summary>
        bool Uphill(in FishCore f, float3 to, float top, double time) { float level = world.Surface.Sample(to.x, to.z, time).Height; return level > top + 0.01f && level > world.Surface.Sample(f.Home.x, f.Home.z, time).Height + 0.6f; }

        /// <summary>Takes a salmon to the place where it wants to leap, up and through the air. False while it is just a swimming fish.</summary>
        bool Leaping(Agent a, float top, double time, float dt)
        {
            ref var f = ref a.F; if (f.Leap == LeapStage.None) return false; if (f.Leap == LeapStage.SwimsThere)
            {
                if (f.Activity == FishActivity.Flee || f.Chasing != 0 || (f.LeapTimer -= dt) < -90f) { f.Leap = LeapStage.None; f.LeapTimer = 60f; return false; }
                // It starts deep, as far back and down as its angle asks, so that it has room to get up speed.
                float rise = f.LeapGo.y, deep = math.clamp(world.Water.Sample(f.LeapAt).Depth + top - 0.4f * f.Length, 0.3f, 2.2f); float3 start = f.LeapAt - f.LeapGo * (deep / math.max(0.3f, rise)), to = start - f.Pos; float d = math.length(to);
                if (d < 0.35f) { f.Leap = LeapStage.Sprints; f.LeapTimer = 0; } else { a.Want = new Intent { Activity = FishActivity.Cruise, Toward = to / d, Speed = math.min(a.Kind.Shamble, 0.25f + d) }; return false; }
            }
            f.Activity = FishActivity.Leap; f.LeapTimer += dt; float3 was = f.Pos;
            if (f.Leap == LeapStage.InTheAir && world.Falls != null) { var fall = world.Falls.Sample(f.Pos); if (fall.Share > 0f) { float3 rel = fall.Velocity - f.Vel; float side = FreeBody.Girth(a.Kind, f.Length) * f.Length; f.Vel += rel * math.min(1f, 500f * fall.Share * side * math.length(rel) / f.Kg * dt); } } /* the falling water beats it down */ bool told = River.Leap(a.Kind, ref f, world.Water.Sample(f.Pos).Flow, top, world.Solids, dt, out var e); if (f.Leap == LeapStage.Sprints && f.LeapTimer > 3f) f.Leap = LeapStage.None; // held down by the water
            if (!e.Climbed && (-FreeBody.Room(a.Kind, world.Water.Sample(f.Pos)) > f.Pos.y - 0.1f * f.Length || world.Surface.Sample(f.Pos.x, f.Pos.z, time).Height > f.LeapAt.y + 0.8f)) { f.Pos.x = was.x; f.Pos.z = was.z; f.Vel.x *= -0.2f; f.Vel.z *= -0.2f; } // rock or falling water: it bumps against it and falls back
            if (told) { e.Time = time; if (breaks.Count >= 64) breaks.Dequeue(); breaks.Enqueue(e); if (e.Climbed) gone.Add(f.Id); }
            if (f.Leap == LeapStage.None) { f.Activity = FishActivity.Cruise; f.LeapTimer = Next(ref f); a.Want = new Intent { Activity = FishActivity.Cruise, Toward = math.normalizesafe(f.Goal - f.Pos, f.Forward), Speed = a.Kind.Shamble * 0.5f }; }
            return true;
        }
        /// <summary>Seconds until it feels like leaping again: fresh fish are the restless ones. From its seed, like where it wanders. No bite hangs on it.</summary>
        static float Next(ref FishCore f) { f.Wander = Mix(f.Wander + 1); return (150f + 450f * Hash(f.Wander, 6)) * (1.6f - 0.8f * River.Freshness(FishSpecies.Get(f.Species), f.Days)); }
        /// <summary>Its next leap. Either at the falls, or just up and over near its lie, which is what shows an angler where fish rest. One time in three it follows the smaller stream to the lowest one, and after three falls back from the high places always.</summary>
        void PlanLeap(FishSpecies s, ref FishCore f)
        {
            uint h = Mix(f.Wander + 77u); bool falls = leaps.Count > 0 && Hash(h, 1) < 0.65f * River.Freshness(s, f.Days) + 0.1f; float burst = s.BurstFor(f.Length); f.Leap = LeapStage.SwimsThere; f.LeapTimer = 0;
            if (!falls)
            {
                var w = world.Water.Sample(f.Goal); float3 up = math.normalizesafe(new float3(-w.Flow.x, 0, -w.Flow.z), f.Forward), side = new float3(up.z, 0, -up.x); float an = (Hash(h, 2) - 0.5f) * 2f, steep = math.radians(35f + 35f * Hash(h, 3)); f.LeapRise = 0; f.LeapGap = 0;
                f.LeapAt = f.Goal + (up * (0.6f + Hash(h, 4)) + side * an) * 1f; f.LeapAt.y = world.Surface.Sample(f.LeapAt.x, f.LeapAt.z, last).Height; f.LeapGo = math.normalize((up + side * an * 0.7f)) * math.cos(steep) + new float3(0, math.sin(steep), 0); return;
            }
            int pick = (int)(Hash(h, 2) * leaps.Count); if (f.Tries >= 3 || Hash(h, 6) < 0.35f) for (int i = 0; i < leaps.Count; i++) if (leaps[i].Rise < leaps[pick].Rise) pick = i; f.Tries = (byte)math.min(200, f.Tries + 1);
            var l = leaps[pick]; f.LeapAt = l.At + new float3(l.Toward.z, 0, -l.Toward.x) * ((Hash(h, 3) - 0.5f) * l.Width); f.LeapRise = l.Rise; f.LeapGap = l.Gap;
            float tan = math.clamp(2f * math.min(l.Rise, burst * burst / 19.6f) / l.Gap, 1f, 4f), c = 1f / math.sqrt(1f + tan * tan); f.LeapGo = l.Toward * c + new float3(0, tan * c, 0); // the top of the flight over the lip
        }
        /// <summary>Its line was reset, broke off or ended, so nothing holds it any more. The tackle can't tell the fish, because it stops moving it in that same moment.</summary>
        void LetGo(Agent a, double time)
        {
            ref var f = ref a.F; bool hooked = f.Contact == HookContact.Hooked; f.Contact = hooked ? HookContact.Thrown : HookContact.Spat; float fright = hooked ? 0.6f : 0.1f; f.Remember(fright, time); f.Fear = math.max(f.Fear, fright); f.FleeWhy = TraceReason.Hooked;
            Loose(a);
        }
        /// <summary>Off the hook. It goes back to being a free fish where it is, frightened by as much as it went through.</summary>
        static void Loose(Agent a)
        {
            ref var f = ref a.F; var s = a.Kind;
            a.HasBones = a.Netted = false; bool ran = f.Contact == HookContact.Thrown || f.Depth > 0; f.FleeDir = math.normalizesafe(new float3(f.Forward.x, 0, f.Forward.z), new float3(0, 0, 1)); f.FleeTimer = ran ? 5f : 0f; f.Activity = ran ? FishActivity.Flee : FishActivity.Rest; f.BaitToken = 0; f.Belief = 0; f.WatchTimer = ran ? 0 : 6f; f.GoalTimer = 5; f.Forward = math.normalizesafe(f.Forward, new float3(0, 0, 1));
            a.Want = new Intent { Activity = f.Activity, Toward = f.FleeDir, Speed = ran ? s.Burst * 0.6f : 0, HugBottom = true };
        }
        bool Taken(uint angler) { foreach (var a in fish) if (a.HasBones && a.F.AnglerId == angler && OnHook(a.F.Contact)) return true; return false; }

        FishToTackle Micro(Agent a, in TackleToFish pull, float dt)
        {
            ref var f = ref a.F; var s = a.Kind; if (!a.HasBones) return new FishToTackle { Time = pull.Time, FishId = f.Id, AnglerId = f.AnglerId, MouthPosition = f.Pos + f.Forward * (0.47f * f.Length), MouthVelocity = f.Vel, MassKg = f.Kg, Contact = f.Contact };
            if (a.Micro++ % SimRates.MicroPerMeso == 0) a.Here = world.Water.Sample(f.Pos); float side = a.Last.HeadSideSpeed;
            TraceReason why = default; float signal = 0, threshold = 0; bool bagged = a.HasNet && a.Hold.Bagged, scared = Scare(a, pull.Time, out bool jabbed);
            var felt = pull; felt.LineTensionN += a.Knocked; a.Knocked = 0; bool changed = !bagged && Mouth.Step(s, ref f, felt, side, dt, out why, out signal, out threshold, a.Last.Wet); // in the bag it no longer matters whether the hook holds
            if (changed)
            {
                Tell(a, new Verdict { Reason = why, Sense = why == TraceReason.Spat && threshold == signal ? SenseChannel.Taste : SenseChannel.Touch, Signal = signal, Threshold = threshold, Token = f.BaitToken }, pull.Time);
                if (f.Contact == HookContact.Hooked) { f.Activity = FishActivity.Hooked; f.Held = 0; f.Running = 0; world.Odors.Post(new OdorPuffEmit { Time = pull.Time, Origin = a.Last.Mouth, Concentration = 0.2f, DecayRate = 0.02f, Compound = CompoundProfile.AlarmSubstance }); }
            }
            bool on = OnHook(f.Contact); float top = world.Surface.Sample(f.Pos.x, f.Pos.z, pull.Time).Height; var wish = s.River ? River.Fight(s, ref f, pull, a.Last, a.Here, math.max(0f, top - f.Pos.y), dt, scared, bagged, jabbed) : Fight.Step(s, ref f, pull, a.Last.MusclePower, a.Here.DissolvedOxygenMgL, math.max(0f, -f.Pos.y), dt, scared, bagged, jabbed);
            var input = new SpineInput { LineN = on ? math.normalizesafe(pull.LineDirection) * math.clamp(pull.LineTensionN, 0f, 1.5f * Mouth.Strength(s, f)) : default, Flow = a.Here.Flow, Toward = wish.Toward, Speed = wish.Speed, Strength = wish.Strength * f.Vigour, Shake = wish.Shake, SurfaceY = top, BottomY = -a.Here.Depth };
            Walls(a, ref input); if (a.HasNet) Net(a, ref input, pull, dt);
            var was = a.Last; a.Last = Spine.Step(ref a.Bones, a.Shape, input, dt); if (!math.isfinite(math.csum(a.Last.Centre) + math.csum(a.Last.Velocity)) || math.length(a.Last.Velocity) > 25f) { a.Bones = SpineState.At(was.Mouth, was.Forward, was.Up, default, !s.Flat); a.Last = was; a.Last.Velocity = default; Resets++; }
            Keep(a, input.Wall0, true); Keep(a, input.Wall1, false);
            if (s.River && on && (was.Wet > 0.2f) != (a.Last.Wet > 0.2f)) { if (breaks.Count >= 64) breaks.Dequeue(); breaks.Enqueue(new SurfaceBreak { FishId = f.Id, Time = pull.Time, Position = a.Last.Centre, Velocity = a.Last.Velocity, Kg = f.Kg, Out = a.Last.Wet <= 0.2f }); }
            f.Pos = a.Last.Centre; f.Vel = a.Last.Velocity; f.Forward = a.Last.Forward; f.Up = a.Last.Up; f.TailHz = (float)a.Bones.Beat; f.TailPhase = (float)(a.Bones.Phase % (2 * Math.PI)); f.Jaw = f.Contact == HookContact.Hooked ? 0.35f : 0.1f; f.Clock = pull.Time;
            var r = new FishToTackle { Time = pull.Time, FishId = f.Id, AnglerId = f.AnglerId, ThrustN = a.Last.WaterForce, HeadshakeImpulse = math.abs(a.Last.HeadSideSpeed - side) * (float)(a.Shape.Mass * 0.2), HookHoldIntegrity = f.Contact == HookContact.Hooked ? Mouth.Hold(f) : 0f, MouthPosition = a.Last.Mouth, MouthVelocity = a.Last.MouthVelocity, MassKg = f.Kg, Contact = f.Contact, Airborne = (byte)(a.Last.Wet < 0.05f ? 1 : 0) };
            if (!on)
            {
                Loose(a);
            }
            return r;
        }

        // ---- the landing net ---------------------------------------------------------------------------------------------

        /// <summary>The net of the angler who has this fish on, once per 60 Hz tick. In between it moves on at its speed. False when that angler has no fish here.</summary>
        public bool SetNet(uint anglerId, in NetHoop net, double time)
        {
            var a = OnLine(anglerId); if (a == null) return false; if (!a.HasNet) { a.Hold = a.In = default; a.NetWas = net; a.Turned = 0.15f; Points(a, out a.HeadWas, out a.MiddleWas, out a.TailWas); a.NetTouch = a.TouchTold = false; } a.Net = net; a.NetTime = time; a.HasNet = true; return true;
        }
        public void ClearNet(uint anglerId) { var a = OnLine(anglerId); if (a != null) { a.HasNet = a.NetTouch = a.Touching = false; a.Hold = a.In = default; } }
        /// <summary>The hooked fish as the angler sees it at the boat.</summary>
        public bool TryGetCatch(uint anglerId, out HookedView v)
        {
            var a = OnLine(anglerId); v = default; if (a == null) return false; Points(a, out v.Mouth, out v.Middle, out v.Tail); v.FishId = a.F.Id; v.Species = a.F.Species; v.Kg = a.F.Kg; v.LengthM = a.F.Length; v.Contact = a.F.Contact; v.LineGone = a.Netted; v.Hold = a.Hold; v.LastRuns = a.F.LastRuns; v.Running = a.F.Running == 1; v.Touched = a.Touching; v.Velocity = a.Last.Velocity; v.Up = a.Last.Up; v.HalfWide = 0.5f * a.F.Length * (a.Kind.Flat ? a.Kind.DepthShare : a.Kind.WidthShare); v.HalfHigh = 0.5f * a.F.Length * (a.Kind.Flat ? a.Kind.WidthShare : a.Kind.DepthShare); v.Wet = a.Last.Wet; return true;
        }
        Agent OnLine(uint angler) { foreach (var a in fish) if (a.HasBones && a.F.AnglerId == angler && Mine(a) && OnHook(a.F.Contact)) return a; return null; }
        static void Points(Agent a, out float3 head, out float3 middle, out float3 tail) { head = a.Last.Mouth; middle = a.Last.Centre; tail = middle * 2f - head; }

        /// <summary>
        /// What frightens a tired fish into one more run: the shape of the boat or of a person overhead, as soon as its eyes make it out within a few metres, and the touch of the net.
        /// Told once for each. A fish that isn't tired yet runs anyway, so the sight of the boat counts from when it is. Looking is done 20 times a second.
        /// </summary>
        bool Scare(Agent a, double time, out bool jabbed)
        {
            jabbed = false;
            ref var f = ref a.F; if (f.Contact != HookContact.Hooked || time < f.HookedAt + 1.0) return false;
            if (a.NetTouch) { a.NetTouch = false; if (!a.TouchTold) { a.TouchTold = true; jabbed = true; return true; } } else if (a.TouchTold && f.Running != 1) a.TouchTold = false; // once per touch, and again only after that run is over
            if (a.SawBoat && f.Running != 1 && f.Pos.y < -SeeBoatAgain) a.SawBoat = false; // it got away from the boat, and is led back to it
            if (a.SawBoat || f.White > a.Kind.LastReserve(f.Kg) || a.Micro % (SimRates.MicroHz / SimRates.FishBrainMaxHz) != 0 || f.Pos.y < -SeeBoatFrom) return false;
            float3 eye = f.Pos + f.Forward * (0.40f * f.Length); float best = 0; bool boat = false;
            for (int i = 0; i < boatCount; i++) { float3 hull = boats[i].Position + new float3(0, -0.35f, 0); float r = math.distance(hull, eye); if (r > SeeBoatFrom * 1.5f) continue; float v = Senses.Silhouette(a.Kind, world.Optics.Query(hull, eye), r, HullArea, false); if (v > best) { best = v; boat = true; } }
            for (int i = 0; i < anglerCount; i++) { float3 head = anglers[i].HeadPosition; float r = math.distance(head, eye); if (r > SeeBoatFrom * 1.5f) continue; float v = Senses.Silhouette(a.Kind, world.Optics.Query(head, eye), r, PersonArea, true); if (v > best) { best = v; boat = false; } }
            if (best <= 1f) return false; a.SawBoat = true; Tell(a, new Verdict { Reason = boat ? TraceReason.SpookedByBoat : TraceReason.SpookedByShadow, Sense = SenseChannel.Sight, Signal = best, Threshold = 1f, Token = f.BaitToken }, time); return true;
        }
        const float SeeBoatAgain = 2.5f, SeeBoatFrom = 4f; // m. A fish that fights deeper has other worries [E]

        /// <summary>Mesh is a wall like steel, only that it moves and has an opening. Where both are near, the closer one counts.</summary>
        void Net(Agent a, ref SpineInput input, in TackleToFish pull, float dt)
        {
            var n = a.Net; n.Centre += n.Velocity * (float)math.clamp(pull.Time - a.NetTime, 0.0, 0.1); Points(a, out var head, out var middle, out var tail); var held = a.Hold; a.Turned -= dt; float room = input.Room; bool touched = false; if (a.Hold.Any) input.Room = 0.4f * room; // in the bag it folds
            var mesh0 = LandingNet.Meet(n, a.NetWas, a.HeadWas, head, room, ref a.In.Head, ref touched); if (!a.In.Head) a.Knocked = LandingNet.Knock(n, head, a.Last.MouthVelocity, pull.LineTensionN > 0.1f ? pull.LineDirection : default, touched);
            var mesh1 = LandingNet.Meet(n, a.NetWas, a.MiddleWas, middle, room, ref a.In.Middle, ref touched); var mesh2 = LandingNet.Meet(n, a.NetWas, a.TailWas, tail, room, ref a.In.Tail, ref touched);
            // With the middle in, an end below the rim has to be in as well.
            if (a.In.Middle) { if (!a.In.Tail && LandingNet.MustBeIn(n, middle, tail)) { a.In.Tail = true; mesh2 = LandingNet.None; } if (!a.In.Head && LandingNet.MustBeIn(n, middle, head)) { a.In.Head = true; mesh0 = LandingNet.None; } }
            // A rim can't hold a fish by one end: a tail alone slips out again, and so does a head once the water no longer carries the rest. What isn't held may leave through the hoop, but isn't thrown out through the mesh, and it counts as soon as the middle and one end are in.
            a.Hold = a.In; if (!a.Hold.Middle) { a.Hold.Tail = false; if (a.Last.Wet < 0.3f) a.Hold.Head = false; } else if (a.Last.Wet < 0.3f && !a.Hold.Head && !a.Hold.Tail) a.Hold.Middle = false;
            if (held.Head != a.Hold.Head || held.Middle != a.Hold.Middle || held.Tail != a.Hold.Tail) a.Turned = 0.15f;
            Mesh(a, n, mesh0, head, ref a.In.Head, a.Hold.Head, ref input.Wall0, dt); Mesh(a, n, mesh1, middle, ref a.In.Middle, a.Hold.Middle, ref input.Wall1, dt); Mesh(a, n, mesh2, tail, ref a.In.Tail, a.Hold.Tail, ref input.Wall2, dt);
            a.NetWas = n; a.HeadWas = head; a.MiddleWas = middle; a.TailWas = tail; a.NetTouch = a.Touching = touched && !a.Hold.Any;
        }

        /// <summary>
        /// The mesh as a wall for one part of the fish, if it is nearer than any steel. A part that is in the bag but not held meets no mesh.
        /// Just after the net has caught or let go something, a part can be on the wrong side by a hand's width. The mesh then moves it over at the speed of a hand: at once would snap any line.
        /// </summary>
        static void Mesh(Agent a, in NetHoop n, float4 mesh, float3 at, ref bool inside, bool held, ref float4 wall, float dt)
        {
            if (inside && !held) { inside = LandingNet.Within(n, at); return; } const float Fastest = 2.5f; float gap = LandingNet.Gap(mesh, at); if (gap >= LandingNet.Gap(wall, at)) return;
            wall = mesh; if (a.Turned > 0f) wall.w += math.max(0f, Skin - Fastest * dt - gap);
        }

        /// <summary>The nearest solid surface at its head, middle and tail, for the skeleton to bump against.</summary>
        void Walls(Agent a, ref SpineInput input)
        {
            Span<float3> at = stackalloc float3[3]; Span<SolidSample> near = stackalloc SolidSample[3]; var l = a.Last; at[0] = l.Mouth; at[1] = l.Centre; at[2] = l.Centre * 2f - l.Mouth; world.Solids.Sample(at, near);
            input.Room = 0.35f * FreeBody.Girth(a.Kind, a.F.Length); input.Wall0 = Plane(at[0], near[0]); input.Wall1 = Plane(at[1], near[1]); input.Wall2 = Plane(at[2], near[2]);
            float into = math.dot(input.LineN, near[0].Normal); if (into < 0 && near[0].Distance < input.Room) input.LineN -= near[0].Normal * (into * math.saturate(1.5f - 1.5f * near[0].Distance / input.Room)); // a line that pulls the head against steel is held by the steel
        }
        const float Skin = 0.01f;
        /// <summary>However hard the line pulls, head and middle stay on the side of the wall where they were before this step.</summary>
        static void Keep(Agent a, float4 wall, bool head)
        {
            var n = new float3(wall.x, wall.y, wall.z); float d = math.dot(n, head ? a.Last.Mouth : a.Last.Centre) + wall.w; if (d >= Skin) return;
            float3 by = n * (Skin - d); Spine.Shift(ref a.Bones, n, Skin - d); a.Last.Mouth += by; a.Last.Centre += by; float into = math.dot(a.Last.MouthVelocity, n); if (into < 0) a.Last.MouthVelocity -= n * into; into = math.dot(a.Last.Velocity, n); if (into < 0) a.Last.Velocity -= n * into;
        }
        static float4 Plane(float3 at, in SolidSample s) => s.Distance > 1f ? new float4(0, 0, 0, 1) : new float4(s.Normal.x, s.Normal.y, s.Normal.z, s.Distance - math.dot(s.Normal, at));

        // ---- slow life ---------------------------------------------------------------------------------------------------

        void Macro(float dt)
        {
            macroTick++;
            foreach (var a in fish)
            {
                ref var f = ref a.F; if (!Mine(a)) continue; var w = world.Water.Sample(f.Pos); float warm = math.pow(2.5f, (w.TempC - a.Kind.TempOpt) / 10f); // metabolism 2.5 times faster per 10 degrees [M]
                float use = warm * f.Metabolism / (a.Kind.DigestHours * 3600f) * DaySpeed * dt, find = f.Activity == FishActivity.Forage || f.Activity == FishActivity.Cruise ? use * 1.6f * Food(w) : 0f; f.Full = math.saturate(f.Full - use + find); f.Red = math.saturate(f.Red + dt / 240f);
                if (a.Kind.River) { f.Full = 1f; f.Days += DaySpeed * dt / 86400f; Lie(a, w, dt); continue; }
                if (a.Kind.Cover > 0f) { Around(a.Kind, ref f); continue; }
                float3 g = f.Goal - f.Pos; g.y = 0; if (math.lengthsq(g) > 1.5f || f.GoalTimer > 0) continue;
                float best = float.MinValue; float3 pick = f.Goal; for (int k = 0; k < 6; k++) { uint h = Mix(f.Wander + (uint)k * 31337u); float r = 4f + 20f * Hash(h, 1), an = Hash(h, 2) * 2f * math.PI; var p = f.Pos + new float3(math.cos(an) * r, 0, math.sin(an) * r); float v = Suits(a.Kind, p) - math.distance(p.xz, f.Home.xz) * 0.012f; if (v > best) { best = v; pick = p; } }
                f.Wander = Mix(f.Wander + 1); f.Goal = pick; f.GoalTimer = 12f + 35f * math.saturate(best);
            }
        }
        /// <summary>Now and then it looks for a better lie, a little farther up if it is fresh, and moves only when that one is clearly better. Then it may feel like leaping.</summary>
        void Lie(Agent a, in WaterColumnSample here, float dt)
        {
            ref var f = ref a.F; if (a.HasBones || f.Leap != LeapStage.None || f.Activity == FishActivity.Flee || f.Chasing != 0) return;
            if (f.GoalTimer <= 0f)
            {
                float3 up = math.normalizesafe(new float3(-here.Flow.x, 0, -here.Flow.z), f.Forward); float eager = 0.012f * River.Freshness(a.Kind, f.Days), best = LieWorth(a, f.Home) + 0.25f; float3 pick = f.Home;
                for (int k = 0; k < 10; k++) { uint h = Mix(f.Wander + (uint)k * 31337u); float r = 1.5f + 18f * Hash(h, 1) * Hash(h, 4), an = Hash(h, 2) * 2f * math.PI; var p = f.Home + new float3(math.cos(an) * r, 0, math.sin(an) * r); var w = world.Water.Sample(p); p.y = 0.35f * f.Length - w.Depth; float v = LieWorth(a, p) + eager * math.dot(p - f.Home, up); if (v > best) { best = v; pick = p; } }
                f.Wander = Mix(f.Wander + 1); f.Home = f.Goal = pick; f.GoalTimer = 240f + 600f * Hash(f.Wander, 5);
            }
            if ((f.LeapTimer -= dt) <= 0f && f.White > 0.8f && f.Fear < 0.2f && f.BaitToken == 0 && here.TempC > 6f && world.Water.Constants.SurfaceLux > 5f) PlanLeap(a.Kind, ref f);
        }
        /// <summary>What a lie gives: a gentle current to breathe and hold in, water over its back, a stone to lie by, and room beside the next fish. Real lies are about 1.3 m deep [M], so more depth than that is worth nothing extra.</summary>
        float LieWorth(Agent a, float3 p)
        {
            var s = a?.Kind ?? FishSpecies.AtlanticSalmon; float own = a?.F.Length ?? 0.6f; var w = world.Water.Sample(p); if (w.SurfaceY + w.Depth <= 0f) return -5f; /* dry land */ float level = world.Surface.Sample(p.x, p.z, last).Height; if (a != null && level > world.Surface.Sample(a.F.Home.x, a.F.Home.z, last).Height + 0.6f) return -5f; /* above the falls */ float deep = w.Depth + level, stone = world.Solids.Sample(p).Distance; if (deep < 0.7f || stone < 0.25f) return -5f;
            float crowd = 0; foreach (var o in fish) if (o != a && o.Kind.River) { float d2 = math.distancesq(o.F.Goal.xz, p.xz); if (d2 < 1.2f * own * own) return -5f; if (d2 < 9f) crowd += 0.1f; }
            float rise = 0; for (int k = 0; k < 6; k++) { float an = k * math.PI / 3f; var q = world.Water.Sample(p + new float3(math.cos(an), 0, math.sin(an))); float up = w.Depth - q.Depth; if (q.SurfaceY + q.Depth <= 0f || up < 0.1f) continue; q = world.Water.Sample(p + new float3(math.cos(an), 0, math.sin(an)) * 3f); if (q.SurfaceY + q.Depth > 0f) rise = math.max(rise, math.min(up, up - (w.Depth - q.Depth))); } // in a river the stones may be part of the bed: up, and down again behind it, or it is the bank
            float v = (math.length(w.Flow) - s.LieFlow) / 0.22f; return math.exp(-0.5f * v * v) + 0.6f * math.saturate((deep - 0.7f) / 0.6f) + 0.6f * math.max(math.exp(-math.max(0f, stone - 0.4f) / 0.7f), math.saturate(rise / 0.4f)) - 0.8f * math.saturate(w.Turbulence / 0.6f) - crowd;
        }
        /// <summary>The next spot for a fish that lives by a wreck: a few metres round its home, or farther while it hasn't found steel yet. A better place becomes its new home.</summary>
        void Around(FishSpecies s, ref FishCore f)
        {
            if (f.GoalTimer > 0 || math.distance(f.Goal, f.Pos) > 1.2f && f.GoalTimer > -25f) return; // there and waiting, or still on the way
            float now = Suits(s, f.Home), best = float.MinValue; float3 pick = f.Goal; bool found = world.Solids.Sample(f.Home).Distance < 3f;
            for (int k = 0; k < 6; k++) { uint h = Mix(f.Wander + (uint)k * 31337u); float r = found ? 0.5f + 1.4f * s.Cover * Hash(h, 1) : 4f + 20f * Hash(h, 1), an = Hash(h, 2) * 2f * math.PI; var p = f.Home + new float3(math.cos(an) * r, 0, math.sin(an) * r); p.y = -world.Water.Sample(p).Depth + 0.3f + 2f * s.Hover * Hash(h, 3); float v = Suits(s, p) + 0.3f * Hash(h, 4); if (v > best) { best = v; pick = p; } }
            f.Wander = Mix(f.Wander + 1); if (best < -1f) { f.GoalTimer = 5f; return; }
            f.Goal = pick; f.GoalTimer = 15f + 30f * Hash(f.Wander, 5); if (Suits(s, pick) > now + 0.15f) { float3 low = pick; low.y = -world.Water.Sample(pick).Depth + 0.3f; f.Home = world.Solids.Sample(low).Distance > 0.3f ? low : pick; }
        }
        /// <summary>Drifting and passing prey: more where water moves, most along the edge of a wreck. [E]</summary>
        static float Food(in WaterColumnSample w) { float v = math.length(w.Flow); return math.saturate(0.35f + 1.3f * v) * math.saturate(1.6f - 1.4f * v); }
        /// <summary>What a place gives minus what it costs: food carried past, the effort of holding there, comfort, and open sand to lie in.</summary>
        float Suits(FishSpecies s, float3 p)
        {
            if (s.River) { p.y += 0.15f; return LieWorth(null, p); }
            if (s.Cover > 0f)
            {   // Steel close by, but room to swim. Inside a car or over its roof is as good as beside it.
                var at = world.Water.Sample(p); float d = world.Solids.Sample(p).Distance, flow = math.length(at.Flow); if (at.Depth < 2f || d < 0.3f) return -5f;
                return Food(at) * 0.4f + (d < 9.9f ? 1.2f * math.exp(-math.max(0f, d - 0.6f) / 5f) : 0f) + Mind.Comfort(s, at.TempC, at.DissolvedOxygenMgL) - 0.5f * flow * flow * flow;
            }
            var w = world.Water.Sample(p); if (w.Depth < 2f || FreeBody.Solid(w.Substrate)) return -5f; p.y = -w.Depth + 0.05f; w = world.Water.Sample(p); float edge = 0;
            for (int k = 0; k < 4; k++) { float a = k * math.PI / 2f; if (FreeBody.Solid(world.Water.Sample(p + new float3(math.cos(a) * 3f, 0, math.sin(a) * 3f)).Substrate)) edge = 0.35f; }
            float bottom = w.Substrate == SubstrateId.Sand || w.Substrate == SubstrateId.Gravel ? 0.25f : w.Substrate == SubstrateId.Silt ? 0.1f : -0.2f, v = math.length(w.Flow);
            return Food(w) * 0.6f + edge + bottom + Mind.Comfort(s, w.TempC, w.DissolvedOxygenMgL) - 0.5f * v * v * v;
        }

        static uint Mix(uint x) { x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16; return x; }
        /// <summary>A fixed number from 0 to 1 for this seed. Used for who a fish is and where it wanders, never for a bite.</summary>
        static float Hash(uint seed, int k) => (Mix(seed * 2654435761u + (uint)k * 40503u + 12345u) >> 8) / 16777216f;

        void Tell(Agent a, in Verdict v, double time)
        {
            uint angler = 0xFFFFFFFF, cast = 0; float d = 0; if (OnHook(a.F.Contact) || a.HasBones) { angler = a.F.AnglerId; cast = a.F.CastId; } else if (v.Token != 0) for (int i = 0; i < lureCount; i++) if ((lures[i].AnglerId * 2654435761u ^ lures[i].CastId * 40503u | 1u) == v.Token) { angler = lures[i].AnglerId; cast = lures[i].CastId; d = math.distance(lures[i].Position, a.F.Pos); }
            world.Trace.Post(new FishDiagnosticTrace { Time = time, FishId = a.F.Id, AnglerId = angler, CastId = cast, FishPosition = a.F.Pos, DistanceM = d, Signal = v.Signal, Threshold = v.Threshold, Sense = v.Sense, Reason = v.Reason, Activity = a.F.Activity });
        }

        // ---- what others may read ----------------------------------------------------------------------------------------

        static quaternion Facing(in FishCore f) => quaternion.LookRotationSafe(f.Forward, f.Up);
        static float3x4 PoseOf(Agent a) { var m = new float3x3(Facing(a.F)); float L = a.F.Length; return new float3x4(m.c0 * L, m.c1 * L, m.c2 * L, a.F.Pos); }

        public int CopyAgents(Span<FishAgentState> into) { int n = math.min(into.Length, fish.Count); for (int i = 0; i < n; i++) { ref var f = ref fish[i].F; into[i] = new FishAgentState { FishId = f.Id, Position = f.Pos, Rotation = Facing(f), Velocity = f.Vel, LengthM = f.Length, TailBeatHz = f.TailHz, Species = f.Species, Activity = f.Activity, RunByPlayer = f.RunByPlayer }; } return n; }

        /// <summary>One ellipsoid per fish. No number in it says fish.</summary>
        public int WriteProxies(Span<AcousticSceneProxy> into)
        {
            int n = math.min(into.Length, fish.Count);
            for (int i = 0; i < n; i++) { var a = fish[i]; ref var f = ref a.F; float wide = a.Kind.DepthShare * 0.75f * f.Length, thick = a.Kind.WidthShare * f.Length; into[i] = new AcousticSceneProxy { Position = f.Pos, Rotation = Facing(f), MeshId = ProxyShape.Ellipsoid, Scale = a.Kind.Flat ? new float3(wide, thick, f.Length) : new float3(thick, wide, f.Length), ImpedanceMRayl = 1.6f, SwimBladderRadius = a.Kind.BladderShare * f.Length, Roughness = 0.5f }; }
            return n;
        }
        /// <summary>Same order as CopyAgents. Matrices scale a model that is one metre long.</summary>
        public int WriteInstances(Span<RenderInstance> into)
        {
            int n = math.min(into.Length, fish.Count);
            for (int i = 0; i < n; i++) { var p = fish[i].PosePrev; into[i] = new RenderInstance { PrevRow0 = new float4(p.c0.x, p.c1.x, p.c2.x, p.c3.x), PrevRow1 = new float4(p.c0.y, p.c1.y, p.c2.y, p.c3.y), PrevRow2 = new float4(p.c0.z, p.c1.z, p.c2.z, p.c3.z), MaskClass = (uint)NeuralMaskClass.WetFish, PrevVertexOffset = 0xFFFFFFFF, Wetness = 1 }; }
            return n;
        }
        public bool TryGetDetail(uint id, out FishDetail d)
        {
            d = default; if (!byId.TryGetValue(id, out var a)) return false; ref var f = ref a.F;
            d = new FishDetail { Gaze = f.BaitAt, HasGaze = f.BaitToken != 0 && !a.HasBones, Jaw = f.Jaw, Bury = f.Bury, TailPhase = f.TailPhase, Stamina = f.White, Swing = a.HasBones ? (float)a.Bones.Swing : math.saturate(f.TailHz / 2f), Bend = a.HasBones ? (float)a.Bones.Bend : 0, Spawn = a.Kind.River ? River.Spawn(a.Kind, f) : 0f, Male = f.Male != 0 }; return true;
        }
        /// <summary>Angle of each joint from head to tail, radians, for a fish on the hook. Returns 0 for a free fish, which the drawing bends from TailPhase.</summary>
        public unsafe int CopyJoints(uint id, Span<float> into) { if (!byId.TryGetValue(id, out var a) || !a.HasBones || into.Length < SpineShape.N) return 0; for (int i = 0; i < SpineShape.N; i++) into[i] = (float)a.Bones.Q[i]; return SpineShape.N; }

        // ---- moving a fish to another PC ---------------------------------------------------------------------------------

        [StructLayout(LayoutKind.Sequential)] struct Packet { public uint Mark; public int HasBones; public FishCore Core; public SpineState Bones; public SpineOutput Last; }
        const uint Mark = 0x36485346; // "FSH6"; change it whenever FishCore or SpineState changes
        public static unsafe int PacketBytes => sizeof(Packet);

        public unsafe int Pack(uint fishId, uint toPlayer, Span<byte> into)
        {
            if (!byId.TryGetValue(fishId, out var a) || into.Length < sizeof(Packet) || !Mine(a)) return 0;
            a.F.RunByPlayer = toPlayer; var p = new Packet { Mark = Mark, HasBones = a.HasBones ? 1 : 0, Core = a.F, Bones = a.Bones, Last = a.Last }; MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref p, 1)).CopyTo(into); return sizeof(Packet);
        }
        /// <summary>Reads a packed fish without adding it, for tests and tools.</summary>
        public static FishCore Peek(ReadOnlySpan<byte> from) => MemoryMarshal.Read<Packet>(from).Core;
        public unsafe bool Unpack(ReadOnlySpan<byte> from)
        {
            if (from.Length < sizeof(Packet)) return false; var p = MemoryMarshal.Read<Packet>(from); var kind = FishSpecies.Get(p.Core.Species);
            if (p.Mark != Mark || kind == null || !math.isfinite(math.csum(p.Core.Pos) + p.Core.Kg) || p.Core.Kg <= 0f || p.Core.Length <= 0f) return false;
            if (!byId.TryGetValue(p.Core.Id, out var a)) { a = new Agent { Home = this, HeardTo = soundSeen }; fish.Add(a); byId[p.Core.Id] = a; }
            a.Kind = kind; a.F = p.Core; a.Netted = a.HasNet = a.NetTouch = a.TouchTold = false; a.SawBoat = p.Core.LastRuns > 0; a.Hold = default; a.Bones = p.Bones; a.Last = p.Last; a.HasBones = p.HasBones != 0; if (a.HasBones) SpineShape.Build(kind, a.F.Length, a.F.Kg, out a.Shape); a.Want = new Intent { Activity = a.F.Activity, HugBottom = true }; a.Pose = a.PosePrev = PoseOf(a); return true;
        }
    }
}
