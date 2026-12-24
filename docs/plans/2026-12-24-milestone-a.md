# Milestone (a): engine core, macro economy, charts, determinism

**Goal:** a deterministic C# simulation that runs a macro economy, records and replays every command, and feeds a chart screen.

**Architecture:** `src/Sim.*` is plain C# with no Unity reference. `src/Service` exposes `IGameService`. `src/Charts` turns data into drawing primitives, so the same chart is drawn by Unity on the phone and as SVG in tests. `app/Unity` is a thin shell.

**Spec:** the design doc linked in the project, approved 2026-12-24.

## Global constraints

- `src/` targets netstandard2.1 and C# 9, because Unity compiles it directly.
- Money is whole cents (`long`). Rates and indexes are `Fix` (`long`, nine decimals). One rounding rule: half to even.
- `Sim.*` may not use float/double, system time, `System.Random`, threads, GUIDs, or loop over hash-based collections.
- One tick is one game hour. 1x is 10 real seconds per game day; 5x is 2 seconds.
- State changes only through commands or the tick. The engine decides the actor's role; a command cannot claim one.

## Tasks

1. **Sim.Core**: `Fix`, `Money`, `WideMath`, `Rng`, `GameDate`, `StateHasher`. Tests: rounding, overflow, known random vectors, calendar against .NET's own.
2. **Sim.Ledger**: double-entry accounts. Tests: conservation, no overdraft, atomic failure.
3. **Sim.Macro**: monthly model, release calendar, AI rate policy. Tests: reaction to shocks, release dates, bounds over many seeds.
4. **Sim.World**: tick loop, commands, hash-chained log, events, daily drift hashes. Tests: permissions, rejection reasons, replay equality, drift pinpointing.
5. **Content**: era pack loader and validator. Tests: every error names file, line and fix.
6. **Sim.Markets (candles only)** and **Charts**: aggregation, SMA/EMA/RSI, support and resistance, layout, text summary.
7. **Service**: `IGameService`, `LocalGameService`, replay files.
8. **tools/Cli**: `run`, `replay`, `validate`, `render`.
9. **Architecture tests**: scan compiled `Sim.*` code for forbidden features.
10. **app/Unity** and CI workflows.

## Review focus

- Extreme policy (base rate held at 0% or 25% for decades) must not overflow or crash.
- Fast-forwarding in one jump and in thousands of small steps must give the same state.
- A pack with a typo, a missing file or a duplicate field must be refused with a clear message.
- A repeated command (double tap or network retry) must apply once.
- Editing one byte of a replay file must be detected.
