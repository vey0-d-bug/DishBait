using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Leviathan.Client;
using Leviathan.Contracts;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Tests
{
    /// <summary>What keeps a headset possible: docs/VR.md. The rules are checked in the source, because nothing on a monitor looks wrong when one is broken.</summary>
    public class ViewTests
    {
        static readonly (string What, string Pattern, string[] Allowed)[] Rules =
        {
            ("asks for Camera.main instead of Views", @"\bCamera\.main\b", new string[0]),
            ("measures the window; use the size of a view", @"\bScreen\.(width|height)\b", new[] { "App.cs", "MenuTest.cs" }),
            ("turns a place in the window into the world, or back; use ViewFormulas", @"\b(WorldToScreenPoint|WorldToViewportPoint|ScreenPointToRay|ViewportPointToRay|ScreenToWorldPoint)\b", new string[0]),
            ("reads a device; read the player's controls", @"\b(Keyboard|Mouse|Gamepad|Pointer)\.current\b", new[] { "PlayerRig.cs", "PlayerControls.cs", "MenuTest.cs", "MotionTest.cs" }),
        };

        public static IEnumerable<string> Broken(IEnumerable<(string File, string Text)> files) =>
            from f in files from r in Rules where !r.Allowed.Contains(f.File) let code = Regex.Replace(f.Text, @"//[^\n]*", "") where Regex.IsMatch(code, r.Pattern) select $"{f.File} {r.What}";

        [Test] public void ClientCodeAsksTheViewsAndTheControls()
        {
            string dir = Path.Combine(Application.dataPath, "_Project/Scripts/Client"); var files = Directory.GetFiles(dir, "*.cs").Select(f => (Path.GetFileName(f), File.ReadAllText(f))).ToArray();
            Assert.That(files.Length, Is.GreaterThan(10)); Assert.That(Broken(files), Is.Empty);
        }
        [Test] public void TheRuleCheckCanFail()
        {
            Assert.That(Broken(new[] { ("New.cs", "var c = Camera.main;"), ("New.cs", "int w = Screen.width;"), ("New.cs", "if (Mouse.current != null)") }).Count(), Is.EqualTo(3));
            Assert.That(Broken(new[] { ("New.cs", "// not Camera.main\nvar v = Views.TryCover(out _);") }), Is.Empty);
        }

        [Test] public void SidesOfAMonitorViewMatchUnitysOwn()
        {
            var go = new GameObject("view test"); var rt = new RenderTexture(2560, 1440, 0);
            try
            {
                var c = go.AddComponent<Camera>(); c.targetTexture = rt; c.nearClipPlane = .035f; c.farClipPlane = 14000; c.fieldOfView = 62; go.transform.SetPositionAndRotation(new Vector3(12, 3, -40), Quaternion.Euler(17, 211, 4));
                var ours = new Plane[6]; Views.Sides(Views.Of(c), ours); var unity = GeometryUtility.CalculateFrustumPlanes(c); var rng = new System.Random(5); int seen = 0;
                for (int i = 0; i < 5; i++) { Assert.That(Vector3.Dot(ours[i].normal, unity[i].normal), Is.GreaterThan(.99999f), $"side {i}"); Assert.That(ours[i].distance, Is.EqualTo(unity[i].distance).Within(.005f), $"side {i}"); }
                for (int i = 0; i < 4000; i++) { var b = new Bounds(go.transform.position + new Vector3((float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f, (float)rng.NextDouble() - .5f) * 120, Vector3.one * 2); bool a = GeometryUtility.TestPlanesAABB(ours, b), u = GeometryUtility.TestPlanesAABB(unity, b); Assert.That(a, Is.EqualTo(u), b.ToString()); if (a) seen++; }
                Assert.That(seen, Is.InRange(200, 3800));
            }
            finally { UnityEngine.Object.DestroyImmediate(go); rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
        }

        sealed class Headset : IViewSource
        {
            static Quaternion About(float x, float y, float deg) { float h = deg * Mathf.Deg2Rad / 2; return new Quaternion(x * Mathf.Sin(h), y * Mathf.Sin(h), 0, Mathf.Cos(h)); }
            public readonly Quaternion Turn = About(0, 1, 73) * About(1, 0, -12);
            public int CopyViews(Span<RenderView> into)
            {
                for (int e = 0; e < 2; e++) into[e] = new RenderView { ViewId = (uint)(1 + e), Kind = e == 0 ? ViewKind.LeftEye : ViewKind.RightEye, Position = new Vector3(4, 1.6f, 9) + Turn * new Vector3(e == 0 ? -.032f : .032f, 0, 0), Rotation = Turn, TanLeft = e == 0 ? -1.3f : -.9f, TanRight = e == 0 ? .9f : 1.3f, TanUp = 1, TanDown = -1.2f, NearPlane = .035f, Width = 2160, Height = 2160 };
                return 2;
            }
        }
        [Test] public void NothingEitherEyeSeesIsHidden()
        {
            var h = new Headset(); Views.Source = h;
            try
            {
                Assert.That(Views.TryCover(out var cover)); var all = new Plane[6]; Views.Sides(cover, all); var eyes = new RenderView[2]; h.CopyViews(eyes); var one = new Plane[6]; int seen = 0; var rng = new System.Random(8);
                bool In(Plane[] s, Vector3 p) => s.All(x => x.GetDistanceToPoint(p) >= -1e-4f);
                foreach (var e in eyes) { Views.Sides(e, one); for (int i = 0; i < 5000; i++) { float z = .04f + 60 * Mathf.Pow((float)rng.NextDouble(), 3); Vector3 p = new Vector3(4, 1.6f, 9) + h.Turn * new Vector3(((float)rng.NextDouble() * 4 - 2) * z, ((float)rng.NextDouble() * 4 - 2) * z, z); if (!In(one, p)) continue; seen++; Assert.That(In(all, p), p.ToString("F4")); } }
                Assert.That(seen, Is.GreaterThan(1500)); Assert.That(Views.LineRadius(10), Is.GreaterThan(.0026f), "a headset's pixels are larger, so the line gets wider");
            }
            finally { Views.Source = null; }
        }

        [Test] public void TheLurePictureIsTheLastViewWithItsOwnNumber()
        {
            var h = new Headset(); Views.Source = h; var go = new GameObject("lure view test"); var rt = new RenderTexture(640, 360, 0);
            try
            {
                var c = go.AddComponent<Camera>(); c.targetTexture = rt; c.fieldOfView = 58; Views.SetInset(c); var all = new RenderView[4]; int n = Views.CopyAll(all); Assert.That(n, Is.EqualTo(3)); Assert.That(all[2].Kind, Is.EqualTo(ViewKind.Inset)); Assert.That(all[2].ViewId, Is.EqualTo(Views.InsetId)); Assert.That(all[2].Width, Is.EqualTo(640)); Assert.That(all[2].Height, Is.EqualTo(360)); Assert.That(all.Take(n).Select(v => v.ViewId).Distinct().Count(), Is.EqualTo(3)); Assert.That(all[0].Kind, Is.EqualTo(ViewKind.LeftEye));
            }
            finally { Views.Source = null; UnityEngine.Object.DestroyImmediate(go); rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
        }

        [Test] public void TheLineLooksTheSameOnAMonitor()
        {
            foreach (var (fov, h) in new[] { (58f, 1440), (62f, 1440), (62f, 2160) }) { var v = new RenderView { Width = h * 16 / 9, Height = h }; ViewFormulas.SetSymmetric(ref v, fov * Mathf.Deg2Rad); Assert.That(.3f * ViewFormulas.PixelSize(v, 1), Is.LessThan(.00026f)); }
        }
    }
}
