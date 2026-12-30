using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Leviathan.Contracts;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Leviathan.Water
{
    /// <summary>
    /// Puts Big Falls on the graphics card under the same names as the reef, so LvnFlow in the shaders works unchanged. The box holds the current at the river's flow of this moment. When the flow has
    /// changed by half a cubic metre a second, a worker thread fills it again and it goes up whole. New here: _LvnRiverSurface, the height of the river's surface (-1000 = dry), with _LvnRiverSurfaceMap
    /// (x and z of its south-west corner, and 1 / size), and _LvnFallStrips for the curtain. Main thread only.
    /// </summary>
    public sealed class RiverGpu : IDisposable
    {
        static readonly int BedId = Shader.PropertyToID("_LvnBedHeight"), SubstrateMapId = Shader.PropertyToID("_LvnSubstrate"), FloodId = Shader.PropertyToID("_LvnFlowFlood"), EbbId = Shader.PropertyToID("_LvnFlowEbb"), WaterId = Shader.PropertyToID("LvnWater"), SurfaceId = Shader.PropertyToID("_LvnRiverSurface"), SurfaceMapId = Shader.PropertyToID("_LvnRiverSurfaceMap"), StripsId = Shader.PropertyToID("_LvnFallStrips");
        readonly RiverWater water; readonly Texture2D bed, substrate, surface; readonly Texture3D flow; readonly GraphicsBuffer constants, strips; readonly WaterGpuConstants[] one = new WaterGpuConstants[1]; readonly float4[] box = new float4[RiverWater.BoxX * RiverWater.BoxY * RiverWater.BoxZ]; readonly half4[] halves; readonly float[] heights; readonly RiverField.Strip[] fall;
        Task work; float made = -1, making;

        public RiverGpu(RiverWater water)
        {
            this.water = water; int n = water.Bed.Resolution; float step = water.Bed.Size / (n - 1), half = water.Bed.Size / 2; var ground = new float[n * n]; var kinds = new byte[n * n]; for (int j = 0; j < n; j++) for (int i = 0; i < n; i++) { float x = i * step - half, z = j * step - half; ground[j * n + i] = water.Bed.HeightAt(x, z); kinds[j * n + i] = (byte)water.Bottom.At(x, z); }
            bed = Map("LvnBedHeight", n, n, GraphicsFormat.R32_SFloat, FilterMode.Bilinear); bed.SetPixelData(ground, 0); bed.Apply(false, true); substrate = Map("LvnSubstrate", n, n, GraphicsFormat.R8_UInt, FilterMode.Point); substrate.SetPixelData(kinds, 0); substrate.Apply(false, true);
            surface = Map("LvnRiverSurface", water.River.Nx, water.River.Nz, GraphicsFormat.R32_SFloat, FilterMode.Point); heights = new float[water.River.Nx * water.River.Nz]; halves = new half4[box.Length]; fall = new RiverField.Strip[water.River.Nx];
            flow = new Texture3D(RiverWater.BoxX, RiverWater.BoxY, RiverWater.BoxZ, GraphicsFormat.R16G16B16A16_SFloat, TextureCreationFlags.None) { name = "LvnRiverFlow", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
            constants = new GraphicsBuffer(GraphicsBuffer.Target.Constant, 1, Marshal.SizeOf<WaterGpuConstants>()); strips = new GraphicsBuffer(GraphicsBuffer.Target.Structured, fall.Length, Marshal.SizeOf<RiverField.Strip>()); making = water.State.Flow; Fill(); Send(); Upload();
        }
        static Texture2D Map(string name, int w, int h, GraphicsFormat f, FilterMode filter) => new Texture2D(w, h, f, TextureCreationFlags.None) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = filter, hideFlags = HideFlags.HideAndDontSave };

        void Fill()
        {
            water.FillBox(making, box, 0, RiverWater.BoxZ); for (int i = 0; i < box.Length; i++) halves[i] = new half4(box[i]); water.FillSurface(making, heights); for (int i = 0; i < fall.Length; i++) fall[i] = water.River.FallAt(i, making);
        }
        void Send() { flow.SetPixelData(halves, 0); flow.Apply(false, false); surface.SetPixelData(heights, 0); surface.Apply(false, false); strips.SetData(fall); made = making; }

        /// <summary>Once a frame, after the simulation has stepped and before anything draws.</summary>
        public void Upload()
        {
            if (work != null && work.IsCompleted) { var done = work; work = null; done.GetAwaiter().GetResult(); Send(); }
            if (work == null && Math.Abs(water.State.Flow - made) > .5f) { making = water.State.Flow; work = Task.Run(Fill); }
            one[0] = water.Constants; constants.SetData(one); Shader.SetGlobalConstantBuffer(WaterId, constants, 0, constants.stride); Shader.SetGlobalTexture(BedId, bed); Shader.SetGlobalTexture(SubstrateMapId, substrate); Shader.SetGlobalTexture(FloodId, flow); Shader.SetGlobalTexture(EbbId, flow); Shader.SetGlobalTexture(SurfaceId, surface); Shader.SetGlobalBuffer(StripsId, strips);
            var r = water.River; Shader.SetGlobalVector(SurfaceMapId, new Vector4(r.X0 - r.Cell / 2, r.Z0 - r.Cell / 2, 1 / (r.Nx * r.Cell), 1 / (r.Nz * r.Cell)));
        }
        public void Dispose() { try { work?.Wait(); } catch (AggregateException) { } constants.Dispose(); strips.Dispose(); foreach (UnityEngine.Object o in new UnityEngine.Object[] { bed, substrate, surface, flow }) if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }
    }
}
