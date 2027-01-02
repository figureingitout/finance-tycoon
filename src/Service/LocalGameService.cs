using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

[assembly: InternalsVisibleTo("Tycoon.AdminTools")]
[assembly: InternalsVisibleTo("Tycoon.Tests")]
[assembly: InternalsVisibleTo("tycoon")]

namespace Tycoon.Service
{
    /// <summary>
    /// Runs the game on this device. Use it from one thread: the app's main loop calls <see cref="Update"/>
    /// every frame and screens call the rest.
    /// </summary>
    public sealed class LocalGameService : IGameService
    {
        /// <summary>A game day takes a real minute. Nothing stops time or makes it faster.</summary>
        public const int MillisecondsPerDay = 60_000;

        /// <summary>
        /// While the player looks at something on the exchange and the market is busy, a game hour takes a real minute, so there is
        /// time to trade within a day. Nights pass as fast as everywhere else, because hardly anything trades then.
        /// </summary>
        public const int SlowMillisecondsPerMinute = 1_000;

        /// <summary>A weekend is three nights long, so for someone who waits for the next opening bell it passes this many times as fast.</summary>
        public const int WeekendTimes = 3;

        public const int LongestCatchUpDays = 7;

        /// <summary>While the app is closed, a game day takes four real hours. That way a week in the game fills more than a day, and there is time to come back when something happens.</summary>
        public const int MillisecondsPerDayAway = 14_400_000;

        // A long pause, such as the app being closed, never turns into a burst of game time.
        private const int LongestFrame = 1_000;

        private readonly List<Subscriber> _subscribers = new List<Subscriber>();
        private readonly EraPack _pack;
        private SaveHeader _header;
        private long _progress;

        public LocalGameService(ulong seed, EraPack pack, RunRules? rules = null)
            : this(new GameWorld(seed, pack.Settings, rules), pack, new SaveHeader { RunId = Guid.NewGuid().ToString("N") }, new RunRecord())
        {
        }

        private LocalGameService(GameWorld world, EraPack pack, SaveHeader header, RunRecord record)
        {
            World = world;
            Moves = new OwnMoves(world);
            _pack = pack;
            _header = header;
            Record = record;
            Record.Watch(world);
            if (world.HasMarket) world.Exchange.Pushed = Moves.Add;
        }

        /// <summary>Opens a saved game. Throws <see cref="System.IO.InvalidDataException"/> with a plain reason if it cannot.</summary>
        public static LocalGameService Open(SaveFile save, EraPack pack) => new LocalGameService(save.Restore(pack), pack, save.Header, save.RestoreRecord())
        {
            CatchUpAllowed = save.CatchUp,
        };

        internal GameWorld World { get; }

        /// <summary>The player's own orders that moved a price a lot, for the game report.</summary>
        public OwnMoves Moves { get; }

        /// <summary>What a game report wants to know about every part of the run. Nobody looks until a report asks for it.</summary>
        public RunWatch Watcher => _watcher ??= new RunWatch(World);
        private RunWatch? _watcher;
        internal RunRecord Record { get; }
        internal string RunId => _header.RunId;

        /// <summary>True while the player reads something that time should not run away from, such as a summary of the time away.</summary>
        public bool ReadsSlowly { get; set; }

        /// <summary>True while a game hour takes a real minute.</summary>
        public bool IsSlow => ReadsSlowly || (World.Watched.Count > 0 && MarketHours.IsBusy(World.Today.IsWeekend, World.Hour, World.Minute));

        /// <summary>True while the player looks at something on the exchange and time hurries on to the next opening bell.</summary>
        public bool IsHurrying => !IsSlow && World.Watched.Count > 0;

        /// <summary>How many thousandths of a game minute pass in a real millisecond.</summary>
        private long Speed => IsSlow ? 1_000 / SlowMillisecondsPerMinute : 24 * 60 * 1_000 / MillisecondsPerDay * (IsHurrying && World.Today.IsWeekend ? WeekendTimes : 1);

        /// <summary>
        /// The player's setting for time away, on unless it is turned off. Off means the game waits exactly where it was left. On means up to
        /// <see cref="LongestCatchUpDays"/> game days pass while the app is closed.
        /// </summary>
        public bool CatchUpAllowed { get; set; } = true;

        /// <summary>True while time stands still because the player's character died and nobody has taken over.</summary>
        public bool IsStopped => FamilyReader.StopsTime(World);

        /// <summary>True once the last of the family has died.</summary>
        public bool IsOver => World.HasFamilies && World.FamilyOf(World.Player).IsOver;

        /// <summary>True while a challenge is neither won nor lost.</summary>
        public bool IsInChallenge => World.IsInChallenge;

        /// <summary>Real time spent with the game open.</summary>
        public long PlayMilliseconds => _header.PlayMilliseconds;

        /// <summary>How many of the player's actions have been accepted since this was opened.</summary>
        public long ActionCount { get; private set; }

