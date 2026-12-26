using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>One quarter of a company's results. Costs are positive numbers.</summary>
    public sealed class Statement
    {
        public int Year;
        public int Quarter;

        /// <summary>When the public saw it.</summary>
        public GameDate Published;

        // Income statement
        public Money Revenue;
        public Money Materials;
        public Money Wages;
        public Money Research;
        public Money Selling;
        public Money Depreciation;

        /// <summary>What an accident, a court ruling or a fraud cost. Nearly always zero.</summary>
        public Money OneTime;
        public Money Interest;
        public Money Tax;

        // Cash flow
        public Money AddedWorkingCapital;
        public Money Invested;
        public Money Borrowed;
        public Money Dividends;
        public Money Buybacks;

        // Balance sheet at the end of the quarter
        public Money Cash;
        public Money WorkingCapital;
        public Money Property;
        public Money Debt;
        public Money Equity;
        public long Shares;

        // What analysts expected just before it came out
        public Money ExpectedRevenue;
        public Money ExpectedProfit;

        public Money OperatingProfit => Revenue - Materials - Wages - Research - Selling - Depreciation - OneTime;

        /// <summary>What the business itself earned, without what will not happen again.</summary>
        public Money UsualProfit => OperatingProfit + OneTime;
        public Money BeforeTax => OperatingProfit - Interest;
        public Money Profit => BeforeTax - Tax;
        public Money OperatingCash => Profit + Depreciation - AddedWorkingCapital;
        public Money FreeCash => OperatingCash - Invested;
        public Money Assets => Cash + WorkingCapital + Property;

        /// <summary>In ten-thousandths of a dollar.</summary>
        public long ProfitPerShare => PerShare(Profit, Shares);
        public long ExpectedPerShare => PerShare(ExpectedProfit, Shares);

        public static long PerShare(Money amount, long shares) => shares <= 0 ? 0 : WideMath.MulDiv(amount.Cents, 100, shares);

        public static Statement Sync(StateSync s, Statement r)
        {
            r ??= new Statement();
            r.Year = s.Value("year", r.Year);
            r.Quarter = s.Value("quarter", r.Quarter);
            r.Published = s.Value("published", r.Published);
            r.Revenue = s.Value("revenue", r.Revenue);
            r.Materials = s.Value("materials", r.Materials);
            r.Wages = s.Value("wages", r.Wages);
            r.Research = s.Value("research", r.Research);
            r.Selling = s.Value("selling", r.Selling);
            r.Depreciation = s.Value("depreciation", r.Depreciation);
            r.OneTime = s.Value("one_time", r.OneTime);
            r.Interest = s.Value("interest", r.Interest);
            r.Tax = s.Value("tax", r.Tax);
            r.AddedWorkingCapital = s.Value("added_working_capital", r.AddedWorkingCapital);
            r.Invested = s.Value("invested", r.Invested);
            r.Borrowed = s.Value("borrowed", r.Borrowed);
            r.Dividends = s.Value("dividends", r.Dividends);
            r.Buybacks = s.Value("buybacks", r.Buybacks);
            r.Cash = s.Value("cash", r.Cash);
            r.WorkingCapital = s.Value("working_capital", r.WorkingCapital);
            r.Property = s.Value("property", r.Property);
            r.Debt = s.Value("debt", r.Debt);
            r.Equity = s.Value("equity", r.Equity);
            r.Shares = s.Value("shares", r.Shares);
            r.ExpectedRevenue = s.Value("expected_revenue", r.ExpectedRevenue);
            r.ExpectedProfit = s.Value("expected_profit", r.ExpectedProfit);
            return r;
        }
    }
}
