using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;

namespace Tycoon.Sim.Coins
{
    public enum CoinNewsKind
    {
        /// <summary>The whole crypto market fell by a large part at once.</summary>
        Crash = 1,
        Good = 2,
        Bad = 3,

        /// <summary>The network of one coin stands still for some hours, and works again.</summary>
        Down = 4,
        Up = 5,

        /// <summary>From today only half as many new coins are made.</summary>
        Halved = 6,
        Born = 7,

        /// <summary>The makers of a small coin sold everything they had kept.</summary>
        Emptied = 8,
        Died = 9,

        /// <summary>A small coin has grown into one of the main ones.</summary>
        GrownUp = 10,
    }

    public readonly struct CoinNews
    {
        /// <summary>The coin it is about, or -1 for all of them.</summary>
        public readonly int Coin;
        public readonly CoinNewsKind Kind;

        /// <summary>The part of the price that was lost or won.</summary>
        public readonly Fix Size;

        public CoinNews(int coin, CoinNewsKind kind, Fix size)
        {
            Coin = coin;
            Kind = kind;
            Size = size;
        }
    }

    /// <summary>
    /// What every coin is worth, day and night. A coin has no profits and no assets, so nothing pulls its price anywhere:
    /// it goes along with the whole crypto market, moves on its own, and what might happen to it is already in the price.
    /// That is why no pattern of the past says where it goes next.
    /// </summary>
    public sealed class CoinEngine
    {
        private const int MinutesPerDay = 1_440, DaysInYear = 365;
        private static readonly Fix RootOfYear = Fix.FromRaw(19_104_973_175);
        private static readonly Fix Half = Fix.Ratio(1, 2);

        // The whole market. Crashes and what moves shares come on top of its swing.
        private static readonly Fix MarketSwing = Fix.Ratio(38, 100);
        private static readonly Fix[] Weather = { Fix.Ratio(60, 100), Fix.Ratio(105, 100), Fix.Ratio(180, 100) };
        private static readonly int[] WeatherDays = { 45, 40, 20 };

        /// <summary>One in this many days a mania begins, a mania ends with a crash, and a crash comes out of nowhere.</summary>
        private const int ManiaBegins = 1_200, ManiaCrashes = 120, CalmCrashes = 1_500;

        /// <summary>A crash takes one of eight sizes, as natural logarithms.</summary>
        private static readonly Fix SmallestCrash = Fix.Ratio(15, 100), CrashStep = Fix.Ratio(8, 100);
        private const int CrashSizes = 8;

        // One coin's own news.
        private const int NewsPerYear = 4, ShockSizes = 5;
        private static readonly Fix SmallestShock = Fix.Ratio(5, 100), ShockStep = Fix.Ratio(5, 100);
        private static readonly Fix MoodSwing = Fix.Ratio(35, 100);

        /// <summary>What a breakdown of the network costs.</summary>
        private static readonly Fix BreakdownCost = Fix.Ratio(9, 100);

        // Small coins.
        private const int TrapDays = 150, SmallOnesAtStart = 4;
        private static readonly Fix EmptiedTo = Fix.Ratio(35, 10);
        private static readonly Money DeadBelow = Money.FromUnits(300_000), GrownAbove = Money.FromUnits(8_000_000_000);

        // The economy.
        private static readonly Fix PerRateSurprise = Fix.FromInt(8), PerPriceSurprise = Fix.FromInt(3), RecessionFear = Fix.Ratio(10, 100);
        private static readonly Fix SharesEarn = Fix.Ratio(6, 100);

        /// <summary>How much moves in each hour, against the average hour: least in the small hours, most while America trades.</summary>
        private static readonly int[] Clock = { 75, 70, 65, 65, 70, 80, 90, 105, 125, 150, 155, 145, 130, 125, 130, 130, 115, 100, 95, 95, 95, 95, 90, 85 };
        private const int ClockSum = 2_480;
        private static readonly Fix WeekdayPart = Fix.Ratio(112, 100), WeekendPart = Fix.Ratio(70, 100);

        private static readonly Fix LongestLog = Fix.FromInt(12);

        /// <summary>A unit costs between these two, in ten-thousandths of a dollar. Outside of them ten become one, or one becomes ten.</summary>
        public const long DearUnit = 200_000, CheapUnit = 1_000;

        private readonly CoinsSettings _settings;
        private readonly Rng _rng;
        private readonly List<Coin> _coins = new List<Coin>();
        private int _weather = 1;
        private bool _mania;
        private long _shares;

