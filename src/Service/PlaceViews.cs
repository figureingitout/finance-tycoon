using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>One state on the map.</summary>
    public sealed class StateView
    {
        public int Index;
        public string Id = "";
        public string Name = "";

        /// <summary>What a dollar earned there pays, and what a building pays each year for its value.</summary>
        public Fix IncomeTax;
        public Fix PropertyTax;

        /// <summary>False for islands that no road reaches.</summary>
        public bool ByRoad;

        /// <summary>The largest piece of land first, each as x, y, x, y and so on.</summary>
        public IReadOnlyList<List<int>> Land = new List<List<int>>();
        public IReadOnlyList<int> Cities = new List<int>();

        /// <summary>Set for another country, which stands in the same list behind the states.</summary>
        public NationView? Abroad;

        /// <summary>The player's lots there, and whether they have an office.</summary>
        public int Mine;
        public bool HasOffice;

        /// <summary>How many businesses the player has in this other country.</summary>
        public int Firms;
    }

    /// <summary>What living in a city would change, compared with where the player lives now.</summary>
    public sealed class CityLifeView
    {
        public bool IsHome;
        public bool IsNow;

        /// <summary>The home the player rents, or an ordinary one if they own theirs, and its rent for a month here and there.</summary>
        public string Renting = "";
        public Money RentThere;
        public Money RentHome;

        /// <summary>Everything else for daily life in a month.</summary>
        public Money OtherThere;
        public Money OtherHome;

        /// <summary>The player's job for a year, or zero without one.</summary>
        public Money PayThere;
        public Money PayHome;
        public Fix IncomeTaxThere;
        public Fix IncomeTaxHome;
        public Fix PropertyTaxThere;
        public Fix PropertyTaxHome;
        public Money MoveCost;

        /// <summary>True if the player owns the home they live in, which they would leave.</summary>
        public bool LeavesOwnHome;
        public string HomePlace = "";
    }

    /// <summary>One way to make a trip.</summary>
    public sealed class JourneyView
    {
        public TripWay Way;
        public bool IsPossible;

        /// <summary>One way.</summary>
        public int Hours;

        /// <summary>There, the nights and home.</summary>
        public Money Cost;
        public GameDate Arrives;
        public GameDate Home;

        /// <summary>Workdays an employer does not pay.</summary>
        public int Workdays;
        public Money LostPay;
    }

    public sealed class TripPlanView
    {
        public int City;
        public string CityId = "";
        public string Place = "";
        public string StateName = "";
        public string From = "";
        public int Miles;
        public int Nights;

        /// <summary>One night, or zero where the player owns an empty home.</summary>
        public Money Night;
        public bool HasBed;
        public Money Cash;
        public List<JourneyView> Ways { get; } = new List<JourneyView>();
    }

    /// <summary>Where the player lives and is.</summary>
    public sealed class TravelView
    {
        public bool Exists;
        public int Home;
        public string HomePlace = "";
        public bool FreeMove;

        /// <summary>-1 on the way somewhere.</summary>
        public int Now;
        public string NowPlace = "";

        public bool IsAway;
        public int TripCity;
        public string TripPlace = "";
        public TripWay Way;
        public bool IsBound;
        public bool IsThere;
        public GameDate Arrives;
        public GameDate Leaves;
        public GameDate BackHome;
        public List<OfficeView> Offices { get; } = new List<OfficeView>();
    }

    public sealed class StaffChoiceView
    {
        public int Level;
        public Money MonthlyPay;

        /// <summary>For a deal maker what they get off a price, for a scout how many places they list.</summary>
        public Fix GetsOff;
        public int Finds;
        public bool Chosen;
    }

    /// <summary>A city, or a building of the player's, where an office could open.</summary>
    public sealed class OfficeSiteView
    {
        public int City;
        public string CityId = "";
        public string Place = "";

        /// <summary>-1 for rented rooms.</summary>
        public int Lot = -1;
        public string Address = "";
        public Money SetUp;
        public Money Monthly;
        public bool Current;
    }

    public sealed class FindView
    {
        public LotQuote Lot = new LotQuote();
        public Money Value;

        /// <summary>A price the owner should take.</summary>
        public Money Try;
    }

    /// <summary>The player's office in one state, or what one would cost.</summary>
    public sealed class OfficeView
    {
        public int State;
        public string StateId = "";
        public string StateName = "";
        public bool IsOpen;
        public int City = -1;
        public string Place = "";
        public int Lot = -1;
        public string Address = "";
        public GameDate Since;

        /// <summary>What it costs a month with everyone in it, and its rooms alone.</summary>
        public Money Monthly;
        public Money Rooms;
        public int DealMaker;
        public int Scout;
        public string DealMakerName = "";
        public string ScoutName = "";
        public int Managers;
        public int MostManagers;
        public Money ManagerPay;

        /// <summary>Tenants of the player in the state, those that the managers look after, and what agents take for the others in a month.</summary>
        public int Tenants;
        public int Covered;
        public Money AgentFees;
        public Money Saved;
        public List<StaffChoiceView> DealMakers { get; } = new List<StaffChoiceView>();
        public List<StaffChoiceView> Scouts { get; } = new List<StaffChoiceView>();
        public List<OfficeSiteView> Sites { get; } = new List<OfficeSiteView>();
        public List<FindView> Finds { get; } = new List<FindView>();
        public Money Cash;
    }
}
