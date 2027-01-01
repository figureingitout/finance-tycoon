#!/bin/bash
# Draws the stadiums for the city map and the landmark of a district, and nothing else. Usage: stadiums.sh <folder> <city|lights|snow|leaves> <side>
# The models for the map that turns: cd art && python shapes.py <folder with shapes> 0 1 stadium_bowl-0 stadium_ballpark-0 stadium_arena-0
# Then, to put all of it into the app: OURS="stadium_ landmark" python art/draw/take_beaches.py <folder> <folder with shapes>
set -eo pipefail
out=$1; what=$2; export TURNS=$3; P=${PYTHON:-python}; folder=$out/$what$TURNS
mkdir -p "$folder"; cd "$(dirname "$0")/.."
quality=85-98; if [ "$what" = city ]; then export SMALL=$([ "$TURNS" = 0 ] && echo 1.6 || echo 0.8); else quality=60-92; export LAYER=$what SMALL=0.5 SAMPLES=32; fi
for again in 1 2 3 4; do if $P real.py stadium_buildings "$folder" 0 1 2>"$folder/log" | grep DONE; then break; fi; tail -5 "$folder/log"; done
cd "$folder"; rm -f log
pngquant --quality $quality --speed 1 --strip --force --ext .png -- *.png || [ $? -eq 99 ]
ls *.png | wc -l; du -sh .
