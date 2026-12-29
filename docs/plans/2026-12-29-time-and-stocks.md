# Version 0.24.0: time, the stock market and trading at a desk

## What Justin asked for (December 28, 2026)

- Time always goes on. No skipping, no faster speed, no pause. Slower while trading, much slower while the app is closed. Enough must happen to keep it fun.
- The market is like real life, with nights and weekends and with volume like real life.
- A large order moves the price. No safety net. The SEC may halt a share.
- Useful chart tools. No RSI, no MACD, and only volume at the bottom.
- "The Stretch & Snap" must be possible: trend channel, Bollinger Bands, 10-day and 50-day averages, a stop-loss and a target of twice the risk.
- Trading should feel like sitting at a computer.

## Time

| Where | One game day takes |
|---|---|
| Anywhere in the game | 1 real minute |
| On a page about something on the exchange | 24 real minutes, so an hour takes one |
| While the app is closed | 4 real hours, for at most 7 game days |

What is watched trades minute by minute (`GameWorld.Hours.cs`). Everything else trades once an hour between the bells, and every few hours outside them. A share that is watched moves as far in a day as one that is not.

## The market

About 94 of 100 shares change hands between 9:30 AM and 4 PM. The day trades early, late, at night and on weekends too, with few people and wider prices (`MarketHours.cs`).

**Large orders.** An order without a price limit takes what waits, then what owners sell on the way up (`Exchange.Sweep.cs`). The order page shows about where the price lands.

**Pauses.** A move of 15% within an hour, or up to 30% for risky shares, pauses a share for an hour. When a player's orders push a price to three times what it was, or to a third, the SEC stops trading in it for ten days of trading (`GameWorld.Halts.cs`). There is no fine.

## Traders who read charts

At each closing bell the game looks at every share for the setups in `ChartSetup.cs`, with the lines and lengths that the charts show. If it finds one, traders carry the price their way in 6 of 10 cases, and let it down in the others (`CompanyEngine.Follow`).

`tycoon setups` measures it over 16 worlds of 5 years each:

| Buying on | Trades won | Gain for each dollar at risk | More than the average share, for each trade |
|---|---|---|---|
| Any day | 42% | $0.16 | nothing |
| Averages cross | 40% | $0.13 | 0.2% |
| Channel and band | 47% | $0.33 | 0.5% |
| Stretch & Snap | 49% | $0.39 | 1.1% |

Selling short on it wins 42% of the time and earns less, because shares rise over the years. The setups work on shares of companies, not on funds, goods or currencies. The check fails if the edge disappears or grows too large.

## The desk

`desk:id` shows monitors in front of a picture from `art/desk.py`: the player's list and the news, the chart, and sideways also buyers and sellers. A tap on a monitor opens its page. `yourlist:id` is the list: what the player keeps an eye on, what they own, and the day's biggest moves.

**Chart signs** on the Market page lists the shares in which chart traders saw something in the last three days of trading.

## How much happens

Measured over 4 worlds of 500 days: 3 news items a day, a share that moves more than 8% on 42 of 100 days, and news in every visit of three minutes.

## Saves

Format 21 adds the hours of the market, orders that bring their own way out, the player's list, and how far chart traders carry a share.
