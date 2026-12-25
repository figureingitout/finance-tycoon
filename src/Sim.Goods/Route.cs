using System.Collections.Generic;
using Tycoon.Sim.Core;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tycoon.Tests")]

namespace Tycoon.Sim.Goods
{
    /// <summary>A route on one day: how busy and how dear it is, and whether something is in the way.</summary>
    public sealed class Route
    {
        internal const int WeeksKept = 104;
        private readonly List<long> _weeks = new List<long>();

        internal Route(int index, RouteSettings settings)
        {
            Index = index;
            Settings = settings;
        }

        public int Index { get; }
        public RouteSettings Settings { get; }

        /// <summary>Today's price against normal, without general inflation.</summary>
        public Fix Rate { get; internal set; } = Fix.One;

        /// <summary>Kilograms sent today and on a usual day of late.</summary>
        public long Sent { get; internal set; }
        public long Traffic { get; internal set; }

        /// <summary>Kilograms that people sent since the last daily step. Traders find that much less room.</summary>
        public long Asked { get; internal set; }

        /// <summary>The share of its room that cannot be used, until <see cref="BlockedUntil"/>.</summary>
        public Fix Blocked { get; internal set; }
        public GameDate BlockedUntil { get; internal set; }

        /// <summary>By how many days that made loads late.</summary>
        public int Delay { get; internal set; }

        /// <summary>The rate at the end of each week in ten-thousandths, oldest first.</summary>
        public IReadOnlyList<long> Weeks => _weeks;

        internal void Record()
        {
            if (_weeks.Count == WeeksKept) _weeks.RemoveAt(0);
            _weeks.Add(Rate.Raw / (Fix.Scale / Good.HistoryScale));
        }

        internal void Sync(StateSync s)
        {
            Rate = s.Value("rate", Rate);
            Sent = s.Value("sent", Sent);
            Traffic = s.Value("traffic", Traffic);
            Asked = s.Value("asked", Asked);
            Blocked = s.Value("blocked", Blocked);
            BlockedUntil = s.Value("blocked_until", BlockedUntil);
            Delay = s.Value("delay", Delay);
            s.Packed("weeks", _weeks);
        }
    }

    /// <summary>One load on its way from one region to another.</summary>
    public sealed class Shipment
    {
        /// <summary>Zero for the loads of traders, who send thousands.</summary>
        public int Number { get; internal set; }
        public int Good { get; internal set; }

        /// <summary>Thousandths of a unit.</summary>
        public long Amount { get; internal set; }
        public int Route { get; internal set; }

        /// <summary>True when it goes from the route's second region to its first.</summary>
        public bool Back { get; internal set; }
        public GameDate Left { get; internal set; }
        public GameDate Arrives { get; internal set; }

        /// <summary>Days that trouble on the route has added.</summary>
        public int Late { get; internal set; }

        /// <summary>The person who owns it, or null for traders.</summary>
        public ActorId? Owner { get; internal set; }

        /// <summary>The account that pays for storage at the end.</summary>
        public int PaysFrom { get; internal set; }

        /// <summary>The business it is for, or zero when the owner keeps it.</summary>
        public int Firm { get; internal set; }

        /// <summary>The owner's own business that carries it, or zero for the usual carrier.</summary>
        public int Carrier { get; internal set; }

        /// <summary>What the goods and the trip have cost.</summary>
        public Money Cost { get; internal set; }

        internal static Shipment Sync(StateSync s, Shipment load)
        {
            load ??= new Shipment();
            load.Number = s.Value("number", load.Number);
            load.Good = s.Value("good", load.Good);
            load.Amount = s.Value("amount", load.Amount);
            load.Route = s.Value("route", load.Route);
            load.Back = s.Value("back", load.Back);
            load.Left = s.Value("left", load.Left);
            load.Arrives = s.Value("arrives", load.Arrives);
            load.Late = s.Value("late", load.Late);
            long owner = s.Value("owner", load.Owner?.Value ?? -1);
            load.Owner = owner < 0 ? (ActorId?)null : new ActorId(owner);
            load.PaysFrom = s.Value("pays_from", load.PaysFrom);
            load.Firm = s.Value("firm", load.Firm);
            load.Carrier = s.Value("carrier", load.Carrier);
            load.Cost = s.Value("cost", load.Cost);
            return load;
        }
    }
}
