# Milestone (b): character, jobs, expenses, taxes, early game, saves

**Goal:** a young adult starts with a few hundred dollars, earns, studies, pays bills and taxes, saves for a brokerage account, and never loses progress.

**Architecture:** two new simulation modules. `Sim.Tax` works out what anyone owes and keeps their tax records. `Sim.Life` runs jobs, side work, skills, energy, bills and events. Both change only through `GameWorld.Submit` and `GameWorld.Tick`. One `Sync` method per module drives the fingerprint, the save and the load, so a field cannot be saved but not loaded. Saves live in `Service`.

**Spec:** the design doc linked in the project, and the answers approved on 2026-12-24: life without death; realistic but faster (skilled play can reach $1M in 5 to 10 game years) with trillionaires possible; time stops while the app is closed, with optional catch-up of up to 7 game days; simplified US federal tax plus one local rate.

## Global constraints

- All of milestone (a)'s constraints still hold.
- Nothing is locked by skill, education or level. Every job can be applied for; qualifications change the chance of an offer, which is always shown and never zero.
- No dead ends: one job always hires, and every kind of expense has a free or nearly free fallback.
- Dollar amounts are never turned into `Fix`, which stops at about 9 billion. Fortunes must work past $10 trillion.
- An extra dollar earned never lowers after-tax income. No audits. Late tax costs only a fee and interest.
- All jobs, side work, courses, costs, events and tax rules are data, checked on load.
- Sources for real figures go in `SOURCES.md`.

## Tasks

1. **`StateSync`** (Sim.Core): `s.Value(name, value)`, `s.List`, `s.Group`. `HashSync` feeds the fingerprint. Replaces every `WriteTo`. Test: hash, save, load, hash again gives the same value.
2. **`Sim.Tax`**: `TaxRules`, `TaxMath.Work(rules, index, year)`, `TaxFile` (one per person: tallies, bills, set-aside, reports). Tests: hand-worked examples, income sweep from $0 to trillions, loss carry-over, quarterly deadlines, late fees, refund.
3. **`Sim.Life`**: settings, `Person`, `LifeEngine`. Tests: pay, hiring odds, energy, bills, eviction to the fallback, debts, courses, events, layoffs.
4. **`Sim.World`**: `RunRules` (all three game modes, name, start, events on or off, difficulty), new commands, tax-rate changes for admins, notices.
5. **Content**: `life.json` and `tax.json` with validation of ranges, unique IDs and broken links.
6. **Service**: views, replay format 2, `SaveFile`, `SaveMigrations`, `SaveStore` (slots, safe writes, backup, recovery, export, import, diverged copies), autosave, catch-up.
7. **Simulated lives** in the command-line tool: careful, average, careless and idle players over many seeds.
8. **App**: plain screens for starting a run, life, jobs, taxes and saves. A "past day" label beside the sample chart's change.
9. **iCloud**: the plugin, behind an interface.

## Review focus

- Closing the app in the middle of a save must leave a game that loads.
- A damaged save must fall back to the backup and say so. Neither copy may be deleted.
- A player with no money, no job and unpaid bills for a year can still recover.
- Setting the phone's clock back must not run or lose game time.
- Tax on a trillion-dollar income must be exact and not overflow.
