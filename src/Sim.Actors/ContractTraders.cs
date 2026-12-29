using System;
using System.Collections.Generic;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>
    /// The AI traders' dealings in futures and currencies. Market makers quote close to what a contract is worth.
    /// Behind them stand makers and users of goods, banks and travelers, with larger orders further away.
    /// </summary>
    public sealed class ContractTraders
    {
        private const int HoursOfStock = 20;

        /// <summary>How far a player's own holdings may move a price for each step of one percent, in hundredths of a percent.</summary>
        private const int SlowerThanPush = 70;

        // As parts of a normal day's move. The orders behind the makers always cost more to use up than the price
        // moves by itself when a player buys that much slowly, so there is nothing to gain from pushing.
        private static readonly Fix Step = Fix.Ratio(4, 100);
        private static readonly Fix[] Behind = { Fix.Ratio(50, 100), Fix.Ratio(135, 100), Fix.Ratio(390, 100) };
        private static readonly long[] BehindSize = { 3, 10, 30 };

        private readonly Exchange _exchange;
        private readonly ContractEngine _contracts;
        private readonly Rng _rng;

        public ContractTraders(Exchange exchange, ContractEngine contracts, Rng rng)
        {
            _exchange = exchange;
            _contracts = contracts;
            _rng = rng;
        }

        /// <summary>Everyone's orders in one contract, for a stretch, an auction or a part of a stretch.</summary>
        /// <param name="turn">Decides which of the makers comes this time.</param>
        /// <param name="part">How much of a stretch passes.</param>
        public void Trade(int turn, Contract contract, Fix pace, Fix wider, Fix part)
        {
            const int Others = TraderCrowd.Public;
            int listing = contract.Listing;
            _exchange.CancelAll(listing, Others);
            long held = 0;
            for (int m = 0; m < TraderCrowd.MakerCount; m++)
            {
                _exchange.CancelAll(listing, m);
                held += _exchange.Traders[m].SharesOf(listing);
            }

            long normal = _exchange.Listings[listing].NormalVolume, hourly = Math.Max(1, WideMath.MulDiv(normal, pace.Raw, Fix.Scale * 12)), limit = Math.Max(1, normal / 12) * HoursOfStock, value = contract.Quoted;
            int maker = (turn + listing) % TraderCrowd.MakerCount;
            Fix day = ContractEngine.DailySwing(contract.Settings), step = day * Step * wider;
            for (int level = 0; level < 3; level++)
            {
                long size = Math.Max(1, hourly * (1 + level) / 2);
                if (held < limit) Buy(listing, maker, Move(value, -step * Fix.FromInt(1 + 2 * level)), size);
                if (held > -limit) Sell(listing, maker, Move(value, step * Fix.FromInt(1 + 2 * level)), size);
            }
            for (int level = 0; level < Behind.Length; level++)
            {
                Buy(listing, Others, Move(value, -Behind[level] * day), hourly * BehindSize[level]);
                Sell(listing, Others, Move(value, Behind[level] * day), hourly * BehindSize[level]);
            }

            // The others take over what the makers have too much of, and trade for reasons of their own.
            Cross(listing, value, _rng.NextBelow(2) == 0, Portion(WideMath.MulDiv(hourly, 10 + _rng.NextBelow(50), 100), part), step);
            if (held != 0) Cross(listing, value, held > 0, Math.Min(Math.Abs(held), Math.Max(1, Portion(hourly / 2, part))), step);
        }

        /// <summary>
        /// For an order larger than what is on offer, one percent further away each time. Going through these costs more
        /// than holding as much moves the price, so nobody can push it up slowly and sell everything at once for more.
        /// </summary>
        public void Others(Contract contract, Fix busy, List<HiddenOffer> offers)
        {
            Fix days = Fix.Ratio(SlowerThanPush, 10_000) / ContractEngine.DailySwing(contract.Settings);
            offers.Add(new HiddenOffer(TraderCrowd.Public, Math.Max(1, WideMath.MulDiv(_exchange.Listings[contract.Listing].NormalVolume, (busy * days).Raw, Fix.Scale))));
        }

        private static long Portion(long contracts, Fix part) => part >= Fix.One ? contracts : Math.Max(1, WideMath.MulDiv(contracts, part.Raw, Fix.Scale));

        private void Cross(int listing, long value, bool buy, long contracts, Fix step)
        {
            if (contracts <= 0) return;
            if (buy) Buy(listing, TraderCrowd.Public, Move(value, step * Fix.FromInt(6)), contracts, !_exchange.IsOpen);
            else Sell(listing, TraderCrowd.Public, Move(value, -step * Fix.FromInt(6)), contracts, !_exchange.IsOpen);
        }

        private static long Move(long price, Fix by) => price + WideMath.MulDiv(price, by.Raw, Fix.Scale);

        // Prices to buy are rounded down and prices to sell are rounded up, so nobody ever offers to lose money.
        private void Buy(int listing, int trader, long price, long contracts, bool keep = true)
        {
            price = Math.Max(Exchange.Tick, price / Exchange.Tick * Exchange.Tick);
            if (contracts > 0) _exchange.Place(listing, trader, true, Math.Min(Exchange.HighestPrice, price), contracts, false, keep);
        }

        private void Sell(int listing, int trader, long price, long contracts, bool keep = true)
        {
            price = (price + Exchange.Tick - 1) / Exchange.Tick * Exchange.Tick;
            if (contracts > 0) _exchange.Place(listing, trader, false, Math.Min(Exchange.HighestPrice, Math.Max(Exchange.Tick * 2, price)), contracts, false, keep);
        }

        public void Sync(StateSync s) => s.Group("random", _rng.Sync);
    }
}
