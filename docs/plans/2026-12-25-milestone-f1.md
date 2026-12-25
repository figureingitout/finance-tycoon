# Milestone (f), part one: goods and running a company

## Goal

Forty goods with prices that rise and fall for reasons a player can follow, and small companies that a player can buy and really run.

## Spec

The brief's CEO mode, taxes and content sections, and the design doc's "Goods and suppliers", "The forty goods" and "Companies and CEO mode". Approved on 2026-12-25.

## How it is built

**`Sim.Goods` (new).** `GoodsEngine` keeps one market for each good in each of 4 regions. Once a day, for each one: makers decide how much to make from today's price and costs, take what they need from the stock of other goods, and add to stock. Shops, builders and listed companies take from stock. Stock that runs low pushes the price up, and full stores push it down. Traders move goods from cheap regions to dear ones when the gap covers the freight. A foreign importer sells at a higher price when stock runs out, and buys surplus at a lower one. Storms, strikes and fires cut output for weeks.

- Prices are kept as a multiple of normal, so rising prices in the whole economy are counted once.
- The amounts are whole numbers, and made + imported + opening stock always equals used + sold + exported + stock now.
- Everything about goods is public. Nothing hidden moves a price.

**Listed companies** say what they buy and make. Dear steel costs a car maker money and earns a steel maker more, in the next results and in what analysts think a share is worth. Company demand is part of the demand for each good.

**Inflation.** Once a month the change in the average price of goods pushes on inflation, by 6% of its size.

**`Sim.Firms` (new).** `Firm` is a private company: sites, staff, stock, equipment, debt, a boss and a plan. `FirmEngine` runs all of them, whoever owns them. Each quarter gives a full set of accounts that balance.

- *Plan*, starting with the next quarter: price, pay, staff, marketing, research, days of stock, share of profit paid out. Usual levels are close to right on their own, and better ones depend on the state of the firm.
- *At once*: put money in or take it out, borrow or repay, order another site or close one, sign a fixed-price contract for a material, change boss, rename, sell, close down.
- *Boss*: the owner, which takes hours every week and uses their management skill, or a hired manager who costs a salary. With automatic control on, the boss changes the plan each quarter. It turns on by itself after four quarters without a decision.
- *Loans* come from outside lenders at a rate set by the firm's rating. A personal guarantee allows a larger and cheaper loan. If the firm fails, what is left becomes the owner's own debt.
- *Tax*: the firm pays company tax and its owner pays dividend tax, or its profit is taxed as the owner's own income once. The owner chooses each January.
- *Failing*: a firm that cannot pay its bills for 60 days is closed. What it owns is sold, lenders are paid, and the rest goes to the owner.

About thirty AI-owned firms are always there under the same rules, and about ten are for sale. Names are put together from word lists.

**Saves.** Format 5, engine 6, pack 0.6.0. Goods and firms open when an older game is loaded.

## Not in this part

- Shipments, storage buildings and freight companies: part two.
- Buying control of listed companies, founding, offering shares to the public, and jobs in the unemployment figure: part three.
- Building firms: milestone (g). Full company bankruptcy: milestone (h).

## Tests

- Goods: counts add up, prices stay in range, shortages raise prices, the importer is a ceiling, regions follow each other, dear inputs raise dear outputs.
- Firms: accounts balance every quarter, each decision does what it says, money is conserved, failing with and without a guarantee, both ways of taxing, contracts, buying and selling.
- 1,000 games of 50 years. Lives that buy firms, run them well, run them badly, and leave them to a manager.
- Saves from formats 1 to 4 open and run on. Replays match.
