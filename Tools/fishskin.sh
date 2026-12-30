#!/bin/bash
# Tools/fishskin.sh <folder with TroutBody_*.png and FlounderBody_*.png>   Puts the second fish skin into GeneratedRaw. The first one is kept in GeneratedRaw/_old/skin1. Then run the Assets and Player stages.
set -e; cd "$(dirname "$0")/.."; new="$1"; mkdir -p GeneratedRaw/_old/skin1
for p in RainbowTrout:Trout SummerFlounder:Flounder; do item=${p%%:*}; fish=${p##*:}; to=GeneratedRaw/items/$item
  for k in BaseColor Normal Mask CoatNormal; do [ -f "$new/${fish}Body_$k.png" ] || { echo "missing: ${fish}Body_$k.png"; exit 1; }; done
  for k in BaseColor Normal Mask; do [ -f GeneratedRaw/_old/skin1/${fish}Body_$k.png ] || cp $to/${fish}Body_$k.png GeneratedRaw/_old/skin1/; done
  for k in BaseColor Normal Mask CoatNormal; do cp "$new/${fish}Body_$k.png" $to/; touch $to/${fish}Body_$k.png; done; rm -f $to/${fish}Eyelid_*.png; echo "$item: new skin in place"; done
