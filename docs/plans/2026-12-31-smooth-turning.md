# Version 0.27.1: the map turns smoothly

Asked for on December 31, 2026: "So the twist thing is nice but can we make it smoother. It makes me sick they way it twists right now."

## Why it made people sick

The map had four fixed sides. A twist leaned the flat drawing by up to 13 degrees, horizon and all, then swapped it for the next side and swung that back. So the ground tilted, the picture jumped a quarter, and it moved against the fingers for a moment.

## What it does now

- The ground stays level. Buildings stay upright. Only the direction changes, like a model on a table.
- The map follows two fingers exactly, as far around as they go. What is between them stays between them.
- When they let go, it glides to the nearest side without passing it. A twist of a third of a quarter, or a quick one, is enough for the next side.
- The round button takes one calm move of 0.8 seconds.
- It zooms only when the fingers clearly come together or go apart, and even less easily while it turns. Before, each twist also made the map breathe.
- With the iPhone set to reduce motion, or "Smooth movement" off, nothing moves: the next side comes up out of the color of the page.
- Both neighboring sides are loaded in the background, so a turn never waits for pictures.

## How it works

The city is made of pictures, one for each building from each side. In between there are none, so the way is drawn with simple models.

1. `art/shapes.py` looks at each Blender scene from above and makes a model of flat pieces: roofs, lawns and the walls between them. Thin things such as poles and railings are left out, and trees become round discs. `art/shapes_to_file.py` packs all 309 of them into `Art/city-shapes.bytes`, half a megabyte.
2. `SpriteShapes` reads the file.
3. `TurningMap` lays the pictures of both sides over the models and works out one moment of the way. The first moment looks exactly like the one side and the last like the other (`TurnTests`). In between, each building changes from one picture to the other at a moment of its own.
4. `MapView` shows that for every frame while the map turns. `TurnPainter` draws it into a picture of its own with its own mesh and shader, and the page shows that one picture. The first try handed all pieces to the page's own drawing (UI Toolkit). That looked right in the editor on Linux, but on a real iPhone only the streets stayed and the buildings flashed. So a change to anything that draws in every frame is tried in an iPhone simulator before it goes to TestFlight. Once it rests, it shows the usual drawing again. Close to a side the usual pictures come up over the models one building after the other, back to front, so lamps and shadows are all there when it rests and nothing changes at that moment.

A moment takes about half a millisecond to work out and has 5,000 to 8,000 pieces at the usual size.

To make the models again after a change to the buildings: in `art`, run `shapes.py <folder> <part> <parts>` for every part (it goes through all scripts that draw buildings), then `shapes_to_file.py <folder> <city-shapes.bytes>`. To look at a turn without a phone: `tycoon turning`, then `tools/shoot-turning.js`.

## A smaller app

Unity left almost all pictures of the city uncompressed, because their sides are not powers of two and they come in several sizes. It says nothing about it. The app took 2.4 GB on the phone, 581 MB to download. Now `SoftEdges` compresses them itself (ASTC 6x6), and the build prints how large the app is.
