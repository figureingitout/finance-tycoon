# Version 0.37.0: house colors, and styles of villas, mansions and estates

Asked for on December 31, 2026: "You should be able to customize the color of the house. There should be different styles of mansions, villas,etc".

## What the player gets

- Sixteen styles: villas, mansions and estates also stand around the cities, and are for sale, as Tuscan villas, Tudor manors, castles and so on. Whoever builds one chooses its style. Size, price and comfort stay the same.
- Every house the player owns can be painted: walls, roof and front door, each on its own, and back to the original. About $4 per square foot for everything, and five days. The value stays the same.
- The colors show on the map from every side, on the page of the house, in the portfolio, with an extra floor, a side wing or a pool, and when the house is worn.
- Homes that players already own keep their look.

## How a home gets its style

`Estate.StyleFor` draws it from the seed of the game and the number of the lot, so it takes no random numbers from anything else. A style is saved with the lot. Three mansions (château, Tudor, Victorian) have a pool in their garden, so nobody can add another.

A style has a name of its own, such as `mansion_tudor-0`. Never add a `mansion-2`: the game picks pictures by counting them, and homes that people own would change.

## How paint works

- Each picture of a home has a second one, its mark: walls in red, roof in green, front door in blue (`art/marks.py`). For townhouses green is the second house.
- The color is in the name of the picture: `city/house-1#f1efe9,,a52a2a` (walls, roof, door; empty stays). `HomeColors` reads and writes such names. Anything that looks a picture up by name has to use `HomeColors.Bare` first.
- `HomePainter` and `PaintedHome.shader` paint once, on the graphics chip, into a picture of its own. The light and the shadows stay: each dot is divided by the old color and multiplied by the new one. White on a dark wall would be brighter than white, so bright parts run softly into it. Strong old colors such as brick red are taken out and replaced instead, or mortar and white frames would turn blue.
- At most about 64 painted pictures stay in memory (some 60 MB).

## Pictures

All from Blender. In `art/`: `STYLES=1 python shapes.py`, `python homes.py`, `STYLES=1 python photos.py`, `MARK=1`, `WORN=1`, `TURNS=1` to `3`, `LAYER=lights` and so on; every script says how. Sides of styles are 0.7 of the front, all others 0.8.

## Saves

Format 28 on this branch. Versions 0.34.0 to 0.36.0 bring formats of their own, so it gets the next free number when it joins them (`SaveFile.AddPaint`), and the sample in `tests/Tycoon.Tests/golden/saves` is made then.
