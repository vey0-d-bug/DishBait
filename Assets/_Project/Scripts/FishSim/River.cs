using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    public enum LeapStage : byte { None = 0, SwimsThere = 1, Sprints = 2, InTheAir = 3 }

    /// <summary>A place where salmon try to go up: where they leave the water, the level way over it, and how high and how far off the lip is. The map gives these.</summary>
    public struct LeapSpot { public float3 At, Toward; public float Rise, Gap, Width; }

    /// <summary>A fish broke the surface, going out or coming back. For the splash, its sound and the water. Climbed: it is over the lip and has left the pool.</summary>
    public struct SurfaceBreak { public uint FishId; public double Time; public float3 Position, Velocity; public float Kg; public bool Out, Climbed; }

    /// <summary>
    /// A salmon back from the sea. It eats nothing, so food means nothing to it. What makes it take a fly is a second drive: an urge to snap at something that crosses its spot.
    /// Like everything in Mind it gets only what the senses noticed, and holds no random number: the same fly past the same fish in the same mood always gets the same answer.
    /// </summary>
    public static class River
    {
        public const float CalmsDown = 90f, Forgets = 300f; // seconds until it is a third as worked up, and until it is a third as used to a fly [E]
        const float Settled = 0.42f;                        // share of the urge that is left after many days in the pool [E]

        /// <summary>1 for a fish just in from the sea, falling with the days it has spent in the pool. Rod catches fall that way too [M]; how steeply is [E].</summary>
        /// <summary>
        /// 0 = silver from the sea, 1 = full spawning look. Nothing shows in the first week, "a few weeks" bring the first colour, and it is complete when they spawn:
        /// half the Humber's fish come in around mid July and they spawn in October and November, so about 100 days. Each fish is up to 15 % quicker or slower [E].
        /// </summary>
        public static float Spawn(FishSpecies s, in FishCore f) { if (s.SpawnDays <= 0f) return 0f; float t = math.saturate((f.Days * (0.4f + 0.6f * f.Metabolism) - 7f) / (s.SpawnDays - 7f)); return t * t * (3f - 2f * t); }
        public static float Freshness(FishSpecies s, float days) => Settled + (1f - Settled) * math.exp(-days / s.FreshDays);
        /// <summary>Low light makes it bold, bright sun puts it down. lux where the fish lies [E].</summary>
        static float Dim(float lux) => math.lerp(1f, 0.75f, math.saturate((math.log10(math.max(1f, lux)) - 2.5f) / 2f));
        /// <summary>Length of the fly it likes best, m: larger in cold water, the rule of thumb of salmon anglers, and only a little larger for a big fish [E].</summary>
        public static float BestFly(float tempC, float length) => math.lerp(0.10f, 0.045f, math.saturate((tempC - 6f) / 12f)) * math.sqrt(length * 0.6f);

        /// <summary>0..1: how much a thing provokes it, from where it goes, how it moves and how big it is. Nothing about the fish's mood.</summary>
        static float Crossing(FishSpecies s, in FishCore f, in BaitSensed b, in Sensed w, out float near, out float pace, out float alive, out float size)
        {
            float3 down = math.normalizesafe(w.Flow, new float3(0, 0, 1)); float along = math.dot(b.Velocity, down), speed = math.length(b.Velocity), across = math.length(b.Velocity - down * along);
            float far = math.max(0f, math.distance(b.At, f.Home) - 0.5f * s.Reach) / s.Reach, p = math.log(math.max(0.02f, speed) / s.FlyPace) / 0.6f, k = math.log(math.max(0.005f, b.Length) / BestFly(w.TempC, f.Length)) / 0.55f;
            near = math.exp(-0.5f * far * far); pace = math.exp(-0.5f * p * p); size = math.exp(-0.5f * k * k);
            alive = 0.3f + 0.7f * math.saturate((across + math.max(0f, -along)) / 0.25f + math.saturate(b.WobbleHz / 4f) * 0.3f); // what drifts straight down with the current is only a leaf
            return near * pace * alive * size;
        }

        /// <summary>What a fly is worth to it: how much it provokes times how touchy the fish is now, minus what speaks against it. The same scale as Mind.Value.</summary>
        public static float Worth(FishSpecies s, in FishCore f, in BaitSensed b, in Sensed w, double now, out TraceReason why)
        {
            float wary = Mind.Wariness(s, f), sure = 1f - 1f / math.max(1f, b.Ratio), crossing = Crossing(s, f, b, w, out float near, out float pace, out float alive, out float size), mood = Mind.Comfort(s, w.TempC, w.Oxygen), fresh = Freshness(s, f.Days), dim = Dim(w.Light);
            float used = f.Stale * f.LikeStale(b.Length, b.Bright, b.Flash, b.WobbleHz), known = f.FearOf(b.Length, b.Bright, b.Flash, b.WobbleHz, 0f, now), line = math.saturate((b.LineRatio - 1f) / 6f) * (0.5f + wary) * s.LineShy;
            float urge = s.Urge * math.lerp(0.65f, 1.35f, f.Boldness) * f.Vigour * sure * crossing * mood * fresh * dim * (1f + 2.8f * f.Urged) * (1f - used) * (1f - known) * (1f - 0.6f * line);
            float leaves = math.max(0f, math.distance(b.At, f.Home) - 1.5f * s.Reach) * 0.12f, reach = s.BurstFor(f.Length) * (0.35f + 0.25f * f.White), speed = math.length(b.Velocity), chase = speed > reach * 0.5f ? math.pow((speed - reach * 0.5f) / (reach * 0.5f), 2f) * 0.35f : 0f, tired = math.max(0f, 0.6f - f.White) * 0.7f;
            // The biggest thing that speaks against it, for the explanation after the cast.
            float most = 0.02f; TraceReason said = TraceReason.BelowThreshold; void Against(TraceReason r, float x) { if (x > most) { most = x; said = r; } }
            Against(TraceReason.TooFarFromHome, (1f - near) * 0.9f); Against(TraceReason.TooBright, 1.5f * (1f - dim)); Against(speed > s.FlyPace ? TraceReason.TooFast : TraceReason.TooSlow, 1f - pace); Against(TraceReason.TooSlow, 1f - alive); Against(b.Length > BestFly(w.TempC, f.Length) ? TraceReason.TooLarge : TraceReason.BelowThreshold, 1f - size);
            Against(TraceReason.SeenTooOften, used); Against(TraceReason.KnownLure, known); Against(TraceReason.LineSeen, 0.6f * line); Against(TraceReason.SettledIn, 1f - fresh); Against(w.Oxygen < s.MinOxygen + 1.5f ? TraceReason.LowOxygen : w.TempC < s.TempOpt ? TraceReason.WaterTooCold : TraceReason.WaterTooWarm, 1f - mood);
            Against(TraceReason.Tired, tired * 2f); Against(TraceReason.TooFast, chase * 2f); Against(f.FleeWhy == TraceReason.Detected ? TraceReason.SpookedByNoise : f.FleeWhy, f.Fear); why = said;
            return urge - leaves - chase - tired - f.Fear * 0.5f;
        }

        /// <summary>What a pass leaves behind: it is more worked up for a while, and more used to this fly for longer. So the second or third pass can do what the first did not, the tenth does nothing, and a different fly starts afresh.</summary>
        public static void Notice(FishSpecies s, ref FishCore f, in Sensed w, ReadOnlySpan<BaitSensed> baits, int best, float dt)
        {
            f.Urged *= math.exp(-dt / CalmsDown); f.Stale *= math.exp(-dt / Forgets); if (best < 0 || !baits[best].Seen) return;
            ref readonly var b = ref baits[best]; float like = f.LikeStale(b.Length, b.Bright, b.Flash, b.WobbleHz); if (like < 0.6f) { f.Stale *= like; f.StaleSize = math.max(0.005f, b.Length); f.StaleBright = b.Bright; f.StaleFlash = b.Flash; f.StaleWobble = b.WobbleHz; }
            float sure = 1f - 1f / math.max(1f, b.Ratio), crossing = Crossing(s, f, b, w, out float near, out _, out _, out _); f.Urged = math.min(1f, f.Urged + dt * 0.09f * sure * crossing * (1f - f.Stale)); f.Stale = math.min(1f, f.Stale + dt * 0.02f * sure * near);
        }

        /// <summary>Everyday life: hold the lie, nose into the current, or swim back to it.</summary>
        public static Intent Hold(FishSpecies s, ref FishCore f, in Sensed w, float dt)
        {
            f.GoalTimer -= dt; float3 to = f.Goal - f.Pos; float d = math.length(to); bool goes = d > (f.Activity == FishActivity.Cruise ? 0.12f : 0.35f); float3 up = -w.Flow; up.y = 0; up = math.normalizesafe(up, f.Forward);
            return new Intent { Activity = goes ? FishActivity.Cruise : FishActivity.Rest, Toward = math.normalizesafe(to, up), Speed = goes ? math.min(s.Shamble * 0.7f, 0.1f + 0.7f * d) : 0f, Look = d < 1.2f ? up : default };
        }

        /// <summary>
        /// Seconds of full effort in its fast muscle: the same for every salmon up to 2.5 kg, then quickly longer. A choice for the game, not a measurement:
        /// small fish are meant to come in within a minute and big ones to take 2 to 4.
        /// </summary>
        public static float Lasts(FishSpecies s, float kg) => math.min(80f, s.WhiteSeconds * (1f + 2.4f * math.pow(math.log2(math.max(1f, kg / 2.5f)), 0.6f))); // without the limit a 10 kg fish fought for up to 7 minutes on the fly rod

        /// <summary>
        /// What a hooked salmon tries. It runs, leaps, shakes, sulks nose to the current, and once it is tired it lets the river carry it down and out of the pool.
        /// Which of these comes next follows from its strength, the pull it feels and the water it is in.
        /// </summary>
        public static Leviathan.FishSim.Fight.Wish Fight(FishSpecies s, ref FishCore f, in TackleToFish pull, in SpineOutput body, in WaterColumnSample here, float depthM, float dt, bool scared, bool bagged, bool jabbed = false)
        {
            float air = math.saturate((here.DissolvedOxygenMgL - s.MinOxygen) / 4f) * math.saturate(body.Wet * 2f), hard = math.saturate(body.MusclePower / f.Kg / 12f), lasts = Lasts(s, f.Kg); // as Fight.Step
            f.White = math.saturate(f.White - dt * hard / lasts + dt * air * (1f - hard) / s.RecoverSeconds); f.Red = math.saturate(f.Red - dt * hard * 0.25f / lasts + dt * air * (1f - hard) / 120f);
            var w = new Leviathan.FishSim.Fight.Wish { Strength = math.saturate(0.22f + 0.23f * f.Red + 0.55f * math.sqrt(f.White)) }; float3 flow = new float3(here.Flow.x, 0, here.Flow.z), down = math.normalizesafe(flow, f.Forward);
            if (f.Contact == HookContact.Mouthed) { float3 lie = f.Home - f.Pos; w.Toward = math.normalizesafe(lie + new float3(0, -0.3f, 0), f.Forward); w.Speed = 1.6f; return w; } // it turns down to its lie with the fly
            float unit = 6f * math.pow(f.Kg, 2f / 3f), feel = pull.LineTensionN / unit, jerk = pull.LineTensionN - f.LastPull; f.LastPull += jerk * math.min(1f, dt * 4f); jerk /= unit; float top = s.BurstFor(f.Length) * (0.45f + 0.55f * f.White) / f.Length;
            if (bagged) { w.Toward = f.Forward; w.Speed = 0.3f; w.Shake = 0.35f + 0.65f * f.White; f.Running = 0; f.Effort = w.Shake; return w; }
            float3 away = -math.normalizesafe(pull.LineDirection, new float3(0, 1, 0)); away.y = 0; away = math.normalizesafe(away, f.Forward); float3 side = math.cross(new float3(0, 1, 0), away) * f.Hand;
            if (scared && f.LastRuns < (jabbed ? math.min(Leviathan.FishSim.Fight.JabRuns, s.LastRuns(f.Kg) + 1) : s.LastRuns(f.Kg))) { f.White = math.max(f.White, s.LastReserve(f.Kg) / (1f + 0.5f * f.LastRuns)); f.LastRuns++; f.Running = 1; f.Held = 0; f.Beaten = 0; }
            if (f.White <= 0.2f) f.Beaten = 1; else if (f.White > 0.45f) f.Beaten = 0; bool spent = f.Beaten != 0; if (f.Running == 0 && !spent && (jerk > 0.35f || feel > s.RunsAt || f.Held > 6f + 5f * (1f - f.White) || f.HookedAt + 1.0 > pull.Time)) { f.Running = 1; f.Held = 0; }
            if (f.Running == 1 && (f.Held > 1.5f + 5f * f.White || f.White < 0.05f)) { f.Hand = -f.Hand; f.ShakeCount++; f.Held = 0; f.Running = (byte)(f.White > (f.ShakeCount % 2 == 1 ? 0.25f : 0.6f) && depthM < 4f ? 3 : 2); f.ShakeTimer = 0.4f + 0.8f * f.White; } // a run ends in a leap while it has the strength, else in a shake of the head
            else if (f.Running == 3 && (body.Wet < 0.2f && body.Velocity.y < 0f || f.Held > 2.2f)) { f.Running = 2; f.ShakeTimer = 0.4f + 0.8f * f.White; }
            else if (f.Running == 2 && (f.ShakeTimer -= dt) <= 0f) { f.Running = 0; f.Held = 0; }
            f.Effort = math.lerp(f.Effort, f.Running == 1 || f.Running == 3 ? 1f : f.Running == 2 ? 0.6f : 0.35f, 1f - math.exp(-dt * 6f));
            float tired = math.saturate(1.2f - 1.5f * f.White); // the more tired, the more it goes with the river
            switch (f.Running)
            {
                case 1: w.Toward = math.normalizesafe(away * (1f - 0.6f * tired) + side * 0.4f + down * tired + new float3(0, depthM < 0.6f ? -0.5f : -0.1f, 0)); w.Speed = top; break;
                case 3: w.Toward = math.normalizesafe(new float3(f.Forward.x, 0, f.Forward.z) * 0.6f + new float3(0, 1f, 0)); w.Speed = top * 1.2f; break;
                case 2: w.Toward = math.normalizesafe(away + side * 0.8f + new float3(0, -0.3f, 0)); w.Shake = feel > 0.05f || pull.SlackSeconds > 0f ? 1f : 0.4f; w.Speed = 0.9f * f.Red; break;
                default:
                    if (spent) { w.Toward = math.normalizesafe(f.Forward + new float3(0, -0.1f, 0)); w.Speed = 0.25f; w.Strength *= 0.5f; break; } // beaten: it rolls and comes along with the line, until it has its breath back or something scares it
                    w.Toward = math.normalizesafe(-down + side * 0.3f + new float3(0, depthM < 1f ? -0.8f : -0.25f, 0)); w.Speed = (0.5f + 0.9f * f.Red) * math.max(0.3f, f.White + 0.2f) + math.length(flow) / f.Length * (1f - tired); break;
            }
            float3 lair = f.Home - f.Pos; lair.y = 0; float strays = math.saturate((math.length(lair) - 12f) / 14f); if (!spent && f.Running != 3 && strays > 0f) w.Toward = math.normalizesafe(math.lerp(w.Toward, math.normalizesafe(lair, w.Toward) + new float3(0, -0.1f, 0), 0.8f * strays), w.Toward); // it knows its pool, and turns before it leaves it [E]
            float thin = math.saturate((1.1f - (here.Depth + f.Pos.y + depthM)) / 0.5f); if (thin > 0f && !spent) { float3 back = f.Home - f.Pos; back.y = 0; w.Toward = math.normalizesafe(math.lerp(w.Toward, math.normalizesafe(back, w.Toward), 0.85f * thin), w.Toward); } // it feels the bottom come up and turns back to deep water
            return w;
        }

        const float G = 9.81f;
        /// <summary>
        /// One 60 Hz step of the sprint and the flight. The muscles push it as they do every free fish, and once its middle is out of the water nothing does. How high it gets follows from the speed it reached.
        /// Returns true at the moment it leaves the water, comes back into it, or clears the lip.
        /// </summary>
        public static bool Leap(FishSpecies s, ref FishCore f, float3 flow, float surface, ISolidField solids, float dt, out SurfaceBreak e)
        {
            e = new SurfaceBreak { FishId = f.Id, Kg = f.Kg }; bool told = false;
            if (f.Leap == LeapStage.Sprints)
            {
                float push = s.ThrustN * math.pow(f.Kg, 2f / 3f) * f.Vigour * (0.35f + 0.65f * f.White) / (f.Kg * 1.3f); float3 dv = f.LeapGo * (s.BurstFor(f.Length) * (0.4f + 0.6f * f.White)) + flow - f.Vel; float dm = math.length(dv), most = push * dt; f.Vel += dm > most ? dv * (most / dm) : dv; f.White = math.saturate(f.White - dt / s.WhiteSeconds); f.TailHz = 7f * math.sqrt(0.5f / f.Length); f.Pos += f.Vel * dt;
                if (f.Pos.y >= surface) { f.Leap = LeapStage.InTheAir; e.Out = told = true; }
            }
            else
            {
                float before = math.dot(f.Pos - f.LeapAt, f.LeapFlat()) - f.LeapGap; f.Vel.y -= G * dt; f.Pos += f.Vel * dt; f.TailHz = 3f; float after = math.dot(f.Pos - f.LeapAt, f.LeapFlat()) - f.LeapGap;
                if (f.LeapRise > 0f && before < 0f && after >= 0f)
                {
                    if (f.Pos.y - surface + 0.25f * f.Length >= f.LeapRise) { e.Climbed = told = true; }
                    else { float3 n = f.LeapFlat(); f.Pos -= n * after; f.Vel -= n * (1.2f * math.dot(f.Vel, n)); } // into the falling water, and back down with it
                }
                if (!e.Climbed && f.Pos.y < surface && f.Vel.y < 0f) { f.Leap = LeapStage.None; f.Vel *= 0.5f; told = true; f.GoalTimer = math.max(f.GoalTimer, 20f); }
            }
            float3 at = FreeBody.Outside(solids, f.Pos, f.Forward, f.Length, FreeBody.Girth(s, f.Length), ref f.Vel); f.Pos = at;
            float3 face = math.normalizesafe(f.Leap == LeapStage.Sprints ? f.LeapGo : f.Vel, f.Forward); f.Forward = math.normalizesafe(math.lerp(f.Forward, face, 1f - math.exp(-dt * 7f)), face); float3 up = new float3(0, 1, 0); f.Up = math.normalizesafe(up - f.Forward * math.dot(up, f.Forward), f.Up); f.TailPhase = math.fmod(f.TailPhase + dt * f.TailHz * 2f * math.PI, 2f * math.PI);
            e.Position = f.Pos; e.Velocity = f.Vel; return told;
        }
        static float3 LeapFlat(this in FishCore f) { float3 g = f.LeapGo; g.y = 0; return math.normalizesafe(g, new float3(0, 0, 1)); }
    }
}
