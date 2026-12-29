// A very small Vulkan layer: buffers, pictures and compute shaders, one at a time, each waited for. Slow and simple on purpose.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Silk.NET.Core.Native;
using Silk.NET.Vulkan;
using Vortice.Dxc;

public static unsafe class Gpu
{
    static readonly Vk vk = Vk.GetApi(); static readonly Device dev; static readonly Queue queue; static readonly CommandPool pool; static readonly PhysicalDeviceMemoryProperties memory; public static readonly string Name;
    static void Ok(Result r) { if (r != Result.Success) throw new Exception("Vulkan: " + r); }

    static Gpu()
    {
        var app = new ApplicationInfo { SType = StructureType.ApplicationInfo, ApiVersion = Vk.Version12 }; var ici = new InstanceCreateInfo { SType = StructureType.InstanceCreateInfo, PApplicationInfo = &app }; Instance inst; Ok(vk.CreateInstance(&ici, null, &inst));
        uint n = 0; vk.EnumeratePhysicalDevices(inst, &n, null); var all = new PhysicalDevice[n]; fixed (PhysicalDevice* p = all) Ok(vk.EnumeratePhysicalDevices(inst, &n, p)); var pd = all[0]; vk.GetPhysicalDeviceProperties(pd, out var props); Name = SilkMarshal.PtrToString((nint)props.DeviceName); vk.GetPhysicalDeviceMemoryProperties(pd, out memory);
        float one = 1; var q = new DeviceQueueCreateInfo { SType = StructureType.DeviceQueueCreateInfo, QueueCount = 1, PQueuePriorities = &one }; var f = new PhysicalDeviceFeatures { ShaderStorageImageReadWithoutFormat = true, ShaderStorageImageWriteWithoutFormat = true, ShaderInt64 = true, RobustBufferAccess = true };
        var dci = new DeviceCreateInfo { SType = StructureType.DeviceCreateInfo, QueueCreateInfoCount = 1, PQueueCreateInfos = &q, PEnabledFeatures = &f }; Device d; Ok(vk.CreateDevice(pd, &dci, null, &d)); dev = d; vk.GetDeviceQueue(dev, 0, 0, out queue);
        var pci = new CommandPoolCreateInfo { SType = StructureType.CommandPoolCreateInfo }; CommandPool cp; Ok(vk.CreateCommandPool(dev, &pci, null, &cp)); pool = cp;
    }
    static DeviceMemory Alloc(MemoryRequirements r, bool host)
    {
        var want = host ? MemoryPropertyFlags.HostVisibleBit | MemoryPropertyFlags.HostCoherentBit : MemoryPropertyFlags.DeviceLocalBit; for (int i = 0; i < memory.MemoryTypeCount; i++) if ((r.MemoryTypeBits & (1u << i)) != 0 && (memory.MemoryTypes[i].PropertyFlags & want) == want) { var a = new MemoryAllocateInfo { SType = StructureType.MemoryAllocateInfo, AllocationSize = r.Size, MemoryTypeIndex = (uint)i }; DeviceMemory m; Ok(vk.AllocateMemory(dev, &a, null, &m)); return m; }
        throw new Exception("no memory of that kind");
    }
    static void Submit(Action<CommandBuffer> record)
    {
        var a = new CommandBufferAllocateInfo { SType = StructureType.CommandBufferAllocateInfo, CommandPool = pool, CommandBufferCount = 1 }; CommandBuffer c; Ok(vk.AllocateCommandBuffers(dev, &a, &c)); var b = new CommandBufferBeginInfo { SType = StructureType.CommandBufferBeginInfo }; Ok(vk.BeginCommandBuffer(c, &b)); record(c); Ok(vk.EndCommandBuffer(c));
        var s = new SubmitInfo { SType = StructureType.SubmitInfo, CommandBufferCount = 1, PCommandBuffers = &c }; Ok(vk.QueueSubmit(queue, 1, &s, default)); Ok(vk.QueueWaitIdle(queue)); vk.FreeCommandBuffers(dev, pool, 1, &c);
    }

