using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Something at a hospital, a school or another good cause that can carry a name, with today's price.</summary>
    public sealed class GiftOffer
    {
        public string Cause = "";
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>What the sign says after the name.</summary>
        public string Sign = "";
        public Money Price;

        /// <summary>What is due now and every year after if it is paid in parts.</summary>
        public Money Part;
        public int Days;
        public bool CanPledge, IsBuilding, IsCountry;
    }

    public sealed class CauseView
    {
        public string Id = "";
        public string Name = "";

        /// <summary>How a sentence goes on, such as "children's hospital".</summary>
        public string Place = "";
        public string About = "";
        public List<GiftOffer> Gifts { get; } = new List<GiftOffer>();
        public GiftOffer? Find(string id) => Gifts.Find(gift => gift.Id == id);
    }

    /// <summary>A gift of the player with a name on it.</summary>
    public sealed class NamedGiftView
    {
        public int Number;
        public GiftOffer Offer = null!;
        public CauseView Cause = null!;

        /// <summary>Everything the sign says.</summary>
        public string Sign = "";

        /// <summary>Such as "the public library in Chicago", and only the city, or empty for the whole country.</summary>
        public string Place = "", City = "";
        public GameDate Given, Opens;
        public bool IsOpen;

        /// <summary>How much of the work is done, from 0 to 1.</summary>
        public Fix Done;
        public Money Price, Paid, Owed;

        /// <summary>The next part of a promise, and the day it is due.</summary>
        public Money Part;
        public GameDate NextDue;

        /// <summary>For a building on the map: its number there and its neighborhood. -1 for everything else.</summary>
        public int Lot = -1;
        public string Town = "";
    }

    /// <summary>What one group of people thinks of the player.</summary>
    public sealed class OpinionView
    {
        public TrustGroup Group;

        /// <summary>From -100 to 100.</summary>
        public Fix Level;

        /// <summary>What it changes now, as a part of one. For the town it is points of reputation.</summary>
        public Fix Gives;
    }

    public sealed class DeedView
    {
        public TrustGroup Group;
        public GameDate Date;
        public string Text = "";

        /// <summary>How many points it moved what the group thinks.</summary>
        public Fix Change;
    }

    public sealed class GivingView
    {
        /// <summary>False in a world without it.</summary>
        public bool Exist;
        public GameDate Today;
        public Money Cash;
        public bool IsMinor;

        /// <summary>Everything the player ever gave, and how often.</summary>
        public Money Given;
        public int Times;

        /// <summary>What is still to be paid of everything that was promised.</summary>
        public Money Owed;
        public Money Least, NewsFrom;
        public int PledgeYears, PledgeWaits;
        public List<CauseView> Causes { get; } = new List<CauseView>();

        /// <summary>Gifts with a name on them, the newest first.</summary>
        public List<NamedGiftView> Mine { get; } = new List<NamedGiftView>();

        /// <summary>The names that can go on a sign, the player's own first.</summary>
        public List<string> Names { get; } = new List<string>();

        /// <summary>Every city with its state. The one where the player lives comes first.</summary>
        public List<(string Id, string Name)> Cities { get; } = new List<(string, string)>();

        /// <summary>In the order of <see cref="TrustGroup"/>.</summary>
        public List<OpinionView> Trust { get; } = new List<OpinionView>();

        /// <summary>What people remember, the newest first.</summary>
        public List<DeedView> Deeds { get; } = new List<DeedView>();

        /// <summary>From this much trust on, owners call the player before they put up a sign.</summary>
        public int CallsFrom;

        /// <summary>Buildings whose owners called, as they look on the map.</summary>
        public List<LotQuote> Calls { get; } = new List<LotQuote>();
        public Fix Reputation;

        public CauseView? Find(string id) => Causes.Find(cause => cause.Id == id);
        public OpinionView Of(TrustGroup group) => Trust[(int)group];
    }

    /// <summary>Reads what the player gave and what people think of them. Never changes the world.</summary>
    internal static class GivingReader
    {
        /// <summary>The start of what a building on the map opens if the player gave it.</summary>
        public const string Gift = "gift-";

        public static GivingView All(GameWorld world)
        {
            var view = new GivingView { Exist = world.HasGiving, Today = world.Today };
            if (!world.HasGiving) return view;
            Person person = world.PlayerPerson;
            GivingSettings settings = world.Giving;
            view.Cash = world.GetAccount(person.Cash).Balance;
            view.IsMinor = person.IsMinor;
            view.Reputation = person.Reputation;
            (view.Least, view.NewsFrom, view.PledgeYears, view.PledgeWaits, view.CallsFrom) = (settings.Least, settings.NewsFrom, settings.PledgeYears, settings.PledgeWaits, GameWorld.TrustedFrom);
            foreach (CauseKind cause in settings.Causes) view.Causes.Add(Cause(world, cause));
            view.Names.AddRange(world.NamesFor(person));

            MapSettings map = world.Estate.Map;
            view.Cities.Add((map.Cities[person.City].Id, map.PlaceName(person.City)));
            for (int i = 0; i < map.Cities.Count; i++) if (i != person.City) view.Cities.Add((map.Cities[i].Id, map.PlaceName(i)));
            view.Cities.Sort(1, view.Cities.Count - 1, Comparer<(string Id, string Name)>.Create((a, b) => string.CompareOrdinal(a.Name, b.Name)));

            foreach (NamedGift gift in world.GiftsOf(person)) view.Mine.Insert(0, One(world, view, gift));
            view.Owed = world.PledgedBy(person);
            foreach (TrustGroup group in Enum.GetValues(typeof(TrustGroup))) view.Trust.Add(new OpinionView { Group = group, Level = world.TrustOf(person.Actor, group), Gives = Gives(world, person, group) });
            if (world.FindName(person.Actor) is GoodName name)
            {
                (view.Given, view.Times) = (name.Given, name.Times);
                foreach (Deed deed in name.Deeds) view.Deeds.Insert(0, new DeedView { Group = deed.Group, Date = deed.Date, Text = deed.Text, Change = deed.Change });
            }
            foreach (OwnersCall call in world.Estate.Calls) if (world.Estate.CallOf(call.Lot) == call) view.Calls.Add(EstateReader.QuoteOf(world, call.Lot));
            return view;
        }

        private static Fix Gives(GameWorld world, Person person, TrustGroup group)
        {
            switch (group)
            {
                case TrustGroup.Sellers: return world.SellersGive(person);
                case TrustGroup.Builders: return Fix.One - world.BuildersAsk(person.Actor);
                case TrustGroup.Staff: return world.StaffFeels(person.Actor);
                case TrustGroup.Tenants: return Fix.One - world.TenantsStay(person.Actor);
                default: return world.TownAdds(person);
            }
        }

        private static CauseView Cause(GameWorld world, CauseKind cause)
        {
            var view = new CauseView { Id = cause.Id, Name = cause.Name, Place = cause.Place, About = cause.About };
            foreach (GiftKind gift in cause.Gifts)
            {
                Money price = world.PriceOf(gift);
                view.Gifts.Add(new GiftOffer
                {
                    Cause = cause.Id, Id = gift.Id, Name = gift.Name, About = gift.About, Sign = gift.Sign, Price = price, Part = world.PartOf(price), Days = gift.Days, CanPledge = world.CanPledge(gift), IsBuilding = gift.IsBuilding, IsCountry = gift.IsCountry,
                });
            }
            return view;
        }

        private static NamedGiftView One(GameWorld world, GivingView all, NamedGift gift)
        {
            CauseView cause = all.Find(gift.Cause)!;
            MapSettings map = world.Estate.Map;
            Money part = world.PartOf(gift.Price);
            return new NamedGiftView
            {
                Number = gift.Number, Cause = cause, Offer = cause.Find(gift.Gift)!, Sign = world.SignOf(gift), Place = world.PlaceOf(world.CauseOf(gift), gift.City), City = gift.City < 0 ? "" : map.PlaceName(gift.City),
                Given = gift.Given, Opens = gift.Opens, IsOpen = gift.IsOpen, Done = DoneOf(world, gift), Price = gift.Price, Paid = gift.Paid, Owed = gift.Owed, Part = gift.Owed < part + part ? gift.Owed : part, NextDue = gift.NextDue,
                Lot = gift.IsOnMap ? GroundReader.NumberOf(gift.Neighborhood, gift.Block) : -1, Town = gift.IsOnMap ? map.Neighborhoods[gift.Neighborhood].Name : "",
            };
        }

        public static Fix DoneOf(GameWorld world, NamedGift gift)
        {
            if (gift.IsOpen) return Fix.One;
            long all = Math.Max(1, gift.Opens.DayNumber - gift.Given.DayNumber);
            return Fix.Clamp(Fix.Ratio(world.Today.DayNumber - gift.Given.DayNumber, all), Fix.Zero, GroundReader.AlmostDone);
        }
    }
}
