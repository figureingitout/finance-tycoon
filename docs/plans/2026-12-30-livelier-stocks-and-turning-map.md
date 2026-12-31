# Version 0.27.0: livelier stocks, and a map that turns

## What Justin asked for (December 30, 2026)

- "I still feel like the stock trading needs some work. Like I don't feel like there's good movement on there. Maybe it's because lack of volume."
- "Remember this is a game. I like realism but it still needs to have enough fake to be fun."
- "Maybe like you already have it when trading time slows but the volatility and volume are high. I want it easier to trade but not to easy." (chosen: quiet hours fly by)
- "On the map I should be able to rotate or twist the screen so I can more easily click smaller properties behind larger ones."

- "The building shouldn't have to be empty to upgrade." (see the plan for upgrades, December 28)

## Stocks

**Time.** Four fifths of the time on a share's page used to pass in nights, weekends and early or late trading, with hardly a trade. Those hours now pass at the usual fast pace. Five minutes before the opening bell the clock slows down again (`LocalGameService`, `ClockView.IsHurrying`).

**Bursts** (`Bursts.cs`). About once a day a share gets lively for 15 to 45 minutes. It swings several times as far as usual, far more shares change hands, and it leans up or down. The whole market has bursts of its own. When one comes depends only on the number of the game, the share and the day, so nothing is saved.

**Swings** (`CompanyEngine`). A share's own mood swings further and lasts longer. The market as a whole swings about as before, and the further its mood runs, the harder it is pulled back. Otherwise one game in a hundred fell by two thirds. A leaning burst pulls harder too, because its extra swing would pay whoever evens out wild shares every month. Risk above the usual counts for less than half: feelings come back, so evening out a mix of the wildest shares every month would otherwise pay 40% a year without any skill.

**Wild runs in giants.** A run could lift a $4 trillion company to $61 trillion in four months and take the funds with it. The more a company is worth next to what the economy makes in a year, the slower a run climbs. The whole market fund holds at most 15% in one company, like the index.

**Buybacks.** A cheap company could buy back a third of itself every year, and the family that founded it kept all its shares, until it held more than there were and a game stopped after 46 years. Now a company buys back at most 3% of itself in a quarter, and a family sells when it would hold more than three quarters.

**Costs** (`TraderCrowd`). Market makers keep a much smaller gap between their prices and always offer both sides.

**Prices follow news at once.** At the end of an hour, prices used to lack more than a third of that hour's news. The rest came the next day, so whoever bought what had just turned up earned far too much. Two causes: makers still counted on the last trade from before the news, and in many quarters of an hour nobody traded after the news at all. Now makers count the last trade at its price after the news, and somebody always trades a few shares right away.

**Checks.** `tycoon active` measures movement, volume and what joining a burst earns. `tycoon setups`, `tycoon market` and `tycoon funds` see to it that no trick is a sure thing and that funds still grow.

## The map

- Twist with two fingers, or tap the round button. The map turns in quarters. A twist first leaned the map a little (changed in version 0.27.1, see 2026-12-31-smooth-turning.md).
- Every building has real pictures from its other three sides (`Art/city1` to `city3`), drawn by the same scripts in `art` as the first side, at four fifths of the size. The workflow "Pictures" draws them on 18 computers.
- Pictures of a side are loaded when the map turns there, and the others are dropped again.
- `CityMap` works everything out for a turn: where lots stand, which one is in front, and where a tap lands (`TurnTests`).
