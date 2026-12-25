using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>
    /// One company that is not listed yet, described the way a share launch is: how large it is, how much it sells and
    /// earns, and when it comes. Amounts are in the money of the era's first year. Packs are lists of these.
    /// </summary>
    public sealed class LaunchEntry
    {
        public string Id = "";
        public string Name = "";
        public string Ticker = "";
        public Sector Sector;
        public string Business = "";

        /// <summary>The day its shares start to trade. Bids are taken for two weeks before.</summary>
        public GameDate Date;

        /// <summary>What the whole company is thought to be worth.</summary>
        public Money Valuation;

        /// <summary>The part of the company that is sold in the launch.</summary>
        public Fix Sold;

        /// <summary>Yearly sales, and profit after tax as a share of them.</summary>
        public Money Revenue;
        public Fix NetMargin;

        /// <summary>Yearly growth beyond the whole economy's.</summary>
        public Fix Growth;
        public Money Cash;
        public Money Debt;
        public Fix Risk = Fix.Ratio(18, 10);
        public Fix Beta = Fix.Ratio(12, 10);
        public Fix Hype;

        /// <summary>About what one share should cost, in ten-thousandths of a dollar.</summary>
        public long Price = 200_000;
        public List<GoodUse> Uses { get; } = new List<GoodUse>();

        public static LaunchEntry Sync(StateSync s, LaunchEntry e)
        {
            e ??= new LaunchEntry();
            e.Id = s.Value("id", e.Id);
            e.Name = s.Value("name", e.Name);
            e.Ticker = s.Value("ticker", e.Ticker);
            e.Sector = (Sector)s.Value("sector", (int)e.Sector);
            e.Business = s.Value("business", e.Business);
            e.Date = s.Value("date", e.Date);
            e.Valuation = s.Value("valuation", e.Valuation);
            e.Sold = s.Value("sold", e.Sold);
            e.Revenue = s.Value("revenue", e.Revenue);
            e.NetMargin = s.Value("net_margin", e.NetMargin);
            e.Growth = s.Value("growth", e.Growth);
            e.Cash = s.Value("cash", e.Cash);
            e.Debt = s.Value("debt", e.Debt);
            e.Risk = s.Value("risk", e.Risk);
            e.Beta = s.Value("beta", e.Beta);
            e.Hype = s.Value("hype", e.Hype);
            e.Price = s.Value("price", e.Price);
            s.List("uses", e.Uses, GoodUse.Sync);
            return e;
        }

        /// <summary>A copy that shares nothing with this one.</summary>
        public LaunchEntry Copy()
        {
            var copy = new LaunchEntry
            {
                Id = Id, Name = Name, Ticker = Ticker, Sector = Sector, Business = Business, Date = Date, Valuation = Valuation, Sold = Sold, Revenue = Revenue, NetMargin = NetMargin,
                Growth = Growth, Cash = Cash, Debt = Debt, Risk = Risk, Beta = Beta, Hype = Hype, Price = Price,
            };
            copy.Uses.AddRange(Uses);
            return copy;
        }

        /// <summary>The largest loss, as a share of sales, that a company in its sector can grow out of. Anything worse could not be valued.</summary>
        public Fix LowestMargin()
        {
            SectorShape shape = SectorShape.Of(Sector);
            Fix debt = Fix.Ratio(Debt.Cents, Math.Max(1, Revenue.Cents));
            return Fix.Max(Fix.Ratio(-60, 100), -(shape.Margin - debt * UsualInterest - Fix.Ratio(2, 100)) * Fix.FromInt(4)).RoundTo(Fix.Ratio(1, 100));
        }

        private static readonly Fix ProfitAfterTax = Fix.Ratio(79, 100);
        private static readonly Fix UsualInterest = Fix.Ratio(64, 1000);
        private static readonly Fix UsualCashYield = Fix.Ratio(33, 1000);

        /// <summary>Works out a full set of company figures, with the costs that are usual in its sector.</summary>
        public CompanySettings ToSettings()
        {
            SectorShape shape = SectorShape.Of(Sector);
            Fix debt = Fix.Ratio(Debt.Cents, Math.Max(1, Revenue.Cents)), cash = Fix.Ratio(Cash.Cents, Math.Max(1, Revenue.Cents));
            Fix now = (NetMargin > Fix.Zero ? NetMargin / ProfitAfterTax : NetMargin) + debt * UsualInterest - cash * UsualCashYield;

            // A company that earns far less than is usual in its sector is on its way there. One that earns more keeps it.
            Fix normal = Fix.Clamp(now >= shape.Margin * Fix.Ratio(6, 10) ? now : shape.Margin, Fix.Ratio(3, 100), Fix.Ratio(60, 100));
            Fix left = (Fix.One - normal) / shape.AllCosts;
            var c = new CompanySettings
            {
                Id = Id, Name = Name, Ticker = Ticker, Sector = Sector, Business = Business, Price = Price, Shares = Math.Max(1_000_000, WideMath.MulDiv(Valuation.Cents, 100, Price)),
                Revenue = Revenue, Materials = shape.Materials * left, Wages = shape.Wages * left, Research = shape.Research * left, Selling = shape.Selling * left, Depreciation = shape.Wear * left,
                ExtraGrowth = Growth, Cash = Cash, Debt = Debt, Property = Revenue * shape.Property, WorkingCapital = Revenue * shape.Stock, Cyclicality = shape.Cyclicality, Risk = Risk, Beta = Beta, Hype = Hype,
            };
            c.MarginGap = now - c.NormalMargin;
            c.Uses.AddRange(Uses);
            return c;
        }
    }

    /// <summary>What companies in one sector usually look like, as shares of their sales.</summary>
    public readonly struct SectorShape
    {
        public readonly Fix Materials, Wages, Research, Selling, Wear, Margin, Property, Stock, Cyclicality, PriceToSales;

        private SectorShape(int materials, int wages, int research, int selling, int wear, int margin, int property, int stock, int cyclicality, int priceToSales)
        {
            Materials = Fix.Ratio(materials, 100);
            Wages = Fix.Ratio(wages, 100);
            Research = Fix.Ratio(research, 100);
            Selling = Fix.Ratio(selling, 100);
            Wear = Fix.Ratio(wear, 100);
            Margin = Fix.Ratio(margin, 100);
            Property = Fix.Ratio(property, 100);
            Stock = Fix.Ratio(stock, 100);
            Cyclicality = Fix.Ratio(cyclicality, 100);
            PriceToSales = Fix.Ratio(priceToSales, 100);
        }

        public Fix AllCosts => Materials + Wages + Research + Selling + Wear;

        public static SectorShape Of(Sector sector)
        {
            switch (sector)
            {
                case Sector.Technology: return new SectorShape(10, 38, 20, 20, 6, 15, 25, 3, 80, 600);
                case Sector.Communication: return new SectorShape(25, 28, 6, 20, 8, 14, 35, 5, 80, 350);
                case Sector.ConsumerDiscretionary: return new SectorShape(55, 18, 1, 12, 4, 9, 25, 6, 130, 130);
                case Sector.ConsumerStaples: return new SectorShape(55, 14, 2, 16, 4, 9, 28, 8, 30, 140);
                case Sector.Energy: return new SectorShape(55, 12, 1, 5, 12, 12, 80, 5, 130, 120);
                case Sector.Financials: return new SectorShape(2, 48, 8, 30, 4, 25, 10, 0, 120, 330);
                case Sector.HealthCare: return new SectorShape(25, 24, 18, 18, 6, 14, 30, 10, 20, 400);
                case Sector.Industrials: return new SectorShape(52, 22, 3, 8, 4, 10, 30, 14, 130, 160);
                case Sector.Materials: return new SectorShape(50, 18, 1, 5, 8, 11, 70, 12, 130, 140);
                case Sector.RealEstate: return new SectorShape(10, 12, 0, 12, 25, 40, 600, 0, 70, 700);
                default: return new SectorShape(30, 12, 0, 5, 22, 22, 350, 0, 20, 220);
            }
        }
    }

    /// <summary>One line of business that new companies can be in.</summary>
    public sealed class LaunchBusiness
    {
        /// <summary>The second half of the name, such as "Robotics".</summary>
        public string Ending = "";
        public Sector Sector;
        public string Business = "";
        public List<GoodUse> Uses { get; } = new List<GoodUse>();
    }

    /// <summary>Share launches: a list made by hand, and the parts from which the game makes up more.</summary>
    public sealed class LaunchesSettings
    {
        /// <summary>The market the game keeps, by adding new companies as others leave.</summary>
        public int MostListed = 100;
        public List<LaunchEntry> Entries { get; } = new List<LaunchEntry>();
        public List<string> Fronts { get; } = new List<string>();
        public List<string> Backs { get; } = new List<string>();
        public List<LaunchBusiness> Businesses { get; } = new List<LaunchBusiness>();
    }

    /// <summary>Makes up new companies.</summary>
    public static class LaunchMaker
    {
        /// <param name="taken">Says whether a name, an ID or a ticker is in use.</param>
        public static LaunchEntry Make(LaunchesSettings settings, Rng rng, GameDate date, Func<string, bool> taken)
        {
            LaunchBusiness business = settings.Businesses[(int)rng.NextBelow(settings.Businesses.Count)];
            SectorShape shape = SectorShape.Of(business.Sector);
            string word = "", id = "", ticker = "";
            for (int i = 0; i < 200; i++)
            {
                word = settings.Fronts[(int)rng.NextBelow(settings.Fronts.Count)] + settings.Backs[(int)rng.NextBelow(settings.Backs.Count)];
                id = word.ToLowerInvariant();
                ticker = TickerFor(word, rng, i);
                if (!taken(id) && !taken(ticker)) break;
            }

            // Most are worth a few hundred million to a few billion dollars. Now and then a giant comes.
            Fix size = FixMath.Exp(Fix.Clamp(rng.NextNormal() * Fix.Ratio(125, 100), -Fix.Ratio(26, 10), Fix.FromInt(4)));
            Money worth = Rounded(Money.FromUnits(900_000_000) * size);
            bool losing = rng.Chance(business.Sector == Sector.Technology || business.Sector == Sector.HealthCare ? Fix.Ratio(45, 100) : Fix.Ratio(20, 100));
            Fix multiple = shape.PriceToSales * FixMath.Exp(rng.NextNormal() * Fix.Ratio(35, 100)) * (losing ? Fix.Ratio(14, 10) : Fix.One);
            Money revenue = Rounded(Money.FromCents(WideMath.MulDiv(worth.Cents, Fix.Scale, multiple.Raw)));
            Money cash = Rounded(revenue * Fix.Ratio(losing ? 60 + rng.NextBelow(60) : 8 + rng.NextBelow(20), 100));
            var entry = new LaunchEntry
            {
                Id = id, Name = word + " " + business.Ending, Ticker = ticker, Sector = business.Sector, Business = business.Business, Date = date, Valuation = worth, Revenue = revenue,
                Sold = Fix.Ratio(10 + rng.NextBelow(21), 100), Cash = cash, Debt = Rounded(revenue * (shape.Property * Fix.Ratio(rng.NextBelow(60), 100))),
                NetMargin = losing ? -Fix.Ratio(5 + rng.NextBelow(35), 100) : shape.Margin * Fix.Ratio(45 + rng.NextBelow(60), 100),
                Growth = losing ? Fix.Ratio(6 + rng.NextBelow(10), 100) : Fix.Ratio(rng.NextBelow(9), 100),
                Risk = Fix.Clamp(Fix.Ratio(20, 10) - FixMath.Ln(size) * Fix.Ratio(25, 100) + (losing ? Fix.Ratio(5, 10) : Fix.Zero), Fix.Ratio(12, 10), Fix.Ratio(32, 10)).RoundTo(Fix.Ratio(1, 10)),
                Beta = Fix.Ratio(8 + rng.NextBelow(10), 10), Hype = rng.Chance(Fix.Ratio(20, 100)) ? Fix.Ratio(10 + rng.NextBelow(12), 10) : Fix.Zero,
                Price = (12 + rng.NextBelow(26)) * 10_000L,
            };
            entry.NetMargin = Fix.Max(entry.NetMargin, entry.LowestMargin());
            entry.Uses.AddRange(business.Uses);
            return entry;
        }

        /// <summary>The first letter and three of the later ones, such as TRWT for Tarrowthwaite.</summary>
        private static string TickerFor(string word, Rng rng, int attempt)
        {
            string upper = word.ToUpperInvariant(), ticker = upper.Substring(0, 1);
            string rest = "";
            for (int i = 1; i < upper.Length; i++) if ("AEIOU".IndexOf(upper[i]) < 0) rest += upper[i];
            if (attempt == 0) return ticker + rest.Substring(0, Math.Min(3, rest.Length));
            for (int i = 0; i < 3; i++) ticker += upper[1 + (int)rng.NextBelow(upper.Length - 1)];
            return ticker;
        }

        private static Money Rounded(Money amount)
        {
            long step = 100;
            while (amount.Cents / step >= 1_000) step *= 10;
            return Money.FromCents(amount.Cents / step * step);
        }
    }
}
