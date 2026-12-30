using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Feel
{
    /// <summary>What the water did to the bait's picture and scent at a fish, read the moment the fish decided. Known is false when the record came later, because then nobody measured it.</summary>
    public struct WaterThere { public bool Known; public float Contrast, Scent; }

    public struct TraceRecord { public FishDiagnosticTrace Trace; public WaterThere Water; }
    public struct LurePoint { public double Time; public float3 Position; public float TensionN; }
    /// <summary>Where the landing net was. Fish = the one inside, 0xFFFFFFFF for none.</summary>
    public struct NetPoint { public double Time; public float3 Hoop; public quaternion Turn; public float LoadN; public uint Fish; }
    public struct FeltCue { public double Time; public CueKind Kind; public SubstrateId Substrate; public float Strength; }

    /// <summary>One cast, from letting the rig go until it is back. Only what was recorded is in here.</summary>
    public sealed class CastRecord
    {
        public uint Id; public double Start, End; public bool Over;
        public readonly List<TraceRecord> Traces = new(); public readonly List<LurePoint> Path = new(); public readonly List<FeltCue> Felt = new(); public readonly List<NetPoint> Net = new(); public float NetRadius;
        /// <summary>Fish records that were lost before anybody read them, or didn't fit. The replay says so.</summary>
        public int Lost; public float BottomDepth;
        /// <summary>Goes up with every change, so a screen knows when to draw again.</summary>
        public int Version;
        /// <summary>The net at a time. False when it wasn't in the hand then.</summary>
        public bool NetAt(double time, out NetPoint net)
        {
            net = default; int at = -1; for (int i = 0; i < Net.Count && Net[i].Time <= time + 1e-6; i++) at = i; if (at < 0 || time - Net[at].Time > .25) return false; net = Net[at]; return true;
        }
        public float Seconds => (float)(End - Start);
        public float3 LureAt(double time)
        {
            if (Path.Count == 0) return default; int lo = 0, hi = Path.Count - 1; if (time <= Path[0].Time) return Path[0].Position; if (time >= Path[hi].Time) return Path[hi].Position;
            while (hi - lo > 1) { int m = (lo + hi) / 2; if (Path[m].Time <= time) lo = m; else hi = m; } float k = (float)((time - Path[lo].Time) / Math.Max(1e-9, Path[hi].Time - Path[lo].Time)); float3 a = Path[lo].Position, b = Path[hi].Position; return new float3(a.x + (b.x - a.x) * k, a.y + (b.y - a.y) * k, a.z + (b.z - a.z) * k);
        }
    }

    /// <summary>
    /// Follows the local angler's casts and keeps the fish records that belong to them. The records are kept from the start, but nobody can ask for a cast that isn't over
    /// unless the game allows the live view: the bite must be felt, not read.
    /// </summary>
    public sealed class CastLog
    {
        const int MostTraces = 4096, MostPoints = 6000, Kept = 8; readonly List<CastRecord> done = new(); CastRecord now; double nextPoint, nextNet; uint inNet = uint.MaxValue;
        public void Clear() { done.Clear(); now = null; nextPoint = nextNet = 0; inNet = uint.MaxValue; }

        /// <summary>The newest finished cast. Null when there is none or the game is a tournament.</summary>
        public CastRecord Last(bool replayAllowed) => replayAllowed && done.Count > 0 ? done[^1] : null;
        /// <summary>back = 0 is the newest.</summary>
        public CastRecord Earlier(int back, bool replayAllowed) => replayAllowed && back >= 0 && back < done.Count ? done[done.Count - 1 - back] : null;
        /// <summary>The cast going on now. Null unless this is practice.</summary>
        public CastRecord Live(bool liveAllowed) => liveAllowed ? now : null;
        /// <summary>For the game's own use, such as clearing the replay from the screen. Says nothing about fish.</summary>
        public bool Fishing => now != null;

        /// <summary>60 times a second. The tackle says when a cast begins and ends, and numbers it. known is false when there is no lure at all.</summary>
        public void Lure(double time, bool known, in LureTelemetryState lure, float tensionN, float bottomDepth)
        {
            bool open = known && lure.CastOpen != 0; if (now != null && (!open || lure.CastId != now.Id)) { now.End = Math.Max(now.Start, time); now.Over = true; now.Version++; done.Add(now); if (done.Count > Kept) done.RemoveAt(0); now = null; }
            if (!open) return; if (now == null) { now = new CastRecord { Id = lure.CastId, Start = time }; nextPoint = time; } now.End = time; if (lure.InWater != 0) now.BottomDepth = Math.Max(now.BottomDepth, bottomDepth); if (time < nextPoint) return; nextPoint = time + .1; now.Path.Add(new LurePoint { Time = time, Position = lure.Position, TensionN = tensionN }); now.Version++;
            // A bait left on the bottom for an hour: every second point goes, and the path stays whole.
            if (now.Path.Count > MostPoints) { int k = 0; for (int i = 0; i < now.Path.Count; i += 2) now.Path[k++] = now.Path[i]; now.Path.RemoveRange(k, now.Path.Count - k); }
        }

        public void Feel(in Cue c) { if (now == null || c.Kind is CueKind.DragClick or CueKind.Grain or CueKind.LooseCoil or CueKind.TangleTurn or CueKind.HeadShake or CueKind.NetKick or CueKind.NetCreak || now.Felt.Count >= MostTraces) return; now.Felt.Add(new FeltCue { Time = c.Time, Kind = c.Kind, Substrate = c.Substrate, Strength = c.Strength }); }
        /// <summary>The net while it is in the hand, 60 times a second. Kept ten times a second, and at once when a fish goes in or out.</summary>
        public void Net(double time, in LandingNetState n, float3 hoop, quaternion turn, float radius)
        {
            if (now == null || time < nextNet && n.FishInside == inNet && time > nextNet - 1 || now.Net.Count >= MostPoints) return; nextNet = time + .1; inNet = n.FishInside; now.NetRadius = radius; now.Net.Add(new NetPoint { Time = time, Hoop = hoop, Turn = turn, LoadN = n.LoadN, Fish = n.FishInside }); now.Version++;
        }
        /// <summary>Records the stream dropped before this module read them.</summary>
        public void Missed(int n) { if (n > 0 && now != null) { now.Lost += n; now.Version++; } }

        /// <summary>Records may arrive after the cast is over, as they do from another player's PC. They still find their cast.</summary>
        public void Fish(in FishDiagnosticTrace t, in WaterThere water)
        {
            var c = Of(t); if (c == null) return; if (c.Traces.Count >= MostTraces) { c.Lost++; c.Version++; return; }
            int at = c.Traces.Count; while (at > 0 && c.Traces[at - 1].Trace.Time > t.Time) at--; c.Traces.Insert(at, new TraceRecord { Trace = t, Water = water }); c.Version++;
        }
        CastRecord Of(in FishDiagnosticTrace t)
        {
            if (Has(now, t)) return now; for (int i = done.Count - 1; i >= 0; i--) if (Has(done[i], t)) return done[i]; return null;
        }
        static bool Has(CastRecord c, in FishDiagnosticTrace t) => c != null && t.CastId == c.Id;
    }
}
