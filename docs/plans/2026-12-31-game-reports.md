# Game reports from test builds

Asked for on December 31, 2026: "build something in the game that will generate a report on the game to help you continue to build and optimize", then "what's being used and not used and why", then "where it sends you daily weekly monthly etc reports and you can review them". The game itself asks the player nothing. Whoever reads the reports asks.

## What it does

- Only builds with the owner's menu (`TYCOON_ADMIN_TOOLS`), so only TestFlight. The App Store build has no reports, and Apple's privacy answers stay as they are.
- After each day, week and month in which somebody played, one report goes out the next time the app is open. Each is only about that time. Nothing goes out about time in which nobody played.
- Settings, Game reports: read it, send one now, save it to Files, or turn it off.
- Never for a player whom Apple's age check says is under 13. There is no name in it.

## What is in it

1. What looks wrong (`RunWatch`): numbers that cannot be right or hardly ever happen, such as books that do not add up, a listed share that nobody traded all day, a large company that moved 40% in a day, prices of homes or inflation far from usual, a business that keeps 60% of its sales, or 40 messages in one game day. Then the days on which the net worth changed by a fifth or more, and which part of it did.
2. How the run and its world are doing (`RunReport`): seed, wealth and what it is made of, each business, bank and kind of building, work, debts, family, goals, inflation, the index, how many shares moved or were halted.
3. The player's own orders that moved a price by 1% or more (`OwnMoves`): what, how large, the time of day, and the price before and after. The 20 that moved it the furthest.
4. What happened in the run (`RunWatch`): money in and out by topic, trades of each kind with gains and losses, profit of each kind of business, messages, news of each kind, and the most and least of inflation, rates, the index and home prices.
5. Every part of the game (`UsageLog.Parts`): how often it was opened, for how long, how much was done there, how often the player left within four seconds or closed a sheet without doing it.
6. Parts that were never opened, and whether the player had enough money for them.
7. What the game refused, and on which page.
8. Faults, memory, battery, how smoothly each page runs, how long pages, taps, hours and saves take (`HealthLog`).

Asked for on December 31, 2026 at 5:02 PM in Chicago: the reports cover everything in the game, and any data that can help improve it. So whatever is added to the game also tells the reports about itself: what the player owns of it in `RunReport`, what happens with it and what would be wrong in `RunWatch`.

A new page must be added to a part in `UsageLog.Parts`, or a test fails.

## How it works

`ReportBook` keeps three logs side by side, for the day, the week and the month, in `reports.txt`. When one is over, its report goes into the same box as the notes from "Suggestions and problems" (`FeedbackBox`), with the kind `report`. At most ten reports wait for the internet, so they never crowd out the player's own notes. The database takes up to 16,000 letters for a report.

If reports are ever wanted from everyone: ask each player first, change the privacy policy and Apple's App Privacy answers, and only then take the symbol away.

For casinos: rounds, bets and payouts of each game, visits, and what each of the player's own casinos wins. A game that is far from its rules after many rounds stands under what looks wrong.
