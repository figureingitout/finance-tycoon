using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;

namespace Tycoon.Screens
{
    /// <summary>
    /// The full books of a company as one sheet: profit and loss, cash flow and balance sheet, side by side for several
    /// quarters or years. Costs carry a minus, so every column can be added up by hand.
    /// </summary>
    internal sealed class SheetScreens
    {
        private const int ColumnsShown = 3;
        private const int QuartersInYear = 4;

        private readonly ScreenKit _kit;
        private bool _years;
        private string _subject = "";
        private int _skipped;

        public SheetScreens(ScreenKit kit) => _kit = kit;

        public void Reset()
        {
            _years = false;
            _subject = "";
            _skipped = 0;
        }

        /// <summary>One quarter or one year. Quarters are oldest first.</summary>
        private sealed class Period<T>
        {
            public string Name = "";
            public string Spoken = "";
            public List<T> Quarters = new List<T>();

            /// <summary>The quarter before, if it is still kept.</summary>
            public T? Before;
            public T Last => Quarters[Quarters.Count - 1];

            public Money Sum(Func<T, Money> part)
            {
                Money sum = Money.Zero;
                foreach (T quarter in Quarters) sum += part(quarter);
                return sum;
            }
        }

        /// <summary>A listed company.</summary>
        public async Task AddCompanyAsync(Page page, string id)
        {
            CompanyView company = (await _kit.Game.GetCompanyAsync(id))!;
            page.Title = company.Quote.Name;
            List<Period<Statement>> shown = Choose(page, "sheet " + id, company.Statements, q => q.Year, q => q.Quarter);
            if (shown.Count == 0) return;

            TableItem profit = Table(page, "Profit and loss", shown);
            Add(profit, shown, "Sales", q => q.Revenue, RowKind.Always);
            Add(profit, shown, "Materials", q => -q.Materials);
            Add(profit, shown, "Wages", q => -q.Wages);
            Add(profit, shown, "Research", q => -q.Research);
            Add(profit, shown, "Selling and other", q => -q.Selling);
            Add(profit, shown, "Wear and tear", q => -q.Depreciation);
            Add(profit, shown, "Accidents, fines and failed projects", q => -q.OneTime);
            Add(profit, shown, "Operating profit", q => q.OperatingProfit, RowKind.Total);
            Add(profit, shown, "Interest", q => -q.Interest);
            Add(profit, shown, "Profit before tax", q => q.BeforeTax, RowKind.Total);
            Add(profit, shown, "Tax", q => -q.Tax);
            Add(profit, shown, "Profit", q => q.Profit, RowKind.Total);
            AddMargin(profit, shown, q => q.Profit, q => q.Revenue);
            profit.Add("Profit per share", shown.ConvertAll(p => Words.Price(Statement.PerShare(p.Sum(q => q.Profit), p.Last.Shares))));

            TableItem cash = Table(page, "Cash flow", shown);
            Add(cash, shown, "Profit", q => q.Profit, RowKind.Always);
            Add(cash, shown, "Wear and tear, not paid in cash", q => q.Depreciation);
            Add(cash, shown, "Tied up in the business", q => -q.AddedWorkingCapital);
            Add(cash, shown, "Cash from the business", q => q.OperatingCash, RowKind.Total);
            Add(cash, shown, "Invested", q => -q.Invested);
            Add(cash, shown, "Borrowed, less paid back", q => q.Borrowed);
            Add(cash, shown, "Dividends", q => -q.Dividends);
            Add(cash, shown, "Own shares bought or sold", q => -q.Buybacks);
            Func<Statement, Money> flow = q => q.FreeCash + q.Borrowed - q.Dividends - q.Buybacks;
            AddCashChange(cash, shown, flow, q => q.Cash);

            TableItem balance = Table(page, "Balance sheet", shown);
            AddLast(balance, shown, "Cash", q => q.Cash, RowKind.Always);
            AddLast(balance, shown, "Working money", q => q.WorkingCapital);
            AddLast(balance, shown, "Property", q => q.Property);
            AddLast(balance, shown, "Everything it has", q => q.Assets, RowKind.Total);
            AddLast(balance, shown, "Debt", q => -q.Debt);
            AddLast(balance, shown, "Left for owners", q => q.Equity, RowKind.Total);
            page.Text("note", Words.Disclaimer);
        }

