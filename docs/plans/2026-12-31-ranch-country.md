# Ranch country with animals that roam

Asked for on December 31, 2026: more rural property for ranches, with livestock that can roam around. Names and pictures need approval before this goes into a version.

## What it does

- Every city has one more place outside it, "Ranch country", with ten ranches: one of four fields, three of two, six of one. They have 30 to about 190,000 acres. Dry states have large, cheap ranches and green states small, dear ones. Land prices follow `country.json`, by state.
- About two of the ten are for sale at any time. For the others the player can make an offer.
- Cattle, bison, horses, sheep and goats. Grass feeds a number of cows that depends on the acres, the state and the land. Up to twice as many can stay, on hay that costs money.
- Young ones are born on April 1 and sold on October 1. A herd can be set to grow: then up to half of the young stay, as long as there is grass.
- Care is paid on the first of each month. Profit with animals is income for tax, and losses wait for later profits.
- Land that is sold sends its animals to market first. Animals count in net worth but not in the value of the lot, so they cannot be borrowed against.
- Ranches on the country roads of the cities, from version 0.21.1, stay as they are. Those with enough land can have a few animals.

## How it is built

- Places 480 to 539 come after all neighborhoods, so the lots and random numbers of older saves stay the same. `LotMaker.MakeRange` has its own random numbers. `MapSettings.CityPlaces` is the number of places without ranch country.
- Engine: `Country.cs`, `EstateRanches.cs`, `GameWorld.Ranches.cs`, `RanchCommands.cs`. Save format 33 on this branch: 31 is the casino, and 32 is kept free for Texas hold 'em.
- Map: `RangeMap.cs` draws the fields. `Roaming.cs` says where each animal is at any moment, from nothing but the time, so nothing about it is saved. `MapScene.Movers` is for anything else that should move over a map.
- iPhone: `RoamingView.cs` draws the animals thirty times a second, only while the map is on screen, and stands still with reduced motion.
- Pictures: `art/country.py`. `.github/workflows/ranch-pictures.yml` draws them on GitHub.

## When this is joined with other work

- Join after Texas hold 'em and put its step for format 32 in the empty place in `SaveFile.cs`. Then make the sample save for format 33 with `sample-save` (it already buys a ranch with cows).
- Record the golden run again.
- Remove `.github/workflows/ranch-pictures.yml`.
- Try the map with animals in the iPhone simulator and look at the frame speed.
