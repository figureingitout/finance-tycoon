using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.World
{
    public enum GameEventKind
    {
        CommandAccepted = 1,
        CommandRejected = 2,
        MacroNews = 3,

        /// <summary>Something happened to the player. See <see cref="GameEvent.Notice"/>.</summary>
        Personal = 4,

        /// <summary>A listed company did something. See <see cref="GameEvent.Company"/>. The message is its name.</summary>
        CompanyNews = 5,

        /// <summary>Something happened to a good. See <see cref="GameEvent.Goods"/>.</summary>
        GoodsNews = 6,

        /// <summary>Something happened to a bank. The message says it all.</summary>
        BankNews = 7,

        /// <summary>Another country's Central Bank or currency did something. The message says it all.</summary>
        ForeignNews = 8,

        /// <summary>Something happened to one of the richest people in the world. The message says it all.</summary>
        RichNews = 9,

        /// <summary>Something happened to the whole country, a line of business or a city. The message says it all.</summary>
        WorldNews = 10,

        /// <summary>Something happened to a coin, or to all of them. The message says it all.</summary>
        CoinNews = 11,
    }

    /// <summary>Something that happened, for screens and notifications. Never read back by the simulation.</summary>
    public readonly struct GameEvent
    {
        public readonly long Tick;
        public readonly GameDate Date;
        public readonly GameEventKind Kind;
        public readonly MacroNews News;
        public readonly Notice Notice;
        public readonly CompanyNews Company;
        public readonly GoodsNews Goods;
        public readonly long LogIndex;
        public readonly string Message;

        public GameEvent(long tick, GameDate date, GameEventKind kind, MacroNews news, long logIndex, string message, Notice notice = default,
            CompanyNews company = default, GoodsNews goods = default)
        {
            Tick = tick;
            Date = date;
            Kind = kind;
            News = news;
            LogIndex = logIndex;
            Message = message;
            Notice = notice;
            Company = company;
            Goods = goods;
        }
    }

    /// <summary>One module's fingerprint, used to say which part of two runs differs.</summary>
    public readonly struct ModuleHash
    {
        public readonly string Module;
        public readonly ulong Hash;

        public ModuleHash(string module, ulong hash)
        {
            Module = module;
            Hash = hash;
        }
    }

    /// <summary>
    /// The whole game world. It changes in exactly two ways: <see cref="Tick"/> and <see cref="Submit"/>.
    /// The same seed, settings, ticks and commands always give the same state on every device.
    /// </summary>
    public sealed partial class GameWorld
    {
        /// <summary>Raise this whenever a change to the engine changes results. Replays only match within a version.</summary>
        public const int EngineVersion = 28;

        private const int TaxHour = 5;
        private static readonly Fix LargestShock = Fix.Ratio(20, 100);

        private readonly LedgerBook _ledger = new LedgerBook();

        /// <summary>For tests that need a gain or a loss out of nowhere.</summary>
        internal LedgerBook Books => _ledger;
        private readonly ActorRegistry _actors = new ActorRegistry();
        private readonly GameClock _clock;
        private readonly MacroEngine _macro;
        private readonly List<LoggedCommand> _log = new List<LoggedCommand>();
        private readonly List<Notice> _notices = new List<Notice>();
        private readonly TaxOffice _taxes;
        private readonly LifeEngine _life;
        private readonly List<MacroNews> _news = new List<MacroNews>();
        private readonly List<GameEvent> _events = new List<GameEvent>();

        /// <summary>True while a saved game is built, before the save is read into it. Past prices are left out then, because the save brings its own.</summary>
        private bool _awaitsSave;

        public GameWorld(ulong seed, WorldSettings settings, RunRules? rules = null) : this(seed, settings, rules, false) { }

        private GameWorld(ulong seed, WorldSettings settings, RunRules? rules, bool awaitsSave)
        {
            _awaitsSave = awaitsSave;
            Seed = seed;
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            Rules = (rules ?? new RunRules()).Copy();
            string? problem = Rules.Problem();
            if (problem != null) throw new ArgumentException(problem, nameof(rules));
            Challenge = ChallengeOf(Rules);
            string background = Challenge?.Start ?? Rules.Start;
            StartInfo? start = background.Length == 0 ? settings.Life.Starts[0] : settings.Life.FindStart(background);
            if (start == null) throw new ArgumentException("This era has no background called " + background + ".", nameof(rules));

            if (Rules.City.Length > 0 && (settings.Map == null || !settings.Map.IsHomeCity(Rules.City))) throw new ArgumentException("There is no city called " + Rules.City + " on the map.", nameof(rules));

            _clock = new GameClock(settings.Start);
            _macro = new MacroEngine(settings.Macro, Rng.ForStream(seed, "macro"), settings.Start) { MakesSlumps = settings.Events == null };
            _eventRng = Rng.ForStream(seed, "events");

            CentralBank = _actors.Add("Central Bank", Role.CentralBank);
            MoneyIssuer = _ledger.Open(CentralBank, AccountKind.Issuer);
            Government = _actors.Add("Government", Role.Ai);
            GovernmentCash = _ledger.Open(Government, AccountKind.Cash);
            Outside = _actors.Add("Everyone else", Role.Ai);
            OutsideAccount = _ledger.Open(Outside, AccountKind.Outside);
            _taxes = new TaxOffice(settings.Tax, _ledger, GovernmentCash, settings.Start.Year);
            _life = new LifeEngine(settings.Life, Rng.ForStream(seed, "life"), _ledger, _taxes, _macro, settings.Macro.NaturalUnemployment,
                OutsideAccount, Rules.Surprises, Rules.Difficulty == Difficulty.Easy ? LifeEase.Easy : Rules.Difficulty == Difficulty.Hard ? LifeEase.Hard : LifeEase.Normal);

            _life.WealthOf = NetWorthOf;
            _life.RentOf = RentIncome;
            _life.TownAdds = TownAdds;

            Player = _actors.Add(Rules.PlayerName, Role.Player);
            PlayerCash = _ledger.Open(Player, AccountKind.Cash);
            AccountId taxSavings = _ledger.Open(Player, AccountKind.TaxSavings);
            _life.Add(Player, start, settings.Start, PlayerCash, taxSavings, _ledger.Open(Player, AccountKind.Retirement));
            _taxes.Register(Player, PlayerCash, taxSavings);
            Money cash = Challenge != null ? Challenge.Cash : Rules.StartingCash >= Money.Zero ? Rules.StartingCash : start.Cash;
            if (cash > Money.Zero) _ledger.Transfer(MoneyIssuer, PlayerCash, cash);
            if (settings.Goods != null) OpenGoods(settings.Goods);
            if (settings.Firms != null && settings.Goods != null) OpenFirms(settings.Firms);
            if (settings.Companies != null) OpenMarket(settings.Companies);
            if (settings.Map != null)
            {
                OpenEstate(settings.Map);
                SettleIn(PlayerPerson, Rules.City.Length == 0 ? settings.Map.HomeCity : settings.Map.FindCity(Rules.City));
            }
            OpenReserve();
            if (settings.Banks != null) OpenBanks(settings.Banks);
            if (settings.Rich != null && HasMarket) OpenRich(settings.Rich);
            if (settings.Family != null) OpenFamilies();
            if (settings.Rivals != null) OpenRivals();
            if (settings.Choices != null) OpenChoices();
            if (settings.Things != null) OpenThings();
            if (settings.Map?.Country != null) OpenAnimals();
            if (!awaitsSave) OpenBuyers();
            if (settings.Casinos != null) OpenCasinos();
            if (settings.Giants != null && settings.Map != null) OpenGiants();
            if (settings.Giving != null && HasEstate) OpenGiving();
            if (!awaitsSave && Challenge != null) OpenChallenge(Challenge);
        }

        /// <summary>Rebuilds a world from a save. The log is checked against its own chain of fingerprints.</summary>
        /// <exception cref="ArgumentException">The log was changed, or the save names something the era pack no longer has.</exception>
        public static GameWorld Load(ulong seed, WorldSettings settings, RunRules rules, StateSync saved, IEnumerable<LoggedCommand> log)
        {
            var world = new GameWorld(seed, settings, rules, true) { _awaitsSave = false };
            world.Sync(saved);
            foreach (LoggedCommand entry in log)
            {
                if (world.NextChain(entry.Tick, entry.Minute, entry.Actor, entry.Number, entry.Command, entry.Code) != entry.Chain)
                    throw new ArgumentException("The action log does not match its fingerprint.", nameof(log));
                world._log.Add(entry);
            }
            string? missing = world._life.MissingContent();
            if (missing != null) throw new ArgumentException("This save uses \"" + missing + "\", which this version of the game does not have.", nameof(settings));
            return world;
        }

        /// <summary>Everything that can change during play, except the command log.</summary>
        public void Sync(StateSync s)
        {
            s.Group("clock", _clock.Sync);
            s.Group("actors", _actors.Sync);
            s.Group("ledger", _ledger.Sync);
            s.Group("macro", _macro.Sync);
            s.Group("tax", _taxes.Sync);
            s.Group("life", _life.Sync);
            s.Group("goods", SyncGoods);
            s.Group("firms", SyncFirms);
            s.Group("storage", SyncStorage);
            s.Group("market", SyncMarket);
            s.Group("estate", SyncEstate);
            s.Group("reserve", SyncReserve);
            s.Group("banks", SyncBanks);
            s.Group("rich", SyncRich);
            s.Group("goal", Goal.Sync);
            s.Group("family", SyncFamilies);
            s.Group("events", SyncEvents);
            s.Group("offices", SyncOffices);
            s.Group("rivals", SyncRivals);
            s.Group("choices", SyncChoices);
            s.Group("things", SyncThings);
            s.Group("own_funds", SyncOwnFunds);
            s.Group("buyers", SyncBuyers);
            s.Group("casino", SyncCasinos);
            s.Group("animals", SyncAnimals);
            s.Group("managers", SyncManagers);
            s.Group("trade", SyncTrade);
            s.Group("giants", SyncGiants);
            s.Group("giving", SyncGiving);
        }

        public ulong Seed { get; }
        public WorldSettings Settings { get; }
        public RunRules Rules { get; }
        public ActorId CentralBank { get; }
        public ActorId Government { get; }
        public ActorId Outside { get; }
        public ActorId Player { get; }
        public AccountId MoneyIssuer { get; }
        public AccountId PlayerCash { get; }
        public AccountId GovernmentCash { get; }
        public AccountId OutsideAccount { get; }

        public long CurrentTick => _clock.Tick;
        public GameDate Today => _clock.Today;
        public int Hour => _clock.Hour;
        public bool IsStockMarketOpen => _clock.IsStockMarketOpen;
        public long NextQuarterStart => _clock.NextQuarterStart();
        public MacroEngine Macro => _macro;
        public LifeEngine Life => _life;
        public TaxOffice Taxes => _taxes;
        public ActorRegistry Actors => _actors;
        public Person PlayerPerson => _life.PersonOf(Player);
        public IReadOnlyList<LoggedCommand> Log => _log;

        public AccountView GetAccount(AccountId id) => _ledger.Get(id);

        /// <summary>Runs on to the start of the next hour, with everything that happens on the way.</summary>
        public void Tick()
        {
            if (HasMarket) Exchange.Resized.Clear();
            FinishHour();
            FinishWaiting();
            _clock.Advance();
            _macro.Step(_clock, _news);
            AnnounceNews();

            StepBanks();
            StepGoods();
            StepTrade();
            StepStorage();
            StepFirms();
            StepTrips();
            StepEstate();
            StepThings();
            StepCasinos();
            StepAnimals();
            StepGiants();
            StepOffices();
            StepWorks();
            StepLeases();

            // Tax first, so that a year is closed before anyone earns in the next one.
            if (_clock.Hour == TaxHour) _taxes.StepDay(_clock.Today, _macro.BaseRate, _macro.PriceLevel, _notices);
            NoteOwnerLoans();
            _life.Step(_clock, _notices);
            FollowOwnerLoans();
            StepFamilies();
            StepReserve();
            StepEvents();
            StepMarket();
            FinishBankruptcies();
            StepRich();
            StepDeaths();
            StepRivals();
            StepChoices();
            StepGiving();
            StepGoal();
            AnnounceNotices();
        }

        private void AnnounceNews()
        {
            HearNews(_news);
            foreach (MacroNews item in _news)
            {
                _events.Add(new GameEvent(_clock.Tick, _clock.Today, GameEventKind.MacroNews, item, -1, ""));
            }
            _news.Clear();
        }

        private void AnnounceNotices()
        {
            foreach (Notice item in _notices)
            {
                if (item.Actor == Player) _events.Add(new GameEvent(_clock.Tick, _clock.Today, GameEventKind.Personal, default, -1, item.Text, item));
            }
            _notices.Clear();
        }

        /// <summary>Checks a command, then applies all of it or none of it, and logs the outcome either way.</summary>
        /// <param name="number">The sender's own counter, starting at 1 and always rising.</param>
        public CommandResult Submit(ActorId actor, long number, Command command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!_actors.Exists(actor))
                return new CommandResult(CommandCode.UnknownActor, "That account does not exist.", -1);
            if (number <= _actors.LastNumber(actor))
                return new CommandResult(CommandCode.AlreadyHandled, "That action was already handled.", -1);
            _actors.SetLastNumber(actor, number);

            CommandCode code = Apply(actor, command, out string message);
            long index = _log.Count;
            _log.Add(new LoggedCommand(_clock.Tick, _clock.Minute, actor, number, command, code, NextChain(_clock.Tick, _clock.Minute, actor, number, command, code)));
            if (command is WatchMarket) return new CommandResult(code, message, index);
            GameEventKind kind = code == CommandCode.Accepted ? GameEventKind.CommandAccepted : GameEventKind.CommandRejected;
            _events.Add(new GameEvent(_clock.Tick, _clock.Today, kind, default, index, message));
            return new CommandResult(code, message, index);
        }

        /// <summary>Hands over everything that happened since the last call.</summary>
        public List<GameEvent> TakeEvents()
        {
            var taken = new List<GameEvent>(_events);
            _events.Clear();
            return taken;
        }

        /// <summary>Always zero unless the ledger is broken.</summary>
        public Money LedgerSum() => _ledger.Sum();

        public ulong StateHash()
        {
            var hash = new StateHasher();
            foreach (ModuleHash module in ModuleHashes())
            {
                hash.Write(module.Module);
                hash.Write(module.Hash);
            }
            return hash.Value;
        }

        public IReadOnlyList<ModuleHash> ModuleHashes()
        {
            return new[]
            {
                HashOf("world", h =>
                {
                    h.Write((long)EngineVersion);
                    h.Write(Seed);
                    h.Write(Settings.EraId);
                    h.Write(Settings.ContentVersion);
                    Rules.Sync(new HashSync(h));
                    Settings.Macro.WriteTo(h);
                }),
                HashOf("clock", h => _clock.Sync(new HashSync(h))),
                HashOf("actors", h => _actors.Sync(new HashSync(h))),
                HashOf("ledger", h => _ledger.Sync(new HashSync(h))),
                HashOf("macro", h => _macro.Sync(new HashSync(h))),
                HashOf("tax", h => _taxes.Sync(new HashSync(h))),
                HashOf("life", h => _life.Sync(new HashSync(h))),
                HashOf("goods", h => SyncGoods(new HashSync(h))),
                HashOf("firms", h => SyncFirms(new HashSync(h))),
                HashOf("storage", h => SyncStorage(new HashSync(h))),
                HashOf("market", h => SyncMarket(new HashSync(h))),
                HashOf("estate", h => SyncEstate(new HashSync(h))),
                HashOf("reserve", h => SyncReserve(new HashSync(h))),
                HashOf("banks", h => SyncBanks(new HashSync(h))),
                HashOf("rich", h => SyncRich(new HashSync(h))),
                HashOf("goal", h => Goal.Sync(new HashSync(h))),
                HashOf("family", h => SyncFamilies(new HashSync(h))),
                HashOf("events", h => SyncEvents(new HashSync(h))),
                HashOf("offices", h => SyncOffices(new HashSync(h))),
                HashOf("rivals", h => SyncRivals(new HashSync(h))),
                HashOf("choices", h => SyncChoices(new HashSync(h))),
                HashOf("things", h => SyncThings(new HashSync(h))),
                HashOf("animals", h => SyncAnimals(new HashSync(h))),
                HashOf("own_funds", h => SyncOwnFunds(new HashSync(h))),
                HashOf("casino", h => SyncCasinos(new HashSync(h))),
                HashOf("managers", h => SyncManagers(new HashSync(h))),
                HashOf("trade", h => SyncTrade(new HashSync(h))),
                HashOf("giants", h => SyncGiants(new HashSync(h))),
                HashOf("giving", h => SyncGiving(new HashSync(h))),
                HashOf("commands", h =>
                {
                    h.Write((long)_log.Count);
                    h.Write(_log.Count == 0 ? 0UL : _log[_log.Count - 1].Chain);
                }),
            };
        }

        private static ModuleHash HashOf(string module, Action<StateHasher> write)
        {
            var hash = new StateHasher();
            write(hash);
            return new ModuleHash(module, hash.Value);
        }

        private ulong NextChain(long tick, int minute, ActorId actor, long number, Command command, CommandCode code) =>
            ChainAfter(_log.Count == 0 ? 0UL : _log[_log.Count - 1].Chain, tick, minute, actor, number, command, code);

        /// <summary>The fingerprint of one entry of the log. It covers the one before it, so no entry can change unseen.</summary>
        public static ulong ChainAfter(ulong before, long tick, int minute, ActorId actor, long number, Command command, CommandCode code)
        {
            var hash = new StateHasher();
            hash.Write(before);
            hash.Write(tick);
            if (minute > 0) hash.Write((long)minute);
            hash.Write(actor.Value);
            hash.Write(number);
            hash.Write(command.Kind);
            command.Sync(new HashSync(hash));
            hash.Write((long)code);
            return hash.Value;
        }

        private CommandCode Apply(ActorId actor, Command command, out string message)
        {
            switch (command)
            {
                case TransferMoney transfer: return ApplyTransfer(actor, transfer, out message);
                case SetBaseRate rate: return ApplyBaseRate(actor, rate, out message);
                case SetRatePolicy policy: return ApplyPolicy(actor, policy, out message);
                case TriggerMacroShock shock: return ApplyShock(actor, shock, out message);
                case SetTaxRate tax: return ApplyTaxRate(actor, tax, out message);
                case WatchMarket watch: return ApplyWatch(actor, watch, out message);
                case OwnerAction owner: return ApplyOwner(actor, owner, out message);
                default: return ApplyToLife(actor, command, out message);
            }
        }

        private CommandCode ApplyToLife(ActorId actor, Command command, out string message)
        {
            if (!_life.IsPerson(actor))
            {
                message = "Only people can do that.";
                return CommandCode.NotAllowed;
            }
            Person person = _life.PersonOf(actor);
            if (MayNotAct(person, command, out message)) return CommandCode.NotAvailable;
            if (IsLeftOut(actor, command, out message)) return CommandCode.NotAllowed;
            if (IsStopped(actor, MovesMoney(command), out message)) return CommandCode.NotAllowed;
            if (person.Credit.Filing && MovesMoney(command))
            {
                message = StillFiling;
                return CommandCode.NotAvailable;
            }
            switch (command)
            {
                case ApplyForJob c: return CodeOf(_life.Apply(person, c.Job, Today, out message));
                case QuitJob _: return CodeOf(_life.Quit(person, Today, out message));
                case WorkShift c: return CodeOf(_life.WorkShift(person, c.Work, out message));
                case PlanSideWork c: return CodeOf(_life.PlanSideWork(person, c.Work, c.WeeklyHours, out message));
                case StartCourse c: return CodeOf(_life.StartCourse(person, c.Course, c.WeeklyHours, out message));
                case SetStudyHours c: return CodeOf(_life.SetStudyHours(person, c.WeeklyHours, out message));
                case DropCourse _: return CodeOf(_life.DropCourse(person, out message));
                case ChooseLiving c: return ApplyLiving(person, c, out message);
                case SetRetirementShare c: return CodeOf(_life.SetRetirementShare(person, c.Share, out message));
                case WithdrawRetirement c: return CodeOf(_life.WithdrawRetirement(person, c.Amount, out message));
                case SetAccountant c: return CodeOf(_life.SetAccountant(person, c.Hired, out message));
                case SetTaxSaving c: return CodeOf(_life.SetTaxSaving(person, c.On, out message));
                case PayTaxes _: return CodeOf(_life.PayTaxes(person, out message));
                case PayDebt c: return CodeOf(_life.PayDebt(person, c.Debt, c.Amount, Today, out message));
                case TakeLoan c: return CodeOf(_life.Borrow(person, c.Loan, c.Amount, c.Months, Today, out message));
                case OpenCard c: return CodeOf(_life.OpenCard(person, c.Card, c.Deposit, Today, out message));
                case SetCard c: return CodeOf(_life.SetCard(person, c.Card, c.Use, c.PaysInFull, out message));
                case TakeCardCash c: return CodeOf(_life.TakeCardCash(person, c.Card, c.Amount, out message));
                case CloseCard c: return CodeOf(_life.CloseCard(person, c.Card, Today, out message));
                case FileBankruptcy _: return ApplyBankruptcy(person, out message);
                case OpenBrokerage c: return ApplyOpenBrokerage(person, c, out message);
                case PlaceOrder c: return ApplyOrder(person, c, out message);
                case CancelOrder c: return ApplyCancel(person, c, out message);
                case ChangeOrder c: return ApplyChange(person, c, out message);
                case RollFuture c: return ApplyRoll(person, c, out message);
                case TradeOptions c: return ApplyOptions(person, c, out message);
                case CancelOptionOrder c: return ApplyCancelOptions(person, c, out message);
                case UseOptions c: return ApplyUseOptions(person, c, out message);
                case MoveCoins c: return ApplyMoveCoins(person, c, out message);
                case MoveBrokerageCash c: return ApplyMoveCash(person, c, out message);
                case SetMargin c: return ApplyMargin(person, c, out message);
                case BidForLaunch c: return ApplyBid(person, c, out message);
                case AddLaunches c: return ApplyAddLaunches(c, out message);
                case MakeOffer c: return ApplyOffer(person, c, out message);
                case WithdrawOffer c: return ApplyWithdraw(person, c, out message);
                case SetCompanyPlan c: return ApplyPlan(person, c, out message);
                case IssueShares c: return ApplyIssue(person, c, out message);
                case SplitShares c: return ApplySplit(person, c, out message);
                case GoPublic c: return ApplyGoPublic(person, c, out message);
                case FirmCommand c: return ApplyToFirm(person, c, out message);
                case StorageCommand c: return ApplyToStorage(person, c, out message);
                case BankCommand c: return ApplyToBank(person, c, out message);
                case FamilyCommand c: return ApplyToFamily(person, c, out message);
                case EstateCommand c: return ApplyToEstate(person, c, out message);
                case PlaceCommand c: return ApplyToPlace(person, c, out message);
                case RivalCommand c: return ApplyToRivals(actor, c, out message);
                case ThingCommand c: return ApplyToThings(person, c, out message);
                case GiantCommand c: return ApplyToGiants(person, c, out message);
                case FundCommand c: return ApplyToFund(person, c, out message);
                case ManagerCommand c: return ApplyToManager(person, c, out message);
                case CasinoCommand c: return ApplyToCasino(person, c, out message);
                case GivingCommand c: return ApplyToGiving(person, c, out message);
                case Decide c: return ApplyDecide(person, c, out message);
                default:
                    message = "This version of the game does not know that action.";
                    return CommandCode.UnknownCommand;
            }
        }

        private static CommandCode CodeOf(LifeOutcome outcome)
        {
            switch (outcome)
            {
                case LifeOutcome.Done: return CommandCode.Accepted;
                case LifeOutcome.NotEnoughMoney: return CommandCode.NotEnoughMoney;
                case LifeOutcome.NotEnoughTime: return CommandCode.NotEnoughTime;
                case LifeOutcome.OutOfRange: return CommandCode.OutOfRange;
                default: return CommandCode.NotAvailable;
            }
        }

        private CommandCode ApplyTaxRate(ActorId actor, SetTaxRate command, out string message)
        {
            if (!CanRunCentralBank(actor, out message)) return CommandCode.NotAllowed;
            if (!_taxes.Rules.HasRate(command.Tax, command.Bracket))
            {
                message = "That tax rate does not exist.";
                return CommandCode.OutOfRange;
            }
            if (!_taxes.TrySetRate(command.Tax, command.Bracket, command.Rate))
            {
                message = "A rate must be between 0% and " + Percent(TaxRules.HighestRate) + ", and all taxes on one extra dollar must stay under "
                    + Percent(TaxRules.HighestCombinedRate) + ".";
                return CommandCode.OutOfRange;
            }
            FollowPropertyTax();
            message = "The new tax rate is " + Percent(command.Rate) + " and covers this whole year.";
            return CommandCode.Accepted;
        }

        private CommandCode ApplyTransfer(ActorId actor, TransferMoney transfer, out string message)
        {
            if (!_ledger.Exists(transfer.From) || !_ledger.Exists(transfer.To))
            {
                message = "That account does not exist.";
                return CommandCode.UnknownAccount;
            }
            AccountView from = _ledger.Get(transfer.From);
            if (from.Owner != actor)
            {
                message = "You can only send money from your own account.";
                return CommandCode.NotYourAccount;
            }
            if (IsStopped(actor, true, out message)) return CommandCode.NotAllowed;
            if (_life.IsPerson(actor) && MayNotAct(_life.PersonOf(actor), transfer, out message)) return CommandCode.NotAvailable;
            if (IsTrustAccount(transfer.From) || IsTrustAccount(transfer.To))
            {
                message = "Give money to a trust from its own page, because it cannot come back.";
                return CommandCode.NotAllowed;
            }
            if (_life.IsPerson(actor) && _life.PersonOf(actor).Credit.Filing)
            {
                message = StillFiling;
                return CommandCode.NotAvailable;
            }
            if (from.Kind == AccountKind.Retirement || _ledger.Get(transfer.To).Kind == AccountKind.Retirement)
            {
                message = "Retirement money moves only through pay and withdrawals, because it changes your tax.";
                return CommandCode.NotAllowed;
            }
            if (from.Kind == AccountKind.Brokerage || _ledger.Get(transfer.To).Kind == AccountKind.Brokerage)
            {
                message = "Move money in or out of a brokerage account from the Portfolio page.";
                return CommandCode.NotAllowed;
            }
            if (IsFirmAccount(transfer.From) || IsFirmAccount(transfer.To))
            {
                message = "Move money in or out of a business from its own page, because it changes your tax.";
                return CommandCode.NotAllowed;
            }
            if (IsBankAccount(transfer.From) || IsBankAccount(transfer.To))
            {
                message = "Move money in or out of a bank from its own page, because it changes your tax.";
                return CommandCode.NotAllowed;
            }
            if (IsManagerAccount(transfer.From) || IsManagerAccount(transfer.To))
            {
                message = "Move money in or out of an asset manager from its own page.";
                return CommandCode.NotAllowed;
            }
            switch (_ledger.Transfer(transfer.From, transfer.To, transfer.Amount))
            {
                case TransferOutcome.Done:
                    message = "Sent " + transfer.Amount + ".";
                    return CommandCode.Accepted;
                case TransferOutcome.NotEnoughMoney:
                    message = "Needs " + (transfer.Amount - from.Balance) + " more.";
                    return CommandCode.NotEnoughMoney;
                case TransferOutcome.SameAccount:
                    message = "Choose a different account to send to.";
                    return CommandCode.SameAccount;
                case TransferOutcome.TooLarge:
                    message = "That amount is too large.";
                    return CommandCode.OutOfRange;
                default:
                    message = "Enter an amount above $0.00.";
                    return CommandCode.InvalidAmount;
            }
        }

        private CommandCode ApplyBaseRate(ActorId actor, SetBaseRate command, out string message)
        {
            if (!CanRunCentralBank(actor, out message)) return CommandCode.NotAllowed;
            if (command.Rate < _macro.MinBaseRate || command.Rate > _macro.MaxBaseRate)
            {
                message = "The base rate must be between " + Percent(_macro.MinBaseRate) + " and " + Percent(_macro.MaxBaseRate) + ".";
                return CommandCode.OutOfRange;
            }
            _macro.SetPolicyMode(false);
            _macro.SetBaseRate(command.Rate, _clock.Today, _news);
            AnnounceNews();
            message = "The base rate is now " + Percent(command.Rate) + ".";
            return CommandCode.Accepted;
        }

        private CommandCode ApplyPolicy(ActorId actor, SetRatePolicy command, out string message)
        {
            if (!CanRunCentralBank(actor, out message)) return CommandCode.NotAllowed;
            _macro.SetPolicyMode(command.Automatic);
            message = command.Automatic ? "The AI Central Bank sets rates again." : "Rates now change only by hand.";
            return CommandCode.Accepted;
        }

        private CommandCode ApplyShock(ActorId actor, TriggerMacroShock command, out string message)
        {
            if (!CanRunCentralBank(actor, out message)) return CommandCode.NotAllowed;
            if (command.Shock != MacroShockKind.Demand && command.Shock != MacroShockKind.Supply)
            {
                message = "Choose a spending shock or a cost shock.";
                return CommandCode.OutOfRange;
            }
            if (command.Size > LargestShock || command.Size < -LargestShock)
            {
                message = "A shock can be at most " + Percent(LargestShock) + " in either direction.";
                return CommandCode.OutOfRange;
            }
            _macro.AddShock(command.Shock, command.Size);
            message = "The shock will arrive over the next few months.";
            return CommandCode.Accepted;
        }

        private bool CanRunCentralBank(ActorId actor, out string message)
        {
            Role role = _actors.RoleOf(actor);
            bool allowed = role == Role.CentralBank || _byOwner;
            message = allowed ? "" : role == Role.Owner || role == Role.Admin ? NeedsReason : "Only the Central Bank can do that.";
            return allowed;
        }

        private static string Percent(Fix rate) => (rate * Fix.FromInt(100)).ToString() + "%";
    }
}
