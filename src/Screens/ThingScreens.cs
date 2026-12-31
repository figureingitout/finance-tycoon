using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Boats, cars, aircraft, watches, jewelry and art: who sells them, and what the player owns.</summary>
    internal sealed class ThingScreens
    {
        private readonly ScreenKit _kit;

        public ThingScreens(ScreenKit kit) { _kit = kit; }

        internal static string PhotoOf(ThingOffer offer) => "photo/thing-" + offer.Id;
        internal static string PhotoOf(DealerView dealer) => "photo/dealer-" + dealer.Id;

        /// <summary>One line for the profile.</summary>
        public static string Summary(ThingsView things) =>
            things.Mine.Count == 0 ? "Yachts, sports cars, jets, watches and paintings" : Words.Count(things.Mine.Count, "thing") + " worth " + Words.Money(things.Worth);

        // ---- All of them ------------------------------------------------------------------------------------

        public async Task AddThingsAsync(Page page)
        {
            page.Title = "Boats, cars and art";
            ThingsView things = await _kit.Game.GetThingsAsync();
            if (!things.Exist)
            {
                page.Text("none", "There are no fancy things in this world.");
                return;
            }
            page.Subtitle = Words.Money(things.Cash) + " in the bank";
            if (things.Mine.Count > 0)
            {
                page.Add("sums", new FiguresItem().Add("Yours are worth", Words.Money(things.Worth)).Add("Keeping them, a year", Words.Money(things.Keep)));
                page.Heading("Yours");
                foreach (OwnThingView own in things.Mine)
                    page.Add("own " + Text(own.Number), new RowItem { Title = own.Offer.Name, Detail = own.Offer.Kind + (own.GivenTo.Length > 0 ? ". A present for " + own.GivenTo : ""), Value = Words.Money(own.Worth), Tap = _kit.Go("Open", "Open " + own.Offer.Name, "thing:" + own.Offer.Id) });
            }
            page.Heading("Where to buy");
            foreach (DealerView dealer in things.Dealers)
            {
                page.Add("dealer " + dealer.Id, new ListingItem
                {
                    Photo = PhotoOf(dealer), IsTall = true, Tag = dealer.IsOwned ? "You own one" : "", Price = dealer.Name, Facts = dealer.Sells, Place = dealer.IsOwned ? "You pay what dealers pay, through " + dealer.OwnName : dealer.About,
                    Tap = _kit.Go("Open", "Shop at " + dealer.Name, "dealer:" + dealer.Id),
                });
            }
        }

        // ---- One dealer -------------------------------------------------------------------------------------

        public async Task AddDealerAsync(Page page, string about)
        {
            ThingsView things = await _kit.Game.GetThingsAsync();
            DealerView? dealer = things.FindDealer(about);
            if (dealer == null)
            {
                page.Title = "Not found";
                page.Text("gone", "There is no dealer by this name.");
                return;
            }
            page.Title = dealer.Name;
            page.Subtitle = dealer.Sells;
            page.Add("photo", new PhotoItem { Name = PhotoOf(dealer), Shows = dealer.Name + ", seen from outside" });
            page.Text("about", dealer.About);
            page.Heading("For sale");
            foreach (ThingOffer offer in things.Offers)
            {
                if (offer.Dealer != dealer) continue;
                page.Add("thing " + offer.Id, new ListingItem
                {
                    Photo = PhotoOf(offer), IsTall = true, Tag = things.Mine.Exists(own => own.Offer == offer) ? "Yours" : offer.OnlyOne ? "The only one" : "", Price = Words.Money(offer.OwnPrice), Facts = offer.Name + "\n" + offer.Kind, Place = offer.OwnPrice < offer.Price ? "Others pay " + Words.Money(offer.Price) : InShort(offer),
                    Tap = _kit.Go("Open", "Open " + offer.Name, "thing:" + offer.Id),
                });
            }
            if (dealer.Business.Length == 0) return;
            page.Heading("Be the dealer");
            if (dealer.IsOwned) page.Add("own", new RowItem { Title = dealer.OwnName, Detail = "Your own " + InSentence(dealer.BusinessName) + ". You pay for most things here what the maker asks of dealers.", Tap = _kit.Go("Open", "Open " + dealer.OwnName, "firm:" + Text(dealer.OwnFirm)) });
            else page.Add("start", new RowItem { Title = "Own a business like this", Detail = dealer.BusinessName + ". It earns money like any other business, and you pay less for most of what you buy here once it is open.", Tap = _kit.Go("Start one", "Start your own " + InSentence(dealer.BusinessName), "founding:" + dealer.Business) });
        }

        private static string InSentence(string name) => char.ToLowerInvariant(name[0]) + name.Substring(1);

        private static string InShort(ThingOffer offer) => offer.IsCollected ? "Collectors want it. May gain or lose value" : "Loses about " + Words.Percent(offer.LosesAYear, "0.#") + " of its value a year";

        // ---- One of them ------------------------------------------------------------------------------------

        public async Task AddThingAsync(Page page, string about)
        {
            ThingsView things = await _kit.Game.GetThingsAsync();
            ThingOffer? offer = things.Find(about);
            if (offer == null)
            {
                page.Title = "Not found";
                page.Text("gone", "There is nothing by this name for sale.");
                return;
            }
            page.Title = offer.Name;
            page.Subtitle = offer.Kind;
            page.Add("photo", new PhotoItem { Name = PhotoOf(offer), Shows = offer.Kind + ". " + offer.Name });
            page.Add("summary", new SummaryItem { Value = Words.Money(offer.Price), Side = offer.OnlyOne ? "The only one" : offer.IsCollected ? "" : "New", Place = offer.About }
                .Add(Words.Money(offer.Keep), "to keep, a year")
                .Add(offer.IsCollected ? Gain(offer.Growth) : "-" + Words.Percent(offer.LosesAYear, "0.#"), offer.IsCollected ? "a year, usually" : "value a year"));

            List<OwnThingView> mine = things.Mine.FindAll(own => own.Offer == offer);
            foreach (OwnThingView own in mine) AddOwn(page, things, own, mine.Count > 1);

            if (offer.OwnPrice < offer.Price) page.Text("dealer price", "Through " + offer.Dealer.OwnName + " you pay what the maker asks of dealers: " + Words.Money(offer.OwnPrice) + ". It cannot be sold on at once for a profit.");
            page.Heading("Good to know");
            page.Text("value", ValueWords(offer));
            string use = UseWords(offer);
            if (use.Length > 0) page.Text("use", use);
            if (offer.WhyNot.Length > 0)
            {
                if (mine.Count == 0) page.Text("why not", offer.WhyNot, Tone.Warning);
                return;
            }
            if (offer.OwnPrice > things.Cash) page.Text("cash", "You have " + Words.Money(things.Cash) + " in your bank account, so you need " + Words.Money(offer.OwnPrice - things.Cash) + " more.", Tone.Warning);
            page.Footer.Add(_kit.Risky("buy_thing", (mine.Count > 0 ? "Buy another for " : "Buy for ") + Words.Money(offer.OwnPrice), "Buy " + offer.Name + " for " + Words.Money(offer.OwnPrice), new BuyThing(offer.Id), ButtonStyle.Main));
        }

        private void AddOwn(Page page, ThingsView things, OwnThingView own, bool several)
        {
            ThingOffer offer = own.Offer;
            string key = Text(own.Number);
            page.Heading(several ? "Yours, number " + key : "Yours");
            page.Add("mine " + key, new FiguresItem().Add("Worth today", Words.Money(own.Worth)).Add("You paid", Words.Money(own.Paid)).Add("Yours since", own.Bought.Words));
            if (offer.HasWeeksOff)
            {
                bool can = things.Today >= things.NextWeekOff;
                page.Add("week " + key, new RowItem
                {
                    Title = "Take a week off", Detail = "You come back rested, and closer to your family. An employer does not pay for the week." + (can ? "" : " The next one can be from " + things.NextWeekOff.Words + "."),
                    Tap = can ? _kit.Act("Go", "Take a week off on " + offer.Name, new RestOnBoard(own.Number)) : null,
                });
            }
            if (offer.HasParties)
            {
                bool can = things.Today >= things.NextParty;
                page.Add("party " + key, new RowItem
                {
                    Title = "Give a party", Detail = "Everybody who matters comes, and your reputation grows." + (can ? "" : " The next one can be from " + things.NextParty.Words + "."), Value = Words.Money(offer.Party),
                    Tap = can ? _kit.Act("Invite", "Give a party on " + offer.Name + " for " + Words.Money(offer.Party), new ThrowParty(own.Number)) : null,
                });
            }
            if (own.GivenTo.Length > 0) page.Text("given " + key, "A present for " + own.GivenTo + ".");
            else if (offer.IsPresent && things.Spouse.Length > 0)
                page.Add("give " + key, new RowItem { Title = "Give it to " + things.Spouse, Detail = "It stays in the family, and brings you closer.", Tap = _kit.Act("Give", "Give " + offer.Name + " to " + things.Spouse, new GiveThing(own.Number)) });
            page.Add("sell " + key, new RowItem
            {
                Title = "Sell it", Detail = "To a dealer, who keeps " + Words.Percent(offer.SellingFee, "0") + "." + (own.GivenTo.Length > 0 ? " " + own.GivenTo + " would be hurt." : ""), Value = Words.Money(own.Sells),
                Tap = _kit.Risky("sell_thing", "Sell", "Sell " + offer.Name + " for " + Words.Money(own.Sells), new SellThing(own.Number)),
            });
        }

        private static string Gain(Fix growth) => (growth < Fix.Zero ? "-" : "+") + Words.Percent(growth < Fix.Zero ? -growth : growth, "0.#");

        private static string ValueWords(ThingOffer offer)
        {
            if (!offer.IsCollected) return "It loses " + Words.Percent(offer.LosesAtOnce, "0") + " of its value the moment it is yours, and about " + Words.Percent(offer.LosesAYear, "0.#") + " a year after that. You buy it for the joy of it.";
            return "In a usual year its price rises " + Words.Percent(offer.Growth, "0.#") + " more than other prices, but it can also fall." + (offer.FollowsEconomy ? " When the economy does well, buyers pay much more. In a recession they stay away." : "") + " A dealer keeps " + Words.Percent(offer.SellingFee, "0") + " when you sell.";
        }

        private static string UseWords(ThingOffer offer)
        {
            var all = new List<string>();
            if (offer.Miles > 0) all.Add("Your own aircraft takes you up to " + Words.Number(offer.Miles) + " miles away in an hour, at any time. A mile costs " + Words.Cents(offer.PerMile) + ".");
            if (offer.HasWeeksOff && offer.HasParties) all.Add("You can take a week off on it, or give a party.");
            else if (offer.HasParties) all.Add("You can give a party on it.");
            if (offer.IsPresent) all.Add("It makes a fine present for the person you are married to.");
            if (offer.Comfort > 0) all.Add("It makes everyday life a little better. Only your best one of each sort counts.");
            return string.Join(" ", all);
        }

        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
    }
}