        public CoinEngine(CoinsSettings settings, Rng rng)
        {
            _settings = settings;
            _rng = rng;
        }

        public IReadOnlyList<Coin> Coins => _coins;

        /// <summary>The main coins, all of them there from the first day.</summary>
        public void Begin(GameDate today)
        {
            foreach (CoinSettings settings in _settings.Coins)
            {
                var coin = new Coin(_coins.Count, settings) { Born = today.AddDays(-DaysInYear * 4), NewCoins = settings.NewCoins, Halves = settings.Halves, Units = WideMath.MulDiv(settings.Worth.Cents, 100, settings.UnitPrice) };
                while (coin.Halves != default && coin.Halves <= today) Halve(coin);
                Learn(coin);
                _coins.Add(coin);
            }
            for (int i = 0; i < SmallOnesAtStart; i++) MakeSmall(today.AddDays(-20 - (int)_rng.NextBelow(180)), null);
        }

        /// <summary>The coin at a place on the exchange. Later coins always have later places.</summary>
        public Coin? At(int listing)
        {
            int first = 0, last = _coins.Count - 1;
            while (first <= last)
            {
                int middle = (first + last) / 2;
                if (_coins[middle].Listing == listing) return _coins[middle];
                if (_coins[middle].Listing > listing) last = middle - 1;
                else first = middle + 1;
            }
            return null;
        }

        public Coin? Find(string id)
        {
            foreach (Coin coin in _coins)
            {
                if (coin.Settings.Id == id) return coin;
            }
            return null;
        }

        /// <summary>How much trades in an hour, where 1 is an average one. Crypto never sleeps, but the people who trade it do.</summary>
        public static Fix Bustle(int hour, bool weekend) => Fix.Ratio(Clock[hour] * 24, ClockSum) * (weekend ? WeekendPart : WeekdayPart);

        /// <summary>Units that change hands on a normal day.</summary>
        public static long VolumeOf(Coin coin) => Math.Max(24, WideMath.MulDiv(coin.Units, coin.Settings.Traded.Raw, Fix.Scale));

        /// <summary>A number of units, counted in whole coins and parts of one: "0.0534" or "12,000".</summary>
        public static string Words(long units, int power)
        {
            decimal coins = units;
            for (int i = 0; i < power; i++) coins *= 10;
            for (int i = power; i < 0; i++) coins /= 10;
            string text = coins.ToString("N" + Math.Max(0, -power), CultureInfo.InvariantCulture);
            return power < 0 ? text.TrimEnd('0').TrimEnd('.') : text;
        }

        /// <summary>What one whole coin costs, in dollars.</summary>
        /// <param name="price">For one unit, in ten-thousandths of a dollar.</param>
        public static decimal CoinPrice(long price, int power)
        {
            decimal dollars = price / 10_000m;
            for (int i = 0; i < power; i++) dollars /= 10;
            for (int i = power; i < 0; i++) dollars *= 10;
            return dollars;
        }

        /// <summary>The price of one coin with four figures that count, however small it is: "$23,412.00" or "$0.0000214".</summary>
        public static string PriceWords(long price, int power)
        {
            decimal dollars = CoinPrice(price, power), size = Math.Abs(dollars);
            int digits = 2;
            for (decimal part = size; part > 0 && part < 1 && digits < 16; part *= 10) digits = digits == 2 ? 4 : digits + 1;
            return (price < 0 ? "-$" : "$") + size.ToString("N" + digits, CultureInfo.InvariantCulture);
        }

        /// <summary>What one unit is worth, in ten-thousandths of a dollar.</summary>
        public long PriceOf(Coin coin) => coin.State == CoinState.Dead ? 1 : Math.Max(1, WideMath.MulDiv(coin.Base, FixMath.Exp(coin.Log).Raw, Fix.Scale));

        public Money WorthOf(Coin coin) => Money.FromCents(WideMath.MulDiv(coin.Units, PriceOf(coin), 100));

        /// <summary>How far a coin usually moves in a day, for the people who quote its price.</summary>
        public Fix DailySwing(Coin coin)
        {
            Fix market = coin.Settings.Follows * MarketSwing, own = Own(coin);
            return FixMath.Sqrt(market * market + own * own) / RootOfYear;
        }

        private static Fix Own(Coin coin) => coin.Settings.Swing;

