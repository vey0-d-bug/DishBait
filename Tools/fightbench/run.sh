#!/bin/bash
# run.sh <bin dir> <out file> <seeds> style:species:kg ...
bin=$1; out=$2; n=$3; shift 3
for c in "$@"; do IFS=: read s f k <<<"$c"; for ((i=0;i<n;i++)); do echo "$s $f $k $i $((i+1)) v"; done; done | DOTNET_TieredPGO=0 xargs -P 4 -L 1 dotnet $bin/all.dll > $out
