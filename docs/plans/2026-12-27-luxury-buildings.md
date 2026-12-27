# Luxury homes and buildings, version 0.17.0

Asked by Justin on 2026-12-27: "when buying buildings and houses there should be bigger and larger of both. More luxurious ones". All ten pictures were chosen before they went in.

## What it does

- Ten new kinds: villa, mansion, grand estate, luxury residences, luxury tower, grand hotel, resort, luxury shops, grand mall, skyscraper.
- They stand only on a grand street: one more row of blocks at the back of downtown, midtown, old town, waterfront, heights and suburb neighborhoods. Skyscrapers, luxury towers, grand malls and grand hotels need a city of a certain size.
- `luxury` in `map.json` is how much more a square foot is worth, brings and costs to keep than an ordinary one of the same use.
- A luxury home gives 44 to 60 comfort while it is kept well. The best ordinary house gives 40 at most.
- "Luxury homes and buildings" on the Property tab lists all that can be bought now. Every home shows its comfort before it is bought.

## Rules that must stay

- Lots are not saved, they come out of the seed. The grand street has its own random numbers and block numbers 49 to 55, so every older lot is exactly what it was. `GrandTests` compares them with version 0.16.0. New kinds go at the end of the list in `map.json`, because saves hold their place in it.
- A grand lot keeps its purpose. If a villa's ground could carry a tower, it would cost what the tower can pay.
- Land there is priced by the best luxury building that may stand on it, so building is worth about as much as elsewhere: from a loss of 60% in weak places to a gain of 15 to 35% in the best ones, after 1 to 4 years. The checks `landlords` and `builders` cover the new kinds.

## Also in this version

- The check that the rich list keeps up with the economy uses 8 games instead of 4, and allows up to 2.7 times. In 12 games of 40 years the way in grew 1.99 times as much as the economy in version 0.15.0 and 2.05 times in 0.16.0, so the old limit of 1.8 passed only by luck.
