using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Goods
{
    /// <summary>A place with its own prices.</summary>
    public sealed class RegionSettings
    {
        public string Id = "";
        public string Name = "";

        /// <summary>The share of all buyers who are here.</summary>
        public Fix Buyers;
    }

    public sealed class GoodsGroup
    {
        public string Id = "";
        public string Name = "";

        /// <summary>What goes wrong for its makers now and then, as the start of a headline.</summary>
        public string Trouble = "";
    }

    /// <summary>What part of a price or cost is spent on one good in normal times.</summary>
    public readonly struct GoodShare
    {
        /// <summary>The good's place in the era's list.</summary>
        public readonly int Good;
        public readonly Fix Share;

        public GoodShare(int good, Fix share)
        {
            Good = good;
            Share = share;
        }
    }

    /// <summary>One kind of material, part or fuel as it stands when the era begins.</summary>
    public sealed class GoodSettings
    {
        public string Id = "";
        public string Name = "";
        public int Group;

        /// <summary>One of these is a "unit", such as "ton".</summary>
        public string Unit = "";

        /// <summary>The normal price of a unit.</summary>
        public Money Price;

        /// <summary>What everyone except the makers of other goods buys in a year.</summary>
        public Money YearlySales;

        /// <summary>How much of that listed companies buy at the start.</summary>
        public Money CompanyUse;

        /// <summary>What it takes to make one, as shares of the price.</summary>
        public List<GoodShare> Inputs { get; } = new List<GoodShare>();

        /// <summary>How many days of use sellers like to have in store.</summary>
        public int StockDays;

        /// <summary>How much less people buy when it gets dearer. 1 means 1% less for each 1%.</summary>
        public Fix Elasticity;

        /// <summary>How far the world price swings in a year.</summary>
        public Fix Swing;

        /// <summary>What it costs to move to another region, as a share of the price.</summary>
        public Fix Freight;

        /// <summary>How it gets to other regions.</summary>
        public GoodMoves Moves;

        /// <summary>Tons that one unit counts for when it is carried or stored.</summary>
        public Fix Weight;

        /// <summary>The share that is lost in a year in store.</summary>
        public Fix Spoils;

        /// <summary>The share made in each region.</summary>
        public List<Fix> MadeIn { get; } = new List<Fix>();
    }

    public sealed class GoodsSettings
    {
        /// <summary>How much of a change in goods prices reaches yearly inflation.</summary>
        public Fix InflationPush;

        /// <summary>How far above the world price the foreign importer starts to sell.</summary>
        public Fix ImportMarkup;

        /// <summary>How far below the world price it starts to buy.</summary>
        public Fix ExportDiscount;
        public List<RegionSettings> Regions { get; } = new List<RegionSettings>();
        public List<GoodsGroup> Groups { get; } = new List<GoodsGroup>();
        public List<GoodSettings> Goods { get; } = new List<GoodSettings>();
        public FreightSettings Freight { get; set; } = new FreightSettings();

        /// <summary>Trade with other countries, or null in a world without them.</summary>
        public TradeSettings? Trade { get; set; }

        public int Find(string id) => Goods.FindIndex(good => good.Id == id);
        public int FindRegion(string id) => Regions.FindIndex(region => region.Id == id);
    }
}
