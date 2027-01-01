using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>How much an owner spends on keeping a building in shape.</summary>
    public enum Care
    {
        Full = 0,
        Basic = 1,
        None = 2,
    }

    /// <summary>
    /// A lot as it is now: who owns it, what stands there and how it is let. Lots that nobody in the game has
    /// touched are worked out when they are looked at. Only the others are saved.
    /// </summary>
    public sealed class Holding
    {
        public int Lot;

        /// <summary>The person who owns it, or null for one of the many owners the game does not follow.</summary>
        public ActorId? Owner;
        public string OwnerName = "";
        public GameDate Since;

        /// <summary>The kind of building, or -1 for empty land.</summary>
        public int Building = -1;
        public int Area;
        public Fix Quality = Fix.One;
        public Fix Condition = Fix.One;

        /// <summary>Floors that were added on top of what this kind of building has.</summary>
        public int ExtraFloors;

        /// <summary>One bit for each thing that was added, in the order of the map's list.</summary>
        public int Extras;

        /// <summary>Which look of its kind it has: 0 for the first one, or a place in the kind's list of styles, counted from 1.</summary>
        public int Style;
        public HomePaint Paint;

        /// <summary>While painters are at work: the colors they bring, and the day they are done.</summary>
        public bool Painting;
        public HomePaint NextPaint;
        public GameDate PaintedOn;

        /// <summary>0 if it went up after the game began and nobody noted the year.</summary>
        public int YearBuilt;

        // ---- Letting ----

        /// <summary>True while empty units look for tenants.</summary>
        public bool Letting;

        /// <summary>The rent asked, compared with similar buildings nearby.</summary>
        public Fix RentLevel = Fix.One;
        public Care Care;

        /// <summary>True if an agent does the work for a part of the rent.</summary>
        public bool Managed;

        /// <summary>Units that are let, and what their tenants pay for a square foot in a year.</summary>
        public int Let;
        public Fix LetRent;

        /// <summary>The last finished month, and everything since the owner bought it.</summary>
        public Money LastRent;
        public Money LastCosts;
        public Money AllRent;
        public Money AllCosts;

        // ---- Money ----

        /// <summary>What the owner paid, with fees and improvements.</summary>
        public Money Paid;

        /// <summary>What was paid for the building that is going up.</summary>
        public Money Works;

        /// <summary>Wear that already lowered the owner's taxed income.</summary>
        public Money WrittenOff;

        /// <summary>Losses that wait for later profits of this building.</summary>
        public Money LossKept;

        /// <summary>The number of the mortgage on the owner's credit file, or 0.</summary>
        public int Loan;

        // ---- Own use and long leases ----

        /// <summary>The number of the owner's business that works here, -1 when the owner stores goods here, or 0.</summary>
        public int UsedBy;

        /// <summary>The listed company that leases all of it for years and pays all costs, or -1.</summary>
        public int Tenant = -1;
        public string TenantName = "";
        public Money LeaseRent;
        public GameDate LeaseUntil;

        /// <summary>True if the owner's own office has rooms here.</summary>
        public bool HasOffice;

        /// <summary>True while a property manager from the owner's office looks after it instead of an agent.</summary>
        public bool ByOffice;

        // ---- Living there ----
        public bool IsHome;
        public int DaysLived;

        // ---- Selling ----

        /// <summary>The price asked, or zero when it is not for sale.</summary>
        public Money Asking;
        public Money Offer;
        public GameDate OfferUntil;

        /// <summary>Who made the offer, as the world counts people, or 0 for somebody it does not know.</summary>
        public int OfferBy;

        // ---- Animals ----
        public System.Collections.Generic.List<Herd> Herds { get; } = new System.Collections.Generic.List<Herd>();

        /// <summary>What animals brought in and cost since the owner bought the land, without the price of the animals themselves.</summary>
        public Money HerdEarned;
        public Money HerdCosts;

        /// <summary>Losses with animals that wait for later profits with them.</summary>
        public Money HerdLoss;

        /// <summary>The day repairs are done, or the day it was bought if none are under way.</summary>
        public GameDate RepairedOn;
        public bool Repairing;

        /// <summary>True while builders make it nicer. Tenants stay, but no new ones move in.</summary>
        public bool Renovating;

        internal static Holding Sync(StateSync s, Holding h)
        {
            h ??= new Holding();
            h.Lot = s.Value("lot", h.Lot);
            long owner = s.Value("owner", h.Owner?.Value ?? -1L);
            h.Owner = owner < 0 ? (ActorId?)null : new ActorId(owner);
            h.OwnerName = s.Value("owner_name", h.OwnerName);
            h.Since = s.Value("since", h.Since);
            h.Building = s.Value("building", h.Building);
            h.Area = s.Value("area", h.Area);
            h.Quality = s.Value("quality", h.Quality);
            h.Condition = s.Value("condition", h.Condition);
            h.ExtraFloors = s.Value("extra_floors", h.ExtraFloors);
            h.Extras = s.Value("extras", h.Extras);
            h.YearBuilt = s.Value("year_built", h.YearBuilt);
            h.Style = s.Value("style", h.Style);
            h.Paint = HomePaint.From(s.Value("paint", h.Paint.Number));
            h.Painting = s.Value("painting", h.Painting);
            h.NextPaint = HomePaint.From(s.Value("next_paint", h.NextPaint.Number));
            h.PaintedOn = s.Value("painted_on", h.PaintedOn);
            h.Letting = s.Value("letting", h.Letting);
            h.RentLevel = s.Value("rent_level", h.RentLevel);
            h.Care = (Care)s.Value("care", (int)h.Care);
            h.Managed = s.Value("managed", h.Managed);
            h.Let = s.Value("let", h.Let);
            h.LetRent = s.Value("let_rent", h.LetRent);
            h.HasOffice = s.Value("has_office", h.HasOffice);
            h.ByOffice = s.Value("by_office", h.ByOffice);
            h.LastRent = s.Value("last_rent", h.LastRent);
            h.LastCosts = s.Value("last_costs", h.LastCosts);
            h.AllRent = s.Value("all_rent", h.AllRent);
            h.AllCosts = s.Value("all_costs", h.AllCosts);
            h.Paid = s.Value("paid", h.Paid);
            h.Works = s.Value("works", h.Works);
            h.WrittenOff = s.Value("written_off", h.WrittenOff);
            h.LossKept = s.Value("loss_kept", h.LossKept);
            h.Loan = s.Value("loan", h.Loan);
            h.UsedBy = s.Value("used_by", h.UsedBy);
            h.Tenant = s.Value("tenant", h.Tenant);
            h.TenantName = s.Value("tenant_name", h.TenantName);
            h.LeaseRent = s.Value("lease_rent", h.LeaseRent);
            h.LeaseUntil = s.Value("lease_until", h.LeaseUntil);
            h.IsHome = s.Value("is_home", h.IsHome);
            h.DaysLived = s.Value("days_lived", h.DaysLived);
            h.Asking = s.Value("asking", h.Asking);
            h.Offer = s.Value("offer", h.Offer);
            h.OfferUntil = s.Value("offer_until", h.OfferUntil);
            h.OfferBy = s.Value("offer_by", h.OfferBy);
            h.Repairing = s.Value("repairing", h.Repairing);
            h.RepairedOn = s.Value("repaired_on", h.RepairedOn);
            h.Renovating = s.Value("renovating", h.Renovating);
            s.List("herds", h.Herds, Herd.Sync);
            h.HerdEarned = s.Value("herd_earned", h.HerdEarned);
            h.HerdCosts = s.Value("herd_costs", h.HerdCosts);
            h.HerdLoss = s.Value("herd_loss", h.HerdLoss);
            return h;
        }
    }

    public enum EstateEventKind
    {
        /// <summary>Rent and costs of a month. <see cref="EstateEvent.Amount"/> is the rent.</summary>
        MonthClosed = 1,
        TenantCame = 2,
        TenantLeft = 3,
        Repaired = 4,

        /// <summary>A buyer named a price below the one asked.</summary>
        OfferCame = 5,

        /// <summary>A buyer took the price asked, or won the auction.</summary>
        SaleAgreed = 6,

        /// <summary>A person won an auction. The world still has to move the money.</summary>
        AuctionWon = 7,
        AuctionLost = 8,

        /// <summary>A person's lot found no buyer at its auction.</summary>
        AuctionFailed = 9,

        /// <summary>A company's long lease ran out and it moved out.</summary>
        LeaseEnded = 10,

        /// <summary>The painters are done.</summary>
        Painted = 11,
    }

    /// <summary>Something that happened to a lot. The world turns it into money, tax and messages.</summary>
    public readonly struct EstateEvent
    {
        public readonly EstateEventKind Kind;
        public readonly Holding Lot;
        public readonly ActorId Person;
        public readonly Money Amount;
        public readonly Money Costs;
        public readonly Money Tax;

        /// <summary>At an auction: the rival who won it, or the strongest one who lost it. Otherwise 0.</summary>
        public readonly int Rival;

        public EstateEvent(EstateEventKind kind, Holding lot, ActorId person, Money amount, Money costs = default, Money tax = default, int rival = 0)
        {
            Rival = rival;
            Kind = kind;
            Lot = lot;
            Person = person;
            Amount = amount;
            Costs = costs;
            Tax = tax;
        }
    }

    /// <summary>Somebody the world follows by name who owns a lot outside the books.</summary>
    public readonly struct KnownOwner
    {
        public readonly GameDate Since;

        /// <summary>What they ask, against an owner nobody knows.</summary>
        public readonly Fix Asks;

        /// <summary>What they paid, or zero if nobody noted it.</summary>
        public readonly Money Paid;

        /// <summary>True for an owner who decides on their own when to put up a sign. Then <see cref="Sign"/> is that day, or the empty date.</summary>
        public readonly bool Decides;
        public readonly GameDate Sign;

        /// <summary>True for an owner who has to sell and takes less.</summary>
        public readonly bool Hurries;

        public KnownOwner(GameDate since, Fix asks, Money paid = default, bool decides = false, GameDate sign = default, bool hurries = false)
        {
            Since = since;
            Asks = asks;
            Paid = paid;
            Decides = decides;
            Sign = sign;
            Hurries = hurries;
        }
    }

    /// <summary>The most a rival will pay at an auction.</summary>
    public readonly struct NamedBid
    {
        public readonly int Rival;
        public readonly Money Most;

        public NamedBid(int rival, Money most)
        {
            Rival = rival;
            Most = most;
        }
    }

    /// <summary>The most one person will pay at an auction.</summary>
    public readonly struct Bid
    {
        public readonly ActorId Person;
        public readonly Money Most;

        public Bid(ActorId person, Money most)
        {
            Person = person;
            Most = most;
        }
    }

    /// <summary>A lot that goes to whoever offers most on one day. Everybody names the most they would pay; the winner pays a little more than the second.</summary>
    public sealed class Auction
    {
        public int Lot;
        public GameDate Day;
        public Money Start;

        /// <summary>True when a bank sells it for an unpaid mortgage. Then it is sold at any price.</summary>
        public bool Forced;
        public System.Collections.Generic.List<Bid> Bids { get; } = new System.Collections.Generic.List<Bid>();

        internal static Auction Sync(StateSync s, Auction a)
        {
            a ??= new Auction();
            a.Lot = s.Value("lot", a.Lot);
            a.Day = s.Value("day", a.Day);
            a.Start = s.Value("start", a.Start);
            a.Forced = s.Value("forced", a.Forced);
            s.List("bids", a.Bids, (x, bid) => new Bid(new ActorId(x.Value("person", bid.Person.Value)), x.Value("most", bid.Most)));
            return a;
        }
    }
}
