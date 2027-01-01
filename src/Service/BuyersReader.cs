using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    public enum LotOwnerKind
    {
        /// <summary>Somebody the game does not follow.</summary>
        Nobody = 0,
        You = 1,
        Person = 2,
        HedgeFund = 3,
    }

    /// <summary>Who owns, bought or sold a home or a building.</summary>
    public sealed class LotOwnerView
    {
        public LotOwnerKind Kind;

        /// <summary>The number of the private investor or the hedge fund, or -1 if they are gone.</summary>
        public int Number = -1;
        public string Name = "";

        /// <summary>What they are, such as "Saver" or "Bargain hunter".</summary>
        public string About = "";
    }

    /// <summary>What a private investor or a hedge fund paid for a home or a building, and what it is worth.</summary>
    public sealed class HeldLotView
    {
        public LotQuote Quote = new LotQuote();
        public GameDate Since;
        public Money Paid;
    }

    /// <summary>One sale of a home or a building.</summary>
    public sealed class LotSaleView
    {
        public int Lot;
        public string Address = "", Town = "", Kind = "";
        public GameDate Date;
        public Money Price;
        public LotOwnerView Buyer = new LotOwnerView(), Seller = new LotOwnerView();
    }

    /// <summary>How the people of one kind buy homes.</summary>
    public sealed class LotBuyersView
    {
        public string Name = "";
        public LotLook Looks;
        public bool IsFunds;

        /// <summary>How many homes and buildings they own in the city and in all, and how many of all have a sign.</summary>
        public int Here, Owned, Selling;
        public Money Worth;
    }

    /// <summary>Who buys and sells in a city.</summary>
    public sealed class CitySalesView
    {
        public int City;
        public string Name = "";
        public int Owned, Lots, Selling;

        /// <summary>The newest first.</summary>
        public List<LotSaleView> Sales { get; } = new List<LotSaleView>();
        public List<LotBuyersView> Buyers { get; } = new List<LotBuyersView>();
    }

    /// <summary>Reads who owns homes and buildings out of a world. Never changes it.</summary>
    internal static class BuyersReader
    {
        private static LotOwnerView Owner(GameWorld world, int who, int name)
        {
            if (who == HomeBuyers.You) return new LotOwnerView { Kind = LotOwnerKind.You, Name = "You" };
            if (HomeBuyers.IsPerson(who))
            {
                int person = HomeBuyers.PersonOf(who);
                bool same = world.Investors.NameOf(person) == name;
                return new LotOwnerView { Kind = LotOwnerKind.Person, Number = same ? person : -1, Name = world.InvestorName(name), About = same ? world.Investors.KindOf(person).Name : "" };
            }
            if (!HomeBuyers.IsFund(who)) return new LotOwnerView();
            HedgeFund fund = world.HedgeFunds.Funds[HomeBuyers.FundOf(who)];
            FundSettings style = world.HedgeFunds.StyleOf(fund);
            return new LotOwnerView { Kind = LotOwnerKind.HedgeFund, Number = fund.Round == name && fund.IsOpen ? fund.Number : -1, Name = fund.Round == name ? world.HedgeFunds.NameOf(fund) : style.Name, About = style.Kind };
        }

        /// <summary>Who owns a lot that nobody in the books has, if they are known by name.</summary>
        public static LotOwnerView? OwnerOf(GameWorld world, int lot) =>
            world.HasBuyers && world.Buyers.Find(lot) is OwnedLot owned ? Owner(world, owned.Who, HomeBuyers.IsPerson(owned.Who) ? world.Investors.NameOf(HomeBuyers.PersonOf(owned.Who)) : world.HedgeFunds.Funds[HomeBuyers.FundOf(owned.Who)].Round) : null;

        /// <summary>What a private investor or a hedge fund has, the most valuable first.</summary>
        public static void AddLots(GameWorld world, int who, List<HeldLotView> lots)
        {
            if (!world.HasBuyers) return;
            foreach (OwnedLot item in world.Buyers.LotsOf(who)) 
            {
                if (world.Estate.Find(item.Lot) != null) lots.Add(new HeldLotView { Quote = EstateReader.QuoteOf(world, item.Lot), Since = GameDate.FromDayNumber(item.Since), Paid = item.Paid });
            }
            lots.Sort((a, b) => a.Quote.Value != b.Quote.Value ? b.Quote.Value.CompareTo(a.Quote.Value) : a.Quote.Number.CompareTo(b.Quote.Number));
        }

        public static CitySalesView? City(GameWorld world, int city)
        {
            if (!world.HasBuyers || city < 0 || city >= world.Estate.Map.Cities.Count) return null;
            Estate estate = world.Estate;
            var view = new CitySalesView { City = city, Name = estate.Map.Cities[city].Name };
            for (int n = estate.Map.Cities[city].First; n < estate.Map.Cities[city].First + MapSettings.PerCity; n++) view.Lots += estate.Lots.In(n).Count;
            for (int i = world.Buyers.Deals.Count - 1; i >= 0; i--)
            {
                LotDeal deal = world.Buyers.Deals[i];
                if (estate.CityOf(deal.Lot) != city || !(estate.Find(deal.Lot) is Holding holding)) continue;
                view.Sales.Add(new LotSaleView
                {
                    Lot = deal.Lot, Address = world.AddressOf(holding), Town = estate.Map.Neighborhoods[LotMaker.PlaceOf(deal.Lot)].Name, Kind = estate.KindOf(holding)?.Name ?? "Empty land", Date = deal.Date, Price = deal.Price,
                    Buyer = Owner(world, deal.Buyer, deal.BuyerName), Seller = Owner(world, deal.Seller, deal.SellerName),
                });
            }
            var kinds = new Dictionary<InvestorStyle, LotBuyersView>();
            foreach (InvestorStyle kind in world.Settings.Investors!.Kinds)
            {
                if (kind.Lots != null) view.Buyers.Add(kinds[kind] = new LotBuyersView { Name = kind.Name, Looks = kind.Lots.Looks });
            }
            var funds = new LotBuyersView { Name = "Hedge funds", IsFunds = true };
            view.Buyers.Add(funds);
            foreach (OwnedLot item in world.Buyers.Owned)
            {
                LotBuyersView kind = HomeBuyers.IsFund(item.Who) ? funds : kinds[world.Investors.KindOf(HomeBuyers.PersonOf(item.Who))];
                bool here = estate.CityOf(item.Lot) == city;
                kind.Owned++;
                if (here) kind.Here++;
                if (item.Sign != 0) kind.Selling++;
                if (here) view.Owned++;
                if (here && item.Sign != 0) view.Selling++;
                if (estate.Find(item.Lot) is Holding holding) kind.Worth += estate.RoughValueOf(holding);
            }
            return view;
        }

        /// <summary>News of lots on the player's list that somebody known by name bought on one day.</summary>
        public static List<NewsItem> SoldOn(GameWorld world, GameDate day, IReadOnlyList<int> saved)
        {
            var news = new List<NewsItem>();
            if (!world.HasBuyers || saved.Count == 0) return news;
            for (int i = world.Buyers.Deals.Count - 1; i >= 0 && world.Buyers.Deals[i].Date >= day; i--)
            {
                LotDeal deal = world.Buyers.Deals[i];
                if (deal.Date != day || deal.Buyer == HomeBuyers.You || deal.Seller == HomeBuyers.You || !Contains(saved, deal.Lot) || !(world.Estate.Find(deal.Lot) is Holding holding)) continue;
                string buyer = Owner(world, deal.Buyer, deal.BuyerName).Name;
                news.Add(new NewsItem { Date = world.Today, Group = NewsGroup.You, Topic = NoticeTopic.Property, Company = deal.Lot.ToString(System.Globalization.CultureInfo.InvariantCulture), Text = world.AddressOf(holding) + " from your saved list was sold " + (buyer.Length == 0 ? "" : "to " + buyer + " ") + "for " + deal.Price + "." });
            }
            return news;
        }

        private static bool Contains(IReadOnlyList<int> all, int one)
        {
            foreach (int item in all) if (item == one) return true;
            return false;
        }
    }
}
