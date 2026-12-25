using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Tycoon.Content;
using Tycoon.Sim.Macro;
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
    public sealed class LocalGameService : IGameService, ITimeControl
    {
        /// <summary>At normal speed a game day takes ten real seconds, so a game year takes about an hour.</summary>
        public const int MillisecondsPerDay = 10_000;

        public const int LongestCatchUpDays = 7;

        // A long pause, such as the app being closed, never turns into a burst of game time.
        private const int LongestFrame = 1_000;

        private readonly List<Subscriber> _subscribers = new List<Subscriber>();
        private readonly EraPack _pack;
        private SaveHeader _header;
        private long _progress;

        public LocalGameService(ulong seed, EraPack pack, RunRules? rules = null)
            : this(new GameWorld(seed, pack.Settings, rules), pack, new SaveHeader { RunId = Guid.NewGuid().ToString("N") })
        {
        }

        private LocalGameService(GameWorld world, EraPack pack, SaveHeader header)
        {
            World = world;
            _pack = pack;
            _header = header;
        }

        /// <summary>Opens a saved game, paused. Throws <see cref="System.IO.InvalidDataException"/> with a plain reason if it cannot.</summary>
        public static LocalGameService Open(SaveFile save, EraPack pack) => new LocalGameService(save.Restore(pack), pack, save.Header)
        {
            CatchUpAllowed = save.CatchUp,
        };

        internal GameWorld World { get; }

        public ITimeControl? Time => this;
        public GameSpeed Speed { get; set; } = GameSpeed.Paused;

        /// <summary>
        /// The player's setting for time away. Off means the game waits exactly where it was left. On means up to
        /// <see cref="LongestCatchUpDays"/> game days pass while the app is closed.
        /// </summary>
        public bool CatchUpAllowed { get; set; }

        /// <summary>Real time spent with the game open.</summary>
        public long PlayMilliseconds => _header.PlayMilliseconds;

        /// <summary>How many of the player's actions have been accepted since this was opened.</summary>
        internal long ActionCount { get; private set; }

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
                SavedAt = now,
            };
            foreach (KeyValuePair<string, long> item in before.Devices) header.Devices[item.Key] = item.Value;
            header.Devices.TryGetValue(device, out long count);
            header.Devices[device] = count + 1;
            _header = header;
            return SaveFile.Create(header, World, CatchUpAllowed);
        }

        /// <summary>
        /// Runs game time for the real time the app was closed, at normal speed. It stops early if something needs
        /// the player. Returns null if no time passes, which is also what happens if the device's clock went back.
        /// </summary>
        public AwayReport? CatchUp(long now)
        {
            if (!CatchUpAllowed || now <= _header.SavedAt) return null;
            int days = (int)Math.Min(LongestCatchUpDays, (now - _header.SavedAt) / MillisecondsPerDay);
            if (days == 0) return null;
            var report = new AwayReport { NetWorthBefore = World.NetWorthOf(World.PlayerPerson) };
            for (int hour = 0; hour < days * Sim.Core.GameClock.TicksPerDay && !report.StoppedEarly; hour++)
            {
                World.Tick();
                foreach (GameEvent item in Deliver())
                {
                    if (item.Kind != GameEventKind.Personal) continue;
                    report.Events.Add(item.Date + "  " + item.Message);
                    report.StoppedEarly |= item.Notice.Kind == Sim.Core.NoticeKind.Urgent;
                }
                if (World.Hour == 0) report.Days++;
            }
            _header.SavedAt = now; // The same time away never counts twice.
            report.NetWorthAfter = World.NetWorthOf(World.PlayerPerson);
            return report;
        }

        /// <summary>Moves game time forward by the real time since the last frame.</summary>
        /// <returns>How many game hours passed.</returns>
        public int Update(int elapsedMilliseconds)
        {
            if (elapsedMilliseconds > 0) _header.PlayMilliseconds += Math.Min(elapsedMilliseconds, LongestFrame);
            if (elapsedMilliseconds <= 0 || Speed == GameSpeed.Paused) return 0;
            _progress += (long)Math.Min(elapsedMilliseconds, LongestFrame) * (int)Speed * Sim.Core.GameClock.TicksPerDay;
            int ticks = (int)(_progress / MillisecondsPerDay);
            _progress -= (long)ticks * MillisecondsPerDay;
            for (int i = 0; i < ticks; i++) World.Tick();
            Deliver();
            return ticks;
        }

        public void SkipToNextQuarter()
        {
            long target = World.NextQuarterStart;
            while (World.CurrentTick < target) World.Tick();
            Deliver();
        }

        public ValueTask<CommandResult> SubmitAsync(Command command)
        {
            CommandResult result = World.Submit(World.Player, World.Actors.LastNumber(World.Player) + 1, command);
            if (result.Accepted) ActionCount++;
            Deliver();
            return new ValueTask<CommandResult>(result);
        }

        public ValueTask<ClockView> GetClockAsync() =>
            new ValueTask<ClockView>(new ClockView(World.Today, World.Hour, World.CurrentTick, World.IsStockMarketOpen));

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
        public ValueTask<LifeView> GetLifeAsync() => new ValueTask<LifeView>(LifeReader.Life(World));
        public ValueTask<IReadOnlyList<JobView>> GetJobsAsync() => new ValueTask<IReadOnlyList<JobView>>(LifeReader.Jobs(World));
        public ValueTask<IReadOnlyList<SideWorkView>> GetSideWorkAsync() => new ValueTask<IReadOnlyList<SideWorkView>>(LifeReader.SideWork(World));
        public ValueTask<IReadOnlyList<CourseView>> GetCoursesAsync() => new ValueTask<IReadOnlyList<CourseView>>(LifeReader.Courses(World));
        public ValueTask<IReadOnlyList<LivingView>> GetLivingAsync() => new ValueTask<IReadOnlyList<LivingView>>(LifeReader.Living(World));
        public ValueTask<TaxView> GetTaxSummaryAsync() => new ValueTask<TaxView>(LifeReader.Taxes(World));
        public ValueTask<MarketView> GetMarketAsync() => new ValueTask<MarketView>(MarketReader.Market(World));
        public ValueTask<CompanyView?> GetCompanyAsync(string id) => new ValueTask<CompanyView?>(MarketReader.Company(World, id));
        public ValueTask<PortfolioView> GetPortfolioAsync() => new ValueTask<PortfolioView>(MarketReader.Portfolio(World));

        internal List<GameEvent> Deliver()
        {
            List<GameEvent> events = World.TakeEvents();
            if (events.Count == 0) return events;
            foreach (Subscriber subscriber in _subscribers.ToArray())
            {
                foreach (GameEvent item in events) subscriber.Waiting.Enqueue(item);
                subscriber.Wake();
            }
            return events;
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
