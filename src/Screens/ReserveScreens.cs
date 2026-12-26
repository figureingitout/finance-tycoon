using System;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>The Central Bank, what happened to companies that could not pay, and loans of last resort.</summary>
    internal sealed class ReserveScreens
    {
        private const int CasesShown = 6, NoticesShown = 12;

        private readonly ScreenKit _kit;
        private string _about = "", _amount = "";
        private bool _allNotices;

        public ReserveScreens(ScreenKit kit) { _kit = kit; }

        public void Reset()
        {
            _about = _amount = "";
            _allNotices = false;
        }

        public static string CaseName(CaseKind kind) => kind == CaseKind.Rescue ? "Rescued by the Central Bank" : kind == CaseKind.Reorganization ? "Debt cut in bankruptcy court" : "Closed and sold off";

        private static string Name(Creditor who)
        {
            switch (who)
            {
                case Creditor.Court: return "Court and lawyers";
                case Creditor.Workers: return "Workers";
                case Creditor.CentralBank: return "The Central Bank";
                case Creditor.Secured: return "Lenders with property behind their loans";
                case Creditor.Suppliers: return "Suppliers with unpaid bills";
                case Creditor.Lenders: return "Bondholders and other lenders";
                default: return "Shareholders";
            }
        }

        // ---- The Central Bank -------------------------------------------------------------------------------

        public async Task AddReserveAsync(Page page)
        {
            ReserveView bank = await _kit.Game.GetReserveAsync();
            page.Title = "The Central Bank";
            page.Add("rate", new HeroItem { Label = "Base rate", Value = Words.Percent(bank.BaseRate, "0.00"), Note = "Every other interest rate starts from this one" });
            page.Text("about", "It keeps prices steady and people in work, mostly by moving the base rate. In hard times it also buys bonds with new money, and lends to those whom ordinary lenders turn away.");
            page.Heading("Its books", _kit.Term("money_supply"));
            page.Add("books", new FiguresItem()
                .Add("Money it has made", Words.Short(bank.Made), _kit.Term("money_supply")).Add("Government bonds", Words.Short(bank.Bonds), _kit.Term("bond_buying"))
                .Add("Loans", Words.Short(bank.Lent), _kit.Term("last_lender")).Add("Shares from rescues", Words.Short(bank.SharesCost), _kit.Term("rescue"))
                .Add("Losses not made good", Words.Short(bank.Losses)).Add("Paid to the government", Words.Short(bank.ToGovernment)));
            page.Text("bonds", "The bonds are " + Words.Percent(bank.BondsPart, "0") + " of what the country makes in a year. " + (bank.Goal > Fix.Zero ? "It is buying more, up to " + Words.Percent(bank.Goal, "0") + " beyond the usual, to push interest rates down." : "It is not buying more than usual."));

            page.Heading("Loans");
            foreach (ReserveLoanView loan in bank.Loans)
            {
                page.Add("loan " + loan.Number, new RowItem
                {
                    Title = loan.Mine && loan.Kind == BorrowerKind.Person ? "You" : loan.Name, Detail = (loan.IsRescue ? "Part of a rescue. Since " : "Since ") + loan.Began.Words + ", at " + Words.Percent(loan.Rate), Value = Words.Short(loan.Left), Note = "of " + Words.Short(loan.Lent), NoteTone = Tone.Quiet,
                    Tap = loan.Kind == BorrowerKind.Bank ? _kit.Go("Open", "Open " + loan.Name, "bank:" + loan.Borrower) : loan.CompanyId.Length > 0 ? _kit.Go("Open", "Open " + loan.Name, "company:" + loan.CompanyId) : !loan.Mine ? null
                        : loan.Kind == BorrowerKind.Firm ? _kit.Go("Open", "Open " + loan.Name, "firmmoney:" + loan.Borrower) : _kit.Go("Open", "Open the lot behind this loan", "lot:" + loan.Lot),
                });
            }
            if (bank.Loans.Count == 0) page.Text("no-loans", "Nobody owes it money right now.");
            foreach (ReserveStakeView stake in bank.Stakes)
            {
                page.Add("stake " + (stake.Bank > 0 ? "bank " + stake.Bank : stake.CompanyId), new RowItem
                {
                    Title = "Owns " + Words.Percent(stake.Part) + " of " + stake.Name, Detail = "From a rescue on " + stake.Since.Words + ". " + (stake.Bank > 0 ? "It sells this part once the bank is sound." : "It sells these shares bit by bit."), Value = Words.Short(stake.Worth), Note = "cost " + Words.Short(stake.Cost), NoteTone = Tone.Quiet,
                    Tap = _kit.Go("Open", "Open " + stake.Name, stake.Bank > 0 ? "bank:" + stake.Bank : "company:" + stake.CompanyId),
                });
            }

            page.Add("banks", new RowItem { Icon = "companies", Title = "Banks", Detail = "The rules for them, and how they are doing", Tap = _kit.Go("Open", "Open the page about banks", "banks") });
            page.Heading("Companies that could not pay", bank.Cases.Count > CasesShown ? _kit.Go("See all", "See every bankruptcy and rescue", "cases") : null);
            for (int i = 0; i < Math.Min(CasesShown, bank.Cases.Count); i++) AddCaseRow(page, bank.Cases[i]);
            if (bank.Cases.Count == 0) page.Text("no-cases", "None so far.");

            page.Heading("What it announced");
            for (int i = 0; i < Math.Min(_allNotices ? bank.Notices.Count : NoticesShown, bank.Notices.Count); i++) page.Row("notice " + i, bank.Notices[i].Text, bank.Notices[i].Date.Words);
            if (bank.Notices.Count == 0) page.Text("no-notices", "Nothing special. Rate decisions are on the page about the economy.");
            if (bank.Notices.Count > NoticesShown) page.Actions("notices", PageButton.Do(_allNotices ? "Show fewer" : "Show all", _allNotices ? "Show only the newest announcements" : "Show all announcements", () => { _allNotices = !_allNotices; return ""; }, ButtonStyle.Quiet));
            page.Actions("economy", _kit.Go("The economy", "Open the economy", "economy", ButtonStyle.Quiet));
        }

        public async Task AddCasesAsync(Page page)
        {
            page.Title = "Companies that could not pay";
            ReserveView bank = await _kit.Game.GetReserveAsync();
            foreach (CaseView item in bank.Cases) AddCaseRow(page, item);
            if (bank.Cases.Count == 0) page.Text("none", "None so far.");
        }

        private void AddCaseRow(Page page, CaseView item) =>
            page.Add("case " + item.Case.Number, new RowItem
            {
                Title = item.Name, Detail = CaseName(item.Case.Kind) + "\n" + item.Case.Began.Words, Value = Words.Short(item.Case.DebtBefore) + " owed", Note = item.Case.IsOver ? "" : "Until " + item.Case.Ends.Words, NoteTone = Tone.Warning,
                Tap = _kit.Go("Open", "Open the report about " + item.Name, "case:" + item.Case.Number),
            });

        // ---- One bankruptcy or rescue -----------------------------------------------------------------------

        public async Task AddCaseAsync(Page page, string number)
        {
            CaseView? view = int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int wanted) ? await _kit.Game.GetCaseAsync(wanted) : null;
            page.Title = view == null ? "Report" : view.Name;
            if (view == null)
            {
                page.Text("gone", "This report is too old to be kept.");
                return;
            }
            CourtCase c = view.Case;
            bool closing = c.Kind == CaseKind.Closing, rescue = c.Kind == CaseKind.Rescue;
            page.Subtitle = CaseName(c.Kind);
            page.Text("what", closing ? "It could not pay its lenders, and its business was not worth going on with. Everything it owned is sold. Each group is paid in full before the next one gets anything."
                : rescue ? "It could not pay its lenders, and too many people and companies depend on it. The Central Bank steps in, and the old shareholders pay for it with most of their part."
                : "It could not pay its lenders, but its business earns money. A court cuts the debt, and the lenders get most of the company in return. It goes on working.", Tone.Normal);
            page.Actions("terms", _kit.Sheet("How this works", "How this works", rescue ? "term:rescue" : "term:bankrupt_company", ButtonStyle.Quiet));
            page.Add("dates", new FiguresItem().Add("It began", c.Began.Words).Add(closing ? "Last day of its shares" : "New start", c.Ends.Words)
                .Add("Debt before", Words.Short(c.DebtBefore), _kit.Term("debt_cut")).Add("Debt after", closing ? "None" : Words.Short(c.DebtAfter))
                .Add(closing ? "What everything brings" : "What it is worth now", Words.Short(c.Worth)).Add("One old share gets", c.PerShare <= 0 ? "Nothing" : "About " + Words.Price(c.PerShare)));

            page.Heading("Who gets what");
            foreach (CaseLine line in c.Lines)
            {
                bool owners = line.Who == Creditor.Shareholders;
                Fix part = line.Owed > Money.Zero ? Fix.Min(Fix.One, Fix.Ratio(line.Got.Cents, line.Owed.Cents)) : Fix.Zero;
                page.Add("line " + (int)line.Who, new RowItem
                {
                    Title = Name(line.Who), Detail = owners ? (closing ? "They are last in line" : "They keep about " + Words.Percent(c.Kept) + " of the company") : "Owed " + Words.Short(line.Owed), Value = line.Got <= Money.Zero ? "Nothing" : Words.Short(line.Got),
                    Note = owners || line.Owed <= Money.Zero ? "" : Words.Percent(part, "0") + " of it", NoteTone = Tone.Quiet, Meter = owners ? -1 : (double)part.ToDecimal(),
                });
            }
            page.Text("lines-mean", closing ? "Suppliers and lenders without property behind their loans stand level: each gets the same part of what is owed."
                : rescue ? "The Central Bank lends " + Words.Short(c.Loan) + " and pays " + Words.Short(c.ForShares) + " for new shares. That pays off part of the debt." : "Lenders get new loans and most of the shares instead of cash.");

            page.Heading("Workers");
            page.Text("workers", c.WorkersLeft <= 0 ? "All " + Words.Number(c.Workers) + " keep their jobs." : c.WorkersLeft >= c.Workers ? "All " + Words.Number(c.Workers) + " lose their jobs." : Words.Number(c.WorkersLeft) + " of " + Words.Number(c.Workers) + " lose their jobs.", Tone.Normal);
            if (view.MyShares != 0 && !c.IsOver)
            {
                Money worth = Money.FromCents((long)Math.Min(long.MaxValue, Math.Abs((decimal)view.MyShares) * c.PerShare / 100));
                page.Heading("Your shares");
                page.Text("mine", view.MyShares > 0 ? "You own " + Words.Count(view.MyShares, "share") + ". On " + c.Ends.Words + " they are worth " + (worth <= Money.Zero ? "nothing." : "about " + Words.Money(worth) + ".")
                    : "You are short " + Words.Count(-view.MyShares, "share") + ". On " + c.Ends.Words + " buying them back costs " + (worth <= Money.Zero ? "nothing." : "about " + Words.Money(worth) + "."), Tone.Normal);
            }
            page.Actions("company", _kit.Go("Open the company", "Open " + view.Name, "company:" + view.CompanyId));
        }

        // ---- A loan of last resort --------------------------------------------------------------------------

        /// <param name="about">"firm:" or "lot:", and its number.</param>
        public async Task AddAskAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            bool firm = parts[0] == "firm";
            int number = parts.Length == 2 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int typed) ? typed : -1;
            ReserveOfferView? offer = firm ? await _kit.Game.GetReserveOfferForFirmAsync(number) : await _kit.Game.GetReserveOfferForLotAsync(number);
            page.Title = "Ask the Central Bank";
            if (offer == null)
            {
                page.Text("gone", firm ? "This business is not yours." : "This lot is not yours.");
                return;
            }
            page.Subtitle = offer.Name;
            if (_about != about)
            {
                _about = about;
                _amount = Words.Typed(offer.Most);
            }
            page.Text("about", firm ? "A loan of last resort, for a business that ordinary lenders turn away. Something it owns must stand behind the loan. You cannot take money out until it is repaid."
                : "A loan of last resort on a lot you own, when ordinary banks lend less. If you miss payments for long, the lot is sold.", Tone.Normal);
            if (offer.Owed > Money.Zero) page.Add("owed", new FiguresItem().Add("Already owed to it", Words.Money(offer.Owed)).Add("Paid back each month", Words.Money(offer.Payment)));
            if (offer.Refusal.Length > 0)
            {
                page.Text("refused", offer.Refusal, Tone.Normal);
                return;
            }
            page.Add("terms", new FiguresItem().Add("The most it lends", Words.Money(offer.Most)).Add("Interest", Words.Percent(offer.Rate, "0.00") + " a year", _kit.Term("interest_rate")).Add("Paid back over", offer.Months / 12 + " years"));
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 16, Typed = text => _amount = text });
            page.Footer.Add(new PageButton("Take the loan", "Take the loan from the Central Bank", () => Words.TryMoney(_amount, out Money amount)
                ? _kit.AskAsync("reserve_loan", async () => (await _kit.SubmitAsync(firm ? (Command)new AskReserveForFirm(number, amount) : new AskReserveForLot(number, amount))).Message) : Task.FromResult(Words.BadMoney), ButtonStyle.Main));
        }
    }
}
