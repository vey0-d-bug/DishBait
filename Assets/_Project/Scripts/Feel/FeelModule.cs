using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Feel
{
    /// <summary>
    /// Workstream 05 of ADR-001: what the hand feels, what the line sounds like, and why the fish did what it did. It only reads the shared records, and it works the same
    /// without a screen, a pad or a sound card. FeelDevices connects it to them.
    /// </summary>
    public sealed class FeelModule : ISimModule
    {
        readonly IFeedbackContext world; readonly TactileTelemetryFrame[] frames = new TactileTelemetryFrame[32]; readonly AcousticImpulseEvent[] sounds = new AcousticImpulseEvent[64]; readonly FishDiagnosticTrace[] traces = new FishDiagnosticTrace[64]; readonly float[] block = new float[HapticSynth.Block * 2];
        long touchAt, soundAt, traceAt; uint number; bool started; LureTelemetryState lure; bool hasLure; float lineOut, lineSpeed, airLine;

        public readonly TouchReader Touch = new(); public readonly HapticSynth Haptics = new(); public readonly SoundSynth Sound = new(); public readonly MotorFeel Motors = new(); public readonly TriggerFeel Triggers = new(); public readonly TipShake Tip = new(); public readonly LineTrace Line = new(); public readonly CastLog Casts = new(); public readonly NetFeel Net = new();
        /// <summary>Everybody's seat, normally the AnglerRoster. The net's place is told from the body, so without it no net is felt or heard.</summary>
        public IAnglerSource Anglers;
        /// <summary>Gets the movement of the two grips: 200 stereo samples each micro step, 48000 a second. Null when nothing can play it, and then it isn't worked out.</summary>
        public Action<float[]> ToHands;
        /// <summary>Micro steps so far. A device that sees it stand still knows the game is paused, and goes quiet.</summary>
        public long Steps { get; private set; }
        /// <summary>To the game's sound: the game engine asks for up to 1024 samples at a time.</summary>
        public readonly SampleRing ToEars = new(2048, 4800);

        /// <summary>The angler at this PC, their gear, and where they are. The game sets these every frame.</summary>
        public uint Angler; public GearFeel Gear { get => Touch.Gear; set => Touch.Gear = value; } public Ears Ears; public float3 RodTip, RodRight = new(1, 0, 0); public bool FreeSpool;
        public FeelModule(IFeedbackContext w) { world = w; }
        public SimLoops Loops => SimLoops.Micro | SimLoops.Meso;

        public void Step(SimLoops loop, double time, float dt)
        {
            var s = world.Session; if (!started || s.WorldNumber != number) { Forget(!started); number = s.WorldNumber; started = true; }
            if (loop == SimLoops.Micro) Micro(time, dt); else if (loop == SimLoops.Meso) Meso(time, dt);
        }

        /// <summary>Another world: nothing from the old one may reach the hand, the ear or the replay. What still waits in the streams is thrown away too.</summary>
        void Forget(bool first)
        {
            Touch.Clear(); Haptics.Clear(); Sound.Clear(); Motors.Clear(); Triggers.Clear(); Tip.Clear(); Line.Clear(); Casts.Clear(); Net.Clear(); hasLure = false; lineOut = lineSpeed = airLine = 0; if (first) return;
            while (world.Touch.Read(ref touchAt, frames, out _) > 0) { } while (world.Sounds.Read(ref soundAt, sounds, out _) > 0) { } while (world.Trace.Read(ref traceAt, traces, out _) > 0) { }
        }

        void Micro(double time, float dt)
        {
            Touch.Begin(); int n = world.Touch.Read(ref touchAt, frames, out _); if (n == 0) Touch.Idle(); float speed = 0, wobble = 0; if (hasLure) { var v = lure.Velocity; speed = (float)Math.Sqrt(v.x * v.x + v.y * v.y + v.z * v.z); wobble = lure.WobbleHz; }
            Touch.Hooked = world.TryGetFight(Angler, out var fight) && fight.Fish.Contact == HookContact.Hooked;
            for (int i = 0; i < n; i++) Touch.Step(frames[i], speed, wobble, RodRight); Net.Micro(world, Angler, Touch, time, dt, Sound); var cues = Touch.Cues; ref var t = ref Touch.Levels; Steps++; if (ToHands != null) { Haptics.Render(cues, t, Gear, block); ToHands(block); } Motors.Step(cues, t, Gear, dt); Triggers.Step(t, Gear, FreeSpool, dt); Tip.Step(cues, t, dt); Line.Step(cues, t); foreach (var c in cues) Casts.Feel(c);
            var wind = world.Weather.Wind; Sound.Render(cues, t, Gear, airLine, (float)Math.Sqrt(wind.x * wind.x + wind.z * wind.z), lineSpeed, Ears.UnderWater, block); ToEars.Write(block);
        }

        void Meso(double time, float dt)
        {
            hasLure = world.Tackle.TryGetLure(Angler, out lure); float depth = 0; if (hasLure) { float dx = lure.Position.x - RodTip.x, dy = lure.Position.y - RodTip.y, dz = lure.Position.z - RodTip.z, far = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz); lineSpeed += (Math.Abs(far - lineOut) / dt - lineSpeed) * .1f; if (lineSpeed > 60) lineSpeed = 0; lineOut = far; airLine = lure.Position.y >= 0 || dy >= 0 ? far : far * Math.Clamp(RodTip.y / Math.Max(.01f, RodTip.y - lure.Position.y), 0, 1); depth = world.Water.Sample(lure.Position).Depth; } else lineSpeed = lineOut = airLine = 0;
            Casts.Lure(time, hasLure, lure, Touch.Levels.TensionN, depth);
            Net.Meso(world, Anglers, Angler, time, dt, Sound, Ears); if (Net.Known) Casts.Net(time, Net.Now, Net.Hoop, Net.Turn, Net.HoopRadius);
            int n; do { n = world.Trace.Read(ref traceAt, traces, out int missed); Casts.Missed(missed); for (int i = 0; i < n; i++) if (traces[i].AnglerId == Angler) Casts.Fish(traces[i], There(traces[i], time)); } while (n == traces.Length);
            do { n = world.Sounds.Read(ref soundAt, sounds, out _); for (int i = 0; i < n; i++) if (time - sounds[i].Time < .5) Sound.Hear(sounds[i], Ears); } while (n == sounds.Length);
        }

        /// <summary>Only for records of this very moment: the water a second later is not what the fish had.</summary>
        WaterThere There(in FishDiagnosticTrace t, double now) => !hasLure || Math.Abs(now - t.Time) > .25 ? default : new WaterThere { Known = true, Contrast = world.Optics.Query(lure.Position, t.FishPosition).ContrastRatio, Scent = world.Odor.Sample(t.FishPosition).Concentration };

        /// <summary>The last finished cast, or null. Never the one going on.</summary>
        public CastRecord Replay => Casts.Last(world.ReplayAllowed);
        /// <summary>The cast going on, in practice only.</summary>
        public CastRecord Live => Casts.Live(world.LiveSimLensAllowed);
        public bool ReplayAllowed => world.ReplayAllowed;
    }
}