        /// <summary>How far the whole market, and one coin by itself, usually move in some part of a day.</summary>
        public Fix MarketSwingIn(Fix day) => MarketSwing * FixMath.Sqrt(day) / RootOfYear;
        public Fix OwnSwingIn(Coin coin, Fix day) => Own(coin) * FixMath.Sqrt(day) / RootOfYear;

        // ---- Every day -------------------------------------------------------------------------------------

        public void StepDay(GameDate today, List<CoinNews> news)
        {
            if (_rng.NextBelow(WeatherDays[_weather]) == 0) _weather = _weather == 1 ? _rng.NextBelow(3) == 0 ? 2 : 0 : 1;
            if (!_mania && _rng.NextBelow(ManiaBegins) == 0) _mania = true;
            foreach (Coin coin in _coins)
            {
                if (coin.State == CoinState.Dead) continue;
                coin.Mood = FixMath.Exp(_rng.NextNormal() * MoodSwing - MoodSwing * MoodSwing);
                if (coin.Halves != default && today >= coin.Halves)
                {
                    Halve(coin);
                    news.Add(new CoinNews(coin.Index, CoinNewsKind.Halved, coin.NewCoins));
                }
                if (today.Day == 1) coin.Units += WideMath.MulDiv(coin.Units, coin.NewCoins.Raw, Fix.Scale * 12);
                if (!coin.IsSmall) continue;
                Money worth = WorthOf(coin);
                if (worth < DeadBelow)
                {
                    coin.State = CoinState.Dead;
                    news.Add(new CoinNews(coin.Index, CoinNewsKind.Died, Fix.One));
                }
                else if (worth > GrownAbove && coin.Intent != CoinIntent.Trap && today > coin.Born.AddDays(DaysInYear))
                {
                    coin.Intent = CoinIntent.None;
                    coin.Settings.Swing = Fix.Min(coin.Settings.Swing, Fix.Ratio(80, 100));
                    coin.Settings.Return = Fix.Ratio(12, 100);
                    Learn(coin);
                    news.Add(new CoinNews(coin.Index, CoinNewsKind.GrownUp, Fix.Zero));
                }
            }
            if (_rng.Chance(_settings.SmallPerYear / Fix.FromInt(DaysInYear))) MakeSmall(today, news);
        }

        private static void Halve(Coin coin)
        {
            coin.NewCoins *= Half;
            GameDate day = coin.Halves;
            coin.Halves = GameDate.Of(day.Year + 4, day.Month, day.Day);
        }

        /// <summary>A new small coin with a name nobody uses now. It is worth little, and it swings most in its first weeks.</summary>
        private void MakeSmall(GameDate today, List<CoinNews>? news)
        {
            int small = 0;
            var used = new int[_settings.SmallNames.Count];
            foreach (Coin coin in _coins)
            {
                if (coin.Name < 0) continue;
                used[coin.Name] = coin.State == CoinState.Trading ? int.MaxValue : used[coin.Name] + 1;
                if (coin.IsSmall && coin.State == CoinState.Trading) small++;
            }

            // Names come back once every other name had its turn. "Left Sock 2" follows a dead "Left Sock".
            int fewest = int.MaxValue;
            foreach (int times in used) fewest = Math.Min(fewest, times);
            if (small >= _settings.MostSmall || fewest == int.MaxValue) return;
            int pick = -1, free = 0;
            for (int i = 0; i < used.Length; i++)
            {
                if (used[i] == fewest && _rng.NextBelow(++free) == 0) pick = i;
            }
            long kind = _rng.NextBelow(10);
            CoinIntent intent = kind < 5 ? CoinIntent.Joke : kind < 7 ? CoinIntent.Earnest : CoinIntent.Trap;
            CoinSettings settings = Small(pick, fewest);
            settings.UnitPower = 3 + (int)_rng.NextBelow(4);
            settings.UnitPrice = 5_000 * (2 + _rng.NextBelow(30));
            settings.Worth = Money.FromUnits(3_000_000 + _rng.NextBelow(60) * 1_000_000);
            settings.Traded = Fix.Ratio(8 + _rng.NextBelow(20), 100);
            settings.Follows = Fix.Ratio(80 + _rng.NextBelow(70), 100);
            settings.Swing = Fix.Ratio(intent == CoinIntent.Earnest ? 160 + _rng.NextBelow(100) : 230 + _rng.NextBelow(170), 100);
            settings.Return = -Fix.Ratio(20, 100);
            var made = new Coin(_coins.Count, settings)
            {
                Name = pick, Turn = fewest, Born = today, Intent = intent, Units = WideMath.MulDiv(settings.Worth.Cents, 100, settings.UnitPrice),
                Kept = Fix.Ratio(intent == CoinIntent.Trap ? 25 + _rng.NextBelow(50) : 2 + _rng.NextBelow(38), 100),
            };
            Learn(made);
            _coins.Add(made);
            news?.Add(new CoinNews(made.Index, CoinNewsKind.Born, Fix.Zero));
        }

