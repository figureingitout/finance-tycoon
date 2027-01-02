using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>A boat, car or other fancy thing the player owns.</summary>
    public sealed class OwnThingView
    {
        public int Number;
        public ThingOffer Offer = null!;
        public GameDate Bought;
        public Money Paid;
        public Money Worth;

        /// <summary>What a dealer would pay today.</summary>
        public Money Sells;

        /// <summary>The name of whoever got it as a present, or empty.</summary>
        public string GivenTo = "";
    }

    /// <summary>One fancy thing that money can buy, with today's prices.</summary>
    public sealed class ThingOffer
    {
        public string Id = "";
        public ThingGroup Group;
        public string Name = "";
        public string Kind = "";
        public string About = "";
        public Money Price;

        /// <summary>What it costs at the player's own dealer, or the same as the price.</summary>
        public Money OwnPrice;

        /// <summary>Who sells it.</summary>
        public DealerView Dealer = null!;

        /// <summary>What it costs to keep for a year.</summary>
        public Money Keep;

        /// <summary>True for what collectors want, whose price goes its own way.</summary>
        public bool IsCollected;
        public bool FollowsEconomy;
        public bool OnlyOne;

        /// <summary>What a buyer loses at once, and in a usual year after that, or gains in a usual year beyond inflation.</summary>
        public Fix LosesAtOnce, LosesAYear, Growth;
        public Fix SellingFee;
        public int Comfort;
        public bool HasWeeksOff;
        public bool HasParties;
        public Money Party;
        public bool IsPresent;

        /// <summary>For aircraft: how far it flies, and what a mile costs today.</summary>
        public int Miles;
        public Money PerMile;

        /// <summary>Why nobody can buy it now, or empty.</summary>
        public string WhyNot = "";
    }

    /// <summary>A place that sells fancy things, and the business of that kind that the player owns.</summary>
    public sealed class DealerView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public string Sells = "";

        /// <summary>The kind of business to start to become one, and what people call it, or empty.</summary>
        public string Business = "", BusinessName = "";

        /// <summary>The player's own open business of this kind, or 0 and empty.</summary>
        public int OwnFirm;
        public string OwnName = "";
        public bool IsOwned => OwnFirm > 0;

        /// <summary>The number of the lot where its building stands in the city the player lives in, or -1.</summary>
        public int Lot = -1;
    }

    public sealed class ThingsView
    {
        /// <summary>False in a world without them.</summary>
        public bool Exist;
        public Money Cash;
        public List<DealerView> Dealers { get; } = new List<DealerView>();
        public List<ThingOffer> Offers { get; } = new List<ThingOffer>();

        /// <summary>What the player owns, the newest first.</summary>
        public List<OwnThingView> Mine { get; } = new List<OwnThingView>();
        public Money Worth;

        /// <summary>What all of it costs to keep for a year.</summary>
        public Money Keep;
        public GameDate Today;

        /// <summary>The first day for the next week off, and for the next party.</summary>
        public GameDate NextWeekOff, NextParty;

        /// <summary>The person the player is married to, or empty.</summary>
        public string Spouse = "";

        public DealerView? FindDealer(string id) => Dealers.Find(dealer => dealer.Id == id);
        public ThingOffer? Find(string id) => Offers.Find(offer => offer.Id == id);
    }

    /// <summary>Reads the fancy things out of a world. Never changes it.</summary>
    internal static class ThingReader
    {
        public static ThingsView All(GameWorld world)
        {
            var view = new ThingsView { Exist = world.HasThings, Today = world.Today };
            if (!world.HasThings) return view;
            ActorId player = world.PlayerPerson.Actor;
            view.Cash = world.GetAccount(world.PlayerPerson.Cash).Balance;
            view.NextWeekOff = world.NextWeekOff;
            view.NextParty = world.NextParty;
            Relative? partner = world.HasFamilies ? world.FamilyOf(player).Partner : null;
            if (partner != null && partner.Tie == FamilyTie.Married) view.Spouse = partner.Name;
            foreach (DealerKind dealer in world.Settings.Things!.Dealers)
            {
                FirmKind? business = world.HasFirms ? world.Firms.Settings.Find(dealer.Business) : null;
                Firm? own = world.OwnDealer(world.PlayerPerson, dealer.Business);
                view.Dealers.Add(new DealerView { Id = dealer.Id, Name = dealer.Name, About = dealer.About, Sells = dealer.Sells, Business = business?.Id ?? "", BusinessName = business?.Name ?? "", OwnFirm = own?.Number ?? 0, OwnName = own?.Name ?? "", Lot = GroundReader.DealerIn(world, world.PlayerPerson.City, dealer.Id) });
            }
            foreach (ThingKind kind in world.Settings.Things.Kinds)
            {
                view.Offers.Add(new ThingOffer
                {
                    Id = kind.Id, Group = kind.Group, Name = kind.Name, Kind = kind.Kind, About = kind.About, Price = world.PriceOf(kind), OwnPrice = world.PriceFor(world.PlayerPerson, kind), Dealer = view.FindDealer(world.Settings.Things.DealerOf(kind)!.Id)!, Keep = world.KeepingCosts(kind) * Fix.FromInt(12), IsCollected = kind.IsCollected, FollowsEconomy = kind.Follows > Fix.One, OnlyOne = kind.OnlyOne,
                    LosesAtOnce = kind.LosesAtOnce, LosesAYear = kind.LosesAYear, Growth = kind.Growth, SellingFee = kind.SellingFee, Comfort = kind.Comfort, HasWeeksOff = kind.Rest > 0, HasParties = kind.Party > Money.Zero, Party = world.PartyCost(kind), IsPresent = kind.Present > 0,
                    Miles = kind.Miles, PerMile = world.MileCost(kind), WhyNot = world.WhyNotBuy(kind),
                });
            }
            for (int i = world.Things.Count - 1; i >= 0; i--)
            {
                Thing thing = world.Things[i];
                if (thing.Owner != player) continue;
                var own = new OwnThingView { Number = thing.Number, Offer = view.Find(thing.Kind)!, Bought = thing.Bought, Paid = thing.Paid, Worth = world.ValueOf(thing), Sells = world.SalePriceOf(thing), GivenTo = thing.GivenTo };
                view.Mine.Add(own);
                view.Worth += own.Worth;
                view.Keep += own.Offer.Keep;
            }
            return view;
        }
    }
}
