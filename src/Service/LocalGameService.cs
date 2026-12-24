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

        // A long pause, such as the app being closed, never turns into a burst of game time.
        private const int LongestFrame = 1_000;

        private readonly List<Subscriber> _subscribers = new List<Subscriber>();
        private long _progress;
        private long _nextNumber = 1;

        public LocalGameService(ulong seed, EraPack pack) : this(new GameWorld(seed, pack.Settings))
        {
        }

        internal LocalGameService(GameWorld world) { World = world; }

        internal GameWorld World { get; }

        public ITimeControl? Time => this;
        public GameSpeed Speed { get; set; } = GameSpeed.Paused;

        /// <summary>Moves game time forward by the real time since the last frame.</summary>
        /// <returns>How many game hours passed.</returns>
        public int Update(int elapsedMilliseconds)
        {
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
            CommandResult result = World.Submit(World.Player, _nextNumber++, command);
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

        internal void Deliver()
        {
            List<GameEvent> events = World.TakeEvents();
            if (events.Count == 0) return;
            foreach (Subscriber subscriber in _subscribers.ToArray())
            {
                foreach (GameEvent item in events) subscriber.Waiting.Enqueue(item);
                subscriber.Wake();
            }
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
