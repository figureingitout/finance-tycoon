using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>The credit report, borrowing, cards and bankruptcy.</summary>
    internal sealed class CreditScreens
    {
        private const int LowestScore = 300, HighestScore = 850;
        private const int InquiriesShown = 6;

        private readonly ScreenKit _kit;
        private string _about = "", _amount = "";
        private int _months;

        public CreditScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _about = "";

        private static double Along(int score) => Math.Max(0, Math.Min(1, (score - LowestScore) / (double)(HighestScore - LowestScore)));

        // ---- The report -------------------------------------------------------------------------------------

        public async Task AddReportAsync(Page page)
        {
            CreditView credit = await _kit.Game.GetCreditAsync();
            page.Title = "Credit report";
            var line = new List<double>();
            foreach (ScorePoint point in credit.History) line.Add(point.Score);
            line.Add(credit.Score);
            int change = credit.LastMonth == 0 ? 0 : credit.Score - credit.LastMonth;
            page.Add("score", new HeroItem
            {
                Label = "Your credit score, from 300 to 850", Value = Words.Number(credit.Score), Note = Words.BandName(credit.Band),
                Change = change == 0 ? "" : Words.Count(Math.Abs(change), "point") + " this month", ChangeTone = change > 0 ? Tone.Up : change < 0 ? Tone.Down : Tone.Quiet,
                Line = line.Count < 3 ? new List<double>() : line, LineWords = "Line of your score by month",
            });
            int next = credit.Band == CreditBand.Exceptional ? 0 : credit.Band == CreditBand.VeryGood ? 800 : credit.Band == CreditBand.Good ? 740 : credit.Band == CreditBand.Fair ? 670 : 580;
            page.Add("bands", new RowItem
            {
                Title = next == 0 ? "The top band" : Words.Count(next - credit.Score, "point") + " to the next band", Meter = Along(credit.Score),
                Detail = "Poor to 579, fair from 580, good from 670, very good from 740, exceptional from 800",
            });
            page.Text("means", "A score changes what borrowing costs you and what landlords ask for. It never stops you from paying cash for anything.");
            page.Actions("actions", _kit.Go("Borrow or get a card", "See loans and cards", "borrow", ButtonStyle.Main), _kit.Sheet("How it works", "How a credit score works", "term:credit_score", ButtonStyle.Quiet));

            page.Heading("What makes your score");
            foreach (FactorView factor in credit.Factors)
            {
                page.Add("factor " + factor.Factor, new RowItem
                {
                    Title = FactorName(factor.Factor), Value = factor.State == FactorState.Middling ? "In between" : factor.State.ToString(), Note = Words.Percent(factor.Weight, "0") + " of the score", NoteTone = Tone.Quiet,
                    Detail = factor.Text + (factor.Improve.Length == 0 ? "" : "\n" + factor.Improve), Tap = _kit.Term(TermOf(factor.Factor)),
                });
            }

            if (credit.Correction != 0) page.Row("correction", "Corrected by hand", "To put a mistake right", (credit.Correction > 0 ? "+" : "-") + Words.Count(Math.Abs(credit.Correction), "point"));

            page.Heading("What it means for you today");
            page.Add("terms", new FiguresItem()
                .Add("Personal loan", "Base rate + " + Words.Percent(credit.LoanSpread), _kit.Term("base_rate")).Add("Broker loan", "Base rate + " + Words.Percent(credit.BrokerSpread), _kit.Term("margin")));

            page.Heading("Accounts on file");
            foreach (CreditAccountView account in credit.Accounts)
            {
                string paid = account.OnTime == 0 ? "" : ". " + Words.Count(account.OnTime, "payment") + " on time";
                page.Add("account " + account.Number, new RowItem
                {
                    Title = account.Name, Detail = (account.IsClosed ? "Closed " + account.Closed.Words : "Opened " + account.Opened.Words) + paid, Value = account.IsClosed ? "" : Words.Money(account.Balance),
                    Note = account.IsClosed ? "" : account.IsCard ? "of " + Words.Money(account.Limit) : "left", NoteTone = Tone.Quiet,
                    Tap = account.IsClosed ? null : account.IsCard ? _kit.Go("Open", "Open " + account.Name, "card:" + account.Number) : _kit.Go("Open", "Open savings and debts", "debts"),
                });
            }
            if (credit.Accounts.Count == 0) page.Text("no-accounts", "You have never had a loan or a card.");

            page.Heading("Missed payments");
            for (int i = 0; i < credit.Marks.Count; i++) page.Row("mark " + i, credit.Marks[i].About, MarkName(credit.Marks[i].Kind) + ", " + credit.Marks[i].Date.Words);
            if (credit.Marks.Count == 0) page.Text("no-marks", "None. Keep it that way: this counts more than anything else.");

            page.Heading("Times you applied");
            for (int i = 0; i < Math.Min(InquiriesShown, credit.Inquiries.Count); i++) page.Row("inquiry " + i, credit.Inquiries[i].About, credit.Inquiries[i].Date.Words);
            if (credit.Inquiries.Count == 0) page.Text("no-inquiries", "None in the past two years.");

            foreach (BankruptcyReport report in credit.Bankruptcies)
            {
                page.Heading("Bankruptcy of " + report.Date.Words);
                page.Add("bankruptcy " + report.Date.DayNumber, new FiguresItem().Add("You owed", Words.Money(report.Owed)).Add("Paid from what you had", Words.Money(report.Paid))
                    .Add("Cleared", Words.Money(report.Cleared)).Add("You kept", Words.Money(report.Kept)));
            }
            page.Heading("If debts get out of hand");
            page.Add("bankruptcy", new RowItem { Icon = "alert", Title = "Bankruptcy", Detail = credit.Filing ? "Being settled now" : "A last way out, with a way back", Tap = _kit.Go("Open", "Read about bankruptcy", "bankruptcy") });
        }

        private static string FactorName(CreditFactor factor) => factor == CreditFactor.Payments ? "Paying on time" : factor == CreditFactor.AmountsOwed ? "How much you owe"
            : factor == CreditFactor.Length ? "How long you have had credit" : factor == CreditFactor.NewCredit ? "New applications" : "Kinds of credit";

        private static string TermOf(CreditFactor factor) => factor == CreditFactor.Payments ? "payment_history" : factor == CreditFactor.AmountsOwed ? "card_use"
            : factor == CreditFactor.Length ? "credit_age" : factor == CreditFactor.NewCredit ? "inquiry" : "credit_mix";

        private static string MarkName(MarkKind kind) => kind == MarkKind.Late30 ? "30 days late" : kind == MarkKind.Late60 ? "60 days late" : kind == MarkKind.Default ? "90 days late"
            : kind == MarkKind.Shortfall ? "Selling everything did not cover it" : "Debts cleared";

        // ---- Offers -----------------------------------------------------------------------------------------

        public async Task AddBorrowAsync(Page page)
        {
            CreditView credit = await _kit.Game.GetCreditAsync();
            page.Title = "Borrow";
            page.Add("score", new RowItem
            {
                Title = "Your score: " + credit.Score, Detail = Words.BandName(credit.Band) + ". A higher one means lower rates.", Meter = Along(credit.Score), Tap = _kit.Go("Open", "Open your credit report", "credit"),
            });
            page.Text("free", "Looking at offers does not touch your score. Taking one does, a little.");
            page.Heading("Loans");
            foreach (LoanOfferView loan in credit.Loans)
            {
                Money most = Money.Zero;
                Fix rate = Fix.Zero;
                foreach (LoanTerm term in loan.Terms)
                {
                    if (term.Refusal.Length == 0 && term.Most > most) most = term.Most;
                    rate = term.Rate;
                }
                bool open = loan.Refusal.Length == 0;
                page.Add("loan " + loan.Id, new RowItem
                {
                    Title = loan.Name, Detail = loan.About + (open ? "" : "\n" + loan.Refusal), Value = open ? "Up to " + Words.Money(most) : "", Note = open ? Words.Percent(rate) + " a year" : "Not now", NoteTone = Tone.Quiet,
                    Tap = open ? _kit.Go("Open", "Look at the " + loan.Name, "loan:" + loan.Id) : null,
                });
            }
            page.Heading("Cards");
            foreach (CardOfferView card in credit.Cards)
            {
                bool open = card.Refusal.Length == 0;
                CreditAccountView? mine = credit.Accounts.Find(account => account.IsCard && !account.IsClosed && account.Product == card.Id);
                page.Add("offer " + card.Id, new RowItem
                {
                    Title = card.Name, Detail = card.About + (open ? "" : "\n" + card.Refusal), Value = open ? (card.Secured ? "Up to " : "Limit ") + Words.Money(card.Most) : "", Note = open ? Words.Percent(card.Rate) + " a year" : mine != null ? "Yours" : "Not now", NoteTone = Tone.Quiet,
                    Tap = open ? _kit.Go("Open", "Look at the " + card.Name, "newcard:" + card.Id) : mine != null ? _kit.Go("Open", "Open your " + card.Name, "card:" + mine.Number) : null,
                });
            }
            page.Text("note", "Card interest is only charged on what you do not pay by the due date.");
        }

        public async Task AddLoanAsync(Page page, string id)
        {
            LoanOfferView loan = (await _kit.Game.GetCreditAsync()).Loans.Find(item => item.Id == id)!;
            page.Title = loan.Name;
            page.Text("about", loan.About, Tone.Normal);
            if (loan.Refusal.Length > 0)
            {
                page.Text("no", loan.Refusal);
                return;
            }
            if (_about != "loan:" + id || !loan.Terms.Exists(item => item.Months == _months && item.Refusal.Length == 0))
            {
                _months = loan.Terms.FindLast(item => item.Refusal.Length == 0).Months;
                if (_about != "loan:" + id) _amount = Words.Typed(loan.Lowest);
                _about = "loan:" + id;
            }
            LoanTerm term = loan.Terms.Find(item => item.Months == _months);
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 12, Typed = text => _amount = text, Refreshes = true });
            Amounts(page, loan.Lowest, term.Most);
            if (loan.Terms.Count > 1)
            {
                page.Heading("Pay it back over");
                var chips = page.Add("months", new ChipsItem());
                foreach (LoanTerm item in loan.Terms)
                {
                    if (item.Refusal.Length > 0) continue;
                    int months = item.Months;
                    string label = months % 12 == 0 ? Words.Count(months / 12, "year") : Words.Count(months, "month");
                    PageButton chip = PageButton.Do(label, "Pay it back over " + label, () => { _months = months; return ""; });
                    chip.Selected = months == _months;
                    chips.Choices.Add(chip);
                }
            }
            bool good = Words.TryMoney(_amount, out Money amount) && amount >= loan.Lowest && amount <= term.Most;
            Money monthly = good ? LifeEngine.PaymentFor(amount, term.Rate, _months) : Money.Zero;
            page.Add("cost", new FiguresItem()
                .Add("Interest", Words.Percent(term.Rate) + " a year", _kit.Term("interest_rate")).Add("You pay each month", good ? Words.Money(monthly) : "-")
                .Add("The loan costs you about", good ? Words.Money(monthly * Fix.FromInt(_months) - amount) : "-").Add("Paid back around", (await _kit.Game.GetClockAsync()).Date.AddDays(_months * 365 / 12).Words));
            if (!good) page.Text("range", "Choose from " + Words.Money(loan.Lowest) + " to " + Words.Money(term.Most) + ".");
            page.Text("late", "The payment leaves your bank account every month. Paying late costs a fee and hurts your score for years. You can pay it off early at any time.");
            page.Footer.Add(new PageButton("Borrow" + (good ? " " + Words.Money(amount) : ""), "Take this loan" + (good ? " of " + Words.Money(amount) : ""), async () =>
            {
                if (!good) return "Choose from " + Words.Money(loan.Lowest) + " to " + Words.Money(term.Most) + ".";
                return await _kit.AskAsync("loan", async () => await DoneAsync(new TakeLoan(id, amount, term.Months), "loan:" + id, "debts"));
            }, ButtonStyle.Main));
        }

        /// <summary>Chips for typical amounts between the least and the most.</summary>
        private void Amounts(Page page, Money least, Money most)
        {
            var chips = page.Add("amounts", new ChipsItem());
            Money half = Money.FromUnits((least + most).Cents / 200);
            Money whole = Money.FromUnits(most.Cents / 100);
            foreach ((string label, Money amount) in new[] { ("Least", least), ("Half", half), ("Most", whole < least ? least : whole) })
            {
                string typed = Words.Typed(amount);
                PageButton chip = PageButton.Do(label, label + ", " + Words.Money(amount), () => { _amount = typed; return ""; });
                chip.Selected = _amount == typed;
                chips.Choices.Add(chip);
            }
        }

        /// <summary>Sends it, and leaves the page if it worked, because the page is about something that is done now.</summary>
        private async Task<string> DoneAsync(Command command, string from, string to)
        {
            CommandResult result = await _kit.SubmitAsync(command);
            if (result.Accepted && _kit.Nav.Here == from)
            {
                _about = "";
                _kit.Nav.Back();
                _kit.Nav.Go(to);
            }
            return result.Message;
        }

        // ---- Cards ------------------------------------------------------------------------------------------

        public async Task AddNewCardAsync(Page page, string id)
        {
            CardOfferView card = (await _kit.Game.GetCreditAsync()).Cards.Find(item => item.Id == id)!;
            page.Title = card.Name;
            page.Text("about", card.About, Tone.Normal);
            if (card.Refusal.Length > 0)
            {
                page.Text("no", card.Refusal);
                return;
            }
            if (_about != "newcard:" + id) _amount = Words.Typed(card.LowestDeposit);
            _about = "newcard:" + id;
            bool good = !card.Secured;
            Money deposit = Money.Zero;
            if (card.Secured)
            {
                page.Add("amount", new FieldItem { Label = "Your deposit in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 12, Typed = text => _amount = text, Refreshes = true });
                Amounts(page, card.LowestDeposit, card.Most);
                good = Words.TryMoney(_amount, out deposit) && deposit >= card.LowestDeposit && deposit <= card.Most;
                page.Text("deposit", "The deposit is also your limit. You get it back when you close the card, or sooner if you always pay on time.");
            }
            page.Add("terms", new FiguresItem().Add("Limit", card.Secured ? good ? Words.Money(deposit) : "-" : Words.Money(card.Most), _kit.Term("credit_limit")).Add("Interest", Words.Percent(card.Rate) + " a year", _kit.Term("interest_rate")));
            page.Text("start", "It starts out paying your everyday bills and is paid in full each month, so it costs nothing. You can change that on the card's own screen.");
            page.Footer.Add(new PageButton("Open the card", "Open the " + card.Name, async () =>
                good ? await DoneAsync(new OpenCard(id, deposit), "newcard:" + id, "credit") : "Choose from " + Words.Money(card.LowestDeposit) + " to " + Words.Money(card.Most) + ".", ButtonStyle.Main));
        }

        public async Task AddCardAsync(Page page, string number)
        {
            CreditView credit = await _kit.Game.GetCreditAsync();
            CreditAccountView? card = credit.Accounts.Find(item => item.IsCard && item.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) == number);
            page.Title = card == null ? "Card" : card.Name;
            if (card == null || card.IsClosed)
            {
                page.Text("closed", "This card is closed.");
                return;
            }
            if (card.Frozen) page.Add("frozen", new CardItem { Kind = CardKind.Alert, Title = "No new spending on this card", Detail = "A payment is more than 60 days late. Pay what is overdue to use it again." });
            page.Add("balance", new HeroItem { Label = "You owe on it", Value = Words.Money(card.Balance), Note = Words.Money(card.Room) + " of " + Words.Money(card.Limit) + " left" });
            var figures = page.Add("figures", new FiguresItem().Add("Interest", Words.Percent(card.Rate) + " a year", _kit.Term("interest_rate")).Add("Left of the last bill", Words.Money(card.StatementLeft), _kit.Term("card_bill"))
                .Add("Payments on time", Words.Number(card.OnTime), _kit.Term("payment_history")));
            if (card.Deposit > Money.Zero) figures.Add("Your deposit", Words.Money(card.Deposit), _kit.Term("secured_card"));
            if (card.Balance > Money.Zero) page.Actions("pay", _kit.Act("Pay all of it", "Pay everything you owe on this card", new PayDebt(card.Number, card.Balance), ButtonStyle.Main));

            page.Heading("What it pays for");
            var uses = page.Add("use", new ChipsItem());
            foreach ((CardUse use, string label) in new[] { (CardUse.EverydayBills, "Everyday bills"), (CardUse.WhenShort, "Only when cash runs short"), (CardUse.Nothing, "Nothing") })
            {
                PageButton chip = _kit.Act(label, "Use the card for: " + label, new SetCard(card.Number, use, card.PaysInFull));
                chip.Selected = card.Use == use;
                uses.Choices.Add(chip);
            }
            page.Text("use-means", card.Use == CardUse.EverydayBills ? "It pays food, phone and the like, up to a fifth of its limit. That builds your score." : card.Use == CardUse.WhenShort ? "It steps in when your bank account cannot pay a bill." : "It stays in the drawer. An open card with nothing on it still helps a little.");
            page.Add("full", new ToggleItem
            {
                Title = "Pay in full each month", On = card.PaysInFull, Detail = card.PaysInFull ? "You pay no interest." : "Only the smallest payment is made. The rest costs " + Words.Percent(card.Rate) + " a year.",
                Tap = card.PaysInFull ? _kit.Risky("minimum", "Pay in full each month", "Pay only the smallest amount each month", new SetCard(card.Number, card.Use, false))
                    : _kit.Act("Pay in full each month", "Pay the card in full each month", new SetCard(card.Number, card.Use, true)),
            });

            page.Heading("Take cash from it");
            if (_about != "card:" + number) _amount = "100";
            _about = "card:" + number;
            page.Add("cash", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 12, Typed = text => _amount = text });
            page.Text("cash-means", "This is an expensive way to borrow. It costs " + Words.Percent(credit.CashFee, "0") + " right away, and then interest.");
            page.Actions("take", new PageButton("Take cash", "Take cash from the card", async () => Words.TryMoney(_amount, out Money amount) ? (await _kit.SubmitAsync(new TakeCardCash(card.Number, amount))).Message : Words.BadMoney));

            page.Heading("Close it");
            page.Text("close-means", "Closing a card lowers your total limit, and that can lower your score. Keeping it open costs nothing.");
            page.Actions("close", _kit.Act("Close the card", "Close this card", new CloseCard(card.Number), ButtonStyle.Quiet));
        }

        // ---- Bankruptcy -------------------------------------------------------------------------------------

        public async Task AddBankruptcyAsync(Page page)
        {
            CreditView credit = await _kit.Game.GetCreditAsync();
            page.Title = "Bankruptcy";
            if (credit.Filing) page.Add("filing", new CardItem { Kind = CardKind.Step, Title = "Your bankruptcy is being settled", Detail = "Your investments are sold first. This can take a few trading days, and you can keep working and living as usual." });
            page.Text("about", "If you owe more than you could ever pay, bankruptcy clears it. It is not the end of the game.", Tone.Normal);
            page.Add("figures", new FiguresItem().Add("You owe", Words.Money(credit.Owed)).Add("You could pay", Words.Money(credit.CouldPay), _kit.Term("bankruptcy")));
            page.Heading("What you lose");
            page.Text("lose", "Your investments and cash above " + Words.Money(credit.Protected) + " go to the people you owe. All cards close. Your score drops sharply, and for two years lenders offer you only a secured card. You cannot do it again for four years.", Tone.Normal);
            page.Heading("What you keep");
            page.Text("keep", "Your home, your job, your skills, your retirement savings and " + Words.Money(credit.Protected) + ". Every debt is gone, and someone is always hiring.", Tone.Normal);
            page.Heading("The way back");
            page.Text("back", "Get a secured card, let it pay your everyday bills and pay it in full. The mark fades a little every day.", Tone.Normal);
            if (credit.Filing) return;
            if (credit.CanFile) page.Footer.Add(_kit.Risky("bankruptcy", "File for bankruptcy", "File for bankruptcy", new FileBankruptcy(), ButtonStyle.Main));
            else if (credit.MayFileFrom > (await _kit.Game.GetClockAsync()).Date) page.Text("not-now", "You did this not long ago. You can file again from " + credit.MayFileFrom.Words + ". Until then, cut your costs and pay what is overdue first.");
            else page.Text("not-now", "You do not need this now: you could pay everything you owe.");
        }
    }
}
