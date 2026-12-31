using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.Tackle;
using Unity.Mathematics;

namespace Leviathan.Reef
{
    /// <summary>A sink that also keeps what this PC's own rods and fish post, so that friends' PCs can be told. What came from a friend goes around it, or it would be sent back and forth.</summary>
    public sealed class Outbox<T> : IEventSink<T> where T : unmanaged
    {
        readonly EventRing<T> ring; readonly List<T> waiting = new(); const int Most = 256;
        /// <summary>Somebody wants to hear. Alone in the water, nothing is kept.</summary>
        public bool Open;
        public Outbox(EventRing<T> ring) { this.ring = ring; }
        public void Post(in T e) { ring.Post(e); if (Open && waiting.Count < Most) waiting.Add(e); }
        public void Take(List<T> into) { into.Clear(); into.AddRange(waiting); waiting.Clear(); }
    }

    /// <summary>
    /// Every bait in the water that a fish of this PC can meet: those on its own rods, and those of friends, whose PCs tell about them some thirty times a second.
    /// Between two messages a friend's bait goes on as it was moving. When nothing comes any more, it counts as out of the water.
    /// </summary>
    public sealed class FriendLines : ITackleReadout
    {
        sealed class Far { public LureTelemetryState Lure; public RigDescriptor Rig; public double Heard, Said; }
        const double Ahead = 0.2, Lost = 1.5; // seconds
        readonly TackleModule own; readonly Func<double> clock; readonly Dictionary<uint, Far> far = new();
        public FriendLines(TackleModule own, Func<double> clock) { this.own = own; this.clock = clock; }

        /// <summary>A friend's rig gets a number that no rig here can have, so two PCs may count theirs alike.</summary>
        static uint Number(uint angler) => 0xF0000000u | angler;
        /// <summary>said is that PC's own clock. Older news than the last is dropped.</summary>
        public bool Tell(uint angler, in LureTelemetryState lure, in RigDescriptor rig, double said)
        {
            if (!math.isfinite(math.csum(lure.Position + lure.Velocity + rig.Reflectance) + rig.LengthM + rig.MassKg + rig.SinkerMassKg + rig.SilhouetteAreaM2 + lure.WobbleHz + lure.FlashIntensity) || math.lengthsq(lure.Velocity) > 1e4f) return false;
            if (!far.TryGetValue(angler, out var f)) far[angler] = f = new Far { Said = double.MinValue }; if (said <= f.Said) return false; f.Lure = lure; f.Rig = rig; f.Heard = clock(); f.Said = said; f.Lure.AnglerId = angler; f.Lure.RigId = f.Rig.RigId = Number(angler); return true;
        }
        public void Remove(uint angler) => far.Remove(angler); public void Clear() => far.Clear();
        public bool IsFar(uint angler) => far.ContainsKey(angler);
        LureTelemetryState Now(Far f)
        {
            var l = f.Lure; double t = clock(), old = t - f.Heard; if (old > Lost) { l.InWater = 0; l.Velocity = default; return l; } l.Time = t; l.Position += l.Velocity * (float)math.clamp(old, 0, Ahead); return l;
        }
        public bool TryGetLure(uint anglerId, out LureTelemetryState state) { if (own.TryGetLure(anglerId, out state)) return true; if (far.TryGetValue(anglerId, out var f)) { state = Now(f); return true; } return false; }
        public bool TryGetRig(uint rigId, out RigDescriptor rig) { if ((rigId & 0xF0000000u) == 0xF0000000u && far.TryGetValue(rigId & 0x0FFFFFFFu, out var f)) { rig = f.Rig; return true; } return own.TryGetRig(rigId, out rig); }
        public int CopyLures(Span<LureTelemetryState> into) { int n = own.CopyLures(into); foreach (var f in far.Values) { if (n >= into.Length) break; into[n++] = Now(f); } return n; }
    }
}
