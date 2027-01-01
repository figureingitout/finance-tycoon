using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Assets
{
    /// <summary>A company entered or left a fund that people follow.</summary>
    public readonly struct FundChange
    {
        public readonly int Fund;
        public readonly int Company;
        public readonly bool Joined;

        public FundChange(int fund, int company, bool joined)
        {
            Fund = fund;
            Company = company;
            Joined = joined;
        }
    }

    /// <summary>
    /// Works out what every fund and bond is worth, from share prices, interest rates and credit ratings. Like the
    /// company engine it never sets a price. Funds and bonds trade in the same order books as shares.
    /// </summary>
    public sealed partial class AssetEngine
    {
        private const int DaysInYear = 365;
        private const int PayDay = 15;

        /// <summary>The size of a new fund basket, in its own scale. Large enough for exact shares, small enough never to overflow.</summary>
        private const long BasketScale = 100_000_000;

        private static readonly Fix RootDays = Fix.FromRaw(19_104_973_174);
        private static readonly Fix Half = Fix.Ratio(1, 2);
        private static readonly Fix Eighth = Fix.Ratio(1, 800);

        // Bond yields wander a little around what news alone would say.
        private static readonly Fix LevelSwing = Fix.BasisPoints(50);
        private static readonly Fix SlopeSwing = Fix.BasisPoints(25);
        private static readonly Fix YieldFade = Fix.One;

        /// <summary>Extra yearly return for lending for 30 years instead of 10.</summary>
        private static readonly Fix ThirtyYearExtra = Fix.BasisPoints(35);

        private static readonly Fix GoldFade = Fix.Ratio(12, 100);
        private static readonly Fix GoldPerRealYield = Fix.FromInt(6);
        private static readonly Fix GoldPerWorry = Fix.FromInt(3);
        private static readonly Fix SmallestMove = Fix.Ratio(3, 100);
        private static readonly Fix FundLoss = Fix.Ratio(4, 1000);

        /// <summary>What lenders get back when a company cannot pay.</summary>
        public static readonly Fix PaidInDefault = Fix.Ratio(40, 100);

        private readonly AssetsSettings _settings;
        private readonly MacroEngine _macro;
        private readonly CompanyEngine _companies;
        private readonly Exchange _exchange;
        private readonly Rng _rng;
        private readonly List<Fund> _funds = new List<Fund>();
        private readonly List<Bond> _bonds = new List<Bond>();
        private Fix _level;
        private Fix _slope;
        private Fix _gold;
        private Fix _goldPrices = Fix.One;
        private GameDate _today;

        /// <summary>Lists every fund and bond at today's values.</summary>
        public AssetEngine(AssetsSettings settings, Rng rng, MacroEngine macro, CompanyEngine companies, Exchange exchange, GameDate today)
        {
            _settings = settings;
            _rng = rng;
            _macro = macro;
            _companies = companies;
            _exchange = exchange;
            _today = today;
            foreach (FundSettings start in settings.Funds) OpenFund(start);
            foreach (BondSettings start in settings.Bonds) OpenBond(start);
            FollowMarket();
        }

        /// <summary>The funds that came with the era. Those that people made are in <see cref="Made"/>.</summary>
        public IReadOnlyList<Fund> Funds => _funds;
        public IReadOnlyList<Bond> Bonds => _bonds;
        public Fund? FundAt(int listing) => _funds.Count > 0 && listing >= _funds[0].Listing && listing < _funds[0].Listing + _funds.Count ? _funds[listing - _funds[0].Listing] : MadeAt(listing);
        public Bond? BondAt(int listing) => _bonds.Count > 0 && listing >= _bonds[0].Listing && listing < _bonds[0].Listing + _bonds.Count ? _bonds[listing - _bonds[0].Listing] : null;
        public string? NameOf(int listing) => FundAt(listing)?.Settings.Name ?? BondAt(listing)?.Settings.Name;
        public string? IdOf(int listing) => FundAt(listing)?.Settings.Id ?? BondAt(listing)?.Settings.Id;

        /// <summary>The place on the exchange, or -1.</summary>
        public int Find(string id)
        {
            foreach (Fund fund in _funds)
            {
                if (fund.Settings.Id == id) return fund.Listing;
            }
            foreach (Fund fund in _made)
            {
                if (fund.Settings.Id == id) return fund.IsListed ? fund.Listing : -1;
            }
            foreach (Bond bond in _bonds)
            {
                if (bond.Settings.Id == id) return bond.Listing;
            }
            return -1;
        }

        public bool HasTicker(string ticker) => _funds.Exists(fund => fund.Settings.Ticker == ticker) || _made.Exists(fund => fund.Settings.Ticker == ticker) || _bonds.Exists(bond => bond.Settings.Ticker == ticker);

        /// <summary>What one unit is worth now, in ten-thousandths of a dollar.</summary>
        public long ValueOf(int listing) => FundAt(listing)?.Value ?? BondAt(listing)!.Value;

        private void OpenFund(FundSettings start)
        {
            var fund = new Fund { Settings = start, LastClose = _today, Core = start.Price * Fund.Fine, CoreAtClose = start.Price * Fund.Fine,
                UnitsAtStart = Math.Max(1_000, WideMath.MulDiv(start.Units, _macro.Size.Raw, Fix.Scale)), NextPayout = PayoutAfter(_today) };
            if (start.Kind == FundKind.Shares) Choose(fund, null);
            fund.FairYield = FundYield(fund);
            fund.BaseAtClose = Math.Max(1, BaseOf(fund));
            fund.Listing = _exchange.AddListing(start.Price, DailyUnits(start, fund.UnitsAtStart), Math.Abs(start.Multiple));
            _funds.Add(fund);
        }

        private void OpenBond(BondSettings start)
        {
            var bond = new Bond { Settings = start, Issuer = start.Issuer.Length == 0 ? -1 : CompanyOf(start.Issuer) };
            SetTerms(bond, _today, start.MonthsOld);
            bond.Value = ValueNow(bond);
            bond.Listing = _exchange.AddListing(bond.Value, 1);
            _exchange.SetNormalVolume(bond.Listing, UnitsOf(bond) / 250);
            _bonds.Add(bond);
        }

        private int CompanyOf(string id)
        {
            Company? company = _companies.Find(id);
            return company == null ? throw new ArgumentException("No listed company is called " + id + ".") : company.Listing;
        }

        /// <summary>How many units change hands on a normal day.</summary>
        public static long DailyUnits(FundSettings fund, long units) => Math.Max(1, units / (Math.Abs(fund.Multiple) > 1 || fund.Multiple < 0 ? 20 : 150));

        /// <summary>How many units of a new bond are sold, at today's size of the economy.</summary>
        public long UnitsOf(Bond bond) => Math.Max(1_000, (bond.Settings.Amount * _macro.Size).Cents / 10_000);

        // ---- Interest rates --------------------------------------------------------------------------------

        /// <summary>What events are expected to do beyond what the figures say.</summary>
        public PublicPulls? Pulls { get; set; }

        /// <summary>What weaker borrowers pay on top, where 1 is normal.</summary>
        private Fix SpreadLevel => Fix.Max(Fix.Ratio(1, 4), _companies.SpreadLevel + (Pulls?.Spread ?? Fix.Zero));

        /// <summary>What the government pays to borrow for this many years.</summary>
        public Fix GovernmentYield(Fix years)
        {
            Fix two = Fix.FromInt(2), ten = Fix.FromInt(10), thirty = Fix.FromInt(30);
            Fix y2 = _macro.Yield2Year, y10 = _macro.Yield10Year, result;
            if (years <= two) result = _macro.BaseRate + (y2 - _macro.BaseRate) * (years / two);
            else if (years <= ten) result = y2 + (y10 - y2) * ((years - two) / Fix.FromInt(8));
            else result = y10 + ThirtyYearExtra * (Fix.Min(years, thirty) - ten) / Fix.FromInt(20);
            Fix near = Fix.Min(Fix.One, years / two), far = Fix.Min(Fix.One, years / ten);
            return Fix.Max(BondMath.LowestYield, result + _level * near + _slope * far + (Pulls?.OnYield(years) ?? Fix.Zero));
        }

        /// <summary>The part of a yield that is only a mood of the market. It fades over about a year.</summary>
        public Fix YieldMood(Fix years) => _level * Fix.Min(Fix.One, years / Fix.FromInt(2)) + _slope * Fix.Min(Fix.One, years / Fix.FromInt(10));

        private Fix YearsLeft(Bond bond) => Fix.Ratio(Math.Max(1, bond.Matures.DayNumber - _today.DayNumber), DaysInYear);

        /// <summary>What buyers want each year for holding this bond.</summary>
        public Fix YieldOf(Bond bond)
        {
            Fix yield = GovernmentYield(YearsLeft(bond));
            return bond.IsGovernment ? yield : yield + RatingMath.SpreadOf(_companies.At(bond.Issuer)!.Rating) * SpreadLevel;
        }

        /// <summary>The part of the half year before the next payment that is still ahead.</summary>
        public Fix ToNext(Bond bond) => Fix.Clamp(Fix.Ratio((bond.NextPayment.DayNumber - _today.DayNumber) * 2, DaysInYear), Fix.Zero, Fix.One);

        /// <summary>What the bond would have been worth on a day in the past, at the yield of that day.</summary>
        public long ValueOn(Bond bond, GameDate day, Fix yield)
        {
            GameDate next = bond.NextPayment;
            int left = bond.PaymentsLeft;
            for (GameDate before = AddMonths(next, -6, PayDay); before > day; before = AddMonths(next, -6, PayDay))
            {
                next = before;
                left++;
            }
            return BondMath.Price(bond.Coupon, left, Fix.Clamp(Fix.Ratio((next.DayNumber - day.DayNumber) * 2, DaysInYear), Fix.Zero, Fix.One), yield);
        }

        /// <summary>How far today's holdings of a share fund moved on a past trading day, from the companies' charts.</summary>
        /// <param name="daysAgo">0 for the newest day on the charts.</param>
        public Fix PastMove(Fund fund, int daysAgo, int days)
        {
            long now = 0, before = 0;
            for (int i = 0; i < fund.Members.Count; i++)
            {
                IReadOnlyList<Candle> past = _exchange.Listings[(int)fund.Members[i]].Candles.Daily;
                int at = past.Count - 1 - daysAgo;
                if (at < 1 || past.Count < days) continue;
                now = checked(now + fund.Amounts[i] * past[at].Close);
                before = checked(before + fund.Amounts[i] * past[at - 1].Close);
            }
            return before == 0 ? Fix.Zero : Fix.Ratio(now - before, before);
        }

        private long ValueNow(Bond bond) => BondMath.Price(bond.Coupon, bond.PaymentsLeft, ToNext(bond), YieldOf(bond));

        private Fix FundYield(Fund fund)
        {
            switch (fund.Settings.Kind)
            {
                case FundKind.GovernmentBonds: return GovernmentYield(fund.Settings.Reach);
                case FundKind.CompanyBonds: return GovernmentYield(fund.Settings.Reach) + RatingMath.SpreadOf(CreditRating.BBB) * SpreadLevel;
                default: return Fix.Zero;
            }
        }

        /// <summary>What a bond fund's holdings earn in a year.</summary>
        public Fix YieldOf(Fund fund) => FundYield(fund);

        // ---- Bonds -----------------------------------------------------------------------------------------

        private void SetTerms(Bond bond, GameDate today, int monthsOld)
        {
            bond.Issued = AddMonths(today, -monthsOld, today.Day);
            bond.Matures = AddMonths(bond.Issued, bond.Settings.Years * 12, PayDay);
            bond.PaymentsLeft = 0;
            for (GameDate day = bond.Matures; day > today; day = AddMonths(day, -6, PayDay))
            {
                bond.NextPayment = day;
                bond.PaymentsLeft++;
            }

            // The yearly interest is set so that a new bond sells for $100.
            bond.Coupon = Fix.Max(Eighth, YieldOf(bond).RoundTo(Eighth));
        }

        private static GameDate AddMonths(GameDate day, int months, int dayOfMonth)
        {
            int all = day.Year * 12 + day.Month - 1 + months;
            int year = all / 12, month = all % 12 + 1;
            return GameDate.Of(year, month, Math.Min(dayOfMonth, GameDate.DaysInMonth(year, month)));
        }

        public void RecordPayment(Bond bond)
        {
            bond.PaymentsLeft--;
            if (bond.PaymentsLeft > 0) bond.NextPayment = AddMonths(bond.NextPayment, 6, PayDay);
            bond.Value = bond.PaymentsLeft > 0 ? ValueNow(bond) : Bond.Face;
        }

        /// <summary>The old bond is gone. A new one with today's interest takes its place.</summary>
        public void Renew(Bond bond)
        {
            SetTerms(bond, _today, 0);
            bond.Value = ValueNow(bond);
            _exchange.SetNormalVolume(bond.Listing, UnitsOf(bond) / 250);
        }

        // ---- Funds -----------------------------------------------------------------------------------------

        /// <summary>Picks the companies again and sets how much of each to hold, larger companies first.</summary>
        private void Choose(Fund fund, List<FundChange>? changes)
        {
            FundSettings rules = fund.Settings;
            var found = new List<int>();
            foreach (Company company in _companies.Companies)
            {
                if (company.State == CompanyState.Listed && (rules.Sectors.Count == 0 || rules.Sectors.Contains(company.Settings.Sector))) found.Add(company.Listing);
            }
            found.Sort((a, b) => SizeOf(a) != SizeOf(b) ? SizeOf(b).CompareTo(SizeOf(a)) : a.CompareTo(b));
            if (rules.Largest > 0 && found.Count > rules.Largest)
            {
                // A member stays until it is clearly too small, so that companies do not hop in and out.
                int buffer = Math.Max(1, rules.Largest / 10), room = rules.Largest;
                var kept = new List<int>();
                for (int i = 0; i < found.Count && kept.Count < room; i++)
                {
                    if (i < room - buffer || (i < room + buffer && fund.Members.Contains(found[i]))) kept.Add(found[i]);
                }
                for (int i = 0; i < found.Count && kept.Count < room; i++)
                {
                    if (!kept.Contains(found[i])) kept.Add(found[i]);
                }
                found = kept;
            }
            found.Sort();
            if (changes != null && rules.NewsWorthy)
            {
                foreach (int company in found)
                {
                    if (!fund.Members.Contains(company)) changes.Add(new FundChange(fund.Listing, company, true));
                }
                foreach (long company in fund.Members)
                {
                    if (!found.Contains((int)company)) changes.Add(new FundChange(fund.Listing, (int)company, false));
                }
            }

            Fix[] weights = Weigh(found, rules.MostInOne);
            fund.Members.Clear();
            fund.Amounts.Clear();
            for (int i = 0; i < found.Count; i++)
            {
                fund.Members.Add(found[i]);
                fund.Amounts.Add(Math.Max(1, WideMath.MulDiv(weights[i].Raw, BasketScale, PriceOf(found[i]))));
            }
            fund.BaseAtClose = Math.Max(1, BaseOf(fund));
        }

        private long PriceOf(int company) => _exchange.Listings[company].Last;
        private long SizeOf(int company) => Exchange.Cost(PriceOf(company), _exchange.Listings[company].Shares).Cents / 100;

        /// <summary>Weights by size, with whatever is above the limit shared out among the rest.</summary>
        private Fix[] Weigh(List<int> companies, Fix most)
        {
            var weights = new Fix[companies.Count];
            most = Fix.Max(most, Fix.Ratio(3, 2 * companies.Count));
            long total = 0;
            foreach (int company in companies) total += SizeOf(company);
            for (int i = 0; i < weights.Length; i++) weights[i] = Fix.Ratio(SizeOf(companies[i]), total);
            for (int round = 0; round < companies.Count; round++)
            {
                Fix extra = Fix.Zero, open = Fix.Zero;
                for (int i = 0; i < weights.Length; i++)
                {
                    if (weights[i] > most)
                    {
                        extra += weights[i] - most;
                        weights[i] = most;
                    }
                    else if (weights[i] < most) open += weights[i];
                }
                if (extra <= Fix.Zero || open <= Fix.Zero) break;
                for (int i = 0; i < weights.Length; i++)
                {
                    if (weights[i] < most) weights[i] += weights[i] * (extra / open);
                }
            }
            return weights;
        }

        /// <summary>What part of the fund one of its companies is today.</summary>
        public Fix ShareOf(Fund fund, int member) =>
            Fix.Ratio(checked(fund.Amounts[member] * PriceOf((int)fund.Members[member]) / 1_000), Math.Max(1, BaseOf(fund) / 1_000));

        /// <summary>What the fund's holdings are worth in its own scale. For bond funds it stays the same, because yields move them.</summary>
        private long BaseOf(Fund fund)
        {
            if (fund.Settings.Kind == FundKind.Gold) return GoldLevel().Raw;
            if (fund.Made != null) return BaseOfMade(fund);
            if (fund.Settings.Kind != FundKind.Shares) return Fix.Scale;
            long total = 0;
            for (int i = 0; i < fund.Members.Count; i++) total = checked(total + fund.Amounts[i] * PriceOf((int)fund.Members[i]));
            return total;
        }

        /// <summary>Gold follows prices over the years, falls when safe bonds pay well after inflation, and rises when people worry.</summary>
        public Fix GoldLevel()
        {
            Fix real = _macro.Yield10Year - _macro.PublicInflation;
            return _goldPrices * FixMath.Exp(Fix.Clamp(_gold - real * GoldPerRealYield + (_macro.CreditSpread - _macro.NormalCreditSpread) * GoldPerWorry + (Pulls?.Gold ?? Fix.Zero), -Fix.FromInt(3), Fix.FromInt(3)));
        }

        /// <summary>
        /// How far shares would have moved since they last traded. A fund that somebody watches moves every minute, while
        /// the shares inside it trade once an hour. Zero when all of them trade.
        /// </summary>
        public Fix SharesAhead { get; set; }

        /// <summary>How far the holdings have moved since the last close, before the fund's own multiple.</summary>
        public Fix MoveOf(Fund fund)
        {
            if (fund.Settings.Kind == FundKind.GovernmentBonds || fund.Settings.Kind == FundKind.CompanyBonds)
            {
                Fix change = FundYield(fund) - fund.FairYield, reach = fund.Settings.Reach;
                return change * change * reach * reach * Half - change * reach;
            }
            Fix move = Fix.Ratio(BaseOf(fund) - fund.BaseAtClose, fund.BaseAtClose);
            if (fund.Made != null) return move + SharesAhead * fund.Made.InShares;
            return fund.Settings.Kind == FundKind.Shares ? move + SharesAhead : move;
        }

        private void UpdateFund(Fund fund)
        {
            Fix move = MoveOf(fund);
            if (fund.Settings.Multiple != 1) move = (move + fund.DividendsToday) * Fix.FromInt(fund.Settings.Multiple);
            fund.Core = Math.Max(1, WideMath.MulDiv(fund.CoreAtClose, Fix.Max(SmallestMove, Fix.One + move).Raw, Fix.Scale));
        }

        /// <summary>A company in some funds pays a dividend, or a fund that lies in others. The price falls by it, and the funds collect it.</summary>
        public void RecordDividend(int company, long perShare)
        {
            foreach (Fund fund in All())
            {
                int at = fund.Members.IndexOf(company);
                if (at < 0 || perShare <= 0) continue;
                Fix part = Fix.Ratio(checked(fund.Amounts[at] * perShare), fund.BaseAtClose);
                if (fund.Settings.Multiple == 1) fund.Income += WideMath.MulDiv(fund.CoreAtClose, part.Raw, Fix.Scale);
                else fund.DividendsToday += part;
            }
        }

        public void RecordCompanySplit(int company, int parts)
        {
            foreach (Fund fund in All())
            {
                int at = fund.Members.IndexOf(company);
                if (at >= 0) fund.Amounts[at] = checked(fund.Amounts[at] * parts);
            }
        }

        public void RecordCompanyMerge(int company, int parts)
        {
            foreach (Fund fund in All())
            {
                int at = fund.Members.IndexOf(company);
                if (at >= 0) fund.Amounts[at] = Math.Max(1, fund.Amounts[at] / parts);
            }
        }

        /// <summary>A company is about to leave the exchange. After the close, every fund that holds it picks its companies again.</summary>
        public void DropCompany(int company)
        {
            foreach (Fund fund in _funds)
            {
                if (fund.Members.Contains(company)) Choose(fund, null);
            }
            foreach (Fund fund in _made) LeaveOut(fund, company);
        }

        public bool HasBonds(int company) => _bonds.Exists(bond => bond.Issuer == company);

        /// <summary>One unit became several, or several became one.</summary>
        public void RecordFundSplit(Fund fund, int parts, bool merged)
        {
            fund.Track?.Resize(parts, merged);
            if (merged)
            {
                fund.Core *= parts;
                fund.CoreAtClose *= parts;
                fund.Income *= parts;
                fund.UnitsAtStart = Math.Max(1, fund.UnitsAtStart / parts);
                return;
            }
            fund.Core /= parts;
            fund.CoreAtClose /= parts;
            fund.Income /= parts;
            fund.UnitsAtStart = checked(fund.UnitsAtStart * parts);
        }

        public void RecordPayout(Fund fund, long perUnit)
        {
            if (fund.Track != null) fund.Track.Paid += Math.Min(fund.Income, perUnit * Fund.Fine);
            fund.Income = Math.Max(0, fund.Income - perUnit * Fund.Fine);
            fund.NextPayout = PayoutAfter(_today);
        }

        /// <summary>Funds pay out in the middle of March, June, September and December.</summary>
        private static GameDate PayoutAfter(GameDate today)
        {
            GameDate day = GameDate.Of(today.Year, (today.Quarter - 1) * 3 + 3, PayDay).NextWorkday();
            return day > today ? day : AddMonths(GameDate.Of(today.Year, (today.Quarter - 1) * 3 + 3, PayDay), 3, PayDay).NextWorkday();
        }

        /// <summary>A company could not pay its lenders, so company bond funds lose a little.</summary>
        public void RecordDefault()
        {
            foreach (Fund fund in _funds)
            {
                if (fund.Settings.Kind == FundKind.CompanyBonds) fund.CoreAtClose -= WideMath.MulDiv(fund.CoreAtClose, FundLoss.Raw, Fix.Scale);
            }
        }

        /// <summary>
        /// Shares of one company that people's money in funds stands for, beyond what the funds began with. The index
        /// funds among the AI traders buy or sell until they hold that many more.
        /// </summary>
        public long SharesForFunds(int company)
        {
            decimal total = 0;
            foreach (Fund fund in _funds)
            {
                int at = fund.Members.IndexOf(company);
                if (at < 0) continue;
                long units = _exchange.Listings[fund.Listing].Shares - fund.UnitsAtStart;
                total += (decimal)fund.Settings.Multiple * units * (fund.Core / Fund.Fine) * fund.Amounts[at] / Math.Max(1, fund.BaseAtClose);
            }
            foreach (Fund fund in _made) total += SharesForOthers(fund, company);
            const decimal Most = 1_000_000_000_000m;
            return (long)Math.Max(-Most, Math.Min(Most, total));
        }

        /// <summary>How many shares of a company lie in a fund. Those that promise a multiple do it with bets instead, so they have none.</summary>
        public long SharesIn(Fund fund, int company)
        {
            int at = fund.Settings.Multiple == 1 ? fund.Members.IndexOf(company) : -1;
            if (fund.Made != null) return at < 0 ? 0 : SharesFor(fund, at, _exchange.Listings[fund.Listing].Shares);
            return at < 0 ? 0 : (long)((decimal)_exchange.Listings[fund.Listing].Shares * (fund.Core / Fund.Fine) * fund.Amounts[at] / Math.Max(1, fund.BaseAtClose));
        }

        // ---- Timetable -------------------------------------------------------------------------------------

        private Fix Daily(Fix yearly) => _rng.NextNormal() * yearly / RootDays;
        private static Fix PerDay(Fix yearly) => Fix.FromRaw(yearly.Raw / DaysInYear);

        private void MoveMarkets(Fix part)
        {
            Fix fade = part * part;
            _level += Daily(LevelSwing * part) - PerDay(_level * YieldFade * fade);
            _slope += Daily(SlopeSwing * part) - PerDay(_slope * YieldFade * fade);
            _gold += Daily(_settings.GoldSwing * part) - PerDay(_gold * GoldFade * fade);
        }

        /// <summary>Early every morning.</summary>
        public void StepDay(GameDate today)
        {
            _today = today;
            MoveMarkets(MarketHours.MorningMotion);
            _goldPrices = Fix.Clamp(_goldPrices * (Fix.One + PerDay(_macro.PublicInflation)), Fix.Ratio(1, 1000), Fix.FromInt(10_000));
            Update();
        }

        /// <summary>Some minutes of a stretch of trading.</summary>
        public void Step(Fix motion)
        {
            if (motion > Fix.Zero) MoveMarkets(motion);
            Update();
        }

        /// <summary>Works out every value again from the prices, rates and ratings of this moment.</summary>
        public void Update()
        {
            foreach (Fund fund in _funds) UpdateFund(fund);

            // These can hold gold and bond funds, so they come after them.
            foreach (Fund fund in _made) if (fund.IsListed) UpdateFund(fund);
            foreach (Bond bond in _bonds)
            {
                if (bond.PaymentsLeft > 0) bond.Value = ValueNow(bond);
            }
        }

        /// <summary>After each close: fees, interest earned, and a new starting point for the next day's move.</summary>
        public void Close(GameDate today, List<FundChange> changes)
        {
            Update();
            foreach (Fund fund in _funds)
            {
                bool chooseAgain = fund.LastClose.Quarter != today.Quarter;
                FundSettings rules = fund.Settings;
                long days = Math.Max(0, today.DayNumber - fund.LastClose.DayNumber);
                Fix yearly = -rules.Fee, yield = FundYield(fund);

                // A fund that multiplies borrows the rest at the base rate. One that moves the other way earns it.
                if (rules.Multiple != 1) yearly += _macro.BaseRate * Fix.FromInt(1 - rules.Multiple);
                fund.CoreAtClose = fund.Core = Math.Max(1, fund.Core + WideMath.MulDiv(fund.Core, yearly.Raw * days, Fix.Scale * DaysInYear));
                if (yield > Fix.Zero) fund.Income += WideMath.MulDiv(fund.Core, yield.Raw * days, Fix.Scale * DaysInYear);
                fund.FairYield = yield;
                fund.DividendsToday = Fix.Zero;
                fund.LastClose = today;
                if (chooseAgain && rules.Kind == FundKind.Shares) Choose(fund, changes);
                else fund.BaseAtClose = Math.Max(1, BaseOf(fund));
            }
            CloseMade(today);
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            _today = s.Value("today", _today);
            _level = s.Value("level", _level);
            _slope = s.Value("slope", _slope);
            _gold = s.Value("gold", _gold);
            _goldPrices = s.Value("gold_prices", _goldPrices);
            s.List("funds", _funds, (x, fund) =>
            {
                string id = x.Value("id", fund == null ? "" : fund.Settings.Id);
                fund ??= new Fund { Settings = _settings.Funds.Find(item => item.Id == id) ?? throw new ArgumentException("This save has a fund called \"" + id + "\", which this version of the game does not have.") };
                fund.Sync(x);
                return fund;
            });
            s.List("bonds", _bonds, (x, bond) =>
            {
                string id = x.Value("id", bond == null ? "" : bond.Settings.Id);
                if (bond == null)
                {
                    bond = new Bond { Settings = _settings.Bonds.Find(item => item.Id == id) ?? throw new ArgumentException("This save has a bond called \"" + id + "\", which this version of the game does not have.") };
                    if (bond.Settings.Issuer.Length > 0) bond.Issuer = CompanyOf(bond.Settings.Issuer);
                }
                bond.Sync(x);
                return bond;
            });
            s.List("made", _made, SyncMade);
            s.Group("market_track", _market.Sync);
            if (s.Loading) FollowMarket();
        }
    }
}
