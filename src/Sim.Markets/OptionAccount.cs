using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    /// <summary>What the professionals who make prices for options say about one of them.</summary>
    public readonly struct OptionQuote
    {
        /// <summary>What it is worth for one share, in ten-thousandths of a dollar.</summary>
        public readonly long Value;

        /// <summary>How far it moves when the share moves by a dollar.</summary>
        public readonly Fix Delta;

        /// <summary>How much more than that a buyer pays, and how much less a seller gets.</summary>
        public readonly long Gap;

        public OptionQuote(long value, Fix delta, long gap)
        {
            Value = value;
            Delta = delta;
            Gap = gap;
        }
    }

    /// <summary>One part of an order for options: so many contracts of one kind, below zero to sell them.</summary>
    public readonly struct OptionLeg
    {
        public readonly OptionSeries Series;
        public readonly long Contracts;

        public OptionLeg(OptionSeries series, long contracts)
        {
            Series = series;
            Contracts = contracts;
        }
    }

    /// <summary>Options that one player holds, or has sold and still answers for.</summary>
    public sealed class OptionPosition
    {
        public OptionSeries Series { get; internal set; }

        /// <summary>Below zero for options sold.</summary>
        public long Contracts { get; internal set; }

        /// <summary>What was paid for them, or what selling them brought in.</summary>
        public Money Cost { get; internal set; }
        public GameDate Opened { get; internal set; }

        internal static OptionPosition Sync(StateSync s, OptionPosition p)
        {
            p ??= new OptionPosition();
            p.Series = SyncSeries(s, p.Series);
            p.Contracts = s.Value("contracts", p.Contracts);
            p.Cost = s.Value("cost", p.Cost);
            p.Opened = s.Value("opened", p.Opened);
            return p;
        }

        internal static OptionSeries SyncSeries(StateSync s, OptionSeries series)
        {
            int listing = s.Value("listing", series.Listing);
            bool call = s.Value("call", series.Call);
            long strike = s.Value("strike", series.Strike);
            return new OptionSeries(listing, call, strike, s.Value("last_day", series.LastDay));
        }
    }

    /// <summary>An order for one to four kinds of options at one price for all together, which waits until somebody agrees to it.</summary>
    public sealed class OptionOrder
    {
        public long Number { get; internal set; }

        /// <summary>What one set is made of. All of it is about the same share.</summary>
        public List<OptionLeg> Legs { get; } = new List<OptionLeg>();
        public long Sets { get; internal set; }

        /// <summary>The most to pay for one set, or below zero for the least to get.</summary>
        public Money Limit { get; internal set; }

        /// <summary>True if it stays until cancelled.</summary>
        public bool Lasting { get; internal set; }
        public GameDate Placed { get; internal set; }
        public int Listing => Legs[0].Series.Listing;

        internal static OptionOrder Sync(StateSync s, OptionOrder o)
        {
            o ??= new OptionOrder();
            o.Number = s.Value("number", o.Number);
            s.List("legs", o.Legs, (x, leg) => new OptionLeg(OptionPosition.SyncSeries(x, leg.Series), x.Value("contracts", leg.Contracts)));
            o.Sets = s.Value("sets", o.Sets);
            o.Limit = s.Value("limit", o.Limit);
            o.Lasting = s.Value("lasting", o.Lasting);
            o.Placed = s.Value("placed", o.Placed);
            if (s.Loading && o.Legs.Count == 0) throw new ArgumentException("An order for options is empty.");
            return o;
        }
    }

    public enum OptionAct
    {
        Bought = 1,
        Sold = 2,

        /// <summary>The player used them, or they were used at the closing bell of their last day.</summary>
        Used = 3,

        /// <summary>Whoever bought them from the player used them.</summary>
        Assigned = 4,

        /// <summary>They ended worthless.</summary>
        Expired = 5,

        /// <summary>They were settled in money.</summary>
        PaidOut = 6,
    }

    /// <summary>One line of the history of options.</summary>
    public sealed class OptionRecord
    {
        public GameDate Date { get; internal set; }
        public int Hour { get; internal set; }
        public OptionAct Act { get; internal set; }
        public OptionSeries Series { get; internal set; }
        /// <summary>When options end, below zero for options that the player had sold.</summary>
        public long Contracts { get; internal set; }

        /// <summary>What was paid, or got when below zero.</summary>
        public Money Paid { get; internal set; }

        /// <summary>Profit or loss on whatever this closed.</summary>
        public Money Gain { get; internal set; }

        /// <summary>True if money changed hands in place of the shares.</summary>
        public bool InMoney { get; internal set; }

        internal static OptionRecord Sync(StateSync s, OptionRecord r)
        {
            r ??= new OptionRecord();
            r.Date = s.Value("date", r.Date);
            r.Hour = s.Value("hour", r.Hour);
            r.Act = (OptionAct)s.Value("act", (int)r.Act);
            r.Series = OptionPosition.SyncSeries(s, r.Series);
            r.Contracts = s.Value("contracts", r.Contracts);
            r.Paid = s.Value("paid", r.Paid);
            r.Gain = s.Value("gain", r.Gain);
            r.InMoney = s.Value("in_money", r.InMoney);
            return r;
        }
    }

    /// <summary>What an order for options would do if it went out now.</summary>
    public readonly struct OptionDeal
    {
        public readonly OptionOutcome Outcome;

        /// <summary>What the player pays in all, or gets when below zero.</summary>
        public readonly Money Net;

        /// <summary>The part of it that is there because whoever takes the other side has to buy or sell shares at once.</summary>
        public readonly Money Push;

        /// <summary>The shares that they buy, below zero if they sell.</summary>
        public readonly long Hedge;

        /// <summary>Where that leaves the price of the share.</summary>
        public readonly long PriceAfter;

        /// <summary>How much more of the player's own money must stay in the account than before. Below zero when it sets some free.</summary>
        public readonly Money Deposit;

        public OptionDeal(OptionOutcome outcome, Money net = default, Money push = default, long hedge = 0, long priceAfter = 0, Money deposit = default)
        {
            Outcome = outcome;
            Net = net;
            Push = push;
            Hedge = hedge;
            PriceAfter = priceAfter;
            Deposit = deposit;
        }

        internal OptionDeal With(OptionOutcome outcome) => new OptionDeal(outcome, Net, Push, Hedge, PriceAfter, Deposit);
    }

    public enum OptionOutcome
    {
        Done = 0,

        /// <summary>The order waits for its price.</summary>
        Waiting = 1,
        BadAmount = 2,

        /// <summary>No such option is on offer.</summary>
        NotOffered = 3,
        MarketClosed = 4,
        Halted = 5,
        NotEnoughMoney = 6,

        /// <summary>The loss could be larger than what the account holds back, which needs a margin account.</summary>
        NeedsMargin = 7,

        /// <summary>More than anyone may hold.</summary>
        TooLarge = 8,

        /// <summary>Nobody could trade the shares that stand behind so many options.</summary>
        NobodyThere = 9,
        BrokerIsSelling = 10,
        TooManyPositions = 11,

        /// <summary>It is worth more than using it now would bring, or there is nothing to use.</summary>
        NothingToUse = 12,
        NotEnoughShares = 13,
    }
}
