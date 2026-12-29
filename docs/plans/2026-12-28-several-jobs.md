# Version 0.23.0: several jobs on one building, rush jobs, shorter building times

## What Justin asked for (December 28, 2026)

- "The time to upgrade a house seems excessive." Yes to new buildings getting quicker too.
- "You should be [able] to do multiple upgrades at once. This game is to be like real life but money is king."
- Yes to paying extra for a rush job.
- "Change ground to land."

## Rules

**Times.** All building days in `map.json` are a third of what they were. Prices are the same.

**Several jobs.** One building can have any mix of upgrades under way, each with its own builder, bids, price and bills. There can be one renovation and one set of floors at a time, and the same thing is never ordered twice. A new building needs the lot to itself. Size and price are fixed when a job is ordered. Selling, tearing down or stopping calls off all of them.

**Noise.** Tenants pay less while work goes on: 3 points for each job inside, 6 for each outside, and never more than 10 together.

**Rush jobs.** `RushJob` sets the pace of a job once a builder is chosen. Overtime is one and a half times as fast for 20% more, day and night three times as fast for 60% more, both on what is still to be paid. Permits and materials come sooner too. The player's own building company asks nothing extra, but its crews are busy with the job. The pace goes back to usual when a builder goes broke.

## Saves

Format 19. A job from before has the usual pace, and an old choice of a builder names no job, which means the first one.

## Tests

`UpgradeTests` and `WorksTests`: several jobs finish on their own days, calling one off leaves the others, a rush costs and saves what the page says, the own company asks nothing, and money adds up. The sample save of format 19 holds a home with two jobs, one of them rushed.
