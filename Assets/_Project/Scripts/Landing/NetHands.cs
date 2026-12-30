using Leviathan.Contracts;
using Leviathan.FishSim;
using Unity.Mathematics;

namespace Leviathan.Landing
{
    /// <summary>What an angler's free hand wants the net to do. Side and Out are metres across the water from the angler: to their right and straight ahead.</summary>
    public struct NetInput { public bool Held; public float Side, Out; /** 0 = as deep as the net goes, 1 = up at the rail. */ public float Lift; }

    /// <summary>What the player's hands are doing, straight from the devices. The game fills it, so this assembly needs no input system.</summary>
    public struct NetButtons { /** F, or the west button. */ public bool Net; /** Mouse movement since the last frame, pixels. */ public float2 Mouse; /** Right stick, -1 to 1. */ public float2 Stick; /** Left mouse button, or the right trigger, 0 to 1. */ public float Lift; }

    /// <summary>Turns buttons into the wish for the net. One hand holds the net, so that hand can't turn the reel.</summary>
    public sealed class NetHands
    {
        public const float MetresPerPixel = 0.0022f, StickSpeed = 1.6f; // m, m/s
        NetInput now = Rest; static NetInput Rest => new NetInput { Side = 0.4f, Out = 1.5f }; public NetInput Now => now;

        public NetInput Read(in NetButtons b, float dt)
        {
            if (!b.Net) { now = Rest; return now; }
            now.Held = true; float2 move = new float2(b.Mouse.x * MetresPerPixel + b.Stick.x * StickSpeed * dt, b.Mouse.y * MetresPerPixel + b.Stick.y * StickSpeed * dt);
            now.Side = math.clamp(now.Side + move.x, -LandingNetBody.MostSide, LandingNetBody.MostSide); now.Out = math.clamp(now.Out + move.y, LandingNetBody.LeastOut, LandingNetBody.MostOut); now.Lift = math.saturate(b.Lift); return now;
        }
        /// <summary>The rod in one hand: it can still be raised, lowered and thumbed, but not reeled.</summary>
        public static void OneHanded(ref AnglerControlInput rod) => rod.CrankRpm = 0f;

        /// <summary>
        /// A mate with the net, for AI anglers and for players who switch the help on. It sees the fish as a person does, holds the net clear of the water while it runs, brings the hoop in under it and lifts.
        /// It uses the same net with the same weight and reach, so it can miss too.
        /// </summary>
        public static NetInput Mate(in HookedView fish, in LandingNetBody net, float3 feet, float3 right, float3 ahead, float surface, NetInput was)
        {
            float3 to = fish.Middle + fish.Velocity * 0.25f - feet; float side = math.dot(to, right), away = math.dot(to, ahead); float slack = was.Held ? 0.5f : 0f; bool near = math.abs(side) < LandingNetBody.MostSide + 0.2f + slack && away > 0.2f - slack && away < LandingNetBody.MostOut + 0.4f + slack && fish.Middle.y > surface - 1.3f - slack;
            var w = new NetInput { Held = near && (was.Held || !fish.Running) || was.Held && fish.Hold.Any, Side = math.clamp(side, -LandingNetBody.MostSide, LandingNetBody.MostSide), Out = math.clamp(away, LandingNetBody.LeastOut, LandingNetBody.MostOut) }; if (!w.Held) return w; if (fish.Hold.Bagged) { w.Side = was.Side; w.Out = was.Out; w.Lift = 1f; return w; } if (fish.Running && !fish.Hold.Any) { w.Lift = 0.75f; return w; }
            float3 gap = fish.Middle - net.Position; bool over = math.length(gap.xz) < 0.6f * LandingNetBody.Radius && math.min(fish.Mouth.y, fish.Middle.y) > net.Position.y; w.Lift = fish.Hold.Bagged || over || was.Lift > 0f && fish.Hold.Any ? 1f : 0f; return w;
        }
    }
}
