using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Tax;
using CountrySettings = Tycoon.Sim.Contracts.CountrySettings;

namespace Tycoon.Sim.World
{
    /// <summary>Futures and currencies: other countries, daily settling in cash, and what happens on a last day.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>The law counts 60% of a gain on futures as long-term, however short it was held.</summary>
        private static readonly Fix LongPartOfContracts = Fix.Ratio(60, 100);
        private static readonly Fix TenYears = Fix.FromInt(10);

        private ContractEngine? _contracts;
        private ContractTraders? _contractTraders;
        private readonly List<ForeignNews> _foreignNews = new List<ForeignNews>();

        public bool HasContracts => _contracts != null;
        public ContractEngine Contracts => _contracts ?? throw new InvalidOperationException("This world has no futures or currencies.");
        public bool IsContract(int listing) => _contracts?.At(listing) != null;

        private void BuildContracts(ContractsSettings settings)
        {
            var foreign = new ForeignEngine(settings, _macro, Rng.ForStream(Seed, "other countries")) { Pulls = _pulls };
            _contracts = new ContractEngine(settings, _macro, Goods, Exchange, foreign, Rng.ForStream(Seed, "contracts"), Today)
            {
                MarketLevel = () => _index.ValueNow(Exchange.Listings) is long level && _assets != null ? level + WideMath.MulDiv(level, _assets.SharesAhead.Raw, Fix.Scale) : level,
                MoveOfFund = id => Assets.MoveOf(FundOf(id)),
                PaidOutBy = PaidOutBy,
                ShareFacts = ShareFacts,
                LongRate = () => Assets.GovernmentYield(TenYears),
                LongRateMood = () => Assets.YieldMood(TenYears),
                Pulls = _pulls,
            };
            _contractTraders = new ContractTraders(Exchange, _contracts, Rng.ForStream(Seed, "contract traders"));
        }

        private void OpenContracts(ContractsSettings settings)
        {
            BuildContracts(settings);
            Contracts.Begin();
            Contracts.List();
            if (_awaitsSave) return;
            FillContracts(Contracts.Contracts, Rng.ForStream(Seed, "contract history"));
        }

        private void FillContracts(IReadOnlyList<Contract> added, Rng rng)
        {
            ContractHistory.Fill(Exchange, added, item => item.Kind == ContractKind.Market ? _index.Candles.Daily
                : item.Kind == ContractKind.Fund ? Exchange.Listings[FundOf(item.FundId).Listing].Candles.Daily : null, rng, Today);
        }

        private void SyncContracts(StateSync s)
        {
            bool open = s.Value("open", HasContracts);
            if (!open)
            {
                // A game saved before there were futures and currencies. They are listed now, at today's prices and rates.
                if (s.Loading && Settings.Contracts != null) OpenContracts(Settings.Contracts);
                return;
            }
            if (!HasContracts) throw new ArgumentException("This save has futures and currencies, but these settings have none.");
            s.Group("engine", Contracts.Sync);
            s.Group("traders", _contractTraders!.Sync);
        }

        private Fund FundOf(string id) => Assets.FundAt(Assets.Find(id))!;

        /// <summary>Known dividends until a day, and the same again for each quarter after that, as a part of what the companies are worth.</summary>
        private Fix PaidOutBy(string fundId, GameDate end)
        {
            Fund? fund = fundId.Length == 0 ? null : FundOf(fundId);
            decimal paid = 0, worth = 0;
            for (int i = 0; i < (fund == null ? Companies.Companies.Count : fund.Members.Count); i++)
            {
                Company company = fund == null ? Companies.Companies[i] : Companies.At((int)fund.Members[i])!;
                if (company.State != CompanyState.Listed) continue;
                decimal shares = fund == null ? Exchange.Listings[company.Listing].Shares : fund.Amounts[i];
                worth += shares * Exchange.Listings[company.Listing].Last;
                for (GameDate day = company.NextDividend; day <= end && company.Dividend > 0; day = day.AddDays(91))
                {
                    if (day > Today) paid += shares * company.Dividend;
                }
            }
            return worth <= 0 ? Fix.Zero : Fix.FromRaw((long)(paid / worth * Fix.Scale));
        }

        /// <summary>What analysts think companies are worth, and what they traded at lately, compared with their last prices.</summary>
        private (Fix Value, Fix Lately) ShareFacts(string fundId)
        {
            Fund? fund = fundId.Length == 0 ? null : FundOf(fundId);
            decimal last = 0, value = 0, lately = 0;
            for (int i = 0; i < (fund == null ? Companies.Companies.Count : fund.Members.Count); i++)
            {
                Company company = fund == null ? Companies.Companies[i] : Companies.At((int)fund.Members[i])!;
                if (company.State != CompanyState.Listed) continue;
                Listing listing = Exchange.Listings[company.Listing];
                decimal shares = fund == null ? listing.Shares : fund.Amounts[i];
                last += shares * listing.Last;
                value += shares * company.Value;
                lately += shares * listing.Steady;
            }
            return last <= 0 ? (Fix.Zero, Fix.Zero) : (Compared(value, last), Compared(lately, last));
        }

