using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Leviathan.Feel
{
    /// <summary>Shows a sheet as part of a HUD. It fills whatever panel it is added to, so it hangs in the world wherever the HUD does.</summary>
    public class SheetView : VisualElement
    {
        protected readonly RecordedSheet Sheet = new(); readonly List<Label> labels = new();
        public SheetView(float w, float h) { style.width = w; style.height = h; generateVisualContent += Paint; }
        public static Color Rgba(uint c) => new((c >> 24) / 255f, (c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f);
        /// <summary>After drawing on Sheet: text becomes labels, because shapes and text can't be made in the same place.</summary>
        protected void Show()
        {
            for (int i = 0; i < Sheet.Texts.Count; i++)
            {
                if (i == labels.Count) { var n = new Label { pickingMode = PickingMode.Ignore, enableRichText = false }; var q = n.style; q.position = Position.Absolute; q.marginTop = q.marginBottom = q.marginLeft = q.marginRight = 0; q.paddingTop = q.paddingBottom = q.paddingLeft = q.paddingRight = 0; q.whiteSpace = WhiteSpace.NoWrap; q.overflow = Overflow.Hidden; q.textOverflow = TextOverflow.Ellipsis; labels.Add(n); Add(n); }
                var w = Sheet.Texts[i]; var l = labels[i]; var s = l.style; l.text = w.Text; s.display = DisplayStyle.Flex; s.left = w.At.x; s.top = w.At.y; s.width = w.Width; s.fontSize = w.Size; s.color = Rgba(w.Color); s.unityFontStyleAndWeight = w.Bold ? FontStyle.Bold : FontStyle.Normal; s.unityTextAlign = w.Align == 0 ? TextAnchor.UpperLeft : w.Align == 1 ? TextAnchor.UpperCenter : TextAnchor.UpperRight;
            }
            for (int i = Sheet.Texts.Count; i < labels.Count; i++) labels[i].style.display = DisplayStyle.None; MarkDirtyRepaint();
        }
        void Paint(MeshGenerationContext c)
        {
            var p = c.painter2D; p.lineCap = LineCap.Round; p.lineJoin = LineJoin.Round; Vector2 V(int i) => new(Sheet.Points[i].x, Sheet.Points[i].y);
            foreach (var s in Sheet.Shapes)
            {
                p.BeginPath(); if (s.Kind == 2) { p.fillColor = Rgba(s.Color); p.Arc(V(s.First), s.Width, 0, 360); p.Fill(); continue; } p.MoveTo(V(s.First)); for (int i = 1; i < s.Count; i++) p.LineTo(V(s.First + i));
                if (s.Kind == 1) { p.ClosePath(); p.fillColor = Rgba(s.Color); p.Fill(); } else { p.lineWidth = s.Width; p.strokeColor = Rgba(s.Color); p.Stroke(); }
            }
        }
    }

    public sealed class LineMeter : SheetView
    {
        public LineMeter() : base(LineMeterSheet.W, LineMeterSheet.H) { pickingMode = PickingMode.Ignore; style.backgroundColor = new Color(.055f, .085f, .105f, .58f); }
        public void Tick(LineTrace t) { bool on = FeelSettings.LineMeter; visible = on; if (!on) return; Sheet.Clear(); LineMeterSheet.Draw(Sheet, t); Show(); }
    }

    /// <summary>
    /// The replay after a cast. A short card appears by itself; the whole sheet only when the player opens it. While a cast is running it shows nothing of it, unless the game says this is practice.
    /// Mouse: click a fish, drag along the time line. Everything can also be called, for pads and hand controllers.
    /// </summary>
    public sealed class ReplayView : SheetView
    {
        readonly FeelModule module; readonly Label card; CastRecord shown, announced; CastStory story; int version = -1, selected; double time; bool dirty, playing; float cardEnd, nextLive; int back;
        public bool Open { get; private set; } public CastRecord Cast => Open ? shown : null; public double Time => time; public CastStory Story => story; public int Selected => selected;
        /// <summary>cardParent gets the short card. openHint names the button, such as "[F] Why?".</summary>
        public ReplayView(FeelModule m, VisualElement cardParent, string openHint) : base(ReplaySheet.W, ReplaySheet.H)
        {
            module = m; hint = openHint; style.position = Position.Absolute; style.left = (1920 - ReplaySheet.W) / 2; style.top = 170; style.backgroundColor = new Color(.05f, .08f, .10f, .90f); visible = false; card = new Label { pickingMode = PickingMode.Ignore, enableRichText = false }; var s = card.style; s.position = Position.Absolute; s.left = 460; s.right = 460; s.bottom = 176; s.fontSize = 20; s.color = Rgba(0xEDF5F7FF); s.unityTextAlign = TextAnchor.MiddleCenter; s.whiteSpace = WhiteSpace.Normal; card.visible = false; cardParent.Add(card);
            RegisterCallback<PointerDownEvent>(e => { this.CapturePointer(e.pointerId); Click(e.localPosition); }); RegisterCallback<PointerMoveEvent>(e => { if (this.HasPointerCapture(e.pointerId)) Drag(e.localPosition); }); RegisterCallback<PointerUpEvent>(e => this.ReleasePointer(e.pointerId));
        }
        readonly string hint;

        public void Toggle() { if (Open) Close(); else { back = 0; Open = Take(); visible = Open; card.visible = false; } }
        public void Close() { Open = false; visible = false; }
        public void Select(int by) { if (story == null || story.Fish.Count == 0) return; selected = Mathf.Clamp(selected + by, 0, story.Fish.Count - 1); if (story.Fish[selected].Steps.Count > 0) time = story.Fish[selected].Steps[^1].Time; playing = false; dirty = true; }
        public void Scrub(float seconds) { if (shown == null) return; playing = false; time = Math.Clamp(time + seconds, shown.Start, shown.End); dirty = true; }
        public void Play() { if (shown == null) return; playing = !playing; if (playing && time >= shown.End - .05) time = shown.Start; }
        /// <summary>Older casts, up to the eight that are kept.</summary>
        public void Older(int by) { int to = Math.Max(0, back + by); if (module.Casts.Earlier(to, module.ReplayAllowed) == null) return; back = to; shown = null; Take(); }

        bool Take()
        {
            var c = back == 0 ? module.Live ?? module.Replay : module.Casts.Earlier(back, module.ReplayAllowed); if (c == null) return false; if (c != shown) { shown = c; version = -1; selected = 0; time = c.End; playing = false; } return true;
        }
        void Click(Vector2 p) { foreach (var s in Sheet.Spots) if (p.x >= s.At.x && p.y >= s.At.y && p.x <= s.At.x + s.Size.x && p.y <= s.At.y + s.Size.y) { Select(s.Fish - selected); return; } Drag(p); }
        void Drag(Vector2 p) { if (shown != null && ReplaySheet.TimeAt(shown, new float2(p.x, p.y), out double t)) { time = t; playing = false; dirty = true; } }

        /// <summary>Once per frame.</summary>
        public void Tick()
        {
            float now = UnityEngine.Time.unscaledTime; var last = module.Replay;
            if (last == null) announced = null; else if (last != announced) { announced = last; if (last.Seconds > 3) { var s = CastStory.Tell(last, FeelSettings.Feet); card.text = (s.Fish.Count > 0 ? s.Summary + "\n" + s.Fish[0].Headline + "." : s.Summary) + "\n" + hint; card.visible = !Open; cardEnd = now + 7; } } if (card.visible && (now > cardEnd || last == null || module.Casts.Fishing)) card.visible = false;
            if (!Open) return; if (!Take()) { Close(); return; } if (playing) { time += UnityEngine.Time.unscaledDeltaTime; if (time >= shown.End) { time = shown.End; playing = false; } dirty = true; } else if (!shown.Over && now >= nextLive) { nextLive = now + .25f; time = shown.End; dirty = true; }
            if (version != shown.Version && (shown.Over || dirty)) { uint keep = story != null && selected < story.Fish.Count ? story.Fish[selected].FishId : 0; bool had = version >= 0; version = shown.Version; story = CastStory.Tell(shown, FeelSettings.Feet); if (had) { int i = story.Fish.FindIndex(f => f.FishId == keep); selected = Math.Max(0, i); } dirty = true; }
            if (!dirty) return; dirty = false; Sheet.Clear(); ReplaySheet.Draw(Sheet, shown, story, selected, time, FeelSettings.Feet); Show();
        }
    }

    /// <summary>The same cast drawn where it happened: the bait's path, where each fish was at each decision, a line from fish to bait in the colour of the sense, and the round window through which the chosen fish sees the world above.</summary>
    public sealed class ReplayWorld : MonoBehaviour
    {
        Material material; ReplayView view; readonly List<LineRenderer> lines = new(); int used; CastRecord cast; int version, selected; double time;
        /// <summary>Thickness in metres.</summary>
        public float Width = .025f;
        /// <summary>material: unlit, takes vertex colours, and has a mask class like every other material.</summary>
        public static ReplayWorld Create(ReplayView v, Material material, int layer) { var w = new GameObject("Replay in the world").AddComponent<ReplayWorld>(); w.gameObject.layer = layer; w.view = v; w.material = material; return w; }

        LineRenderer Next(int points, uint color, float width) { if (used == lines.Count) { var g = new GameObject("Line") { layer = gameObject.layer }; g.transform.SetParent(transform, false); var n = g.AddComponent<LineRenderer>(); n.sharedMaterial = material; n.useWorldSpace = true; n.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; n.numCapVertices = 2; lines.Add(n); } var l = lines[used++]; l.enabled = true; l.positionCount = points; l.startWidth = l.endWidth = width; l.startColor = l.endColor = SheetView.Rgba(color); return l; }
        void Ring(Vector3 at, float radius, uint color, float width) { const int N = 48; var l = Next(N + 1, color, width); for (int i = 0; i <= N; i++) { float a = i * 2 * Mathf.PI / N; l.SetPosition(i, at + new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius)); } }

        void LateUpdate()
        {
            var c = view?.Cast; if (c == cast && (c == null || c.Version == version && view.Selected == selected && view.Time == time)) return; cast = c; used = 0;
            if (c != null)
            {
                version = c.Version; selected = view.Selected; time = view.Time; if (c.Path.Count > 1) { var l = Next(c.Path.Count, 0xE8F4F8B0, Width * .6f); for (int i = 0; i < c.Path.Count; i++) l.SetPosition(i, c.Path[i].Position); } Ring(c.LureAt(time), .12f, 0xFFA040FF, Width);
                if (c.NetAt(time, out var net)) { const int N = 24; var l = Next(N + 1, ReplaySheet.Mesh, Width); for (int i = 0; i <= N; i++) { float a = i * 2 * Mathf.PI / N; l.SetPosition(i, Contracts.SpaceFormulas.Out(net.Hoop, net.Turn, new Unity.Mathematics.float3(c.NetRadius * Mathf.Cos(a), 0, c.NetRadius * Mathf.Sin(a)))); } }
                for (int k = 0; view.Story != null && k < view.Story.Fish.Count; k++)
                {
                    uint id = view.Story.Fish[k].FishId; bool on = k == selected; Vector3 before = default; bool any = false; TraceRecord? now = null; foreach (var r in c.Traces) { if (r.Trace.FishId != id) continue; Vector3 p = r.Trace.FishPosition; uint col = ReplaySheet.Color(r.Trace.Sense); if (!on) col = (col & ~0xFFu) | 0x60; Ring(p, on ? .18f : .1f, col, Width * (on ? 1 : .5f)); if (any) { var l = Next(2, on ? 0xEDF5F7A0 : 0xEDF5F740, Width * .5f); l.SetPosition(0, before); l.SetPosition(1, p); } before = p; any = true; if (r.Trace.Time <= time || now == null) now = r; }
                    if (!on || now == null) continue; var t = now.Value.Trace; var ray = Next(2, ReplaySheet.Color(t.Sense), Width); ray.SetPosition(0, t.FishPosition); ray.SetPosition(1, c.LureAt(t.Time));
                    float depth = -t.FishPosition.y; if (depth > .2f) Ring(new Vector3(t.FishPosition.x, 0, t.FishPosition.z), Window(depth), 0xBCE6F2C0, Width);
                }
            }
            for (int i = used; i < lines.Count; i++) lines[i].enabled = false;
        }
        /// <summary>Radius on the surface of the window through which an eye at this depth sees out. Beyond it the surface is a mirror.</summary>
        public static float Window(float depth) => depth / Mathf.Sqrt(Contracts.WaterFormulas.IoR * Contracts.WaterFormulas.IoR - 1);
    }

    /// <summary>The settings of this module as a box of its own, to be placed beside the pause menu.</summary>
    public sealed class FeelPanel : VisualElement
    {
        readonly FeelDevices devices; readonly Label pad; readonly List<(Button b, Func<string> t)> buttons = new();
        public FeelPanel(FeelDevices d)
        {
            devices = d; var s = style; s.width = 400; s.paddingLeft = s.paddingRight = 24; s.paddingTop = 20; s.paddingBottom = 22; s.backgroundColor = new Color(.05f, .08f, .1f, .82f); Words("FEEL", 26); pad = Words("", 16); pad.style.whiteSpace = WhiteSpace.Normal;
            Slide("Vibration", () => FeelSettings.Strength, v => FeelSettings.Strength = v); Slide("Rod-tip shake", () => FeelSettings.TipShake, v => FeelSettings.TipShake = v); Slide("Line and reel sounds", () => FeelSettings.Volume, v => FeelSettings.Volume = v);
            Switch("Trigger resistance", () => FeelSettings.Triggers, v => FeelSettings.Triggers = v); Switch("Line meter", () => FeelSettings.LineMeter, v => FeelSettings.LineMeter = v); Switch("Bluetooth fine vibration (experimental)", () => FeelSettings.BluetoothExperiment, v => FeelSettings.BluetoothExperiment = v); Switch("Feet in the replay", () => FeelSettings.Feet, v => FeelSettings.Feet = v);
        }
        Label Words(string t, float size) { var l = new Label(t); l.style.fontSize = size; l.style.color = SheetView.Rgba(0xEDF5F7FF); Add(l); return l; }
        void Slide(string t, Func<float> get, Action<float> set) { Words(t, 17); var s = new Slider(0, 1); s.SetValueWithoutNotify(get()); s.style.height = 28; s.RegisterValueChangedCallback(e => set(e.newValue)); Add(s); }
        void Switch(string t, Func<bool> get, Action<bool> set) { var b = new Button(() => set(!get())); b.style.fontSize = 17; b.style.height = 38; b.style.marginTop = 8; b.style.color = SheetView.Rgba(0xEDF5F7FF); b.style.backgroundColor = new Color(.13f, .22f, .26f, .78f); Add(b); buttons.Add((b, () => $"{t}: {(get() ? "on" : "off")}")); }
        public void Tick(bool show) { visible = show; if (!show) return; pad.text = devices.DualSense.Say(FeelSettings.BluetoothExperiment); foreach (var (b, t) in buttons) b.text = t(); }
    }
}
