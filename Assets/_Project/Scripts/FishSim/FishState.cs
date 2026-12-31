using System;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>What a bait looked, moved and smelled like the last time it went wrong. A fish remembers properties, never a lure's name, so changing them is what helps an angler.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BadMemory { public double When; public float Fear, Size, Bright, Flash, WobbleHz, Smell; }

    /// <summary>Everything one fish is, feels and remembers. Plain data, so a fish can be sent to another PC in one piece.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct FishCore
    {
        public double Clock;                       // time of its last step
        public uint Id, RunByPlayer, AnglerId, CastId;
        public ushort Species; public FishActivity Activity; public HookContact Contact; public byte Emerging, Asleep, Chasing, LastRuns; // LastRuns: how often the boat or the net has scared it on this hook. Chasing: 1 while it has decided to go for the bait it follows
        // who it is
        public float Kg, Length, Boldness, Metabolism, Vigour, Hand;  // Hand: -1 or 1, the side it tries first when it loses a trail
        // body
        public float3 Pos, Vel, Forward, Up; public float TailHz, TailPhase, Bury, Jaw;
        public float Swing, Bend, Top, GaitFor, FleeFor; public byte Gait, Bouts; // only while it is free. Swing: size of the tail beat, 1 = full. Bend: of the whole body, radians, as in a fast start. Gait: 0 neither, 1 beating, 2 gliding, for GaitFor seconds, up to Top metres off the bottom. FleeFor: seconds since it shot off
        // drives, 0..1
        public float Full, Fear, White, Red;       // stomach, fright, fast muscle, slow muscle
        // what it is after. Its own belief, updated only by its senses.
        public float3 Home, Goal; public float GoalTimer; public uint Wander; public float Detour, DetourSide;
        public float3 BaitAt, BaitVel; public float Belief, ChaseTime, BaitLost, WatchTimer; public uint BaitToken; public SenseChannel BaitSense;
        public float3 ScentDir; public float ScentAge, ScentCast, Sniff, SoundTimer, Bored; public float3 SoundDir;
        public float3 FleeDir; public float FleeTimer; public TraceReason FleeWhy;
        public TraceReason LastSaid; public uint LastSaidAbout; public float SaidTimer;
        // mouth. Held = seconds since it took the bait and, once hooked, since its last run began.
        public float InMouth, Patience, Held, Depth, Tear, BaitRatio; public MouthFeel Feel; public CompoundProfile Taste; public byte Deep;
        public float BaitLength, BaitBright, BaitFlash, BaitWobble;
        public float BaitLife, BaitPace; // what it remembers of the way the bait it watches has moved: how alive it was a moment ago, and how fast it goes on the whole, m/s
        // fight
        public float Effort, ShakeTimer, LastPull; public byte Running, ShakeCount; public double HookedAt;
        public BadMemory M0, M1, M2, M3, M4, M5;

        public Span<BadMemory> Memories => MemoryMarshal.CreateSpan(ref M0, 6);
        public float Hunger => 1f - Full;

        /// <summary>0..1 fear of something like this, faded by time.</summary>
        public float FearOf(float size, float bright, float flash, float wobble, float smell, double now)
        {
            float keep = 1f;
            foreach (ref readonly var m in Memories)
            {
                if (m.Fear <= 0f) continue;
                float ds = math.log(math.max(0.01f, size) / math.max(0.01f, m.Size)) / 0.35f, db = math.log(math.max(0.01f, bright) / math.max(0.01f, m.Bright)) / 0.8f, df = (flash - m.Flash) / 0.3f, dw = (wobble - m.WobbleHz) / 3f, dm = (smell - m.Smell) / 0.6f;
                keep *= 1f - math.saturate(m.Fear * math.exp(-(float)math.max(0, now - m.When) / Mind.ForgetSeconds) * math.exp(-0.5f * (ds * ds + db * db + df * df + dw * dw + dm * dm)));
            }
            return 1f - keep;
        }

        /// <summary>Remembers the bait that is, or just was, in its mouth. The faintest old memory makes room.</summary>
        public void Remember(float fear, double now)
        {
            var all = Memories; int at = 0; float least = float.MaxValue;
            for (int i = 0; i < all.Length; i++) { float left = all[i].Fear * math.exp(-(float)math.max(0, now - all[i].When) / Mind.ForgetSeconds); if (left < least) { least = left; at = i; } }
            all[at] = new BadMemory { When = now, Fear = math.saturate(fear), Size = BaitLength, Bright = BaitBright, Flash = BaitFlash, WobbleHz = BaitWobble, Smell = Senses.IsFood(Taste) ? 1 : 0 };
        }
    }
}
