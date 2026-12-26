using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    public enum Sector
    {
        Technology = 1,
        Communication = 2,
        ConsumerDiscretionary = 3,
        ConsumerStaples = 4,
        Energy = 5,
        Financials = 6,
        HealthCare = 7,
        Industrials = 8,
        Materials = 9,
        RealEstate = 10,
        Utilities = 11,
    }

    /// <summary>One good's share of what a company buys or sells.</summary>
    public readonly struct GoodUse
    {
        /// <summary>The good's place in the era's list.</summary>
        public readonly int Good;
        public readonly Fix Share;

        public GoodUse(int good, Fix share)
        {
            Good = good;
            Share = share;
        }

        internal static GoodUse Sync(StateSync s, GoodUse use) => new GoodUse(s.Value("good", use.Good), s.Value("share", use.Share));
    }

    /// <summary>One company as it stands when the era begins. Every share is a share of yearly revenue.</summary>
    public sealed class CompanySettings
    {
        public string Id = "";
        public string Name = "";
        public string Ticker = "";
        public string Business = "";
        public Sector Sector;

        /// <summary>Revenue of the last twelve months.</summary>
        public Money Revenue;
        public Fix Materials;

        /// <summary>The goods it buys, as shares of its materials. The rest is parts and wares that are not followed one by one.</summary>
        public List<GoodUse> Uses { get; } = new List<GoodUse>();

        /// <summary>The goods it makes, as shares of its sales.</summary>
        public List<GoodUse> Makes { get; } = new List<GoodUse>();

        /// <summary>The ways it carries goods at the going price, as shares of its sales. The number after the last way is storage.</summary>
        public List<GoodUse> Carries { get; } = new List<GoodUse>();
        public Fix Wages;
        public Fix Research;
        public Fix Selling;
        public Fix Depreciation;

        /// <summary>How far the profit margin is from normal today. It closes slowly.</summary>
        public Fix MarginGap;

        /// <summary>Yearly growth beyond the whole economy's. It fades slowly.</summary>
        public Fix ExtraGrowth;

        /// <summary>How strongly sales follow the economy. 1 means a 1% weaker economy costs 1% of sales.</summary>
        public Fix Cyclicality;

        /// <summary>How far this company's own fortunes swing, where 1 is typical.</summary>
        public Fix Risk;

        /// <summary>How strongly the share follows the whole market, where 1 is typical.</summary>
        public Fix Beta;

        /// <summary>How many crazes a year start around this share, on average. Zero for ordinary ones.</summary>
        public Fix Hype;
        public Money Cash;
        public Money Debt;
        public Money Property;
        public Money WorkingCapital;
        public long Shares;

        /// <summary>In ten-thousandths of a dollar.</summary>
        public long Price;

        /// <summary>The share of normal profit paid out as dividends.</summary>
        public Fix Payout;

        /// <summary>One that can be given another name without changing the era pack.</summary>
        internal CompanySettings Copy() => (CompanySettings)MemberwiseClone();

        /// <summary>The same with the ID, for a company that is not listed yet.</summary>
        public void SyncAll(StateSync s)
        {
            Id = s.Value("id", Id);
            Sync(s);
        }

        /// <summary>Everything about a company that is not in the era pack.</summary>
        internal void Sync(StateSync s)
        {
            Name = s.Value("name", Name);
            Ticker = s.Value("ticker", Ticker);
            Business = s.Value("business", Business);
            Sector = (Sector)s.Value("sector", (int)Sector);
            Revenue = s.Value("revenue", Revenue);
            Materials = s.Value("materials", Materials);
            s.List("uses", Uses, GoodUse.Sync);
            s.List("makes", Makes, GoodUse.Sync);
            s.List("carries", Carries, GoodUse.Sync);
            Wages = s.Value("wages", Wages);
            Research = s.Value("research", Research);
            Selling = s.Value("selling", Selling);
            Depreciation = s.Value("depreciation", Depreciation);
            MarginGap = s.Value("margin_gap", MarginGap);
            ExtraGrowth = s.Value("extra_growth", ExtraGrowth);
            Cyclicality = s.Value("cyclicality", Cyclicality);
            Risk = s.Value("risk", Risk);
            Beta = s.Value("beta", Beta);
            Hype = s.Value("hype", Hype);
            Cash = s.Value("cash", Cash);
            Debt = s.Value("debt", Debt);
            Property = s.Value("property", Property);
            WorkingCapital = s.Value("working_capital", WorkingCapital);
            Shares = s.Value("shares", Shares);
            Price = s.Value("price", Price);
            Payout = s.Value("payout", Payout);
        }

        /// <summary>The share of its business that is not making goods. What goes into goods is already counted in their recipes.</summary>
        public Fix OtherBusiness
        {
            get
            {
                Fix left = Fix.One;
                foreach (GoodUse made in Makes) left -= made.Share;
                return left;
            }
        }

        /// <summary>What is left of each dollar of sales after normal costs, before interest and tax.</summary>
        public Fix NormalMargin => Fix.One - Materials - Wages - Research - Selling - Depreciation;
    }

    public sealed class CompaniesSettings
    {
        /// <summary>The extra yearly return people want for owning shares instead of safe bonds.</summary>
        public Fix SharePremium;

        /// <summary>What can happen to them over weeks, or null for nothing.</summary>
        public StoriesSettings? Stories;
        public List<CompanySettings> Companies { get; } = new List<CompanySettings>();
    }
}