        internal SaveFile Save(string device, long now)
        {
            SaveHeader before = _header;
            var header = new SaveHeader
            {
                RunId = before.RunId,
                PlayerName = World.Actors.NameOf(World.Player),
                Mode = World.Rules.Mode,
                EraId = _pack.Id,
                EraName = _pack.Name,
                Seed = World.Seed,
                GameDate = World.Today,
                NetWorth = World.NetWorthOf(World.PlayerPerson),
                PlayMilliseconds = before.PlayMilliseconds,
                Goal = GoalReader.Short(World),
                SavedAt = now,
            };
            foreach (KeyValuePair<string, long> item in before.Devices) header.Devices[item.Key] = item.Value;
            header.Devices.TryGetValue(device, out long count);
            header.Devices[device] = count + 1;
            _header = header;
            return SaveFile.Create(header, World, Record, CatchUpAllowed);
        }

        /// <summary>
        /// Runs game time for the real time the app was closed, hour by hour. It stops early if something needs the
        /// player. Returns null if no time passes, which is also what happens if the device's clock went back.
        /// </summary>
        public AwayReport? CatchUp(long now)
        {
            if (!CatchUpAllowed || now <= _header.SavedAt || IsStopped) return null;
            int hours = (int)Math.Min(LongestCatchUpDays * GameClock.TicksPerDay, (now - _header.SavedAt) / (MillisecondsPerDayAway / GameClock.TicksPerDay));
            if (hours == 0) return null;
            AwayReport report = Run(hours, true);
            _header.SavedAt = now; // The same time away never counts twice.
            return report;
        }

        /// <summary>
        /// Plays the time away in advance. Only call this on a copy that is thrown away afterwards. Because the same save
        /// always goes the same way, exactly this will happen while the app is closed.
        /// </summary>
        internal AwayForecast Foresee()
        {
            var forecast = new AwayForecast { From = _header.SavedAt };
            if (!CatchUpAllowed || IsStopped) return forecast;
            const long hourAway = MillisecondsPerDayAway / GameClock.TicksPerDay;
            AwayReport report = Run(LongestCatchUpDays * GameClock.TicksPerDay, true, (hour, yours, news) =>
            {
                long at = forecast.From + hour * hourAway;
                foreach (NewsItem item in yours) forecast.Items.Add(new ForeseenNews(at, World.Today, item));
                foreach (NewsItem item in news) forecast.Items.Add(new ForeseenNews(at, World.Today, item));
                if (World.Hour == 0) forecast.Days.Add(new ForeseenDay(at, World.Today, World.NetWorthOf(World.PlayerPerson)));
                forecast.Until = at;
            });
            forecast.Ends = report.To;
            forecast.StoppedEarly = report.StoppedEarly;
            return forecast;
        }

        /// <summary>Runs whole hours and writes down what matters to the player.</summary>
        /// <param name="each">Hears after every hour how many have passed, and the player's news and other news of that hour.</param>
        private AwayReport Run(long hours, bool stopWhenNeeded, Action<long, List<NewsItem>, List<NewsItem>>? each = null)
        {
            var report = new AwayReport { From = World.Today, NetWorthBefore = World.NetWorthOf(World.PlayerPerson) };
            for (long hour = 0; hour < hours && !report.StoppedEarly && !IsStopped; hour++)
            {
                int yours = report.Yours.Count, others = report.News.Count;
                foreach (NewsItem item in Step())
                {
                    if (item.Group == NewsGroup.You) report.Yours.Add(item);
                    else if (item.Topic == NoticeTopic.Goods ? UsesGood(item.Company) : item.Topic == NoticeTopic.Freight ? UsesRoute(item.Company) : (item.Group == NewsGroup.Economy && item.Topic != NoticeTopic.Abroad) || HoldsShares(item.Company)) report.News.Add(item);
                    report.StoppedEarly |= stopWhenNeeded && (item.Kind == NoticeKind.Urgent || item.Topic == NoticeTopic.PriceAlert);
                }
                if (World.Hour == 0) report.Days++;
                report.StoppedEarly |= IsStopped;
                each?.Invoke(hour + 1, report.Yours.GetRange(yours, report.Yours.Count - yours), report.News.GetRange(others, report.News.Count - others));
            }
            report.To = World.Today;
            report.NetWorthAfter = World.NetWorthOf(World.PlayerPerson);
            return report;
        }

        private bool HoldsShares(string company)
        {
            BrokerAccount? account = World.PlayerBroker;
            if (account == null) return false;
            foreach (Lot lot in account.Lots)
            {
                if (World.IdOf(lot.Listing) == company) return true;
            }
            return account.Contracts.Exists(item => World.IdOf(item.Listing) == company);
        }

