# Other countries, part 1: world map, travel and property

## What Justin asked for (December 31, 2026)

- "We need other countries in this game where you can ship and buy from. Including properties and business. So another map"
- "I want all countries but start with the largest and the ones that actually do big business. China should not be excluded"
- "So build separate and when it's done we can put it all in"
- Chosen on a card: the real world with 23 countries first, real currencies in place of the eight made-up ones, and three parts: map, travel and property; goods by ship and plane; businesses there. Pictures after each part.

## Rules

**Map.** `world.json` holds 23 countries with 54 cities and 432 neighborhoods. It is made by `tools/world_map/make.mjs`. The foreign cities stand behind the 60 American ones and the ranch land outside each of these (places 480 to 539), so every lot at home keeps its number, building, address and owner. A new American city would shift the foreign lots: it has to go in before this does, or behind them. `MapSettings.HomeCities`, `HomeNeighborhoods` and `FirstAbroad` say where home ends.

**Money.** A country's rents and prices are kept in its own money and shown in dollars, with the local price beside a building. They follow that country's inflation, interest and growth from the currency engine. A crash of the money makes a building cheaper in dollars on that day.

**Land.** The cities abroad are the largest of their countries, so ground is scarce and takes more of what a new building brings (up to 88% instead of 75%). The city also keeps more of what extra floors are worth. Without that, building abroad earned about 38% against 10% at home.

**Taxes.** One rate for rent, one for a gain and one for owning in each country. The first two are taken there at once. They count against the federal tax at home, up to the federal tax on that same income. Fees when buying differ by country.

**Loans.** Banks at home lend 15 points less on a building abroad and want 1% more, and more still in a riskier country. The loan is in dollars.

**Travel.** By plane or private charter; no road goes there. Auctions and visits to owners need the player in the country, or an office there. An office works for a whole country, and its people earn what people there earn.

**Building.** Local builders with local names do the work at local costs. Their bids do not come from the player's own building companies.

**Not abroad yet.** Living there, moving there, a business or storage of the player in a building there, rivals, AI investors, sudden events and story choices, animals, ranch country, beaches and casinos. Luxury homes and ranches are listed for the United States only. No bans or extra charges for buyers from abroad.

## Saves

Format 38, after the casinos on the map (37). The eight made-up currencies become euro, yen, pound, Swiss franc, Australian dollar, Norwegian krone, real and lira, also in old news, and what the player held stays the same. The new currencies and the foreign cities open when the save is loaded. One made-up currency was called a crown, as a jewel is, so names of things are left alone.

## Tests and checks

- `AbroadTests`: map, distances, streets, money, taxes and credit, refusals, loans, trips, offices, building, no better business than at home, old and new saves.
- `UpgradeTests` run at home and abroad.
- `tycoon abroad` plays many games and compares what a building earns after all costs in each country with one at home.

## Next

Part 2, goods by ship and plane, is built: see `2026-12-31-goods-abroad.md`. Part 3: businesses there. Then more countries.
