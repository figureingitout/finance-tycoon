# Family life

Approved by Justin on 2026-12-27 as the second part of finishing version 1.0: dating, marriage, children, growing old, a quiet goodbye, playing on as a child you pick, estate tax, and trusts for the player's own money. Everything stays PG. There is no divorce in this version (Justin, 2026-12-27); a marriage ends only when one of the two dies.

Everything lives in `Family` (`src/Sim.World`), with its numbers in `content/eras/modern/family.json`. It has its own random numbers, so somebody who never uses it plays the same world as before.

## Time

- Family time is a number of hours a week next to work, study and business. It tires less than half as much as work.
- A partner needs 3 to 7 hours, a child under 18 needs 3, a grown child 1. Closeness (0 to 100) moves a little each week toward what the hours given allow.
- When somebody joins the family, free hours are filled up to what they need. The player can always change it.

## Meeting, marrying

- Three people within ten years of the player's age, always 18 or older, change every month. Asking one out shows the real odds first.
- An evening out or a trip costs money and adds closeness, once a week. Dating ends by itself after three months below 20.
- Marrying needs closeness 60 and half a year together. Three sizes of wedding.
- A married partner works and pays part of their income into the household. Being close makes life more pleasant; a home too small for everybody makes it less so.

## Children

- A baby if the younger of a married couple is 45 or younger, or adoption at any age, also alone. At most eight. The player can choose and change names.
- Children cost money every month, less the child tax credit. If a parent with almost nothing cannot pay, relatives help. Nobody is taken away.
- Schools and time with a capable parent build the same three skills the player has. At 18: work, study on their own loan, a state college or a private one.
- Grown children work, marry and have children by themselves.

## Growing old

- `RunRules.Aging` is chosen when a run starts and never changes. The start screen has it on. Runs saved before this version have it off.
- Nobody dies before 65. The yearly chances follow the official United States life table, rounded, and end at 110. The player's own children never die first.
- Without children the game says so at 60 and at 65, and that adopting is always possible.
- At death the estate is settled at once, a short message says goodbye, and time stops until the player picks a child to play on as. The run's goal goes on. Without a child the run ends and gets its result.
- The child keeps their own skills, job, savings and partner, and starts with a clean credit file. A child under 18 has a guardian: no living costs, and no job, loans or dating until 18.
- Best runs are listed apart with and without aging.

## What the child gets

- Everything, less what was owed. Unsecured debts beyond what was owned are cleared.
- Court costs: 4% of the first $1 million, 1% up to $25 million, 0.5% above. A living trust avoids them.
- Estate tax: 40% of what is above $15.48 million, or twice that for somebody who was ever married, less what was used up by gifts. The limit moves with prices. The owner's menu can change the rate.
- What cash cannot pay is spread over ten years at the base rate plus 1%.
- For gains tax, everything counts as bought on the day of death at that day's value.

## Trusts for the player's own money

- **Living trust**: costs a fee once. Still taxed, but no court costs.
- **Family trust**: money given away for good. It is not part of the player's net worth, cannot be taken back or claimed by lenders, and passes without estate tax. A trustee invests it as cash, bonds, a mix, or shares, and pays its own tax on gains.
- Each year $20,000 per child and grandchild can be given, twice that when married. More uses up the estate limit, and beyond that gift tax is due.
- Nobody can give away money that is needed to pay debts: what is left must be worth at least twice what is owed.
- A trust can pay what the children cost. A child who took over and is 18 can take out any amount.

## Simplifications

Everyone gets the whole child credit. A trust pays tax like a person. A trust can pass through any number of generations. The partner lives from their own income and savings after the player's death, and the child who takes over gets the whole estate.

## Checks

- `FamilyTests`, and pages in `PageTests`.
- `tycoon families`: many whole lifetimes with aging, over several generations.

Saves are format 14.

## Not in this part

Divorce, a will that splits between relatives, handing over while still alive, couples taxed together, and trusts for businesses (the next part).
