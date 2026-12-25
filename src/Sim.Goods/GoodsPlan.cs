using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Goods
{
    /// <summary>
    /// What a calm economy needs of each good, worked out from the recipes, and where prices then settle.
    /// It is worked out once when an era pack is read, and shared by every game in that era.
    /// </summary>
    public sealed class GoodsPlan
    {
        /// <summary>How long prices get to settle between regions before a game begins.</summary>
        private const int SettlingDays = 1_500;

        /// <summary>Thousandths of a unit that listed companies use in a day.</summary>
        internal readonly long[] CompanyUse;

        /// <summary>The same for everyone else, apart from makers of goods.</summary>
        internal readonly long[] OthersUse;

        /// <summary>Units of each input for one unit made, in the order of <see cref="GoodSettings.Inputs"/>.</summary>
        internal readonly Fix[][] PerUnit;

        /// <summary>The settled average price of each good before it is called normal.</summary>
        internal readonly Fix[] Normal;
        internal readonly List<GoodsMarket>[] Settled;

        /// <summary>Kilograms that each route carries on a calm day.</summary>
        internal readonly long[] Traffic;

        public GoodsPlan(GoodsSettings settings)
        {
            Settings = settings;
            int goods = settings.Goods.Count, regions = settings.Regions.Count;
            CompanyUse = new long[goods];
            OthersUse = new long[goods];
            PerUnit = new Fix[goods][];
            Normal = new Fix[goods];
            Settled = new List<GoodsMarket>[goods];
            Traffic = new long[settings.Freight.Routes.Count];
            Money[] sales = SalesOf(settings);
            for (int g = 0; g < goods; g++)
            {
                GoodSettings good = settings.Goods[g];
                Normal[g] = Fix.One;
                CompanyUse[g] = Daily(good.CompanyUse, good.Price);
                OthersUse[g] = Daily(good.YearlySales - good.CompanyUse, good.Price);
                PerUnit[g] = new Fix[good.Inputs.Count];
                for (int i = 0; i < good.Inputs.Count; i++)
                    PerUnit[g][i] = Fix.FromRaw(WideMath.MulDiv(good.Inputs[i].Share.Raw, good.Price.Cents, settings.Goods[good.Inputs[i].Good].Price.Cents));
                long made = Daily(sales[g], good.Price);
                Settled[g] = new List<GoodsMarket>();
                for (int r = 0; r < regions; r++)
                {
                    Settled[g].Add(new GoodsMarket
                    {
                        Capacity = GoodsEngine.Part(made, good.MadeIn[r] / GoodsEngine.NormalRun),
                        Stock = GoodsEngine.Part(made, settings.Regions[r].Buyers) * good.StockDays,
                        TroubleUntil = GameDate.FromDayNumber(0),
                    });
                }
            }
            var calm = new GoodsEngine(this);
            for (int day = 0; day < SettlingDays; day++) calm.Settle();
            for (int i = 0; i < Traffic.Length; i++) Traffic[i] = calm.Routes[i].Traffic;
            for (int g = 0; g < goods; g++)
            {
                Normal[g] = calm.AverageLevel(g);
                for (int r = 0; r < regions; r++) Settled[g][r] = calm.Goods[g].Markets[r].Copy();
            }
        }

        public GoodsSettings Settings { get; }

        private static long Daily(Money yearly, Money price) => WideMath.MulDiv(yearly.Cents / 365, 1_000, price.Cents);

        /// <summary>Everything made in a year in money, including what goes into other goods.</summary>
        private static Money[] SalesOf(GoodsSettings settings)
        {
            int count = settings.Goods.Count;
            var sales = new Money[count];
            for (int round = 0; round < 60; round++)
            {
                var next = new Money[count];
                for (int g = 0; g < count; g++) next[g] += settings.Goods[g].YearlySales;
                for (int g = 0; g < count; g++)
                {
                    foreach (GoodShare input in settings.Goods[g].Inputs) next[input.Good] += sales[g] * input.Share;
                }
                sales = next;
            }
            return sales;
        }
    }
}
