using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Leviathan.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Water.Tests
{
    /// <summary>Only what needs Unity: loading, the graphics card, and time on Unity's own runtime. The physics is checked without Unity by Tools/water (command "check").</summary>
    public class WaterInUnityTests
    {
        sealed class Nothing<T> : IEventStream<T> where T : unmanaged { public void Post(in T e) { } public int Read(ref long cursor, Span<T> into, out int missed) { missed = 0; return 0; } }
        sealed class Context : IWaterContext, ISkySource
        {
            public WorldSession Session => new WorldSession { WorldNumber = 1 }; public IEventStream<OdorPuffEmit> Odors { get; } = new Nothing<OdorPuffEmit>(); public IEventSink<AcousticImpulseEvent> Sounds { get; } = new Nothing<AcousticImpulseEvent>(); public int CopyBoats(Span<BoatState> into) => 0;
            public double ClockSeconds => 11 * 3600; public WeatherState Weather => WeatherState.Of(WeatherPreset.ClearDay);
        }

        static ReefWater Water()
        {
            string path = "Assets/StreamingAssets/World/jersey.lvh"; if (!File.Exists(path)) Assert.Ignore("the world isn't built on this PC");
            var c = new Context(); return ReefWater.Create(c, c, Bathymetry.Load(path), 7);
        }

        [Test] public void Baked_files_load_and_water_moves()
        {
            var w = Water(); w.Step(SimLoops.Macro, 0, 1); w.Step(SimLoops.Meso, 0, .016f); var s = w.Sample(new float3(60, -15, 60)); float speed = math.length(s.Flow);
            Assert.That(speed, Is.InRange(.001f, .5f)); Assert.That(s.TempC, Is.InRange(12f, 26f)); Assert.That(s.Substrate, Is.Not.EqualTo(SubstrateId.None));
        }

        [Test] public void Constants_fit_a_constant_buffer() => Assert.That(Marshal.SizeOf<WaterGpuConstants>() % 16, Is.Zero);

        [Test] public void Graphics_card_gets_the_maps()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("no graphics card in this run");
            var w = Water(); using var g = new WaterGpu(w); var bed = Shader.GetGlobalTexture("_LvnBedHeight"); var flood = (Texture3D)Shader.GetGlobalTexture("_LvnFlowFlood");
            Assert.That(bed.width, Is.EqualTo(w.Bed.Resolution)); Assert.That(flood.width, Is.EqualTo(w.Currents.Nx)); Assert.That(flood.depth, Is.EqualTo(w.Currents.Nz));
        }

        [Test] public void Own_work_fits_its_half_millisecond()
        {
            var w = Water(); for (int i = 0; i < 60; i++) w.Step(SimLoops.Meso, i / 60.0, 1 / 60f); var t = Stopwatch.StartNew();
            for (int i = 0; i < 600; i++) { double now = 1 + i / 60.0; if (i % 60 == 0) w.Step(SimLoops.Macro, now, 1); if (i % 6 == 0) w.Step(SimLoops.Odor, now, .1f); w.Step(SimLoops.Meso, now, 1 / 60f); }
            double ms = t.Elapsed.TotalMilliseconds / 600; TestContext.WriteLine($"{ms:0.000} ms a tick, without scent"); Assert.That(ms, Is.LessThan(.5));
        }
    }
}
