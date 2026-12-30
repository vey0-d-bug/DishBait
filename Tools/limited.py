"""Runs a program in a Windows job with a memory ceiling and low priority: limited.py <GB> <exe> <args...>
If the limit is reached only this program fails, not the rest of the PC. Child processes count too.
With LVN_MEMLOG=<file> it also writes down every half second how much memory the program holds, how many cores it keeps busy, and the last thing it logged."""
import ctypes as C, subprocess, sys
from ctypes import wintypes as W
k = C.WinDLL('kernel32', use_last_error=True)
class Basic(C.Structure): _fields_ = [('PerProcessUserTimeLimit', C.c_int64), ('PerJobUserTimeLimit', C.c_int64), ('LimitFlags', W.DWORD), ('MinimumWorkingSetSize', C.c_size_t), ('MaximumWorkingSetSize', C.c_size_t), ('ActiveProcessLimit', W.DWORD), ('Affinity', C.c_size_t), ('PriorityClass', W.DWORD), ('SchedulingClass', W.DWORD)]
class Io(C.Structure): _fields_ = [(n, C.c_uint64) for n in 'abcdef']
class Ext(C.Structure): _fields_ = [('Basic', Basic), ('Io', Io), ('ProcessMemoryLimit', C.c_size_t), ('JobMemoryLimit', C.c_size_t), ('PeakProcess', C.c_size_t), ('PeakJob', C.c_size_t)]
k.CreateJobObjectW.restype = W.HANDLE; k.CreateJobObjectW.argtypes = [C.c_void_p, W.LPCWSTR]
k.SetInformationJobObject.argtypes = [W.HANDLE, C.c_int, C.c_void_p, W.DWORD]; k.QueryInformationJobObject.argtypes = [W.HANDLE, C.c_int, C.c_void_p, W.DWORD, C.c_void_p]
k.AssignProcessToJobObject.argtypes = [W.HANDLE, W.HANDLE]; k.GetCurrentProcess.restype = W.HANDLE
job = k.CreateJobObjectW(None, None); e = Ext(); e.Basic.LimitFlags = 0x200 | 0x2000 | 0x20  # job memory, kill on close, priority class
e.Basic.PriorityClass = 0x4000; e.JobMemoryLimit = int(float(sys.argv[1]) * 2**30)
if not k.SetInformationJobObject(job, 9, C.byref(e), C.sizeof(e)) or not k.AssignProcessToJobObject(job, k.GetCurrentProcess()): sys.exit(f'could not set the memory limit (error {C.get_last_error()}), nothing was started')
si = subprocess.STARTUPINFO(); si.dwFlags |= 1; si.wShowWindow = 4  # shown without taking the keyboard from whoever is typing
import threading, time, os
class Mem(C.Structure): _fields_ = [('cb', W.DWORD), ('faults', W.DWORD)] + [(n, C.c_size_t) for n in ('peakws', 'ws', 'qpp', 'qp', 'qpnp', 'qnp', 'pagefile', 'peakpagefile', 'private')]
def record(p, out, log):
    """Every half second: seconds, private memory, working set, processor cores in use, memory of the graphics card (all of the PC), and the last thing the game said."""
    ps = C.WinDLL('psapi'); ps.GetProcessMemoryInfo.argtypes = [W.HANDLE, C.c_void_p, W.DWORD]; k.GetProcessTimes.argtypes = [W.HANDLE] + [C.c_void_p] * 4; t0 = last = time.time(); cpu = 0; card = ''; n = 0; h = int(p._handle)
    with open(out, 'w', encoding='utf8') as f:
        f.write('seconds;private GB;working GB;cores;card MB;last line\n')
        while p.poll() is None:
            m = Mem(); m.cb = C.sizeof(m); ps.GetProcessMemoryInfo(h, C.byref(m), m.cb); ft = [C.c_uint64() for _ in range(4)]; k.GetProcessTimes(h, *[C.byref(x) for x in ft]); now = time.time(); used = (ft[2].value + ft[3].value) / 1e7; cores = (used - cpu) / max(.01, now - last); cpu, last = used, now
            if n % 4 == 0:
                try: card = subprocess.run(['nvidia-smi', '--query-gpu=memory.used', '--format=csv,noheader,nounits'], capture_output=True, text=True, timeout=5, creationflags=0x08000000).stdout.strip()
                except Exception: card = '?'
            said = ''
            try:
                with open(log, 'rb') as g: g.seek(0, 2); g.seek(max(0, g.tell() - 6000)); said = next((x for x in reversed(g.read().decode('utf8', 'replace').splitlines()) if '[LVN]' in x), '')[:90]
            except OSError: pass
            f.write(f'{now - t0:.1f};{m.private / 2**30:.2f};{m.ws / 2**30:.2f};{cores:.1f};{card};{said}\n'); f.flush(); n += 1; time.sleep(.5)
p = subprocess.Popen(sys.argv[2:], startupinfo=si)
if os.environ.get('LVN_MEMLOG'): threading.Thread(target=record, args=(p, os.environ['LVN_MEMLOG'], sys.argv[sys.argv.index('-logFile') + 1] if '-logFile' in sys.argv else ''), daemon=True).start()
r = p.wait(); k.QueryInformationJobObject(job, 9, C.byref(e), C.sizeof(e), None)
print(f'peak memory {e.PeakJob / 2**30:.1f} GB of {float(sys.argv[1]):.0f} GB allowed', flush=True); sys.exit(r)
