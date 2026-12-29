using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>Movement of a fish that isn't on a hook, 60 times a second. It swims through the water it is in, so a current carries it, and it can't push harder than its muscles allow.</summary>
    public static class FreeBody
    {
        public static bool Solid(SubstrateId s) => s == SubstrateId.ArtificialReef || s == SubstrateId.Timber || s == SubstrateId.Bedrock;
        static bool Free(IWaterField water, float3 p, float depthNeeded) { var w = water.Sample(p); return w.Depth > depthNeeded && !Solid(w.Substrate); }

        static bool Open(IWaterField water, float3 p, float2 d, float ahead, float need) => Free(water, p + new float3(d.x, 0, d.y) * ahead, need) && Free(water, p + new float3(d.x, 0, d.y) * (ahead * 0.5f), need);

        public static void Step(FishSpecies s, ref FishCore f, in Intent want, IWaterField water, in WaterColumnSample here, float dt)
        {
            float bed = -here.Depth, L = f.Length, speed = want.Speed; bool still = speed < 0.01f; float3 go = want.Toward;
            // Under the sand and out again. Only loose bottoms let it dig in.
            bool dig = want.Activity == FishActivity.Rest || want.Activity == FishActivity.Buried; bool loose = here.Substrate == SubstrateId.Sand || here.Substrate == SubstrateId.Silt || here.Substrate == SubstrateId.Gravel;
            f.Bury = math.saturate(f.Bury + dt * (dig && loose && s.Flat && f.Pos.y < bed + 0.1f ? 1f / 6f : -1f / 0.8f)); if (f.Bury <= 0f) f.Emerging = 0;

            // Steer round wrecks, weighing the straight way first and then wider and wider turns.
            if (!still)
            {
                float2 h = new float2(go.x, go.z); float m = math.length(h);
                if (m > 0.05f)
                {
                    h /= m; float ahead = 0.5f + L + math.length(f.Vel) * 0.35f, need = 0.3f + L * 0.3f; float2 pick = h; bool found = false;
                    if (Open(water, f.Pos, h, ahead, need)) { f.Detour -= dt; found = f.Detour <= 0; }
                    else { if (f.Detour <= 0) f.DetourSide = f.Hand; f.Detour = 1.2f; }
                    for (int side = 0; side < 2 && !found; side++)
                    {   // Having picked a side, it keeps to it until the way is clear, or it would dither in front of a wall.
                        for (int k = 1; k <= 9 && !found; k++) { float a = math.radians(k * 18f) * f.DetourSide; float2 d = new float2(h.x * math.cos(a) - h.y * math.sin(a), h.x * math.sin(a) + h.y * math.cos(a)); if (Open(water, f.Pos, d, ahead, need)) { pick = d; found = true; } }
                        if (!found) f.DetourSide = -f.DetourSide;
                    }
                    if (!found) speed = 0; go.x = pick.x * m; go.z = pick.y * m;
                }
            }

            // Wanted speed over ground, and the swimming that takes in this current.
            float3 ground = go * speed; float lie = s.Flat ? s.WidthShare * L * 0.5f * (1f - 1.2f * f.Bury) : 0.3f * L, high = still ? lie : 0.04f + 0.12f * L; bool down = f.Pos.y < bed + lie + 0.03f;
            if (want.HugBottom) ground.y = math.clamp((bed + high - f.Pos.y) * 3f, still ? -0.25f : -0.6f, 0.6f);
            bool resting = still && down; float3 flow = here.Flow, swim = ground - flow; float cap = want.Snap || want.Activity == FishActivity.Flee ? s.Burst : math.max(s.Shamble * 1.3f, speed * 1.2f), sm = math.length(swim); if (sm > cap) swim *= cap / sm;
            float3 aim = resting ? new float3(0, ground.y, 0) : swim + flow;
            float push = s.ThrustN * math.pow(f.Kg, 2f / 3f) * f.Vigour * (0.35f + 0.65f * f.White) / (f.Kg * 1.3f); float3 dv = aim - f.Vel; float dm = math.length(dv), most = push * dt * (resting ? 2f : 1f); f.Vel += dm > most ? dv * (most / dm) : dv;
            // Effort: easy swimming is free, sprinting drains the fast muscle.
            float hard = math.saturate((math.length(swim) - 0.5f * s.Burst) / (0.5f * s.Burst)); if (resting) hard = 0; f.White = math.saturate(f.White - dt * hard / s.WhiteSeconds + dt * (1f - hard) / s.RecoverSeconds);

            // The body turns toward where it swims, no faster than it can bend.
            float3 face = resting ? (math.length(flow) > 0.08f && f.Bury < 0.2f && want.Activity == FishActivity.Forage ? -flow : f.Forward) : want.Snap || math.length(swim) < 0.05f ? go : swim; if (math.lengthsq(want.Toward) > 0.1f && speed > 0 && (want.Activity == FishActivity.Follow || want.Activity == FishActivity.Strike)) face = want.Toward;
            face.y = math.clamp(face.y, -0.6f * math.length(face.xz), 0.6f * math.length(face.xz)); face = math.normalizesafe(face, f.Forward);
            float turn = (want.Snap || want.Activity == FishActivity.Flee ? 9f : resting ? 0.4f : 3.5f) * dt * math.sqrt(0.45f / math.max(0.1f, L)), angle = math.acos(math.clamp(math.dot(face, f.Forward), -1f, 1f));
            if (angle > 1e-3f) { float3 side = face - f.Forward * math.dot(face, f.Forward); if (math.lengthsq(side) < 1e-6f) side = math.cross(new float3(0, 1, 0), f.Forward) * f.Hand; float a = math.min(turn, angle); f.Forward = math.normalize(f.Forward * math.cos(a) + math.normalize(side) * math.sin(a)); }
            float3 up = new float3(0, 1, 0); f.Up = math.normalizesafe(up - f.Forward * math.dot(up, f.Forward), up);

            float3 next = f.Pos + f.Vel * dt; bool inside = Solid(here.Substrate);
            if (!inside && !Free(water, next, 0.2f))
            {   // Against steel it slides along rather than sticking.
                if (Free(water, f.Pos + new float3(f.Vel.x * dt, 0, 0), 0.2f)) f.Vel.z = 0; else if (Free(water, f.Pos + new float3(0, 0, f.Vel.z * dt), 0.2f)) f.Vel.x = 0; else f.Vel.x = f.Vel.z = 0;
                next = f.Pos + f.Vel * dt;
            }
            var there = water.Sample(next); float floor = -there.Depth + lie; if (next.y < floor) { next.y = floor; f.Vel.y = math.max(0, f.Vel.y); }
            float top = -0.1f - L * 0.2f; if (next.y > top) { next.y = math.max(floor, top); f.Vel.y = math.min(0, f.Vel.y); }
            f.Pos = next;
            float effort = resting ? 0f : math.length(swim); f.TailHz = effort < 0.02f ? 0f : 0.6f + 1.1f * effort / math.max(0.1f, L); f.TailPhase = math.fmod(f.TailPhase + dt * f.TailHz * 2f * math.PI, 2f * math.PI);
            f.Jaw = math.lerp(f.Jaw, want.Snap ? 1f : 0f, 1f - math.exp(-dt * (want.Snap ? 40f : 8f)));
        }
    }
}
