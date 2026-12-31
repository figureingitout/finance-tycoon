# Upgrading buildings, version 0.21.0

Asked by Justin on 2026-12-28: "Can we add in the ability to upgrade building", and then: "I'm thinking like add an additional story or add on to the house. So the answer is c and then some", where c was renovating, more floors and extras.

## What it does

- **Make it nicer.** Every building has a finish: Basic, Standard, Good, High-end or Finest. A renovation lifts it by one or more steps. Rent and value go up with it. Repairs are part of the work, tenants stay, and nobody new moves in until it is done.
- **Make it taller.** Up to a third more floors, for every kind except industry. Tenants and owners stay (since version 0.27.0, see below). The city wants a fee for the permit. The building looks taller on the map and on its page.
- **Add on to it.** Nine things, each once: side wing, bigger garage, finished basement, pool, guest house, solar panels, parking garage, gym and roof terrace. The list `extras` in `map.json` says which kinds of building can have them, what they add and what they cost. Tenants and owners stay. In an own home they add comfort, and while builders are there the home is less comfortable.
- Builders bid for all of it, as for a new building, with the same material prices and the same risk of delays. A player's own construction company can do the work.
- The sheet "Upgrade it" shows for each choice what it costs, how long it takes, the extra rent, and what it adds to the value.

## Rules that must stay

- The finish is not a new number in a save. It is read from the quality that every building already had, so buildings in older games can be upgraded too.
- Costs follow the size and kind of building, gains follow the neighborhood. About half of all upgrades pay back at once, the best places gain 20 to 40%, and cheap places lose money. `UpgradeTests` and the check `landlords` hold this: a landlord who also renovates where it pays must not do worse than one who only repairs, and must not get rich without risk.
- `Extras` in a save has one bit for each thing, in the order of the list in `map.json`. New ones go at the end, and there can be 30.
- Things that are added cost the same or more than they bring in the middle of all lots, and up to 1.5 times less in the best places. A sitting tenant pays for new space only as the lease is renewed.
- The fee for floors, side wings and guest houses takes 75% of what the new space is worth above its cost, so that it is no free money.
- An upgrade that is given up leaves the building as it was. Selling or tearing down leaves nothing of it behind.
- Saves are format 18, which is also the format of the new company names. Older saves get the new fields with nothing in them.

## Floors with tenants inside, version 0.27.0

Justin on 2026-12-30: a building should not have to be empty to upgrade.

- While builders put floors on top, tenants pay a quarter less, twice as many leave as usual, and nobody new moves in. `Estate.GetsTaller` asks the world for this, so nothing is saved.
- Tenants who stay keep paying what they paid for each unit. In shops and offices one tenant can have the whole building: the new space brings rent once the lease is renewed.
- When it is done, the new units are offered only if the building was empty before. Otherwise the owner's own setting counts.
- Only a new building in place of the old one still needs an empty lot. A building that a listed company rents can't be changed until it moves out.

## Pictures

`art/tall.py` draws the taller buildings, and houses with a side wing or a pool, from the same scripts as the ordinary ones, with the same lit windows. New kinds of building need a line there, or they keep their picture when floors are added. The other things do not show on the picture. They are listed on the page of the building.
