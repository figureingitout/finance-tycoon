using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>
    /// The only thing screens talk to. Every call is asynchronous because a future online version will answer
    /// over the network.
    /// </summary>
    public interface IGameService
    {
        /// <summary>The only way to change the world.</summary>
        ValueTask<CommandResult> SubmitAsync(Command command);

        ValueTask<ClockView> GetClockAsync();
        ValueTask<PlayerView> GetPlayerAsync();
        ValueTask<MacroView> GetMacroAsync();
        ValueTask<RunView> GetRunAsync();

        /// <summary>What the run was started for, and how far it is.</summary>
        ValueTask<GoalView> GetGoalAsync();

        /// <summary>The richest people in the world, with the player among them if rich enough.</summary>
        ValueTask<RichListView> GetRichListAsync();

        /// <summary>One of them, or null if nobody on the list has that number.</summary>
        ValueTask<RichPersonView?> GetRichPersonAsync(int number);
        ValueTask<IReadOnlyList<AchievementView>> GetAchievementsAsync();

        /// <summary>The few things that the app answers with a sound or a scene.</summary>
        ValueTask<PulseView> GetPulseAsync();

        /// <summary>What the scene of a big moment says, or null if what it is about is gone again.</summary>
        ValueTask<MomentView?> GetMomentAsync(MomentKind kind);

        /// <summary>Notes that the player has seen how the run ended, so that it is not shown again.</summary>
        ValueTask SeeResultAsync();
        ValueTask<LifeView> GetLifeAsync();

        /// <summary>The player's family, what it needs, and what it would get.</summary>
        ValueTask<FamilyView> GetFamilyAsync();
        ValueTask<IReadOnlyList<JobView>> GetJobsAsync();
        ValueTask<IReadOnlyList<SideWorkView>> GetSideWorkAsync();
        ValueTask<IReadOnlyList<CourseView>> GetCoursesAsync();
        ValueTask<IReadOnlyList<LivingView>> GetLivingAsync();
        ValueTask<TaxView> GetTaxSummaryAsync();
        ValueTask<MarketView> GetMarketAsync();

        /// <summary>The player's credit report, and what lenders offer today.</summary>
        ValueTask<CreditView> GetCreditAsync();

        /// <summary>Anything on the exchange, or null if there is none with that ID.</summary>
        ValueTask<CompanyView?> GetCompanyAsync(string id, int firm = 0);

        /// <summary>What is going on around companies: stories under way first, then those that just ended.</summary>
        ValueTask<IReadOnlyList<StoryView>> GetStoriesAsync();

        /// <summary>Recessions, booms and everything else that goes on in the world or went on lately.</summary>
        ValueTask<EventsView> GetEventsAsync();
        ValueTask<PortfolioView> GetPortfolioAsync(int firm = 0);

        /// <summary>The options on something, for one side and one last day. A day that is not on offer means the usual one. Null if there is no such thing.</summary>
        ValueTask<OptionChainView?> GetOptionsAsync(string id, bool call, GameDate lastDay);

        /// <summary>What an order for options would do, and what could come of it. Null without a brokerage account, or if it makes no sense.</summary>
        ValueTask<OptionDealView?> GetOptionDealAsync(TradeOptions order);

        /// <summary>What became of the player's options, newest first.</summary>
        ValueTask<IReadOnlyList<OptionPastView>> GetPastOptionsAsync();

        /// <summary>What an order would change if all of it traded at a price. Null without a brokerage account.</summary>
        ValueTask<TradePreview?> GetTradePreviewAsync(string id, TradeSide side, long shares, long price, int firm = 0);

        /// <summary>What an order would do to the price, and what it would cost or bring in. Null if there is no such thing.</summary>
        ValueTask<EstimateView?> GetEstimateAsync(PlaceOrder order);

        /// <summary>The other countries, or an empty list in runs without currencies.</summary>
        ValueTask<IReadOnlyList<ForeignCountryView>> GetCountriesAsync();
        ValueTask<GoodsView> GetGoodsAsync();

        /// <summary>One good, or null if there is none with that ID.</summary>
        ValueTask<GoodView?> GetGoodAsync(string id);

        /// <summary>Routes, storage, and what the player keeps and has on the way.</summary>
        ValueTask<FreightView> GetFreightAsync();

        /// <summary>One route, or null if there is none with that ID.</summary>
        ValueTask<RouteView?> GetRouteAsync(string id);

        /// <summary>What it would cost to buy, sell or send this much of a good that the player keeps in a region, or null for a good or region that does not exist.</summary>
        /// <param name="amount">Thousandths of a unit.</param>
        ValueTask<KeepView?> GetKeepAsync(string good, string region, long amount);

        /// <summary>What some days of a material would cost from every other region, or null if the business is not the player's or does not use it.</summary>
        ValueTask<FirmOrderView?> GetFirmOrderAsync(int firm, string good, int days);

        /// <summary>Goods between countries: what pays today, and what each country makes and needs.</summary>
        ValueTask<TradeView> GetTradeWithAsync();

        /// <summary>What another country makes and needs, or null for a state at home and in runs without trade between countries.</summary>
        /// <param name="country">The ID of its state, such as "DEU".</param>
        ValueTask<NationTradeView?> GetNationTradeAsync(string country);

        /// <summary>What one good costs in every other country, or null for one that does not exist or cannot travel.</summary>
        ValueTask<GoodAbroadView?> GetGoodAbroadAsync(string good);

        /// <summary>What it would cost to buy this much in another country and bring it home, or null if there is no such good or country.</summary>
        /// <param name="region">The region at home, or empty for the best one.</param>
        /// <param name="way">Such as "ship", or empty for the best one.</param>
        /// <param name="amount">Thousandths of a unit.</param>
        ValueTask<ImportView?> GetImportAsync(string good, string country, string region, string way, long amount);

        /// <summary>The map of the country, with how homes are doing in each city.</summary>
        ValueTask<CountryView> GetCountryAsync();

        /// <summary>One city and its neighborhoods, or null.</summary>
        ValueTask<CityView?> GetCityAsync(int city);

        /// <summary>Where the player lives and is, their trip and their offices.</summary>
        ValueTask<TravelView> GetTravelAsync();

        /// <summary>What a trip to a city would take and cost, or null if the player cannot set out for it now.</summary>
        ValueTask<TripPlanView?> GetTripPlanAsync(int city, int nights);

        /// <summary>The player's office in a state, or what one would cost there, or null for a state that does not exist.</summary>
        ValueTask<OfficeView?> GetOfficeAsync(int state);

        /// <summary>One neighborhood with every lot in it, or null.</summary>
        ValueTask<TownView?> GetTownAsync(int town);

        /// <summary>The last sales in a city and who buys there. Null for no such city, and in a world where nobody known by name buys homes.</summary>
        ValueTask<CitySalesView?> GetCitySalesAsync(int city);

        /// <summary>The luxury and landmark buildings of the whole country that are for sale now, the cheapest first.</summary>
        ValueTask<IReadOnlyList<LotQuote>> GetGrandAsync();

        /// <summary>Everything along the beaches of all cities that can be bought now, the cheapest first.</summary>
        ValueTask<IReadOnlyList<LotQuote>> GetShoreAsync();

        /// <summary>All lots of a city that can be bought now, the cheapest first.</summary>
        ValueTask<IReadOnlyList<LotQuote>> GetForSaleAsync(int city);

        /// <summary>One lot with everything that can be done with it, or null.</summary>
        ValueTask<LotView?> GetLotAsync(int lot);

        /// <summary>The player's lots, and those that are sold at auction or by companies that want to stay as tenants.</summary>
        ValueTask<EstateView> GetEstateAsync();

        /// <summary>What a bank would lend on a lot, for each length of loan.</summary>
        ValueTask<IReadOnlyList<MortgageView>> GetMortgagesAsync(int lot, Money price, Money borrow, bool live);

        /// <summary>Jobs that a building business of the player has or can bid for, or null if it is not the player's.</summary>
        ValueTask<JobsView?> GetBuildingJobsAsync(int firm);

        /// <summary>The player's own businesses, and those for sale.</summary>
        ValueTask<FirmsView> GetFirmsAsync();

        /// <summary>A business that the player owns or could buy, or null if there is none with that number.</summary>
        ValueTask<FirmView?> GetFirmAsync(int number);

        /// <summary>Companies that take bids for their first shares, and those that will.</summary>
        ValueTask<LaunchesView> GetLaunchesAsync();

        /// <summary>The kinds of business the player can start, and what each takes.</summary>
        /// <param name="country">Three letters, or empty for home.</param>
        ValueTask<StartFirmView> GetStartsAsync(string country = "");

        /// <summary>What business is like in every other country, and in one with the businesses there.</summary>
        ValueTask<List<FirmNationQuote>> GetFirmNationsAsync();
        ValueTask<FirmNationView?> GetFirmNationAsync(string country);

        /// <summary>What selling a part of a business on the stock market would bring, or null if it is not the player's.</summary>
        ValueTask<GoPublicView?> GetGoPublicAsync(int firm, Fix sold);

        /// <summary>What an offer for every share of a company would cost and bring, or null if it cannot be bought.</summary>
        /// <param name="price">For each share, in ten-thousandths of a dollar.</param>
        /// <param name="wanted">The part of the company to own in the end.</param>
        ValueTask<OfferPlanView?> GetOfferPlanAsync(string company, long price, Fix wanted, int firm = 0);
        ValueTask<WorthView> GetWorthAsync();

        /// <summary>The Central Bank's rates, books and announcements, and the companies that could not pay.</summary>
        ValueTask<ReserveView> GetReserveAsync();

        /// <summary>The report on one bankruptcy or rescue, or null if it is too old to be kept.</summary>
        ValueTask<CaseView?> GetCaseAsync(int number);

        /// <summary>What the Central Bank would lend one of the player's businesses, or null if it is not the player's.</summary>
        ValueTask<ReserveOfferView?> GetReserveOfferForFirmAsync(int firm);

        /// <summary>What the Central Bank would lend on one of the player's lots, or null if it is not the player's.</summary>
        ValueTask<ReserveOfferView?> GetReserveOfferForLotAsync(int lot);

        /// <summary>All banks, and the rules they live by.</summary>
        ValueTask<BanksView> GetBanksAsync();

        /// <summary>One bank, or null if there is none with that number.</summary>
        ValueTask<BankView?> GetBankAsync(int number);

        /// <summary>What it takes to open a bank.</summary>
        ValueTask<OpenBankView> GetOpenBankAsync();

        /// <summary>What a plan would lead to, or null if the bank is not the player's.</summary>
        ValueTask<BankPlanView?> GetBankPlanAsync(int bank, BankPlan plan);

        /// <summary>What the player's own bank would lend them, or null if it is not the player's.</summary>
        ValueTask<OwnerLoanView?> GetOwnerLoanAsync(int bank);

        /// <summary>The goals of this week, by the calendar of the phone.</summary>
        ValueTask<WeeklyView> GetWeeklyAsync();

        /// <summary>Picks one of the three.</summary>
        /// <returns>False if it is no longer one of them.</returns>
        ValueTask<bool> PickWeeklyAsync(string id);

        /// <summary>Lets go of the picked goal, or of all three until next week.</summary>
        ValueTask SkipWeeklyAsync();

        /// <summary>Asks for three others.</summary>
        ValueTask OtherWeeklyAsync();

        /// <summary>The choice that waits for the player, and those they made.</summary>
        ValueTask<ChoicesView> GetChoicesAsync();

        /// <summary>False in a world without private investors and hedge funds.</summary>
        bool HasInvestors { get; }

        /// <summary>The private investors and the hedge funds.</summary>
        ValueTask<InvestorsView> GetInvestorsAsync();

        /// <summary>Returns null if there is no such person.</summary>
        ValueTask<InvestorView?> GetInvestorAsync(int number);

        /// <summary>Returns null if there is no such fund.</summary>
        ValueTask<HedgeFundView?> GetHedgeFundAsync(int number);

        /// <summary>Who trades and owns a company's shares. Null for anything else on the exchange.</summary>
        ValueTask<TradersView?> GetTradersAsync(string company);

        /// <summary>The player's own hedge fund, or what it takes to start one.</summary>
        ValueTask<OwnFundView> GetOwnFundAsync();

        /// <summary>The player's asset manager and its ETFs, or what it takes to start one.</summary>
        ValueTask<ManagerView> GetManagerAsync();

        /// <summary>One of the player's ETFs. Null for anything else.</summary>
        ValueTask<EtfView?> GetEtfAsync(string id);

        /// <summary>Everything that can go into an ETF, the largest first.</summary>
        ValueTask<IReadOnlyList<HoldableView>> GetHoldablesAsync();

        /// <summary>What an ETF with this inside would be like, and how it would have done.</summary>
        ValueTask<MixView> TryMixAsync(Mix mix, Money seed, Fix fee);

        /// <summary>Boats, cars and other fancy things, for sale and owned.</summary>
        ValueTask<ThingsView> GetThingsAsync();

        /// <summary>The player's giant projects, and those that could be begun.</summary>
        ValueTask<GiantsView> GetGiantsAsync();

        /// <summary>Planning a new giant project in a city, for a team in a sport, or null. Empty for the usual choice.</summary>
        ValueTask<GiantStartView?> GetGiantStartAsync(string kind, string city, string sport);

        /// <summary>What the player gave to hospitals, schools and other places, and what people think of the player.</summary>
        ValueTask<GivingView> GetGivingAsync();

        /// <summary>The casinos, and the table the player sits at.</summary>
        ValueTask<CasinosView> GetCasinosAsync();

        /// <summary>The people who race the player.</summary>
        ValueTask<RivalsView> GetRivalsAsync();

        /// <summary>The player's years that are over, the newest first.</summary>
        ValueTask<IReadOnlyList<YearView>> GetYearsAsync();

        /// <summary>The newest year that ended and was not looked at yet, or 0.</summary>
        ValueTask<int> GetFreshYearAsync();

        /// <summary>The player looked at this year, or does not want to.</summary>
        ValueTask SeeYearAsync(int year);

        /// <summary>One kind of news, newest first.</summary>
        ValueTask<IReadOnlyList<NewsItem>> GetNewsAsync(NewsGroup group);

        /// <summary>The prices the player wants to hear about, oldest first.</summary>
        ValueTask<IReadOnlyList<PriceAlertView>> GetPriceAlertsAsync();

        /// <summary>The numbers of the lots the player saved to look at again, the newest first.</summary>
        ValueTask<IReadOnlyList<int>> GetSavedLotsAsync();

        /// <returns>False if there is no such lot, or too many are saved already.</returns>
        ValueTask<bool> SaveLotAsync(int lot, bool saved);

        /// <summary>Puts a name on the roof of an own building, or takes it down if it is empty. Only the map shows it.</summary>
        /// <returns>What stands there now, or null if the lot is not the player's.</returns>
        ValueTask<string?> PutSignAsync(int lot, string text);

        /// <summary>The IDs of what the player keeps an eye on, the oldest first.</summary>
        ValueTask<IReadOnlyList<string>> GetPinnedAsync();

        /// <returns>False if nothing changed, or the list is full.</returns>
        ValueTask<bool> PinAsync(string id, bool pinned);

        /// <param name="about">The ID of anything on the exchange, or "good:" and the ID of a good.</param>
        /// <param name="price">In ten-thousandths of a dollar.</param>
        ValueTask<CommandResult> AddPriceAlertAsync(string about, long price);
        ValueTask<bool> RemovePriceAlertAsync(int number);

        /// <summary>What is due in the next weeks, soonest first.</summary>
        ValueTask<IReadOnlyList<ComingUpView>> GetComingUpAsync();
        ValueTask<JournalView> GetJournalAsync();

        /// <summary>Writes in the journal why a trade was made. Never changes the game.</summary>
        /// <returns>False if that trade is no longer on record.</returns>
        ValueTask<bool> NoteTradeAsync(string trade, TradeReason reason, string text);

        /// <summary>Writes why the newest order was placed, for every trade it leads to.</summary>
        ValueTask<bool> NoteNewestOrderAsync(TradeReason reason, string text);

        /// <summary>Every published figure of one kind, oldest first.</summary>
        ValueTask<IReadOnlyList<PublishedFigure>> GetPublishedAsync(MacroNewsKind kind);

        /// <summary>Streams events from now on. Each subscriber gets its own copy.</summary>
        IAsyncEnumerable<GameEvent> SubscribeAsync(CancellationToken cancellation = default);
    }

    public readonly struct ClockView
    {
        public readonly GameDate Date;
        public readonly int Hour;
        public readonly long Tick;

        /// <summary>The minute of the hour. It only matters while time runs slowly.</summary>
        public readonly int Minute;

        /// <summary>The market never closes, but few people trade outside the main hours.</summary>
        public readonly MarketSession Session;

        /// <summary>True while a game hour takes a real minute.</summary>
        public readonly bool IsSlow;

        /// <summary>True while time hurries on to the next opening bell, because the player looks at something that hardly trades now.</summary>
        public readonly bool IsHurrying;

        public ClockView(GameDate date, int hour, long tick, int minute, MarketSession session, bool isSlow, bool isHurrying = false)
        {
            IsHurrying = isHurrying;
            Date = date;
            Hour = hour;
            Tick = tick;
            Minute = minute;
            Session = session;
            IsSlow = isSlow;
        }
    }

    public readonly struct PlayerView
    {
        public readonly string Name;
        public readonly AccountId CashAccount;
        public readonly Money Cash;

        public PlayerView(string name, AccountId cashAccount, Money cash)
        {
            Name = name;
            CashAccount = cashAccount;
            Cash = cash;
        }
    }

    /// <summary>What the public knows. Inflation, jobs and growth are the last released figures, not hidden live values.</summary>
    public readonly struct MacroView
    {
        public readonly Fix BaseRate;
        public readonly Fix Yield2Year;
        public readonly Fix Yield10Year;
        public readonly Fix Inflation;
        public readonly Fix Unemployment;
        public readonly Fix RealGrowth;

        public MacroView(Fix baseRate, Fix yield2Year, Fix yield10Year, Fix inflation, Fix unemployment, Fix realGrowth)
        {
            BaseRate = baseRate;
            Yield2Year = yield2Year;
            Yield10Year = yield10Year;
            Inflation = inflation;
            Unemployment = unemployment;
            RealGrowth = realGrowth;
        }
    }
}
