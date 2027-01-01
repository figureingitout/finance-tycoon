using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>The list of options on a share, the sheet for trading them, and the player's own.</summary>
    internal sealed class OptionScreens
    {
        private const int Shares = OptionChain.SharesEach;

        /// <summary>How many strikes are listed on each side of today's price before "Show all" is tapped.</summary>
        private const int NearShown = 5;

        /// <summary>Strikes to choose from for the other half of a spread, on each side.</summary>
        private const int OthersShown = 4;

        private const int DaysWithoutYear = 300;

        private static readonly Money SmallOrder = Money.FromUnits(1_000);
        private static readonly Fix Noticed = Fix.Ratio(5, 1000), VeryLarge = Fix.Ratio(10, 100);

        /// <summary>What one order is made of.</summary>
        private enum Plan
        {
            Single = 0,

            /// <summary>One option bought and another of the same kind sold, at two strikes.</summary>
            Spread = 1,

            /// <summary>A call and a put at the same strike.</summary>
            Both = 2,
        }

        private readonly ScreenKit _kit;

        // The list.
        private string _listed = "";
        private bool _calls = true, _all;
        private GameDate _day;

        // The order.
        private string _about = "", _sets = "", _price = "", _uses = "";
        private bool _sells, _limited, _lasting;
        private Plan _plan;
        private long _other;

        public OptionScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _listed = _about = "";

        /// <summary>Such as "$150 call".</summary>
        public static string Name(bool call, long strike) => GameWorld.StrikeText(strike) + (call ? " call" : " put");
        private static string Name(OptionHoldingView item) => Name(item.Call, item.Strike);
        private static string Place(string page, string id, bool call, long strike, GameDate day) =>
            page + ":" + id + ":" + (call ? "call" : "put") + ":" + strike.ToString(CultureInfo.InvariantCulture) + ":" + day.DayNumber.ToString(CultureInfo.InvariantCulture);
        private static string PlaceOf(string page, OptionHoldingView item) => Place(page, item.Id, item.Call, item.Strike, item.LastDay);

        private static bool TryRead(string about, out string id, out bool call, out long strike, out GameDate day, out string rest)
        {
            string[] parts = about.Split(':');
            id = parts[0];
            call = parts.Length > 1 && parts[1] == "call";
            strike = 0;
            day = default;
            rest = parts.Length > 4 ? parts[4] : "";
            if (parts.Length < 4 || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out strike) || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int number)) return false;
            day = GameDate.FromDayNumber(number);
            return true;
        }

        // ---- The list ---------------------------------------------------------------------------------------

        public async Task AddChainAsync(Page page, string id)
        {
            if (_listed != id)
            {
                _listed = id;
                _all = false;
                _calls = true;
                _day = default;
            }
            OptionChainView chain = (await _kit.Game.GetOptionsAsync(id, _calls, _day))!;
            QuoteView quote = chain.Quote;
            page.Title = "Options";
            page.Subtitle = quote.Name + " \u00B7 " + quote.Ticker;
            page.Add("price", new HeroItem { Label = "Price of a share", Value = Words.Price(quote.Price, quote), Change = Words.Move(quote.Change) + " today", ChangeTone = Words.ToneOf(quote.Change), Tap = _kit.Go("Open", "Open " + quote.Name, "company:" + id) });
            if (quote.Halt.Length > 0) page.Text("halt", quote.Halt, Tone.Warning);
            AddHeld(page, chain.Held);
            if (chain.Why.Length > 0)
            {
                page.Text("none", chain.Why);
                page.Text("disclaimer", Words.Disclaimer);
                return;
            }

            var sides = page.Add("side", new ChipsItem { Title = "What you expect" });
            sides.Choices.Add(Chip("The price rises", "List calls, which gain when the price rises", _calls, () => _calls = true));
            sides.Choices.Add(Chip("The price falls", "List puts, which gain when the price falls", !_calls, () => _calls = false));
            page.Text("side-means", _calls ? "A call is the right to buy " + Shares + " shares at a fixed price, the strike." : "A put is the right to sell " + Shares + " shares at a fixed price, the strike.");

            var days = page.Add("days", new ChipsItem { Title = "Last day" });
            foreach (OptionDayView day in chain.Days)
                days.Choices.Add(Chip(DayText(day), "Options that end on " + day.Date.Words, day.Date == chain.Day, () => _day = day.Date));
            OptionDayView shown = chain.Days.Find(day => day.Date == chain.Day)!;
            page.Text("swing", (shown.Days == 0 ? "They end today at 4 PM. " : "They end in " + Words.Count(shown.Days, "day") + ". ") + "Up to then the price usually moves up to about " + Words.Percent(shown.Swing, shown.Swing < Fix.Ratio(1, 100) ? "0.0" : "0") + ", or "
                + Words.Price(WideMath.MulDiv(quote.Price, shown.Swing.Raw, Fix.Scale)) + ", up or down." + (chain.HasResults ? " " + quote.Name + " reports results on " + chain.Results.Words + ", so options cost more." : ""));
            if (!chain.IsOpen && quote.Halt.Length == 0) page.Text("closed", "Options trade from 9:30 AM to 4 PM on workdays. Until then these are the last prices, and an order at your own price can wait.", Tone.Warning);

            page.Heading(_calls ? "Calls" : "Puts", _kit.Term(_calls ? "call" : "put"));
            AddLines(page, chain, id);
            page.Text("list-means", "The price is for one share, and one contract is for " + Shares + " shares. The chance says how often an option like this is still worth something at the end.");
            page.Text("disclaimer", Words.Disclaimer);
        }

        private void AddLines(Page page, OptionChainView chain, string id)
        {
            int above = chain.Lines.FindIndex(line => line.Strike > chain.Quote.Price);
            if (above < 0) above = chain.Lines.Count;
            bool told = false;
            for (int i = 0; i < chain.Lines.Count; i++)
            {
                OptionLineView line = chain.Lines[i];
                if (!_all && line.Held == 0 && (i < above - NearShown || i >= above + NearShown)) continue;
                if (i >= above && !told)
                {
                    page.Text("now", "Price now: " + Words.Price(chain.Quote.Price), Tone.Normal);
                    told = true;
                }
                page.Add("strike " + line.Strike, new RowItem
                {
                    Title = GameWorld.StrikeText(line.Strike) + " strike", Value = Words.Price(line.Buy), Note = Words.Chance(line.Chance) + " chance", NoteTone = Tone.Quiet, Chosen = line.Held != 0,
                    Detail = (line.Held == 0 ? "" : line.Held > 0 ? "You have " + Words.Number(line.Held) + ". " : "You sold " + Words.Number(-line.Held) + ". ") + "One contract " + Words.Money(Exchange.Cost(line.Buy, Shares)) + ", sells for " + Words.Money(Exchange.Cost(line.Sell, Shares)),
                    Tap = _kit.Sheet("Open", "Trade the " + Name(chain.Call, line.Strike), Place("option", id, chain.Call, line.Strike, chain.Day)),
                });
            }
            if (chain.Lines.Count > NearShown * 2) page.Actions("all", PageButton.Do(_all ? "Show fewer" : "Show all " + chain.Lines.Count, _all ? "Show only strikes near the price" : "Show every strike", () => { _all = !_all; return ""; }));
        }

        /// <summary>Nobody needs the year of a day that comes within months.</summary>
        private static string DayText(OptionDayView day) => day.Days < DaysWithoutYear ? day.Date.Words.Substring(0, day.Date.Words.IndexOf(',')) : day.Date.Words;

        private static PageButton Chip(string label, string spoken, bool chosen, Action pick)
        {
            PageButton chip = PageButton.Do(label, spoken, () => { pick(); return ""; });
            chip.Selected = chosen;
            return chip;
        }

        // ---- What the player has ----------------------------------------------------------------------------

        /// <summary>The way to the options on the page of a share or fund, with the player's own.</summary>
        public void AddRows(Page page, PortfolioView mine, QuoteView quote)
        {
            if (quote.Kind != AssetKind.Share && quote.Kind != AssetKind.Fund) return;
            page.Add("options", new RowItem { Icon = "orders", Title = "Options", Detail = "Bet on where the price goes, or protect your shares", Tap = _kit.Go("Open", "Open the options on " + quote.Name, "options:" + quote.Id) });
            AddHeld(page, mine.Options.FindAll(item => item.Id == quote.Id));
            foreach (OptionOrderView order in mine.OptionOrders) if (order.Id == quote.Id) AddWaiting(page, order);
        }

        private void AddHeld(Page page, List<OptionHoldingView> held)
        {
            if (held.Count == 0) return;
            page.Heading("Your options", _kit.Go("Finished", "See what became of your options", "optionpast"));
            foreach (OptionHoldingView item in held) AddRow(page, item, false);
        }

        private void AddRow(Page page, OptionHoldingView item, bool named)
        {
            page.Add(PlaceOf("own", item), new RowItem
            {
                Title = (named ? item.Name + " " : "") + Name(item), Value = (item.Contracts < 0 ? "-" : "") + Words.Money(item.Value), Note = Words.Money(Words.Size(item.Gain)), NoteTone = Words.ToneOf(item.Gain),
                Detail = (item.Contracts > 0 ? "" : "Sold ") + Words.Count(Math.Abs(item.Contracts), "contract") + ", " + Left(item), Tap = _kit.Sheet("Open", "Open your " + item.Name + " " + Name(item), PlaceOf("optionown", item)),
            });
        }

        private static string Left(OptionHoldingView item) => item.Days == 0 ? "ends today" : Words.Count(item.Days, "day") + " left";

        /// <summary>The player's options on the portfolio page.</summary>
        public void AddOwn(Page page, PortfolioView mine)
        {
            if (mine.Options.Count == 0) return;
            page.Heading("Your options", _kit.Go("Finished", "See what became of your options", "optionpast"));
            if (mine.OptionDeposit > Money.Zero) page.Add("option-deposit", new FiguresItem().Add("Kept back for options you sold", Words.Money(mine.OptionDeposit), _kit.Term("option_deposit")));
            foreach (OptionHoldingView item in mine.Options) AddRow(page, item, true);
        }

        public void AddWaiting(Page page, OptionOrderView order)
        {
            var parts = new List<string>();
            foreach ((bool call, long strike, GameDate _, long contracts) in order.Legs) 
            {
                long many = Math.Abs(contracts) * order.Sets;
                parts.Add((contracts > 0 ? "buy " : "sell ") + Words.Number(many) + " " + Name(call, strike) + (many == 1 ? "" : "s"));
            }
            string what = string.Join(", ", parts);
            var card = page.Add("option waiting " + order.Number, new CardItem
            {
                Kind = CardKind.Step, Title = order.Name + ": " + what,
                Detail = "To " + order.Legs[0].LastDay.Words + ". " + (order.Limit >= 0 ? "Pays at most " : "Wants at least ") + Words.Price(Math.Abs(order.Limit)) + " a share." + (order.Lasting ? " Waits until you cancel it." : " Ends at the next close."),
            });
            card.Actions.Add(_kit.Act("Cancel order", "Cancel the order for options on " + order.Name, new CancelOptionOrder(order.Number)));
        }

        public async Task AddOwnAsync(Page page, string about)
        {
            TryRead(about, out string id, out bool call, out long strike, out GameDate day, out _);
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            OptionHoldingView? item = mine.Options.Find(other => other.Id == id && other.Call == call && other.Strike == strike && other.LastDay == day);
            page.Title = (call ? "Call" : "Put") + " at " + GameWorld.StrikeText(strike);
            if (item == null)
            {
                page.Text("gone", "You no longer have these. What became of them is on the list of finished options.");
                page.Actions("past", _kit.Go("Finished options", "See what became of your options", "optionpast"));
                return;
            }
            bool owned = item.Contracts > 0, one = Math.Abs(item.Contracts) == 1;
            page.Subtitle = item.Name + ", " + (item.Days == 0 ? "ends today at 4 PM" : "ends " + day.Words);
            page.Add("figures", new FiguresItem()
                .Add(owned ? "You own" : "You sold", Words.Count(Math.Abs(item.Contracts), "contract"), _kit.Term("contract_option")).Add(owned ? "Worth now" : "To buy back now", Words.Money(item.Value))
                .Add(owned ? "You paid" : "You got", Words.Money(item.Cost)).Add("Gain or loss", Words.Money(Words.Size(item.Gain)), _kit.Term("gain"), Words.ToneOf(item.Gain))
                .Add("Share price", Words.Price(item.Price)).Add("Strike", GameWorld.StrikeText(strike), _kit.Term("strike"))
                .Add("If the share rises $1", Signed(item.Moves), _kit.Term("option_moves"), Words.ToneOf(item.Moves)).Add("Chance to be used", Words.Chance(item.Chance)));
            page.Text("end", owned
                ? "On " + day.Words + " at 4 PM " + (one ? "it is" : "they are") + " used for you if the share costs " + (call ? "more" : "less") + " than " + GameWorld.StrikeText(strike) + ". You then " + (call ? "buy" : "sell") + " " + Words.Number(Shares) + " shares a contract at that price, or get the difference in money if your account cannot. Otherwise " + (one ? "it ends" : "they end") + " worthless."
                : "If the share costs " + (call ? "more" : "less") + " than " + GameWorld.StrikeText(strike) + " on " + day.Words + ", you must " + (call ? "sell" : "buy") + " " + Words.Number(Shares) + " shares a contract at that price. The buyer may ask for it sooner. Otherwise you keep the money.");
            if (!owned && call) page.Text("covered", item.IsCovered ? "Shares you own stand behind " + (one ? "it" : "them") + ", so a rising price costs you no more than those shares." : "No shares stand behind " + (one ? "it" : "all of them") + ". If the price climbs, your loss has no limit.", item.IsCovered ? Tone.Quiet : Tone.Warning);

            if (owned && item.UsedNow > 0)
            {
                Money brings = Exchange.Cost(item.UsedNow, item.Contracts * Shares);
                page.Heading("Use them now");
                page.Text("use-means", "Using " + (one ? "it" : "all of them") + " today brings " + Words.Money(brings) + ", and selling about " + Words.Money(item.Value) + "." + (item.Value > brings ? " So selling is usually better." : ""));
                page.Add("uses", new FieldItem { Label = "How many contracts", Value = _uses, Hint = Words.Number(item.Contracts), Numeric = true, MostLetters = 9, Typed = text => _uses = text });
                page.Actions("use", new PageButton(call ? "Buy the shares" : "Sell the shares", "Use your options now", async () =>
                {
                    long contracts = item.Contracts;
                    if (_uses.Trim().Length > 0 && !Words.TryCount(_uses, out contracts)) return "Enter a whole number above zero.";
                    return await _kit.AskAsync("use_options", async () => await SendAsync(new UseOptions(id, call, strike, day, contracts)));
                }));
            }
            page.Footer.Add(_kit.Sheet(owned ? "Buy more" : "Sell more", (owned ? "Buy" : "Sell") + " more of these", PlaceOf("option", item) + (owned ? ":buy" : ":sell")));
            page.Footer.Add(_kit.Sheet(owned ? "Sell" : "Buy back", owned ? "Sell these options" : "Buy these options back", PlaceOf("option", item) + (owned ? ":sell" : ":buy") + "-all", ButtonStyle.Main));
        }

        private static string Signed(Money amount) => amount == Money.Zero ? "Almost nothing" : (amount > Money.Zero ? "+" : "") + Words.Money(amount);

        public async Task AddPastAsync(Page page)
        {
            page.Title = "Finished options";
            IReadOnlyList<OptionPastView> past = await _kit.Game.GetPastOptionsAsync();
            if (past.Count == 0) page.Text("none", "Nothing yet. Every trade in options, and how they ended, is listed here.");
            for (int i = 0; i < past.Count; i++)
            {
                OptionPastView item = past[i];
                long contracts = Math.Abs(item.Contracts);
                bool closes = item.Gain != Money.Zero || item.Act >= OptionAct.Used;
                string did = item.Act == OptionAct.Bought ? "Bought" : item.Act == OptionAct.Sold ? "Sold" : item.Act == OptionAct.Used ? "Used" : item.Act == OptionAct.Assigned ? "The buyer used" : item.Act == OptionAct.Expired ? "Ended worthless:" : "Paid out:";
                page.Add("past " + i, new RowItem
                {
                    Title = item.Name + " " + Name(item.Call, item.Strike), Detail = item.Date.Words + ". " + did + " " + Words.Count(contracts, "contract"),
                    Value = item.Act >= OptionAct.Used && item.Act != OptionAct.PaidOut ? "" : (item.Paid > Money.Zero ? "-" : "+") + Words.Money(Words.Size(item.Paid)), Note = closes ? Words.Money(Words.Size(item.Gain)) : "", NoteTone = Words.ToneOf(item.Gain),
                });
            }
        }

        // ---- The order --------------------------------------------------------------------------------------

        public async Task AddOrderAsync(Page page, string about)
        {
            TryRead(about, out string id, out bool call, out long strike, out GameDate day, out string wish);
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            OptionHoldingView? own = mine.Options.Find(item => item.Id == id && item.Call == call && item.Strike == strike && item.LastDay == day);
            if (_about != about)
            {
                _about = about;
                _sells = wish.StartsWith("sell", StringComparison.Ordinal);
                _sets = wish.EndsWith("-all", StringComparison.Ordinal) && own != null ? Math.Abs(own.Contracts).ToString(CultureInfo.InvariantCulture) : "1";
                _price = "";
                _limited = _lasting = false;
                _plan = Plan.Single;
                _other = 0;
            }
            OptionChainView chain = (await _kit.Game.GetOptionsAsync(id, call, day))!;
            QuoteView quote = chain.Quote;
            page.Title = quote.Name + " " + Name(call, strike);
            page.Subtitle = "To " + day.Words + ". Share price " + Words.Price(quote.Price);
            if (!mine.HasAccount)
            {
                await OrderScreens.AddAccountAsync(page, _kit, true);
                return;
            }

            var sides = page.Add("side", new ChipsItem());
            sides.Choices.Add(Chip("Buy", "Buy this option", !_sells, () => Pick(false)));
            sides.Choices.Add(Chip("Sell", "Sell this option", _sells, () => Pick(true)));
            void Pick(bool sells)
            {
                _sells = sells;
                _price = "";
            }

            // Whoever only wants to get out has no use for combinations.
            bool closes = own != null && own.Contracts > 0 == _sells;
            if (!closes && chain.Why.Length == 0) AddPlans(page, chain, call, strike);
            else _plan = Plan.Single;

            page.Add("sets", new FieldItem { Label = _plan == Plan.Single ? "How many contracts" : "How many pairs", Value = _sets, Hint = "1", Numeric = true, MostLetters = 9, Typed = text => _sets = text, Refreshes = true });
            bool counted = Words.TryCount(_sets, out long sets);
            OptionDealView? one = await _kit.Game.GetOptionDealAsync(Order(id, call, strike, day, 1, null));
            AddAmounts(page, own, closes, one);

            var kinds = page.Add("kind", new ChipsItem());
            kinds.Choices.Add(Chip("Now", "Trade right away", !_limited, () => _limited = false));
            kinds.Choices.Add(Chip("At my price", "Wait for your own price", _limited, () =>
            {
                _limited = true;
                if (_price.Length == 0 && one != null) _price = Words.Typed(Words.Size(one.Net).Cents);
            }));
            bool pays = one == null || (one.Net == Money.Zero ? !_sells : one.Net > Money.Zero);
            if (_limited)
            {
                page.Add("price", new FieldItem { Label = pays ? "The most to pay, for one share" : "The least to get, for one share", Value = _price, Hint = one == null ? "0.00" : Words.Typed(Words.Size(one.Net).Cents), Numeric = true, MostLetters = 12, Typed = text => _price = text, Refreshes = true });
                page.Add("lasting", new ToggleItem { Title = "Keep waiting", Detail = _lasting ? "It waits until you cancel it." : "It ends at the next close.", On = _lasting, Tap = PageButton.Do("Keep waiting", "Keep the order until cancelled", () => { _lasting = !_lasting; return ""; }) });
            }

            Money? limit = _limited && Words.TryPrice(_price, out long typed) ? (Money?)Money.FromCents(pays ? typed : -typed) : null;
            OptionDealView? deal = counted ? await _kit.Game.GetOptionDealAsync(Order(id, call, strike, day, sets, limit)) : null;
            if (deal != null) AddDeal(page, deal, limit is Money most ? Money.FromCents(checked(most.Cents * sets)) : deal.Net, quote, closes ? own : null, sets, mine, call || _plan == Plan.Both);
            page.Text("disclaimer", Words.Disclaimer);
            string label = (_sells ? "Sell " : "Buy ") + (counted ? Words.Count(sets, _plan == Plan.Single ? "contract" : "pair") : "");
            page.Footer.Add(new PageButton(label.Trim(), label.Trim() + " of " + quote.Name + " " + Name(call, strike), () => TradeAsync(id, call, strike, day, pays, closes, mine, quote), ButtonStyle.Main));
        }

        private void AddPlans(Page page, OptionChainView chain, bool call, long strike)
        {
            var plans = page.Add("plan", new ChipsItem { Title = "Together with" });
            plans.Choices.Add(Chip("Nothing", "Only this option", _plan == Plan.Single, () => Use(Plan.Single)));
            plans.Choices.Add(Chip("Another strike", _sells ? "Also buy one at another strike, a spread" : "Also sell one at another strike, a spread", _plan == Plan.Spread, () => Use(Plan.Spread)));
            plans.Choices.Add(Chip(call ? "The put" : "The call", "Also " + (_sells ? "sell" : "buy") + " the " + (call ? "put" : "call") + " at the same strike", _plan == Plan.Both, () => Use(Plan.Both)));
            void Use(Plan plan)
            {
                _plan = plan;
                _price = "";
            }

            if (_plan == Plan.Spread)
            {
                int here = chain.Lines.FindIndex(line => line.Strike == strike);
                var strikes = page.Add("other", new ChipsItem { Title = _sells ? "Buy this one with it" : "Sell this one with it" });
                var near = new List<long>();
                for (int i = Math.Max(0, here - OthersShown); i <= Math.Min(chain.Lines.Count - 1, here + OthersShown); i++) if (i != here) near.Add(chain.Lines[i].Strike);
                if (near.Count == 0) _plan = Plan.Single;
                else
                {
                    if (!near.Contains(_other)) _other = UsualOther(near, call, strike);
                    foreach (long other in near) strikes.Choices.Add(Chip(GameWorld.StrikeText(other), (_sells ? "Buy the " : "Sell the ") + Name(call, other), other == _other, () => { _other = other; _price = ""; }));
                }
            }
            page.Text("plan-means", _plan == Plan.Spread ? (_sells ? "What you buy limits what you can lose." : "What you sell pays for a part of it, and limits what you can win.")
                : _plan == Plan.Both ? (_sells ? "You win if the price stays near the strike, and lose if it moves far either way." : "You win if the price moves far, no matter which way. It has to move more than both cost.")
                : _sells ? (call ? "You get the money now. If the price rises above the strike, you must sell shares at the strike." : "You get the money now. If the price falls below the strike, you must buy shares at the strike.")
                : call ? "You gain when the price rises. If it does not get above the strike in time, you lose what you paid." : "You gain when the price falls. If it does not get below the strike in time, you lose what you paid.");
        }

        /// <summary>The other half of a usual spread: two strikes further on, where the option costs less.</summary>
        private static long UsualOther(List<long> near, bool call, long strike)
        {
            List<long> beyond = near.FindAll(other => call ? other > strike : other < strike);
            if (beyond.Count == 0) return near[0];
            int at = Math.Min(1, beyond.Count - 1);
            return call ? beyond[at] : beyond[beyond.Count - 1 - at];
        }

        private void AddAmounts(Page page, OptionHoldingView? own, bool closes, OptionDealView? one)
        {
            var amounts = new ChipsItem();
            void Offer(string label, long sets)
            {
                string typed = sets.ToString(CultureInfo.InvariantCulture);
                if (sets > 0 && !amounts.Choices.Exists(chip => chip.Label == label)) amounts.Choices.Add(Chip(label, Words.Count(sets, "contract"), _sets.Trim() == typed, () => _sets = typed));
            }
            if (closes)
            {
                long all = Math.Abs(own!.Contracts);
                if (all > 1) Offer("1", 1);
                if (all > 3) Offer("Half", all / 2);
                Offer("All " + Words.Number(all), all);
            }
            else
            {
                Money each = one == null ? Money.Zero : one.Net + Money.Max(Money.Zero, one.Deposit);
                long most = one == null || each <= Money.Zero ? 0 : one.Free.Cents / each.Cents;
                Offer("1", 1);
                if (most >= 5) Offer("5", 5);
                if (most >= 10) Offer("10", 10);
                if (most >= 100) Offer("100", 100);
            }
            page.Add("amounts", amounts);
        }

        private void AddDeal(Page page, OptionDealView deal, Money net, QuoteView quote, OptionHoldingView? closing, long sets, PortfolioView mine, bool sellsCalls)
        {
            var figures = page.Add("cost", new FiguresItem().Add(net >= Money.Zero ? _limited ? "Costs at most" : "Costs" : _limited ? "Brings in at least" : "Brings in", Words.Money(Words.Size(net))));
            if (deal.Deposit > Money.Zero) figures.Add("Kept back as well", Words.Money(deal.Deposit), _kit.Term("option_deposit"));
            figures.Add("Free for options", Words.Money(deal.Free));
            if (closing != null)
            {
                long part = Math.Min(sets, Math.Abs(closing.Contracts));
                Money cost = Money.FromCents(WideMath.MulDiv(closing.Cost.Cents, part, Math.Abs(closing.Contracts)));
                Money traded = Money.FromCents(WideMath.MulDiv(net.Cents, part, sets)), gain = closing.Contracts > 0 ? -traded - cost : cost - traded;
                figures.Add("Gain or loss", Words.Money(Words.Size(gain)), _kit.Term("gain"), Words.ToneOf(gain));
            }
            else
            {
                figures.Add("Most you can lose", deal.EndlessLoss ? deal.IsCovered ? "Covered" : "No limit" : Words.Money(deal.MostLoss), _kit.Term("option_loss"), deal.EndlessLoss && !deal.IsCovered ? Tone.Warning : Tone.Normal)
                    .Add("Most you can win", deal.EndlessGain ? "No limit" : Words.Money(deal.MostGain)).Add("Chance of a profit", Words.Chance(deal.Chance), _kit.Term("option_chance"));
                figures.Add(deal.Even.Count > 1 ? "Break even at" : "Breaks even at", deal.Even.Count == 0 ? "Never" : string.Join(" and ", deal.Even.ConvertAll(at => Words.Price(at))), _kit.Term("break_even"));
                figures.Add("If the share rises $1", Signed(deal.Moves), _kit.Term("option_moves"));
                if (deal.EndlessLoss && sellsCalls && quote.Held > 0) figures.Add("Shares you own", Words.Number(quote.Held), _kit.Term("covered_call"));
            }
            if (closing == null && deal.EndlessLoss && deal.IsCovered) page.Text("covered", "Shares you own stand behind this. If the price climbs, you sell them at the strike and miss what they gain above it, but you owe nothing more.");
            if (deal.Why.Length > 0) page.Text("why", deal.Why, Tone.Warning);
            Fix moved = deal.PriceAfter <= 0 ? Fix.Zero : Fix.Ratio(deal.PriceAfter - quote.Price, quote.Price);
            if (deal.Push > Money.Zero && (moved >= Noticed || moved <= -Noticed))
                page.Text("push", "So many options make others " + (moved > Fix.Zero ? "buy" : "sell") + " shares at once. That moves the price of the share to about " + Words.Price(deal.PriceAfter) + " (" + Words.Signed(moved) + "), and costs you " + Words.Money(deal.Push) + " of the amount above.", moved >= VeryLarge || moved <= -VeryLarge ? Tone.Warning : Tone.Normal);
            Money needed = net + Money.Max(Money.Zero, deal.Deposit);
            if (closing == null) GroupScreens.AddTopUp(page, _kit, needed, deal.Free, mine.BankCash);
            if (closing != null || deal.Results.Count == 0) return;

            page.Heading("On the last day", _kit.Term("option_end"));
            var values = new List<double>();
            var prices = new List<string>();
            foreach ((long price, Money result) in deal.Results)
            {
                values.Add(result.Cents / 100.0);
                prices.Add(Words.Price(price));
            }
            long low = deal.Results[0].Price, high = deal.Results[deal.Results.Count - 1].Price;
            var line = new ReadableLine(values, prices, value => (value < 0 ? "Loses " : "Wins ") + Words.Money(Money.FromCents((long)Math.Round(Math.Abs(value) * 100))));
            double now = high == low ? 0.5 : (quote.Price - low) / (double)(high - low);
            page.Add("results", new ChartItem { Draw = (width, height, text) => ChartBuilder.Results("What you win or lose at each price of the share", line, now, width, height, text), Height = 200 });
            page.Text("results-mean", "What you win or lose for each price of the share on the last day. Touch it to read it. You can sell on any day before.");
        }

        private TradeOptions Order(string id, bool call, long strike, GameDate day, long sets, Money? limit)
        {
            long side = _sells ? -1 : 1;
            TradeOptions order = new TradeOptions(id, sets, limit, _lasting).Add(call, strike, day, side);
            if (_plan == Plan.Spread && _other > 0 && _other != strike) order.Add(call, _other, day, -side);
            if (_plan == Plan.Both) order.Add(!call, strike, day, side);
            return order;
        }

        private async Task<string> TradeAsync(string id, bool call, long strike, GameDate day, bool pays, bool closes, PortfolioView mine, QuoteView quote)
        {
            if (!Words.TryCount(_sets, out long sets)) return "Enter a whole number above zero.";
            Money? limit = null;
            if (_limited)
            {
                if (!Words.TryPrice(_price, out long price)) return "Enter a price such as 1.25.";
                limit = Money.FromCents(pays ? price : -price);
            }
            TradeOptions order = Order(id, call, strike, day, sets, limit);
            if (closes) return await SendAsync(order);
            OptionDealView? deal = await _kit.Game.GetOptionDealAsync(order);
            if (deal == null || (deal.Why.Length > 0 && !(_limited && deal.CanWait))) return await SendAsync(order);
            long moved = deal.PriceAfter <= 0 ? 0 : Math.Abs(deal.PriceAfter - quote.Price);
            if (moved >= WideMath.MulDiv(quote.Price, VeryLarge.Raw, Fix.Scale)) return await _kit.AskAsync("moves_price", () => SendAsync(order));
            if (deal.EndlessLoss && deal.IsCovered && _plan == Plan.Single) return await _kit.AskAsync("covered_call", () => SendAsync(order));
            if (deal.EndlessLoss || (_sells && _plan != Plan.Spread)) return await _kit.AskAsync("sell_options", () => SendAsync(order));
            if (deal.MostLoss > SmallOrder && deal.MostLoss > (mine.BankCash + mine.Equity) * Fix.Ratio(1, 2)) return await _kit.AskAsync("large_option", () => SendAsync(order));
            return await _kit.AskAsync("buy_options", () => SendAsync(order));
        }

        private async Task<string> SendAsync(Command command)
        {
            CommandResult result = await _kit.SubmitAsync(command);
            if (!result.Accepted) return result.Message;
            _about = _uses = "";
            _kit.Nav.CloseAllSheets();
            return result.Message;
        }
    }
}
