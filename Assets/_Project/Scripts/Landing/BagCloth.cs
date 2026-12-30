using Leviathan.FishSim;
using Unity.Mathematics;

namespace Leviathan.Landing
{
    /// <summary>
    /// How the mesh bag of a landing net hangs, for drawing only: 12 columns of 7 knots, one for each bone of the model. The top row is tied to the hoop.
    /// Twine doesn't stretch but folds, so every link has a longest length and hardly a shortest. The bag falls in air, floats out in a current, and lies round the fish in it.
    /// The fish isn't held by this: it feels the mesh of LandingNet.
    /// </summary>
    public sealed class BagCloth
    {
        public const int Columns = 12, Rows = 7, Count = Columns * Rows; const int Steps = 4, Rounds = 10;
        // The rest shape. Tools/blender/landing_net.py builds the model on the same numbers.
        static readonly float[] Down = { 0f, 0.12f, 0.25f, 0.38f, 0.50f, 0.62f, 0.75f }, Wide = { 0.320f, 0.2918f, 0.2613f, 0.2308f, 0.2027f, 0.1745f, 0.020f };
        readonly float3[] at = new float3[Count], was = new float3[Count], home = new float3[Count]; readonly quaternion[] turned = new quaternion[Count]; float3 last; bool begun;

        public BagCloth() { for (int r = 0; r < Rows; r++) for (int c = 0; c < Columns; c++) home[r * Columns + c] = Rest(r, c); }
        /// <summary>The knot of bone Bag_r_c in the model's own space, with the hoop's middle at zero and the bag towards -y.</summary>
        public static float3 Rest(int row, int column) { float a = 2f * math.PI * column / Columns; return new float3(Wide[row] * math.sin(a), -Down[row], Wide[row] * math.cos(a)); }
        /// <summary>Where the bone is in the world, and how it is turned from its rest pose.</summary>
        public void Bone(int row, int column, out float3 position, out quaternion rotation) { int i = row * Columns + column; position = at[i]; rotation = turned[i]; }

        /// <summary>One drawn frame. Give the fish only while some of it is in the bag.</summary>
        public void Step(in NetView net, bool hasFish, in HookedView fish, float surface, float3 flow, float dt)
        {
            if (!begun || math.distance(net.Hoop, last) > 1f) { for (int i = 0; i < Count; i++) at[i] = was[i] = Place(net, home[i]); begun = true; } float3 from = last; if (math.distance(net.Hoop, last) > 1f) from = net.Hoop; last = net.Hoop; float h = math.min(dt, 0.05f) / Steps;
            for (int k = 1; k <= Steps; k++)
            {
                float3 down = Contracts.SpaceFormulas.Turn(net.Rotation, new float3(0, -1, 0)), back = (from - net.Hoop) * (1f - k / (float)Steps);
                for (int i = 0; i < Count; i++)
                {
                    if (i < Columns) { at[i] = Place(net, home[i]) + back; was[i] = at[i]; continue; }
                    float wet = math.saturate((surface - at[i].y) / 0.04f + 0.5f); float3 v = (at[i] - was[i]) / h - net.Velocity; float fast = math.length(v); if (fast > 4f) v *= 4f / fast; v += net.Velocity; was[i] = at[i]; /* folds can't fling a knot */ v.y -= 9.81f * (1f - 0.88f * wet) * h; // nylon is only a little heavier than water
                    float drag = math.lerp(1.2f, 9f, wet) * h; v = (v + flow * (drag * wet)) / (1f + drag); at[i] += v * h;
                }
                if (hasFish && fish.Hold.Bagged) for (int i = Columns; i < Count; i++) at[i] += (Place(net, home[i]) + back - at[i]) * 0.25f; /* its weight pulls the bag straight, into the shape it lies against in LandingNet */
                for (int n = 0; n < Rounds; n++) { if (hasFish) Around(fish); Links(); if (hasFish && fish.Hold.Any && n % 2 == 1) Hold(fish, net.Hoop + back, down); }
            }
            float3 bottom = Contracts.SpaceFormulas.Turn(net.Rotation, new float3(0, -1, 0));
            for (int n = 0; n < 4; n++)
            {
                if (hasFish && fish.Hold.Any) Hold(fish, net.Hoop, bottom); for (int i = Columns; i < Count; i++) { float3 up = at[i - Columns], d = at[i] - up; float l = math.length(d), most = 1.2f * math.distance(home[i], home[i - Columns]); if (l > most) at[i] = up + d * (most / l); } // however hard it is swung, twine is twine
            }
            Turn(net);
        }
        static float3 Place(in NetView net, float3 local) => Contracts.SpaceFormulas.Out(net.Hoop, net.Rotation, local);

