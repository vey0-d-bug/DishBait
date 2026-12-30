using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>
    /// From the first touch of the lips to the hook tearing out. Runs 240 times a second. Everything follows from time, force and size, and nothing is rolled:
    /// a bait that is long for the fish takes seconds to work in, and an early strike pulls it back out; a hard lure is spat at once; a slack line lets a shallow hook fall out.
    /// </summary>
    public static class Mouth
    {
        // How the hook goes in. No measured values for fish jaws were found, so all of these are [E].
        public const float HookAt = 0.67f;         // the hook sits a third of the way from the bait's front end, and fish take it from the back
        const float Working = 0.04f, Rough = 0.1f, Easy = 0.4f; const float PointN = 2f, PerMm = 2.5f, BarbMm = 4f, FullMm = 9f, SpeedPerN = 0.025f; // force to start, extra per mm, depth where the barb holds, deepest, mm per N and millisecond

        /// <summary>Seconds to get a whole bait down, from how long it is next to the fish. Fitted through the fastest and slowest of Staudinger's squid trials (0.10 s at 0.26, 42 s at 0.51).</summary>
        public static float SwallowSeconds(float ratio) => math.clamp(0.10f * math.exp(24.2f * (ratio - 0.26f)), 0.06f, 60f);

        /// <summary>How long it keeps something in its mouth before it knows better (design document 03). Hungry and careless fish hold on longest.</summary>
        public static float HoldSeconds(MouthFeel feel, float hunger, float wariness, float known)
        {
            float2 r = feel switch { MouthFeel.HardLure => new float2(0.15f, 0.40f), MouthFeel.SoftPlastic => new float2(0.8f, 1.5f), MouthFeel.ScentedPlastic => new float2(2f, 5f) /* tastes right and gives like flesh, but isn't: between the two [E] */, _ => new float2(3f, 8f) };
            return math.lerp(r.x, r.y, math.saturate(0.5f * hunger + 0.5f * (1f - wariness))) * (1f - 0.6f * known);
        }

        /// <summary>Share of the bait that the first snap takes in.</summary>
        static float FirstBite(FishSpecies s, in FishCore f) => f.Feel == MouthFeel.HardLure ? 1f : math.saturate(s.GapeShare * f.Length / f.BaitLength);
        /// <summary>A skate lies on the bait and hasn't got it in its mouth yet. There is weight on the line and nothing to hook.</summary>
        public static bool Settling(FishSpecies s, in FishCore f) => f.Contact == HookContact.Mouthed && f.Held < s.SettleSeconds;

        public static void Begin(FishSpecies s, ref FishCore f, in RigDescriptor rig, float flash, float wobble, double now)
        {
            f.BaitLength = math.max(0.01f, rig.LengthM); f.BaitRatio = f.BaitLength / f.Length; f.BaitBright = (rig.Reflectance.x + rig.Reflectance.y + rig.Reflectance.z) / 3f; f.BaitFlash = flash; f.BaitWobble = wobble; f.Feel = rig.Feel; f.Taste = rig.Scent;
            f.Contact = HookContact.Mouthed; f.Held = 0; f.Depth = 0; f.Tear = 0; f.Deep = 0; f.Effort = 0; f.ShakeTimer = 0; f.ShakeCount = 0; f.Running = 0; f.LastPull = 0; f.LastRuns = 0;
            f.InMouth = s.SettleSeconds > 0f ? 0f : FirstBite(s, f);
            f.Patience = HoldSeconds(rig.Feel, f.Hunger, Mind.Wariness(s, f), f.FearOf(f.BaitLength, f.BaitBright, flash, wobble, Senses.IsFood(rig.Scent) ? 1 : 0, now));
        }

        /// <summary>What a fish's jaw carries before the hook tears through, N. A hook further down holds better.</summary>
        public static float Strength(FishSpecies s, in FishCore f) => s.JawN * math.pow(f.Kg, 1f / 3f) * (f.Deep != 0 ? 3.5f : math.lerp(1f, 2.2f, math.saturate((f.InMouth - HookAt) / (1f - HookAt))));
        /// <summary>How hard it bites down on a bait that it wants to keep, N.</summary>
        public static float Grip(in FishCore f) => 3.5f * math.pow(f.Kg, 2f / 3f);
        public static float Hold(in FishCore f) => math.saturate(f.Depth / FullMm * 1.5f) * (1f - math.saturate(f.Tear));

        /// <summary>One 240 Hz step. shake = sideways speed of the head, m/s. Returns true when the state of the hook changed.</summary>
        public static bool Step(FishSpecies s, ref FishCore f, in TackleToFish pull, float shake, float dt, out TraceReason why, out float signal, out float threshold, float wet = 1f)
        {
            why = TraceReason.Took; signal = threshold = 0; f.Held += dt; float tension = math.max(0f, pull.LineTensionN), size = math.pow(f.Kg, 1f / 3f);
            if (f.Contact == HookContact.Mouthed)
            {
                if (Settling(s, f)) { if (tension <= Grip(f)) return false; why = TraceReason.Spat; signal = tension; threshold = Grip(f); return Off(ref f, HookContact.Spat, 0.05f, pull.Time); } // pulled away from under it
                if (f.InMouth <= 0f) f.InMouth = FirstBite(s, f);
                if (s.Teeth > 0f && f.InMouth < HookAt && f.Feel != MouthFeel.HardLure && f.Held > ShearSeconds)
                {   // Too long to swallow, so it shears off what it has and is gone. The hook sat in front of the cut.
                    f.Full = math.min(1f, f.Full + 0.15f); why = TraceReason.Spat; signal = f.BaitRatio; threshold = s.GapeShare / HookAt; f.Contact = HookContact.Spat; return true;
                }
                bool soft = f.Feel == MouthFeel.NaturalBait || f.Feel == MouthFeel.ScentedPlastic; if (soft && f.InMouth < 1f) f.InMouth = math.min(1f, f.InMouth + dt / SwallowSeconds(f.BaitRatio) * math.saturate(1f - tension / Grip(f)));
                bool pointInside = f.InMouth >= HookAt; if (f.InMouth >= 1f && f.Held > 2.5f + s.SettleSeconds && soft) f.Deep = 1; // left alone, it swallows
                float force = pointInside ? math.max(0f, pull.HookPointForceN) : 0f, spare = force - (PointN + PerMm * f.Depth); if (spare > 0) f.Depth = math.min(FullMm, f.Depth + spare * SpeedPerN * dt * 1000f);
                if (f.Depth >= BarbMm) { f.Contact = HookContact.Hooked; f.HookedAt = pull.Time; why = TraceReason.Hooked; signal = force; threshold = PointN + PerMm * BarbMm; f.Fear = 1; f.FleeWhy = TraceReason.Hooked; return true; }
                if (tension > Grip(f) && f.Depth <= 0f) { why = TraceReason.Spat; signal = tension; threshold = Grip(f); return Off(ref f, HookContact.Spat, 0.10f, pull.Time); } // pulled out of its mouth
                // It tastes and feels the thing. A pull that no dead bait would give uses up its patience, and so does the prick of a hook.
                float odd = math.max(0f, tension - 0.3f) / (0.6f * size * s.Careless); f.Patience -= dt * (f.Deep != 0 ? 0.15f : 1f) * (1f + odd + (f.Depth > 0f ? 6f / s.Careless : 0f));
                if (f.Patience <= 0f) { why = TraceReason.Spat; signal = f.Held; threshold = f.Held; return Off(ref f, HookContact.Spat, f.Depth > 0f ? 0.45f : 0.18f, pull.Time); }
                return false;
            }
            if (f.Contact != HookContact.Hooked) return false;
            { float force = math.max(pull.HookPointForceN, tension), spare = force - (PointN + PerMm * f.Depth); if (spare > 0) f.Depth = math.min(FullMm, f.Depth + spare * SpeedPerN * 0.2f * dt * 1000f); }
            float load = tension / Strength(s, f); f.Tear += dt * (0.004f * load * load + math.max(0f, load - 1f) * 1.5f + (wet < 0.3f ? Working * load : Rough * math.max(0f, load - Easy)) * math.min(3f, math.abs(shake))); // the hole widens: slowly under a steady pull, faster while the head swings to and fro. In the water only the pull beyond an easy one does that; out of it the fish hangs with its weight on the hook
            if (pull.SlackSeconds > 0.25f) { f.Depth -= dt * (0.25f + 5f * math.abs(shake)) * (1f + 6f * f.Tear) * (f.Deep != 0 ? 0.15f : 1f); }                    // nothing holds the hook in but its barb
            if (f.Depth <= 0.5f || f.Tear >= 1f) { why = TraceReason.HookThrown; signal = f.Tear >= 1f ? tension : pull.SlackSeconds; threshold = f.Tear >= 1f ? Strength(s, f) : 0.25f; return Off(ref f, HookContact.Thrown, 0.6f, pull.Time); }
            return false;
        }

        const float ShearSeconds = 0.25f; // [E]
        /// <summary>It has just let go of a bait that was too long for it and kept the back end.</summary>
        public static bool Sheared(FishSpecies s, in FishCore f) => s.Teeth > 0f && f.Contact == HookContact.Spat && f.Feel != MouthFeel.HardLure && f.InMouth < HookAt && f.Held > ShearSeconds;
        /// <summary>
        /// Work of the teeth on the leader in one step, N m: the force that presses the line on them times the way it slides over them. A swallowed hook leaves the line across the whole row, one in the corner of the jaw hardly any of it.
        /// The line presses hardest when the fish swims away from the pull, because it then bends round the jaw. All of it [E].
        /// </summary>
        public static float Sawing(FishSpecies s, in FishCore f, in TackleToFish pull, float shake, float dt)
        {
            if (s.Teeth <= 0f || f.Contact != HookContact.Hooked || pull.LineTensionN <= 0f) return 0f;
            float across = f.Deep != 0 ? 1f : 0.045f * math.saturate((f.InMouth - HookAt) / (1f - HookAt)), bend = 0.2f + 0.8f * math.saturate(0.5f - 0.5f * math.dot(math.normalizesafe(pull.LineDirection), f.Forward)), slides = 0.004f + 0.08f * math.abs(shake);
            return s.Teeth * across * bend * pull.LineTensionN * slides * dt;
        }

        static bool Off(ref FishCore f, HookContact how, float fright, double now) { f.Contact = how; f.Remember(fright, now); f.Fear = math.max(f.Fear, how == HookContact.Thrown ? 0.95f : fright); f.FleeWhy = TraceReason.Hooked; return true; }
    }

    /// <summary>
    /// What a hooked fish tries, and what it has left to do it with. The fast white muscle empties in half a minute of full effort and needs a quarter of an hour to refill;
    /// the slow red muscle keeps going. Runs and rests come out of that, without a timer or a dice roll.
    /// </summary>
    public static class Fight
    {
        /// <summary>A hoop or mesh that hits a fish from outside frightens it once more than the boat does, and never more often than this, so careful netting pays. [E]</summary>
        public const int JabRuns = 4;
        /// <summary>Lengths a second at which a fish of the wreck carries its prize home. [E]</summary>
        public const float Carry = 2f;
        public struct Wish { public float3 Toward; public float Speed, Strength, Shake, Roll; }

        /// <summary>
        /// How a fish that chews holds itself: close to level, at most 30 degrees up or down, and it turns round sideways. Without this it tips a little further with every step until it stands on its head, or dives over its own nose to turn back.
        /// </summary>
        static float3 Level(in FishCore f, float3 to)
        {
            float3 nose = math.normalizesafe(new float3(f.Forward.x, 0, f.Forward.z), new float3(0, 0, 1)); float flat = math.length(to.xz); float3 go = flat > 0.05f ? new float3(to.x, 0, to.z) / flat : nose; float slope = math.clamp(to.y / math.max(0.05f, flat), -0.55f, 0.55f);
            float ahead = math.dot(nose, go); if (ahead < 0.8f)
            {   // a wide turn: a sharp one would lay it on its side and drop its head
                float3 side = math.cross(new float3(0, 1, 0), nose); float s = math.dot(side, go); if (ahead < 0f && math.abs(s) < 0.2f) s = f.Hand; go = nose * 0.8f + side * (s > 0 ? 0.6f : -0.6f); slope = math.max(0f, slope);
            }
            return math.normalizesafe(go + new float3(0, slope, 0), nose);
        }

        public static Wish Step(FishSpecies s, ref FishCore f, in TackleToFish pull, float musclePower, float oxygen, float depthM, float dt, bool scared = false, bool bagged = false, bool jabbed = false, bool den = false, float3 way = default, bool calm = false)
        {
            float air = math.saturate((oxygen - s.MinOxygen) / 4f), hard = math.saturate(musclePower / f.Kg / 12f), lasts = s.WhiteSeconds * s.Stamina(f.Kg); // about 12 W per kg flat out [E]
            f.White = math.saturate(f.White - dt * hard / lasts + dt * air * (1f - hard) / s.RecoverSeconds); f.Red = math.saturate(f.Red - dt * hard * 0.25f / lasts + dt * air * (1f - hard) / 120f);
            var w = new Wish { Strength = math.saturate(0.22f + 0.23f * f.Red + 0.55f * math.sqrt(f.White)) };
            float3 line = math.normalizesafe(pull.LineDirection, new float3(0, 1, 0)), away = -line; away.y = 0; away = math.normalizesafe(away, f.Forward); float3 side = math.cross(new float3(0, 1, 0), away) * f.Hand;
            float3 home = f.Home - f.Pos; float far = math.length(home); bool toCover = s.Cover > 0f && far < Mind.KnowsHome; if (toCover) { home.y = 0; away = math.normalizesafe(math.lerp(away, math.normalizesafe(home, away), 0.8f * math.saturate(far - 0.5f)), away); side = math.cross(new float3(0, 1, 0), away) * f.Hand; if (f.Contact == HookContact.Mouthed) { w.Toward = den ? math.normalizesafe(way, away) : Level(f, away + new float3(0, -0.2f, 0)); w.Speed = den ? Carry : 0.3f + (Carry - 0.3f) * math.saturate((far - 1f) / 3f); return w; } } // a fish of the wreck turns back to it with its prize, and once hooked it digs for it
            if (f.Contact == HookContact.Mouthed) { w.Toward = Level(f, new float3(f.Forward.x, -0.2f * math.length(f.Forward.xz), f.Forward.z)); bool lies = Mouth.Settling(s, f); w.Speed = lies ? 0f : s.CarryOff; if (!lies && s.SettleSeconds > 0f) w.Shake = 0.35f; /* it sucks the bait in with jerks, which the angler feels as tugs */ return w; } // chewing, settling back to the sand
            float feel = pull.LineTensionN / (6f * math.pow(f.Kg, 2f / 3f)), jerk = (pull.LineTensionN - f.LastPull); f.LastPull += jerk * math.min(1f, dt * 4f); jerk /= 6f * math.pow(f.Kg, 2f / 3f);
            if (bagged) { w.Toward = f.Forward; w.Speed = 0.3f; w.Shake = 0.35f + 0.65f * f.White; f.Running = 0; f.Effort = w.Shake; return w; } // it beats against the mesh, less and less
            if (calm) { w.Toward = math.normalizesafe(way, f.Forward); w.Speed = math.length(way) > 0.1f ? 0.7f : 0f; f.Running = 0; f.Effort = 0; return w; } // left in peace in its hole
            // It looks beaten, and still has a little left for the boat or the net, less each time.
            if (scared && f.LastRuns < (jabbed ? math.min(JabRuns, s.LastRuns(f.Kg) + 1) : s.LastRuns(f.Kg))) { f.White = math.max(f.White, s.LastReserve(f.Kg) / (1f + 0.5f * f.LastRuns)); f.LastRuns++; f.Running = 1; f.Held = 0; }
            bool daylight = depthM < 2.5f; // the bright surface and the boat frighten it into a last run
            if (f.Running == 0 && f.White > 0.22f && (jerk > 0.35f || feel > s.RunsAt || daylight && f.White > 0.12f || f.HookedAt + 1.0 > pull.Time)) { f.Running = 1; f.Held = 0; }
            if (f.Running == 1) { if (f.Held > 2f + 7f * f.White || f.White < 0.06f) { f.Running = 2; f.ShakeTimer = 0.5f + 0.9f * f.White; f.ShakeCount++; f.Hand = -f.Hand; } }
            else if (f.Running == 2) { f.ShakeTimer -= dt; w.Shake = feel > 0.05f || pull.SlackSeconds > 0 ? 1f : 0.4f; w.Roll = s.Spin * f.Hand; if (f.ShakeTimer <= 0) f.Running = 0; }
            f.Effort = math.lerp(f.Effort, f.Running == 1 ? 1f : f.Running == 2 ? 0.6f : 0.35f, 1f - math.exp(-dt * 6f));
            w.Toward = math.normalizesafe(away + side * (f.Running == 1 ? 0.35f : 0.8f) + new float3(0, depthM < 1f ? -1.4f : -0.45f, 0)); // back down to the sand
            if (den) w.Toward = math.normalizesafe(way, w.Toward); // it knows a hole, and everything it has goes into getting there
            w.Speed = f.Running == 1 ? s.Burst * (0.45f + 0.55f * f.White) / f.Length : s.Plods * f.Red;
            return w;
        }
    }
}
