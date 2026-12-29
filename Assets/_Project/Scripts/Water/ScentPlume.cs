using System;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Water
{
    /// <summary>
    /// Scent as about a thousand small puffs. Each drifts with the current, is swept about by swirls it shares with its neighbours, and slowly widens and thins out.
    /// Puffs let go one after another therefore stay on one winding strand, with clean water in between, as real bait scent does.
    /// </summary>
    public sealed class ScentPlume
    {
        public const int Capacity = 1024;
        /// <summary>Radius of a fresh puff, metres.</summary>
        public const float FreshRadius = .04f;
        const float SwirlSize = 3f, TooThin = 1e-6f;

        public struct Puff { public float3 At; public float Radius, Start, Strength, Decay; public CompoundProfile Compound; public float Peak { get { float r = FreshRadius / Radius; return Strength * r * r * r; } } }
        public delegate float3 FlowAt(float3 p, out float turbulence);
        /// <summary>Moves a point out of the bottom, out of steel and back under the surface.</summary>
        public delegate float3 KeepOut(float3 from, float3 to);

        readonly Puff[] puffs = new Puff[Capacity]; readonly Turbulence swirls; float age; float3 drift;
        public int Count { get; private set; }
        public ReadOnlySpan<Puff> Puffs => new ReadOnlySpan<Puff>(puffs, 0, Count);
        public ScentPlume(uint seed) { swirls = new Turbulence(seed); }
        public void Clear() { Count = 0; age = 0; drift = default; }

        /// <summary>old = seconds since the puff was let go.</summary>
        public void Add(in OdorPuffEmit e, float old, FlowAt flow, KeepOut keep)
        {
            if (!(e.Concentration > 0)) return; int slot = Count;
            if (Count < Capacity) Count++;
            else { slot = 0; for (int i = 1; i < Count; i++) if (puffs[i].Peak < puffs[slot].Peak) slot = i; } // full: the faintest one goes
            puffs[slot] = new Puff { At = e.Origin, Radius = FreshRadius, Start = FreshRadius, Strength = e.Concentration, Decay = Math.Max(0, e.DecayRate), Compound = e.Compound };
            if (old > 0) Move(ref puffs[slot], old, flow, keep);
        }

        /// <summary>mean and speed: current and turbulent speed at the middle of the reef, which carry the swirls themselves along.</summary>
        public void Step(float dt, float3 mean, float speed, FlowAt flow, KeepOut keep)
        {
            drift = new float3(drift.x + mean.x * dt, drift.y + mean.y * dt, drift.z + mean.z * dt); age += speed * dt;
            for (int i = 0; i < Count; i++) { Move(ref puffs[i], dt, flow, keep); if (puffs[i].Peak < TooThin) { puffs[i] = puffs[--Count]; i--; } }
        }

        void Move(ref Puff p, float dt, FlowAt flow, KeepOut keep)
        {
            float3 u = flow(p.At, out float t); t = Math.Max(.003f, t); float3 s = swirls.At(new float3(p.At.x - drift.x, p.At.y - drift.y, p.At.z - drift.z), age);
            // Half a step ahead, so a puff follows a bend instead of flying out of it.
            float3 half = new float3(p.At.x + (u.x + s.x * t) * dt * .5f, p.At.y + (u.y + s.y * t) * dt * .5f, p.At.z + (u.z + s.z * t) * dt * .5f); u = flow(half, out float t2); t2 = Math.Max(.003f, t2);
            p.At = keep(p.At, new float3(p.At.x + (u.x + s.x * t2) * dt, p.At.y + (u.y + s.y * t2) * dt, p.At.z + (u.z + s.z * t2) * dt));
            // Richardson: the wider a puff already is, the larger the swirls that pull it apart.
            p.Radius += .3f * t2 * MathF.Cbrt(Math.Min(1, p.Radius / SwirlSize)) * dt; p.Strength *= MathF.Exp(-p.Decay * dt);
        }

        public OdorSample Sample(float3 p, float3 flow, float turbulence)
        {
            Span<float> byKind = stackalloc float[8]; byKind.Clear(); float speed = MathF.Sqrt(flow.x * flow.x + flow.y * flow.y + flow.z * flow.z), sum = 0, passing = 0, widths = 0;
            float3 dir = speed > 1e-4f ? new float3(flow.x / speed, flow.y / speed, flow.z / speed) : new float3(0, 0, 0); const float Window = 2f; // metres of water that will pass, or just has
            for (int i = 0; i < Count; i++)
            {
                ref readonly var q = ref puffs[i]; float dx = q.At.x - p.x, dy = q.At.y - p.y, dz = q.At.z - p.z, d2 = dx * dx + dy * dy + dz * dz, reach = Window + 4 * q.Radius; if (d2 > reach * reach) continue;
                float r2 = q.Radius * q.Radius; if (d2 < 16 * r2) { float c = q.Peak * MathF.Exp(-d2 / (2 * r2)); sum += c; byKind[(int)q.Compound & 7] += c; }
                float along = dx * dir.x + dy * dir.y + dz * dir.z; if (MathF.Abs(along) < Window && d2 - along * along < 2.25f * r2) { passing++; widths += q.Radius; }
            }
            var best = CompoundProfile.None; float top = 0; for (int k = 0; k < 8; k++) if (byKind[k] > top) { top = byKind[k]; best = (CompoundProfile)k; }
            // Strands per second = strands per metre times speed. Puffs that overlap count as one strand.
            float hz = passing == 0 ? 0 : Math.Min(passing / (2 * Window), 1f / (2.5f * widths / passing)) * (speed + turbulence);
            return new OdorSample { Concentration = sum, FilamentHz = hz, FlowDirection = dir, Compound = best };
        }
    }
}
