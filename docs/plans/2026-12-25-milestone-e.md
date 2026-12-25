# Milestone (e): credit, funds, bonds and personal bankruptcy

## Goal

Borrowing works like it does in real life, there is more to buy than shares, and losing everything is a setback with a clear way back.

## Spec

The brief's sections on credit scores, asset classes (phases 2 and 3), taxes and game modes, and the design doc's credit score section. Approved on 2026-12-25.

## How it is built

**`Sim.Credit` (new).** Data and arithmetic only: `CreditFile` (accounts, late marks, applications, months paid on time), `CreditScore` (the five factors, the score, what helps and hurts) and `CreditSettings`. `Sim.Life` runs payments and answers applications.

Score = 300 + 550 × (payment history 35%, amounts owed 30%, length 15%, new credit 10%, mix 10%).

| Factor | How it is worked out |
|---|---|
| Payment history | Starts at 0.72 and reaches 1 after 36 months with a payment made on time. Rent, loans and cards all count. Each late mark takes some off, and fades in a straight line over 3 to 7 game years. |
| Amounts owed | Cards: 1 up to 10% of the limits used, 0 when full. Loans: rises as they are paid down. 0.55 with neither. |
| Length | Half from the oldest account (10 years is full marks), half from the average (6 years). Closed accounts count only the time they were open. |
| New credit | Each application costs 0.35 and wears off over 12 months. Anything within 30 days counts as one. |
| Mix | Half for having had a card, half for a loan. |

A new person scores 584, low in the Fair band. Bands and what each pays over the base rate for an unsecured loan: Poor 22 points, Fair 14, Good 8, Very Good 5, Exceptional 3.

**Products** (in `credit.json`): secured card (always offered, whatever the score), starter loan, two ordinary cards, personal loan. The most a lender gives follows the band, income and other payments, never how long someone has played. A look at an offer costs nothing; applying is recorded. Every refusal says why.

**Cards** can take no bills, only what cash cannot cover, or all everyday bills. They are paid in full or at the minimum. A balance carried over costs interest. Cash from a card costs a fee.

**What the score touches:** loan rates and sizes, card limits, rent deposits or a landlord's refusal, and the interest rate (never the size) of broker loans. Nothing else.

**Bankruptcy** is open to anyone who owes more than they own. Everything outside retirement savings is sold on the open market. A protected minimum stays. Tax is paid first, then overdue bills, then debts in proportion, and the rest is cleared. It leaves a mark for 7 years, and lenders give no unsecured credit for 2. Homes that cost nothing, a job that takes everyone and the secured card are always there.

**`Sim.Assets` (new).** `FundEngine` and `BondEngine` work out what a fund share or bond is worth. They never set a price. They are listings on the same exchange, so orders, portfolio, margin, short selling and tax work as for shares.

- *Funds (14):* whole market, 30 biggest companies, 20 growth companies, five sectors, government bonds, company bonds, gold, and three that multiply or reverse each day's move. Value follows what the fund holds, less its yearly fee. Payouts come every quarter. Members are picked again every quarter. At each close market makers create or cancel fund shares at that value, which keeps the price close to it. Money put into a share fund buys the shares in it.
- *Funds that multiply* reset every day, so they lose value when prices swing. They need more of the player's own money: twice as much at 2×, three times at 3×. One that falls below $5 merges shares.
- *Bonds (20):* eight government and twelve company bonds of $100 each. Interest every six months, $100 back at the end, then a new one takes its place. Value comes from the yield curve plus a spread for the company's rating.
- *Company ratings* AAA to D come from debt against profit, interest cover, margin and cash, are looked at after each result, and set both bond yields and what the company pays to borrow.
- *Gold* follows expected prices, real interest rates and worry, with its own swings.

**Traders.** Two market makers quote around the value, small investors and pension managers trade with them. No new AI trader is needed.

**Saves.** Format 4, engine 5, pack 0.5.0. Step 3 of the migrations turns old debts into credit accounts. Funds and bonds open when an older game is loaded.

## Rules

- Every fact about money moves through the ledger, and all balances still add up to zero.
- The same rules hold for AI people and players.
- No real index, fund or lender names, here or in the game.
- A game quarter must stay well under the 5 second limit.

## Not in this milestone

- Company bankruptcy, admin tools to correct a score, and Central Bank loans: milestone (h).
- Personal guarantees that tie a boss's score to company debt: (f). Mortgages: (g).
- Widgets, notifications and price alerts: (m), agreed on 2026-12-25.

## Tests

- Score: each factor alone, a new file, perfect and worst cases, marks that fade, no gain from opening and closing accounts.
- Lending: rates by band, refusals with reasons, the secured card at the lowest score, cards paid in full and at the minimum, late marks at 30, 60 and 90 days, deposits and refusals by landlords.
- Bankruptcy: with nothing, with shares, with a broker debt, with tax due; a way back to a Good score.
- Funds: price near value, payouts, fees, daily multiples, value lost in a swinging market, share merges, money in buys shares.
- Bonds: price against a worked example, interest, repayment, falling prices when yields rise, ratings.
- Saves from formats 1, 2 and 3 open and run on. Replays match.
- Mass tests: lives with borrowing, a bot that borrows to invest, bots that try to farm the score, bankruptcies, bonds and funds.
