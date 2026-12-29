using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>A price the player wants to hear about.</summary>
    public sealed class PriceAlertView
    {
        public int Number;

        /// <summary>What it is about, such as "peach", or "good:steel" for a good.</summary>
        public string About = "";
        public string Name = "";

        /// <summary>In ten-thousandths of a dollar, like every price on the exchange.</summary>
        public long Price;
        public long Now;

        /// <summary>True if it waits for the price to rise that far, false if it waits for a fall.</summary>
        public bool Rises;

        /// <summary>For coins: prices are for ten to this power of coins.</summary>
        public int Power;
        public bool IsCoin;
    }

    /// <summary>
    /// The prices the player wants to hear about. They belong to the player's notes and not to the simulation, so they
    /// can never change how a game goes. Each one speaks once and is then gone.
    /// </summary>
    internal sealed class PriceAlerts
    {
        public const int Most = 30;
        public const long HighestPrice = 100_000_000_000;
        private const string Goods = "good:";

        private sealed class Alert
        {
            public int Number;
            public string About = "";
            public long Price;
            public bool Rises;

            /// <summary>The last day of the bond or future, as its day number, because the next one takes over its place. 0 for everything else.</summary>
            public long Ends;

            internal static Alert Sync(StateSync s, Alert alert)
            {
                alert ??= new Alert();
                alert.Number = s.Value("number", alert.Number);
                alert.About = s.Value("about", alert.About);
                alert.Price = s.Value("price", alert.Price);
                alert.Rises = s.Value("rises", alert.Rises);
                alert.Ends = s.Value("ends", alert.Ends);
                return alert;
            }
        }

        private readonly List<Alert> _alerts = new List<Alert>();
        private int _last;

        /// <summary>Asks to be told once when the price gets there.</summary>
        /// <returns>What to tell the player, and whether it was set.</returns>
        public (bool Set, string Message) Add(GameWorld world, string about, long price)
        {
            long now = PriceOf(world, about, out string name, out long ends);
            if (now <= 0) return (false, "This has no price any more.");
            if (price <= 0 || price > HighestPrice) return (false, "Enter a price such as 12.50.");
            if (price == now) return (false, "That is the price now. Pick one above or below it.");
            if (_alerts.Exists(item => item.About == about && item.Price == price)) return (false, "You already have an alert at that price.");
            if (_alerts.Count >= Most) return (false, "You have " + Most + " price alerts, which is the most. Delete one first.");
            var alert = new Alert { Number = ++_last, About = about, Price = price, Rises = price > now, Ends = ends };
            _alerts.Add(alert);
            return (true, "You will hear when " + name + (alert.Rises ? " rises to " : " falls to ") + Dollars(world, about, price) + ".");
        }

        public bool Remove(int number) => _alerts.RemoveAll(item => item.Number == number) > 0;

        public List<PriceAlertView> Read(GameWorld world)
        {
            var found = new List<PriceAlertView>();
            foreach (Alert alert in _alerts)
            {
                long now = PriceOf(world, alert.About, out string name, out _);
                found.Add(new PriceAlertView { Number = alert.Number, About = alert.About, Name = name, Price = alert.Price, Now = now, Rises = alert.Rises, Power = PowerOf(world, alert.About), IsCoin = world.HasCoins && world.Coins.Find(alert.About) != null });
            }
            return found;
        }

        /// <summary>Call after every hour. Prices are looked at once an hour, when the hour is over.</summary>
        /// <returns>News about every alert that is finished.</returns>
        public List<NewsItem> Look(GameWorld world)
        {
            var news = new List<NewsItem>();
            if (world.HasMarket)
            {
                foreach ((int listing, int parts, bool merged) in world.Exchange.Resized) Resize(world.IdOf(listing), parts, merged);
                world.Exchange.Resized.Clear();
            }
            for (int i = 0; i < _alerts.Count; i++)
            {
                Alert alert = _alerts[i];
                long now = PriceOf(world, alert.About, out string name, out long ends);
                string text;
                if (now <= 0 || ends != alert.Ends) text = (now > 0 ? "What you watched has ended, and " + name + " takes its place" : (name.Length > 0 ? name : "Something you watched") + " has left the exchange") + ". Your price alert at " + Dollars(world, alert.About, alert.Price) + " is gone.";
                else if (alert.Rises ? now >= alert.Price : now <= alert.Price) text = name + (alert.Rises ? " rose to " : " fell to ") + Dollars(world, alert.About, now) + ". You wanted to hear at " + Dollars(world, alert.About, alert.Price) + ".";
                else continue;
                news.Add(new NewsItem { Date = world.Today, Group = NewsGroup.You, Topic = NoticeTopic.PriceAlert, Company = alert.About, Text = text });
                _alerts.RemoveAt(i--);
            }
            return news;
        }

        /// <summary>One share became several, or several became one, so the price to wait for changes with it.</summary>
        private void Resize(string about, int parts, bool merged)
        {
            foreach (Alert alert in _alerts)
            {
                if (alert.About == about) alert.Price = merged ? Math.Min(HighestPrice, alert.Price * parts) : Math.Max(1, alert.Price / parts);
            }
        }

        /// <returns>The price now, or 0 if it is not traded any more.</returns>
        private static long PriceOf(GameWorld world, string about, out string name, out long ends)
        {
            name = "";
            ends = 0;
            if (about.StartsWith(Goods, StringComparison.Ordinal))
            {
                int good = world.HasGoods ? world.Goods.Settings.Find(about.Substring(Goods.Length)) : -1;
                if (good < 0) return 0;
                name = world.Goods.Settings.Goods[good].Name;
                return Math.Min(HighestPrice, world.Goods.AveragePrice(good).Cents * 100);
            }
            int listing = world.HasMarket ? world.FindListing(about) : -1;
            if (listing < 0)
            {
                name = !world.HasMarket ? "" : world.Companies.FindGone(about)?.Settings.Name ?? (world.HasCoins ? world.Coins.Find(about)?.Settings.Name : null) ?? "";
                return 0;
            }
            name = world.NameOf(listing);
            if (!world.IsListed(listing)) return 0;
            if (world.HasAssets) foreach (Sim.Assets.Bond bond in world.Assets.Bonds) if (bond.Listing == listing) ends = bond.Matures.DayNumber;
            if (world.HasContracts && world.Contracts.At(listing) is Contract { HasEnd: true } contract) ends = contract.Ends.DayNumber;
            return world.Exchange.Listings[listing].Last;
        }

        private static int PowerOf(GameWorld world, string about) => world.HasCoins && world.Coins.Find(about) is Sim.Coins.Coin coin ? coin.UnitPower : 0;

        private static string Dollars(GameWorld world, string about, long price) => world.HasCoins && world.Coins.Find(about) is Sim.Coins.Coin coin ? Sim.Coins.CoinEngine.PriceWords(price, coin.UnitPower) : "$" + (price / 10_000m).ToString("N2", CultureInfo.InvariantCulture);

        public void Sync(StateSync s)
        {
            _last = s.Value("last", _last);
            s.List("list", _alerts, Alert.Sync);
        }
    }
}
