using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>Movement of a fish that isn't on a hook, 60 times a second. It swims through the water it is in, so a current carries it, and it can't push harder than its muscles allow.</summary>
    public static class FreeBody
    {
        public static bool Solid(SubstrateId s) => s == SubstrateId.ArtificialReef || s == SubstrateId.Timber || s == SubstrateId.Bedrock;
        /// <summary>Half the breadth of the body: how near its middle can get to a wall.</summary>
        public static float Girth(FishSpecies s, float length) => math.max(s.DepthShare, s.WidthShare) * 0.5f * length;

        /// <summary>Is there room to swim this way? It feels the water that a wall throws back, with the side line, and that reaches about one body length past the nose.</summary>
        static bool Open(IWaterField water, ISolidField solids, float3 p, float2 d, float length, float room, float need)
        {
            var to = new float3(d.x, 0, d.y) * (1.5f * length); if (water.Sample(p + to).Depth <= need) return false;
            for (int k = 1; k <= 3; k++) if (solids.Sample(p + to * (k / 3f)).Distance < room) return false; return true;
        }

        public static void Step(FishSpecies s, ref FishCore f, in Intent want, IWaterField water, ISolidField solids, in WaterColumnSample here, float dt)
        {
            float bed = -here.Depth, L = f.Length, speed = want.Speed; bool still = speed < 0.01f; float3 go = want.Toward;
            // Under the sand and out again. Only loose bottoms let it dig in.
            bool dig = want.Activity == FishActivity.Rest || want.Activity == FishActivity.Buried; bool loose = here.Substrate == SubstrateId.Sand || here.Substrate == SubstrateId.Silt || here.Substrate == SubstrateId.Gravel;
            f.Bury = math.saturate(f.Bury + dt * (dig && loose && s.Flat && f.Pos.y < bed + 0.1f ? 1f / (s.GlideFrom > 0f ? 2.5f : 6f) : -1f / 0.8f)); if (f.Bury <= 0f) f.Emerging = 0;

            // Steer round wrecks, weighing the straight way first and then wider and wider turns.
            if (!still)
            {
                float2 h = new float2(go.x, go.z); float m = math.length(h);
                if (m > 0.05f)
                {
                    h /= m; float need = 0.3f + L * 0.3f, room = Girth(s, L) * 1.15f; float2 pick = h; bool found = false;
                    if (Open(water, solids, f.Pos, h, L, room, need)) { f.Detour -= dt; found = f.Detour <= 0; }
                    else { if (f.Detour <= 0) f.DetourSide = f.Hand; f.Detour = 1.2f; }
                    for (int side = 0; side < 2 && !found; side++)
                    {   // Having picked a side, it keeps to it until the way is clear, or it would dither in front of a wall.
                        for (int k = 1; k <= 9 && !found; k++) { float a = math.radians(k * 18f) * f.DetourSide; float2 d = new float2(h.x * math.cos(a) - h.y * math.sin(a), h.x * math.sin(a) + h.y * math.cos(a)); if (Open(water, solids, f.Pos, d, L, room, need)) { pick = d; found = true; } }
                        if (!found) f.DetourSide = -f.DetourSide;
                    }
                    if (!found) speed = 0; go.x = pick.x * m; go.z = pick.y * m;
                }
            }

            bool routine = f.Chasing == 0 && (want.Activity == FishActivity.Rest || want.Activity == FishActivity.Buried || want.Activity == FishActivity.Forage || want.Activity == FishActivity.Cruise || want.Activity == FishActivity.Investigate);
            // A fright: bend into a C, shoot off, swim hard, and then, in a flatfish, ever slower bursts with glides between them.
            bool flees = want.Activity == FishActivity.Flee && speed > 1.2f * s.Glide; f.FleeFor = flees ? f.FleeFor + dt : 0f; float coil = Coil * math.sqrt(L / 0.137f), sprint = 0f;
            if (flees) { if (f.FleeFor < coil) speed *= 0.25f; else if (f.FleeFor < 4f * coil) sprint = speed *= 1.3f; else if (s.Cover <= 0f && f.FleeFor > 1.1f) speed = math.lerp(s.GlideFrom > 0f ? s.Glide : 0.6f * speed, speed, math.exp(-(f.FleeFor - 1.1f) / 1.2f)); }
            float climb = 0f; bool beats = !still, gait = Gait(s, ref f, want, bed, ref speed, ref climb, ref beats, dt, still, flees);

            // Wanted speed over ground, and the swimming that takes in this current.
            float3 ground = go * speed; float lie = s.Flat ? s.WidthShare * L * 0.5f * (1f - 1.2f * f.Bury) : 0.3f * L, high = still ? lie : s.Flat ? 0.04f + 0.12f * L : s.Roam > 0f && want.Activity == FishActivity.Cruise ? s.Hover : 0.25f; bool down = f.Pos.y < bed + lie + 0.03f;
            if (want.HugBottom) ground.y = math.clamp((bed + high - f.Pos.y) * 3f, still ? -0.25f : -0.6f, 0.6f); if (gait) ground.y = climb;
            bool resting = still && down; float3 flow = here.Flow, swim = ground - flow; float cap = want.Snap || want.Activity == FishActivity.Flee ? math.max(s.Burst, sprint) : math.max(s.Shamble * 1.3f, speed * 1.2f), sm = math.length(swim); if (sm > cap) swim *= cap / sm;
            float3 aim = resting ? new float3(0, ground.y, 0) : swim + flow;
            float push = s.ThrustN * math.pow(f.Kg, 2f / 3f) * f.Vigour * (0.35f + 0.65f * f.White) / (f.Kg * 1.3f); float3 dv = aim - f.Vel; float dm = math.length(dv), most = (routine ? math.min(push, resting ? 3f : s.Flat ? 0.9f : 2f) : resting ? 2f * push : push) * dt; // in no hurry it gathers way over half a second and lets itself run out [E]
            f.Vel += dm > most ? dv * (most / dm) : dv;
            // Effort: easy swimming is free, sprinting drains the fast muscle.
            float hard = math.saturate((math.length(swim) - 0.5f * s.Burst) / (0.5f * s.Burst)); if (resting) hard = 0; f.White = math.saturate(f.White - dt * hard / s.WhiteSeconds + dt * (1f - hard) / s.RecoverSeconds);

            // The body turns toward where it swims, no faster than it can bend.
            float3 face = resting ? (math.length(flow) > 0.08f && f.Bury < 0.2f && want.Activity == FishActivity.Forage ? -flow : f.Forward) : want.Snap || math.length(swim) < 0.05f ? go : swim; if (math.lengthsq(want.Toward) > 0.1f && speed > 0 && (want.Activity == FishActivity.Follow || want.Activity == FishActivity.Strike)) face = want.Toward;
            if (math.lengthsq(want.Look) > 0f) face = want.Look; if (gait && !flees && f.Top <= 0.35f) face.y *= 0.2f; /* shuffling along it stays nearly level: 4 degrees [R] plaice, Webb 2002 */ float tilt = s.Flat ? 0.6f : 1.2f; face.y = math.clamp(face.y, -tilt * math.length(face.xz), tilt * math.length(face.xz)); face = math.normalizesafe(face, f.Forward);
            float turn = (flees && f.FleeFor < 2f * coil ? 15f : want.Snap || want.Activity == FishActivity.Flee ? 9f : resting ? 0.4f : 3.5f) * dt * math.sqrt(0.45f / math.max(0.1f, L));
            float3 nose = math.normalizesafe(new float3(f.Forward.x, 0, f.Forward.z), f.Forward), over = math.normalizesafe(new float3(face.x, 0, face.z), nose); float ahead = math.dot(nose, over);
            if (ahead < 0.5f)
            {   // More than 60 degrees round: sideways, and level for as long as that takes. The shortest way from ahead to behind would lead over its own nose, and it would stand on its head in the middle of a turn.
                float3 side = math.cross(new float3(0, 1, 0), nose); float hand = math.dot(side, over); if (ahead < -0.999f) hand = f.Hand; face = math.normalize(nose * 0.5f + side * (hand > 0 ? 0.866f : -0.866f));
            }
            float angle = math.acos(math.clamp(math.dot(face, f.Forward), -1f, 1f));
            if (angle > 1e-3f) { float3 side = face - f.Forward * math.dot(face, f.Forward); if (math.lengthsq(side) < 1e-6f) side = math.cross(new float3(0, 1, 0), f.Forward) * f.Hand; float a = math.min(turn, angle); f.Forward = math.normalize(f.Forward * math.cos(a) + math.normalize(side) * math.sin(a)); }
            float3 up = new float3(0, 1, 0); f.Up = math.normalizesafe(up - f.Forward * math.dot(up, f.Forward), up);

            float3 next = f.Pos + f.Vel * dt; bool moves = math.lengthsq(f.Vel) > 1e-6f; if (moves && water.Sample(next).Depth < 0.2f) { f.Vel.x = f.Vel.z = 0; next = f.Pos + f.Vel * dt; }
            if (moves) next = Outside(solids, next, f.Forward, L, Girth(s, L), ref f.Vel, s.NoseAt);
            var there = water.Sample(next); float floor = -there.Depth + lie; if (next.y < floor) { next.y = floor; f.Vel.y = math.max(0, f.Vel.y); }
            float top = -0.1f - L * 0.2f; if (next.y > top) { next.y = math.max(floor, top); f.Vel.y = math.min(0, f.Vel.y); }
            if (moves && solids.Sample(next).Distance < 0f && solids.Sample(f.Pos).Distance >= 0f) { next = f.Pos; f.Vel = default; } // wedged between steel and sand
            f.Pos = next;
            bool dug = resting && f.Bury > 0f && f.Bury < 0.95f && dig && s.GlideFrom > 0f; // it beats head and tail on the sand until it is covered
            float effort = resting || !beats ? 0f : math.length(swim), pace = effort / math.max(0.1f, L), size = effort < 0.02f ? 0f : math.saturate(pace / 0.4f) * math.lerp(s.Plan.Easy, s.Plan.Hard, math.saturate((pace - 1f) / 2f)), hz = effort < 0.02f ? 0f : 0.6f + 1.1f * pace; if (dug) { hz = 3f; size = 0.7f; }
            f.TailHz = size > 0f ? hz : f.TailHz * math.exp(-dt * 3f); f.Swing += (size - f.Swing) * (1f - math.exp(-dt * (size > f.Swing ? 8f : 5f))); f.TailPhase = math.fmod(f.TailPhase + dt * f.TailHz * 2f * math.PI, 2f * math.PI);
            // The C of a fast start and the stroke back out of it. A flatfish raises head and tail off the sand, the others bend to the side they turn to.
            if (flees && f.FleeFor <= dt * 1.5f) f.Bend = s.Flat ? 1e-3f : math.dot(math.cross(new float3(0, 1, 0), f.Forward), want.Toward) >= 0f ? -1e-3f : 1e-3f;
            float side0 = f.Bend < 0f ? -1f : 1f, bent = !flees ? 0f : f.FleeFor < coil ? (s.Plan.Wings ? 0.6f : s.Flat ? 1.6f : 1.9f) * side0 : f.FleeFor < 1.7f * coil && f.Bend * side0 > 0f ? -0.25f * side0 : 0f; f.Bend += (bent - f.Bend) * (1f - math.exp(-dt * (flees ? 2.2f / coil : 6f)));
            f.Jaw = math.lerp(f.Jaw, want.Snap ? 1f : 0f, 1f - math.exp(-dt * (want.Snap ? 40f : 8f)));
        }

        /// <summary>Length of the first stage of a fast start, s, for a fish of 13.7 cm: a speckled sanddab [R] Webb 1981. Longer in a larger fish, with the root of its length [E].</summary>
        const float Coil = 0.06f;

        /// <summary>
        /// How a flounder travels. It has no bladder, so it is always sinking: it beats its tail to rise and to gather way, then holds still and glides down again [M] Olla 1972, Kawabe 2004.
        /// Mostly it shuffles along 5 to 15 cm above the sand, looking for food, and does this in small. On some of its ways, three of eight [E], it goes up to 1.8 m and comes down over 4.5 to 6.5 m.
        /// </summary>
        static bool Gait(FishSpecies s, ref FishCore f, in Intent want, float bed, ref float speed, ref float climb, ref bool beats, float dt, bool still, bool flees)
        {
            if (s.GlideFrom <= 0f || still || !want.HugBottom || want.Speed < 0.5f * s.Shamble || want.Activity == FishActivity.Follow || want.Activity == FishActivity.Strike) { f.Gait = 0; return false; }
            float high = f.Pos.y - bed, low = 0.04f + 0.04f * f.Length, left = want.Activity == FishActivity.Cruise ? math.distance(f.Goal.xz, f.Pos.xz) : 0f; f.GaitFor += dt;
            if (f.Gait == 0 || f.Gait == 2 && f.GaitFor > 0.5f && high < low + 0.02f)
            {
                float mood = math.fmod(0.618f * f.Bouts + (f.Wander & 1023) / 1024f, 1f); f.Bouts++; f.Gait = 1; f.GaitFor = 0f; f.Top = 0.09f + 0.12f * f.Length * (0.4f + 0.6f * mood);
                if (left > 3f && (f.Wander >> 10 & 7) < 3) f.Top = math.max(f.Top, math.min(s.GlideFrom, left / 6.5f) * (0.35f + 0.65f * mood)); if (flees) f.Top = 0.25f + 0.5f * mood;
            }
            else if (f.Gait == 1 && (!flees || f.FleeFor > 1.1f) && f.GaitFor > 0.6f && (high >= f.Top - 0.01f || f.GaitFor > 1f && left > 0f && left - 1f < Slope * high)) { f.Gait = 2; f.GaitFor = 0f; }
            if (f.Gait == 1) { climb = math.clamp((f.Top - high) * 4f, -0.1f, flees ? 0.9f : 0.42f * speed); speed *= flees ? 1f : 1.15f; }
            else { beats = false; if (!flees) speed = f.Top > 0.35f ? s.Glide : 0.8f * speed; climb = -math.min(speed / Slope, 1.5f * math.max(0f, high - low) + 0.03f); }
            return true;
        }
        const float Slope = 3.1f; // a glide from 1.8 m carried it 4.5 to 6.5 m [M] Olla 1972

        /// <summary>Pushes the middle and the nose out of anything solid and takes away the speed into it, so a fish slides along a wall.</summary>
        public static float3 Outside(ISolidField solids, float3 at, float3 forward, float length, float girth, ref float3 vel, float nose = 0.47f)
        {
            for (int k = 0; k < 2; k++)
            {
                float3 off = k == 0 ? default : forward * (nose * length); float room = k == 0 ? girth : 0.03f; var w = solids.Sample(at + off); if (w.Distance >= room) continue;
                at += w.Normal * (room - w.Distance); float into = math.dot(vel, w.Normal); if (into < 0) vel -= w.Normal * into;
            }
            return at;
        }
    }
}
