#!/bin/bash
# Draws the buildings that carry the player's name, and nothing else. Usage: giving.sh <folder> <city|lights|snow|leaves> <side>, or giving.sh <folder> photo
# The models for the map that turns: cd art && python shapes.py <folder with shapes> 0 1 giving_hospital-0 ... (all names in giving_buildings.py)
# Then, to put all of it into the app: OURS=giving_ python art/draw/take_beaches.py <folder> <folder with shapes>
set -eo pipefail
out=$1; what=$2; export TURNS=$3; P=${PYTHON:-python}; folder=$out/$what$TURNS; script=giving_buildings
mkdir -p "$folder"; cd "$(dirname "$0")/.."
names=; quality=85-98
case $what in
  city) export SMALL=$([ "$TURNS" = 0 ] && echo 1.6 || echo 0.8);;
  photo) script=photos; names="giving_hospital-0 giving_school-0 giving_college-0 giving_library-0 giving_museum-0 giving_shelter-0"; export FRONT=1;;
  *) quality=60-92; export LAYER=$what SMALL=0.5 SAMPLES=32;;
esac
for again in 1 2 3 4; do if $P real.py $script "$folder" 0 1 $names 2>"$folder/log" | grep DONE; then break; fi; tail -5 "$folder/log"; done
cd "$folder"; rm -f log
if [ "$what" = photo ]; then for f in *-0-a.png; do f=${f#giving_}; mv "giving_$f" "cause-${f%-0-a.png}.png"; done; cd - >/dev/null; $P photos_to_jpg.py "$folder" "$folder"; rm "$folder"/*.png; ls "$folder"; exit; fi
 pngquant --quality $quality --speed 1 --strip --force --ext .png -- *.png || [ $? -eq 99 ]
ls *.png | wc -l; du -sh .
