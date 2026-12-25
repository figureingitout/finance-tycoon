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

        /// <summary>What is left of each dollar of sales after normal costs, before interest and tax.</summary>
        public Fix NormalMargin => Fix.One - Materials - Wages - Research - Selling - Depreciation;
    }

    public sealed class CompaniesSettings
    {
        /// <summary>The extra yearly return people want for owning shares instead of safe bonds.</summary>
        public Fix SharePremium;
        public List<CompanySettings> Companies { get; } = new List<CompanySettings>();
    }
}
