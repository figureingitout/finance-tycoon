using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Service
{
    /// <summary>A recession, a boom or anything else that happens to the whole country, a line of business or a city.</summary>
    public sealed class EventView
    {
        public int Number;

        /// <summary>What kind of event it is, such as "Bank panic".</summary>
        public string Title = "";

        /// <summary>The line of business that was picked, or null, and the city it happens in, or -1 with an empty name.</summary>
        public Sector? Sector;
        public int City = -1;
        public string CityName = "";

        /// <summary>False while there are only warning signs, and for one that came to nothing.</summary>
        public bool HasHappened;
        public bool IsOver, EndedWell;

        /// <summary>True for something that lasts or fades, such as a boom. Anything else ends well or badly.</summary>
        public bool Lasts;

        /// <summary>Every headline so far, newest first.</summary>
        public List<StoryLine> Lines { get; } = new List<StoryLine>();

        /// <summary>What it can do, in plain words.</summary>
        public List<string> Effects { get; } = new List<string>();

        /// <summary>What everyone waits for, and the day it is clear by at the latest.</summary>
        public string Next = "";
        public GameDate NoLaterThan;

        /// <summary>How likely other traders think a yes is: that it happens at all, or later that it ends well.</summary>
        public Fix Chance;

        /// <summary>What each end would do to prices from today.</summary>
        public List<EventMove> Moves { get; } = new List<EventMove>();
    }

    /// <summary>What traders expect of the shares of a line of business, of all shares, or of homes in the city.</summary>
    public sealed class EventMove
    {
        /// <summary>A line of business, or null for all shares or the city.</summary>
        public Sector? Sector;
        public bool IsCity;
        public Fix IfYes, IfNo;
    }

    public sealed class EventsView
    {
        /// <summary>False if this run was started without world events.</summary>
        public bool AreOn;

        /// <summary>Those under way first, then the newest first.</summary>
        public List<EventView> Events { get; } = new List<EventView>();
    }
}
