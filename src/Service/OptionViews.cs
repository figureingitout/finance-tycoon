using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Service
{
    /// <summary>One day on which options end.</summary>
    public sealed class OptionDayView
    {
        public GameDate Date;
        public int Days;

        /// <summary>How far the share usually gets from today's price up to that day, up or down.</summary>
        public Fix Swing;
    }

    /// <summary>One option on the list. Prices are for one share, in ten-thousandths of a dollar.</summary>
    public sealed class OptionLineView
    {
        public long Strike;
        public long Buy;

        /// <summary>What a seller gets, or 0 when nobody pays anything for it.</summary>
        public long Sell;

        /// <summary>How far it moves when the share moves by a dollar. Below zero for a put.</summary>
        public Fix Moves;

        /// <summary>The chance that it is worth using on its last day.</summary>
        public Fix Chance;

        /// <summary>The contracts the player holds, below zero if sold.</summary>
        public long Held;
    }

    /// <summary>The options on one share or fund.</summary>
    public sealed class OptionChainView
    {
        public QuoteView Quote = new QuoteView();

        /// <summary>Why there are none, or empty.</summary>
        public string Why = "";
        public bool IsOpen;
        public List<OptionDayView> Days { get; } = new List<OptionDayView>();

        /// <summary>The day and the side that the list is about.</summary>
        public GameDate Day;
        public bool Call;
        public List<OptionLineView> Lines { get; } = new List<OptionLineView>();
        public List<OptionHoldingView> Held { get; } = new List<OptionHoldingView>();

        /// <summary>When the company next reports, if that is before the day the list is about.</summary>
        public GameDate Results;
        public bool HasResults;
    }

    /// <summary>Options that the player holds, or has sold.</summary>
    public sealed class OptionHoldingView
    {
        public string Id = "";
        public string Name = "";
        public bool Call;
        public long Strike;
        public GameDate LastDay;
        public int Days;

        /// <summary>Below zero for options sold.</summary>
        public long Contracts;

        /// <summary>What was paid for them, or what selling them brought in.</summary>
        public Money Cost;

        /// <summary>What they are worth, or what it would take to buy them back.</summary>
        public Money Value;
        public Money Gain;
        public GameDate Opened;

        /// <summary>The price of the share, and what one share's part of the option would bring if it were used now.</summary>
        public long Price;
        public long UsedNow;

        /// <summary>What all of them gain or lose when the share rises by a dollar.</summary>
        public Money Moves;

        /// <summary>The chance that they are used on their last day.</summary>
        public Fix Chance;

        /// <summary>For sold calls, true if shares the player owns stand behind all of them.</summary>
        public bool IsCovered;
        public bool IsUp => Gain >= Money.Zero;
    }

    /// <summary>An order for options that waits.</summary>
    public sealed class OptionOrderView
    {
        public long Number;
        public string Id = "";
        public string Name = "";
        public List<(bool Call, long Strike, GameDate LastDay, long Contracts)> Legs { get; } = new List<(bool, long, GameDate, long)>();
        public long Sets;

        /// <summary>The most to pay for one share's part, or below zero for the least to get. In ten-thousandths of a dollar.</summary>
        public long Limit;
        public bool Lasting;
    }

    /// <summary>One line of what became of options.</summary>
    public sealed class OptionPastView
    {
        public GameDate Date;
        public OptionAct Act;
        public string Id = "";
        public string Name = "";
        public bool Call;
        public long Strike;
        public GameDate LastDay;
        public long Contracts;
        public Money Paid;
        public Money Gain;
        public bool InMoney;
    }

    /// <summary>What an order for options would do, and what could come of it by the last day.</summary>
    public sealed class OptionDealView
    {
        /// <summary>Why it cannot be sent now, or empty.</summary>
        public string Why = "";

        /// <summary>True if it can wait for a price even though it cannot be done now.</summary>
        public bool CanWait;

        /// <summary>What it costs in all, or brings in when below zero.</summary>
        public Money Net;

        /// <summary>The part of that which is there because the order is large.</summary>
        public Money Push;
        public long PriceAfter;

        /// <summary>How much more money must stay in the account.</summary>
        public Money Deposit;

        /// <summary>Money in the account that is free for options.</summary>
        public Money Free;

        /// <summary>Contracts of each part that the player already has, below zero if sold.</summary>
        public List<long> Held { get; } = new List<long>();

        /// <summary>The most it can lose or win if it is kept to the last day. Without a limit, the flag is set.</summary>
        public Money MostLoss, MostGain;
        public bool EndlessLoss, EndlessGain;

        /// <summary>True if free shares of the player stand behind every call it sells.</summary>
        public bool IsCovered;

        /// <summary>The prices at which it neither wins nor loses on the last day.</summary>
        public List<long> Even { get; } = new List<long>();
        public Fix Chance;

        /// <summary>What it gains or loses at once when the share rises by a dollar.</summary>
        public Money Moves;

        /// <summary>The result on the last day at a row of prices.</summary>
        public List<(long Price, Money Result)> Results { get; } = new List<(long, Money)>();
    }
}
