# Milestone (f), part two: shipments, storage and freight

## Goal

Goods take time and money to get from one region to another, a player can buy them, keep them and send them where they sell for more, and companies that carry and store goods can be owned.

## Spec

The design doc's "The forty goods and their shipments", part f2: "shipments, routes, delays, rented warehouse space and freight companies". Approved on 2026-12-25 with: tracked shipments between the four regions with a cost and an arrival date; warehouses to store goods in, which also makes buying cheap and waiting possible; freight companies that carry goods; delays when a route has trouble.

## How it is built

**Data.** `freight.json` lists the ways to move goods (road, rail, sea), the routes between regions with days, price and room for each, and what storage costs. `goods.json` says for each good how much one unit weighs, how much of it spoils in a year, and whether it flows through pipes and wires or cannot be moved at all.

**`Sim.Goods`: routes and shipments.** What traders move between regions leaves the store of one region and arrives days later as a `Shipment` with a cargo, an owner, a carrier, a route and an arrival day. Traders take the route that is cheapest once price and days are counted. A busy route gets dearer, and so does all freight when diesel does. Storms, strikes and full ports block part of a route for days: loads on it arrive late, and new ones go another way or wait.

- Electricity, natural gas and heating gas move at once, through grids and pipes. Ready-mix concrete is only sold where it is made.
- Sellers count on what is on its way, so prices do not swing back and forth. A late load no longer counts, so a blocked route makes goods dearer where they are awaited.
- Made + imported + opening stock equals used + exported + in store + on the way + kept by owners, to the thousandth of a unit.

**`Sim.Firms/StorageOffice`: goods that a person keeps.** Buy goods in any region at today's price and they lie in rented space there. Rent goes by weight and day, and rises when the region's halls are full. Some goods spoil slowly. Sell them there, or send them to another region by a route of choice. Gains are taxed as short-term gains; rent and freight count as part of the cost. Unpaid rent is taken out of the goods.

**Businesses.** A business can order a material from another region, with a shipment and an arrival date. Its own store holds 60 days of materials; more than that pays rent. Four new kinds of business: a trucking firm, a short railway, a shipping line and a warehouse firm. Their price is the going freight or storage rate, and their orders follow the traffic in their region. Loads that the owner sends by a way that one of their own firms works go to that firm at the market price.

**Listed freight and storage companies** earn more when rates are high.

**Saves.** Format 6, engine 7, pack 0.7.0. Older games open with empty routes and no stored goods.

## Not in this part

- Warehouse buildings to own as property, and deliveries to building sites: milestone (g).
- Takeovers, founding companies and share launches: part three.

## Tests

- Counts add up with loads on the way and goods in storage. Loads arrive on their day. Trouble makes them late and the news says so.
- A blocked route makes goods dearer at the far end. Traders use another way.
- Buying, storing, spoiling, sending and selling: money and goods are conserved, tax is recorded, bankruptcy clears it.
- Buying a lot to push a price up and selling into it loses money. Mass test: a careful goods trader does not beat a good business owner.
- Freight firms balance their books and do better when traffic is heavy.
- Old saves open, new ones resume exactly, 1,000 games of 50 years.
