# Milestone (h): the Central Bank, company bankruptcy and owner tools

## Goal

The Central Bank becomes an institution in the world with its own books. It sets interest rates, buys bonds, lends when nobody else does, and sometimes rescues a company on hard terms. Besides debt and bad years, a rare accident, fine or failed project can bring any large company to that point. A large company that cannot pay goes through a real bankruptcy, in which everyone gets what is due in a fixed order. A test build has a menu that lets the owner of the game do all of this by hand.

## Spec

Approved on 2026-12-25. From the first brief: an institution with its own balance sheet; base rates and money supply; loans to players, companies and banks with terms, interest, collateral and conditions; call or refuse credit; bailouts with conditions; forced insolvency through a defined process that treats creditors, shareholders and employees correctly; never edit a balance. Also adjust taxes, trigger events, freeze accounts, delist companies, approve or refuse launches, rename companies, undo exploits. Roles in the engine. A permanent log, rollback from snapshots, public notices, a confirmation and a pause for heavy actions. The same command interface as everyone else. An AI runs it when the owner does not. The menu is not in release builds.

## How it is built

**The books (`Sim.World/Reserve`).** Assets: government bonds, loans and shares from rescues. The other side: the money it created. The books are read from the ledger and the loans, so they always add up.

**Money.** Besides the base rate, the bank can hold more or fewer government bonds. Buying them puts money into the economy, pushes long rates down and lifts spending, with more inflation later. The AI does this only when the base rate is at its floor and the economy is still weak, and lets the bonds run off afterward.

**Loans.** Three kinds of borrowers: a person against property without a mortgage, a private business against what it owns, and a listed company. The rate is the base rate plus a penalty, so ordinary lenders are always cheaper for someone they accept. While a business owes the bank, its owner takes no money out. A listed company pays no dividend and buys back no shares. After three missed payments the bank calls the loan: it takes the property, or sends the company into bankruptcy.

**Large companies that cannot pay.** Today lenders settle for 40% and nothing else happens. From now on, a company whose rating falls to D goes one of three ways:

1. *Rescue.* Only for a company that is important (sales above 0.3% of yearly output) and healthy underneath, and more often in a recession. The bank lends what is missing and takes new shares, so the old owners keep about a fifth. No dividends or buybacks until it is paid back. Later the bank sells its shares in small parts.
2. *Reorganization.* The business earns money but owes too much. A court cuts the debt to what it can carry. Lenders and bondholders get part in cash and part in new shares. Old shareholders keep a small part, or nothing.
3. *Closing.* The business loses money before interest. Everything is sold over some weeks. The order is: costs of the court, wages, lenders with security, then suppliers together with bondholders and other lenders, then shareholders. Companies with bonds on the exchange are never closed, only reorganized. Its workers lose their jobs, and its buildings stand empty until someone rents them.

Every case ends with a report that shows what each group was owed and got.

**Suppliers and building sites.** A private business that sold on credit to a company that closes loses part of the bill. When a builder goes under, its sites stop. The client gets a new list of bids for the rest of the work, and keeps what was already built.

**Owner tools (`AdminTools`, test builds only).** Everything above by hand, plus taxes, events, freezing, delisting, launches, renaming, roles and rollback. Heavy actions need a reason, a confirmation and a pause of one game day between two of the same kind, and the news reports them. A game in which they were used says so.

**Saves.** Format 9, engine 10.

## Order of work

1. The books, bond purchases, the AI's rule, macro tests.
2. Bankruptcy of large companies: the order of payment, reorganization, closing, reports.
3. Rescues and loans to companies, businesses and people.
4. Suppliers and building sites.
5. Owner tools: commands, roles, reasons, pauses, freezing, delisting, launches, renaming, events, rollback.
6. Screens and guide texts: Central Bank page, bankruptcy report, loan requests, owner menu.
7. Save format 9, long games, exploit checks, speed, TestFlight 0.10.0.

## Not in this part

- Loans to banks, charters and supervision: milestone (i), with the banks themselves.
- Bans, mutes and signing in with two factors: with online play. The roles exist now.

## Tests

- The books of the bank and all money add up through purchases, loans, rescues and both kinds of bankruptcy.
- Nobody gets paid before a group that comes first. The parts add up to what there was.
- Buying shares of failing companies, and borrowing from the bank to invest, are no free money.
- With and without the new rules, the economy stays in its target ranges in 1,000 games of 50 years.
- Each owner command is refused for a player, needs its reason and its pause, and is in the log. A changed log is noticed.
- Rollback gives exactly the earlier state.
- Old saves of every format open.
