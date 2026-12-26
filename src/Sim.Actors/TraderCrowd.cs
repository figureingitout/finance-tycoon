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
        private const int TradingHours = GameClock.MarketCloseHour - GameClock.MarketOpenHour;
        private const int BuybackDays = 55;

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
        private static readonly Fix DailyTurnover = Fix.Ratio(35, 10_000);
        private static readonly Fix Eagerness = Fix.FromInt(3);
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

        /// <summary>Extra shares of a company to hold for the funds on the exchange.</summary>
        public Func<int, long>? ForFunds;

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

        /// <summary>Before the open: everyone reads the news, forms a view and lines up orders for the opening auction.</summary>
        public void BeforeOpen()
        {
            foreach (Company company in _companies.Companies)
            {
                int i = company.Listing;
                _exchange.SetNormalVolume(i, TurnoverOf(company, _exchange.SharesAround(i)));
                long hourly = Hourly(i);
                for (int fund = 0; fund < ValueFunds; fund++)
                {
                    _opinions[i * ValueFunds + fund] = _opinions[i * ValueFunds + fund] * OpinionStays + _rng.NextNormal() * OpinionSwing;
                    int trader = FirstValueFund + fund;
                    long worth = Opinion(i, fund);
                    long gap = Wanted(i, fund, worth) - _exchange.Traders[trader].SharesOf(i);
                    long buy = hourly + Math.Max(0, Math.Min(gap, hourly * 6)), sell = hourly + Math.Max(0, Math.Min(-gap, hourly * 6));
                    Send(i, trader, true, Move(worth, -WantedMargin), buy);
                    Send(i, trader, true, Move(worth, -Four * WantedMargin), hourly);
                    Send(i, trader, false, Move(worth, WantedMargin), sell);
                    Send(i, trader, false, Move(worth, Four * WantedMargin), hourly);
                }
                SmallOrder(i, hourly);
                SmallOrder(i, hourly);
            }
        }

        /// <summary>One hour of trading in every share.</summary>
        public void TradeHour(int hour)
        {
            int round = hour - GameClock.MarketOpenHour;
            foreach (Company company in _companies.Companies)
            {
                int i = company.Listing;
                long hourly = Hourly(i);
                ValueOrder(i, (round + i) % ValueFunds, hourly);
                SmallOrder(i, hourly);
                SmallOrder(i, hourly);
                SmallOrder(i, hourly);
                int slot = (round + i) % TradingHours;
                if (slot == 1) TrendOrder(i, hourly);
                else if (slot == 3) IndexOrder(i, hourly);
                else if (slot == 5) BuybackOrder(company, hourly);
                Quote(company, (round + i) % Makers, hourly);
            }
        }

        private long Hourly(int listing) => Math.Max(1, _exchange.Listings[listing].NormalVolume * 2 / (TradingHours * 3));

        private void Send(int listing, int trader, bool buy, long price, long shares, bool keep = true)
        {
            if (shares > 0) _exchange.Place(listing, trader, buy, Math.Min(Exchange.HighestPrice, Exchange.RoundPrice(price)), shares, false, keep);
        }

        // ---- Value funds -----------------------------------------------------------------------------------

        private long Opinion(int listing, int fund) => Move(_companies.At(listing)!.Value, _opinions[listing * ValueFunds + fund]);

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

        // ---- Everyone else ---------------------------------------------------------------------------------

        /// <summary>Small investors trade for reasons of their own, and lean a little towards what has been rising.</summary>
        private void SmallOrder(int listing, long hourly)
        {
            Listing book = _exchange.Listings[listing];
            long held = _exchange.Traders[SmallInvestors].SharesOf(listing);
            long around = _exchange.SharesAround(listing), wanted = Math.Max(1, around - Part(around, Fix.Ratio(654, 1000)));
            Fix missing = Fix.Ratio(wanted - held, wanted);
            Fix trend = Fix.Clamp(Fix.Ratio(book.Last - book.Average, book.Average), -Fix.Ratio(1, 5), Fix.Ratio(1, 5));
            bool buy = _rng.Chance(Fix.Clamp(Fix.Ratio(1, 2) + missing * Fix.Ratio(8, 10) + trend * Fix.Ratio(1, 4), Fix.Ratio(1, 10), Fix.Ratio(9, 10)));
            long shares = Math.Max(1, WideMath.MulDiv(hourly, Between(5, 60), 100));
            bool patient = _rng.NextBelow(10) < 3;
            Fix distance = Fix.BasisPoints(patient ? -Between(20, 150) : 60);
            Send(listing, SmallInvestors, buy, Move(book.Last, buy ? distance : -distance), shares, patient || !_exchange.IsOpen);
        }

        /// <summary>Trend funds own more of what has been rising for months.</summary>
        private void TrendOrder(int listing, long hourly)
        {
            Listing book = _exchange.Listings[listing];
            Fix trend = Fix.Ratio(book.Last - book.Average, book.Average);
            Fix size = Fix.Clamp(Fix.One + Fix.FromInt(8) * Fix.Clamp(trend, -Fix.One, Fix.One), Fix.Zero, Fix.FromInt(3));
            Rebalance(listing, TrendFund, Part(_exchange.SharesAround(listing), Owns[TrendFund] * size), hourly * 2);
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
            long shares = Math.Min(Money.Min(daily, company.BuybackBudget).Cents / (last / Exchange.Tick), hourly);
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
        private void Quote(Company company, int maker, long hourly)
        {
            int listing = company.Listing;
            Listing book = _exchange.Listings[listing];
            _exchange.CancelAll(listing, maker);
            Fix step = StepOf(company, book);
            long limit = hourly * 6;
            long held = _exchange.Traders[maker].SharesOf(listing) - Part(book.Shares, Owns[maker]);
            Fix lean = Fix.Clamp(Fix.Ratio(held, limit), -Fix.One, Fix.One);
            long middle = book.Steady + (book.Last - book.Steady) / 3;
            middle = Move(middle, -lean * step * Fix.FromInt(3));
            for (int level = 0; level < 3; level++)
            {
                Fix distance = step * Fix.FromInt(1 + 2 * level);
                long size = WideMath.MulDiv(hourly, 30 + 30 * level, 100);
                long away = Math.Max(Exchange.Tick / 2 + level * Exchange.Tick, WideMath.MulDiv(middle, distance.Raw, Fix.Scale));
                if (held < limit) Send(listing, maker, true, middle - away, size);
                if (held > -limit) Send(listing, maker, false, middle + away, size);
            }
        }

        /// <summary>Half the gap between buying and selling prices. Smaller and riskier companies have wider ones.</summary>
        private static Fix StepOf(Company company, Listing book)
        {
            long millions = Math.Max(1, Exchange.Cost(book.Last, book.Shares).Cents / 100_000_000);
            Fix size = FixMath.Sqrt(Fix.Ratio(1_000_000, millions));
            return company.Settings.Risk * (Fix.BasisPoints(3) + Fix.BasisPoints(1) * Fix.Min(size, Fix.FromInt(60)));
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            var raw = new List<long>(_opinions.Count);
            foreach (Fix opinion in _opinions) raw.Add(opinion.Raw);
            s.Packed("opinions", raw);
            if (!s.Loading) return;
            _opinions.Clear();
            foreach (long opinion in raw) _opinions.Add(Fix.FromRaw(opinion));
        }
    }
}
