using System.Collections.Generic;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Service
{
    /// <summary>What a future or a currency stands for, and what holding one contract takes.</summary>
    public sealed class ContractView
    {
        public ContractKind Kind;

        /// <summary>What the price is for, such as "barrel", and what one micro contract covers, such as "100 barrels".</summary>
        public string PricedPer = "";
        public string Covers = "";

        /// <summary>What a contract of the usual size covers. The other figures here are for one micro contract.</summary>
        public string FullCovers = "";

        /// <summary>The full value of one micro contract, what a new one needs as a deposit, and what must stay.</summary>
        public Money Full;
        public Money ToOpen;
        public Money ToKeep;
        public Fix ToOpenPart;
        public Fix ToKeepPart;

        /// <summary>What one contract gains or loses when the price moves by 1%.</summary>
        public Money OnePercent;

        /// <summary>The price today of what the future is about, in the same units. The future's own price is for its last day.</summary>
        public long Spot;
        public GameDate Ends;

        /// <summary>The name of the good or share fund it is about, or empty.</summary>
        public string SubjectName = "";

        /// <summary>The most contracts one player may hold.</summary>
        public long Most;

        /// <summary>For futures on interest rates: the rate that the price stands for.</summary>
        public Fix Rate;

        /// <summary>The same thing with other end dates, soonest first.</summary>
        public List<QuoteView> Others { get; } = new List<QuoteView>();

        /// <summary>Only for currencies.</summary>
        public ForeignCountryView? Country;

        /// <summary>For currencies: a day of interest on one contract, for someone who owns it and for someone who sold it short. Below zero for a cost.</summary>
        public Money DayInterest;
        public Money DayInterestShort;
    }

    /// <summary>Another country, as everybody can read about it.</summary>
    public sealed class ForeignCountryView
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public string CurrencyId = "";
        public string Currency = "";
        public long Price;
        public Fix MonthChange;
        public Fix BaseRate;
        public Fix HomeRate;
        public Fix Inflation;
        public Fix HomeInflation;

        /// <summary>What it sells abroad less what it buys, as a part of all it makes.</summary>
        public Fix TradeBalance;

        /// <summary>How much dearer the country is than at the start, seen from here. Below zero for cheaper.</summary>
        public Fix Dearness;
        public GameDate NextDecision;
        public GameDate LastChange;

        /// <summary>The goods it lives from.</summary>
        public List<string> Goods { get; } = new List<string>();

        /// <summary>True if its currency has a real chance of a crash.</summary>
        public bool CanCrash;
    }

    /// <summary>What an order would change, before it is sent.</summary>
    public sealed class TradePreview
    {
        /// <summary>The full value at the price asked about.</summary>
        public Money Value;

        /// <summary>The player's own money that it ties up.</summary>
        public Money OwnMoney;

        /// <summary>True if the account borrows, sells short or trades on a deposit after this order.</summary>
        public bool IsLeveraged;

        /// <summary>What the account's own money would be, and the least the broker accepts for everything held then.</summary>
        public Money Backing;
        public Money MustKeep;

        /// <summary>What can still be bought of the same thing afterwards.</summary>
        public Money PowerLeft;

        /// <summary>The price of this one at which the broker calls, if nothing else moves. 0 if no price does that.</summary>
        public long CallPrice;

        /// <summary>The price at which the broker stops waiting and closes positions at once, or 0.</summary>
        public long ClosePrice;

        /// <summary>The full value of the whole position compared with the player's own money, such as 20 for twenty times.</summary>
        public Fix Times;
    }
}
