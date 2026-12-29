using System;

namespace Leviathan.Electronics
{
    /// <summary>
    /// One sound beam, worked out from the size of the transducer and the pitch of the sound. A round face makes a cone. A long thin face makes a fan that is
    /// narrow along the boat and wide across it. Sonar.compute holds the same Shape formulas.
    /// </summary>
    public readonly struct SonarBeam
    {
        public const float ConeFace = 0.040f, FanAlong = 0.085f, FanAcross = 0.0034f;
        const float Watts = 500;

        public readonly bool Fan; public readonly float KHz, Wavelength;
        /// <summary>Furthest direction that is listened to, as the sine of the angle, along the boat and across it. Past the first side lobe.</summary>
        public readonly float SinAlong, SinAcross;
        /// <summary>The beam seen as one evenly loud patch of sky, in steradians, out and back.</summary>
        public readonly float SolidAngle;
        /// <summary>Shortest distance at which two echoes can be told apart.</summary>
        public readonly float PulseM;
        /// <summary>Noise of the water and the receiver over the loudness of the ping at 1 m, as a share of power.</summary>
        public readonly float Noise;

        public SonarBeam(bool fan, float kHz)
        {
            Fan = fan; KHz = kHz; Wavelength = SeaSound.UnitSpeed / (kHz * 1000);
            if (fan) { SinAlong = Math.Min(0.9f, 2 * Wavelength / FanAlong); SinAcross = Math.Min(0.87f, 2 * Wavelength / FanAcross); }
            else SinAlong = SinAcross = Math.Min(0.87f, 7.0156f * Wavelength / (float)(Math.PI * ConeFace));
            float band = Math.Min(0.3f * kHz, 90) * 1000; PulseM = SeaSound.UnitSpeed / (2 * band);

            // Add the beam up over all directions: once out and back for the water's own echo, once one way for how much noise the shape keeps out.
            const int n = 600; double both = 0, once = 0;
            for (int i = 0; i < n; i++) for (int j = 0; j < n; j++)
            {
                double u = (i + 0.5) / n * SinAlong, v = (j + 0.5) / n * SinAcross, s = u * u + v * v; if (s >= 0.98 || (!fan && s > SinAlong * SinAlong)) continue;
                double w = Shape(fan, Wavelength, (float)u, (float)v), a = 4.0 * SinAlong * SinAcross / (n * (double)n) / Math.Sqrt(1 - s); both += w * w * a; once += w * a;
            }
            SolidAngle = (float)both;
            double focus = 10 * Math.Log10(4 * Math.PI / once), loud = 170.8 + 10 * Math.Log10(Watts) + focus - 3;          // dB re 1 micropascal at 1 m
            double noise = -15 + 20 * Math.Log10(kHz) + 10 * Math.Log10(band) + 10 - focus;                                 // heat noise of the water, and 10 dB for the receiver
            Noise = (float)Math.Pow(10, (noise - loud) / 10);
        }

        /// <summary>Loudness towards a direction, one way, 1 on the axis. u and v are sines of the angles along and across.</summary>
        public static float Shape(bool fan, float wavelength, float u, float v)
        {
            if (fan) { double a = Sinc(Math.PI * FanAlong * u / wavelength), b = Sinc(Math.PI * FanAcross * v / wavelength); return (float)(a * a * b * b); }
            double x = Math.PI * ConeFace * Math.Sqrt(u * u + v * v) / wavelength; if (x < 1e-3) return 1; double j = 2 * J1(x) / x; return (float)(j * j);
        }
        static double Sinc(double x) => Math.Abs(x) < 1e-4 ? 1 : Math.Sin(x) / x;

        /// <summary>Bessel function of the first kind, order one. Abramowitz and Stegun 9.4.4 and 9.4.6.</summary>
        public static double J1(double x)
        {
            double t = x / 3; if (x <= 3) { t *= t; return x * (0.5 + t * (-0.56249985 + t * (0.21093573 + t * (-0.03954289 + t * (0.00443319 + t * (-0.00031761 + t * 0.00001109)))))); }
            t = 3 / x; double f = 0.79788456 + t * (0.00000156 + t * (0.01659667 + t * (0.00017105 + t * (-0.00249511 + t * (0.00113653 - t * 0.00020033)))));
            double p = x - 2.35619449 + t * (0.12499612 + t * (0.0000565 + t * (-0.00637879 + t * (0.00074348 + t * (0.00079824 - t * 0.00029166))))); return f * Math.Cos(p) / Math.Sqrt(x);
        }
    }
}
