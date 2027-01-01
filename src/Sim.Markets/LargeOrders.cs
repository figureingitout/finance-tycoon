using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    /// <summary>
    /// How far an order that is larger than what is on offer moves the price of something that very many people trade, such as
    /// futures, currencies, funds and bonds. As on real markets, four times the size moves it twice as far: an order as large
    /// as a normal day's trading moves it by nearly a normal day's move, and one of twenty days by about four.
    /// </summary>
    public static class LargeOrders
    {
        /// <summary>What an order as large as a normal day's trading does between the bells, as a part of a normal day's move.</summary>
        private static readonly Fix PerDay = Fix.Ratio(90, 100);

        /// <summary>Prices are asked this many times on the way through a normal day's move.</summary>
        private const int StepsPerMove = 4;

        /// <summary>What a position of three days of normal trade does to the price for as long as it is held.</summary>
        private static readonly Fix Lasting = Fix.Ratio(75, 100);

        /// <summary>
        /// How many of them are still there for somebody who pushed a price and wants to take it back. Were it all of them,
        /// buying and selling a huge amount at once would cost nothing, and now and then even pay.
        /// </summary>
        private static readonly Fix WayBack = Fix.Ratio(75, 100);

        // However long the way, never more than this many normal moves count. It keeps the numbers small.
        private static readonly Fix Furthest = Fix.FromInt(1_000);

        /// <summary>How far away the next offers are, as a part of the price.</summary>
        public static Fix StepOf(Fix usual) => usual / Fix.FromInt(StepsPerMove);

        /// <summary>
        /// How many people deal with somebody on the way from one price to the next. It only depends on the two prices, never
        /// on how many orders it takes, so nobody gains from cutting an order up or from pushing a price back and forth.
        /// </summary>
        /// <param name="worth">What the makers count on. All distances are from here.</param>
        /// <param name="usual">A normal day's move.</param>
        /// <param name="normal">What trades on a normal day.</param>
        /// <param name="depth">How many of them are around at this hour.</param>
        /// <param name="undoes">True if somebody's orders moved the price and this one takes it back. Most of the same people then
        /// deal at the same prices. An old price that nobody pushed is no reason to sell for less than something is worth, or to pay more.</param>
        public static long Between(long from, long to, long worth, Fix usual, long normal, Fix depth, bool undoes)
        {
            if (!undoes) (from, to) = to > from ? (Math.Max(from, worth), Math.Max(to, worth)) : (Math.Min(from, worth), Math.Min(to, worth));
            return from == to ? 0 : Math.Max(1, Math.Abs(Until(to, worth, usual, normal, undoes ? depth * WayBack : depth) - Until(from, worth, usual, normal, undoes ? depth * WayBack : depth)));
        }

        private static long Until(long price, long worth, Fix usual, long normal, Fix depth)
        {
            Fix moves = Fix.Min(Furthest, Fix.Ratio(Math.Abs(price - worth), worth) / (usual * PerDay));
            long all = WideMath.MulDiv(normal, (moves * moves * depth).Raw, Fix.Scale);
            return price < worth ? -all : all;
        }

        /// <summary>
        /// What holding a number of days of normal trade does to a price, in normal days' moves. It is the same on the way in
        /// and out, and always less than buying or selling as much at once costs, so there is nothing to gain from pushing.
        /// </summary>
        public static Fix Pressure(Fix days)
        {
            Fix size = days < Fix.Zero ? -days : days, moves = Lasting * (FixMath.Sqrt(Fix.One + size) - Fix.One);
            return days < Fix.Zero ? -moves : moves;
        }
    }
}
