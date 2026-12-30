using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Leviathan.Core;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using BoatState = Leviathan.Contracts.BoatState;

namespace Leviathan.Client
{
    /// <summary>
    /// The sea as it is drawn, for line, net and fish: they meet the water the player sees, and the boats ride the same waves already. Once a frame the drawn
    /// water is looked up on a small grid round every boat. The steps of the simulation read between its points, and between the last frame and this one.
    /// </summary>
    public sealed class DrawnSea : ISurfaceField, IDisposable
    {
        const int N = 13; const float Cell = 1.6f, Fade = 4; // 19 m square round each boat; beyond it the water evens out to calm over 4 m
        sealed class Patch { public uint Id; public int X, Z; public float[] Was = new float[N * N], Now = new float[N * N]; public bool Known, Seen; }
        readonly List<Patch> patches = new(); readonly float[] spare = new float[N * N]; double wasAt, nowAt; NativeArray<float3> ask, found, normal, candidate, way; NativeArray<float> error; NativeArray<int> steps;

        /// <summary>Milliseconds the last lookup took, and the average. It may cost 0.3 at most.</summary>
        public double LastMs { get; private set; } public double AverageMs { get; private set; }
        /// <summary>at is the simulation time that belongs to this picture. False when the drawn water can't be read just now; the caller then uses the reef water's own waves.</summary>
        public bool Refresh(WaterSurface water, ReadOnlySpan<BoatState> boats, double at)
        {
            var search = new WaterSimSearchData(); if (water == null || boats.Length == 0 || !water.FillWaterSearchData(ref search)) { patches.Clear(); return false; } var clock = System.Diagnostics.Stopwatch.StartNew(); wasAt = nowAt; nowAt = at; Room(boats.Length * N * N); foreach (var p in patches) p.Seen = false; int n = 0;
            foreach (var b in boats)
            {
                Patch p = null; foreach (var q in patches) if (q.Id == b.BoatId) p = q; if (p == null) patches.Add(p = new Patch { Id = b.BoatId }); p.Seen = true; int x = (int)math.round(b.Position.x / Cell) - N / 2, z = (int)math.round(b.Position.z / Cell) - N / 2;
                // The grid stays put in the world and moves on by whole cells, so the last picture's heights are still good where the two overlap.
                (p.Was, p.Now) = (p.Now, p.Was); int dx = x - p.X, dz = z - p.Z; if (p.Known && (dx != 0 || dz != 0)) { Array.Copy(p.Was, spare, spare.Length); for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) p.Was[j * N + i] = spare[Math.Clamp(j + dz, 0, N - 1) * N + Math.Clamp(i + dx, 0, N - 1)]; } p.X = x; p.Z = z;
                for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) ask[n++] = new float3((x + i) * Cell, 0, (z + j) * Cell);
            }
            new WaterSimulationSearchJob { simSearchData = search, targetPositionWSBuffer = ask, startPositionWSBuffer = ask, error = .01f, maxIterations = 6, includeDeformation = false, excludeSimulation = false, outputNormal = false, projectedPositionWSBuffer = found, normalWSBuffer = normal, candidateLocationWSBuffer = candidate, directionBuffer = way, errorBuffer = error, stepCountBuffer = steps }.Schedule(n, 32).Complete();
            n = 0; foreach (var b in boats) foreach (var p in patches) if (p.Id == b.BoatId) { for (int i = 0; i < N * N; i++) p.Now[i] = found[n++].y; if (!p.Known) { Array.Copy(p.Now, p.Was, p.Now.Length); p.Known = true; } }
            patches.RemoveAll(p => !p.Seen); LastMs = clock.Elapsed.TotalMilliseconds; AverageMs = AverageMs == 0 ? LastMs : AverageMs + (LastMs - AverageMs) * .02; return true;
        }
        void Room(int n) { if (ask.IsCreated && ask.Length >= n) return; Dispose(); ask = new(n, Allocator.Persistent); found = new(n, Allocator.Persistent); normal = new(n, Allocator.Persistent); candidate = new(n, Allocator.Persistent); way = new(n, Allocator.Persistent); error = new(n, Allocator.Persistent); steps = new(n, Allocator.Persistent); }
        public void Dispose() { if (!ask.IsCreated) return; ask.Dispose(); found.Dispose(); normal.Dispose(); candidate.Dispose(); way.Dispose(); error.Dispose(); steps.Dispose(); }

        /// <summary>Only reads, so several threads may ask at once while no picture is being looked up.</summary>
        public SurfaceSample Sample(float x, float z, double time)
        {
            Patch best = null; float least = float.MaxValue; foreach (var p in patches) { float mx = (p.X + N / 2) * Cell - x, mz = (p.Z + N / 2) * Cell - z, d = mx * mx + mz * mz; if (p.Known && d < least) { least = d; best = p; } } if (best == null) return new SurfaceSample { Normal = new float3(0, 1, 0) };
            float u = x / Cell - best.X, v = z / Cell - best.Z, cu = Math.Clamp(u, 0, N - 1.001f), cv = Math.Clamp(v, 0, N - 1.001f), off = MathF.Sqrt((u - cu) * (u - cu) + (v - cv) * (v - cv)) * Cell, share = Math.Clamp(1 - off / Fade, 0, 1); int i = (int)cu, j = (int)cv; float fu = cu - i, fv = cv - j;
            double span = nowAt - wasAt; float t = span > 1e-6 ? (float)Math.Clamp((time - wasAt) / span, 0, 1) : 1; float H(int a, int b) { int k = b * N + a; return best.Was[k] + (best.Now[k] - best.Was[k]) * t; } float V(int a, int b) { int k = b * N + a; return best.Now[k] - best.Was[k]; }
            float h00 = H(i, j), h10 = H(i + 1, j), h01 = H(i, j + 1), h11 = H(i + 1, j + 1), low = h00 + (h10 - h00) * fu, high = h01 + (h11 - h01) * fu, sx = ((h10 - h00) * (1 - fv) + (h11 - h01) * fv) / Cell, sz = (high - low) / Cell, rise = span > 1e-6 ? ((V(i, j) * (1 - fu) + V(i + 1, j) * fu) * (1 - fv) + (V(i, j + 1) * (1 - fu) + V(i + 1, j + 1) * fu) * fv) / (float)span : 0;
            return new SurfaceSample { Height = (low + (high - low) * fv) * share, Normal = math.normalize(new float3(-sx * share, 1, -sz * share)), OrbitalVelocity = new float3(0, rise * share, 0) };
        }
    }
}
