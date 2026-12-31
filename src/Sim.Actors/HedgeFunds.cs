using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>One bet of a hedge fund: shares it wants to own, or to be short.</summary>
    public sealed class FundBet
    {
        public int Listing { get; internal set; }

        /// <summary>How many shares it wants to have in the end. Below zero for a bet on a fall, zero when it is getting out.</summary>
        public long Target { get; internal set; }

        /// <summary>What it paid for the shares it has now. Below zero for what it got for shares sold short.</summary>
        public Money Paid { get; internal set; }
        public GameDate Since { get; internal set; }
        public bool IsLeaving { get; internal set; }

        /// <summary>True once the news told of it.</summary>
        public bool IsKnown { get; internal set; }
    }

    /// <summary>One of the AI traders' hedge funds.</summary>
    public sealed class HedgeFund
    {
        /// <summary>Its place on the exchange.</summary>
        public int Trader { get; internal set; }

        /// <summary>Its place among all the names, first those of the start and then the later ones.</summary>
        public int Name { get; internal set; }
        public int Style { get; internal set; }
        public GameDate Since { get; internal set; }

        /// <summary>False between the end of one fund and the start of the next in the same place.</summary>
        public bool IsOpen { get; internal set; }
        public bool IsClosing { get; internal set; }

        /// <summary>What it had at the beginning of the year, moved along with money that came or went.</summary>
        public Money AtNewYear { get; internal set; }

        /// <summary>The most a dollar in the fund was ever worth, and what it is worth now, where it began at one.</summary>
        public Fix Best { get; internal set; } = Fix.One;
        public Fix Dollar { get; internal set; } = Fix.One;
        public Fix DollarAtNewYear { get; internal set; } = Fix.One;
        public List<FundBet> Bets { get; } = new List<FundBet>();

        internal Money Counted; // What it had when a dollar in it was last counted.
    }

    public enum FundNewsKind
    {
        /// <summary>It owns a large part of a company.</summary>
        Bought,

        /// <summary>It bets on a fall, with a large part of a company's shares.</summary>
        Shorted,
        Closing,
        Opened,
    }

    public readonly struct FundNews
    {
        public readonly FundNewsKind Kind;
        public readonly HedgeFund Fund;
        public readonly int Listing;
        public readonly Fix Part;

        public FundNews(FundNewsKind kind, HedgeFund fund, int listing, Fix part)
        {
            Kind = kind;
            Fund = fund;
            Listing = listing;
            Part = part;
        }
    }

    /// <summary>
    /// The hedge funds. Each one has its own money, its own idea of what shares are worth and its own way of working. They
    /// build up large bets over many hours, on rises and on falls, and get out in a hurry when a bet goes wrong.
    /// </summary>
    public sealed class HedgeFunds
    {
        private const int WorkEvery = 2, ReviewDays = 4, ComparesAtOnce = 60, PartOfHour = 12, HoursOfTrade = 10, DaysOfVolume = 4, NewAtOnce = 6, PublicKeeps = 6;
        private static readonly Fix MostOfCompany = Fix.Ratio(2, 100), MostShorted = Fix.Ratio(8, 100), WorthTelling = Fix.Ratio(6, 1000);
        private static readonly Fix Reach = Fix.Ratio(1, 100), Enough = Fix.Ratio(3, 100), ClosesBelow = Fix.Ratio(45, 100);
        private static readonly Fix FeeAYear = Fix.Ratio(2, 100), PartOfGains = Fix.Ratio(20, 100), BorrowsAt = Fix.Ratio(1, 100), RiskyCosts = Fix.Ratio(3, 100);
        private static readonly Fix MostComes = Fix.Ratio(4, 100), MostGoes = Fix.Ratio(12, 100);

        private readonly InvestorsSettings _settings;
        private readonly Exchange _exchange;
        private readonly CompanyEngine _companies;
        private readonly LedgerBook _ledger;
        private readonly AccountId _outside;
        private readonly Rng _rng;
        private readonly List<HedgeFund> _funds = new List<HedgeFund>();
        private int _named;

        public HedgeFunds(InvestorsSettings settings, Exchange exchange, CompanyEngine companies, LedgerBook ledger, AccountId outside, Rng rng)
        {
            _settings = settings;
            _exchange = exchange;
            _companies = companies;
            _ledger = ledger;
            _outside = outside;
            _rng = rng;
        }

        public IReadOnlyList<HedgeFund> Funds => _funds;

        /// <summary>What the news should tell. Whoever reads it clears it.</summary>
        public List<FundNews> News { get; } = new List<FundNews>();

        public string NameOf(HedgeFund fund) => fund.Name < _settings.Funds.Count ? _settings.Funds[fund.Name].Name : _settings.Later[fund.Name - _settings.Funds.Count];
        public FundStyle StyleOf(HedgeFund fund) => _settings.Styles[fund.Style];
        public long SharesOf(HedgeFund fund, int listing) => _exchange.Traders[fund.Trader].SharesOf(listing);

        /// <summary>What the fund would have left if it sold everything and bought back what it sold short, at the last prices.</summary>
        public Money WorthOf(HedgeFund fund)
        {
            long all = _exchange.CashOf(fund.Trader).Cents;
            foreach (FundBet bet in fund.Bets) all += Value(bet.Listing, SharesOf(fund, bet.Listing));
            return Money.FromCents(all);
        }

        /// <summary>All shares that hedge funds own, less those they are short.</summary>
        public long HeldTogether(int listing)
        {
            long shares = 0;
            foreach (HedgeFund fund in _funds) shares += SharesOf(fund, listing);
            return shares;
        }

        private long Value(int listing, long shares) => shares >= 0 ? Exchange.Cost(_exchange.Listings[listing].Last, shares).Cents : -Exchange.Cost(_exchange.Listings[listing].Last, -shares).Cents;

        // ---- Beginning and ending --------------------------------------------------------------------------

        /// <param name="first">The place of the first fund on the exchange.</param>
        public void Begin(int first, GameDate today)
        {
            for (int i = 0; i < _settings.Funds.Count; i++)
            {
                var fund = new HedgeFund { Trader = first + i };
                _funds.Add(fund);
                Open(fund, i, _settings.Funds[i].Style, _settings.Funds[i].Size, today);
                TakeOver(fund, today);
            }
            _named = _settings.Funds.Count;
        }

        /// <summary>A fund that has been at work for years when the game begins already owns shares. Small investors had them before.</summary>
        private void TakeOver(HedgeFund fund, GameDate today)
        {
            for (int n = 0; n < NewAtOnce / 2; n++) Review(fund, today);
            foreach (FundBet bet in fund.Bets)
            {
                Listing book = _exchange.Listings[bet.Listing];
                long shares = Math.Min(bet.Target, _exchange.Traders[TraderCrowd.Public].SharesOf(bet.Listing) / PublicKeeps);
                Money cost = shares > 0 ? Exchange.Cost(book.Last, shares) : Money.Zero;
                bet.IsKnown = true;
                if (shares <= 0 || cost > _exchange.CashOf(fund.Trader)) continue;
                _ledger.Transfer(_exchange.Traders[fund.Trader].Cash, _exchange.Traders[TraderCrowd.Public].Cash, cost);
                _exchange.TakeBack(bet.Listing, TraderCrowd.Public, shares);
                _exchange.Issue(bet.Listing, fund.Trader, shares);
                bet.Paid = cost;
            }
        }

        private void Open(HedgeFund fund, int name, int style, Money size, GameDate today)
        {
            fund.Name = name;
            fund.Style = style;
            fund.Since = today;
            fund.IsOpen = true;
            fund.IsClosing = false;
            fund.AtNewYear = fund.Counted = size;
            fund.Best = fund.Dollar = fund.DollarAtNewYear = Fix.One;
            _ledger.Transfer(_outside, _exchange.Traders[fund.Trader].Cash, size);
        }

        private void Close(HedgeFund fund)
        {
            Money left = _exchange.CashOf(fund.Trader);
            if (left > Money.Zero) _ledger.Transfer(_exchange.Traders[fund.Trader].Cash, _outside, left);
            fund.Bets.Clear();
            fund.IsOpen = fund.IsClosing = false;
        }

        // ---- Trading ---------------------------------------------------------------------------------------

        /// <summary>Before trading starts on a workday: every few days each fund looks over its bets and thinks of new ones.</summary>
        public void StartDay(GameDate today)
        {
            for (int i = 0; i < _funds.Count; i++)
            {
                HedgeFund fund = _funds[i];
                if (!fund.IsOpen) continue;
                CountDollar(fund);
                CheckLosses(fund, today);
                if (fund.IsClosing)
                {
                    // Whoever lent it shares has to pay for what it cannot buy back any more.
                    Money missing = -WorthOf(fund);
                    if (missing > Money.Zero) _ledger.Transfer(_outside, _exchange.Traders[fund.Trader].Cash, missing * Fix.Ratio(11, 10));
                    if (fund.Bets.Count == 0) Close(fund);
                    continue;
                }
                if ((today.DayNumber + i) % ReviewDays == 0 || fund.Bets.Count == 0) Review(fund, today);
            }
        }

        /// <summary>One busy hour of trading.</summary>
        /// <param name="pace">How busy it is, compared with an average hour.</param>
        public void StepHour(long tick, Fix pace)
        {
            for (int i = 0; i < _funds.Count; i++)
            {
                HedgeFund fund = _funds[i];
                if (!fund.IsOpen || fund.Bets.Count == 0) continue;
                if (fund.IsClosing || (tick + i) % WorkEvery == 0) Work(fund, fund.Bets[(int)((tick / WorkEvery + i) % fund.Bets.Count)], pace);
                for (int k = fund.Bets.Count - 1; k >= 0; k--) if (fund.Bets[k].IsLeaving) Work(fund, fund.Bets[k], pace);
            }
        }

        /// <summary>Moves one bet towards its size, with no more than a small part of what trades in an hour.</summary>
        private void Work(HedgeFund fund, FundBet bet, Fix pace)
        {
            Listing book = _exchange.Listings[bet.Listing];
            long held = SharesOf(fund, bet.Listing), gap = bet.Target - held;
            if (book.Shares <= 0)
            {
                fund.Bets.Remove(bet); // The share ended.
                return;
            }
            if (gap != 0 && !book.IsHalted)
            {
                long most = Math.Max(1, WideMath.MulDiv(book.NormalVolume, pace.Raw, Fix.Scale * HoursOfTrade * PartOfHour)), shares = Math.Min(Math.Abs(gap), most);
                bool buy = gap > 0;
                long price = Math.Max(Exchange.Tick, book.Last + WideMath.MulDiv(book.Last, buy ? Reach.Raw : -Reach.Raw, Fix.Scale));
                Money cash = _exchange.CashOf(fund.Trader);
                _exchange.Place(bet.Listing, fund.Trader, buy, Math.Min(Exchange.HighestPrice, _exchange.Fit(bet.Listing, buy, price)), shares, false, false);
                long now = SharesOf(fund, bet.Listing);
                Count(bet, held, now, cash - _exchange.CashOf(fund.Trader));
                held = now;
            }
            if (bet.IsLeaving && held == 0) fund.Bets.Remove(bet);
            else Tell(fund, bet, held);
        }

        /// <summary>Keeps count of what the shares in a bet cost. Shares that go take their part of the cost along.</summary>
        private static void Count(FundBet bet, long before, long now, Money spent)
        {
            if (now == before) return;
            if (now == 0) bet.Paid = Money.Zero;
            else if (before == 0 || Math.Abs(now) > Math.Abs(before)) bet.Paid += spent;
            else bet.Paid = Money.FromCents(WideMath.MulDiv(bet.Paid.Cents, now, before));
        }

        private void Tell(HedgeFund fund, FundBet bet, long held)
        {
            if (bet.IsKnown || bet.IsLeaving) return;
            Fix part = Fix.Ratio(Math.Abs(held), _exchange.Listings[bet.Listing].Shares);
            if (part < WorthTelling) return;
            bet.IsKnown = true;
            News.Add(new FundNews(held > 0 ? FundNewsKind.Bought : FundNewsKind.Shorted, fund, bet.Listing, part));
        }

        /// <summary>Bets that lost too much, or whose time is up, have to go.</summary>
        private void CheckLosses(HedgeFund fund, GameDate today)
        {
            FundStyle style = StyleOf(fund);
            for (int k = fund.Bets.Count - 1; k >= 0; k--)
            {
                FundBet bet = fund.Bets[k];
                Company? company = _companies.At(bet.Listing);
                long held = SharesOf(fund, bet.Listing);
                if (company == null || company.State > CompanyState.Failing || _exchange.Listings[bet.Listing].Shares <= 0)
                {
                    if (held == 0) fund.Bets.RemoveAt(k);
                    else Leave(bet);
                    continue;
                }
                if (bet.IsLeaving || held == 0) continue;
                Fix gain = Fix.Ratio(Value(bet.Listing, held) - bet.Paid.Cents, Math.Max(1, Math.Abs(bet.Paid.Cents)));
                if (gain < -style.GivesUp || today.DayNumber - bet.Since.DayNumber > style.Longest) Leave(bet);
            }
        }

        private static void Leave(FundBet bet)
        {
            bet.Target = 0;
            bet.IsLeaving = true;
        }

        /// <summary>Gives up bets that it no longer believes in, and takes the best new ones.</summary>
        private void Review(HedgeFund fund, GameDate today)
        {
            FundStyle style = StyleOf(fund);
            Money each = WorthOf(fund) * style.Borrows * Fix.Ratio(1, style.Bets);
            if (each <= Money.Zero) return;
            int staying = 0;
            foreach (FundBet bet in fund.Bets)
            {
                if (bet.IsLeaving) continue;
                Company company = _companies.At(bet.Listing)!;
                Fix likes = Likes(style, company);
                bool down = bet.Target < 0;
                if (today.DayNumber - bet.Since.DayNumber > style.Shortest && (down ? likes > -Enough : likes < Enough)) Leave(bet);
                else
                {
                    bet.Target = SizeOf(fund, company, each, down);
                    if (bet.Target == 0) Leave(bet);
                    else staying++;
                }
            }

            for (int n = 0, most = Math.Max(1, style.Bets / NewAtOnce); n < most && staying < style.Bets && FindBet(fund, style, each, today); n++) staying++;
        }

        /// <summary>One new bet, the best of those it looks at. False if it likes none.</summary>
        private bool FindBet(HedgeFund fund, FundStyle style, Money each, GameDate today)
        {
            Company? best = null;
            Fix most = Enough;
            bool falls = false;
            for (int n = 0; n < ComparesAtOnce; n++)
            {
                Company company = _companies.Companies[(int)_rng.NextBelow(_companies.Companies.Count)];
                if (company.State != CompanyState.Listed || company.Listing < 0 || fund.Bets.Exists(bet => bet.Listing == company.Listing)) continue;
                Fix likes = Likes(style, company), size = likes < Fix.Zero ? -likes : likes;
                if (size <= most || (likes > Fix.Zero ? !style.Buys : !style.Shorts)) continue;
                most = size;
                best = company;
                falls = likes < Fix.Zero;
            }
            long target = best == null ? 0 : SizeOf(fund, best, each, falls);
            if (target == 0) return false;
            fund.Bets.Add(new FundBet { Listing = best!.Listing, Target = target, Since = today });
            return true;
        }

        /// <summary>How much a fund likes a share. Below zero if it expects a fall.</summary>
        private Fix Likes(FundStyle style, Company company)
        {
            Listing book = _exchange.Listings[company.Listing];
            Fix likes = style.Error * _rng.NextNormal();
            if (style.Cheap != Fix.Zero) likes += style.Cheap * Fix.Ratio(company.Value - book.Last, book.Last);
            if (style.Trend != Fix.Zero) likes += style.Trend * Fix.Clamp(Fix.Ratio(book.Last - book.Average, book.Average), -Fix.One, Fix.One);
            if (style.Talk != Fix.Zero) likes += style.Talk * company.Heat;
            if (style.Weak != Fix.Zero && company.Rating >= CreditRating.B) likes -= style.Weak * Fix.FromInt(1 + (company.Rating - CreditRating.B));
            return likes;
        }

        /// <summary>The number of shares for a bet: its part of the fund's money, but never so much that the fund could not get out again.</summary>
        private long SizeOf(HedgeFund fund, Company company, Money each, bool falls)
        {
            Listing book = _exchange.Listings[company.Listing];
            long shares = Math.Min(Exchange.Affordable(each, book.Last), WideMath.MulDiv(book.Shares, MostOfCompany.Raw, Fix.Scale));
            shares = Math.Min(shares, checked(book.NormalVolume * DaysOfVolume));
            if (!falls) return shares;
            long own = Math.Max(0, -SharesOf(fund, company.Listing)), left = WideMath.MulDiv(book.Shares, MostShorted.Raw, Fix.Scale) - (book.Shorted - own);
            return -Math.Max(0, Math.Min(shares, left));
        }

        // ---- Clients ---------------------------------------------------------------------------------------

        /// <summary>Works out what a dollar in the fund is worth now.</summary>
        private void CountDollar(HedgeFund fund)
        {
            Money now = WorthOf(fund);
            if (fund.Counted > Money.Zero) fund.Dollar = Fix.Max(Fix.Ratio(1, 1000), fund.Dollar * Fix.Ratio(Math.Max(0, now.Cents), fund.Counted.Cents));
            fund.Counted = now;
            if (!fund.IsClosing && fund.Dollar < fund.Best * ClosesBelow)
            {
                fund.IsClosing = true;
                foreach (FundBet bet in fund.Bets) Leave(bet);
                News.Add(new FundNews(FundNewsKind.Closing, fund, -1, fund.Dollar - fund.Best));
            }
        }

        /// <summary>
        /// On the first of a month borrowed shares and money are paid for, and clients bring money or take it out, depending on
        /// how the fund does. Its owners take their fees at the end of a year. A place that is empty gets a new fund.
        /// </summary>
        public void StepMonth(GameDate today)
        {
            foreach (HedgeFund fund in _funds)
            {
                if (!fund.IsOpen)
                {
                    if (_rng.NextBelow(6) == 0 && _named < _settings.Funds.Count + _settings.Later.Count) Renew(fund, today);
                    continue;
                }
                CountDollar(fund);
                Move(fund, -CostsOf(fund));
                if (today.Month == 1) TakeFees(fund);
                if (!fund.IsClosing)
                {
                    Fix year = Fix.Ratio(fund.Dollar.Raw - fund.DollarAtNewYear.Raw, fund.DollarAtNewYear.Raw), fall = fund.Best > Fix.Zero ? Fix.One - fund.Dollar / fund.Best : Fix.Zero;
                    Fix part = fall > Fix.Ratio(15, 100) ? -Fix.Min(MostGoes, (fall - Fix.Ratio(10, 100)) * Fix.Ratio(1, 3)) : Fix.Clamp(year * Fix.Ratio(1, 8), -Fix.Ratio(2, 100), MostComes);
                    Move(fund, fund.Counted * part);
                }
                if (today.Month == 1)
                {
                    fund.AtNewYear = fund.Counted;
                    fund.DollarAtNewYear = fund.Dollar;
                }
            }
        }

        private void Renew(HedgeFund fund, GameDate today)
        {
            FundSettings like = _settings.Funds[(int)_rng.NextBelow(_settings.Funds.Count)];
            Open(fund, _named++, like.Style, like.Size * Fix.Ratio(1, 4), today);
            News.Add(new FundNews(FundNewsKind.Opened, fund, -1, Fix.Zero));
        }

        /// <summary>A month of paying for borrowed shares.</summary>
        private Money CostsOf(HedgeFund fund)
        {
            Money all = Money.Zero;
            foreach (FundBet bet in fund.Bets)
            {
                long held = SharesOf(fund, bet.Listing);
                if (held >= 0) continue;
                Company? company = _companies.At(bet.Listing);
                all += Money.FromCents(-Value(bet.Listing, held)) * (company != null && company.Rating >= CreditRating.B ? RiskyCosts : BorrowsAt) * Fix.Ratio(1, 12);
            }
            return all;
        }

        /// <summary>Two percent of everything, and a fifth of what was gained above the best there ever was.</summary>
        private void TakeFees(HedgeFund fund)
        {
            Money fee = fund.Counted * FeeAYear;
            if (fund.Dollar > fund.Best)
            {
                fee += fund.Counted * (Fix.One - fund.Best / fund.Dollar) * PartOfGains;
                fund.Best = fund.Dollar;
            }
            Money before = fund.Counted;
            Move(fund, -fee);
            if (before > Money.Zero) fund.Dollar *= Fix.Ratio(fund.Counted.Cents, before.Cents);
        }

        /// <summary>Money that comes in or goes out. A dollar in the fund stays worth what it was.</summary>
        private void Move(HedgeFund fund, Money money)
        {
            AccountId cash = _exchange.Traders[fund.Trader].Cash;
            if (money > Money.Zero) _ledger.Transfer(_outside, cash, money);
            else if (money < Money.Zero)
            {
                money = -Money.Min(-money, Money.Max(Money.Zero, _exchange.CashOf(fund.Trader)));
                if (money < Money.Zero) _ledger.Transfer(cash, _outside, -money);
            }
            fund.Counted += money;
        }

        // ---- Saving ----------------------------------------------------------------------------------------

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            _named = s.Value("named", _named);
            s.List("funds", _funds, (x, fund) =>
            {
                fund ??= new HedgeFund();
                fund.Trader = x.Value("trader", fund.Trader);
                fund.Name = x.Value("name", fund.Name);
                fund.Style = x.Value("style", fund.Style);
                fund.Since = x.Value("since", fund.Since);
                fund.IsOpen = x.Value("open", fund.IsOpen);
                fund.IsClosing = x.Value("closing", fund.IsClosing);
                fund.AtNewYear = x.Value("at_new_year", fund.AtNewYear);
                fund.Best = x.Value("best", fund.Best);
                fund.Dollar = x.Value("dollar", fund.Dollar);
                fund.DollarAtNewYear = x.Value("dollar_at_new_year", fund.DollarAtNewYear);
                fund.Counted = x.Value("counted", fund.Counted);
                x.List("bets", fund.Bets, (y, bet) =>
                {
                    bet ??= new FundBet();
                    bet.Listing = y.Value("listing", bet.Listing);
                    bet.Target = y.Value("target", bet.Target);
                    bet.Paid = y.Value("paid", bet.Paid);
                    bet.Since = y.Value("since", bet.Since);
                    bet.IsLeaving = y.Value("leaving", bet.IsLeaving);
                    bet.IsKnown = y.Value("known", bet.IsKnown);
                    return bet;
                });
                if (fund.Name >= _settings.Funds.Count + _settings.Later.Count || fund.Style >= _settings.Styles.Count) throw new ArgumentException("A hedge fund is damaged.");
                return fund;
            });
        }

        /// <summary>A split or a merger changes how many shares a bet is about.</summary>
        public void Hear(HolderChange change, int listing, int parts)
        {
            if (change != HolderChange.Split && change != HolderChange.Merged) return;
            foreach (HedgeFund fund in _funds)
            {
                foreach (FundBet bet in fund.Bets)
                {
                    if (bet.Listing == listing) bet.Target = change == HolderChange.Split ? checked(bet.Target * parts) : bet.Target / parts;
                }
            }
        }
    }
}
