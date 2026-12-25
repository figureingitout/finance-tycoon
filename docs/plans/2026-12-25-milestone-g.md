# Milestone (g): property and the 3D city

## Goal

A player can look around 24 cities, buy a home, shop, office, warehouse or empty land, borrow for it, rent it out, live in it, and have something new built by a construction company, which can be their own.

## Spec

Approved on 2026-12-25 with the largest map: 4 regions, 24 cities, 192 neighborhoods and about 30,000 lots. From the first brief: houses, apartments, offices, shops, warehouses, hotels, factories and land; permits and building; rent by place, condition, demand and the economy; vacancy, upkeep, property tax, insurance and mortgage; companies that lease, with sale and leaseback; mortgages at the base rate plus a spread for credit, and foreclosure; listings and auctions where everyone follows the same rules; neighborhoods simulated as a whole and single lots only once someone owns or looks at them; a map to scroll and zoom from the world down to one lot, loaded in parts; for each lot its owner, price, rent, zoning and what is near; colors for price, yield, vacancy and owner. Construction companies bid for jobs, buy materials, build in stages and are paid after each. Property loses value on paper for tax. Also: the money free to spend is on every screen.

## How it is built

**Map (`map.json`).** Region, city, neighborhood. A neighborhood has a character (downtown, old town, waterfront, garden suburb and so on) that says what stands there and what it costs. A city has a size, a price level, a growth trend and how hard it swings. Names are only in this file.

**The market (`Sim.Property/CityMarket`).** Every month, for each neighborhood and each of five uses (homes, offices, shops, industry, hotels): demand follows the city's jobs, and the city's jobs follow the country plus waves of the city's own. Space that is taken moves slowly toward demand. Rent rises when little is empty and falls when much is. The price moves toward what the rent is worth at today's interest rates, with some momentum, so there are booms and slumps. When prices are well above what building costs, builders add space, which arrives a year or two later. 960 small sums a month, so skipping stays fast.

**Lots (`LotMaker`).** The place, size, building, age and owner of each lot come from the run's seed and the lot's number, without being saved. A lot is saved only once something about it changes: a new owner, a new building, a repair.

**Owning.** Price is the neighborhood's price for that use, times size, quality and condition. Buying costs 2% and selling 5%. An owner sets the rent or lets a manager do it for 8%. Homes let by the unit; offices, shops, industry and hotels let to businesses for years at a time. Costs are property tax, insurance and upkeep, and condition falls without repairs. A person can live in a home they own.

**Buying and selling.** Each neighborhood has lots for sale, drawn from the seed and the month. An offer can also be made for a lot that is not for sale, at a higher price. An own listing gets offers from investors according to its price and the mood of the market. Auctions take place on a day, and everyone's bid is a command.

**Mortgages.** An account on the credit file with the lot behind it. The rate is the ten-year yield plus a spread for credit and use. The bank lends up to 80% to 95% of a home to live in and 75% of anything let, and only as much as income and rent can carry. After four missed months the bank sells the lot at auction. What is left goes to the owner, and what is missing stays a debt.

**Building (`Sim.Property/Works`).** A client picks a lot and a building, gets a permit, and construction companies bid: a price, a time and a name for finishing on time. Six stages: permit, foundation, frame, shell, finishing, handover. Each needs its own materials, crews and days. Materials are bought in the region's goods market. A late load holds up the stage. The client pays after each stage. The builder carries the risk that materials get dearer.

**Construction companies.** A new kind of private business. It works on jobs instead of steady sales: the owner picks jobs to bid for, sets the margin and hires crews. The city's own building (the space that arrives above) is also handed out as jobs, so there is work without the player.

**Companies.** Private businesses can work in a building their owner owns and then pay no rent for that place. Listed companies own or lease their head office and halls, offer sale and leaseback when they need cash, and pay their lease every month. An own warehouse stores goods without the storage fee.

**Pictures.** Every kind of building is rendered on its own in Blender in the approved look, seen from the same side, with a clear background. The map puts them together back to front over streets and parks, and draws lot edges in blue by what the player wants to see. Only the blocks on the screen are loaded.

**Saves.** Format 8, engine 9, pack 0.9.0. Older games get the map when they are opened.

## Order of work

1. Map file, reader, market, long tests of the market by itself.
2. Lots, owning, renting, costs, tax, living in an own home.
3. Mortgages, foreclosure, listings, offers, auctions.
4. Building works, construction companies, jobs.
5. Companies as tenants and owners, own warehouses.
6. Pictures and the map view; property screens; guide texts.
7. Save format 8, long games, speed, TestFlight.

## Not in this part

- Player banks that give mortgages: milestone (i). Until then lenders are the banks of the outside world.
- Travel to a region before an auction: milestone (l).
- Full bankruptcy of large companies: milestone (h).

## Tests

- Money adds up through buying, mortgages, foreclosure, auctions and building. Materials used by builders are bought in the goods market.
- The same seed gives the same lots, and an untouched lot takes no room in a save.
- Prices, rents and vacancy stay in believable ranges in 1,000 games of 50 years, and cities differ from each other.
- Buying at random with a mortgage is no free money, and careful buying beats it.
- Old saves of every format open and get the map.
- A quarter still skips in well under 5 seconds.
