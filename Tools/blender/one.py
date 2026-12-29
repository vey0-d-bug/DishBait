"""One angler at every detail level: blender -b --factory-startup --python Tools/blender/one.py -- <out folder> <name>. Lets the five run side by side."""
import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lvlib; lvlib.OUT = os.path.abspath(sys.argv[-2]); import people, traceback
try: people.characters([sys.argv[-1]]); print('done', flush=True)
except Exception: traceback.print_exc()