        /// <summary>A private business, such as one the player owns.</summary>
        public void AddFirm(Page page, FirmView firm)
        {
            page.Title = firm.Quote.Name;
            List<Period<FirmReport>> shown = Choose(page, "firmsheet " + firm.Quote.Number, firm.Reports, q => q.Year, q => q.Quarter);
            if (shown.Count == 0) return;

            TableItem profit = Table(page, "Profit and loss", shown);
            Add(profit, shown, "Sales", q => q.Sales, RowKind.Always);
            Add(profit, shown, "Materials", q => -q.Goods);
            Add(profit, shown, "Other wares and parts", q => -q.OtherMaterials);
            Add(profit, shown, "Wages", q => -q.Wages);
            Add(profit, shown, "Manager", q => -q.Manager);
            Add(profit, shown, "Rent and energy", q => -q.Rent);
            Add(profit, shown, "Marketing", q => -q.Marketing);
            Add(profit, shown, "Improving the product", q => -q.Research);
            Add(profit, shown, "Wear and tear", q => -q.Wear);
            Add(profit, shown, "Operating profit", q => q.OperatingProfit, RowKind.Total);
            Add(profit, shown, "Interest", q => -q.Interest);
            Add(profit, shown, "One-time losses", q => -q.OneTime);
            Add(profit, shown, "Dividends and interest", q => q.Dividends);
            Add(profit, shown, "Gains and losses on investments", q => q.Gains);
            Add(profit, shown, "Paid by its businesses", q => q.FromOwned);
            Add(profit, shown, "Profit before tax", q => q.BeforeTax, RowKind.Total);
            Add(profit, shown, "Tax", q => -q.Tax);
            Add(profit, shown, "Profit", q => q.Profit, RowKind.Total);
            AddMargin(profit, shown, q => q.Profit, q => q.Sales);

            string who = firm.Quote.Holder.Length > 0 || !firm.Quote.Mine ? "its owner" : "you";
            TableItem cash = Table(page, "Cash flow", shown);
            Add(cash, shown, "Profit", q => q.Profit, RowKind.Always);
            Add(cash, shown, "Wear and tear, not paid in cash", q => q.Wear);
            Add(cash, shown, "One-time losses, not paid in cash", q => q.OneTime);
            Add(cash, shown, "Put into investments, less what came back", q => -q.AddedInvestments);
            Add(cash, shown, "Put into the store", q => -q.AddedStock);
            Add(cash, shown, "Bills not paid yet", q => q.AddedBills);
            Add(cash, shown, "Spent on sites and machines", q => -q.Invested);
            Add(cash, shown, "Borrowed, less paid back", q => q.Borrowed);
            Add(cash, shown, "Put in by " + who, q => q.PaidIn);
            Add(cash, shown, "Paid out to " + who, q => -q.PaidOut);
            AddCashChange(cash, shown, q => q.CashChange, q => q.Cash);

            TableItem balance = Table(page, "Balance sheet", shown);
            AddLast(balance, shown, "Cash", q => q.Cash, RowKind.Always);
            AddLast(balance, shown, "Materials", q => q.Stock);
            AddLast(balance, shown, "Sites and machines", q => q.Property);
            AddLast(balance, shown, "Shares and businesses, at cost", q => q.Investments);
            AddLast(balance, shown, "Everything it has", q => q.Cash + q.Stock + q.Property + q.Investments, RowKind.Total);
            AddLast(balance, shown, "Loan", q => -q.Debt);
            AddLast(balance, shown, "Unpaid bills", q => -q.Bills);
            AddLast(balance, shown, "Left for the owner", q => q.Equity, RowKind.Total);
        }

        // ---- Which columns ----------------------------------------------------------------------------------

        /// <summary>Adds the choices and returns the columns to show, newest first.</summary>
        /// <param name="newestFirst">All published quarters.</param>
        private List<Period<T>> Choose<T>(Page page, string subject, List<T> newestFirst, Func<T, int> year, Func<T, int> quarter) where T : class
        {
            if (subject != _subject)
            {
                _subject = subject;
                _skipped = 0;
            }
            page.Subtitle = "Profit and loss, cash flow and balance sheet";
            if (newestFirst.Count == 0)
            {
                page.Text("none", "The first results have not been published yet.");
                return new List<Period<T>>();
            }

            var chips = page.Add("periods", new ChipsItem());
            foreach ((string label, bool years) in new[] { ("Quarters", false), ("Years", true) })
            {
                bool wanted = years;
                PageButton chip = PageButton.Do(label, "Show " + label.ToLowerInvariant(), () =>
                {
                    _years = wanted;
                    _skipped = 0;
                    return "";
                });
                chip.Selected = _years == years;
                chips.Choices.Add(chip);
            }

            List<Period<T>> all = _years ? Years(newestFirst, year, quarter) : Quarters(newestFirst, year, quarter);
            if (all.Count == 0)
            {
                page.Text("none", "There is no full year of results yet. A year shows up here once all four quarters are published.");
                return all;
            }
            _skipped = Math.Max(0, Math.Min(_skipped, all.Count - ColumnsShown));
            int skipped = _skipped;
            if (skipped + ColumnsShown < all.Count) page.Footer.Add(Turn("Older", "Show older results", skipped + ColumnsShown));
            if (skipped > 0) page.Footer.Add(Turn("Newer", "Show newer results", skipped - ColumnsShown));
            return all.GetRange(skipped, Math.Min(ColumnsShown, all.Count - skipped));
        }

