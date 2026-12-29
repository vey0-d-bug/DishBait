using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>Averages the GPU time of every HDRP pass and writes the longest to the log. Needs a development build and -gpulog.</summary>
    public sealed class GpuLog : MonoBehaviour
    {
        readonly List<(string name, ProfilingSampler s)> all = new(); readonly Dictionary<string, (float gpu, float cpu, int calls)> sum = new(); int frames; float next;
        void Start()
        {
            var type = typeof(HDRenderPipeline).Assembly.GetType("UnityEngine.Rendering.HighDefinition.HDProfileId"); if (type == null) { Debug.LogWarning("[LVN] gpu log: no pass list"); return; }
            var get = typeof(ProfilingSampler).GetMethods(BindingFlags.Public | BindingFlags.Static).First(m => m.Name == "Get" && m.IsGenericMethod).MakeGenericMethod(type);
            foreach (var v in Enum.GetValues(type)) if (get.Invoke(null, new[] { v }) is ProfilingSampler s) { s.enableRecording = true; all.Add((v.ToString(), s)); } next = Time.unscaledTime + 6;
        }
        void Update()
        {
            frames++; foreach (var (n, s) in all) { sum.TryGetValue(n, out var o); sum[n] = (o.gpu + s.gpuElapsedTime, o.cpu + s.inlineCpuElapsedTime, o.calls + s.gpuSampleCount); }
            if (Time.unscaledTime < next || frames < 30) return; next = Time.unscaledTime + 4; Debug.Log("[LVN] gpu ms per frame, passes nest: " + string.Join(", ", sum.OrderByDescending(p => p.Value.gpu).Take(34).Select(p => $"{p.Key} {p.Value.gpu / frames:0.0}"))); sum.Clear(); frames = 0;
        }
    }
}