        /// <summary>True if one of the player's businesses buys or makes it.</summary>
        private bool UsesGood(string id)
        {
            int good = World.Goods.Settings.Find(id);
            foreach (Firm firm in World.Firms.Firms)
            {
                if (firm.Owner == World.Player && (firm.Kind.Good == good || firm.Kind.Inputs.Exists(input => input.Good == good))) return true;
            }
            foreach (StorageRoom room in World.Storage.Rooms)
            {
                if (room.Owner == World.Player && room.Goods.Exists(kept => kept.Good == good)) return true;
            }
            return false;
        }

        /// <summary>True if something of the player's is on it, or one of their businesses carries loads there.</summary>
        private bool UsesRoute(string id)
        {
            Route? route = FreightReader.Find(World, id);
            if (route == null) return false;
            foreach (Shipment load in World.Goods.Sent)
            {
                if (load.Owner == World.Player && load.Route == route.Index) return true;
            }
            foreach (Firm firm in World.Firms.Firms)
            {
                if (firm.Owner == World.Player && firm.Kind.Way == route.Settings.Way && (firm.Region == route.Settings.From || firm.Region == route.Settings.To)) return true;
            }
            return false;
        }

        /// <summary>Runs one hour. Returns its news, with ordinary bills included.</summary>
        internal List<NewsItem> Step()
        {
            World.Tick();
            Record.Watch(World);
            return Deliver();
        }

        /// <summary>Moves game time forward by the real time since the last frame.</summary>
        /// <returns>How many game hours passed.</returns>
        public int Update(int elapsedMilliseconds)
        {
            EndLook();
            if (elapsedMilliseconds > 0) _header.PlayMilliseconds += Math.Min(elapsedMilliseconds, LongestFrame);
            if (elapsedMilliseconds <= 0 || IsStopped) return 0;

            // Counted in thousandths of a game minute.
            const int gameMinute = 1_000;
            long speed = Speed;
            _progress += Math.Min(elapsedMilliseconds, LongestFrame) * speed;
            int minutes = (int)(_progress / gameMinute), passed = 0;
            _progress -= (long)minutes * gameMinute;
            while (minutes > 0 && !IsStopped)
            {
                // Only what is watched changes within an hour.
                int step = World.Watched.Count > 0 ? 1 : Math.Min(minutes, 60 - World.Minute);
                World.PassMinutes(step);
                minutes -= step;
                bool hour = World.Minute == 0;
                if (hour) passed++;

                // What is left of the frame goes on at the new speed: the opening bell must not ring while time still hurries.
                if (Speed != speed)
                {
                    long left = ((long)minutes * gameMinute + _progress) * Speed / speed;
                    speed = Speed;
                    minutes = (int)(left / gameMinute);
                    _progress = left % gameMinute;
                }
                if (!hour && World.Watched.Count == 0) continue;
                Record.Watch(World);
                Deliver();
            }
            return passed;
        }

        /// <summary>Tells the game what the player looks at. It then trades minute by minute, and time runs slowly.</summary>
        /// <param name="ids">Things on the exchange. Anything else is left out.</param>
        public void Watch(params string[] ids)
        {
            var listings = new List<long>();
            if (World.HasMarket)
            {
                foreach (string id in ids)
                {
                    int listing = World.FindListing(id);
                    if (listing >= 0 && World.IsListed(listing) && !listings.Contains(listing) && listings.Count < GameWorld.MostWatched) listings.Add(listing);
                }
            }
            bool same = listings.Count == World.Watched.Count;
            for (int i = 0; same && i < listings.Count; i++) same = listings[i] == World.Watched[i];
            if (same) return;
            World.Submit(World.Player, World.Actors.LastNumber(World.Player) + 1, new WatchMarket(listings.ToArray()));
            Record.Watch(World);
            Deliver();
        }

        /// <summary>Runs whole hours at once, unless time stops. Only for tests and pictures.</summary>
        internal void Pass(long hours)
        {
            for (; hours > 0 && !IsStopped; hours--) Step();
        }

        /// <summary>Runs every hour up to the next quarter. Only for tests and measurements: a player cannot skip time.</summary>
        internal AwayReport SkipToNextQuarter(bool stopWhenNeeded = false) => Run(World.NextQuarterStart - World.CurrentTick, stopWhenNeeded);

        public ValueTask<CommandResult> SubmitAsync(Command command)
        {
            EndLook();
            CommandResult result = World.Submit(World.Player, World.Actors.LastNumber(World.Player) + 1, command);
            if (result.Accepted)
            {
                ActionCount++;
                _watcher?.Acted();
            }
            Record.Watch(World);
            Deliver();
            return new ValueTask<CommandResult>(result);
        }

        // ---- Looking at the game -----------------------------------------------------------------------------

        private bool _isLooking;
        private LifeView? _life;
        private MarketView? _market;
        private PortfolioView? _portfolio;
        private EstateView? _estate;
        private FirmsView? _firms;
        private WorthView? _worth;

