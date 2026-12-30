// Stand-in for the part of UnityEngine that the sonar uses. Shaders really run, through Vulkan, on a graphics card or on the processor.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace UnityEngine
{
    public struct Vector4 { public float x, y, z, w; public Vector4(float x, float y, float z, float w) { this.x = x; this.y = y; this.z = z; this.w = w; } }
    public static class Debug { public static readonly List<string> Lines = new List<string>(); public static void Log(object o) => Lines.Add("log " + o); public static void LogWarning(object o) => Lines.Add("warning " + o); public static void LogError(object o) => Lines.Add("error " + o); }
    public enum TextureWrapMode { Repeat, Clamp } public enum FilterMode { Point, Bilinear } public enum RenderTextureFormat { ARGBHalf, RFloat } public enum RenderTextureReadWrite { Linear } public enum TextureFormat { RFloat, RGBAFloat }
    public abstract class Texture { public string name; public int width, height; public TextureWrapMode wrapMode; public FilterMode filterMode; internal Gpu.Image Image; }
    public sealed class RenderTexture : Texture
    {
        public bool enableRandomWrite; readonly int channels; public RenderTexture(int w, int h, int depth, RenderTextureFormat f, RenderTextureReadWrite rw) { width = w; height = h; channels = f == RenderTextureFormat.ARGBHalf ? 4 : 1; }
        public bool Create() { Image ??= new Gpu.Image(width, height, channels, false); return true; } public bool IsCreated() => Image != null; public void Release() { Image?.Free(); Image = null; } internal int Channels => channels;
    }
    public sealed class Texture2D : Texture
    {
        readonly bool bytes; public Texture2D(int w, int h, TextureFormat f, bool mips, bool linear) { width = w; height = h; } public Texture2D(int w, int h, Experimental.Rendering.GraphicsFormat f, Experimental.Rendering.TextureCreationFlags c) { width = w; height = h; bytes = true; }
        byte[] data; public void SetPixelData<T>(T[] a, int mip) where T : unmanaged { var b = MemoryMarshal.AsBytes(a.AsSpan()); if (!bytes) { data = b.ToArray(); return; } var u = new float[b.Length]; for (int i = 0; i < u.Length; i++) u[i] = b[i] / 255f; data = MemoryMarshal.AsBytes(u.AsSpan()).ToArray(); }
        public void Apply(bool mips, bool drop) { Image ??= new Gpu.Image(width, height, 1, false); Image.Write(data); }
    }
    public sealed class GraphicsBuffer
    {
        [Flags] public enum Target { Structured = 16, Constant = 1024 } public readonly int count, stride; internal Gpu.Buffer Buffer;
        public GraphicsBuffer(Target t, int count, int stride) { this.count = count; this.stride = stride; Buffer = new Gpu.Buffer((ulong)(count * stride), t == Target.Constant); }
        public void SetData<T>(T[] a) where T : unmanaged => SetData(a, 0, 0, a.Length); public void SetData<T>(List<T> a) where T : unmanaged => SetData(a.ToArray());
        public void SetData<T>(T[] a, int from, int to, int n) where T : unmanaged { var s = MemoryMarshal.AsBytes(a.AsSpan(from, n)); int at = to * Marshal.SizeOf<T>(); if (at + s.Length > count * stride) throw new ArgumentException("more data than the buffer holds"); s.CopyTo(Buffer.Map().Slice(at)); }
        public void GetData<T>(T[] a) where T : unmanaged => Buffer.Map().Slice(0, a.Length * Marshal.SizeOf<T>()).CopyTo(MemoryMarshal.AsBytes(a.AsSpan())); public void Release() { Buffer?.Free(); Buffer = null; }
    }
    public static class Shader
    {
        internal static readonly Dictionary<string, Texture> Textures = new Dictionary<string, Texture>(); internal static readonly Dictionary<string, GraphicsBuffer> Constants = new Dictionary<string, GraphicsBuffer>();
        public static void SetGlobalTexture(string n, Texture t) => Textures[n] = t; public static Texture GetGlobalTexture(string n) => Textures.TryGetValue(n, out var t) ? t : null; public static void SetGlobalConstantBuffer(string n, GraphicsBuffer b, int offset, int size) => Constants[n] = b;
    }
    public sealed class ComputeShader
    {
        readonly List<Gpu.Kernel> kernels = new List<Gpu.Kernel>(); readonly List<Dictionary<string, object>> bound = new List<Dictionary<string, object>>(); readonly Dictionary<string, byte[]> values = new Dictionary<string, byte[]>();
        public ComputeShader(string path)
        {
            string text = Flat(path, new HashSet<string>()); foreach (Match m in Regex.Matches(text, @"#pragma kernel (\w+)")) { kernels.Add(new Gpu.Kernel(Regex.Replace(text, @"#pragma (kernel|use_dxc).*", ""), m.Groups[1].Value)); bound.Add(new Dictionary<string, object>()); }
        }
        static string Flat(string path, HashSet<string> seen) { path = Path.GetFullPath(path); if (!seen.Add(path)) return ""; return Regex.Replace(File.ReadAllText(path), "#include \"(.+?)\"", m => Flat(Path.Combine(Path.GetDirectoryName(path), m.Groups[1].Value), seen)); }
        public int FindKernel(string n) { int i = kernels.FindIndex(k => k.Name == n); if (i < 0) throw new ArgumentException("no kernel " + n); return i; }
        public void SetInt(string n, int v) => values[n] = BitConverter.GetBytes(v); public void SetFloat(string n, float v) => values[n] = BitConverter.GetBytes(v); public void SetVector(string n, Vector4 v) => values[n] = MemoryMarshal.AsBytes(new[] { v }.AsSpan()).ToArray();
        public void SetBuffer(int k, string n, GraphicsBuffer b) => bound[k][n] = b; public void SetTexture(int k, string n, Texture t) => bound[k][n] = t;
        public double LastMs(int k) => kernels[k].Ms;
        public void Dispatch(int k, int x, int y, int z) => kernels[k].Run(x, y, z, n => bound[k].TryGetValue(n, out var o) ? o is GraphicsBuffer b ? b.Buffer : (object)((Texture)o).Image : Shader.Textures.TryGetValue(n, out var t) ? t.Image : Shader.Constants.TryGetValue(n, out var c) ? c.Buffer : null, values, k == kernels.Count - 1); // the last pass of a ping: by then every number must have been set
    }
}
namespace UnityEngine.Experimental.Rendering { public enum GraphicsFormat { R8_UNorm } public enum TextureCreationFlags { None } }
namespace UnityEngine.Rendering
{
    public struct NativeView<T> where T : unmanaged { readonly byte[] d; public NativeView(byte[] a) { d = a; } public T this[int i] => MemoryMarshal.Cast<byte, T>(d)[i]; public T[] ToArray() => MemoryMarshal.Cast<byte, T>(d).ToArray(); }
    public struct AsyncGPUReadbackRequest { internal byte[] Data; public bool hasError => false; public NativeView<T> GetData<T>() where T : unmanaged => new NativeView<T>(Data); public void WaitForCompletion() { } }
    public static class AsyncGPUReadback
    { public static void WaitAllRequests() { }
        public static AsyncGPUReadbackRequest Request(GraphicsBuffer b, Action<AsyncGPUReadbackRequest> done) { var r = new AsyncGPUReadbackRequest { Data = b.Buffer.Map().ToArray() }; done(r); return r; }
        public static AsyncGPUReadbackRequest Request(Texture t, int mip, TextureFormat f = TextureFormat.RFloat) => new AsyncGPUReadbackRequest { Data = t.Image.Read() };
    }
}
namespace UnityEditor
{
    public static class AssetDatabase
    {
        static string Here([System.Runtime.CompilerServices.CallerFilePath] string f = null) => Path.GetDirectoryName(f);
        public static T LoadAssetAtPath<T>(string p) where T : class => new UnityEngine.ComputeShader(Path.Combine(Here(), "../..", p)) as T;
    }
}
