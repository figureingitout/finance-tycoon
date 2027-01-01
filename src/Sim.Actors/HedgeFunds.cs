using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;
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

        /// <summary>Its place among the funds of the era.</summary>
        public int Number { get; internal set; }

        /// <summary>1 at first. A founder whose fund had to close may start another one later.</summary>
        public int Round { get; internal set; } = 1;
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

        /// <summary>How far off its estimates are, compared with what is usual for it. Good people come and go.</summary>
        internal Fix Clumsy = Fix.One;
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
    /// build up large bets over many days, on rises and on falls, and get out at a fair price when a bet goes wrong.
    /// </summary>
    public sealed class HedgeFunds
    {
        private const int WorkEvery = 2, ComparesAtOnce = 60, PartOfHour = 5, HoursOfTrade = 10, NewAtOnce = 6, PublicKeeps = 6, MostBets = 90, TimesBets = 4, Giants = 5;
        private const int OpinionDays = 90;
        private static readonly Fix MostShorted = Fix.Ratio(8, 100), WorthTelling = Fix.Ratio(25, 1000), Idle = Fix.Ratio(70, 100);
        private static readonly Fix Reach = Fix.Ratio(1, 100), Enough = Fix.Ratio(3, 100), ClosesBelow = Fix.Ratio(45, 100);
        private static readonly Fix FeeAYear = Fix.Ratio(2, 100), PartOfGains = Fix.Ratio(20, 100), BorrowsAt = Fix.Ratio(1, 100), RiskyCosts = Fix.Ratio(3, 100);
        private static readonly Fix MostComes = Fix.Ratio(6, 100), MostGoes = Fix.Ratio(12, 100), EasyToRun = Fix.Ratio(15, 1000);

        /// <summary>A bet stays as it is while its best size is this close to the one it has, and an order must be worth the trouble.</summary>
        private const int NearTarget = 10, NearDone = 40;

        private readonly InvestorsSettings _settings;
        private readonly Exchange _exchange;
        private readonly CompanyEngine _companies;
        private readonly MacroEngine _macro;
        private readonly LedgerBook _ledger;
        private readonly AccountId _outside;
        private readonly Rng _rng;
        private readonly List<HedgeFund> _funds = new List<HedgeFund>();

        /// <summary>How far prices are above or below the average of the last 100 days, and what all companies are worth. Worked out each workday.</summary>
        private Fix _mood;
        private Money _market;

        public HedgeFunds(InvestorsSettings settings, Exchange exchange, CompanyEngine companies, MacroEngine macro, LedgerBook ledger, AccountId outside, Rng rng)
        {
            _settings = settings;
            _exchange = exchange;
            _companies = companies;
            _macro = macro;
            _ledger = ledger;
            _outside = outside;
            _rng = rng;
        }

        public IReadOnlyList<HedgeFund> Funds => _funds;

        /// <summary>The minute of this hour that trading in a share has reached.</summary>
        public Func<int, int> MinuteOf { get; set; } = listing => 0;

        /// <summary>What the news should tell. Whoever reads it clears it.</summary>
        public List<FundNews> News { get; } = new List<FundNews>();

        public string NameOf(HedgeFund fund) => StyleOf(fund).Name + (fund.Round <= 1 ? "" : fund.Round == 2 ? " II" : fund.Round == 3 ? " III" : " " + fund.Round);
        public FundSettings StyleOf(HedgeFund fund) => _settings.Funds[fund.Number];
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
            LookAround();
            for (int i = 0; i < _settings.Funds.Count; i++)
            {
                var fund = new HedgeFund { Trader = first + i, Number = i };
                _funds.Add(fund);
                Open(fund, _settings.Funds[i].Size, today);
                TakeOver(fund, today);
            }
        }

        /// <summary>A fund that has been at work for years when the game begins already owns shares. Small investors had them before.</summary>
        private void TakeOver(HedgeFund fund, GameDate today)
        {
            for (int n = 0; n < NewAtOnce; n++) Review(fund, today);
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

        private void Open(HedgeFund fund, Money size, GameDate today)
        {
            fund.Clumsy = Talent();
            fund.Since = today;
            fund.IsOpen = true;
            fund.IsClosing = false;
            fund.AtNewYear = fund.Counted = size;
            fund.Best = fund.Dollar = fund.DollarAtNewYear = Fix.One;
            _ledger.Transfer(_outside, _exchange.Traders[fund.Trader].Cash, size);
        }

        /// <summary>A few are half as far off as usual, a few twice as far.</summary>
        private Fix Talent() => Fix.Ratio(50 + _rng.NextBelow(75) + _rng.NextBelow(75), 100);

        /// <summary>What the whole market is worth, and how it has been doing.</summary>
        private void LookAround()
        {
            Fix sum = Fix.Zero;
            long all = 0;
            int count = 0;
            foreach (Company company in _companies.Companies)
            {
                if (company.State != CompanyState.Listed || company.Listing < 0) continue;
                Listing book = _exchange.Listings[company.Listing];
                sum += Fix.Clamp(Fix.Ratio(book.Last - book.Average, book.Average), -Fix.One, Fix.One);
                all += Exchange.Cost(book.Last, book.Shares).Cents;
                count++;
            }
            _mood = count == 0 ? Fix.Zero : sum * Fix.Ratio(1, count);
            _market = Money.FromCents(all);
        }

        private void Close(HedgeFund fund)
        {
            Money left = _exchange.CashOf(fund.Trader);
            if (left > Money.Zero) _ledger.Transfer(_exchange.Traders[fund.Trader].Cash, _outside, left);
            fund.Bets.Clear();
            fund.IsOpen = fund.IsClosing = false;
            Closed?.Invoke(fund.Number);
        }

        /// <summary>Hears of every fund that is gone, by its place among the funds.</summary>
        public Action<int>? Closed { get; set; }

        // ---- Trading ---------------------------------------------------------------------------------------

        /// <summary>Before trading starts on a workday: every few days each fund looks over its bets and thinks of new ones.</summary>
        public void StartDay(GameDate today)
        {
            LookAround();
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
                if ((today.DayNumber + i) % StyleOf(fund).Every == 0) Review(fund, today);
            }
        }

        /// <summary>
        /// The next minutes of a busy hour. They buy and sell a little all the time, with the others and not after them: a
        /// large order at every full hour would push the price away for a moment, and whoever knows the clock could live on that.
        /// </summary>
        /// <param name="stretch">The stretch of the day that the minutes belong to, and how busy it is.</param>
        /// <param name="until">The minute of the hour that is reached now.</param>
        /// <param name="only">What trades minute by minute, or null for everything.</param>
        public void Trade(long tick, TradingStretch stretch, int until, IReadOnlyList<long>? only)
        {
            for (int i = 0; i < _funds.Count; i++)
            {
                HedgeFund fund = _funds[i];
                if (!fund.IsOpen || fund.Bets.Count == 0) continue;
                for (int k = fund.Bets.Count - 1; k >= 0; k--)
                {
                    FundBet bet = fund.Bets[k];
                    if (!bet.IsLeaving && (tick + i + k) % WorkEvery != 0 || only != null && !Holds(only, bet.Listing)) continue;
                    int from = Math.Max(MinuteOf(bet.Listing), stretch.From);
                    if (from >= until) continue;
                    _exchange.SetMinute(from);
                    Work(fund, bet, stretch.Pace * Fix.Ratio(until - from, stretch.Minutes));
                }
            }
        }

        private static bool Holds(IReadOnlyList<long> listings, int listing)
        {
            foreach (long one in listings) if (one == listing) return true;
            return false;
        }

        /// <summary>Moves one bet towards its size, with no more than a small part of what trades in that time.</summary>
        private void Work(HedgeFund fund, FundBet bet, Fix pace)
        {
            Listing book = _exchange.Listings[bet.Listing];
            long held = SharesOf(fund, bet.Listing), gap = bet.Target - held;
            if (book.Shares <= 0)
            {
                fund.Bets.Remove(bet); // The share ended.
                return;
            }
            if (gap != 0 && (bet.IsLeaving || Math.Abs(gap) > Math.Abs(bet.Target) / NearDone) && !book.IsHalted)
            {
                long most = Math.Max(1, WideMath.MulDiv(book.NormalVolume, pace.Raw, Fix.Scale * HoursOfTrade * PartOfHour)), shares = Math.Min(Math.Abs(gap), most);
                bool buy = gap > 0;

                // Funds are patient: they only buy below what analysts think a share is worth, and only sell above it. If they
                // pushed a price away that then comes back, that would be easy money for everyone else. One that closes can't wait.
                if (!fund.IsClosing && _companies.At(bet.Listing) is Company company && (buy ? book.Last > company.Value : book.Last < company.Value)) return;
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
            FundSettings style = StyleOf(fund);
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
            FundSettings style = StyleOf(fund);
            Money wanted = WorthOf(fund) * style.Borrows * (style.Waits ? Fix.Clamp(-_mood * Fix.FromInt(12), Fix.Ratio(1, 10), Fix.One) : Fix.One), each = wanted * Fix.Ratio(1, style.Bets);
            if (each <= Money.Zero) return;
            int staying = 0;
            long placed = 0;
            foreach (FundBet bet in fund.Bets)
            {
                if (bet.IsLeaving) continue;
                Company company = _companies.At(bet.Listing)!;
                Fix likes = Likes(fund, style, company, today);
                bool down = bet.Target < 0;
                if (today.DayNumber - bet.Since.DayNumber > style.Shortest && (down ? likes > -Enough : likes < Enough)) Leave(bet);
                else
                {
                    long size = SizeOf(fund, style, company, each, down);
                    if (size == 0 || Math.Abs(size - bet.Target) > Math.Abs(bet.Target) / NearTarget) bet.Target = size;
                    if (bet.Target == 0) Leave(bet);
                    else
                    {
                        staying++;
                        placed += Math.Abs(Value(bet.Listing, bet.Target));
                    }
                }
            }

            // A fund that has grown too large for its few ideas needs more of them.
            int most = placed < (wanted * Idle).Cents ? Math.Min(MostBets, style.Bets * TimesBets) : style.Bets;
            for (int n = 0, news = Math.Max(1, most / NewAtOnce); n < news && staying < most && FindBet(fund, style, each, today); n++) staying++;
        }

        /// <summary>One new bet, the best of those it looks at. False if it likes none.</summary>
        private bool FindBet(HedgeFund fund, FundSettings style, Money each, GameDate today)
        {
            Company? best = null;
            Fix most = Enough;
            bool falls = false;
            for (int n = 0; n < ComparesAtOnce; n++)
            {
                Company company = _companies.Companies[(int)_rng.NextBelow(_companies.Companies.Count)];
                if (company.State != CompanyState.Listed || company.Listing < 0 || !LooksAt(style, company) || fund.Bets.Exists(bet => bet.Listing == company.Listing)) continue;
                Fix likes = Likes(fund, style, company, today), size = likes < Fix.Zero ? -likes : likes;
                if (size <= most || (likes > Fix.Zero ? !style.Buys : !style.Shorts)) continue;
                most = size;
                best = company;
                falls = likes < Fix.Zero;
            }
            long target = best == null ? 0 : SizeOf(fund, style, best, each, falls);
            if (target == 0) return false;
            fund.Bets.Add(new FundBet { Listing = best!.Listing, Target = target, Since = today });
            return true;
        }

        /// <summary>Whether a share is of the kind that the fund knows about.</summary>
        private bool LooksAt(FundSettings style, Company company)
        {
            Listing book = _exchange.Listings[company.Listing];
            if (style.Wild && company.Settings.Hype <= Fix.Zero || style.DearestPrice > 0 && book.Last > style.DearestPrice) return false;
            if ((style.Sectors.Count > 0 || style.Companies.Count > 0) && !style.Sectors.Contains(company.Settings.Sector) && !style.Companies.Contains(company.Settings.Id)) return false;
            if (style.Smallest <= Money.Zero && style.Largest <= Money.Zero) return true;
            Money worth = Exchange.Cost(book.Last, book.Shares) * (Fix.One / _macro.PriceLevel);
            return worth >= style.Smallest && (style.Largest <= Money.Zero || worth <= style.Largest);
        }

        /// <summary>How much a fund likes a share. Below zero if it expects a fall.</summary>
        private Fix Likes(HedgeFund fund, FundSettings style, Company company, GameDate today)
        {
            Listing book = _exchange.Listings[company.Listing];

            // It keeps its opinion of a company for a few months, right or wrong, and the opinion moves a little every time.
            Fix likes = style.Error * fund.Clumsy * (Opinion(fund.Number, company.Listing, (int)(today.DayNumber / OpinionDays)) + _rng.NextNormal() * Fix.Ratio(1, 4));
            if (style.Cheap != Fix.Zero) likes += style.Cheap * Fix.Clamp(Fix.Ratio(company.Value - book.Last, book.Last), -Fix.One, Fix.One);
            if (style.Trend != Fix.Zero) likes += style.Trend * Fix.Clamp(Fix.Ratio(book.Last - book.Average, book.Average), -Fix.One, Fix.One);
            if (style.Talk != Fix.Zero) likes += style.Talk * company.Heat;
            if (style.Pays != Fix.Zero) likes += style.Pays * Fix.Min(Fix.Ratio(12, 100), Fix.Ratio(company.Dividend * 4, book.Last));
            if (style.Economy != Fix.Zero) likes += style.Economy * (company.Settings.Cyclicality - Fix.One) * Fix.Clamp(_macro.ExpectedMove * Fix.FromInt(-50), -Fix.One, Fix.One);
            if (style.Weak != Fix.Zero && company.Rating >= CreditRating.B) likes -= style.Weak * Fix.FromInt(1 + (company.Rating - CreditRating.B));
            if (style.Copies != Fix.Zero)
            {
                for (int i = 0; i < _funds.Count && i < Giants; i++) if (_funds[i].Number != fund.Number && SharesOf(_funds[i], company.Listing) > 0) likes += style.Copies;
            }
            return likes;
        }

        /// <summary>About as a normal number, always the same one for the same fund, company and season.</summary>
        private static Fix Opinion(int fund, int listing, int season)
        {
            unchecked
            {
                ulong x = ((ulong)fund << 40) ^ ((ulong)listing << 20) ^ (ulong)season;
                long sum = 0;
                for (int i = 0; i < 4; i++)
                {
                    x += 0x9E3779B97F4A7C15UL;
                    ulong z = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                    z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                    sum += (long)((z ^ (z >> 31)) % 2001) - 1000;
                }
                return Fix.Ratio(sum, 1155); // Four even numbers from -1000 to 1000 swing by 1155 together.
            }
        }

        /// <summary>The number of shares for a bet: its part of the fund's money, but never so much that the fund could not get out again.</summary>
        private long SizeOf(HedgeFund fund, FundSettings style, Company company, Money each, bool falls)
        {
            Listing book = _exchange.Listings[company.Listing];
            long shares = Math.Min(Exchange.Affordable(each, book.Last), WideMath.MulDiv(book.Shares, style.Most.Raw, Fix.Scale));
            shares = Math.Min(shares, checked(book.NormalVolume * Math.Max(1, Math.Min(30, style.Longest / 10))));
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
                    if (_rng.NextBelow(18) == 0) Renew(fund, today);
                    continue;
                }
                CountDollar(fund);
                Move(fund, -CostsOf(fund));
                if (today.Month == 1)
                {
                    TakeFees(fund);
                    if (_rng.NextBelow(8) == 0) fund.Clumsy = Talent();
                }
                if (!fund.IsClosing)
                {
                    Fix year = Fix.Ratio(fund.Dollar.Raw - fund.DollarAtNewYear.Raw, fund.DollarAtNewYear.Raw), fall = fund.Best > Fix.Zero ? Fix.One - fund.Dollar / fund.Best : Fix.Zero;
                    Fix part = fall > Fix.Ratio(15, 100) ? -Fix.Min(MostGoes, (fall - Fix.Ratio(10, 100)) * Fix.Ratio(1, 3)) : Fix.Clamp(year * Fix.Ratio(1, year > Fix.Zero ? 6 : 8), -Fix.Ratio(2, 100), MostComes);
                    if (part > Fix.Zero) part = part * RoomFor(fund);
                    Move(fund, fund.Counted * part);
                }
                if (today.Month == 1)
                {
                    fund.AtNewYear = fund.Counted;
                    fund.DollarAtNewYear = fund.Dollar;
                }
            }
        }

        /// <summary>How gladly a fund takes new money: not while much of what it has lies idle, and less the larger it is.</summary>
        private Fix RoomFor(HedgeFund fund)
        {
            long at = 0;
            foreach (FundBet bet in fund.Bets) at += Math.Abs(Value(bet.Listing, SharesOf(fund, bet.Listing)));
            if (at < (fund.Counted * Fix.Ratio(1, 2)).Cents) return Fix.Zero;
            return RoomFor(fund.Counted);
        }

        /// <summary>One for a tiny fund, and a half for one that has a hundredth of what all companies are worth.</summary>
        public Fix RoomFor(Money size)
        {
            Money easy = _market * EasyToRun;
            return easy <= Money.Zero ? Fix.Zero : Fix.Ratio(easy.Cents, checked(easy.Cents + size.Cents));
        }

        /// <summary>A founder whose fund closed finds people who trust them again.</summary>
        private void Renew(HedgeFund fund, GameDate today)
        {
            fund.Round++;
            Open(fund, Money.Min(StyleOf(fund).Size, Money.FromUnits(2_000_000_000)) * Fix.Ratio(1, 4) * _macro.PriceLevel, today);
            News.Add(new FundNews(FundNewsKind.Opened, fund, -1, Fix.Zero));
        }

        /// <summary>A month of paying for borrowed shares, less the interest on money that lies idle.</summary>
        private Money CostsOf(HedgeFund fund)
        {
            Money all = Money.Zero, idle = _exchange.CashOf(fund.Trader);
            foreach (FundBet bet in fund.Bets)
            {
                long held = SharesOf(fund, bet.Listing);
                if (held >= 0) continue;
                idle += Money.FromCents(Value(bet.Listing, held));
                Company? company = _companies.At(bet.Listing);
                all += Money.FromCents(-Value(bet.Listing, held)) * (company != null && company.Rating >= CreditRating.B ? RiskyCosts : BorrowsAt) * Fix.Ratio(1, 12);
            }
            return idle > Money.Zero ? all - idle * _macro.BaseRate * Fix.Ratio(1, 12) : all;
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
            s.List("funds", _funds, (x, fund) =>
            {
                fund ??= new HedgeFund();
                fund.Trader = x.Value("trader", fund.Trader);
                fund.Number = x.Value("number", fund.Number);
                fund.Round = x.Value("round", fund.Round);
                fund.Clumsy = x.Value("clumsy", fund.Clumsy);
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
                if (fund.Number < 0 || fund.Number >= _settings.Funds.Count) throw new ArgumentException("A hedge fund is damaged.");
                return fund;
            });

            // What the funds saw this morning, and what the news will tell of them tonight.
            _mood = s.Value("mood", _mood);
            _market = s.Value("market", _market);
            var news = new List<long>();
            foreach (FundNews item in News)
            {
                news.Add((long)item.Kind);
                news.Add(_funds.IndexOf(item.Fund));
                news.Add(item.Listing);
                news.Add(item.Part.Raw);
            }
            s.Packed("news", news);
            if (!s.Loading) return;
            News.Clear();
            for (int i = 0; i + 3 < news.Count; i += 4)
            {
                if (news[i] < 0 || news[i] > (long)FundNewsKind.Opened || news[i + 1] < 0 || news[i + 1] >= _funds.Count || news[i + 2] < -1 || news[i + 2] >= _exchange.Listings.Count) throw new ArgumentException("The news about hedge funds is damaged.");
                News.Add(new FundNews((FundNewsKind)news[i], _funds[(int)news[i + 1]], (int)news[i + 2], Fix.FromRaw(news[i + 3])));
            }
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