        private PageButton Turn(string label, string spoken, int skipped)
        {
            PageButton button = PageButton.Do(label, spoken, () => { _skipped = skipped; return ""; });
            button.Style = ButtonStyle.Second;
            return button;
        }

        private static List<Period<T>> Quarters<T>(List<T> newestFirst, Func<T, int> year, Func<T, int> quarter) where T : class
        {
            var all = new List<Period<T>>();
            for (int i = 0; i < newestFirst.Count; i++)
            {
                T q = newestFirst[i];
                all.Add(new Period<T>
                {
                    Name = "Q" + quarter(q) + " " + year(q), Spoken = "Quarter " + quarter(q) + " of " + year(q), Quarters = { q }, Before = i + 1 < newestFirst.Count ? newestFirst[i + 1] : null,
                });
            }
            return all;
        }

        /// <summary>Only full years, so that they can be compared.</summary>
        private static List<Period<T>> Years<T>(List<T> newestFirst, Func<T, int> year, Func<T, int> quarter) where T : class
        {
            var all = new List<Period<T>>();
            for (int i = 0; i + QuartersInYear <= newestFirst.Count; i++)
            {
                if (quarter(newestFirst[i]) != QuartersInYear || quarter(newestFirst[i + QuartersInYear - 1]) != 1 || year(newestFirst[i]) != year(newestFirst[i + QuartersInYear - 1])) continue;
                string name = year(newestFirst[i]).ToString(CultureInfo.InvariantCulture);
                List<T> quarters = newestFirst.GetRange(i, QuartersInYear);
                quarters.Reverse();
                all.Add(new Period<T> { Name = name, Spoken = name, Quarters = quarters, Before = i + QuartersInYear < newestFirst.Count ? newestFirst[i + QuartersInYear] : null });
            }
            return all;
        }

        // ---- Lines ------------------------------------------------------------------------------------------

        private enum RowKind
        {
            /// <summary>Left out while it is zero in every column.</summary>
            Normal = 0,
            Always = 1,
            Total = 2,
        }

        private static TableItem Table<T>(Page page, string title, List<Period<T>> shown)
        {
            page.Heading(title);
            return page.Add("table " + title, new TableItem { Title = title, Columns = shown.ConvertAll(p => p.Name), SpokenColumns = shown.ConvertAll(p => p.Spoken) });
        }

        private static void Add<T>(TableItem table, List<Period<T>> shown, string label, Func<T, Money> part, RowKind kind = RowKind.Normal) =>
            AddAmounts(table, label, shown.ConvertAll(p => p.Sum(part)), kind);

        private static void AddLast<T>(TableItem table, List<Period<T>> shown, string label, Func<T, Money> part, RowKind kind = RowKind.Normal) =>
            AddAmounts(table, label, shown.ConvertAll(p => part(p.Last)), kind);

        private static void AddAmounts(TableItem table, string label, List<Money> amounts, RowKind kind)
        {
            if (kind == RowKind.Normal && amounts.TrueForAll(amount => amount == Money.Zero)) return;
            table.Add(label, amounts.ConvertAll(Words.Short), kind == RowKind.Total);
        }

        private static void AddMargin<T>(TableItem table, List<Period<T>> shown, Func<T, Money> profit, Func<T, Money> sales) =>
            table.Add("Profit out of each $100 of sales", shown.ConvertAll(p =>
            {
                Money sold = p.Sum(sales);
                if (sold <= Money.Zero) return "None";
                decimal part = (decimal)p.Sum(profit).Cents / sold.Cents * 100m;
                return part <= -1_000m ? "Under -$999" : Words.Price((long)(part * 10_000m));
            }));

        /// <summary>The last two lines: money that came another way, such as with a company it took over, and the change of the cash it has.</summary>
        private static void AddCashChange<T>(TableItem table, List<Period<T>> shown, Func<T, Money> flow, Func<T, Money> cash) where T : class
        {
            List<Money> flows = shown.ConvertAll(p => p.Sum(flow));
            List<Money> changes = new List<Money>();
            for (int i = 0; i < shown.Count; i++) changes.Add(shown[i].Before is T before ? cash(shown[i].Last) - cash(before) : flows[i]);
            var other = new List<Money>();
            for (int i = 0; i < shown.Count; i++) other.Add(changes[i] - flows[i]);
            AddAmounts(table, "Other money in or out", other, RowKind.Normal);
            AddAmounts(table, "Change in cash", changes, RowKind.Total);
        }
    }
}
