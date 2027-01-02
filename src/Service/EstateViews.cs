using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>How one kind of space is doing in a neighborhood.</summary>
    public sealed class SpaceView
    {
        public string Id = "";
        public string Name = "";

        /// <summary>A year's rent and the price, for one square foot.</summary>
        public Money Rent;
        public Money Price;
        public Fix Yield;

        /// <summary>The part that stands empty, and what is usual.</summary>
        public Fix Empty;
        public Fix UsualEmpty;

        /// <summary>How prices moved lately, before general inflation.</summary>
        public Fix Trend;
    }

    public sealed class CityQuote
    {
        public int Index;
        public string Id = "";
        public string Name = "";

        /// <summary>Its state: the place in the list, the two letters and the name.</summary>
        public int State;
        public string StateId = "";
        public string StateName = "";

        /// <summary>True for a city in another country. Its state is the country.</summary>
        public bool IsAbroad;

        /// <summary>The city with its state or country, such as "Dallas, TX".</summary>
        public string Place => !IsAbroad ? Name + ", " + StateId : Name == StateName ? Name : Name + ", " + StateName;
        public string Region = "";
        public string About = "";

        /// <summary>Where it lies, for the weather and the hours of the day.</summary>
        public SkyPlace Sky = new SkyPlace();

        /// <summary>Where it lies on the map of the country, and for a city abroad on the map of the world.</summary>
        public int X, Y, WorldX, WorldY;

        /// <summary>Its part of all buildings in the country.</summary>
        public Fix Size;

        /// <summary>The usual price of a square foot of home.</summary>
        public Money HomePrice;
        public Fix HomeYield;
        public Fix HomeEmpty;
        public Fix YearChange;

        /// <summary>Renting a home, everything else, and pay today, compared with the whole country.</summary>
        public Fix Rent;
        public Fix Prices;
        public Fix Pay;

        /// <summary>The player's lots there.</summary>
        public int Mine;
    }

    public sealed class CountryView
    {
        public bool Exists;
        public List<CityQuote> Cities { get; } = new List<CityQuote>();

        /// <summary>The states, and behind them the other countries.</summary>
        public List<StateView> States { get; } = new List<StateView>();
        public List<StateView> AtHome => States.FindAll(state => state.Abroad == null);
        public List<StateView> Abroad => States.FindAll(state => state.Abroad != null);

        /// <summary>For the map of the world: the player's country, and the land where nothing is for sale yet.</summary>
        public IReadOnlyList<List<int>> HomeLand = new List<List<int>>();
        public IReadOnlyList<List<int>> PlainLand = new List<List<int>>();

        /// <summary>The cities where the player lives and is now. The second is -1 on the way somewhere.</summary>
        public int Home;
        public int Now;

        /// <summary>The player's giant projects, each in its city.</summary>
        public List<GiantView> Giants { get; } = new List<GiantView>();
    }

    /// <summary>What decides how light it is over a city and what the weather is like there.</summary>
    public sealed class SkyPlace
    {
        /// <summary>The two letters of the state, or the city abroad.</summary>
        public string State = "";
        public int City;

        /// <summary>How far north it lies, in hundredths of a degree.</summary>
        public int North = 4_000;

        /// <summary>The number the run began with, so that every run has weather of its own.</summary>
        public ulong Seed;
    }

    public sealed class TownQuote
    {
        public int Index;
        public string Name = "";
        public string About = "";
        public int City;
        public string CityName = "";
        public Money HomePrice;
        public Fix HomeYield;
        public Fix HomeEmpty;
        public int Mine;

        /// <summary>Where it lies, for the weather and the hours of the day.</summary>
        public SkyPlace Sky = new SkyPlace();

        /// <summary>True where money is short. The streets there have seen better days.</summary>
        public bool IsPoor;

        /// <summary>True if the street behind the others is a country road.</summary>
        public bool IsCountry;

        /// <summary>True if the sea is in front of it, and what its beach is like.</summary>
        public bool HasBeach;
        public string Beach = "";
        /// <summary>For the ranch land outside a city: how it looks and what it costs. Null in the city.</summary>
        public RangeView? Range;

        /// <summary>The lots of four of its blocks, for the picture of the city, and the row and column of the first of them. They are in the middle, or where its casino or stadium stands.</summary>
        public List<LotQuote> Middle { get; } = new List<LotQuote>();
        public int Row = 2, Column = 2;

        /// <summary>Casinos and stadiums. They fill whole blocks that were parks.</summary>
        public List<LotQuote> Casinos { get; } = new List<LotQuote>();
    }

    public sealed class CityView
    {
        public CityQuote Quote = new CityQuote();
        public CityLifeView Life = new CityLifeView();

        /// <summary>The country, for a city abroad.</summary>
        public NationView? Abroad;
        public List<TownQuote> Towns { get; } = new List<TownQuote>();

        /// <summary>The ranch land outside, or null.</summary>
        public TownQuote? Outside;

        /// <summary>The player's giant projects here.</summary>
        public List<GiantView> Giants { get; } = new List<GiantView>();
        public GameDate Today;
        public GameDate Started;

        /// <summary>Home prices and rents each quarter in percent of the first day, oldest first.</summary>
        public List<double> Prices { get; } = new List<double>();
        public List<double> Rents { get; } = new List<double>();
    }

    /// <summary>One lot the way the map and lists show it.</summary>
    public sealed class LotQuote
    {
        public int Number;
        public string Address = "";

        /// <summary>The name the player put on the roof, or empty.</summary>
        public string Sign = "";

        /// <summary>The name of the rival who owns it, or empty, and their number.</summary>
        public string Rival = "";
        public int RivalNumber;
        public string Town = "";
        public string City = "";
        public int CityIndex;
        public int State;

        /// <summary>The place on the map: a block, its first quarter, and how many quarters.</summary>
        public int Block, Corner, Size;

        /// <summary>For ranch land outside the city: how many fields it has side by side and behind each other. 0 in the city.</summary>
        public int FieldsWide, FieldsDeep;
        public bool IsRange => FieldsWide > 0;

        /// <summary>The animals one sees there, and what the player's own would bring.</summary>
        public List<GrazingView> Grazing { get; } = new List<GrazingView>();
        public Money Animals;

        /// <summary>What to open for the casino that stands here, such as "brass_magpie" or "own-12", or empty. Nobody can buy such a lot.</summary>
        public string Casino = "";

        /// <summary>The sport that is played in the stadium that stands here, or empty, and the number of the player's project it belongs to, or 0.</summary>
        public string Stadium = "";
        public int Giant;

        /// <summary>True on the evenings when its teams play at home. Then its lights are on.</summary>
        public bool HasGame;

        /// <summary>True for a casino or a stadium on a whole block, which is not a lot like the others.</summary>
        public bool IsLandmark => Casino.Length > 0 || Stadium.Length > 0;

        /// <summary>True for a building that the player gave, such as a hospital. Then <see cref="Casino"/> says which, such as "gift-3".</summary>
        public bool IsGift => Casino.StartsWith(GivingReader.Gift, System.StringComparison.Ordinal);
        public string GiftNumber => IsGift ? Casino.Substring(GivingReader.Gift.Length) : "";

        /// <summary>The dealer that stands here, such as "cardealer", or empty. Nobody can buy such a lot either.</summary>
        public string Dealer = "";

        /// <summary>For a casino or a gift of the player that is being built: the day it opens.</summary>
        public GameDate Ready;

        /// <summary>The ID of the building, or empty for land.</summary>
        public string Building = "";
        public string Kind = "";

        /// <summary>The ID of its style, such as "tuscan", or empty for the first look of its kind.</summary>
        public string Style = "";
        public string StyleName = "";

        /// <summary>The colors its walls, roof and front door are painted in, six letters and digits each, or empty for the original ones.</summary>
        public string WallColor = "";
        public string RoofColor = "";
        public string DoorColor = "";

        /// <summary>True if floors were added on top.</summary>
        public bool Tall;

        /// <summary>True if it got a side wing or a pool, which the picture shows.</summary>
        public bool Wide;
        public bool Pool;

        /// <summary>True if the building looks as if nobody took care of it.</summary>
        public bool Worn;
        public bool Mine;
        public bool IsHome;

        /// <summary>True on the street behind the others, a grand street or a country road.</summary>
        public bool IsGrand;

        /// <summary>There, what stands on the lot or is planned for it: a luxury building, a ranch, a building with one home.</summary>
        public bool IsLuxury;
        public bool IsCountry;
        public bool IsOneHome;

        /// <summary>True in the row along the beach, and true right on the sand.</summary>
        public bool IsShore;
        public bool IsOceanfront;
        /// <summary>For empty land among ranches: how the land looks there, green, prairie or dry. Otherwise empty.</summary>
        public string Pasture = "";
        public Money Value;

        /// <summary>A year's rent at market prices, against the value.</summary>
        public Fix Yield;
        public Fix Condition;

        /// <summary>Value for each square foot of floor, or of ground for land.</summary>
        public Money PerFoot;

        /// <summary>What it is for, such as "homes" or "offices", or empty for land.</summary>
        public string Space = "";

        /// <summary>Homes, shops, offices or rooms in it, or 0 for empty land.</summary>
        public int Units;

        /// <summary>Square feet of floor, or 0 for empty land, and of the land it stands on.</summary>
        public int Area;
        public long Ground;
        public bool ForSale;
        public Money Asking;

        /// <summary>For a sign outside: how many days it has been up, and what the owner took off the first price since.</summary>
        public int DaysForSale;

        /// <summary>True if the owner has to sell and will take less.</summary>
        public bool Hurries;
        public Money PriceCut;
        public bool HasAuction;
        public GameDate AuctionDay;
        public Money AuctionStart;

        /// <summary>The listed company that would stay as the tenant, or empty.</summary>
        public string Leaseback = "";

        /// <summary>From 0 to 1 while a building goes up, or below zero.</summary>
        public Fix Works = -Fix.One;

        // Only for the player's own lots
        public string Use = "";
        public Money LastRent;
        public Money LastCosts;
        public Money Offer;
        public Money Owed;
    }

    public sealed class TownView
    {
        public TownQuote Quote = new TownQuote();
        public List<LotQuote> Lots { get; } = new List<LotQuote>();

        /// <summary>The casinos, each on a whole block that was a park.</summary>

        /// <summary>Casinos and stadiums. They fill whole blocks that were parks.</summary>
        public List<LotQuote> Casinos { get; } = new List<LotQuote>();

        /// <summary>The dealers of cars, motorcycles and jewelry, who share what was a park in one neighborhood of each city. So far only the walk shows them.</summary>
        public List<LotQuote> Dealers { get; } = new List<LotQuote>();
        public List<SpaceView> Spaces { get; } = new List<SpaceView>();
        public GameDate Today;
    }

    /// <summary>What a bank says to a mortgage.</summary>
    public sealed class MortgageView
    {
        public int Years;
        public string Refusal = "";
        public Money Most;
        public Fix Rate;

        /// <summary>The monthly payment on the amount asked for, and the bank's fee.</summary>
        public Money Payment;
        public Money Fee;
    }

    /// <summary>A building that could go up on a lot.</summary>
    public sealed class PlanView
    {
        public int Building;
        public string Id = "";
        public string Name = "";
        public int Area;
        public int Units;
        public int Days;
        public Money Cost;

        /// <summary>What the lot would be worth with it, and a full month's rent, at today's prices.</summary>
        public Money Worth;
        public Money Rent;

        /// <summary>The ways it can look besides the first one, in the order of their numbers from 1.</summary>
        public List<StyleView> Styles { get; } = new List<StyleView>();
    }

    public sealed class StyleView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
    }

    /// <summary>What painters could do for a house, or are doing.</summary>
    public sealed class PaintView
    {
        /// <summary>The colors now, and while painters are at work those that come.</summary>
        public HomePaint Now;
        public HomePaint Next;
        public bool IsPainting;
        public GameDate DoneOn;
        public int Days;

        /// <summary>What the walls, the roof and the front door cost today.</summary>
        public Money WallCost;
        public Money RoofCost;
        public Money DoorCost;
        public List<PaintColor> Walls { get; } = new List<PaintColor>();
        public List<PaintColor> Roofs { get; } = new List<PaintColor>();
        public List<PaintColor> Doors { get; } = new List<PaintColor>();
    }

    /// <summary>A way to make a building nicer, taller or bigger.</summary>
    public sealed class UpgradeView
    {
        public JobWork Work;

        /// <summary>The finish, the number of new floors, or the place of a thing to add in the map's list.</summary>
        public int Goal;

        /// <summary>For a thing to add: its name and what it is.</summary>
        public string Name = "";
        public string About = "";

        /// <summary>What usual builders ask, with what the city wants for the right to build higher.</summary>
        public Money Cost;
        public Money Fee;
        public int Days;

        /// <summary>What it adds to the value and to a full month's rent at today's prices.</summary>
        public Money Gain;
        public Money Rent;

        /// <summary>What it changes in a month's upkeep and insurance, and in the comfort of people who live there.</summary>
        public Money Keep;
        public Fix Comfort;

        /// <summary>True if this is on its way already, and true if work of this kind has to end first.</summary>
        public bool Planned;
        public bool Blocked;

        /// <summary>Square feet and units afterwards.</summary>
        public int Area;
        public int Units;
    }

    public sealed class BidView
    {
        public int Index;
        public string Name = "";
        public Money Price;
        public int Days;
        public Fix Standing;
        public bool Mine;
    }

    /// <summary>A building job, for the client or for a builder.</summary>
    /// <summary>What a builder wants for finishing the rest of a job faster.</summary>
    public sealed class RushView
    {
        public JobPace Pace;
        public Fix Speed;
        public Money Extra;
        public GameDate Due;
    }

    public sealed class WorksView
    {
        public int Number;
        public int Lot;
        public string Name = "";
        public JobState State;
        public GameDate Next;
        public int Area;
        public Money UsualPrice;
        public int UsualDays;
        public List<BidView> Bids { get; } = new List<BidView>();
        public string Builder = "";
        public Money Price;
        public Money Paid;
        public GameDate Due;
        public string Stage = "";
        public Fix Done;
        public bool Unpaid;
        public JobWork Work;

        /// <summary>True if another builder began it and went bankrupt.</summary>
        public bool Resumed;

        /// <summary>How fast the builders work, and what a faster pace would cost.</summary>
        public JobPace Pace;
        public List<RushView> Faster { get; } = new List<RushView>();

        /// <summary>For a builder: its own price, or zero, and whether its money lasts until it is paid.</summary>
        public Money MyBid;
        public bool CanCarry;
    }

    public sealed class LotView
    {
        public LotQuote Quote = new LotQuote();
        public GameDate Today;
        public Money Cash;
        public int TownIndex;
        public string TownAbout = "";

        /// <summary>The grazing land and its animals, or null where nothing may graze.</summary>
        public RanchView? Ranch;

        /// <summary>What homes cost to rent in this neighborhood, compared with an ordinary one in the same city.</summary>
        public Fix TownLevel;
        public string Owner = "";

        /// <summary>The private investor or hedge fund that owns it, or null.</summary>
        public LotOwnerView? KnownOwner;

        /// <summary>Why they sell, if a sign is up.</summary>
        public LotReason Why;

        /// <summary>Who made the offer for the player's lot, if they are known by name.</summary>
        public string OfferFrom = "";

        /// <summary>Rivals who will bid at the auction because the player does.</summary>
        public List<string> Bidders { get; } = new List<string>();

        /// <summary>The year of the last sale, or 0, and the price, or zero if nobody noted it.</summary>
        public int SoldIn;
        public Money SoldFor;
        public int Area;
        public int Units;
        public int Floors;
        public int YearBuilt;
        public Fix Quality;

        /// <summary>True if the ground is worth more than the building on it, so that nicer fittings add nothing to the price.</summary>
        public bool IsLandWorthMore;

        /// <summary>What was added to it: a pool, a side wing.</summary>
        public List<string> Extras { get; } = new List<string>();

        /// <summary>A month's rent if everything is let, the usual part that stands empty, and a month's costs.</summary>
        public Money FullRent;
        public Fix Empty;
        public Money Keep;
        public Money Tax;

        /// <summary>By the sea: what that adds to price and rent, the comfort it gives, and a month's insurance there and for the same building inland.</summary>
        public Fix SeaPrice;
        public Fix SeaRent;
        public int SeaComfort;

        /// <summary>For empty land at the sea: what may be built there, in a few words.</summary>
        public string SeaPlan = "";
        public Money Insurance;
        public Money InlandInsurance;

        // ---- Buying ----

        /// <summary>What the owner said yes to last, or the price asked.</summary>
        public Money PriceNow;
        public bool IsTalking;

        /// <summary>True if the owner called the player before anybody else heard that it is for sale, and until when that is so.</summary>
        public bool Called;
        public GameDate CalledUntil;

        /// <summary>What the player's visit or a deal maker gets off the price, or zero.</summary>
        public Fix VisitGets;

        /// <summary>True if the player is in the state, and if they or a deal maker there can bid at auctions.</summary>
        public bool IsNear;
        public bool CanBid;
        public int CityIndex;

        /// <summary>The country, for a lot abroad.</summary>
        public NationView? Abroad;

        /// <summary>True if living there means living in another city.</summary>
        public bool IsOtherCity;

        /// <summary>The state's tax on property, a part of the value each year.</summary>
        public Fix PropertyTax;
        public Fix BuyingFee;
        public Fix LoanFee;
        public Money MoveCost;
        public bool CanLive;

        /// <summary>The comfort somebody who lives there has.</summary>
        public Fix Comfort;
        public List<int> LoanYears { get; } = new List<int>();
        public bool Forced;
        public Money MyBid;
        public Money LeaseRent;
        public int LeaseYears;
        public GameDate LeaseUntil;
        public string TenantId = "";

        // ---- Owning ----
        public bool Letting;
        public Fix RentLevel;
        public Care Care;
        public bool Managed;

        /// <summary>True if the player's own property managers look after it, and if the player's office is in it or could be.</summary>
        public bool ByOffice;
        public bool HasOffice;
        public bool CanHoldOffice;
        public int Let;
        public int CanLet;
        public Money RentNow;
        public Money AllRent;
        public Money AllCosts;
        public Money Paid;
        public Money Payment;
        public Fix Rate;
        public int Loan;
        public long DaysLate;
        public GameDate OfferUntil;
        public Money QuickPrice;
        public Fix SellingFee;
        public bool Repairing;

        /// <summary>Null for everything that is no house of the player.</summary>
        public PaintView? Paint;
        public GameDate RepairedOn;
        public Money RepairCost;
        public int UsedBy;
        public bool CanStore;

        /// <summary>The player's businesses that could work here.</summary>
        public List<(int Number, string Name)> Users { get; } = new List<(int, string)>();
        public List<PlanView> Plans { get; } = new List<PlanView>();
        public Money TearDown;

        /// <summary>How nice the building is, from 0 to 4, and what builders could do about it.</summary>
        public int Finish;
        public List<UpgradeView> Upgrades { get; } = new List<UpgradeView>();

        /// <summary>Why nothing can be upgraded now.</summary>
        public string WhyNoUpgrade = "";

        /// <summary>True while builders put floors on top, and tenants pay less.</summary>
        public bool GetsTaller;

        /// <summary>What builders do or could do here, the oldest job first.</summary>
        public List<WorksView> Jobs { get; } = new List<WorksView>();
        public WorksView? Works => Jobs.Count > 0 ? Jobs[0] : null;
    }

    /// <summary>Everything the player owns in land and buildings, and what the market offers.</summary>
    public sealed class EstateView
    {
        public bool Exists;
        public GameDate Today;
        public Money Worth;
        public Money Owed;
        public Money LastRent;
        public Money LastCosts;
        public Money Payments;
        public List<LotQuote> Mine { get; } = new List<LotQuote>();
        public List<LotQuote> Auctions { get; } = new List<LotQuote>();
        public List<LotQuote> Leasebacks { get; } = new List<LotQuote>();
    }

    /// <summary>The jobs of a building business.</summary>
    public sealed class JobsView
    {
        public bool Builds;
        public Fix Margin;
        public List<WorksView> Open { get; } = new List<WorksView>();
        public List<WorksView> Under { get; } = new List<WorksView>();
    }
}
