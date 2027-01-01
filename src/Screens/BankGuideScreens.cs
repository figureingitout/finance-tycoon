using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>
    /// How to run a bank, told as three years at a small practice bank. Each part is a short story with one decision, and
    /// what was decided has effects until the end. Next to it stands how things are at the player's own bank.
    /// </summary>
    internal sealed class BankGuideScreens
    {
        /// <summary>The mark for having finished it, or for not wanting it.</summary>
        private const string Seen = "bankguide";

        private const int Last = PracticeBank.Questions;

        private static readonly string[] Titles =
        {
            "Where the money comes from", "Who gets a loan", "Your own money", "Cash in the vault", "The bond salesman", "The examiner", "The bad year", "What came of it",
        };

        private static readonly Ink[] Colors = { Ink.Teal, Ink.Coral, Ink.Gold, Ink.Green, Ink.Violet };

        private readonly ScreenKit _kit;
        private readonly int[] _answers = new int[PracticeBank.Questions];

        public BankGuideScreens(ScreenKit kit)
        {
            _kit = kit;
            Reset();
        }

        public void Reset()
        {
            for (int i = 0; i < _answers.Length; i++) _answers[i] = -1;
        }

        /// <summary>True while the player reads it, so time should not run away.</summary>
        public static bool IsAt(string place) => place == "bankguide" || place.StartsWith("bankguide:", StringComparison.Ordinal);

        private bool IsBegun => _answers[0] >= 0;
        private bool IsFinished => Array.TrueForAll(_answers, answer => answer >= 0);

        /// <summary>The first part with an open question.</summary>
        private int NextOpen
        {
            get
            {
                int at = Array.FindIndex(_answers, answer => answer < 0);
                return at < 0 ? Last : at;
            }
        }

        private PageButton Open(string label, ButtonStyle style) => _kit.Go(label, "Open the walkthrough on running a bank", "bankguide:" + Text(IsFinished ? 0 : NextOpen), style);
        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

        /// <summary>On the page of an own bank and on those that lead to one, until it was finished or refused.</summary>
        public void AddOffer(Page page)
        {
            if (_kit.Settings.HasSeenTip(Seen)) return;
            var card = page.Add("bankguide", new CardItem
            {
                Kind = CardKind.Lesson, Title = "How to run a bank",
                Detail = IsBegun ? "Your practice bank is waiting. Next: " + Titles[NextOpen].ToLowerInvariant() + "." : "Run a small practice bank for three years: seven decisions, a rumor, an examiner and a bad year. Nothing in it touches your real money. About five minutes.",
            });
            card.Actions.Add(Open(IsBegun ? "Go on" : "Start", ButtonStyle.Main));
            card.Actions.Add(PageButton.Do("Not now", "Do not show this again", () => { _kit.Settings.SeeTip(Seen); return "You find it on the page about banks."; }));
        }

        /// <summary>The way back to it for those who finished or refused it.</summary>
        public void AddLink(Page page)
        {
            if (_kit.Settings.HasSeenTip(Seen)) page.Add("bankguide", new RowItem { Title = "How to run a bank", Detail = "The walkthrough with a practice bank, about five minutes", Tap = Open("Open", ButtonStyle.Second) });
        }

        private PageButton To(int part, string label, ButtonStyle style) =>
            PageButton.Do(label, part == Last ? "Go to the end" : "Go to part " + Text(part + 1) + ", " + Titles[part], () => { _kit.Nav.Swap("bankguide:" + Text(part)); return ""; }, style);

        private static string Percent(Fix share) => Words.Percent(share, "0.#");

        public async Task AddAsync(Page page, string about)
        {
            int part = int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int wanted) ? Math.Min(wanted, Last) : 0;
            page.Title = Titles[part];
            BanksView banks = await _kit.Game.GetBanksAsync();
            if (!banks.Exists)
            {
                page.Text("none", "This game has no banks.");
                return;
            }
            Fix needed = banks.Lowest + banks.Buffer;
            BankView? mine = banks.Mine.Count == 0 ? null : await _kit.Game.GetBankAsync(banks.Mine[0].Number);
            if (part == Last)
            {
                AddEnd(page, needed, mine);
                return;
            }
            page.Subtitle = "How to run a bank, part " + Text(part + 1) + " of " + Text(Titles.Length);

            // What came before this question, so that the story does not give away the answer.
            var until = (int[])_answers.Clone();
            for (int i = part; i < until.Length; i++) until[i] = -1;
            var before = new PracticeBank(until, needed);
            page.Text("story", Story(part, before, needed), Tone.Normal);
            (string who, string says) = Says(part);
            page.Add("says", new PersonItem { Initials = who.Substring(who.LastIndexOf(' ') + 1, 1).ToUpperInvariant(), Ink = Colors[part % Colors.Length], Name = who, Quote = "\u201c" + says + "\u201d" });
            page.Heading(Question(part));
            (string Label, string Detail)[] choices = Choices(part, before);
            for (int i = 0; i < choices.Length; i++)
            {
                int choice = i;
                page.Add("choice " + Text(i), new RowItem
                {
                    Title = choices[i].Label, Detail = choices[i].Detail, Chosen = _answers[part] == i,
                    Tap = _answers[part] == i ? null : PageButton.Do("Choose", choices[i].Label + ". " + choices[i].Detail, () => { _answers[part] = choice; return ""; }),
                });
            }
            if (_answers[part] >= 0)
            {
                until[part] = _answers[part];
                var after = new PracticeBank(until, needed);
                (string title, string text) = Outcome(part, _answers[part], after);
                if (after.PutInNow > Money.Zero && part != PracticeBank.Crisis) text += " Hardly any of your own money is left, so the Central Bank calls. You put in " + Words.Short(after.PutInNow) + " to save the bank.";
                page.Add("outcome", new CardItem { Kind = PracticeBank.IsBest(part, _answers[part]) ? CardKind.Step : CardKind.Alert, Title = title, Detail = text });
                page.Text("again", "You can also try another answer.");
                page.Heading("Remember");
                page.Text("remember", Remember(part), Tone.Normal);
                AddBooks(page, after);
                string real = Real(part, mine, banks);
                if (real.Length > 0)
                {
                    page.Heading(mine == null ? "In your run" : "At your bank");
                    page.Text("real", real, Tone.Normal);
                }
            }
            if (part > 0) page.Footer.Add(To(part - 1, "Back", ButtonStyle.Quiet));
            page.Footer.Add(_answers[part] >= 0 ? To(part + 1, "Next", ButtonStyle.Main) : To(part + 1, "Skip", ButtonStyle.Quiet));
        }

        private static void AddBooks(Page page, PracticeBank bank)
        {
            page.Heading("Your practice bank now");
            page.Add("figures", new FiguresItem()
                .Add("Your own money in it", Words.Short(bank.Own), null, bank.Own < bank.Needed ? Tone.Warning : Tone.Normal).Add("The Central Bank wants", Words.Short(bank.Needed))
                .Add("A normal year brings", Result(bank.NormalYear), null, Words.ToneOf(bank.NormalYear)));
            Split(page, "has", "What it has", ("Loans", bank.Loans), ("Bonds", bank.BondsNow), ("Cash", bank.Cash));
            Split(page, "owes", "Whose money it is", ("The savers'", bank.Savings), ("Yours", bank.Own));
        }

        private static string Result(Money profit) => Words.Short(Words.Size(profit)) + (profit < Money.Zero ? " lost" : " profit");

        private static void Split(Page page, string key, string title, params (string Label, Money Value)[] parts)
        {
            Money all = Money.Zero;
            foreach ((string _, Money value) in parts) all += value;
            var split = page.Add(key, new SplitItem { Title = title + ": " + Words.Short(all) });
            foreach ((string label, Money value) in parts) split.Parts.Add(new SplitPart(label, Words.Short(value), (double)Fix.Ratio(value.Cents, all.Cents).ToDecimal()));
        }

        // ---- The story --------------------------------------------------------------------------------------

        private static string Story(int part, PracticeBank bank, Fix needed)
        {
            switch (part)
            {
                case PracticeBank.Rate:
                    return "The doors open, and a nurse puts $100 on the counter. You owe her that money now, and a little interest on top. So you lend it to somebody who needs it, and ask for more than you pay her.\nThat difference is what a bank lives from. Your practice bank starts with " + Words.Short(PracticeBank.Start) + " of your own. Now it needs savers.";
                case PracticeBank.Lending:
                    return "You want to lend out " + Words.Short(bank.Loans) + ", more than half of all the money. It is a cold Monday, and three lines have formed in front of your desk.";
                case PracticeBank.Payout:
                    return "Somebody has to pay for every loan that goes bad, and that is you. Your own money takes the loss first. Savers lose nothing as long as some of it is left.\nThat is why the Central Bank wants your own money to be at least " + Percent(needed) + " of what you lent out, which is " + Words.Short(bank.Needed) + " here. After the first year " + Words.Short(bank.Own) + " of it is in the bank, and a boat dealer has left you a brochure.";
                case PracticeBank.Ready:
                    return "Savers can have their money back any day. Borrowers pay back over years. So a part must lie ready as cash, which earns nothing. What is neither lent out nor cash goes into government bonds, which pay interest and can be sold.";
                case PracticeBank.Bonds:
                    return "You have " + Words.Short(bank.InBonds) + " in government bonds. A bond pays the same interest every year until it ends. Long ones usually pay a bit more, and a salesman is on the phone.";
                case PracticeBank.Checks:
                    return "Once a year somebody from the Central Bank sits in your back office for a week and opens every drawer. Who got a loan? Who checked it? Who signed?\nPeople who check cost money, and on a good day you cannot see what they are for.";
                default:
                    return "Two factories close. All over the country people lose their jobs, and three times as many loans are not paid back. This comes every ten years or so, and it is what everything else was for.";
            }
        }

        private static (string, string) Says(int part)
        {
            switch (part)
            {
                case PracticeBank.Rate: return ("The nurse", "I would like to leave this with you. It is safe here, is it not?");
                case PracticeBank.Lending: return ("The first one in line", "I can double it by Friday. You have my word.");
                case PracticeBank.Payout: return ("The boat dealer", "She has a bar, and a bed for the captain. Cash is fine.");
                case PracticeBank.Ready: return ("Your cashier", "There is so much money just lying around down there.");
                case PracticeBank.Bonds: return ("The salesman", "Ten years of sleeping well! What could go wrong with the government?");
                case PracticeBank.Checks: return ("The examiner", "Do not mind me. Where are the files from March?");
                default: return ("Your accountant", "Nine more have called this morning. They cannot pay this month.");
            }
        }

        private static string Question(int part)
        {
            switch (part)
            {
                case PracticeBank.Rate: return "What do you pay savers?";
                case PracticeBank.Lending: return "Who gets your loans?";
                case PracticeBank.Payout: return "How much do you take home?";
                case PracticeBank.Ready: return "How much of the savings stays in cash?";
                case PracticeBank.Bonds: return "Which bonds do you buy?";
                case PracticeBank.Checks: return "What do you spend on checks?";
                default: return "What do you do?";
            }
        }

        private static (string, string)[] Choices(int part, PracticeBank bank)
        {
            switch (part)
            {
                case PracticeBank.Rate: return new[] { ("2% a year", "The same as the bank across the street"), ("3% a year", "A little more than the others"), ("5% a year", "They will line up around the block") };
                case PracticeBank.Lending: return new[] { ("Anyone who asks", "They pay 11%. In a year 6% of the money is lost"), ("People with good credit", "They pay 7%. In a year 0.6% of the money is lost"), ("Only the very best", "They pay 5%. Hardly anything is lost") };
                case PracticeBank.Payout: return new[] { ("Nothing yet", "The boat can wait"), ("Half of the first profit", bank.HalfOfFirst > Money.Zero ? Words.Short(bank.HalfOfFirst) + " for you, the rest stays" : "There was none, so this is nothing too"), (Words.Short(PracticeBank.TakesAtMost), "It is your money, after all") };
                case PracticeBank.Ready: return new[] { ("1%", "The rest can earn something"), ("3%", "For busy days"), ("10%", "Even if it earns nothing") };
                case PracticeBank.Bonds: return new[] { ("Short ones", "They end within 2 years and pay 4%"), ("A mix", "5 years on average, and they pay 4.3%"), ("Long ones", "They run for 10 years and pay 4.6%") };
                case PracticeBank.Checks: return new[] { (Words.Short(PracticeBank.ChecksFor(0)) + " a year", "As little as you can get away with"), (Words.Short(PracticeBank.ChecksFor(1)) + " a year", "What other banks spend"), (Words.Short(PracticeBank.ChecksFor(2)) + " a year", "The best people there are") };
                default: return new[] { ("Carry on", "And pay yourself " + Words.Short(PracticeBank.PaysItself) + ", as you had planned"), ("Stop all lending", "No new loan can go bad if there is none"), ("Keep the profit in the bank", "And look twice at every new loan") };
            }
        }

        private static (string, string) Outcome(int part, int choice, PracticeBank bank)
        {
            switch (part)
            {
                case PracticeBank.Rate:
                    string brings = Words.Short(bank.Savings) + " comes in, for " + Words.Short(bank.ToSavers) + " of interest a year. ";
                    return choice == 0 ? ("A steady line at the counter", brings + "That is cheap money, and enough to work with.")
                        : choice == 1 ? ("A longer line at the counter", brings + "You have more to lend, but each dollar earns you less. Banks do this when they have many good borrowers waiting.")
                        : ("They line up around the block", brings + "That is more than good loans can earn back. And people who come only for the rate leave as soon as somebody pays more.");
                case PracticeBank.Lending:
                    string pays = "They pay you " + Words.Short(bank.FromBorrowers) + " a year, and " + Words.Short(bank.NotPaidBack) + " is never paid back. " + Words.Short(bank.FromBorrowers - bank.NotPaidBack) + " is left. ";
                    return choice == 0 ? ("The line goes around the corner", pays + "The high rate looked wonderful. Remember this choice when times get worse.")
                        : choice == 1 ? ("You shake a lot of hands", pays + "That is the best of the three, and you can sleep at night.")
                        : ("Three handshakes, three yachts", pays + "Very safe, but the best borrowers know that every bank wants them, so they pay little.");
                case PracticeBank.Payout:
                    string left = Words.Short(bank.AfterPayout) + " of your own money is left in the bank, and " + Words.Short(bank.Needed) + " is needed. ";
                    return bank.AfterPayout < bank.Needed ? ("A letter from the Central Bank", left + "Until that is repaired you may take nothing out and lend no more, which costs you " + Words.Short(bank.StoppedCost) + " of next year's profit. Nice boat, though.")
                        : choice == 0 ? ("The brochure goes in a drawer", left + "The bank can lend more every year and take a harder hit. You wait longer for your reward.")
                        : choice == 1 ? ("You both get something", left + "The bank still grows, and owning it pays off for you too.")
                        : ("You sail away", left + "That is enough for now, but the cushion for bad years is thin.");
                case PracticeBank.Ready:
                    string rumor = "Somebody writes online that your bank is in trouble. It is not true, but within three days people take out " + Words.Short(bank.Leaving) + ". ";
                    return ("Then a rumor goes around", rumor + (bank.HurryCost > Money.Zero ? "You have " + Words.Short(bank.Cash) + " in cash. The rest you borrow overnight and raise by selling in a hurry, which costs you " + Words.Short(bank.HurryCost) + ". It was close."
                        : "You pay out every one of them with a smile. A week later most of it is back. Keeping that much cash costs you " + Words.Short(bank.CashEarnsNothing) + " of interest a year, and this week it was worth it."));
                case PracticeBank.Bonds:
                    string drop = "Nobody wants your old bonds at the old price any more, as new ones pay more. Sold today, yours would bring " + Words.Short(bank.BondsDrop) + " less. ";
                    return ("Then interest rates go up by 2%", drop + (choice == 0 ? "But they end soon, and then the money earns the new, higher rate." : choice == 1 ? "Some of them end soon and earn the new rate then. For the others you wait." : "If you can wait ten years, you lose nothing. If savers want their money now, the loss is real. Real banks have died of exactly this."));
                case PracticeBank.Checks:
                    return choice == 0 ? ("The examiner frowns", "There are loans that nobody checked, and one that your cousin signed. The fine is " + Words.Short(bank.FineCost) + ", many times what you saved.")
                        : choice == 1 ? ("Two pages of small remarks", "No fine. The examiner even drinks the coffee. That is what a good visit looks like.")
                        : ("The examiner asks for a copy", "Not one remark, and your handbook goes around the Central Bank. But the usual checks would have passed too, for less than half the price.");
                default:
                    string lost = Words.Short(bank.CrisisLoss) + " of loans is not paid back this year. " + (bank.SoldAtLoss > Money.Zero ? "Savers need their money too. You are short of cash, sell bonds below the price you paid, and lose another " + Words.Short(bank.SoldAtLoss) + ". " : ""), end = bank.PutInNow > Money.Zero
                        ? "Too little of your own money is left. The Central Bank gives you " + BankEngine.DaysToRaise + " days, and you put in " + Words.Short(bank.PutInNow) + " to save the bank." : "Your own money takes the hit, " + Words.Short(bank.Own) + " of it is left, and no saver loses a cent.";
                    return choice == 0 ? ("January, as always", lost + "You still pay yourself. " + end) : choice == 1 ? ("The doors stay open, the desk is closed", lost + "New loans would have earned something too, and good customers have found another bank. " + end)
                        : ("You keep your nerve", lost + "You look twice at new loans and leave every dollar of profit in the bank. " + end);
            }
        }

        private static string Remember(int part)
        {
            switch (part)
            {
                case PracticeBank.Rate: return "Savings are what a bank works with. Pay enough to get them, and not more. Some of them come only for the rate.";
                case PracticeBank.Lending: return "Look at what is left after the loans that are never paid back, not at the rate. And those losses were from a good year.";
                case PracticeBank.Payout: return "Your own money is the cushion for bad days. Take out what the bank does not need, and never the cushion itself.";
                case PracticeBank.Ready: return "A healthy bank can die within a week if people stop trusting it. Cash and trust keep it alive.";
                case PracticeBank.Bonds: return "Long bonds are a bet that interest rates will not rise. Money that may be needed soon belongs in short ones.";
                case PracticeBank.Checks: return "Good checks are cheaper than fines. If you let the bank run in a careful, balanced or aggressive way, they are kept strong enough for you.";
                default: return "Bad years pass. Banks with enough of their own money get through them, and then buy up the others.";
            }
        }

        /// <summary>The same thing at the player's own bank, or in the world of this run.</summary>
        private static string Real(int part, BankView? bank, BanksView banks)
        {
            string name = bank == null ? "" : bank.Quote.Name;
            switch (part)
            {
                case PracticeBank.Rate:
                    return bank == null ? "Banks in this world usually pay savers " + Words.Percent(banks.DepositRate, "0.00") + " at the moment." : name + " pays savers " + Words.Percent(bank.DepositRate, "0.00") + ". The usual is " + Words.Percent(bank.MarketRate, "0.00") + ". It has " + Words.Short(bank.Quote.Deposits) + " of savings.";
                case PracticeBank.Lending:
                    if (bank == null) return "";
                    Money all = Money.Zero, earns = Money.Zero, loses = Money.Zero;
                    foreach (BankLoansView loans in bank.Loans)
                    {
                        all += loans.Balance;
                        earns += loans.Balance * loans.Rate;
                        loses += loans.Balance * loans.Loss;
                    }
                    return all <= Money.Zero ? name + " has not lent out anything yet." : name + " has lent out " + Words.Short(all) + ". It earns " + Words.Short(earns) + " a year on that and loses about " + Words.Short(loses) + ", as things are now.";
                case PracticeBank.Payout:
                    return bank == null ? "Every bank needs at least " + Percent(banks.Lowest + banks.Buffer) + " of its own money against its loans. Home loans count only in part, as there is a house behind them."
                        : bank.CanLose > Money.Zero ? name + " has " + Words.Short(bank.Capital) + " of its own money. It could lose " + Words.Short(bank.CanLose) + " before the Central Bank steps in." : name + " has " + Words.Short(bank.Capital) + " of its own money, which is less than it needs.";
                case PracticeBank.Ready:
                    return bank == null || bank.Quote.Deposits <= Money.Zero ? "" : name + " has " + Words.Short(bank.Cash) + " in cash. With its bonds it could pay out " + WithinDays(bank) + " of all savings within days.";
                case PracticeBank.Bonds:
                    return bank == null || bank.Bonds <= Money.Zero ? "" : "The bonds of " + name + " run " + Words.Times(bank.BondYears) + " years on average. If all interest rates rose by 2%, they would lose " + Words.Short(Words.Size(bank.BondsIfRise)) + ".";
                case PracticeBank.Checks:
                    return bank == null ? "" : "The next exam at " + name + " is on " + bank.NextExam.Words + ". Its controls are " + (bank.Controls < bank.LeastControls ? "too weak, so there would be a fine." : "good enough to pass.");
                default:
                    return bank == null ? "" : BankScreens.InCrisis(bank);
            }
        }

        internal static string WithinDays(BankView bank) => Words.Percent(Fix.Min(Fix.One, Fix.Ratio(bank.PaysWithinDays.Cents, Math.Max(1, bank.Quote.Deposits.Cents))), "0");

        // ---- The end ----------------------------------------------------------------------------------------

        private void AddEnd(Page page, Fix needed, BankView? mine)
        {
            page.Subtitle = "How to run a bank, part " + Text(Titles.Length) + " of " + Text(Titles.Length);
            page.Footer.Add(To(Last - 1, "Back", ButtonStyle.Quiet));
            if (!IsFinished)
            {
                page.Text("open", "A few decisions are still open. Your practice bank cannot finish its three years without them.", Tone.Normal);
                for (int i = 0; i < _answers.Length; i++)
                {
                    if (_answers[i] < 0) page.Add("part " + Text(i), new RowItem { Title = Titles[i], Detail = Question(i), Tap = To(i, "Open", ButtonStyle.Second) });
                }
                return;
            }
            if (!_kit.Settings.HasSeenTip(Seen)) _kit.Settings.Count("help bankguide finished");
            _kit.Settings.SeeTip(Seen);
            var bank = new PracticeBank(_answers, needed);
            Money best = PracticeBank.AtBest(needed).Gain;
            int good = 0;
            for (int i = 0; i < _answers.Length; i++) good += PracticeBank.IsBest(i, _answers[i]) ? 1 : 0;
            page.Add("gain", new HeroItem
            {
                Label = bank.Gain < Money.Zero ? "Lost in three years, one of them bad" : "Earned in three years, one of them bad", Value = Words.Short(Words.Size(bank.Gain)), Change = good + " of " + Text(Last) + " decisions were the best ones", ChangeTone = good * 2 > Last ? Tone.Up : Tone.Quiet,
                Note = (bank.PutIn > Money.Zero ? "You had to put in " + Words.Short(bank.PutIn) + " to save it. " : "") + (good == Last ? "Nobody could have done better." : "The best anyone can do is " + Words.Short(best) + "."),
            });
            page.Heading("Your decisions");
            for (int i = 0; i < _answers.Length; i++)
            {
                bool isBest = PracticeBank.IsBest(i, _answers[i]);
                page.Add("part " + Text(i), new RowItem { Title = Titles[i], Detail = Choices(i, bank)[_answers[i]].Item1, Note = isBest ? "Best choice" : "Try again", NoteTone = isBest ? Tone.Up : Tone.Accent, Tap = To(i, "Open", ButtonStyle.Second) });
            }
            page.Heading("Running your own");
            page.Row("way", "Choose a way to run it", "Careful, balanced or aggressive. The rates, loans, bonds and checks follow from that.");
            page.Row("look", "Look in four times a year", "After each quarter, see how safe it is and what it earned you.");
            page.Row("help", "Help early", "If it warns you, put in money before savers get nervous. It costs less than later.");
            page.Row("take", "Enjoy the good years", "Every quarter it pays you what it does not need. Leave the cushion alone.");
            page.Footer.Add(mine != null ? _kit.Go("To your bank", "Open " + mine.Quote.Name, "bank:" + Text(mine.Quote.Number), ButtonStyle.Main) : _kit.Go("See the banks", "Open the page about banks", "banks", ButtonStyle.Main));
            page.Actions("again", PageButton.Do("Start over", "Play the three years again", () => { Reset(); _kit.Nav.Swap("bankguide:0"); return ""; }, ButtonStyle.Quiet));
        }
    }
}
