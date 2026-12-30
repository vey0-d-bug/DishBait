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
        /// <summary>Metres from y = 0 down to the bed. On a river the ground above the falls is higher than y = 0 and still under water, so land is where the surface isn't above the ground.</summary>
        public static float Room(FishSpecies s, in WaterColumnSample w) => s.River && w.SurfaceY + w.Depth <= 0f ? -99f : w.Depth;
        static bool Open(FishSpecies s, IWaterField water, ISolidField solids, float3 p, float2 d, float length, float room, float need)
        {
            var to = new float3(d.x, 0, d.y) * (1.5f * length); if (Room(s, water.Sample(p + to)) <= need) return false;
            for (int k = 1; k <= 3; k++) if (solids.Sample(p + to * (k / 3f)).Distance < room) return false; return true;
        }

        public static void Step(FishSpecies s, ref FishCore f, in Intent want, IWaterField water, ISolidField solids, in WaterColumnSample here, float dt, float surface = 0f)
        {
            float bed = -here.Depth, L = f.Length, speed = want.Speed; bool still = speed < 0.01f; float3 go = want.Toward;
            // Under the sand and out again. Only loose bottoms let it dig in.
            bool dig = want.Activity == FishActivity.Rest || want.Activity == FishActivity.Buried; bool loose = here.Substrate == SubstrateId.Sand || here.Substrate == SubstrateId.Silt || here.Substrate == SubstrateId.Gravel;
            f.Bury = math.saturate(f.Bury + dt * (dig && loose && s.Flat && f.Pos.y < bed + 0.1f ? 1f / 6f : -1f / 0.8f)); if (f.Bury <= 0f) f.Emerging = 0;

            // On a hump or a ledge in the river it wriggles off towards the deepest side, whatever it had in mind.
            bool aground = s.River && here.Depth + surface < 0.35f && !want.Snap; if (aground) { float lowest = float.MinValue; for (int k = 0; k < 8; k++) { float a = k * math.PI / 4f; var to = new float3(math.cos(a), 0, math.sin(a)); float room = Room(s, water.Sample(f.Pos + to * 0.6f)) + 2f * Room(s, water.Sample(f.Pos + to * 0.15f)); if (room > lowest) { lowest = room; go = to; } } speed = math.max(speed, 0.8f); still = false; }

            // Steer round wrecks, weighing the straight way first and then wider and wider turns.
            if (!still && !aground)
            {
                float2 h = new float2(go.x, go.z); float m = math.length(h);
                if (m > 0.05f)
                {
                    h /= m; float need = 0.3f + L * 0.3f - surface; float room = Girth(s, L) * 1.15f; float2 pick = h; bool found = false;
                    if (Open(s, water, solids, f.Pos, h, L, room, need)) { f.Detour -= dt; found = f.Detour <= 0; }
                    else { if (f.Detour <= 0) f.DetourSide = f.Hand; f.Detour = 1.2f; }
                    for (int side = 0; side < 2 && !found; side++)
                    {   // Having picked a side, it keeps to it until the way is clear, or it would dither in front of a wall.
                        for (int k = 1; k <= 9 && !found; k++) { float a = math.radians(k * 18f) * f.DetourSide; float2 d = new float2(h.x * math.cos(a) - h.y * math.sin(a), h.x * math.sin(a) + h.y * math.cos(a)); if (Open(s, water, solids, f.Pos, d, L, room, need)) { pick = d; found = true; } }
                        if (!found) f.DetourSide = -f.DetourSide;
                    }
                    if (!found) speed = 0; go.x = pick.x * m; go.z = pick.y * m;
                }
            }

            // Wanted speed over ground, and the swimming that takes in this current.
            float3 ground = go * speed; float lie = s.Flat ? s.WidthShare * L * 0.5f * (1f - 1.2f * f.Bury) : 0.3f * L, high = still ? lie : s.Flat ? 0.04f + 0.12f * L : 0.25f; bool down = f.Pos.y < bed + lie + 0.03f;
            if (want.HugBottom) ground.y = math.clamp((bed + high - f.Pos.y) * 3f, still ? -0.25f : -0.6f, 0.6f);
            bool resting = still && down; float3 flow = here.Flow, swim = ground - flow; float cap = want.Snap || want.Activity == FishActivity.Flee ? s.BurstFor(L) : math.max(s.Shamble * 1.3f, speed * 1.2f), sm = math.length(swim); if (s.River && !still) cap = math.max(cap, math.min(math.length(flow) + 0.5f, 0.6f * s.BurstFor(L))); if (sm > cap) swim *= cap / sm;
            float3 aim = resting ? new float3(0, ground.y, 0) : swim + flow;
            float push = s.ThrustN * math.pow(f.Kg, 2f / 3f) * f.Vigour * (0.35f + 0.65f * f.White) / (f.Kg * 1.3f); float3 dv = aim - f.Vel; float dm = math.length(dv), most = push * dt * (resting ? 2f : 1f); f.Vel += dm > most ? dv * (most / dm) : dv;
            // Effort: easy swimming is free, sprinting drains the fast muscle.
            float hard = math.saturate((math.length(swim) - 0.5f * s.BurstFor(L)) / (0.5f * s.BurstFor(L))); if (resting) hard = 0; f.White = math.saturate(f.White - dt * hard / s.WhiteSeconds + dt * (1f - hard) / s.RecoverSeconds);

            // The body turns toward where it swims, no faster than it can bend.
            float3 face = resting ? (math.length(flow) > 0.08f && f.Bury < 0.2f && want.Activity == FishActivity.Forage ? -flow : f.Forward) : want.Snap || math.length(swim) < 0.05f ? go : swim; if (math.lengthsq(want.Toward) > 0.1f && speed > 0 && (want.Activity == FishActivity.Follow || want.Activity == FishActivity.Strike)) face = want.Toward;
            if (math.lengthsq(want.Look) > 0f) face = want.Look; float tilt = s.Flat ? 0.6f : 1.2f; face.y = math.clamp(face.y, -tilt * math.length(face.xz), tilt * math.length(face.xz)); face = math.normalizesafe(face, f.Forward);
            float turn = (want.Snap || want.Activity == FishActivity.Flee ? 9f : resting ? 0.4f : 3.5f) * dt * math.sqrt(0.45f / math.max(0.1f, L)), angle = math.acos(math.clamp(math.dot(face, f.Forward), -1f, 1f));
            if (angle > 1e-3f) { float3 side = face - f.Forward * math.dot(face, f.Forward); if (math.lengthsq(side) < 1e-6f) side = math.cross(new float3(0, 1, 0), f.Forward) * f.Hand; float a = math.min(turn, angle); f.Forward = math.normalize(f.Forward * math.cos(a) + math.normalize(side) * math.sin(a)); }
            float3 up = new float3(0, 1, 0); f.Up = math.normalizesafe(up - f.Forward * math.dot(up, f.Forward), up);

            float3 next = f.Pos + f.Vel * dt; bool moves = math.lengthsq(f.Vel) > 1e-6f; if (moves && Room(s, water.Sample(next)) + surface < (s.River ? math.min(0.2f, here.Depth + surface - 0.03f) : 0.2f)) { f.Vel.x = f.Vel.z = 0; next = f.Pos + f.Vel * dt; }
            if (moves) next = Outside(solids, next, f.Forward, L, Girth(s, L), ref f.Vel);
            var there = water.Sample(next); float floor = -there.Depth + lie; if (next.y < floor) { next.y = floor; f.Vel.y = math.max(0, f.Vel.y); }
            float top = s.River ? surface + (want.Snap ? 0.1f * L : -0.05f - 0.12f * L) : -0.1f - L * 0.2f; /* a salmon that takes a fly on the surface shows its back */ if (next.y > top) { next.y = math.max(floor, top); f.Vel.y = math.min(0, f.Vel.y); }
            if (moves && solids.Sample(next).Distance < 0f && solids.Sample(f.Pos).Distance >= 0f) { next = f.Pos; f.Vel = default; } // wedged between steel and sand
            f.Pos = next;
            float effort = resting ? 0f : math.length(swim); f.TailHz = effort < 0.02f ? 0f : 0.6f + 1.1f * effort / math.max(0.1f, L); f.TailPhase = math.fmod(f.TailPhase + dt * f.TailHz * 2f * math.PI, 2f * math.PI);
            f.Jaw = math.lerp(f.Jaw, want.Snap ? 1f : 0f, 1f - math.exp(-dt * (want.Snap ? 40f : 8f)));
        }

        /// <summary>Pushes the middle and the nose out of anything solid and takes away the speed into it, so a fish slides along a wall.</summary>
        public static float3 Outside(ISolidField solids, float3 at, float3 forward, float length, float girth, ref float3 vel)
        {
            for (int k = 0; k < 2; k++)
            {
                float3 off = k == 0 ? default : forward * (0.47f * length); float room = k == 0 ? girth : 0.03f; var w = solids.Sample(at + off); if (w.Distance >= room) continue;
                at += w.Normal * (room - w.Distance); float into = math.dot(vel, w.Normal); if (into < 0) vel -= w.Normal * into;
            }
            return at;
        }
    }
}
