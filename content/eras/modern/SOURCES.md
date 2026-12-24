# Where the Modern starting values come from

Real figures are used once, as a starting snapshot. After that the game's economy goes its own way.

| Value | Setting | Source |
| --- | --- | --- |
| Base rate, middle of 4.00 to 4.25% | `base_rate` | [December 2026 rate decision](https://economyfacts.us/releases/fomc/2026-12) |
| Inflation, 3.7% over 12 months to November 2026 | `inflation` | [US Bureau of Labor Statistics, CPI](https://www.bls.gov/news.release/cpi.htm) |
| Unemployment, 4.0% in November 2026 | `unemployment` | [US Bureau of Labor Statistics, jobs report](https://www.bls.gov/news.release/pdf/empsit.pdf) |
| Wage growth, 3.0% over 12 months to November 2026 | `wage_growth` | Same jobs report, average hourly earnings |

Everything else is a design choice, including the $32 trillion economy, which is a round number for scale, and all long-run and randomness values. They were set by judgment and checked with the mass-simulation runner.