        /// <summary>
        /// Several parts of one screen ask for the same thing. From here until <see cref="EndLook"/> each of the larger views is
        /// only worked out once, because nothing in the game changes in between. An action in between ends it.
        /// </summary>
        public void BeginLook()
        {
            EndLook();
            _isLooking = true;
        }

        public void EndLook()
        {
            _isLooking = false;
            _life = null;
            _market = null;
            _portfolio = null;
            _estate = null;
            _firms = null;
            _worth = null;
        }

        private ValueTask<T> Seen<T>(ref T? seen, Func<GameWorld, T> read) where T : class =>
            new ValueTask<T>(_isLooking ? seen ??= read(World) : read(World));

        public ValueTask<ClockView> GetClockAsync() =>
            new ValueTask<ClockView>(new ClockView(World.Today, World.Hour, World.CurrentTick, World.Minute, World.Session, IsSlow, IsHurrying));

        public ValueTask<LaunchesView> GetLaunchesAsync() => new ValueTask<LaunchesView>(DealReader.Launches(World));
        public ValueTask<StartFirmView> GetStartsAsync(string country = "") => new ValueTask<StartFirmView>(DealReader.Starts(World, country));
        public ValueTask<List<FirmNationQuote>> GetFirmNationsAsync() => new ValueTask<List<FirmNationQuote>>(FirmReader.Nations(World));
        public ValueTask<FirmNationView?> GetFirmNationAsync(string country) => new ValueTask<FirmNationView?>(FirmReader.Nation(World, country));
        public ValueTask<GoPublicView?> GetGoPublicAsync(int firm, Fix sold) => new ValueTask<GoPublicView?>(DealReader.GoPublic(World, firm, sold));
        public ValueTask<OfferPlanView?> GetOfferPlanAsync(string company, long price, Fix wanted, int firm = 0) => new ValueTask<OfferPlanView?>(DealReader.Offer(World, company, price, wanted, firm));

        public ValueTask<PlayerView> GetPlayerAsync() => new ValueTask<PlayerView>(new PlayerView(
            World.Actors.NameOf(World.Player), World.PlayerCash, World.GetAccount(World.PlayerCash).Balance));

        public ValueTask<MacroView> GetMacroAsync()
        {
            MacroEngine macro = World.Macro;
            return new ValueTask<MacroView>(new MacroView(macro.BaseRate, macro.Yield2Year, macro.Yield10Year,
                macro.LastPublished(MacroNewsKind.Inflation), macro.LastPublished(MacroNewsKind.Jobs), macro.LastPublished(MacroNewsKind.Gdp)));
        }

        public ValueTask<IReadOnlyList<PublishedFigure>> GetPublishedAsync(MacroNewsKind kind)
        {
            var found = new List<PublishedFigure>();
            foreach (PublishedFigure figure in World.Macro.Published)
            {
                if (figure.Kind == kind) found.Add(figure);
            }
            return new ValueTask<IReadOnlyList<PublishedFigure>>(found);
        }

        public IAsyncEnumerable<GameEvent> SubscribeAsync(CancellationToken cancellation = default)
        {
            // Registered here, not when the caller starts reading, so no event in between is missed.
            var subscriber = new Subscriber();
            _subscribers.Add(subscriber);
            return Read(subscriber, cancellation);
        }

        private async IAsyncEnumerable<GameEvent> Read(Subscriber subscriber, [EnumeratorCancellation] CancellationToken cancellation)
        {
            try
            {
                while (true)
                {
                    while (subscriber.Waiting.Count > 0) yield return subscriber.Waiting.Dequeue();
                    await subscriber.WaitAsync(cancellation);
                }
            }
            finally
            {
                _subscribers.Remove(subscriber);
            }
        }

        public ValueTask<RunView> GetRunAsync() => new ValueTask<RunView>(LifeReader.Run(World, _pack.Name, PlayMilliseconds));
        public ValueTask<GoalView> GetGoalAsync() => new ValueTask<GoalView>(GoalReader.Goal(World, Record.Marks));
        public ValueTask<RichListView> GetRichListAsync() => new ValueTask<RichListView>(GoalReader.List(World));
        public ValueTask<RichPersonView?> GetRichPersonAsync(int number) => new ValueTask<RichPersonView?>(GoalReader.Person(World, number));
        public ValueTask<IReadOnlyList<AchievementView>> GetAchievementsAsync() => new ValueTask<IReadOnlyList<AchievementView>>(GoalReader.Achievements(Record.Marks));
        public ValueTask<PulseView> GetPulseAsync() => new ValueTask<PulseView>(PulseReader.Read(World, Record.Marks));
        public ValueTask<MomentView?> GetMomentAsync(MomentKind kind) => new ValueTask<MomentView?>(PulseReader.Moment(World, kind));

        public ValueTask SeeResultAsync()
        {
            Record.Marks.ResultSeen = true;
            ActionCount++; // So that it is saved.
            return default;
        }

