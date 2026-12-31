using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>A sound that is played once.</summary>
    public enum Cue
    {
        None = 0,
        OpeningBell = 1,
        ClosingBell = 2,

        /// <summary>An order of the player's was filled.</summary>
        Order = 3,

        /// <summary>The player bought a lot.</summary>
        Deed = 4,
        PriceAlert = 5,

        /// <summary>The music of a big moment.</summary>
        Moment = 6,

        /// <summary>The same, after the opening bell.</summary>
        MomentWithBell = 7,

        /// <summary>A card slides over the table, or is turned over.</summary>
        Card = 8,

        /// <summary>The ball runs around the wheel, falls and comes to rest.</summary>
        Wheel = 9,

        /// <summary>The reels of a slot machine roll.</summary>
        Reels = 10,

        /// <summary>One of them stops.</summary>
        ReelStop = 11,

        /// <summary>Chips are pushed over to the player.</summary>
        Winnings = 12,

        /// <summary>Whatever still sounds of a table stops.</summary>
        Hush = 13,
    }

    /// <summary>What can be heard quietly all the time on a page.</summary>
    public enum Ambience
    {
        None = 0,
        CityDay = 1,
        CityNight = 2,
    }

    /// <summary>A trade that made or lost enough to be shown large.</summary>
    public sealed class TradeResult
    {
        public Money Gain;
        public string Title = "";
        public string Detail = "";
        public bool IsWin => Gain > Money.Zero;
        public string Words => Title + " " + Screens.Words.Money(Screens.Words.Size(Gain)) + ". " + Detail;
    }

    /// <summary>The scene of a big moment. A dark picture lights up, and a few words come in below.</summary>
    public sealed class MomentScene
    {
        public MomentKind Kind;

        /// <summary>The same picture twice: before, and with all the lights on.</summary>
        public string Dark = "", Lit = "";

        /// <summary>True if the lights go on from the ground up.</summary>
        public bool Rises;
        public string Small = "";
        public Money Amount;

        /// <summary>What the amount counts up from.</summary>
        public Money From;
        public string Title = "";
        public string Line = "";

        /// <summary>What stands on the big board of the exchange, or empty.</summary>
        public string Board = "";
        public long Price;

        /// <summary>Everything waits this much longer, in milliseconds, because a bell rings first.</summary>
        public int Waits;
        public PageButton Done = null!;
    }

    /// <summary>
    /// Compares each moment with the one before, and says what deserves a sound, a large figure or a scene. What was
    /// there when a run was opened is never announced.
    /// </summary>
    internal sealed class Pulse
    {
        private const int Open = MarketHours.OpenHour * 60 + MarketHours.OpenMinute, Close = MarketHours.CloseHour * 60;

        /// <summary>A bell only rings if time went by slowly, in minutes. After a jump it would be late.</summary>
        private const int LongestStep = 30;

        /// <summary>How long a scene stays, in milliseconds.</summary>
        internal const int SceneLasts = 14_000, BellFirst = 1_600;

        private static readonly Money LeastResult = Money.FromUnits(50);
        private static readonly Fix PartOfWorth = Fix.Ratio(1, 100), SmallPart = Fix.Ratio(1, 1_000), LargeReturn = Fix.Ratio(10, 100);

        private readonly ScreenKit _kit;
        private readonly Queue<MomentKind> _waiting = new Queue<MomentKind>();
        private PulseView? _before;
        private long _minute;
        private string _resultShown = "";
        private MomentScene? _scene;
        private long _shownFor;
        private bool _starts;

        public Pulse(ScreenKit kit) => _kit = kit;

        /// <summary>True while a scene is on the screen.</summary>
        public bool HasScene => _scene != null;

        public void Reset()
        {
            _before = null;
            _waiting.Clear();
            _scene = null;
            _resultShown = "";
        }

        /// <summary>Call with the time that passes. A scene goes by itself.</summary>
        /// <returns>True if the screen has to be drawn again.</returns>
        public bool Pass(int milliseconds)
        {
            if (_scene == null) return false;
            _shownFor += milliseconds;
            if (_shownFor < SceneLasts + _scene.Waits) return false;
            _scene = null;
            return true;
        }

        /// <summary>Adds what is new to a frame that is otherwise finished.</summary>
        /// <param name="onExchange">True on a page about something on the exchange, where time runs slowly.</param>
        /// <param name="isAlert">True if the news of this frame is a price alert.</param>
        /// <param name="isFree">False while something else has to be read first, such as a summary of the time away.</param>
        /// <param name="maySetScene">False while a scene would be out of place. It then comes afterwards.</param>
        public async Task AddAsync(AppFrame frame, LocalGameService game, bool onExchange, bool isAlert, bool isFree, bool maySetScene)
        {
            ClockView clock = await game.GetClockAsync();
            PulseView now = await game.GetPulseAsync();
            PulseView? before = _before;
            long minute = clock.Tick * 60 + clock.Minute, passed = minute - _minute;
            _before = now;
            _minute = minute;
            NoteMoments(now);
            if (before != null && isFree)
            {
                int today = clock.Hour * 60 + clock.Minute;
                bool Rings(int bell) => onExchange && !clock.Date.IsWeekend && passed > 0 && passed <= LongestStep && today >= bell && today - passed < bell;
                bool ordered = now.Trade != null && now.Trade.WasOrdered && now.Trade.Id != before.Trade?.Id;
                if (isAlert) frame.Cue = Cue.PriceAlert;
                if (Rings(Open)) frame.Cue = Cue.OpeningBell;
                else if (Rings(Close)) frame.Cue = Cue.ClosingBell;
                else if (now.Lots > before.Lots) frame.Cue = Cue.Deed;
                else if (ordered) frame.Cue = Cue.Order;
                if (now.Trade != null && !now.Trade.IsOpen && (now.Trade.Id != before.Trade?.Id || now.Trade.Gain != before.Trade.Gain || before.Trade.IsOpen)) frame.Result = ResultOf(now);
            }
            if (_scene == null && maySetScene) await StartAsync(game);
            if (_scene == null) return;
            frame.Moment = _scene;
            if (!_starts) return;
            _starts = false;
            frame.Cue = _scene.Waits > 0 ? Cue.MomentWithBell : Cue.Moment;
        }

        /// <summary>Shown once for each order, when all of it is done.</summary>
        private TradeResult? ResultOf(PulseView now)
        {
            LastTradeView trade = now.Trade!;
            Money size = Words.Size(trade.Gain), worth = Money.Max(Money.Zero, now.Worth);
            bool isLarge = size >= LeastResult && (size >= worth * PartOfWorth || (size >= worth * SmallPart && (trade.Return >= LargeReturn || trade.Return <= -LargeReturn)));
            if (!isLarge || _resultShown == trade.Id) return null;
            _resultShown = trade.Id;
            return new TradeResult { Gain = trade.Gain, Title = trade.Gain > Money.Zero ? "You made" : "You lost", Detail = (trade.Return == Fix.Zero ? "On " : Words.Move(trade.Return) + " on ") + trade.Name };
        }

        /// <summary>Lines up what was reached since this phone last looked. That may have been while the app was closed.</summary>
        private void NoteMoments(PulseView now)
        {
            DeviceSettings settings = _kit.Settings;
            string run = _kit.Session.RunId;
            bool isNew = !settings.KnowsMoments(run);
            if (isNew) settings.KnowMoments(run);
            foreach (MomentKind kind in now.Reached)
            {
                if (settings.HasSeenMoment(run, kind) || _waiting.Contains(kind)) continue;
                if (isNew) settings.SeeMoment(run, kind);
                else _waiting.Enqueue(kind);
            }
        }

        private async Task StartAsync(LocalGameService game)
        {
            while (_scene == null && _waiting.Count > 0)
            {
                MomentKind kind = _waiting.Dequeue();
                _kit.Settings.SeeMoment(_kit.Session.RunId, kind);
                MomentView? moment = await game.GetMomentAsync(kind);
                if (moment != null) _scene = SceneOf(moment);
            }
            if (_scene == null) return;
            _shownFor = 0;
            _starts = true;
        }

        private MomentScene SceneOf(MomentView moment)
        {
            var scene = new MomentScene { Kind = moment.Kind, Amount = moment.Amount, Small = Words.Day(moment.Today), Done = PageButton.Do("Keep playing", "Keep playing", () => { _scene = null; return ""; }, ButtonStyle.Main) };
            switch (moment.Kind)
            {
                case MomentKind.FirstMillion:
                    Picture(scene, "million");
                    scene.From = moment.Amount * Fix.Ratio(96, 100);
                    scene.Title = "Your first million";
                    scene.Line = moment.Days <= 0 ? "And this is only the beginning." : HowLong(moment.Days) + " after you started.";
                    break;
                case MomentKind.FirstSkyscraper:
                    Picture(scene, "tower");
                    scene.Rises = true;
                    scene.Small = moment.Name + ", " + moment.Place;
                    scene.Title = "This one is yours";
                    scene.Line = moment.Floors + " floors, and every light comes on.";
                    break;
                default:
                    Picture(scene, "public");
                    scene.Waits = BellFirst;
                    scene.Title = "Now on the stock market";
                    scene.Line = "You still own " + Words.Percent(moment.Part, "0") + " of " + moment.Name + ".";
                    scene.Board = moment.Name;
                    scene.Price = moment.Price;
                    break;
            }
            return scene;
        }

        /// <summary>Such as "428 days" in the first two years, and "3 years and 12 days" later.</summary>
        private static string HowLong(long days)
        {
            const int year = 365;
            return days < 2 * year ? Words.Count(days, "day") : Words.Count(days / year, "year") + (days % year == 0 ? "" : " and " + Words.Count(days % year, "day"));
        }

        private static void Picture(MomentScene scene, string name)
        {
            scene.Dark = "moment/" + name + "-dim";
            scene.Lit = "moment/" + name + "-lit";
        }
    }
}
