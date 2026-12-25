# Milestone (c): order books, AI traders and stocks

**Goal:** sixty listed companies with quarterly results trade in real order books against AI traders, and the player can buy, sell, short and borrow under the same rules as everyone.

**Spec:** the design doc linked in the project (Order books and AI traders, Margin, Companies). Approved on 2026-12-24 with two defaults: iPhone 12 is the oldest supported phone, and parodies use new names with no real names in the game or its files.

## Parts
- `Sim.Companies`: each company's hidden trend, its quarterly income statement, balance sheet and cash flow, analysts' estimates and what a share looks worth. Company cash is a real ledger account.
- `Sim.Markets`: `Exchange` holds one order book per share, does the matching, the opening auction, settlement, dividends and splits. `BrokerAccount` adds a player's lots, orders, margin loan and short positions.
- `Sim.Actors`: `TraderCrowd` makes every AI decision. It can only place orders through `Exchange`.
- `GameWorld` runs the daily timetable and turns commands into exchange calls.

## Rules
- A price only ever comes from a trade between two orders. The crowd's opinions never set it directly.
- Shares and money are conserved: all holdings, with shorts counted below zero, add up to the shares issued, and the ledger adds up to zero.
- AI orders pass the same cash and share checks as the player's. They are not written to the command log, because the seed already decides them.
- Prices move in whole cents. A trade is always an exact number of cents.
- Prices drop by the dividend on the day it is paid, so nobody earns by holding for one day.
- Trading hours are 9:00 to 17:00 on weekdays. Orders placed at other times join the 9:00 auction.
- The timetable each weekday: 7:00 results and dividends, 8:00 overnight opinions, 9:00 auction, hourly trading, 17:00 close, margin interest and index.
- Margin: 50% to open, 25% (long) or 30% (short) to keep. Below that comes a call with until the next close to fix it, then sales through the book. A shortfall becomes a debt.

## Tests
- Matching, auction, partial fills, reservations, splits, dividends, short sales, margin call and forced sale.
- Conservation of shares and money through years of trading.
- Statements balance for every company and quarter.
- Market statistics over many games: index return and swing, share swings, no frozen or runaway prices.
- Exploit bots: dividend capture, pump and dump, dip buying and post-result trading must not earn risk-free profit.
- Old saves open in the new version and get a market.

## Left for later
New listings, company takeovers and failures (f, h), credit rating letters (e), wash-sale rules (not planned), finished screens and notes on trades (d).
