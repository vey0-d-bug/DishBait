#!/bin/bash
# Tools/fishskin.sh <folder with TroutBody_*.png and FlounderBody_*.png>   Puts the second fish skin into GeneratedRaw. The first one is kept in GeneratedRaw/_old/skin1. Then run the Assets and Player stages.
set -e; cd "$(dirname "$0")/.."; new="$1"; mkdir -p GeneratedRaw/_old/skin1
for p in RainbowTrout:Trout SummerFlounder:Flounder; do item=${p%%:*}; fish=${p##*:}; to=GeneratedRaw/items/$item
  for k in BaseColor Normal Mask CoatNormal; do [ -f "$new/${fish}Body_$k.png" ] || { echo "missing: ${fish}Body_$k.png"; exit 1; }; done
  for k in BaseColor Normal Mask; do [ -f GeneratedRaw/_old/skin1/${fish}Body_$k.png ] || cp $to/${fish}Body_$k.png GeneratedRaw/_old/skin1/; done
  for k in BaseColor Normal Mask CoatNormal; do cp "$new/${fish}Body_$k.png" $to/; touch $to/${fish}Body_$k.png; done; [ -f "$new/${fish}Body_Thickness.png" ] && { cp "$new/${fish}Body_Thickness.png" $to/; touch $to/${fish}Body_Thickness.png; }; rm -f $to/${fish}Eyelid_*.png; echo "$item: new skin in place"; done
# The three newer fish were made with this skin from the start. Their folders lie beside the one given: only the maps for the wet film, the thin film and the shark skin are missing.
for p in SmoothDogfish:Dogfish ClearnoseSkate:Skate Bluefish:Bluefish; do item=${p%%:*}; fish=${p##*:}; to=GeneratedRaw/items/$item; from="$new/../$item"; [ -d "$to" ] && [ -d "$from" ] || { echo "$item: not here, left alone"; continue; }
  for f in "$from/${fish}Body_CoatNormal.png" "$from/${fish}Body_Thickness.png" "$from/${fish}Denticles_Normal.png" "$from/${fish}Denticles_Mask.png"; do [ -f "$f" ] && { cp "$f" $to/; touch "$to/$(basename "$f")"; }; done; rm -f $to/${fish}Eyelid_*.png; echo "$item: film in place"; done
