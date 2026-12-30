using System;
using System.IO;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Leviathan.Core;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Leviathan.Water.Tests
{
    /// <summary>Big Falls, only what needs Unity: loading and the graphics card. The water itself is checked without Unity by Tools/water (command "falls-check").</summary>
    public class RiverInUnityTests
    {
        sealed class Nothing<T> : IEventStream<T> where T : unmanaged { public void Post(in T e) { } public int Read(ref long cursor, Span<T> into, out int missed) { missed = 0; return 0; } }
        sealed class Context : IWaterContext, ISkySource
        {
            public WorldSession Session => new WorldSession { WorldNumber = 1 }; public IEventStream<OdorPuffEmit> Odors { get; } = new Nothing<OdorPuffEmit>(); public IEventSink<AcousticImpulseEvent> Sounds { get; } = new Nothing<AcousticImpulseEvent>(); public int CopyBoats(Span<BoatState> into) => 0;
            public double ClockSeconds => 9 * 3600; public WeatherState Weather => WeatherState.Of(WeatherPreset.ClearDay);
        }

        static RiverWater Water()
        {
            string path = "Assets/StreamingAssets/World/bigfalls.lvh"; if (!File.Exists(path)) Assert.Ignore("the ground of Big Falls isn't built on this PC: python Tools/water/bigfalls.py");
            var c = new Context(); return RiverWater.Create(c, c, Bathymetry.Load(path), 7);
        }

        [Test] public void Baked_files_load_and_the_river_runs_south() { var w = Water(); Assert.That(w.Sample(new float3(5, -.5f, 0)).Flow.z, Is.InRange(-3f, -.2f)); Assert.That(w.Sample(0, 0, 0).Height, Is.InRange(-.1f, .1f)); }

        [Test] public void Graphics_card_gets_the_river()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("no graphics card in this run"); var w = Water(); using var g = new RiverGpu(w); var flow = (Texture3D)Shader.GetGlobalTexture("_LvnFlowFlood");
            Assert.That(flow.width, Is.EqualTo(RiverWater.BoxX)); Assert.That(Shader.GetGlobalTexture("_LvnRiverSurface").width, Is.EqualTo(w.River.Nx)); Assert.That(Marshal.SizeOf<FallStrip>(), Is.EqualTo(FallStrip.SizeInBytes));
        }
    }
}
