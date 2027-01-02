# Casinos on the map (0.41.0)

Casinos are buildings on the map of their city, before the App Store release.

## Where they stand

- A casino takes one whole block (29.2 by 29.2 meters, size 4) that was a park. Every normal neighborhood has one to three of them. So no lot, building or saved game ever changes.
- The block nearest to the middle in the first neighborhood of the city that has a free one (`GameWorld.FreeIn`).
- The three casinos of others: The Brass Magpie in Las Vegas, Marigold Court in New Orleans, The Midnight Orchard in New York (`city` in `casino.json`). Their places follow from the seed and the map, and are not saved.
- The Midnight Orchard has no limit (`no_limit` in `casino.json`): a guest can bet all that is in the bank. Only a bet whose winnings could not be counted any more (an account above $10,000 trillion) is refused.
- The player's casinos: a city is chosen when the business starts (`FoundFirm.City`). Each further place goes to another city of the region, the largest first, as long as there is one. At most 60 of one business are shown. Saved as `CasinoGround`.
- Sold or public: the building stays. Closed or failed: the park comes back.

## What is drawn

- `TownView.Casinos` and `TownQuote.Casinos` hold them as `LotQuote` with a `Casino` ID. They are not in `Lots`, because nobody can buy, rent or sell one there.
- While it is built: `site0-4`, and from 35% of the days on `site1-4`.
- The picture of a whole city shows four blocks of each neighborhood. Those move so that a casino is among them (`TownQuote.Row`, `Column`).
- Pictures: `art/casino_buildings.py`, drawn by `art/draw/casinos.sh <folder> <city|lights|snow|leaves> <side>` and put into the app with `OURS=casino_ art/draw/take_beaches.py <folder> <shapes>`. Sizes as everywhere: 1.6 in front, 0.8 from the other sides, 0.5 for light and snow.

## Save format 37

`casino.map` with `placed` and `grounds`, and `city` in every logged `found_firm`. An older save gets `placed` = 0 and its casinos find their places when it is loaded.

## Later: walking around

The walk can use the same lots: `LotQuote.Casino` says which casino it is, `casino:<id>` opens it.
