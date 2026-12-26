# Milestone (i): banks that players and AI can own

## Goal

Anyone with the money can open a bank or buy one, and run it: rates, who gets a loan, how much is kept in cash and bonds, branches, staff. Every bank has a real balance sheet and can fail. The Central Bank supervises all of them by the same rules.

## Spec

Approved on 2026-12-25, with one choice: a bank may lend its owner any amount, but such a loan needs much more capital behind it. The same holds for AI owners. From the first brief: never locked behind a level; a charter needs capital by size, a fee and a review, a check of the applicant that strong capital can outweigh, a head office, compliance, systems and insurance; or buy an existing bank with the Central Bank's approval. Interest, fees and bonds bring money in. The owner decides deposit and loan rates, kinds of loans, the lowest credit score, risk, staff or an AI manager. Dangers: defaults, runs, rising rates, insolvency. Oversight: reserves, capital, yearly exams and stress tests, fines, lending limits, forced capital raises, removal of management, an emergency window at a penalty rate, controlled shutdown or sale, deposit insurance up to a limit, overnight lending between banks. Rescues are rare and cost the owner most of the stake. Trouble spreads.

## How it is built

**`Sim.Banks`.** Settings come from `banks.json`. A bank has a cash account on the ledger and, beside it, books: four kinds of loans, loans to its owner, bonds, branches, deposits (insured and not), what it owes other banks and the Central Bank. Its capital is always what is left when debts are taken from assets. Depositors and borrowers are groups, and their side of each payment is the "everyone else" account, so the ledger always adds up.

**Every day** deposits drift toward what the branches, the interest and people's trust can attract. If cash runs short the bank first borrows overnight from other banks, then sells bonds at the market price, which can bring a loss, then goes to the emergency window. If that is not enough, it has failed.

**Every month** borrowers pay interest and pay back, some default, new loans go out as far as money and capital allow, and staff, insurance and tax are paid. Weak borrowers default much more often when unemployment rises.

**Trust** is a number from 0 to 100%. It falls with thin capital (bonds counted at market price), losses, few liquid assets, public measures by the Central Bank and failures elsewhere. Below 60% people take money out, and money leaving scares others. Insured deposits leave about ten times slower.

**Capital.** 8% of risk-weighted assets plus a buffer of 2.5% that the Central Bank raises in good years and lowers in bad ones. Government bonds count 0%, home loans 50%, other loans 100%, loans to the owner 400%. Assets always count for at least 40%, so that a bank full of bonds needs capital too.

**Loans to the owner.** No cap. The bank needs the cash and the capital. Money that an owner puts into any of their banks while they owe one of their own banks does not count as capital, up to what they owe. Otherwise a borrowed dollar could come back as capital and be lent again without end. The loan is on the owner's credit file and stays there when the bank fails.

**Supervision.** Below the buffer: a warning, no payouts, no loans to the owner. Below 8%: no growth in lending. Below 6%: an order to raise capital within 60 days. Below 4%, or a missed order: the management is removed. Below 2%, or out of cash: resolution. Each bank is examined once a year, with a stress test. Weak controls bring fines, and a failed stress test a larger buffer.

**Resolution.** A sound bank takes over, or it is shut down: insured deposits are paid in full, everyone else gets a part. Banks that had lent to it lose money. A large failure slows the economy. A bank that matters to the whole economy may be rescued, and its owner keeps a tenth.

**Listed banks** (Hartwick Morrow, Wychbarrow Bank) run in the same engine. A capital hole becomes a loss of the listed company.

**Saves.** Format 10, engine 11. Older games open their banks on loading.

## Order of work

1. Engine, content file and checks, AI banks. Long runs for stability.
2. World: ledger, taxes, Central Bank window, supervision by commands, listed banks, news.
3. Players: charter, purchase, plan, money, loans to the owner, sale, bankruptcy.
4. Owner tools.
5. Screens, guide texts, pictures.
6. Save format, exploit search, speed, TestFlight 0.11.0.

## Tests

- Capital equals assets less debts after any sequence. The ledger adds up to zero. The Central Bank's books add up.
- Capital ratio, reserves, stress test and each supervision stage by numbers worked out by hand.
- A run starts when trust is lost and stops when capital comes back. Insured deposits are never lost.
- Borrowing from an own bank and putting it back gives no more lending room, also through a second bank.
- A failed bank leaves the owner's loan in place. A bankruptcy settles it.
- No plan found by a wide random search beats the market without a matching chance of failure.
- 50-year games: failures are rare in calm times, come in clusters in recessions, and the banks never vanish.
- Old saves of every format open.