    public sealed class Buffer
    {
        internal readonly Silk.NET.Vulkan.Buffer B; readonly DeviceMemory m; readonly byte* at; internal readonly ulong Size; bool freed;
        public Buffer(ulong size, bool constant) { Size = size; var i = new BufferCreateInfo { SType = StructureType.BufferCreateInfo, Size = size, Usage = BufferUsageFlags.StorageBufferBit | BufferUsageFlags.UniformBufferBit | BufferUsageFlags.TransferSrcBit | BufferUsageFlags.TransferDstBit }; Silk.NET.Vulkan.Buffer b; Ok(vk.CreateBuffer(dev, &i, null, &b)); B = b; vk.GetBufferMemoryRequirements(dev, B, out var r); m = Alloc(r, true); Ok(vk.BindBufferMemory(dev, B, m, 0)); void* p; Ok(vk.MapMemory(dev, m, 0, size, 0, &p)); at = (byte*)p; Map().Clear(); }
        public Span<byte> Map() { if (freed) throw new ObjectDisposedException("buffer"); return new Span<byte>(at, (int)Size); } public void Free() { if (freed) return; freed = true; vk.DestroyBuffer(dev, B, null); vk.FreeMemory(dev, m, null); }
    }
    public sealed class Image
    {
        internal readonly Silk.NET.Vulkan.Image I; internal readonly ImageView View; readonly DeviceMemory m; readonly int w, h, bytes;
        public Image(int w, int h, int channels, bool whole)
        {
            this.w = w; this.h = h; bytes = w * h * channels * 4; var f = whole ? Format.R32Uint : channels == 4 ? Format.R32G32B32A32Sfloat : Format.R32Sfloat; var i = new ImageCreateInfo { SType = StructureType.ImageCreateInfo, ImageType = ImageType.Type2D, Format = f, Extent = new Extent3D((uint)w, (uint)h, 1), MipLevels = 1, ArrayLayers = 1, Samples = SampleCountFlags.Count1Bit, Tiling = ImageTiling.Optimal, Usage = ImageUsageFlags.SampledBit | ImageUsageFlags.StorageBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.TransferDstBit };
            Silk.NET.Vulkan.Image im; Ok(vk.CreateImage(dev, &i, null, &im)); I = im; vk.GetImageMemoryRequirements(dev, I, out var r); m = Alloc(r, false); Ok(vk.BindImageMemory(dev, I, m, 0)); var v = new ImageViewCreateInfo { SType = StructureType.ImageViewCreateInfo, Image = I, ViewType = ImageViewType.Type2D, Format = f, SubresourceRange = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, 0, 1) }; ImageView iv; Ok(vk.CreateImageView(dev, &v, null, &iv)); View = iv;
            Submit(c => { var b = new ImageMemoryBarrier { SType = StructureType.ImageMemoryBarrier, OldLayout = ImageLayout.Undefined, NewLayout = ImageLayout.General, Image = I, SubresourceRange = new ImageSubresourceRange(ImageAspectFlags.ColorBit, 0, 1, 0, 1), DstAccessMask = AccessFlags.ShaderWriteBit }; vk.CmdPipelineBarrier(c, PipelineStageFlags.TopOfPipeBit, PipelineStageFlags.AllCommandsBit, 0, 0, null, 0, null, 1, &b); });
        }
        BufferImageCopy All => new BufferImageCopy { ImageSubresource = new ImageSubresourceLayers(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new Extent3D((uint)w, (uint)h, 1) };
        public void Write(byte[] d) { var b = new Buffer((ulong)bytes, false); d.CopyTo(b.Map()); Submit(c => { var r = All; vk.CmdCopyBufferToImage(c, b.B, I, ImageLayout.General, 1, &r); }); b.Free(); }
        public byte[] Read() { var b = new Buffer((ulong)bytes, false); Submit(c => { var r = All; vk.CmdCopyImageToBuffer(c, I, ImageLayout.General, b.B, 1, &r); }); var a = b.Map().ToArray(); b.Free(); return a; }
        public void Free() { vk.DestroyImageView(dev, View, null); vk.DestroyImage(dev, I, null); vk.FreeMemory(dev, m, null); }
    }

