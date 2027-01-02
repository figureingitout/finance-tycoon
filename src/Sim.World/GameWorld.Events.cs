using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Recessions, booms and everything else that happens to the whole country, a line of business or a city. Only dice
    /// and the state of the economy choose them. Prices always hold what the crowd expects, so no headline is free money.
    /// </summary>
    public sealed partial class GameWorld
    {
        private const int EventsAtOnce = 2, EventsKept = 30, QuietDaysAtStart = 90, WorkdaysInYear = 260;
        private const int WholeMarket = 0, TheCity = -1;

        /// <summary>The middle of the sizes that the dice give.</summary>
        private static readonly Fix UsualSize = Fix.One;

        private readonly Rng _eventRng;
        private readonly List<WorldEvent> _worldEvents = new List<WorldEvent>();
        private int _lastEvent;

        /// <summary>Everything that goes on or went on lately, oldest first.</summary>
        public IReadOnlyList<WorldEvent> WorldEvents => _worldEvents;

        /// <summary>False for worlds that know no events at all.</summary>
        public bool HasWorldEvents => Settings.Events != null;
        public IReadOnlyList<EventSettings> EventKinds => Settings.Events!.Kinds;
        public EventSettings? EventKind(string id) => Settings.Events?.Find(id);

        /// <summary>The line of business or the city it is about, in words, or empty.</summary>
        public string PlaceOf(WorldEvent item) => item.Sector is Sector sector ? CompanyEngine.WordsFor(sector) : item.City >= 0 ? Settings.Map!.Cities[item.City].Name : "";

        private static string Named(string text, string place)
        {
            string capital = place.Length == 0 ? "" : char.ToUpperInvariant(place[0]) + place.Substring(1);
            string full = text.Replace(". {0}", ". " + capital).Replace("{0}", place);
            return char.ToUpperInvariant(full[0]) + full.Substring(1);
        }

        private void SyncEvents(StateSync s)
        {
            // A game saved before there were events starts with none under way.
            if (!s.Value("open", Settings.Events != null)) return;
            if (Settings.Events == null) throw new ArgumentException("This save has world events, but these settings have none.");
            s.Group("random", _eventRng.Sync);
            _lastEvent = s.Value("last", _lastEvent);
            s.List("events", _worldEvents, WorldEvent.Sync);
            if (!s.Loading) return;
            foreach (WorldEvent item in _worldEvents)
                if (EventKind(item.Kind) == null) throw new ArgumentException("This save has an event called \"" + item.Kind + "\", which this version of the game does not have.");
            PushShares();
        }

        // ---- Every morning ---------------------------------------------------------------------------------

        private void StepEvents()
        {
            EventsSettings? all = Settings.Events;
            if (all == null) return;

            // What events do to prices goes by the date, and shares trade at night too.
            if (Hour == 0) PushShares();
            if (Hour != CompanyEngine.ResultsHour) return;
            if (!Today.IsWeekend)
            {
                foreach (WorldEvent item in _worldEvents.ToArray()) if (!item.IsOver && Today >= item.Next) Continue(item, all);
                DrawEvents(all);
            }
            foreach (WorldEvent item in _worldEvents)
            {
                EventSettings kind = EventKind(item.Kind)!;
                if (item.Stage == EventStage.Course && kind.Worry > Fix.Zero) _banks?.Frighten(kind.Worry * item.Size * Fix.Min(Fix.One, (Fix.One - item.Chance) * Fix.FromInt(2)));
            }
            PushShares();
        }

        /// <summary>The dice roll the same number of times whether or not something may begin.</summary>
        private void DrawEvents(EventsSettings all)
        {
            EventSettings recession = all.Kinds.Find(item => item.IsRecession)!;
            Fix slumpChance = _macro.SlumpChance * Fix.Ratio(12, WorkdaysInYear) / recession.Signs!.Chance, otherChance = all.PerYear * Fix.Ratio(1, WorkdaysInYear);
            bool slump = _eventRng.Chance(slumpChance), other = _eventRng.Chance(otherChance);
            if (!Rules.WorldEvents || Today.DayNumber - Started.DayNumber < QuietDaysAtStart) return;
            int open = 0;
            foreach (WorldEvent item in _worldEvents) if (!item.IsOver) open++;
            PayForRisk(all, GoesOn(recession) ? Fix.Zero : slumpChance, open < EventsAtOnce ? otherChance : Fix.Zero);
            if (slump && !GoesOn(recession)) BeginEvent(recession, null, -1, false);
            else if (other && open < EventsAtOnce) PickEvent(all);
        }

        /// <summary>
        /// Most events are bad for shares. Whoever holds shares is paid for that: every day without news brings as much as
        /// the first headlines take on average. Without it, shares would sink from event to event.
        /// </summary>
        private void PayForRisk(EventsSettings all, Fix slumpChance, Fix otherChance)
        {
            if (_companies == null) return;
            Fix total = Fix.Zero, market = Fix.Zero;
            var sectors = new Fix[SectorPlaces];
            foreach (EventSettings kind in all.Kinds) if (MayBegin(kind)) total += kind.Weight;
            foreach (EventSettings kind in all.Kinds)
            {
                if (!kind.IsRecession && !MayBegin(kind)) continue;
                Fix chance = kind.IsRecession ? slumpChance : otherChance * kind.Weight / total;
                if (kind.Signs != null) chance *= kind.Signs.Chance;
                foreach (EventTarget target in kind.Targets)
                {
                    Fix move = chance * target.Hit * UsualSize;
                    if (target.Picked) foreach (Sector sector in kind.Sectors) sectors[(int)sector] -= move * Fix.Ratio(1, kind.Sectors.Count);
                    else if (target.Sector is Sector one) sectors[(int)one] -= move;
                    else market -= move;
                }
            }
            _companies.PayForRisk(market, sectors);
        }

        private bool GoesOn(EventSettings kind) => _worldEvents.Exists(item => !item.IsOver && item.Kind == kind.Id);
        private bool GoesOn(EventGroup group) => _worldEvents.Exists(item => !item.IsOver && EventKind(item.Kind)!.Group == group);

        private void PickEvent(EventsSettings all)
        {
            Fix total = Fix.Zero;
            foreach (EventSettings kind in all.Kinds) if (MayBegin(kind)) total += kind.Weight;
            if (total <= Fix.Zero) return;
            Fix pick = Fix.FromRaw(_eventRng.NextBelow(total.Raw));
            foreach (EventSettings kind in all.Kinds)
            {
                if (!MayBegin(kind)) continue;
                if (pick < kind.Weight)
                {
                    BeginEvent(kind, null, -1, false);
                    return;
                }
                pick -= kind.Weight;
            }
        }

        private bool MayBegin(EventSettings kind) => !kind.IsRecession && !GoesOn(kind.Group) && (!kind.InCity || HasEstate);

        private void BeginEvent(EventSettings kind, Sector? sector, int city, bool atOnce)
        {
            var item = new WorldEvent { Number = ++_lastEvent, Kind = kind.Id, Began = Today, Size = Fix.Ratio(70 + _eventRng.NextBelow(61), 100) };
            if (kind.Sectors.Count > 0) item.Sector = sector ?? kind.Sectors[(int)_eventRng.NextBelow(kind.Sectors.Count)];
            if (kind.InCity) item.City = city >= 0 ? city : (int)_eventRng.NextBelow(Settings.Map!.HomeCities);
            foreach (EventTarget target in kind.Targets)
            {
                Sector? of = target.Picked ? item.Sector : target.Sector;
                item.Pushes.Add(new EventPush { Of = of == null ? WholeMarket : (int)of.Value, Hit = target.Hit, Swing = target.Swing });
            }
            if (kind.InCity) item.Pushes.Add(new EventPush { Of = TheCity, Hit = kind.CityHit, Swing = kind.CitySwing });
            _worldEvents.Add(item);
            int over = _worldEvents.Count > EventsKept ? _worldEvents.FindIndex(old => old.IsOver) : -1;
            if (over >= 0) _worldEvents.RemoveAt(over);

            if (kind.Signs == null || atOnce)
            {
                Strike(item, kind, kind.Signs == null ? kind.Strikes : kind.Signs.Yes);
                return;
            }
            StartStage(item, kind.Signs, EventStage.Signs);
            foreach (EventPush push in item.Pushes) EventMath.PrepareSigns(push, item.Size);
            Report(item, kind.Begins);
        }

        private void StartStage(WorldEvent item, EventStageSettings stage, EventStage now)
        {
            item.Stage = now;
            item.Chance = stage.Chance;
            item.EndsYes = _eventRng.Chance(stage.Chance);
            item.BeatsLeft = stage.FewestBeats + (int)_eventRng.NextBelow(stage.MostBeats - stage.FewestBeats + 1);
            item.Next = NextHeadline(stage);
        }

        private GameDate NextHeadline(EventStageSettings stage) => Today.AddDays(stage.FewestDays + _eventRng.NextBelow(stage.MostDays - stage.FewestDays + 1)).NextWorkday();

        private void Continue(WorldEvent item, EventsSettings all)
        {
            EventSettings kind = EventKind(item.Kind)!;
            bool signs = item.Stage == EventStage.Signs;
            EventStageSettings stage = signs ? kind.Signs! : kind.Course;
            if (item.BeatsLeft > 0)
            {
                item.BeatsLeft--;
                bool report = _eventRng.Chance(Fix.Ratio(1, 2)), right = _eventRng.Chance(report ? all.ReportIsRight : all.TalkIsRight), yes = right == item.EndsYes;
                List<string> texts = yes ? report ? stage.YesReport : stage.YesTalk : report ? stage.NoReport : stage.NoTalk;
                item.Next = NextHeadline(stage);

                // Nothing new to say. Old news does not move prices.
                if (texts.TrueForAll(text => IsUsed(item, text))) return;
                item.Chance = EventMath.After(item.Chance, yes, report ? all.CrowdTrustsReport : all.CrowdTrustsTalk);
                Report(item, texts);
                return;
            }
            if (signs && item.EndsYes)
            {
                Strike(item, kind, stage.Yes);
                return;
            }
            item.Chance = item.EndsYes ? Fix.One : Fix.Zero;
            Report(item, item.EndsYes ? stage.Yes : stage.No);
            item.EndedWell = !signs && item.EndsYes;
            item.Stage = EventStage.Over;
            item.Ended = Today;
            Settle(item);
        }

        // ---- What it does ----------------------------------------------------------------------------------

        /// <summary>The day it happens.</summary>
        private void Strike(WorldEvent item, EventSettings kind, List<string> texts)
        {
            item.Struck = Today;
            StartStage(item, kind.Course, EventStage.Course);
            foreach (EventPush push in item.Pushes) EventMath.PrepareCourse(push, item.Size, item.Chance);
            string text = Report(item, texts);
            Tell(Player, NoticeKind.Info, text + ".", NoticeTopic.World);

            Fix spending = kind.Spending * item.Size;
            item.Spending = Fix.Max(Fix.Zero, -spending);
            if (spending != Fix.Zero) _macro.AddShock(MacroShockKind.Demand, spending);
            if (kind.Costs != Fix.Zero) _macro.AddShock(MacroShockKind.Supply, kind.Costs * item.Size);
            if (kind.Hired != Fix.Zero) _macro.Hire(kind.Hired * item.Size);
            if (kind.InCity) Estate.Market.MoveJobs(item.City, kind.CityJobs * item.Size);
            StopGoods(kind, item.Size);
            HurtCompanies(kind, item.Size);
        }

        private void StopGoods(EventSettings kind, Fix size)
        {
            if (_goods == null || kind.Goods.Count == 0) return;
            int regions = _goods.Settings.Regions.Count, first = (int)_eventRng.NextBelow(regions);
            Fix part = Fix.Min(kind.GoodsPart * size, Fix.Ratio(90, 100));
            foreach (int good in kind.Goods)
            {
                // Only regions that make much of it, or the shortage would be one in name only.
                for (int i = 0, left = kind.GoodsRegions; i < regions && left > 0; i++)
                {
                    int region = (first + i) % regions;
                    if (_goods.Settings.Goods[good].MadeIn[region] < Fix.Ratio(1, 10)) continue;
                    GoodsNews news = _goods.StopMakers(good, region, part, Today.AddDays(kind.GoodsDays));
                    _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.GoodsNews, default, -1, "", default, default, news));
                    left--;
                }
            }
        }

        private void HurtCompanies(EventSettings kind, Fix size)
        {
            if (kind.MostVictims == 0) return;
            int count = kind.FewestVictims + (int)_eventRng.NextBelow(kind.MostVictims - kind.FewestVictims + 1);
            if (_companies == null) return;
            var able = new List<Company>();
            foreach (Company company in _companies.Companies) if (company.State == CompanyState.Listed && !company.InCourt) able.Add(company);
            for (; count > 0 && able.Count > 0; count--)
            {
                int at = (int)_eventRng.NextBelow(able.Count);
                Company company = able[at];
                able.RemoveAt(at);
                Money cost = Property.Estate.Rounded(company.YearRevenue() * (kind.VictimCost * size));
                _companies.Hurt(company, cost, kind.VictimText.Replace("{0}", cost.Said), Today, _companyNews);
            }
        }

        /// <summary>How many more or fewer customers private businesses in a line of business have right now, as a part.</summary>
        private Fix CustomersIn(Sector sector)
        {
            Fix more = Fix.Zero;
            foreach (WorldEvent item in _worldEvents)
            {
                if (item.Stage != EventStage.Course || (item.Sector != null && item.Sector != sector)) continue;
                more += EventKind(item.Kind)!.Customers * item.Size;
            }
            return Fix.Max(more, -Fix.Ratio(1, 2));
        }

        private const int SectorPlaces = 12;

        /// <summary>Adds up what every event does to shares, with what is left of slumps in the figures, and moves prices in cities.</summary>
        private void PushShares()
        {
            Fix market = Fix.Zero;
            var sectors = new Fix[SectorPlaces];
            foreach (WorldEvent item in _worldEvents)
            {
                if (item.HasStruck) market += EventMath.AlreadyExpected(item.Spending, Today.DayNumber - item.Struck.DayNumber);
                if (item.IsOver) continue;
                foreach (EventPush push in item.Pushes)
                {
                    if (push.Of == WholeMarket) market += push.Now;
                    else if (push.Of > 0) sectors[push.Of] += push.Now;
                }
            }
            _companies?.SetEventPush(market, sectors);
            UpdatePulls();
        }

        /// <summary>The event is over. What it did stays, and is now part of what companies and cities are.</summary>
        private void Settle(WorldEvent item)
        {
            Fix market = Fix.Zero;
            var sectors = new Fix[SectorPlaces];
            foreach (EventPush push in item.Pushes)
            {
                if (push.Of == WholeMarket) market += push.Now;
                else if (push.Of > 0) sectors[push.Of] += push.Now;
            }
            // Today's news has to be in the prices before it can stay there.
            item.Stage = EventStage.Course;
            PushShares();
            item.Stage = EventStage.Over;
            _companies?.SettleEvent(market, sectors, Today);
        }

        /// <summary>Publishes one headline, picking one that this event has not used yet if there is one, and moves prices to what the crowd makes of it.</summary>
        private string Report(WorldEvent item, List<string> texts)
        {
            int first = (int)_eventRng.NextBelow(texts.Count);
            string text = "";
            for (int i = 0; i < texts.Count; i++)
            {
                text = Named(texts[(first + i) % texts.Count], PlaceOf(item));
                if (!IsUsed(item, texts[(first + i) % texts.Count])) break;
            }
            item.Lines.Add(new StoryLine(Today, text));
            _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.WorldNews, default, -1, text));
            foreach (EventPush push in item.Pushes)
            {
                Fix now = EventMath.Expected(push, item.Chance);
                if (push.Of == TheCity) _estate?.MovePrices(item.City, now - push.Now);
                push.Now = now;
            }
            return text;
        }

        private bool IsUsed(WorldEvent item, string text)
        {
            string named = Named(text, PlaceOf(item));
            return item.Lines.Exists(line => line.Text == named);
        }

        /// <summary>What today's news about an event that moves all shares is about, or null.</summary>
        private string? MarketNewsToday()
        {
            foreach (WorldEvent item in _worldEvents)
                if (item.Lines[item.Lines.Count - 1].Date == Today && item.Pushes.Exists(push => push.Of == WholeMarket)) return EventKind(item.Kind)!.Said.Replace("{0}", PlaceOf(item));
            return null;
        }

        /// <summary>How far traders think shares or prices in the city would move from today after a yes and after a no. Nothing if the event does not touch them.</summary>
        public bool MovesOf(WorldEvent item, Sector? sector, bool city, out Fix ifYes, out Fix ifNo)
        {
            EventPush? push = item.Pushes.Find(found => found.Of == (city ? TheCity : sector == null ? WholeMarket : (int)sector.Value));
            ifYes = ifNo = Fix.Zero;
            if (push == null) return false;
            Fix now = FixMath.Exp(push.Now);
            ifYes = push.IfYes / now - Fix.One;
            ifNo = push.IfNo / now - Fix.One;
            return true;
        }

        // ---- By hand ---------------------------------------------------------------------------------------

        private CommandCode ApplyStartEvent(StartEvent command, out string message)
        {
            EventSettings? kind = EventKind(command.Event);
            if (kind == null || (kind.InCity && !HasEstate)) return Deny("This game does not know that event.", out message);
            if (GoesOn(kind)) return Deny("One of these is already under way. Wait until it is over.", out message);
            int city = kind.InCity && command.Place.Length > 0 ? (Settings.Map!.IsHomeCity(command.Place) ? Settings.Map.FindCity(command.Place) : -1) : -1;
            Sector? sector = null;
            foreach (Sector item in kind.Sectors) if (((int)item).ToString(System.Globalization.CultureInfo.InvariantCulture) == command.Place) sector = item;
            if (command.Place.Length > 0 && city < 0 && sector == null) return Deny("Choose where it happens.", out message);
            BeginEvent(kind, sector, city, command.AtOnce);
            WorldEvent started = _worldEvents[_worldEvents.Count - 1];
            PushShares();
            message = started.Lines[0].Text + ".";
            return CommandCode.Accepted;
        }
    }
}
