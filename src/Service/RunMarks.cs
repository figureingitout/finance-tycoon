using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    public readonly struct EarnedAchievement
    {
        public readonly string Id;
        public readonly GameDate On;

        public EarnedAchievement(string id, GameDate on)
        {
            Id = id;
            On = on;
        }

        internal static EarnedAchievement Sync(StateSync s, EarnedAchievement item) => new EarnedAchievement(s.Value("id", item.Id ?? ""), s.Value("on", item.On));
    }

    /// <summary>The best of everything in one run, and its achievements. Looks once a day. The simulation never reads it.</summary>
    internal sealed class RunMarks
    {
        private const int DaysForYear = 300;
        private const int MostTimes = 1_000_000;
        private static readonly Money LeastInvested = Money.FromUnits(1_000), WorthWatching = Money.FromUnits(10_000), LeastDeposits = Money.FromUnits(1_000_000);

        private long _year, _daysInYear;
        private Money _profitBefore;

        /// <summary>Sum of each day's account value in thousands of dollars' cents, so that a year of a very large account still fits.</summary>
        private long _invested;
        private bool _hasFallen;
        private bool _inRecession;
        private Money _worthBefore = Money.FromCents(-1);

        /// <summary>Net worth today, and the highest it has been.</summary>
        public Money Worth { get; private set; }
        public Money BestWorth { get; private set; }
        public GameDate BestWorthOn { get; private set; }

        /// <summary>What the brokerage account earned in its best calendar year, against its average value that year.</summary>
        public Fix BestYear { get; private set; }

        /// <summary>The most that all businesses and companies the player ran earned in four quarters.</summary>
        public Money BestProfit { get; private set; }
        public Money BestProperty { get; private set; }

        /// <summary>The highest capital ratio of a bank that lends at least half its deposits.</summary>
        public Fix BestBank { get; private set; }
        public bool OwedOnce { get; private set; }
        public bool BeatRecession { get; private set; }
        public bool Recovered { get; private set; }

        /// <summary>True once the player has seen the result of a finished run.</summary>
        public bool ResultSeen { get; set; }
        public List<EarnedAchievement> Earned { get; } = new List<EarnedAchievement>();

        /// <summary>Call once a day. Returns what was newly earned.</summary>
        public List<Achievement> Look(GameWorld world, Money worth)
        {
            Worth = worth;
            if (worth > BestWorth || BestWorthOn.DayNumber == 0)
            {
                if (_hasFallen) Recovered = true;
                BestWorth = worth;
                BestWorthOn = world.Today;
            }
            else if (BestWorth >= WorthWatching && worth < BestWorth * Fix.Ratio(70, 100)) _hasFallen = true;
            if (Honors.Owed(world) >= LeastInvested) OwedOnce = true;
            LookAtInvesting(world);
            LookAtRecession(world);
            LookAtBusinesses(world);
            if (world.HasEstate) BestProperty = Money.Max(BestProperty, world.EstateWorth(world.PlayerPerson));

            var fresh = new List<Achievement>();
            foreach (Achievement item in Honors.All)
            {
                if (Earned.Exists(earned => earned.Id == item.Id) || !item.IsEarned(world, this)) continue;
                Earned.Add(new EarnedAchievement(item.Id, world.Today));
                fresh.Add(item);
            }
            return fresh;
        }

        private void LookAtInvesting(GameWorld world)
        {
            BrokerAccount? account = world.PlayerBroker;
            if (account == null) return;
            Money profit = ProfitOf(world.Broker, account);
            if (_year != world.Today.Year)
            {
                if (_daysInYear >= DaysForYear)
                {
                    long average = _invested / _daysInYear;
                    long earned = (profit - _profitBefore).Cents / 1_000;
                    if (average >= LeastInvested.Cents / 1_000) BestYear = Fix.Max(BestYear, earned / average >= MostTimes ? Fix.FromInt(MostTimes) : Fix.Ratio(earned, average));
                }
                _year = world.Today.Year;
                _daysInYear = _invested = 0;
                _profitBefore = profit;
            }
            _daysInYear++;
            _invested += Money.Max(Money.Zero, world.Broker.Equity(account)).Cents / 1_000;
        }

        /// <summary>Everything the account ever earned, with what its open positions are ahead or behind.</summary>
        internal static Money ProfitOf(Broker broker, BrokerAccount account)
        {
            Money total = account.GainsTaken + account.DividendsPaid - account.CostsPaid + broker.HeldValue(account) + broker.WalletValue(account) - broker.ShortValue(account) + broker.Unsettled(account);
            foreach (Lot lot in account.Lots) total += lot.Shares > 0 ? -lot.Cost : lot.Cost;
            return total;
        }

        private void LookAtRecession(GameWorld world)
        {
            bool now = world.Macro.InRecession;
            if (now == _inRecession) return;
            _inRecession = now;
            bool invested = world.PlayerBroker != null && world.Broker.HeldValue(world.PlayerBroker) >= WorthWatching;
            if (now) _worthBefore = invested ? Worth : Money.FromCents(-1);
            else if (_worthBefore > Money.Zero && invested && Worth > _worthBefore) BeatRecession = true;
        }

        private void LookAtBusinesses(GameWorld world)
        {
            Money profit = Money.Zero;
            if (world.HasFirms)
            {
                foreach (Firm firm in world.Firms.Firms)
                    if (firm.Owner == world.Player && firm.Reports.Count >= 4) profit += firm.LastYear(report => report.Profit - report.FromOwned);
            }
            if (world.HasMarket)
            {
                foreach (Company company in world.Companies.Companies)
                    if (company.Boss == world.Player.Value) profit += company.YearProfit();
            }
            BestProfit = Money.Max(BestProfit, profit);
            if (!world.HasBanks) return;
            foreach (Bank bank in world.Banks.Banks)
            {
                if (bank.Owner != world.Player || bank.Reports.Count < 4 || world.Today.DayNumber - bank.Since.DayNumber < 365) continue;
                BankReport last = bank.Reports[bank.Reports.Count - 1];
                if (last.Deposits >= LeastDeposits && last.Loans >= last.Deposits * Fix.Ratio(1, 2)) BestBank = Fix.Max(BestBank, last.Ratio);
            }
        }

        public void Sync(StateSync s)
        {
            _year = s.Value("year", _year);
            _daysInYear = s.Value("days_in_year", _daysInYear);
            _profitBefore = s.Value("profit_before", _profitBefore);
            _invested = s.Value("invested", _invested);
            _hasFallen = s.Value("has_fallen", _hasFallen);
            _inRecession = s.Value("in_recession", _inRecession);
            _worthBefore = s.Value("worth_before", _worthBefore);
            Worth = s.Value("worth", Worth);
            BestWorth = s.Value("best_worth", BestWorth);
            BestWorthOn = s.Value("best_worth_on", BestWorthOn);
            BestYear = s.Value("best_year", BestYear);
            BestProfit = s.Value("best_profit", BestProfit);
            BestProperty = s.Value("best_property", BestProperty);
            BestBank = s.Value("best_bank", BestBank);
            OwedOnce = s.Value("owed_once", OwedOnce);
            BeatRecession = s.Value("beat_recession", BeatRecession);
            Recovered = s.Value("recovered", Recovered);
            ResultSeen = s.Value("result_seen", ResultSeen);
            s.List("earned", Earned, EarnedAchievement.Sync);
        }
    }
}
