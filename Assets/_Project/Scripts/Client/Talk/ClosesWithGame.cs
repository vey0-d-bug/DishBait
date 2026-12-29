using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Leviathan.Talk
{
    /// <summary>A Windows job that ends its programs when the game ends, however that happens. The system closes the job handle even after a crash.</summary>
    public static class ClosesWithGame
    {
        [StructLayout(LayoutKind.Sequential)] struct Basic { public long ProcessTime, JobTime; public uint Flags; public UIntPtr MinSet, MaxSet; public uint Processes; public UIntPtr Affinity; public uint Priority, Scheduling; }
        [StructLayout(LayoutKind.Sequential)] struct Extended { public Basic Limits; public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateJobObjectW(IntPtr security, string name);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int kind, ref Extended info, int size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        const uint KillOnClose = 0x2000; static IntPtr job;

        /// <summary>False when Windows refused. Then the caller should not keep the program.</summary>
        public static bool Adopt(Process p)
        {
            if (job == IntPtr.Zero) { var j = CreateJobObjectW(IntPtr.Zero, null); var e = new Extended(); e.Limits.Flags = KillOnClose; if (j == IntPtr.Zero || !SetInformationJobObject(j, 9, ref e, Marshal.SizeOf<Extended>())) return false; job = j; }
            return AssignProcessToJobObject(job, p.Handle);
        }
    }
}
