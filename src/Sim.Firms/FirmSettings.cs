using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;

namespace Tycoon.Sim.Firms
{
    /// <summary>One kind of private business. Shares are shares of the sales of one busy site in normal times.</summary>
    public sealed class FirmKind
    {
        public string Id = "";
        public string Name = "";
        public string About = "";

        /// <summary>Where it belongs once its shares are listed.</summary>
        public Companies.Sector Sector;

        /// <summary>What it sells, such as "coffee and snacks".</summary>
        public string Product = "";

        /// <summary>What one place of work is called, such as "shop".</summary>
        public string Site = "";

        /// <summary>The good it makes, or -1 when it sells something that is not followed one by one.</summary>
        public int Good = -1;

        /// <summary>The way it carries goods for others, or -1.</summary>
        public int Way = -1;

        /// <summary>True when it keeps goods for others.</summary>
        public bool Stores;

        /// <summary>The use of space that it works in, as the map names it, or empty when it needs no building.</summary>
        public string Space = "";

        /// <summary>True when it puts up buildings, and the square feet it takes on.</summary>
        public bool Builds;
        public int SmallestJob;
        public int LargestJob;

        /// <summary>The normal price of one unit. For a good it is the good's own price.</summary>
        public Money Price;

        /// <summary>Yearly sales of one site at the usual pace.</summary>
        public Money SiteSales;

        /// <summary>What it costs to open a site, with its machines.</summary>
        public Money SiteCost;
        public int DaysToOpen;

        /// <summary>How long machines and fittings last.</summary>
        public int EquipmentYears;
        public int Staff;
        public Money YearlyPay;

        /// <summary>The goods it buys.</summary>
        public List<GoodShare> Inputs { get; } = new List<GoodShare>();

        /// <summary>Wares and parts that are not followed one by one.</summary>
        public Fix OtherMaterials;

        /// <summary>Rent, energy, insurance and other costs that stay the same in slow times.</summary>
        public Fix Rent;

        /// <summary>What everyone in the country spends on this in a year.</summary>
        public Money Market;

        /// <summary>How many more customers a 1% lower price brings, in percent.</summary>
        public Fix Elasticity;

        /// <summary>How strongly sales follow the economy.</summary>
        public Fix Cyclicality;

        /// <summary>Hours a week that running the first site takes.</summary>
        public int BossHours;

        /// <summary>The most sites a business has when it comes up for sale.</summary>
        public int MostSites;

        /// <summary>The share of sales that comes from guests who bet and lose, or zero for a business that is no casino.</summary>
        public Fix Gambling;
        public bool IsCasino => Gambling > Fix.Zero;

        /// <summary>How common it is among businesses for sale. Zero for one that can only be built.</summary>
        public int Weight;
        public List<string> NameEndings { get; } = new List<string>();
    }

    public sealed class FirmsSettings
    {
        /// <summary>How many private businesses the game follows, apart from those that players own.</summary>
        public int Others;

        /// <summary>About how many of those are for sale at any time.</summary>
        public int ForSale;

        /// <summary>A good manager's yearly pay for one site.</summary>
        public Money ManagerPay;
        public List<FirmKind> Kinds { get; } = new List<FirmKind>();

        /// <summary>The steps of every building job, in order.</summary>
        public List<BuildStage> Stages { get; } = new List<BuildStage>();
        public List<string> NameStarts { get; } = new List<string>();
        public List<string> ManagerNames { get; } = new List<string>();

        public FirmKind? Find(string id) => Kinds.Find(kind => kind.Id == id);
    }
}