        /// <summary>What this run has reached so far, for the table of best runs.</summary>
        internal RunResult Result(long now) => GoalReader.Result(World, Record.Marks, RunId, now);

        /// <summary>How the run and its world are doing, for the game report. It names nobody.</summary>
        public string GetRunReport() => RunReport.Make(World, Record.Marks, Record.Weekly, PlayMilliseconds);

        /// <summary>The most the player ever owned in this run.</summary>
        public Money BestWorth => Result(0).BestWorth;

        public ValueTask<FamilyView> GetFamilyAsync() => new ValueTask<FamilyView>(FamilyReader.Read(World));
        public ValueTask<LifeView> GetLifeAsync() => Seen(ref _life, LifeReader.Life);
        public ValueTask<IReadOnlyList<JobView>> GetJobsAsync() => new ValueTask<IReadOnlyList<JobView>>(LifeReader.Jobs(World));
        public ValueTask<IReadOnlyList<SideWorkView>> GetSideWorkAsync() => new ValueTask<IReadOnlyList<SideWorkView>>(LifeReader.SideWork(World));
        public ValueTask<IReadOnlyList<CourseView>> GetCoursesAsync() => new ValueTask<IReadOnlyList<CourseView>>(LifeReader.Courses(World));
        public ValueTask<IReadOnlyList<LivingView>> GetLivingAsync() => new ValueTask<IReadOnlyList<LivingView>>(LifeReader.Living(World));
        public ValueTask<TaxView> GetTaxSummaryAsync() => new ValueTask<TaxView>(LifeReader.Taxes(World));
        public ValueTask<CreditView> GetCreditAsync() => new ValueTask<CreditView>(CreditReader.Read(World));
        public ValueTask<MarketView> GetMarketAsync() => Seen(ref _market, MarketReader.Market);
        public ValueTask<IReadOnlyList<StoryView>> GetStoriesAsync() => new ValueTask<IReadOnlyList<StoryView>>(StoryReader.All(World));
        public ValueTask<EventsView> GetEventsAsync() => new ValueTask<EventsView>(EventReader.All(World));
        public ValueTask<CompanyView?> GetCompanyAsync(string id, int firm = 0) => new ValueTask<CompanyView?>(MarketReader.Company(World, id, firm));
        public ValueTask<PortfolioView> GetPortfolioAsync(int firm = 0) => firm == 0 ? Seen(ref _portfolio, world => MarketReader.Portfolio(world, 0)) : new ValueTask<PortfolioView>(MarketReader.Portfolio(World, firm));
        public ValueTask<OptionChainView?> GetOptionsAsync(string id, bool call, GameDate lastDay) => new ValueTask<OptionChainView?>(OptionReader.Chain(World, id, call, lastDay));
        public ValueTask<OptionDealView?> GetOptionDealAsync(TradeOptions order) => new ValueTask<OptionDealView?>(OptionReader.Deal(World, order));
        public ValueTask<IReadOnlyList<OptionPastView>> GetPastOptionsAsync() => new ValueTask<IReadOnlyList<OptionPastView>>(OptionReader.Past(World));
        public ValueTask<TradePreview?> GetTradePreviewAsync(string id, TradeSide side, long shares, long price, int firm = 0) => new ValueTask<TradePreview?>(ContractReader.Preview(World, id, side, shares, price, firm));
        public ValueTask<EstimateView?> GetEstimateAsync(PlaceOrder order) => new ValueTask<EstimateView?>(MarketReader.Estimate(World, order));
        public ValueTask<IReadOnlyList<ForeignCountryView>> GetCountriesAsync() => new ValueTask<IReadOnlyList<ForeignCountryView>>(ContractReader.Countries(World));
        public ValueTask<GoodsView> GetGoodsAsync() => new ValueTask<GoodsView>(GoodsReader.All(World));
        public ValueTask<GoodView?> GetGoodAsync(string id) => new ValueTask<GoodView?>(GoodsReader.One(World, id));
        public ValueTask<FreightView> GetFreightAsync() => new ValueTask<FreightView>(FreightReader.All(World));
        public ValueTask<RouteView?> GetRouteAsync(string id) => new ValueTask<RouteView?>(FreightReader.One(World, id));
        public ValueTask<KeepView?> GetKeepAsync(string good, string region, long amount) => new ValueTask<KeepView?>(FreightReader.Keep(World, good, region, amount));
        public ValueTask<TradeView> GetTradeWithAsync() => new ValueTask<TradeView>(TradeReader.All(World));
        public ValueTask<NationTradeView?> GetNationTradeAsync(string country) => new ValueTask<NationTradeView?>(TradeReader.Nation(World, country));
        public ValueTask<GoodAbroadView?> GetGoodAbroadAsync(string good) => new ValueTask<GoodAbroadView?>(TradeReader.Good(World, good));
        public ValueTask<ImportView?> GetImportAsync(string good, string country, string region, string way, long amount) => new ValueTask<ImportView?>(TradeReader.Import(World, good, country, region, way, amount));
        public ValueTask<FirmOrderView?> GetFirmOrderAsync(int firm, string good, int days) => new ValueTask<FirmOrderView?>(FreightReader.Order(World, firm, good, days));
        public ValueTask<CountryView> GetCountryAsync() => new ValueTask<CountryView>(EstateReader.Country(World));
        public ValueTask<CityView?> GetCityAsync(int city) => new ValueTask<CityView?>(WithSigns(EstateReader.City(World, city)));

