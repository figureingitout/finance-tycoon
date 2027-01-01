using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Futures, currencies and the other countries.</summary>
    internal sealed class ContractScreens
    {
        private readonly ScreenKit _kit;

        public ContractScreens(ScreenKit kit) { _kit = kit; }

        // ---- Lists ------------------------------------------------------------------------------------------

        /// <summary>The heading a future stands under.</summary>
        public static string GroupOf(ContractKind kind) => kind == ContractKind.Good ? "Goods" : kind == ContractKind.Market || kind == ContractKind.Fund ? "Shares and gold" : "Interest rates";

        /// <summary>What traders expect something to cost on the days that futures end. Adds nothing if there are none.</summary>
        public static void AddExpected(Page page, ScreenKit kit, MarketView market, Predicate<QuoteView> wanted)
        {
            List<QuoteView> found = market.Quotes.FindAll(quote => quote.Kind == AssetKind.Future && wanted(quote));
            if (found.Count == 0) return;
            found.Sort((a, b) => a.Ends.CompareTo(b.Ends));
            page.Heading("What traders expect", kit.Sheet("What it means", "What futures are", "term:future"));
            foreach (QuoteView quote in found)
            {
                bool rate = quote.Contract == ContractKind.BaseRate || quote.Contract == ContractKind.LongRate;
                page.Add("expected " + quote.Id, new RowItem
                {
                    Title = "On " + quote.Ends.Words, Detail = quote.Name, Value = rate ? RateOf(quote.Price) : Words.Price(quote.Price), Tap = kit.Go("Open", "Open " + quote.Name, "company:" + quote.Id),
                });
            }
        }

        private static string RateOf(long price) => Words.Percent(Fix.Ratio(1_000_000 - price, 1_000_000), "0.00");

        public async Task AddCountriesAsync(Page page)
        {
            page.Title = "Other countries";
            IReadOnlyList<ForeignCountryView> all = await _kit.Game.GetCountriesAsync();
            if (all.Count == 0)
            {
                page.Text("none", "This run has no other countries.");
                return;
            }
            page.Text("means", "Each has its own Central Bank and its own money. Your own Central Bank pays " + Words.Percent(all[0].HomeRate, "0.00") + ", and prices here rise " + Words.Percent(all[0].HomeInflation) + " a year.");
            foreach (ForeignCountryView country in all)
            {
                page.Add("country " + country.Id, new RowItem
                {
                    Title = country.Name, Detail = "Interest " + Words.Percent(country.BaseRate, "0.00") + " \u00B7 Prices rise " + Words.Percent(country.Inflation) + " a year", Value = country.CurrencyId.Length == 0 ? "Fixed" : Words.Price(country.Price),
                    Note = country.CurrencyId.Length == 0 ? "to the dollar" : Words.Move(country.MonthChange) + " in a month", NoteTone = Words.ToneOf(country.MonthChange), Tap = country.CurrencyId.Length == 0 ? null : _kit.Go("Open", "Open the " + country.Currency, "company:" + country.CurrencyId),
                });
            }
            page.Text("note", "The countries are real. Their economies start out much like the real ones, and what happens to them here is made up.");
        }

        // ---- One future or currency -------------------------------------------------------------------------

        public void Add(Page page, CompanyView company, ContractView contract)
        {
            QuoteView quote = company.Quote;
            page.Heading(quote.Full > 1 ? "One contract and one micro" : "One contract", _kit.Sheet("How it works", "How this works", quote.Kind == AssetKind.Currency ? "term:currency" : "term:future"));
            page.Text("example", Example(quote, contract), Tone.Normal);
            var figures = page.Add("figures", new FiguresItem()
                .Add("One tick", Words.Price(quote.Step), _kit.Term("tick")).Add("Worth a contract", Words.Cents(quote.StepWorth * quote.FullTimes), _kit.Term("tick")).Add("Worth a micro", Words.Cents(quote.StepWorth), _kit.Term("tick"))
                .Add("Deposit, contract", Words.Money(contract.ToOpen * quote.FullTimes), _kit.Term("deposit")).Add("Deposit, micro", Words.Money(contract.ToOpen), _kit.Term("deposit"))
                .Add("Must stay, contract", Words.Money(contract.ToKeep * quote.FullTimes), _kit.Term("must_keep")).Add("Must stay, micro", Words.Money(contract.ToKeep), _kit.Term("must_keep")));
            if (quote.Kind == AssetKind.Future) figures.Add("Last day", contract.Ends.Words, _kit.Term("last_day")).Add("Price today", contract.Kind == ContractKind.BaseRate || contract.Kind == ContractKind.LongRate ? RateOf(contract.Spot) : Words.Price(contract.Spot), _kit.Term("spot_price"));
            if (contract.Kind == ContractKind.BaseRate || contract.Kind == ContractKind.LongRate) figures.Add("Traders expect", Words.Percent(contract.Rate, "0.00"), _kit.Term("rate_future"));
            if (contract.Country != null)
                figures.Add("A day of owning it", Words.Money(contract.DayInterest), _kit.Term("carry"), Words.ToneOf(contract.DayInterest)).Add("A day of being short", Words.Money(contract.DayInterestShort), _kit.Term("carry"), Words.ToneOf(contract.DayInterestShort));
            figures.Add("Lowest this year", Words.Price(company.YearLow), _kit.Term("year_range")).Add("Highest this year", Words.Price(company.YearHigh), _kit.Term("year_range"))
                .Add("Traded today", Words.Lots(company.VolumeToday, quote), _kit.Term("volume")).Add("On a normal day", Words.Lots(company.NormalVolume, quote), _kit.Term("volume"))
                .Add("The most you may hold", Words.Lots(contract.Most, quote));
            page.Add("book", new RowItem { Title = "Buyers and sellers", Detail = "Orders waiting for a price", Tap = _kit.Sheet("Open", "Show waiting orders of other traders", "book:" + quote.Id) });

            if (contract.Country != null) AddCountry(page, contract.Country);
            else if (contract.Kind == ContractKind.Good) page.Add("subject", new RowItem { Title = contract.SubjectName + " today", Detail = "Stores, makers and prices by region", Tap = _kit.Go("Open", "Open " + contract.SubjectName, "good:" + quote.Subject) });
            else if (contract.Kind == ContractKind.Fund) page.Add("subject", new RowItem { Title = contract.SubjectName, Detail = "The fund that owns the same thing", Tap = _kit.Go("Open", "Open " + contract.SubjectName, "company:" + quote.Subject) });
            else if (contract.Kind != ContractKind.Market) page.Add("subject", new RowItem { Title = "The economy", Detail = "What moves interest rates", Tap = _kit.Go("Open", "Open the economy", "economy") });

            if (contract.Others.Count == 0) return;
            page.Heading("Other last days");
            foreach (QuoteView other in contract.Others)
                page.Add("other " + other.Id, new RowItem { Title = other.Ends.Words, Detail = other.Held == 0 ? "" : (other.Held > 0 ? "You hold " : "You are short ") + Words.Units(other.Held, other), Value = Words.Price(other.Price), Tap = _kit.Go("Open", "Open " + other.Name, "company:" + other.Id) });
        }

        private static string Example(QuoteView quote, ContractView contract)
        {
            if (contract.Kind == ContractKind.BaseRate || contract.Kind == ContractKind.LongRate)
                return "The price is 100 less the interest rate, so it rises when traders expect lower rates. For each 0.25% that the expected rate falls, one contract gains " + Words.Money(contract.Full * quote.FullTimes * (Fix.BasisPoints(25) / Fix.Max(OnePoint, Fix.One - contract.Rate)))
                    + ". It loses the same when the rate rises.";
            return "A contract is for " + contract.FullCovers + ", worth " + Words.Money(contract.Full * quote.FullTimes) + ". A micro is for " + contract.Covers + ", worth " + Words.Money(contract.Full) + ". You put down a small part, but you gain or lose on all of it: "
                + Words.Money(contract.OnePercent * quote.FullTimes) + " a contract, or " + Words.Money(contract.OnePercent) + " a micro, each time the price moves 1%.";
        }

        private static readonly Fix OnePoint = Fix.Ratio(1, 100);

        private void AddCountry(Page page, ForeignCountryView country)
        {
            page.Heading(country.Name);
            page.Text("country", country.About, Tone.Normal);
            if (country.CanCrash)
            {
                var card = page.Add("crash", new CardItem { Kind = CardKind.Alert, Title = "This currency can crash", Detail = "Its high interest pays you for a danger: now and then it loses a large part of its value overnight, before anyone can sell." });
                card.Actions.Add(_kit.Term("carry"));
            }
            page.Add("country-figures", new FiguresItem()
                .Add("Interest there", Words.Percent(country.BaseRate, "0.00"), _kit.Term("base_rate")).Add("Interest here", Words.Percent(country.HomeRate, "0.00"), _kit.Term("base_rate"))
                .Add("Inflation there", Words.Percent(country.Inflation), _kit.Term("inflation")).Add("Inflation here", Words.Percent(country.HomeInflation), _kit.Term("inflation"))
                .Add("Trade balance", Words.Signed(country.TradeBalance) + " of its economy", _kit.Term("trade_balance"))
                .Add("Against the start", Words.Move(country.Dearness) + (country.Dearness < Fix.Zero ? " cheaper" : " dearer"), _kit.Term("dearness"))
                .Add("Next rate decision", country.NextDecision.Words));
            if (country.Goods.Count > 0) page.Text("country-goods", "It lives partly from " + string.Join(" and ", country.Goods.ConvertAll(good => good.ToLowerInvariant())) + ". When those get dearer, its money tends to rise.");
            page.Add("countries", new RowItem { Title = "Other countries", Detail = "All of them side by side", Tap = _kit.Go("Open", "Open other countries", "countries") });
        }

        /// <summary>What the player holds, in place of the figures for shares.</summary>
        public void AddPosition(Page page, PositionView position)
        {
            QuoteView quote = position.Quote;
            var figures = page.Add("position", new FiguresItem()
                .Add("Full value now", Words.Money(position.Value), _kit.Term("full_value")).Add("When you opened it", Words.Money(position.Cost), _kit.Term("full_value"))
                .Add("Gain or loss", Words.Money(Words.Size(position.Gain)), _kit.Term("daily_settling"), Words.ToneOf(position.Gain))
                .Add("Of it not paid yet", Words.Money(Words.Size(position.Unsettled)), _kit.Term("daily_settling"), Words.ToneOf(position.Unsettled))
                .Add("Deposit that must stay", Words.Money(position.Deposit), _kit.Term("must_keep")));
            if (quote.Kind == AssetKind.Currency) figures.Add("Interest so far", Words.Money(Words.Size(position.Interest)), _kit.Term("carry"), Words.ToneOf(position.Interest));
            if (quote.Kind != AssetKind.Future) return;

            QuoteView? next = position.RollsTo;
            if (next != null)
                page.Add("roll", new RowItem
                {
                    Title = "Roll over to " + next.Ends.Words, Detail = (position.RollShares < Math.Abs(position.Shares) && position.RollShares > 0 ? "Moves " + Words.Units(position.RollShares, quote) + ", as many as one person may hold of the next," : "Closes this one and opens the same in the next") + " at " + Words.Price(position.RollPrice) + ". It needs a deposit of " + Words.Money(position.RollDeposit) + ".",
                    Tap = _kit.Act("Roll over", "Roll " + quote.Name + " over to " + next.Ends.Words, new RollFuture(quote.Id, RollChoice.Now)),
                });
            else page.Text("roll-later", "You can roll it over once the next one trades. That starts when the one before it ends.");
            page.Add("rolls", new ToggleItem
            {
                Title = "Roll over by itself", Detail = position.Rolls ? "At 3 PM on the workday before each last day." : "Off. It closes and pays out on " + quote.Ends.Words + ".", On = position.Rolls,
                Tap = _kit.Act("Roll over by itself", position.Rolls ? "Stop rolling it over" : "Roll it over by itself before each last day", new RollFuture(quote.Id, position.Rolls ? RollChoice.Never : RollChoice.Always)),
            });
            page.Add("roll-means", new RowItem { Title = "What rolling over means", Detail = "And what it costs", Tap = _kit.Sheet("Open", "Explain rolling over", "term:roll_over") });
        }

        /// <summary>Buying power, what must stay, and the price at which the broker steps in: before every trade on borrowed money or on a deposit.</summary>
        public static void AddPreview(Page page, ScreenKit kit, QuoteView quote, TradePreview? preview)
        {
            if (preview == null || !preview.IsLeveraged) return;
            page.Heading("After this order");
            Money room = preview.Backing - preview.MustKeep;
            page.Add("after", new FiguresItem()
                .Add("Your own money", Words.Money(preview.Backing), kit.Term("own_money"))
                .Add("The least you must keep", Words.Money(preview.MustKeep), kit.Term("must_keep"))
                .Add("Broker steps in at", preview.CallPrice == 0 ? "No price" : Words.Price(preview.CallPrice), kit.Term("liquidation_price"), room < Money.Zero ? Tone.Down : Tone.Normal)
                .Add("Closes at once at", preview.ClosePrice == 0 ? "No price" : Words.Price(preview.ClosePrice), kit.Term("liquidation_price"))
                .Add("Buying power left", Words.Money(preview.PowerLeft), kit.Term("buying_power"))
                .Add("Full value", preview.Times <= Fix.Zero ? "-" : Words.Times(preview.Times) + " times your money", kit.Term("full_value")));
            if (room < Money.Zero)
            {
                page.Text("after-words", "This would leave you with less than you must keep. You would get a margin call right away.", Tone.Warning);
                return;
            }
            if (preview.CallPrice == 0) return;
            Fix move = Fix.Ratio(preview.CallPrice - quote.Price, Math.Max(1, quote.Price));
            page.Text("after-words", "If the price " + (move < Fix.Zero ? "falls " : "rises ") + Words.Move(move) + ", you get a margin call. You must then add money or the broker closes positions for you.", Move(move) < Fix.Ratio(3, 100) ? Tone.Warning : Tone.Normal);
        }

        private static Fix Move(Fix change) => change < Fix.Zero ? -change : change;
    }
}