        void Links()
        {
            for (int r = 1; r < Rows; r++) for (int c = 0; c < Columns; c++)
            {
                int i = r * Columns + c, side = r * Columns + (c + 1) % Columns, up = i - Columns; Link(up, i, 1.0f, 0.35f); Link(i, side, r == Rows - 1 ? 1f : 1.3f, r == Rows - 1 ? 0.9f : 0.25f); // diamond mesh opens sideways when it isn't pulled down
                Link((r - 1) * Columns + (c + 1) % Columns, i, 1.08f, 0.3f); Link(up, side, 1.08f, 0.3f);
            }
        }
        void Link(int a, int b, float most, float least)
        {
            float rest = math.distance(home[a], home[b]); float3 d = at[b] - at[a]; float l = math.length(d); if (l < 1e-6f) return; float want = math.clamp(l, rest * least, rest * most); if (want == l) return;
            float3 push = d * ((l - want) / l); if (a < Columns) at[b] -= push; else { at[a] += push * 0.5f; at[b] -= push * 0.5f; }
        }
        /// <summary>Keeps the twine outside the body, an ellipse at each place along it.</summary>
        void Around(in HookedView f)
        {
            float3 along = f.Mouth - f.Tail; float l = math.length(along); if (l < 0.05f) return; along /= l; float3 up = math.normalizesafe(f.Up - along * math.dot(f.Up, along), new float3(0, 1, 0)), side = math.cross(up, along);
            for (int i = Columns; i < Count; i++)
            {
                float3 o = at[i] - f.Tail; float s = math.dot(o, along) / l; if (s <= 0f || s >= 1f) continue; float full = math.sqrt(math.max(0.02f, 4f * s * (1f - s))); float a = f.HalfWide * full + 0.006f, b = f.HalfHigh * full + 0.006f, x = math.dot(o, side) / a, y = math.dot(o, up) / b, q = x * x + y * y;
                if (q >= 1f) continue; if (q < 1e-6f) { at[i] -= up * b; continue; } float k = 1f / math.sqrt(q) - 1f; float3 push = side * (x * a * k) + up * (y * b * k); if (b < 0.5f * a) push = up * ((y < 0 ? -1f : 1f) * b * math.sqrt(math.max(0f, 1f - math.min(1f, x * x))) - y * b); // a flat fish pushes the mesh off its face, not out past its fins
                at[i] += push; was[i] += push;
            }
        }
        /// <summary>
        /// Keeps the fish inside: seen from the middle of the hoop, the mesh has to lie beyond every part of the fish that is in the bag. Where it doesn't, the three knots round that spot are pushed out.
        /// </summary>
        void Hold(in HookedView f, float3 from, float3 into)
        {
            float3 along = f.Mouth - f.Tail; float l = math.length(along); if (l < 0.05f) return; along /= l; float3 up = math.normalizesafe(f.Up - along * math.dot(f.Up, along), new float3(0, 1, 0)), side = math.cross(up, along);
            Push(from, into, f.Mouth); Push(from, into, f.Tail); Push(from, into, f.Middle); for (int k = 1; k <= 3; k++) for (int e = -1; e <= 1; e += 2) { float s = k * 0.25f; Push(from, into, math.lerp(math.lerp(f.Tail, f.Middle, math.min(1f, 2f * s)), f.Mouth, math.max(0f, 2f * s - 1f)) + side * (e * f.HalfWide * math.sqrt(4f * s * (1f - s)))); }
        }
        void Push(float3 from, float3 into, float3 q)
        {
            float3 ray = q - from; float far = math.length(ray); if (far < 0.05f || math.dot(ray, into) < 0.02f) return; ray /= far; float best = -1; int a = 0, b = 0, c = 0; float3 share = default;
            for (int r = 0; r < Rows; r++) for (int n = 0; n < Columns; n++)
            {
                int i = r * Columns + n, e = r * Columns + (n + 1) % Columns; if (r == Rows - 1) { if (n > 0 && n < Columns - 1) Cross(from, ray, r * Columns, i, e, ref best, ref a, ref b, ref c, ref share); continue; } // the tied end
                Cross(from, ray, i, e, i + Columns, ref best, ref a, ref b, ref c, ref share); Cross(from, ray, e, e + Columns, i + Columns, ref best, ref a, ref b, ref c, ref share);
            }
            float missing = far + 0.012f - best; if (best < 0f || missing <= 0f) return; float3 w = new float3(a < Columns ? 0 : share.x, b < Columns ? 0 : share.y, c < Columns ? 0 : share.z); float sum = math.dot(w, share); if (sum < 0.05f) return; float3 by = ray * (missing / sum); Move(a, by * w.x); Move(b, by * w.y); Move(c, by * w.z);
        }
        void Move(int i, float3 by) { at[i] += by; was[i] += by; }
        /// <summary>Where a ray goes through a triangle of the mesh. The farthest one counts, because folds lie inside.</summary>
        void Cross(float3 from, float3 ray, int a, int b, int c, ref float best, ref int ba, ref int bb, ref int bc, ref float3 share)
        {
            float3 u = at[b] - at[a], v = at[c] - at[a], p = math.cross(ray, v); float det = math.dot(u, p); if (math.abs(det) < 1e-9f) return; float3 o = from - at[a]; float x = math.dot(o, p) / det; if (x < 0f || x > 1f) return; float3 q = math.cross(o, u); float y = math.dot(ray, q) / det; if (y < 0f || x + y > 1f) return;
            float t = math.dot(v, q) / det; if (t <= best || t < 0f) return; best = t; ba = a; bb = b; bc = c; share = new float3(1f - x - y, x, y);
        }

        /// <summary>A bone turns with the mesh round it: down the bag and round the bag, now against at rest.</summary>
        void Turn(in NetView net)
        {
            for (int r = 0; r < Rows; r++) for (int c = 0; c < Columns; c++)
            {
                int i = r * Columns + c, u = math.max(0, r - 1) * Columns + c, d = math.min(Rows - 1, r + 1) * Columns + c, e = r * Columns + (c + 1) % Columns, w = r * Columns + (c + Columns - 1) % Columns;
                quaternion now = quaternion.LookRotationSafe(at[d] - at[u], at[e] - at[w]), rest = quaternion.LookRotationSafe(home[d] - home[u], home[e] - home[w]); turned[i] = r == 0 ? net.Rotation : Contracts.SpaceFormulas.Turn(now, new quaternion { value = new float4(-rest.value.x, -rest.value.y, -rest.value.z, rest.value.w) });
            }
        }
    }
}