        private CityView? WithSigns(CityView? city)
        {
            if (city != null) foreach (TownQuote town in city.Towns) PutSigns(town.Middle);
            return city;
        }

        private void PutSigns(List<LotQuote> lots)
        {
            foreach (LotQuote lot in lots) lot.Sign = SignOf(lot);
        }

        /// <summary>The player chose the name on a building of theirs. A rival puts up the last name.</summary>
        private string SignOf(LotQuote lot)
        {
            if (lot.Rival.Length == 0) return Record.SignOn(lot.Number);
            return RunRecord.SignFrom(lot.Rival.Substring(lot.Rival.LastIndexOf(' ') + 1));
        }

        public const int LongestSign = RunRecord.LongestSign;

        /// <summary>What of a typed name can stand on a roof.</summary>
        public static string SignFrom(string typed) => RunRecord.SignFrom(typed);

        public ValueTask<string?> PutSignAsync(int lot, string text)
        {
            Sim.Property.Holding? holding = World.HasEstate ? World.Estate.Find(lot) : null;
            if (holding == null || holding.Owner != World.Player) return new ValueTask<string?>((string?)null);
            if (Record.PutSign(lot, RunRecord.SignFrom(text))) ActionCount++; // So that it is saved.
            return new ValueTask<string?>(Record.SignOn(lot));
        }

        public ValueTask<TravelView> GetTravelAsync() => new ValueTask<TravelView>(PlaceReader.Travel(World));
        public ValueTask<TripPlanView?> GetTripPlanAsync(int city, int nights) => new ValueTask<TripPlanView?>(PlaceReader.Trip(World, city, nights));
        public ValueTask<OfficeView?> GetOfficeAsync(int state) => new ValueTask<OfficeView?>(PlaceReader.OfficeIn(World, state));
        public ValueTask<CitySalesView?> GetCitySalesAsync(int city) => new ValueTask<CitySalesView?>(BuyersReader.City(World, city));

        public ValueTask<TownView?> GetTownAsync(int town) => new ValueTask<TownView?>(WithSigns(EstateReader.Town(World, town)));

        private TownView? WithSigns(TownView? town)
        {
            if (town != null) PutSigns(town.Lots);
            return town;
        }

        public ValueTask<IReadOnlyList<LotQuote>> GetGrandAsync() => new ValueTask<IReadOnlyList<LotQuote>>(EstateReader.Grand(World));
        public ValueTask<IReadOnlyList<LotQuote>> GetShoreAsync() => new ValueTask<IReadOnlyList<LotQuote>>(EstateReader.Shore(World));
        public ValueTask<IReadOnlyList<LotQuote>> GetForSaleAsync(int city) => new ValueTask<IReadOnlyList<LotQuote>>(EstateReader.ForSale(World, city));
        public ValueTask<LotView?> GetLotAsync(int lot) => new ValueTask<LotView?>(WithSign(EstateReader.One(World, lot)));

        private LotView? WithSign(LotView? lot)
        {
            if (lot != null) lot.Quote.Sign = SignOf(lot.Quote);
            return lot;
        }

