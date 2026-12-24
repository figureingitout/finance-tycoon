using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.World
{
    public enum GameEventKind
    {
        CommandAccepted = 1,
        CommandRejected = 2,
        MacroNews = 3,
    }

    /// <summary>Something that happened, for screens and notifications. Never read back by the simulation.</summary>
    public readonly struct GameEvent
    {
        public readonly long Tick;
        public readonly GameDate Date;
        public readonly GameEventKind Kind;
        public readonly MacroNews News;
        public readonly long LogIndex;
        public readonly string Message;

        public GameEvent(long tick, GameDate date, GameEventKind kind, MacroNews news, long logIndex, string message)
        {
            Tick = tick;
            Date = date;
            Kind = kind;
            News = news;
            LogIndex = logIndex;
            Message = message;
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
    public sealed class GameWorld
    {
        /// <summary>Raise this whenever a change to the engine changes results. Replays only match within a version.</summary>
        public const int EngineVersion = 1;

        private static readonly Fix LargestShock = Fix.Ratio(20, 100);

        private readonly LedgerBook _ledger = new LedgerBook();
        private readonly ActorRegistry _actors = new ActorRegistry();
        private readonly GameClock _clock;
        private readonly MacroEngine _macro;
        private readonly List<LoggedCommand> _log = new List<LoggedCommand>();
        private readonly List<MacroNews> _news = new List<MacroNews>();
        private readonly List<GameEvent> _events = new List<GameEvent>();

        public GameWorld(ulong seed, WorldSettings settings)
        {
            Seed = seed;
            Settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _clock = new GameClock(settings.Start);
            _macro = new MacroEngine(settings.Macro, Rng.ForStream(seed, "macro"), settings.Start);

            CentralBank = _actors.Add("Central Bank", Role.CentralBank);
            MoneyIssuer = _ledger.Open(CentralBank, AccountKind.Issuer);
            Player = _actors.Add("Player", Role.Player);
            PlayerCash = _ledger.Open(Player, AccountKind.Cash);
            if (settings.StartingCash > Money.Zero) _ledger.Transfer(MoneyIssuer, PlayerCash, settings.StartingCash);
        }

        public ulong Seed { get; }
        public WorldSettings Settings { get; }
        public ActorId CentralBank { get; }
        public ActorId Player { get; }
        public AccountId MoneyIssuer { get; }
        public AccountId PlayerCash { get; }

        public long CurrentTick => _clock.Tick;
        public GameDate Today => _clock.Today;
        public int Hour => _clock.Hour;
        public bool IsStockMarketOpen => _clock.IsStockMarketOpen;
        public long NextQuarterStart => _clock.NextQuarterStart();
        public MacroEngine Macro => _macro;
        public ActorRegistry Actors => _actors;
        public IReadOnlyList<LoggedCommand> Log => _log;

        public AccountView GetAccount(AccountId id) => _ledger.Get(id);

        /// <summary>Runs one game hour.</summary>
        public void Tick()
        {
            _clock.Advance();
            _macro.Step(_clock, _news);
            AnnounceNews();
        }

        private void AnnounceNews()
        {
            foreach (MacroNews item in _news)
            {
                _events.Add(new GameEvent(_clock.Tick, _clock.Today, GameEventKind.MacroNews, item, -1, ""));
            }
            _news.Clear();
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
            _log.Add(new LoggedCommand(_clock.Tick, actor, number, command, code, NextChain(actor, number, command, code)));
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
                    h.Write(Settings.StartingCash);
                }),
                HashOf("clock", _clock.WriteTo),
                HashOf("actors", _actors.WriteTo),
                HashOf("ledger", _ledger.WriteTo),
                HashOf("macro", _macro.WriteTo),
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

        private ulong NextChain(ActorId actor, long number, Command command, CommandCode code)
        {
            var hash = new StateHasher();
            hash.Write(_log.Count == 0 ? 0UL : _log[_log.Count - 1].Chain);
            hash.Write(_clock.Tick);
            hash.Write(actor.Value);
            hash.Write(number);
            hash.Write(command.Kind);
            command.WriteTo(hash);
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
                default:
                    message = "This version of the game does not know that action.";
                    return CommandCode.UnknownCommand;
            }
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
            bool allowed = role == Role.CentralBank || role == Role.Admin || role == Role.Owner;
            message = allowed ? "" : "Only the Central Bank can do that.";
            return allowed;
        }

        private static string Percent(Fix rate) => (rate * Fix.FromInt(100)).ToString() + "%";
    }
}
