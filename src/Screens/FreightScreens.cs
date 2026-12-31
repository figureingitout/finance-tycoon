using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Routes and storage, goods that the player keeps, and orders of materials from other regions.</summary>
    internal sealed class FreightScreens
    {
        internal const string BadAmount = "Enter an amount such as 100.";
        private const int CountriesShown = 5;
        private readonly ScreenKit _kit;

        // What is being typed or picked, and for which screen.
        private string _about = "";
        private string _amount = "";
        private string _pick = "";
        private bool _send;
        private bool _abroad;

        /// <summary>Shows every country and not only the best few.</summary>
        private bool _all;
        private int _days = 30;

        public FreightScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _about = "";

        private bool IsNew(string about)
        {
            if (_about == about) return false;
            _about = about;
            _pick = "";
            return true;
        }

        // ---- Everything together ----------------------------------------------------------------------------

        public async Task AddFreightAsync(Page page)
        {
            page.Title = "Freight and storage";
            FreightView all = await _kit.Game.GetFreightAsync();
            if (!all.Exists)
            {
                page.Text("none", "This run has no goods.");
                return;
            }
            bool any = all.Kept.Count > 0 || all.Loads.Exists(load => load.Firm == 0);
            if (any)
            {
                Money gain = all.Worth - all.Cost;
                page.Add("worth", new HeroItem { Label = "Your goods would sell for", Value = Words.Money(all.Worth), Change = Gain(gain), ChangeTone = Words.ToneOf(gain), Note = "They cost " + Words.Money(all.Cost) + " so far, with trips and rent" });
            }
            else page.Text("about", "You can buy goods, keep them in rented storage and sell them later, or send them to a region that pays more. Rent, trips and dealers all cost money, so a price has to move well before it pays.", Tone.Normal);
            page.Actions("find", _kit.Go("Find goods to buy", "Open the list of goods", "market"), _kit.Sheet("How storage works", "How storage works", "term:storage", ButtonStyle.Quiet));

            if (all.HasTrade) page.Add("abroad", new RowItem { Icon = "world", Title = "Trade with other countries", Detail = "Buy goods there and ship them home, or sell yours there", Tap = _kit.Go("Open", "Open trade with other countries", "shipping") });
            if (all.Kept.Count > 0) page.Heading("In store");
            foreach (KeptView item in all.Kept)
            {
                Money gain = item.Worth - item.Cost;
                page.Add("kept " + item.Good + " " + item.RegionId, new RowItem
                {
                    Title = item.Name, Detail = item.Amount + " in the " + item.Region, Value = Words.Money(item.Worth), Note = Gain(gain), NoteTone = Words.ToneOf(gain), Tap = _kit.Go("Open", "Open your " + item.Name + " in the " + item.Region, "kept:" + item.Good + ":" + item.RegionId),
                });
            }
            if (all.Loads.Count > 0) page.Heading("On the way");
            foreach (LoadView load in all.Loads) AddLoad(page, _kit, load, all.Today);

            page.Heading("Storage", _kit.Term("storage"));
            foreach (StorageView room in all.Storage)
            {
                page.Add("storage " + room.Region, new RowItem
                {
                    Title = room.Region, Detail = room.Tons > 0 ? "You keep " + Words.Count(room.Tons, "ton") + ", rent so far " + Words.Money(room.Rent) : "A ton for a month", Value = Words.Money(room.Price), Note = Against(room.Rate), NoteTone = Tone.Quiet,
                });
            }
            if (all.KeeperName.Length > 0) page.Actions("keeper", _kit.Go(all.KeeperName + " owns most halls", "Open " + all.KeeperName, "company:" + all.Keeper, ButtonStyle.Quiet));

            string way = "";
            foreach (RouteView route in all.Routes)
            {
                if (route.Way != way) page.Heading(route.Way + " routes", _kit.Term("freight_price"));
                way = route.Way;
                page.Add("route " + route.Id, new RowItem
                {
                    Icon = route.Blocked > Fix.Zero ? "alert" : "", Title = route.From + " and " + route.To, Detail = Words.Count(route.Days, "day") + (route.Blocked > Fix.Zero ? " \u00B7 Loads are delayed" : " \u00B7 " + Words.Percent(route.Busy, "0") + " full"),
                    Value = Words.Percent(route.Rate, "0"), Note = "of the usual price", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open the " + route.Way.ToLowerInvariant() + " route between the " + route.From + " and the " + route.To, "route:" + route.Id),
                });
            }
        }

        private static string Gain(Money gain) => gain == Money.Zero ? "No gain or loss" : Words.Money(Words.Size(gain)) + (gain < Money.Zero ? " less than they cost" : " more than they cost");

        /// <summary>Such as "12% above usual".</summary>
        internal static string Against(Fix rate)
        {
            Fix away = rate - Fix.One;
            string size = Words.Percent(away < Fix.Zero ? -away : away, "0");
            return size == "0%" ? "Usual price" : size + (away < Fix.Zero ? " below usual" : " above usual");
        }

        public static void AddLoad(Page page, ScreenKit kit, LoadView load, GameDate today)
        {
            string arrives = load.Arrives <= today.AddDays(1) ? "Arrives tomorrow" : "Arrives " + load.Arrives.Words;
            page.Add("load " + (load.State >= 0 ? "abroad " : "") + load.Number, new RowItem
            {
                Icon = load.Late > 0 ? "alert" : load.By == "ship" ? "ship" : load.By == "plane" ? "plane" : "freight", Title = load.Name + " to " + (load.IsExport ? "" : "the ") + load.To,
                Detail = load.Amount + " by " + load.Way.ToLowerInvariant() + " from " + (load.State >= 0 && !load.IsExport ? "" : "the ") + load.From + (load.FirmName.Length > 0 ? "\nFor " + load.FirmName : "") + (load.CarriedBy.Length > 0 ? "\nCarried by your " + load.CarriedBy : "") + "\n" + arrives + (load.Late > 0 ? ", " + Words.Count(load.Late, "day") + " late" : ""),
                Meter = (double)load.Progress.ToDecimal(), Tap = load.State >= 0 ? kit.Go("Open", "Follow it on the map of the world", "shipping") : kit.Go("Open", "Open the route it is on", "route:" + load.Route),
            });
        }

        public async Task AddRouteAsync(Page page, string id)
        {
            RouteView? found = await _kit.Game.GetRouteAsync(id);
            if (found == null)
            {
                page.Title = "Route";
                page.Text("none", "There is no such route.");
                return;
            }
            RouteView route = found;
            page.Title = route.From + " and " + route.To;
            page.Subtitle = "By " + route.Way.ToLowerInvariant() + ", both ways";
            if (route.Blocked > Fix.Zero)
                page.Add("trouble", new CardItem { Kind = CardKind.Alert, Title = route.Trouble, Detail = Words.Percent(route.Blocked, "0") + " of its room cannot be used until about " + route.BlockedUntil.Words + ". Loads take longer until then, and goods can get dear where they are missing." });
            page.Add("price", new HeroItem { Label = "Price of freight", Value = Words.Percent(route.Rate, "0"), Change = Against(route.Rate), ChangeTone = Tone.Quiet, Note = "100% is the usual price" });
            if (route.Weeks.Count > 1) page.Add("chart", new ChartItem { Draw = (width, height, text) => ChartScreens.Freight(route.Weeks, route.PricedOn, width, height, text) });
            page.Add("figures", new FiguresItem().Add("Trip", Words.Count(route.Days, "day") + (route.Days > route.NormalDays ? ", usually " + route.NormalDays : "")).Add("Full", Words.Percent(route.Busy, "0") + ", usually " + Words.Percent(route.NormalBusy, "0"), _kit.Term("freight_price"))
                .Add("Loads on it now", Words.Number(route.Loads)).Add("Their weight", Words.Count(route.Tons, "ton")));
            if (route.CarrierName.Length > 0)
            {
                page.Heading("Who carries most of it");
                page.Add("carrier", new RowItem { Title = route.CarrierName, Detail = "A listed company. It earns more when freight is dear.", Tap = _kit.Go("Open", "Open " + route.CarrierName, "company:" + route.Carrier) });
            }
            if (route.Goods.Count == 0) return;
            page.Heading("What it carries now");
            foreach (GoodLink good in route.Goods)
                page.Add("good " + good.Id, new RowItem { Title = good.Name, Detail = Words.Percent(good.Share, "0") + " of the weight", Meter = Math.Min(1, (double)good.Share.ToDecimal()), Tap = _kit.Go("Open", "Open " + good.Name, "good:" + good.Id) });
        }

        // ---- Goods to keep ----------------------------------------------------------------------------------

        /// <summary>Reads an amount of units into thousandths.</summary>
        internal static bool TryUnits(string text, out long amount)
        {
            bool good = decimal.TryParse(text.Replace(",", "").Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal typed) && typed > 0 && typed <= 1_000_000_000_000m;
            amount = good ? (long)(typed * 1_000) : 0;
            return amount > 0;
        }

        private static string Typed(long amount) => (amount / 1_000m).ToString("0.###", CultureInfo.InvariantCulture);

        private void AddAmount(Page page, string units) => AddAmount(page, units, _amount, text => _amount = text);
        private void AddAmounts(Page page, IEnumerable<(string Label, long Amount)> choices) => AddAmounts(page, choices, _amount, text => _amount = text);

        internal static void AddAmount(Page page, string units, string now, Action<string> set) =>
            page.Add("amount", new FieldItem { Label = "Amount in " + units, Value = now, Hint = "0", Numeric = true, MostLetters = 14, Typed = set, Refreshes = true });

        internal static void AddAmounts(Page page, IEnumerable<(string Label, long Amount)> choices, string now, Action<string> set)
        {
            var chips = page.Add("amounts", new ChipsItem());
            foreach ((string label, long amount) in choices)
            {
                if (amount <= 0) continue;
                string typed = Typed(amount);
                if (chips.Choices.Exists(other => other.Label == label)) continue;
                PageButton chip = PageButton.Do(label, "Choose " + label, () => { set(typed); return ""; });
                chip.Selected = now == typed;
                chips.Choices.Add(chip);
            }
        }

        /// <summary>Buying goods to keep. A place is "keep:lumber".</summary>
        public async Task AddKeepAsync(Page page, string good)
        {
            FreightView all = await _kit.Game.GetFreightAsync();
            if (IsNew("keep:" + good)) _amount = "";
            GoodView? about = await _kit.Game.GetGoodAsync(good);
            if (!all.Exists || about == null || !about.Quote.CanKeep)
            {
                page.Title = "Buy goods to keep";
                page.Text("none", about == null ? "There is no such good." : about.Quote.Name + " cannot be kept.");
                return;
            }
            string region = _pick;
            if (about.Regions.Find(item => item.Id == region) == null)
            {
                RegionPrice best = about.Regions[0];
                foreach (RegionPrice item in about.Regions) if (item.Price < best.Price) best = item;
                region = best.Id;
            }
            bool typed = TryUnits(_amount, out long amount);
            KeepView keep = (await _kit.Game.GetKeepAsync(good, region, amount))!;
            page.Title = "Buy " + keep.Good.Name.ToLowerInvariant();
            page.Subtitle = "To keep in storage";
            page.Heading("Where", _kit.Term("storage"));
            foreach (RegionPrice item in keep.Regions)
            {
                string target = item.Id;
                page.Add("region " + item.Id, new RowItem { Title = item.Region, Detail = "A " + keep.Good.Unit, Value = Words.Money(item.Price), Chosen = target == region, Tap = PageButton.Do("Choose", "Buy in the " + item.Region, () => { _pick = target; return ""; }) });
            }
            page.Heading("How much");
            AddAmount(page, keep.Units);
            var choices = new List<(string Label, long Amount)>();
            foreach (int dollars in new[] { 1_000, 10_000, 100_000 })
            {
                long worth = Math.Min(keep.MostToBuy, (long)Math.Min(1e15m, dollars * 100_000m / Math.Max(1, keep.Price.Cents)));
                choices.Add((Words.Money(Money.FromUnits(dollars)), worth >= 1_000 ? worth / 1_000 * 1_000 : worth));
            }
            choices.Add(("Most today", keep.MostToBuy >= 1_000 ? keep.MostToBuy / 1_000 * 1_000 : keep.MostToBuy));
            AddAmounts(page, choices);
            bool fits = typed && amount <= keep.MostToBuy;
            if (typed && !fits) page.Text("most", keep.MostToBuy == 0 ? "Nothing more can be bought there today." : "At most " + keep.MostToBuyWords + " can be bought there today.", Tone.Warning);
            if (fits)
                page.Add("figures", new FiguresItem().Add("You pay", Words.Money(keep.Cost), _kit.Term("dealers_fee")).Add("Rent", Words.Money(keep.RentPerMonth) + " a month", _kit.Term("storage"))
                    .Add("Goes bad", keep.Spoils <= Fix.Zero ? "No" : Words.Percent(keep.Spoils, "0.#") + " a year", _kit.Term("spoils")).Add("In your bank account", Words.Money(keep.Cash)));
            if (fits && keep.Cost > keep.Cash) page.Text("cash", "You need " + Words.Money(keep.Cost - keep.Cash) + " more in your bank account.", Tone.Warning);
            page.Text("note", "The price you pay includes the dealer's fee, and large amounts cost more. It only pays if the price rises by more than that, the fee when you sell, and the rent.");
            if (keep.Kept > 0) page.Actions("have", _kit.Go("You have " + keep.KeptWords + " here", "Open what you have here", "kept:" + good + ":" + region, ButtonStyle.Quiet));
            page.Footer.Add(new PageButton(fits ? "Buy for " + Words.Money(keep.Cost) : "Buy", "Buy " + (typed ? FreightWords.Of(keep.AmountWords, keep.Good.Name.ToLowerInvariant()) : keep.Good.Name.ToLowerInvariant()) + " in the " + keep.Region, async () =>
                TryUnits(_amount, out long now) ? (await _kit.SubmitAsync(new BuyGoods(good, region, now))).Message : BadAmount, ButtonStyle.Main));
        }

        /// <summary>Something in store: sell it or send it on. A place is "kept:lumber:north".</summary>
        public async Task AddKeptAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            string good = parts[0], region = parts.Length > 1 ? parts[1] : "";
            KeepView? first = await _kit.Game.GetKeepAsync(good, region, 0);
            if (first == null || first.Kept == 0)
            {
                page.Title = first == null ? "Storage" : first.Good.Name;
                page.Text("none", first == null ? "There is no such storage." : "You have none of it in the " + first.Region + ".");
                page.Actions("all", _kit.Go("Freight and storage", "Open freight and storage", "freight"));
                return;
            }
            if (IsNew("kept:" + about))
            {
                _amount = Typed(first.Kept);
                _send = _abroad = _all = false;
            }
            bool typed = TryUnits(_amount, out long amount), has = typed && amount <= first.Kept;
            KeepView keep = (await _kit.Game.GetKeepAsync(good, region, amount))!;
            page.Title = keep.Good.Name;
            page.Subtitle = "In store in the " + keep.Region;
            Money gain = keep.KeptWorth - keep.KeptCost;
            page.Add("worth", new HeroItem { Label = "It would sell for", Value = Words.Money(keep.KeptWorth), Change = Gain(gain), ChangeTone = Words.ToneOf(gain), Note = "After the dealer's fee", Tap = _kit.Go("Prices", "Open " + keep.Good.Name, "good:" + good) });
            page.Add("figures", new FiguresItem().Add("You have", keep.KeptWords).Add("A " + keep.Good.Unit + " sells for", Words.Money(keep.Price)).Add("It cost", Words.Money(keep.KeptCost)).Add("Rent", Words.Money(keep.KeptRent) + " a month", _kit.Term("storage")));

            var mode = page.Add("mode", new ChipsItem());
            var modes = new List<(string Label, bool Send, bool Abroad)> { ("Sell here", false, false), ("Send to another region", true, false) };
            if (keep.SendsAbroad.Count > 0 || _abroad) modes.Add(("Sell in another country", true, true));
            foreach ((string label, bool send, bool abroad) in modes)
            {
                PageButton chip = PageButton.Do(label, label, () => { (_send, _abroad) = (send, abroad); return ""; });
                chip.Selected = _send == send && _abroad == abroad;
                mode.Choices.Add(chip);
            }
            AddAmount(page, keep.Units);
            AddAmounts(page, new[] { ("A quarter", keep.Kept / 4), ("Half", keep.Kept / 2), ("All", keep.Kept) });
            if (typed && !has) page.Text("too-much", "You have " + keep.KeptWords + " there.", Tone.Warning);

            if (!_send)
            {
                bool sells = has && amount <= keep.MostToSell;
                if (has && !sells) page.Text("most", keep.MostToSell == 0 ? "Buyers there have had enough for today." : "Buyers there take at most " + keep.MostToSellWords + " more today.", Tone.Warning);
                if (sells) page.Text("gain", "You would get " + Words.Money(keep.Sale) + " after the dealer's fee: " + (keep.SaleGain == Money.Zero ? "no gain or loss." : "a " + (keep.SaleGain < Money.Zero ? "loss" : "gain") + " of " + Words.Money(Words.Size(keep.SaleGain)) + "."), Tone.Normal);
                page.Footer.Add(new PageButton(sells ? "Sell for " + Words.Money(keep.Sale) : "Sell", "Sell " + (typed ? FreightWords.Of(keep.AmountWords, keep.Good.Name.ToLowerInvariant()) : keep.Good.Name.ToLowerInvariant()), async () =>
                    TryUnits(_amount, out long now) ? (await _kit.SubmitAsync(new SellGoods(good, region, now))).Message : BadAmount, ButtonStyle.Main));
                return;
            }
            if (!has) return;
            page.Heading("Ways to send it", _kit.Term("freight_price"));
            List<SendOffer> offers = _abroad ? keep.SendsAbroad : keep.Sends;
            SendOffer? chosen = offers.Find(offer => Key(offer) == _pick);
            if (chosen == null)
            {
                foreach (SendOffer offer in offers) if (offer.Fits && (chosen == null || offer.WorthThere - offer.Cost > chosen.WorthThere - chosen.Cost)) chosen = offer;
            }
            var sends = new List<SendOffer>(offers);
            sends.Sort((a, b) =>
            {
                Money left = a.WorthThere - a.Cost, right = b.WorthThere - b.Cost;
                return a.Fits != b.Fits ? (a.Fits ? -1 : 1) : left != right ? right.CompareTo(left) : string.CompareOrdinal(Key(a), Key(b));
            });
            int shown = 0;
            foreach (SendOffer offer in sends)
            {
                if (_abroad && !_all && shown++ >= CountriesShown && offer != chosen) continue;
                string key = Key(offer);
                page.Add("send " + key, new RowItem
                {
                    Icon = offer.IsBlocked ? "alert" : "", Title = offer.To + ", by " + offer.Way.ToLowerInvariant(), Value = Words.Money(offer.Cost), Chosen = chosen != null && key == Key(chosen),
                    Detail = "Arrives " + offer.Arrives.Words + ", " + Words.Count(offer.Days, "day") + "\nWould sell there for " + Words.Money(offer.WorthThere) + " today" + (offer.IsAbroad ? ", after customs" : "") + (offer.Fits ? "" : offer.IsAbroad ? "\nBuyers there do not take that much" : "\nToo much for this route today"),
                    Tap = PageButton.Do("Choose", "Send to " + (offer.IsAbroad ? "" : "the ") + offer.To + " by " + offer.Way.ToLowerInvariant(), () => { _pick = key; return ""; }),
                });
            }
            AddAll(page, sends.Count);
            if (chosen == null) return;
            string to = chosen.ToId, way = chosen.WayId;
            bool there = chosen.IsAbroad;
            page.Text("compare", (keep.Sale > Money.Zero ? "Selling it here brings " + Words.Money(keep.Sale) + ". " : "") + (there ? "There it is sold on the day it arrives, at the price of that day." : "Prices can change while it is on the way."));
            page.Footer.Add(new PageButton("Send for " + Words.Money(chosen.Cost), "Send " + keep.AmountWords + " to " + (there ? "" : "the ") + chosen.To + " by " + chosen.Way.ToLowerInvariant() + " for " + Words.Money(chosen.Cost), async () =>
                TryUnits(_amount, out long now) ? (await _kit.SubmitAsync(there ? new SendAbroad(good, region, to, way, now) : (Command)new SendGoods(good, region, to, way, now))).Message : BadAmount, ButtonStyle.Main));
        }

        /// <summary>The button that shows all countries, where only the best few are listed.</summary>
        private void AddAll(Page page, int count)
        {
            if (_abroad && !_all && count > CountriesShown) page.Actions("all", PageButton.Do("All " + count + " countries", "Show all countries", () => { _all = true; return ""; }, ButtonStyle.Quiet));
        }

        private static string Key(SendOffer offer) => offer.WayId + " " + offer.ToId;

        // ---- Materials from another region ------------------------------------------------------------------

        /// <summary>A place is "firmorder:12:lumber".</summary>
        public async Task AddOrderAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            string good = parts.Length > 1 ? parts[1] : "";
            if (IsNew("firmorder:" + about))
            {
                _days = 30;
                _abroad = _all = false;
            }
            FirmOrderView? order = int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int firm) ? await _kit.Game.GetFirmOrderAsync(firm, good, _days) : null;
            if (order == null)
            {
                page.Title = "Order materials";
                page.Text("none", "Your business does not need this.");
                return;
            }
            page.Title = order.Name;
            page.Subtitle = "For " + order.FirmName;
            page.Text("about", "The same material can be cheaper elsewhere, even with the trip. The business pays now, and the load arrives later.");
            var days = page.Add("days", new ChipsItem());
            foreach (int count in new[] { 15, 30, 60, 90 })
            {
                PageButton chip = PageButton.Do(count + " days", "Enough for " + count + " days", () => { _days = count; return ""; });
                chip.Selected = _days == count;
                days.Choices.Add(chip);
            }
            page.Add("here", new FiguresItem().Add("Amount", order.Amount).Add("In the " + order.Region, Words.Money(order.CostHere)).Add("A " + order.Unit + " here", Words.Money(order.UnitCostHere)).Add("In its bank account", Words.Money(order.Cash)));
            page.Heading("From somewhere else", _kit.Term("freight_price"));
            if (order.Offers.Exists(offer => offer.IsAbroad))
            {
                var where = page.Add("where", new ChipsItem());
                foreach ((string label, bool abroad) in new[] { ("Other regions", false), ("Other countries", true) })
                {
                    PageButton chip = PageButton.Do(label, "Order from " + label.ToLowerInvariant(), () => { _abroad = abroad; return ""; });
                    chip.Selected = _abroad == abroad;
                    where.Choices.Add(chip);
                }
            }
            List<OrderOffer> offers = order.Offers.FindAll(offer => offer.IsAbroad == _abroad);
            OrderOffer? chosen = offers.Find(offer => Key(offer) == _pick) ?? offers.Find(offer => offer.Fits);
            int shown = 0;
            foreach (OrderOffer offer in offers)
            {
                if (_abroad && !_all && shown++ >= CountriesShown && offer != chosen) continue;
                string key = Key(offer);
                Money less = order.CostHere - offer.Cost;
                page.Add("offer " + key, new RowItem
                {
                    Icon = offer.IsBlocked ? "alert" : "", Title = offer.From + ", by " + offer.Way.ToLowerInvariant(), Value = Words.Money(offer.Cost), Note = less == Money.Zero ? "Same as here" : Words.Money(Words.Size(less)) + (less > Money.Zero ? " less" : " more"),
                    NoteTone = Tone.Quiet, Chosen = chosen != null && key == Key(chosen), Detail = "Arrives " + offer.Arrives.Words + ", " + Words.Count(offer.Days, "day") + "\nThe trip is " + Words.Money(offer.Trip) + " of it" + (offer.Customs > Money.Zero ? ", customs " + Words.Money(offer.Customs) : "") + (offer.Fits ? "" : offer.IsAbroad ? "\nSellers there do not have that much" : "\nToo much for this route today"),
                    Tap = PageButton.Do("Choose", "Order from " + (offer.IsAbroad ? "" : "the ") + offer.From + " by " + offer.Way.ToLowerInvariant(), () => { _pick = key; return ""; }),
                });
            }
            AddAll(page, offers.Count);
            if (chosen == null)
            {
                page.Text("none", offers.Count == 0 ? "It cannot be sent from another region." : _abroad ? "No country has this much for sale today." : "Every route is too full for this much today.");
                return;
            }
            string from = chosen.FromId, way = chosen.WayId;
            int wanted = _days;
            page.Footer.Add(_kit.Act("Order for " + Words.Money(chosen.Cost), "Order " + order.Amount + " from " + (chosen.IsAbroad ? "" : "the ") + chosen.From + " by " + chosen.Way.ToLowerInvariant() + " for " + Words.Money(chosen.Cost), new OrderMaterials(firm, good, from, way, wanted), ButtonStyle.Main));
        }

        private static string Key(OrderOffer offer) => offer.WayId + " " + offer.FromId;
    }
}
