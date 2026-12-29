#!/bin/bash
cd "$(dirname "$0")/.."; "/c/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b --factory-startup --python Tools/blender/contact.py -- "$@" 2>&1 | grep -i -E "error|Traceback"; exit 0
