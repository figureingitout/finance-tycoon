using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Companies
{
    /// <summary>
    /// Runs every company: sales and costs each day, a full set of accounts each quarter, and what analysts think
    /// a share is worth. It never sets a price. It only gives AI traders something to have an opinion about.
    /// </summary>
    public sealed class CompanyEngine
    {
        public const int ResultsHour = 7;
        private const int DaysInYear = 365;
        private const int DaysFromReportToDividend = 21;
        private const int TradingDaysInYear = 260;

        // Yearly swings before a company's own risk is counted. Daily ones divide by the square root of 365.
        private static readonly Fix HiddenTrendSwing = Fix.Ratio(35, 1000);
        private static readonly Fix HiddenMarginSwing = Fix.Ratio(12, 1000);
        private static readonly Fix GrowthSwing = Fix.Ratio(8, 1000);
        private static readonly Fix OutlookSwing = Fix.Ratio(13, 100);
        private static readonly Fix MoodSwing = Fix.Ratio(9, 100);
        private static readonly Fix SectorSwing = Fix.Ratio(7, 100);
        private static readonly Fix MarketSwing = Fix.Ratio(12, 100);

        // How much of each gap closes in a year.
        private static readonly Fix GrowthFade = Fix.Ratio(15, 100);
        private static readonly Fix MarginFade = Fix.Ratio(25, 100);
        private static readonly Fix OutlookFade = Fix.Ratio(7, 100);
        private static readonly Fix MoodFade = Fix.FromInt(2);
        private static readonly Fix MarketFade = Fix.Ratio(7, 10);

        private static readonly Fix RootDays = Fix.FromRaw(19_104_973_174); // The square root of 365.
        private static readonly Fix Quarter = Fix.Ratio(1, 4);

        // Squared, one night and eight trading hours add up to one whole day.
        private static readonly Fix Overnight = Fix.Ratio(6, 10);
        private static readonly Fix EachHour = Fix.Ratio(282_843, 1_000_000);
        private static readonly Fix StoryChance = Fix.Ratio(14, 10 * DaysInYear);
        private static readonly Fix NarrowestSpread = Fix.Ratio(2, 100);
        private static readonly Fix WidestSpread = Fix.Ratio(20, 100);
        private static readonly Fix SmallestTrend = Fix.Ratio(1, 1000);
        private static readonly Fix LargestTrend = Fix.FromInt(100_000);
        private static readonly Fix SmallestEarnings = Fix.Ratio(5, 1000);
        private static readonly Fix Half = Fix.Ratio(1, 2);
        private static readonly Fix ShareOfRunAtNight = Fix.Ratio(4, 10);
        private static readonly Fix ShareOfRunPerHour = Fix.Ratio(75, 1000);
        private static readonly Fix NormalBurst = Fix.Ratio(60, 100);

        /// <summary>Between crazes interest leaks away, a little faster than the first jumps bring it in, so waiting for one is no free gift.</summary>
        private static readonly Fix JumpWorth = Fix.Ratio(30, 100);
        private static readonly Fix ColdestHeat = -Half;

        /// <summary>One would make each morning of a craze a fair bet. Slightly more, or owning all of these shares at once would pay too reliably.</summary>
        private static readonly Fix CrazeOdds = Fix.Ratio(105, 100);
        private static readonly Fix HotSwing = Fix.Ratio(16, 10);
        private static readonly Fix HottestHeat = Fix.Ratio(22, 10);
        private static readonly Fix CashYield = Fix.Ratio(8, 10);

        /// <summary>Half of all goods are bought and sold at prices agreed long before, so only the rest follows the market.</summary>
        private static readonly Fix AtMarketPrice = Half;

        /// <summary>Companies pass this much of a rise in costs on to their customers.</summary>
        private static readonly Fix PassedOn = Half;

        /// <summary>How fast analysts expect goods prices to return to normal.</summary>
        private static readonly Fix GoodsFade = Fix.Ratio(7, 10);

        private readonly CompaniesSettings _settings;
        private readonly LedgerBook _ledger;
        private readonly MacroEngine _macro;
        private readonly AccountId _outside;
        private readonly AccountId _government;
        private readonly Func<Fix> _profitTax;
        private readonly Rng _rng;
        private readonly List<Company> _companies = new List<Company>();
        private readonly Fix[] _sectorMoods = new Fix[12];
        private Fix _marketMood;

        /// <param name="profitTax">Today's tax rate on company profit.</param>
        /// <param name="register">Adds someone to the list of everyone who can act.</param>
        /// <summary>Creates every company at today's size of the economy, so a market can also open in an older game.</summary>
        public CompanyEngine(CompaniesSettings settings, Rng rng, LedgerBook ledger, MacroEngine macro, AccountId outside, AccountId government,
            Func<Fix> profitTax, Func<string, ActorId> register, GameDate today)
        {
            _profitTax = profitTax;
            _settings = settings;
            _rng = rng;
            _ledger = ledger;
            _macro = macro;
            _outside = outside;
            _government = government;
            for (int i = 0; i < settings.Companies.Count; i++) Open(settings.Companies[i], register(settings.Companies[i].Name), today, i);
        }

        public IReadOnlyList<Company> Companies => _companies;

        // ---- Goods -----------------------------------------------------------------------------------------

        /// <summary>Tells every company today's goods prices, where 1 is normal. Call once a day.</summary>
        public void SetGoodsPrices(Func<int, Fix> priceOf, Func<int, Fix> rateOf)
        {
            foreach (Company c in _companies)
            {
                c.BuysAt = Away(c.Settings.Uses, priceOf);
                c.SellsAt = Away(c.Settings.Makes, priceOf) + Away(c.Settings.Carries, rateOf);
                c.BuysSum += c.BuysAt;
                c.SellsSum += c.SellsAt;
                c.PriceDays++;
            }
        }

        private static Fix Away(List<GoodUse> goods, Func<int, Fix> priceOf)
        {
            Fix total = Fix.Zero;
            foreach (GoodUse good in goods) total += good.Share * (priceOf(good.Good) - Fix.One);
            return total;
        }

        /// <summary>What all companies buy of each good in a year at normal prices, apart from what makers of goods need.</summary>
        public Money[] GoodsBought(int goods)
        {
            var bought = new Money[goods];
            foreach (Company c in _companies)
            {
                Money materials = c.StartRevenue * (c.SeenTrend / _macro.PriceLevel * c.Settings.Materials * c.Settings.OtherBusiness);
                foreach (GoodUse use in c.Settings.Uses) bought[use.Good] += materials * use.Share;
            }
            return bought;
        }

        /// <summary>The profit on each dollar of sales that comes from goods prices away from normal.</summary>
        private static Fix FromGoods(CompanySettings s, Fix buys, Fix sells, out Fix sales, out Fix materials)
        {
            materials = s.Materials * buys * AtMarketPrice;
            sales = sells * AtMarketPrice + materials * PassedOn * s.OtherBusiness;
            return sales - materials;
        }

        private static Fix Average(Fix sum, int days) => days == 0 ? Fix.Zero : Fix.FromRaw(sum.Raw / days);

        private void Open(CompanySettings start, ActorId actor, GameDate today, int index)
        {
            Fix size = _macro.Size;
            var c = new Company
            {
                Settings = start,
                Actor = actor,
                Account = _ledger.Open(actor, AccountKind.Cash),
                Shares = start.Shares,
                TrueGap = start.MarginGap,
                SeenGap = start.MarginGap,
                TrueGrowth = start.ExtraGrowth,
                SeenGrowth = start.ExtraGrowth,
                StartRevenue = start.Revenue * size,
                WorkingCapital = start.WorkingCapital * size,
                Property = start.Property * size,
                Debt = start.Debt * size,
                DebtRate = _macro.Yield10Year + _macro.CreditSpread,
            };
            _ledger.Transfer(_outside, c.Account, start.Cash * size);
            _companies.Add(c);

            // The last four quarters, worked back from today, so that every company starts with a record.
            Fix growth = _macro.PotentialGrowth + _macro.PublicInflation + c.SeenGrowth;
            var quarter = new GameDate[4];
            quarter[3] = GameDate.Of(today.Year, (today.Quarter - 1) * 3 + 1, 1).AddDays(-1);
            for (int i = 2; i >= 0; i--) quarter[i] = GameDate.Of(quarter[i + 1].Year, (quarter[i + 1].Quarter - 1) * 3 + 1, 1).AddDays(-1);
            Money cash = _ledger.Get(c.Account).Balance;
            for (int i = 0; i < 4; i++)
            {
                Fix trend = Fix.Max(Fix.Ratio(1, 2), Fix.One - growth * Fix.Ratio(7 - 2 * i, 8));
                Statement past = Work(c, trend, c.SeenGap, Fix.Zero, Fix.Zero, Fix.Zero, out _);
                past.Year = quarter[i].Year;
                past.Quarter = quarter[i].Quarter;
                past.Published = PublicationDay(quarter[i].AddDays(1), index);
                past.ExpectedRevenue = past.Revenue;
                past.ExpectedProfit = past.Profit;
                past.Invested = past.Depreciation;
                past.Cash = cash;
                past.WorkingCapital = c.WorkingCapital;
                past.Property = c.Property;
                past.Debt = c.Debt;
                past.Equity = past.Assets - past.Debt;
                past.Shares = c.Shares;
                c.Statements.Add(past);
            }

            c.Rating = RatingMath.For(RatingPoints(c));
            c.DebtRate = RateFor(c);

            // A brand-new game starts just before the last quarter's results would normally be out, so they already are.
            c.Statements[3].Published = Earlier(c.Statements[3].Published, today);
            c.NextReport = PublicationDay(NextQuarter(today), index);
            c.LastDividend = today;
            c.NextDividend = c.NextReport.AddDays(DaysFromReportToDividend).NextWorkday();
            c.Dividend = WantedDividend(c);

            c.Value = 1;
            long raw = ValueNow(c, today);
            long price = Math.Max(100, start.Price * size.Raw / Fix.Scale);
            c.StartFactor = Fix.Ratio(price, Math.Max(1, raw));
            c.Value = price;
        }

        private static GameDate Earlier(GameDate a, GameDate b) => a < b ? a : b;

        private static GameDate NextQuarter(GameDate today) =>
            today.Quarter == 4 ? GameDate.Of(today.Year + 1, 1, 1) : GameDate.Of(today.Year, today.Quarter * 3 + 1, 1);

        /// <summary>Results come out over weeks three to six of the next quarter, a few companies a day.</summary>
        private static GameDate PublicationDay(GameDate quarterStart, int index) => quarterStart.AddDays(14 + index * 7 % 29).NextWorkday();

        /// <summary>The next day with results, also between two quarters.</summary>
        public GameDate NextResultsDay(int company, GameDate today)
        {
            Company c = _companies[company];
            return c.Waiting != null || c.NextReport > today ? c.NextReport : PublicationDay(NextQuarter(today), company);
        }

        // ---- Each day --------------------------------------------------------------------------------------

        /// <summary>Early every morning. Closes the books when a quarter has ended and publishes results that are due.</summary>
        public void StepDay(GameDate today, List<CompanyNews> news)
        {
            MoveMoods(Overnight);
            bool newQuarter = today.Day == 1 && (today.Month - 1) % 3 == 0;
            for (int i = 0; i < _companies.Count; i++)
            {
                Company c = _companies[i];
                if (newQuarter && !IsClosed(c, today.AddDays(-1))) CloseQuarter(c, today.AddDays(-1), i);
                MoveCompany(c);
                MoveFeelings(c, Overnight);
                if (_rng.Chance(StoryChance)) TellStory(c, i, news);
                if (c.Settings.Hype > Fix.Zero && !today.IsWeekend) MoveCraze(c, i, news);
                if (c.Waiting != null && today >= c.NextReport) Publish(c, i, today, news);
                c.Value = ValueNow(c, today);
            }
        }

        /// <summary>True on the day a market opens at the start of a quarter, because its made-up past includes the quarter before.</summary>
        private static bool IsClosed(Company c, GameDate lastDay)
        {
            Statement newest = c.Statements[c.Statements.Count - 1];
            return newest.Year == lastDay.Year && newest.Quarter == lastDay.Quarter;
        }

        private Fix Daily(Fix yearly) => _rng.NextNormal() * yearly / RootDays;

        private static Fix PerDay(Fix yearly) => Fix.FromRaw(yearly.Raw / DaysInYear);

        private void MoveMoods(Fix part)
        {
            // Now and then a day is far bigger than usual, as in real markets.
            Fix swing = _rng.Chance(Fix.Ratio(1, 90)) ? MarketSwing * Fix.FromInt(3) : MarketSwing;
            Fix fade = MarketFade * (part * part);
            _marketMood += Daily(swing * part) - PerDay(_marketMood * fade);
            for (int i = 0; i < _sectorMoods.Length; i++) _sectorMoods[i] += Daily(SectorSwing * part) - PerDay(_sectorMoods[i] * fade);
        }

        private void MoveCompany(Company c)
        {
            Fix risk = c.Settings.Risk;
            c.TrueTrend = MoveTrend(c.TrueTrend, _macro.PotentialGrowth + _macro.Inflation + c.TrueGrowth, Daily(HiddenTrendSwing * risk));
            c.TrueGap += Daily(HiddenMarginSwing * risk) - PerDay(c.TrueGap * MarginFade);
            c.TrueGrowth += Daily(GrowthSwing * risk) - PerDay(c.TrueGrowth * GrowthFade);

            c.SeenTrend = MoveTrend(c.SeenTrend, _macro.PotentialGrowth + _macro.LastPublished(MacroNewsKind.Inflation) + c.SeenGrowth, Fix.Zero);
            c.SeenGap -= PerDay(c.SeenGap * MarginFade);
            c.SeenGrowth -= PerDay(c.SeenGrowth * GrowthFade);
            c.Outlook -= PerDay(c.Outlook * OutlookFade);
            c.Mood -= PerDay(c.Mood * MoodFade);
        }

        /// <summary>
        /// Crazes come and go in a few shares. A climb can end any morning, and the higher it is the further it falls. The
        /// odds are set so that joining in is close to a fair bet: most crazes fizzle, and a few multiply the price.
        /// </summary>
        private void MoveCraze(Company c, int index, List<CompanyNews> news)
        {
            if (!c.IsHot)
            {
                c.Heat = Fix.Max(ColdestHeat, c.Heat - c.Settings.Hype * JumpWorth * Fix.Ratio(1, TradingDaysInYear));
                if (!_rng.Chance(c.Settings.Hype * Fix.Ratio(1, TradingDaysInYear))) return;
                Fix jump = Fix.Ratio(10 + _rng.NextBelow(21), 100);
                c.Heat += jump;
                c.HeatSpeed = Fix.Ratio(15 + _rng.NextBelow(46), 1000);
                news.Add(new CompanyNews(index, CompanyNewsKind.CrazeBegan, FixMath.Exp(jump) - Fix.One));
                return;
            }
            Fix climb = FixMath.Exp(c.HeatSpeed) - Fix.One;
            Fix fall = Fix.One - FixMath.Exp(-((c.Heat - ColdestHeat) * NormalBurst));
            if (c.Heat < HottestHeat && !_rng.Chance(Fix.Min(Half, climb / (climb + fall) * CrazeOdds)))
            {
                c.Heat += c.HeatSpeed * ShareOfRunAtNight;
                return;
            }
            Fix lost = (c.Heat - ColdestHeat) * Fix.Ratio(45 + _rng.NextBelow(31), 100);
            c.Heat -= lost;
            c.HeatSpeed = Fix.Zero;
            news.Add(new CompanyNews(index, CompanyNewsKind.CrazeEnded, FixMath.Exp(-lost) - Fix.One));
        }

        private void MoveFeelings(Company c, Fix part)
        {
            Fix risk = c.Settings.Risk * part;
            if (c.IsHot) risk *= HotSwing;
            c.Outlook += Daily(OutlookSwing * risk);
            c.Mood += Daily(MoodSwing * risk);
        }

        /// <summary>News and feelings also move while the market is open, a little each hour.</summary>
        public void StepHour(GameDate today)
        {
            MoveMoods(EachHour);
            foreach (Company c in _companies)
            {
                MoveFeelings(c, EachHour);
                if (c.IsHot) c.Heat += c.HeatSpeed * ShareOfRunPerHour;
                c.Value = ValueNow(c, today);
            }
        }

        private static Fix MoveTrend(Fix trend, Fix yearlyGrowth, Fix swing) =>
            Fix.Clamp(trend * (Fix.One + PerDay(yearlyGrowth) + swing), SmallestTrend, LargestTrend);

        private void TellStory(Company c, int index, List<CompanyNews> news)
        {
            // Everyone hears it at once, so it moves what is true and what is known by the same amount.
            Fix size = _rng.NextNormal() * Fix.Ratio(45, 1000) * c.Settings.Risk;
            if (size > -Fix.Ratio(1, 100) && size < Fix.Ratio(1, 100)) return;
            var kind = (CompanyNewsKind)(2 + _rng.NextBelow(5));
            switch (kind)
            {
                case CompanyNewsKind.NewProduct:
                    c.TrueGrowth += size * Fix.Ratio(1, 7);
                    c.SeenGrowth += size * Fix.Ratio(1, 7);
                    break;
                case CompanyNewsKind.BigCustomer:
                    c.TrueTrend *= Fix.One + size;
                    c.SeenTrend *= Fix.One + size;
                    break;
                case CompanyNewsKind.CostsChange:
                    c.TrueGap += size * Half * c.Settings.NormalMargin;
                    c.SeenGap += size * Half * c.Settings.NormalMargin;
                    c.Outlook += size * Half;
                    break;
                default:
                    c.Outlook += size;
                    break;
            }
            news.Add(new CompanyNews(index, kind, size));
        }

        // ---- What a share looks worth ----------------------------------------------------------------------

        /// <summary>
        /// Normal yearly profit divided by the return people want less the growth they expect, then moved by outlook
        /// and mood. Uses only what the public knows.
        /// </summary>
        private long ValueNow(Company c, GameDate today)
        {
            CompanySettings s = c.Settings;
            Fix wanted = _macro.Yield10Year + s.Beta * (_settings.SharePremium + _macro.CreditSpread - _macro.NormalCreditSpread);
            Fix spread = Fix.Clamp(wanted - _macro.PotentialGrowth - _macro.PublicInflation, NarrowestSpread, WidestSpread);

            Money revenue = c.StartRevenue * c.SeenTrend;
            Fix lasting = spread / (spread + MarginFade);
            Fix passing = s.Cyclicality * _macro.PublicGap * lasting * Fix.FromInt(2);
            Fix goods = FromGoods(s, c.BuysAt, c.SellsAt, out _, out _) * (spread / (spread + GoodsFade)) * Fix.FromInt(2);
            Money profit = revenue * ((Fix.One + passing) * (s.NormalMargin + c.SeenGap * lasting + goods));
            Money afterTax = (profit - c.Debt * c.DebtRate + SeenCash(c) * (_macro.BaseRate * CashYield)) * (Fix.One - _profitTax());
            afterTax = Money.Max(afterTax, revenue * SmallestEarnings);

            Fix growth = FixMath.Exp(Fix.Clamp(c.SeenGrowth / GrowthFade, -Fix.One, Fix.FromInt(2)));
            Fix feeling = FixMath.Exp(Fix.Clamp(c.Outlook + c.Mood + _sectorMoods[(int)s.Sector] + s.Beta * _marketMood, -Fix.FromInt(2), Fix.FromInt(2)));
            feeling *= FixMath.Exp(c.Heat);
            long perShare = Statement.PerShare(afterTax, c.Shares);
            long value = WideMath.MulDiv(perShare, Fix.Scale, spread.Raw);
            value = WideMath.MulDiv(value, (growth * feeling).Raw, Fix.Scale);
            value = WideMath.MulDiv(value, c.StartFactor.Raw, Fix.Scale);

            // The next dividend belongs to today's holders a little more each day, and leaves the price when it is paid.
            long period = Math.Max(1, c.NextDividend.DayNumber - c.LastDividend.DayNumber);
            long built = Math.Max(0, Math.Min(period, today.DayNumber - c.LastDividend.DayNumber));
            return Math.Max(1, value + c.Dividend * built / period);
        }

        private static Money SeenCash(Company c) => c.Statements[c.Statements.Count - 1].Cash;

        // ---- Accounts --------------------------------------------------------------------------------------

        /// <summary>One quarter's sales and costs. Wages, research and wear cost the same in good and bad times.</summary>
        private Statement Work(Company c, Fix trend, Fix gap, Fix outputGap, Fix buys, Fix sells, out Money taxLossesLeft)
        {
            CompanySettings s = c.Settings;
            Money normal = c.StartRevenue * (trend * Quarter);
            Fix sales = Fix.Max(Fix.Ratio(1, 5), Fix.One + s.Cyclicality * outputGap);
            Money revenue = normal * sales;
            Money extra = -(normal * gap);
            Fix flexible = s.Materials + s.Wages + s.Selling;
            Money extraMaterials = extra * (s.Materials / flexible), extraWages = extra * (s.Wages / flexible);
            FromGoods(s, buys, sells, out Fix dearerSales, out Fix dearerMaterials);
            var result = new Statement
            {
                Revenue = revenue + revenue * dearerSales,
                Materials = Money.Max(Money.Zero, revenue * (s.Materials + dearerMaterials) + extraMaterials),
                Wages = Money.Max(Money.Zero, normal * s.Wages + extraWages),
                Research = normal * s.Research,
                Selling = Money.Max(Money.Zero, revenue * s.Selling + extra - extraMaterials - extraWages),
                Depreciation = normal * s.Depreciation,
                Interest = c.Debt * (c.DebtRate * Quarter) - _ledger.Get(c.Account).Balance * (_macro.BaseRate * CashYield * Quarter),
            };
            Money before = result.BeforeTax;
            Money used = Money.Max(Money.Zero, Money.Min(before, c.TaxLosses));
            result.Tax = Money.Max(Money.Zero, before - used) * _profitTax();
            taxLossesLeft = c.TaxLosses - used + Money.Max(Money.Zero, -before);
            return result;
        }

        private void CloseQuarter(Company c, GameDate lastDay, int index)
        {
            // Analysts write down what they expect before the books close.
            Fix buys = Average(c.BuysSum, c.PriceDays), sells = Average(c.SellsSum, c.PriceDays);
            c.BuysSum = c.SellsSum = Fix.Zero;
            c.PriceDays = 0;
            Statement expected = Work(c, c.SeenTrend, c.SeenGap, _macro.PublicGap, buys, sells, out _);
            Statement q = Work(c, c.TrueTrend, c.TrueGap, _macro.OutputGap, buys, sells, out Money lossesLeft);
            c.TaxLosses = lossesLeft;
            q.Year = lastDay.Year;
            q.Quarter = lastDay.Quarter;
            q.ExpectedRevenue = expected.Revenue;
            q.ExpectedProfit = expected.Profit;

            CompanySettings s = c.Settings;
            Money revenue = c.StartRevenue * c.TrueTrend;
            Money wantedCapital = revenue * Share(s.WorkingCapital, s.Revenue);
            q.AddedWorkingCapital = (wantedCapital - c.WorkingCapital) * Quarter;
            Money wantedProperty = revenue * Share(s.Property, s.Revenue);
            q.Invested = Money.Max(q.Depreciation * Half, q.Depreciation + (wantedProperty - c.Property) * Quarter);
            c.WorkingCapital += q.AddedWorkingCapital;
            c.Property += q.Invested - q.Depreciation;

            // Debt follows the size of the business, plus whatever keeps a few weeks of cash in the bank.
            Money cash = _ledger.Get(c.Account).Balance;
            Money borrow = (revenue * Share(s.Debt, s.Revenue) - c.Debt) * Quarter;
            borrow = Money.Max(borrow, -c.Debt);
            Money lowest = Money.Min(revenue * Fix.Ratio(3, 100), revenue * Share(s.Cash, s.Revenue) * Half);
            Money after = cash + q.FreeCash + borrow;
            if (after < lowest) borrow += lowest - after;
            q.Borrowed = borrow;
            c.Debt += borrow;
            c.DebtRate += (RateFor(c) - c.DebtRate) * Fix.Ratio(5, 100);

            // Tax goes to the government. Everything else is with people and firms outside the listed companies.
            Money change = q.FreeCash + borrow;
            if (change + q.Tax > Money.Zero) _ledger.Transfer(_outside, c.Account, change + q.Tax);
            if (q.Tax > Money.Zero) _ledger.Transfer(c.Account, _government, q.Tax);
            if (change + q.Tax < Money.Zero) _ledger.Transfer(c.Account, _outside, -(change + q.Tax));

            q.Dividends = c.DividendsThisQuarter;
            q.Buybacks = c.BuybacksThisQuarter;
            c.DividendsThisQuarter = c.BuybacksThisQuarter = Money.Zero;
            q.Cash = _ledger.Get(c.Account).Balance;
            q.WorkingCapital = c.WorkingCapital;
            q.Property = c.Property;
            q.Debt = c.Debt;
            q.Shares = c.Shares;
            q.Equity = q.Assets - q.Debt;
            c.Waiting = q;
            c.NextReport = PublicationDay(lastDay.AddDays(1), index);
        }

        /// <summary>What new long-term debt costs this company today.</summary>
        public Fix RateFor(Company c) => _macro.Yield10Year + RatingMath.SpreadOf(c.Rating) * SpreadLevel;

        /// <summary>What lenders want above government bonds now, compared with normal times.</summary>
        public Fix SpreadLevel => _macro.CreditSpread / _macro.NormalCreditSpread;

        private static int RatingPoints(Company c)
        {
            Money profit = Money.Zero, wear = Money.Zero;
            for (int i = Math.Max(0, c.Statements.Count - 4); i < c.Statements.Count; i++)
            {
                profit += c.Statements[i].OperatingProfit;
                wear += c.Statements[i].Depreciation;
            }
            Statement newest = c.Statements[c.Statements.Count - 1];
            return RatingMath.Points(profit, wear, c.YearRevenue(), newest.Debt, newest.Cash, c.DebtRate);
        }

        private static void Rate(Company c, int index, List<CompanyNews> news)
        {
            CreditRating before = c.Rating;
            c.Rating = RatingMath.Next(before, RatingPoints(c));
            if (c.Rating != before) news.Add(new CompanyNews(index, CompanyNewsKind.Rating, Fix.FromInt(before - c.Rating)));
        }

        /// <summary>Lenders give up part of what a company that cannot pay owes them, and it carries on. Full company bankruptcy comes later.</summary>
        public void AgreeOnLess(int company, Fix cleared)
        {
            Company c = _companies[company];
            c.Debt -= c.Debt * cleared;
            c.Rating = CreditRating.CCC;
            c.DebtRate = RateFor(c);
        }

        private static Fix Share(Money part, Money whole) => Fix.Ratio(part.Cents, whole.Cents);

        private void Publish(Company c, int index, GameDate today, List<CompanyNews> news)
        {
            Statement q = c.Waiting!;
            c.Waiting = null;
            q.Published = today;
            c.Statements.Add(q);
            if (c.Statements.Count > Company.StatementsKept) c.Statements.RemoveAt(0);
            c.SeenTrend = c.TrueTrend;
            c.SeenGap = c.TrueGap;
            c.SeenGrowth = c.TrueGrowth;
            Money room = Money.Max(q.ExpectedProfit, q.ExpectedRevenue * Fix.Ratio(2, 100));
            Fix surprise = Fix.Clamp(Share(q.Profit - q.ExpectedProfit, room), -Fix.FromInt(9), Fix.FromInt(9));
            news.Add(new CompanyNews(index, CompanyNewsKind.Results, surprise));

            Rate(c, index, news);

            // The dividend moves a quarter of the way to what profit supports. Small changes are not worth announcing.
            long before = c.Dividend;
            long wanted = q.Cash > Money.Zero ? WantedDividend(c) : 0;
            long moved = before + (wanted - before) / 4;
            if (Math.Abs(moved - before) * 50 >= Math.Max(1, before) || moved == 0) c.Dividend = moved;
            if (before > 0 && Math.Abs(c.Dividend - before) * 10 >= before)
                news.Add(new CompanyNews(index, CompanyNewsKind.Dividend, Fix.Ratio(c.Dividend - before, before)));
            c.NextDividend = today.AddDays(DaysFromReportToDividend).NextWorkday();

            // Cash beyond what the business needs buys back shares, spread over the coming quarter.
            Money revenue = c.StartRevenue * c.SeenTrend;
            Money needed = revenue * Share(c.Settings.Cash, c.Settings.Revenue) + DividendCost(c);
            Money spare = q.Cash - needed;
            c.BuybackBudget = spare > Money.Zero && q.Profit > Money.Zero ? Money.Min(spare, revenue * Fix.Ratio(1, 5)) : Money.Zero;
        }

        private long WantedDividend(Company c)
        {
            Money year = c.YearProfit();
            if (year <= Money.Zero) return 0;
            return Statement.PerShare(year * (c.Settings.Payout * Quarter), c.Shares);
        }

        private static Money DividendCost(Company c) => Money.FromCents(WideMath.MulDiv(c.Shares, c.Dividend, 100));

        // ---- What the market tells the companies -----------------------------------------------------------

        public void RecordDividend(int company, Money paid, GameDate today)
        {
            Company c = _companies[company];
            c.DividendsThisQuarter += paid;
            c.LastDividend = today;
            c.NextDividend = c.NextDividend.AddDays(91).NextWorkday();

            // Today's value still counted the money that has just left. Buyers this morning do not get it.
            c.Value = ValueNow(c, today);
        }

        /// <summary>Shares a company buys back stop existing.</summary>
        public void RecordBuyback(int company, long shares, Money paid)
        {
            Company c = _companies[company];
            c.Shares -= shares;
            c.BuybacksThisQuarter += paid;
            c.BuybackBudget = Money.Max(Money.Zero, c.BuybackBudget - paid);
        }

        public void RecordSplit(int company, int parts)
        {
            Company c = _companies[company];
            c.Shares = checked(c.Shares * parts);
            c.Dividend /= parts;
            c.Value = Math.Max(1, c.Value / parts);
            foreach (Statement statement in c.Statements) statement.Shares *= parts;
            if (c.Waiting != null) c.Waiting.Shares *= parts;
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            _marketMood = s.Value("market_mood", _marketMood);
            for (int i = 0; i < _sectorMoods.Length; i++) _sectorMoods[i] = s.Value("sector_mood_" + i, _sectorMoods[i]);
            s.List("companies", _companies, (x, company) =>
            {
                // Saved by ID, so a later version of the era pack can change the order.
                string id = x.Value("id", company == null ? "" : company.Settings.Id);
                company ??= new Company { Settings = _settings.Companies.Find(item => item.Id == id) ?? throw new ArgumentException("This save has a company called \"" + id + "\", which this version of the game does not have.") };
                company.Sync(x);
                if (company.Rating == 0) company.Rating = RatingMath.For(RatingPoints(company));
                return company;
            });
        }
    }
}
