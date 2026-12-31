using Leviathan.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Leviathan.Client
{
    /// <summary>
    /// A measuring board seen from above: inch marks, the fish as a silhouette with its snout at zero, and a line at the smallest length that may be kept. The numbers come from FishRuler, and nothing is decided here.
    /// </summary>
    public sealed class FishTape : VisualElement
    {
        public const float Wide = 580, High = 112, Left = 14, Bar = 74; static readonly Color Ink = new(.93f, .96f, .97f), Good = new(.30f, .82f, .86f), Bad = new(1f, .62f, .20f);
        readonly Label[] number = new Label[13]; readonly Label least, reads; float inches, min; bool ok, flat;
        public FishTape()
        {
            pickingMode = PickingMode.Ignore; style.width = Wide; style.height = High; style.marginTop = 8; generateVisualContent += Draw; for (int i = 0; i < number.Length; i++) number[i] = Word(15, 60, FontStyle.Normal); least = Word(15, 160, FontStyle.Bold); reads = Word(22, 160, FontStyle.Bold);
        }
        Label Word(float size, float wide, FontStyle f) { var l = new Label { pickingMode = PickingMode.Ignore }; var s = l.style; s.position = Position.Absolute; s.width = wide; s.fontSize = size; s.unityFontStyleAndWeight = f; s.unityTextAlign = TextAnchor.MiddleCenter; s.color = Ink; s.marginLeft = s.marginRight = s.marginTop = s.marginBottom = 0; s.paddingLeft = s.paddingRight = s.paddingTop = s.paddingBottom = 0; Add(l); return l; }
        /// <summary>The board is 24 inches long, or as many more feet as the fish needs.</summary>
        public static float BoardFor(float inches) => Mathf.Max(24, Mathf.Ceil((inches + 1) / 12) * 12);
        float X(float inch) => Left + inch / BoardFor(inches) * (Wide - 2 * Left);
        public void Lay(float metres, float minInches, bool keep, bool wideBody)
        {
            inches = FishRuler.Inches(metres); min = minInches; ok = keep; flat = wideBody; float board = BoardFor(inches), step = board > 36 ? 12 : 6; for (int i = 0; i < number.Length; i++) { float at = i * step; bool on = at <= board; number[i].style.display = on ? DisplayStyle.Flex : DisplayStyle.None; if (on) { number[i].text = $"{at:0}"; number[i].style.left = X(at) - 30; number[i].style.top = Bar + 18; } }
            least.style.display = min > 0 ? DisplayStyle.Flex : DisplayStyle.None; least.text = $"min {FishRuler.TextOfInches(min)}"; least.style.color = ok || inches >= min ? Good : Bad; least.style.left = Mathf.Clamp(X(min) - 80, 0, Wide - 160); least.style.top = 0;
            // The length stands behind the tail, or on the fish where there is no room.
            reads.text = FishRuler.Text(metres); bool room = X(inches) + 130 < Wide && !(min > inches && X(min) - X(inches) < 130); reads.style.left = room ? X(inches) + 2 : X(inches * .45f) - 80; reads.style.top = 32; reads.style.color = room ? Ink : new Color(.05f, .08f, .10f); MarkDirtyRepaint();
        }
        void Draw(MeshGenerationContext c) => Paint(c.painter2D);
        void Paint(Painter2D p)
        {
            float board = BoardFor(inches), end = X(inches), h = Mathf.Clamp((end - Left) * (flat ? .22f : .15f), 9, 26), y = 46, len = end - Left; p.lineCap = LineCap.Butt;
            p.fillColor = new Color(.86f, .80f, .62f, .95f); p.BeginPath(); p.MoveTo(new Vector2(0, Bar)); p.LineTo(new Vector2(Wide, Bar)); p.LineTo(new Vector2(Wide, Bar + 16)); p.LineTo(new Vector2(0, Bar + 16)); p.ClosePath(); p.Fill();
            for (int i = 0; i <= board; i++) { p.strokeColor = new Color(.10f, .09f, .06f); p.lineWidth = i % 6 == 0 ? 2.2f : 1.2f; p.BeginPath(); p.MoveTo(new Vector2(X(i), Bar)); p.LineTo(new Vector2(X(i), Bar + (i % 6 == 0 ? 16 : i % 3 == 0 ? 11 : 7))); p.Stroke(); }
            Vector2 P(float along, float up) => new(Left + len * along, y - h * up);
            p.fillColor = ok ? new Color(.74f, .88f, .92f, .95f) : new Color(.90f, .74f, .52f, .95f); p.BeginPath(); p.MoveTo(P(0, 0)); p.BezierCurveTo(P(.10f, .85f), P(.28f, 1.05f), P(.45f, .95f)); p.BezierCurveTo(P(.62f, .85f), P(.76f, .30f), P(.86f, .20f)); p.LineTo(P(1, .72f)); p.LineTo(P(1, -.72f)); p.LineTo(P(.86f, -.20f)); p.BezierCurveTo(P(.76f, -.30f), P(.62f, -.85f), P(.45f, -.95f)); p.BezierCurveTo(P(.28f, -1.05f), P(.10f, -.85f), P(0, 0)); p.ClosePath(); p.Fill();
            p.fillColor = new Color(.05f, .08f, .10f); p.BeginPath(); p.Arc(P(.075f, .18f), 2.4f, 0, 360); p.Fill();
            p.strokeColor = new Color(.93f, .96f, .97f, .75f); p.lineWidth = 1.4f; p.BeginPath(); p.MoveTo(new Vector2(end, y - h)); p.LineTo(new Vector2(end, Bar + 16)); p.Stroke(); if (min <= 0) return;
            p.strokeColor = inches >= min ? Good : Bad; p.lineWidth = 3; p.BeginPath(); p.MoveTo(new Vector2(X(min), 20)); p.LineTo(new Vector2(X(min), Bar + 16)); p.Stroke();
        }
    }
}
