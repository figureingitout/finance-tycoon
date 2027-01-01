#!/bin/bash
# draw.sh draws everything else. Sand and sea hold so little that is fine that they are drawn 1.2 times sharper instead of 1.6, to save room on the phone.
# draw.sh draws them together with everything else.
set -eo pipefail
out=$1; what=$2; export TURNS=$3; P=${PYTHON:-python}
case $what in photo|markphoto) folder=$out/$what;; *) folder=$out/$what$TURNS;; esac
mkdir -p "$folder"; cd "$(dirname "$0")/.."; art=$PWD/draw
sand="beach-0 beach-1 beach-2 beach-3 beach_calm-0 beach_calm-1 beach_calm-2 beach_calm-3"; cottages="beach_cottage-0 beach_cottage-1 beach_cottage-2"; houses="$cottages beach_shop-0 beach_shop-1"
run() { env "$@" 2>"$folder/log" | { grep DONE || true; }; [ "${PIPESTATUS[0]}" = 0 ] || { tail -20 "$folder/log"; exit 1; }; }
real() { local script=$1; shift; run $P real.py "$script" "$folder" 0 1 "$@"; }
quality=85-98
case $what in
  sand) export SMALL=$([ "$TURNS" = 0 ] && echo 1.2 || echo 0.8); real shore $sand;;
  city) export SMALL=$([ "$TURNS" = 0 ] && echo 1.6 || echo 0.8); real shore $houses $([ "$TURNS" = 0 ] && echo palm-0 palm-1); real tall $houses; real worn $houses;;
  lights|snow) # no palm and no beach house loses its leaves
    quality=60-92; export LAYER=$what SMALL=0.5 SAMPLES=32
    real shore $sand $houses $([ "$TURNS" = 0 ] && echo palm-0 palm-1); real tall $houses; real worn $houses;;
  mark) quality=60-92; export SMALL=0.5; real marks $cottages;;
  photo) real photos $houses; real photos worn $houses; $P photos_to_jpg.py "$folder" "$folder"; rm "$folder"/*.png;;
  markphoto)
    quality=60-92; export MARK=1 WIDE=560 HIGH=390; real photos $cottages
    $P -c 'import sys
from PIL import Image
for p in sys.argv[1:]: Image.open(p).resize((504, 352), Image.LANCZOS).save(p)' "$folder"/*.png;;
esac
cd "$folder"; rm -rf part* log
case $what in sand|snow) $P "$art/bleed.py" beach-*.png beach_calm-*.png;; esac
[ "$what" = photo ] || pngquant --quality $quality --speed 1 --strip --force --ext .png -- *.png || [ $? -eq 99 ]
ls | wc -l; du -sh .