        // ---- Every hour, or every minute that someone looks -------------------------------------------------

        /// <param name="minutes">How long since the last step.</param>
        /// <param name="now">The hour of the run, for networks that stand still.</param>
        /// <param name="shares">What all companies together are worth, or 0 without a stock market.</param>
        public void Step(GameDate today, int hour, int minutes, long now, long shares, List<CoinNews> news)
        {
            Fix part = Fix.Ratio(minutes, MinutesPerDay);
            Fix root = FixMath.Sqrt(part * Bustle(hour, today.IsWeekend)) / RootOfYear;
            Fix swing = MarketSwing * Weather[_weather] * root, market = _rng.NextNormal() * swing;
            if (shares > 0 && _shares > 0) market += FixMath.Ln(Fix.Ratio(shares, _shares));
            _shares = shares;

            Fix danger = part / Fix.FromInt(_mania ? ManiaCrashes : CalmCrashes), crash = Fix.Zero;
            if (_rng.Chance(danger))
            {
                crash = SmallestCrash + CrashStep * Fix.FromInt((int)_rng.NextBelow(CrashSizes));
                _mania = false;
                news.Add(new CoinNews(-1, CoinNewsKind.Crash, Fix.One - FixMath.Exp(-crash)));
            }
            foreach (Coin coin in _coins)
            {
                if (coin.State == CoinState.Dead) continue;
                CoinSettings settings = coin.Settings;
                Fix follows = settings.Follows, along = follows * swing, own = Own(coin) * Young(coin, today) * coin.Mood * root;
                Fix move = follows * (market - crash) + _rng.NextNormal() * own - (along * along + own * own) * Half;

                // What a buyer earns on average, and the price of everything that might happen.
                move += (settings.Return - follows * SharesEarn + Fix.FromInt(NewsPerYear) * -coin.ShockCost + settings.Breakdowns * BreakdownCost) * part / Fix.FromInt(DaysInYear) + danger * coin.CrashCost;
                if (_rng.Chance(part * Fix.Ratio(NewsPerYear, DaysInYear)))
                {
                    bool good = _rng.NextBelow(2) == 0;
                    Fix size = SmallestShock + ShockStep * Fix.FromInt((int)_rng.NextBelow(ShockSizes));
                    move += good ? size : -size;
                    news.Add(new CoinNews(coin.Index, good ? CoinNewsKind.Good : CoinNewsKind.Bad, FixMath.Exp(good ? size : -size) - Fix.One));
                }
                if (settings.Breakdowns > Fix.Zero && coin.DownUntil == 0 && _rng.Chance(part * settings.Breakdowns / Fix.FromInt(DaysInYear)))
                {
                    coin.DownUntil = now + 3 + _rng.NextBelow(20);
                    move += FixMath.Ln(Fix.One - BreakdownCost);
                    news.Add(new CoinNews(coin.Index, CoinNewsKind.Down, BreakdownCost));
                }
                else if (coin.DownUntil > 0 && now >= coin.DownUntil)
                {
                    coin.DownUntil = 0;
                    news.Add(new CoinNews(coin.Index, CoinNewsKind.Up, Fix.Zero));
                }

                // The people behind a trap sell everything at once, at any hour.
                if (coin.Intent == CoinIntent.Trap && _rng.Chance(part / Fix.FromInt(TrapDays)))
                {
                    move -= EmptiedTo;
                    coin.Intent = CoinIntent.Joke;
                    coin.Kept = Fix.Zero;
                    news.Add(new CoinNews(coin.Index, CoinNewsKind.Emptied, Fix.One - FixMath.Exp(-EmptiedTo)));
                }
                coin.Log = Fix.Clamp(coin.Log + move, -LongestLog, LongestLog);
            }
        }

