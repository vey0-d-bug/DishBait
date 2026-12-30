using System;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Leviathan.Water
{
    /// <summary>
    /// Puts the reef's water on the graphics card under the shared names, so the picture, the sonar and the fish all read the same water. The maps go up once; the constants go up once a frame.
    /// Main thread only. Works for any number of cameras and eyes, because nothing here depends on the view.
    /// </summary>
    public sealed class WaterGpu : IDisposable
    {
        static readonly int BedId = Shader.PropertyToID("_LvnBedHeight"), SubstrateMapId = Shader.PropertyToID("_LvnSubstrate"), FloodId = Shader.PropertyToID("_LvnFlowFlood"), EbbId = Shader.PropertyToID("_LvnFlowEbb"), WaterId = Shader.PropertyToID("LvnWater");
        readonly ReefWater water; readonly Texture2D bed, substrate; readonly Texture3D flood, ebb; readonly GraphicsBuffer constants; readonly WaterGpuConstants[] one = new WaterGpuConstants[1];

        public WaterGpu(ReefWater water)
        {
            this.water = water; int n = water.Bed.Resolution; float step = water.Bed.Size / (n - 1), half = water.Bed.Size / 2;
            var heights = new float[n * n]; var kinds = new byte[n * n];
            for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
                {
                    float x = i * step - half, z = j * step - half; heights[j * n + i] = water.Bed.HeightAt(x, z);
                    kinds[j * n + i] = (byte)(water.Wrecks.Covers(x, z) ? SubstrateId.ArtificialReef : water.Bottom.At(x, z));
                }
            bed = new Texture2D(n, n, GraphicsFormat.R32_SFloat, TextureCreationFlags.None) { name = "LvnBedHeight", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave }; bed.SetPixelData(heights, 0); bed.Apply(false, true);
            substrate = new Texture2D(n, n, GraphicsFormat.R8_UNorm, TextureCreationFlags.None) { name = "LvnSubstrate", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave }; substrate.SetPixelData(kinds, 0); substrate.Apply(false, true);
            flood = Box("LvnFlowFlood", water.Currents.BoxFlood); ebb = Box("LvnFlowEbb", water.Currents.BoxEbb);
            constants = new GraphicsBuffer(GraphicsBuffer.Target.Constant, 1, Marshal.SizeOf<WaterGpuConstants>()); Upload();
        }

        Texture3D Box(string name, short[] from)
        {
            var f = water.Currents; var halves = new half[from.Length]; for (int i = 0; i < from.Length; i++) halves[i] = new half(from[i] / FlowField.Units);
            var t = new Texture3D(f.Nx, f.Ny, f.Nz, GraphicsFormat.R16G16B16A16_SFloat, TextureCreationFlags.None) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixelData(halves, 0); t.Apply(false, true); return t;
        }

        /// <summary>Once a frame, after the simulation has stepped and before anything draws.</summary>
        public void Upload()
        {
            one[0] = water.Constants; constants.SetData(one); Shader.SetGlobalConstantBuffer(WaterId, constants, 0, constants.stride);
            Shader.SetGlobalTexture(BedId, bed); Shader.SetGlobalTexture(SubstrateMapId, substrate); Shader.SetGlobalTexture(FloodId, flood); Shader.SetGlobalTexture(EbbId, ebb);
        }

        public void Dispose() { constants.Dispose(); foreach (UnityEngine.Object o in new UnityEngine.Object[] { bed, substrate, flood, ebb }) if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o); }
    }
}
