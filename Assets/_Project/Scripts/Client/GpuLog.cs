using System.Collections.Generic;
using System.Linq;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Averages the GPU time of every render marker and writes the longest to the log. Needs a development build and -gpulog.</summary>
    public sealed class GpuLog : MonoBehaviour
    {
        readonly List<(string name, ProfilerRecorder r)> all = new(); readonly Dictionary<string, double> sum = new(); int frames; float next;
        void Start()
        {
            var h = new List<ProfilerRecorderHandle>(); ProfilerRecorderHandle.GetAvailable(h);
            foreach (var x in h) { var d = ProfilerRecorderHandle.GetDescription(x); if ((d.Flags & MarkerFlags.SampleGPU) == 0) continue; all.Add((d.Name, new ProfilerRecorder(x, 1, ProfilerRecorderOptions.GpuRecorder | ProfilerRecorderOptions.WrapAroundWhenCapacityReached | ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.StartImmediately))); }
            Debug.Log($"[LVN] gpu log: {all.Count} of {h.Count} markers can be timed"); next = Time.unscaledTime + 6;
        }
        void Update()
        {
            frames++; foreach (var (n, r) in all) if (r.Valid) { sum.TryGetValue(n, out var o); sum[n] = o + r.LastValue * 1e-6; }
            if (Time.unscaledTime < next || frames < 30) return; next = Time.unscaledTime + 4; Debug.Log("[LVN] gpu ms per frame, passes nest: " + string.Join(", ", sum.OrderByDescending(p => p.Value).Take(40).Select(p => $"{p.Key} {p.Value / frames:0.0}"))); sum.Clear(); frames = 0;
        }
        void OnDestroy() { foreach (var (_, r) in all) r.Dispose(); }
    }
}
