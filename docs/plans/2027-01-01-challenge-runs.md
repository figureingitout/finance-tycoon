# Challenge runs (0.46.0)

A fourth way to play beside a money goal, a number of years and a sandbox: a hard beginning or narrow rules, one way to win, and a medal for how fast.

## The three

| | Begins with | Won when | Gold, silver |
|---|---|---|---|
| A million in debt | $1,000,000 of debt at 1%, $2,000, a degree and its student loan | the debt is gone and the net worth is not below zero | 6, 9 years |
| The failing bakery | six bakeries that lose money, a loan of a fifth of their yearly sales, $20,000 | four quarters in a row with a profit, no loan, no unpaid bills | 2.5, 4 years |
| Nothing but property | $60,000, a trade license and its loan | property is worth $2,000,000 after everything that is owed | 8, 12 years |

Any later win is bronze. All numbers and texts are in `content/eras/modern/challenges.json`, so another challenge of one of these kinds only needs data.

## Rules

- A challenge is lost by going bankrupt, when the player dies (it lasts one lifetime), or when the business it is about is no longer the player's. Selling part of it on the stock market counts too. Pages where that can happen say so first.
- Won or lost, the run goes on and everything opens. The result never changes.
- The days for the medals, the target and the quarters are copied into `RunRules` when the run begins, so a later pack never changes a run that is going on.
- "Nothing but property" lists what is allowed, as `PlayArea`. Every command belongs to one area (`GameWorld.AreaOf`). A command that is in none is refused there, and a test fails until it gets one.
- Lenders see the old debt like any other. Each month it takes a tenth of what the player earns, at least $100.
- The bakery is rehearsed for four quarters before the first day (`FirmEngine.Inherit`), so its books show how it got there.

## Around it

- Start page: "Challenges" opens the list. "How to play" has them as a fourth choice.
- Goal page: what is left, the medal that can still be won, and the rules. The portfolio, the profile and the widget show the same progress.
- First steps, lessons and weekly goals skip what is closed. Closed pages can be read, with a note at the top.
- Best runs: only won challenges, the fastest first, each challenge by itself.
- Reports: how each challenge ends, how long it took and how far it got.

## Checks

`tycoon challenges content/eras/modern --part 1` (2, 3) plays one of them with players who try, try harder, wait, and give up. Waiting must never win, giving up must lose, and trying must win most games.

## Save format 43

`rules`: `challenge`, `gold_days`, `silver_days`. `goal`: `loss`, `medal`, `debt`, `firm`. Steps 38 to 42 are empty and belong to other countries, crypto, options, giant projects and reputation. `SaveTests.SamplesToCome` lists the formats whose sample files are made when the parts are joined.
