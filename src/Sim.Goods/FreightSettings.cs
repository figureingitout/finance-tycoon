using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Goods
{
    /// <summary>How a good gets from one region to another.</summary>
    public enum GoodMoves
    {
        /// <summary>As loads that take days.</summary>
        Loads = 0,

        /// <summary>At once, through wires and pipes. Nobody can keep it.</summary>
        Grid = 1,

        /// <summary>Not at all. It is used where it is made.</summary>
        Never = 2,
    }

    /// <summary>A way to carry goods, such as rail.</summary>
    public sealed class FreightWay
    {
        public string Id = "";
        public string Name = "";

        /// <summary>What carries it, such as "train".</summary>
        public string By = "";

        /// <summary>The listed company that carries most loads.</summary>
        public string Carrier = "";

        /// <summary>What goes wrong now and then, as the start of a headline.</summary>
        public string Trouble = "";
        public Fix TroublesAYear;
        public int LongestDelay;

        /// <summary>The share of its room that is used in normal times.</summary>
        public Fix Busy;
    }

    /// <summary>One way between two regions. Loads go in both directions.</summary>
    public sealed class RouteSettings
    {
        /// <summary>Such as "road-north-east".</summary>
        public string Id = "";
        public int Way;
        public int From;
        public int To;
        public int Days;

        /// <summary>The price against <see cref="GoodSettings.Freight"/>.</summary>
        public Fix Cost;
    }

    public sealed class FreightSettings
    {
        /// <summary>What a day on the way costs traders, as a share of the load's worth.</summary>
        public Fix Waiting;

        /// <summary>For loading and unloading, whatever the size.</summary>
        public Money LoadFee;

        /// <summary>The good that moves everything, and how much of the price of freight it is.</summary>
        public int Fuel;
        public Fix FuelShare;
        public List<FreightWay> Ways { get; } = new List<FreightWay>();
        public List<RouteSettings> Routes { get; } = new List<RouteSettings>();

        /// <summary>What a ton costs to keep for a day in normal times.</summary>
        public Money StoragePrice;

        /// <summary>The listed company that owns most halls.</summary>
        public string Keeper = "";

        /// <summary>Tons that each region has room for, besides what sellers have in store.</summary>
        public long StorageRoom;

        public int Find(string way) => Ways.FindIndex(item => item.Id == way);

        /// <summary>The route between two regions, whichever is named first, or -1.</summary>
        public int Between(int way, int a, int b) => Routes.FindIndex(r => r.Way == way && ((r.From == a && r.To == b) || (r.From == b && r.To == a)));
    }
}
