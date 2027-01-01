# Asset managers and your own ETFs

Asked for on 2026-12-31: make ETFs in the game, choose what is inside, and take them public. They are made by an asset
manager, a business of its own, and not by the hedge fund, which stays as it is. Approved the same evening for 0.40.0, the
last update before the App Store.

## What a player can do

1. **Start an asset manager.** It costs $25,000 once, has its own name and its own bank account, and pays staff and an
   office every month: $3,000, $1,500 more for each ETF, and 0.03% a year of all the money in them.
2. **Build an ETF.** Up to 50 different companies, gold and bond funds. The money is spread equally, by size, or as the
   player writes down. The page shows how that mix would have done before, next to the whole market.
3. **Take it public.** A name, a ticker, a yearly fee from 0% to 2%, and at least $250,000 of the player's own money. That
   money buys what is inside, and the player gets shares of the ETF for it. It starts trading at the next opening bell.
4. **Watch others come and go.** They come when it did better than the market, when it rose, when it is new and when the
   fee is low, and leave when it is the other way around. More people look when the maker has a good name and a lot of own
   money in it. What they bring buys the shares inside.
5. **Earn.** The fee is taken from the ETF every day and arrives on the first of the month.
6. **Change, close or sell.** What is inside changes after the next close. A closed ETF pays everyone out. The whole
   business can be sold for 8 years of what it earns on other people's money, less while it is younger than 3 years.

The game says on the start page and on the page of the business how this is different from a hedge fund.

## How it works inside

- `MadeFund` is what is special about a fund that a person made. It hangs on a normal `Fund`, so charts, orders, dividends,
  taxes and the AI traders work as they do for the other funds. `AssetEngine.Made.cs` keeps what is inside.
- `GameWorld.Managers.cs` has the business: commands, buyers, fees, costs, closing and the price for it.
- An ETF is always worth what lies in it. Makers create and redeem units near that value, so its price cannot run away.
- All ETFs that people made may together own at most 5% of any company. What does not fit waits as cash, and nobody new
  joins an ETF with more than 20% idle cash.
- Changing what is inside costs half the gap between buyers and sellers, and more for large orders.
- When a company goes bankrupt or is bought, it leaves the ETF at once. Its part is cash until the next quarter.
- The maker may not bet against an own ETF, and an own hedge fund may not buy it, because its clients would pay the fee.
- Names that players choose never go into reports.

## Against free money

`tycoon etfs <pack> --seeds 8` plays nine tricks with a lot of money: pushing prices of what is inside before buying,
selling, closing or opening an ETF, buying ahead of an own ETF, catching stale prices, paying the fee to oneself, and making
many ETFs only to sell the business. None may earn anything. `tycoon etfs <pack> --part 2 --years 3` shows how ETFs of
different kinds grow.

## Saved games

Older games open as before and can start an asset manager at once. This came with save format 32 on its own branch. It gets
another number when it is joined with the other parts of 0.40.0, and then `golden/saves` needs a new sample
(`tycoon sample-save`) and `golden/modern-5-years.json` has to be recorded again (`tycoon record --seed 1 --years 5`).
