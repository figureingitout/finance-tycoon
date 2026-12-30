using System;
using System.Collections.Generic;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.Actors
{
    /// <summary>
    /// The AI traders' dealings in coins, at any hour. Market makers quote close to what a coin is worth. Behind them stand
    /// the many people who own the coins, with larger orders further away.
    /// </summary>
    public sealed class CoinTraders
    {
        private const int HoursOfStock = 6, HoursPerDay = 24;

        /// <summary>How far a player's own coins may move the price for each step of one percent, in hundredths of a percent.</summary>
        private const int SlowerThanPush = 70;

        /// <summary>Players' coins count for at most this many normal days of trading, and move a price to at most seven times as much.</summary>
        private const int MostDays = 60;
        private static readonly Fix MostPressure = Fix.FromInt(2);

        // As parts of a normal day's move. The orders behind the makers always cost more to use up than the price
        // moves by itself when a player buys that much slowly, so there is nothing to gain from pushing.
        private static readonly Fix Step = Fix.Ratio(3, 100);
        private static readonly Fix[] Behind = { Fix.Ratio(50, 100), Fix.Ratio(135, 100), Fix.Ratio(390, 100) };
        private static readonly long[] BehindSize = { 3, 10, 30 };
        private static readonly Fix MostBehind = Fix.Ratio(90, 100);

        private readonly Exchange _exchange;
        private readonly CoinEngine _coins;
        private readonly Rng _rng;

        public CoinTraders(Exchange exchange, CoinEngine coins, Rng rng)
        {
            _exchange = exchange;
            _coins = coins;
            _rng = rng;
        }

        /// <summary>Lists a coin. The people who already own it are the public.</summary>
        public void List(Coin coin)
        {
            coin.Listing = _exchange.AddAlwaysOpen(_coins.PriceOf(coin), CoinEngine.VolumeOf(coin), coin.IsSmall ? 4 : 2);
            _exchange.Issue(coin.Listing, TraderCrowd.Public, coin.Units);
        }

        /// <summary>
        /// What one unit trades at: what it is worth, and what players' own coins do to that. Holding a normal day of trading
        /// moves it by a normal day's move. It works the same way in and out, so nobody gains by pushing.
        /// </summary>
        public long Quoted(Coin coin)
        {
            Fix days = Fix.Clamp(Fix.Ratio(_exchange.HeldByPlayers(coin.Listing), _exchange.Listings[coin.Listing].NormalVolume), -Fix.FromInt(MostDays), Fix.FromInt(MostDays));
            long worth = _coins.PriceOf(coin);
            if (days != Fix.Zero) worth = WideMath.MulDiv(worth, FixMath.Exp(Fix.Clamp(_coins.DailySwing(coin) * days, -MostPressure, MostPressure)).Raw, Fix.Scale);
            return Math.Max(Exchange.Tick * 2, Math.Min(Exchange.HighestPrice / 10, worth));
        }

        /// <summary>The least and the most that trades, against a usual week, and what a move as large as a usual day adds: over a week, and today.</summary>
        private static readonly Fix Quiet = Fix.Ratio(40, 100), Wild = Fix.FromInt(4), PerWeek = Fix.Ratio(20, 100), PerDay = Fix.Ratio(35, 100);

        /// <summary>Everyone's orders in one coin for some minutes of an hour.</summary>
        /// <param name="turn">Decides which of the makers comes this time.</param>
        /// <param name="bustle">How much trades in this hour, where 1 is an average one.</param>
        /// <param name="part">The part of the hour that passes.</param>
        public void Trade(int turn, Coin coin, Fix bustle, Fix part)
        {
            int listing = coin.Listing;
            _exchange.CancelAll(listing, TraderCrowd.Public);
            long held = 0;
            for (int m = 0; m < TraderCrowd.MakerCount; m++)
            {
                _exchange.CancelAll(listing, m);
                held += _exchange.Traders[m].SharesOf(listing);
            }

            // Never more on offer than in an average hour, however much trades. Otherwise somebody could push the price up slowly
            // and find more buyers in the rush than it took to push it.
            Fix busy = bustle * Buzz(coin);
            long normal = _exchange.Listings[listing].NormalVolume, limit = Math.Max(1, normal * HoursOfStock / HoursPerDay), value = Quoted(coin);
            long hourly = Hourly(normal, Fix.Min(busy, Fix.One)), rush = busy > Fix.One ? Portion(Hourly(normal, busy) - hourly, part) : 0;
            int maker = (turn + listing) % TraderCrowd.MakerCount;
            Fix day = _coins.DailySwing(coin), step = day * Step;
            if (rush > 0)
            {
                // What a busy hour adds changes hands through the makers right away, about as much each way.
                long one = Math.Max(1, WideMath.MulDiv(rush, 30 + _rng.NextBelow(41), 100)), other = Math.Max(1, rush - one);
                Buy(listing, maker, Move(value, -step), one);
                Sell(listing, maker, Move(value, step), other);
                Cross(listing, value, false, one, step);
                Cross(listing, value, true, other, step);
                _exchange.CancelAll(listing, maker);
            }
            for (int level = 0; level < 3; level++)
            {
                long size = Math.Max(1, hourly * (1 + level) / 2);
                if (held < limit) Buy(listing, maker, Move(value, -step * Fix.FromInt(1 + 2 * level)), size);
                if (held > -limit) Sell(listing, maker, Move(value, step * Fix.FromInt(1 + 2 * level)), size);
            }
            for (int level = 0; level < Behind.Length; level++)
            {
                Buy(listing, TraderCrowd.Public, Move(value, -Fix.Min(MostBehind, Behind[level] * day)), hourly * BehindSize[level]);
                Sell(listing, TraderCrowd.Public, Move(value, Behind[level] * day), hourly * BehindSize[level]);
            }

            // Others take over what the makers have too much of, and trade for reasons of their own.
            Cross(listing, value, _rng.NextBelow(2) == 0, Portion(WideMath.MulDiv(hourly, 40 + _rng.NextBelow(130), 100), part), step);
            if (held != 0) Cross(listing, value, held > 0, Math.Min(Math.Abs(held), Portion(hourly / 2, part)), step);
        }

        private static long Hourly(long normal, Fix busy) => Math.Max(1, WideMath.MulDiv(normal, busy.Raw, Fix.Scale * HoursPerDay));

        /// <summary>People trade a coin that moves, and forget one that lies still. 1 is what a usual week brings.</summary>
        private Fix Buzz(Coin coin)
        {
            Listing book = _exchange.Listings[coin.Listing];
            IReadOnlyList<Candle> days = book.Candles.Daily;
            Fix day = _coins.DailySwing(coin);
            long before = days.Count > 7 ? days[days.Count - 8].Close : book.PreviousClose;
            Fix week = Fix.Ratio(Math.Abs(book.Last - before), Math.Max(1, before)), today = Fix.Ratio(Math.Abs(book.Last - book.PreviousClose), Math.Max(1, book.PreviousClose));
            return Fix.Clamp(Quiet + (week * PerWeek + today * PerDay) / day, Quiet, Wild);
        }

        /// <summary>
        /// For an order larger than what is on offer, one percent further away each time. Going through these costs more
        /// than holding as much moves the price, so nobody can push it up slowly and sell everything at once for more.
        /// </summary>
        public void Others(Coin coin, List<HiddenOffer> offers)
        {
            Fix days = Fix.Ratio(SlowerThanPush, 10_000) / _coins.DailySwing(coin);
            offers.Add(new HiddenOffer(TraderCrowd.Public, Math.Max(1, WideMath.MulDiv(_exchange.Listings[coin.Listing].NormalVolume, days.Raw, Fix.Scale))));
        }

        private static long Portion(long units, Fix part) => part >= Fix.One ? units : Math.Max(1, WideMath.MulDiv(units, part.Raw, Fix.Scale));

        private void Cross(int listing, long value, bool buy, long units, Fix step)
        {
            if (buy) Buy(listing, TraderCrowd.Public, Move(value, step * Fix.FromInt(6)), units, false);
            else Sell(listing, TraderCrowd.Public, Move(value, -step * Fix.FromInt(6)), units, false);
        }

        private static long Move(long price, Fix by) => price + WideMath.MulDiv(price, by.Raw, Fix.Scale);

        private void Buy(int listing, int trader, long price, long units, bool keep = true)
        {
            if (units > 0) _exchange.Place(listing, trader, true, Math.Min(Exchange.HighestPrice, _exchange.Fit(listing, true, price)), units, false, keep);
        }

        // A price to sell is never the lowest there is, or nobody could ever buy below it.
        private void Sell(int listing, int trader, long price, long units, bool keep = true)
        {
            if (units > 0) _exchange.Place(listing, trader, false, Math.Min(Exchange.HighestPrice, Math.Max(Exchange.Tick + 1, _exchange.Fit(listing, false, price))), units, false, keep);
        }

        public void Sync(StateSync s) => s.Group("random", _rng.Sync);
    }
}
