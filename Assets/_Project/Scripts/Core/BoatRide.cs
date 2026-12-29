using System;
using UnityEngine;

namespace Leviathan.Core
{
    /// <summary>
    /// How a drawn boat rides the drawn waves. Where it is and which way it points come from the server; heave, pitch and roll come from the
    /// same buoyancy as the server's boat, against the water the player sees. The hull has weight, so it lifts and leans with a swell and ignores ripples.
    /// </summary>
    public sealed class BoatRide
    {
        const int Nx = 3, Nz = 6; readonly float[] level = new float[Nx * Nz]; readonly BoatBody body; bool begun; readonly float halfBeam, halfLength;
        public BoatRide() { body = new BoatBody(WorldLayout.BoatMass, WorldLayout.BoatLength, WorldLayout.BoatBeam, WorldLayout.BoatThrust); halfBeam = WorldLayout.BoatBeam * .5f; halfLength = WorldLayout.BoatLength * .5f; }
        public Vector3 Pos => body.Pos; public Quaternion Rot => body.Rot; public float Climb => body.Vel.y;

        public void Step(float dt, Vector3 at, float yaw, Vector3 travel, Func<float, float, float> water)
        {
            Quaternion turn = Quaternion.Euler(0, yaw, 0); Vector3 f = turn * Vector3.forward, r = turn * Vector3.right; float mean = 0;
            // The water is looked up once a frame at 18 points under the hull; the small physics steps read between them.
            for (int j = 0; j < Nz; j++) for (int i = 0; i < Nx; i++) { Vector3 p = at + r * ((i / (Nx - 1f) * 2 - 1) * halfBeam) + f * ((j / (Nz - 1f) * 2 - 1) * halfLength); mean += level[j * Nx + i] = water(p.x, p.z); } mean /= level.Length;
            float Under(float x, float z)
            {
                Vector3 d = new(x - at.x, 0, z - at.z); float u = Mathf.Clamp01((Vector3.Dot(d, r) / halfBeam + 1) * .5f) * (Nx - 1), v = Mathf.Clamp01((Vector3.Dot(d, f) / halfLength + 1) * .5f) * (Nz - 1); int a = Mathf.Min((int)u, Nx - 2), b = Mathf.Min((int)v, Nz - 2); u -= a; v -= b;
                return Mathf.Lerp(Mathf.Lerp(level[b * Nx + a], level[b * Nx + a + 1], u), Mathf.Lerp(level[(b + 1) * Nx + a], level[(b + 1) * Nx + a + 1], u), v);
            }
            if (!begun || Mathf.Abs(body.Pos.y - mean) > 6) { begun = true; body.Pos = new Vector3(at.x, mean, at.z); body.Rot = turn; body.Vel = body.AngVel = Vector3.zero; }
            body.Pos = new Vector3(at.x, body.Pos.y, at.z); body.Vel = new Vector3(travel.x, body.Vel.y, travel.z); Face(yaw); body.Step(Mathf.Min(dt, .1f), Under); body.Pos = new Vector3(at.x, body.Pos.y, at.z); Face(yaw);
        }
        /// <summary>Turns the hull to the server's heading and keeps its lean.</summary>
        void Face(float yaw) { Vector3 f = body.Rot * Vector3.forward; body.Rot = (Quaternion.AngleAxis(Mathf.DeltaAngle(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, yaw), Vector3.up) * body.Rot).normalized; body.AngVel = new Vector3(body.AngVel.x, 0, body.AngVel.z); }
    }
}
