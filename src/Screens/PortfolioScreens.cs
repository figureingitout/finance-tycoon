using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>What the player has: net worth, what is coming up, shares, orders and moving money.</summary>
    internal sealed class PortfolioScreens
    {
        private const int ComingShown = 3;
        private const int PartsShown = 5;

        /// <summary>How many buildings, businesses or banks are listed here. The rest are one tap away.</summary>
        private const int OwnShown = 3;

        /// <summary>With fewer days than this, the little line would say nothing.</summary>
        private const int FewestPoints = 8;

        private readonly ScreenKit _kit;
        private readonly OptionScreens _options;
        private string _amount = "500";

        public PortfolioScreens(ScreenKit kit, OptionScreens options)
        {
            _kit = kit;
            _options = options;
        }

        public async Task AddPortfolioAsync(Page page)
        {
            LifeView life = await _kit.Game.GetLifeAsync();
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            WorthView worth = await _kit.Game.GetWorthAsync();
            page.Title = "Portfolio";

            Money change = worth.Now - worth.MonthStart;
            page.Add("worth", new HeroItem
            {
                Label = "Net worth", Value = Words.Money(worth.Now), Amount = worth.Now, Change = change == Money.Zero ? "No change this month" : Words.Money(Words.Size(change)) + " this month",
                ChangeTone = Words.ToneOf(change), Picture = await EstateScreens.HomePictureAsync(_kit), Line = worth.Days.Count + 1 < FewestPoints ? null : ChartScreens.Worth(worth.Days, worth.Now), LineWords = "Line of your net worth over the past year",
                Tap = _kit.Go("Details", "Open net worth", "worth"),
            });

            GoalView goal = await _kit.Game.GetGoalAsync();
            RowItem? target = goal.IsDone ? null : GoalScreens.Row(_kit, goal);
            if (target != null) page.Add("goal", target);

            AddAlerts(page, life, mine);
            await YearScreens.AddCardAsync(page, _kit);
            await ChoiceScreens.AddCardAsync(page, _kit);
            await RivalScreens.AddCardAsync(page, _kit);
            List<FirmQuote> firms = (await _kit.Game.GetFirmsAsync()).Mine;
            List<BankQuote> banks = (await _kit.Game.GetBanksAsync()).Mine;
            foreach (FirmQuote firm in firms)
            {
                if (firm.Bills <= Money.Zero) continue;
                var card = page.Add("firm bills " + firm.Number, new CardItem { Kind = CardKind.Alert, Title = firm.Name + " cannot pay its bills", Detail = "It owes " + Words.Money(firm.Bills) + ". Businesses that stay behind for 60 days are closed." });
                card.Actions.Add(_kit.Go("Look at it", "Open " + firm.Name, "firm:" + firm.Number, ButtonStyle.Main));
            }
            foreach (BankQuote bank in banks)
            {
                if (!bank.IsRun && bank.Stage == BankStage.Sound) continue;
                var card = page.Add("bank trouble " + bank.Number, new CardItem { Kind = CardKind.Alert, Title = bank.IsRun ? "People take their money out of " + bank.Name : bank.Stage == BankStage.Managed ? "The Central Bank runs " + bank.Name : bank.Name + " has too little capital or cash", Detail = "Its capital is " + Words.Percent(bank.Ratio) + ", and " + Words.Percent(bank.Needed) + " is needed." });
                card.Actions.Add(_kit.Go("Look at it", "Open " + bank.Name, "bank:" + bank.Number, ButtonStyle.Main));
            }
            // One thing at a time: the account comes when no other first step is waiting.
            await AddStepAsync(page, life, mine);
            if (!mine.HasAccount && !page.Items.Exists(item => item.Key == "step") && await ChallengeScreens.IsOpenAsync(_kit, PlayArea.Shares)) await OrderScreens.AddAccountAsync(page, _kit, false);
            await WeeklyScreens.AddRowAsync(page, _kit, !mine.HasAccount || page.Items.Exists(item => item.Key == "step"));

            IReadOnlyList<ComingUpView> coming = await _kit.Game.GetComingUpAsync();
            if (coming.Count > 0)
            {
                page.Heading("Coming up", _kit.Go("See all", "See everything coming up", "coming"));
                await AddComingRows(page, coming, ComingShown);
            }

            page.Heading("What you have", _kit.Go("Move money", "Move money between your accounts", "money"));
            AddAllocation(page, life, mine);
            AddOwn(page, "Your property", "lots", (await _kit.Game.GetEstateAsync()).Mine, lot => EstateScreens.AddOwnRow(page, _kit, lot));
            // What belongs to another business or to a trust is not in the net worth of the player.
            AddOwn(page, "Your businesses", "companies", firms.FindAll(firm => firm.Holder.Length == 0), firm => FirmScreens.AddOwnRow(page, _kit, firm));
            AddOwn(page, "Your banks", "banks", banks, bank => BankScreens.AddQuote(page, _kit, bank));
            OwnFundView fund = await _kit.Game.GetOwnFundAsync();
            if (fund.Exists)
            {
                page.Heading("Your hedge fund", _kit.Go("Open", "Open your hedge fund", "myfund"));
                page.Add("own fund", new RowItem { Icon = "hedgefund", Title = fund.Name, Detail = InvestorScreens.Summary(fund), Value = Words.Money(fund.Mine), Note = "Your part", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open " + fund.Name, "myfund") });
            }
            ManagerView house = await _kit.Game.GetManagerAsync();
            if (house.Exists)
            {
                page.Heading("Your asset manager", _kit.Go("Open", "Open your asset manager", "assetmanager"));
                page.Add("own manager", new RowItem { Icon = "etf", Title = house.Name, Detail = ManagerScreens.Summary(house), Value = Words.Money(house.Price + house.Till), Note = "The business", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open " + house.Name, "assetmanager") });
            }
            if (mine.HasAccount) AddShares(page, mine);

            page.Heading("More");
            page.Add("journal", new RowItem { Icon = "journal", Title = "Trade journal", Detail = "Every trade, and how it turned out", Tap = _kit.Go("Open", "Open the trade journal", "journal") });
            page.Add("orders", new RowItem
            {
                Icon = "orders", Title = "Waiting orders", Detail = mine.Orders.Count + mine.OptionOrders.Count == 0 ? "None" : Words.Count(mine.Orders.Count + mine.OptionOrders.Count, "order") + " not finished", Tap = _kit.Go("Open", "Open waiting orders", "orders"),
            });
            if (life.Goods > Money.Zero) page.Add("goods", new RowItem { Icon = "goods", Title = "Your goods", Detail = "In store and on the way", Value = Words.Money(life.Goods), Tap = _kit.Go("Open", "Open freight and storage", "freight") });
            page.Add("debts", new RowItem { Icon = "savings", Title = "Savings and debts", Detail = "Retirement, loans and paying extra", Tap = _kit.Go("Open", "Open savings and debts", "debts") });
            page.Add("credit", new RowItem { Icon = "score", Title = "Credit report", Detail = "Your score, loans and cards", Tap = _kit.Go("Open", "Open your credit report", "credit") });
            page.Text("note", Words.Disclaimer);
        }

        // ---- What needs the player, and what to do next ------------------------------------------------------

        private void AddAlerts(Page page, LifeView life, PortfolioView mine)
        {
            string title = "", detail = "";
            if (mine.State == MarginState.Called)
            {
                title = "Margin call";
                detail = "Add " + Words.Money(mine.MustKeep - mine.Backing) + " or sell something before the market closes on " + mine.Deadline.Words + ". After that your broker sells for you.";
            }
            else if (mine.State == MarginState.Selling)
            {
                title = "Your broker is closing positions";
                detail = "You can trade again when it is done.";
            }
            else if (mine.State == MarginState.Warned)
            {
                title = mine.ContractValue > Money.Zero ? "Little is left behind your positions" : "Your loan is close to its limit";
                detail = "You have " + Words.Money(mine.Backing - mine.MustKeep) + " of room before a margin call.";
            }
            if (title.Length > 0)
            {
                var card = page.Add("margin", new CardItem { Kind = CardKind.Alert, Title = title, Detail = detail });
                card.Actions.Add(_kit.Go("Add money", "Move money to your brokerage account", "money", ButtonStyle.Main));
                card.Actions.Add(_kit.Sheet("What is that?", "What a margin call is", "term:margin_call", ButtonStyle.Quiet));
            }
            if (life.OverdueBills > Money.Zero)
                page.Add("overdue", new CardItem { Kind = CardKind.Alert, Title = "Unpaid bills: " + Words.Money(life.OverdueBills), Detail = "They are paid as soon as there is money in your bank account." });
        }

        /// <summary>The next of the first steps. All of them can be skipped, and none unlocks anything.</summary>
        private async Task AddStepAsync(Page page, LifeView life, PortfolioView mine)
        {
            foreach (GuideStep step in _kit.Guide.Steps)
            {
                if (!_kit.Settings.IsStepDone(step.Id) && await IsDoneAsync(step.Check, life, mine)) _kit.Settings.FinishStep(step.Id);
            }
            if (!_kit.Settings.FirstSteps) return;
            var steps = new List<GuideStep>();
            foreach (GuideStep step in _kit.Guide.Steps) if (await ChallengeScreens.IsOpenAsync(_kit, step)) steps.Add(step);
            GuideStep? next = steps.Find(step => !_kit.Settings.IsStepDone(step.Id));

            // Opening an account has a card of its own on this screen.
            if (next == null || next.Check == "has_brokerage") return;
            int number = steps.IndexOf(next) + 1;
            var card = page.Add("step", new CardItem { Kind = CardKind.Step, Title = next.Title, Detail = next.Text + "\nFirst steps, " + number + " of " + steps.Count });
            GuideLesson? lesson = _kit.Guide.Lesson(next.Lesson);
            if (lesson != null && !_kit.Settings.IsLessonDone(lesson.Id)) card.Actions.Add(_kit.Lessons.StartButton(lesson, "Start the lesson"));
            else card.Actions.Add(_kit.Go("Show me", "Show me where: " + next.Title, next.Opens, ButtonStyle.Main));
            card.Actions.Add(PageButton.Do("Skip", "Skip this step", () => { _kit.Settings.FinishStep(next.Id); return ""; }));
            card.Actions.Add(PageButton.Do("Hide all", "Hide all first steps", () => { _kit.Settings.FirstSteps = false; return "First steps are hidden. You can bring them back in Settings."; }, ButtonStyle.Quiet));
        }

        private const int NewForDays = 30;

        /// <summary>Answers one of <see cref="GuideBook.Checks"/>, for lessons.</summary>
        public async Task<bool> IsDoneAsync(string check)
        {
            LifeView life = await _kit.Game.GetLifeAsync();
            switch (check)
            {
                case "is_new": return (await _kit.Game.GetClockAsync()).Date.DayNumber - (await _kit.Game.GetWorthAsync()).Since.DayNumber < NewForDays;
                case "is_older": return life.Age >= 50;
                case "has_building": return life.Property > Money.Zero;
                case "has_child": return (await _kit.Game.GetFamilyAsync()).Children.Count > 0;
                default: return await IsDoneAsync(check, life, await _kit.Game.GetPortfolioAsync());
            }
        }

        private async Task<bool> IsDoneAsync(string check, LifeView life, PortfolioView mine)
        {
            switch (check)
            {
                case "has_job": return life.JobTitle.Length > 0;
                case "has_brokerage": return life.HasBrokerage;
                case "has_position": return mine.Positions.Count > 0;
                case "has_traded": return (await _kit.Game.GetJournalAsync()).Entries.Count > 0;
                case "has_note": return (await _kit.Game.GetJournalAsync()).Entries.Exists(entry => entry.Reason != TradeReason.None || entry.Note.Length > 0);
                case "has_cushion": return life.Cash >= life.MonthlySpending * Fix.FromInt(3) && life.MonthlySpending > Money.Zero;
                case "holds_five": return mine.Positions.FindAll(position => position.Quote.Kind == AssetKind.Share).Count >= 5 || mine.Positions.Exists(position => position.Shares > 0 && position.Quote.IsBroad);
                case "has_seen_score": return _kit.Settings.CountOf("screen credit") > 0;
                case "has_firm": return life.Businesses > Money.Zero;
                case "has_review": return _kit.Settings.CountOf("help review") > 0;
                default: throw new ArgumentOutOfRangeException(nameof(check), check);
            }
        }

        // ---- Coming up --------------------------------------------------------------------------------------

        private async Task AddComingRows(Page page, IReadOnlyList<ComingUpView> coming, int most)
        {
            GameDate today = (await _kit.Game.GetClockAsync()).Date;
            for (int i = 0; i < Math.Min(most, coming.Count); i++)
            {
                ComingUpView item = coming[i];
                string place = Routes.For(item.Topic, item.Company);
                page.Add("coming " + i, new RowItem
                {
                    Title = item.Text, Detail = Words.Until(item.Date, today), Value = item.Amount == Money.Zero ? "" : (item.IsPayment ? "-" : "+") + Words.Money(item.Amount),
                    Tap = place.Length == 0 ? null : _kit.Go("Open", "Open " + item.Text, place),
                });
            }
        }

        public async Task AddComingAsync(Page page)
        {
            page.Title = "Coming up";
            page.Subtitle = "The next 45 days";
            IReadOnlyList<ComingUpView> coming = await _kit.Game.GetComingUpAsync();
            await AddComingRows(page, coming, int.MaxValue);
            page.Text("note", coming.Count == 0 ? "Nothing is due." : "Weekly costs such as food are not listed. Amounts can still change a little.");
        }

        // ---- What there is ----------------------------------------------------------------------------------

        private static void AddAllocation(Page page, LifeView life, PortfolioView mine)
        {
            var parts = new List<(string Label, Money Amount)>
            {
                ("Shares", HeldIn(mine, AssetKind.Share)), ("Funds", HeldIn(mine, AssetKind.Fund)), ("Bonds", HeldIn(mine, AssetKind.Bond)), ("Crypto", HeldIn(mine, AssetKind.Coin)), ("Options", mine.OptionsOwned), ("Your businesses", life.Businesses), ("Your banks", life.Banks), ("Your hedge fund", life.HedgeFund), ("Your asset manager", life.AssetManager), ("Property", life.Property), ("Boats, cars and art", life.Things), ("Giant projects", life.Giants), ("Goods", life.Goods), ("Cash", Money.Max(Money.Zero, mine.HasAccount ? mine.BankCash + mine.Cash : life.Cash)), ("Set aside for tax", life.TaxSavings), ("Retirement", life.Retirement),
            };
            AddSplit(page, "split", "", parts);
        }

        private void AddOwn<T>(Page page, string title, string place, List<T> own, Action<T> add)
        {
            if (own.Count == 0) return;
            page.Heading(title, _kit.Go(own.Count > OwnShown ? "See all " + Words.Number(own.Count) : "Open", "See " + title.ToLowerInvariant(), place));
            for (int i = 0; i < Math.Min(OwnShown, own.Count); i++) add(own[i]);
        }

        private static Money HeldIn(PortfolioView mine, AssetKind kind)
        {
            Money total = Money.Zero;
            foreach (PositionView position in mine.Positions)
            {
                if (position.Shares > 0 && position.Quote.Kind == kind) total += position.Value;
            }
            return total;
        }

        private static void AddSplit(Page page, string key, string title, List<(string Label, Money Amount)> parts)
        {
            parts.RemoveAll(part => part.Amount <= Money.Zero);
            Money total = Money.Zero;
            foreach ((string _, Money amount) in parts) total += amount;
            if (total <= Money.Zero) return;
            var split = page.Add(key, new SplitItem { Title = title });
            foreach ((string label, Money amount) in parts)
            {
                double share = (double)amount.Cents / total.Cents;
                split.Parts.Add(new SplitPart(label, (share * 100).ToString(share < 0.01 ? "0.0" : "0", CultureInfo.InvariantCulture) + "%", share));
            }
        }

        private void AddShares(Page page, PortfolioView mine)
        {
            Money open = Money.Zero;
            foreach (PositionView position in mine.Positions) open += position.Quote.IsContract ? position.Unsettled : position.Gain;
            foreach (OptionHoldingView option in mine.Options) open += option.Gain;
            var figures = page.Add("account", new FiguresItem()
                .Add("Brokerage account", Words.Money(mine.Equity), _kit.Term("brokerage"))
                .Add("Buying power", Words.Money(mine.BuyingPower), _kit.Term("buying_power"))
                .Add("Gain on what you own", Words.Money(Words.Size(open)), _kit.Term("gain"), Words.ToneOf(open))
                .Add("Gain already taken", Words.Money(Words.Size(mine.GainsTaken)), _kit.Term("gain"), Words.ToneOf(mine.GainsTaken))
                .Add("Dividends and interest", Words.Money(mine.Dividends), _kit.Term("dividend"))
                .Add("Interest and fees", Words.Money(mine.CostsPaid)));
            if (mine.Loan > Money.Zero) figures.Add("Broker loan", Words.Money(mine.Loan) + " at " + Words.Percent(mine.LoanRate), _kit.Term("margin"));
            if (mine.SetAside > Money.Zero) figures.Add("Set aside for new shares", Words.Money(mine.SetAside));
            if (mine.ShortValue > Money.Zero) figures.Add("To buy back", Words.Money(mine.ShortValue), _kit.Term("short_selling"));

            if (mine.ContractValue > Money.Zero) figures.Add("Deposits that must stay", Words.Money(mine.ContractDeposit), _kit.Term("must_keep")).Add("Your own money behind them", Words.Money(mine.Backing), _kit.Term("own_money"));

            page.Heading("Your investments", _kit.Go("Find more", "Open the market", "market"));
            if (!mine.Positions.Exists(position => !position.Quote.IsContract)) page.Text("no-positions", "Nothing yet. Pick a company, fund, bond or coin on the Market tab.");
            foreach (PositionView position in mine.Positions)
            {
                QuoteView quote = position.Quote;
                if (quote.IsContract) continue;
                Fix gain = position.Cost <= Money.Zero ? Fix.Zero : Ratio(position.Gain, position.Cost);
                page.Add("position " + quote.Id, new RowItem
                {
                    Title = quote.Name, Detail = (position.Shares < 0 ? "Short " : "") + Words.Units(position.Shares, quote) + " at " + Words.Price(quote.Price, quote),
                    Value = Words.Money(position.Value), Note = Words.Money(Words.Size(position.Gain)) + " (" + Words.Move(gain) + ")", NoteTone = Words.ToneOf(position.Gain),
                    Tap = _kit.Go("Open", "Open " + quote.Name, "company:" + quote.Id),
                });
            }
            if (mine.Positions.Exists(position => position.Quote.CountsAs != 0))
                page.Text("counts-as", "Your own large orders moved some of these prices. Your account and your net worth count the prices from before, until the new ones have held for about two weeks.");
            _options.AddOwn(page, mine);
            AddSectors(page, mine);
            if (mine.ContractValue <= Money.Zero) return;
            page.Heading("Futures and currencies");
            page.Text("contracts-mean", "The amounts are full values. You put down only a deposit, and each evening the day's gain or loss moves in or out of your cash.");
            foreach (PositionView position in mine.Positions)
            {
                QuoteView quote = position.Quote;
                if (!quote.IsContract) continue;
                page.Add("position " + quote.Id, new RowItem
                {
                    Title = quote.Name, Detail = (position.Shares < 0 ? "Short " : "") + Words.Units(position.Shares, quote) + " at " + Words.Price(quote.Price, quote), Value = Words.Money(position.Value),
                    Note = Words.Money(Words.Size(position.Gain)), NoteTone = Words.ToneOf(position.Gain), Tap = _kit.Go("Open", "Open " + quote.Name, "company:" + quote.Id),
                });
            }
        }

        private static Fix Ratio(Money part, Money whole) =>
            Fix.FromRaw(Math.Max(-9_000 * Fix.Scale, Math.Min(9_000 * Fix.Scale, (long)Math.Max(-9e18m, Math.Min(9e18m, (decimal)part.Cents / whole.Cents * Fix.Scale)))));

        private static void AddSectors(Page page, PortfolioView mine)
        {
            var bySector = new SortedDictionary<Sector, Money>();
            foreach (PositionView position in mine.Positions)
            {
                if (position.Shares <= 0 || position.Quote.Kind != AssetKind.Share) continue;
                bySector.TryGetValue(position.Quote.Sector, out Money before);
                bySector[position.Quote.Sector] = before + position.Value;
            }
            if (bySector.Count < 2) return;
            var parts = new List<(string Label, Money Amount)>();
            foreach (KeyValuePair<Sector, Money> item in bySector) parts.Add((Words.SectorName(item.Key), item.Value));
            parts.Sort((a, b) => b.Amount != a.Amount ? b.Amount.CompareTo(a.Amount) : string.CompareOrdinal(a.Label, b.Label));
            if (parts.Count > PartsShown + 1)
            {
                Money rest = Money.Zero;
                for (int i = PartsShown; i < parts.Count; i++) rest += parts[i].Amount;
                parts.RemoveRange(PartsShown, parts.Count - PartsShown);
                parts.Add(("Everything else", rest));
            }
            AddSplit(page, "sectors", "Your shares by business", parts);
        }

        public async Task AddWorthAsync(Page page)
        {
            page.Title = "Net worth";
            WorthView worth = await _kit.Game.GetWorthAsync();
            LifeView life = await _kit.Game.GetLifeAsync();
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            Money change = worth.Now - worth.First;
            page.Add("worth", new HeroItem
            {
                Label = "Now", Value = Words.Money(worth.Now), Change = change == Money.Zero ? "No change" : Words.Money(Words.Size(change)), ChangeTone = Words.ToneOf(change), Note = "Since " + worth.Since.Words,
            });
            page.Add("chart", new ChartItem { Draw = (width, height, text) => ChartScreens.Worth(worth, width, height, text) });
            page.Heading("You own");
            page.Row("bank", "Bank account", "", Words.Money(life.Cash), _kit.Go("Open", "Move money", "money"));
            if (mine.HasAccount)
            {
                foreach ((AssetKind kind, string label) in new[] { (AssetKind.Share, "Shares"), (AssetKind.Fund, "Funds"), (AssetKind.Bond, "Bonds"), (AssetKind.Coin, "Crypto") })
                {
                    Money held = HeldIn(mine, kind);
                    if (held > Money.Zero || kind == AssetKind.Share) page.Row("held " + kind, label, kind == AssetKind.Coin && mine.WalletValue > Money.Zero ? Words.Money(mine.WalletValue) + " of it in your own wallet" : "", Words.Money(held), _kit.Go("Open", "Open your portfolio", "portfolio"));
                }
                if (mine.OptionsOwned > Money.Zero) page.Row("options", "Options", "", Words.Money(mine.OptionsOwned), _kit.Go("Open", "Open your portfolio", "portfolio"));
                page.Row("broker-cash", "Cash in the brokerage account", "", Words.Money(mine.Cash));
                if (mine.Unsettled > Money.Zero) page.Row("unsettled", "Gains on contracts, paid this evening", "", Words.Money(mine.Unsettled));
            }
            if (life.Property > Money.Zero) page.Row("property", "Property", life.Debts.Exists(debt => debt.Name.StartsWith("Mortgage", StringComparison.Ordinal)) ? "Before mortgages, which are listed below" : "", Words.Money(life.Property), _kit.Go("Open", "See your property", "lots"));
            if (life.Businesses > Money.Zero) page.Row("businesses", "Your businesses", "", Words.Money(life.Businesses), _kit.Go("Open", "See your businesses", "companies"));
            if (life.Banks > Money.Zero) page.Row("banks", "Your banks", "", Words.Money(life.Banks), _kit.Go("Open", "See your banks", "banks"));
            if (life.HedgeFund > Money.Zero) page.Row("hedgefund", "Your part of your hedge fund", "", Words.Money(life.HedgeFund), _kit.Go("Open", "Open your hedge fund", "myfund"));
            if (life.AssetManager > Money.Zero) page.Row("manager", "Your asset manager", "", Words.Money(life.AssetManager), _kit.Go("Open", "Open your asset manager", "assetmanager"));
            if (life.Giants > Money.Zero) page.Row("giants", "Giant projects", "", Words.Money(life.Giants), _kit.Go("Open", "See your giant projects", "giants"));
            if (life.Things > Money.Zero) page.Row("things", "Boats, cars and art", "", Words.Money(life.Things), _kit.Go("Open", "See your boats, cars and art", "things"));
            if (life.Goods > Money.Zero) page.Row("goods", "Goods in store and on the way", "", Words.Money(life.Goods), _kit.Go("Open", "Open freight and storage", "freight"));
            if (life.TaxSavings > Money.Zero) page.Row("tax", "Set aside for tax", "", Words.Money(life.TaxSavings), _kit.Go("Open", "Open taxes", "taxes"));
            if (life.Retirement > Money.Zero) page.Row("retirement", "Retirement savings", "", Words.Money(life.Retirement), _kit.Go("Open", "Open savings and debts", "debts"));
            if (life.Deposits > Money.Zero) page.Row("deposits", "Deposits that come back to you", "", Words.Money(life.Deposits));
            if (life.TaxDue < Money.Zero) page.Row("refund", "Tax that comes back to you", "", Words.Money(-life.TaxDue), _kit.Go("Open", "Open taxes", "taxes"));
            if (life.Debts.Count == 0 && life.TaxDue <= Money.Zero && mine.Loan <= Money.Zero && mine.ShortValue <= Money.Zero && mine.OptionsOwed <= Money.Zero && mine.Unsettled >= Money.Zero && life.OverdueBills <= Money.Zero) return;
            page.Heading("You owe");
            for (int i = 0; i < life.Debts.Count; i++) page.Row("debt " + i, life.Debts[i].Name, "", Words.Money(life.Debts[i].Balance), _kit.Go("Open", "Open savings and debts", "debts"));
            if (mine.Loan > Money.Zero) page.Row("loan", "Broker loan", "", Words.Money(mine.Loan));
            if (mine.ShortValue > Money.Zero) page.Row("short", "Sold short, to buy back", "", Words.Money(mine.ShortValue));
            if (mine.OptionsOwed > Money.Zero) page.Row("options-sold", "Options you sold, to buy back", "", Words.Money(mine.OptionsOwed), _kit.Go("Open", "Open your portfolio", "portfolio"));
            if (mine.Unsettled < Money.Zero) page.Row("unsettled", "Losses on contracts, taken this evening", "", Words.Money(-mine.Unsettled));
            if (life.TaxDue > Money.Zero) page.Row("tax-due", "Tax so far, not paid yet", "", Words.Money(life.TaxDue), _kit.Go("Open", "Open taxes", "taxes"));
            if (life.OverdueBills > Money.Zero) page.Row("overdue", "Unpaid bills", "", Words.Money(life.OverdueBills));
        }

        // ---- Orders -----------------------------------------------------------------------------------------

        public async Task AddOrdersAsync(Page page)
        {
            page.Title = "Waiting orders";
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            foreach (OrderView order in mine.Orders) AddOrder(page, _kit, order);
            foreach (OptionOrderView order in mine.OptionOrders) _options.AddWaiting(page, order);
            if (mine.Orders.Count + mine.OptionOrders.Count == 0) page.Text("none", "No orders are waiting. Finished trades are in the trade journal.");
        }

        public static void AddOrder(Page page, ScreenKit kit, OrderView order, int firm = 0)
        {
            var card = page.Add("waiting " + order.Number, new CardItem
            {
                Kind = CardKind.Step, Title = Words.SideName(order.Side) + " " + Words.Units(order.Shares, order.Kind, order.Full, order.Power) + " of " + order.Company,
                Detail = order.Type == TradeType.Exit ? Exits(order) + ". Whichever comes first." : (order.Type == TradeType.Stop ? "When the price reaches " : "At ") + Words.Price(order.Price, order.Kind, order.Power) + (order.Type == TradeType.Stop ? "" : " or better")
                    + (order.Filled > 0 ? ". " + (order.Full > 1 || order.Kind == AssetKind.Coin ? Words.Units(order.Filled, order.Kind, order.Full, order.Power) : Words.Number(order.Filled)) + " done" : "") + (order.Lasting ? ". Waits until you cancel it." : order.Kind == AssetKind.Coin ? ". Ends at midnight." : ". Ends at the next close.")
                    + (order.ExitStop > 0 || order.ExitTarget > 0 ? " Then: " + Exits(order) + "." : ""),
            });
            card.Actions.Add(kit.Sheet("Change", "Change the order for " + order.Company, "change:" + order.Number + (firm == 0 ? "" : ":" + firm)));
            card.Actions.Add(kit.Act("Cancel order", "Cancel the order for " + order.Company, new CancelOrder(order.Number, firm)));
        }

        private static string Exits(OrderView order) => (order.ExitStop > 0 ? "Stop-loss at " + Words.Price(order.ExitStop, order.Kind, order.Power) : "") + (order.ExitStop > 0 && order.ExitTarget > 0 ? ", " : "") + (order.ExitTarget > 0 ? "profit target at " + Words.Price(order.ExitTarget, order.Kind, order.Power) : "");

        // ---- Moving money -----------------------------------------------------------------------------------

        /// <summary>What the figure at the top of every screen is made of.</summary>
        public async Task AddFreeAsync(Page page)
        {
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            page.Title = "Free to spend";
            page.Add("free", new HeroItem { Label = "In your bank account", Value = Words.Money(mine.FreeToSpend) });
            page.Add("not", new TextItem { Text = "You can spend this on anything. Money in your brokerage account is not counted, because it only buys investments until you move it to the bank. Money inside your businesses and what cards or loans would lend you are not counted either." });
            page.Actions("move", _kit.Go(mine.HasAccount ? "Move money" : "Open a brokerage account", mine.HasAccount ? "Move money between bank and brokerage" : "Open a brokerage account", "money", ButtonStyle.Main));
        }

        public async Task AddMoneyAsync(Page page)
        {
            page.Title = "Move money";
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            if (!mine.HasAccount)
            {
                await OrderScreens.AddAccountAsync(page, _kit, false);
                return;
            }
            var both = page.Add("both", new FiguresItem().Add("Bank account", Words.Money(mine.BankCash)).Add("Free in brokerage", Words.Money(mine.FreeCash)));
            if (mine.Loan > Money.Zero)
            {
                both.Add("Owed to your broker", Words.Money(mine.Loan));
                page.Add("owed", new TextItem { Text = "Money you move to your brokerage account pays this loan back first. Only what is left can be moved out again." });
            }
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 18, Typed = text => _amount = text });
            var chips = page.Add("amounts", new ChipsItem());
            foreach ((string label, string spoken, Money amount) in new[]
            {
                ("$500", "500 dollars", Money.FromUnits(500)), ("$5,000", "5,000 dollars", Money.FromUnits(5_000)),
                ("All in bank", "Everything in the bank account", mine.BankCash), ("All free", "Everything free in the brokerage account", mine.FreeCash),
            })
            {
                string typed = Words.Typed(amount);
                chips.Choices.Add(PageButton.Do(label, spoken, () => { _amount = typed; return ""; }));
            }
            page.Actions("move", new PageButton("To brokerage", "Move it to your brokerage account", () => MoveAsync(true), ButtonStyle.Main), new PageButton("To bank", "Move it to your bank account", () => MoveAsync(false)));

            page.Heading("Borrowing");
            PageButton turn = mine.Margin
                ? _kit.Act("Borrow from your broker", "Stop borrowing from your broker", new SetMargin(false))
                : _kit.Risky("margin", "Borrow from your broker", "Allow borrowing from your broker", new SetMargin(true));
            page.Add("margin", new ToggleItem
            {
                Title = "Borrow from your broker", On = mine.Margin, Tap = turn,
                Detail = mine.Margin ? "You can own up to twice your own money, and sell short. Loans cost " + Words.Percent(mine.LoanRate) + " a year."
                    : "It lets you own more than you can pay for, and sell short. Losses grow just as fast as gains.",
            });
            page.Actions("margin-means", _kit.Sheet("How borrowing works", "How borrowing from your broker works", "term:margin", ButtonStyle.Quiet));
        }

        private async Task<string> MoveAsync(bool toBroker)
        {
            return Words.TryMoney(_amount, out Money amount) ? (await _kit.SubmitAsync(new MoveBrokerageCash(amount, toBroker))).Message : Words.BadMoney;
        }
    }

    /// <summary>Which screen something in the news or the calendar is about.</summary>
    internal static class Routes
    {
        /// <summary>The page that a piece of news is about. Never empty: if there is nothing more to see, it is the news of that day.</summary>
        public static string For(NewsItem item)
        {
            if (item.Company == NewsItem.WholeMarket) return "chart:";
            bool isShares = item.Group == NewsGroup.Companies, isEconomy = item.Group == NewsGroup.Economy;
            bool isGeneral = isEconomy && item.Topic != NoticeTopic.Goods && item.Topic != NoticeTopic.Freight && item.Topic != NoticeTopic.Bank && item.Topic != NoticeTopic.Abroad && item.Topic != NoticeTopic.Rich && item.Topic != NoticeTopic.World;
            string place = isGeneral ? "economy" : For(item.Topic, item.Company);
            if (place.Length > 0) return place;
            return !isShares ? NewsOf(item.Date) : item.Launch > 0 ? "launch:" + item.Launch : item.Listed.Length > 0 ? "company:" + item.Listed : "launches";
        }

        /// <summary>Everything that happened on one day.</summary>
        public static string NewsOf(GameDate day) => "news:" + day.DayNumber.ToString(CultureInfo.InvariantCulture);

        /// <returns>A place, or empty if there is nothing more to see.</returns>
        public static string For(NoticeTopic topic, string company)
        {
            if (topic == NoticeTopic.Goods) return "good:" + company;
            if (topic == NoticeTopic.Freight) return "route:" + company;
            if (topic == NoticeTopic.Storage) return "freight";
            if (topic == NoticeTopic.Property) return company.Length > 0 ? "lot:" + company : "property";
            if (topic == NoticeTopic.Travel) return "travel";
            if (topic == NoticeTopic.Offices) return company.Length > 0 ? "office:" + company : "offices";
            if (topic == NoticeTopic.OwnBusiness) return company.Length > 0 ? "firm:" + company : "companies";
            if (topic == NoticeTopic.Bank) return company.Length > 0 ? "bank:" + company : "banks";
            if (topic == NoticeTopic.Rich) return "richlist";
            if (topic == NoticeTopic.World) return company.Length > 0 ? "event:" + company : "world";
            if (topic == NoticeTopic.Goal) return "goal";
            if (topic == NoticeTopic.Achievement) return "achievements";
            if (topic == NoticeTopic.Year) return "years";
            if (topic == NoticeTopic.Rival) return company.Length > 0 ? "rival:" + company : "rivals";
            if (topic == NoticeTopic.Choice) return company.Length > 0 ? "choice:" + company : "choices";
            if (topic == NoticeTopic.Weekly) return "weekly";
            if (topic == NoticeTopic.Things) return "things";
            if (topic == NoticeTopic.Giants) return company.Length > 0 ? "giant:" + company : "giants";
            if (topic == NoticeTopic.Fund) return "myfund";
            if (topic == NoticeTopic.Etfs) return company.Length > 0 ? "etf:" + company : "assetmanager";
            if (topic == NoticeTopic.Casino) return "casinos";
            if (topic == NoticeTopic.Giving) return company.Length > 0 ? "named:" + company : "giving";
            if (topic == NoticeTopic.PriceAlert) return AlertScreens.PlaceOf(company);
            if (company.Length > 0) return "company:" + company;
            switch (topic)
            {
                case NoticeTopic.Work: return "work";
                case NoticeTopic.Study: return "study";
                case NoticeTopic.Living: return "living";
                case NoticeTopic.Debts: return "debts";
                case NoticeTopic.Taxes: return "taxes";
                case NoticeTopic.Orders: return "journal";
                case NoticeTopic.Dividends: return "portfolio";
                case NoticeTopic.Interest: return "portfolio";
                case NoticeTopic.Family: return "family";
                case NoticeTopic.Margin: return "money";
                default: return "";
            }
        }

        public static string Icon(NoticeTopic topic, NewsGroup group)
        {
            if (topic == NoticeTopic.Goods) return "goods";
            if (topic == NoticeTopic.Freight || topic == NoticeTopic.Storage) return "freight";
            if (topic == NoticeTopic.Abroad || topic == NoticeTopic.Rich) return "economy";
            if (topic == NoticeTopic.World) return "world";
            if (topic == NoticeTopic.Goal) return "goal";
            if (topic == NoticeTopic.Achievement || topic == NoticeTopic.Year) return "medal";
            if (topic == NoticeTopic.PriceAlert) return "bell";
            if (topic == NoticeTopic.Rival) return "rivals";
            if (topic == NoticeTopic.Choice) return "choice";
            if (topic == NoticeTopic.Weekly) return "weekly";
            if (topic == NoticeTopic.Things) return "things";
            if (topic == NoticeTopic.Giants) return "giants";
            if (topic == NoticeTopic.Fund) return "hedgefund";
            if (topic == NoticeTopic.Etfs) return "etf";
            if (topic == NoticeTopic.Casino) return "casino";
            if (topic == NoticeTopic.Giving) return "giving";
            if (topic == NoticeTopic.Travel) return "freight";
            if (topic == NoticeTopic.OwnBusiness || topic == NoticeTopic.Bank || topic == NoticeTopic.Offices) return "companies";
            if (group != NewsGroup.You) return group == NewsGroup.Economy ? "economy" : "companies";
            switch (topic)
            {
                case NoticeTopic.Work: return "work";
                case NoticeTopic.Study: return "study";
                case NoticeTopic.Living: return "living";
                case NoticeTopic.Debts: return "savings";
                case NoticeTopic.Taxes: return "taxes";
                case NoticeTopic.Orders: return "orders";
                case NoticeTopic.Dividends: return "portfolio";
                case NoticeTopic.Interest: return "portfolio";
                case NoticeTopic.Family: return "family";
                case NoticeTopic.Margin: return "alert";
                case NoticeTopic.Property: return "property";
                default: return "info";
            }
        }
    }
}
