using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>
    /// Every AI trader. Each one decides from what is public, and can only act by sending orders to the exchange,
    /// where the same checks apply as for the player.
    /// </summary>
    public sealed class TraderCrowd
    {
        private const int Makers = 2;
        private const int ValueFunds = 3;
        private const int FirstValueFund = Makers;
        private const int TrendFund = FirstValueFund + ValueFunds;
        private const int IndexFund = TrendFund + 1;
        private const int SmallInvestors = IndexFund + 1;
        private const int Buybacks = SmallInvestors + 1;

        /// <summary>Stretches of trading between the opening bell and the closing bell.</summary>
        private const int MainStretches = GameClock.MarketCloseHour - GameClock.MarketOpenHour;
        private const int Steps = 6;
        /// <summary>How many normal days of trade change hands for each percent that one large order moves the price of an ordinary share.</summary>
        private static readonly Fix DaysPerPercent = Fix.One;

        /// <summary>
        /// Far from what a company is worth few of its owners are left who trade, however many shares usually do. Then this part of
        /// all shares changes hands for each percent. It is why somebody who wants a tenth of a company pays far more. Large
        /// companies have many more owners who follow them: twice as many at ten times the first size, three times at a hundred.
        /// </summary>
        private static readonly Fix PartPerPercent = Fix.Ratio(16, 10_000);
        private static readonly Fix Noticed = Fix.Ratio(1, 1_000), WayBack = Fix.Ratio(3, 4);
        private static readonly Money FirstSize = Money.FromUnits(1_000_000_000);
        private static readonly Fix TenTimes = FixMath.Ln(Fix.FromInt(10));
        private static readonly Fix FarFromValue = Fix.Ratio(5, 100);

        /// <summary>How much of a push others take for a sign that somebody knows more.</summary>
        private static readonly Fix Believed = Fix.Ratio(1, 2), MostBelieved = Fix.Ratio(1, 4);
        /// <summary>How far makers shade their prices to get rid of what they hold too much of, in steps for each time they hold their usual limit.</summary>
        private static readonly Fix LeanSteps = Fix.FromInt(2), MostLean = Fix.FromInt(2);
        private static readonly Fix MostAway = Fix.Ratio(3, 100);
        private static readonly Fix ReachesMakers = Fix.Ratio(13, 10);
        private static readonly Fix MostNews = Fix.Ratio(25, 100);
        private static readonly Fix AnyPrice = Fix.Ratio(10, 100);
        private const int BuybackDays = 55;
        private const int QuietTrades = 30;

        private static readonly string[] Names =
        {
            "Market maker one", "Market maker two", "Long-view funds", "Pension managers", "Bargain funds", "Trend funds", "Index funds", "Small investors", "Companies buying back shares",
        };

        /// <summary>The part of each company every group wants to own when the price looks fair. The rest is with small investors.</summary>
        private static readonly Fix[] Owns =
        {
            Fix.Ratio(2, 1000), Fix.Ratio(2, 1000), Fix.Ratio(15, 100), Fix.Ratio(12, 100), Fix.Ratio(10, 100), Fix.Ratio(6, 100), Fix.Ratio(22, 100), Fix.Zero,
        };

        /// <summary>Cash each group keeps, compared with the shares it holds. Clients add or take out money to keep it there.</summary>
        private static readonly Fix[] KeepsCash =
        {
            Fix.FromInt(8), Fix.FromInt(8), Fix.Ratio(15, 100), Fix.Ratio(15, 100), Fix.Ratio(15, 100), Fix.Ratio(60, 100), Fix.Ratio(5, 100), Fix.Ratio(15, 100),
        };

        private static readonly Fix MostForFunds = Fix.Ratio(45, 100);
        private static readonly Fix DailyTurnover = Fix.Ratio(55, 10_000);

        /// <summary>
        /// How much more of a share the value funds want for each percent that it is too cheap. With less of it a price that ran
        /// too far takes days to come back, and buying every such fall pays better than everything else.
        /// </summary>
        private static readonly Fix Eagerness = Fix.FromInt(5);
        private static readonly Fix OpinionSwing = Fix.Ratio(3, 1000);
        private static readonly Fix OpinionStays = Fix.Ratio(97, 100);
        private static readonly Fix WantedMargin = Fix.Ratio(4, 1000);
        private static readonly Fix Four = Fix.FromInt(4);
        private static readonly Fix Hundredth = Fix.Ratio(1, 100);

        private readonly Exchange _exchange;
        private readonly CompanyEngine _companies;
        private readonly LedgerBook _ledger;
        private readonly AccountId _outside;
        private readonly Rng _rng;

        /// <summary>How far each value fund's estimate is from the analysts', for each place on the exchange.</summary>
        private readonly List<Fix> _opinions = new List<Fix>();

        /// <summary>How far each price was from what the value funds think when everyone last traded, by place on the exchange.</summary>
        private readonly List<Fix> _away = new List<Fix>();

        /// <summary>What analysts thought each share was worth when the makers last changed their prices, by place on the exchange. 0 for never.</summary>
        private readonly List<long> _seen = new List<long>();

        /// <summary>What each company was worth in millions when its part of the makers' gap was last worked out. Not saved, because it can always be worked out again.</summary>
        private readonly List<long> _worths = new List<long>();
        private readonly List<Fix> _sizes = new List<Fix>();

        /// <summary>Extra shares of a company to hold for the funds on the exchange.</summary>
        public Func<int, long>? ForFunds;

        /// <summary>What traders with an account of their own hold, whose shares the small investors here do not try to win back.</summary>
        public Func<int, long>? HeldByOthers;

        /// <summary>Traders that also deal in funds and bonds.</summary>
        public const int PensionManagers = FirstValueFund + 1;
        public const int Public = SmallInvestors;
        public const int MakerCount = Makers;

        /// <param name="register">Adds someone to the list of everyone who can act.</param>
        public TraderCrowd(Exchange exchange, CompanyEngine companies, LedgerBook ledger, AccountId outside, Rng rng, Func<string, ActorId> register)
        {
            _exchange = exchange;
            _companies = companies;
            _ledger = ledger;
            _outside = outside;
            _rng = rng;
            for (int i = 0; i < Names.Length; i++)
            {
                ActorId actor = register(Names[i]);
                exchange.AddTrader(actor, ledger.Open(actor, AccountKind.Cash), i < Makers);
            }
            foreach (Company company in companies.Companies) List(company, company.Shares);
            MoveClientMoney(Fix.One);
        }

        /// <summary>Puts a company on the exchange at what analysts think it is worth, and hands shares to the AI traders.</summary>
        /// <param name="shares">What they get together. They look after the money themselves.</param>
        /// <param name="price">The first price, when it is not what analysts think the share is worth.</param>
        public void List(Company company, long shares, long price = 0)
        {
            int listing = _exchange.AddListing(price > 0 ? price : company.Value, 1);
            _companies.Place(company, listing);
            _exchange.SetNormalVolume(listing, TurnoverOf(company, company.Shares));
            while (_opinions.Count < listing * ValueFunds) _opinions.Add(Fix.Zero);
            for (int i = 0; i < ValueFunds; i++) _opinions.Add(_rng.NextNormal() * Fix.Ratio(12, 1000));
            HandOut(listing, shares);
        }

        /// <summary>New shares of a company go to the AI traders, each its usual part.</summary>
        public void HandOut(int listing, long shares)
        {
            long left = shares;
            for (int t = 0; t < SmallInvestors; t++)
            {
                long part = Part(shares, Owns[t]);
                _exchange.Issue(listing, t, part);
                left -= part;
            }
            _exchange.Issue(listing, SmallInvestors, left);
        }

        /// <summary>Games saved long ago had one trader for each company that bought back shares. Their last orders would wait forever.</summary>
        public void DropOldBuybacks()
        {
            for (int trader = Names.Length; trader < _exchange.Traders.Count && trader < _exchange.ReportFrom; trader++)
            {
                for (int listing = 0; listing < _exchange.Listings.Count; listing++) _exchange.CancelAll(listing, trader);
            }
        }

        private static long TurnoverOf(Company company, long around) => Math.Max(1, Part(around, DailyTurnover * Fix.Max(Fix.Ratio(1, 2), company.Settings.Risk) * (Fix.One + Fix.Max(Fix.Zero, company.Heat) * Fix.FromInt(2))));
        private static long Part(long shares, Fix part) => WideMath.MulDiv(shares, part.Raw, Fix.Scale);
        private static long Move(long price, Fix by) => price + WideMath.MulDiv(price, by.Raw, Fix.Scale);

        /// <summary>A whole number from low to high, both included.</summary>
        private long Between(long low, long high) => low + _rng.NextBelow(high - low + 1);

        // ---- Timetable -------------------------------------------------------------------------------------

        /// <summary>On the first of each month, clients add money to funds that run low and take it out of ones with too much.</summary>
        public void StepMonth() => MoveClientMoney(Fix.Ratio(1, 2));

        /// <summary>Gives everyone the cash they need at once, when more things are listed.</summary>
        public void SettleClientMoney() => MoveClientMoney(Fix.One);

        private void MoveClientMoney(Fix part)
        {
            for (int t = 0; t < Buybacks; t++)
            {
                Money holdings = Money.Zero;
                for (int i = 0; i < _exchange.Listings.Count; i++)
                {
                    if (_exchange.IsContract(i)) continue;

                    // Makers hold close to nothing, so their money follows how much they are meant to handle.
                    long shares = t < Makers ? Part(_exchange.Listings[i].Shares, Owns[t]) : Math.Max(0, _exchange.Traders[t].SharesOf(i));
                    holdings += Exchange.Cost(_exchange.Listings[i].Last, shares);
                }
                AccountId account = _exchange.Traders[t].Cash;
                Money change = (holdings * KeepsCash[t] - _ledger.Get(account).Balance) * part;
                if (change > Money.Zero) _ledger.Transfer(_outside, account, change);
                else if (change < Money.Zero) _ledger.Transfer(account, _outside, -change);
            }
        }

        /// <summary>Once a day, before the opening bell: everyone reads the news and forms a view.</summary>
        public void StartDay()
        {
            foreach (Company company in _companies.Companies)
            {
                int i = company.Listing;
                _exchange.SetNormalVolume(i, TurnoverOf(company, _exchange.SharesAround(i)));
                for (int fund = 0; fund < ValueFunds; fund++)
                    _opinions[i * ValueFunds + fund] = _opinions[i * ValueFunds + fund] * OpinionStays + _rng.NextNormal() * OpinionSwing;
            }
        }

        /// <summary>
        /// Lines up orders for an auction in one share: at the opening bell, or when news makes every waiting order out of
        /// date. Those orders are withdrawn first.
        /// </summary>
        public void LineUp(Company company, Fix pace)
        {
            int i = company.Listing;
            _exchange.DropCrowdOrders(i);
            HearNews(company);
            long hourly = Hourly(i, pace);

            // News moves the price from where it was. If the auction also brought it back to what it should be, it would
            // often jump and turn back within hours, a gift to anyone who waits there with an order.
            Fix away = Away(i);
            for (int fund = 0; fund < ValueFunds; fund++)
            {
                int trader = FirstValueFund + fund;
                long worth = Move(Opinion(i, fund), away);
                long gap = Wanted(i, fund, Opinion(i, fund)) - _exchange.Traders[trader].SharesOf(i);
                long buy = hourly + Math.Max(0, Math.Min(gap, hourly * 6)), sell = hourly + Math.Max(0, Math.Min(-gap, hourly * 6));
                Send(i, trader, true, Move(worth, -WantedMargin), buy);
                Send(i, trader, true, Move(worth, -Four * WantedMargin), hourly);
                Send(i, trader, false, Move(worth, WantedMargin), sell);
                Send(i, trader, false, Move(worth, Four * WantedMargin), hourly);
            }

            // Many small investors take whatever price comes out, and a fund takes the other side of just as much. So the
            // price is where the funds agree. If it leaned to one side, waiting there with an order would be free money.
            bool buys = _rng.NextBelow(2) == 0;
            int partner = FirstValueFund + (int)_rng.NextBelow(ValueFunds);
            long small = Math.Max(1, WideMath.MulDiv(hourly, Between(5, 60) + Between(5, 60), 100)), about = _companies.At(i)!.Value;
            small = Math.Min(small, _exchange.Traders[buys ? partner : SmallInvestors].SharesOf(i));
            Send(i, SmallInvestors, buys, Move(about, buys ? AnyPrice : -AnyPrice), small);
            Send(i, partner, !buys, Move(about, buys ? -AnyPrice : AnyPrice), small);
        }

        /// <summary>
        /// One share's trading in some minutes of a stretch. Everyone comes once in a stretch, one after the other, so a
        /// stretch cut in two gives the same trades as a whole one.
        /// </summary>
        public void Trade(Company company, TradingStretch stretch, int hour, int from, int to)
        {
            int i = company.Listing, round = hour - GameClock.MarketOpenHour;
            long hourly = Hourly(i, stretch.Pace);
            for (int step = 0; step < Steps; step++)
            {
                int minute = stretch.From + stretch.Minutes * step / Steps;
                if (minute < from || minute >= to) continue;
                _exchange.SetMinute(minute);
                Quote(company, (hour + i + step) % Makers, hourly, stretch.Session);
                // Funds and small investors come in both halves of the hour, so that every half hour has its share of the trading.
                if (step % 3 == 0) ValueOrder(i, (hour + i + step / 3) % ValueFunds, stretch.IsMain ? hourly / 2 + 1 : hourly);
                if (step == 1 || (stretch.IsMain && step != 0 && step != 3)) SmallOrder(i, stretch.IsMain ? hourly * 3 / 4 + 1 : hourly);
                if (step == 4 && stretch.IsMain) Institutions(company, round, hourly);
            }
            Remember(i);
        }

        /// <summary>
        /// The same trading minute by minute, for a share that somebody watches. As many shares change hands and prices
        /// move as far as in <see cref="Trade"/>, only in many small steps.
        /// </summary>
        public void TradeMinute(Company company, TradingStretch stretch, int hour, int minute)
        {
            int i = company.Listing;
            long hourly = Hourly(i, stretch.Pace);
            _exchange.SetMinute(minute);
            Quote(company, minute % Makers, hourly, stretch.Session);
            if (minute % 10 == i % 10) ValueOrder(i, (hour + minute / 10 + i) % ValueFunds, Math.Max(1, hourly * 10 / stretch.Minutes));

            // In a quiet hour many minutes pass without a single trade.
            if (stretch.IsMain || _rng.NextBelow(100) < QuietTrades) SmallOrder(i, Math.Max(1, hourly * 3 / stretch.Minutes));
            Remember(i);
            if (!stretch.IsMain || minute != stretch.From + stretch.Minutes * 4 / Steps) return;
            Institutions(company, hour - GameClock.MarketOpenHour, hourly);
        }

        /// <summary>Those who come at fixed hours, in two parts so that no single hour gets all of it.</summary>
        private void Institutions(Company company, int round, long hourly)
        {
            int slot = (round + company.Listing) % MainStretches;
            if (slot == 1 || slot == 2) TrendOrder(company.Listing, hourly);
            else if (slot == 3 || slot == 4) IndexOrder(company.Listing, hourly / 2 + 1);
            else if (slot == 5) BuybackOrder(company, hourly);
        }

        /// <summary>After the closing bell only the makers' offers are left, for fewer shares than before.</summary>
        public void QuoteLate(Company company) => Quote(company, company.Listing % Makers, Hourly(company.Listing, MarketHours.At(false, GameClock.MarketCloseHour, 0).Pace), MarketSession.Late);

        private long Hourly(int listing, Fix pace) => Math.Max(1, WideMath.MulDiv(_exchange.Listings[listing].NormalVolume, (pace * _companies.At(listing)!.Stir).Raw, Fix.Scale * 12));

        private void Send(int listing, int trader, bool buy, long price, long shares, bool keep = true)
        {
            if (shares > 0) _exchange.Place(listing, trader, buy, Math.Min(Exchange.HighestPrice, Exchange.RoundPrice(price)), shares, false, keep);
        }

        private Fix Away(int listing) => listing < _away.Count ? _away[listing] : Fix.Zero;

        /// <summary>After trading in a share: remembers how far its price is from what the value funds think.</summary>
        public void Remember(int listing)
        {
            while (_away.Count <= listing) _away.Add(Fix.Zero);
            long worth = 0;
            for (int fund = 0; fund < ValueFunds; fund++) worth += Opinion(listing, fund) / ValueFunds;
            _away[listing] = Fix.Clamp(Fix.Ratio(_exchange.Listings[listing].Last - worth, Math.Max(1, worth)), -MostAway, MostAway);
        }

        // ---- Value funds -----------------------------------------------------------------------------------

        /// <summary>What one fund thinks a share is worth. When somebody buys or sells a great deal, it suspects a reason behind it.</summary>
        private long Opinion(int listing, int fund) => Move(_companies.At(listing)!.Value, _opinions[listing * ValueFunds + fund] + Fix.Clamp(_exchange.Listings[listing].Push * Believed, -MostBelieved, MostBelieved));

        /// <summary>They hold more of what looks cheap and less of what looks dear.</summary>
        private long Wanted(int listing, int fund, long worth)
        {
            Listing book = _exchange.Listings[listing];
            Fix gap = Fix.Clamp(Fix.Ratio(worth - book.Last, book.Last), -Fix.One, Fix.One);
            Fix size = Fix.Clamp(Fix.One + Eagerness * gap, Fix.Zero, Four);
            return Part(_exchange.SharesAround(listing), Owns[FirstValueFund + fund] * size);
        }

        private void ValueOrder(int listing, int fund, long hourly)
        {
            int trader = FirstValueFund + fund;
            _exchange.CancelAll(listing, trader);
            long worth = Opinion(listing, fund);
            long gap = Wanted(listing, fund, worth) - _exchange.Traders[trader].SharesOf(listing);
            long shares = Math.Min(Math.Abs(gap), hourly * 2);
            if (shares < hourly / 20) return;
            long last = _exchange.Listings[listing].Last;
            if (gap > 0) Send(listing, trader, true, Math.Min(Move(worth, -WantedMargin), Move(last, Hundredth * Four)), shares);
            else Send(listing, trader, false, Math.Max(Move(worth, WantedMargin), Move(last, -Hundredth * Four)), shares);
        }

        // ---- Owners who hear of a very large order ----------------------------------------------------------

        /// <summary>
        /// When a player wants more than is on offer, some owners sell at each step up, and some buyers come at each step
        /// down. Fewer do when the price is already far on its way back to what the company is worth: nobody believes in it.
        /// </summary>
        /// <param name="selling">True for people who would sell to the player.</param>
        /// <param name="busy">How many of them are around at this hour.</param>
        public void Others(Company company, bool selling, long from, long price, Fix busy, List<HiddenOffer> offers)
        {
            Listing book = _exchange.Listings[company.Listing];
            Fix part = Fix.Ratio(Math.Abs(price - from) * 100, from) * busy / FixMath.Sqrt(Fix.Max(Fix.One, company.Settings.Risk));
            if (selling ? price < Move(company.Value, -FarFromValue) : price > Move(company.Value, FarFromValue)) part *= Fix.Ratio(1, 2);

            // Whoever moved the price themselves finds fewer people on the way back.
            if (selling ? book.Push < -Noticed : book.Push > Noticed) part *= WayBack;

            // It only depends on the price, so whoever pushed it there gets out no better than they got in.
            long near = Part(book.NormalVolume, part * DaysPerPercent), far = Math.Min(near, Part(book.Shares, part * PartPerPercent * Followed(company, book)));
            Fix away = Fix.Clamp((Fix.Ratio(Math.Abs(price - company.Value), company.Value) - FarFromValue) / FarFromValue, Fix.Zero, Fix.One);
            long shares = Math.Max(1, near - Part(near - far, away));
            offers.Add(new HiddenOffer(SmallInvestors, Math.Max(1, shares / 2)));
            for (int fund = 0; fund < ValueFunds; fund++) offers.Add(new HiddenOffer(FirstValueFund + fund, shares / 2 / ValueFunds));
        }

        private static Fix Followed(Company company, Listing book) =>
            Fix.One + Fix.Clamp(FixMath.Ln(Fix.Max(Fix.One, Fix.Ratio(Exchange.Cost(company.Value, book.Shares).Cents, FirstSize.Cents))) / TenTimes, Fix.Zero, Fix.FromInt(2));

        // ---- Everyone else ---------------------------------------------------------------------------------

        /// <summary>Small investors trade for reasons of their own, and lean a little towards what has been rising.</summary>
        private void SmallOrder(int listing, long hourly)
        {
            Listing book = _exchange.Listings[listing];
            long held = _exchange.Traders[SmallInvestors].SharesOf(listing);
            long around = _exchange.SharesAround(listing), wanted = Math.Max(1, around - Part(around, Fix.Ratio(654, 1000)) - (HeldByOthers == null ? 0 : HeldByOthers(listing)));
            Fix missing = Fix.Ratio(wanted - held, wanted);
            Fix trend = Fix.Clamp(Fix.Ratio(book.Last - book.Average, book.Average), -Fix.Ratio(1, 5), Fix.Ratio(1, 5));
            bool buy = _rng.Chance(Fix.Clamp(Fix.Ratio(1, 2) + missing * Fix.Ratio(8, 10) + trend * Fix.Ratio(1, 4), Fix.Ratio(1, 10), Fix.Ratio(9, 10)));
            long shares = Math.Max(1, WideMath.MulDiv(hourly, Between(5, 60), 100));
            bool patient = _rng.NextBelow(10) < 3;
            Fix distance = patient ? Fix.BasisPoints(-Between(20, 150)) : Fix.Max(Fix.BasisPoints(60), StepOf(_companies.At(listing)!, book) * ReachesMakers);
            Send(listing, SmallInvestors, buy, Move(book.Last, buy ? distance : -distance), shares, patient || !_exchange.IsOpen);
        }

        /// <summary>Trend funds own more of what has been rising for months.</summary>
        private void TrendOrder(int listing, long hourly)
        {
            Listing book = _exchange.Listings[listing];
            Fix trend = Fix.Ratio(book.Last - book.Average, book.Average);
            Fix size = Fix.Clamp(Fix.One + Fix.FromInt(8) * Fix.Clamp(trend, -Fix.One, Fix.One), Fix.Zero, Fix.FromInt(3));
            Rebalance(listing, TrendFund, Part(_exchange.SharesAround(listing), Owns[TrendFund] * size), hourly);
        }

        /// <summary>
        /// Index funds own the same part of every company, whatever the price. When people put more money into the funds
        /// on the exchange than they began with, more shares are bought for them here.
        /// </summary>
        private void IndexOrder(int listing, long hourly)
        {
            long all = _exchange.SharesAround(listing);
            long wanted = Part(all, Owns[IndexFund]) + (ForFunds == null ? 0 : ForFunds(listing));
            Rebalance(listing, IndexFund, Math.Max(0, Math.Min(Part(all, MostForFunds), wanted)), hourly);
        }

        private void Rebalance(int listing, int trader, long wanted, long most)
        {
            long gap = wanted - _exchange.Traders[trader].SharesOf(listing);
            long shares = Math.Min(Math.Abs(gap), most);
            if (shares < most / 20) return;
            Send(listing, trader, gap > 0, Move(_exchange.Listings[listing].Last, gap > 0 ? Hundredth : -Hundredth), shares, false);
        }

        /// <summary>A company with spare cash buys its own shares a little each day. They then stop existing.</summary>
        private void BuybackOrder(Company company, long hourly)
        {
            if (company.BuybackBudget <= Money.Zero) return;
            int listing = company.Listing;
            const int trader = Buybacks;
            _exchange.SetCash(trader, company.Account);
            long last = _exchange.Listings[listing].Last;
            Money daily = Money.Max(company.BuybackBudget * Fix.Ratio(1, BuybackDays), Money.FromUnits(5_000));
            long shares = Math.Min(Exchange.Affordable(Money.Min(daily, company.BuybackBudget), last), hourly);
            Money before = _exchange.CashOf(trader);
            Send(listing, trader, true, Move(last, Hundredth), shares, false);
            long bought = _exchange.Traders[trader].SharesOf(listing);
            if (bought <= 0) return;
            _exchange.Retire(listing, trader, bought);
            _companies.RecordBuyback(company, bought, before - _exchange.CashOf(trader));
        }

        // ---- Market makers ---------------------------------------------------------------------------------

        /// <summary>
        /// Makers always offer to buy a little lower and sell a little higher. When they hold too much they shade
        /// their prices down, and when they are short they shade them up, so that someone takes it off their hands.
        /// </summary>
        private void Quote(Company company, int maker, long hourly, MarketSession session)
        {
            int listing = company.Listing;
            Listing book = _exchange.Listings[listing];
            Fix news = HearNews(company);
            if (news != Fix.Zero) for (int m = 0; m < Makers; m++) _exchange.CancelAll(listing, m);
            else _exchange.CancelAll(listing, maker);
            Fix usual = StepOf(company, book), step = usual * WiderIn(session);
            long limit = Hourly(listing, Fix.One) * 6; // What they bought while the market was busy is not too much just because it is night.
            long held = _exchange.Traders[maker].SharesOf(listing) - Part(book.Shares, Owns[maker]);
            Fix lean = Fix.Clamp(Fix.Ratio(held, limit), -MostLean, MostLean);

            // The last trade was at an old price if news came since. Makers who still counted on it would follow every piece of
            // news only part of the way, and whoever buys what rose today could count on the rest tomorrow.
            long middle = book.Steady + (Move(book.Last, news) - book.Steady) / 3;
            middle = Move(middle, -lean * usual * LeanSteps);
            _exchange.DropStale(listing, middle);
            for (int level = 0; level < 3; level++)
            {
                Fix distance = step * Fix.FromInt(1 + 2 * level);
                long size = WideMath.MulDiv(hourly, 30 + 30 * level, 100);
                long away = Math.Max(Exchange.StepAt(middle) * (1 + 2 * level) / 2, WideMath.MulDiv(middle, distance.Raw, Fix.Scale));
                Send(listing, maker, true, middle - away, Offered(size, held, limit));
                Send(listing, maker, false, middle + away, Offered(size, -held, limit));
            }
            if (news != Fix.Zero) FirstAfterNews(listing, middle, hourly);
        }

        /// <summary>
        /// Somebody always trades a few shares as soon as the makers have read news. Without them a price could stand still
        /// after the news and only follow later, and whoever buys what is about to rise would know it beforehand.
        /// </summary>
        private void FirstAfterNews(int listing, long middle, long hourly)
        {
            bool buy = _rng.NextBelow(2) == 0;
            Send(listing, SmallInvestors, buy, Move(middle, buy ? Four * Hundredth : -Four * Hundredth), hourly / 100 + 1, false);
        }

        /// <summary>Makers with too many shares buy fewer more, but never stop: a share nobody makes prices for costs a fortune to trade.</summary>
        private static long Offered(long size, long tooMany, long limit) => tooMany < limit ? size : tooMany < limit * 2 ? size / 3 + 1 : size / 12 + 1;

        /// <summary>
        /// Makers read the same news as everyone else and move their prices before anybody can trade at the old ones. Otherwise a
        /// share would stand still all day and make up for it at the next opening bell.
        /// </summary>
        /// <returns>How far the news moves the price, 0 if there is none.</returns>
        private Fix HearNews(Company company)
        {
            while (_seen.Count <= company.Listing) _seen.Add(0);
            long before = _seen[company.Listing];
            _seen[company.Listing] = company.Value;
            if (before <= 0 || before == company.Value) return Fix.Zero;
            Fix news = Fix.Clamp(Fix.Ratio(company.Value - before, before), -MostNews, MostNews);
            _exchange.MoveSteady(company.Listing, news);
            return news;
        }

        /// <summary>With few traders around, makers ask more for their risk.</summary>
        public static Fix WiderIn(MarketSession session) => session == MarketSession.Main ? Fix.One : session == MarketSession.Night ? Fix.Ratio(25, 10) : Fix.Ratio(16, 10);

        /// <summary>Half the gap between buying and selling prices of a company's shares, or nothing for anything else.</summary>
        public Fix GapOf(int listing) => _companies.At(listing) is Company company ? StepOf(company, _exchange.Listings[listing]) : Fix.Zero;

        /// <summary>Half the gap between buying and selling prices. Smaller and riskier companies have wider ones.</summary>
        private Fix StepOf(Company company, Listing book)
        {
            long millions = Math.Max(1, Exchange.Cost(book.Last, book.Shares).Cents / 100_000_000);

            // Only worked out again when the company's worth changed by a million. It is asked for at every trade.
            while (_worths.Count <= company.Listing)
            {
                _worths.Add(0);
                _sizes.Add(Fix.Zero);
            }
            if (_worths[company.Listing] != millions)
            {
                _worths[company.Listing] = millions;
                _sizes[company.Listing] = Fix.Min(FixMath.Sqrt(Fix.Ratio(1_000_000, millions)), Fix.FromInt(60));
            }
            return company.Settings.Risk * (Fix.Ratio(15, 100_000) + Fix.Ratio(4, 100_000) * _sizes[company.Listing]);
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            var raw = new List<long>(_opinions.Count);
            foreach (Fix opinion in _opinions) raw.Add(opinion.Raw);
            s.Packed("opinions", raw);
            var away = new List<long>(_away.Count);
            foreach (Fix part in _away) away.Add(part.Raw);
            s.Packed("away", away);
            s.Packed("seen", _seen);
            if (!s.Loading) return;
            _away.Clear();
            foreach (long part in away) _away.Add(Fix.FromRaw(part));
            _opinions.Clear();
            foreach (long opinion in raw) _opinions.Add(Fix.FromRaw(opinion));
        }
    }
}
