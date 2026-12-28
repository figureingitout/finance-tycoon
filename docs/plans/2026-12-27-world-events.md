# World events, version 0.18.0

Approved by Justin on 2026-12-27 (card "Start it now"). Recessions, booms and busts in one industry, new technology that shakes up old companies, hacks, property booms and crashes, bank panics.

## What Justin was promised

- Events reach the news, prices, jobs, homes and banks together.
- Most show warning signs first, so careful players can prepare or bet on them.
- They never target anybody for being rich.
- A switch turns them off in sandbox games. They also appear in games that already run.
- Pictures before it goes to TestFlight.

## How an event goes

1. **Warning signs.** One to three headlines, some weeks apart. It may still come to nothing. A cyberattack has no such stage.
2. **Under way.** It happens on one day, and then goes on for some months with more headlines.
3. **The end**, better or worse than people thought.

Both stages are bets like company stories (`CompanyEngine.Stories.cs`): how a stage ends is drawn on its first day and stays hidden, each headline is a hint, and prices always hold what the crowd expects. So buying or selling on a headline earns nothing on average. A careful reader who trusts reports more than talk does slightly better.

At most two events at once, and never two of one group. Recessions have their own odds: they strike as often as slumps did before (0.8% a month, three times that while short rates are above long ones). The economy no longer draws its own slumps in worlds that have events.

## What an event moves

| Part | How |
|---|---|
| Shares | A push for the whole market (times beta) and for lines of business, added to what a share looks worth. At the end it becomes lasting outlook and growth, so the price does not jump. |
| Economy | A shock to spending or to costs, through the same door as before (`AddShock`), and people hired or let go. |
| Private businesses | More or fewer customers in that line of business while it lasts. |
| Banks | People worry about all banks while it lasts. |
| Goods | Makers stand still in some regions (`StopMakers`). |
| Homes and buildings | Prices in one city move at once with the news, and its jobs follow. The move fades by 7% a year. |

## Rules that must stay

- **The slump is already in the price.** A drop in spending takes a year to reach profits, rates and lenders, and all of that is public only later. Measured in pairs of worlds, a 5% drop in spending pulls shares down by 11% over ten months and lets go over four years. Without care, everybody could sell short on the headline. So shares fall at once by all that the crowd expects, and `EventMath.AlreadyExpected` takes back month by month what then comes through the figures.
- **Holders are paid for the risk.** Most events are bad for shares, so without anything else shares would sink from event to event. Every day without news therefore adds what the first headlines take on average (`PayForRisk`).
- When prices in a city jump, all prices that owners or buyers named before are off. An old price would be a gift.
- A cost shock of 1% moves shares by less than 1%, so it needs no such correction.
- Only the world and dice choose events. Nothing looks at what a player owns.
- Saves are format 16. Old saves get events, except sandbox games with surprises off.

## Checks

`EventTests`, and players in `tycoon market` who sell or buy on every headline, bet against them, read them with care, or hold through them. The other long checks run again, because recessions now come from here.

## Bonds, gold, currencies and futures

A recession pulls interest rates down over more than a year. If prices followed only the figures, anyone could read the headline and buy bonds or rate futures. So `content/eras/modern/pulls.json` holds what each event does to rates, bonds, gold, currencies and goods, measured by playing the same games with and without the event (`tycoon pulls`). Prices take 60% of the largest move on the first day, weighted by how likely traders think the event is while there are only signs, and the rest fades over four years. Futures add what forecasts from published figures miss. `tycoon futures` buys everything the day after a headline and checks that no bet pays. Run `tycoon pulls` again after any change to the economy, goods, or what events do.
