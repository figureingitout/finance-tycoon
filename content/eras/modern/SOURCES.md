# Where the Modern starting values come from

Real figures are used once, as a starting snapshot. After that the game's economy goes its own way.

| Value | Setting | Source |
| --- | --- | --- |
| Base rate, middle of 4.00 to 4.25% | `base_rate` | [December 2026 rate decision](https://economyfacts.us/releases/fomc/2026-12) |
| Inflation, 3.7% over 12 months to November 2026 | `inflation` | [US Bureau of Labor Statistics, CPI](https://www.bls.gov/news.release/cpi.htm) |
| Unemployment, 4.0% in November 2026 | `unemployment` | [US Bureau of Labor Statistics, jobs report](https://www.bls.gov/news.release/pdf/empsit.pdf) |
| Wage growth, 3.0% over 12 months to November 2026 | `wage_growth` | Same jobs report, average hourly earnings |

Everything else is a design choice, including the $32 trillion economy, which is a round number for scale, and all long-run and randomness values. They were set by judgment and checked with the mass-simulation runner.

## Taxes, in `tax.json`

Real 2027 US rules for a single person, simplified.

| Value | Source |
| --- | --- |
| Income brackets, standard deduction and long-term gain brackets for 2027 | [IRS Revenue Procedure 2026-35](https://www.irs.gov/pub/irs-drop/rp-26-35.pdf) |
| Workplace retirement limit ($25,500), Social Security limit ($192,300), Social Security, Medicare and extra Medicare rates | [2027 limits, quoting IRS Notice 2026-66 and the Social Security Administration](https://www.financewonk.com/references/annual-limits-2027) |

Design choices: the 4.5% local income rate, 7% sales tax and 1% property tax are single stand-ins for state and city taxes that really vary by place. The late fee (0.5% a month) has no upper limit in the game. Late interest is 3 points above the base rate. All dollar limits rise with prices, though in real life a few never do. Marriage, tax credits, itemized deductions, the extra tax on investment income and the penalty for early retirement withdrawals are left out. The corporate and property rates are not used until companies and buildings arrive.

## Pay, in `life.json`

Starting pay is the US average for each job in May 2025, raised 5% and rounded, from the [Bureau of Labor Statistics wage release](https://www.bls.gov/news.release/archives/ocwage_05152026.htm), its [table of the largest jobs](https://www.bls.gov/oes/2025/may/largest2.htm) and [Table 1](https://www.bls.gov/news.release/ocwage.t01.htm).

## Living costs, in `life.json`

These are design choices for one young person sharing or renting cheaply. For scale, the average US household spent $81,905 in 2025, including $17,626 on shelter, $10,633 on food and $13,492 on transport ([Consumer Expenditures 2025](https://www.bls.gov/news.release/archives/cesan_10292026.htm)).

Experience, study time, course prices, side work, events and the odds of being hired or laid off are design choices. Careers move faster than in real life on purpose.
