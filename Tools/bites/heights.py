"""heights.py <checkout> <folder>: writes jersey.lvh and jersey_sand.lvh there, the way the game's build does. Needs numpy and scipy, not Blender."""
import os, sys
os.makedirs(sys.argv[2] + '/world', exist_ok=True); sys.path.insert(0, sys.argv[1] + '/Tools/blender')
import lvlib; lvlib.OUT = sys.argv[2]
import terrain; terrain.write_field('jersey'); terrain.write_sand()