        /// <summary>Rates, prices and a recession reach crypto in the same hour as everything else.</summary>
        public void Hear(IReadOnlyList<MacroNews> home)
        {
            Fix push = Fix.Zero;
            foreach (MacroNews item in home)
            {
                if (item.Kind == MacroNewsKind.RateDecision) push -= item.Surprise * PerRateSurprise;
                else if (item.Kind == MacroNewsKind.Inflation) push -= item.Surprise * PerPriceSurprise;
                else if (item.Kind == MacroNewsKind.RecessionBegan) push -= RecessionFear;
            }
            if (push == Fix.Zero) return;
            foreach (Coin coin in _coins)
            {
                if (coin.State == CoinState.Trading) coin.Log = Fix.Clamp(coin.Log + push * coin.Settings.Follows, -LongestLog, LongestLog);
            }
        }

        /// <summary>A small coin swings up to three times as far in its first weeks.</summary>
        private static Fix Young(Coin coin, GameDate today) => !coin.IsSmall ? Fix.One : Fix.One + Fix.Ratio(60, 30 + (int)Math.Min(3_000, today.DayNumber - coin.Born.DayNumber));

        /// <summary>What crashes and news cost or bring this coin on average.</summary>
        private static void Learn(Coin coin)
        {
            Fix crash = Fix.Zero, shock = Fix.Zero;
            for (int i = 0; i < CrashSizes; i++) crash += Fix.One - FixMath.Exp(-(SmallestCrash + CrashStep * Fix.FromInt(i)) * coin.Settings.Follows);
            for (int i = 0; i < ShockSizes; i++)
            {
                Fix size = SmallestShock + ShockStep * Fix.FromInt(i);
                shock += (FixMath.Exp(size) + FixMath.Exp(-size)) * Half - Fix.One;
            }
            coin.CrashCost = crash / Fix.FromInt(CrashSizes);
            coin.ShockCost = shock / Fix.FromInt(ShockSizes);
        }

        // ---- Units -----------------------------------------------------------------------------------------

        /// <summary>10 if one unit should become ten, -10 if ten should become one, or 0.</summary>
        public int WantsUnits(Coin coin)
        {
            if (coin.State == CoinState.Dead) return 0;
            long price = PriceOf(coin);
            return price > DearUnit ? 10 : price < CheapUnit && coin.Units >= 1_000_000 ? -10 : 0;
        }

        public void ChangeUnits(Coin coin, int by)
        {
            long price = PriceOf(coin);
            coin.UnitPower += by > 0 ? -1 : 1;
            coin.Units = by > 0 ? checked(coin.Units * 10) : coin.Units / 10;
            coin.Base = by > 0 ? price / 10 : price * 10;
            coin.Log = Fix.Zero;
        }

        /// <summary>After units were joined or made, the exchange knows best how many there are.</summary>
        public void SetUnits(Coin coin, long units) => coin.Units = Math.Max(1, units);

        public void Sync(StateSync s)
        {
            s.Group("random", _rng.Sync);
            _weather = s.Value("weather", _weather);
            _mania = s.Value("mania", _mania);
            _shares = s.Value("shares", _shares);
            int at = 0;
            s.List("coins", _coins, (x, coin) =>
            {
                int name = x.Value("name", x.Loading ? 0 : coin.Name), turn = x.Value("turn", x.Loading ? 0 : coin.Turn);
                if (x.Loading)
                {
                    if (name < 0 ? at >= _settings.Coins.Count : name >= _settings.SmallNames.Count) throw new ArgumentException("This save has a coin that this version of the game does not know.");
                    coin = new Coin(at, name < 0 ? _settings.Coins[at] : Small(name, turn)) { Name = name, Turn = turn };
                    at++;
                }
                coin.Sync(x);
                if (name >= 0)
                {
                    CoinSettings made = coin.Settings;
                    made.Follows = x.Value("follows", made.Follows);
                    made.Swing = x.Value("swing", made.Swing);
                    made.Return = x.Value("return", made.Return);
                    made.Traded = x.Value("traded", made.Traded);
                }
                if (x.Loading) Learn(coin);
                return coin;
            });
        }

        private CoinSettings Small(int name, int turn)
        {
            SmallCoinName item = _settings.SmallNames[name];
            string again = turn == 0 ? "" : (turn + 1).ToString(CultureInfo.InvariantCulture);
            return new CoinSettings { Id = "coin_" + item.Ticker.ToLowerInvariant() + again, Name = turn == 0 ? item.Name : item.Name + " " + again, Ticker = item.Ticker + again, About = item.About, UnitPrice = 1 };
        }
    }
}
