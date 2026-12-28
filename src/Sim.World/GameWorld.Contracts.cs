using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Tax;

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
                MarketLevel = () => _index.ValueNow(Exchange.Listings),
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
            ContractHistory.Fill(Exchange, Contracts, item => item.Kind == ContractKind.Market ? _index.Candles.Daily
                : item.Kind == ContractKind.Fund ? Exchange.Listings[FundOf(item.FundId).Listing].Candles.Daily : null, Rng.ForStream(Seed, "contract history"));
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
            if (_contracts == null) return;
            _contracts.Hear(Hour, news, _foreignNews);
            AnnounceForeign();
        }

        private void OpenContractBooks()
        {
            if (_contracts == null) return;
            _contracts.Update(Hour);
            _contractTraders!.Trade(Hour);
            foreach (Contract contract in _contracts.Contracts) Exchange.OpenPart(contract.Listing, 1);
        }

        private void TradeContracts()
        {
            if (_contracts == null) return;
            _contracts.StepHour(Hour);
            _contractTraders!.Trade(Hour);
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
            foreach (ForeignNews item in _foreignNews)
                _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.ForeignNews, default, -1, ForeignText(item), default,
                    new CompanyNews(Contracts.Contracts[CurrencyOf(item.Country)].Listing, default, item.Size)));
            _foreignNews.Clear();
        }

        private int CurrencyOf(int country)
        {
            for (int i = 0; ; i++)
            {
                Contract contract = Contracts.Contracts[i];
                if (contract.Settings.Kind == ContractKind.Currency && contract.Settings.Of == country) return i;
            }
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
