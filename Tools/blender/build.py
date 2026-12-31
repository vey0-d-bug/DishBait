"""blender -b --factory-startup --python Tools/blender/build.py -- <out folder> [part ...]"""
import sys, os, time, importlib
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lvlib
a = sys.argv[sys.argv.index('--') + 1:]; lvlib.OUT = os.path.abspath(a[0]); parts = a[1:] or ['terrain', 'seasand', 'shells', 'nature', 'structures', 'boats', 'tackle', 'fish', 'people', 'reef', 'sunken', 'coast']
try:
    for p in parts: t = time.time(); print('==', p, flush=True); importlib.import_module(p).build(); print(f'== {p} done in {time.time() - t:.0f} s', flush=True)
except Exception:
    import traceback; traceback.print_exc(); sys.stdout.flush(); os._exit(1)
sys.stdout.flush(); os._exit(0)
