using System;
using UnityEngine;

namespace Leviathan.Core
{
    public enum LineMaterial : byte { Mono, Braid, Fluoro }

    [Serializable] public sealed class RodDef { public string Name; public float Length, ModulusGPa, ButtRadius, TipRadius, WallRatio, CastWeightMin, CastWeightMax, Sensitivity; public int Price; public Color Accent; /** Stiff grip in metres. */ public float Handle = 0.57f; }
    [Serializable] public sealed class ReelDef { public string Name; public bool Baitcaster; public float MaxDragKg, RetrievePerTurn, GearRatio, Smoothness, SpoolCapacity; public int Price; public Color Accent; }
    [Serializable] public sealed class LineDef { public string Name; public LineMaterial Material; public float BreakKg, DiameterMm, StretchPercent, Visibility, AbrasionResistance, Density; public int Price; public Color Tint; }
    [Serializable] public sealed class LureDef { public string Name; public LureType Type; public float MassG, RunDepth, MaxDepth, Flash, Vibration, HookSharpness, SizeCm; public int Price; public Color Primary, Secondary; }

    public static class TackleCatalog
    {
        public static readonly RodDef[] Rods =
        {
            new() { Name = "Cedar Creek 2.1 m Light", Length = 2.1f, ModulusGPa = 210, ButtRadius = 0.0052f, TipRadius = 0.0008f, WallRatio = 0.24f, CastWeightMin = 3, CastWeightMax = 14, Sensitivity = 0.9f, Price = 0, Accent = new Color(0.55f, 0.35f, 0.14f) },
            new() { Name = "Alpine Carbon 2.4 m Medium", Length = 2.4f, ModulusGPa = 265, ButtRadius = 0.0063f, TipRadius = 0.0010f, WallRatio = 0.24f, CastWeightMin = 7, CastWeightMax = 35, Sensitivity = 0.8f, Price = 420, Accent = new Color(0.08f, 0.16f, 0.32f) },
            new() { Name = "Salmon Runner 2.7 m Heavy", Length = 2.7f, ModulusGPa = 290, ButtRadius = 0.0078f, TipRadius = 0.0014f, WallRatio = 0.26f, CastWeightMin = 15, CastWeightMax = 80, Sensitivity = 0.65f, Price = 980, Accent = new Color(0.4f, 0.05f, 0.05f) },
            new() { Name = "Fjord Titan 2.2 m Boat", Length = 2.2f, ModulusGPa = 240, ButtRadius = 0.0115f, TipRadius = 0.0028f, WallRatio = 0.32f, CastWeightMin = 60, CastWeightMax = 500, Sensitivity = 0.45f, Handle = 0.77f, Price = 1900, Accent = new Color(0.45f, 0.06f, 0.08f) },
        };
        public static readonly ReelDef[] Reels =
        {
            new() { Name = "Silverline 2500 Spinning", MaxDragKg = 8, RetrievePerTurn = 0.73f, GearRatio = 5.2f, Smoothness = 0.7f, SpoolCapacity = 180, Price = 0, Accent = new Color(0.62f, 0.62f, 0.64f) },
            new() { Name = "Copperhead 4000 Spinning", MaxDragKg = 12, RetrievePerTurn = 0.92f, GearRatio = 5.8f, Smoothness = 0.85f, SpoolCapacity = 260, Price = 560, Accent = new Color(0.62f, 0.33f, 0.16f) },
            new() { Name = "Obsidian LP Baitcaster", Baitcaster = true, MaxDragKg = 14, RetrievePerTurn = 0.8f, GearRatio = 7.1f, Smoothness = 0.9f, SpoolCapacity = 200, Price = 760, Accent = new Color(0.07f, 0.07f, 0.08f) },
            new() { Name = "Kraken 30 Offshore", Baitcaster = true, MaxDragKg = 42, RetrievePerTurn = 0.95f, GearRatio = 4.1f, Smoothness = 0.95f, SpoolCapacity = 700, Price = 2400, Accent = new Color(0.72f, 0.55f, 0.2f) },
        };
        public static readonly LineDef[] Lines =
        {
            new() { Name = "ClearFlex Mono 6 kg", Material = LineMaterial.Mono, BreakKg = 6, DiameterMm = 0.30f, StretchPercent = 24, Visibility = 0.45f, AbrasionResistance = 0.6f, Density = 1.14f, Price = 0, Tint = new Color(0.85f, 0.9f, 0.88f) },
            new() { Name = "MossBraid 12 kg", Material = LineMaterial.Braid, BreakKg = 12, DiameterMm = 0.20f, StretchPercent = 3.5f, Visibility = 0.85f, AbrasionResistance = 0.35f, Density = 0.97f, Price = 160, Tint = new Color(0.26f, 0.33f, 0.18f) },
            new() { Name = "GhostFluoro 9 kg", Material = LineMaterial.Fluoro, BreakKg = 9, DiameterMm = 0.33f, StretchPercent = 14, Visibility = 0.12f, AbrasionResistance = 0.9f, Density = 1.78f, Price = 220, Tint = new Color(0.92f, 0.94f, 0.95f) },
            new() { Name = "DeepSea Braid 45 kg", Material = LineMaterial.Braid, BreakKg = 45, DiameterMm = 0.42f, StretchPercent = 3, Visibility = 0.9f, AbrasionResistance = 0.5f, Density = 0.97f, Price = 480, Tint = new Color(0.75f, 0.6f, 0.1f) },
        };
        public static readonly LureDef[] Lures =
        {
            new() { Name = "Perch Crank 7", Type = LureType.Crankbait, MassG = 12, RunDepth = 1.6f, MaxDepth = 3, Flash = 0.6f, Vibration = 0.8f, HookSharpness = 0.8f, SizeCm = 7, Price = 0, Primary = new Color(0.55f, 0.62f, 0.12f), Secondary = new Color(0.9f, 0.32f, 0.08f) },
            new() { Name = "Quicksilver Spinner", Type = LureType.Spinner, MassG = 8, RunDepth = 1f, MaxDepth = 4, Flash = 0.95f, Vibration = 0.7f, HookSharpness = 0.85f, SizeCm = 4, Price = 45, Primary = new Color(0.85f, 0.85f, 0.88f), Secondary = new Color(0.8f, 0.1f, 0.1f) },
            new() { Name = "Glacier Spoon 28", Type = LureType.Spoon, MassG = 28, RunDepth = 4, MaxDepth = 18, Flash = 1f, Vibration = 0.5f, HookSharpness = 0.8f, SizeCm = 8, Price = 60, Primary = new Color(0.75f, 0.8f, 0.85f), Secondary = new Color(0.12f, 0.35f, 0.7f) },
            new() { Name = "Mayfly Emerger", Type = LureType.Fly, MassG = 4, RunDepth = 0.2f, MaxDepth = 1, Flash = 0.15f, Vibration = 0.1f, HookSharpness = 0.95f, SizeCm = 2, Price = 35, Primary = new Color(0.45f, 0.36f, 0.22f), Secondary = new Color(0.9f, 0.9f, 0.85f) },
            new() { Name = "Ghost Shad 12", Type = LureType.SoftShad, MassG = 24, RunDepth = 3, MaxDepth = 25, Flash = 0.35f, Vibration = 0.6f, HookSharpness = 0.9f, SizeCm = 12, Price = 70, Primary = new Color(0.8f, 0.82f, 0.78f), Secondary = new Color(0.25f, 0.4f, 0.3f) },
            new() { Name = "Ironhead Jig 40", Type = LureType.Jig, MassG = 40, RunDepth = 12, MaxDepth = 60, Flash = 0.3f, Vibration = 0.4f, HookSharpness = 0.9f, SizeCm = 9, Price = 80, Primary = new Color(0.2f, 0.45f, 0.2f), Secondary = new Color(0.85f, 0.75f, 0.2f) },
            new() { Name = "Abyssal Rig 300", Type = LureType.DeepRig, MassG = 300, RunDepth = 60, MaxDepth = 180, Flash = 0.5f, Vibration = 0.5f, HookSharpness = 0.85f, SizeCm = 22, Price = 190, Primary = new Color(0.9f, 0.35f, 0.4f), Secondary = new Color(0.2f, 0.9f, 0.7f) },
        };
    }

