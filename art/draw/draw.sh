#!/bin/bash
# Draws one share of the pictures in the new look (the beaches come from beaches.sh). Usage: draw.sh <folder> <what> <side> <part> <parts>. FEW=<names> draws only those, for a try.
set -eo pipefail
out=$1; what=$2; export TURNS=$3; part=$4; parts=$5; P=${PYTHON:-python}
[ "$what" = city ] || [ "$what" = lights ] || [ "$what" = snow ] || [ "$what" = leaves ] || [ "$what" = mark ] && folder=$out/$what$TURNS || folder=$out/$what
mkdir -p "$folder"; cd "$(dirname "$0")/.."
run() { env "$@" "$part" "$parts" $FEW 2>"$folder/log" | { grep DONE || true; } || { tail -20 "$folder/log"; exit 1; }; }
quality=85-98
case $what in
  city)
    size=0.8 styles=0.7; [ "$TURNS" = 0 ] && size=1.6 styles=1.6
    for script in city grand ranch tall worn; do run SMALL=$size $P real.py $script "$folder"; done
    run SMALL=$styles $P real.py homes "$folder"; run SMALL=$styles WORN=1 $P real.py homes "$folder";;
  lights|snow|leaves)
    quality=60-92; export LAYER=$what SMALL=0.5 SAMPLES=32
    for script in city grand ranch tall worn homes; do run $P real.py $script "$folder"; done; run WORN=1 $P real.py homes "$folder";;
  mark)
    quality=60-92; export SMALL=0.5; run $P real.py marks "$folder"; run MARK=1 $P real.py homes "$folder";;
  photo)
    run $P real.py photos "$folder"; run STYLES=1 $P real.py photos "$folder"
    old() { env "$@" $P real.py photos "$folder" "$part" "$parts" worn $FEW 2>"$folder/log" | { grep DONE || true; }; }; old A=1; old STYLES=1
    $P photos_to_jpg.py "$folder" "$folder"; rm "$folder"/*.png;;
  markphoto)
    quality=60-92; export MARK=1 WIDE=560 HIGH=390; run $P real.py photos "$folder"; run STYLES=1 $P real.py photos "$folder"
    $P -c 'import sys
from PIL import Image
for p in sys.argv[1:]: Image.open(p).resize((504, 352), Image.LANCZOS).save(p)' "$folder"/*.png;;
  rooms)
    $P real.py rooms 1.2 couch room studio one_bedroom two_bedroom townhouse >/dev/null; $P real.py hqs 1.5 bank campus depot plant store tower >/dev/null
    mv home-*.png hq-*.png "$folder/";;
esac
cd "$folder"; rm -rf part* log
[ "$what" = photo ] || pngquant --quality $quality --speed 1 --strip --force --ext .png -- *.png || [ $? -eq 99 ]
ls | wc -l; du -sh .
