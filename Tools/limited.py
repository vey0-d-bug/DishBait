"""Runs a program in a Windows job with a memory ceiling and low priority: limited.py <GB> <exe> <args...>
If the limit is reached only this program fails, not the rest of the PC. Child processes count too."""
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
r = subprocess.call(sys.argv[2:], startupinfo=si); k.QueryInformationJobObject(job, 9, C.byref(e), C.sizeof(e), None)
print(f'peak memory {e.PeakJob / 2**30:.1f} GB of {float(sys.argv[1]):.0f} GB allowed', flush=True); sys.exit(r)