    [Serializable]
    public struct Loadout : IEquatable<Loadout>
    {
        public byte Rod, Reel, Line, Lure;
        public Loadout(int rod, int reel, int line, int lure) { Rod = (byte)rod; Reel = (byte)reel; Line = (byte)line; Lure = (byte)lure; }
        public RodDef RodDef => TackleCatalog.Rods[Rod];
        public ReelDef ReelDef => TackleCatalog.Reels[Reel];
        public LineDef LineDef => TackleCatalog.Lines[Line];
        public LureDef LureDef => TackleCatalog.Lures[Lure];
        public bool Valid => Rod < TackleCatalog.Rods.Length && Reel < TackleCatalog.Reels.Length && Line < TackleCatalog.Lines.Length && Lure < TackleCatalog.Lures.Length;
        public bool Equals(Loadout o) => Rod == o.Rod && Reel == o.Reel && Line == o.Line && Lure == o.Lure;
        public static Loadout Starter => new(1, 0, 1, 0);
        public static Loadout Offshore => new(3, 3, 3, 6);
    }

    /// <summary>Numbers that follow from the four parts together.</summary>
    public readonly struct GearStats
    {
        public readonly float CastSpeed, CastDistanceIndex, MaxDragN, BreakN, Stiffness, RetrieveSpeed, Stealth, Sensitivity, HookPower;
        public GearStats(Loadout l)
        {
            var r = l.RodDef; var e = l.ReelDef; var n = l.LineDef; var u = l.LureDef;
            // A rod throws best inside its rated casting weight.
            float match = u.MassG < r.CastWeightMin ? Mathf.Lerp(0.45f, 1f, u.MassG / r.CastWeightMin) : u.MassG > r.CastWeightMax ? Mathf.Lerp(1f, 0.4f, Mathf.Clamp01((u.MassG - r.CastWeightMax) / (r.CastWeightMax * 1.5f))) : 1f;
            CastSpeed = (17f + 5.2f * r.Length) * match * (e.Baitcaster ? 1.03f : 1f) * Mathf.Lerp(1.05f, 0.9f, Mathf.InverseLerp(0.15f, 0.45f, n.DiameterMm));
            CastDistanceIndex = CastSpeed * CastSpeed / 9.81f;
            MaxDragN = e.MaxDragKg * 9.81f; BreakN = n.BreakKg * 9.81f;
            Stiffness = RodFlex.TipStiffness(r);
            RetrieveSpeed = e.RetrievePerTurn * 1.9f;
            Stealth = 1f - n.Visibility;
            Sensitivity = Mathf.Clamp01(r.Sensitivity * Mathf.Lerp(1.1f, 0.7f, n.StretchPercent / 25f));
            HookPower = Mathf.Clamp01(u.HookSharpness * Mathf.Lerp(1.05f, 0.72f, n.StretchPercent / 25f) * Mathf.Lerp(0.85f, 1.05f, Mathf.InverseLerp(200, 300, r.ModulusGPa)));
        }
    }

