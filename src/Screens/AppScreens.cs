using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>The date, the time and what the market is doing.</summary>
    public sealed class ClockBar
    {
        public string Date = "";
        public string Note = "";

        /// <summary>The time of day in the game, such as "2 PM", or "2:07 PM" while time runs slowly.</summary>
        public string Time = "";

        /// <summary>How long until the quarter ends.</summary>
        public string Countdown = "";
    }

    /// <summary>What the player could spend right now, which is on every screen of a run.</summary>
    public sealed class MoneyTag
    {
        public string Amount = "";
        public Money Value;
        public PageButton Tap = null!;
    }

    /// <summary>Everything on the screen at one moment.</summary>
    public sealed class AppFrame
    {
        /// <summary>Null on the start screen.</summary>
        public ClockBar? Clock;

        /// <summary>Null on the start screen.</summary>
        public MoneyTag? Money;
        public Page Page = new Page();
        public Page? Sheet;

        /// <summary>The lesson the player is in, or null. It belongs to the sheet if one is open.</summary>
        public LessonBar? Lesson;

        /// <summary>Empty on the start screen.</summary>
        public List<PageButton> Tabs { get; } = new List<PageButton>();

        /// <summary>True if this page is better sideways. Only then may the phone turn.</summary>
        public bool CanTurn;

        /// <summary>Something that just happened to the player, such as a payday or a finished trade. Empty most of the time.</summary>
        public string News = "";

        /// <summary>Opens what <see cref="News"/> is about, or null if there is nothing to open.</summary>
        public PageButton? NewsOpens;

        /// <summary>A sound to play now. Only the frame in which something happens has one.</summary>
        public Cue Cue;
        public Ambience Around;

        /// <summary>A trade that just made or lost a lot, or null.</summary>
        public TradeResult? Result;

        /// <summary>A scene that covers everything else, or null.</summary>
        public MomentScene? Moment;
    }

    /// <summary>What the app can do that the screens cannot do themselves.</summary>
    public sealed class AppTools
    {
        /// <summary>Gives a different number for each new run.</summary>
        public Func<ulong> NewSeed = () => 1;
        public Func<string>? SelfTest;
        public string Version = "";

        /// <summary>Null in builds for players.</summary>
        public ExtraScreens? Extra;

        /// <summary>Notes to the maker of the game, or null where they cannot be sent.</summary>
        public FeedbackBox? Feedback;

        /// <summary>What the app tells the maker of the game about itself. Null in builds for players, which send nothing by themselves.</summary>
        public ReportBook? Reports;

        /// <summary>Opens a page of the game's website, or null where there is no browser.</summary>
        public Action<string>? OpenLink;

        /// <summary>Shares a poster as a picture, with a line to go with it. Null where that cannot be done.</summary>
        public Action<PosterItem, string>? Share;

        /// <summary>The phone's notifications, or null where there are none.</summary>
        public IPhoneNotes? Notes;

        /// <summary>The phone's widget, or null where there is none.</summary>
        public IPhoneWidget? Widget;
    }

    /// <summary>
    /// The whole app apart from drawing: where the player is, and what every screen says and does. The phone draws
    /// the frames it builds, and the tests tap them.
    /// </summary>
    public sealed class AppScreens
    {
        private readonly ScreenKit _kit;
        private readonly AppTools _tools;
        private readonly StartScreens _start;
        private readonly MarketScreens _market;
        private readonly ToolScreens _chartTools;
        private readonly GoodsScreens _goods;
        private readonly ContractScreens _contracts;
        private readonly CoinScreens _coins;
        private readonly OptionScreens _options;
        private readonly FirmScreens _firms;
        private readonly GroupScreens _groups;
        private readonly FreightScreens _freight;
        private readonly TradeScreens _abroad;
        private readonly DealScreens _deals;
        private readonly SheetScreens _sheets;
        private readonly OrderScreens _orders;
        private readonly PortfolioScreens _portfolio;
        private readonly JournalScreens _journal;
        private readonly LifeScreens _life;
        private readonly CreditScreens _credit;
        private readonly FamilyScreens _family;
        private readonly PlaceScreens _places;
        private readonly StoryScreens _stories;
        private readonly EventScreens _events;
        private readonly EstateScreens _estate;
        private readonly RanchScreens _ranches;
        private readonly StateScreens _states;
        private readonly WorldScreens _world;
        private readonly ReserveScreens _reserve;
        private readonly BankScreens _banks;
        private readonly BankGuideScreens _bankGuide;
        private readonly HelpScreens _help;
        private readonly AwayScreens _away;
        private readonly GoalScreens _goals;
        private readonly YearScreens _years;
        private readonly RivalScreens _rivals;
        private readonly ChoiceScreens _choices;
        private readonly ThingScreens _things;
        private readonly GiantScreens _giants;
        private readonly GivingScreens _giving;
        private readonly CasinoScreens _casinos;
        private readonly ManagerScreens _managers;
        private readonly WeeklyScreens _weekly;
        private readonly AlertScreens _alerts;
        private readonly NoteScreens _notes;
        private readonly Pulse _pulse;
        private LocalGameService? _shown;
        private string _counted = "";
        private NewsItem? _newest;
        private long _millisecondsPlayed;

        /// <summary>Where a tapped notification leads, until the run is on the screen.</summary>
        private string _wanted = "";

        /// <summary>True while the run is over and the player has not seen how it ended.</summary>
        private bool _resultWaits;

        /// <summary>True from a death until somebody carries on, or until the player has read it if nobody can.</summary>
        private bool _farewellWaits, _saidGoodbye;

        public AppScreens(GameSession session, DeviceSettings settings, GuideBook guide, AppTools tools)
        {
            _kit = new ScreenKit(session, settings, guide, tools.Reports);
            _tools = tools;
            _start = new StartScreens(_kit, tools);
            _goods = new GoodsScreens(_kit);
            _groups = new GroupScreens(_kit);
            _firms = new FirmScreens(_kit, _groups);
            _freight = new FreightScreens(_kit);
            _abroad = new TradeScreens(_kit);
            _deals = new DealScreens(_kit);
            _contracts = new ContractScreens(_kit);
            _coins = new CoinScreens(_kit);
            _options = new OptionScreens(_kit);
            _stories = new StoryScreens(_kit);
            _events = new EventScreens(_kit);
            _chartTools = new ToolScreens(_kit);
            _market = new MarketScreens(_kit, _goods, _deals, _contracts, _coins, _options, _stories, _events);
            _sheets = new SheetScreens(_kit);
            _orders = new OrderScreens(_kit);
            _portfolio = new PortfolioScreens(_kit, _options);
            _journal = new JournalScreens(_kit);
            _life = new LifeScreens(_kit);
            _credit = new CreditScreens(_kit);
            _family = new FamilyScreens(_kit);
            _bankGuide = new BankGuideScreens(_kit);
            _banks = new BankScreens(_kit, _bankGuide);
            _places = new PlaceScreens(_kit, _firms, _banks, _events);
            _states = new StateScreens(_kit);
            _world = new WorldScreens(_kit);
            _ranches = new RanchScreens(_kit);
            _estate = new EstateScreens(_kit, _states, _world, _ranches);
            _reserve = new ReserveScreens(_kit);
            _help = new HelpScreens(_kit, tools);
            _away = new AwayScreens(_kit);
            _goals = new GoalScreens(_kit);
            _years = new YearScreens(_kit, tools.Share);
            _rivals = new RivalScreens(_kit);
            _choices = new ChoiceScreens(_kit);
            _things = new ThingScreens(_kit) { WalkThere = _estate.ToStreet };
            _giants = new GiantScreens(_kit);
            _giving = new GivingScreens(_kit, (number, name) => _estate.ToCasino(number, name, "Show it on the map"));
            _casinos = new CasinoScreens(_kit) { ToMap = _estate.ToCasino, WalkIn = _estate.ToCasinoFloor };
            _managers = new ManagerScreens(_kit);
            _weekly = new WeeklyScreens(_kit);
            _alerts = new AlertScreens(_kit);
            _notes = new NoteScreens(_kit, tools);
            _pulse = new Pulse(_kit);
            _kit.Lessons.Check = _portfolio.IsDoneAsync;
        }

        /// <summary>True while time stands still, because a life or the whole run has just ended, or during a scene.</summary>
        public bool HoldsTime => _kit.Session.Game != null && (_resultWaits || _farewellWaits || _pulse.HasScene);

        /// <summary>Call every frame, for the play statistics and for scenes that end by themselves.</summary>
        /// <returns>True if the screen has to be drawn again.</returns>
        public bool Played(int milliseconds)
        {
            Count(milliseconds);
            return _pulse.Pass(milliseconds) | _casinos.Show.Pass(milliseconds);
        }

        /// <summary>Whether cards, wheels and reels may move. Off until the phone allows it.</summary>
        public bool TablesMove { get => _casinos.Show.Moves; set => _casinos.Show.Moves = value; }

        /// <summary>The next sound of a casino table to play now, or none. Call until there is none, after <see cref="Played"/>.</summary>
        public Cue TakeCue() => _casinos.Show.TakeCue();

        private void Count(int milliseconds)
        {
            _kit.Usage.Pass(milliseconds);
            _tools.Reports?.Watch(_kit.Session.Game);
            _millisecondsPlayed += milliseconds;
            if (_millisecondsPlayed < 10_000) return;
            string speed = _kit.Session.Game == null ? "start screen" : HoldsTime ? "paused" : _kit.Game.IsSlow ? "slow" : "normal";
            _kit.Settings.Count("time " + speed, _millisecondsPlayed / 1000);
            _millisecondsPlayed %= 1000;
        }

        /// <summary>Call when the app goes to the background. Saves, plans the notifications, and gives the widget its numbers.</summary>
        /// <param name="now">The phone's time in milliseconds since 1970.</param>
        public async Task LeaveAsync(long now)
        {
            GameSession session = _kit.Session;
            _kit.Usage.Leave();
            _tools.Reports?.Left(session.Game);
            session.Pause();
            DeviceSettings settings = _kit.Settings;
            if (_tools.Notes == null && _tools.Widget == null) return;
            AwayForecast? forecast = session.Foresee();
            _tools.Notes?.Plan(forecast == null ? new List<PhoneNote>() : NotePlan.Make(forecast, settings, session.RunId));
            if (_tools.Widget == null) return;
            if (session.Game != null)
            {
                _tools.Widget.Show(await WidgetData.MakeAsync(session.Game, forecast ?? new AwayForecast(), now, settings.Colors));
                settings.WidgetRun = session.RunId;
            }
            else if (settings.WidgetRun.Length == 0 || session.SlotOf(settings.WidgetRun) == 0)
            {
                _tools.Widget.Clear();
                settings.WidgetRun = "";
            }
        }

        /// <summary>Call when the app comes back to the front, and when it starts.</summary>
        public void ComeBack()
        {
            _tools.Notes?.Clear();
            _kit.Session.ComeBack();
        }

        /// <summary>Opens what a tapped notification is about. The run is opened first if another one, or none, is open.</summary>
        /// <returns>What went wrong, or empty.</returns>
        public string OpenNote(string opens)
        {
            if (!NotePlan.TryOpen(opens, out string run, out string place)) return "";
            if (_kit.Session.RunId != run)
            {
                int slot = _kit.Session.SlotOf(run);
                string problem = slot == 0 ? "That run is not on this iPhone any more." : _kit.Session.Open(slot);
                if (_kit.Session.RunId != run) return problem;
            }
            _wanted = place;
            return "";
        }

        /// <summary>The page or sheet that is open now, such as "company", without what it is about.</summary>
        public string Open => _kit.Usage.Page;

        /// <summary>Opens a place from outside, for tests and pictures.</summary>
        public void Show(string place) => _kit.Nav.Go(place);
        public void ShowSheet(string sheet) => _kit.Nav.Open(sheet);
        public void HideSheets() => _kit.Nav.CloseAllSheets();
        internal ScreenKit Kit => _kit;
        internal string Here => _kit.Nav.Sheet.Length > 0 ? _kit.Nav.Sheet : _kit.Nav.Here;

        public async Task<AppFrame> BuildAsync()
        {
            LocalGameService? game = _kit.Session.Game;
            game?.BeginLook();
            try
            {
                return await BuildFrameAsync(game);
            }
            finally
            {
                game?.EndLook();
            }
        }

        private async Task<AppFrame> BuildFrameAsync(LocalGameService? game)
        {
            if (game != _shown)
            {
                _shown = game;
                _kit.Nav.Reset();
                _kit.Lessons.Reset();
                _orders.Reset();
                _alerts.Reset();
                _coins.Reset();
                _options.Reset();
                _sheets.Reset();
                _credit.Reset();
                _family.Reset();
                _saidGoodbye = false;
                _market.Reset();
                _managers.Reset();
                _events.Reset();
                _firms.Reset();
                _deals.Reset();
                _estate.Reset();
                _giants.Reset();
                _ranches.Reset();
                _states.Reset();
                _world.Reset();
                _freight.Reset();
                _abroad.Reset();
                _reserve.Reset();
                _banks.Reset();
                _bankGuide.Reset();
                _pulse.Reset();
                _casinos.Show.End();
                await _goals.ResetAsync();
                _tools.Extra?.Reset();
                _newest = game == null ? null : Newest(await game.GetNewsAsync(NewsGroup.You));
            }
            if (game != null && _wanted.Length > 0)
            {
                // The player asked for this page, so no summary of the time away lies over it. The news keeps all of it.
                _kit.Nav.Go(await ExistsAsync(game, _wanted) ? _wanted : "news");
                _kit.Session.Away = null;
                _wanted = "";
            }
            var frame = new AppFrame();
            bool isAlert = false;
            if (game == null)
            {
                frame.Page = _start.Build();
            }
            else
            {
                string place = _kit.Nav.Here;
                game.Watch(OnExchange(_kit.Nav.Sheet), OnExchange(place));
                if (_kit.Nav.Sheet.Length > 0 || Array.IndexOf(CasinoPages, place) < 0) _casinos.Show.End();
                frame.Page = await BuildPageAsync(place);
                await _kit.Lessons.OfferAsync(frame.Page);
                frame.Clock = await ClockAsync(game);
                frame.Money = Tag(await game.GetPortfolioAsync(), _casinos.Show.Hidden);
                foreach (AppTab tab in Enum.GetValues(typeof(AppTab)))
                {
                    AppTab target = tab;
                    PageButton button = PageButton.Do(tab.ToString(), tab.ToString(), () => { _kit.Nav.Pick(target); return ""; });
                    button.Selected = tab == _kit.Nav.Tab;
                    frame.Tabs.Add(button);
                }
                if (await NewsAsync(game) is NewsItem news)
                {
                    string about = Routes.For(news);
                    frame.News = news.Text;
                    isAlert = news.Topic == NoticeTopic.PriceAlert;
                    if (about != place && await ExistsAsync(game, about)) frame.NewsOpens = PageButton.Do("Open", "Open what this is about", () => { _kit.Nav.Go(about); return ""; });
                }
                frame.CanTurn = (NameOf(place) == "chart" || NameOf(place) == "desk") && _kit.Nav.Sheet.Length == 0;
            }

            _resultWaits = game != null && !_casinos.Show.IsRunning && await game.GetGoalAsync() is { IsDone: true, ResultSeen: false };
            FamilyView? family = game == null || !game.IsStopped ? null : await game.GetFamilyAsync();
            _farewellWaits = family != null && (family.IsWaiting || !_saidGoodbye);
            string sheet = _kit.Nav.Sheet;
            if (_kit.Session.Away != null && sheet.Length == 0)
            {
                frame.Sheet = await _away.BuildAsync(_kit.Session.Away);
                frame.Sheet.Screen = "away";
                frame.Sheet.Help = PageButton.Do("Close", "Close the summary", () => { _kit.Session.Away = null; return ""; });
            }
            else if (_farewellWaits)
            {
                frame.Sheet = await BuildPageAsync("farewell");
                frame.Sheet.Help = null;
                if (family!.IsOver) frame.Sheet.Footer.Add(PageButton.Do(_resultWaits ? "See the result" : "Look around", _resultWaits ? "See how the run ended" : "Close this and look around", () => { _saidGoodbye = true; return ""; }, ButtonStyle.Main));
            }
            else if (_resultWaits)
            {
                frame.Sheet = await BuildPageAsync("result");
                frame.Sheet.Help = new PageButton("Close", "Close the result", _goals.LeaveAsync);
            }
            else if (sheet.Length > 0)
            {
                frame.Sheet = await BuildPageAsync(sheet);
                PageButton? help = frame.Sheet.Help;
                if (help != null) frame.Sheet.Actions("explain", new PageButton("Explain this", help.Spoken, help.Run, ButtonStyle.Quiet));
                frame.Sheet.Help = PageButton.Do("Close", "Close", () => { _kit.Nav.CloseSheet(); return ""; });
            }
            if (game != null) frame.Lesson = await _kit.Lessons.LeadAsync(frame, sheet.Length > 0 && !_farewellWaits && !_resultWaits);
            if (game != null) game.ReadsSlowly = _kit.Session.Away != null || _kit.Lessons.Explains || BankGuideScreens.IsAt(_kit.Nav.Here);
            CountOpened(frame);
            if (game != null)
            {
                bool onExchange = OnExchange(_kit.Nav.Here).Length > 0 || OnExchange(_kit.Nav.Sheet).Length > 0;
                bool isFree = _kit.Session.Away == null && !_farewellWaits && !_casinos.Show.IsRunning;

                // A scene comes before the result of a run, which may be the same million.
                await _pulse.AddAsync(frame, game, onExchange, isAlert, isFree && !_resultWaits, isFree);
                if (frame.Moment == null && Array.IndexOf(CityPages, NameOf(_kit.Nav.Here)) >= 0) frame.Around = await IsDarkAsync(game) ? Ambience.CityNight : Ambience.CityDay;
            }
            return frame;
        }

        /// <summary>What a page is about if that trades on the exchange, or empty.</summary>
        private static string OnExchange(string place)
        {
            string name = NameOf(place);
            if (Array.IndexOf(StockPages, name) < 0 || name.Length == place.Length) return "";
            return place.Substring(name.Length + 1).Split(':')[0];
        }

        /// <summary>Pages about one thing on the exchange. Time runs slowly there, and prices move every minute.</summary>
        private static readonly string[] StockPages = { "company", "chart", "desk", "yourlist", "book", "order", "change", "options", "option", "optionown", "wallet", "alert", "statement", "sheet", "tools" };

        /// <summary>Tables where a round is played. Its movement ends when the player leaves them.</summary>
        private static readonly string[] CasinoPages = { "blackjack", "roulette", "slots", "holdem" };

        /// <summary>Pages with a map of streets, where the city can be heard.</summary>
        private static readonly string[] CityPages = { "city", "town", "townmap" };

        private static async Task<bool> IsDarkAsync(LocalGameService game)
        {
            const int morning = 6, evening = 20;
            int hour = (await game.GetClockAsync()).Hour;
            return hour < morning || hour >= evening;
        }

        /// <summary>The newest thing the player should hear about that was not said before. A summary of the time away says it all itself.</summary>
        private async Task<NewsItem?> NewsAsync(LocalGameService game)
        {
            NewsItem? newest = Newest(await game.GetNewsAsync(NewsGroup.You));
            if (newest == null || (_newest != null && newest.Date == _newest.Date && newest.Text == _newest.Text)) return null;
            _newest = newest;
            return _kit.Session.Away != null ? null : newest;
        }

        private static NewsItem? Newest(IReadOnlyList<NewsItem> news)
        {
            foreach (NewsItem item in news)
            {
                if (item.Kind != NoticeKind.Quiet) return item;
            }
            return null;
        }

        private void CountOpened(AppFrame frame)
        {
            string open = frame.Sheet != null ? frame.Sheet.Screen : frame.Page.Screen;
            string at = (frame.Sheet != null ? "sheet " : "") + open + " " + Here;
            if (at == _counted) return;
            _counted = at;
            _kit.Usage.Open(open, frame.Sheet != null);
            _kit.Settings.Count((frame.Sheet != null && (open == "term" || open == "explain" || open == "glossary") ? "help " : "screen ") + open);
        }

        /// <summary>False if what a notification was about is gone by now, such as a business that was closed.</summary>
        private static async Task<bool> ExistsAsync(LocalGameService game, string place)
        {
            string name = NameOf(place), about = name.Length == place.Length ? "" : place.Substring(name.Length + 1);
            if (about.Length == 0) return place == "chart:" || !place.EndsWith(":", StringComparison.Ordinal);
            int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number);
            switch (name)
            {
                case "company": return await game.GetCompanyAsync(about) != null;
                case "options": return await game.GetOptionsAsync(about, true, default) != null;
                case "good": return await game.GetGoodAsync(about) != null;
                case "route": return await game.GetRouteAsync(about) != null;
                case "lot": return await game.GetLotAsync(number) != null;
                case "firm": return await game.GetFirmAsync(number) != null;
                case "bank": return await game.GetBankAsync(number) != null;
                case "news": return number > 0;
                case "event": return (await game.GetEventsAsync()).Events.Exists(item => item.Number == number);
                case "launch": return (await game.GetLaunchesAsync()).Open.Exists(item => item.Number == number);
                case "office": return await game.GetOfficeAsync(number) != null;
                case "etf": return await game.GetEtfAsync(about) != null;
                case "rival": return (await game.GetRivalsAsync()).All.Exists(item => item.Number == number);
                case "choice": return (await game.GetChoicesAsync()).Find(number) != null;
                default: return false;
            }
        }

        private static string NameOf(string place) => place.IndexOf(':') < 0 ? place : place.Substring(0, place.IndexOf(':'));

        private async Task<Page> BuildPageAsync(string place)
        {
            string name = NameOf(place), about = name.Length == place.Length ? "" : place.Substring(name.Length + 1);
            var page = new Page { Screen = name, Subject = place, Returned = place == _kit.Nav.Here && _kit.Nav.Returned };
            if (_kit.Nav.CanGoBack && place == _kit.Nav.Here) page.Back = PageButton.Do("Back", "Back", () => { _kit.Nav.Back(); return ""; });
            if (_kit.Guide.Screen(name) != null) page.Help = _kit.Sheet("?", "Explain this screen", "explain:" + name);
            if (place == _kit.Nav.Here)
            {
                AddProblems(page);
                if (_kit.Session.Game is { IsOver: true })
                    page.Add("over", new CardItem { Kind = CardKind.Alert, Title = "This run is over", Detail = "The last of the family has died. You can look around, but time stands still." }).Actions.Add(PageButton.Do("All runs", "Save and go to the list of runs", () => { _kit.Session.Close(); return ""; }));
            }
            await ChallengeScreens.AddNoteAsync(page, _kit, name, about);
            AddTip(page, name);
            switch (name)
            {
                case "market": await _market.AddMarketAsync(page); break;
                case "stories": await _stories.AddListAsync(page); break;
                case "world": await _events.AddListAsync(page); break;
                case "event": await _events.AddEventAsync(page, about); break;
                case "company": await _market.AddCompanyAsync(page, about); break;
                case "chart": await _market.AddChartAsync(page, about); break;
                case "desk": await _market.Desk.AddDeskAsync(page, about); break;
                case "investors": await _market.Investors.AddInvestorsAsync(page); break;
                case "investor": await _market.Investors.AddInvestorAsync(page, about); break;
                case "hedgefund": await _market.Investors.AddHedgeFundAsync(page, about); break;
                case "traders": await _market.Investors.AddTradersAsync(page, about); break;
                case "myfund": await _market.Investors.AddOwnFundAsync(page); break;
                case "fundmoney": await _market.Investors.AddMoneyAsync(page); break;
                case "assetmanager": await _managers.AddManagerAsync(page); break;
                case "managermoney": await _managers.AddMoneyAsync(page); break;
                case "etfbuild": await _managers.AddBuildAsync(page, about); break;
                case "etfpick": await _managers.AddPickAsync(page); break;
                case "etf": await _managers.AddEtfAsync(page, about); break;
                case "etffee": await _managers.AddFeeAsync(page, about); break;
                case "yourlist": await _market.Desk.AddListAsync(page, about); break;
                case "tools": await _chartTools.AddAsync(page, about, _market.Range); break;
                case "statement": await _market.AddStatementAsync(page, about); break;
                case "sheet": await _sheets.AddCompanyAsync(page, about); break;
                case "firmsheet": await _firms.AddSheetAsync(page, about, _sheets); break;
                case "book": await _market.AddBookAsync(page, about); break;
                case "economy": await _market.AddEconomyAsync(page); break;
                case "countries": await _contracts.AddCountriesAsync(page); break;
                case "reserve": await _reserve.AddReserveAsync(page); break;
                case "cases": await _reserve.AddCasesAsync(page); break;
                case "case": await _reserve.AddCaseAsync(page, about); break;
                case "askreserve": await _reserve.AddAskAsync(page, about); break;
                case "banks": await _banks.AddBanksAsync(page); break;
                case "openbank": await _banks.AddOpenAsync(page, about); break;
                case "bank": await _banks.AddBankAsync(page, about); break;
                case "bankadvanced": await _banks.AddAdvancedAsync(page, about); break;
                case "bankguide": await _bankGuide.AddAsync(page, about); break;
                case "bankplan": await _banks.AddPlanAsync(page, about); break;
                case "bankboss": await _banks.AddBossAsync(page, about); break;
                case "bankmoney": await _banks.AddMoneyAsync(page, about); break;
                case "bankloan": await _banks.AddOwnerLoanAsync(page, about); break;
                case "bankbranches": await _banks.AddBranchesAsync(page, about); break;
                case "bankrules": await _banks.AddRulesAsync(page, about); break;
                case "banksell": await _banks.AddSellAsync(page, about); break;
                case "bankbooks": await _banks.AddReportAsync(page, about); break;
                case "bankfailure": await _banks.AddFailureAsync(page, about); break;
                case "options": await _options.AddChainAsync(page, about); break;
                case "option": await _options.AddOrderAsync(page, about); break;
                case "optionown": await _options.AddOwnAsync(page, about); break;
                case "optionpast": await _options.AddPastAsync(page); break;
                case "wallet": await _coins.AddWalletAsync(page, about); break;
                case "alert": await _alerts.AddSheetAsync(page, about); break;
                case "alerts": await _alerts.AddListAsync(page); break;
                case "notifications": await _notes.AddAsync(page); break;
                case "widgets": _help.AddWidgets(page); break;
                case "privacy": _help.AddPrivacy(page); break;
                case "order": await _orders.AddAsync(page, about); break;
                case "change": await _orders.AddChangeAsync(page, about); break;
                case "portfolio":
                    await _portfolio.AddPortfolioAsync(page);
                    await _help.AddQuestionAsync(page);
                    break;
                case "worth": await _portfolio.AddWorthAsync(page); break;
                case "coming": await _portfolio.AddComingAsync(page); break;
                case "orders": await _portfolio.AddOrdersAsync(page); break;
                case "free": await _portfolio.AddFreeAsync(page); break;
                case "money": await _portfolio.AddMoneyAsync(page); break;
                case "journal": await _journal.AddJournalAsync(page); break;
                case "trade": await _journal.AddTradeAsync(page, about); break;
                case "property": await _estate.AddPropertyAsync(page); break;
                case "home": await _estate.AddHomeAsync(page); break;
                case "lots": await _estate.AddOwnListAsync(page); break;
                case "citysales": await _estate.AddCitySalesAsync(page, about); break;
                case "grand": await _estate.AddGrandAsync(page); break;
                case "ranches": await _estate.AddRanchesAsync(page); break;
                case "shore": await _estate.AddShoreAsync(page); break;
                case "animals": await _ranches.AddAnimalsAsync(page, about); break;
                case "herd": await _ranches.AddHerdAsync(page, about); break;
                case "cities": await _estate.AddCitiesAsync(page); break;
                case "city": await _estate.AddCityAsync(page, about); break;
                case "beginnings": _start.AddBeginnings(page); break;
                case "howtoplay": _start.AddRules(page); break;
                case "challenges": _start.AddChallenges(page); break;
                case "copies": _start.AddCopies(page); break;
                case "homecity": _start.AddHomeCity(page, about); break;
                case "nations": await _world.AddNationsAsync(page); break;
                case "states": await _states.AddStatesAsync(page); break;
                case "state": await _states.AddStateAsync(page, about); break;
                case "travel": await _states.AddTravelAsync(page); break;
                case "trip": await _states.AddTripAsync(page, about); break;
                case "move": await _states.AddMoveAsync(page, about); break;
                case "offices": await _states.AddOfficesAsync(page); break;
                case "office": await _states.AddOfficeAsync(page, about); break;
                case "town": await _estate.AddTownAsync(page, about); break;
                case "layers": await _estate.AddLayersAsync(page, about); break;
                case "townmap": await _estate.AddTownMapAsync(page, about); break;
                case "walk": await _estate.AddWalkAsync(page, about); break;
                case "citylots": await _estate.AddCityLotsAsync(page, about); break;
                case "savedlots": await _estate.AddSavedAsync(page); break;
                case "sign": await _estate.AddSignAsync(page, about); break;
                case "giantcity": await _giants.AddCitiesAsync(page, about); break;
                case "sortlots": _estate.AddSortSheet(page, about); break;
                case "auctions": await _estate.AddAuctionsAsync(page); break;
                case "leasebacks": await _estate.AddLeasebacksAsync(page); break;
                case "lot": await _estate.AddLotAsync(page, about); break;
                case "buylot": await _estate.AddBuyAsync(page, about); break;
                case "bidlot": await _estate.AddBidAsync(page, about); break;
                case "mortgage": await _estate.AddMortgageAsync(page, about); break;
                case "rentout": await _estate.AddRentOutAsync(page, about); break;
                case "uselot": await _estate.AddUseAsync(page, about); break;
                case "selllot": await _estate.AddSellAsync(page, about); break;
                case "upgrade": await _estate.AddUpgradeAsync(page, about); break;
                case "rushjob": await _estate.AddRushAsync(page, about); break;
                case "build": await _estate.AddBuildAsync(page, about); break;
                case "style": await _estate.AddStyleAsync(page, about); break;
                case "paint": await _estate.AddPaintAsync(page, about); break;
                case "firmjobs": await _estate.AddJobsAsync(page, about); break;
                case "bidjob": await _estate.AddBidJobAsync(page, about); break;
                case "companies": await _places.AddCompaniesAsync(page); break;
                case "good": await _goods.AddGoodAsync(page, about); break;
                case "freight": await _freight.AddFreightAsync(page); break;
                case "route": await _freight.AddRouteAsync(page, about); break;
                case "keep": await _freight.AddKeepAsync(page, about); break;
                case "kept": await _freight.AddKeptAsync(page, about); break;
                case "shipping": await _abroad.AddTradeAsync(page); break;
                case "goodabroad": await _abroad.AddGoodAsync(page, about); break;
                case "import": await _abroad.AddImportAsync(page, about); break;
                case "firmorder": await _freight.AddOrderAsync(page, about); break;
                case "launches": await _deals.AddLaunchesAsync(page); break;
                case "soon": await _deals.AddSoonAsync(page, about); break;
                case "launch": await _deals.AddLaunchAsync(page, about); break;
                case "launchpack": _deals.AddPack(page, about); break;
                case "founding": await _deals.AddFoundingAsync(page, about); break;
                case "gopublic": await _deals.AddGoPublicAsync(page, about); break;
                case "offer": await _deals.AddOfferAsync(page, about); break;
                case "boss": await _deals.AddBossAsync(page, about); break;
                case "firms": await _firms.AddForSaleAsync(page); break;
                case "firmnations": await _firms.AddNationsAsync(page); break;
                case "firmnation": await _firms.AddNationAsync(page, about); break;
                case "firm": await _firms.AddFirmAsync(page, about); break;
                case "firmplan": await _firms.AddPlanAsync(page, about); break;
                case "firmboss": await _firms.AddBossAsync(page, about); break;
                case "firmmoney": await _firms.AddMoneyAsync(page, about); break;
                case "firmgoods": await _firms.AddMaterialsAsync(page, about); break;
                case "firmsites": await _firms.AddSitesAsync(page, about); break;
                case "firmshares": await _groups.AddSharesAsync(page, about); break;
                case "firmowner": await _groups.AddOwnerAsync(page, about); break;
                case "firmsell": await _firms.AddSellAsync(page, about); break;
                case "firmbooks": await _firms.AddBooksAsync(page, about); break;
                case "news": await _places.AddNewsAsync(page, about); break;
                case "profile": await _life.AddProfileAsync(page); break;
                case "goal": await _goals.AddGoalAsync(page); break;
                case "years": await _years.AddYearsAsync(page); break;
                case "year": await _years.AddYearAsync(page, about); break;
                case "rivals": await _rivals.AddRivalsAsync(page); break;
                case "rival": await _rivals.AddRivalAsync(page, about); break;
                case "choices": await _choices.AddChoicesAsync(page); break;
                case "choice": await _choices.AddChoiceAsync(page, about); break;
                case "things": await _things.AddThingsAsync(page); break;
                case "dealer": await _things.AddDealerAsync(page, about); break;
                case "thing": await _things.AddThingAsync(page, about); break;
                case "giants": await _giants.AddGiantsAsync(page); break;
                case "giantstart": await _giants.AddStartAsync(page, about); break;
                case "giant": await _giants.AddGiantAsync(page, about); break;
                case "giantteam": await _giants.AddTeamAsync(page, about); break;
                case "stadium": await _estate.AddStadiumAsync(page, about); break;
                case "giving": await _giving.AddGivingAsync(page); break;
                case "cause": await _giving.AddCauseAsync(page, about); break;
                case "gift": await _giving.AddGiftAsync(page, about); break;
                case "give": await _giving.AddGiveAsync(page, about); break;
                case "givecity": await _giving.AddCitiesAsync(page); break;
                case "named": await _giving.AddNamedAsync(page, about); break;
                case "reputation": await _giving.AddReputationAsync(page); break;
                case "casinos": await _casinos.AddCasinosAsync(page); break;
                case "casino": await _casinos.AddCasinoAsync(page, about); break;
                case "casinolot": await _estate.AddCasinoLotAsync(page, about); break;
                case "blackjack": await _casinos.AddBlackjackAsync(page); break;
                case "holdem": await _casinos.AddHoldemAsync(page); break;
                case "roulette": await _casinos.AddRouletteAsync(page); break;
                case "slots": await _casinos.AddSlotsAsync(page); break;
                case "firmtables": await _casinos.AddTablesAsync(page, about); break;
                case "weekly": await _weekly.AddWeeklyAsync(page); break;
                case "result": await _goals.AddResultAsync(page); break;
                case "richlist": await _goals.AddRichListAsync(page); break;
                case "rich": await _goals.AddRichPersonAsync(page, about); break;
                case "achievements": await _goals.AddAchievementsAsync(page); break;
                case "records": _goals.AddRecords(page); break;
                case "family": await _family.AddFamilyAsync(page); break;
                case "partner": await _family.AddPartnerAsync(page); break;
                case "relative": await _family.AddRelativeAsync(page, about); break;
                case "newchild": await _family.AddNewChildAsync(page); break;
                case "passing": await _family.AddEstateAsync(page); break;
                case "trusts": await _family.AddTrustsAsync(page); break;
                case "trust": await _family.AddTrustAsync(page, about); break;
                case "newtrust": await _family.AddNewTrustAsync(page); break;
                case "farewell": await _family.AddFarewellAsync(page); break;
                case "work": await _life.AddWorkAsync(page); break;
                case "study": await _life.AddStudyAsync(page); break;
                case "living": await _life.AddLivingAsync(page); break;
                case "debts": await _life.AddDebtsAsync(page); break;
                case "credit": await _credit.AddReportAsync(page); break;
                case "borrow": await _credit.AddBorrowAsync(page); break;
                case "loan": await _credit.AddLoanAsync(page, about); break;
                case "newcard": await _credit.AddNewCardAsync(page, about); break;
                case "card": await _credit.AddCardAsync(page, about); break;
                case "bankruptcy": await _credit.AddBankruptcyAsync(page); break;
                case "taxes": await _life.AddTaxesAsync(page); break;
                case "settings": await _help.AddSettingsAsync(page); break;
                case "feedback": _help.AddFeedback(page, about); break;
                case "versions": _help.AddVersions(page); break;
                case "statistics": _help.AddStatistics(page); break;
                case "report": _help.AddReport(page); break;
                case "lessons": _help.AddLessons(page); break;
                case "help": await _help.AddHelpAsync(page); break;
                case "glossary": _help.AddGlossary(page); break;
                case "explain": _help.AddExplain(page, about); break;
                case "term": _help.AddTerm(page, about); break;
                case "warning": _help.AddWarning(page); break;
                default:
                    if (_tools.Extra == null || !name.StartsWith(_tools.Extra.Name, StringComparison.Ordinal) || !await _tools.Extra.AddAsync(_kit, page, name, about)) throw new ArgumentOutOfRangeException(nameof(place), place);
                    break;
            }
            return page;
        }

        private void AddProblems(Page page)
        {
            GameSession session = _kit.Session;
            if (session.SaveProblem.Length > 0)
                page.Add("save-problem", new CardItem { Kind = CardKind.Alert, Title = session.SaveProblem, Detail = "Free up space on this device. The game keeps trying." });
            if (session.OpenRun == OpenRunState.NewerInCloud)
            {
                var card = page.Add("newer", new CardItem { Kind = CardKind.Alert, Title = "This run is further along on another device", Detail = "Playing on here starts a second version of it." });
                card.Actions.Add(PageButton.Do("Use the newer one", "Switch to the newer copy from iCloud", session.OpenNewer, ButtonStyle.Main));
            }
            else if (session.OpenRun == OpenRunState.Diverged)
            {
                var card = page.Add("diverged", new CardItem { Kind = CardKind.Alert, Title = "This run was also played on another device", Detail = "Choose which one to keep on the list of runs." });
                card.Actions.Add(PageButton.Do("All runs", "Save and go to the list of runs", () => { session.Close(); return ""; }));
            }
        }

        /// <summary>The first tip for this screen that the player has not seen.</summary>
        private void AddTip(Page page, string screen)
        {
            if (!_kit.Settings.Tips) return;
            GuideTip? tip = _kit.Guide.Tips.Find(item => item.Screen == screen && !_kit.Settings.HasSeenTip(item.Id));
            if (tip == null) return;
            var card = page.Add("tip " + tip.Id, new CardItem { Title = tip.Title, Detail = tip.Text });
            card.Actions.Add(PageButton.Do("Got it", "Got it", () => { _kit.Settings.SeeTip(tip.Id); return ""; }));
            card.Actions.Add(PageButton.Do("No more tips", "Turn off all tips", () => { _kit.Settings.Tips = false; return "Tips are off. You can turn them on again in Settings."; }, ButtonStyle.Quiet));
        }

        /// <summary>Tapping it says where the money is. Tapping it again changes nothing.</summary>
        /// <param name="hidden">What the player has won and may not know yet.</param>
        private MoneyTag Tag(PortfolioView mine, Money hidden)
        {
            Money free = mine.FreeToSpend - hidden;
            string amount = Words.Money(free);
            return new MoneyTag { Amount = amount, Value = free, Tap = _kit.Sheet(amount, amount + " free to spend. Shows where it is", "free") };
        }

        private async Task<ClockBar> ClockAsync(LocalGameService game)
        {
            ClockView clock = await game.GetClockAsync();
            string time = clock.IsSlow || clock.IsHurrying ? Words.Minute(clock.Hour, clock.Minute) : Words.Hour(clock.Hour);
            return new ClockBar { Date = Words.Day(clock.Date), Time = time, Note = clock.IsHurrying ? HurriesUntil(clock.Date, clock.Hour) : Words.SessionName(clock.Session, clock.Date.IsWeekend), Countdown = QuarterEnd(clock.Date) };
        }

        /// <summary>When time slows down again for someone who looks at a share: "Fast until 9:25 AM", or "Fast until Monday".</summary>
        private static string HurriesUntil(GameDate today, int hour)
        {
            GameDate next = MarketHours.TradingDay(today, hour);
            return "Fast until " + (next.DayNumber - today.DayNumber > 1 ? "Monday" : Words.Minute(MarketHours.SitDownMinute / 60, MarketHours.SitDownMinute % 60));
        }

        /// <summary>Such as "Q4 ends in 12 days". The last day of a quarter still belongs to it.</summary>
        public static string QuarterEnd(GameDate today)
        {
            int quarter = (today.Month + 2) / 3, lastMonth = quarter * 3;
            long days = GameDate.Of(today.Year, lastMonth, GameDate.DaysInMonth(today.Year, lastMonth)).DayNumber - today.DayNumber;
            return "Q" + quarter + " ends " + (days == 0 ? "today" : days == 1 ? "tomorrow" : "in " + days + " days");
        }
    }
}
