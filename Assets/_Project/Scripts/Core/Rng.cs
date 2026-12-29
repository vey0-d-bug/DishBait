using System;

namespace Leviathan.Core
{
    /// <summary>Small deterministic generator, so that server, tests and asset forge agree for a given seed.</summary>
    public sealed class Rng
    {
        ulong s;
        public Rng(ulong seed) { s = seed * 0x9E3779B97F4A7C15UL + 0xD1B54A32D192ED03UL; if (s == 0) s = 1; Next(); Next(); }
        public ulong Next() { s ^= s >> 12; s ^= s << 25; s ^= s >> 27; return s * 0x2545F4914F6CDD1DUL; }
        public float Value => (Next() >> 40) / (float)(1UL << 24);
        public float Range(float a, float b) => a + (b - a) * Value;
        public int Int(int minInclusive, int maxExclusive) => minInclusive + (int)(Next() % (ulong)Math.Max(1, maxExclusive - minInclusive));
        public bool Chance(float p) => Value < p;
        public float Gaussian()
        {
            double u = Math.Max(1e-7, Value), v = Value;
            return (float)(Math.Sqrt(-2.0 * Math.Log(u)) * Math.Cos(2.0 * Math.PI * v));
        }
        public T Pick<T>(System.Collections.Generic.IReadOnlyList<T> list) => list[Int(0, list.Count)];
    }
}
