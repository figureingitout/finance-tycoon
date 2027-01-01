using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Property
{
    /// <summary>An owner who wants to sell and calls somebody they trust before putting up a sign.</summary>
    public sealed class OwnersCall
    {
        public int Lot;
        public Money Price;
        public GameDate Until;

        internal static OwnersCall Sync(StateSync s, OwnersCall item)
        {
            item ??= new OwnersCall();
            item.Lot = s.Value("lot", item.Lot);
            item.Price = s.Value("price", item.Price);
            item.Until = s.Value("until", item.Until);
            return item;
        }
    }

    /// <summary>Buildings that somebody hears of before everybody else.</summary>
    public sealed partial class Estate
    {
        public const int CallDays = 30;
        private const int CallTries = 60;
        private readonly List<OwnersCall> _calls = new List<OwnersCall>();

        public IReadOnlyList<OwnersCall> Calls => _calls;
        public OwnersCall? CallOf(int lot) => _calls.Find(item => item.Lot == lot && _today < item.Until);

        /// <summary>True for a lot with one price for everybody, about which nobody bargains.</summary>
        public bool IsFixed(int lot) => LeasebackOf(lot) != null || CallOf(lot) != null;

        /// <summary>What tenants think of an owner: how much of their buildings stands empty, compared with others.</summary>
        public Func<ActorId, Fix> TenantsStay { get; set; } = owner => Fix.One;

        /// <summary>Looks for a building in a city whose owner wants to sell it to one person. The price is a little below what it is worth, and nobody bargains about it.</summary>
        /// <param name="least">The building is worth at least this much.</param>
        /// <param name="most">And at most this much.</param>
        public OwnersCall? CallAbout(int city, Money least, Money most, Rng rng, Func<int, bool> isTaken)
        {
            _calls.RemoveAll(item => _today >= item.Until);
            int first = _map.Cities[city].First;
            for (int left = CallTries; left > 0; left--)
            {
                IReadOnlyList<Lot> lots = Lots.In(first + (int)rng.NextBelow(MapSettings.PerCity));
                Holding holding = Of(lots[(int)rng.NextBelow(lots.Count)]);
                if (KindOf(holding) == null || holding.Owner != null || isTaken(holding.Lot) || AuctionOf(holding.Lot) != null || OwnerKnown?.Invoke(holding.Lot) != null || HasSign(holding)) continue;
                Money value = ValueOf(holding);
                if (value < least || value > most) continue;
                var call = new OwnersCall { Lot = holding.Lot, Price = Rounded(value * Fix.Ratio(94 + rng.NextBelow(4), 100)), Until = _today.AddDays(CallDays) };
                _calls.Add(call);
                return call;
            }
            return null;
        }
    }
}
