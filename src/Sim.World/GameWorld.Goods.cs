using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Property;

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
            if (plan.Settings.Trade != null) OpenTrade(plan.Settings.Trade);
        }

        private TradeEngine? _trade;

        /// <summary>Goods between countries, or null in a world without them.</summary>
        public TradeEngine? Trade => _trade;

        private void OpenTrade(TradeSettings settings)
        {
            _trade = new TradeEngine(Goods, settings, _macro, Rng.ForStream(Seed, "goods abroad"));
            Storage.Trade = _trade;
            if (_firms != null) _firms.Trade = _trade;
        }

        private void SyncTrade(StateSync s)
        {
            bool open = s.Value("open", _trade != null);

            // A game saved before there was trade with other countries keeps the new market it opened with.
            if (!open) return;
            if (_trade == null) throw new ArgumentException("This save has trade with other countries, but these settings have none.");
            _trade.Sync(s);
        }

        /// <summary>What a country's money buys follows its exchange rate and prices, both against the first day.</summary>
        private void StepTrade()
        {
            if (_trade == null || Hour != GoodsHour) return;
            if (Settings.Map != null && _estate != null)
            {
                foreach (TradeCountry country in _trade.Settings.Countries)
                {
                    Nation nation = Settings.Map.Nations[country.Nation];
                    _trade.SetMoney(_trade.Settings.Countries.IndexOf(country), CostsAgainstHome(Settings.Map.States[nation.State].Cities[0]));
                }
            }
            _trade.StepDay(Today);
            foreach (int country in _trade.Troubled) TellAboutPort(country);
            _trade.Troubled.Clear();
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
