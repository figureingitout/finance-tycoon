#!/bin/bash
# Draws the casinos that stand on the city map, and nothing else. Usage: casinos.sh <folder> <city|lights|snow|leaves> <side>
# The models for the map that turns: cd art && python shapes.py <folder with shapes> 0 1 casino_casino-0 ... (all names in casino_buildings.py)
# Then, to put all of it into the app: OURS=casino_ python art/draw/take_beaches.py <folder> <folder with shapes>
set -eo pipefail
out=$1; what=$2; export TURNS=$3; P=${PYTHON:-python}; folder=$out/$what$TURNS
mkdir -p "$folder"; cd "$(dirname "$0")/.."
quality=85-98; if [ "$what" = city ]; then export SMALL=$([ "$TURNS" = 0 ] && echo 1.6 || echo 0.8); else quality=60-92; export LAYER=$what SMALL=0.5 SAMPLES=32; fi
for again in 1 2 3 4; do if $P real.py casino_buildings "$folder" 0 1 2>"$folder/log" | grep DONE; then break; fi; tail -5 "$folder/log"; done
cd "$folder"; rm -f log
pngquant --quality $quality --speed 1 --strip --force --ext .png -- *.png || [ $? -eq 99 ]
ls *.png | wc -l; du -sh .