        private static Fix Compared(decimal one, decimal other) => FixMath.Ln(Fix.Max(Fix.Ratio(1, 10), Fix.FromRaw((long)(one / other * Fix.Scale))));

        // ---- The daily timetable ---------------------------------------------------------------------------

        private void ContractMorning()
        {
            if (_contracts == null) return;
            _contracts.StepDay(Today, _foreignNews);
            if (Today.Day == 1) _contracts.SetVolumes();
            AnnounceForeign();
        }

        /// <summary>News from the economy reaches currencies and interest rate futures in the same hour.</summary>
        private void HearNews(IReadOnlyList<MacroNews> news)
        {
            _allReact |= news.Count > 0;
            if (news.Count > 0) _companies?.ExciteAll();
            if (_coins != null && news.Count > 0)
            {
                _coins.Hear(news);
                _coinsReact = true;
            }
            if (_contracts == null) return;
            _contracts.Hear(Hour, news, _foreignNews);
            AnnounceForeign();
        }

        // ---- Rolling over ----------------------------------------------------------------------------------

        /// <summary>The hour at which the broker moves positions into the next future, on the workday before the last day.</summary>
        private const int RollHour = GameClock.MarketCloseHour - 1;

        /// <summary>What moving a position into the next future would take now. Null when there is nothing to move, or nowhere to.</summary>
        public RollResult? PlanRoll(BrokerAccount account, int listing) =>
            HasContracts && Contracts.At(listing) is Contract contract && Contracts.After(contract) is Contract next && Broker.SharesOf(account, listing) != 0
                ? Broker.PlanRoll(account, listing, next.Listing, Contracts.QuotedWith(contract, 0), Contracts.QuotedWith(next, Broker.RollPart(account, listing, next.Listing))) : (RollResult?)null;

        private RollResult Roll(BrokerAccount account, Contract contract, Contract next)
        {
            RollResult done = Broker.Roll(account, contract.Listing, next.Listing, Contracts.QuotedWith(contract, 0), Contracts.QuotedWith(next, Broker.RollPart(account, contract.Listing, next.Listing)), TraderCrowd.Public);
            if (done.Outcome != TradeOutcome.Done) return done;
            Contracts.Requote(contract);
            Contracts.Requote(next);
            return done;
        }

        private CommandCode ApplyRoll(Person person, RollFuture command, out string message)
        {
            if (!FindAccount(person, out BrokerAccount account, out message)) return CommandCode.NotAvailable;
            int listing = FindListing(command.Contract);
            if (listing < 0 || !(_contracts?.At(listing) is Contract { HasEnd: true } contract))
            {
                message = "Only futures have a last day.";
                return CommandCode.NotAvailable;
            }
            if (command.Choice < RollChoice.Now || command.Choice > RollChoice.Never)
            {
                message = "That is not a choice.";
                return CommandCode.OutOfRange;
            }
            if (Broker.SharesOf(account, listing) == 0)
            {
                message = "You have none of these.";
                return CommandCode.NotAvailable;
            }
            if (command.Choice != RollChoice.Now)
            {
                bool on = command.Choice == RollChoice.Always;
                TradeOutcome set = Broker.SetRolls(account, listing, on);
                message = set != TradeOutcome.Done ? RollTrouble(new RollResult(set, 0, 0, 0, default, default), contract, contract)
                    : on ? "Your broker rolls it over at 3 PM on the workday before each last day." : "It closes and pays out on " + contract.Ends.Words + ".";
                return set == TradeOutcome.Done ? CommandCode.Accepted : CommandCode.NotAvailable;
            }
            if (!(_contracts.After(contract) is Contract next))
            {
                message = "The next one does not trade yet. It opens when an earlier one ends.";
                return CommandCode.NotAvailable;
            }
            string before = NameOf(listing);
            RollResult done = Roll(account, contract, next);
            message = done.Outcome == TradeOutcome.Done ? RollWords(done, before, next) + RollRest(account, contract, next) : RollTrouble(done, contract, next);
            HandleBrokerEvents();
            return done.Outcome == TradeOutcome.Done ? CommandCode.Accepted : done.Outcome == TradeOutcome.NotEnoughMoney ? CommandCode.NotEnoughMoney : CommandCode.NotAvailable;
        }

        /// <summary>Moves what players want moved, on the workday before a last day. If it fails there is one more try on the last day itself.</summary>
        private void RollOver()
        {
            if (_contracts == null || Hour != RollHour || Today.IsWeekend) return;
            GameDate tomorrow = Today.AddDays(1).NextWorkday();
            foreach (Contract contract in _contracts.Contracts)
            {
                if (!contract.HasEnd || contract.Ends > tomorrow || !(_contracts.After(contract) is Contract next)) continue;
                foreach (BrokerAccount account in Broker.Accounts)
                {
                    if (!Broker.Rolls(account, contract.Listing)) continue;
                    string before = NameOf(contract.Listing);
                    RollResult done = Roll(account, contract, next);
                    if (done.Outcome == TradeOutcome.Done) Tell(account.Actor, NoticeKind.Info, RollWords(done, before, next) + RollRest(account, contract, next), NoticeTopic.Orders, default, next.Listing);
                    else Tell(account.Actor, NoticeKind.Urgent, before + " could not be rolled over. " + RollTrouble(done, contract, next) + (contract.Ends > Today ? " Your broker tries again tomorrow at 3 PM." : " It pays out in cash today at 4 PM."), NoticeTopic.Orders, default, contract.Listing);
                }
            }
        }

