#!/bin/bash
# Puts what draw.sh drew into the app. Usage: together.sh <folder>
set -eo pipefail
drawn=$1; cd "$(dirname "$0")/../.."; art=$PWD/app/Unity/Assets/Resources/Art; P=${PYTHON:-python}
for folder in "$drawn"/*/; do
  name=$(basename "$folder"); to=$art/$name
  case $name in rooms) to=$art;; city0) to=$art/city;; lights?|snow?|leaves?) rm -f "$to"/*.png;; esac
  mkdir -p "$to"; find "$folder" -name '*.png' -exec cp {} "$to/" \; ; find "$folder" -name '*.jpg' -exec cp {} "$to/" \;
done
$P art/draw/places.py "$drawn" art/draw/places.json
if ls "$drawn" | grep -q '^lights0'; then
  (cd art && $P letters.py "$drawn/letter" | tail -1)
  rm -rf "$drawn-layers"; mkdir "$drawn-layers"; mv "$drawn"/lights? "$drawn"/snow? "$drawn"/leaves? "$drawn-layers/"
  $P art/layers.py "$drawn-layers" "$drawn/letter" src/Screens/CityLayers.cs
  $P art/coats_to_file.py "$art" "$art/city-coats.bytes"
fi
