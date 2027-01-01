# Giant projects (0.44.0)

An own island, a space company, a sports team and a new part of a city. They take years and hundreds of billions. Goes into version 1.0.

## The rules

- Four kinds (`content/eras/modern/giants.json`), one of each at a time. Anybody who can pay may begin. Island, space company and district have four steps, a team has two: the place in the league, which is bought at once, and the stadium.
- Every step has three or more ways to do it (`plans`): the usual way first, then larger, cheaper, faster or safer ones with their price.
- The work is paid on the first of every month. Without the money it stands still, and goes on by itself once there is enough. It can be paused and stopped after any step.
- Trouble comes at times, with two or three answers: pay, wait, or take a risk. Without an answer in 60 days the last one is taken. A risk shows later.
- Materials follow the prices of goods, so a project costs more while steel is dear.
- A finished step earns or costs every month. It fills up over its first years, and does worse in a recession. An island or district earns about what a good business does, a space company and a team less.
- Its worth counts in the net worth. It can be sold as a whole, for a fee.
- The player can spend a week there or give a party, which is good for the reputation.
- A team has strength, fans, a season every year, playoffs and titles. The player sets what the players may cost and the price of a ticket. Two drawn numbers decide each week, so 20 years of seasons take no time.
- Code: `Giant.cs`, `GameWorld.Giants.cs`, `GameWorld.Teams.cs`, `GiantsPack.cs`, `GiantReader.cs`, `GiantScreens.cs`.

## On the maps

- The stadium takes one whole block of its city that was a park, like a casino (`StadiumGround`). It comes in `TownView.Casinos` with `LotQuote.Stadium`, so every map draws it. Its lights are on Friday to Sunday in the season. After a sale the building stays, like a sold casino.
- A district lies behind the top right corner of the city's map (`GiantMap.AddToCity`), and has a map of its own with 25 blocks that fill up month by month (`GiantMap.District`). Nobody can buy a lot in it. It adds no neighborhood, so no save and no number of a lot changes.
- An island lies in the sea off its city on the map of the country (`CountryMap.OffShore` looks for water). Everything else gets a golden dot.

## Pictures

- `art/giant_stages.py <folder> <picture>`: 17 pictures, one for every stage, saved as `photo/giant-<kind>-<finished steps>.jpg` at 1008 by 704.
- `art/stadium_buildings.py` with `art/draw/stadiums.sh`: bowl (football, soccer), ballpark, arena (basketball, hockey), and the tower of a district. Put into the app with `OURS="stadium_ landmark" art/draw/take_beaches.py <folder> <shapes>`. The tower is only drawn from the front, because only the maps of a city and a district show it.
- `tycoon screens content/eras/modern <folder> --only-giants 1` shows every page with giant projects, over 24 years.

## Save format 41

`giants` with the projects, `stadiums` and `next`. Formats 38, 39 and 40 belong to other countries, crypto and options. Until those are in, their steps do nothing.

## With other countries

Islands and teams are limited to cities of the United States, where the league and the coast are known.

## Checks

`tycoon giants` builds many of each kind and prints what they cost, earn and how often things go wrong. `GiantTests`, `GiantScreenTests`, and the random taps in `PageTests` cover the rest.
