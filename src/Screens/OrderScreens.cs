using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>The sheet for buying and selling. Nothing is sent before the button at the bottom.</summary>
    internal sealed class OrderScreens
    {
        /// <summary>Below this, even all of someone's money in one company is a small lesson, not a disaster.</summary>
        private static readonly Money SmallOrder = Money.FromUnits(1_000);

        /// <summary>From here on the page says where the price would land, and from here on it warns.</summary>
        public static readonly Fix Noticed = Fix.Ratio(5, 1000), Large = Fix.Ratio(5, 100), VeryLarge = Fix.Ratio(10, 100);

        private readonly ScreenKit _kit;
        private string _about = "";
        private string _shares = "", _price = "", _note = "";
        private TradeType _type = TradeType.Market;
        private TradeReason _reason;
        private bool _lasting;

        /// <summary>Where to get out by itself, for a position this order opens or one that is already there.</summary>
        private bool _exits;
        private string _stop = "", _target = "";

        /// <summary>For futures and currencies: true to count in micro contracts, false for whole ones, or null until something is chosen.</summary>
        private bool? _micro;

        /// <summary>The business that pays, or 0 for the player.</summary>
        private int _firm;

        public OrderScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _about = "";

        /// <param name="about">Something on the exchange and a side, such as "peach:buy". A third part is the number of the business it starts with.</param>
        public async Task AddAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            var side = (TradeSide)Enum.Parse(typeof(TradeSide), parts[1], true);
            if (_about != about) Clear(about, parts.Length > 2 ? int.Parse(parts[2], CultureInfo.InvariantCulture) : 0);
            OwnFundView fund = await _kit.Game.GetOwnFundAsync();
            if (_firm == GameWorld.FundNumber ? !fund.Exists || fund.IsClosing : _firm != 0 && await _kit.Game.GetFirmAsync(_firm) == null) _firm = 0;
            CompanyView company = (await _kit.Game.GetCompanyAsync(parts[0], _firm))!;
            PortfolioView mine = await _kit.Game.GetPortfolioAsync(_firm);
            QuoteView quote = company.Quote;
            page.Title = Words.SideName(side) + " " + quote.Name;
            page.Subtitle = "Last price " + Words.Price(quote.Price, quote);
            bool buys = side == TradeSide.Buy;
            // A business can own shares, but only people and hedge funds sell short or trade contracts.
            bool forFirms = !quote.IsContract && (buys || side == TradeSide.Sell);
            FirmQuote? payer = await GroupScreens.AddPayersAsync(page, _kit, buys ? "Who buys" : side == TradeSide.Sell ? "Whose to sell" : side == TradeSide.Short ? "Who sells short" : "Who buys back", _firm, firm => { _firm = firm; _shares = ""; },
                firm => forFirms && (buys ? firm.WhyNoShares.Length == 0 : company.HeldByFirms.Exists(item => item.Firm == firm.Number)), firm => buys ? firm.WhyNoShares : "",
                buys || side == TradeSide.Short || company.HeldByFirms.Exists(item => item.Firm == GameWorld.FundNumber && item.Shares > 0 == (side == TradeSide.Sell)));
            if (!mine.HasAccount)
            {
                await AddAccountAsync(page, _kit, true);
                return;
            }
            if (side == TradeSide.Short && !quote.IsContract && !mine.Margin)
            {
                page.Heading("How it works", _kit.Term("short_selling"));
                page.Text("what", "You borrow " + (quote.IsCoin ? "coins" : "shares") + ", sell them now and buy them back later. You gain if the price falls. If it rises, you lose, and there is no limit to that.", Tone.Normal);
                page.Heading("What you need", _kit.Term("margin"));
                page.Text("needs", "For this, your broker must be allowed to lend to you. That is off now. You can turn it on here, and off again under Portfolio, Move money.", Tone.Normal);
                page.Text("disclaimer", quote.IsCoin ? Words.CoinDisclaimer : Words.Disclaimer);
                page.Footer.Add(_kit.Risky("margin", "Turn on borrowing", "Allow borrowing from your broker, so that you can sell short", new SetMargin(true), ButtonStyle.Main));
                return;
            }

            long most = Most(company, side, _firm);
            if (most > 0 && _type == TradeType.Market && (side == TradeSide.Buy || side == TradeSide.Short)) most = Math.Min(most, (await EstimateAsync(quote, side, most, 0))?.Shares ?? most);
            if (quote.Halt.Length > 0) page.Text("halt", quote.Halt + " An order at your own price can wait for the first minute of trading.", Tone.Warning);
            bool closes = side == TradeSide.Sell || side == TradeSide.Cover, chooses = quote.IsContract && quote.Full > 1;
            bool micro = _micro ?? (closes ? quote.Held % quote.Full != 0 : most < quote.Full);
            int unit = chooses && !micro ? quote.Full : 1;
            string unitName = chooses ? micro ? "micro" : "contract" : Words.UnitName(quote.Kind);
            if (chooses) AddSizes(page, quote, micro);
            page.Add("shares", new FieldItem { Label = "How many " + unitName + "s", Value = _shares, Hint = "0", Numeric = true, MostLetters = quote.IsCoin ? 24 : 15, Typed = text => _shares = text, Refreshes = true });
            AddAmounts(page, side, most / unit, unitName, quote);

            var kinds = page.Add("kind", new ChipsItem());
            AddKind(kinds, "Now", "Market order, trades right away", TradeType.Market, quote);
            AddKind(kinds, "At my price", "Limit order, waits for your price", TradeType.Limit, quote);
            AddKind(kinds, "When it reaches", "Stop order, sleeps until a price is reached", TradeType.Stop, quote);
            bool opens = side == TradeSide.Buy || side == TradeSide.Short;
            if (!opens) AddKind(kinds, "Stop and target", "Get out by itself at a loss or with a profit, whichever comes first", TradeType.Exit, quote);
            page.Text("kind-means", _type == TradeType.Exit ? "It waits until the price reaches one of the two, and then gets out by itself. Whichever comes first ends the other." : _type == TradeType.Market ? "A market order. It trades right away, for whatever others ask or offer. A very large one moves the price."
                : _type == TradeType.Limit ? "A limit order. It trades only at your price or better, so it may never fill." : "A stop order. When the price reaches yours, it trades at once.");
            if (_type == TradeType.Exit) AddExits(page, company, side, quote.Price);
            else if (_type != TradeType.Market)
            {
                page.Add("price", new FieldItem { Label = "Your price", Value = _price, Hint = Words.Typed(quote.Price, quote), Numeric = true, MostLetters = quote.IsCoin ? 24 : 12, Typed = text => _price = text, Refreshes = true });
                AddPrices(page, side, quote);
                page.Add("lasting", new ToggleItem
                {
                    Title = "Keep waiting", Detail = _lasting ? "It waits until you cancel it." : quote.IsCoin ? "It ends at midnight." : "It ends at the next close.", On = _lasting,
                    Tap = PageButton.Do("Keep waiting", "Keep the order until cancelled", () => { _lasting = !_lasting; return ""; }),
                });
            }

            bool counted = TryShares(quote, unit, out long shares);
            Money value = Money.Zero;
            long at = _type != TradeType.Market && _type != TradeType.Exit && TryPrice(_price, quote, out long own) ? own : quote.Price;
            if (counted) value = quote.Cost(at, shares);
            EstimateView? estimate = counted && quote.Halt.Length == 0 && (_type == TradeType.Market || _type == TradeType.Limit) ? await EstimateAsync(quote, side, shares, _type == TradeType.Limit ? at : 0) : null;
            if (_type == TradeType.Market && estimate != null && estimate.Shares > 0) value = estimate.Value;
            bool spends = side == TradeSide.Buy || side == TradeSide.Cover;
            page.Add("cost", new FiguresItem()
                .Add(quote.IsContract ? "Full value" : spends ? "Costs about" : "Brings in about", counted ? Words.Money(value) : "-", quote.IsContract ? _kit.Term("full_value") : null)
                .Add(side == TradeSide.Buy || side == TradeSide.Short ? payer == null ? "Buying power" : "It can spend" : side == TradeSide.Cover ? payer == null ? "You are short" : "It is short" : payer == null ? quote.IsCoin ? "At your broker" : "You own" : "It owns",
                    side == TradeSide.Buy || side == TradeSide.Short ? Words.Money(company.BuyingPower) : Words.Amount(Held(company, _firm), quote),
                    (side == TradeSide.Buy || side == TradeSide.Short) && payer == null ? _kit.Term("buying_power") : null));
            if (estimate != null) AddEstimate(page, estimate, shares, quote, spends);
            if (payer == null && (buys || side == TradeSide.Short))
            {
                // The price may move a little before the order goes out, and a future or currency only needs its deposit.
                bool runsOut = estimate != null && estimate.Shares < shares;
                Money needed = _type == TradeType.Market ? (runsOut ? quote.Cost(estimate!.LastPrice, shares) : value) * Fix.Ratio(101, 100) + Money.FromUnits(counted ? 1 : 0) : value;
                if (company.Contract != null) needed = needed * company.Contract.ToOpenPart;
                GroupScreens.AddTopUp(page, _kit, needed, company.BuyingPower, mine.BankCash);
            }
            if (company.Contract != null && (side == TradeSide.Buy || side == TradeSide.Short))
            {
                page.Add("deposit", new FiguresItem().Add("Deposit needed", counted ? Words.Money(value * company.Contract.ToOpenPart) : "-", _kit.Term("deposit")).Add("One " + unitName, Words.Money(company.Contract.ToOpen * Fix.FromInt(unit)) + " down", _kit.Term("deposit"))
                    .Add("One tick", Words.Price(quote.Step), _kit.Term("tick")).Add("A tick is worth", counted ? Words.Cents(quote.Cost(quote.Step, shares)) : "-", _kit.Term("tick")));
                page.Text("both-ways", side == TradeSide.Buy ? "You gain when the price rises and lose when it falls. Losses are taken from your cash every evening." : "You gain when the price falls and lose when it rises. Losses are taken from your cash every evening, and they have no limit.", side == TradeSide.Short ? Tone.Warning : Tone.Normal);
            }
            if (counted) ContractScreens.AddPreview(page, _kit, quote, await _kit.Game.GetTradePreviewAsync(quote.Id, side, shares, at, _firm));
            if (side == TradeSide.Short && !quote.IsContract)
                page.Text("borrow", Words.Units(company.SharesToBorrow, quote) + " can be borrowed, for " + Words.Percent(company.BorrowFee) + " a year. Losses have no limit if the price climbs.", Tone.Warning);
            if (mine.Margin && quote.Multiple != 1 && side == TradeSide.Buy)
                page.Text("own-money", Words.Percent(company.OwnMoney, "0") + " of the price must be your own money, because this fund swings so far.");
            if (!quote.IsCoin && (await _kit.Game.GetClockAsync()).Session != MarketSession.Main)
                page.Text("quiet", "Few people trade right now, so a big order moves the price more. Stop orders wait for the main hours, 9:30 AM to 4 PM on weekdays.");

            if (opens)
            {
                page.Add("exits", new ToggleItem
                {
                    Title = "Get out by itself", Detail = _exits ? "With a stop-loss, a profit target, or both." : "Set a stop-loss and a profit target along with this order.", On = _exits,
                    Tap = PageButton.Do("Get out by itself", "Add a stop-loss and a profit target", () => { _exits = !_exits; return ""; }),
                });
                if (_exits) AddExits(page, company, side, at);
            }
            if (payer == null) AddReasons(page, side, quote);
            page.Text("disclaimer", quote.IsCoin ? Words.CoinDisclaimer : Words.Disclaimer);
            page.Footer.Add(new PageButton(Words.SideName(side) + (counted ? " " + Words.Units(shares, quote) : ""), Words.SideName(side) + (counted ? " " + Words.Units(shares, quote) : "") + " of " + quote.Name,
                () => SendAsync(quote, side, mine, unit), ButtonStyle.Main));
        }

        // ---- Changing an order that waits --------------------------------------------------------------------

        /// <param name="about">The number of a waiting order, and after a colon the business whose it is.</param>
        public async Task AddChangeAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            long number = long.Parse(parts[0], CultureInfo.InvariantCulture);
            int firm = parts.Length > 1 ? int.Parse(parts[1], CultureInfo.InvariantCulture) : 0;
            PortfolioView mine = await _kit.Game.GetPortfolioAsync(firm);
            OrderView? order = mine.Orders.Find(item => item.Number == number);
            CompanyView? company = order == null ? null : await _kit.Game.GetCompanyAsync(order.CompanyId, firm);
            if (order == null || company == null)
            {
                page.Title = "Change an order";
                page.Text("finished", "This order is already finished. It has traded, or it has ended.");
                return;
            }
            QuoteView quote = company.Quote;
            long left = order.Shares - order.Filled;
            if (_about != "change:" + about)
            {
                Clear("change:" + about, firm);
                _micro = left % quote.Full != 0;
                _shares = quote.IsCoin ? Words.TypedCoins(left, quote.Power) : (left / (_micro == true ? 1 : quote.Full)).ToString(CultureInfo.InvariantCulture);
                _type = order.Type;
                if (order.Type != TradeType.Exit) _price = Words.Typed(order.Price, quote);
                _lasting = order.Lasting;
                _exits = order.ExitStop > 0 || order.ExitTarget > 0;
                if (order.ExitStop > 0) _stop = Words.Typed(order.ExitStop, quote);
                if (order.ExitTarget > 0) _target = Words.Typed(order.ExitTarget, quote);
            }
            TradeSide side = order.Side;
            bool opens = side == TradeSide.Buy || side == TradeSide.Short, chooses = quote.IsContract && quote.Full > 1, micro = _micro == true;
            int unit = chooses && !micro ? quote.Full : 1;
            string unitName = chooses ? micro ? "micro" : "contract" : Words.UnitName(quote.Kind);
            page.Title = "Change your order";
            page.Subtitle = Words.SideName(side) + " " + quote.Name + ". Last price " + Words.Price(quote.Price, quote);
            if (order.Filled > 0) page.Text("done", Words.Units(order.Filled, quote) + " of this order " + (order.Filled == 1 ? "has" : "have") + " already traded. You are changing the rest.");
            if (chooses) AddSizes(page, quote, micro);
            page.Add("shares", new FieldItem { Label = "How many " + unitName + "s", Value = _shares, Hint = "0", Numeric = true, MostLetters = quote.IsCoin ? 24 : 15, Typed = text => _shares = text, Refreshes = true });
            if (!opens) AddAmounts(page, side, Held(company, firm) / unit, unitName, quote);
            if (_type != TradeType.Exit)
            {
                page.Add("price", new FieldItem { Label = _type == TradeType.Stop ? "When the price reaches" : "Your price", Value = _price, Hint = Words.Typed(quote.Price, quote), Numeric = true, MostLetters = quote.IsCoin ? 24 : 12, Typed = text => _price = text, Refreshes = true });
                AddPrices(page, side, quote);
                page.Add("lasting", new ToggleItem
                {
                    Title = "Keep waiting", Detail = _lasting ? "It waits until you cancel it." : quote.IsCoin ? "It ends at midnight." : "It ends at the next close.", On = _lasting,
                    Tap = PageButton.Do("Keep waiting", "Keep the order until cancelled", () => { _lasting = !_lasting; return ""; }),
                });
            }
            long at = _type != TradeType.Exit && TryPrice(_price, quote, out long own) ? own : quote.Price;
            bool counted = TryShares(quote, unit, out long shares);
            Money value = counted ? quote.Cost(at, shares) : Money.Zero;
            page.Add("cost", new FiguresItem()
                .Add(quote.IsContract ? "Full value" : side == TradeSide.Buy || side == TradeSide.Cover ? "Costs about" : "Brings in about", counted ? Words.Money(value) : "-", quote.IsContract ? _kit.Term("full_value") : null)
                .Add("Before", Words.Money(quote.Cost(order.Type == TradeType.Exit ? quote.Price : order.Price, left))));
            if (firm == 0 && opens)
            {
                // What this order holds back now is there for its new form.
                Money needed = value, free = company.BuyingPower + quote.Cost(order.Price, left);
                if (company.Contract != null) needed = needed * company.Contract.ToOpenPart;
                if (company.Contract != null) free = company.BuyingPower + quote.Cost(order.Price, left) * company.Contract.ToOpenPart;
                if (needed > free) GroupScreens.AddTopUp(page, _kit, needed, free, mine.BankCash);
            }
            if (_type == TradeType.Exit) AddExits(page, company, side, quote.Price);
            else if (opens)
            {
                page.Add("exits", new ToggleItem
                {
                    Title = "Get out by itself", Detail = _exits ? "With a stop-loss, a profit target, or both." : "Set a stop-loss and a profit target along with this order.", On = _exits,
                    Tap = PageButton.Do("Get out by itself", "Add a stop-loss and a profit target", () => { _exits = !_exits; return ""; }),
                });
                if (_exits) AddExits(page, company, side, at);
            }
            page.Text("disclaimer", quote.IsCoin ? Words.CoinDisclaimer : Words.Disclaimer);
            page.Footer.Add(new PageButton("Cancel order", "Cancel the order for " + order.Company, () => EndAsync(new CancelOrder(number, firm))));
            page.Footer.Add(new PageButton("Save changes", "Save the changes to your order for " + order.Company, () => SaveAsync(number, firm, side, unit, quote), ButtonStyle.Main));
        }

        private async Task<string> SaveAsync(long number, int firm, TradeSide side, int unit, QuoteView quote)
        {
            if (!TryShares(quote, unit, out long shares)) return quote.IsCoin ? "Enter how many coins, such as 0.25." : "Enter a whole number above zero.";
            long price = 0;
            if (_type != TradeType.Exit && !TryPrice(_price, quote, out price)) return "Enter a price such as 12.50.";
            string wrong = ReadExits(side, quote, out long stop, out long target);
            if (wrong.Length > 0) return wrong;
            return await EndAsync(new ChangeOrder(number, shares, Tradable(quote, price), _lasting, firm, Tradable(quote, stop), Tradable(quote, target)));
        }

        /// <summary>Changes or cancels the order, and goes back to where the player came from.</summary>
        private async Task<string> EndAsync(Command command)
        {
            CommandResult result = await _kit.SubmitAsync(command);
            if (!result.Accepted) return result.Message;
            Reset();
            _kit.Nav.CloseAllSheets();
            return result.Message;
        }

        /// <summary>The stop-loss and the target as typed, or what is wrong with them.</summary>
        private string ReadExits(TradeSide side, QuoteView quote, out long stop, out long target)
        {
            stop = target = 0;
            if (_type != TradeType.Exit && !(_exits && (side == TradeSide.Buy || side == TradeSide.Short))) return "";
            if (_stop.Trim().Length > 0 && !TryPrice(_stop, quote, out stop)) return "Enter a stop-loss such as 12.50, or leave it empty.";
            if (_target.Trim().Length > 0 && !TryPrice(_target, quote, out target)) return "Enter a profit target such as 12.50, or leave it empty.";
            return stop == 0 && target == 0 ? "Enter a stop-loss, a profit target, or both." : "";
        }

        /// <summary>The average price at the end of the last days, or 0 without enough of them.</summary>
        private static long AverageClose(IReadOnlyList<Candle> days, int count)
        {
            if (days.Count < count) return 0;
            long sum = 0;
            for (int i = days.Count - count; i < days.Count; i++) sum += days[i].Close / count;
            return sum;
        }

        /// <summary>Ways to set the price without typing: a little lower or higher, and a few usual choices.</summary>
        private void AddPrices(Page page, TradeSide side, QuoteView quote)
        {
            // Whoever waits for a better price sells higher or buys lower. Whoever waits for a sign does it the other way round.
            bool above = (side == TradeSide.Buy || side == TradeSide.Cover) == (_type == TradeType.Stop);
            long typed = TryPrice(_price, quote, out long own) ? own : quote.Price, small = Math.Max(quote.Step, Exchange.RoundTo(quote.Step, typed / 1_000));
            var prices = page.Add("prices", new ChipsItem());
            Offer("- " + Words.Price(small, quote), "Lower the price by " + Words.Price(small, quote), typed - small, false);
            Offer("+ " + Words.Price(small, quote), "Raise the price by " + Words.Price(small, quote), typed + small, false);
            if (_type == TradeType.Limit) Offer("Last price", "The last price, " + Words.Price(quote.Price, quote), quote.Price, true);
            foreach (int percent in new[] { 1, 2, 5 })
                Offer(percent + "% " + (above ? "above" : "below"), percent + "% " + (above ? "above" : "below") + " the last price", Away(quote.Price, quote.Step, above ? percent : -percent), true);

            void Offer(string label, string spoken, long price, bool marks)
            {
                string words = Words.Typed(Tradable(quote, Math.Max(quote.Step, price)), quote);
                PageButton chip = PageButton.Do(label, spoken, () => { _price = words; return ""; });
                chip.Selected = marks && _price == words;
                prices.Choices.Add(chip);
            }
        }

        /// <summary>The nearest price that can be traded at. Futures move in ticks of their own, and shares in cents.</summary>
        private static long Tradable(QuoteView quote, long price) => price <= 0 || quote.IsCoin ? price : quote.IsContract ? Exchange.RoundTo(quote.Step, price) : Exchange.RoundPrice(price);

        /// <summary>The two prices at which to get out, with a few usual choices.</summary>
        /// <param name="from">The price of the position: what an order would pay, or the last price.</param>
        private void AddExits(Page page, CompanyView company, TradeSide side, long from)
        {
            bool rises = side == TradeSide.Buy || side == TradeSide.Sell;
            QuoteView quote = company.Quote;
            long step = quote.Step;
            page.Add("exit-stop", new FieldItem { Label = "Stop-loss", Value = _stop, Hint = Words.Typed(Away(from, step, rises ? -10 : 10), quote), Numeric = true, MostLetters = quote.IsCoin ? 24 : 12, Typed = text => _stop = text, Refreshes = true });
            var stops = page.Add("exit-stops", new ChipsItem());
            foreach (int percent in new[] { 5, 10, 20 })
                Offer(stops, percent + "% " + (rises ? "below" : "above"), "Stop-loss " + percent + "% " + (rises ? "below" : "above") + " the price", Away(from, step, rises ? -percent : percent), true);
            long average = AverageClose(company.Candles.Daily, 50);
            if (average > 0 && (rises ? average < from : average > from)) Offer(stops, "50-day average", "Stop-loss at the average price of 50 days", Exchange.RoundTo(step, average), true);

            page.Add("exit-target", new FieldItem { Label = "Profit target", Value = _target, Hint = Words.Typed(Away(from, step, rises ? 20 : -20), quote), Numeric = true, MostLetters = quote.IsCoin ? 24 : 12, Typed = text => _target = text, Refreshes = true });
            bool stopped = TryPrice(_stop, quote, out long stop) && (rises ? stop < from : stop > from);
            if (stopped)
            {
                var targets = page.Add("exit-targets", new ChipsItem());
                foreach (int times in new[] { 1, 2, 3 })
                {
                    long at = Exchange.RoundTo(step, from + (from - stop) * times);
                    if (from + (from - stop) * times > 0) Offer(targets, times + " to 1", "Aim to win " + times + " times what you risk", at, false);
                }
            }
            page.Text("exits-mean", !stopped ? "The stop-loss gets you out when the price goes against you. The target takes your profit."
                : "You risk " + Apart(stop) + (quote.IsContract ? "" : " a " + Words.UnitName(quote.Kind)) + (TryPrice(_target, quote, out long target) && (rises ? target > from : target < from) ? " to win " + Apart(target) : "") + ". After bad news the price can jump past a stop-loss, and then you get less.");

            // Whoever trades futures counts in ticks, and in dollars for one contract.
            string Apart(long at)
            {
                long way = Math.Abs(at - from);
                return !quote.IsContract ? Words.Price(way, quote) : Words.Count(way / step, "tick") + ", or " + Words.Money(quote.Cost(way, quote.Full)) + " a contract,";
            }

            void Offer(ChipsItem chips, string label, string spoken, long at, bool isStop)
            {
                string typed = Words.Typed(at, quote);
                PageButton chip = PageButton.Do(label, spoken, () =>
                {
                    if (isStop) _stop = typed;
                    else _target = typed;
                    return "";
                });
                chip.Selected = (isStop ? _stop : _target) == typed;
                chips.Choices.Add(chip);
            }
        }

        private static long Away(long price, long step, int percent) => Exchange.RoundTo(step, Math.Max(1, WideMath.MulDiv(price, 100 + percent, 100)));

        private async Task<EstimateView?> EstimateAsync(QuoteView quote, TradeSide side, long shares, long limit) =>
            await _kit.Game.GetEstimateAsync(new PlaceOrder(quote.Id, side, limit > 0 ? TradeType.Limit : TradeType.Market, shares, limit, _lasting, _firm));

        /// <summary>Where the order leaves the price. A small one does not move it enough to speak of.</summary>
        private void AddEstimate(Page page, EstimateView estimate, long shares, QuoteView quote, bool spends)
        {
            if (_type == TradeType.Market && estimate.Shares < shares)
                page.Text("runs-out", "Only about " + Words.Units(estimate.Shares, quote) + " would trade. Then " + (spends ? "your money or the sellers run out." : "nobody buys any more."), Tone.Warning);
            Fix moved = Fix.Max(estimate.Move, -estimate.Move);
            if (moved < Noticed || estimate.Shares == 0) return;
            page.Add("lands", new FiguresItem()
                .Add("Price afterwards", "About " + Words.Price(estimate.LastPrice, quote), _kit.Term("big_order"))
                .Add("Your order moves it", Words.Move(estimate.Move), _kit.Term("big_order"), Words.ToneOf(estimate.Move)));
            if (moved < Large && !estimate.Pauses && !estimate.Suspends) return;
            string then = spends ? "Once you stop buying, it falls back part of the way." : "Once you stop selling, it climbs back part of the way.";
            page.Text("moves", "This order is larger than what is on offer near today's price, so " + (spends ? "each one costs more than the last. " : "each one brings in less than the last. ") + then
                + (estimate.Suspends ? " The SEC would stop all trading in it for two weeks." : estimate.Pauses ? " The exchange would pause trading in it for an hour." : ""), Tone.Warning);
        }

        private void AddReasons(Page page, TradeSide side, QuoteView quote)
        {
            page.Heading("Why? Only if you like");
            var reasons = page.Add("reasons", new ChipsItem());
            foreach (TradeReason reason in Words.ReasonsFor(side, quote.Kind))
            {
                TradeReason target = reason;
                PageButton chip = PageButton.Do(Words.ReasonName(reason), "Reason: " + Words.ReasonName(reason), () => { _reason = _reason == target ? TradeReason.None : target; return ""; });
                chip.Selected = _reason == reason;
                reasons.Choices.Add(chip);
            }
            page.Add("note", new FieldItem { Hint = "A note to yourself", Value = _note, MostLetters = 300, Typed = text => _note = text });
        }

        private void Clear(string about, int firm)
        {
            _firm = firm;
            _about = about;
            _shares = "";
            _micro = null;
            _price = "";
            _note = "";
            _type = TradeType.Market;
            _reason = TradeReason.None;
            _lasting = false;
            _exits = false;
            _stop = _target = "";
        }

        /// <summary>What can be sold or bought back. Coins in the player's own wallet have to come to the broker first.</summary>
        public static long Held(CompanyView company, int firm) => company.Coin != null && firm == 0 ? Math.Abs(company.Coin.AtBroker) : Math.Abs(company.Quote.Held);

        /// <summary>The most that the money buys at the last price. Futures and currencies are counted in micro contracts.</summary>
        public static long Most(CompanyView company, TradeSide side, int firm)
        {
            QuoteView quote = company.Quote;
            if (side == TradeSide.Sell || side == TradeSide.Cover) return Held(company, firm);
            Money spend = Money.Max(Money.Zero, company.BuyingPower);
            long most = Math.Min(Exchange.MostShares, WideMath.MulDiv(spend.Cents, 100, checked(Math.Max(1, quote.Price) * quote.Size)));
            return company.Contract == null ? most : Math.Max(0, Math.Min(most, company.Contract.Most - Math.Abs(quote.Held)));
        }

        /// <summary>Whole contracts or micro ones, each with what one tick of the price wins or loses.</summary>
        private void AddSizes(Page page, QuoteView quote, bool micro)
        {
            var sizes = page.Add("size", new ChipsItem());
            void Offer(string label, string spoken, bool small, Money worth)
            {
                PageButton chip = PageButton.Do(label + ": " + Words.Cents(worth) + " a tick", spoken + ", " + Words.Cents(worth) + " for each tick", () =>
                {
                    if (micro != small) _shares = "";
                    _micro = small;
                    return "";
                });
                chip.Selected = micro == small;
                sizes.Choices.Add(chip);
            }
            Offer("Contract", "Whole contracts", false, quote.StepWorth * quote.FullTimes);
            Offer("Micro", "Micro contracts", true, quote.StepWorth);
        }

        private void AddAmounts(Page page, TradeSide side, long most, string unit, QuoteView quote)
        {
            var amounts = page.Add("amounts", new ChipsItem());
            void Offer(string label, string spoken, long shares)
            {
                if (shares <= 0) return;
                string typed = quote.IsCoin ? Words.TypedCoins(shares, quote.Power) : shares.ToString(CultureInfo.InvariantCulture);
                PageButton chip = PageButton.Do(label, spoken, () => { _shares = typed; return ""; });
                chip.Selected = _shares == typed;
                amounts.Choices.Add(chip);
            }
            string Many(long number) => quote.IsCoin ? Words.Coins(number, quote.Power) : Words.Count(number, unit);
            if (quote.IsCoin && (side == TradeSide.Buy || side == TradeSide.Short))
            {
                // Few people want a whole number of coins. They want some for a hundred dollars.
                foreach (int dollars in new[] { 100, 1_000, 10_000 })
                {
                    long units = WideMath.MulDiv(dollars, 10_000, Math.Max(1, quote.Price));
                    if (units < most) Offer("$" + Words.Number(dollars), "About as many as " + Words.Number(dollars) + " dollars pay for", units);
                }
            }
            else if (side == TradeSide.Buy || side == TradeSide.Short)
            {
                Offer("1", "One " + unit, Math.Min(1, most));
                if (most > 10) Offer("10", Words.Count(10, unit), 10);
                if (most > 100) Offer("100", Words.Count(100, unit), 100);
            }
            if (most > 3) Offer("Half", "Half of what is possible, " + Many(most / 2), most / 2);
            Offer(side == TradeSide.Buy || side == TradeSide.Short ? "The most" : "All", "All that is possible, " + Many(most), most);
            if (amounts.Choices.Count == 0) page.Items.Remove(amounts);
        }

        private void AddKind(ChipsItem kinds, string label, string spoken, TradeType type, QuoteView quote)
        {
            PageButton chip = PageButton.Do(label, spoken, () =>
            {
                _type = type;
                if (type != TradeType.Market && type != TradeType.Exit && _price.Length == 0) _price = Words.Typed(quote.Price, quote);
                return "";
            });
            chip.Selected = _type == type;
            kinds.Choices.Add(chip);
        }

        /// <param name="unit">How many micro contracts one of what was typed is, or 1.</param>
        private bool TryShares(QuoteView quote, int unit, out long shares)
        {
            if (quote.IsCoin) return Words.TryCoins(_shares, quote.Power, out shares);
            if (!long.TryParse(_shares.Replace(",", "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out shares) || shares <= 0 || shares > Exchange.MostShares / unit) return false;
            shares *= unit;
            return true;
        }

        private static bool TryPrice(string text, QuoteView quote, out long price)
        {
            if (quote.IsCoin) return Words.TryPrice(text, quote, out price);
            price = 0;
            if (!decimal.TryParse(text.Replace("$", "").Replace(",", "").Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal typed)
                || typed <= 0 || typed > 10_000_000m) return false;
            price = (long)(typed * 10_000m);
            return true;
        }

        private async Task<string> SendAsync(QuoteView quote, TradeSide side, PortfolioView mine, int unit)
        {
            if (!TryShares(quote, unit, out long shares)) return quote.IsCoin ? "Enter an amount such as 0.5. The smallest is " + Words.Coins(1, quote.Power) + "." : "Enter a whole number above zero.";
            long price = 0;
            if (_type != TradeType.Market && _type != TradeType.Exit && !TryPrice(_price, quote, out price)) return "Enter a price such as 12.50.";
            string wrong = ReadExits(side, quote, out long stop, out long target);
            if (wrong.Length > 0) return wrong;
            var order = new PlaceOrder(quote.Id, side, _type, shares, Tradable(quote, price), _lasting, _firm, Tradable(quote, stop), Tradable(quote, target));
            if (quote.IsContract && (side == TradeSide.Buy || side == TradeSide.Short)) return await _kit.AskAsync("contract", () => PlaceAsync(order));
            if (side == TradeSide.Short) return await _kit.AskAsync("short", () => PlaceAsync(order));
            EstimateView? estimate = _type == TradeType.Stop || _type == TradeType.Exit || quote.Halt.Length > 0 ? null : await _kit.Game.GetEstimateAsync(order);
            if (estimate != null && (estimate.Move >= VeryLarge || estimate.Move <= -VeryLarge)) return await _kit.AskAsync("moves_price", () => PlaceAsync(order));
            if (side != TradeSide.Buy) return await PlaceAsync(order);

            Money value = Exchange.Cost(quote.Price, shares), all = mine.BankCash + mine.Equity;
            if (quote.IsHot) return await _kit.AskAsync("craze", () => PlaceAsync(order));
            if (quote.IsCoin) return await _kit.AskAsync(quote.IsSmall ? "small_coin" : "coin", () => PlaceAsync(order));
            if (quote.Multiple != 1) return await _kit.AskAsync("daily_fund", () => PlaceAsync(order));
            if (quote.Kind == AssetKind.Bond && quote.Rating >= CreditRating.BB) return await _kit.AskAsync("risky_bond", () => PlaceAsync(order));

            // A fund or a government bond is not one company, so a lot in it is no worry.
            if (quote.Kind == AssetKind.Fund || (quote.Kind == AssetKind.Bond && quote.Rating == 0)) return await PlaceAsync(order);
            if (value > SmallOrder && value > all * Fix.Ratio(1, 2)) return await _kit.AskAsync("large_order", () => PlaceAsync(order));
            return await PlaceAsync(order);
        }

        private async Task<string> PlaceAsync(PlaceOrder order)
        {
            CommandResult result = await _kit.SubmitAsync(order);
            if (!result.Accepted) return result.Message;
            if (order.Firm == 0 && (_reason != TradeReason.None || _note.Trim().Length > 0)) await _kit.Game.NoteNewestOrderAsync(_reason, _note.Trim());
            Reset();
            _kit.Nav.CloseAllSheets();
            return result.Message;
        }

        /// <summary>The card for opening a brokerage account, which is also the first goal of a new run.</summary>
        public static async Task AddAccountAsync(Page page, ScreenKit kit, bool toTrade)
        {
            LifeView life = await kit.Game.GetLifeAsync();
            bool enough = life.Cash >= life.BrokerageMinimum;
            var card = page.Add("brokerage", new CardItem
            {
                Kind = CardKind.Step, Title = toTrade ? "First, open a brokerage account" : "Your first goal: a brokerage account",
                Detail = "It holds the shares you buy. The first deposit is " + Words.Money(life.BrokerageMinimum) + ", and it stays yours. You have " + Words.Money(life.Cash) + " in the bank."
                    + (enough ? "" : " A job or a few shifts of side work will get you there."),
                Meter = enough ? 1 : Math.Max(0, (double)life.Cash.Cents / life.BrokerageMinimum.Cents),
            });
            if (enough) card.Actions.Add(kit.Act("Open account", "Open a brokerage account with " + life.BrokerageMinimum, new OpenBrokerage(life.BrokerageMinimum), ButtonStyle.Main));
            else card.Actions.Add(kit.Go("Find work", "Open work", "work"));
            card.Actions.Add(kit.Sheet("What is that?", "What a brokerage account is", "term:brokerage", ButtonStyle.Quiet));
        }
    }
}
