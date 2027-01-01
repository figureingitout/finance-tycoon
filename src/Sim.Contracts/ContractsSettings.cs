using System.Collections.Generic;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Contracts
{
    public enum ContractKind
    {
        /// <summary>A country's money, priced in dollars. It never ends and pays or costs interest every day.</summary>
        Currency = 1,
        Good = 2,

        /// <summary>All listed companies together.</summary>
        Market = 3,

        /// <summary>The companies in one fund.</summary>
        Fund = 4,

        /// <summary>100 less the Central Bank's base rate.</summary>
        BaseRate = 5,

        /// <summary>100 less what the government pays for ten years.</summary>
        LongRate = 6,
    }

    /// <summary>What a country calls its money.</summary>
    public sealed class MoneySettings
    {
        public string One = "";
        public string Many = "";

        /// <summary>What stands before an amount, such as "€".</summary>
        public string Sign = "";

        /// <summary>What one of it costs in dollars at the start of the era.</summary>
        public Fix Dollars = Fix.One;
    }

    /// <summary>One country with money of its own, or several that share theirs, from the era pack. Rates are yearly fractions.</summary>
    public sealed class CountrySettings
    {
        public string Id = "";
        public string Name = "";
        public string About = "";
        public MoneySettings Money = new MoneySettings();
        public Fix BaseRate;
        public Fix Inflation;
        public Fix InflationTarget;
        public Fix NeutralRealRate;

        /// <summary>Exports less imports, as a part of everything the country makes in a year.</summary>
        public Fix TradeBalance;

        /// <summary>How far the currency moves in a normal year.</summary>
        public Fix Swing;

        /// <summary>From -1 to 1. Above zero the currency falls when the world gets worried, below zero it rises.</summary>
        public Fix Worry;

        /// <summary>How unsteady spending and prices are at home, where 1 is like the player's country.</summary>
        public Fix Unrest;

        /// <summary>The chance of a crash in a calm year.</summary>
        public Fix CrashChance;

        /// <summary>The money has a fixed price in dollars, so its Central Bank does what the one at home does. Nobody trades it.</summary>
        public bool FollowsDollar;

        /// <summary>Goods the country lives from. A share of 0.2 moves the currency by 2% when that price moves by 10%.</summary>
        public readonly List<GoodLink> Goods = new List<GoodLink>();
    }

    public readonly struct GoodLink
    {
        public readonly int Good;
        public readonly Fix Share;

        public GoodLink(int good, Fix share)
        {
            Good = good;
            Share = share;
        }
    }

    /// <summary>What one contract stands for and how much of its value must be put down.</summary>
    public sealed class ContractSettings
    {
        public string Id = "";
        public string Name = "";
        public string Ticker = "";
        public string About = "";

        /// <summary>What the price is for, such as "10 barrels" or "100 euros".</summary>
        public string PricedPer = "";

        /// <summary>What one micro contract covers in all, such as "100 barrels", and what a contract of the usual size covers.</summary>
        public string Covers = "";
        public string FullCovers = "";
        public ContractKind Kind;

        /// <summary>The good or the country, by its place in the era pack.</summary>
        public int Of = -1;

        /// <summary>The fund whose companies count.</summary>
        public string FundId = "";

        /// <summary>For goods: how many units the price is for. Not used by others.</summary>
        public Fix Quote = Fix.One;

        /// <summary>The first price of a currency or a fund index, in ten-thousandths of a dollar.</summary>
        public long Price;

        /// <summary>How many times the price one micro contract is worth.</summary>
        public int Size = 1;

        /// <summary>A contract of the usual size is this many micro contracts. Everything is counted in micro contracts.</summary>
        public int Full = 1;

        /// <summary>The price moves in steps of this many ten-thousandths of a dollar. Traders call one step a tick.</summary>
        public long Step = 100;

        /// <summary>How many end dates trade at once. 0 for something that never ends.</summary>
        public int Months;

        /// <summary>How far the price moves in a normal year.</summary>
        public Fix Swing;

        /// <summary>The part of its full value that a new position needs, and what must stay.</summary>
        public Fix ToOpen;
        public Fix ToKeep;

        /// <summary>What changes hands on a normal day at the start of the era.</summary>
        public Money Daily;
    }

    /// <summary>Weights for what the public would forecast. Made with "tycoon forecasts", never by hand.</summary>
    public sealed class ForecastTables
    {
        /// <summary>Facts about a good, in this order: 1, price, store, price abroad, stopped makers, economy, price of inputs, and then how far the
        /// price, the store and the inputs moved in each of these numbers of days. Deliveries come in turns, so one number of days is not enough.</summary>
        public static readonly int[] PriceDays = { 2, 4, 7, 14, 20 }, StoreDays = { 1, 2, 7, 14 }, InputDays = { 2, 7, 20 };
        public const int GoodFacts = 19;
        public static readonly int[] GoodDays = { 15, 45, 90, 180 };

        /// <summary>Facts about interest rates: 1, base rate, the move expected next, where the rate is heading, expected inflation, economy, growth, then how far the base rate, inflation and joblessness moved since the last figure and since three figures ago.</summary>
        public const int RateFacts = 13;
        public const int MostMeetings = 9;
        public static readonly int[] LongRateDays = { 30, 90, 180 };

        /// <summary>Facts about shares: 1, what analysts think they are worth and what they traded at lately, both compared with the last trades.</summary>
        public const int ShareFacts = 3;

        /// <summary>By contract, then hour of trading, then fact. Empty for contracts that are not about shares.</summary>
        public readonly List<List<List<Fix>>> Shares = new List<List<List<Fix>>>();

        /// <summary>By good, then days ahead, then fact.</summary>
        public readonly List<List<List<Fix>>> Goods = new List<List<List<Fix>>>();

        /// <summary>By the number of rate decisions ahead, from 1, then fact.</summary>
        public readonly List<List<Fix>> BaseRate = new List<List<Fix>>();
        public readonly List<List<Fix>> LongRate = new List<List<Fix>>();
    }

    public sealed class ContractsSettings
    {
        public readonly List<CountrySettings> Countries = new List<CountrySettings>();
        public readonly List<ContractSettings> Contracts = new List<ContractSettings>();
        public ForecastTables Forecasts = new ForecastTables();

        /// <summary>What the broker keeps of the interest on a currency, a year.</summary>
        public Fix CurrencyFee;
    }
}
