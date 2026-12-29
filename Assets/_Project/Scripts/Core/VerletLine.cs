using System;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// Fishing line as a Verlet rope pinned at the rod tip and the lure. Air part feels gravity and wind, wet part feels
    /// buoyancy and current. Mono stretches, braid barely does. Contact with the bed wears the line.
    /// </summary>
    public sealed class VerletLine
    {
        public readonly int Count;
        public readonly Vector3[] P;
        readonly Vector3[] prev;
        public LineDef Def;
        public float RestLength;
        /// <summary>0 = new, 1 = worn through.</summary>
        public float Wear { get; private set; }
        public float MaxStrain { get; private set; }

        public VerletLine(int nodes, LineDef def) { Count = nodes; P = new Vector3[nodes]; prev = new Vector3[nodes]; Def = def; }

        public void Reset(Vector3 a, Vector3 b) { for (int i = 0; i < Count; i++) P[i] = prev[i] = Vector3.Lerp(a, b, i / (Count - 1f)); RestLength = Vector3.Distance(a, b); }
        public void ResetWear() => Wear = 0;

        public void Step(float dt, Vector3 start, Vector3 end, float restLength, Vector3 wind, Vector3 current, Func<float, float, float> bedHeight = null, Func<float, float, float> surface = null)
        {
            RestLength = Mathf.Max(0.05f, restLength);
            // Real line weighs about 0.1 g/m and reaches its settling speed at once, so motion is overdamped toward it.
            for (int i = 1; i < Count - 1; i++)
            {
                Vector3 p = P[i];
                float level = surface != null ? surface(p.x, p.z) : 0f;
                bool wet = p.y < level;
                Vector3 acc = wet ? Vector3.down * (9.81f * (Def.Density - 1f) / Def.Density) : Vector3.down * 9.81f;
                Vector3 flow = wet ? current : wind;
                float damp = wet ? 9f : 1.6f * (Def.DiameterMm / 0.25f);
                Vector3 v = (p - prev[i]) / dt;
                v += (acc + (flow - v) * damp) * dt / (1f + damp * dt);
                prev[i] = p; P[i] = p + v * dt;
                // Braid floats and lies on the surface film.
                if (Def.Density < 1f && P[i].y < level && p.y >= level - 0.02f) P[i].y = level;
            }
            P[0] = start; P[Count - 1] = end;
            float seg = RestLength / (Count - 1), stretch = 1f + Def.StretchPercent * 0.01f * 0.25f;
            for (int it = 0; it < 40; it++)
            {
                for (int k = 0; k < Count - 1; k++)
                {
                    int i = (it & 1) == 0 ? k : Count - 2 - k;
                    Vector3 d = P[i + 1] - P[i]; float len = d.magnitude;
                    if (len <= seg || len < 1e-6f) continue; // a line only pulls, it never pushes
                    float over = len - seg * Mathf.Min(stretch, len / seg * 0.5f + 0.5f);
                    Vector3 c = d * (over / len);
                    if (i == 0) P[1] -= c; else if (i + 1 == Count - 1) P[i] += c; else { P[i] += c * 0.5f; P[i + 1] -= c * 0.5f; }
                }
                P[0] = start; P[Count - 1] = end;
            }
            // Under load the pull is far above the weight of the line, so it is straight. The loop above cannot reach that in 40 rounds.
            float taut = Mathf.Clamp01((Vector3.Distance(start, end) / RestLength - 0.992f) / 0.008f);
            if (taut > 0) for (int i = 1; i < Count - 1; i++) P[i] = Vector3.Lerp(P[i], Vector3.Lerp(start, end, i / (Count - 1f)), taut);
            float strain = 0;
            for (int i = 0; i < Count - 1; i++) strain = Mathf.Max(strain, (P[i + 1] - P[i]).magnitude / seg - 1f);
            MaxStrain = strain;
            if (bedHeight == null) return;
            for (int i = 1; i < Count - 1; i++)
            {
                float b = bedHeight(P[i].x, P[i].z) + 0.01f;
                if (P[i].y >= b) continue;
                float slide = (P[i] - prev[i]).magnitude;
                P[i].y = b;
                AddAbrasion(slide * 0.004f);
            }
        }

        public void AddAbrasion(float amount) => Wear = Mathf.Clamp01(Wear + amount * (1.15f - Def.AbrasionResistance));
        public float EffectiveBreakN => Def.BreakKg * 9.81f * (1f - 0.85f * Wear);
        public float PolylineLength { get { float s = 0; for (int i = 0; i < Count - 1; i++) s += (P[i + 1] - P[i]).magnitude; return s; } }

        /// <summary>Sag of an ideal catenary with this weight (N/m), span and end tension.</summary>
        public static float CatenarySag(float weightPerMetre, float span, float tensionN) { float a = tensionN / weightPerMetre; return a * ((float)Math.Cosh(span / (2 * a)) - 1f); }
    }
}
