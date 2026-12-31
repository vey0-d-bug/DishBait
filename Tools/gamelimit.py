"""Runs the game for a test: gamelimit.py <PC GB> <card GB> <exe> <args...>
Ends it when it uses more real PC memory than the first number, when the whole graphics card holds more than the second, when the card can't be read any more, or when it hangs for 40 seconds.
Every half second it writes into LVN_MEMLOG: PC memory in use, memory Windows charges to it, memory on the card, cores in use, and the game's last message."""
import ctypes as C, os, subprocess, sys, threading, time
from ctypes import wintypes as W
k = C.WinDLL('kernel32', use_last_error=True); ps = C.WinDLL('psapi')
class Basic(C.Structure): _fields_ = [('a', C.c_int64), ('b', C.c_int64), ('LimitFlags', W.DWORD), ('c', C.c_size_t), ('d', C.c_size_t), ('e', W.DWORD), ('f', C.c_size_t), ('PriorityClass', W.DWORD), ('g', W.DWORD)]
class Io(C.Structure): _fields_ = [(n, C.c_uint64) for n in 'abcdef']
class Ext(C.Structure): _fields_ = [('Basic', Basic), ('Io', Io), ('Proc', C.c_size_t), ('Job', C.c_size_t), ('PeakProc', C.c_size_t), ('PeakJob', C.c_size_t)]
class Mem(C.Structure): _fields_ = [('cb', W.DWORD), ('faults', W.DWORD)] + [(n, C.c_size_t) for n in ('peakws', 'ws', 'qpp', 'qp', 'qpnp', 'qnp', 'pagefile', 'peakpagefile', 'private')]
k.CreateJobObjectW.restype = W.HANDLE; k.CreateJobObjectW.argtypes = [C.c_void_p, W.LPCWSTR]; k.SetInformationJobObject.argtypes = [W.HANDLE, C.c_int, C.c_void_p, W.DWORD]; k.AssignProcessToJobObject.argtypes = [W.HANDLE, W.HANDLE]
ps.GetProcessMemoryInfo.argtypes = [W.HANDLE, C.c_void_p, W.DWORD]; k.GetProcessTimes.argtypes = [W.HANDLE] + [C.c_void_p] * 4
pc, gpu = float(sys.argv[1]), float(sys.argv[2]); args = sys.argv[3:]
def card():
    try: return int(subprocess.run(['nvidia-smi', '--query-gpu=memory.used', '--format=csv,noheader,nounits'], capture_output=True, text=True, timeout=5, creationflags=0x08000000).stdout.strip()) / 1024
    except Exception: return None
first = card()
if first is None: sys.exit('the graphics card can not be read, nothing was started')
# The game dies with this script, runs below normal priority, and as a last resort can never reserve more than 45 GB in all, in case it grows faster than one can look.
job = k.CreateJobObjectW(None, None); e = Ext(); e.Basic.LimitFlags = 0x200 | 0x2000 | 0x20; e.Basic.PriorityClass = 0x4000; e.Job = 45 * 2**30
si = subprocess.STARTUPINFO(); si.dwFlags |= 1; si.wShowWindow = 4
if not k.SetInformationJobObject(job, 9, C.byref(e), C.sizeof(e)): sys.exit('could not set the last resort limit, nothing was started')
p = subprocess.Popen(args, startupinfo=si); h = int(p._handle)
if not k.AssignProcessToJobObject(job, h): p.kill(); sys.exit(f'could not guard the game (error {C.get_last_error()}), it was ended')
log = args[args.index('-logFile') + 1] if '-logFile' in args else ''; out = open(os.environ.get('LVN_MEMLOG') or os.devnull, 'w', encoding='utf8'); out.write('seconds;PC GB in use;GB charged;card GB;cores;last message\n')
seen = {'card': first, 'at': time.time()}
def look():
    while p.poll() is None:
        c = card()
        if c is not None: seen['card'], seen['at'] = c, time.time()
        time.sleep(.5)
threading.Thread(target=look, daemon=True).start()
t0 = last = time.time(); cpu = 0; still = 0; top = [0, 0, first]; why = None
while p.poll() is None:
    m = Mem(); m.cb = C.sizeof(m); ps.GetProcessMemoryInfo(h, C.byref(m), m.cb); ft = [C.c_uint64() for _ in range(4)]; k.GetProcessTimes(h, *[C.byref(x) for x in ft]); now = time.time(); used = (ft[2].value + ft[3].value) / 1e7; cores = (used - cpu) / max(.01, now - last); step = now - last; cpu, last = used, now
    ws, charged, c = m.ws / 2**30, m.private / 2**30, seen['card']; top = [max(top[0], m.peakws / 2**30), max(top[1], charged), max(top[2], c)]; said = ''
    try:
        with open(log, 'rb') as g: g.seek(0, 2); g.seek(max(0, g.tell() - 6000)); said = next((x for x in reversed(g.read().decode('utf8', 'replace').splitlines()) if '[LVN]' in x), '')[:90]
    except OSError: pass
    out.write(f'{now - t0:.1f};{ws:.2f};{charged:.2f};{c:.2f};{cores:.1f};{said}\n'); out.flush(); still = still + step if cores < .5 and now - t0 > 30 else 0
    if top[0] > pc: why = f'it used {top[0]:.1f} GB of PC memory, more than {pc:g}'
    elif c > gpu: why = f'the graphics card held {c:.1f} GB, more than {gpu:g}'
    elif now - seen['at'] > 10: why = 'the graphics card could not be read for 10 seconds'
    elif still > 40: why = 'it hung for 40 seconds'
    if why: p.kill(); p.wait(); out.write(f'ended: {why}\n'); print(f'ENDED: {why}', flush=True); break
    time.sleep(.25)
print(f'peaks: {top[0]:.1f} GB of PC memory in use (limit {pc:g}), {top[2]:.1f} GB on the whole card (limit {gpu:g}, {first:.1f} before), {top[1]:.1f} GB charged by Windows', flush=True); sys.exit(4 if why else p.wait())
