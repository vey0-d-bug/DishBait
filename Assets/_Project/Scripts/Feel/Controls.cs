using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Feel
{
    /// <summary>What the player's hands do to the reel, whatever they hold: mouse, pad or hand controller.</summary>
    public struct ReelHands
    {
        /// <summary>0..1 of full speed.</summary>
        public float Crank;
        /// <summary>0..1, thumb on the spool.</summary>
        public float Thumb;
        public bool FreeSpool; /** 0..1, the spool brake. 0 = leave it as it is set for this rig. */ public float Brake; /** Clicks of the drag, up or down. */ public int DragClicks;
    }

    /// <summary>Turns hands and rod pose into the control record of the tackle. The rod pose is a pose of its own: nothing here knows where the head looks.</summary>
    public sealed class ControlShaper
    {
        /// <summary>No arm swings a rod faster than this, in rad/s, or brings its butt up to speed faster, in m/s2. A rod that fell behind comes after its angler this much faster, in m/s. Farther than NewPlace, in m, means that the angler is somewhere else now.</summary>
        public const float ArmSpeed = 16, GentleSpeed = 5; const float FastestStart = 120, CatchUp = 3, NewPlace = 3;
        /// <summary>How fast the rod may turn, in rad/s. With a rig hanging at the tip a person turns gently. Without that, the rod caught up after a stutter at full arm speed, 30 m/s at the tip, and flung the sinker off.</summary>
        public float FastestTurn = ArmSpeed;
        public float FullCrankRpm = 190, DragSetting = .35f, BrakeDial = .4f; float crank; bool known; float3 butt; quaternion turn; float3 aim; float pace;
        public void Clear() { crank = pace = 0; known = false; }
        public AnglerControlInput Step(in ReelHands h, float3 rodButt, quaternion rodRotation, float dt)
        {
            // A hand needs about a third of a second to bring the handle up to speed, and stops it faster.
            float want = Math.Clamp(h.Crank, 0, 1) * FullCrankRpm; crank += Math.Clamp(want - crank, -FullCrankRpm * 8 * dt, FullCrankRpm * 3 * dt); DragSetting = Math.Clamp(DragSetting + h.DragClicks * .05f, 0, 1);
            // After a stutter, or when an angler comes back, the pose is far from the last one. The rod then follows as fast as an arm could, instead of being torn there and breaking.
            if (known && dt > 0)
            {
                float ax = rodButt.x - aim.x, ay = rodButt.y - aim.y, az = rodButt.z - aim.z; pace = Math.Min((float)Math.Sqrt(ax * ax + ay * ay + az * az) / dt, pace + FastestStart * dt); aim = rodButt;
                float x = rodButt.x - butt.x, y = rodButt.y - butt.y, z = rodButt.z - butt.z, far = (float)Math.Sqrt(x * x + y * y + z * z), most = (pace + CatchUp) * dt; if (far > NewPlace) known = false;
                else
                {
                    if (far > most) { float k = most / far; rodButt = new float3(butt.x + x * k, butt.y + y * k, butt.z + z * k); }
                    var back = new quaternion { value = new float4(-turn.value.x, -turn.value.y, -turn.value.z, turn.value.w) }; float4 e = SpaceFormulas.Turn(rodRotation, back).value; float g = e.w < 0 ? -1 : 1, sin = (float)Math.Sqrt(e.x * e.x + e.y * e.y + e.z * e.z);
                    if (2 * Math.Atan2(sin, Math.Abs(e.w)) > FastestTurn * dt) { float half = FastestTurn * dt * .5f, m = g * (float)Math.Sin(half) / sin; rodRotation = SpaceFormulas.Turn(new quaternion { value = new float4(e.x * m, e.y * m, e.z * m, (float)Math.Cos(half)) }, turn); }
                }
            }
            if (!known) { aim = rodButt; pace = 0; }
            var o = new AnglerControlInput { RodButt = rodButt, RodRotation = rodRotation, CrankRpm = crank, DragSetting = DragSetting, ThumbPressure = Math.Clamp(h.Thumb, 0, 1), BrakeDial = h.Brake > 0 ? Math.Min(h.Brake, 1) : BrakeDial, FreeSpool = (byte)(h.FreeSpool ? 1 : 0) };
            if (known && dt > 0)
            {
                o.RodVelocity = new float3((rodButt.x - butt.x) / dt, (rodButt.y - butt.y) / dt, (rodButt.z - butt.z) / dt); var b = new quaternion { value = new float4(-turn.value.x, -turn.value.y, -turn.value.z, turn.value.w) }; float4 d = SpaceFormulas.Turn(rodRotation, b).value; float s = d.w < 0 ? -1 : 1, len = (float)Math.Sqrt(d.x * d.x + d.y * d.y + d.z * d.z);
                float k = len > 1e-7f ? s * 2 * (float)Math.Atan2(len, Math.Abs(d.w)) / (len * dt) : 0; o.RodAngularVelocity = new float3(d.x * k, d.y * k, d.z * k);
            }
            butt = rodButt; turn = rodRotation; known = true; return o;
        }
    }

    /// <summary>Everything the game knows about one angler's body this frame, in world space.</summary>
    public struct AnglerBody
    {
        public uint AnglerId, Player; /** 0xFFFFFFFF = on foot. */ public uint BoatId; public float3 Feet; public quaternion Facing; public float3 Head; public quaternion HeadRotation; public float3 RodButt; public quaternion RodRotation; public bool HasPose;
        /// <summary>Set only when a headset or tracker measured them.</summary>
        public bool HandsTracked; public float3 LeftHand, RightHand; public quaternion LeftHandRotation, RightHandRotation;
    }

    /// <summary>Writes seats and poses for tackle, renderer and network, and the little a fish may know of an angler: where they stand, how fast they move, and their shadow.</summary>
    public sealed class AnglerRoster : IAnglerSource
    {
        readonly List<AnglerSeat> seats = new(); readonly List<AnglerPose> poses = new(); readonly List<AnglerPresence> seen = new(); readonly Dictionary<uint, (double Time, float3 Head)> before = new(); uint world;
        /// <summary>sunDirection from the sun to the ground, as in WeatherSample.</summary>
        public void Set(ReadOnlySpan<AnglerBody> anglers, ReadOnlySpan<BoatState> boats, float3 sunDirection, double time, uint worldNumber)
        {
            if (worldNumber != world) { world = worldNumber; before.Clear(); } seats.Clear(); poses.Clear(); seen.Clear();
            foreach (var a in anglers)
            {
                bool aboard = false; BoatState boat = default; if (a.BoatId != uint.MaxValue) foreach (var b in boats) if (b.BoatId == a.BoatId) { boat = b; aboard = true; break; }
                seats.Add(new AnglerSeat { AnglerId = a.AnglerId, Player = a.Player, BoatId = aboard ? a.BoatId : uint.MaxValue, BodyPosition = aboard ? In(boat.Position, boat.Rotation, a.Feet) : a.Feet, BodyRotation = aboard ? SpaceFormulas.Turn(Back(boat.Rotation), a.Facing) : a.Facing });
                if (a.HasPose) { quaternion q = Back(a.Facing); poses.Add(new AnglerPose { Time = time, AnglerId = a.AnglerId, HeadPosition = In(a.Feet, a.Facing, a.Head), HeadRotation = SpaceFormulas.Turn(q, a.HeadRotation), RodButt = In(a.Feet, a.Facing, a.RodButt), RodRotation = SpaceFormulas.Turn(q, a.RodRotation), HandsTracked = (byte)(a.HandsTracked ? 1 : 0), LeftHandPosition = a.HandsTracked ? In(a.Feet, a.Facing, a.LeftHand) : default, RightHandPosition = a.HandsTracked ? In(a.Feet, a.Facing, a.RightHand) : default, LeftHandRotation = a.HandsTracked ? SpaceFormulas.Turn(q, a.LeftHandRotation) : Straight, RightHandRotation = a.HandsTracked ? SpaceFormulas.Turn(q, a.RightHandRotation) : Straight }); }
                float3 v = default; if (before.TryGetValue(a.AnglerId, out var old) && time > old.Time && time - old.Time < .5) { float k = 1 / (float)(time - old.Time); v = new float3((a.Head.x - old.Head.x) * k, (a.Head.y - old.Head.y) * k, (a.Head.z - old.Head.z) * k); } before[a.AnglerId] = (time, a.Head);
                // The shadow of the head on level water. With the sun on the horizon it would be endless, so it stops at 200 m.
                float down = Math.Max(1e-4f, -sunDirection.y), run = Math.Clamp(a.Head.y / down, 0, 200); seen.Add(new AnglerPresence { AnglerId = a.AnglerId, HeadPosition = a.Head, Velocity = v, ShadowPoint = new float3(a.Head.x + sunDirection.x * run, 0, a.Head.z + sunDirection.z * run), StandingHeight = a.Head.y - a.Feet.y, OnBoat = (byte)(aboard ? 1 : 0) });
            }
        }
        public int CopySeats(Span<AnglerSeat> into) => Copy(seats, into); public int CopyPresence(Span<AnglerPresence> into) => Copy(seen, into);
        public bool TryGetPose(uint anglerId, out AnglerPose pose) { foreach (var p in poses) if (p.AnglerId == anglerId) { pose = p; return true; } pose = default; return false; }
        static int Copy<T>(List<T> from, Span<T> into) { int n = Math.Min(from.Count, into.Length); for (int i = 0; i < n; i++) into[i] = from[i]; return n; }
        static readonly quaternion Straight = new() { value = new float4(0, 0, 0, 1) }; static quaternion Back(quaternion q) => new() { value = new float4(-q.value.x, -q.value.y, -q.value.z, q.value.w) };
        static float3 In(float3 at, quaternion q, float3 p) => SpaceFormulas.Turn(Back(q), new float3(p.x - at.x, p.y - at.y, p.z - at.z));
    }

    /// <summary>The pictures of this frame, for the renderer. It adds the one thing a camera doesn't know: that the world was swapped or the view jumped, so older pictures are no use.</summary>
    public sealed class ViewList : IViewSource
    {
        readonly List<RenderView> now = new(); readonly Dictionary<uint, float3> before = new(); uint world; bool started;
        public void Set(ReadOnlySpan<RenderView> views, uint worldNumber)
        {
            bool swapped = !started || world != worldNumber; started = true; world = worldNumber; now.Clear(); foreach (var a in views) { var v = a; bool jump = !before.TryGetValue(v.ViewId, out var p); if (!jump) { float x = v.Position.x - p.x, y = v.Position.y - p.y, z = v.Position.z - p.z; jump = x * x + y * y + z * z > 25; } if (swapped || jump) v.Cut = 1; before[v.ViewId] = v.Position; now.Add(v); }
        }
        public int CopyViews(Span<RenderView> into) { int n = Math.Min(now.Count, into.Length); for (int i = 0; i < n; i++) into[i] = now[i]; return n; }
    }

    /// <summary>What the player has set on the sonar. GhostReject stays 0 and isn't offered until there are false echoes to reject.</summary>
    public static class SonarKnobs
    {
        static readonly float[] Ranges = { 0, 10, 15, 20, 30, 40, 60, 100 }; public static SonarSettings Start => new() { Gain = .5f, ColorGain = .5f, TimeVaryingGain = .5f, NoiseRejection = .3f, RangeM = 0, FrequencyKHz = 200, Stabilised = 1, AutoTune = 1 };
        /// <summary>One step deeper or shallower. The first step is automatic.</summary>
        public static SonarSettings Range(SonarSettings s, int by) { int at = 0; for (int i = 0; i < Ranges.Length; i++) if (Math.Abs(Ranges[i] - s.RangeM) < Math.Abs(Ranges[at] - s.RangeM)) at = i; s.RangeM = Ranges[Math.Clamp(at + by, 0, Ranges.Length - 1)]; return s; }
    }

    /// <summary>One adaptive trigger, in the controller's own ten zones. The four modes are the ones Microsoft's GameInput helper lists.</summary>
    public struct TriggerEffect : IEquatable<TriggerEffect>
    {
        public byte Mode, Start, Strength, Hz; public const byte Off = 0x05, Feedback = 0x21, Vibration = 0x26;
        public static TriggerEffect None => new() { Mode = Off };
        /// <summary>start 0..9, strength 0..8.</summary>
        public static TriggerEffect Resist(int start, int strength) => strength <= 0 ? None : new() { Mode = Feedback, Start = (byte)Math.Clamp(start, 0, 9), Strength = (byte)Math.Clamp(strength, 1, 8) };
        public static TriggerEffect Shake(int start, int strength, int hz) => strength <= 0 || hz <= 0 ? None : new() { Mode = Vibration, Start = (byte)Math.Clamp(start, 0, 9), Strength = (byte)Math.Clamp(strength, 1, 8), Hz = (byte)Math.Clamp(hz, 1, 255) };
        public bool Equals(TriggerEffect o) => Mode == o.Mode && Start == o.Start && Strength == o.Strength && Hz == o.Hz;
        public void Write(Span<byte> b)
        {
            b.Clear(); b[0] = Mode == 0 ? Off : Mode; if (b[0] == Off) return; int zones = 0; uint force = 0; for (int i = Start; i < 10; i++) { zones |= 1 << i; force |= (uint)((Strength - 1) & 7) << (3 * i); }
            b[1] = (byte)zones; b[2] = (byte)(zones >> 8); b[3] = (byte)force; b[4] = (byte)(force >> 8); b[5] = (byte)(force >> 16); b[6] = (byte)(force >> 24); if (Mode == Vibration) b[9] = Hz;
        }
    }

    /// <summary>The right trigger is the reel handle: heavier with the pull, and it ratchets when the drag gives line. The left is the thumb on the spool: it shivers harder and faster as loose line builds up, and stands firm while the spool is knotted. With the net in the hand the right trigger lifts it, and pushes back with the weight in the mesh.</summary>
    public sealed class TriggerFeel
    {
        public TriggerEffect Right { get; private set; } = TriggerEffect.None; public TriggerEffect Left { get; private set; } = TriggerEffect.None; float load, slip; int shown, coils, net;
        public void Clear() { load = slip = 0; shown = coils = net = 0; Right = Left = TriggerEffect.None; }
        public void Step(in TouchLevels t, in GearFeel gear, bool freeSpool, float dt)
        {
            load += (Math.Clamp(t.DragLoad, 0, 1.2f) - load) * Math.Min(1, dt / .06f); slip += (Math.Abs(t.DragRpm) - slip) * Math.Min(1, dt / .04f); if (t.DragRpm == 0 && slip < 2) slip = 0;
            float lift = 8 * NetFeel.Heavy(t.NetLoadN); if (!t.NetHeld || t.NetLoadN <= 0) net = 0; else if (lift > net + .75f || lift < net - .75f) net = (int)Math.Round(lift);
            // A step is only left once the load is well past it, or the trigger would chatter.
            float want = load * 8; if (want > shown + .75f || want < shown - .75f) shown = (int)Math.Round(want); shown = Math.Clamp(shown, 0, 8); float clicks = slip / 60 * gear.DragClicksPerTurn;
            Right = t.NetHeld ? TriggerEffect.Resist(1, net) : clicks > 3 ? TriggerEffect.Shake(2, Math.Max(2, shown / 2 + 1), Math.Min(60, 5 * (int)Math.Ceiling(clicks / 5))) : TriggerEffect.Resist(1, shown); float much = 7 * TouchReader.Much(t.LooseTurns); if (t.LooseTurns <= 0) coils = 0; else if (much > coils + .75f || much < coils - .75f) coils = (int)Math.Round(much);
            Left = t.TangleTurns > 0 ? TriggerEffect.Resist(0, 8) : coils > 0 ? TriggerEffect.Shake(1, 1 + coils, 15 + 5 * coils) : freeSpool ? TriggerEffect.Resist(3, 2) : TriggerEffect.None;
        }
    }
}
