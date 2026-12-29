using System;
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

        private readonly ScreenKit _kit;
        private string _about = "";
        private string _shares = "", _price = "", _note = "";
        private TradeType _type = TradeType.Market;
        private TradeReason _reason;
        private bool _lasting;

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
            if (_firm != 0 && await _kit.Game.GetFirmAsync(_firm) == null) _firm = 0;
            CompanyView company = (await _kit.Game.GetCompanyAsync(parts[0], _firm))!;
            PortfolioView mine = await _kit.Game.GetPortfolioAsync(_firm);
            QuoteView quote = company.Quote;
            page.Title = Words.SideName(side) + " " + quote.Name;
            page.Subtitle = "Last price " + Words.Price(quote.Price);
            bool buys = side == TradeSide.Buy;
            FirmQuote? payer = quote.IsContract || !(buys || side == TradeSide.Sell) ? null : await GroupScreens.AddPayersAsync(page, _kit, buys ? "Who buys" : "Whose to sell", _firm, firm => { _firm = firm; _shares = ""; },
                firm => buys ? firm.WhyNoShares.Length == 0 : company.HeldByFirms.Exists(item => item.Firm == firm.Number), firm => buys ? firm.WhyNoShares : "");
            if (!mine.HasAccount)
            {
                await AddAccountAsync(page, _kit, true);
                return;
            }

            long most = Most(company, side);
            page.Add("shares", new FieldItem { Label = "How many " + Words.UnitName(quote.Kind) + "s", Value = _shares, Hint = "0", Numeric = true, MostLetters = 15, Typed = text => _shares = text, Refreshes = true });
            AddAmounts(page, side, most, quote.Kind);

            var kinds = page.Add("kind", new ChipsItem());
            AddKind(kinds, "Now", "Market order, trades right away", TradeType.Market, quote.Price);
            AddKind(kinds, "At my price", "Limit order, waits for your price", TradeType.Limit, quote.Price);
            AddKind(kinds, "When it reaches", "Stop order, sleeps until a price is reached", TradeType.Stop, quote.Price);
            page.Text("kind-means", _type == TradeType.Market ? "A market order. It trades right away, at most 3% from the last price."
                : _type == TradeType.Limit ? "A limit order. It trades only at your price or better, so it may never fill." : "A stop order. When the price reaches yours, it trades at once.");
            if (_type != TradeType.Market)
            {
                page.Add("price", new FieldItem { Label = "Your price", Value = _price, Hint = Words.Typed(quote.Price), Numeric = true, MostLetters = 12, Typed = text => _price = text, Refreshes = true });
                page.Add("lasting", new ToggleItem
                {
                    Title = "Keep waiting", Detail = _lasting ? "It waits until you cancel it." : "It ends at the next close.", On = _lasting,
                    Tap = PageButton.Do("Keep waiting", "Keep the order until cancelled", () => { _lasting = !_lasting; return ""; }),
                });
            }

            bool counted = TryShares(out long shares);
            Money value = Money.Zero;
            long at = _type != TradeType.Market && TryPrice(out long own) ? own : quote.Price;
            if (counted) value = quote.Cost(at, shares);
            bool spends = side == TradeSide.Buy || side == TradeSide.Cover;
            page.Add("cost", new FiguresItem()
                .Add(quote.IsContract ? "Full value" : spends ? "Costs about" : "Brings in about", counted ? Words.Money(value) : "-", quote.IsContract ? _kit.Term("full_value") : null)
                .Add(side == TradeSide.Buy || side == TradeSide.Short ? payer == null ? "Buying power" : "It can spend" : side == TradeSide.Cover ? "You are short" : payer == null ? "You own" : "It owns",
                    side == TradeSide.Buy || side == TradeSide.Short ? Words.Money(company.BuyingPower) : Words.Number(Math.Abs(quote.Held)),
                    (side == TradeSide.Buy || side == TradeSide.Short) && payer == null ? _kit.Term("buying_power") : null));
            if (payer == null && (buys || side == TradeSide.Short))
            {
                // A market order sets 3% extra aside, and a future or currency only needs its deposit.
                Money needed = _type == TradeType.Market ? value * Fix.Ratio(103, 100) + Money.FromUnits(counted ? 1 : 0) : value;
                if (company.Contract != null) needed = needed * company.Contract.ToOpenPart;
                GroupScreens.AddTopUp(page, _kit, needed, company.BuyingPower, mine.BankCash);
            }
            if (company.Contract != null && (side == TradeSide.Buy || side == TradeSide.Short))
            {
                page.Add("deposit", new FiguresItem().Add("Deposit needed", counted ? Words.Money(value * company.Contract.ToOpenPart) : "-", _kit.Term("deposit")).Add("One contract", Words.Money(company.Contract.ToOpen) + " down", _kit.Term("deposit")));
                page.Text("both-ways", side == TradeSide.Buy ? "You gain when the price rises and lose when it falls. Losses are taken from your cash every evening." : "You gain when the price falls and lose when it rises. Losses are taken from your cash every evening, and they have no limit.", side == TradeSide.Short ? Tone.Warning : Tone.Normal);
            }
            if (counted) ContractScreens.AddPreview(page, _kit, quote, await _kit.Game.GetTradePreviewAsync(quote.Id, side, shares, at));
            if (side == TradeSide.Short && !quote.IsContract)
                page.Text("borrow", Words.Units(company.SharesToBorrow, quote.Kind) + " can be borrowed, for " + Words.Percent(company.BorrowFee) + " a year. Losses have no limit if the price climbs.", Tone.Warning);
            if (mine.Margin && quote.Multiple != 1 && side == TradeSide.Buy)
                page.Text("own-money", Words.Percent(company.OwnMoney, "0") + " of the price must be your own money, because this fund swings so far.");
            if ((await _kit.Game.GetClockAsync()).Session != MarketSession.Main)
                page.Text("quiet", "Few people trade right now, so a big order moves the price more. Stop orders wait for the main hours, 9:30 AM to 4 PM on weekdays.");

            if (payer == null) AddReasons(page, side, quote);
            page.Text("disclaimer", Words.Disclaimer);
            page.Footer.Add(new PageButton(Words.SideName(side) + (counted ? " " + Words.Units(shares, quote.Kind) : ""), Words.SideName(side) + (counted ? " " + Words.Units(shares, quote.Kind) : "") + " of " + quote.Name,
                () => SendAsync(quote, side, mine), ButtonStyle.Main));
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
            _price = "";
            _note = "";
            _type = TradeType.Market;
            _reason = TradeReason.None;
            _lasting = false;
        }

        /// <summary>The most that would go through as a market order now, which sets 3% aside.</summary>
        private static long Most(CompanyView company, TradeSide side)
        {
            QuoteView quote = company.Quote;
            if (side == TradeSide.Sell || side == TradeSide.Cover) return Math.Abs(quote.Held);
            Money spend = Money.Max(Money.Zero, company.BuyingPower) * Fix.Ratio(96, 100);
            long most = Math.Min(Exchange.MostShares, WideMath.MulDiv(spend.Cents, 100, checked(Math.Max(1, quote.Price) * quote.Size)));
            return company.Contract == null ? most : Math.Max(0, Math.Min(most, company.Contract.Most - Math.Abs(quote.Held)));
        }

        private void AddAmounts(Page page, TradeSide side, long most, AssetKind kind)
        {
            var amounts = page.Add("amounts", new ChipsItem());
            void Offer(string label, string spoken, long shares)
            {
                if (shares <= 0) return;
                string typed = shares.ToString(CultureInfo.InvariantCulture);
                PageButton chip = PageButton.Do(label, spoken, () => { _shares = typed; return ""; });
                chip.Selected = _shares == typed;
                amounts.Choices.Add(chip);
            }
            if (side == TradeSide.Buy || side == TradeSide.Short)
            {
                Offer("1", "One " + Words.UnitName(kind), Math.Min(1, most));
                if (most > 10) Offer("10", Words.Units(10, kind), 10);
                if (most > 100) Offer("100", Words.Units(100, kind), 100);
            }
            if (most > 3) Offer("Half", "Half of what is possible, " + Words.Units(most / 2, kind), most / 2);
            Offer(side == TradeSide.Buy || side == TradeSide.Short ? "The most" : "All", "All that is possible, " + Words.Units(most, kind), most);
            if (amounts.Choices.Count == 0) page.Items.Remove(amounts);
        }

        private void AddKind(ChipsItem kinds, string label, string spoken, TradeType type, long last)
        {
            PageButton chip = PageButton.Do(label, spoken, () =>
            {
                _type = type;
                if (type != TradeType.Market && _price.Length == 0) _price = Words.Typed(last);
                return "";
            });
            chip.Selected = _type == type;
            kinds.Choices.Add(chip);
        }

        private bool TryShares(out long shares) =>
            long.TryParse(_shares.Replace(",", "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out shares) && shares > 0 && shares <= Exchange.MostShares;

        private bool TryPrice(out long price)
        {
            price = 0;
            if (!decimal.TryParse(_price.Replace("$", "").Replace(",", "").Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal typed)
                || typed <= 0 || typed > 10_000_000m) return false;
            price = (long)(typed * 10_000m);
            return true;
        }

        private async Task<string> SendAsync(QuoteView quote, TradeSide side, PortfolioView mine)
        {
            if (!TryShares(out long shares)) return "Enter a whole number above zero.";
            long price = 0;
            if (_type != TradeType.Market && !TryPrice(out price)) return "Enter a price such as 12.50.";
            var order = new PlaceOrder(quote.Id, side, _type, shares, price, _lasting, _firm);
            if (quote.IsContract && (side == TradeSide.Buy || side == TradeSide.Short)) return await _kit.AskAsync("contract", () => PlaceAsync(order));
            if (side == TradeSide.Short) return await _kit.AskAsync("short", () => PlaceAsync(order));
            if (side != TradeSide.Buy) return await PlaceAsync(order);

            Money value = Exchange.Cost(quote.Price, shares), all = mine.BankCash + mine.Equity;
            if (quote.IsHot) return await _kit.AskAsync("craze", () => PlaceAsync(order));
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