        public ValueTask<EstateView> GetEstateAsync() => Seen(ref _estate, EstateReader.All);
        public ValueTask<IReadOnlyList<MortgageView>> GetMortgagesAsync(int lot, Money price, Money borrow, bool live) => new ValueTask<IReadOnlyList<MortgageView>>(EstateReader.Mortgages(World, lot, price, borrow, live));
        public ValueTask<JobsView?> GetBuildingJobsAsync(int firm) => new ValueTask<JobsView?>(EstateReader.Jobs(World, firm));
        public ValueTask<FirmsView> GetFirmsAsync() => Seen(ref _firms, FirmReader.All);
        public ValueTask<FirmView?> GetFirmAsync(int number) => new ValueTask<FirmView?>(FirmReader.One(World, number));
        public ValueTask<BanksView> GetBanksAsync() => new ValueTask<BanksView>(BankReader.All(World));
        public ValueTask<BankView?> GetBankAsync(int number) => new ValueTask<BankView?>(BankReader.One(World, number));
        public ValueTask<OpenBankView> GetOpenBankAsync() => new ValueTask<OpenBankView>(BankReader.Opening(World));
        public ValueTask<BankPlanView?> GetBankPlanAsync(int bank, BankPlan plan) => new ValueTask<BankPlanView?>(BankReader.Plan(World, bank, plan));
        public ValueTask<OwnerLoanView?> GetOwnerLoanAsync(int bank) => new ValueTask<OwnerLoanView?>(BankReader.OwnerLoan(World, bank));
        public ValueTask<ReserveView> GetReserveAsync() => new ValueTask<ReserveView>(ReserveReader.All(World));
        public ValueTask<CaseView?> GetCaseAsync(int number) => new ValueTask<CaseView?>(ReserveReader.Case(World, number));
        public ValueTask<ReserveOfferView?> GetReserveOfferForFirmAsync(int firm) => new ValueTask<ReserveOfferView?>(ReserveReader.ForFirm(World, firm));
        public ValueTask<ReserveOfferView?> GetReserveOfferForLotAsync(int lot) => new ValueTask<ReserveOfferView?>(ReserveReader.ForLot(World, lot));
        public ValueTask<WorthView> GetWorthAsync() => Seen(ref _worth, world => Record.Worth(world.Today, world.NetWorthOf(world.PlayerPerson)));
        public ValueTask<IReadOnlyList<NewsItem>> GetNewsAsync(NewsGroup group) => new ValueTask<IReadOnlyList<NewsItem>>(DealReader.Linked(World, Record.News(group)));
        public ValueTask<IReadOnlyList<ComingUpView>> GetComingUpAsync() => new ValueTask<IReadOnlyList<ComingUpView>>(ComingUpReader.Read(World));
        public ValueTask<IReadOnlyList<PriceAlertView>> GetPriceAlertsAsync() => new ValueTask<IReadOnlyList<PriceAlertView>>(Record.Alerts.Read(World));

        public ValueTask<CommandResult> AddPriceAlertAsync(string about, long price)
        {
            (bool set, string message) = Record.Alerts.Add(World, about, price);
            if (set) ActionCount++; // So that it is saved.
            return new ValueTask<CommandResult>(new CommandResult(set ? CommandCode.Accepted : CommandCode.NotAvailable, message, -1));
        }

        /// <summary>What the clock of the phone says, in milliseconds since 1970. Only weekly goals go by it.</summary>
        internal void UseClock(Func<long> clock)
        {
            Record.Clock = clock;
            Record.Watch(World);
            Deliver();
        }

        public ValueTask<WeeklyView> GetWeeklyAsync() => new ValueTask<WeeklyView>(Record.Weekly.Read(World, Record.Marks, Record.Clock()));

        public ValueTask<bool> PickWeeklyAsync(string id)
        {
            bool done = Record.Weekly.Pick(World, Record.Marks, id);
            if (done) ActionCount++;
            return new ValueTask<bool>(done);
        }

        public ValueTask SkipWeeklyAsync()
        {
            Record.Weekly.Skip(World, Record.Marks);
            ActionCount++;
            return default;
        }

        public ValueTask OtherWeeklyAsync()
        {
            Record.Weekly.Others(World, Record.Marks);
            ActionCount++;
            return default;
        }

        public ValueTask<ChoicesView> GetChoicesAsync() => new ValueTask<ChoicesView>(ChoiceReader.All(World));

        /// <summary>False in a world without private investors and hedge funds.</summary>
        public bool HasInvestors => World.HasInvestors;
        public ValueTask<InvestorsView> GetInvestorsAsync() => new ValueTask<InvestorsView>(InvestorReader.All(World));
        public ValueTask<InvestorView?> GetInvestorAsync(int number) => new ValueTask<InvestorView?>(InvestorReader.Investor(World, number));
        public ValueTask<HedgeFundView?> GetHedgeFundAsync(int number) => new ValueTask<HedgeFundView?>(InvestorReader.Fund(World, number));
        public ValueTask<TradersView?> GetTradersAsync(string company) => new ValueTask<TradersView?>(InvestorReader.Traders(World, company));
        public ValueTask<OwnFundView> GetOwnFundAsync() => new ValueTask<OwnFundView>(InvestorReader.Own(World));
        public ValueTask<ManagerView> GetManagerAsync() => new ValueTask<ManagerView>(ManagerReader.Own(World));
        public ValueTask<EtfView?> GetEtfAsync(string id) => new ValueTask<EtfView?>(ManagerReader.Etf(World, id));
        public ValueTask<IReadOnlyList<HoldableView>> GetHoldablesAsync() => new ValueTask<IReadOnlyList<HoldableView>>(ManagerReader.Holdables(World));
        public ValueTask<MixView> TryMixAsync(Mix mix, Money seed, Fix fee) => new ValueTask<MixView>(ManagerReader.Mix(World, mix, seed, fee));

