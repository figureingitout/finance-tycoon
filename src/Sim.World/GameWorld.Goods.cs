using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.World
{
    /// <summary>Materials, parts and fuels: their daily trade, and what their prices do to companies and inflation.</summary>
    public sealed partial class GameWorld
    {
        private const int GoodsHour = 4;

        /// <summary>The last day with prices for goods and freight. They are set early in the morning.</summary>
        public GameDate GoodsPricedOn => Hour >= GoodsHour ? Today : Today.AddDays(-1);

        private GoodsEngine? _goods;
        private readonly List<GoodsNews> _goodsNews = new List<GoodsNews>();

        public bool HasGoods => _goods != null;
        public GoodsEngine Goods => _goods ?? throw new InvalidOperationException("This world has no goods.");

        private void OpenGoods(GoodsPlan plan)
        {
            _goods = new GoodsEngine(plan, Rng.ForStream(Seed, "goods"), _macro, Today);
            OpenStorage();
        }

        private void SyncGoods(StateSync s)
        {
            bool open = s.Value("open", HasGoods);
            if (!open)
            {
                // A game saved before there were goods. Their markets open now, at today's size of the economy.
                if (s.Loading && Settings.Goods != null) OpenGoods(Settings.Goods);
                return;
            }
            if (!HasGoods) throw new ArgumentException("This save has goods, but these settings have none.");
            Goods.Sync(s);
        }

        private void StepGoods()
        {
            if (_goods == null || Hour != GoodsHour) return;
            if (Today.Day == 1)
            {
                _macro.AddShock(MacroShockKind.Supply, Fix.Clamp(_goods.TakeIndexChange() * _goods.Settings.InflationPush, -LargestShock, LargestShock));
                if (_companies != null)
                {
                    Money[] bought = _companies.GoodsBought(_goods.Goods.Count);
                    for (int i = 0; i < bought.Length; i++) _goods.SetCompanyUse(i, bought[i]);
                }
            }
            _goods.StepDay(Today, _goodsNews);
            _companies?.SetGoodsPrices(good => _goods.Goods[good].RealPrice, way => way < _goods.Settings.Freight.Ways.Count ? _goods.RateOf(way) : _goods.StorageRate());
            foreach (GoodsNews item in _goodsNews)
            {
                if (item.Kind == GoodsNewsKind.RouteTrouble) TellAboutDelay(_goods.Routes[item.Region]);
                _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.GoodsNews, default, -1, "", default, default, item));
            }
            _goodsNews.Clear();
        }
    }
}
