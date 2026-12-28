# Nice and not so nice places, and ranches, version 0.21.1

Asked by Justin on 2026-12-28: "Not all the homes/properties should be crazy fancy. They can be mixed between nice and not nice. Same with cities", and then: "Maybe even add in some ranches?"

## What it does

- **Worn buildings.** Every kind of building has a second picture that shows years without care: stained walls, patched roofs, dark or boarded windows, dry gardens. The map and all pages use it when the condition is low. In a dear neighborhood people fix the small things first, so the same condition looks better there. That makes cheap cities look poorer than rich ones. Repairs bring the good picture back.
- **Worn streets and parks** in neighborhoods where homes are cheap.
- **Fewer grand streets.** Where homes are cheap, up to three quarters of the villas, mansions, luxury residences, luxury shops and grand malls are ordinary buildings of the same size and use. In the dearest places nothing changes.
- **Ranches.** A ranch house (half a block) and a ranch with a barn, a paddock and animals (a whole block). They stand in the place of villas and mansions on those streets, and along a new country road where a city ends. The page "Ranches" lists those for sale.

## Rules that must stay

- Lots on ordinary streets come out of the seed exactly as before (`GrandTests` holds this). So their quality and condition do not depend on the city. Only the picture does.
- What stands on the street behind the others draws from random numbers of its own. A lot keeps its number, size, address and use. Saves hold every lot that somebody owns with its building, so what a player owns stays as it was.
- An ordinary building on a grand street may be built again there, and one-family luxury too, as before.
- `plain` in `map.json` names the ordinary building for a luxury one: same size, same use, one home or many as before.
- New kinds of building go at the end of the list in `map.json`.

## Pictures

`art/ranch.py` draws the ranches, `art/worn.py` draws every worn picture from the same scripts as the good ones, and `art/tall.py` the ranches with a story, a side wing or a pool. A building with one of those has no worn picture and keeps its good one.
