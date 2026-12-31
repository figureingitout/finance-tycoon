#!/bin/sh
# Puts the page together in a folder: neighborhoods from a new game, then the buildings they need, then the page itself.
# Usage, from the repository folder: walk/build.sh <output folder>     (PYTHON: a Python 3.11 with bpy 4.5.18)
set -e
mkdir -p "$1"
dotnet run --project walk/town -c Release -- "$1/towns" 1
"${PYTHON:-python3.11}" walk/models/export.py "$1/towns" "$1"
gzip -9 -n -c "$1/models.bin" > "$1/models.gz" && mv "$1/models.gz" "$1/models.bin"
cp walk/page/* "$1/"
