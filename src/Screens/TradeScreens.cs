using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Goods between countries: what pays today, one good everywhere, and buying in another country.</summary>
    internal sealed class TradeScreens
    {
        private const int ShownFirst = 5;
        private readonly ScreenKit _kit;

        // What is being typed or picked, and for which screen.
        private string _about = "";
        private string _amount = "";
        private string _region = "";
        private string _way = "";
        private bool _sell;
        private string _view = WorldMap.World;

        public TradeScreens(ScreenKit kit) { _kit = kit; }

        public void Reset()
        {
            _about = "";
            _view = WorldMap.World;
        }

        // ---- Everything together ----------------------------------------------------------------------------

        public async Task AddTradeAsync(Page page)
        {
            page.Title = "Trade with other countries";
            TradeView trade = await _kit.Game.GetTradeWithAsync();
            if (!trade.Exists)
            {
                page.Text("none", "This run has no trade with other countries.");
                return;
            }
            CountryView country = await _kit.Game.GetCountryAsync();
            page.Text("about", trade.Loads.Count > 0 ? "Your loads are on the map." : "Buy goods where they are cheap and bring them home, or sell yours where people pay more. Customs, the trip and dealers all cost money, so most trips lose a little and only a good moment pays.", Tone.Normal);
            var chips = page.Add("which-map", new ChipsItem());
            foreach ((string id, string name) in WorldMap.Views)
            {
                PageButton chip = PageButton.Do(name, "Show the map: " + name, () => { _view = id; return ""; });
                chip.Selected = _view == id;
                chips.Choices.Add(chip);
            }
            page.Add("map", new MapItem
            {
                Scene = WorldMap.Draw(country, _view, state => _kit.Go("Open", "Open " + state.Name, "state:" + state.Index), part => PageButton.Do("Look closer", "Show this part of the world larger", () => { _view = part; return ""; }), _kit.Go("Freight and storage", "Open freight and storage", "freight"), trade.Loads),
            });
            if (trade.Loads.Count > 0)
            {
                page.Heading("On the way");
                foreach (LoadView load in trade.Loads) FreightScreens.AddLoad(page, _kit, load, trade.Today);
            }

            page.Heading("Best trips today", _kit.Term("trade_abroad"));
            page.Text("deals-mean", "For a load of about $100,000 at today's prices, after all costs. Other traders see the same prices, so a good deal is often gone in a few days, and prices can change while a load is on the way.");
            foreach (TradeDeal deal in trade.Deals)
            {
                TradePrice price = deal.Price;
                Fix gain = deal.IsExport ? price.GainOut : price.GainIn;
                string trip = "By " + deal.Way.ToLowerInvariant() + ", " + Words.Count(deal.Days, "day");
                page.Add("deal " + price.CountryId + " " + price.Good, new RowItem
                {
                    Title = price.Name + (deal.IsExport ? " to " : " from ") + price.Country, Detail = (deal.IsExport ? "Buy in the " + deal.Region + ", sell there" : "Sell in the " + deal.Region) + "\n" + trip, Value = Words.Percent(gain < Fix.Zero ? -gain : gain), Note = gain < Fix.Zero ? "loss" : "gain", NoteTone = gain < Fix.Zero ? Tone.Down : Tone.Up,
                    Tap = deal.IsExport ? _kit.Go("Buy", "Buy " + price.Name.ToLowerInvariant() + " to send to " + TradeCountry.NameIn(price.Country), "keep:" + price.Good) : _kit.Go("Buy", "Buy " + price.Name.ToLowerInvariant() + " in " + TradeCountry.NameIn(price.Country), "import:" + price.Good + ":" + price.CountryId),
                });
            }

            page.Heading("Look around");
            page.Add("goods", new RowItem { Icon = "goods", Title = "One good everywhere", Detail = "Open a good, then its prices in other countries", Tap = _kit.Go("Open", "Open the list of goods", "market") });
            page.Add("nations", new RowItem { Icon = "list", Title = "All countries", Detail = "Open one to see what it makes and what it needs", Tap = _kit.Go("Open", "See all other countries as a list", "nations") });
            page.Add("freight", new RowItem { Icon = "freight", Title = "Freight and storage", Detail = "What you keep at home, to sell or to send", Tap = _kit.Go("Open", "Open freight and storage", "freight") });
        }

        // ---- One good everywhere ----------------------------------------------------------------------------

        private static string Compared(Money price, Money home)
        {
            string size = Words.Percent(Fix.Ratio(Math.Abs(price.Cents - home.Cents), Math.Max(1, home.Cents)), "0");
            return size == "0%" ? "as at home" : size + (price < home ? " less than at home" : " more than at home");
        }

        /// <summary>The cheapest place to buy and the best one to sell, on the page of a good.</summary>
        public static async Task AddToGoodAsync(Page page, ScreenKit kit, string good)
        {
            GoodAbroadView? found = await kit.Game.GetGoodAbroadAsync(good);
            if (found == null || found.Countries.Count == 0) return;
            TradePrice cheap = found.Countries[0], dear = found.Countries[0];
            foreach (TradePrice item in found.Countries)
            {
                if (item.Landed < cheap.Landed) cheap = item;
                if (item.Brings > dear.Brings) dear = item;
            }
            page.Heading("In other countries", kit.Go("All", "Prices of " + found.Quote.Name.ToLowerInvariant() + " in all countries", "goodabroad:" + good));
            page.Add("cheap", new RowItem { Title = "Cheapest from " + TradeCountry.NameIn(cheap.Country), Detail = "With customs and the trip", Value = Words.Money(cheap.Landed), Note = Compared(cheap.Landed, cheap.Home), NoteTone = Tone.Quiet, Tap = kit.Go("Open", "Buy " + found.Quote.Name.ToLowerInvariant() + " in " + TradeCountry.NameIn(cheap.Country), "import:" + good + ":" + cheap.CountryId) });
            page.Add("dear", new RowItem { Title = "Brings most in " + TradeCountry.NameIn(dear.Country), Detail = "After customs and the trip", Value = Words.Money(dear.Brings), Note = Compared(dear.Brings, dear.Home), NoteTone = Tone.Quiet, Tap = kit.Go("Open", "Prices of " + found.Quote.Name.ToLowerInvariant() + " in all countries", "goodabroad:" + good) });
        }

        public async Task AddGoodAsync(Page page, string good)
        {
            GoodAbroadView? found = await _kit.Game.GetGoodAbroadAsync(good);
            if (found == null)
            {
                page.Title = "In other countries";
                page.Text("none", "This is not traded with other countries.");
                return;
            }
            page.Title = found.Quote.Name;
            page.Subtitle = "In other countries";
            page.Add("home", new FiguresItem().Add("A " + found.Quote.Unit + " at home", Words.Money(found.Quote.Price)).Add("Customs here", found.Duty == Fix.Zero ? "None" : Words.Percent(found.Duty, "0.#"), _kit.Term("customs")));
            var chips = page.Add("way", new ChipsItem());
            foreach ((string label, bool sell) in new[] { ("Buy there", false), ("Sell there", true) })
            {
                PageButton chip = PageButton.Do(label, label, () => { _sell = sell; return ""; });
                chip.Selected = _sell == sell;
                chips.Choices.Add(chip);
            }
            page.Text("means", _sell ? "What a " + found.Quote.Unit + " from here brings there, after their customs and the trip. You send goods from your own store." : "What a " + found.Quote.Unit + " from there costs once it is here, with customs and the trip.");
            var all = new List<TradePrice>(found.Countries);
            all.Sort((a, b) =>
            {
                int order = _sell ? b.Brings.CompareTo(a.Brings) : a.Landed.CompareTo(b.Landed);
                return order != 0 ? order : string.CompareOrdinal(a.Country, b.Country);
            });
            foreach (TradePrice item in all)
            {
                Money price = _sell ? item.Brings : item.Landed;
                page.Add("in " + item.CountryId, new RowItem
                {
                    Title = item.Country, Detail = "Price there " + Words.Money(item.Price) + (item.Makes > 0 ? "\nSells it to the world" : item.Makes < 0 ? "\nMust buy it from others" : ""), Value = Words.Money(price), Note = Compared(price, item.Home), NoteTone = Tone.Quiet,
                    Tap = _sell ? _kit.Go("Open", "Open " + item.Country, "state:" + item.State) : _kit.Go("Buy", "Buy " + item.Name.ToLowerInvariant() + " in " + TradeCountry.NameIn(item.Country), "import:" + good + ":" + item.CountryId),
                });
            }
            if (!_sell) return;
            KeptView? kept = (await _kit.Game.GetFreightAsync()).Kept.Find(item => item.Good == good);
            page.Footer.Add(kept != null ? _kit.Go("Send yours", "Open your " + kept.Name + " in the " + kept.Region, "kept:" + good + ":" + kept.RegionId, ButtonStyle.Main) : _kit.Go("Buy some at home first", "Buy " + found.Quote.Name.ToLowerInvariant() + " to keep", "keep:" + good, ButtonStyle.Main));
        }

        // ---- One country ------------------------------------------------------------------------------------

        /// <summary>What a country makes and needs, on its own page.</summary>
        public static async Task AddToNationAsync(Page page, ScreenKit kit, StateView state)
        {
            NationTradeView? trade = await kit.Game.GetNationTradeAsync(state.Id);
            if (trade == null) return;
            if (trade.Makes.Count > 0) page.Heading("What it sells to the world", kit.Go("Trade", "Open trade with other countries", "shipping"));
            foreach (TradePrice item in trade.Makes)
            {
                page.Add("makes " + item.Good, new RowItem
                {
                    Title = item.Name, Detail = "A " + item.Unit + " costs " + Words.Money(item.Price) + " there", Value = Words.Money(item.Landed), Note = "once it is here", NoteTone = Tone.Quiet, Tap = kit.Go("Buy", "Buy " + item.Name.ToLowerInvariant() + " in " + TradeCountry.NameIn(item.Country), "import:" + item.Good + ":" + item.CountryId),
                });
            }
            if (trade.Needs.Count > 0) page.Heading("What it must buy", kit.Term("customs"));
            foreach (TradePrice item in trade.Needs)
            {
                page.Add("needs " + item.Good, new RowItem
                {
                    Title = item.Name, Detail = "A " + item.Unit + " costs " + Words.Money(item.Home) + " at home", Value = Words.Money(item.Brings), Note = "what it brings", NoteTone = Tone.Quiet, Tap = kit.Go("Open", "Prices of " + item.Name.ToLowerInvariant() + " in other countries", "goodabroad:" + item.Good),
                });
            }
            if (trade.Needs.Count > 0) page.Text("customs", "It takes " + (trade.Customs == Fix.Zero ? "no customs" : Words.Percent(trade.Customs, "0.#") + " customs") + " on goods that come in. The prices here already count that and the trip.");
        }

        // ---- Buying there -----------------------------------------------------------------------------------

        /// <summary>A place is "import:motors:DEU".</summary>
        public async Task AddImportAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            string good = parts[0], country = parts.Length > 1 ? parts[1] : "";
            if (_about != about)
            {
                _about = about;
                _amount = _region = _way = "";
            }
            bool typed = FreightScreens.TryUnits(_amount, out long amount);
            ImportView? found = await _kit.Game.GetImportAsync(good, country, _region, _way, amount);
            if (found == null)
            {
                page.Title = "Buy in another country";
                page.Text("none", "This cannot be bought there.");
                return;
            }
            ImportView buy = found;
            string name = buy.Good.Name.ToLowerInvariant();
            page.Title = "Buy " + name;
            page.Subtitle = "In " + buy.Country;
            Money home = buy.Good.Price;
            page.Add("price", new HeroItem { Label = "A " + buy.Good.Unit + " costs there", Value = Words.Money(buy.Price), Change = Compared(buy.Price, home), ChangeTone = Tone.Quiet, Note = "Before customs and the trip" + (buy.Makes > 0 ? ". " + buy.Country + " sells it to the world" : "") });

            page.Heading("How much");
            FreightScreens.AddAmount(page, buy.Units, _amount, text => _amount = text);
            var choices = new List<(string Label, long Amount)>();
            foreach (int dollars in new[] { 10_000, 50_000, 250_000 })
            {
                long worth = Math.Min(buy.MostToBuy, (long)Math.Min(1e15m, dollars * 100_000m / Math.Max(1, buy.Price.Cents)));
                choices.Add((Words.Money(Money.FromUnits(dollars)), worth >= 1_000 ? worth / 1_000 * 1_000 : worth));
            }
            choices.Add(("Most today", buy.MostToBuy >= 1_000 ? buy.MostToBuy / 1_000 * 1_000 : buy.MostToBuy));
            FreightScreens.AddAmounts(page, choices, _amount, text => _amount = text);
            bool fits = typed && amount <= buy.MostToBuy;
            if (typed && !fits) page.Text("most", buy.MostToBuy == 0 ? "Nothing more can be bought and stored today." : "At most " + buy.MostToBuyWords + " can be bought and stored today.", Tone.Warning);

            page.Heading("Where to", _kit.Term("storage"));
            var regions = page.Add("regions", new ChipsItem());
            foreach (RegionPrice item in buy.Regions)
            {
                string target = item.Id;
                PageButton chip = PageButton.Do(item.Region, "Bring it to the " + item.Region, () => { _region = target; return ""; });
                chip.Selected = target == buy.RegionId;
                regions.Choices.Add(chip);
            }
            page.Heading("How", _kit.Term("freight_price"));
            foreach (ImportTrip trip in buy.Trips)
            {
                string target = trip.Id;
                page.Add("trip " + trip.Id, new RowItem
                {
                    Icon = trip.Late > 0 ? "alert" : trip.By == "plane" ? "plane" : trip.By == "ship" ? "ship" : "freight", Title = trip.Way, Detail = "Arrives " + trip.Arrives.Words + ", " + Words.Count(trip.Days, "day") + (trip.Late > 0 ? "\nPorts are full, " + Words.Count(trip.Late, "day") + " late" : ""), Value = typed ? Words.Money(trip.Cost) : "",
                    Chosen = target == buy.Trip.Id, Tap = PageButton.Do("Choose", "Bring it by " + trip.Way.ToLowerInvariant(), () => { _way = target; return ""; }),
                });
            }
            if (fits)
            {
                Money left = buy.Worth - buy.Cost;
                page.Heading("What it costs", _kit.Term("customs"));
                page.Add("figures", new FiguresItem().Add("Goods, with the dealer", Words.Money(buy.Goods), _kit.Term("dealers_fee")).Add("Customs", buy.Customs == Money.Zero ? "None" : Words.Money(buy.Customs) + " (" + Words.Percent(buy.Duty, "0.#") + ")", _kit.Term("customs"))
                    .Add("The trip", Words.Money(buy.Trip.Cost)).Add("Together", Words.Money(buy.Cost)).Add("Sells in the " + buy.Region + " for", Words.Money(buy.Worth)).Add(left < Money.Zero ? "You would lose" : "You would gain", Words.Money(Words.Size(left)), null, Words.ToneOf(left))
                    .Add("Storage", Words.Money(buy.RentPerMonth) + " a month", _kit.Term("storage")).Add("In your bank account", Words.Money(buy.Cash)));
                if (buy.Cost > buy.Cash) page.Text("cash", "You need " + Words.Money(buy.Cost - buy.Cash) + " more in your bank account.", Tone.Warning);
            }
            page.Text("note", "You pay everything today. The goods go into your store when they arrive, and prices can change until then.");
            string region = buy.RegionId, way = buy.Trip.Id;
            page.Footer.Add(new PageButton(fits ? "Buy for " + Words.Money(buy.Cost) : "Buy", "Buy " + (typed ? FreightWords.Of(buy.AmountWords, name) : name) + " in " + TradeCountry.NameIn(buy.Country) + " and bring it to the " + buy.Region + " by " + buy.Trip.Way.ToLowerInvariant(), async () =>
                FreightScreens.TryUnits(_amount, out long now) ? (await _kit.SubmitAsync(new BuyAbroad(good, region, country, way, now))).Message : FreightScreens.BadAmount, ButtonStyle.Main));
        }
    }
}
