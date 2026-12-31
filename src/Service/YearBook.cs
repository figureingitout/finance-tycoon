using System;
using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>What most of the change of a year came from. The page finds words for it.</summary>
    public enum YearKind
    {
        /// <summary>Little happened, or the money came from work.</summary>
        Steady = 0,
        Shares = 1,
        Property = 2,
        Businesses = 3,
        Banks = 4,

        /// <summary>The player went bankrupt and began again.</summary>
        FreshStart = 5,
        Fell = 6,
        Doubled = 7,

        /// <summary>Ten times as much as at the start.</summary>
        TookOff = 8,
    }

    /// <summary>One calendar year of the player, as it looked on its last day.</summary>
    public sealed class YearView
    {
        public int Year;
        public YearKind Kind;

        /// <summary>The day the player began, if that was in this year, or January 1.</summary>
        public GameDate From;
        public Money Start, End;

        /// <summary>The place among the richest people on the first and on the last day, or 0.</summary>
        public long PlaceBefore, Place;

        /// <summary>What the stock market did in the same time.</summary>
        public Fix Market;

        /// <summary>Trades in the year, and the one that made the most, or empty.</summary>
        public int Trades;
        public string BestTrade = "";
        public Money BestGain;

        /// <summary>The largest thing bought in the year that the player still has, or empty.</summary>
        public string Bought = "";
        public Money BoughtFor;
        public int Buildings, Businesses, Banks, Achievements;

        /// <summary>A wedding or a birth, such as "You married Sam", or empty.</summary>
        public string Family = "";

        /// <summary>Net worth on the first day of each month and at the end, oldest first.</summary>
        public List<Money> Worth { get; } = new List<Money>();

        internal static YearView Sync(StateSync s, YearView item)
        {
            item ??= new YearView();
            item.Year = s.Value("year", item.Year);
            item.Kind = (YearKind)s.Value("kind", (int)item.Kind);
            item.From = s.Value("from", item.From);
            item.Start = s.Value("start", item.Start);
            item.End = s.Value("end", item.End);
            item.PlaceBefore = s.Value("place_before", item.PlaceBefore);
            item.Place = s.Value("place", item.Place);
            item.Market = s.Value("market", item.Market);
            item.Trades = s.Value("trades", item.Trades);
            item.BestTrade = s.Value("best_trade", item.BestTrade);
            item.BestGain = s.Value("best_gain", item.BestGain);
            item.Bought = s.Value("bought", item.Bought);
            item.BoughtFor = s.Value("bought_for", item.BoughtFor);
            item.Buildings = s.Value("buildings", item.Buildings);
            item.Businesses = s.Value("businesses", item.Businesses);
            item.Banks = s.Value("banks", item.Banks);
            item.Achievements = s.Value("achievements", item.Achievements);
            item.Family = s.Value("family", item.Family);
            var worth = item.Worth.ConvertAll(amount => amount.Cents);
            s.Packed("worth", worth);
            item.Worth.Clear();
            foreach (long cents in worth) item.Worth.Add(Money.FromCents(cents));
            return item;
        }
    }

    /// <summary>Writes down each year of the player. Looks once a day. The simulation never reads it.</summary>
    internal sealed class YearBook
    {
        /// <summary>A run that begins this late in the year has nothing to tell about it.</summary>
        private const int FewestDays = 45;
        private const int YearsKept = 120;
        private static readonly Money LeastToDouble = Money.FromUnits(5_000);

        private readonly List<YearView> _years = new List<YearView>();
        private YearView? _now;

        /// <summary>What the parts of the net worth were on the first day.</summary>
        private Money _shares, _property, _businesses, _banks;
        private long _index;

        /// <summary>The last day whose trades were counted.</summary>
        private GameDate _traded;

        /// <summary>The newest year whose review the player opened or put away.</summary>
        public int Seen { get; set; }

        /// <summary>Oldest first.</summary>
        public IReadOnlyList<YearView> Years => _years;

        /// <summary>Call on every new day, before the net worth of the day is noted.</summary>
        /// <param name="worthOn">Net worth on an earlier day, as far back as it is known.</param>
        /// <returns>The year that just ended, or null.</returns>
        public YearView? Look(GameWorld world, Money worth, RunMarks marks, Func<GameDate, Money?> worthOn)
        {
            YearView? ended = null;
            if (_now != null) CountTrades(world, _now);
            if (_now != null && _now.Year != world.Today.Year)
            {
                if (world.Today.DayNumber - _now.From.DayNumber >= FewestDays)
                {
                    ended = Close(world, _now, worth, marks, worthOn);
                    _years.Add(ended);
                    if (_years.Count > YearsKept) _years.RemoveAt(0);
                }
                _now = null;
            }
            if (_now == null) Open(world, worth, worthOn);
            return ended;
        }

        private void Open(GameWorld world, Money worth, Func<GameDate, Money?> worthOn)
        {
            // A game from before this was kept begins in the middle of a year.
            GameDate first = GameDate.Of(world.Today.Year, 1, 1);
            if (first < world.Started) first = world.Started;
            _now = new YearView { Year = world.Today.Year, From = first, Start = worthOn(first) ?? worth };
            _now.PlaceBefore = world.HasRichList ? world.PlaceOf(_now.Start) : 0;
            (_shares, _property, _businesses, _banks) = Parts(world);
            _index = world.HasMarket ? world.Index.Value : 0;
            _traded = world.Today;
        }

        private static (Money Shares, Money Property, Money Businesses, Money Banks) Parts(GameWorld world) =>
            (world.PlayerBroker is BrokerAccount account ? world.Broker.Equity(account) : Money.Zero, world.HasEstate ? world.EstateWorth(world.PlayerPerson) : Money.Zero,
             world.HasFirms ? world.BusinessWorth(world.PlayerPerson) : Money.Zero, world.HasBanks ? world.BankWorth(world.PlayerPerson) : Money.Zero);

        private void CountTrades(GameWorld world, YearView year)
        {
            if (world.PlayerBroker == null) return;
            IReadOnlyList<TradeRecord> history = world.PlayerBroker.History;
            for (int i = history.Count - 1; i >= 0 && history[i].Date >= _traded; i--)
            {
                TradeRecord trade = history[i];
                if (trade.Date >= world.Today || trade.Date.Year != year.Year) continue; // Today is counted tomorrow.
                year.Trades++;
                if (trade.Gain <= year.BestGain) continue;
                year.BestGain = trade.Gain;
                year.BestTrade = ContractReader.NameOn(world, trade.Listing, trade.Date);
            }
            _traded = world.Today;
        }

        private YearView Close(GameWorld world, YearView year, Money worth, RunMarks marks, Func<GameDate, Money?> worthOn)
        {
            year.End = worth;
            year.Place = world.HasRichList ? world.PlaceOf(worth) : 0;
            year.Market = _index > 0 && world.HasMarket ? Fix.Ratio(world.Index.Value - _index, _index) : Fix.Zero;
            foreach (EarnedAchievement item in marks.Earned) if (item.On.Year == year.Year) year.Achievements++;
            for (int month = 1; month <= 12; month++)
            {
                GameDate day = GameDate.Of(year.Year, month, 1);
                if (day < year.From) continue;
                if (worthOn(day) is Money then) year.Worth.Add(then);
            }
            if (year.Worth.Count == 0 || year.From.Day != 1) year.Worth.Insert(0, year.Start);
            year.Worth.Add(worth);
            LookAtOwned(world, year);
            year.Family = FamilyNews(world, year.Year);
            year.Kind = KindOf(world, year);
            return year;
        }

        private static void LookAtOwned(GameWorld world, YearView year)
        {
            void Consider(string name, Money cost, GameDate since)
            {
                if (since.Year != year.Year || cost <= year.BoughtFor) return;
                year.Bought = name;
                year.BoughtFor = cost;
            }

            if (world.HasEstate)
            {
                foreach (Holding holding in world.Estate.Holdings)
                {
                    if (holding.Owner != world.Player) continue;
                    BuildingKind? kind = world.Estate.KindOf(holding);
                    if (kind != null) year.Buildings++;
                    Consider(kind?.Name ?? "Land in " + world.CityOf(holding), holding.Paid, holding.Since);
                }
            }
            if (world.HasFirms)
            {
                foreach (Firm firm in world.Firms.Firms)
                {
                    if (firm.Owner != world.Player) continue;
                    year.Businesses++;
                    Consider(firm.Name, world.Firms.ValueOf(firm), firm.OwnedSince);
                }
            }
            if (!world.HasBanks) return;
            foreach (Bank bank in world.Banks.Banks)
            {
                if (bank.Owner != world.Player) continue;
                year.Banks++;
                Consider(bank.Name, world.Banks.ValueOf(bank) * bank.OwnerPart, bank.Since);
            }
        }

        private static string FamilyNews(GameWorld world, int year)
        {
            if (!world.HasFamilies) return "";
            string news = "";
            foreach (Relative item in world.FamilyOf(world.Player).Relatives)
            {
                if (item.Since.Year != year) continue;
                if (item.Tie == FamilyTie.Married) return "You married " + item.Name;
                if (item.Tie == FamilyTie.Child) news = item.Name + (item.Adopted ? " joined your family" : " was born");
            }
            return news;
        }

        private YearKind KindOf(GameWorld world, YearView year)
        {
            foreach (var report in world.PlayerPerson.Credit.Bankruptcies) if (report.Date.Year == year.Year) return YearKind.FreshStart;
            Money change = year.End - year.Start;
            if (year.Start >= LeastToDouble)
            {
                // Divided and not multiplied, because ten times the largest fortunes is more than an amount can hold.
                if (year.End * Fix.Ratio(1, 10) >= year.Start) return YearKind.TookOff;
                if (year.End * Fix.Ratio(1, 2) >= year.Start) return YearKind.Doubled;
                if (year.End <= year.Start * Fix.Ratio(80, 100)) return YearKind.Fell;
            }
            (Money shares, Money property, Money businesses, Money banks) = Parts(world);
            YearKind kind = YearKind.Steady;
            Money most = Money.Max(Money.FromUnits(1_000), change * Fix.Ratio(35, 100));
            foreach ((YearKind which, Money grew) in new[] { (YearKind.Shares, shares - _shares), (YearKind.Property, property - _property), (YearKind.Businesses, businesses - _businesses), (YearKind.Banks, banks - _banks) })
            {
                if (grew <= most) continue;
                most = grew;
                kind = which;
            }
            return kind;
        }

        public void Sync(StateSync s)
        {
            s.List("years", _years, YearView.Sync);
            Seen = s.Value("seen", Seen);
            bool open = s.Value("open", _now != null);
            if (!open)
            {
                _now = null;
                return;
            }
            _now ??= new YearView();
            s.Group("now", inner => YearView.Sync(inner, _now));
            _shares = s.Value("shares", _shares);
            _property = s.Value("property", _property);
            _businesses = s.Value("businesses", _businesses);
            _banks = s.Value("banks", _banks);
            _index = s.Value("index", _index);
            _traded = s.Value("traded", _traded);
        }
    }
}
