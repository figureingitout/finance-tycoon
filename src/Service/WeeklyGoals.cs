using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>What part of the game a weekly goal belongs to.</summary>
    public enum GoalArea
    {
        Everyday = 0,
        Trading = 1,
        Property = 2,
        Business = 3,
        Banking = 4,
        Family = 5,
        Rivals = 6,
    }

    public sealed class WeeklyGoalView
    {
        public string Id = "";
        public GoalArea Area;
        public string Title = "";
        public string Text = "";

        /// <summary>The page where most of it happens.</summary>
        public string Place = "";

        /// <summary>How far it is in words, such as "2 of 3". Empty for something that is done in one go.</summary>
        public string Progress = "";

        /// <summary>From 0 to 1.</summary>
        public Fix Part;
    }

    public sealed class WeeklyView
    {
        /// <summary>The one the player picked, or null.</summary>
        public WeeklyGoalView? Picked;

        /// <summary>Up to three to pick from. Empty while one is picked, or after a skip.</summary>
        public List<WeeklyGoalView> Offers { get; } = new List<WeeklyGoalView>();

        /// <summary>True if the player wants none this week.</summary>
        public bool Skipped;

        /// <summary>Days until a new week begins, by the clock of the phone.</summary>
        public int DaysLeft;
        public int DoneThisWeek;
        public int DoneEver;

        /// <summary>Weeks in a row with at least one goal done, with this one if it counts already.</summary>
        public int Streak;
        public int BestStreak;

        /// <summary>The titles of the ones done last, the newest first.</summary>
        public List<string> Latest { get; } = new List<string>();
    }

    /// <summary>
    /// Three goals for each week of the player's own calendar, chosen by what they do in the game. They can pick one, or
    /// none. A goal pays nothing, never runs out, and nothing is lost without it. The simulation never reads any of this.
    /// </summary>
    internal sealed class WeeklyGoals
    {
        private const int Offered = 3;
        private const int NotAgain = 9;
        private const int LatestKept = 12;
        private const int ActionsRead = 250;
        private const long Day = 86_400_000;

        private readonly List<string> _offers = new List<string>();

        /// <summary>The goals done or offered last, the newest last.</summary>
        private readonly List<string> _lately = new List<string>();
        private readonly List<string> _titles = new List<string>();
        private readonly WeekGoalState _state = new WeekGoalState();
        private long _week = -1, _countedWeek = -1;
        private string _picked = "";
        private bool _skipped;
        private int _drawn, _doneThisWeek, _doneEver, _streak, _bestStreak;
        private int _lookedAt = -1;
        private long _lookedOn = -1;

        /// <summary>Weeks since the first Monday of 1970.</summary>
        internal static long WeekOf(long now) => (now / Day - 4) / 7;

        private static int DaysLeft(long now) => (int)(7 - (now / Day - 4) % 7);

        /// <summary>Call after every hour and every action. Returns the title of a goal that was just reached, or empty.</summary>
        /// <param name="now">What the clock of the phone says, in milliseconds since 1970.</param>
        public string Look(GameWorld world, RunMarks marks, long now)
        {
            if (world.PlayerPerson.IsMinor || world.PlayerPerson.IsGone) return "";
            long week = WeekOf(now);
            if (week > _week)
            {
                if (_countedWeek < week - 1) _streak = 0;
                _week = week;
                _doneThisWeek = 0;
                _skipped = false;

                // A goal that is not done yet simply goes on.
                if (_picked.Length == 0) Draw(world, marks);
            }
            if (_offers.Count == 0 && _picked.Length == 0 && !_skipped) Draw(world, marks);

            // Once a day and after every action is often enough.
            if (_lookedOn == world.Today.DayNumber && _lookedAt == world.Log.Count) return "";
            _lookedOn = world.Today.DayNumber;
            _lookedAt = world.Log.Count;
            if (_picked.Length == 0)
            {
                // One that is reached by chance, or cannot be reached any more, is no goal.
                if (_offers.Exists(id => !Suits(world, marks, WeekGoals.Find(id)!))) Draw(world, marks);
                return "";
            }
            WeekGoal goal = WeekGoals.Find(_picked)!;
            if (goal.IsLost(world, _state))
            {
                _picked = "";
                Draw(world, marks);
                return "";
            }
            if (goal.Now(world, marks, _state) < _state.To) return "";
            string title = goal.TitleOf(world, _state);
            _picked = "";
            _doneThisWeek++;
            _doneEver++;
            if (_countedWeek != _week)
            {
                _countedWeek = _week;
                _streak++;
                _bestStreak = Math.Max(_bestStreak, _streak);
            }
            _titles.Add(title);
            if (_titles.Count > LatestKept) _titles.RemoveAt(0);
            Draw(world, marks);
            return title;
        }

        public int Streak => _streak;
        public int BestStreak => _bestStreak;
        public int DoneEver => _doneEver;

        /// <returns>False if it is not one of the three.</returns>
        public bool Pick(GameWorld world, RunMarks marks, string id)
        {
            if (_picked.Length > 0 || !_offers.Contains(id)) return false;
            WeekGoal goal = WeekGoals.Find(id)!;
            if (!Suits(world, marks, goal)) return false;
            Prepare(world, marks, goal, _state);
            _picked = id;
            _offers.Clear();
            return true;
        }

        private static void Prepare(GameWorld world, RunMarks marks, WeekGoal goal, WeekGoalState state)
        {
            state.Clear();
            state.PickedAt = world.CurrentTick;
            state.LastOrder = world.PlayerBroker?.LastOrder ?? 0;
            goal.Begin(world, marks, state);
        }

        /// <summary>Lets go of the picked goal, or of all three until next week.</summary>
        public void Skip(GameWorld world, RunMarks marks)
        {
            if (_picked.Length > 0)
            {
                _picked = "";
                Draw(world, marks);
                return;
            }
            _offers.Clear();
            _skipped = true;
        }

        /// <summary>Three others, or three again after a skip.</summary>
        public void Others(GameWorld world, RunMarks marks)
        {
            if (_picked.Length > 0) return;
            _skipped = false;
            Draw(world, marks);
        }

        public WeeklyView Read(GameWorld world, RunMarks marks, long now)
        {
            var view = new WeeklyView { Skipped = _skipped, DaysLeft = DaysLeft(now), DoneThisWeek = _doneThisWeek, DoneEver = _doneEver, Streak = _streak, BestStreak = _bestStreak };
            if (_picked.Length > 0) view.Picked = One(world, marks, WeekGoals.Find(_picked)!, _state, true);
            foreach (string id in _offers)
            {
                WeekGoal goal = WeekGoals.Find(id)!;
                if (!Suits(world, marks, goal)) continue;
                var state = new WeekGoalState();
                Prepare(world, marks, goal, state);
                view.Offers.Add(One(world, marks, goal, state, false));
            }
            for (int i = _titles.Count - 1; i >= 0; i--) view.Latest.Add(_titles[i]);
            return view;
        }

        /// <summary>A challenge can leave out parts of the game. Goals from there would only lead to a closed door.</summary>
        private static bool Suits(GameWorld world, RunMarks marks, WeekGoal goal) => (!world.IsInChallenge || world.Challenge!.Allows(PartOf(goal.Area))) && goal.Fits(world, marks);

        private static PlayArea PartOf(GoalArea area)
        {
            switch (area)
            {
                case GoalArea.Trading: return PlayArea.Shares;
                case GoalArea.Property: return PlayArea.Property;
                case GoalArea.Business: return PlayArea.Businesses;
                case GoalArea.Banking: return PlayArea.Banks;
                case GoalArea.Family: return PlayArea.Family;
                case GoalArea.Rivals: return PlayArea.Rivals;
                default: return PlayArea.Life;
            }
        }

        private static WeeklyGoalView One(GameWorld world, RunMarks marks, WeekGoal goal, WeekGoalState state, bool picked)
        {
            var view = new WeeklyGoalView { Id = goal.Id, Area = goal.Area, Title = goal.TitleOf(world, state), Text = goal.Text, Place = goal.PlaceOf(state) };
            if (!picked) return view;
            long now = Math.Max(state.From, Math.Min(state.To, goal.Now(world, marks, state)));
            view.Part = state.To <= state.From ? Fix.Zero : Fix.Ratio((now - state.From) / Step(state), (state.To - state.From) / Step(state));
            view.Progress = goal.ProgressOf(state, now);
            return view;
        }

        /// <summary>Very large amounts are compared in larger steps, so that they fit.</summary>
        private static long Step(WeekGoalState state)
        {
            long step = 1;
            while ((state.To - state.From) / step > 1_000_000) step *= 10;
            return step;
        }

        // ---- Which three -----------------------------------------------------------------------------------

        private void Draw(GameWorld world, RunMarks marks)
        {
            _offers.Clear();
            Rng rng = Rng.ForStream(world.Seed, "weekly:" + (++_drawn).ToString(CultureInfo.InvariantCulture));
            List<GoalArea> areas = AreasOf(world);
            var used = new List<GoalArea>();

            // The first two from what the player does most. The third from anywhere else, so that there is always another way.
            for (int i = 0; i < areas.Count && _offers.Count < Offered - 1; i++) if (Add(world, marks, rng, goal => goal.Area == areas[i])) used.Add(areas[i]);
            Add(world, marks, rng, goal => !used.Contains(goal.Area));
            while (_offers.Count < Offered && Add(world, marks, rng, goal => true)) { }
        }

        private bool Add(GameWorld world, RunMarks marks, Rng rng, Predicate<WeekGoal> wanted)
        {
            var fits = new List<WeekGoal>();
            foreach (WeekGoal goal in WeekGoals.All) if (wanted(goal) && !_offers.Contains(goal.Id) && Suits(world, marks, goal)) fits.Add(goal);
            if (fits.Count == 0) return false;

            // Something new if there is any, or else whatever was offered longest ago.
            List<WeekGoal> fresh = fits.FindAll(goal => !_lately.Contains(goal.Id));
            string id = fresh.Count > 0 ? fresh[(int)rng.NextBelow(fresh.Count)].Id : _lately.Find(old => fits.Exists(goal => goal.Id == old))!;
            _offers.Add(id);
            _lately.Remove(id);
            _lately.Add(id);
            if (_lately.Count > NotAgain) _lately.RemoveAt(0);
            return true;
        }

        /// <summary>The parts of the game the player uses, the one they use most first. Half of it is where their money is, half what they did lately.</summary>
        internal static List<GoalArea> AreasOf(GameWorld world)
        {
            Person me = world.PlayerPerson;
            var money = new Money[7];
            BrokerAccount? account = world.PlayerBroker;
            if (account != null) money[(int)GoalArea.Trading] = Money.Max(Money.Zero, world.Broker.Equity(account));
            money[(int)GoalArea.Property] = world.EstateWorth(me);
            money[(int)GoalArea.Business] = world.BusinessWorth(me);
            money[(int)GoalArea.Banking] = world.BankWorth(me);
            money[(int)GoalArea.Everyday] = me.Job.Length > 0 ? me.YearlyPay : Money.Zero;
            Money all = Money.Zero;
            foreach (Money part in money) all += Money.Max(Money.Zero, part);

            var actions = new int[7];
            int count = 0;
            for (int i = world.Log.Count - 1; i >= 0 && count < ActionsRead && i >= world.Log.Count - 20 * ActionsRead; i--)
            {
                LoggedCommand item = world.Log[i];
                if (item.Code != CommandCode.Accepted || item.Actor != world.Player || !(AreaOf(item.Command) is GoalArea area)) continue;
                actions[(int)area]++;
                count++;
            }
            var points = new List<(GoalArea Area, Fix Points)>();
            for (int i = 0; i < money.Length; i++)
            {
                Fix part = Fix.Zero;
                if (all > Money.Zero && money[i] > Money.Zero) part += Fix.Ratio(money[i].Cents / 100, all.Cents / 100 + 1);
                if (count > 0) part += Fix.Ratio(actions[i], count);
                if (part >= Fix.Ratio(8, 100)) points.Add(((GoalArea)i, part));
            }
            points.Sort((a, b) => a.Points != b.Points ? b.Points.CompareTo(a.Points) : a.Area.CompareTo(b.Area));
            return points.ConvertAll(item => item.Area);
        }

        private static GoalArea? AreaOf(Command command)
        {
            switch (command)
            {
                case PlaceOrder _: case TradeOptions _: case BidForLaunch _: return GoalArea.Trading;
                case EstateCommand _: return GoalArea.Property;
                case FirmCommand _: case StorageCommand _: case SetCompanyPlan _: case MakeOffer _: return GoalArea.Business;
                case BankCommand _: return GoalArea.Banking;
                case FamilyCommand _: return GoalArea.Family;
                case RivalCommand _: return GoalArea.Rivals;
                case ApplyForJob _: case WorkShift _: case PlanSideWork _: case StartCourse _: case SetStudyHours _: return GoalArea.Everyday;
                default: return null;
            }
        }

        // ---- Saving ----------------------------------------------------------------------------------------

        public void Sync(StateSync s)
        {
            _week = s.Value("week", _week);
            _countedWeek = s.Value("counted_week", _countedWeek);
            _picked = s.Value("picked", _picked);
            _skipped = s.Value("skipped", _skipped);
            _drawn = s.Value("drawn", _drawn);
            _doneThisWeek = s.Value("done_this_week", _doneThisWeek);
            _doneEver = s.Value("done_ever", _doneEver);
            _streak = s.Value("streak", _streak);
            _bestStreak = s.Value("best_streak", _bestStreak);
            Words(s, "offers", _offers);
            Words(s, "lately", _lately);
            Words(s, "titles", _titles);
            s.Group("state", _state.Sync);
            if (!s.Loading) return;

            // A goal that a later version does not have any more is not worth losing a save for.
            _offers.RemoveAll(id => WeekGoals.Find(id) == null);
            if (_picked.Length > 0 && WeekGoals.Find(_picked) == null) _picked = "";
        }

        private static void Words(StateSync s, string name, List<string> list)
        {
            string all = s.Value(name, string.Join("\n", list));
            list.Clear();
            list.AddRange(all.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
        }
    }

    /// <summary>Where things stood when the player picked a goal.</summary>
    internal sealed class WeekGoalState
    {
        public long From, To;
        public long PickedAt, LastOrder;

        /// <summary>The number of the business, relative or rival it is about, or -1, with its name.</summary>
        public int Subject = -1;
        public string Name = "";

        /// <summary>Anything seen on the way, such as lots that were worn.</summary>
        public List<long> Seen { get; } = new List<long>();

        public void Clear()
        {
            From = To = PickedAt = LastOrder = 0;
            Subject = -1;
            Name = "";
            Seen.Clear();
        }

        public void Sync(StateSync s)
        {
            From = s.Value("from", From);
            To = s.Value("to", To);
            PickedAt = s.Value("picked_at", PickedAt);
            LastOrder = s.Value("last_order", LastOrder);
            Subject = s.Value("subject", Subject);
            Name = s.Value("name", Name);
            s.Packed("seen", Seen);
        }
    }

    internal enum GoalUnit
    {
        /// <summary>It is done or it is not.</summary>
        Once,
        Count,
        Dollars,

        /// <summary>Points from 0 to 100, in thousandths.</summary>
        Points,

        /// <summary>Parts of 1, in thousandths, read as percent.</summary>
        Percent,
    }

    /// <summary>One kind of weekly goal. It never says how to get there, only what there is to reach.</summary>
    internal sealed class WeekGoal
    {
        public readonly string Id;
        public readonly GoalArea Area;
        public readonly string Text;
        public readonly GoalUnit Unit;
        private readonly string _title, _place;
        public readonly Func<GameWorld, RunMarks, bool> Fits;
        public readonly Action<GameWorld, RunMarks, WeekGoalState> Begin;
        public readonly Func<GameWorld, RunMarks, WeekGoalState, long> Now;

        /// <summary>True once whatever it is about is gone.</summary>
        public Func<GameWorld, WeekGoalState, bool> IsLost = (world, state) => false;

        public WeekGoal(string id, GoalArea area, GoalUnit unit, string place, string title, string text, Func<GameWorld, RunMarks, bool> fits, Action<GameWorld, RunMarks, WeekGoalState> begin, Func<GameWorld, RunMarks, WeekGoalState, long> now)
        {
            Id = id;
            Area = area;
            Unit = unit;
            _place = place;
            _title = title;
            Text = text;
            Fits = fits;
            Begin = begin;
            Now = now;
        }

        public string TitleOf(GameWorld world, WeekGoalState state) => _title.Replace("{to}", Said(state.To)).Replace("{more}", Said(state.To - state.From)).Replace("{name}", state.Name);

        public string PlaceOf(WeekGoalState state) => _place.Replace("{subject}", state.Subject.ToString(CultureInfo.InvariantCulture));

        public string ProgressOf(WeekGoalState state, long now)
        {
            switch (Unit)
            {
                case GoalUnit.Once: return "";
                case GoalUnit.Count: return Said(now - state.From) + " of " + Said(state.To - state.From);
                default: return Said(now) + " of " + Said(state.To);
            }
        }

        private string Said(long value)
        {
            switch (Unit)
            {
                case GoalUnit.Dollars: return Money.FromUnits(value).Said.Replace(".00", "");
                case GoalUnit.Points: return Thousandths(value);
                case GoalUnit.Percent: return Thousandths(value * 100) + "%";
                default: return value.ToString("N0", CultureInfo.InvariantCulture);
            }
        }

        private static string Thousandths(long value) => (value / 1_000m).ToString("0.#", CultureInfo.InvariantCulture);
    }

    /// <summary>All weekly goals. Their IDs are saved, so they never change.</summary>
    internal static class WeekGoals
    {
        private const string Homepage = "portfolio";

        private static readonly Fix Worn = Fix.Ratio(65, 100), Fixed = Fix.Ratio(88, 100);

        public static readonly IReadOnlyList<WeekGoal> All = new[]
        {
            // ---- Everyday life ----
            Counted("learn", GoalArea.Everyday, GoalUnit.Points, "study", "Get {more} points better at something", "Finance, negotiation and management all count. Work, courses and running things teach you.",
                (world, marks) => true, 4_000, (world, marks, state) => Points(world.PlayerPerson.Skills.Finance) + Points(world.PlayerPerson.Skills.Negotiation) + Points(world.PlayerPerson.Skills.Management)),
            new WeekGoal("better_job", GoalArea.Everyday, GoalUnit.Once, "work", "Earn more at work than today", "A raise counts, and so does a better job.", (world, marks) => world.PlayerPerson.Job.Length > 0,
                (world, marks, state) => To(state, world.PlayerPerson.YearlyPay.Cents, world.PlayerPerson.YearlyPay.Cents + 1), (world, marks, state) => world.PlayerPerson.YearlyPay.Cents),
            new WeekGoal("first_job", GoalArea.Everyday, GoalUnit.Once, "work", "Find a job", "Any job. It pays the rent while you plan something bigger.", (world, marks) => world.PlayerPerson.Job.Length == 0 && marks.Worth < Money.FromUnits(200_000),
                (world, marks, state) => To(state, 0, 1), (world, marks, state) => world.PlayerPerson.Job.Length > 0 ? 1 : 0),
            Counted("score", GoalArea.Everyday, GoalUnit.Count, "credit", "Raise your credit score by {more} points", "Paid on time and with little of your limits used, it goes up by itself.",
                (world, marks) => Score(world) < 770, 10, (world, marks, state) => Score(world)),
            new WeekGoal("cushion", GoalArea.Everyday, GoalUnit.Dollars, Homepage, "Have {to} in the bank", "Only money in the bank counts, not shares or buildings.", (world, marks) => marks.Worth > Money.FromUnits(500) && marks.Worth < Money.FromUnits(2_000_000),
                (world, marks, state) => To(state, Dollars(Cash(world)), Neat(Dollars(Cash(world)) + Math.Max(500, Dollars(marks.Worth) / 10))), (world, marks, state) => Dollars(Cash(world))),
            new WeekGoal("course", GoalArea.Everyday, GoalUnit.Once, "study", "Finish a course", "A small one counts as much as a large one.", (world, marks) => world.PlayerPerson.Course.Length > 0 || (world.PlayerPerson.FinishedCourses.Count < 3 && marks.Worth < Money.FromUnits(2_000_000)),
                (world, marks, state) => To(state, world.PlayerPerson.FinishedCourses.Count, world.PlayerPerson.FinishedCourses.Count + 1), (world, marks, state) => world.PlayerPerson.FinishedCourses.Count),
            Counted("side_work", GoalArea.Everyday, GoalUnit.Count, "work", "Do {more} hours of side work", "Single shifts and weekly hours both count.", (world, marks) => marks.Worth < Money.FromUnits(100_000), 20, (world, marks, state) => SideHours(world)),
            new WeekGoal("owe_less", GoalArea.Everyday, GoalUnit.Dollars, "debts", "Pay back {more} of what you owe", "Loans, cards and your broker all count.", (world, marks) => Honors.Owed(world) >= Money.FromUnits(2_000),
                (world, marks, state) => { state.Seen.Add(Dollars(Honors.Owed(world))); To(state, 0, Neat(Dollars(Honors.Owed(world)) / 5)); }, (world, marks, state) => state.Seen[0] - Dollars(Honors.Owed(world))),
            new WeekGoal("grow", GoalArea.Everyday, GoalUnit.Dollars, "worth", "Bring your net worth to {to}", "However you like. There are many ways to get there.", (world, marks) => marks.Worth >= Money.FromUnits(1_000),
                (world, marks, state) => To(state, Dollars(marks.Worth), Neat(Dollars(marks.Worth) + Dollars(marks.Worth) / 20)), (world, marks, state) => Dollars(marks.Worth)),
            new WeekGoal("new_best", GoalArea.Everyday, GoalUnit.Dollars, "worth", "Beat your best net worth of {to}", "You have been there before.", (world, marks) => marks.BestWorth >= Money.FromUnits(10_000) && marks.Worth < marks.BestWorth * Fix.Ratio(95, 100) && marks.Worth > marks.BestWorth * Fix.Ratio(50, 100),
                (world, marks, state) => To(state, Dollars(marks.Worth), Dollars(marks.BestWorth) + 1), (world, marks, state) => Dollars(marks.Worth)),

            // ---- Trading ----
            new WeekGoal("first_share", GoalArea.Trading, GoalUnit.Once, "market", "Buy your first share", "One share is enough to own a part of a company.", (world, marks) => world.HasMarket && world.PlayerPerson.HasBrokerage && world.PlayerBroker?.History.Count == 0,
                (world, marks, state) => To(state, 0, 1), (world, marks, state) => world.PlayerBroker?.History.Count > 0 ? 1 : 0),
            new WeekGoal("open_account", GoalArea.Trading, GoalUnit.Once, "market", "Open a brokerage account", "It costs nothing, and you need one to buy shares.", (world, marks) => world.HasMarket && !world.PlayerPerson.HasBrokerage && Cash(world) >= Money.FromUnits(300),
                (world, marks, state) => To(state, 0, 1), (world, marks, state) => world.PlayerPerson.HasBrokerage ? 1 : 0),
            Counted("three_wins", GoalArea.Trading, GoalUnit.Count, "journal", "Close {more} trades with a profit", "Large or small, long or short.", Trades, 3, (world, marks, state) => Count(world, state, trade => trade.Gain > Money.Zero)),
            Counted("short_win", GoalArea.Trading, GoalUnit.Once, "market", "Make a profit on a short sale", "Sell borrowed shares, and buy them back for less.", (world, marks) => Trades(world, marks) && world.PlayerBroker!.History.Count >= 5, 1,
                (world, marks, state) => Count(world, state, trade => trade.Side == TradeSide.Cover && trade.Gain > Money.Zero && !world.IsContract(trade.Listing))),
            Counted("good_trade", GoalArea.Trading, GoalUnit.Once, "market", "Make 5% or more on one trade", "It may take an hour or a month.", Trades, 1, (world, marks, state) => Count(world, state, trade => !world.IsContract(trade.Listing) && trade.Gain * Fix.FromInt(20) >= Paid(trade) && trade.Gain > Money.Zero)),
            Counted("contract_win", GoalArea.Trading, GoalUnit.Once, "market", "Make a profit on a future or a currency", "Up or down, both ways can win.", (world, marks) => Trades(world, marks) && world.PlayerBroker!.History.Exists(trade => world.IsContract(trade.Listing)), 1,
                (world, marks, state) => Count(world, state, trade => world.IsContract(trade.Listing) && trade.Gain > Money.Zero)),
            new WeekGoal("account", GoalArea.Trading, GoalUnit.Dollars, "journal", "Earn {to} with your brokerage account", "What you put in does not count. What your shares gain does.", (world, marks) => Trades(world, marks) && world.Broker.Equity(world.PlayerBroker!) >= Money.FromUnits(1_000),
                (world, marks, state) => { state.Seen.Add(Dollars(RunMarks.ProfitOf(world.Broker, world.PlayerBroker!))); To(state, 0, Neat(Dollars(world.Broker.Equity(world.PlayerBroker!)) / 25)); },
                (world, marks, state) => world.PlayerBroker == null ? 0 : Dollars(RunMarks.ProfitOf(world.Broker, world.PlayerBroker)) - state.Seen[0]),
            new WeekGoal("five_kinds", GoalArea.Trading, GoalUnit.Count, "market", "Own shares in companies of five different kinds", "What hurts one of them often helps another.", (world, marks) => Trades(world, marks) && Industries(world) < 5,
                (world, marks, state) => To(state, 0, 5), (world, marks, state) => Industries(world)),

            // ---- Property ----
            new WeekGoal("fix_up", GoalArea.Property, GoalUnit.Once, "property", "Fix up a worn building and rent it out", "One you own, or one you buy for it.", (world, marks) => world.HasEstate && (Lots(world) > 0 || marks.Worth >= Money.FromUnits(150_000)),
                (world, marks, state) => { To(state, 0, 1); SeeWorn(world, state); }, (world, marks, state) => { SeeWorn(world, state); return AnyLot(world, lot => state.Seen.Contains(lot.Lot) && lot.Condition >= Fixed && lot.Let > 0) ? 1 : 0; }),
            Counted("another_lot", GoalArea.Property, GoalUnit.Once, "property", "Add a building to the ones you own", "At a sale, at an auction, or built by you.", (world, marks) => Lots(world) >= 1, 1, (world, marks, state) => Lots(world)),
            new WeekGoal("first_lot", GoalArea.Property, GoalUnit.Once, "property", "Buy your first property", "A home to live in, or one to rent out.", (world, marks) => world.HasEstate && Lots(world) == 0 && marks.Worth >= Money.FromUnits(20_000),
                (world, marks, state) => To(state, 0, 1), (world, marks, state) => Lots(world) > 0 ? 1 : 0),
            new WeekGoal("more_rent", GoalArea.Property, GoalUnit.Dollars, "property", "Collect {to} of rent in one month", "Higher rents, fewer empty rooms, or more of them.", (world, marks) => Rent(world) >= Money.FromUnits(200),
                (world, marks, state) => To(state, Dollars(Rent(world)), Neat(Dollars(Rent(world)) * 11 / 10)), (world, marks, state) => Dollars(Rent(world))),
            Counted("upgrade", GoalArea.Property, GoalUnit.Once, "property", "Finish an upgrade on a building", "A floor on top, or something that tenants like.", (world, marks) => Lots(world) >= 1, 1, (world, marks, state) => Upgrades(world)),
            new WeekGoal("nothing_worn", GoalArea.Property, GoalUnit.Once, "property", "Have no worn building left", "Fix the ones in poor shape, or sell them.", (world, marks) => AnyLot(world, lot => lot.Condition < Worn) && Lots(world) >= 2,
                (world, marks, state) => To(state, 0, 1), (world, marks, state) => Lots(world) > 0 && !AnyLot(world, lot => lot.Condition < Worn) ? 1 : 0),
            Counted("new_city", GoalArea.Property, GoalUnit.Once, "property", "Own something in a city where you own nothing yet", "Prices and rents differ a lot from city to city.", (world, marks) => Lots(world) >= 3, 1, (world, marks, state) => Cities(world)),

            // ---- Businesses ----
            new WeekGoal("first_firm", GoalArea.Business, GoalUnit.Once, "companies", "Own a business", "Start a small one, or buy one that runs already.", (world, marks) => world.HasFirms && Firms(world).Count == 0 && marks.Worth >= Money.FromUnits(15_000),
                (world, marks, state) => To(state, 0, 1), (world, marks, state) => Firms(world).Count > 0 ? 1 : 0),
            Counted("second_site", GoalArea.Business, GoalUnit.Once, "companies", "Open another location", "For any business of yours. It counts once the doors are open.", (world, marks) => Firms(world).Count >= 1, 1, (world, marks, state) => Sites(world)),
            Counted("another_firm", GoalArea.Business, GoalUnit.Once, "companies", "Add a business to the ones you own", "Two that need each other can be worth more than two.", (world, marks) => Firms(world).Count >= 1, 1, (world, marks, state) => Firms(world).Count),
            new WeekGoal("best_quarter", GoalArea.Business, GoalUnit.Dollars, "companies", "Earn {to} with one business in one quarter", "That would be more than any of yours has made so far.", (world, marks) => Best(world) >= Money.FromUnits(500),
                (world, marks, state) => To(state, 0, Neat(Dollars(Best(world)) * 21 / 20)), (world, marks, state) => Dollars(Best(world))),
            new WeekGoal("known", GoalArea.Business, GoalUnit.Percent, "firm:{subject}", "Bring the reputation of {name} to {to}", "Quality, prices, and people who like to work there.", (world, marks) => Firms(world).Exists(firm => firm.Reputation < Fix.Ratio(12, 10)),
                (world, marks, state) =>
                {
                    Firm least = Firms(world)[0];
                    foreach (Firm firm in Firms(world)) if (firm.Reputation < least.Reputation) least = firm;
                    (state.Subject, state.Name) = (least.Number, least.Name);
                    To(state, Points(least.Reputation), Points(least.Reputation) / 10 * 10 + 60);
                },
                (world, marks, state) => world.Firms.Find(state.Subject) is Firm firm ? Points(firm.Reputation) : 0) { IsLost = (world, state) => world.Firms.Find(state.Subject)?.Owner != world.Player },

            // ---- Banks ----
            new WeekGoal("deposits", GoalArea.Banking, GoalUnit.Dollars, "banks", "Bring the deposits of your banks to {to}", "Savers look at the rate, at the fees, and at how safe you are.", (world, marks) => Deposits(world) >= Money.FromUnits(100_000),
                (world, marks, state) => To(state, Dollars(Deposits(world)), Neat(Dollars(Deposits(world)) * 21 / 20)), (world, marks, state) => Dollars(Deposits(world))),
            new WeekGoal("bank_quarter", GoalArea.Banking, GoalUnit.Once, "banks", "Have a bank's best quarter so far", "Better loans, more savers, or fewer costs.", (world, marks) => Banks(world).Exists(bank => bank.Reports.Count >= 2),
                (world, marks, state) => To(state, BestBank(world), BestBank(world) + 1), (world, marks, state) => BestBank(world)),

            // ---- Family ----
            new WeekGoal("closer", GoalArea.Family, GoalUnit.Points, "relative:{subject}", "Get closer to {name}", "Time together counts most.", (world, marks) => Nearest(world) != null,
                (world, marks, state) =>
                {
                    Relative item = Nearest(world)!;
                    (state.Subject, state.Name) = (item.Number, item.Name);
                    To(state, Points(item.Closeness), Points(item.Closeness) + 6_000);
                },
                (world, marks, state) => Relative(world, state) is Relative item ? Points(item.Closeness) : 0) { IsLost = (world, state) => Relative(world, state) == null },
            new WeekGoal("outing", GoalArea.Family, GoalUnit.Once, "family", "Do something nice with your family", "An evening, a day, or something bigger.", (world, marks) => Nearest(world) != null,
                (world, marks, state) => To(state, world.FamilyOf(world.Player).LastOuting.DayNumber, Math.Max(world.FamilyOf(world.Player).LastOuting.DayNumber, world.Today.DayNumber - 1) + 1), (world, marks, state) => world.FamilyOf(world.Player).LastOuting.DayNumber),

            // ---- Rivals ----
            new WeekGoal("pass_rival", GoalArea.Rivals, GoalUnit.Dollars, "rival:{subject}", "Pass {name}", "Have more than they have. They will notice.", (world, marks) => ToPass(world, marks) != null,
                (world, marks, state) =>
                {
                    Rival rival = ToPass(world, marks)!;
                    (state.Subject, state.Name) = (rival.Number, rival.Name);
                    To(state, 0, Math.Max(1, Dollars(world.WorthOf(rival))));
                },
                (world, marks, state) =>
                {
                    if (!(Rival(world, state) is Rival rival)) return 0;

                    // They do not stand still either.
                    state.To = Math.Max(1, Dollars(world.WorthOf(rival)));
                    return Math.Max(0, Dollars(marks.Worth));
                }) { IsLost = (world, state) => Rival(world, state) == null },
            Counted("outbid", GoalArea.Rivals, GoalUnit.Once, "property", "Win an auction against a rival", "They have to bid too, so choose one where their name shows.", (world, marks) => world.HasRivals && world.RivalsRace && world.Rivals.Count > 0 && Lots(world) >= 1, 1, (world, marks, state) =>
            {
                int lost = 0;
                foreach (Rival rival in world.Rivals) lost += rival.Lost;
                return lost;
            }),
        };

        public static WeekGoal? Find(string id)
        {
            foreach (WeekGoal goal in All) if (goal.Id == id) return goal;
            return null;
        }

        /// <summary>A goal that is reached when a count is so much higher than when it was picked.</summary>
        private static WeekGoal Counted(string id, GoalArea area, GoalUnit unit, string place, string title, string text, Func<GameWorld, RunMarks, bool> fits, long more, Func<GameWorld, RunMarks, WeekGoalState, long> now) =>
            new WeekGoal(id, area, unit, place, title, text, fits, (world, marks, state) => { long from = now(world, marks, state); To(state, from, from + more); }, now);

        private static void To(WeekGoalState state, long from, long to)
        {
            state.From = from;
            state.To = Math.Max(from + 1, to);
        }

        /// <summary>Two figures are enough for a goal.</summary>
        private static long Neat(long dollars)
        {
            long step = 1;
            while (dollars / step >= 1_000) step *= 10;
            return Math.Max(1, (dollars + step - 1) / step * step);
        }

        private static long Dollars(Money amount) => amount.Cents / 100;
        private static long Points(Fix value) => value.Raw / (Fix.Scale / 1_000);
        private static Money Cash(GameWorld world) => world.GetAccount(world.PlayerPerson.Cash).Balance;
        private static int Score(GameWorld world) => world.Life.ScoreOf(world.PlayerPerson, world.Today).Value;

        private static long SideHours(GameWorld world)
        {
            long hours = 0;
            foreach (SideJob job in world.PlayerPerson.SideJobs) hours += job.HoursWorked;
            return hours;
        }

        private static bool Trades(GameWorld world, RunMarks marks) => world.PlayerBroker != null && world.PlayerBroker.History.Count > 0;

        /// <summary>What the closed part of a trade had cost, or brought when it was sold short.</summary>
        private static Money Paid(TradeRecord trade) => trade.Side == TradeSide.Sell ? trade.Value - trade.Gain : trade.Value + trade.Gain;

        /// <summary>Orders since the goal was picked with a trade that fits.</summary>
        private static long Count(GameWorld world, WeekGoalState state, Predicate<TradeRecord> fits)
        {
            if (world.PlayerBroker == null) return 0;
            var orders = new List<long>();
            long alone = 0;
            List<TradeRecord> history = world.PlayerBroker.History;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                TradeRecord trade = history[i];
                long at = (trade.Date.DayNumber - world.Started.DayNumber) * GameClock.TicksPerDay + trade.Hour;
                if (at <= state.PickedAt && trade.Order <= state.LastOrder)
                {
                    if (at < state.PickedAt - 2 * GameClock.TicksPerDay) break;
                    continue;
                }
                if (!fits(trade)) continue;
                if (trade.Order == 0) alone++;
                else if (!orders.Contains(trade.Order)) orders.Add(trade.Order);
            }
            return orders.Count + alone;
        }

        private static int Industries(GameWorld world)
        {
            if (world.PlayerBroker == null) return 0;
            var seen = new HashSet<Sim.Companies.Sector>();
            foreach (Sim.Markets.Lot lot in world.PlayerBroker.Lots) if (lot.Shares > 0 && world.Companies.At(lot.Listing) is Sim.Companies.Company company) seen.Add(company.Settings.Sector);
            return seen.Count;
        }

        // ---- Property ----

        private static int Lots(GameWorld world)
        {
            int count = 0;
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (IsBuilding(world, lot)) count++;
            return count;
        }

        private static bool IsBuilding(GameWorld world, Holding lot) => lot.Owner == world.Player && lot.Building >= 0;

        private static bool AnyLot(GameWorld world, Predicate<Holding> fits)
        {
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (IsBuilding(world, lot) && fits(lot)) return true;
            return false;
        }

        private static void SeeWorn(GameWorld world, WeekGoalState state)
        {
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (IsBuilding(world, lot) && lot.Condition < Worn && !state.Seen.Contains(lot.Lot)) state.Seen.Add(lot.Lot);
        }

        private static Money Rent(GameWorld world)
        {
            Money rent = Money.Zero;
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (IsBuilding(world, lot)) rent += lot.LastRent;
            return rent;
        }

        private static long Upgrades(GameWorld world)
        {
            long count = 0;
            if (world.HasEstate)
                foreach (Holding lot in world.Estate.Holdings)
                {
                    if (!IsBuilding(world, lot)) continue;
                    count += lot.ExtraFloors;
                    for (int left = lot.Extras; left != 0; left &= left - 1) count++;
                }
            return count;
        }

        private static long Cities(GameWorld world)
        {
            var seen = new HashSet<int>();
            if (world.HasEstate) foreach (Holding lot in world.Estate.Holdings) if (IsBuilding(world, lot)) seen.Add(world.Estate.CityOf(lot.Lot));
            return seen.Count;
        }

        // ---- Businesses and banks ----

        private static List<Firm> Firms(GameWorld world)
        {
            var mine = new List<Firm>();
            if (world.HasFirms) foreach (Firm firm in world.Firms.Firms) if (firm.Owner == world.Player) mine.Add(firm);
            return mine;
        }

        private static long Sites(GameWorld world)
        {
            long count = 0;
            foreach (Firm firm in Firms(world)) count += firm.Sites;
            return count;
        }

        /// <summary>The most one of the player's businesses earned in a quarter.</summary>
        private static Money Best(GameWorld world)
        {
            Money best = Money.Zero;
            foreach (Firm firm in Firms(world)) foreach (FirmReport report in firm.Reports) best = Money.Max(best, report.Profit);
            return best;
        }

        private static List<Bank> Banks(GameWorld world)
        {
            var mine = new List<Bank>();
            if (world.HasBanks) foreach (Bank bank in world.Banks.Banks) if (bank.Owner == world.Player) mine.Add(bank);
            return mine;
        }

        private static Money Deposits(GameWorld world)
        {
            Money total = Money.Zero;
            foreach (Bank bank in Banks(world)) if (bank.Reports.Count > 0) total += bank.Reports[bank.Reports.Count - 1].Deposits;
            return total;
        }

        private static long BestBank(GameWorld world)
        {
            long best = long.MinValue / 2;
            foreach (Bank bank in Banks(world)) foreach (BankReport report in bank.Reports) best = Math.Max(best, Dollars(report.Profit));
            return best;
        }

        // ---- People ----

        /// <summary>The partner or child of the player who is least close, with room to get closer.</summary>
        private static Relative? Nearest(GameWorld world)
        {
            if (!world.HasFamilies) return null;
            Relative? found = null;
            foreach (Relative item in world.FamilyOf(world.Player).Relatives)
                if (!item.IsGone && (item.Tie == FamilyTie.Married || item.Tie == FamilyTie.Dating || item.Tie == FamilyTie.Child) && item.Closeness < Fix.FromInt(85) && (found == null || item.Closeness < found.Closeness)) found = item;
            return found;
        }

        private static Relative? Relative(GameWorld world, WeekGoalState state) => world.HasFamilies && world.FamilyOf(world.Player).Find(state.Subject) is Relative item && !item.IsGone && item.Name == state.Name ? item : null;

        /// <summary>The closest rival who is ahead, if they can be reached within a few weeks.</summary>
        private static Rival? ToPass(GameWorld world, RunMarks marks)
        {
            Rival? found = null;
            if (world.HasRivals)
                foreach (Rival rival in world.Rivals)
                {
                    Money worth = world.WorthOf(rival);
                    if (worth > marks.Worth && worth <= marks.Worth * Fix.Ratio(16, 10) && (found == null || worth < world.WorthOf(found))) found = rival;
                }
            return found;
        }

        private static Rival? Rival(GameWorld world, WeekGoalState state)
        {
            foreach (Rival rival in world.Rivals) if (rival.Number == state.Subject) return rival;
            return null;
        }
    }
}
