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
    public sealed partial class CompanyEngine
    {
        public const int ResultsHour = 7;
        private const int DaysInYear = 365;
        private const int DaysFromReportToDividend = 21;
        private const int TradingDaysInYear = 260;

        // Yearly swings before a company's own risk is counted. Daily ones divide by the square root of 365.
        private static readonly Fix StrayCash = Fix.Ratio(3, 2);
        private static readonly Fix HiddenTrendSwing = Fix.Ratio(35, 1000);
        private static readonly Fix HiddenMarginSwing = Fix.Ratio(12, 1000);
        private static readonly Fix GrowthSwing = Fix.Ratio(8, 1000);
        private static readonly Fix OutlookSwing = Fix.Ratio(10, 100);
        private static readonly Fix MoodSwing = Fix.Ratio(14, 100);
        private static readonly Fix FromMoreRisk = Fix.Ratio(40, 100);
        private static readonly Fix SectorSwing = Fix.Ratio(7, 100);
        private static readonly Fix MarketSwing = Fix.Ratio(11, 100);

        // Quiet weeks and wild ones: how much livelier the whole market is, as a power of e.
        private static readonly Fix WeatherStays = Fix.Ratio(90, 100), WeatherSwing = Fix.Ratio(19, 100), AverageWeather = Fix.Ratio(19, 100), MostMarketStir = Fix.Ratio(18, 10);

        // One share in eleven swings two and a half to six times as far each day. The others make up for part of that.
        private static readonly Fix StirChance = Fix.Ratio(1, 11), LeastStir = Fix.Ratio(25, 10), MostStir = Fix.FromInt(6), AfterTheBell = Fix.Ratio(25, 10), WildestBurst = Fix.FromInt(8), BurstLean = Fix.Ratio(115, 100), StirStays = Fix.Ratio(35, 100), OrdinaryDay = Fix.Ratio(82, 100);

        // How much of each gap closes in a year.
        private static readonly Fix GrowthFade = Fix.Ratio(15, 100);
        private static readonly Fix MarginFade = Fix.Ratio(25, 100);
        private static readonly Fix OutlookFade = Fix.Ratio(7, 100);
        private static readonly Fix MoodFade = Fix.Ratio(4, 10);

        /// <summary>The part of what is left of a pull that happens in a day, before the hours are counted, which add up to 0.6.</summary>
        private static readonly Fix PullSpeed = Fix.Ratio(20, 100);
        private static readonly Fix WildestPull = Fix.FromInt(3);
        private static readonly Fix MarketFade = Fix.Ratio(9, 10);
        private static readonly Fix FarFromCalm = Fix.Ratio(10, 100);

        private static readonly Fix RootDays = Fix.FromRaw(19_104_973_174); // The square root of 365.
        private static readonly Fix Quarter = Fix.Ratio(1, 4);

        // Squared, one night and eight trading hours add up to one whole day.
        private static readonly Fix NarrowestSpread = Fix.Ratio(2, 100);
        private static readonly Fix WidestSpread = Fix.Ratio(20, 100);
        private static readonly Fix SmallestTrend = Fix.Ratio(1, 1000);
        private static readonly Fix LargestTrend = Fix.FromInt(100_000);

        /// <summary>A company that sells more than this share of the economy's yearly output runs out of new customers. The largest real ones sell about 2.5%.</summary>
        private static readonly Fix CrowdedShare = Fix.Ratio(3, 100);
        private static readonly Fix WorstCrowding = Fix.Ratio(10, 100);
        /// <summary>The part of all debt that is paid back and borrowed anew each day, at the day's rate. In a quarter it comes to a twentieth.</summary>
        private static readonly Fix NewDebtPerDay = Fix.Ratio(56, 100_000);

        private static readonly Fix SmallestEarnings = Fix.Ratio(5, 1000);

        /// <summary>The most of itself a company buys back in one quarter.</summary>
        private static readonly Fix MostBoughtBack = Fix.Ratio(3, 100);
        private static readonly Fix Half = Fix.Ratio(1, 2);

        /// <summary>A quarter for the swings themselves, and for the lean of a burst its square, over the four quarters of an hour it lasts at most.</summary>
        private static readonly Fix InABurst = Quarter * (Fix.One + BurstLean * BurstLean * Fix.FromInt(4));
        private static readonly Fix ShareOfRunAtNight = Fix.Ratio(4, 10);
        private static readonly Fix NormalBurst = Fix.Ratio(60, 100);

        /// <summary>Between crazes interest leaks away, a little faster than the first jumps bring it in, so waiting for one is no free gift.</summary>
        private static readonly Fix JumpWorth = Fix.Ratio(30, 100);
        private static readonly Fix ColdestHeat = -Half;

        /// <summary>One would make each morning of a craze a fair bet. More than that, or owning all of these shares at once would pay too reliably.</summary>
        private static readonly Fix CrazeOdds = Fix.Ratio(120, 100);
        private static readonly Fix HotSwing = Fix.Ratio(16, 10);
        private static readonly Fix HottestHeat = Fix.Ratio(22, 10);

        /// <summary>A crowd can lift a small company tenfold, but not one that is already worth a good part of what the economy makes in a year.</summary>
        private static readonly Fix TooBigToLift = Fix.Ratio(15, 100), LeastLift = Fix.Ratio(10, 100);
        private static readonly Fix CashYield = Fix.Ratio(8, 10);

        /// <summary>Half of all goods are bought and sold at prices agreed long before, so only the rest follows the market.</summary>
        private static readonly Fix AtMarketPrice = Half;

        /// <summary>Companies pass this much of a rise in costs on to their customers.</summary>
        private static readonly Fix PassedOn = Half;

        /// <summary>How fast analysts expect goods prices to return to normal.</summary>
        private static readonly Fix GoodsFade = Fix.Ratio(7, 10);

        private const long SmallCompany = 2_000_000_000;

        /// <summary>How often a large company suffers something that costs years of earnings.</summary>
        private static readonly Fix DisasterChance = Fix.Ratio(12, 1000 * DaysInYear);
        private static readonly string[] Disasters =
        {
            "must pay {0} after a court ruling", "must pay {0} for a project that failed", "admits that losses of {0} were hidden in its books", "must pay {0} for breaking the law", "",
        };

        // For companies with the ratings CCC, CC and C: how much of the price is left, and how often lenders lose patience when it reports.
        private static readonly Fix[] Weakened = { Fix.Ratio(66, 100), Fix.Ratio(35, 100), Fix.Ratio(17, 100), Fix.Ratio(8, 100) };
        private static readonly Fix[] LastReport = { Fix.Ratio(12, 100), Fix.Ratio(30, 100), Fix.Ratio(55, 100) };

        private readonly CompaniesSettings _settings;
        private readonly LedgerBook _ledger;
        private readonly MacroEngine _macro;
        private readonly AccountId _outside;
        private readonly AccountId _government;
        private readonly Func<Fix> _profitTax;
        private readonly Rng _rng;
        private readonly Func<string, ActorId> _register;
        private readonly List<Company> _companies = new List<Company>();
        private readonly List<Company> _gone = new List<Company>();
        private readonly List<Company?> _byListing = new List<Company?>();
        private int _joined;
        private readonly Fix[] _sectorMoods = new Fix[12];
        private Fix _marketMood;
        private Fix _weather;
        private Fix _marketStir = Fix.One;

        /// <param name="profitTax">Today's tax rate on company profit.</param>
        /// <param name="register">Adds someone to the list of everyone who can act.</param>
        /// <summary>Creates every company at today's size of the economy, so a market can also open in an older game.</summary>
        public CompanyEngine(CompaniesSettings settings, Rng rng, Rng stories, LedgerBook ledger, MacroEngine macro, AccountId outside, AccountId government,
            Func<Fix> profitTax, Func<string, ActorId> register, GameDate today)
        {
            _profitTax = profitTax;
            _settings = settings;
            _rng = rng;
            _stories = stories;
            _ledger = ledger;
            _macro = macro;
            _outside = outside;
            _government = government;
            _register = register;
            foreach (CompanySettings start in settings.Companies) Open(start, today);
        }

        /// <summary>How the whole market feels, where 0 is normal.</summary>
        public Fix MarketMood => _marketMood;

        /// <summary>Every company with shares on the exchange, in the order they joined.</summary>
        public IReadOnlyList<Company> Companies => _companies;

        /// <summary>Companies whose shares have ended.</summary>
        public IReadOnlyList<Company> Gone => _gone;

        /// <summary>The company at a place on the exchange, also when its shares have ended. Null for a fund or bond.</summary>
        public Company? At(int listing) => listing >= 0 && listing < _byListing.Count ? _byListing[listing] : null;

        /// <summary>A listed company by its ID, or null.</summary>
        public Company? Find(string id) => _companies.Find(item => item.Settings.Id == id);

        public Company? FindGone(string id) => _gone.Find(item => item.Settings.Id == id);

        /// <summary>Says where on the exchange a company's shares trade.</summary>
        public void Place(Company company, int listing)
        {
            company.Listing = listing;
            while (_byListing.Count <= listing) _byListing.Add(null);
            _byListing[listing] = company;
        }

        /// <summary>A new company, described in the money of the first year, starts its life among the listed ones.</summary>
        /// <param name="price">What the first buyers paid for a share.</param>
        /// <param name="worth">What analysts think it is worth on its first day.</param>
        public Company Join(CompanySettings settings, long price, long worth, long founder, GameDate today)
        {
            settings.Price = Math.Max(100, WideMath.MulDiv(price, Fix.Scale, _macro.Size.Raw));
            Company c = Open(settings, today);
            c.OwnSettings = true;
            c.Founder = founder;
            c.StartFactor = c.StartFactor * Fix.Ratio(worth, c.Value);
            c.Value = worth;
            return c;
        }

        /// <summary>Companies in the era that a game saved long ago does not have yet.</summary>
        public List<Company> OpenMissing(GameDate today)
        {
            var added = new List<Company>();
            foreach (CompanySettings start in _settings.Companies)
            {
                if (Find(start.Id) == null && !_gone.Exists(item => item.Settings.Id == start.Id)) added.Add(Open(start, today));
            }
            return added;
        }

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

        private Company Open(CompanySettings start, GameDate today)
        {
            Fix size = _macro.Size;
            ActorId actor = _register(start.Name);
            int index = _joined++;
            var c = new Company
            {
                Settings = start,
                Number = index,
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
            return c;
        }

        private static GameDate Earlier(GameDate a, GameDate b) => a < b ? a : b;

        private static GameDate NextQuarter(GameDate today) =>
            today.Quarter == 4 ? GameDate.Of(today.Year + 1, 1, 1) : GameDate.Of(today.Year, today.Quarter * 3 + 1, 1);

        /// <summary>Results come out over weeks three to six of the next quarter, a few companies a day.</summary>
        private static GameDate PublicationDay(GameDate quarterStart, int index) => quarterStart.AddDays(14 + index * 7 % 29).NextWorkday();

        /// <summary>The next day with results, also between two quarters.</summary>
        public GameDate NextResultsDay(Company c, GameDate today) =>
            c.Waiting != null || c.NextReport > today ? c.NextReport : PublicationDay(NextQuarter(today), c.Number);

        // ---- Each day --------------------------------------------------------------------------------------

        /// <summary>Early every morning. Closes the books when a quarter has ended and publishes results that are due.</summary>
        public void StepDay(GameDate today, List<CompanyNews> news)
        {
            if (!today.IsWeekend) WakeUp();
            MoveMoods(MarketHours.MorningMotion);
            StepStories(today, news);
            bool newQuarter = today.Day == 1 && (today.Month - 1) % 3 == 0;
            foreach (Company c in _companies)
            {
                if (c.State == CompanyState.BeingBought) c.Value = WorthUntilPaid(c, today);
                if (c.State != CompanyState.Listed) continue;
                if (newQuarter && !IsClosed(c, today.AddDays(-1))) CloseQuarter(c, today.AddDays(-1));
                MoveCompany(c);
                c.DebtRate += (RateFor(c) - c.DebtRate) * NewDebtPerDay;
                MoveFeelings(c, MarketHours.MorningMotion, Fix.One, Fix.Zero);
                if (!today.IsWeekend && _rng.Chance(DisasterChance)) Suffer(c, today, news);
                if (c.Settings.Hype > Fix.Zero && !today.IsWeekend) MoveCraze(c, news);
                if (c.Waiting != null && today >= c.NextReport && (!ReportsLate(c) || today > c.NextReport)) Publish(c, today, news);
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

        /// <summary>
        /// Every morning a few shares are on everybody's lips, for a reason or for none, and swing several times as far as on
        /// other days. The whole market has quiet weeks and wild ones too. Nobody can tell which way anything goes.
        /// </summary>
        private void WakeUp()
        {
            _weather = _weather * WeatherStays + _rng.NextNormal() * WeatherSwing;
            foreach (Company c in _companies)
            {
                if (c.State != CompanyState.Listed || !_rng.Chance(StirChance)) continue;
                Fix luck = Fix.Ratio(_rng.NextBelow(1_001), 1_000);
                Stir(c, LeastStir + (MostStir - LeastStir) * luck * luck);
            }
        }

        private static void Stir(Company c, Fix times) => c.Stir = Fix.Max(c.Stir, Fix.Min(MostStir, times));

        /// <summary>News about a company: many more people trade its shares until the evening after, and prices swing further.</summary>
        /// <param name="size">How large the news is, as a part of the price or of the profit.</param>
        public void Excite(Company c, Fix size) => Stir(c, LeastStir + Fix.Max(size, -size) * Fix.FromInt(10));

        /// <summary>News about the whole economy.</summary>
        public void ExciteAll() => _marketStir = MostMarketStir;

        /// <summary>After the closing bell people calm down again.</summary>
        public void CalmDown()
        {
            foreach (Company c in _companies) c.Stir = Fix.One + (c.Stir - Fix.One) * StirStays;
            _marketStir = Fix.One + (_marketStir - Fix.One) * StirStays;
        }

        /// <summary>How much livelier than usual the whole market is today. News in a wild week does not make it wilder still, or the index would fall by a tenth in a day every other year.</summary>
        public Fix Liveliness => Fix.Clamp(FixMath.Exp(_weather - AverageWeather) * _marketStir, Fix.Ratio(1, 2), Fix.Ratio(5, 2));

        private void MoveMoods(Fix part)
        {
            part *= Liveliness;
            // Now and then a day is far bigger than usual, as in real markets.
            Fix swing = _rng.Chance(Fix.Ratio(1, 90)) ? MarketSwing * Fix.FromInt(3) : MarketSwing;
            Fix fade = MarketFade * (part * part);
            // The further everybody's mood has run, up or down, the harder it comes back.
            Fix far = _marketMood / FarFromCalm;
            _marketMood += Daily(swing * part) - PerDay(_marketMood * fade * (Fix.One + far * far));
            for (int i = 0; i < _sectorMoods.Length; i++) _sectorMoods[i] += Daily(SectorSwing * part) - PerDay(_sectorMoods[i] * fade);
        }

        private void MoveCompany(Company c)
        {
            Fix risk = c.Settings.Risk, planned = PlanGrowth(c);
            c.TrueTrend = MoveTrend(c.TrueTrend, _macro.PotentialGrowth + _macro.Inflation + c.TrueGrowth + planned - Crowding(c.StartRevenue * c.TrueTrend), Daily(HiddenTrendSwing * risk));
            c.TrueGap += Daily(HiddenMarginSwing * risk) - PerDay(c.TrueGap * MarginFade);
            c.TrueGrowth += Daily(GrowthSwing * risk) - PerDay(c.TrueGrowth * GrowthFade);

            c.SeenTrend = MoveTrend(c.SeenTrend, _macro.PotentialGrowth + _macro.LastPublished(MacroNewsKind.Inflation) + c.SeenGrowth + planned - Crowding(c.StartRevenue * c.SeenTrend), Fix.Zero);
            c.SeenGap -= PerDay(c.SeenGap * MarginFade);
            c.SeenGrowth -= PerDay(c.SeenGrowth * GrowthFade);
            c.Outlook -= PerDay(c.Outlook * OutlookFade);
            c.Mood -= PerDay(c.Mood * MoodFade);
        }

        /// <summary>How much slower a giant grows each year. Without it, one lucky company in many decades outgrows the whole economy.</summary>
        private Fix Crowding(Money yearlySales) =>
            Fix.Clamp((Share(yearlySales, _macro.AnnualGdp) - CrowdedShare) * Fix.FromInt(3), Fix.Zero, WorstCrowding);

        /// <summary>The kind of thing that goes wrong in this line of business.</summary>
        private static string OwnDisaster(Sector sector)
        {
            switch (sector)
            {
                case Sector.Technology: case Sector.Communication: case Sector.Financials: return "must pay {0} after its customers' data was stolen";
                case Sector.ConsumerDiscretionary: case Sector.ConsumerStaples: case Sector.HealthCare: return "calls back a product that hurt people, which costs {0}";
                default: return "must pay {0} after an accident at one of its sites";
            }
        }

        /// <summary>
        /// An accident, a ruling or a fraud that costs from one to more than ten years of what the business earns. Most
        /// companies pay it off over many years. Those with much debt already may not live through it.
        /// </summary>
        private void Suffer(Company c, GameDate today, List<CompanyNews> news)
        {
            Fix years = FixMath.Exp(_rng.NextNormal() * Fix.Ratio(65, 100));
            string what = Disasters[(int)_rng.NextBelow(Disasters.Length)];
            Money earns = EarnsBeforeWear(c);
            if (IsSmall(c) || c.InCourt || c.Damage > Money.Zero || earns <= Money.Zero) return;
            long before = ValueNow(c, today);
            c.Damage = Money.FromCents((earns * Fix.Clamp(years * Fix.Ratio(45, 10), Fix.One, Fix.FromInt(14))).Cents / 10_000_000_00 * 10_000_000_00);

            if (what.Length == 0) what = OwnDisaster(c.Settings.Sector);

            // Raters do not wait for the next results.
            var now = RatingMath.For(RatingPoints(c));
            if (now > c.Rating) c.Rating = now < CreditRating.C ? now : CreditRating.C;
            c.Value = ValueNow(c, today);
            news.Add(new CompanyNews(c.Listing, CompanyNewsKind.Disaster, Fix.Ratio(c.Value, before) - Fix.One, c.Settings.Name + " " + string.Format(System.Globalization.CultureInfo.InvariantCulture, what, c.Damage.Said)));
        }

        /// <summary>The company had to pay for something that is not part of its usual business. It shows in the next results.</summary>
        public void Hurt(Company c, Money cost, string what, GameDate today, List<CompanyNews> news)
        {
            long before = ValueNow(c, today);
            c.Damage += cost;
            c.Value = ValueNow(c, today);
            news.Add(new CompanyNews(c.Listing, CompanyNewsKind.Disaster, before <= 0 ? Fix.Zero : Fix.Ratio(c.Value, before) - Fix.One, c.Settings.Name + " " + what));
        }

        /// <summary>How fast a craze lifts the price today, in a day. It slows down in a giant.</summary>
        private Fix SpeedOf(Company c) =>
            c.HeatSpeed * Fix.Clamp(Fix.One - Share(Money.FromCents(WideMath.MulDiv(c.Shares, c.Value, 100)), _macro.AnnualGdp) / TooBigToLift, LeastLift, Fix.One);

        /// <summary>
        /// Crazes come and go in a few shares. A climb can end any morning, and the higher it is the further it falls. The
        /// odds are set so that joining in is close to a fair bet: most crazes fizzle, and a few multiply the price.
        /// </summary>
        private void MoveCraze(Company c, List<CompanyNews> news)
        {
            if (!c.IsHot)
            {
                c.Heat = Fix.Max(ColdestHeat, c.Heat - c.Settings.Hype * JumpWorth * Fix.Ratio(1, TradingDaysInYear));
                if (!_rng.Chance(c.Settings.Hype * Fix.Ratio(1, TradingDaysInYear))) return;
                Fix jump = Fix.Ratio(10 + _rng.NextBelow(21), 100);
                c.Heat += jump;
                c.HeatSpeed = Fix.Ratio(15 + _rng.NextBelow(46), 1000);
                news.Add(new CompanyNews(c.Listing, CompanyNewsKind.CrazeBegan, FixMath.Exp(jump) - Fix.One, CrazeText(c, true)));
                return;
            }
            Fix speed = SpeedOf(c), climb = FixMath.Exp(speed) - Fix.One;
            Fix fall = Fix.One - FixMath.Exp(-((c.Heat - ColdestHeat) * NormalBurst));
            if (c.Heat < HottestHeat && !_rng.Chance(Fix.Min(Half, climb / (climb + fall) * CrazeOdds)))
            {
                c.Heat += speed * ShareOfRunAtNight;
                return;
            }
            Fix lost = (c.Heat - ColdestHeat) * Fix.Ratio(45 + _rng.NextBelow(31), 100);
            c.Heat -= lost;
            c.HeatSpeed = Fix.Zero;
            news.Add(new CompanyNews(c.Listing, CompanyNewsKind.CrazeEnded, FixMath.Exp(-lost) - Fix.One, CrazeText(c, false)));
        }

        private void MoveFeelings(Company c, Fix part, Fix stir, Fix lean)
        {
            Fix lively = part * stir * OrdinaryDay;
            if (c.IsHot) lively *= HotSwing;
            // Risk above the usual adds less than half as much. Feelings come back, so whoever evens out a mix of the wildest shares
            // every month is paid for their swings alone, without any skill.
            Fix risk = c.Settings.Risk;
            if (risk > Fix.One) risk = Fix.One + (risk - Fix.One) * FromMoreRisk;
            risk *= lively;
            c.Outlook += Daily(OutlookSwing * risk);
            // Half of what wide swings would add to the average price is taken out again. The other half goes as moods fade.
            // A burst that keeps leaning one way swings much wider than its minutes would on their own.
            Fix usual = MoodSwing * risk;
            c.Mood += Daily(usual) - PerDay(usual * usual) * (lean == Fix.Zero ? Quarter : InABurst);
            if (lean != Fix.Zero) c.Mood += usual / RootDays * FixMath.Sqrt(Fix.Max(lean, -lean)) * (lean > Fix.Zero ? BurstLean : -BurstLean);
        }

        /// <summary>About half of all companies wait for the closing bell before they say how the quarter went. The others do it early in the morning.</summary>
        public static bool ReportsLate(Company c) => c.Number % 2 == 1;

        /// <summary>After the closing bell: results of the companies that wait for it.</summary>
        public void StepEvening(GameDate today, List<CompanyNews> news)
        {
            foreach (Company c in _companies)
            {
                if (c.State != CompanyState.Listed || c.Waiting == null || today != c.NextReport || !ReportsLate(c)) continue;
                Publish(c, today, news);
                c.Value = ValueNow(c, today);
            }
        }

        /// <summary>What every company is worth after news that everybody has just heard.</summary>
        public void Revalue(GameDate today)
        {
            foreach (Company c in _companies)
            {
                if (c.State == CompanyState.Listed) c.Value = ValueNow(c, today);
            }
        }

        /// <summary>The whole market's feelings in some minutes of a stretch of trading.</summary>
        public void StepMoods(Fix motion)
        {
            if (motion > Fix.Zero) MoveMoods(motion);
        }

        /// <summary>One company's own news and feelings in some minutes of a stretch of trading.</summary>
        /// <param name="climb">The part of a craze's daily climb that happens now. Whoever follows a chart buys and sells at the same hours.</param>
        /// <param name="firstHour">True in the hour after the opening bell. What the night's news is worth is fought out then, one candle at a time, and nobody knows who wins.</param>
        /// <param name="burst">How lively this quarter of an hour is. A share that everybody talks about anyway hardly gets wilder.</param>
        /// <param name="lean">How much of a quarter of an hour passes, above zero if the burst leans to a rise and below for a fall.</param>
        public void StepCompany(Company c, Fix motion, Fix climb, GameDate today, bool firstHour, Fix burst, Fix lean)
        {
            if (c.State != CompanyState.Listed) return;
            if (c.Pull != Fix.Zero && climb > Fix.Zero)
            {
                Fix carried = c.Pull * (climb * PullSpeed);
                c.Pull -= carried;
                c.Mood += carried;
            }
            Fix stir = firstHour ? Fix.One + (c.Stir - Fix.One) * AfterTheBell : c.Stir;
            if (motion > Fix.Zero) MoveFeelings(c, motion, Fix.Min(stir * burst, Fix.Max(stir, WildestBurst)), lean);
            if (c.IsHot) c.Heat += SpeedOf(c) * climb;
            c.Value = ValueNow(c, today);
        }

        /// <summary>
        /// After the closing bell: people who read charts saw a setup that many of them know. Often enough of them act on
        /// it to carry the price their way for some weeks. Often enough they do not, and it goes a bit the other way.
        /// </summary>
        /// <param name="kind">How many of them know it: 0 for none, up to 3 for the best known.</param>
        /// <param name="side">1 if it speaks for a rise, -1 for a fall.</param>
        public void Follow(Company c, int kind, int side)
        {
            if (kind == 0 || c.State != CompanyState.Listed || c.IsHot) return;
            Fix size = _rng.NextBelow(100) < Followed ? Fix.Ratio(PullsPerMille[kind], 1000) : Fix.Ratio(-LetsDownPerMille[kind], 1000);
            c.Pull = size * Fix.Min(WildestPull, c.Settings.Risk) * Fix.FromInt(side);
        }

        private const int Followed = 60;

        // For each kind of setup, how far it carries a share of ordinary risk, and how far back it falls when it fails.
        private static readonly int[] PullsPerMille = { 0, 10, 16, 46 }, LetsDownPerMille = { 0, 9, 12, 27 };

        private static Fix MoveTrend(Fix trend, Fix yearlyGrowth, Fix swing) =>
            Fix.Clamp(trend * (Fix.One + PerDay(yearlyGrowth) + swing), SmallestTrend, LargestTrend);

        // ---- What a share looks worth ----------------------------------------------------------------------

        /// <summary>
        /// Normal yearly profit divided by the return people want less the growth they expect, then moved by outlook
        /// and mood. Uses only what the public knows.
        /// </summary>
        private long ValueNow(Company c, GameDate today)
        {
            if (c.InCourt) return c.CourtValue;
            CompanySettings s = c.Settings;
            Fix wanted = _macro.Yield10Year + s.Beta * (_settings.SharePremium + _macro.CreditSpread - _macro.NormalCreditSpread);
            Fix spread = Fix.Clamp(wanted - _macro.PotentialGrowth - _macro.PublicInflation, NarrowestSpread, WidestSpread);

            Money revenue = c.StartRevenue * c.SeenTrend;
            Fix lasting = spread / (spread + MarginFade);
            Fix passing = s.Cyclicality * _macro.PublicGap * lasting * Fix.FromInt(2);
            Fix goods = FromGoods(s, c.BuysAt, c.SellsAt, out _, out _) * (spread / (spread + GoodsFade)) * Fix.FromInt(2);
            Money profit = revenue * ((Fix.One + passing) * (s.NormalMargin + c.SeenGap * lasting + goods + PlanGap(c) * spread));
            Money afterTax = (profit - (SeenDebt(c, today) + c.Damage) * c.DebtRate - c.Emergency * c.EmergencyRate + SeenCash(c) * (_macro.BaseRate * CashYield)) * (Fix.One - _profitTax());
            afterTax = Money.Max(afterTax, revenue * SmallestEarnings);

            Fix growth = FixMath.Exp(Fix.Clamp(c.SeenGrowth / GrowthFade, -Fix.One, Fix.FromInt(2)));
            Fix feeling = FixMath.Exp(Fix.Clamp(c.Outlook + c.Mood + _sectorMoods[(int)s.Sector] + s.Beta * _marketMood, -Fix.FromInt(2), Fix.FromInt(2)));
            feeling *= FixMath.Exp(c.Heat + EventPush(c));
            if (c.Story != null) feeling *= c.Story.Factor;
            if (c.HasPlan) growth *= FixMath.Exp(PlanGrowth(c));
            if (c.Rating >= CreditRating.CCC) feeling *= Weakened[c.Rating - CreditRating.CCC];
            long perShare = Statement.PerShare(afterTax, c.Shares);
            long value = WideMath.MulDiv(perShare, Fix.Scale, spread.Raw);
            value = WideMath.MulDiv(value, (growth * feeling).Raw, Fix.Scale);
            value = WideMath.MulDiv(value, c.StartFactor.Raw, Fix.Scale);

            // The next dividend belongs to today's holders a little more each day, and leaves the price when it is paid.
            long period = Math.Max(1, c.NextDividend.DayNumber - c.LastDividend.DayNumber);
            long built = Math.Max(0, Math.Min(period, today.DayNumber - c.LastDividend.DayNumber));
            return Math.Max(1, WithBuyers(c, value) + c.Dividend * built / period);
        }

        /// <summary>
        /// The debt that investors know of. What was borrowed in a quarter that is not published yet is left out, because the
        /// cash it brought is not in <see cref="SeenCash"/> either, and a damage that it paid for still counts. Otherwise a price would
        /// jump on the day a quarter ends, without any news.
        /// </summary>
        private static Money SeenDebt(Company c, GameDate today) => Money.Max(Money.Zero, c.Debt - Unpublished(c, today));

        private static Money Unpublished(Company c, GameDate today) =>
            c.Waiting == null || (c.LastCase.DayNumber != 0 && today.DayNumber - c.LastCase.DayNumber < CautiousDays) ? Money.Zero : c.Waiting.Borrowed - c.Waiting.OneTime;

        private static Money SeenCash(Company c) => c.Statements[c.Statements.Count - 1].Cash + c.NewCash;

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
                Selling = Money.Max(Money.Zero, revenue * s.Selling + extra - extraMaterials - extraWages) + c.Leases * Quarter,
                Depreciation = normal * s.Depreciation,
                OneTime = c.Damage,
                Interest = c.Debt * (c.DebtRate * Quarter) + c.Emergency * (c.EmergencyRate * Quarter) - _ledger.Get(c.Account).Balance * (_macro.BaseRate * CashYield * Quarter),
            };
            AddPlan(c, normal, result);
            Money before = result.BeforeTax;
            Money used = Money.Max(Money.Zero, Money.Min(before, c.TaxLosses));
            result.Tax = Money.Max(Money.Zero, before - used) * _profitTax();
            taxLossesLeft = c.TaxLosses - used + Money.Max(Money.Zero, -before);
            return result;
        }

        private void CloseQuarter(Company c, GameDate lastDay)
        {
            // Analysts write down what they expect before the books close.
            Fix buys = Average(c.BuysSum, c.PriceDays), sells = Average(c.SellsSum, c.PriceDays);
            c.BuysSum = c.SellsSum = Fix.Zero;
            c.PriceDays = 0;
            Statement expected = Work(c, c.SeenTrend, c.SeenGap, _macro.PublicGap, buys, sells, out _);
            Statement q = Work(c, c.TrueTrend, c.TrueGap, _macro.OutputGap, buys, sells, out Money lossesLeft);
            c.TaxLosses = lossesLeft;
            c.Damage = Money.Zero;
            q.Year = lastDay.Year;
            q.Quarter = lastDay.Quarter;
            q.ExpectedRevenue = expected.Revenue;
            q.ExpectedProfit = expected.Profit;

            CompanySettings s = c.Settings;
            Money revenue = c.StartRevenue * c.TrueTrend;
            Money wantedCapital = revenue * Share(s.WorkingCapital, s.Revenue);
            q.AddedWorkingCapital = (wantedCapital - c.WorkingCapital) * Quarter;
            Money wantedProperty = Money.Max(Money.Zero, revenue * Share(s.Property, s.Revenue) - c.SoldProperty);
            q.Invested = Money.Max(q.Depreciation * Half, q.Depreciation + (wantedProperty - c.Property) * Quarter);
            c.WorkingCapital += q.AddedWorkingCapital;
            c.Property += q.Invested - q.Depreciation;

            // Debt follows the size of the business, plus whatever keeps a few weeks of cash in the bank.
            Money cash = _ledger.Get(c.Account).Balance;
            Money borrow = (revenue * WantedDebt(c) - c.Debt) * Quarter;
            borrow = Money.Max(borrow, -c.Debt);

            // Right after a bankruptcy nobody lends more than the business needs to go on.
            if (c.LastCase.DayNumber != 0 && lastDay.DayNumber - c.LastCase.DayNumber < CautiousDays) borrow = Money.Min(borrow, Money.Zero);
            Money lowest = Money.Min(revenue * Fix.Ratio(3, 100), revenue * Share(s.Cash, s.Revenue) * Half);
            Money back = PartDue(c, cash + q.FreeCash + borrow, revenue * Share(s.Cash, s.Revenue));
            Money after = cash + q.FreeCash + borrow - back;
            if (after < lowest) borrow += lowest - after;
            c.Debt += borrow;
            c.Emergency -= back;
            borrow -= back;
            q.Borrowed = borrow;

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
            q.Debt = c.AllDebt;
            q.Shares = c.Shares;
            q.Equity = q.Assets - q.Debt;
            c.Waiting = q;
            StartNextPlan(c, q.Profit);
            c.NextReport = PublicationDay(lastDay.AddDays(1), c.Number);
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
                profit += c.Statements[i].UsualProfit;
                wear += c.Statements[i].Depreciation;
            }
            Statement newest = c.Statements[c.Statements.Count - 1];
            return RatingMath.Points(profit, wear, c.YearRevenue(), newest.Debt + c.Damage, newest.Cash, c.DebtRate, LivesOffProperty(c) ? newest.Property : Money.Zero);
        }

        private static void Rate(Company c, List<CompanyNews> news)
        {
            CreditRating before = c.Rating;
            c.Rating = RatingMath.Next(before, RatingPoints(c));
            if (c.Rating != before) news.Add(new CompanyNews(c.Listing, CompanyNewsKind.Rating, Fix.FromInt(before - c.Rating)));
        }

        private static bool LivesOffProperty(Company c) => c.Settings.Sector == Sector.RealEstate || c.Settings.Sector == Sector.Utilities;

        /// <summary>
        /// For a game from before landlords and power companies were rated by what they own. They get the better rating and
        /// its rate at once, and their shares keep today's price, so nobody is given anything.
        /// </summary>
        public void RateAnew(GameDate today)
        {
            foreach (Company c in _companies)
            {
                if (!LivesOffProperty(c) || c.State != CompanyState.Listed || c.InCourt) continue;
                CreditRating rating = RatingMath.For(RatingPoints(c));
                if (rating >= c.Rating) continue;
                long before = ValueNow(c, today);
                c.Rating = rating;
                c.DebtRate = Fix.Min(c.DebtRate, RateFor(c));
                c.StartFactor *= Fix.Ratio(before, ValueNow(c, today));
            }
        }

        /// <summary>Worth less than $2 billion, in the money of the first year. Smaller companies can go bankrupt or be bought.</summary>
        public bool IsSmall(Company c) => WideMath.MulDiv(c.Value, c.Shares, 10_000) < (long)SmallCompany * _macro.PriceLevel.Raw / Fix.Scale;

        /// <summary>Another company agrees to pay a fixed price for every share.</summary>
        public void BeginToBeBought(Company c, Company? buyer, long perShare, GameDate ends, GameDate today)
        {
            c.State = CompanyState.BeingBought;
            c.Buyer = buyer?.Listing ?? -1;
            c.OfferPrice = 0;
            c.PaidPerShare = perShare;
            c.Ends = ends;
            c.Dividend = 0;
            c.BuybackBudget = Money.Zero;
            c.Waiting = null;
            c.Heat = c.HeatSpeed = Fix.Zero;
            Drop(c);
            c.Value = WorthUntilPaid(c, today);
        }

        /// <summary>The coming payment, less what the money would earn in the meantime.</summary>
        private long WorthUntilPaid(Company c, GameDate today) =>
            Math.Max(1, c.PaidPerShare - WideMath.MulDiv(c.PaidPerShare, (_macro.BaseRate * Fix.Ratio(Math.Max(0, c.Ends.DayNumber - today.DayNumber) + 7, 365)).Raw, Fix.Scale));

        /// <summary>The business of one company becomes part of another, which borrows what it pays.</summary>
        public void TakeIn(Company buyer, Company bought, Money price)
        {
            Fix larger = Fix.One + Share(bought.StartRevenue * bought.TrueTrend, buyer.StartRevenue * buyer.TrueTrend);
            buyer.TrueTrend *= larger;
            buyer.SeenTrend *= Fix.One + Share(bought.StartRevenue * bought.SeenTrend, buyer.StartRevenue * buyer.SeenTrend);
            buyer.Debt += price + bought.Debt + bought.Emergency;
            bought.Emergency = Money.Zero;
            buyer.Property += bought.Property;
            buyer.WorkingCapital += bought.WorkingCapital;
            buyer.Leases += bought.Leases;
            buyer.SoldProperty += bought.SoldProperty;
            _ledger.Transfer(_outside, buyer.Account, price);
            Money cash = _ledger.Get(bought.Account).Balance;
            if (cash > Money.Zero) _ledger.Transfer(bought.Account, buyer.Account, cash);
        }

        /// <summary>A company sells a building and rents it from the new owner. The price becomes cash, and rent becomes a cost.</summary>
        public void SellAndLeaseBack(Company c, Money price, Money yearlyRent)
        {
            Money worth = Money.Min(price * Fix.Ratio(85, 100), c.Property);
            _ledger.Transfer(_outside, c.Account, price);
            c.NewCash += price;
            c.Property -= worth;
            c.SoldProperty += worth;
            c.Leases += yearlyRent;
        }

        /// <summary>Every January all leases get dearer.</summary>
        public void RaiseLeases(Fix step)
        {
            foreach (Company c in _companies) c.Leases += c.Leases * step;
        }

        /// <summary>A lease ran out. The company moves to a building of its own again.</summary>
        public void EndLease(Company c, Money price, Money yearlyRent)
        {
            c.Leases = Money.Max(Money.Zero, c.Leases - yearlyRent);
            c.SoldProperty = Money.Max(Money.Zero, c.SoldProperty - price * Fix.Ratio(85, 100));
        }

        /// <summary>A company goes bankrupt. Its shares trade until the given day, and everyone knows what will be left for each.</summary>
        public void BeginToFail(Company c, GameDate ends, long perShare)
        {
            c.State = CompanyState.Failing;
            c.Ends = ends;
            c.Value = Math.Max(1, perShare);
            c.Dividend = 0;
            c.BuybackBudget = Money.Zero;
            c.Waiting = null;
            c.Heat = c.HeatSpeed = Fix.Zero;
            Drop(c);
        }

        /// <summary>The company leaves the exchange for good. Whoever ran it or lent to it settles what is left.</summary>
        public void Leave(Company c, CompanyState state, GameDate today)
        {
            if (state == CompanyState.Failed) _hired -= StaffOf(c);
            c.State = state;
            c.Ends = today;
            c.Shares = 0;
            c.Debt = c.Emergency = c.Property = c.WorkingCapital = c.Leases = c.SoldProperty = Money.Zero;
            Money cash = _ledger.Get(c.Account).Balance;
            if (cash > Money.Zero) _ledger.Transfer(c.Account, _outside, cash);
            else if (cash < Money.Zero) _ledger.Transfer(_outside, c.Account, -cash);
            if (c.Statements.Count > 4) c.Statements.RemoveRange(0, c.Statements.Count - 4);
            _companies.Remove(c);
            _gone.Add(c);
        }

        /// <summary>
        /// Takes out cash that never was this company's own, and returns how much: everything above what such a business
        /// keeps, if there is far more than that. Healthy companies hold up to two and a half times what they keep.
        /// </summary>
        public Money TakeStrayCash(Company c, AccountId to)
        {
            Money keeps = c.StartRevenue * c.TrueTrend * Share(c.Settings.Cash, c.Settings.Revenue);
            Money stray = _ledger.Get(c.Account).Balance - keeps;
            if (stray < keeps * StrayCash || _ledger.Transfer(c.Account, to, stray) != TransferOutcome.Done) return Money.Zero;
            c.BuybackBudget = Money.Zero;

            // A published statement may have counted it.
            Money seen = Money.Min(stray, SeenCash(c) - keeps);
            if (seen > Money.Zero) c.NewCash -= seen;
            return stray;
        }

        private static Fix Share(Money part, Money whole) => Fix.Ratio(part.Cents, whole.Cents);

        private void Publish(Company c, GameDate today, List<CompanyNews> news)
        {
            Statement q = c.Waiting!;
            c.Waiting = null;
            c.NewCash = Money.Zero;
            q.Published = today;
            c.Statements.Add(q);
            if (c.Statements.Count > Company.StatementsKept) c.Statements.RemoveAt(0);
            c.SeenTrend = c.TrueTrend;
            c.SeenGap = c.TrueGap;
            c.SeenGrowth = c.TrueGrowth;
            Money room = Money.Max(q.ExpectedProfit, q.ExpectedRevenue * Fix.Ratio(2, 100));
            Fix surprise = Fix.Clamp(Share(q.Profit - q.ExpectedProfit, room), -Fix.FromInt(9), Fix.FromInt(9));
            news.Add(new CompanyNews(c.Listing, CompanyNewsKind.Results, surprise));

            // While a court is at work, raters and shareholders wait.
            if (c.InCourt) return;
            Rate(c, news);

            // Lenders do not wait forever. Each time a company reports from a weak place, it may be the last.
            if (c.Rating >= CreditRating.CCC && c.Rating < CreditRating.D && _rng.Chance(LastReport[c.Rating - CreditRating.CCC])) c.Rating = CreditRating.D;

            // The dividend moves a quarter of the way to what profit supports. Small changes are not worth announcing.
            long before = c.Dividend;
            long wanted = q.Cash > Money.Zero && !c.PaysNothingOut ? WantedDividend(c) : 0;
            long moved = before + (wanted - before) / 4;
            if (Math.Abs(moved - before) * 50 >= Math.Max(1, before) || moved == 0) c.Dividend = moved;
            if (before > 0 && Math.Abs(c.Dividend - before) * 10 >= before)
                news.Add(new CompanyNews(c.Listing, CompanyNewsKind.Dividend, Fix.Ratio(c.Dividend - before, before)));
            c.NextDividend = today.AddDays(DaysFromReportToDividend).NextWorkday();

            // Cash beyond what the business needs buys back shares, spread over the coming quarter. However cheap the shares are, only so many come up for sale.
            Money revenue = c.StartRevenue * c.SeenTrend;
            Money needed = revenue * Share(c.Settings.Cash, c.Settings.Revenue) + DividendCost(c);
            Money spare = q.Cash - needed;
            Money most = Money.Min(revenue * Fix.Ratio(1, 5), Money.FromCents(WideMath.MulDiv(c.Shares, c.Value, 100)) * MostBoughtBack);
            c.BuybackBudget = spare > Money.Zero && q.Profit > Money.Zero && !c.PaysNothingOut ? Money.Min(spare, most) * (c.HasPlan ? c.Plan.Buybacks : Fix.One) : Money.Zero;
        }

        private long WantedDividend(Company c)
        {
            Money year = c.YearProfit();
            if (year <= Money.Zero) return 0;
            return Statement.PerShare(year * (PayoutOf(c) * Quarter), c.Shares);
        }

        private static Money DividendCost(Company c) => Money.FromCents(WideMath.MulDiv(c.Shares, c.Dividend, 100));

        // ---- What the market tells the companies -----------------------------------------------------------

        public void RecordDividend(Company c, Money paid, GameDate today)
        {
            c.DividendsThisQuarter += paid;
            c.LastDividend = today;
            c.NextDividend = c.NextDividend.AddDays(91).NextWorkday();

            // Today's value still counted the money that has just left. Buyers this morning do not get it.
            c.Value = ValueNow(c, today);
        }

        /// <summary>Shares a company buys back stop existing.</summary>
        public void RecordBuyback(Company c, long shares, Money paid)
        {
            c.Shares -= shares;
            c.BuybacksThisQuarter += paid;
            c.BuybackBudget = Money.Max(Money.Zero, c.BuybackBudget - paid);
        }

        public void RecordSplit(Company c, int parts)
        {
            c.Shares = checked(c.Shares * parts);
            c.Dividend /= parts;
            c.Value = Math.Max(1, c.Value / parts);
            foreach (Statement statement in c.Statements) statement.Shares *= parts;
            if (c.Waiting != null) c.Waiting.Shares *= parts;
        }

        /// <summary>Several shares became one. Leftovers were paid out, so the exchange knows how many there are now.</summary>
        public void RecordMerge(Company c, int parts, long sharesNow)
        {
            c.Shares = sharesNow;
            c.Dividend *= parts;
            c.Value = checked(c.Value * parts);
            foreach (Statement statement in c.Statements) statement.Shares = Math.Max(1, statement.Shares / parts);
            if (c.Waiting != null) c.Waiting.Shares = Math.Max(1, c.Waiting.Shares / parts);
        }

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            _marketMood = s.Value("market_mood", _marketMood);
            _weather = s.Value("weather", _weather);
            _marketStir = s.Value("market_stir", _marketStir);
            for (int i = 0; i < _sectorMoods.Length; i++) _sectorMoods[i] = s.Value("sector_mood_" + i, _sectorMoods[i]);
            _joined = s.Value("joined", _joined);
            _hired = s.Value("hired", _hired);
            SyncStories(s);
            s.List("companies", _companies, Sync);
            s.List("gone", _gone, Sync);
            if (!s.Loading) return;
            _byListing.Clear();
            foreach (Company company in _companies) Place(company, company.Listing);
            foreach (Company company in _gone) Place(company, company.Listing);
        }

        private Company Sync(StateSync s, Company? company)
        {
            // Saved by ID, so a later version of the era pack can change the order.
            string id = s.Value("id", company == null ? "" : company.Settings.Id);
            bool own = s.Value("own_settings", company != null && company.OwnSettings);
            if (company == null)
            {
                CompanySettings? settings = own ? new CompanySettings { Id = id } : _settings.Companies.Find(item => item.Id == id);
                company = new Company
                {
                    OwnSettings = own,
                    Settings = settings ?? throw new ArgumentException("This save has a company called \"" + id + "\", which this version of the game does not have."),
                };
            }
            if (own) s.Group("settings", company.Settings.Sync);
            company.Sync(s);
            if (company.Rating == 0) company.Rating = RatingMath.For(RatingPoints(company));
            return company;
        }
    }
}
