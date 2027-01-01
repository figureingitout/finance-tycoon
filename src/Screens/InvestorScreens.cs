using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Everybody else on the stock market: private investors, hedge funds, and the hedge fund that the player runs.</summary>
    internal sealed class InvestorScreens
    {
        private enum Tab { Funds, Kinds, Best }

        private const int BetsShown = 12;
        private static readonly Ink[] Colors = { Ink.Accent, Ink.Violet, Ink.Gold, Ink.Teal, Ink.Coral };

        private readonly ScreenKit _kit;
        private readonly DeskScreens _desk;
        private Tab _tab;

        /// <summary>The hedge fund whose bets are all shown, or empty.</summary>
        private string _allOf = "";
        private string _name = "", _amount = "", _moves = "";

        public InvestorScreens(ScreenKit kit, DeskScreens desk)
        {
            _kit = kit;
            _desk = desk;
        }

        /// <summary>Nothing typed or chosen in one run belongs in the next.</summary>
        public void Reset()
        {
            _tab = Tab.Funds;
            _allOf = _name = _amount = _moves = "";
        }

        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
        private static string Hundred(Fix part) => decimal.Truncate(part.ToDecimal() * 100).ToString(CultureInfo.InvariantCulture);

        private static string Letters(string name)
        {
            string[] words = name.Split(' ');
            return words.Length < 2 ? name.Substring(0, 1) : words[0].Substring(0, 1) + words[1].Substring(0, 1);
        }

        // ---- Everybody --------------------------------------------------------------------------------------

        /// <summary>The way there from the market's own page.</summary>
        public async Task AddRowAsync(Page page)
        {
            if (!_kit.Game.HasInvestors) return;
            OwnFundView fund = await _kit.Game.GetOwnFundAsync();
            page.Add("investors", new RowItem { Icon = "investors", Title = "Who else trades", Detail = fund.Exists ? "Private investors, hedge funds and " + fund.Name : "Private investors and hedge funds, and how to start your own", Tap = _kit.Go("Open", "See who else trades", "investors") });
        }

        public async Task AddInvestorsAsync(Page page)
        {
            page.Title = "Who else trades";
            InvestorsView all = await _kit.Game.GetInvestorsAsync();
            if (!all.Exist)
            {
                page.Text("none", "There are no private investors in this world.");
                return;
            }
            await AddOwnRowAsync(page);
            page.Add("today", new FiguresItem().Add("Private investors", Words.Number(all.People)).Add("They have together", Words.Short(all.Worth)).Add("Their trades today", Words.Number(all.TradesToday)).Add("Yesterday", Words.Number(all.TradesYesterday)));
            var tabs = page.Add("tabs", new ChipsItem());
            foreach ((Tab tab, string label, string spoken) in new[] { (Tab.Funds, "Hedge funds", "Show the hedge funds"), (Tab.Kinds, "Kinds of investors", "Show how each kind of investor does"), (Tab.Best, "Best results", "Show the investors with the best results") })
            {
                Tab target = tab;
                PageButton chip = PageButton.Do(label, spoken, () => { _tab = target; return ""; });
                chip.Selected = _tab == tab;
                tabs.Choices.Add(chip);
            }
            if (_tab == Tab.Kinds) AddKinds(page, all);
            else if (_tab == Tab.Best)
            {
                page.Text("best", "Out of " + Words.Number(all.People) + " people somebody is always lucky. That does not mean they will do well again.");
                foreach (InvestorQuote person in all.Best) page.Add("person " + Text(person.Number), Person(person));
            }
            else
            {
                page.Text("funds", "Each hedge fund has its own way of trading. The largest move billions, and some bet on falls. One that loses too much has to close.");
                foreach (HedgeFundQuote fund in all.Funds) if (fund.IsOpen) page.Add("fund " + Text(fund.Number), Fund(fund));
                List<HedgeFundQuote> closed = all.Funds.FindAll(fund => !fund.IsOpen);
                if (closed.Count > 0) page.Heading("Closed for now");
                foreach (HedgeFundQuote fund in closed) page.Add("fund " + Text(fund.Number), new RowItem { Title = fund.Name, Detail = "Lost too much. " + fund.Founder + " may start again" });
            }
            page.Text("note", Words.Disclaimer);
        }

        private static void AddKinds(Page page, InvestorsView all)
        {
            page.Text("kinds", "What each kind made this year, with savings that came in left out. Compare it with the market index.");
            var kinds = new List<InvestorKindView>(all.Kinds);
            kinds.Sort((a, b) => a.ThisYear != b.ThisYear ? b.ThisYear.CompareTo(a.ThisYear) : string.CompareOrdinal(a.Id, b.Id));
            foreach (InvestorKindView kind in kinds)
                page.Add("kind " + kind.Id, new RowItem
                {
                    Title = kind.Name, Detail = kind.About + " " + Words.Number(kind.People) + " of them. " + Hundred(kind.Ahead) + " out of 100 have more than they put in.",
                    Value = Words.Signed(kind.ThisYear), Note = "since New Year", NoteTone = Tone.Quiet,
                });
            if (all.GaveUp > 0) page.Text("gave-up", Words.Count(all.GaveUp, "investor") + " gave up so far, because hardly anything was left. Somebody new took each place.");
        }

        private PersonItem Person(InvestorQuote person) => new PersonItem
        {
            Initials = Letters(person.Name), Ink = Colors[person.Number % Colors.Length], Name = person.Name, Detail = person.Kind, Value = Words.Short(person.Worth), Note = Result(person.Gain), NoteTone = Words.ToneOf(person.Gain),
            Tap = _kit.Go("Open", "Open " + person.Name, "investor:" + Text(person.Number)),
        };

        private PersonItem Fund(HedgeFundQuote fund) => new PersonItem
        {
            Initials = Letters(fund.Name), Ink = Colors[fund.Number % Colors.Length], Name = fund.Name, Detail = fund.IsClosing ? "Has to close" : fund.Kind, Value = Words.Short(fund.Worth), Note = Result(fund.ThisYear) + " this year", NoteTone = Words.ToneOf(fund.ThisYear),
            Tap = _kit.Go("Open", "Open " + fund.Name, "hedgefund:" + Text(fund.Number)),
        };

        /// <summary>Words such as up 4.2%, because the color alone must not say it.</summary>
        private static string Result(Fix change) => change == Fix.Zero ? "Level" : (change > Fix.Zero ? "Up " : "Down ") + Words.Move(change);

        // ---- One of them ------------------------------------------------------------------------------------

        public async Task AddInvestorAsync(Page page, string about)
        {
            InvestorView? person = int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? await _kit.Game.GetInvestorAsync(number) : null;
            if (person == null)
            {
                page.Title = "Investor";
                page.Text("gone", "Nobody by this number trades any more.");
                return;
            }
            page.Title = person.Quote.Name;
            page.Subtitle = person.Quote.Kind;
            Money gain = person.Quote.Worth - person.Quote.PutIn;
            page.Add("worth", new HeroItem { Label = "Everything on the account", Value = Words.Money(person.Quote.Worth), Change = gain == Money.Zero ? "Level" : Words.Money(Words.Size(gain)) + " (" + Words.Move(person.Quote.Gain) + ")", ChangeTone = Words.ToneOf(gain), Note = "Since " + person.Quote.Since.Words });
            page.Text("about", person.About, Tone.Normal);
            page.Add("figures", new FiguresItem().Add("Put in", Words.Money(person.Quote.PutIn)).Add("Cash", Words.Money(person.Cash)));
            page.Heading("Owns now");
            if (person.Held.Count == 0) page.Text("nothing", "Nothing right now.");
            foreach (HeldView held in person.Held) AddHeld(page, held, false);
            AddLots(page, person.Lots, "Homes and buildings", "They count apart from the account above.");
            page.Text("note", Words.Disclaimer);
        }

        public async Task AddHedgeFundAsync(Page page, string about)
        {
            HedgeFundView? fund = int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? await _kit.Game.GetHedgeFundAsync(number) : null;
            if (fund == null)
            {
                page.Title = "Hedge fund";
                page.Text("gone", "There is no hedge fund by this number.");
                return;
            }
            HedgeFundQuote quote = fund.Quote;
            page.Title = quote.Name;
            page.Subtitle = "Run by " + quote.Founder;
            if (!quote.IsOpen)
            {
                page.Text("closed", "This fund lost too much and closed. " + quote.Founder + " may find people who trust them again.", Tone.Normal);
                return;
            }
            page.Add("worth", new HeroItem { Label = "The fund has", Value = Words.Short(quote.Worth), Change = Result(quote.ThisYear) + " since New Year", ChangeTone = Words.ToneOf(quote.ThisYear), Note = Result(quote.InAll) + " since " + quote.Since.Words });
            if (quote.IsClosing) page.Add("closing", new CardItem { Kind = CardKind.Alert, Title = "It has to close", Detail = "After heavy losses it sells everything it has and buys back what it sold short." });
            page.Text("about", quote.Kind + ". " + fund.About, Tone.Normal);
            page.Add("figures", new FiguresItem().Add("Shares it owns", Words.Short(fund.Owns)).Add("Sold short", Words.Short(fund.Shorts), _kit.Term("short_selling")));
            page.Heading("Its bets");
            if (fund.Bets.Count == 0) page.Text("nothing", "It is waiting with its money in cash.");
            bool all = _allOf == about || fund.Bets.Count <= BetsShown + 2;
            for (int i = 0; i < fund.Bets.Count && (all || i < BetsShown); i++) AddHeld(page, fund.Bets[i], true);
            if (!all) page.Add("more", new ButtonsItem()).All.Add(PageButton.Do("Show all " + fund.Bets.Count, "Show all " + fund.Bets.Count + " bets", () => { _allOf = about; return ""; }));
            AddLots(page, fund.Lots, "Buildings it owns", "They count apart from the fund above.");
            page.Text("note", Words.Disclaimer);
        }

        /// <summary>What somebody owns in the cities.</summary>
        private void AddLots(Page page, List<HeldLotView> lots, string heading, string means)
        {
            if (lots.Count == 0) return;
            Money worth = Money.Zero;
            foreach (HeldLotView lot in lots) worth += lot.Quote.Value;
            page.Heading(heading);
            page.Text("lots", (lots.Count == 1 ? "Worth " : Words.Count(lots.Count, "place") + " worth ") + Words.Short(worth) + ". " + means);
            foreach (HeldLotView lot in lots)
            {
                Money gain = lot.Quote.Value - lot.Paid;
                page.Add("lot " + Text(lot.Quote.Number), new RowItem
                {
                    Title = lot.Quote.Address, Detail = lot.Quote.Kind + " in " + lot.Quote.City + (lot.Quote.ForSale ? "\nFor sale at " + Words.Money(lot.Quote.Asking) : "") + "\nBought in " + Text(lot.Since.Year), Value = Words.Short(lot.Quote.Value),
                    Note = Words.Short(Words.Size(gain)) + (gain < Money.Zero ? " lost" : " gained"), NoteTone = Words.ToneOf(gain), Tap = _kit.Go("Open", "Open " + lot.Quote.Address, "lot:" + Text(lot.Quote.Number)),
                });
            }
        }

        private void AddHeld(Page page, HeldView held, bool withPart) => page.Add("held " + held.Quote.Id, new RowItem
        {
            Title = held.Quote.Name, Detail = (held.Shares < 0 ? "Bets on a fall" : Words.Units(held.Shares, held.Quote)) + (withPart ? ". " + PartOf(held) : "") + (held.IsLeaving ? ". Getting out" : ""), Value = Words.Short(held.Value),
            Note = Words.Short(Words.Size(held.Gain)) + (held.Gain < Money.Zero ? " lost" : " gained"), NoteTone = Words.ToneOf(held.Gain), Tap = _kit.Go("Open", "Open " + held.Quote.Name, "company:" + held.Quote.Id),
        });

        private static string PartOf(HeldView held) => Small(held.Part) + " of the company";

        /// <summary>A part of a company, however small.</summary>
        private static string Small(Fix part)
        {
            Fix size = part < Fix.Zero ? -part : part;
            return size > Fix.Zero && size < Fix.Ratio(1, 10_000) ? "under 0.01%" : Words.Percent(size, "0.0#");
        }

        // ---- Who trades one share ---------------------------------------------------------------------------

        /// <summary>The row on a company's page.</summary>
        public void AddTradersRow(Page page, QuoteView quote) =>
            page.Add("traders", new RowItem { Title = "Who owns and trades it", Detail = "Hedge funds, private investors and their last trades", Tap = _kit.Go("Open", "See who owns and trades " + quote.Name, "traders:" + quote.Id) });

        public async Task AddTradersAsync(Page page, string id)
        {
            page.Title = "Who owns and trades it";
            TradersView? traders = await _kit.Game.GetTradersAsync(id);
            if (traders == null)
            {
                page.Text("gone", "Nobody trades this any more.");
                return;
            }
            page.Subtitle = traders.Quote.Name;
            page.Add("figures", new FiguresItem().Add("Private investors with it", Words.Number(traders.People)).Add("They own together", Small(traders.PeoplePart)).Add("Hedge funds own", Small(traders.FundsPart)).Add("Hedge funds sold short", Small(traders.ShortPart), _kit.Term("short_selling")));
            page.Heading("Hedge funds");
            if (traders.Funds.Count == 0) page.Text("no-funds", "No hedge fund has a bet on it now.");
            foreach ((HedgeFundQuote fund, HeldView held) in traders.Funds)
            {
                PersonItem item = page.Add("fund " + Text(fund.Number), Fund(fund));
                item.Detail = held.Shares < 0 ? "Bets on a fall" : "Owns " + Small(held.Part);
                item.Value = Words.Short(held.Value);
                item.Note = Words.Short(Words.Size(held.Gain)) + (held.Gain < Money.Zero ? " lost" : " gained");
                item.NoteTone = Words.ToneOf(held.Gain);
            }
            page.Heading("Last trades of private investors");
            if (traders.Trades.Count == 0) page.Text("no-trades", "None yet.");
            for (int i = 0; i < traders.Trades.Count; i++)
            {
                InvestorTrade trade = traders.Trades[i];
                PersonItem item = page.Add("trade " + i, Person(trade.Who));
                item.Detail = (trade.Shares > 0 ? "Bought " : "Sold ") + Words.Units(trade.Shares, traders.Quote) + ". " + WhyOf(trade.Reason);
                item.Value = Words.Price(trade.Price);
                item.Note = trade.Date.Words + ", " + Words.Hour(trade.Hour);
                item.NoteTone = Tone.Quiet;
            }
            page.Text("rest", "Most of the rest belongs to large investors such as pension funds, to index funds and to founders.");
            page.Text("note", Words.Disclaimer);
        }

        private static string WhyOf(InvestorReason reason)
        {
            switch (reason)
            {
                case InvestorReason.RisingForMonths: return "It has climbed for months";
                case InvestorReason.RisingToday: return "It climbs today";
                case InvestorReason.Talk: return "Everybody talks about it";
                case InvestorReason.Cheap: return "Looks cheap to them";
                case InvestorReason.Dividend: return "For the dividend";
                case InvestorReason.Loss: return "Had lost enough";
                case InvestorReason.Gain: return "Took the gain";
                case InvestorReason.More: return "Adds to what they have";
                case InvestorReason.TooDear: return "Costs too much to them";
                default: return "On a whim";
            }
        }

        // ---- The player's own hedge fund ---------------------------------------------------------------------

        /// <summary>One line for other pages.</summary>
        public static string Summary(OwnFundView fund) => !fund.Exists ? "Trade with other people's money, for a fee" : fund.IsClosing ? "Closing" : Words.Short(fund.Worth) + ", " + Result(fund.Dollar - Fix.One).ToLowerInvariant() + " since it began";

        private async Task AddOwnRowAsync(Page page)
        {
            OwnFundView fund = await _kit.Game.GetOwnFundAsync();
            if (!fund.CanExist) return;
            page.Add("own", new RowItem { Icon = "hedgefund", Title = fund.Exists ? fund.Name : "Start your own hedge fund", Detail = Summary(fund), Tap = _kit.Go("Open", fund.Exists ? "Open your hedge fund" : "See how to start a hedge fund", "myfund") });
        }

        public async Task AddOwnFundAsync(Page page)
        {
            OwnFundView fund = await _kit.Game.GetOwnFundAsync();
            page.Title = fund.Exists ? fund.Name : "Your own hedge fund";
            if (!fund.CanExist) page.Text("none", "There are no hedge funds in this world.");
            else if (fund.Exists) await AddFundAsync(page, fund);
            else AddStart(page, fund);
        }

        private void AddStart(Page page, OwnFundView fund)
        {
            page.Text("what", "You trade with your own money and with the money of others. If they gain, you get a part of it. If you lose too much, they leave.", Tone.Normal);
            page.Add("difference", new RowItem { Icon = "etf", Title = "Want to make ETFs instead?", Detail = "That is what an asset manager does", Tap = _kit.Go("Open", "See what an asset manager does", "assetmanager") });
            page.Actions("term", _kit.Sheet("How hedge funds work", "How hedge funds work", "term:hedge_fund", ButtonStyle.Quiet));
            page.Add("rules", new FiguresItem().Add("Your fee on clients' money, a year", Words.Percent(fund.Fee, "0.#")).Add("Your part of what they gain", Words.Percent(fund.Cut, "0.#"), _kit.Term("fund_cut")).Add("Lawyers and papers, once", Words.Money(fund.Setup)).Add("Your own money in it, at least", Words.Money(fund.LeastMoney)));
            if (fund.WhyNot.Length > 0)
            {
                page.Text("why-not", fund.WhyNot, Tone.Warning);
                return;
            }
            page.Add("name", new FieldItem { Label = "Name of the fund", Value = _name, Hint = "Your choice", MostLetters = 30, Typed = text => _name = text });
            page.Add("amount", new FieldItem { Label = "Your own money", Value = _amount, Hint = Words.Typed(fund.LeastMoney), Numeric = true, MostLetters = 18, Typed = text => _amount = text });
            Money most = fund.Bank - fund.Setup;
            var chips = page.Add("amounts", new ChipsItem());
            void Offer(string label, string spoken, Money amount)
            {
                if (amount < fund.LeastMoney) return;
                string typed = Words.Typed(Money.FromUnits(amount.Cents / 100));
                PageButton chip = PageButton.Do(label, spoken, () => { _amount = typed; return ""; });
                chip.Selected = _amount == typed;
                chips.Choices.Add(chip);
            }
            if (most >= fund.LeastMoney) Offer("The least", "The least that is needed", fund.LeastMoney);
            Offer("Half", "Half of what is in the bank", most * Fix.Ratio(1, 2));
            Offer("All", "Everything in the bank", most);
            if (chips.Choices.Count == 0) page.Items.Remove(chips);
            page.Text("bank", "You have " + Words.Money(fund.Bank) + " in the bank.", most < fund.LeastMoney ? Tone.Warning : Tone.Quiet);
            page.Text("clients", "Clients come from the third month on, if you have made money by then. Office and staff cost money every month, from the first day.");
            page.Footer.Add(new PageButton("Start the fund", "Start your hedge fund", async () =>
            {
                if (_name.Trim().Length == 0) return "Choose a name first.";
                if (!Words.TryMoney(_amount, out Money amount)) return Words.BadMoney;
                return await _kit.AskAsync("start_fund", async () =>
                {
                    CommandResult result = await _kit.SubmitAsync(new StartFund(_name.Trim(), amount));
                    if (result.Accepted) _name = _amount = "";
                    return result.Message;
                });
            }, ButtonStyle.Main));
        }

        private async Task AddFundAsync(Page page, OwnFundView fund)
        {
            PortfolioView has = fund.Portfolio;
            page.Subtitle = "Your hedge fund since " + fund.Since.Words;
            page.Add("worth", new HeroItem
            {
                Label = "The fund has", Value = Words.Money(fund.Worth), Amount = fund.Worth, Change = Result(fund.Year) + (fund.Months.Count < 12 ? " since it began" : " in twelve months"), ChangeTone = Words.ToneOf(fund.Year),
                Note = "A dollar from the first day is " + Words.Cents(Money.FromCents((long)Math.Round(fund.Dollar.ToDecimal() * 100))) + " now", Line = fund.Months.Count < 3 ? null : LineOf(fund), LineWords = "Line of what a dollar in the fund became",
            });
            if (fund.IsClosing) page.Add("closing", new CardItem { Kind = CardKind.Alert, Title = "The fund is closing", Detail = "Everything is being sold. Then clients get their part, and you get yours." });
            else if (fund.Asked > Money.Zero)
            {
                bool enough = has.FreeCash >= fund.Asked;
                page.Add("asked", new CardItem { Kind = CardKind.Alert, Title = "Clients want " + Words.Money(fund.Asked) + " back", Detail = enough ? "There is enough cash. They get it tomorrow." : "The fund has " + Words.Money(has.FreeCash) + " free. Sell something by " + fund.PayBy.Words + ", or the broker sells for you." });
            }
            if (has.State >= MarginState.Called)
                page.Add("margin", new CardItem { Kind = CardKind.Alert, Title = has.State == MarginState.Selling ? "The broker is closing positions" : "Margin call", Detail = has.State == MarginState.Selling ? "The fund can trade again when it is done." : "Put in " + Words.Money(has.MustKeep - has.Backing) + " or sell something before the market closes on " + has.Deadline.Words + "." }).Actions.Add(_kit.Term("margin_call"));

            page.Add("parts", new FiguresItem().Add("Your part", Words.Money(fund.Mine)).Add("Your clients' part", Words.Money(fund.Clients)).Add("Free cash", Words.Money(has.FreeCash)).Add("Below its best", fund.Fall == Fix.Zero ? "At its best" : Words.Move(fund.Fall)));
            if (!fund.IsClosing)
            {
                string first = has.Positions.Count > 0 ? has.Positions[0].Quote.Id : "";
                page.Actions("trade", new PageButton("Trade at your desk", "Sit at your desk and trade for " + fund.Name, async () =>
                {
                    await _desk.SitDownAsync(GameWorld.FundNumber, first);
                    return "";
                }, ButtonStyle.Main), _kit.Sheet("Move money", "Put money in or take some out", "fundmoney"));
            }

            page.Heading("What it holds", fund.IsClosing ? null : _kit.Go("Find more", "Open the market", "market"));
            if (has.Positions.Count == 0) page.Text("nothing", "Only cash. Pick a share on the Market tab, tap Buy, and choose the fund as the buyer.");
            foreach (PositionView position in has.Positions)
            {
                QuoteView quote = position.Quote;
                bool isShort = position.Shares < 0;
                page.Add("position " + quote.Id, new RowItem
                {
                    Title = quote.Name, Detail = (isShort ? "Short " : "") + Words.Units(position.Shares, quote) + " at " + Words.Price(quote.Price), Value = Words.Money(position.Value), Note = Words.Money(Words.Size(position.GainNow)), NoteTone = Words.ToneOf(position.GainNow),
                    Tap = fund.IsClosing ? _kit.Go("Open", "Open " + quote.Name, "company:" + quote.Id) : _kit.Sheet(isShort ? "Buy back" : "Sell", (isShort ? "Buy back " : "Sell ") + quote.Name + " for the fund", "order:" + quote.Id + (isShort ? ":cover:" : ":sell:") + Text(GameWorld.FundNumber)),
                });
            }
            foreach (OrderView order in has.Orders) PortfolioScreens.AddOrder(page, _kit, order, GameWorld.FundNumber);

            page.Heading("Clients");
            string moved = fund.Came > Money.Zero ? "They brought " + Words.Money(fund.Came) + " this month." : fund.Went > Money.Zero ? "They asked for " + Words.Money(fund.Went) + " this month." : fund.Months.Count < 3 ? "The first ones look at how you do for three months." : "Nobody came or left this month.";
            page.Text("clients", moved + " They come after good months, and faster if people respect you. They leave after a loss, and fast when the fund falls 15% below its best.", Tone.Normal);
            if (!fund.IsClosing)
                page.Add("welcome", new ToggleItem { Title = "Take new clients", Detail = fund.TakesClients ? "A larger fund earns more fees, but its orders move prices." : "Those who are there may stay.", On = fund.TakesClients, Tap = _kit.Act("Take new clients", fund.TakesClients ? "Take no new clients" : "Take new clients", new SetFundClients(!fund.TakesClients)) });
            page.Heading("What you earn with it", _kit.Go("Taxes", "Open taxes", "taxes"));
            page.Add("earned", new FiguresItem().Add("Fees so far, " + Words.Percent(fund.Fee, "0.#") + " a year", Words.Money(fund.Fees)).Add("Your part of gains, " + Words.Percent(fund.Cut, "0.#"), Words.Money(fund.Cuts), _kit.Term("fund_cut")).Add("Office and staff so far", Words.Money(fund.Costs)).Add("They cost a month", Words.Money(fund.CostsAMonth)));
            page.Text("how-paid", "The fee goes to your bank on the first of each month, and office and staff are paid from there. Your part of the gains is added to what you have in the fund on New Year's Day, if it is worth more than ever before.");
            if (!fund.IsClosing) page.Actions("close", _kit.Risky("close_fund", "Close the fund", "Close " + fund.Name, new CloseFund(), ButtonStyle.Quiet));
            page.Text("note", Words.Disclaimer);
        }

        private static ReadableLine LineOf(OwnFundView fund)
        {
            var values = new List<double>();
            var when = new List<string>();
            foreach ((GameDate date, Fix dollar) in fund.Months)
            {
                values.Add((double)dollar.ToDecimal());
                when.Add(date.Words);
            }
            values.Add((double)fund.Dollar.ToDecimal());
            when.Add("Today");
            return new ReadableLine(values, when, value => "$" + value.ToString("0.00", CultureInfo.InvariantCulture), ReadableLine.InPercent);
        }

        public async Task AddMoneyAsync(Page page)
        {
            page.Title = "Your money in the fund";
            OwnFundView fund = await _kit.Game.GetOwnFundAsync();
            if (!fund.Exists || fund.IsClosing)
            {
                page.Text("none", fund.Exists ? "The fund is closing. You get your part when everything is sold." : "You do not have a hedge fund.");
                return;
            }
            page.Add("both", new FiguresItem().Add("In your bank", Words.Money(fund.Bank)).Add("Your part of the fund", Words.Money(fund.Mine)).Add("You can take out", Words.Money(fund.Free)));
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _moves, Hint = "0", Numeric = true, MostLetters = 18, Typed = text => _moves = text });
            var chips = page.Add("amounts", new ChipsItem());
            foreach ((string label, string spoken, Money amount) in new[] { ("$100,000", "100,000 dollars", Money.FromUnits(100_000)), ("All in bank", "Everything in the bank account", fund.Bank), ("All I can take", "Everything that you can take out", fund.Free) })
            {
                if (amount <= Money.Zero) continue;
                string typed = Words.Typed(amount);
                chips.Choices.Add(PageButton.Do(label, spoken, () => { _moves = typed; return ""; }));
            }
            page.Actions("move", new PageButton("Put in", "Put it into the fund", () => MoveAsync(true), ButtonStyle.Main), new PageButton("Take out", "Take it out of the fund", () => MoveAsync(false)));
            page.Text("means", fund.Keeps > Money.Zero ? "Leave at least " + Words.Money(fund.Keeps) + " of your own in it while clients are there. They want you to share their risk." : "Nobody else has money in it yet, so you can take out whatever is free.");
        }

        private async Task<string> MoveAsync(bool into) => Words.TryMoney(_moves, out Money amount) ? (await _kit.SubmitAsync(new MoveFundMoney(amount, into))).Message : Words.BadMoney;
    }
}
