using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Firms
{
    /// <summary>
    /// Runs every private business once a day: customers choose between it and everyone else, it uses materials from
    /// its store, pays its costs, and closes its books each quarter.
    /// </summary>
    public sealed partial class FirmEngine
    {
        /// <summary>The share of what a site could make that it sells in normal times.</summary>
        internal static readonly Fix UsualRun = Fix.Ratio(80, 100);
        public const int DaysUntilClosed = 60;
        public const int MostSites = 5_000;
        public const int OwnStoreDays = 60;
        private static readonly Money BigSite = Money.FromUnits(1_500_000);
        private const int DaysInYear = 365;
        private static readonly Fix Hundredth = Fix.Ratio(1, 100);
        private static readonly Fix Half = Fix.Ratio(1, 2);
        private static readonly Fix RootDays = Fix.FromRaw(19_104_973_174);

        // How fast each of these moves toward where decisions lead it, per day.
        private static readonly Fix QualitySpeed = Fix.Ratio(1, 250);
        private static readonly Fix ReputationSpeed = Fix.Ratio(1, 300);
        private static readonly Fix CuriousSpeed = Fix.Ratio(1, 80);
        private static readonly Fix MoraleSpeed = Fix.Ratio(1, 90);
        private static readonly Fix LuckSpeed = Fix.Ratio(1, 120);
        private static readonly Fix NewSiteReputation = Fix.Ratio(55, 100);
        private static readonly Fix LuckSwing = Fix.Ratio(16, 100);

        private readonly FirmsSettings _settings;
        private readonly GoodsEngine _goods;

        /// <summary>Null in a world without other countries.</summary>
        public TradeEngine? Trade { get; set; }
        private readonly MacroEngine _macro;
        private readonly LedgerBook _ledger;
        private readonly AccountId _outside, _government;
        private readonly Func<Fix> _profitTax;
        private readonly Func<string, ActorId> _register;
        private readonly Rng _rng;
        private readonly List<Firm> _firms = new List<Firm>();
        private readonly Fix[][] _perUnit;
        private int _lastNumber;

        /// <summary>How many more or fewer customers events bring to a line of business, as a part.</summary>
        public Func<Companies.Sector, Fix>? CustomersIn;

        /// <summary>What the staff think of an owner, as something to add to how content they are.</summary>
        public Func<ActorId, Fix> StaffFeels = owner => Fix.Zero;

        /// <summary>What outside builders ask a client, compared with others.</summary>
        public Func<ActorId, Fix> BuildersAsk = client => Fix.One;

        public FirmEngine(FirmsSettings settings, Rng rng, Rng abroad, GoodsEngine goods, MacroEngine macro, LedgerBook ledger, AccountId outside, AccountId government,
            Func<Fix> profitTax, Func<string, ActorId> register, GameDate today)
        {
            _settings = settings;
            _rng = rng;
            _abroad = abroad;
            _goods = goods;
            _macro = macro;
            _ledger = ledger;
            _outside = outside;
            _government = government;
            _profitTax = profitTax;
            _register = register;
            _perUnit = new Fix[settings.Kinds.Count][];
            for (int k = 0; k < settings.Kinds.Count; k++)
            {
                FirmKind kind = settings.Kinds[k];
                _perUnit[k] = new Fix[kind.Inputs.Count];
                for (int i = 0; i < kind.Inputs.Count; i++)
                    _perUnit[k][i] = Fix.FromRaw(WideMath.MulDiv(kind.Inputs[i].Share.Raw, kind.Price.Cents, goods.Settings.Goods[kind.Inputs[i].Good].Price.Cents));
            }
            while (_firms.Count < settings.Others) Create(today);

            // Some are for sale from the first day, and a few of those are small.
            for (int i = 0; i < SmallOffers; i++) PutUpForSale(Create(today, true), today);
            for (int i = SmallOffers; i < settings.ForSale; i++) OfferAnother(today);
        }

        public FirmsSettings Settings => _settings;
        public IReadOnlyList<Firm> Firms => _firms;

        /// <summary>What happened since the world last looked. The world clears it.</summary>
        public List<FirmEvent> Events { get; } = new List<FirmEvent>();

        public Firm? Find(int number) => _firms.Find(firm => firm.Number == number);
        public Money CashOf(Firm firm) => firm.Rehearsing ? firm.RehearsalCash : _ledger.Get(firm.Account).Balance;

        // ---- Prices and amounts ----------------------------------------------------------------------------

        /// <summary>What others in the region charge, against the normal price at the start of the era.</summary>
        public Fix UsualPrice(FirmKind kind, int region, int country = -1)
        {
            if (country >= 0) return PriceAbroad(kind, country);
            if (kind.Good >= 0) return _goods.PriceIndex(kind.Good, region);
            if (kind.Way >= 0) return _goods.RateOf(kind.Way, region) * _macro.PriceLevel;
            if (kind.Stores) return _goods.StorageRate(region) * _macro.PriceLevel;

            // Everyone's costs rise together, and half of a rise reaches customers.
            Fix dearer = Fix.Zero;
            foreach (GoodShare input in kind.Inputs) dearer += input.Share * (_goods.Goods[input.Good].RealPrice - Fix.One);
            return _macro.PriceLevel * (Fix.One + dearer * Half);
        }

        /// <summary>The most one site can make in a day with the usual staff, in thousandths of a unit.</summary>
        private static long SiteMakes(FirmKind kind) => WideMath.MulDiv(kind.SiteSales.Cents / DaysInYear, Fix.Scale, kind.Price.Cents) * 1_000 / UsualRun.Raw;

        /// <summary>What a day's work at the usual pace needs of one material, in thousandths of a unit.</summary>
        public long DailyNeed(Firm firm, int input) =>
            Math.Max(1, Thousandths(GoodsPerDay(firm, input, WideMath.MulDiv(SiteMakes(firm.Kind) * firm.Sites, UsualRun.Raw, Fix.Scale))));

        /// <summary>In millionths of a unit.</summary>
        private long GoodsPerDay(Firm firm, int input, long made) =>
            WideMath.MulDiv(made, _perUnit[_settings.Kinds.IndexOf(firm.Kind)][input].Raw, Fix.Scale / 1_000);

        private static long Thousandths(long millionths) => (millionths + 999) / 1_000;

        /// <summary>The usual rent of all its places of work in a month.</summary>
        public Money MonthlyRent(Firm firm) => firm.Kind.SiteSales * WorkLevel(firm.Kind, firm.Country) * Fix.FromInt(firm.Sites) * (firm.Kind.Rent * Waste(firm) * Fix.Ratio(1, 12));

        /// <summary>What opening one more site costs today.</summary>
        public Money SiteCostNow(FirmKind kind, int country = -1) => kind.SiteCost * WorkLevel(kind, country);
        public Money SiteCostNow(Firm firm) => SiteCostNow(firm.Kind, firm.Country);

        /// <summary>How long a new place of work takes to open.</summary>
        public static int DaysToOpen(FirmKind kind, bool abroad) => kind.DaysToOpen + (abroad ? MoreDaysAbroad : 0);

        /// <summary>What a hired manager of this skill asks for in a year.</summary>
        public Money ManagerPay(Firm firm, Fix skill) => ManagerPay(firm.Kind, firm.Country, firm.Sites, skill);

        public Money ManagerPay(FirmKind kind, int country, int sites, Fix skill)
        {
            // A shop asks less of a manager than a factory does.
            Fix size = Fix.Ratio(4, 10) + Fix.Min(Fix.Ratio(6, 10), Fix.Ratio(kind.SiteSales.Cents, BigSite.Cents) * Fix.Ratio(6, 10));
            return _settings.ManagerPay * (PayLevel(country) * (Fix.Ratio(4, 10) + skill * Fix.Ratio(12, 10)) * Fix.Ratio(9 + Math.Min(sites, 200), 10) * size);
        }

        /// <summary>Hours a week that running it well takes, up to 60.</summary>
        public static int HoursNeeded(Firm firm) => Math.Min(60, firm.Kind.BossHours + 5 * (firm.Sites - 1));

        /// <summary>How well it is run, from 0 to 1. An owner with too little time does worse.</summary>
        public static Fix SkillNow(Firm firm)
        {
            if (!firm.RunByOwner || firm.Owner == null) return firm.Skill;
            return firm.Skill * Fix.Min(Fix.One, Fix.Ratio(firm.OwnerHours + 2, HoursNeeded(firm) + 2));
        }

        /// <summary>What waste adds to costs. Many sites are harder to keep in order.</summary>
        private static Fix Waste(Firm firm)
        {
            Fix skill = SkillNow(firm);
            return Fix.One + (Half - skill) * Fix.Ratio(10, 100) + (Fix.Ratio(12, 10) - skill) * Doublings(firm.Sites) * Hundredth;
        }

        private static Fix Doublings(int sites)
        {
            int count = 0;
            for (; sites > 1; sites /= 2) count++;
            return Fix.FromInt(count);
        }

        // ---- Every day -------------------------------------------------------------------------------------

        public void StepDay(GameDate today)
        {
            var failed = new List<Firm>();
            for (int i = _firms.Count - 1; i >= 0; i--)
            {
                Firm firm = _firms[i];
                if (today.Day == 1 && (today.Month - 1) % 3 == 0 && firm.CouldMake > 0) CloseQuarter(firm, today.AddDays(-1));
                Work(firm, today, firm.IsAbroad ? Around!(firm.Country).Gap : _macro.PublicGap);
                if (today.Day == 1)
                {
                    PayEmergency(firm, today);
                    PayLoan(firm, today);
                }
                PayBills(firm, today);
                if (today.Day == 1 || today.Weekday == 1) AskAnew(firm);
                if (firm.Bills > Money.Zero && today.DayNumber - firm.BillsSince.DayNumber >= DaysUntilClosed) failed.Add(firm);
            }

            // One that closes can take others along.
            foreach (Firm firm in failed) if (_firms.Contains(firm)) Fail(firm, today);
            StepJobs(today);
            StepSales(today);
        }

        private void Work(Firm firm, GameDate today, Fix gap)
        {
            FirmKind kind = firm.Kind;
            FirmPlan plan = firm.Plan;
            FirmReport q = firm.Current;
            Rng dice = DiceOf(firm.Country);
            for (int i = firm.Opening.Count - 1; i >= 0; i--)
            {
                if (today < firm.Opening[i]) continue;
                firm.Opening.RemoveAt(i);

                // Nobody knows the new place yet.
                firm.Reputation -= (firm.Reputation - NewSiteReputation) * Fix.Ratio(1, firm.Sites + 1);
                firm.Sites++;
                Events.Add(new FirmEvent(firm, FirmEventKind.SiteOpened));
            }

            // Customers.
            Fix crew = plan.Staff * (Half + firm.Morale * Half);
            long couldMake = WideMath.MulDiv(SiteMakes(kind) * firm.Sites, Fix.Min(crew, Fix.Ratio(125, 100)).Raw, Fix.Scale);
            firm.Luck += dice.NextNormal() * LuckSwing / RootDays - firm.Luck * LuckSpeed;
            long orders = OrdersFor(firm, gap), jobs = 0;
            var needs = kind.Builds ? new long[kind.Inputs.Count] : null;
            if (kind.Builds && firm.Owner != null)
            {
                orders = WideMath.MulDiv(orders, SmallWork.Raw, Fix.Scale);
                if (today >= firm.StoppedUntil) jobs = Math.Min(couldMake, JobsToday(firm, today));
                if (jobs > 0) WorkOnJobs(firm, jobs, needs!, today);
            }
            long made = today < firm.StoppedUntil ? 0 : jobs + Math.Min(couldMake - jobs, orders + firm.Booked);
            firm.Booked -= Math.Min(firm.Booked, made);
            firm.Made += made;
            firm.CouldMake += couldMake;
            Fix usual = UsualPrice(kind, firm.Region, firm.Country), level = WorkLevel(kind, firm.Country), waste = Waste(firm);
            Money sales = Money.FromCents(WideMath.MulDiv(WideMath.MulDiv(made - jobs, kind.Price.Cents, 1_000), (usual * plan.Price).Raw, Fix.Scale));
            if (kind.Good >= 0 && !firm.Rehearsing)
            {
                if (firm.IsAbroad) Trade!.Sold(firm.Country, kind.Good, made);
                else _goods.Deliver(kind.Good, firm.Region, made);
            }

            // Materials come out of the store at their average cost, and new ones come in.
            Money bought = Money.Zero;
            for (int i = 0; i < kind.Inputs.Count; i++)
            {
                FirmStock stock = firm.Stocks[i];
                long need = WideMath.MulDiv(GoodsPerDay(firm, i, made - jobs) + (needs == null ? 0 : needs[i]), waste.Raw, Fix.Scale);
                foreach (FirmContract contract in firm.Contracts)
                {
                    if (contract.Good != stock.Good) continue;
                    Money cost = Money.FromCents(WideMath.MulDiv(contract.Daily, contract.UnitPrice.Cents, 1_000));
                    bought += TakeIn(firm, stock, contract.Daily, cost);
                }
                long target = GoodsPerDay(firm, i, WideMath.MulDiv(SiteMakes(kind) * firm.Sites, UsualRun.Raw, Fix.Scale)) * plan.StockDays;

                // Unpaid suppliers only deliver what is needed today.
                long wanted = firm.Bills > Money.Zero ? need - stock.Amount : target + need - stock.Amount - stock.Coming;

                // What is still on the way does not help today.
                if (stock.Amount < need) wanted = Math.Max(wanted, need - stock.Amount);
                if (wanted > 0 && (firm.Bills > Money.Zero || stock.Amount < need || wanted > target / 10))
                    bought += BuyNow(firm, stock, Thousandths(wanted));
                Money used = need >= stock.Amount ? stock.Value : Money.FromCents(WideMath.MulDiv(stock.Value.Cents, need, stock.Amount));
                stock.Amount -= Math.Min(need, stock.Amount);
                stock.Value -= used;
                q.Goods += used;
                q.AddedStock -= used;
            }
            firm.Contracts.RemoveAll(contract => today >= contract.Until && Ended(firm));

            // Everything else.
            Money busySales = kind.SiteSales * level * Fix.FromInt(firm.Sites);
            Money other = Money.FromCents(WideMath.MulDiv(WideMath.MulDiv(made, kind.Price.Cents, 1_000), (level * kind.OtherMaterials * waste).Raw, Fix.Scale));
            if (kind.IsCasino) other += PlayTables(firm, sales, today);
            Money wages = PerDay(kind.YearlyPay * Fix.FromInt(kind.Staff) * Fix.FromInt(firm.Sites) * (plan.Staff * plan.Pay * level * waste));
            Money manager = firm.RunByOwner ? Money.Zero : PerDay(ManagerPay(firm, firm.Skill));
            Money rent = PerDay(busySales * (kind.Rent * waste)) + ExtraRoom(firm);
            Money marketing = sales * plan.Marketing, research = sales * plan.Research;
            Money interest = PerDay(firm.Debt * firm.DebtRate + firm.Emergency * firm.EmergencyRate);
            Money wear = PerDay(firm.Property) * Fix.Ratio(1, kind.EquipmentYears);
            Money repairs = PerDay(SiteCostNow(firm) * Fix.FromInt(firm.Sites)) * Fix.Ratio(1, kind.EquipmentYears);
            q.Sales += sales;
            q.OtherMaterials += other;
            q.Wages += wages;
            q.Manager += manager;
            q.Rent += rent;
            q.Marketing += marketing;
            q.Research += research;
            q.Interest += interest;
            q.Wear += wear;
            q.Invested += repairs;
            q.AddedStock += bought;
            firm.Property += repairs - wear;
            Receive(firm, sales);
            Pay(firm, bought + other + wages + manager + rent + marketing + research + interest + repairs, today);

            // Where today's decisions lead over the coming months.
            if (firm.ResearchShare != plan.Research)
            {
                firm.ResearchShare = plan.Research;
                firm.ResearchRoot = FixMath.Sqrt(plan.Research * Fix.FromInt(100));
            }
            if (firm.MarketingShare != plan.Marketing)
            {
                firm.MarketingShare = plan.Marketing;
                firm.MarketingRoot = FixMath.Sqrt(plan.Marketing * Fix.FromInt(50));
            }
            Fix run = Fix.Ratio(made, Math.Max(1, couldMake)), skill = SkillNow(firm);
            Fix happy = Fix.One + (plan.Pay - Fix.One) * Fix.Ratio(9, 10) - Fix.Max(Fix.Zero, run - Fix.Ratio(93, 100)) * Fix.FromInt(2) - (firm.Bills > Money.Zero ? Fix.Ratio(3, 10) : Fix.Zero) + (firm.Owner is ActorId owner ? StaffFeels(owner) : Fix.Zero);
            firm.Morale += (Fix.Clamp(happy, Fix.Ratio(3, 10), Fix.Ratio(125, 100)) - firm.Morale) * MoraleSpeed;
            Fix good = Fix.Ratio(75, 100) + firm.ResearchRoot * Fix.Ratio(25, 100) + (skill - Half) * Fix.Ratio(3, 10) + (firm.Morale - Fix.One) * Fix.Ratio(3, 10);
            firm.Quality += (Fix.Clamp(good, Fix.Ratio(4, 10), Fix.Ratio(2, 1)) - firm.Quality) * QualitySpeed;
            Fix known = Fix.Ratio(70, 100) + firm.MarketingRoot * Fix.Ratio(30, 100) + (firm.Quality - Fix.One) * Half
                - (orders > couldMake ? Fix.Ratio(5, 100) : Fix.Zero);
            firm.Reputation += (Fix.Clamp(known, Fix.Ratio(4, 10), Fix.Ratio(2, 1)) - firm.Reputation) * (today < firm.NewUntil ? CuriousSpeed : ReputationSpeed);
            if (firm.Morale < Fix.Ratio(75, 100) && today >= firm.StoppedUntil && dice.Chance((Fix.Ratio(75, 100) - firm.Morale) * Fix.Ratio(2, 100)))
            {
                firm.StoppedUntil = today.AddDays(5 + dice.NextBelow(16));
                Events.Add(new FirmEvent(firm, FirmEventKind.Strike));
            }
        }

        private bool Ended(Firm firm)
        {
            Events.Add(new FirmEvent(firm, FirmEventKind.ContractEnded));
            return true;
        }

        /// <summary>Its own store holds 60 days of each material. More than that lies in rented room.</summary>
        public Money ExtraRoom(Firm firm)
        {
            Money rent = Money.Zero;
            if (firm.Rehearsing) return rent;
            for (int i = 0; i < firm.Stocks.Count; i++)
            {
                FirmStock stock = firm.Stocks[i];
                long extra = stock.Amount / 1_000 - DailyNeed(firm, i) * OwnStoreDays;
                if (extra > 0) rent += Money.FromCents(WideMath.MulDiv(_goods.Kilograms(stock.Good, extra), (StoragePriceFor(firm) * Fix.FromInt(100)).Cents, 100_000));
            }
            return rent;
        }

        private Money StoragePriceFor(Firm firm) => firm.IsAbroad ? _goods.Settings.Freight.StoragePrice * PayLevel(firm.Country) : _goods.StoragePrice(firm.Region);

        private static Money PerDay(Money yearly) => Money.FromCents(yearly.Cents / DaysInYear);

        /// <summary>How much customers order in a day, in thousandths of a unit. They split between it and everyone else by price, quality and name.</summary>
        private long OrdersFor(Firm firm, Fix gap)
        {
            FirmKind kind = firm.Kind;
            Fix here = firm.IsAbroad ? Trade!.Settings.Countries[firm.Country].Size : _goods.Settings.Regions[firm.Region].Buyers;
            Fix size = (firm.IsAbroad ? Around!(firm.Country).Size : _macro.Size / _macro.PriceLevel) * Fix.Max(Fix.Ratio(3, 10), Fix.One + gap * kind.Cyclicality);
            Money market = kind.Market * (here * size);
            if (firm.PullPrice != firm.Plan.Price)
            {
                firm.PullPrice = firm.Plan.Price;
                firm.PullOfPrice = FixMath.Exp(-(FixMath.Ln(firm.Plan.Price) * kind.Elasticity));
            }
            Fix pull = firm.Quality * firm.Reputation * firm.PullOfPrice * (Fix.One + firm.Luck) * Fix.Max(Half, Fix.One - Doublings(firm.Sites) * Fix.Ratio(3, 100));
            long usual = WideMath.MulDiv(SiteMakes(kind) * firm.Sites, UsualRun.Raw, Fix.Scale);
            if (kind.Way >= 0) pull *= Half + _goods.TrafficOf(kind.Way, firm.Region) * Half;
            if (CustomersIn != null && !firm.IsAbroad) pull *= Fix.One + CustomersIn(kind.Sector);
            long wanted = WideMath.MulDiv(usual, (pull * Fix.Max(Fix.Ratio(3, 10), Fix.One + gap * kind.Cyclicality)).Raw, Fix.Scale);

            // A small business takes customers from many others. A giant one runs out of others to take them from.
            Money asks = Money.FromCents(WideMath.MulDiv(wanted, kind.Price.Cents, 1_000) * DaysInYear);
            return wanted - WideMath.MulDiv(wanted, Fix.Ratio(asks.Cents / 100, (market + asks).Cents / 100).Raw, Fix.Scale);
        }

        // ---- Money -----------------------------------------------------------------------------------------

        private void Receive(Firm firm, Money amount)
        {
            if (firm.Rehearsing) firm.RehearsalCash += amount;
            else if (amount > Money.Zero) _ledger.Transfer(_outside, firm.Account, amount);
        }

        /// <summary>Pays what it can. The rest becomes unpaid bills.</summary>
        private void Pay(Firm firm, Money amount, GameDate today)
        {
            if (firm.Rehearsing)
            {
                firm.RehearsalCash -= amount;
                return;
            }
            Money paid = Money.Min(amount, _ledger.Get(firm.Account).Balance);
            if (paid > Money.Zero) _ledger.Transfer(firm.Account, _outside, paid);
            Money left = amount - paid;
            if (left <= Money.Zero) return;
            if (firm.Bills == Money.Zero)
            {
                firm.BillsSince = today;
                Events.Add(new FirmEvent(firm, FirmEventKind.BillsUnpaid, left));
            }
            firm.Bills += left;
            firm.Current.AddedBills += left;
        }

        private void PayBills(Firm firm, GameDate today)
        {
            if (firm.Bills == Money.Zero || firm.Rehearsing) return;
            Money pay = Money.Min(firm.Bills, _ledger.Get(firm.Account).Balance);
            if (pay <= Money.Zero) return;
            _ledger.Transfer(firm.Account, _outside, pay);
            firm.Bills -= pay;
            firm.Current.AddedBills -= pay;
        }

        /// <summary>Adds goods to the store. Returns what they cost.</summary>
        private Money TakeIn(Firm firm, FirmStock stock, long thousandths, Money cost)
        {
            if (!firm.Rehearsing)
            {
                if (firm.IsAbroad) Trade!.Bought(firm.Country, stock.Good, thousandths);
                else _goods.Buy(stock.Good, firm.Region, thousandths);
            }
            stock.Amount += thousandths * 1_000;
            stock.Value += cost;
            return cost;
        }

        private Money BuyNow(Firm firm, FirmStock stock, long thousandths) =>
            TakeIn(firm, stock, thousandths, MaterialCost(firm, stock.Good, thousandths));

        private void PayLoan(Firm firm, GameDate today)
        {
            if (firm.Debt == Money.Zero || firm.Rehearsing) return;
            Money pay = Money.Min(Money.Min(firm.Debt, firm.Payment), CashOf(firm));
            if (pay < Money.Min(firm.Debt, firm.Payment) && firm.Bills == Money.Zero)
            {
                // A missed payment starts the same clock as any other bill.
                Money missed = Money.Min(firm.Debt, firm.Payment) - pay;
                firm.BillsSince = today;
                firm.Bills += missed;
                firm.Current.AddedBills += missed;
                firm.Debt -= missed;
                firm.Current.Borrowed -= missed;
                Events.Add(new FirmEvent(firm, FirmEventKind.BillsUnpaid, missed));
            }
            if (pay <= Money.Zero) return;
            _ledger.Transfer(firm.Account, _outside, pay);
            firm.Debt -= pay;
            firm.Current.Borrowed -= pay;
        }

        // ---- Every quarter ---------------------------------------------------------------------------------

        private void CloseQuarter(Firm firm, GameDate lastDay)
        {
            FirmReport q = firm.Current;
            q.Year = lastDay.Year;
            q.Quarter = lastDay.Quarter;
            q.Busy = Fix.Ratio(firm.Made, Math.Max(1, firm.CouldMake));
            q.Tax = Assess(firm, q, lastDay);
            if (firm.Rehearsing)
            {
                // The owner of a made-up past took out what was left over, or put in what was missing.
                Money over = firm.RehearsalCash - firm.RehearsalKeeps;
                q.PaidOut = Money.Max(Money.Zero, over);
                q.PaidIn = Money.Max(Money.Zero, -over);
                firm.RehearsalCash = firm.RehearsalKeeps;
            }
            Finish(firm, q);
            firm.Current = new FirmReport();
            firm.Made = firm.CouldMake = 0;
            CloseTables(firm);
            firm.Reports.Add(q);
            if (firm.Reports.Count > Firm.ReportsKept) firm.Reports.RemoveAt(0);
            if (firm.Rehearsing) return;
            if (lastDay.Month == 12) firm.PassesThrough = firm.PassesNextYear;

            Events.Add(new FirmEvent(firm, FirmEventKind.QuarterClosed, q.Profit));
            Money payout = Money.Min(q.Profit * firm.Plan.Payout, CashOf(firm) - DailyCosts(firm) * Fix.FromInt(15));
            if (firm.Owner != null) payout = Money.Min(payout, MostOut(firm));
            if (payout > Money.Zero && firm.Bills == Money.Zero && firm.Emergency == Money.Zero) PayOwner(firm, payout);
            if (firm.Control == PlanControl.Manager) Decide(firm, q, lastDay.AddDays(1));
            else if (firm.Control == PlanControl.Asks && firm.Owner != null) Suggest(firm, q);
            firm.Plan = firm.NextPlan;
        }

        private void PayTax(Firm firm, Money tax, GameDate today)
        {
            if (tax <= Money.Zero) return;
            if (firm.Rehearsing)
            {
                firm.RehearsalCash -= tax;
                return;
            }
            Money paid = Money.Min(tax, _ledger.Get(firm.Account).Balance);
            AccountId taker = firm.IsAbroad ? _outside : _government;
            if (paid > Money.Zero) _ledger.Transfer(firm.Account, taker, paid);

            // What is missing is owed like any other bill. The government gets its money from a lender at once.
            if (paid == tax) return;
            if (!firm.IsAbroad) _ledger.Transfer(_outside, _government, tax - paid);
            if (firm.Bills == Money.Zero) firm.BillsSince = today;
            firm.Bills += tax - paid;
            firm.Current.AddedBills += tax - paid;
        }

        private void Finish(Firm firm, FirmReport q)
        {
            q.Cash = CashOf(firm);
            q.Stock = firm.StockValue;
            q.Property = firm.Property;
            q.Investments = InvestmentsAtCost(firm);
            q.Debt = firm.Debt + firm.Emergency;
            q.Bills = firm.Bills;
        }

        /// <summary>What it spends on an average day, going by the last quarter.</summary>
        public Money DailyCosts(Firm firm)
        {
            if (firm.Reports.Count == 0) return Money.Zero;
            FirmReport last = firm.Reports[firm.Reports.Count - 1];
            return Money.FromCents((last.Costs + last.Interest).Cents / 91);
        }

        /// <summary>Gives the owner money. What they put in and profit they have paid tax on come back first, free of tax.</summary>
        private void PayOwner(Firm firm, Money amount)
        {
            _ledger.Transfer(firm.Account, firm.Owner == null ? _outside : firm.OwnerAccount, amount);
            if (firm.Owner == null) firm.Current.PaidOut += amount;
            else CountPayout(firm, amount, FirmEventKind.PaidOut);
        }

        /// <summary>Works out which part of a payout is taxed, and writes it in the books on both sides.</summary>
        private void CountPayout(Firm firm, Money amount, FirmEventKind kind)
        {
            firm.Current.PaidOut += amount;
            Money fromProfit = Money.Max(Money.Zero, Money.Min(amount, firm.TaxedProfit));
            firm.TaxedProfit -= fromProfit;
            Money fromPutIn = Money.Min(amount - fromProfit, firm.PutIn);
            firm.PutIn -= fromPutIn;
            Money taxed = amount - fromProfit - fromPutIn;

            // This quarter's profit will be taxed as the owner's income, so taking it early is not taxed again.
            if (firm.PassesThrough)
            {
                Money early = Money.Min(taxed, Money.Max(Money.Zero, Taxable(firm, firm.Current).Income + Money.Min(Money.Zero, firm.TaxedProfit)));
                firm.TaxedProfit -= early;
                taxed -= early;
            }
            if (ParentOf(firm) is Firm parent)
            {
                parent.Current.FromOwned += taxed;
                parent.Current.Untaxed += taxed;
                parent.Current.AddedInvestments -= amount - taxed;
            }
            Events.Add(new FirmEvent(firm, kind, amount, taxed));
        }

        /// <summary>A sensible boss: follows the order book, keeps staff content, and grows out of spare cash.</summary>
        private void Decide(Firm firm, FirmReport q, GameDate today)
        {
            firm.NextPlan = Improve(firm, q);
            if (WantsSite(firm, q)) OrderSite(firm, today);
        }

        /// <summary>The same as <see cref="Decide"/>, but only on paper.</summary>
        private void Suggest(Firm firm, FirmReport q)
        {
            firm.Idea = Improve(firm, q);
            firm.IdeaSite = WantsSite(firm, q);
            firm.HasIdea = firm.IdeaSite || !firm.Idea.Same(firm.NextPlan);
            if (firm.HasIdea) Events.Add(new FirmEvent(firm, FirmEventKind.Suggests));
        }

        private bool WantsSite(Firm firm, FirmReport q)
        {
            Money cash = CashOf(firm), reserve = DailyCosts(firm) * Fix.FromInt(45), site = SiteCostNow(firm);
            return q.Busy > Fix.Ratio(84, 100) && q.OwnProfit > Money.Zero && firm.Opening.Count == 0 && firm.Sites < MostSites && cash > site + reserve;
        }

        private FirmPlan Improve(Firm firm, FirmReport q)
        {
            FirmPlan plan = firm.NextPlan;
            Fix step = Fix.Ratio(1, 100) + SkillNow(firm) * Fix.Ratio(3, 100);
            if (q.Busy > Fix.Ratio(92, 100)) plan.Price += step;
            else if (q.Busy < Fix.Ratio(75, 100)) plan.Price -= step;
            plan.Price = Fix.Clamp(plan.Price, Fix.Ratio(88, 100), Fix.Ratio(125, 100));
            if (q.Busy < Fix.Ratio(65, 100)) plan.Staff -= Fix.Ratio(5, 100);
            else if (q.Busy > Fix.Ratio(88, 100)) plan.Staff += Fix.Ratio(4, 100);
            plan.Staff = Fix.Clamp(plan.Staff, Fix.Ratio(75, 100), Fix.Ratio(110, 100));
            plan.Pay = firm.Morale < Fix.Ratio(92, 100) ? Fix.Ratio(105, 100) : Fix.One;
            plan.Marketing = Fix.Ratio(q.Busy < Fix.Ratio(78, 100) ? 3 : 2, 100);
            plan.Research = Fix.Ratio(firm.Quality < Fix.One ? 15 : 10, 1_000);
            Money cash = CashOf(firm), reserve = DailyCosts(firm) * Fix.FromInt(45), site = SiteCostNow(firm);
            plan.Payout = cash < reserve ? Fix.Ratio(2, 10) : cash > reserve * Fix.FromInt(3) + site ? Fix.One : Half;
            if (q.OwnProfit < Money.Zero)
            {
                // Losing money: fewer hours, less advertising and nothing for the owner until it turns.
                plan.Staff = Fix.Max(Fix.Ratio(75, 100), plan.Staff - Fix.Ratio(5, 100));
                plan.Marketing = Hundredth;
                plan.Payout = Fix.Zero;
            }
            return plan;
        }

        private void OrderSite(Firm firm, GameDate today)
        {
            Money cost = SiteCostNow(firm);
            _ledger.Transfer(firm.Account, _outside, cost);
            firm.Property += cost;
            firm.Current.Invested += cost;
            firm.Opening.Add(today.AddDays(DaysToOpen(firm.Kind, firm.IsAbroad)));
        }

        /// <summary>Sells what is left at a loss and pays everyone in turn. A guaranteed loan becomes the debt of whoever stands behind it.</summary>
        private void Fail(Firm firm, GameDate today)
        {
            // Shares are being sold, which can take days. The money may still save it.
            if (GroupHasShares(firm)) return;
            SellOwned(firm, today);
            PayBills(firm, today);
            if (firm.Bills > Money.Zero) Close(firm, today, Fix.Ratio(5, 10), Fix.Ratio(35, 100), FirmEventKind.Failed);
        }

        private void Close(Firm firm, GameDate today, Fix stockWorth, Fix propertyWorth, FirmEventKind why)
        {
            SellOwned(firm, today);
            Receive(firm, firm.StockValue * stockWorth + firm.Property * propertyWorth);
            SettleEmergency(firm);
            if (firm.Owner != null) firm.Current.Tax = Assess(firm, firm.Current, today);
            Money cash = CashOf(firm);
            Money bills = Money.Min(cash, firm.Bills);
            Money debt = Money.Min(cash - bills, firm.Debt);
            if (bills + debt > Money.Zero) _ledger.Transfer(firm.Account, _outside, bills + debt);
            Money left = cash - bills - debt, owed = firm.Guaranteed ? firm.Debt - debt : Money.Zero;
            if (left > Money.Zero) _ledger.Transfer(firm.Account, firm.Owner == null ? _outside : firm.OwnerAccount, left);
            if (ParentOf(firm) is Firm parent)
            {
                CountSale(firm, parent, left);
                if (owed > Money.Zero)
                {
                    Fix rate = parent.DebtRate + (firm.DebtRate - parent.DebtRate) * Fix.Ratio(owed.Cents, (owed + parent.Debt).Cents);
                    SetDebt(parent, parent.Debt + owed, rate);
                    parent.Current.OneTime += owed;
                }
            }
            Events.Add(new FirmEvent(firm, why, left - owed, left - Basis(firm)));
            if (!firm.IsAbroad) _laidOff += Math.Max(0, firm.StaffCounted);
            LeaveJobs(firm, true, today);
            Remove(firm);
        }

        /// <summary>Loads on the way to it go to whoever has it now, or were sold with the rest.</summary>
        private void Remove(Firm firm)
        {
            for (int i = _goods.Sent.Count - 1; i >= 0; i--)
            {
                if (_goods.Sent[i].Firm == firm.Number) _goods.TakeOff(_goods.Sent[i]);
            }
            for (int i = (Trade?.Loads.Count ?? 0) - 1; i >= 0; i--)
            {
                if (Trade!.Loads[i].Firm == firm.Number) Trade.TakeOff(Trade.Loads[i]);
            }
            LeaveJobs(firm, false, default);
            _firms.Remove(firm);
        }

        /// <summary>What the owner has in it: the price paid, money put in, and taxed profit left inside.</summary>
        public static Money Basis(Firm firm) => firm.Bought + firm.PutIn + firm.TaxedProfit;

        /// <summary>Whoever inherits a business counts as having paid what it is worth today.</summary>
        public void StepUp(Firm firm) => firm.Bought += Money.Max(Money.Zero, ValueOf(firm) - Basis(firm));

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            s.Group("random_abroad", _abroad.Sync);
            _lastNumber = s.Value("last_number", _lastNumber);
            _laidOff = s.Value("laid_off", _laidOff);
            s.List("firms", _firms, (x, firm) =>
            {
                string id = x.Value("kind", firm == null ? "" : firm.Kind.Id);
                firm ??= new Firm { Kind = _settings.Find(id) ?? throw new ArgumentException("This save has a business of the kind \"" + id + "\", which this version of the game does not have.") };
                firm.Sync(x);
                string country = x.Value("country", firm.IsAbroad ? Trade!.Settings.Countries[firm.Country].Id : "");
                if (!s.Loading) return firm;
                firm.Country = country.Length == 0 ? -1 : Trade?.Settings.Find(country) ?? -1;
                if (country.Length > 0 && (!firm.IsAbroad || !CanGoAbroad(firm.Kind))) throw new ArgumentException("This save has a business in a country that this version of the game does not know.");
                if (firm.IsAbroad) firm.Hands = HandsIn(firm.Kind, firm.Country);
                return firm;
            });
            SyncJobs(s);
        }
    }
}
