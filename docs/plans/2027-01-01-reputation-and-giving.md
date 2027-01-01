# Reputation and giving (0.45.0)

Justin, 2027-01-01: "give to hospitals and schools, get your name on them, past deals change how people treat you."

## Rules that do not change

- Success is never punished. Nobody thinks less of somebody for being rich, and nothing is asked of the rich.
- No politics, lobbying or bribery. Giving buys no favors from anybody in office.
- Giving costs money, always. Tax savings are at most 35 cents per dollar, as in real life.
- What trust changes stays small: a player who ignores all of it can win just as well.

## Giving

- Six causes in every city (`giving.json`): a children's hospital, a school, a college, a library, a museum, an animal shelter. Money without a name from $25 on, or one of seven gifts with a name, from a bench to a building and one for the whole country.
- The name is the player's own, the family's, or that of a relative or ancestor. Names stay when the giver dies.
- Paid at once, or from $50,000 on a fifth now and a fifth in each of the next four years. Who does not pay within 60 days loses the name, and the town remembers it.
- A building takes a free park block of its city, like a casino (`FreeIn`), so no lot or saved game changes. It is a building site until it opens.
- `TaxMath.Deduct`: up to 60% of the income, above 0.5% of it, the rest waits for five years. `tax.json`, `gifts`.

## What people think

- Five groups: owners who sell (`Sellers`), builders, staff, tenants, the town. From -100 to 100, zero for a stranger. 20 kinds of deeds move it (`DeedRules` in `GameWorld.Trust.cs`), and 2% fades every month. The last 80 deeds are kept and shown.
- At most: owners of buildings go 2% lower and owners of businesses 3%, builders ask 4% less (5% more), staff are 0.05 more content, 15% less stands empty, 15 points of reputation.
- From 40 on, owners call before a sign goes up (`Estate.CallAbout`): one fixed price, 3 to 6% below what the building is worth, for 30 days.
- A gift counts by its size (two points for every further zero) and by how much of everything its giver has (up to 12). Small gifts in a row count like one large gift.
- Names on walls lift the town's trust to a level within a year and hold it there.
- An heir starts with half.

## Save format 42

`giving` in the world: random numbers, gifts, names with their deeds. `calls` in the property market. `gifts` and `gifts_carried_0` to `_4` in every tax year. An older save begins with nothing given and nobody remembering anything.

Formats 38 to 41 belong to parts of the game that are made at the same time. Here they are empty steps, and their sample saves are copies of format 37. Both are replaced when those parts join.

## Pictures

`art/giving_buildings.py`, drawn by `art/draw/giving.sh <folder> <city|lights|snow|leaves> <side>` and `giving.sh <folder> photo`, put into the app with `OURS=giving_ art/draw/take_beaches.py <folder> <shapes>`. The screens: `tycoon screens content/eras/modern <folder> --only-giving 1`.
