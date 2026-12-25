# Milestone (f), part three: companies come and go

## Goal

A player can start a business from nothing, grow it, list it on the stock market, buy a listed company and run it. Small companies join the market, and companies can fail or be bought.

## Spec

Approved on 2026-12-25 with: founding a business and taking it public; new companies joining the stock market with shares to bid for at the launch price; taking over a listed company and running it; about 20 small listed companies worth roughly $50 million to $2 billion, whose names are shown first; hiring and layoffs move unemployment; new company packs with app updates or from a file; no legal limit on owning a whole industry. From the design doc: more than half of the votes by buying in the market, a deal with the board or an offer to everyone; rising bids push the price through the real order book; the price on the first day comes only from trading; validator errors name the file, the line and the fix.

## How it is built

**Companies and listings are no longer the same number.** Companies are listed at any time, after the funds and bonds. `Company.Listing` says where one trades, and `CompanyEngine.At(listing)` finds it. News, notices, funds and the index use the listing. A place on the exchange is never used again after its company is gone, so old trades keep their names. One trader on the exchange handles buybacks for all companies.

**Small companies.** 20 more in `companies.json`, with more risk, wider gaps between buying and selling prices and less trading. They join old games when those are opened. A company under $2 billion (at today's prices) that cannot pay its lenders goes bankrupt: its shares trade for a last week at next to nothing and are then worth zero. Larger ones still settle with their lenders until milestone (h). A share below $1 is merged ten into one.

**Company owners in the AI crowd** look at the shares that can be traded. What a player holds for keeps is not something they try to win back.

**Being bought.** Now and then a larger company buys a small one for more than the market price. Every holder is paid and the listing ends.

**Share launches (`Sim.Launches`).** A queue of companies that will list, from `launches.json`, from imported packs, and from a generator that keeps the market at a healthy size. A launch is announced with a price range and stays open for bids for two weeks. A player bids for a number of shares and a highest price, and the money is set aside. Demand depends on the mood of the market and on the price against what the company seems worth. The price is set inside the range. When more is wanted than offered, everyone gets a part, small bids first. The first trading day starts with an ordinary opening auction.

**Founding.** Pick a kind of business, a region and a name, pay for the first site, and put money in. It opens when the site is ready, and nobody knows it yet.

**Going public.** A business worth at least $20 million (in the money of the first year) with a profitable year can list 10% to 49% of its shares. The bank names a range, the owner picks a price in it, and the money goes to the company less a fee of 7%. The owner's shares go to their brokerage account.

**Running a listed company.** Whoever holds more than half of the shares can run it, and so can a founder who still holds a fifth. The plan has price, pay, staff, research, marketing, growth, payout, buybacks and debt. It starts next quarter and works through sales, margins and growth over months. Doing nothing special gives exactly what the board would do. After a year without a decision the board's plan takes over. A founder without a majority loses the job after a year of losses. The company can also issue shares or borrow at once.

**Offers for a company.** An offer names a price for every share and stays open for 20 trading days, or 10 when the board agrees. The money is set aside. Funds and small investors take it when it beats what they think the share is worth by enough. It goes through only above half of all shares. A rival can bid more, and the buyer can raise.

**Unemployment.** Companies and businesses have staff. Hiring beyond what the economy would do anyway lowers unemployment, and layoffs raise it. The effect fades over about a year as people find other work.

**Packs.** `launches.json` and `launches.csv` share one format. `tycoon check-launches file` names file, line and fix. `tycoon preview-launches file` shows what each would look like, and lists it in a throwaway game. In the app, a pack in the game's folder in Files is checked, shown and added.

**Saves.** Format 7, engine 8, pack 0.8.0. A company that is not in the era pack is saved with all its settings.

## Not in this part

- Lending to an owner to buy a company, and full bankruptcy of large companies: milestones (i) and (h).
- Owning buildings and headquarters in the city: milestone (g).

## Tests

- Money and shares add up through launches, offers, mergers, bankruptcies and share issues.
- Old saves of every format open with 80 companies, and new ones resume exactly.
- The plan of the board gives the same results as no plan. Extreme plans lose to it. Good ones beat it by a little.
- Mass tests: bidding for every launch is close to a fair bet; small companies swing more, some fail and some are bought; founding, buying and going public are not free money; pushing a price up before selling loses.
- Unemployment moves with staff and returns.
- Pack errors name file, line and fix.
- A quarter still skips in well under 5 seconds with 100 companies, and 1,000 games of 50 years stay stable.
