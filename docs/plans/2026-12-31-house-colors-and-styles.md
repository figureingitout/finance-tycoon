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

## Pictures, and how to draw them again

`art/styles.sh <folder>` draws everything with Blender: the styles from four sides, worn, with lights, snow and leaves, their street photos and models, and the marks of every home. `homes.py` holds the styles, `marks.py` says which material is a wall, a roof or a door on the older homes. In the styles these are the materials `W`, `R` and `D`.

Then, into `app/Unity/Assets/Resources/Art`:

1. `pngquant --quality 85-98` for `city` to `city3`, `60-92` for marks and layers. `markphoto` is made 504 by 352 pixels first.
2. `photos_to_jpg.py <folder>/photo <Art>/photo`.
3. `shapes_to_file.py <folder>/shapes <file>`, and add that file to the end of `city-shapes.bytes` (only for new names: the old models of the same names have to go).
4. The numbers after `cut` in the JSON files of the layers go into `src/Screens/CityLayers.cs`, sorted by name. Then `coats_to_file.py <Art> <Art>/city-coats.bytes`.
5. If the size of a picture changed, its line in `src/Screens/CitySprites.cs` too.

What has to stay true:

- A mark fits its picture dot for dot. Whoever moves a window, a tree or an outline draws the marks again.
- `HomeColors.cs` lists the color of the walls, the roof and the door as they are in Blender. If a surface gets another average color, that list changes too, or painted homes get the wrong color.
- Sides of the styles are 0.7 of the front, all others 0.8, marks and layers 0.5. `TurnTests` and `PaintTests` check that nothing is missing.

## Saves

Format 28 on this branch. Versions 0.34.0 to 0.36.0 bring formats of their own, so it gets the next free number, probably 30, when it joins them (`SaveFile.AddPaint`), and the sample in `tests/Tycoon.Tests/golden/saves` is made then.

## Still to do when this joins 0.36.0

- Game reports (`RunReport.cs`, `RunWatch.cs`, there since 0.29.0): styles ordered, homes painted, and as odd things paint charged twice or painters who never finish. The pages `style` and `paint` are in `UsageLog.Parts` already.
- The next save format number, the reference game and the sample save again.
- Remove `paint/` and the workflows `paint.yml`, `paint-tests.yml` and `paint-pictures.yml`.
