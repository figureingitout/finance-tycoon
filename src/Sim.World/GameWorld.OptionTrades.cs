using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>What the professionals ask for options, which ones they offer, and what people do with them.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>
        /// How much more than its value an option costs to buy, as a part of what it is worth beyond using it now. The busier
        /// the share, the less. By how much money its shares change hands for on a normal day.
        /// </summary>
        private static readonly (long Trade, Fix Part)[] OptionGaps =
        {
            (1_000_000_000, Fix.Ratio(2, 100)), (100_000_000, Fix.Ratio(3, 100)), (10_000_000, Fix.Ratio(5, 100)), (0, Fix.Ratio(8, 100)),
        };
        private static readonly Fix HotOptionGap = Fix.Ratio(7, 100);

        /// <summary>What stands behind a sold option covers this many ordinary days at once, between these two parts of the share's price.</summary>
        private static readonly Fix RiskDays = Fix.FromInt(8), LeastOptionRisk = Fix.Ratio(20, 100), HotRisk = Fix.Ratio(3, 2);

        private Broker WithOptions(Broker broker)
        {
            broker.PriceOption = QuoteOption;
            broker.MayOpenOption = IsOffered;
            broker.OptionsTrade = _ => Session == MarketSession.Main;
            broker.OptionRisk = RiskOf;
            broker.NobodyLends = listing => Companies.At(listing) is Company company && Companies.NobodyLends(company);
            return broker;
        }

        /// <summary>The first day whose closing bell has not rung yet. New options are listed from that day on.</summary>
        public GameDate OptionDay => Hour >= MarketHours.CloseHour ? Today.AddDays(1) : Today;

        /// <summary>The broadest funds have options that end on every workday.</summary>
        private bool EndsEveryDay(int listing) =>
            _assets?.FundAt(listing)?.Settings is FundSettings fund && fund.Kind == FundKind.Shares && fund.Multiple == 1 && (fund.Sectors.Count == 0 || fund.NewsWorthy);

        /// <summary>Why there are no options on something, or nothing if there are.</summary>
        public string NoOptionsBecause(int listing)
        {
            if (Companies.At(listing) is Company company)
            {
                if (company.State != CompanyState.Listed || company.InCourt) return "There are no new options while this company's shares may end.";
            }
            else if (!(_assets?.FundAt(listing) is Fund fund) || fund.Made != null || (fund.Settings.Kind != FundKind.Shares && fund.Settings.Kind != FundKind.Gold)) return "There are no options on this.";
            if (Exchange.Listings[listing].Last < OptionChain.LowestPrice) return "Shares below " + PriceText(OptionChain.LowestPrice) + " have no options.";
            return UsualSquared(listing) > Fix.Zero ? "" : "Options start once the shares have traded for " + FewestDaysForOptions + " days.";
        }

        public List<GameDate> OptionDays(int listing) => OptionChain.LastDays(OptionDay, EndsEveryDay(listing));
        public List<long> OptionStrikes(int listing, GameDate last) => OptionChain.Strikes(Exchange.Listings[listing].Last, OptionDay, last);

        private bool IsOffered(OptionSeries series) =>
            NoOptionsBecause(series.Listing).Length == 0 && OptionChain.IsOffered(series, Exchange.Listings[series.Listing].Last, OptionDay, EndsEveryDay(series.Listing));

        private OptionQuote QuoteOption(OptionSeries series, long price) => QuoteOption(series, price, LifeOf(series.Listing, series.LastDay));

        /// <summary>What the professionals say about an option when the share costs this much.</summary>
        public OptionQuote QuoteOption(OptionSeries series, long price, OptionLife life)
        {
            OptionValue value = OptionMath.Value(series.Call, price, series.Strike, life);
            long beyond = Math.Max(0, value.Price - OptionMath.UsedNow(series.Call, price, series.Strike));
            return new OptionQuote(value.Price, value.Delta, Math.Max(Markets.Exchange.Tick, WideMath.MulDiv(beyond, OptionGap(series.Listing).Raw, Fix.Scale)));
        }

        private Fix OptionGap(int listing)
        {
            Listing book = Exchange.Listings[listing];
            Money trade = Markets.Exchange.Cost(book.Last, book.NormalVolume);
            Fix part = Fix.Zero;
            foreach ((long from, Fix gap) in OptionGaps)
            {
                part = gap;
                if (trade >= Money.FromUnits(from)) break;
            }
            return Companies.At(listing) is Company company && company.IsHot ? Fix.Max(part, HotOptionGap) : part;
        }

        /// <summary>How far a share may move against somebody who sold options on it.</summary>
        private Fix RiskOf(int listing)
        {
            Fix risk = FixMath.Sqrt(UsualSquared(listing)) * RiskDays;
            if (Companies.At(listing) is Company company && company.IsHot) risk *= HotRisk;
            return Fix.Min(Fix.One, Fix.Max(risk, LeastOptionRisk * Fix.FromInt(Exchange.Listings[listing].Weight)));
        }

        // ---- The daily timetable ---------------------------------------------------------------------------

        /// <summary>After the closing bell: options end, and buyers use the ones that are worth no more if they wait.</summary>
        private void CloseOptions()
        {
            Broker.EndOptions();
            Broker.AssignEarly(IsUsedEarly);
        }

        /// <summary>
        /// Whether whoever holds an option gains by using it tonight. A call the evening before a dividend, if the dividend is
        /// worth more than waiting. A put whose money would earn more in the bank.
        /// </summary>
        private bool IsUsedEarly(OptionSeries series)
        {
            long price = Exchange.Listings[series.Listing].Last;
            if (OptionMath.UsedNow(series.Call, price, series.Strike) < Markets.Exchange.Tick) return false;
            long due = 0;
            if (series.Call)
            {
                GameDate next = Today.AddDays(1).NextWorkday();
                if (Companies.At(series.Listing) is Company company) due = company.NextDividend > Today && company.NextDividend <= next && !company.PaysNothingOut ? company.Dividend : 0;
                else if (_assets?.FundAt(series.Listing) is Fund fund && fund.PaysOut && fund.NextPayout > Today && fund.NextPayout <= next) due = WideMath.MulDiv(fund.Value, _assets.YieldOf(fund).Raw / 4, Fix.Scale);
                if (due <= 0) return false;
            }
            OptionLife life = LifeOf(series.Listing, series.LastDay);
            long interest = WideMath.MulDiv(series.Strike, life.Interest.Raw, Fix.Scale), other = OptionMath.Value(!series.Call, price, series.Strike, life).Price;
            return series.Call ? due > other + interest : interest > other + life.Dividends;
        }

        // ---- What players can do ---------------------------------------------------------------------------

        private CommandCode ApplyOptions(Person person, TradeOptions command, out string message)
        {
            if (!FindOptions(person, command.Company, out BrokerAccount account, out int listing, out message)) return CommandCode.NotAvailable;
            if (!ReadLegs(listing, command.Legs, out List<OptionLeg> legs))
            {
                message = "That order for options is not complete.";
                return CommandCode.OutOfRange;
            }
            long before = Exchange.Listings[listing].Last;
            OptionOutcome outcome = Broker.TradeOptions(account, legs, command.Sets, command.HasLimit ? command.Limit : (Money?)null, command.Lasting, out OptionDeal deal);
            if (outcome > OptionOutcome.Waiting) return Refuse(outcome, account, listing, deal, out message);
            if (outcome == OptionOutcome.Waiting) message = "Your order is waiting for its price.";
            else
            {
                message = OptionWords(legs, command.Sets, true) + (deal.Net < Money.Zero ? ", which brought in " + -deal.Net : " for " + deal.Net) + ".";
                if (deal.Hedge != 0 && Exchange.Listings[listing].Last != before) message += " " + NameOf(listing) + " moved to " + PriceText(Exchange.Listings[listing].Last) + ".";
            }
            CheckMoves(listing);
            HandleBrokerEvents();
            AnnounceCompanies();
            AnnounceNotices();
            return CommandCode.Accepted;
        }

        /// <summary>What an order for options would do now, or null if it makes no sense.</summary>
        public OptionDeal? EstimateOptions(TradeOptions command)
        {
            int listing = FindListing(command.Company);
            if (PlayerBroker == null || listing < 0 || !ReadLegs(listing, command.Legs, out List<OptionLeg> legs)) return null;
            return Broker.EstimateOptions(PlayerBroker, legs, command.Sets);
        }

        /// <summary>Why an order for options would be refused now, or nothing if it would not.</summary>
        public string WhyNoOptions(TradeOptions command, OptionDeal deal)
        {
            if (PlayerBroker == null || deal.Outcome <= OptionOutcome.Waiting) return "";
            Refuse(deal.Outcome, PlayerBroker, FindListing(command.Company), deal, out string message);
            return message;
        }

        private bool FindOptions(Person person, string company, out BrokerAccount account, out int listing, out string message)
        {
            listing = FindListing(company);
            if (!FindAccount(person, out account, out message)) return false;
            if (listing < 0) message = "That is not listed.";
            else MayNotTrade(person.Actor, listing, out message);
            return message.Length == 0;
        }

        /// <summary>Every part of an order is four numbers: 1 for a call or 0 for a put, the strike, the last day and the contracts.</summary>
        private static bool ReadLegs(int listing, List<long> numbers, out List<OptionLeg> legs)
        {
            legs = new List<OptionLeg>();
            if (numbers.Count == 0 || numbers.Count % TradeOptions.NumbersEach != 0 || numbers.Count > TradeOptions.NumbersEach * Broker.MostLegs) return false;
            for (int i = 0; i < numbers.Count; i += TradeOptions.NumbersEach)
            {
                if (numbers[i] < 0 || numbers[i] > 1 || numbers[i + 1] <= 0 || numbers[i + 1] > Markets.Exchange.HighestPrice || numbers[i + 2] < 0 || numbers[i + 2] > int.MaxValue) return false;
                if (numbers[i + 3] == 0 || Math.Abs(Math.Max(numbers[i + 3], -long.MaxValue)) > Broker.MostContractsInLeg) return false;
                legs.Add(new OptionLeg(new OptionSeries(listing, numbers[i] == 1, numbers[i + 1], GameDate.FromDayNumber(numbers[i + 2])), numbers[i + 3]));
            }
            return true;
        }

        private CommandCode ApplyCancelOptions(Person person, CancelOptionOrder command, out string message)
        {
            if (!FindAccount(person, out BrokerAccount account, out message)) return CommandCode.NotAvailable;
            bool done = Broker.CancelOptions(account, command.Order);
            message = done ? "The order is cancelled." : "That order is already finished.";
            return done ? CommandCode.Accepted : CommandCode.NotAvailable;
        }

        private CommandCode ApplyUseOptions(Person person, UseOptions command, out string message)
        {
            if (!FindOptions(person, command.Company, out BrokerAccount account, out int listing, out message)) return CommandCode.NotAvailable;
            var series = new OptionSeries(listing, command.Call, command.Strike, command.LastDay);
            OptionOutcome outcome = Broker.UseOptions(account, series, command.Contracts);
            if (outcome != OptionOutcome.Done) return Refuse(outcome, account, listing, default, out message);

            // The answer says it, so the player does not need to hear it twice.
            int told = Broker.Events.FindIndex(item => item.Kind == BrokerEventKind.OptionsEnded && item.Account == account && item.Record!.Act == OptionAct.Used);
            message = EndWords(Broker.Events[told].Record!);
            Broker.Events.RemoveAt(told);
            HandleBrokerEvents();
            AnnounceNotices();
            return CommandCode.Accepted;
        }

        private CommandCode Refuse(OptionOutcome outcome, BrokerAccount account, int listing, OptionDeal deal, out string message)
        {
            switch (outcome)
            {
                case OptionOutcome.BadAmount:
                    message = "Enter a whole number above zero.";
                    return CommandCode.OutOfRange;
                case OptionOutcome.NotOffered:
                    message = NoOptionsBecause(listing);
                    if (message.Length == 0) message = "That option is no longer on offer. Pick another one from the list.";
                    return CommandCode.NotAvailable;
                case OptionOutcome.MarketClosed:
                    message = "Options trade from 9:30 AM to 4 PM on workdays. An order at your own price can wait until then.";
                    return CommandCode.NotAvailable;
                case OptionOutcome.Halted:
                    message = HaltWords(listing) + " An order at your own price can wait until then.";
                    return CommandCode.NotAvailable;
                case OptionOutcome.NotEnoughMoney when account.State == MarginState.Called:
                    message = "Settle your margin call before opening new positions.";
                    return CommandCode.NotEnoughMoney;
                case OptionOutcome.NotEnoughMoney:
                    Money needs = Money.Max(Money.Zero, deal.Net + Money.Max(Money.Zero, deal.Deposit));
                    message = needs == Money.Zero ? "Your account does not have enough free money for that." : "That takes " + needs + ", and you have " + Money.Max(Money.Zero, Broker.RoomForOptions(account)) + " free for options.";
                    return CommandCode.NotEnoughMoney;
                case OptionOutcome.NeedsMargin:
                    message = "Selling calls without the shares can lose any amount, so it needs a margin account. You can turn it on from the Portfolio page.";
                    return CommandCode.NotAvailable;
                case OptionOutcome.TooLarge:
                    message = "That is more than anyone may hold in options on " + NameOf(listing) + ".";
                    return CommandCode.OutOfRange;
                case OptionOutcome.NobodyThere:
                    message = "Nobody takes the other side of that right now.";
                    return CommandCode.NotAvailable;
                case OptionOutcome.BrokerIsSelling:
                    message = "Your broker is closing positions. You can trade again when it is done.";
                    return CommandCode.NotAvailable;
                case OptionOutcome.NothingToUse:
                    message = "Using these now would bring nothing.";
                    return CommandCode.NotAvailable;
                case OptionOutcome.NotEnoughShares:
                    message = "You do not have the shares for that.";
                    return CommandCode.NotAvailable;
                default:
                    message = "You can have at most " + Broker.MostOptionPositions + " kinds of options and " + Broker.MostOptionOrders + " waiting orders for them.";
                    return CommandCode.OutOfRange;
            }
        }

        // ---- What players are told -------------------------------------------------------------------------

        /// <summary>A strike without cents it does not need.</summary>
        public static string StrikeText(long strike) => strike % (100 * Markets.Exchange.Tick) == 0 ? "$" + (strike / (100 * Markets.Exchange.Tick)).ToString("N0", CultureInfo.InvariantCulture) : PriceText(strike);

        /// <summary>For example "3 Medlarine $150 calls to January 16".</summary>
        /// <param name="dated">False if the last day is said some other way.</param>
        public string OptionWords(OptionSeries series, long contracts, bool dated = true) =>
            contracts.ToString("N0", CultureInfo.InvariantCulture) + " " + NameOf(series.Listing) + " " + StrikeText(series.Strike) + (series.Call ? " call" : " put") + (contracts == 1 ? "" : "s") + (dated ? " to " + series.LastDay.Words : "");

        private string OptionWords(IReadOnlyList<OptionLeg> legs, long sets, bool done)
        {
            if (legs.Count > 1) return (done ? "Traded " : "") + sets.ToString("N0", CultureInfo.InvariantCulture) + (sets == 1 ? " set of " : " sets of ") + legs.Count + " options on " + NameOf(legs[0].Series.Listing);
            return (!done ? "" : legs[0].Contracts > 0 ? "Bought " : "Sold ") + OptionWords(legs[0].Series, Math.Abs(legs[0].Contracts) * sets);
        }

        private string EndWords(OptionRecord record)
        {
            long contracts = Math.Abs(record.Contracts);
            bool owned = record.Contracts > 0, one = contracts == 1;
            string what = OptionWords(record.Series, contracts);
            switch (record.Act)
            {
                case OptionAct.Expired:
                    return owned ? "Your " + what + " ended worthless." : "The " + what + " that you sold ended worthless. You keep the " + record.Gain + " you got for " + (one ? "it" : "them") + ".";
                case OptionAct.PaidOut:
                    return (owned ? "Your " : "The ") + what + (owned ? "" : " that you sold") + " ended early. " + (record.Paid > Money.Zero ? "You paid " + record.Paid + "." : record.Paid < Money.Zero ? "You got " + -record.Paid + "." : "They were worth nothing.");
                default:
                    bool bought = owned == record.Series.Call;
                    string shares = Count(contracts * OptionChain.SharesEach, record.Series.Listing);
                    string start = !owned ? "The buyer of your " + what + " used " + (one ? "it. " : "them. ") : record.Series.LastDay == Today ? "Your " + what + (one ? " was" : " were") + " used on the last day. " : "You used " + what + ". ";
                    return record.InMoney ? start + "It was settled in money, because your account " + (bought ? "could not pay for all the shares." : "did not have all the shares.")
                        : start + "You " + (bought ? "bought " + shares + " for " + record.Paid : "sold " + shares + " for " + -record.Paid) + ".";
            }
        }
    }
}
