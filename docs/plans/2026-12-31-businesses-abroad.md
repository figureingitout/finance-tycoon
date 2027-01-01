# Other countries, part 3: businesses there

Approved by Justin on December 31, 2026 and built. Not in a released version yet.

## What the player can do

- Compare 23 countries: tax on profit, pay and customers against home, and how the country is doing.
- Start a business there from nothing, or buy the one that is for sale in each country.
- Run it like one at home: prices, pay, staff, materials, places of work, loans, selling.
- Let it use a building they own in the same country.

## Rules

**Which kinds.** 23 of the 33. Carriers, warehouses and builders live from routes, goods and jobs at home, and a casino needs a license that only the home country gives, so they stay there. A dealership abroad earns like any shop but gives its owner no dealer price at home.

**Shops and services** charge and pay what is usual there. A country with low pay makes a smaller business in dollars and not a better one.

**Makers of goods** sell at the country's price for the good, from `trade.json`. How many hands the work takes is worked out so that a usual maker earns a usual profit. About 30% of these costs follow the country's own money.

**Customers** follow the size of the country, its growth and its own good and bad times. Events at home do not count there.

**Tax.** Each country has one rate on profit (`business_tax` in `world.json`), and the business always pays it itself. What it pays out is taxed at home as a dividend.

**A manager from there** runs it from the first day. The player cannot work there.

**Dearer to start.** Papers cost six times as much, and it opens 30 days later. Lenders give 15% less and want one point more interest.

**Only at home:** loans from the Central Bank, going public, and ordering materials from elsewhere.

**Offers.** One business is for sale in every country at all times. A new game or an old save fills up within weeks, one a day.

**Nothing at home changes:** everything abroad has its own random numbers.

## Where

`FirmEngine.Abroad.cs`, `Firm.Country`, `GameWorld.Abroad.cs`, `FirmReader` and `DealReader`, and the pages `firmnations`, `firmnation` and `founding` with a country. `FoundFirm` takes a country in place of a region. Saves are part of format 28 while that is not released.

## Check

`tycoon firms-abroad` starts the same business in every country and in each region at home and runs all of them the same way. Over 34 games of 10 years the middle one at home gains 2.3% a year above inflation with a paid manager, and the middle ones abroad lie between 1.4% (Japan) and 5.7% (India). No country may be a gift or a trap.

## Reports

`RunReport` says in which country each business works. `RunWatch` counts good and bad quarters, profit and taxes paid for each country.