        private string RollWords(RollResult done, string before, Contract next) =>
            "Rolled " + Count(Math.Abs(done.Shares), next.Listing) + " over from " + before + " at " + PriceText(done.Closed) + " to " + NameOf(next.Listing) + " at " + PriceText(done.Opened) + ".";

        /// <summary>What stays behind when only a part fits into the next one.</summary>
        private string RollRest(BrokerAccount account, Contract contract, Contract next)
        {
            long rest = Math.Abs(Broker.SharesOf(account, contract.Listing));
            return rest == 0 ? "" : " The other " + Count(rest, contract.Listing) + " would not fit, because nobody may hold more than " + Count(Broker.MostOf(next.Listing), next.Listing) + ". If you keep them, they pay out in cash on " + contract.Ends.Words + ".";
        }

        private string RollTrouble(RollResult plan, Contract contract, Contract next)
        {
            switch (plan.Outcome)
            {
                case TradeOutcome.NotEnoughMoney: return "The deposit for the next one is " + plan.Needed + ", and you have " + Money.Max(Money.Zero, plan.Room) + " for it. Add money to your brokerage account or close a part first.";
                case TradeOutcome.WrongWay: return "Close or cancel what you have in " + NameOf(next.Listing) + " first. It bets the other way.";
                case TradeOutcome.TooLarge: return "With what you already have or ordered there, it would be more than " + Count(Broker.MostOf(next.Listing), next.Listing) + ", the most one person may hold.";
                case TradeOutcome.BrokerIsSelling: return "Your broker is closing positions. You can trade again when it is done.";
                default: return "You have no more of " + NameOf(contract.Listing) + ".";
            }
        }

        /// <summary>After the close every gain and loss is paid in cash, and futures on their last day end.</summary>
        private void CloseContracts()
        {
            if (_contracts == null) return;
            _contracts.Update(Hour);
            foreach (Contract contract in _contracts.Contracts)
            {
                if (!contract.HasEnd || contract.Ends > Today) continue;
                Exchange.SetMark(contract.Listing, _contracts.LastPrice(contract));
                Broker.EndContract(contract.Listing);
                HandleBrokerEvents();
                _contracts.Renew(contract);
                Exchange.RollContract(contract.Listing, contract.Quoted);
            }
            Broker.SettleContracts();
            _contracts.Close();
        }

        private void PayCurrencyInterest()
        {
            if (_contracts == null) return;
            Fix fee = _contracts.Settings.CurrencyFee, day = Fix.Ratio(1, 365);
            foreach (Contract contract in _contracts.Contracts)
            {
                if (contract.Settings.Kind != ContractKind.Currency) continue;
                Fix gap = _contracts.Foreign.Carry(contract.Settings.Of);
                Broker.PayCurrencyInterest(contract.Listing, (gap - fee) * day, (-gap - fee) * day);
            }
        }

        private void AnnounceForeign()
        {
            _allReact |= _foreignNews.Count > 0;
            foreach (ForeignNews item in _foreignNews)
                _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.ForeignNews, default, -1, ForeignText(item), default,
                    new CompanyNews(Contracts.Contracts[CurrencyOf(item.Country)].Listing, default, item.Size)));
            _foreignNews.Clear();
        }

        private int CurrencyOf(int country)
        {
            for (int i = 0; i < Contracts.Contracts.Count; i++)
            {
                ContractSettings item = Contracts.Contracts[i].Settings;
                if (item.Kind == ContractKind.Currency && item.Of == country) return i;
            }
            return -1;
        }

        private string ForeignText(ForeignNews item)
        {
            CountrySettings country = Contracts.Foreign.Countries[item.Country].Settings;
            ContractSettings money = Contracts.Contracts[CurrencyOf(item.Country)].Settings;
            switch (item.Kind)
            {
                case ForeignNewsKind.RateUp: return country.Name + "'s Central Bank raises its rate to " + Percent(item.Size);
                case ForeignNewsKind.RateDown: return country.Name + "'s Central Bank cuts its rate to " + Percent(item.Size);
                default: return money.Name + " crashes. It lost " + (item.Size * Fix.FromInt(100)).RoundTo(Fix.One) + "%" + " of its value overnight";
            }
        }

        private static void AddContractGain(TaxYear year, Money gain)
        {
            Money old = gain * LongPartOfContracts;
            year.LongGains += old;
            year.ShortGains += gain - old;
        }
    }
}