    /// <summary>
    /// Rod blank as a chain of rigid segments joined by springs. Each joint bends by moment * length / (E * I),
    /// where I comes from the tapered tube, and the shape is iterated because the load lever changes as it bends.
    /// </summary>
    public static class RodFlex
    {
        public const int Segments = 24;

        static float EI(RodDef r, float t)
        {
            float ro = Mathf.Lerp(r.ButtRadius, r.TipRadius, Mathf.Pow(t, 0.85f)), ri = ro * (1f - r.WallRatio * 2f);
            return r.ModulusGPa * 1e9f * 0.38f * Mathf.PI / 4f * (ro * ro * ro * ro - ri * ri * ri * ri) * (t * r.Length < r.Handle ? 60f : 1f);
        }

        /// <summary>Fills points (Segments + 1) from butt to tip. The load is a world-space force on the tip, in newtons.</summary>
        public static void Solve(RodDef rod, Vector3 butt, Vector3 dir, Vector3 load, Vector3[] points)
        {
            dir.Normalize();
            float seg = rod.Length / Segments, mag = load.magnitude;
            for (int i = 0; i <= Segments; i++) points[i] = butt + dir * (seg * i);
            if (mag < 1e-3f) return;
            Vector3 f = load / mag, axis = Vector3.Cross(dir, f);
            if (axis.sqrMagnitude < 1e-8f) return;
            axis.Normalize();
            float limit = Vector3.Angle(dir, f) * Mathf.Deg2Rad;
            Span<float> ang = stackalloc float[Segments];
            for (int it = 0; it < 14; it++)
            {
                Vector3 tip = points[Segments]; float total = 0;
                for (int i = 0; i < Segments; i++)
                {
                    float moment = Vector3.Dot(Vector3.Cross(tip - points[i], load), axis);
                    float a = Mathf.Clamp(moment * seg / EI(rod, (i + 0.5f) / Segments), 0, 0.5f);
                    ang[i] = Mathf.Lerp(ang[i], a, 0.5f);
                    total = Mathf.Min(limit, total + ang[i]); // the tip can point along the load, never past it
                    points[i + 1] = points[i] + Quaternion.AngleAxis(total * Mathf.Rad2Deg, axis) * dir * seg;
                }
            }
        }

