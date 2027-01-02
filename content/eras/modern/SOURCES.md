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

Design choices: the 4.5% local income rate, 7% sales tax and 1% property tax are single stand-ins for state and city taxes that really vary by place. The late fee (0.5% a month) has no upper limit in the game. Late interest is 3 points above the base rate. All dollar limits rise with prices, though in real life a few never do. Marriage, tax credits, itemized deductions other than gifts, the extra tax on investment income and the penalty for early retirement withdrawals are left out. The property rate is not used until buildings arrive. Interest on a broker loan cannot be deducted, and there is no rule against selling at a loss and buying straight back.

Gifts lower the tax as they do in real life for money given to public charities, by the rules that began in 2026: up to 60% of the income counts, only what is above 0.5% of the income counts, it saves at most 35 cents per dollar, the rest waits for up to five years, and who takes the standard deduction may still take off $1,000 ([Regions](https://www.regions.com/insights/wealth/article/2026-charitable-deduction-rules), [Holland & Knight](https://www.hklaw.com/en/insights/publications/2025/11/year-end-charitable-planning-big-changes-coming-for-2026)).

## Pay, in `life.json`

Starting pay is the US average for each job in May 2025, raised 5% and rounded, from the [Bureau of Labor Statistics wage release](https://www.bls.gov/news.release/archives/ocwage_05152026.htm), its [table of the largest jobs](https://www.bls.gov/oes/2025/may/largest2.htm) and [Table 1](https://www.bls.gov/news.release/ocwage.t01.htm).

## Living costs, in `life.json`

These are design choices for one young person sharing or renting cheaply. For scale, the average US household spent $81,905 in 2025, including $17,626 on shelter, $10,633 on food and $13,492 on transport ([Consumer Expenditures 2025](https://www.bls.gov/news.release/archives/cesan_10292026.htm)).

Experience, study time, course prices, side work, events and the odds of being hired or laid off are design choices. Careers move faster than in real life on purpose.

## Companies, in `companies.json`

All two hundred and fifty companies are fictional, with made-up names. To give them believable proportions, the starting share price, number of shares, yearly sales and profit margin of 35 of them were set from rounded public figures for large companies in the same kind of business, collected in December 2026 from [Stock Analysis](https://stockanalysis.com), [ChartRow](https://chartrow.com/lists/biggest-companies-by-net-income) and [DataHub](https://datahub.io). A few of those were estimated where no recent figure was found. The rest, from penny stocks to one that costs hundreds of thousands of dollars a share, were made up from nothing.

Everything else about them is a design choice: how costs split into materials, wages, research and selling, and their cash, debt, property, growth, risk and dividends. From the first day of a game each company goes its own way.

`share_premium`, the extra yearly return people want for owning shares, is 4.2%. It was set so that shares cost a normal multiple of profit at the start.

## New listings, in `launches.json`

The ten named companies are fictional, with made-up names. Their worth, sales and the part they sell were rounded from public figures for recent and expected share launches of the same kinds of business, collected in December 2026. Later listings are made up by the game from the word lists in the file, and their numbers are design choices.

The rules are design choices that follow how launches and offers usually work, much simplified: two weeks of bids, a bank that keeps 7% of the money, and offers for a whole company that stay open for two to four weeks at a price above the market.

`labor_force` in `macro.json` is the rounded number of people in the US who work or look for work, about 171 million. Hiring and layoffs by the companies in the game are measured against it.

## Freight and storage, in `freight.json`

Routes between the made-up regions, their days and prices, how often they are blocked, and what storage costs are design choices. They follow what is widely known about freight: road is fast and dear, sea is slow and cheap, rail lies in between, and fuel is about a third of the price. Weights in `goods.json` are rounded from common physical figures, such as about 2.2 kilograms for a brick or 136 kilograms for a barrel of crude oil. How much of a good spoils in a year, and which goods only move through pipes and wires, are design choices too.

## Futures and currencies, in `contracts.json` and `forecasts.json`

The currencies and their countries are real since version 28 of the saves; before that there were eight made-up ones. Their first prices in dollars, interest rates and inflation are rounded from late 2026 (central banks' published rates, after the November 2026 overview by KPMG: https://kpmg.com/us/en/articles/2026/november-2026-central-bank-scanner.html ). How much they swing, what moves them and whether they can crash are design choices, and what happens to them in the game is made up. Contract sizes are small, so that a new player can trade one. Deposits, end dates in the third month of each quarter, daily settling in cash, the limit on one player's position and the 60/40 tax split follow how US futures usually work, much simplified. The starting price of gold is a round number.

`forecasts.json` is never edited by hand. `tycoon forecasts` plays 800 years of games and works out what public facts say about later prices and interest rates, so that futures cost what an informed trader would pay. Run it again after changes to goods, freight, shares or the economy, and then `tycoon futures`, which checks that simple trading tricks are not free money. The `swing` values in `contracts.json` were measured in the same games.

## Goods, in `goods.json`

The forty goods, their recipes, four regions, starting prices, yearly sales, stores, price swings and freight costs are design choices. Prices and sales were chosen by judgment to look believable for a large modern economy, not copied from a price list. A good's group decides which trouble can hit it. Prices then move with supply, demand and the cost of the goods it is made from, and a foreign importer or buyer steps in when a region runs short or has too much.

## Private businesses, in `businesses.json`

The kinds of business, their costs, sizes, prices, name parts and limits are design choices. They were tuned with the mass-simulation runner (`tycoon firms`), so that a well-run business earns more than a neglected one and quick buying and selling does not beat running one. The names are made up from word lists.

The choice between the business paying tax on its profit and the owner paying it as personal income copies the US idea of C and S corporations, much simplified. Money the owner put in comes back free of tax, and the rest is taxed as a dividend.

What a business may own, how trusts hold one, and which income is free of tax inside a group (all payouts between businesses that pay their own tax, half of the dividends of listed companies) follow the idea of the US corporate rules, much simplified.

## Family, in `family.json` and `tax.json`

- The amount that passes on without estate tax ($15,480,000 a person in 2027), the yearly gift allowance ($20,000) and the child tax credit ($2,300) are from the US Internal Revenue Service, release IR-2026-133 of November 5, 2026: https://www.irs.gov/newsroom/irs-releases-tax-inflation-adjustments-for-tax-year-2027-taxpayers-continue-to-benefit-from-the-working-families-tax-cuts . The estate and gift tax rate above that is 40%.
- The chance to die at each age is rounded from the 2023 period life table of the US Social Security Administration, the average of men and women, up to age 90: https://www.ssa.gov/oact/STATS/table4c6.html . Below 65 nobody dies in the game, and the values above 90 are design choices.
- What children, schools, weddings, adoption, trusts and court cases cost, how closeness grows and fades, the first names and the plans of the trusts are design choices. The rules for estates and trusts follow how US ones usually work, much simplified: gifts to a trust are final, a living trust avoids court, and shares count as bought on the day of death.

## Giving, in `giving.json`

What a name costs was set between public price lists of American hospitals, libraries and universities, and rounded: [Children's Nebraska](https://childrensnebraska.org/how-to-donate/named-endowments-facilities) ($2,500 for a small station, $60,000 for a room for two, $3 million for a cancer center, $5 million for a unit for newborns), [University of Georgia Libraries](https://library.uga.edu/node/470) ($250,000 to $500,000 for study rooms and a wing, paid over five years), [University at Buffalo](https://www.buffalo.edu/administrative-services/policy-compliance-and-internal-controls/policy/ub-policy-lib/naming/naming-opportunities-guidelines.html) (half of what a new building costs, $1.5 million for a professor's chair) and [St. Lawrence University](https://www.stlawu.edu/offices/advancement/donor-relations/naming-opportunities) ($150,000 to $500,000 for classrooms and labs, up to $1 million for a hall).

The gifts to the whole country, what people think of a gift, and how long they remember are design choices. So is everything about trust: people only remember what somebody did to them, never how rich somebody is.

## Ranch country, in `country.json`

- **Land:** what an acre of pasture costs in each state, after the Land Values 2026 summary of the US Department of Agriculture as reported by the American Farm Bureau (https://www.fb.org) and DTN (https://www.dtnpf.com). Values that were published for a state are used for that state (Texas $2,420, Montana $940, New Mexico $650 and others). The other states are estimates from their region. How many acres a cow needs is rounded by judgment from how dry a state is.
- **Cattle:** costs and weights after the cow and calf budgets of Texas A&M AgriLife Extension and the University of Missouri Extension (G679).
- **Sheep and goats:** after budgets of Texas A&M AgriLife Extension for 2026, North Dakota State University (AS2304) and Mississippi State University (P2798).
- **Bison:** after the monthly bison report of the US Department of Agriculture, November 2026.
- **Horses, hay by month, price swings, names of ranches and who owns them:** design choices.

Young animals are born in April and sold in October, the usual year of a US cow and calf ranch. Everything else about a herd, such as sickness, bulls and fences, is part of the care cost.

## States and cities, in `states.json` and `map.json`

The outlines of the states come from us-atlas (https://github.com/topojson/us-atlas, ISC license), which is made from public files of the U.S. Census Bureau. `tools/usa_map/make.mjs` simplifies them and writes both files from `tools/usa_map/places.json`.

- **Income tax:** the rate that a person with ordinary pay owes on the next dollar, for 2026, after the Tax Foundation's table of state income taxes: https://taxfoundation.org/data/all/state/state-income-tax-rates/ . The game uses that one rate for all incomes. City income taxes and sales taxes are left out.
- **Property tax:** what owners pay in a year as a part of the home's value, after the Census Bureau's American Community Survey 2020 to 2024. Rounded to a tenth of a percent.
- **Rent:** compared across cities with the fair market rents of the Department of Housing and Urban Development for fiscal year 2026, and with median rents of the American Community Survey.
- **Pay:** compared with the Bureau of Labor Statistics' wages by area, May 2025.
- **Living costs, the level of home prices, growth and swings:** rounded by judgment from what is widely known about each city. They are game settings and not statistics.

The names and places of states and cities are real. All neighborhoods, their homes and their owners are made up, and what happens to a city in the game says nothing about the real one.

## Other countries, in `world.json`

The outlines come from world-atlas (https://github.com/topojson/world-atlas, ISC license), which is made from the public domain files of Natural Earth. `tools/world_map/make.mjs` simplifies them and writes the file from `tools/world_map/places.json`. Land that two countries claim (Crimea, Kashmir, the southern Kurils) is drawn as land where nothing can be bought.

- **Which countries:** the largest by the size of their economy after the International Monetary Fund's figures for 2026, and the ones that trade the most after the World Trade Organization's ranking for 2025. More follow later.
- **Taxes and fees:** one rate each for rent, for a gain, for owning and for buying, rounded from what an owner from abroad usually pays, after the Global Property Guide's comparisons: https://www.globalpropertyguide.com/transaction-costs . Real rules have many steps and exceptions. Bans and extra charges for buyers from abroad (such as in Singapore, Canada and Australia) are left out on purpose.
- **Tax on a business:** one rate for each country, rounded from the Tax Foundation's list for 2025: https://taxfoundation.org/data/all/global/corporate-tax-rates-by-country-2025/ . France is without its surcharge for one year, and India has the lower rate that most firms there may choose.
- **Prices, rents, pay, building costs, growth and extra yield:** rounded by judgment from what is widely known about each city. They are game settings and not statistics.

**Trade, in `trade.json`.** What each country makes and needs, how large its market is, customs, the days a ship takes and what a ton by plane costs are rounded estimates for the game, set so that a usual trip about breaks even. They are not official rates, and no list of a country's customs was copied. Ports stand near the country's largest harbor. The lines of the ships are worked out by `tools/world_map/lanes.py` over open water on the map and are not real shipping routes.

The names and places of countries and cities are real. All neighborhoods, streets as they are used here, homes, owners and builders are made up, and what happens to a country in the game says nothing about the real one.
