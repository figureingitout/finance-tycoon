using Tycoon.Sim.Core;

namespace Tycoon.Sim.Firms
{
    /// <summary>One quarter of a private business. Costs are positive numbers.</summary>
    public sealed class FirmReport
    {
        public int Year;
        public int Quarter;

        // Income statement
        public Money Sales;

        /// <summary>Materials, parts and fuels used up, at what they cost.</summary>
        public Money Goods;
        public Money OtherMaterials;
        public Money Wages;
        public Money Manager;
        public Money Rent;
        public Money Marketing;
        public Money Research;
        public Money Wear;
        public Money Interest;

        /// <summary>One-time losses, such as from closing a site.</summary>
        public Money OneTime;
        public Money Tax;

        // Cash flow
        public Money AddedStock;
        public Money Invested;
        public Money Borrowed;
        public Money PaidIn;
        public Money PaidOut;
        public Money AddedBills;

        // Balance sheet at the end of the quarter
        public Money Cash;
        public Money Stock;
        public Money Property;
        public Money Debt;
        public Money Bills;

        /// <summary>The share of what the sites could make that was sold.</summary>
        public Fix Busy;

        public Money Costs => Goods + OtherMaterials + Wages + Manager + Rent + Marketing + Research + Wear;
        public Money OperatingProfit => Sales - Costs;
        public Money BeforeTax => OperatingProfit - Interest - OneTime;
        public Money Profit => BeforeTax - Tax;
        public Money Equity => Cash + Stock + Property - Debt - Bills;

        /// <summary>How much the bank balance changed.</summary>
        public Money CashChange => Profit + Wear + OneTime - AddedStock - Invested + Borrowed + PaidIn - PaidOut + AddedBills;

        internal static FirmReport Sync(StateSync s, FirmReport r)
        {
            r ??= new FirmReport();
            r.Year = s.Value("year", r.Year);
            r.Quarter = s.Value("quarter", r.Quarter);
            r.Sales = s.Value("sales", r.Sales);
            r.Goods = s.Value("goods", r.Goods);
            r.OtherMaterials = s.Value("other_materials", r.OtherMaterials);
            r.Wages = s.Value("wages", r.Wages);
            r.Manager = s.Value("manager", r.Manager);
            r.Rent = s.Value("rent", r.Rent);
            r.Marketing = s.Value("marketing", r.Marketing);
            r.Research = s.Value("research", r.Research);
            r.Wear = s.Value("wear", r.Wear);
            r.Interest = s.Value("interest", r.Interest);
            r.OneTime = s.Value("one_time", r.OneTime);
            r.Tax = s.Value("tax", r.Tax);
            r.AddedStock = s.Value("added_stock", r.AddedStock);
            r.Invested = s.Value("invested", r.Invested);
            r.Borrowed = s.Value("borrowed", r.Borrowed);
            r.PaidIn = s.Value("paid_in", r.PaidIn);
            r.PaidOut = s.Value("paid_out", r.PaidOut);
            r.AddedBills = s.Value("added_bills", r.AddedBills);
            r.Cash = s.Value("cash", r.Cash);
            r.Stock = s.Value("stock", r.Stock);
            r.Property = s.Value("property", r.Property);
            r.Debt = s.Value("debt", r.Debt);
            r.Bills = s.Value("bills", r.Bills);
            r.Busy = s.Value("busy", r.Busy);
            return r;
        }
    }
}
