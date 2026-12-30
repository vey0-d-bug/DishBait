#!/usr/bin/env bash
# Makes GeneratedRaw/items/PlayerArms from the scans. Run it in an empty folder that holds:
#   bp3d/    the .obj files of BodyParts3D 4.0, 99% set (isa_BP3D_4.0_obj_99.zip), CC BY 4.0
#   mpfb2/   a clone of github.com/makehumancommunity/mpfb2 (its data is CC0)
#   tackle/  DriftRod/DriftRod.fbx and DriftReel/DriftReel.fbx, only for the pictures
# Needs Python 3 with numpy, scipy, numba, trimesh and bpy, and the .NET SDK for the poses. The sleeves take most of the time, about 100 seconds each. The steps were run one by one, not yet in one go.
set -euo pipefail
T="$(cd "$(dirname "$0")" && pwd)"; export PYTHONPATH="$T" OMP_NUM_THREADS="${OMP_NUM_THREADS:-1}"; run() { echo "== $*"; python3 "$T/$1.py" "${@:2}"; }
run idx; run load; run joints; run weights                    # the bones, their joints, and which flesh follows which bone
run grip; run hands; run posehold; run grip2; run hold3       # the first grips and poses
run grips5; run grips6; run gendata                                       # every grip, and ArmData.cs
"$T/../armtests/run.sh" --poses "$PWD/poses.txt"              # the game's own poses, and poses.txt.fingers for the shapes of the hand
printf '%s\n' L_rod15 L_rod29 L_rod43 L_rod60 L_rod78 L_cradle L_cradlebig L_jaw56 R_knob43_0 R_knob43_90 R_knob43_180 R_knob78_180 R_owndeep R_ownup R_ownaside | xargs -P3 -I{} python3 "$T/sleeves.py" {}
run uvmap; run bake nail; run bake cloth; run bake hand; run export
echo "Copy PlayerArms/ to GeneratedRaw/items/. To look at it first: tackle.py, then gameview.py 43 0 e 25 view.png 64 1920"
