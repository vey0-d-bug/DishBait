using Leviathan.Core; using UnityEngine;
namespace Leviathan.Net
{
    /// <summary>Who this angler is. Rolled once from the bot's seed, so a rival keeps the same habits for good.</summary>
    public readonly struct AnglerProfile
    {
        public readonly float Skill, Patience, Risk, Nerve;
        AnglerProfile(float s, float p, float r, float n) { Skill = s; Patience = p; Risk = r; Nerve = n; }
        public static AnglerProfile Roll(Rng r) => new(r.Range(0.25f, 0.97f), r.Value, r.Value, r.Value);
        /// <summary>Seconds from the take to the strike. Skewed: mostly quick, now and then badly late.</summary>
        public float StrikeDelay(Rng r) => Mathf.Clamp(Mathf.Lerp(0.55f, 0.30f, Skill) * Mathf.Exp(r.Gaussian() * Mathf.Lerp(0.45f, 0.22f, Skill)), 0.17f, 2f);
        /// <summary>Drag as a share of the breaking load. A nervous beginner tightens on a running fish and can part the line at 0.95.</summary>
        public float DragTarget(float now, float slip, float fightTime, float dt, Rng r)
        {
            float calm = Mathf.Lerp(0.58f, 0.72f, Skill) + 0.12f * (Risk - 0.5f);
            if (now <= 0 || fightTime < 0.05f) now = calm + r.Gaussian() * Mathf.Lerp(0.10f, 0.03f, Skill);
            float panic = Mathf.Clamp01(slip / 1.5f) * (1f - Skill) * (1f - Nerve) * 0.60f;
            return Mathf.Clamp(Mathf.Lerp(now, calm + panic, 1f - Mathf.Exp(-dt / Mathf.Lerp(1.6f, 0.7f, Skill))), 0.25f, 1.02f);
        }
    }
    public struct CastPlan { public float Yaw, Power, Score; public Vector3 Lands; }
    /// <summary>Scores places to cast from what an angler can know: the chart, the wreck marks and the gear in hand. Never fish positions.</summary>
    public static class CastPlanner
    {
        public static CastPlan Best(WorldServer w, ServerPlayer p, float faceYaw, float arc, in AnglerProfile who, Rng r, int tries = 24)
        {
            var s = p.Session; var bed = s.Eco.Bed; var best = new CastPlan { Yaw = faceYaw, Power = 0.4f, Score = -1e9f };
            float want = s.Gear.Weight > 0 ? 40f : Mathf.Max(1.5f, s.Gear.LureDef.RunDepth);
            for (int k = 0; k < tries; k++)
            {
                float yaw = faceYaw + r.Range(-arc, arc), pow = r.Range(0.10f, 0.95f); Vector3 at = Land(s, p.Pos + Vector3.up * 2.5f, yaw, pow);
                float d = bed.DepthAt(at.x, at.z); if (d < 1f) continue;
                float drop = Mathf.Abs(bed.DepthAt(at.x + 3, at.z) - bed.DepthAt(at.x - 3, at.z)) + Mathf.Abs(bed.DepthAt(at.x, at.z + 3) - bed.DepthAt(at.x, at.z - 3));
                float wreck = 0; if (p.Sector == SectorId.JerseyReef) { float m = Wrecks.Distance(p.Sector, bed, new Vector3(at.x, -d + 0.5f, at.z)); wreck = Mathf.Exp(-Mathf.Pow((m - Mathf.Lerp(5f, 1.5f, who.Risk)) / 3f, 2)); }
                float score = 1.0f * Mathf.Exp(-Mathf.Abs(d - want) / Mathf.Max(2f, want)) + 0.8f * Mathf.Clamp01(drop / 3f) + 1.6f * wreck + r.Gaussian() * Mathf.Lerp(0.5f, 0.1f, who.Skill);
                if (score > best.Score) best = new CastPlan { Yaw = yaw, Power = pow, Score = score, Lands = at };
            }
            float miss = Mathf.Lerp(7f, 1.5f, who.Skill); best.Yaw += r.Gaussian() * miss; best.Power = Mathf.Clamp(best.Power * (1f + r.Gaussian() * miss * 0.01f), 0.08f, 1f); return best;
        }
        static Vector3 Land(FishingSession s, Vector3 from, float yaw, float power)
        {
            Vector3 v = CastBallistics.LaunchVelocity(s.Stats, power, Quaternion.Euler(-10, yaw, 0) * Vector3.forward), q = from; float k = CastBallistics.DragFactor(s.Gear.LureDef, s.Gear.LineDef);
            for (int i = 0; i < 160 && q.y > 0; i++) CastBallistics.Step(ref q, ref v, s.Wind, k, 0.05f); return q;
        }
    }
}
