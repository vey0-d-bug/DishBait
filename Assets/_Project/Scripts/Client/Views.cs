using System;
using Leviathan.Contracts;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>
    /// The one place that knows which pictures are drawn. Everything that depends on where the player looks from asks here and never uses Camera.main,
    /// so that a headset with two eyes only has to replace Source. See docs/VR.md.
    /// </summary>
    public static class Views
    {
        /// <summary>Takes the place of the game's camera when set: a headset, for example.</summary>
        public static IViewSource Source;
        /// <summary>The number of the small picture of the lure. Fixed, and clear of the monitor's and a headset's.</summary>
        public const uint InsetId = 16;
        static RenderView inset; static int insetFrame = -9, insetStart, cutFrame = -9;
        /// <summary>The lure's own camera, told once a frame while its picture is wanted. It drops out of the list by itself when nobody calls this.</summary>
        public static void SetInset(Camera c) { if (Time.frameCount - insetFrame > 1) insetStart = Time.frameCount; insetFrame = Time.frameCount; inset = Of(c); inset.ViewId = InsetId; inset.Kind = ViewKind.Inset; inset.Cut = (byte)(Time.frameCount == insetStart ? 1 : 0); }
        /// <summary>What the small picture sees must not be hidden either.</summary>
        public static bool TryInset(out RenderView v) { v = inset; return Time.frameCount - insetFrame <= 1; }
        /// <summary>The main view jumps this frame, as when the Lure Cam goes full screen, so its history is worth nothing.</summary>
        public static void Cut() => cutFrame = Time.frameCount;
        /// <summary>Every picture of this frame: the monitor or two eyes first, then the inset.</summary>
        public static int CopyAll(Span<RenderView> into)
        {
            int n = Source != null ? Source.CopyViews(into) : 0; if (n == 0 && into.Length > 0 && App.Instance != null && App.Instance.Cam != null) { into[0] = Of(App.Instance.Cam); into[0].Cut = (byte)(Time.frameCount == cutFrame ? 1 : 0); n = 1; } if (n < into.Length && TryInset(out var small)) into[n++] = small; return n;
        }
        const float Far = 14000; static readonly RenderView[] now = new RenderView[4];

        /// <summary>
        /// One view that takes in everything the player sees, for work done once per frame: hiding what is out of sight, detail levels, placing rain.
        /// Read from the camera at the moment of asking, because pictures and the cabin still move it late in a frame. False before there is a camera.
        /// </summary>
        public static bool TryCover(out RenderView v)
        {
            int n = Source != null ? Source.CopyViews(now) : 0; if (n > 0) { v = n == 1 ? now[0] : ViewFormulas.Cover(now[0], now[1]); return true; }
            var app = App.Instance; if (app == null || app.Cam == null) { v = default; return false; } v = Of(app.Cam); return true;
        }

        public static RenderView Of(Camera c)
        {
            var t = c.transform; var v = new RenderView { ViewId = 1, Kind = ViewKind.Screen, Position = t.position, Rotation = t.rotation, NearPlane = c.nearClipPlane, Width = c.pixelWidth, Height = c.pixelHeight, DisplayTime = Time.timeAsDouble };
            ViewFormulas.SetSymmetric(ref v, c.fieldOfView * Mathf.Deg2Rad); return v;
        }

        public static Vector3 Forward(in RenderView v) => (Quaternion)v.Rotation * Vector3.forward;

        /// <summary>The six sides of a view, facing inwards, in the order and form GeometryUtility.TestPlanesAABB wants.</summary>
        public static void Sides(in RenderView v, Plane[] into)
        {
            Quaternion q = v.Rotation; Vector3 p = v.Position, f = q * Vector3.forward; Plane Side(float x, float y, float z) => new((q * new Vector3(x, y, z)).normalized, p);
            into[0] = Side(1, 0, -v.TanLeft); into[1] = Side(-1, 0, v.TanRight); into[2] = Side(0, 1, -v.TanDown); into[3] = Side(0, -1, v.TanUp); into[4] = new Plane(f, p + f * v.NearPlane); into[5] = new Plane(-f, p + f * Far);
        }

        /// <summary>Radius for a thin line this far away: never under .00026 of the distance, which suits 1440p, and more where a pixel covers more.</summary>
        public static float LineRadius(float metres) => TryCover(out var v) ? Mathf.Max(.00026f * metres, .3f * ViewFormulas.PixelSize(v, metres)) : .00026f * metres;
    }
}