        public ValueTask<ThingsView> GetThingsAsync() => new ValueTask<ThingsView>(ThingReader.All(World));
        public ValueTask<GiantsView> GetGiantsAsync() => new ValueTask<GiantsView>(GiantReader.All(World));
        public ValueTask<GiantStartView?> GetGiantStartAsync(string kind, string city, string sport) => new ValueTask<GiantStartView?>(GiantReader.Start(World, kind, city, sport));
        public ValueTask<GivingView> GetGivingAsync() => new ValueTask<GivingView>(GivingReader.All(World));
        public ValueTask<CasinosView> GetCasinosAsync() => new ValueTask<CasinosView>(CasinoReader.All(World));

        public ValueTask<RivalsView> GetRivalsAsync()
        {
            RivalsView rivals = RivalReader.All(World);
            foreach (RivalView rival in rivals.All) PutSigns(rival.Lots);
            return new ValueTask<RivalsView>(rivals);
        }

        public ValueTask<IReadOnlyList<YearView>> GetYearsAsync()
        {
            var newestFirst = new List<YearView>(Record.Book.Years);
            newestFirst.Reverse();
            return new ValueTask<IReadOnlyList<YearView>>(newestFirst);
        }

        public ValueTask<int> GetFreshYearAsync()
        {
            IReadOnlyList<YearView> years = Record.Book.Years;
            int last = years.Count == 0 ? 0 : years[years.Count - 1].Year;
            return new ValueTask<int>(last > Record.Book.Seen ? last : 0);
        }

        public ValueTask SeeYearAsync(int year)
        {
            if (year > Record.Book.Seen)
            {
                Record.Book.Seen = year;
                ActionCount++; // So that it is saved.
            }
            return default;
        }

        public ValueTask<IReadOnlyList<int>> GetSavedLotsAsync() => new ValueTask<IReadOnlyList<int>>(Record.SavedLots());

        public ValueTask<bool> SaveLotAsync(int lot, bool saved)
        {
            bool done = (!saved || (World.HasEstate && World.Estate.Find(lot) != null)) && Record.SaveLot(lot, saved);
            if (done) ActionCount++; // So that it is saved.
            return new ValueTask<bool>(done);
        }

        public ValueTask<IReadOnlyList<string>> GetPinnedAsync() => new ValueTask<IReadOnlyList<string>>(new List<string>(Record.Pinned));

        public ValueTask<bool> PinAsync(string id, bool pinned)
        {
            bool done = (!pinned || (World.HasMarket && World.FindListing(id) >= 0)) && Record.Pin(id, pinned);
            if (done) ActionCount++; // So that it is saved.
            return new ValueTask<bool>(done);
        }

        public ValueTask<bool> RemovePriceAlertAsync(int number)
        {
            bool found = Record.Alerts.Remove(number);
            if (found) ActionCount++;
            return new ValueTask<bool>(found);
        }

        public ValueTask<JournalView> GetJournalAsync() => new ValueTask<JournalView>(JournalReader.Read(World, Record));

        public ValueTask<bool> NoteTradeAsync(string trade, TradeReason reason, string text)
        {
            TradeNote? note = JournalReader.NoteOf(World, Record, trade);
            if (note == null) return new ValueTask<bool>(false);
            note.Write(reason, text);
            ActionCount++; // So that it is saved.
            return new ValueTask<bool>(true);
        }

        public ValueTask<bool> NoteNewestOrderAsync(TradeReason reason, string text)
        {
            if (World.PlayerBroker == null || World.PlayerBroker.LastOrder == 0) return new ValueTask<bool>(false);
            Record.NoteOrder(World.PlayerBroker.LastOrder, reason, text);
            ActionCount++;
            return new ValueTask<bool>(true);
        }

        /// <summary>Hands new events to everyone listening and keeps the news among them.</summary>
        internal List<NewsItem> Deliver()
        {
            List<NewsItem> news = Record.TakeFresh();
            List<GameEvent> events = World.TakeEvents();
            if (_watcher != null)
            {
                foreach (GameEvent item in events) _watcher.Happened(item);
                _watcher.Look();
            }
            if (events.Count == 0) return news;
            foreach (GameEvent item in events)
            {
                NewsItem? found = Record.AddNews(World, item);
                if (found != null) news.Add(found);
            }
            foreach (Subscriber subscriber in _subscribers.ToArray())
            {
                foreach (GameEvent item in events) subscriber.Waiting.Enqueue(item);
                subscriber.Wake();
            }
            return news;
        }

        private sealed class Subscriber
        {
            private TaskCompletionSource<bool>? _signal;

            public Queue<GameEvent> Waiting { get; } = new Queue<GameEvent>();

            public async Task WaitAsync(CancellationToken cancellation)
            {
                if (Waiting.Count > 0) return;
                var signal = new TaskCompletionSource<bool>();
                _signal = signal;
                using (cancellation.Register(() => signal.TrySetCanceled(cancellation)))
                {
                    await signal.Task;
                }
            }

            public void Wake()
            {
                TaskCompletionSource<bool>? signal = _signal;
                _signal = null;
                signal?.TrySetResult(true);
            }
        }
    }
}
