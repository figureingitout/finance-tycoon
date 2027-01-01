using System;
using System.Collections.Generic;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>
    /// The AI traders' dealings in funds and bonds. The same market makers quote prices close to what each one is
    /// worth, and the public and pension managers stand behind them with larger orders a little further away.
    /// </summary>
    public sealed class AssetTraders
    {
        private const int HoursOfStock = 20;

        // The makers' half gap between buying and selling, and how far away the larger orders wait.
        private static readonly Fix[] FundSteps = { Fix.BasisPoints(2), Fix.BasisPoints(3), Fix.BasisPoints(5) };
        private static readonly Fix GovernmentStep = Fix.BasisPoints(3);
        private static readonly Fix CompanyStep = Fix.BasisPoints(6);
        private static readonly Fix[] Behind = { Fix.BasisPoints(25), Fix.BasisPoints(80), Fix.BasisPoints(175) };
        private static readonly long[] BehindSize = { 3, 10, 30 };

        // Normal days' moves of shares together, of gold, and of a bond for each year until it is paid back.
        private static readonly Fix ShareSwing = Fix.BasisPoints(100), GoldSwing = Fix.BasisPoints(80), YieldSwing = Fix.BasisPoints(6);

        private readonly Exchange _exchange;
        private readonly AssetEngine _assets;
        private readonly LedgerBook _ledger;
        private readonly AccountId _outside;
        private readonly Rng _rng;

        public AssetTraders(Exchange exchange, AssetEngine assets, LedgerBook ledger, AccountId outside, Rng rng)
        {
            _exchange = exchange;
            _assets = assets;
            _ledger = ledger;
            _outside = outside;
            _rng = rng;
        }

        /// <summary>Hands the first units to the public and to pension managers.</summary>
        public void HandOut()
        {
            foreach (Fund fund in _assets.Funds) _exchange.Issue(fund.Listing, TraderCrowd.Public, fund.UnitsAtStart);
            foreach (Bond bond in _assets.Bonds) _exchange.Issue(bond.Listing, TraderCrowd.PensionManagers, _assets.UnitsOf(bond));
        }

        /// <summary>Pension managers buy a whole new bond from whoever borrows the money.</summary>
        public void BuyNew(Bond bond)
        {
            long units = _assets.UnitsOf(bond);
            Money cost = Exchange.Cost(_exchange.Listings[bond.Listing].Last, units);
            AccountId cash = _exchange.Traders[TraderCrowd.PensionManagers].Cash;
            Money missing = cost - _ledger.Get(cash).Balance;
            if (missing > Money.Zero) _ledger.Transfer(_outside, cash, missing);
            _ledger.Transfer(cash, _outside, cost);
            _exchange.Issue(bond.Listing, TraderCrowd.PensionManagers, units);
        }

        /// <summary>Everyone's orders in one fund or bond, for a stretch, an auction or a part of a stretch.</summary>
        /// <param name="turn">Decides which of the makers comes this time.</param>
        /// <param name="part">How much of a stretch passes.</param>
        public void Trade(int turn, int listing, Fix pace, Fix wider, Fix part)
        {
            if (_assets.FundAt(listing) is Fund fund)
            {
                if (!fund.IsListed || _exchange.Listings[listing].IsHalted) return;
                int weight = Math.Abs(fund.Settings.Multiple);
                if (fund.Made != null)
                {
                    (long low, long high) = _assets.FairValueOf(fund);
                    Trade(turn, listing, low, high, TraderCrowd.Public, GapOf(fund) * wider, 1, pace, part);
                }
                else Trade(turn, listing, fund.Value, fund.Value, TraderCrowd.Public, FundSteps[Math.Min(weight, FundSteps.Length) - 1] * wider, weight, pace, part);
            }
            else if (_assets.BondAt(listing) is Bond bond) Trade(turn, listing, bond.Value, bond.Value, TraderCrowd.PensionManagers, (bond.IsGovernment ? GovernmentStep : CompanyStep) * wider, 1, pace, part);
        }

        /// <summary>Makers never quote a fund much tighter than what is inside it. Otherwise somebody could buy the fund while the last trade of a small company was at the buyers' price, and sell it when it was at the sellers'.</summary>
        private Fix GapOf(Fund fund) => FundSteps[0] + _assets.QuotesOf(fund).Gap;

        /// <param name="low">What it is worth to those who buy it.</param>
        /// <param name="high">What it is worth to those who sell it. The same, unless somebody pushed the price of what is inside.</param>
        private void Trade(int turn, int listing, long low, long high, int holder, Fix step, int weight, Fix pace, Fix part)
        {
            _exchange.CancelAll(listing, holder);
            long held = 0;
            for (int m = 0; m < TraderCrowd.MakerCount; m++)
            {
                _exchange.CancelAll(listing, m);
                held += _exchange.Traders[m].SharesOf(listing);
            }

            long normal = _exchange.Listings[listing].NormalVolume, hourly = Math.Max(10, WideMath.MulDiv(normal, pace.Raw, Fix.Scale * 12)), limit = Math.Max(10, normal / 12) * HoursOfStock;
            int maker = (turn + listing) % TraderCrowd.MakerCount;
            Fix lean = Fix.Clamp(Fix.Ratio(held, limit), -Fix.One, Fix.One);
            long bid = Move(low, -lean * step * Fix.FromInt(2)), ask = low == high ? bid : Move(high, -lean * step * Fix.FromInt(2));
            for (int level = 0; level < 3; level++)
            {
                long size = hourly * (1 + level) / 2;
                if (held < limit) Buy(listing, maker, Move(bid, -step * Fix.FromInt(1 + 2 * level)), size);
                if (held > -limit) Sell(listing, maker, Move(ask, step * Fix.FromInt(1 + 2 * level)), size);
            }
            for (int level = 0; level < Behind.Length; level++)
            {
                Buy(listing, holder, Move(low, -Behind[level] * Fix.FromInt(weight)), hourly * BehindSize[level]);
                Sell(listing, holder, Move(high, Behind[level] * Fix.FromInt(weight)), hourly * BehindSize[level]);
            }

            // The holder takes over what the makers have too much of, and other people trade for reasons of their own.
            Cross(listing, holder, low, high, _rng.NextBelow(2) == 0, Portion(WideMath.MulDiv(hourly, 30 + _rng.NextBelow(120), 100), part), step);
            if (held != 0) Cross(listing, holder, low, high, held > 0, Math.Min(Math.Abs(held), Portion(hourly / 2, part)), step);
        }

        /// <summary>A normal day's move, for how far large orders reach.</summary>
        public Fix DailySwing(int listing)
        {
            if (_assets.BondAt(listing) is Bond bond) return YieldSwing * Fix.FromInt(Math.Max(1, bond.Settings.Years));
            Fund fund = _assets.FundAt(listing)!;
            if (fund.Made != null) return _assets.QuotesOf(fund).Swing;
            return (fund.Settings.Kind == FundKind.Shares ? ShareSwing : fund.Settings.Kind == FundKind.Gold ? GoldSwing : YieldSwing * fund.Settings.Reach) * Fix.FromInt(Math.Abs(fund.Settings.Multiple));
        }

        /// <summary>For an order larger than what is on offer: everyone who deals on the way from one price to the next. Fund companies make new units, so these are never short of anything.</summary>
        /// <param name="depth">How many of them are around at this hour.</param>
        public void Others(int listing, long from, long to, Fix depth, List<HiddenOffer> offers)
        {
            Fund? fund = _assets.FundAt(listing);
            long normal = _exchange.Listings[listing].NormalVolume, worth = fund?.Value ?? _assets.BondAt(listing)!.Value;
            if (fund?.Made != null)
            {
                // Hardly anybody trades a small fund, but its makers can always buy or sell what is inside.
                if (!fund.IsListed) return;
                normal = Math.Max(normal, _assets.QuotesOf(fund).Depth);
                (long low, long high) = _assets.FairValueOf(fund);
                worth = to > from ? high : low;
            }
            long all = LargeOrders.Between(from, to, worth, DailySwing(listing), normal, depth, _exchange.Undoes(listing, to > from));
            if (all == 0) return;
            offers.Add(new HiddenOffer(fund != null ? TraderCrowd.Public : TraderCrowd.PensionManagers, fund != null ? Math.Max(1, all / 2) : all));
            if (fund != null) offers.Add(new HiddenOffer(0, Math.Max(1, all - all / 2)));
        }

        private static long Portion(long units, Fix part) => part >= Fix.One ? units : Math.Max(1, WideMath.MulDiv(units, part.Raw, Fix.Scale));

        private void Cross(int listing, int trader, long low, long high, bool buy, long units, Fix step)
        {
            if (units <= 0) return;
            if (buy) Buy(listing, trader, Move(low, step * Fix.FromInt(6)), units, !_exchange.IsOpen);
            else Sell(listing, trader, Move(high, -step * Fix.FromInt(6)), units, !_exchange.IsOpen);
        }

        private static long Move(long price, Fix by) => price + WideMath.MulDiv(price, by.Raw, Fix.Scale);

        // Prices to buy are rounded down and prices to sell are rounded up, so nobody ever offers to lose money.
        private void Buy(int listing, int trader, long price, long units, bool keep = true)
        {
            price = Math.Max(Exchange.Tick, price / Exchange.Tick * Exchange.Tick);
            if (units > 0) _exchange.Place(listing, trader, true, Math.Min(Exchange.HighestPrice, price), units, false, keep);
        }

        private void Sell(int listing, int trader, long price, long units, bool keep = true)
        {
            price = (price + Exchange.Tick - 1) / Exchange.Tick * Exchange.Tick;
            if (units > 0) _exchange.Place(listing, trader, false, Math.Min(Exchange.HighestPrice, Math.Max(Exchange.Tick * 2, price)), units, false, keep);
        }

        /// <summary>
        /// After the close, makers swap fund units they hold for what is inside them, or the other way round. This is
        /// what keeps a fund's price next to its value.
        /// </summary>
        public void SwapUnits()
        {
            foreach (Fund fund in _assets.All())
            {
                for (int m = 0; m < TraderCrowd.MakerCount; m++)
                {
                    long held = _exchange.Traders[m].SharesOf(fund.Listing);
                    if (held == 0 || _exchange.Listings[fund.Listing].Shares <= held) continue;
                    Money worth = Exchange.Cost(Exchange.RoundPrice(fund.Value), Math.Abs(held));
                    AccountId cash = _exchange.Traders[m].Cash;
                    if (_ledger.Transfer(held > 0 ? _outside : cash, held > 0 ? cash : _outside, worth) == TransferOutcome.Done)
                        _exchange.Create(fund.Listing, m, -held);
                }
                _exchange.SetNormalVolume(fund.Listing, AssetEngine.DailyUnits(fund.Settings, _exchange.Listings[fund.Listing].Shares));
            }
        }

        public void Sync(StateSync s) => s.Group("random", _rng.Sync);
    }
}
