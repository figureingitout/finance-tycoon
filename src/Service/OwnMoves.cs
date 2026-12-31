using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>One order of the player that moved a price a lot, in words, and how far it moved it, in hundredths of a percent.</summary>
    public readonly struct OwnMove
    {
        public int Size { get; }
        public string Words { get; }
        public OwnMove(int size, string words) => (Size, Words) = (size, words);
    }

    /// <summary>
    /// The player's own orders that moved a price by one percent or more since somebody last asked. Not part of the run and not saved:
    /// only the game report reads it, to see whether large orders move prices as they should.
    /// </summary>
    public sealed class OwnMoves
    {
        /// <summary>In hundredths of a percent.</summary>
        public const int Least = 100;
        private const int Most = 50;

        private readonly GameWorld _world;
        private readonly List<OwnMove> _moves = new List<OwnMove>();

        internal OwnMoves(GameWorld world) { _world = world; }

        internal void Add(PushedPrice push)
        {
            if (push.Before <= 0) return;
            long size = WideMath.MulDiv(Math.Abs(push.After - push.Before), 10_000, push.Before);
            if (size < Least) return;
            Sim.Markets.Listing book = _world.Exchange.Listings[push.Listing];
            string day = Fix.Ratio(push.Shares, Math.Max(1, book.NormalVolume)).ToDecimal().ToString("0.00", CultureInfo.InvariantCulture);
            string moved = (push.After > push.Before ? "+" : "-") + (size / 100m).ToString("0.0", CultureInfo.InvariantCulture) + "%";
            if (_moves.Count >= Most) _moves.RemoveAt(0);
            _moves.Add(new OwnMove((int)Math.Min(size, int.MaxValue), _world.Today.Words + " " + _world.Hour.ToString("00", CultureInfo.InvariantCulture) + ":" + _world.Minute.ToString("00", CultureInfo.InvariantCulture) + ", " + Name(push.Listing)
                + ", " + (push.Buying ? "bought " : "sold ") + push.Shares.ToString("N0", CultureInfo.InvariantCulture) + " (" + day + " usual days), " + Price(push.Before) + " to " + Price(push.After) + ", " + moved));
        }

        /// <summary>What there is to tell, which is then forgotten.</summary>
        public IReadOnlyList<OwnMove> Take()
        {
            if (_moves.Count == 0) return Array.Empty<OwnMove>();
            OwnMove[] taken = _moves.ToArray();
            _moves.Clear();
            return taken;
        }

        /// <summary>Names the player made up stay out of reports.</summary>
        private string Name(int listing) => _world.Companies.At(listing) is Company company && company.OwnSettings ? "a company the player founded" : _world.NameOf(listing);

        private static string Price(long price) => (price / 10_000m).ToString("0.00##", CultureInfo.InvariantCulture);
    }
}