    public sealed class Kernel
    {
        public readonly string Name; public double Ms; readonly Pipeline pipe; readonly PipelineLayout layout; readonly DescriptorSetLayout setLayout; readonly DescriptorSet set; readonly List<(string Name, uint Binding, DescriptorType Type)> slots = new List<(string, uint, DescriptorType)>(); readonly Dictionary<string, (int Offset, int Size)> globals = new Dictionary<string, (int, int)>(); readonly Buffer globalBuffer;
        public Kernel(string source, string entry)
        {
            Name = entry; Compile(source, "-T", "cs_6_0", "-E", entry, "-WX"); // the same compiler and language Unity uses on Windows
            var code = Compile(source, "-T", "cs_6_0", "-E", entry, "-spirv", "-fvk-use-dx-layout", "-fspv-target-env=vulkan1.1"); Reflect(MemoryMarshal.Cast<byte, uint>(code).ToArray(), out int size); if (size > 0) globalBuffer = new Buffer((ulong)size + 16, true);
            var b = slots.Select(s => new DescriptorSetLayoutBinding { Binding = s.Binding, DescriptorType = s.Type, DescriptorCount = 1, StageFlags = ShaderStageFlags.ComputeBit }).ToArray();
            fixed (DescriptorSetLayoutBinding* pb = b) { var i = new DescriptorSetLayoutCreateInfo { SType = StructureType.DescriptorSetLayoutCreateInfo, BindingCount = (uint)b.Length, PBindings = pb }; DescriptorSetLayout l; Ok(vk.CreateDescriptorSetLayout(dev, &i, null, &l)); setLayout = l; }
            fixed (DescriptorSetLayout* sl = &setLayout) { var i = new PipelineLayoutCreateInfo { SType = StructureType.PipelineLayoutCreateInfo, SetLayoutCount = 1, PSetLayouts = sl }; PipelineLayout l; Ok(vk.CreatePipelineLayout(dev, &i, null, &l)); layout = l; }
            ShaderModule sm; fixed (byte* p = code) { var i = new ShaderModuleCreateInfo { SType = StructureType.ShaderModuleCreateInfo, CodeSize = (nuint)code.Length, PCode = (uint*)p }; Ok(vk.CreateShaderModule(dev, &i, null, &sm)); }
            var name = (byte*)SilkMarshal.StringToPtr(entry); var ci = new ComputePipelineCreateInfo { SType = StructureType.ComputePipelineCreateInfo, Layout = layout, Stage = new PipelineShaderStageCreateInfo { SType = StructureType.PipelineShaderStageCreateInfo, Stage = ShaderStageFlags.ComputeBit, Module = sm, PName = name } }; Pipeline pi; Ok(vk.CreateComputePipelines(dev, default, 1, &ci, null, &pi)); pipe = pi;
            var sizes = slots.GroupBy(s => s.Type).Select(g => new DescriptorPoolSize(g.Key, (uint)g.Count())).ToArray(); DescriptorPool dp; fixed (DescriptorPoolSize* ps = sizes) { var i = new DescriptorPoolCreateInfo { SType = StructureType.DescriptorPoolCreateInfo, MaxSets = 1, PoolSizeCount = (uint)sizes.Length, PPoolSizes = ps }; Ok(vk.CreateDescriptorPool(dev, &i, null, &dp)); }
            fixed (DescriptorSetLayout* sl = &setLayout) { var i = new DescriptorSetAllocateInfo { SType = StructureType.DescriptorSetAllocateInfo, DescriptorPool = dp, DescriptorSetCount = 1, PSetLayouts = sl }; DescriptorSet ds; Ok(vk.AllocateDescriptorSets(dev, &i, &ds)); set = ds; }
        }
/// <summary>Calls the DirectX shader compiler by hand, because outside Windows it wants letters of four bytes, which the package gets wrong.</summary>
        static byte[] Compile(string source, params string[] args)
        {
            using var c = Dxc.CreateDxcCompiler<IDxcCompiler3>(); var text = Encoding.UTF8.GetBytes(source); int wide = OperatingSystem.IsWindows() ? 2 : 4; var a = args.Select(x => { var b = (wide == 2 ? Encoding.Unicode : Encoding.UTF32).GetBytes(x + "\0"); nint p = Marshal.AllocHGlobal(b.Length); Marshal.Copy(b, 0, p, b.Length); return p; }).ToArray(); var id = new Guid("58346CDA-DDE7-4497-9461-6F87AF5E0659"); void* r = null;
            fixed (byte* pt = text) fixed (nint* pa = a) { nint* buffer = stackalloc nint[3]; buffer[0] = (nint)pt; buffer[1] = text.Length; buffer[2] = 65001; void* self = (void*)c.NativePointer; int hr = ((delegate* unmanaged<void*, void*, nint*, uint, void*, Guid*, void**, int>)(*(void***)self)[3])(self, buffer, pa, (uint)a.Length, null, &id, &r); if (hr < 0) throw new Exception("compiler failed " + hr.ToString("X")); }
            foreach (var p in a) Marshal.FreeHGlobal(p); nint result = (nint)r; void* f(int slot) { void* b, o = (void*)result; ((delegate* unmanaged<void*, void**, int>)(*(void***)o)[slot])(o, &b); return b; } int status; ((delegate* unmanaged<void*, int*, int>)(*(void***)r)[3])(r, &status);
            byte[] Bytes(void* b) { if (b == null) return new byte[0]; void* at = ((delegate* unmanaged<void*, void*>)(*(void***)b)[3])(b); nuint n = ((delegate* unmanaged<void*, nuint>)(*(void***)b)[4])(b); return new Span<byte>(at, (int)n).ToArray(); }
            if (status < 0) throw new Exception(string.Join(" ", args) + "\n" + Encoding.UTF8.GetString(Bytes(f(5)))); return Bytes(f(4));
        }

