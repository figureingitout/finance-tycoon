# Other countries, part 2: goods by ship and plane (proposal)

Not started. Justin decides after seeing part 1.

## What the player can do

- Buy a good that moves as loads in any of the 23 countries and ship it to a region at home. It arrives in storage there.
- Send goods from storage at home to a country. They are sold there on the day they arrive, at that day's price.
- Order materials for a business from another country, next to the offers from other regions.
- Follow loads on the world map.

## Rules

**Prices.** One price per country and good, and no new goods regions. It follows the average price at home most of all, a little of the world price, a small part of the exchange rate after inflation, and small local moves. Following the world price alone would leave gaps of up to 25%, which is what the importer at home lives from, and would be free money. Countries are listed with what they make and what they need. The discount of a maker is worked out from customs and freight, so that a usual trip about breaks even.

**Amounts.** Each country sells and takes a limited amount a day, by its size and by whether it makes the good. Buying a lot at once costs more and moves the price there for weeks.

**Ways.** Ship: weeks, priced like sea freight at home by distance. Plane: days, priced by weight, so only light and dear goods pay. Truck to Canada and Mexico. Now and then a port is held up and loads come late.

**Customs.** One rate per group of goods at home and one per country.

**Nothing at home changes** in a game where nobody trades abroad: prices abroad have their own random numbers. Imports and exports count in the balance of each good.

## Where

`trade.json`, `Sim.Goods` for prices, `StorageOffice` for loads, `OrderMaterials` with a country in place of a region, bankruptcy, net worth, coming up, and saves (part of format 28 while that is not released).

## Check

A trader who looks at every deal every day, with $100,000, $10 million and $1 billion. Trading abroad may not beat running a business, and larger sums must earn less.
