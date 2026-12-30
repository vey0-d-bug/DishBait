using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Feel
{
    /// <summary>Something to draw flat shapes on: a panel in the HUD, a board in the world, or a file in a test. y grows downwards.</summary>
    public interface ISheet
    {
        void Line(ReadOnlySpan<float2> p, float width, uint rgba); void Area(ReadOnlySpan<float2> p, uint rgba); void Dot(float2 at, float radius, uint rgba);
        /// <summary>align: 0 left, 1 middle, 2 right. Longer than width is cut with dots.</summary>
        void Text(string s, float2 topLeft, float width, float size, uint rgba, bool bold = false, int align = 0);
        /// <summary>A place that chooses this fish when clicked.</summary>
        void Spot(int fish, float2 topLeft, float2 size);
    }

    /// <summary>A drawing kept as a list, so that text can become labels and shapes can be drawn later.</summary>
    public sealed class RecordedSheet : ISheet
    {
        public struct Shape { public int First, Count; public float Width; public uint Color; /** 0 line, 1 area, 2 dot. */ public byte Kind; }
        public struct Words { public string Text; public float2 At; public float Width, Size; public uint Color; public bool Bold; public int Align; }
        public readonly List<float2> Points = new(); public readonly List<Shape> Shapes = new(); public readonly List<Words> Texts = new(); public readonly List<(int Fish, float2 At, float2 Size)> Spots = new();
        public void Clear() { Points.Clear(); Shapes.Clear(); Texts.Clear(); Spots.Clear(); }
        void Add(ReadOnlySpan<float2> p, float w, uint c, byte k) { Shapes.Add(new Shape { First = Points.Count, Count = p.Length, Width = w, Color = c, Kind = k }); foreach (var q in p) Points.Add(q); }
        public void Line(ReadOnlySpan<float2> p, float width, uint rgba) => Add(p, width, rgba, 0); public void Area(ReadOnlySpan<float2> p, uint rgba) => Add(p, 0, rgba, 1); public void Dot(float2 at, float radius, uint rgba) { Points.Add(at); Shapes.Add(new Shape { First = Points.Count - 1, Count = 1, Width = radius, Color = rgba, Kind = 2 }); }
        public void Text(string s, float2 at, float width, float size, uint rgba, bool bold = false, int align = 0) => Texts.Add(new Words { Text = s, At = at, Width = width, Size = size, Color = rgba, Bold = bold, Align = align });
        public void Spot(int fish, float2 at, float2 size) => Spots.Add((fish, at, size));
    }

    /// <summary>Draws a cast: the bait's way through the water with every fish that dealt with it, their stories, and a time line of what the hand felt.</summary>
    public static class ReplaySheet
    {
        public const float W = 1240, H = 680; const uint Ink = 0xEDF5F7FF, Dim = 0xB2C7CFFF, Faint = 0x6F8791FF, Amber = 0xFFA040FF, Bed = 0x4A3E2EFF, Sea = 0x0D2B38C0; public const uint Mesh = 0x9BE8C8FF;
        public static uint Color(SenseChannel s) => s switch { SenseChannel.Sight => 0xFFD75EFF, SenseChannel.LateralLine => 0x5EC8FFFF, SenseChannel.Hearing => 0xC79BFFFF, SenseChannel.Smell => 0x7FE08AFF, SenseChannel.Taste => 0xFF9AA8FF, SenseChannel.Touch => 0xFF8A4CFF, _ => 0xB2C7CFFF };
        public static string Felt(in FeltCue c) => c.Kind switch { CueKind.Bite => "tug", CueKind.SlackDrop => "line went slack", CueKind.WeedPop => "tore free of weed", CueKind.Tangle => "line knotted on the spool", CueKind.TangleFree => "the spool came free", CueKind.NetWater => "net into the water", CueKind.NetHull => "net against the hull", _ => c.Substrate == SubstrateId.ArtificialReef ? "knock on steel" : "knock on " + c.Substrate.ToString().ToLowerInvariant() };

        /// <summary>selected = place in the story's list. time = where the player looks at, in simulation seconds.</summary>
        public static void Draw(ISheet s, CastRecord c, CastStory story, int selected, double time, bool feet)
        {
            s.Text(story.Title, new float2(28, 18), 800, 30, Ink, true); s.Text(story.Summary, new float2(28, 58), W - 56, 18, Dim); selected = Math.Clamp(selected, 0, Math.Max(0, story.Fish.Count - 1));
            Map(s, c, story, selected, time, feet, new float2(28, 96), new float2(640, 400)); List(s, story, selected, new float2(696, 96)); Times(s, c, story, selected, time, new float2(28, 540), new float2(W - 56, 104));
        }

        static void Box(ISheet s, float2 at, float2 size, uint c) { Span<float2> p = stackalloc float2[] { at, new(at.x + size.x, at.y), new(at.x + size.x, at.y + size.y), new(at.x, at.y + size.y) }; s.Area(p, c); }
        static void Seg(ISheet s, float2 a, float2 b, float w, uint c) { Span<float2> p = stackalloc float2[] { a, b }; s.Line(p, w, c); }

        /// <summary>
        /// Seen from the side: left to right along the direction in which most happened, down is depth. The large picture is where the chosen fish was, both ways to the same scale,
        /// so a distance on the sheet is a distance in the water. The small one is the whole cast.
        /// </summary>
        static void Map(ISheet s, CastRecord c, CastStory story, int selected, double time, bool feet, float2 at, float2 size)
        {
            Box(s, at, size, Sea); if (c.Path.Count == 0) return; float mx = 0, mz = 0; int n = 0; void Sum(float3 p) { mx += p.x; mz += p.z; n++; } foreach (var p in c.Path) Sum(p.Position); foreach (var r in c.Traces) Sum(r.Trace.FishPosition); mx /= n; mz /= n;
            float xx = 0, xz = 0, zz = 0; void Spread(float3 p) { float x = p.x - mx, z = p.z - mz; xx += x * x; xz += x * z; zz += z * z; } foreach (var p in c.Path) Spread(p.Position); foreach (var r in c.Traces) Spread(r.Trace.FishPosition); float turn = .5f * (float)Math.Atan2(2 * xz, xx - zz), dx = (float)Math.Cos(turn), dz = (float)Math.Sin(turn);
            float2 Flat(float3 p) => new((p.x - mx) * dx + (p.z - mz) * dz, p.y); var whole = new Frame(); foreach (var p in c.Path) whole.Fit(Flat(p.Position)); foreach (var r in c.Traces) whole.Fit(Flat(r.Trace.FishPosition)); if (c.BottomDepth > 0) whole.Fit(new float2(whole.Lo.x, -c.BottomDepth));
            var near = new Frame(); bool fish = story.Fish.Count > 0; if (fish) foreach (var r in c.Traces) if (r.Trace.FishId == story.Fish[selected].FishId) { near.Fit(Flat(r.Trace.FishPosition)); near.Fit(Flat(c.LureAt(r.Trace.Time))); } if (fish) foreach (var q in c.Net) if (q.Fish == story.Fish[selected].FishId) near.Fit(Flat(q.Hoop)); if (fish) near.Place(at, size, 40, 3); else { near = whole; near.Place(at, size, 40, 3); }
            if (c.BottomDepth > 0) near.KeepBottomLow(c.BottomDepth, 44); Ground(s, near, c.BottomDepth); if (near.At(new float2(0, 0)).y is var top && top > at.y + 22 && top < at.y + size.y) s.Text("Surface", new float2(at.x + 10, top - 20), 100, 14, Dim); if (c.BottomDepth > 0 && near.At(new float2(0, -c.BottomDepth)).y is var low && low < at.y + size.y - 20) s.Text($"Bottom, {CastStory.Metres(c.BottomDepth, feet)}", new float2(at.x + 10, low + 6), 220, 14, Ink);
            float unit = Nice(size.x * .25f / near.Scale, feet), wide = unit * near.Scale; Seg(s, new float2(at.x + size.x - 14 - wide, at.y + size.y - 10), new float2(at.x + size.x - 14, at.y + size.y - 10), 2, Ink); s.Text(CastStory.Metres(unit, feet), new float2(at.x + size.x - 134, at.y + size.y - 30), 120, 14, Ink, false, 2);
            Way(s, c, near, Flat, 2); Net(s, c, near, Flat, time);

            for (int k = story.Fish.Count - 1; k >= 0; k--)
            {
                var f = story.Fish[k]; bool on = k == selected, any = false; float2 before = default, end = default; bool shows = false; uint fade = on ? 0xFFu : 0x70u;
                foreach (var r in c.Traces)
                {
                    if (r.Trace.FishId != f.FishId) continue; float2 p = near.At(Flat(r.Trace.FishPosition)); if (any) near.Seg(s, before, p, on ? 2.5f : 1.2f, (Ink & ~0xFFu) | fade); before = p; any = true; if (!near.Holds(p)) continue; end = p; shows = true; uint col = (Color(r.Trace.Sense) & ~0xFFu) | fade;
                    if (on) near.Seg(s, p, near.At(Flat(c.LureAt(r.Trace.Time))), 1.2f, (col & ~0xFFu) | 0x80); s.Dot(p, on ? 7 : 4, col);
                }
                if (shows) s.Text((k + 1).ToString(), new float2(end.x - 30, Math.Max(at.y, end.y - 30)), 60, on ? 18 : 14, on ? Ink : Dim, on, 1);
            }
            Bait(s, near, Flat(c.LureAt(time)), 5); float2 bait = near.At(Flat(c.LureAt(time))); if (near.Holds(bait) && bait.y < at.y + size.y - 24) s.Text("Bait", new float2(bait.x - 60, bait.y + 8), 120, 14, Amber, true, 1);
            if (!fish) return; float2 small = new(150, 110), corner = new(at.x + size.x - 158, at.y + 8); Box(s, corner, small, 0x081A23FF); var all = whole; all.Place(corner, small, 10, 3); Ground(s, all, c.BottomDepth); Way(s, c, all, Flat, 1.2f); Bait(s, all, Flat(c.LureAt(time)), 3); s.Text("Whole cast", new float2(corner.x, corner.y + 112), 150, 13, Dim, false, 2);
        }

        /// <summary>A piece of the water and the place on the sheet that shows it.</summary>
        struct Frame
        {
            bool some; public float2 Lo, Hi, Corner, Size; float2 mid; public float Scale;
            public void Fit(float2 p) { Lo = some ? new float2(Math.Min(Lo.x, p.x), Math.Min(Lo.y, p.y)) : p; Hi = some ? new float2(Math.Max(Hi.x, p.x), Math.Max(Hi.y, p.y)) : p; some = true; }
            public void Place(float2 corner, float2 size, float room, float least) { Corner = corner; Size = size; Scale = Math.Min((size.x - 2 * room) / Math.Max(least, Hi.x - Lo.x), (size.y - 2 * room) / Math.Max(least * .6f, Hi.y - Lo.y)); mid = new float2((Lo.x + Hi.x) / 2, (Lo.y + Hi.y) / 2); }
            /// <summary>Below the bottom there is nothing to see, so it gets a strip and the water gets the rest.</summary>
            public void KeepBottomLow(float depth, float strip) { float over = Corner.y + Size.y - strip - At(new float2(0, -depth)).y; if (over > 0) mid.y += over / Scale; }
            public readonly float2 At(float2 p) => new(Corner.x + Size.x / 2 + (p.x - mid.x) * Scale, Corner.y + Size.y / 2 - (p.y - mid.y) * Scale);
            public readonly bool Holds(float2 p) => p.x >= Corner.x && p.y >= Corner.y && p.x <= Corner.x + Size.x && p.y <= Corner.y + Size.y;
            /// <summary>Only the part of a line that lies inside.</summary>
            public readonly void Seg(ISheet s, float2 a, float2 b, float w, uint c)
            {
                float t0 = 0, t1 = 1, dx = b.x - a.x, dy = b.y - a.y; bool Cut(float d, float room) { if (d == 0) return room >= 0; float t = room / d; if (d < 0) { if (t > t1) return false; t0 = Math.Max(t0, t); } else { if (t < t0) return false; t1 = Math.Min(t1, t); } return true; }
                if (Cut(-dx, a.x - Corner.x) && Cut(dx, Corner.x + Size.x - a.x) && Cut(-dy, a.y - Corner.y) && Cut(dy, Corner.y + Size.y - a.y)) ReplaySheet.Seg(s, new float2(a.x + dx * t0, a.y + dy * t0), new float2(a.x + dx * t1, a.y + dy * t1), w, c);
            }
        }
        static void Ground(ISheet s, in Frame f, float depth)
        {
            float right = f.Corner.x + f.Size.x, end = f.Corner.y + f.Size.y, bed = Math.Max(f.Corner.y, f.At(new float2(0, -depth)).y), top = f.At(new float2(0, 0)).y; if (depth > 0 && bed < end) Box(s, new float2(f.Corner.x, bed), new float2(f.Size.x, end - bed), Bed); if (top > f.Corner.y && top < end) Seg(s, new float2(f.Corner.x, top), new float2(right, top), 2, 0xBCE6F2A0);
        }
        static void Way(ISheet s, CastRecord c, in Frame f, Func<float3, float2> flat, float w)
        {
            // Points closer than two pixels are left out: an hour of drifting has thousands.
            float2 from = f.At(flat(c.Path[0].Position)); for (int i = 1; i < c.Path.Count; i++) { float2 to = f.At(flat(c.Path[i].Position)); if (Math.Abs(to.x - from.x) + Math.Abs(to.y - from.y) < 2 && i < c.Path.Count - 1) continue; f.Seg(s, from, to, w, 0xE8F4F8B0); from = to; }
        }
        /// <summary>The hoop, drawn from the side as it was turned at that moment, and the way it went.</summary>
        static void Net(ISheet s, CastRecord c, in Frame f, Func<float3, float2> flat, double time)
        {
            for (int i = 1; i < c.Net.Count; i++) if (c.Net[i].Time - c.Net[i - 1].Time < .25) f.Seg(s, f.At(flat(c.Net[i - 1].Hoop)), f.At(flat(c.Net[i].Hoop)), 1.2f, (Mesh & ~0xFFu) | 0x50); if (!c.NetAt(time, out var n)) return;
            float2 from = default; for (int i = 0; i <= 20; i++) { float a = i * (float)Math.PI / 10; float2 to = f.At(flat(SpaceFormulas.Out(n.Hoop, n.Turn, new float3(c.NetRadius * (float)Math.Cos(a), 0, c.NetRadius * (float)Math.Sin(a))))); if (i > 0) f.Seg(s, from, to, 2, Mesh); from = to; }
        }
        static void Bait(ISheet s, in Frame f, float2 flat, float r) { float2 p = f.At(flat); if (!f.Holds(p)) return; s.Dot(p, r + 2, 0x0D2B38FF); s.Dot(p, r, Amber); }
        static float Nice(float metres, bool feet) { float k = feet ? 3.28084f : 1, v = metres * k, p = (float)Math.Pow(10, Math.Floor(Math.Log10(Math.Max(.01f, v)))), m = v / p; return (m >= 5 ? 5 : m >= 2 ? 2 : 1) * p / k; }

        static void List(ISheet s, CastStory story, int selected, float2 at)
        {
            const float Wide = W - 696 - 28; float y = at.y; if (story.Fish.Count == 0) { s.Text("No fish record belongs to this cast.", at, Wide, 18, Dim); return; }
            int first = Math.Clamp(selected - 1, 0, Math.Max(0, story.Fish.Count - 5)), last = Math.Min(story.Fish.Count, first + 5); if (first > 0) { s.Text($"{first} more above", new float2(at.x, y), Wide, 14, Faint); y += 20; }
            for (int i = first; i < last; i++)
            {
                var f = story.Fish[i]; bool on = i == selected; float start = y; if (on) Box(s, new float2(at.x - 8, y - 4), new float2(Wide + 8, 2), Amber); s.Text($"{i + 1}  {f.Headline}", new float2(at.x, y), Wide, 17, on ? Ink : Dim, on); s.Spot(i, new float2(at.x, y - 2), new float2(Wide, 26)); y += 27; if (!on) continue;
                int skip = Math.Max(0, f.Steps.Count - 5); if (skip > 0) { s.Text($"{skip} earlier steps", new float2(at.x + 24, y), Wide - 24, 14, Faint); y += 22; }
                for (int k = skip; k < f.Steps.Count; k++) { var q = f.Steps[k]; s.Dot(new float2(at.x + 10, y + 10), 4, Color(q.Sense)); s.Text(q.Text, new float2(at.x + 24, y), Wide - 24, 15, Dim); y += 22; if (q.Share >= 0) { Bar(s, new float2(at.x + 24, y + 1), 240, q.Share, Color(q.Sense)); y += 13; } }
                if (f.Try != "") { s.Text(f.Try + ".", new float2(at.x + 24, y), Wide - 24, 15, Amber); y += 24; } y += 6;
            }
            if (last < story.Fish.Count) s.Text($"{story.Fish.Count - last} more below", new float2(at.x, y), Wide, 14, Faint);
        }
        /// <summary>How strong the signal was. The tick is what the fish needed; the bar's end is twice that.</summary>
        static void Bar(ISheet s, float2 at, float w, float share, uint c) { Box(s, at, new float2(w, 6), 0x6F879160); Box(s, at, new float2(w * Math.Clamp(share / 2, 0, 1), 6), c); Box(s, new float2(at.x + w / 2 - 1, at.y - 3), new float2(2, 12), Ink); }

        static void Times(ISheet s, CastRecord c, CastStory story, int selected, double time, float2 at, float2 size)
        {
            Box(s, at, size, 0x0D1B22B0); float X(double t) => at.x + (float)((t - c.Start) / Math.Max(.1, c.End - c.Start)) * size.x; float most = 5; foreach (var p in c.Path) most = Math.Max(most, p.TensionN); var pull = new float2[c.Path.Count]; for (int i = 0; i < pull.Length; i++) pull[i] = new float2(X(c.Path[i].Time), at.y + size.y - 6 - c.Path[i].TensionN / most * (size.y - 50)); if (pull.Length > 1) s.Line(pull, 1.6f, 0x9FC4D0FF);
            s.Text($"Pull on the line, up to {most:0} N", new float2(at.x + 8, at.y + 4), 260, 14, Dim); FeltCue? near = null; foreach (var f in c.Felt) { float x = X(f.Time); bool take = f.Kind is CueKind.Bite or CueKind.SlackDrop; Seg(s, new float2(x, at.y + size.y), new float2(x, at.y + size.y - 6 - 22 * f.Strength), take ? 2.5f : 1, take ? Amber : 0x9FC4D080); if (Math.Abs(f.Time - time) < c.Seconds * .006 + .1 && (near == null || f.Strength > near.Value.Strength)) near = f; }
            for (int i = 1; i < c.Net.Count; i++) if (c.Net[i].Time - c.Net[i - 1].Time < .25) { bool full = c.Net[i - 1].Fish != uint.MaxValue; Seg(s, new float2(X(c.Net[i - 1].Time), at.y + 46), new float2(X(c.Net[i].Time), at.y + 46), full ? 6 : 2, full ? Amber : Mesh); }
            foreach (var r in c.Traces) if (story.Fish.Count > 0 && r.Trace.FishId == story.Fish[selected].FishId) s.Dot(new float2(X(r.Trace.Time), at.y + 32), 5, Color(r.Trace.Sense)); float now = X(Math.Clamp(time, c.Start, c.End)); Seg(s, new float2(now, at.y), new float2(now, at.y + size.y), 2, Ink); bool netted = c.NetAt(time, out var net); string say = $"{time - c.Start:0.0} s" + (near != null && !(netted && net.Fish != uint.MaxValue) ? $"  You felt: {Felt(near.Value)}" : netted ? (net.Fish != uint.MaxValue ? "  Net: fish inside" : "  Net in the hand") + (net.LoadN >= .5f ? $", {net.LoadN:0} N" : "") : ""); bool left = now > at.x + size.x - 280; s.Text(say, new float2(left ? now - 268 : now + 8, at.y + 4), 260, 14, Ink, true, left ? 2 : 0);
            float key = at.x; foreach (var q in new[] { SenseChannel.Sight, SenseChannel.LateralLine, SenseChannel.Hearing, SenseChannel.Smell, SenseChannel.Taste, SenseChannel.Touch }) { s.Dot(new float2(key + 6, at.y - 16), 5, Color(q)); s.Text(CastStory.Name(q), new float2(key + 17, at.y - 25), 90, 14, Dim); key += 98; }
            Seg(s, new float2(at.x + 680, at.y - 22), new float2(at.x + 680, at.y - 10), 2, Ink); s.Text("On a bar: what this fish needs", new float2(at.x + 690, at.y - 25), 300, 14, Dim);
        }
        /// <summary>The time under a point of the time line, for a click. False outside it.</summary>
        public static bool TimeAt(CastRecord c, float2 p, out double time) { float k = (p.x - 28) / (W - 56); time = c.Start + Math.Clamp(k, 0, 1) * (c.End - c.Start); return p.y > 535 && p.y < 650 && k > -.02f && k < 1.02f; }
    }

    /// <summary>The optional line meter: four seconds of pull, with a mark for each thing felt.</summary>
    public static class LineMeterSheet
    {
        public const float W = 300, H = 96;
        public static void Draw(ISheet s, LineTrace t)
        {
            Span<float2> area = stackalloc float2[LineTrace.Length * 2], mark = stackalloc float2[2]; float X(int age) => W - 4 - age * (W - 8) / (LineTrace.Length - 1f); float Y(float n) => H - 6 - Math.Clamp(n / t.FullScale, 0, 1) * (H - 34);
            for (int i = 0; i < LineTrace.Length; i++) { t.Get(i, out float lo, out float hi, out var cue, out float k); area[i] = new float2(X(i), Y(hi) - .8f); area[LineTrace.Length * 2 - 1 - i] = new float2(X(i), Y(lo) + .8f); if (cue != null) { bool take = cue is CueKind.Bite or CueKind.SlackDrop or CueKind.LooseCoil or CueKind.Tangle; mark[0] = new(X(i), H - 4); mark[1] = new(X(i), H - 8 - 30 * k); s.Line(mark, 2, take ? 0xFFA040FFu : 0x7FD0E0C0u); } }
            s.Area(area, 0xDCEFF4FF); s.Text($"Line  {t.FullScale:0} N", new float2(8, 4), 140, 14, 0xB2C7CFFF); if (t.NetFish || t.NetN >= .5f) s.Text((t.NetFish ? "In the net" : "Partly in the net") + (t.NetN >= .5f ? $": {t.NetN:0} N" : ""), new float2(110, 4), W - 118, 14, 0xFFA040FF, true, 2); else if (t.Tangle > 0 || t.Loose >= .5f) s.Text(t.Tangle > 0 ? $"Knotted: {t.Tangle:0.0} turns" : $"Loose on the spool: {t.Loose:0.0} turns", new float2(110, 4), W - 118, 14, 0xFFA040FF, true, 2);
        }
    }
}
