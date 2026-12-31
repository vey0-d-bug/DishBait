using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>One bait as the senses report it. Token only says "the same thing as before"; nothing can be looked up with it.</summary>
    public struct BaitSensed
    {
        public uint Token; public SenseChannel By; public bool Seen, Felt, Blocked;
        public float Ratio, LineRatio;                      // signal over threshold
        public float3 At, Velocity; public float OffBottom; // over ground
        public float Length, Bright, Flash, WobbleHz;
    }

    /// <summary>Everything that reached one fish since its last decision. This is the only thing its mind is given.</summary>
    public struct Sensed
    {
        public float Smell; public float3 FlowDir; public CompoundProfile Compound; public float FilamentHz;
        public float Sound; public float3 SoundDir; public bool SoundIsBrief;
        public float Boat, Person, Shadow; public float3 OverheadDir;
        public float BoatRate, PersonRate, ShadowRate;      // how suddenly each comes, as Senses.Suddenness gives it, rad/s
        public int Mates, MatesAhead, MatesFeeding; public float3 MatesAt, MatesGoing, MateTooClose; // the school as it sees or feels it: where the nearest are from here, how they swim, and which way is away from one that is too near
        public float TempC, Oxygen, Light; public float3 Flow; public SubstrateId Bottom; public float HeightOffBottom;
    }

    /// <summary>What the mind wants the body to do.</summary>
    public struct Intent { public FishActivity Activity; public float3 Toward, Look; /* Look: where to point the nose while it moves another way; zero = the way it moves */ public float Speed; public bool HugBottom, Snap; public float Needs; /* the belief it took to snap */ }

    public struct Verdict { public TraceReason Reason; public SenseChannel Sense; public float Signal, Threshold; public uint Token; }

    /// <summary>
    /// The decisions. It sees a FishCore and what the senses reported, nothing else, and it holds no random number generator: the same senses always give the same decision.
    /// Differences between fish come from who they are, how hungry they are and what they remember.
    /// </summary>
    public static class Mind
    {
        public const float ForgetSeconds = 17280f;  // time for a fright to fade to a third: six game days [E]
        public const float Approach = 0.22f, Take = 0.32f, GiveUp = 0.12f; // value a bait needs [E]

        struct Loss { public TraceReason Why; public float Size; public void Add(TraceReason why, float size) { if (size > Size) { Size = size; Why = why; } } }

        /// <summary>How long it remembers that the bait moved, s, and over how long it judges how fast the bait goes, s. [E]</summary>
        const float LifeSeconds = 12f, PaceSeconds = 1.2f;
        static float Alive(float speed) => math.saturate((speed - 0.015f) / 0.06f);

        public static float Wariness(FishSpecies s, in FishCore f) => math.saturate(s.Wariness * math.lerp(1.4f, 0.6f, f.Boldness));
        public static float Comfort(FishSpecies s, float tempC, float oxygen) { float t = (tempC - s.TempOpt) / s.TempWidth; return math.exp(-0.5f * t * t) * math.saturate((oxygen - s.MinOxygen) / 2.5f); }

        /// <summary>What the light leaves of its appetite: all of it for most fish, and less by day for one that feeds at night. Full daylight from 10 lux, night below 0.1 [E].</summary>
        public static float Active(FishSpecies s, float lux) => s.DayShare >= 1f ? 1f : math.lerp(1f, s.DayShare, math.saturate(0.5f + 0.5f * math.log10(math.max(1e-6f, lux))));

        /// <summary>
        /// What a bait is worth to this fish now: how much of a meal it is, how sure the fish is that it is food, and how badly it wants food, minus what speaks against it.
        /// why = the biggest thing that speaks against it.
        /// </summary>
        public static float Value(FishSpecies s, in FishCore f, in BaitSensed b, in Sensed w, double now, out TraceReason why)
        {
            var loss = default(Loss); float wary = Wariness(s, f), sure = 1f - 1f / math.max(1f, b.Ratio), rel = b.Length / f.Length;
            float k = math.log(math.max(0.02f, rel) / s.BestPrey) / 0.75f, meal = math.exp(-0.5f * k * k); if (rel > s.LargestPrey) meal *= math.exp(-(rel - s.LargestPrey) * 20f); loss.Add(rel > s.BestPrey ? TraceReason.TooLarge : TraceReason.BelowThreshold, (1f - meal) * 0.5f);

            // Is it food? It moves like something alive, it flashes, it smells right.
            bool watched = b.Token == f.BaitToken; // one hop or one pause doesn't change what it thinks of a bait that it has been watching
            float speed = watched ? f.BaitPace : math.length(b.Velocity), alive = watched ? f.BaitLife : Alive(math.length(b.Velocity)), wobble = math.saturate(b.WobbleHz / 2f) * 0.5f;
            float life = math.max(math.max(alive, wobble), s.Curious) * sure, smell = math.saturate(1.2f - f.ScentAge / 30f), // a scent stays on its mind for half a minute [E]
                 line = math.saturate((b.LineRatio - 1f) / 6f), known = f.FearOf(b.Length, b.Bright, b.Flash, b.WobbleHz, smell, now);
            float x = -1.7f + 2.4f * life + 0.9f * math.saturate(b.Flash) * sure + 2.4f * smell + (b.Felt ? 0.7f : 0f) - 3.0f * line * (0.5f + wary) * s.LineShy - 7f * known;
            float food = 1f / (1f + math.exp(-x)); // [E] weights
            loss.Add(TraceReason.TooSlow, (1f - life) * (1f - smell) * 0.45f); loss.Add(TraceReason.LineSeen, line * (0.5f + wary) * 0.7f * s.LineShy); loss.Add(TraceReason.KnownLure, known * 0.9f);

            float comfort = Comfort(s, w.TempC, w.Oxygen), awake = Active(s, w.Light), appetite = math.saturate(f.Hunger * 1.2f) * comfort * awake;
            loss.Add(TraceReason.NotHungry, (1f - math.saturate(f.Hunger * 1.2f) * awake) * 0.8f);
            loss.Add(w.Oxygen < s.MinOxygen + 1.5f ? TraceReason.LowOxygen : w.TempC < s.TempOpt ? TraceReason.WaterTooCold : TraceReason.WaterTooWarm, (1f - comfort) * 0.8f);

            // What it costs: rising off the sand in plain view, chasing something fast, being tired or frightened.
            float rise = s.Flat ? math.max(0f, b.OffBottom - 0.35f) * 0.14f * (0.5f + wary) : 0f, reach = s.Burst * (0.35f + 0.25f * f.White), chase = speed > reach * 0.5f ? math.pow((speed - reach * 0.5f) / (reach * 0.5f), 2f) * 0.35f : 0f, tired = math.max(0f, 0.6f - f.White) * 0.7f;
            if (s.Cover > 0f) { float3 off = b.At - f.Home; float far = math.max(0f, math.length(off) - s.Cover); rise = math.min(0.4f, far * 0.035f * (0.5f + wary)); if (off.y * off.y < 0.5f * math.lengthsq(off)) { loss.Add(TraceReason.BelowThreshold, rise); chase += rise; rise = 0f; } } // leaving its wreck [E]. The contracts have no reason "too far from cover" yet
            loss.Add(TraceReason.OffBottom, rise); loss.Add(TraceReason.TooFast, chase); loss.Add(TraceReason.Tired, tired); loss.Add(f.FleeWhy == TraceReason.Detected ? TraceReason.SpookedByNoise : f.FleeWhy, f.Fear * 0.8f);
            why = loss.Size > 0.02f ? loss.Why : TraceReason.BelowThreshold;
            return appetite * meal * food - rise - chase - tired - f.Fear * 0.5f;
        }

        /// <summary>From how far away a fish still finds the way back to its wreck, m. [E]</summary>
        public const float KnowsHome = 40f;
        const float FreezeSeconds = 1.5f, SlipAwaySeconds = 4f; // [E]; at its gliding speed the second is 2 m
        static bool Freezes(FishSpecies s, TraceReason why) => s.Flat && (why == TraceReason.SpookedByBoat || why == TraceReason.SpookedByShadow);
        /// <summary>0..1: how alarming a shape overhead is. Small fish flee from a shape that grows by 0.43 rad/s [R] Dill 1974, zebra danio. Below 0.1 nothing [E].</summary>
        static float Alarm(float seen, float rate) => seen <= 1f ? 0f : (1f - 1f / seen) * math.saturate((rate - 0.1f) / 0.33f);

        public static Intent Decide(FishSpecies s, ref FishCore f, in Sensed w, ReadOnlySpan<BaitSensed> baits, double now, float dt, Span<Verdict> said, out int count)
        {
            count = 0; float wary = Wariness(s, f) * (w.MatesFeeding > 0 ? 0.5f : 1f); /* others that feed make it bold [E] */ bool low = s.School <= 0f;
            // ---- drives
            f.Fear = math.max(0f, f.Fear - dt / 90f * (1.2f - wary)); f.Bored = math.max(0f, f.Bored - dt / 60f); f.SaidTimer -= dt; f.ScentAge += dt; f.BaitLife *= math.exp(-dt / LifeSeconds); f.SoundTimer -= dt; f.WatchTimer -= dt;
            if (f.Fear < 0.05f) f.FleeWhy = TraceReason.Detected;

            // ---- danger first
            float db = 20f * math.log10(math.max(1e-3f, w.Sound)), startle = math.lerp(56f, 40f, wary) + 10f * f.Bored + s.CalmDb; TraceReason threat = TraceReason.Detected; float push = 0; SenseChannel by = SenseChannel.Sight; float3 from = w.OverheadDir;
            if (db > startle) { push = 0.25f + (db - startle) / 20f; threat = TraceReason.SpookedByNoise; by = SenseChannel.Hearing; from = w.SoundDir; f.Bored += 0.15f; }
            // Something overhead frightens it when it can make it out and when it comes suddenly. A shape that hangs or drifts there slowly is part of the scene.
            float boat = Alarm(w.Boat, w.BoatRate), person = Alarm(w.Person, w.PersonRate), shadow = Alarm(w.Shadow, w.ShadowRate), alarm = math.max(boat, math.max(person, shadow)), over = boat >= alarm ? w.Boat : person >= alarm ? w.Person : w.Shadow;
            if (alarm > 0f) { float p = alarm * dt * (0.5f + wary) * 3f; /* a fright takes a fraction of a second [E] */ if (p > push) { push = p; by = SenseChannel.Sight; from = w.OverheadDir; threat = boat >= alarm ? TraceReason.SpookedByBoat : TraceReason.SpookedByShadow; } }
            if (w.Smell > 1f && w.Compound == CompoundProfile.AlarmSubstance) f.Fear = math.min(1f, f.Fear + dt * 0.05f);
            if (push > 0) { f.Fear = math.min(1f, f.Fear + push); f.FleeWhy = threat; }
            if (f.Activity != FishActivity.Flee && push > 0 && f.Fear > math.lerp(0.75f, 0.4f, wary))
            {
                Tell(said, ref count, threat, by, by == SenseChannel.Hearing ? w.Sound : over, by == SenseChannel.Hearing ? math.pow(10f, startle / 20f) : 1f, f.BaitToken);
                float3 away = -from; away.y = 0; f.FleeDir = math.normalizesafe(away, f.Forward); f.FleeTimer = Freezes(s, threat) ? FreezeSeconds + SlipAwaySeconds : 2.5f + 3f * f.Fear; Drop(ref f); f.Activity = FishActivity.Flee;
            }
            if (f.Activity == FishActivity.Flee)
            {
                f.FleeTimer -= dt;
                // What a flounder does about a sudden sight: drop to the sand and lie rigid, then swim about 2 m and bury [M] Olla 1972. Only noise, or a hook, makes it bolt.
                if (f.FleeTimer > 0 && Freezes(s, f.FleeWhy)) return new Intent { Activity = FishActivity.Flee, Toward = f.FleeDir, Speed = f.FleeTimer > SlipAwaySeconds ? 0f : s.Glide, HugBottom = true };
                if (f.FleeTimer > 0 && s.Cover > 0f)
                {   // A fish of the wreck dives for it and stays there. It knows the way, because it lives there.
                    float3 den = f.Home - f.Pos; float d = math.length(den); if (d < KnowsHome) return new Intent { Activity = FishActivity.Flee, Toward = math.normalizesafe(den, f.Forward), Speed = d < 0.5f ? 0f : math.min(s.Burst * (0.4f + 0.6f * f.White), 0.3f + 2f * d), HugBottom = d < 0.5f };
                }
                if (f.FleeTimer > 0) return new Intent { Activity = FishActivity.Flee, Toward = f.FleeDir, Speed = s.Burst * (0.4f + 0.6f * f.White), HugBottom = low };
                f.Activity = FishActivity.Rest; f.GoalTimer = 0;
            }

            // ---- smell: a strand of scent passes now and then, and each one is a fresh "it is over there"
            bool food = Senses.IsFood(w.Compound) && w.Smell > 1f;
            if (food) { f.Sniff += math.max(0.2f, w.FilamentHz) * dt; if (f.Sniff >= 1f || f.ScentAge > 30f) { f.Sniff = 0; if (f.ScentAge > 6f && f.Hunger > 0.25f) Say(ref f, said, ref count, TraceReason.Detected, SenseChannel.Smell, w.Smell, 1f, 0); f.ScentAge = 0; f.ScentCast = 0; f.ScentDir = -w.FlowDir; } }

            // ---- the bait it follows, or the best one it notices
            bool awake = f.Bury < 0.5f || f.Emerging != 0; int best = -1; float bestValue = 0; TraceReason why = TraceReason.BelowThreshold;
            for (int i = 0; i < baits.Length; i++)
            {
                if (baits[i].Ratio <= 1f) continue; if (baits[i].Token == f.BaitToken) { float run = math.length(baits[i].Velocity); f.BaitLife = math.max(f.BaitLife, Alive(run)); f.BaitPace += (run - f.BaitPace) * (1f - math.exp(-dt / PaceSeconds)); }
                float v = Value(s, f, baits[i], w, now, out var y) + (baits[i].Token == f.BaitToken ? 0.03f : 0f);
                if (best < 0 || v > bestValue) { best = i; bestValue = v; why = y; }
            }
            bool after = f.Chasing != 0;
            if (best >= 0)
            {
                var b = baits[best]; bestValue -= math.max(0f, f.ChaseTime - 20f) * 0.01f; // it doesn't go on for ever after something it can't get [E]
                if (b.Token != f.BaitToken) { if (after) f.Belief *= 0.5f; else { f.Belief = 0; f.WatchTimer = 1.5f; } f.BaitToken = b.Token; f.BaitPace = math.length(b.Velocity); f.BaitLife = math.max(b.Token == f.LastSaidAbout ? f.BaitLife : 0f, Alive(f.BaitPace)); /* it knows a bait again that it left a moment ago */ Say(ref f, said, ref count, TraceReason.Detected, b.By, b.Ratio, 1f, b.Token); }
                float rate = 1.6f * (1f - 1f / b.Ratio) + (b.Felt ? 1.5f : 0f) + (f.ScentAge < 6f ? 0.5f : 0f); // clear senses convince faster
                f.Belief += (bestValue - f.Belief) * (1f - math.exp(-dt * rate)); f.BaitAt = b.At; f.BaitVel = b.Velocity; f.BaitLost = 0; f.BaitSense = b.By;
                f.BaitLength = b.Length; f.BaitBright = b.Bright; f.BaitFlash = b.Flash; f.BaitWobble = b.WobbleHz;
            }
            else if (f.BaitToken != 0)
            {   // Out of sight. It goes on for a moment to where the bait should be by now.
                f.BaitLost += dt; f.BaitAt += f.BaitVel * dt; if (after) f.Belief -= dt * 0.03f;
                if (f.BaitLost > 2.5f)
                {
                    bool blocked = false; float ratio = 0; for (int i = 0; i < baits.Length; i++) if (baits[i].Token == f.BaitToken) { blocked = baits[i].Blocked; ratio = baits[i].Ratio; }
                    if (after) Say(ref f, said, ref count, blocked ? TraceReason.Blocked : TraceReason.BelowThreshold, f.BaitSense, ratio, 1f, f.BaitToken); Drop(ref f);
                }
            }

            if (f.BaitToken != 0 && awake)
            {
                float need = after ? GiveUp : Approach * math.lerp(0.75f, 1.3f, wary);
                if (f.Belief > need || after && f.Belief > GiveUp)
                {
                    if (!after) Say(ref f, said, ref count, TraceReason.Approached, f.BaitSense, f.Belief, need, f.BaitToken); f.Chasing = 1; f.ChaseTime += dt;
                    return Hunt(s, ref f, w, wary, dt);
                }
                if (after || f.BaitLost <= 0 && f.WatchTimer <= 0) { Say(ref f, said, ref count, why, f.BaitSense, f.Belief, need, f.BaitToken); f.WatchTimer = 12f; if (after) { Drop(ref f); f.Activity = FishActivity.Rest; f.GoalTimer = 4f; } }
            }

            // ---- no bait in reach of its senses, but its nose says there is one
            if (awake && f.ScentAge < 25f && math.lengthsq(f.ScentDir) > 0.01f /* not knowing where the water comes from, it can't follow a scent */ && f.Hunger > 0.25f && f.Fear < 0.4f && (s.Cover <= 0f || math.distance(f.Pos, f.Home) < 4f * s.Cover) && Comfort(s, w.TempC, w.Oxygen) > 0.25f)
            {
                float3 cross = math.normalizesafe(math.cross(new float3(0, 1, 0), f.ScentDir)), go;
                float slow = s.ByNose ? math.lerp(1f, 0.35f, math.saturate((math.log10(math.max(1f, w.Smell)) - 3f) * 0.5f)) : 1f; // the scent grows strong, so the food is near, and it slows down [E]
                if (f.ScentAge < (s.ByNose ? 1f : 3f)) go = f.ScentDir;                                          // just smelled it: up the current
                else { f.ScentCast += dt; float longer = s.ByNose ? 1.5f : 3f, leg = longer, n = 0, t = f.ScentCast; while (t > leg) { t -= leg; leg += longer; n++; } go = cross * ((n % 2 == 0 ? 1f : -1f) * f.Hand) + f.ScentDir * (s.ByNose ? -0.25f : 0.15f); if (s.ByNose) slow = 0.6f; } // lost it: sweep across the current, wider each time
                return new Intent { Activity = FishActivity.Investigate, Toward = math.normalizesafe(go, f.Forward), Speed = s.Shamble * 0.8f * slow, HugBottom = low };
            }
            // ---- or its ears heard something small and odd close by, such as a sinker on the sand
            if (db > 8f + s.CalmDb && db < startle - 8f && w.SoundIsBrief && f.Hunger > 0.35f && f.Fear < 0.3f && f.Bored < 0.8f && awake)
            { if (f.SoundTimer <= 0) Say(ref f, said, ref count, TraceReason.Detected, SenseChannel.Hearing, w.Sound, 1f, 0); f.SoundTimer = 3.5f; f.SoundDir = w.SoundDir; f.Bored += 0.12f; }
            if (f.SoundTimer > 0 && awake && f.Fear < 0.3f) { float3 d = f.SoundDir; d.y = 0; return new Intent { Activity = FishActivity.Investigate, Toward = math.normalizesafe(d, f.Forward), Speed = s.Shamble * 0.6f, HugBottom = low }; }

            // ---- everyday life: look for food when hungry, else lie under the sand
            f.GoalTimer -= dt; bool hungry = f.Hunger > (f.Activity == FishActivity.Forage || f.Activity == FishActivity.Cruise ? 0.25f : 0.35f) && f.Fear < 0.35f && (w.Light > 1e-3f || s.FeedsInDark);
            if (s.Cover > 0f)
            {   // It hovers about its wreck, off the bottom and head to the current, and moves on from spot to spot. In the dark it lies low by the steel.
                bool dark = w.Light <= 1e-3f; float3 to = (dark ? f.Home : f.Goal) - f.Pos; float d = math.length(to); bool goes = d > (f.Activity == FishActivity.Cruise ? 0.3f : 0.9f);
                return new Intent { Activity = goes ? FishActivity.Cruise : hungry ? FishActivity.Forage : FishActivity.Rest, Toward = math.normalizesafe(to, f.Forward), Speed = goes ? math.min(s.Shamble, 0.1f + 0.5f * d) : 0f, HugBottom = dark && !goes };
            }
            if (s.School > 0f) return Together(s, ref f, w);
            if (s.Roam > 0f) { float3 to = f.Goal - f.Pos; to.y = 0; return new Intent { Activity = FishActivity.Cruise, Toward = math.normalizesafe(to, f.Forward), Speed = s.Roam * (hungry ? 1f : 0.8f), HugBottom = true }; } // it never lies still
            if (!hungry) return new Intent { Activity = f.Bury > 0.95f ? FishActivity.Buried : FishActivity.Rest, HugBottom = true };
            f.Emerging = 1; float3 g = f.Goal - f.Pos; g.y = 0; // it lies in wait with its head up for a while, then shuffles on to the next place
            if (f.GoalTimer > 0 || math.lengthsq(g) < 1f) return new Intent { Activity = FishActivity.Forage, HugBottom = true };
            return new Intent { Activity = FishActivity.Cruise, Toward = math.normalizesafe(g, f.Forward), Speed = s.Shamble, HugBottom = true };
        }

        /// <summary>Life in a school: keep the gap, swim the way the others swim, close up when they are far. No one leads; those with nobody in front of them follow their own plans, and the rest follow them. It also keeps to water that is warm enough.</summary>
        static Intent Together(FishSpecies s, ref FishCore f, in Sensed w)
        {
            float3 plan = f.Goal - f.Pos; plan.y = 0; plan = math.normalizesafe(plan, f.Forward); float own = w.Mates == 0 ? 1f : w.MatesAhead == 0 ? 0.35f : 0.05f, far = math.length(w.MatesAt), gap = 2.5f * s.School;
            float3 go = plan * own + w.MateTooClose * 1.2f; if (w.Mates > 0) go += math.normalizesafe(w.MatesGoing) + w.MatesAt / math.max(0.1f, far) * math.saturate((far - 0.5f * gap) / gap); // [E] weights
            go.y *= 0.6f; float cold = math.saturate((s.TempOpt - 0.7f * s.TempWidth - w.TempC) / 1.5f); go.y += 0.8f * cold; if (w.HeightOffBottom < s.Hover) go.y += 0.6f * (1f - w.HeightOffBottom / s.Hover); if (f.Pos.y > -2.5f) go.y -= 0.4f * math.saturate((f.Pos.y + 2.5f) / 1.5f);
            float along = w.Mates > 0 ? math.dot(w.MatesAt, f.Forward) : 0f, night = math.saturate(0.5f - 0.5f * math.log10(math.max(1e-6f, w.Light))), speed = s.Roam * math.lerp(1f, 0.65f, night) * (1f + 0.35f * math.clamp(along / gap, -1f, 1f)); // slower at night [M]
            return new Intent { Activity = FishActivity.Cruise, Toward = math.normalizesafe(go, f.Forward), Speed = speed };
        }

        /// <summary>Closing in: swim fast from afar, crawl for the last half metre, and snap when the bait is within reach of a lunge.</summary>
        static Intent Hunt(FishSpecies s, ref FishCore f, in Sensed w, float wary, float dt)
        {
            float3 mouth = f.Pos + f.Forward * (f.Length * s.AimAt); float d = math.distance(mouth, f.BaitAt), run = math.length(f.BaitVel);
            // Aim where it will be. The fish knows only the speed that it saw.
            float speed = d > 0.6f ? math.max(s.Shamble, math.min(s.Burst * 0.6f, run + 0.25f)) : math.max(s.Crawl + d * 0.35f, run + 0.12f), lead = math.min(1.2f, d / math.max(0.2f, speed + s.Strike));
            float3 at = f.BaitAt + f.BaitVel * lead, to = at - mouth; bool ahead = math.dot(math.normalizesafe(to, f.Forward), f.Forward) > 0.75f;
            if (s.SettleSeconds > 0f)
            {   // It swims over the bait until its mouth is above it, and lies down on it.
                float3 over = at - mouth; over.y = 0; float off = math.length(over); bool on = off < 0.7f * s.GrabRadius * f.Length;
                if (off < f.Length && f.BaitAt.y - f.Pos.y < 0.3f) return new Intent { Activity = FishActivity.Follow, Toward = math.normalizesafe(over, f.Forward), Speed = on ? run < 0.1f ? 0f : run : math.min(s.Shamble, run + 0.05f + 0.8f * off) /* without dawdling: once it is over the bait its eyes don't see it any more */, HugBottom = true, Snap = on && f.BaitLost < 0.3f && f.Belief > Take * math.lerp(0.8f, 1.25f, wary), Needs = Take * math.lerp(0.8f, 1.25f, wary) };
            }
            float reach = s.StrikeRange + run * 0.35f + (f.Activity == FishActivity.Strike ? 0.25f : 0f);
            bool snap = f.Belief > Take * math.lerp(0.8f, 1.25f, wary) && d < reach && ahead && f.BaitLost < 0.3f;
            if (snap) return new Intent { Activity = FishActivity.Strike, Toward = math.normalizesafe(to, f.Forward), Speed = math.max(s.Strike, run + 0.45f), Snap = true, Needs = Take * math.lerp(0.8f, 1.25f, wary) };
            if (!s.Flat && d < reach + 0.1f && !ahead)
            {   // The food lies under its chin. It backs off with its fins and tips its nose down to it, because it can't lie flat on the sand like a flounder.
                float3 there = f.BaitAt - f.Pos; there.y = 0; there = math.normalizesafe(there, math.normalizesafe(new float3(f.Forward.x, 0, f.Forward.z), new float3(0, 0, 1))); float drop = math.clamp((f.Pos.y - f.BaitAt.y) / f.Length, -0.6f, 0.6f);
                float3 stand = f.BaitAt - math.normalize(there - new float3(0, drop * 1.2f, 0)) * (f.Length * s.AimAt + 0.05f), step = stand - f.Pos; return new Intent { Activity = FishActivity.Follow, Toward = math.normalizesafe(step, f.Forward), Look = f.BaitAt - f.Pos, Speed = math.min(0.25f, 0.02f + 2f * math.length(step)) };
            }
            if (d < reach && !ahead) speed = s.Crawl;
            return new Intent { Activity = d < 1.5f + f.Length ? FishActivity.Follow : FishActivity.Investigate, Toward = math.normalizesafe(to, f.Forward), Speed = speed };
        }

        static void Drop(ref FishCore f) { f.Chasing = 0; f.ChaseTime = 0; f.BaitToken = 0; f.Belief = 0; f.BaitLost = 0; }
        static void Tell(Span<Verdict> said, ref int n, TraceReason why, SenseChannel by, float signal, float threshold, uint token) { if (n < said.Length) said[n++] = new Verdict { Reason = why, Sense = by, Signal = signal, Threshold = threshold, Token = token }; }
        /// <summary>Changes of mind only: the same thought about the same bait isn't repeated within a few seconds.</summary>
        static void Say(ref FishCore f, Span<Verdict> said, ref int n, TraceReason why, SenseChannel by, float signal, float threshold, uint token)
        {
            if (why == f.LastSaid && token == f.LastSaidAbout && f.SaidTimer > 0) return;
            f.LastSaid = why; f.LastSaidAbout = token; f.SaidTimer = 8f; Tell(said, ref n, why, by, signal, threshold, token);
        }
    }
}