        /// <summary>Reads from the compiled shader which buffers, pictures and numbers it uses.</summary>
        void Reflect(uint[] w, out int globalSize)
        {
            var names = new Dictionary<uint, string>(); var members = new Dictionary<(uint, uint), string>(); var binding = new Dictionary<uint, uint>(); var offset = new Dictionary<(uint, uint), uint>(); var op = new Dictionary<uint, uint[]>(); var vars = new List<uint[]>(); var block = new HashSet<uint>(); globalSize = 0; string Str(int at) { var b = MemoryMarshal.AsBytes(w.AsSpan(at)); return Encoding.UTF8.GetString(b.Slice(0, b.IndexOf((byte)0))); }
            for (int i = 5; i < w.Length;) { int n = (int)(w[i] >> 16); uint o = w[i] & 0xffff; if (o == 5) names[w[i + 1]] = Str(i + 2); else if (o == 6) members[(w[i + 1], w[i + 2])] = Str(i + 3); else if (o == 71 && w[i + 2] == 33) binding[w[i + 1]] = w[i + 3]; else if (o == 71 && w[i + 2] == 2) block.Add(w[i + 1]); else if (o == 72 && w[i + 3] == 35) offset[(w[i + 1], w[i + 2])] = w[i + 4]; else if (o >= 19 && o <= 33) op[w[i + 1]] = w.AsSpan(i, n).ToArray(); else if (o == 59) vars.Add(w.AsSpan(i, n).ToArray()); i += n; }
            int Size(uint t) { var d = op[t]; uint o = d[0] & 0xffff; return o == 23 ? Size(d[2]) * (int)d[3] : 4; }
            foreach (var v in vars)
            {
                uint id = v[2], storage = v[3]; if (!binding.TryGetValue(id, out uint b)) continue; uint type = op[v[1]][3]; var d = op[type]; uint o = d[0] & 0xffff; DescriptorType k = storage == 2 && block.Contains(type) && names[type].StartsWith("type.") && !names[type].Contains("StructuredBuffer") ? DescriptorType.UniformBuffer : o == 30 ? DescriptorType.StorageBuffer : d[7] == 2 ? DescriptorType.StorageImage : DescriptorType.SampledImage;
                string n = names[id]; slots.Add((n, b, k)); if (n != "$Globals") continue; for (uint m = 0; m < d.Length - 2; m++) { int at = (int)offset[(type, m)], s = Size(d[m + 2]); globals[members[(type, m)]] = (at, s); globalSize = Math.Max(globalSize, at + s); }
            }
        }

        public void Run(int x, int y, int z, Func<string, object> find, Dictionary<string, byte[]> values, bool strict)
        {
            if (globalBuffer != null) { var g = globalBuffer.Map(); foreach (var (n, p) in globals) { if (!values.TryGetValue(n, out var v)) { if (strict) throw new Exception($"nobody set {n}"); continue; } v.AsSpan(0, Math.Min(v.Length, p.Size)).CopyTo(g.Slice(p.Offset)); } }
            foreach (var s in slots)
            {
                object o = s.Name == "$Globals" ? globalBuffer : find(s.Name); if (o == null) throw new Exception($"{Name}: nothing bound to {s.Name}"); var bi = new DescriptorBufferInfo(); var ii = new DescriptorImageInfo(); if (o is Buffer b) bi = new DescriptorBufferInfo(b.B, 0, b.Size); else ii = new DescriptorImageInfo(default, ((Image)o).View, ImageLayout.General);
                var w = new WriteDescriptorSet { SType = StructureType.WriteDescriptorSet, DstSet = set, DstBinding = s.Binding, DescriptorCount = 1, DescriptorType = s.Type, PBufferInfo = &bi, PImageInfo = &ii }; vk.UpdateDescriptorSets(dev, 1, &w, 0, null);
            }
            var t = Stopwatch.StartNew(); Submit(c => { vk.CmdBindPipeline(c, PipelineBindPoint.Compute, pipe); fixed (DescriptorSet* ps = &set) vk.CmdBindDescriptorSets(c, PipelineBindPoint.Compute, layout, 0, 1, ps, 0, null); vk.CmdDispatch(c, (uint)x, (uint)y, (uint)z); }); Ms = t.Elapsed.TotalMilliseconds;
        }
    }
}
