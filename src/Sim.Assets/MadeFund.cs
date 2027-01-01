using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Assets
{
    /// <summary>How an asset manager spreads a fund's money over what is inside.</summary>
    public enum MixWay
    {
        /// <summary>The same amount of money in each.</summary>
        Equal = 1,

        /// <summary>More money in larger companies.</summary>
        BySize = 2,

        /// <summary>The parts that its manager wrote down.</summary>
        Own = 3,
    }

    /// <summary>What belongs into a fund, and how much of each.</summary>
    public sealed class Mix
    {
        /// <summary>All parts together, in hundredths of a percent.</summary>
        public const int Whole = 10_000;

        public MixWay Way { get; internal set; } = MixWay.Equal;

        /// <summary>Companies and funds, by their place on the exchange.</summary>
        public List<long> Listings { get; } = new List<long>();

        /// <summary>For <see cref="MixWay.Own"/>, the part of each in hundredths of a percent. Empty otherwise.</summary>
        public List<long> Parts { get; } = new List<long>();

        public Mix() { }

        public Mix(MixWay way, IEnumerable<long> listings, IEnumerable<long>? parts = null)
        {
            Way = way;
            Listings.AddRange(listings);
            if (parts != null && way == MixWay.Own) Parts.AddRange(parts);
        }

        public bool IsSame(Mix other)
        {
            if (Way != other.Way || Listings.Count != other.Listings.Count || Parts.Count != other.Parts.Count) return false;
            for (int i = 0; i < Listings.Count; i++) if (Listings[i] != other.Listings[i]) return false;
            for (int i = 0; i < Parts.Count; i++) if (Parts[i] != other.Parts[i]) return false;
            return true;
        }

        /// <summary>Takes one out. Its part is shared out among the others when the fund is next balanced.</summary>
        internal bool Drop(int listing)
        {
            int at = Listings.IndexOf(listing);
            if (at < 0) return false;
            Listings.RemoveAt(at);
            if (Parts.Count > at) Parts.RemoveAt(at);
            return true;
        }

        internal void Sync(StateSync s)
        {
            Way = (MixWay)s.Value("way", (int)Way);
            s.Packed("listings", Listings);
            s.Packed("parts", Parts);
        }
    }

    /// <summary>What a dollar in a fund grew to, with everything the fund paid out put back into it.</summary>
    public sealed class Track
    {
        /// <summary>How many months are kept.</summary>
        public const int MonthsKept = 600;

        internal long Last;
        internal long Paid;
        public Fix Grown { get; internal set; } = Fix.One;

        internal void Count(long value)
        {
            if (Last > 0) Grown = Fix.FromRaw(WideMath.MulDiv(Grown.Raw, value + Paid, Last));
            Last = value;
            Paid = 0;
        }

        internal void Resize(int parts, bool merged)
        {
            Last = merged ? Last * parts : Last / parts;
            Paid = merged ? Paid * parts : Paid / parts;
        }

        internal void Sync(StateSync s)
        {
            Last = s.Value("last", Last);
            Paid = s.Value("paid", Paid);
            Grown = s.Value("grown", Grown);
        }
    }

    /// <summary>What is special about a fund that a person made.</summary>
    public sealed class MadeFund
    {
        /// <summary>Who decides about it, or nobody when their business was sold.</summary>
        public ActorId Owner { get; internal set; } = new ActorId(-1);

        /// <summary>The name of the asset manager that runs it.</summary>
        public string House { get; internal set; } = "";
        public GameDate Born { get; internal set; }

        /// <summary>True once everyone was paid out. It stays in the list, so that old trades still have a name.</summary>
        public bool IsOver { get; internal set; }

        /// <summary>True from the decision to close it until the next close, when everyone is paid out.</summary>
        public bool IsClosing { get; set; }

        /// <summary>What belongs into it, and what will from the next close on.</summary>
        public Mix Mix { get; internal set; } = new Mix();
        public Mix? Next { get; internal set; }

        /// <summary>What a dollar grew to since the first day, here and in the fund of the whole market.</summary>
        public Track Track { get; } = new Track();
        public Fix MarketAtBirth { get; internal set; } = Fix.One;

        /// <summary>Both on the first of each month, in billionths.</summary>
        public List<long> Months { get; } = new List<long>();
        public List<long> MarketMonths { get; } = new List<long>();

        /// <summary>The fee that was taken out of the fund and not handed over yet, and what of it came from other people.</summary>
        public Money FeeDue { get; set; }

        /// <summary>All fees so far.</summary>
        public Money Fees { get; set; }

        /// <summary>What other people brought and took this month and in the month before.</summary>
        public Money Came { get; set; }
        public Money Went { get; set; }
        public Money CameBefore { get; internal set; }
        public Money WentBefore { get; internal set; }

        /// <summary>The largest amount of other people's money that its owner was told of.</summary>
        public Money Told { get; set; }

        /// <summary>The part that lies idle as cash, because the fund already owns as much of some companies as it may.</summary>
        public Fix Idle { get; internal set; }

        // Worked out at each close from what is inside: the part that is shares, how wide its makers quote, how far it moves on a
        // normal day, and how many units could be made or taken apart in a day without moving the shares inside much.
        internal Fix InShares, Gap, Swing;
        internal long Depth;

        internal void Sync(StateSync s)
        {
            Owner = new ActorId(s.Value("owner", Owner.Value));
            House = s.Value("house", House);
            Born = s.Value("born", Born);
            IsOver = s.Value("over", IsOver);
            IsClosing = s.Value("closing", IsClosing);
            s.Group("mix", Mix.Sync);
            bool changes = s.Value("changes", Next != null);
            if (changes) s.Group("next", (Next ??= new Mix()).Sync);
            s.Group("track", Track.Sync);
            MarketAtBirth = s.Value("market_at_birth", MarketAtBirth);
            s.Packed("months", Months);
            s.Packed("market_months", MarketMonths);
            FeeDue = s.Value("fee_due", FeeDue);
            Fees = s.Value("fees", Fees);
            Came = s.Value("came", Came);
            Went = s.Value("went", Went);
            CameBefore = s.Value("came_before", CameBefore);
            WentBefore = s.Value("went_before", WentBefore);
            Told = s.Value("told", Told);
            Idle = s.Value("idle", Idle);
            InShares = s.Value("in_shares", InShares);
            Gap = s.Value("gap", Gap);
            Swing = s.Value("swing", Swing);
            Depth = s.Value("depth", Depth);
        }
    }
}
