# Milestone (j): futures and currencies

## Goal

Trade the future price of goods, share indexes and interest rates, and the currencies of eight made-up countries, with a small part of the money put down. Gains and losses are paid in cash every day. The same rules hold for everyone, and nothing is locked.

## Spec

Approved on 2026-12-25, before the rest of version 1.0. From the first brief: contract terms, margin, daily mark-to-market, margin calls, forced liquidation, cash settlement; currency pairs driven by interest rates, inflation, trade balance and central bank decisions; leverage and carry trades. Before every trade on borrowed strength the game shows buying power, what must be kept and the price at which the broker steps in. Names approved the same day: Merovane florin, Kosaru ryn, Albrough sovereign, Bergmere thaler, Corrawind talent, Skeldmark crown, Tolvara escoro, Ozmara mirra.

## How it is built

**One exchange, one broker.** A contract is a listing like a share, with the same order book, charts, orders and margin calls. It differs in one way: a trade moves no money. The broker keeps what each position was last settled at, and after every close the difference is paid in cash.

**`Sim.Contracts`.** Settings come from `contracts.json`. `ForeignEngine` runs eight small economies: spending, inflation, base rate, trade balance and exchange rate. `ContractEngine` works out what each contract is worth.

**Currencies** are always priced in dollars and never end. Each calendar day the holder gets the foreign interest rate less the dollar rate, less a small fee, on the full amount. Someone who sold gets the opposite. Exchange rates follow interest differences, news, trade and, over years, prices. High interest pays for real danger: the two weakest currencies can crash.

**Futures** come in months that end in March, June, September and December, on the 20th or the next workday. Each settles in cash against a published number: the average price of the good over five days, the index, or 100 less the interest rate. Two months trade at a time, four for the base rate.

**What a contract is worth** is what the engine itself would forecast from public facts, so that knowing how prices behave is no free money. Goods prices swing back over time, and the contract already counts on it. The constants are fitted with `tycoon forecasts` and checked with `tycoon futures`.

**Room.** A position that is large next to the normal trade moves the price against its owner, both ways alike, so pushing a price up and selling back earns nothing.

**Margin** follows how hard each contract swings. In a margin account shares count toward it. In a cash account only cash counts.

**Tax.** 60% of a gain counts as held over a year and 40% as short, whatever the time, as in the real world.

**Saves.** Format 11, engine 12. Older games open these markets on loading.

## Order of work

1. Foreign economies and exchange rates. Long runs for sanity.
2. Exchange, broker and ledger: contracts, daily settling, calls and forced sales.
3. What contracts are worth, their traders, expiry.
4. Exploit search: forecasting, momentum, carry, corners, storage against futures, loans from an own bank.
5. Screens, guide texts, pictures.
6. Save format, speed, TestFlight 0.12.0.

## Tests

- The ledger adds up to zero after any mix of trades, settlements, expiries and forced sales.
- Gains paid day by day add up to the price move times the size, for longs and shorts.
- Interest on a currency by numbers worked out by hand, both ways.
- A margin call, its deadline, forced closing and a debt left over, in cash and margin accounts.
- Buying to push a price and selling back loses money at every size.
- No simple trick beats holding shares without a matching chance of ruin.
- Old saves of every format open.
