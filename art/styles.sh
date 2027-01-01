#!/bin/bash
# Draws the sixteen styles of villas, mansions and estates, and the marks for paint on every home. Usage: styles.sh <folder>
# Skips what is there already, so it can go on after a stop. On four cores it takes hours; .github/workflows/layers.yml shows how to share it.
# Python needs bpy 4.5, numpy and pillow. Afterwards: see "Pictures" in docs/plans/2026-12-31-house-colors-and-styles.md.
set -e
R=$(realpath -m "$1"); N=$(nproc); cd "$(dirname "$0")"; mkdir -p "$R"
run() { for part in $(seq 0 $((N-1))); do nice env "$@" "$part" "$N" | grep --line-buffered DONE & done; wait; }
for t in 0 1 2 3; do run TURNS=$t SMALL=.5 python marks.py "$R/mark$t"; run TURNS=$t SMALL=.5 MARK=1 python homes.py "$R/mark$t"; done
run MARK=1 WIDE=560 HIGH=390 python photos.py "$R/markphoto"; run STYLES=1 MARK=1 WIDE=560 HIGH=390 python photos.py "$R/markphoto"
run STYLES=1 python shapes.py "$R/shapes"; run STYLES=1 WORN=1 python shapes.py "$R/shapes"
run python homes.py "$R/city"; run WORN=1 python homes.py "$R/city"
run STYLES=1 python photos.py "$R/photo"
for part in $(seq 0 $((N-1))); do STYLES=1 nice python photos.py "$R/photo" "$part" "$N" worn | grep DONE & done; wait
for t in 1 2 3; do run TURNS=$t SMALL=.7 python homes.py "$R/city$t"; run WORN=1 TURNS=$t SMALL=.7 python homes.py "$R/city$t"; done
for layer in lights snow leaves; do for t in 0 1 2 3; do run LAYER=$layer TURNS=$t SMALL=.5 SAMPLES=32 python homes.py "$R/$layer$t"; done; done
