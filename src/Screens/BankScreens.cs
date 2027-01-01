using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Banks: those of others, opening or buying one, and everything an owner decides.</summary>
    internal sealed class BankScreens
    {
        private const int OthersShown = 12, FailuresShown = 6, ReportsShown = 8, NotesShown = 6;

        private readonly ScreenKit _kit;
        private readonly BankGuideScreens _guide;

        // What is being typed or planned, and for which screen.
        private string _about = "", _amount = "", _name = "", _region = "";
        private BankPlan _plan;
        private int _months = 60, _count = 1;
        private bool _all, _onlyForSale;

        public BankScreens(ScreenKit kit, BankGuideScreens guide)
        {
            _kit = kit;
            _guide = guide;
        }

        public void Reset()
        {
            _about = _region = "";
            _all = _onlyForSale = false;
        }

        /// <summary>True the first time a screen opens for something new, so that old input does not stay.</summary>
        private bool IsNew(string about)
        {
            if (_about == about) return false;
            _about = about;
            return true;
        }

        /// <summary>Finds the bank a screen is about. Writes a sentence and returns null if the player does not have it.</summary>
        private async Task<BankView?> FindAsync(Page page, string number, bool own = true)
        {
            BankView? bank = int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int wanted) ? await _kit.Game.GetBankAsync(wanted) : null;
            if (bank != null && (bank.Quote.Mine || !own))
            {
                page.Title = bank.Quote.Name;
                return bank;
            }
            page.Title = "Bank";
            page.Text("gone", own ? "You do not own this bank any more." : "This bank does not exist any more.");
            page.Actions("others", _kit.Go("See others", "See all banks", "banks"));
            return null;
        }

        // ---- Words ------------------------------------------------------------------------------------------

        public static string StageName(BankStage stage)
        {
            switch (stage)
            {
                case BankStage.Sound: return "Enough";
                case BankStage.Warned: return "A little low";
                case BankStage.Limited: return "Lending stopped";
                case BankStage.MustRaise: return "Needs new money";
                default: return "Run by the Central Bank";
            }
        }

        private static string TrustName(Fix trust) => trust >= Fix.Ratio(90, 100) ? "High" : trust >= Fix.Ratio(75, 100) ? "Good" : trust >= BankEngine.RunBelow ? "Shaky" : "Gone";
        private static Tone TrustTone(Fix trust) => trust >= Fix.Ratio(75, 100) ? Tone.Normal : Tone.Warning;
        private static string Result(Money profit) => Words.Money(Words.Size(profit)) + (profit < Money.Zero ? " lost" : " profit");
        private static Money Round(Money amount) => Money.FromUnits(amount.Cents / 100);

        private void Row(Page page, string screen, int number, string title, string detail) =>
            page.Add(screen, new RowItem { Title = title, Detail = detail, Tap = _kit.Go("Open", "Open " + title, screen + ":" + number) });

        // ---- Lists ------------------------------------------------------------------------------------------

        /// <summary>The player's own banks, on the companies tab.</summary>
        public async Task AddOwnAsync(Page page)
        {
            BanksView banks = await _kit.Game.GetBanksAsync();
            if (!banks.Exists) return;
            page.Heading("Your banks");
            foreach (BankQuote bank in banks.Mine) AddQuote(page, _kit, bank);
            AddWaiting(page, banks);
            if (banks.Mine.Count == 0 && banks.Waiting == null) page.Text("no-banks", "You do not own a bank yet. A bank takes in savings, lends them out and lives from the difference.");
            page.Actions("banks", _kit.Go("Banks", "Open the page about banks", "banks"));
        }

        /// <summary>One bank in a list, here and in the portfolio.</summary>
        public static void AddQuote(Page page, ScreenKit kit, BankQuote bank)
        {
            string trouble = bank.IsRun ? "People are taking their money out" : bank.Stage != BankStage.Sound ? "Capital: " + StageName(bank.Stage).ToLowerInvariant() : "", asks = trouble.Length == 0 && bank.Asks ? "\nWaits for your answer" : "";
            page.Add("bank " + bank.Number, new RowItem
            {
                Icon = trouble.Length > 0 ? "alert" : asks.Length > 0 ? "help" : "", Title = bank.Name, Detail = bank.Size + " in the " + bank.Region + (trouble.Length > 0 ? "\n" + trouble : asks),
                Value = bank.Mine ? Words.Short(bank.Worth) : bank.Wanted > Money.Zero ? Words.Short(bank.Wanted) : "", Note = bank.Mine ? Words.Short(Words.Size(bank.LastProfit)) + (bank.LastProfit < Money.Zero ? " lost" : " profit") + " last quarter" : Words.Short(bank.Deposits) + " in savings",
                NoteTone = bank.Mine ? Words.ToneOf(bank.LastProfit) : Tone.Quiet, Tap = kit.Go("Open", "Open " + bank.Name, "bank:" + bank.Number),
            });
        }

        private void AddWaiting(Page page, BanksView banks)
        {
            BankApplicationView? item = banks.Waiting;
            if (item == null) return;
            string what = item.Ask == BankAsk.Open ? "Opening " + item.Name : item.Ask == BankAsk.Buy ? "Buying " + item.Name : item.Name + " becomes a " + item.Size.ToLowerInvariant();
            string money = item.Needed > Money.Zero ? " Keep " + Words.Money(item.Needed) + " in your bank account." : "";
            var card = page.Add("waiting", new CardItem
            {
                Kind = item.WaitsForMoney ? CardKind.Alert : CardKind.Step, Title = what,
                Detail = item.WaitsForMoney ? "The Central Bank said yes, but the money is missing. You need " + Words.Money(item.Needed) + " in your bank account by " + item.Answer.Words + "." : "The Central Bank answers on " + item.Answer.Words + "." + money,
            });
            card.Actions.Add(_kit.Act("Take it back", "Take the application back. The fee is not paid back", new WithdrawBankApplication(), ButtonStyle.Quiet));
        }

        public async Task AddBanksAsync(Page page)
        {
            page.Title = "Banks";
            BanksView banks = await _kit.Game.GetBanksAsync();
            if (!banks.Exists)
            {
                page.Text("none", "This game has no banks.");
                return;
            }
            page.Text("about", "A bank takes in savings, pays a little for them and lends them out for more. It must always keep enough of its own money, or people take theirs out.", Tone.Normal);
            _guide.AddOffer(page);
            _guide.AddLink(page);
            AddWaiting(page, banks);
            if (banks.Mine.Count > 0)
            {
                page.Heading("Yours");
                foreach (BankQuote bank in banks.Mine) AddQuote(page, _kit, bank);
            }
            page.Actions("open", _kit.Go("Open a bank", "Open a new bank", "openbank", banks.Mine.Count == 0 && banks.Waiting == null ? ButtonStyle.Main : ButtonStyle.Second));

            page.Heading("Other banks");
            var chips = page.Add("which", new ChipsItem());
            foreach (bool sale in new[] { false, true })
            {
                bool target = sale;
                PageButton chip = PageButton.Do(sale ? "You could buy" : "All", sale ? "Only banks you could buy" : "All banks", () => { _onlyForSale = target; _all = false; return ""; });
                chip.Selected = _onlyForSale == sale;
                chips.Choices.Add(chip);
            }
            List<BankQuote> shown = banks.Others.FindAll(bank => !_onlyForSale || bank.Wanted > Money.Zero);
            if (_onlyForSale) shown.Sort((a, b) => a.Wanted != b.Wanted ? a.Wanted.CompareTo(b.Wanted) : a.Number.CompareTo(b.Number));
            for (int i = 0; i < Math.Min(_all ? shown.Count : OthersShown, shown.Count); i++) AddQuote(page, _kit, shown[i]);
            if (shown.Count == 0) page.Text("no-others", "There is none right now.");
            if (shown.Count > OthersShown) page.Actions("more", PageButton.Do(_all ? "Show fewer" : "Show all " + shown.Count, _all ? "Show fewer banks" : "Show all banks", () => { _all = !_all; return ""; }, ButtonStyle.Quiet));

            page.Heading("The rules", _kit.Go("Central Bank", "Open the Central Bank", "reserve"));
            page.Add("rules", new FiguresItem()
                .Add("Capital needed", Words.Percent(banks.Lowest + banks.Buffer), _kit.Term("bank_capital")).Add("Cash needed", Words.Percent(banks.Reserves) + " of savings", _kit.Term("bank_reserves"))
                .Add("Savings insured up to", Words.Money(banks.InsuredLimit), _kit.Term("deposit_insurance")).Add("Usual rate for savers", Words.Percent(banks.DepositRate, "0.00")));
            page.Text("worry", banks.Worry >= Fix.Ratio(25, 100) ? "People worry about all banks right now. Weak ones can lose their savings within days." : banks.Worry >= Fix.Ratio(8, 100) ? "People are a little worried about banks." : "People trust banks in general.", banks.Worry >= Fix.Ratio(25, 100) ? Tone.Warning : Tone.Quiet);

            page.Heading("Banks that could not go on");
            for (int i = 0; i < Math.Min(FailuresShown, banks.Failures.Count); i++)
            {
                BankFailure failure = banks.Failures[i];
                page.Row("failure " + i, failure.Name, Ending(failure) + "\n" + failure.Date.Words, Words.Short(failure.Assets), _kit.Sheet("Open", "Open the report about " + failure.Name, "bankfailure:" + failure.Bank + ":" + failure.Date.DayNumber));
            }
            if (banks.Failures.Count == 0) page.Text("no-failures", "None so far.");
            page.Text("note", Words.Disclaimer);
        }

        private static string Ending(BankFailure failure) => failure.End == BankEnd.Rescued ? "Rescued by the Central Bank" : failure.End == BankEnd.Closed ? "Closed and sold off" : "Taken over by " + failure.Buyer;

        public async Task AddFailureAsync(Page page, string about)
        {
            BankFailure? found = (await _kit.Game.GetBanksAsync()).Failures.Find(item => item.Bank + ":" + item.Date.DayNumber == about);
            page.Title = found == null ? "Report" : found.Name;
            if (found == null)
            {
                page.Text("gone", "This report is too old to be kept.");
                return;
            }
            page.Subtitle = Ending(found);
            page.Text("why", "On " + found.Date.Words + " it could not go on: " + found.Why + ".", Tone.Normal);
            page.Add("figures", new FiguresItem().Add("What it had", Words.Short(found.Assets)).Add("Savings in it", Words.Short(found.Deposits)));
            page.Heading("Who paid");
            if (found.End == BankEnd.Rescued) page.Row("rescue", "The Central Bank put in", "It now owns most of the bank", Words.Short(found.FromCentralBank));
            page.Row("insurance", "Deposit insurance", "Savings up to the limit are always paid", Loss(found.FromInsurance));
            page.Row("savers", "Savers above the limit", "", Loss(found.SaversLost));
            page.Row("banks", "Other banks", "", Loss(found.BanksLost));
            page.Row("central", "The Central Bank", "", Loss(found.CentralBankLost));
            if (found.End != BankEnd.Rescued) page.Row("owner", "Left for the owner", "", found.OwnerGot > Money.Zero ? Words.Short(found.OwnerGot) : "Nothing");
        }

        private static string Loss(Money amount) => amount > Money.Zero ? Words.Short(amount) : "Nothing";

        // ---- Opening one --------------------------------------------------------------------------------------

        public async Task AddOpenAsync(Page page, string sizeId)
        {
            page.Title = "Open a bank";
            OpenBankView view = await _kit.Game.GetOpenBankAsync();
            BankSizeView? size = view.Sizes.Find(item => item.Id == sizeId);
            if (size == null)
            {
                page.Text("about", "Anyone may ask the Central Bank for a charter, at any age and with any job. It wants to see enough capital, and it looks at your past. You have " + Words.Money(view.Cash) + " in the bank.", Tone.Normal);
                foreach (BankSizeView item in view.Sizes)
                    page.Add("size " + item.Id, new RowItem { Title = item.Name, Detail = item.About, Value = Words.Short(item.Capital + item.Setup + item.Fee), Note = "to begin", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open a " + item.Name.ToLowerInvariant(), "openbank:" + item.Id) });
                AddAgainst(page, view);
                if (view.Refusal.Length > 0) page.Text("refused", view.Refusal);
                page.Text("buy", "You can also buy a bank that is already running.");
                page.Actions("others", _kit.Go("See other banks", "See banks you could buy", "banks", ButtonStyle.Quiet));
                return;
            }
            page.Subtitle = size.Name;
            page.Text("about", size.About, Tone.Normal);
            if (IsNew("openbank:" + size.Id))
            {
                _name = view.Name;
                _amount = Words.Typed(size.Capital);
                if (!view.RegionIds.Contains(_region)) _region = view.RegionIds[0];
            }
            page.Add("costs", new FiguresItem()
                .Add("Least capital", Words.Money(size.Capital), _kit.Term("bank_capital")).Add("Offices and systems", Words.Money(size.Setup)).Add("Fee to apply", Words.Money(size.Fee), _kit.Term("bank_charter"))
                .Add("Time to an answer", Words.Count(size.ReviewDays, "day")).Add("Each branch", Words.Short(size.BranchPrice)).Add("Savings near a branch", "Up to " + Words.Short(size.BranchDeposits)));
            AddAgainst(page, view);
            if (view.Refusal.Length > 0)
            {
                page.Text("refused", view.Refusal, Tone.Normal);
                return;
            }
            if (size.OneRegion)
            {
                page.Heading("Where");
                var regions = page.Add("regions", new ChipsItem());
                for (int i = 0; i < view.RegionIds.Count; i++)
                {
                    string target = view.RegionIds[i];
                    PageButton chip = PageButton.Do(view.Regions[i], "In the " + view.Regions[i], () => { _region = target; return ""; });
                    chip.Selected = _region == target;
                    regions.Choices.Add(chip);
                }
            }
            page.Add("name", new FieldItem { Label = "Name", Value = _name, MostLetters = BankEngine.LongestName, Typed = text => _name = text });
            page.Add("amount", new FieldItem { Label = "Capital in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 18, Typed = text => _amount = text, Refreshes = true });
            bool good = Words.TryMoney(_amount, out Money amount);
            page.Text("all", (good ? "In all you need " + Words.Money(amount + size.Setup + size.Fee) + ". " : "") + "You have " + Words.Money(view.Cash) + " in the bank. The fee is paid today and never comes back. The rest is paid when the Central Bank says yes. More capital lets the bank lend more.");
            page.Footer.Add(new PageButton("Apply", "Apply for a charter", () => good
                ? _kit.AskAsync("open_bank", async () => (await _kit.SubmitAsync(new ApplyForBank(size.Id, size.OneRegion ? _region : "", _name, amount))).Message) : Task.FromResult(Words.BadMoney), ButtonStyle.Main));
        }

        private static void AddAgainst(Page page, OpenBankView view)
        {
            if (view.Against.Count == 0) return;
            page.Heading("What the Central Bank holds against you");
            for (int i = 0; i < view.Against.Count; i++) page.Text("against " + i, view.Against[i], Tone.Normal);
            page.Text("against-means", "It says yes anyway if you bring more capital. The amounts here already count that.");
        }

        // ---- One bank ---------------------------------------------------------------------------------------

        public async Task AddBankAsync(Page page, string number)
        {
            BankView? bank = await FindAsync(page, number, false);
            if (bank == null) return;
            page.Subtitle = bank.Quote.Size + " in the " + bank.Quote.Region;
            if (bank.Quote.Mine) AddOwned(page, bank);
            else await AddOfOthersAsync(page, bank);
            page.Text("note", Words.Disclaimer);
        }

        private void AddOwned(Page page, BankView bank)
        {
            BankQuote quote = bank.Quote;
            int number = quote.Number;
            page.Add("worth", new HeroItem
            {
                Label = "What your part is worth", Value = Words.Money(quote.Worth), Change = Result(quote.LastProfit) + " last quarter", ChangeTone = Words.ToneOf(quote.LastProfit), Note = "You paid " + Words.Money(bank.Basis) + " so far",
            });
            AddAlerts(page, bank);
            _guide.AddOffer(page);
            if (bank.HasIdea && bank.Style != BankStyle.Own) AddIdea(page, bank, true);
            AddStyles(page, bank);
            if (bank.HasIdea && bank.Style == BankStyle.Own) AddIdea(page, bank, true);
            AddVerdict(page, bank);
            AddEarnings(page, bank);
            page.Heading("Decide");
            Row(page, "bankmoney", number, "Put money in or take it out", bank.MostOut > Money.Zero ? "You could take out " + Words.Money(Round(bank.MostOut)) : "It needs all it has right now");
            Row(page, "bankboss", number, "Who runs it", bank.ManagerLevel > 0 ? bank.Manager + ", " + Words.Money(bank.ManagerPay) + " a year" : "You, " + bank.HoursNeeded + " hours a week");
            Row(page, "bankloan", number, "Borrow from it", bank.OwedByOwner > Money.Zero ? "You owe it " + Words.Money(bank.OwedByOwner) : "A loan from your own bank");
            Row(page, "banksell", number, "Sell, rename or grow", bank.Asking > Money.Zero ? "For sale from " + Words.Money(bank.Asking) : "About " + Words.Money(quote.Worth));
            _guide.AddLink(page);
            page.Actions("advanced", _kit.Go("Advanced", "Open rates, loans, branches, exams and the books", "bankadvanced:" + number));
        }

        // ---- The one choice ---------------------------------------------------------------------------------

        public static string StyleName(BankStyle style) => style == BankStyle.Careful ? "Careful" : style == BankStyle.Balanced ? "Balanced" : style == BankStyle.Aggressive ? "Aggressive" : "As it is set now";

        private static string About(BankStyle style)
        {
            switch (style)
            {
                case BankStyle.Careful: return "Lends only to people with very good credit, and keeps a lot in cash and bonds.";
                case BankStyle.Balanced: return "Lends to people with good credit, as most banks do.";
                default: return "Lends as much as it can, also to people with fair credit, and asks more for it. Expect a warning from the Central Bank every few years.";
            }
        }

        /// <summary>A year's profit in a normal year, and what would happen to it in a deep crisis.</summary>
        private static string Crisis(BankOutlook outlook) => outlook.Crisis < Money.Zero ? "A deep crisis would cost it about " + Words.Short(-outlook.Crisis) + " in a year." : "Even a year of deep crisis would bring about " + Words.Short(outlook.Crisis) + ".";

        private static string Yearly(BankOutlook outlook) => (outlook.Normal < Money.Zero ? "-" : "") + Words.Short(Words.Size(outlook.Normal));

        private void AddStyles(Page page, BankView bank)
        {
            int number = bank.Quote.Number;
            page.Heading("How it is run");
            if (bank.Quote.Stage == BankStage.Managed)
            {
                page.Text("managed", "The Central Bank runs this bank now and decides everything.", Tone.Normal);
                return;
            }
            bool own = bank.Style == BankStyle.Own;
            if (own) page.Text("styles", "Choose one, and everything else follows from it: rates, loans, cash, bonds and checks.", Tone.Normal);
            foreach (BankStyleView item in bank.Styles)
            {
                bool chosen = bank.Style == item.Style;
                string name = StyleName(item.Style);
                page.Add("style " + name.ToLowerInvariant(), new RowItem
                {
                    Title = name, Detail = About(item.Style) + "\n" + Crisis(item.Outlook), Value = Yearly(item.Outlook), Note = "in a normal year", NoteTone = Tone.Quiet, Chosen = chosen,
                    Tap = chosen ? null : _kit.Act("Choose", "Run the bank this way: " + name + ". " + About(item.Style), new SetBankStyle(number, item.Style)),
                });
            }
            if (own)
            {
                page.Add("style own", new RowItem
                {
                    Title = StyleName(BankStyle.Own), Detail = "Its own settings, which you find under Advanced. Choosing one of the three above replaces them.\n" + Crisis(bank.Outlook), Value = Yearly(bank.Outlook), Note = "in a normal year", NoteTone = Tone.Quiet, Chosen = true,
                });
            }
            else
            {
                bool asks = bank.Control == PlanControl.Asks;
                page.Add("asks", new ToggleItem
                {
                    Title = "Ask me before each change", On = asks,
                    Detail = asks ? "Every quarter you get a suggestion. Without your yes, everything stays as it is." : "It adjusts itself every quarter, and opens new branches when it can pay for them.",
                    Tap = _kit.Act(asks ? "Turn off" : "Turn on", asks ? "Let the bank adjust itself without asking" : "Ask me before each change", new SetBankControl(number, asks ? PlanControl.Manager : PlanControl.Asks)),
                });
            }
            page.Text("foreseen", (bank.Known < Fix.Ratio(80, 100) ? "So far only " + Words.Percent(bank.Known, "0") + " of the people near its branches know the bank. The profits above are for later, when everybody does. Until then expect less, or a loss." : "The profits above are after tax, once the old loans have been replaced by new ones. That takes about three years.") + " Nobody can promise them.");
        }

        // ---- In plain words ---------------------------------------------------------------------------------

        /// <summary>How the bank would come through a deep crisis, in one sentence.</summary>
        internal static string InCrisis(BankView bank) =>
            bank.CrisisRatio >= bank.Quote.Needed ? "In a deep crisis it would still have more of its own money than it needs." : bank.CrisisRatio >= bank.StressPass ? "In a deep crisis it would run low, but it would get through."
            : "In a deep crisis it would need new money from you.";

        private static string Verdict(BankView bank) =>
            bank.Quote.Stage != BankStage.Sound || bank.Quote.IsRun ? "In trouble" : bank.CrisisRatio >= bank.Quote.Needed ? "Very safe" : bank.CrisisRatio >= bank.StressPass ? "Safe" : "Thin";

        private void AddVerdict(Page page, BankView bank)
        {
            BankQuote quote = bank.Quote;
            string verdict = Verdict(bank);
            page.Heading("How safe it is");
            page.Add("capital", new RowItem
            {
                Icon = verdict == "In trouble" ? "alert" : "", Title = verdict,
                Detail = (bank.CanLose > Money.Zero ? "It has " + Words.Short(bank.Capital) + " of its own money. It could lose " + Words.Short(bank.CanLose) + " before the Central Bank steps in." : "It has " + Words.Short(bank.Capital) + " of its own money, which is less than it needs.") + "\n" + InCrisis(bank),
                Meter = (double)Fix.Clamp(quote.Ratio / (quote.Needed * Fix.FromInt(2)), Fix.Zero, Fix.One).ToDecimal(), Tap = _kit.Sheet("What it means", "What capital means", "term:bank_capital"),
            });
            page.Add("safety", new FiguresItem()
                .Add("People trust it", quote.Trust >= Fix.Ratio(90, 100) ? "Fully" : quote.Trust >= Fix.Ratio(75, 100) ? "Mostly" : quote.Trust >= BankEngine.RunBelow ? "Less and less" : "No more", _kit.Term("bank_run"), TrustTone(quote.Trust))
                .Add("Could pay out within days", quote.Deposits <= Money.Zero ? "Everything" : BankGuideScreens.WithinDays(bank) + " of savings", _kit.Term("bank_reserves"), bank.Cash < bank.ReservesNeeded ? Tone.Warning : Tone.Normal));
        }

        private void AddEarnings(Page page, BankView bank)
        {
            page.Heading("What it earns you");
            int quarters = Math.Min(4, bank.Reports.Count);
            if (quarters == 0) page.Text("earned", "The first results come after the quarter ends.", Tone.Normal);
            else
            {
                Money profit = Money.Zero, loans = Money.Zero, bonds = Money.Zero, fees = Money.Zero;
                for (int i = 0; i < quarters; i++)
                {
                    BankReport report = bank.Reports[i];
                    profit += report.Profit;
                    loans += report.Interest - report.Losses;
                    bonds += report.BondIncome;
                    fees += report.Fees;
                }
                string period = quarters == 4 ? "the last year" : quarters == 1 ? "the last quarter" : "the last " + quarters + " quarters";
                var figures = page.Add("earnings", new FiguresItem().Add("Profit in " + period, Result(profit), _kit.Term("bank_spread"), Words.ToneOf(profit)).Add("Of that paid to you", bank.YearPaid > Money.Zero ? Words.Short(bank.YearPaid) : "Nothing"));
                if (quarters == 4 && bank.Basis > Money.Zero) figures.Add("For each $100 you put in", Words.Cents(Words.Size(Money.FromUnits(100) * Fix.Ratio(profit.Cents, bank.Basis.Cents))) + (profit < Money.Zero ? " lost" : " a year"), null, Words.ToneOf(profit));
                string most = loans >= bonds && loans >= fees ? "loans, after those that were not paid back" : bonds >= fees ? "government bonds" : "fees";
                page.Text("earned", (profit < Money.Zero ? "It did not earn enough to pay for its offices, staff and savers. " : "") + "Most of its income comes from " + most + "." + (profit > bank.YearPaid && profit > Money.Zero ? " What it does not pay out stays in the bank and lets it grow." : ""), Tone.Normal);
            }
        }

        /// <summary>Everything an owner can set or read, for those who want to.</summary>
        public async Task AddAdvancedAsync(Page page, string about)
        {
            BankView? bank = await FindAsync(page, about);
            if (bank == null) return;
            BankQuote quote = bank.Quote;
            int number = quote.Number;
            page.Subtitle = "Advanced";
            string boss = bank.Manager.Length == 0 ? "Your staff" : bank.Manager;
            Row(page, "bankplan", number, "Rates and lending", quote.Stage == BankStage.Managed ? "The Central Bank decides now" : bank.Style != BankStyle.Own ? "Set by your choice: " + StyleName(bank.Style).ToLowerInvariant()
                : bank.Control == PlanControl.Owner ? "Only you decide" : boss + (bank.Manager.Length == 0 ? (bank.Control == PlanControl.Asks ? " ask before a change" : " adjust it every quarter") : bank.Control == PlanControl.Asks ? " asks before a change" : " adjusts it every quarter"));
            Row(page, "bankbranches", number, "Branches", quote.Branches == 1 ? "1 branch" : Words.Number(quote.Branches) + " branches");
            Row(page, "bankrules", number, "Exams and rules", bank.HasStress ? "Last stress test: " + (bank.StressRatio >= bank.StressPass ? "passed" : "failed") : "First exam on " + bank.NextExam.Words);
            AddSafety(page, bank);
            AddBooks(page, bank);
            AddReports(page, bank);
        }

        private void AddAlerts(Page page, BankView bank)
        {
            BankQuote quote = bank.Quote;
            int number = quote.Number;
            if (quote.IsRun)
            {
                var card = page.Add("run", new CardItem { Kind = CardKind.Alert, Title = "People are taking their money out", Detail = "The bank can pay out " + Words.Short(bank.Cash) + " in cash, and more by selling bonds. New capital brings trust back fastest." });
                card.Actions.Add(_kit.Go("Add money", "Put money into the bank", "bankmoney:" + number, ButtonStyle.Main));
                card.Actions.Add(_kit.Sheet("What it means", "What a bank run means", "term:bank_run"));
            }
            if (quote.Stage != BankStage.Sound)
            {
                string means = quote.Stage == BankStage.Warned ? "Until capital is back it pays nothing out and lends you nothing." : quote.Stage == BankStage.Limited ? "It may not lend more until it has enough."
                    : quote.Stage == BankStage.MustRaise ? "Put the money in by " + bank.RaiseBy.Words + ". After that the Central Bank takes over." : "You get it back once capital is high enough. If that takes longer than " + bank.RaiseBy.Words + ", it is sold.";
                var card = page.Add("stage", new CardItem { Kind = CardKind.Alert, Title = quote.Stage == BankStage.Managed ? "The Central Bank runs this bank" : bank.Missing > Money.Zero ? Words.Money(bank.Missing) + " of capital is missing" : "Too little cash for too long", Detail = means });
                card.Actions.Add(_kit.Go("Add money", "Put money into the bank", "bankmoney:" + number, ButtonStyle.Main));
            }
            else if (bank.IsStopped) page.Add("stopped", new CardItem { Kind = CardKind.Alert, Title = "It may not lend more", Detail = "The Central Bank ordered this until " + bank.StoppedUntil.Words + "." });
            if (bank.Emergency > Money.Zero) page.Add("window", new CardItem { Kind = CardKind.Alert, Title = "It owes the Central Bank " + Words.Money(bank.Emergency), Detail = "An emergency loan at a high rate. The bank pays it back as soon as it has cash to spare." });
            if (bank.OwnerPart < Fix.One) page.Add("part", new CardItem { Kind = CardKind.Step, Title = "The Central Bank owns " + Words.Percent(Fix.One - bank.OwnerPart, "0") + " of it", Detail = "It rescued the bank. Once the bank is sound you can buy that part back." });
        }

        /// <summary>What the manager wants to change, with a yes and a no.</summary>
        /// <param name="link">True for only what changes, with a way to the numbers.</param>
        private void AddIdea(Page page, BankView bank, bool link)
        {
            int number = bank.Quote.Number;
            BankPlan now = bank.Plan, idea = bank.Idea;
            var lines = new List<string>();
            void Line(string what, Fix from, Fix to, string format = "0.#") { if (from != to) lines.Add(what + ": " + Signed(from, format) + " to " + Signed(to, format)); }
            Line("Rate for savers, against the market", now.DepositExtra, idea.DepositExtra, "0.00");
            foreach ((LoanKind kind, string what) in new[] { (LoanKind.Mortgage, "Home loans"), (LoanKind.Business, "Business loans"), (LoanKind.Personal, "Personal loans"), (LoanKind.Margin, "Loans on shares") })
            {
                Line(what + ", rate against the market", now.ExtraOf(kind), idea.ExtraOf(kind), "0.00");
                if (now.ShareOf(kind) != idea.ShareOf(kind)) lines.Add(what + ": " + now.ShareOf(kind) + "% to " + idea.ShareOf(kind) + "% of all loans");
            }
            if (now.LowestBand != idea.LowestBand) lines.Add("Who gets a loan: " + Bands[now.LowestBand - 1].ToLowerInvariant() + " to " + Bands[idea.LowestBand - 1].ToLowerInvariant());
            Line("Fees", now.Fees, idea.Fees);
            Line("Money lent out", now.Lend, idea.Lend);
            Line("Kept in cash", now.Cash, idea.Cash);
            if (now.BondYears != idea.BondYears) lines.Add("Length of bonds: " + Words.Count(now.BondYears, "year") + " to " + Words.Count(idea.BondYears, "year"));
            Line("Staff", now.Staff, idea.Staff);
            Line("Controls", now.Controls, idea.Controls);
            Line("Paid out to you", now.Payout, idea.Payout);
            if (bank.IdeaBranches > 0) lines.Add(bank.IdeaBranches == 1 ? "One more branch" : bank.IdeaBranches + " more branches");
            string detail = string.Join("\n", lines);
            if (link)
            {
                int settings = lines.Count - (bank.IdeaBranches > 0 ? 1 : 0);
                string branches = bank.IdeaBranches == 1 ? "open one more branch" : "open " + bank.IdeaBranches + " more branches";
                detail = settings == 0 ? char.ToUpperInvariant(branches[0]) + branches.Substring(1) + "." : "Change " + Words.Count(settings, "setting") + (bank.Style == BankStyle.Own ? "" : " to stay " + StyleName(bank.Style).ToLowerInvariant()) + (bank.IdeaBranches > 0 ? ", and " + branches : "") + ".";
            }
            var card = page.Add("idea", new CardItem { Kind = CardKind.Step, Title = (bank.Manager.Length == 0 ? "Your staff ask" : bank.Manager + " asks") + " for your yes", Detail = detail });
            card.Actions.Add(_kit.Act("Yes", "Say yes to the new plan", new AnswerBankIdea(number, true), ButtonStyle.Main));
            card.Actions.Add(_kit.Act("No", "Say no. Everything stays as it is", new AnswerBankIdea(number, false)));
            if (link) card.Actions.Add(_kit.Go("See the numbers", "See what would change, or set it yourself", "bankplan:" + number));
        }

        private static string Signed(Fix value, string format) => (value < Fix.Zero ? "-" : "") + Words.Percent(value < Fix.Zero ? -value : value, format);

        /// <summary>The figures that decide whether a bank lives.</summary>
        private void AddSafety(Page page, BankView bank)
        {
            BankQuote quote = bank.Quote;
            page.Heading("How safe it is");
            page.Add("capital", new RowItem
            {
                Title = "Capital " + Words.Percent(quote.Ratio), Detail = "At least " + Words.Percent(quote.Needed) + " is needed", Value = StageName(quote.Stage), Meter = (double)Fix.Clamp(quote.Ratio / (quote.Needed * Fix.FromInt(2)), Fix.Zero, Fix.One).ToDecimal(),
                Tap = _kit.Sheet("What it means", "What capital means", "term:bank_capital"),
            });
            page.Add("safety", new FiguresItem()
                .Add("Trust", TrustName(quote.Trust), _kit.Term("bank_run"), TrustTone(quote.Trust)).Add("Cash", Words.Short(bank.Cash), _kit.Term("bank_reserves"), bank.Cash < bank.ReservesNeeded ? Tone.Warning : Tone.Normal)
                .Add("Cash needed", Words.Short(bank.ReservesNeeded)).Add("Savings not insured", bank.Quote.Deposits <= Money.Zero ? "0%" : Words.Percent(Fix.Ratio(bank.Uninsured.Cents, bank.Quote.Deposits.Cents), "0"), _kit.Term("deposit_insurance")));
        }

        private void AddBooks(Page page, BankView bank)
        {
            page.Heading("What it has");
            foreach (BankLoansView loans in bank.Loans)
                page.Row("loans " + (int)loans.Kind, loans.Name, loans.Balance <= Money.Zero ? "None" : "Earns " + Words.Percent(loans.Rate) + ", loses " + Words.Percent(loans.Loss, "0.0#") + " a year", Words.Short(loans.Balance));
            if (bank.OwnerLoans > Money.Zero) page.Row("owner-loans", "Loans to the owner", "", Words.Short(bank.OwnerLoans));
            page.Row("bonds", "Government bonds", bank.Bonds <= Money.Zero ? "None" : "Earn " + Words.Percent(bank.BondRate) + ", run " + Words.Times(bank.BondYears) + " years" + (bank.BondGain < Money.Zero ? "\nSelling them now would lose " + Words.Short(-bank.BondGain) : ""), Words.Short(bank.Bonds));
            page.Row("cash", "Cash", "", Words.Short(bank.Cash));
            if (bank.LentToBanks > Money.Zero) page.Row("to-banks", "Lent to other banks overnight", "", Words.Short(bank.LentToBanks));
            page.Row("property", "Branches and offices", "", Words.Short(bank.Property));
            page.Heading("What it owes");
            page.Row("insured", "Insured savings", "Pays " + Words.Percent(bank.DepositRate, "0.00") + ". The usual is " + Words.Percent(bank.MarketRate, "0.00"), Words.Short(bank.Insured));
            page.Row("uninsured", "Savings above the insured limit", "The first to leave", Words.Short(bank.Uninsured));
            if (bank.OwedToBanks > Money.Zero) page.Row("from-banks", "Borrowed from other banks overnight", "", Words.Short(bank.OwedToBanks));
            if (bank.Emergency > Money.Zero) page.Row("from-reserve", "Owed to the Central Bank", "", Words.Short(bank.Emergency));
            page.Row("own", "What is left: its capital", bank.NotCounted > Money.Zero ? Words.Money(bank.NotCounted) + " of it does not count while you owe your own banks" : "", Words.Short(bank.Capital));
        }

        private void AddReports(Page page, BankView bank)
        {
            page.Heading("Results");
            if (bank.Quote.Mine) page.Row("now", "This quarter so far", "", Result(bank.Current.BeforeTax));
            for (int i = 0; i < Math.Min(ReportsShown, bank.Reports.Count); i++)
            {
                BankReport q = bank.Reports[i];
                page.Add("results " + q.Year + " " + q.Quarter, new RowItem
                {
                    Title = "Quarter " + q.Quarter + " of " + q.Year, Detail = "Capital " + Words.Percent(q.Ratio), Value = Words.Short(q.Profit), Note = q.Profit < Money.Zero ? "Loss" : "Profit", NoteTone = Words.ToneOf(q.Profit),
                    Tap = _kit.Sheet("Open", "Open these results", "bankbooks:" + bank.Quote.Number + ":" + q.Year + "-" + q.Quarter),
                });
            }
            if (bank.Reports.Count == 0) page.Text("no-reports", "The first results come after the quarter ends.");
        }

        public async Task AddReportAsync(Page page, string about)
        {
            int at = about.IndexOf(':');
            BankView? bank = await FindAsync(page, at < 0 ? about : about.Substring(0, at), false);
            if (bank == null) return;
            BankReport? q = bank.Reports.Find(item => item.Year + "-" + item.Quarter == about.Substring(at + 1));
            if (q == null)
            {
                page.Text("no-report", "These results are too old to be kept.");
                return;
            }
            page.Subtitle = "Quarter " + q.Quarter + " of " + q.Year;
            page.Heading("Money in");
            Line(page, "interest", "Interest on loans", q.Interest);
            Line(page, "bond-income", "Interest on bonds", q.BondIncome);
            Line(page, "fees", "Fees", q.Fees);
            if (q.BondSales != Money.Zero) Line(page, "bond-sales", q.BondSales < Money.Zero ? "Lost by selling bonds" : "Won by selling bonds", q.BondSales);
            page.Heading("Money out");
            Line(page, "savers", "Interest to savers", q.PaidToSavers);
            Line(page, "other-interest", "Other interest", q.OtherInterest);
            Line(page, "losses", "Loans not paid back", q.Losses);
            Line(page, "costs", "Offices, staff and controls", q.Costs);
            Line(page, "insurance", "Deposit insurance", q.Insurance);
            if (q.Fines > Money.Zero) Line(page, "fines", "Fines", q.Fines);
            Line(page, "tax", "Profit tax", q.Tax);
            page.Heading("Result");
            Line(page, "profit", q.Profit < Money.Zero ? "Loss" : "Profit", q.Profit);
            if (q.PaidOut > Money.Zero) Line(page, "paid-out", "Paid out to owners", q.PaidOut);
            if (q.PaidIn > Money.Zero) Line(page, "paid-in", "Put in by owners", q.PaidIn);
            page.Heading("At the end of the quarter");
            page.Add("end", new FiguresItem().Add("Savings", Words.Short(q.Deposits)).Add("Loans", Words.Short(q.Loans)).Add("Bonds", Words.Short(q.Bonds)).Add("Cash", Words.Short(q.Cash)).Add("Capital", Words.Short(q.Capital)).Add("Capital ratio", Words.Percent(q.Ratio)).Add("Trust", TrustName(q.Trust)));
        }

        private static void Line(Page page, string key, string title, Money amount) => page.Row(key, title, "", Words.Money(Round(amount)));

        // ---- A bank of others ---------------------------------------------------------------------------------

        private async Task AddOfOthersAsync(Page page, BankView bank)
        {
            BankQuote quote = bank.Quote;
            bool sale = quote.Wanted > Money.Zero;
            page.Add("price", new HeroItem
            {
                Label = sale ? "What the owners want" : "Savings in it", Value = sale ? Words.Money(quote.Wanted) : Words.Short(quote.Deposits), Change = Result(quote.YearProfit) + " last year", ChangeTone = Words.ToneOf(quote.YearProfit),
            });
            page.Text("owner", quote.CompanyId.Length > 0 ? "It belongs to a listed company. You can own a part of it by buying shares." : "It belongs to " + quote.Owner + (bank.Manager.Length > 0 && bank.Manager != quote.Owner ? ", and " + bank.Manager + " runs it." : "."), Tone.Normal);
            if (quote.CompanyId.Length > 0) page.Actions("company", _kit.Go("Open the company", "Open " + quote.Name, "company:" + quote.CompanyId));
            if (quote.IsRun) page.Text("run", "People are taking their money out of this bank.", Tone.Warning);
            AddSafety(page, bank);
            AddBooks(page, bank);
            AddReports(page, bank);
            if (!sale) return;

            page.Heading("Your offer");
            page.Text("worth", "A careful buyer would say it is worth about " + Words.Money(Round(quote.Worth)) + ". The family asks for more, as it does not have to sell.", Tone.Normal);
            if (bank.TalksFrom > bank.Today)
            {
                page.Text("talks", "The owners will talk again on " + bank.TalksFrom.Words + ".", Tone.Normal);
                return;
            }
            if (IsNew("bank:" + quote.Number)) _amount = Words.Typed(quote.Wanted);
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 18, Typed = text => _amount = text, Refreshes = true });
            var chips = page.Add("amounts", new ChipsItem());
            foreach ((string label, int percent) in new[] { ("What they want", 100), ("5% less", 95), ("10% less", 90), ("15% less", 85) })
            {
                string typed = Words.Typed(Round(quote.Wanted * Fix.Ratio(percent, 100)));
                PageButton chip = PageButton.Do(label, "Offer " + label.ToLowerInvariant(), () => { _amount = typed; return ""; });
                chip.Selected = _amount == typed;
                chips.Choices.Add(chip);
            }
            bool good = Words.TryMoney(_amount, out Money amount);
            Money cash = (await _kit.Game.GetPlayerAsync()).Cash;
            page.Text("fee", "Lawyers and checks cost " + (good && amount <= quote.Wanted ? Words.Money(amount * Fix.Ratio(2, 100)) : "2%") + " today. The price is paid when the Central Bank says yes, after 60 days."
                + (bank.Cushion > Money.Zero ? " It also wants to see " + Words.Money(bank.Cushion) + " more in your account, for what the bank may need." : "") + " You have " + Words.Money(cash) + " in the bank.");
            page.Footer.Add(new PageButton("Make the offer", "Make the offer for " + quote.Name, () => good
                ? _kit.AskAsync("buy_bank", async () => (await _kit.SubmitAsync(new ApplyToBuyBank(quote.Number, amount))).Message) : Task.FromResult(Words.BadMoney), ButtonStyle.Main));
        }

        // ---- The plan ---------------------------------------------------------------------------------------

        private static readonly string[] Bands = { "Everyone", "From fair", "From good", "From very good", "Only the best" };

        public async Task AddPlanAsync(Page page, string number)
        {
            BankView? bank = await FindAsync(page, number);
            if (bank == null) return;
            page.Subtitle = "Rates and lending";
            if (bank.Quote.Stage == BankStage.Managed)
            {
                page.Text("managed", "The Central Bank runs this bank now, and it decides about rates and loans.", Tone.Normal);
                return;
            }
            if (IsNew("bankplan:" + number)) _plan = bank.Plan;
            string boss = bank.Manager.Length == 0 ? "your staff" : bank.Manager;
            if (bank.HasIdea) AddIdea(page, bank, false);
            FirmScreens.AddControl(_kit, page, bank.Control, boss, bank.Manager.Length == 0, control => new SetBankControl(bank.Quote.Number, control),
                bank.Control == PlanControl.Manager ? "Rates, loans and branches change a little every quarter." : bank.Control == PlanControl.Asks ? "Every quarter you get a suggestion. Without your yes, everything stays as it is." : "Nothing changes until you change it, and nobody suggests anything.");
            BankPlanView view = (await _kit.Game.GetBankPlanAsync(bank.Quote.Number, _plan))!;

            page.Heading("Savings", _kit.Term("bank_spread"));
            Points(page, "deposit", "Rate for savers", "Now " + Words.Percent(view.DepositRate, "0.00") + ". The usual is " + Words.Percent(bank.MarketRate, "0.00") + ". A higher rate brings more savings, but also people who leave first.", _plan.DepositExtra, 5, -300, 400, value => _plan.DepositExtra = value);
            FirmScreens.Step(page, "fees", "Fees", "Against the usual. High fees earn more on each customer and drive some away.", _plan.Fees, 0, 300, value => _plan.Fees = value);
            page.Text("deposits-mean", "People would keep about " + Words.Short(view.DepositsWanted) + " here after a while. Now it is " + Words.Short(view.Deposits) + ".", Tone.Normal);

            page.Heading("Who gets a loan", _kit.Term("lending_standards"));
            var bands = page.Add("bands", new ChipsItem());
            for (int i = 0; i < Bands.Length; i++)
            {
                int band = i + 1;
                PageButton chip = PageButton.Do(Bands[i], "Lend to: " + Bands[i], () => { _plan.LowestBand = band; return ""; });
                chip.Selected = _plan.LowestBand == band;
                bands.Choices.Add(chip);
            }
            page.Text("bands-mean", "By credit score. Weaker borrowers pay more, and more of them never pay back.");
            foreach (BankPlanLoansView loans in view.Loans)
            {
                LoanKind kind = loans.Kind;
                Points(page, "rate " + (int)kind, loans.Name, "New loans at " + Words.Percent(loans.Rate) + ", of which " + Words.Percent(loans.Loss, "0.0#") + " is lost in a normal year.\nPeople would borrow " + Words.Short(loans.Wanted) + ". You plan for " + Words.Short(loans.Goal) + ".", _plan.ExtraOf(kind), 5, -300, 600, value => _plan.SetExtra(kind, value));
            }

            page.Heading("What the loans are for");
            foreach (BankPlanLoansView loans in view.Loans)
            {
                LoanKind kind = loans.Kind;
                int share = _plan.ShareOf(kind);
                PageButton To(string label, int step) => PageButton.Do(label, label + ": " + loans.Name, () => { Shift(kind, step); return ""; });
                page.Add("share " + (int)kind, new StepperItem { Title = loans.Name, Detail = "Part of all loans", Value = share + "%", Less = To("Less", -1), More = To("More", 1) });
            }
            FirmScreens.Step(page, "lend", "Money lent out", "Of all the bank has. More earns more, and leaves less to pay people out.", _plan.Lend, 0, 95, value => _plan.Lend = value);
            FirmScreens.Step(page, "cash", "Kept in cash", "Of savings. The rest goes into government bonds.", _plan.Cash, 0, 60, value => _plan.Cash = value);
            page.Add("years", new StepperItem
            {
                Title = "Length of bonds", Detail = "Long bonds usually earn more. When interest rates rise, they lose more.", Value = Words.Count(_plan.BondYears, "year"),
                Less = PageButton.Do("Less", "Shorter bonds", () => { _plan.BondYears = Math.Max(1, _plan.BondYears - 1); return ""; }), More = PageButton.Do("More", "Longer bonds", () => { _plan.BondYears = Math.Min(10, _plan.BondYears + 1); return ""; }),
            });

            page.Heading("Running it");
            FirmScreens.Step(page, "staff", "Staff", "Against the usual. More staff serve more people and make fewer mistakes.", _plan.Staff, 50, 150, value => _plan.Staff = value);
            FirmScreens.Step(page, "controls", "Controls", "Against the usual. Weak controls lead to fines at the yearly exam.", _plan.Controls, 30, 200, value => _plan.Controls = value);
            FirmScreens.Step(page, "payout", "Paid out to you", "Share of each quarter's profit. The rest stays in the bank and lets it grow.", _plan.Payout, 0, 100, value => _plan.Payout = value);
            page.Text("costs-mean", "Offices, staff and controls would cost about " + Words.Short(view.YearlyCosts) + " a year.", Tone.Normal);
            page.Footer.Add(new PageButton("Use this plan", "Use this plan from today", async () => (await _kit.SubmitAsync(new SetBankPlan(bank.Quote.Number, _plan, false))).Message, ButtonStyle.Main));
        }

        /// <summary>Moves a part of the loans from the largest other kind to this one, or back to it, so that all always add up to 100.</summary>
        private void Shift(LoanKind kind, int step)
        {
            LoanKind other = kind;
            foreach (LoanKind item in new[] { LoanKind.Mortgage, LoanKind.Business, LoanKind.Personal, LoanKind.Margin })
                if (item != kind && (other == kind || _plan.ShareOf(item) > _plan.ShareOf(other))) other = item;
            int most = step > 0 ? Math.Min(step, _plan.ShareOf(other)) : -Math.Min(-step, _plan.ShareOf(kind));
            _plan.SetShare(kind, _plan.ShareOf(kind) + most);
            _plan.SetShare(other, _plan.ShareOf(other) - most);
        }

        /// <summary>A stepper for something added to a market rate, in hundredths of a percent.</summary>
        private static void Points(Page page, string key, string title, string detail, Fix value, int step, int low, int high, Action<Fix> set)
        {
            int now = (int)Math.Round(value.ToDecimal() * 10_000);
            PageButton To(string label, int target) => PageButton.Do(label, label + ": " + title, () => { set(Fix.Ratio(Math.Min(high, Math.Max(low, target)), 10_000)); return ""; });
            page.Add(key, new StepperItem { Title = title, Detail = detail, Value = now == 0 ? "Usual" : (now > 0 ? "+" : "-") + Words.Percent(now < 0 ? -value : value, "0.00"), Less = To("Less", now - step), More = To("More", now + step) });
        }

        // ---- Who runs it ------------------------------------------------------------------------------------

        public async Task AddBossAsync(Page page, string number)
        {
            BankView? bank = await FindAsync(page, number);
            if (bank == null) return;
            page.Subtitle = "Who runs it";
            page.Add("now", new RowItem { Title = bank.ManagerLevel > 0 ? bank.Manager : "You", Detail = bank.ManagerLevel > 0 ? Words.Money(bank.ManagerPay) + " a year" : bank.HoursNeeded + " hours a week", Note = "Runs it now", NoteTone = Tone.Quiet, Meter = (double)Fix.Min(Fix.One, bank.Skill).ToDecimal() });
            page.Text("skill", "The bar shows how well it is run. Good people find better borrowers and keep the controls in order.");
            if (bank.ManagerLevel > 0) page.Actions("self", _kit.Act("Run it yourself", "Run the bank yourself for " + bank.HoursNeeded + " hours a week", new SetBankBoss(bank.Quote.Number, 0)));
            page.Heading("Hire someone");
            foreach (BankManagerOffer offer in bank.Managers)
                page.Add("manager " + offer.Level, new RowItem
                {
                    Title = offer.Words, Detail = Words.Money(Round(offer.YearlyPay)) + " a year, paid by the bank", Meter = (double)offer.Skill.ToDecimal(), Chosen = bank.ManagerLevel == offer.Level,
                    Tap = bank.ManagerLevel == offer.Level ? null : _kit.Act("Hire", "Hire: " + offer.Words, new SetBankBoss(bank.Quote.Number, offer.Level)),
                });
        }

        // ---- Money ------------------------------------------------------------------------------------------

        public async Task AddMoneyAsync(Page page, string number)
        {
            BankView? bank = await FindAsync(page, number);
            if (bank == null) return;
            int id = bank.Quote.Number;
            page.Subtitle = "Money and capital";
            Money cash = (await _kit.Game.GetPlayerAsync()).Cash;
            if (IsNew("bankmoney:" + number)) _amount = bank.Missing > Money.Zero ? Words.Typed(bank.Missing) : "";
            page.Add("figures", new FiguresItem().Add("Its capital", Words.Short(bank.Capital), _kit.Term("bank_capital")).Add("Its cash", Words.Short(bank.Cash)).Add("You could take out", Words.Money(bank.MostOut)).Add("In your bank account", Words.Money(cash)));
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 18, Typed = text => _amount = text });
            Task<string> With(Func<Money, Task<string>> go) => Words.TryMoney(_amount, out Money amount) ? go(amount) : Task.FromResult(Words.BadMoney);
            async Task<string> Send(Command command) => (await _kit.SubmitAsync(command)).Message;
            page.Actions("move", new PageButton("Put in", "Put this amount into the bank", () => With(amount => Send(new MoveBankMoney(id, amount, true))), ButtonStyle.Main), new PageButton("Take out", "Take this amount out of the bank", () => With(amount => Send(new MoveBankMoney(id, amount, false)))));
            page.Text("move-means", "What you take out beyond what you put in is taxed as a dividend. What you put in becomes capital" + (bank.OwedByOwner > Money.Zero ? ", but not up to the amount you owe your own banks." : "."));

            page.Heading("Government bonds");
            page.Text("bonds", bank.Bonds <= Money.Zero ? "The bank has none." : "The bank has " + Words.Short(bank.Bonds) + ". Selling them all now would " + (bank.BondGain < Money.Zero ? "lose " + Words.Short(-bank.BondGain) : "win " + Words.Short(bank.BondGain)) + " against its books.", Tone.Normal);
            if (bank.Bonds > Money.Zero)
            {
                page.Text("rise", "If all interest rates rose by 2%, the bonds would lose " + Words.Short(Words.Size(bank.BondsIfRise)) + ", and the bank would earn " + Words.Short(Words.Size(bank.InterestIfRise)) + (bank.InterestIfRise < Money.Zero ? " less" : " more") + " a year.");
                page.Actions("sell-bonds", new PageButton("Sell bonds", "Sell bonds for this amount", () => With(amount => Send(new SellBankBonds(id, amount)))), _kit.Sheet("What it means", "What interest rate risk means", "term:rate_risk", ButtonStyle.Quiet));
            }

            page.Heading("The emergency window", _kit.Term("bank_window"));
            page.Text("window", bank.Emergency > Money.Zero ? "The bank owes the Central Bank " + Words.Money(bank.Emergency) + ". It pays that back by itself as cash comes in." : "If savers want more cash than the bank has, the Central Bank lends against its loans. It costs " + Words.Percent(bank.WindowRate, "0.00") + " a year.", Tone.Normal);
            page.Text("window-room", bank.WindowRoom > Money.Zero ? "It would lend up to " + Words.Money(Round(bank.WindowRoom)) + (bank.Emergency > Money.Zero ? " more." : ".") : "It would lend nothing now.");
            var window = new List<PageButton>();
            if (bank.WindowRoom > Money.Zero) window.Add(new PageButton("Borrow", "Borrow this amount from the Central Bank", () => With(amount => Send(new AskReserveForBank(id, amount)))));
            if (bank.Emergency > Money.Zero) window.Add(new PageButton("Pay back", "Pay back this amount to the Central Bank", () => With(amount => Send(new RepayReserveForBank(id, amount)))));
            if (window.Count > 0) page.Actions("window-do", window.ToArray());
        }

        // ---- A loan to the owner ------------------------------------------------------------------------------

        public async Task AddOwnerLoanAsync(Page page, string number)
        {
            BankView? bank = await FindAsync(page, number);
            if (bank == null) return;
            page.Subtitle = "Borrow from your own bank";
            OwnerLoanView loan = (await _kit.Game.GetOwnerLoanAsync(bank.Quote.Number))!;
            page.Text("about", "There is no limit on what your bank may lend you. But it must keep " + Words.Percent(loan.Behind, "0") + " of the loan as capital, about four times as much as for a business loan. If you do not pay, the bank takes the loss, and people see it.", Tone.Normal);
            page.Add("figures", new FiguresItem().Add("It could lend you", Words.Money(Round(loan.Most)), _kit.Term("owner_loan")).Add("Interest", Words.Percent(loan.Rate, "0.00") + " a year", _kit.Term("interest_rate")).Add("You owe it", loan.Owed > Money.Zero ? Words.Money(loan.Owed) : "Nothing").Add("Its capital", Words.Percent(loan.Ratio) + " of " + Words.Percent(loan.Needed) + " needed", _kit.Term("bank_capital")));
            if (loan.Owed > Money.Zero) page.Actions("pay", _kit.Go("Pay it back", "Open savings and debts to pay it back", "debts"));
            if (loan.Refusal.Length > 0 || loan.Most <= Money.FromUnits(1))
            {
                page.Text("refused", loan.Refusal.Length > 0 ? loan.Refusal : "The bank has no spare capital or cash for this now.", Tone.Normal);
                return;
            }
            if (IsNew("bankloan:" + number)) _amount = "";
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 18, Typed = text => _amount = text, Refreshes = true });
            var chips = page.Add("amounts", new ChipsItem());
            foreach ((string label, int percent) in new[] { ("A quarter", 25), ("Half", 50), ("All of it", 100) })
            {
                string typed = Words.Typed(Round(loan.Most * Fix.Ratio(percent, 100)));
                PageButton chip = PageButton.Do(label, label + " of what it could lend", () => { _amount = typed; return ""; });
                chip.Selected = _amount == typed;
                chips.Choices.Add(chip);
            }
            page.Add("months", new StepperItem
            {
                Title = "Paid back over", Value = Words.Count(_months, "month"),
                Less = PageButton.Do("Less", "Fewer months", () => { _months = Math.Max(loan.Shortest, _months - 1); return ""; }), More = PageButton.Do("More", "More months", () => { _months = Math.Min(loan.Longest, _months + 1); return ""; }),
            });
            bool good = Words.TryMoney(_amount, out Money amount);
            if (good && amount <= loan.Most) page.Text("payment", "You would pay about " + Words.Money(Round(LifeEngine.PaymentFor(amount, loan.Rate, _months))) + " a month. The bank must keep " + Words.Money(Round(amount * loan.Behind)) + " of its capital for this loan.", Tone.Normal);
            page.Footer.Add(new PageButton("Take the loan", "Take the loan from your bank", () => good
                ? _kit.AskAsync("owner_loan", async () => (await _kit.SubmitAsync(new BorrowFromBank(bank.Quote.Number, amount, _months))).Message) : Task.FromResult(Words.BadMoney), ButtonStyle.Main));
        }

        // ---- Branches ---------------------------------------------------------------------------------------

        public async Task AddBranchesAsync(Page page, string number)
        {
            BankView? bank = await FindAsync(page, number);
            if (bank == null) return;
            page.Subtitle = "Branches";
            if (IsNew("bankbranches:" + number)) _count = 1;
            page.Add("figures", new FiguresItem().Add("Branches", Words.Number(bank.Quote.Branches) + " of up to " + Words.Number(bank.MostBranches)).Add("People who know it", Words.Percent(Fix.Min(Fix.One, bank.Known), "0")).Add("A new one costs", Words.Money(Round(bank.BranchPrice))).Add("Its cash", Words.Short(bank.Cash)));
            page.Text("about", "Savings and loans come from people near a branch. A new one takes a few years until everyone knows it. The bank pays for it, plus a fifth to get started.", Tone.Normal);
            page.Add("count", new StepperItem
            {
                Title = "How many", Value = Words.Number(_count),
                Less = PageButton.Do("Less", "Fewer branches", () => { _count = Math.Max(1, _count - 1); return ""; }), More = PageButton.Do("More", "More branches", () => { _count = Math.Min(bank.MostBranches, _count + 1); return ""; }),
            });
            string word = _count == 1 ? "branch" : "branches";
            page.Actions("do", _kit.Act("Open " + _count, "Open " + _count + " " + word, new ChangeBranches(bank.Quote.Number, _count), ButtonStyle.Main), _kit.Risky("close_branches", "Close " + _count, "Close " + _count + " " + word, new ChangeBranches(bank.Quote.Number, -_count)));
        }

        // ---- Supervision ------------------------------------------------------------------------------------

        public async Task AddRulesAsync(Page page, string number)
        {
            BankView? bank = await FindAsync(page, number);
            if (bank == null) return;
            page.Subtitle = "Exams and rules";
            page.Add("capital", new RowItem { Title = "Capital " + Words.Percent(bank.Quote.Ratio), Detail = "The lowest allowed is " + Words.Percent(bank.Lowest) + ". With the buffer it is " + Words.Percent(bank.Quote.Needed) + (bank.ExtraBuffer > Fix.Zero ? ", of which " + Words.Percent(bank.ExtraBuffer) + " is for a failed stress test" : ""), Value = StageName(bank.Quote.Stage), Tap = _kit.Sheet("What it means", "What capital means", "term:bank_capital") });
            page.Add("stress", new RowItem
            {
                Title = "Stress test", Detail = bank.HasStress ? "In a deep crisis capital would fall to " + Words.Percent(bank.StressRatio) + ". " + Words.Percent(bank.StressPass) + " is needed to pass." : "Not tested yet", Value = !bank.HasStress ? "" : bank.StressRatio >= bank.StressPass ? "Passed" : "Failed",
                Tap = _kit.Sheet("What it means", "What a stress test means", "term:stress_test"),
            });
            page.Add("controls", new RowItem { Title = "Controls", Detail = bank.Controls < bank.LeastControls ? "Too weak. The next exam would end with a fine." : "Good enough. Below " + Words.Percent(bank.LeastControls, "0") + " there are fines.", Value = Words.Percent(bank.Controls, "0"), NoteTone = Tone.Warning, Meter = (double)bank.Controls.ToDecimal(), Tap = _kit.Go("Change", "Change the plan", "bankplan:" + number) });
            page.Row("next", "Next exam", "Once a year", bank.NextExam.Words);
            page.Heading("If capital gets too low");
            page.Row("step1", "Below " + Words.Percent(bank.Quote.Needed), "Nothing is paid out, and you get no loans");
            page.Row("step2", "Below " + Words.Percent(bank.Lowest), "Lending may not grow");
            page.Row("step3", "Below " + Words.Percent(bank.Lowest * Fix.Ratio(75, 100)), "You must put money in within " + BankEngine.DaysToRaise + " days");
            page.Row("step4", "Below " + Words.Percent(bank.Lowest * Fix.Ratio(1, 2)), "The Central Bank runs the bank");
            page.Row("step5", "Below " + Words.Percent(bank.Lowest * Fix.Ratio(1, 4)), "The bank is sold or closed, and you lose what you put in");
            page.Heading("What the Central Bank wrote");
            for (int i = 0; i < Math.Min(NotesShown * 2, bank.Notes.Count); i++) page.Row("note " + i, bank.Notes[i].Text, bank.Notes[i].Date.Words);
            if (bank.Notes.Count == 0) page.Text("no-notes", "Nothing so far.");
        }

        // ---- Selling, renaming, growing -------------------------------------------------------------------------

        public async Task AddSellAsync(Page page, string number)
        {
            BankView? bank = await FindAsync(page, number);
            if (bank == null) return;
            int id = bank.Quote.Number;
            page.Subtitle = "Sell, rename or grow";
            if (IsNew("banksell:" + number))
            {
                _amount = Words.Typed(Round(bank.Asking > Money.Zero ? bank.Asking : bank.Quote.Worth));
                _name = bank.Quote.Name;
            }
            if (bank.OwnerPart < Fix.One)
            {
                page.Heading("The Central Bank's part");
                page.Text("part", "It owns " + Words.Percent(Fix.One - bank.OwnerPart, "0") + " since the rescue. Buying that back costs " + Words.Money(Round(bank.BuyBackPrice)) + " today.", Tone.Normal);
                page.Actions("buy-back", _kit.Act("Buy it back", "Buy back the Central Bank's part", new BuyBackBank(id), ButtonStyle.Main));
            }
            page.Heading("Sell it");
            if (bank.OwedByOwner > Money.Zero) page.Text("owed", "Buyers want you to pay back the " + Words.Money(bank.OwedByOwner) + " you owe the bank first.", Tone.Normal);
            page.Add("amount", new FieldItem { Label = "The least you would take, in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 18, Typed = text => _amount = text });
            var sell = new List<PageButton> { new PageButton(bank.Asking > Money.Zero ? "Change the price" : "Offer it", "Offer the bank for sale at this price", async () => Words.TryMoney(_amount, out Money lowest) ? (await _kit.SubmitAsync(new OfferBank(id, lowest))).Message : Words.BadMoney) };
            if (bank.Asking > Money.Zero) sell.Add(_kit.Act("Stop selling", "Do not sell the bank", new OfferBank(id, Money.Zero)));
            page.Actions("offer", sell.ToArray());
            page.Text("offer-means", "Buyers come every few weeks. Most offer between 85% and 105% of what it is worth, " + Words.Money(Round(bank.Quote.Worth)) + ".");
            if (bank.QuickPrice > Money.Zero) page.Actions("quick", _kit.Risky("sell_bank", "Sell today for " + Words.Short(bank.QuickPrice), "Sell the bank today for " + Words.Money(bank.QuickPrice), new SellBank(id)));

            if (bank.Next != null)
            {
                page.Heading("Become a " + bank.Next.Name.ToLowerInvariant());
                page.Text("grow", bank.Next.About + " It needs " + Words.Money(bank.Next.Capital) + " of capital, and " + Words.Money(bank.Next.Fee + bank.Next.Setup) + " for the fee and new systems. The bank pays, and the answer takes " + Words.Count(bank.Next.ReviewDays, "day") + ".", Tone.Normal);
                page.Actions("grow-do", _kit.Act("Apply", "Apply to become a " + bank.Next.Name.ToLowerInvariant(), new ApplyForBankSize(id)));
            }
            page.Heading("Name");
            page.Add("name", new FieldItem { Label = "Name", Value = _name, MostLetters = BankEngine.LongestName, Typed = text => _name = text });
            page.Actions("rename", new PageButton("Rename", "Rename the bank", async () => (await _kit.SubmitAsync(new RenameBank(id, _name))).Message));
        }
    }
}