        public static float Deflection(RodDef rod, float loadN)
        {
            var p = new Vector3[Segments + 1];
            Solve(rod, Vector3.zero, Vector3.up, Vector3.right * loadN, p);
            return Vector3.Distance(p[Segments], Vector3.up * rod.Length);
        }

        /// <summary>Small-load tip stiffness in N/m.</summary>
        public static float TipStiffness(RodDef rod) { float seg = rod.Length / Segments, d = 0; for (int i = 0; i < Segments; i++) { float x = rod.Length - seg * (i + 0.5f); d += x * x * seg / EI(rod, (i + 0.5f) / Segments); } return 1f / d; }
    }

    public static class CastBallistics
    {
        public const float Gravity = 9.81f;
        /// <summary>Air drag plus the pull of line leaving the spool, as one deceleration factor (1/m).</summary>
        public static float DragFactor(LureDef l, LineDef line)
        {
            float m = l.MassG * 0.001f, area = Mathf.PI * Mathf.Pow(l.SizeCm * 0.01f * 0.22f, 2);
            return (0.5f * 1.225f * 0.7f * area + 0.0000045f * (line.DiameterMm / 0.2f)) / m;
        }
        public static Vector3 LaunchVelocity(in GearStats g, float power, Vector3 aim)
        {
            Vector3 flat = new Vector3(aim.x, 0, aim.z).normalized;
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(aim.normalized.y, -1, 1)) + 0.62f, 0.2f, 1.1f);
            return (flat * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch)) * (g.CastSpeed * Mathf.Lerp(0.25f, 1f, Mathf.Clamp01(power)));
        }
        public static void Step(ref Vector3 p, ref Vector3 v, Vector3 wind, float k, float dt)
        {
            Vector3 rel = v - wind;
            v += (Vector3.down * Gravity - rel * (rel.magnitude * k)) * dt;
            p += v * dt;
        }
    }
}
