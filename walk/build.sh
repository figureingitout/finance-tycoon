#!/bin/sh
# Puts the page together in a folder: neighborhoods from a new game, then the buildings they need, then the page itself.
# Usage, from the repository folder: walk/build.sh <output folder>     (PYTHON: a Python 3.11 with bpy 4.5.18)
set -e
mkdir -p "$1"
dotnet run --project walk/town -c Release -- "$1/towns" 1
"${PYTHON:-python3.11}" walk/models/export.py "$1/towns" "$1"
{ printf '{"gzip":"'; gzip -9 -n -c "$1/models.bin" | base64 -w 0; printf '"}'; } > "$1/corners.json" && rm "$1/models.bin"
cp walk/page/* "$1/"
# The 3D library, exact version, from npm
pack=$(mktemp -d)
npm pack --silent --pack-destination "$pack" three@0.184.0 > /dev/null
tar xf "$pack/three-0.184.0.tgz" -C "$pack"
mkdir -p "$1/three"
cp "$pack/package/build/three.module.min.js" "$pack/package/build/three.core.min.js" "$pack/package/LICENSE" "$1/three/" && mv "$1/three/LICENSE" "$1/three/LICENSE.txt"
rm -r "$pack"
