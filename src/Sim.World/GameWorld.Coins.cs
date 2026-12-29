using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>Crypto: it trades day and night, every day of the year, and nothing ever stops it.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>What nobody watches trades once in this many minutes, so that charts of half hours show every one.</summary>
        private const int CoinPartMinutes = 30;

        /// <summary>The hour at which new small coins appear and dead ones go.</summary>
        private const int CoinNewsHour = 12;

        /// <summary>Lenders of small coins know that most of them go to nothing.</summary>
        private static readonly Fix SmallCoinFee = Fix.FromInt(3);

        private CoinEngine? _coins;
        private CoinTraders? _coinTraders;
        private readonly List<CoinNews> _coinNews = new List<CoinNews>();

        /// <summary>The minute of this hour that the worth of all coins has reached, and the one that all of them have traded to.</summary>
        private int _coinsMoved, _coinsTraded;

        /// <summary>News moved coins, so their old prices are taken back before anyone can use them.</summary>
        private bool _coinsReact;

        public bool HasCoins => _coins != null;
        public CoinEngine Coins => _coins ?? throw new InvalidOperationException("This world has no crypto.");
        public bool IsCoin(int listing) => _coins?.At(listing) != null;

        private void BuildCoins(CoinsSettings settings)
        {
            _coins = new CoinEngine(settings, Rng.ForStream(Seed, "coins"));
            _coinTraders = new CoinTraders(Exchange, _coins, Rng.ForStream(Seed, "coin traders"));
        }

        private void OpenCoins(CoinsSettings settings)
        {
            BuildCoins(settings);
            Coins.Begin(Today);
            foreach (Coin coin in Coins.Coins) _coinTraders!.List(coin);
            CoinHistory.Fill(Exchange, Coins, Today, Rng.ForStream(Seed, "coin history"));
            _crowd!.SettleClientMoney();
            _coinsMoved = _coinsTraded = Minute;
            _coinsReact = true;
        }

        private void SyncCoins(StateSync s)
        {
            bool open = s.Value("open", HasCoins);
            if (!open)
            {
                // A game saved before there was crypto. It is listed now, at the prices every new game begins with.
                if (s.Loading && Settings.Coins != null) OpenCoins(Settings.Coins);
                return;
            }
            if (!HasCoins)
            {
                if (Settings.Coins == null) throw new ArgumentException("This save has crypto, but these settings have none.");
                BuildCoins(Settings.Coins);
            }
            s.Group("engine", Coins.Sync);
            s.Group("traders", _coinTraders!.Sync);
            _coinsMoved = s.Value("moved", _coinsMoved);
            _coinsTraded = s.Value("traded", _coinsTraded);
            _coinsReact = s.Value("react", _coinsReact);
        }

        // ---- Every hour, or every minute that someone looks ------------------------------------------------

        /// <summary>What all coins are worth moves on, whether they trade or not.</summary>
        private void MoveCoins(int minute)
        {
            int minutes = minute - _coinsMoved;
            if (minutes <= 0) return;
            _coinsMoved = minute;
            long shares = _index.Value;
            if (_assets != null) shares += WideMath.MulDiv(shares, _assets.SharesAhead.Raw, Fix.Scale);
            Coins.Step(Today, Hour, minutes, Today.DayNumber * GameClock.TicksPerDay + Hour, shares, _coinNews);
            AnnounceCoins();
        }

        /// <summary>Every coin that has not traded yet in this part of the hour does so now.</summary>
        private void TradeCoinsUntil(int minute)
        {
            if (_coins == null || minute <= _coinsTraded) return;
            MoveCoins(minute);
            foreach (Coin coin in _coins.Coins) TradeCoin(coin, minute);
            _coinsTraded = minute;
        }

        private void TradeCoin(Coin coin, int minute)
        {
            int from = CoinReached(coin.Listing);
            if (from >= minute || coin.State == CoinState.Dead) return;
            SetCoinPace(from);
            _coinTraders!.Trade(Hour * 2 + from / CoinPartMinutes, coin, CoinEngine.Bustle(Hour, Today.IsWeekend), Fix.Ratio(minute - from, 60));
        }

        private int CoinReached(int listing) => Math.Max(_coinsTraded, AheadOf(listing));

        /// <summary>The exchange counts how busy it is in eighths of a day, as for shares between the bells.</summary>
        private void SetCoinPace(int minute)
        {
            Exchange.SetMinute(minute);
            Exchange.SetPace(CoinEngine.Bustle(Hour, Today.IsWeekend) * Fix.Ratio(8, GameClock.TicksPerDay));
        }

        /// <summary>Everybody takes back what they offered at the old prices and offers new ones.</summary>
        private void RequoteCoins()
        {
            if (_coins == null || !_coinsReact) return;
            _coinsReact = false;
            foreach (Coin coin in _coins.Coins)
            {
                if (coin.State == CoinState.Dead) continue;
                SetCoinPace(Minute);
                _coinTraders!.Trade(Hour, coin, CoinEngine.Bustle(Hour, Today.IsWeekend), Fix.Ratio(1, 60));
                if (CoinReached(coin.Listing) < Minute) SetReached(coin.Listing, Minute);
            }
        }

        // ---- Every day -------------------------------------------------------------------------------------

        private void CoinDay()
        {
            if (_coins == null) return;
            Coins.StepDay(Today, _coinNews);
            foreach (Coin coin in Coins.Coins)
            {
                if (coin.Listing < 0) ListNewCoin(coin);
            }
            foreach (Coin coin in Coins.Coins)
            {
                if (coin.State == CoinState.Dead)
                {
                    if (Exchange.Listings[coin.Listing].Shares > 0) EndCoin(coin);
                }
                else CountUnits(coin);
            }
            AnnounceCoins();
            _coinsReact = true;
            if (Today.Weekday == 1) PayCoinRewards();
            MaybeRobVault();
        }

        private void ListNewCoin(Coin coin)
        {
            _coinTraders!.List(coin);
            Exchange.Listings[coin.Listing].Candles.Add(Today, Hour, Minute, Exchange.Listings[coin.Listing].Last, 0);
        }

        /// <summary>It is worth nothing any more. Whoever still has some can count the loss for tax.</summary>
        private void EndCoin(Coin coin)
        {
            int listing = coin.Listing;
            HandleBrokerEvents();
            Exchange.Redeem(listing, OutsideAccount, 0, (trader, held, amount) => Broker.RecordClosing(trader, listing, held, amount, true));
            Broker.DropOrders(listing);
            Exchange.ShortenHistory(listing);
            HandleBrokerEvents();
        }

        /// <summary>New coins reach the exchange, and units that have become too dear or too cheap to handle are split or joined.</summary>
        private void CountUnits(Coin coin)
        {
            int listing = coin.Listing, by = Coins.WantsUnits(coin);
            long made = coin.Units - Exchange.Listings[listing].Shares;
            if (made > 0) Exchange.Create(listing, TraderCrowd.Public, made);
            if (by > 0)
            {
                Exchange.Split(listing, by);
                Broker.RecordSplit(listing, by);
            }
            else if (by < 0)
            {
                Exchange.Merge(listing, -by, OutsideAccount, (trader, held, amount) => Broker.RecordClosing(trader, listing, held, amount, false));
                Broker.RecordMerge(listing, -by);
            }
            if (by != 0) Coins.ChangeUnits(coin, by);
            Coins.SetUnits(coin, Exchange.Listings[listing].Shares);
            Exchange.SetNormalVolume(listing, CoinEngine.VolumeOf(coin));
        }

        // ---- What owners do with them ----------------------------------------------------------------------

        /// <summary>Thieves empty a part of the broker's vault about this often, and take this much: a part from the first up to the second.</summary>
        private const int DaysBetweenThefts = 12 * 365;
        private static readonly Fix SmallestTheft = Fix.Ratio(10, 100), TheftRange = Fix.Ratio(30, 100);

        private void PayCoinRewards()
        {
            foreach (Coin coin in Coins.Coins)
            {
                if (coin.State != CoinState.Dead && coin.Settings.Reward > Fix.Zero) Broker.PayRewards(coin.Listing, coin.Settings.Reward * Fix.Ratio(7, 365));
            }
        }

        private void MaybeRobVault()
        {
            if (!Rules.Surprises || !Rules.WorldEvents) return;
            Rng luck = Rng.ForStream(Seed, "coin vault " + Today.DayNumber.ToString(CultureInfo.InvariantCulture));
            if (luck.NextBelow(DaysBetweenThefts) != 0) return;
            RobVault(SmallestTheft + TheftRange * Fix.Ratio(luck.NextBelow(1_000), 1_000));
        }

        /// <summary>The robbery itself. A run decides by itself when one happens; checks call it directly.</summary>
        public void RobVault(Fix part)
        {
            HandleBrokerEvents();
            foreach (Coin coin in Coins.Coins)
            {
                if (coin.State != CoinState.Dead) Broker.Rob(coin.Listing, part, TraderCrowd.Public);
            }
            _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.CoinNews, default, -1, "Thieves break into the vault of the largest broker and take " + Part(part) + " of all crypto kept there. Coins in people's own wallets are safe", default,
                new CompanyNews(Coins.Coins[0].Listing, default, Fix.Zero)));
            HandleBrokerEvents();
        }

        private CommandCode ApplyMoveCoins(Person person, MoveCoins command, out string message)
        {
            if (!FindAccount(person, out BrokerAccount account, out message)) return CommandCode.NotAvailable;
            Coin? coin = _coins?.Find(command.Coin);
            if (coin == null || coin.State == CoinState.Dead)
            {
                message = "Nobody trades that coin.";
                return CommandCode.NotAvailable;
            }
            int listing = coin.Listing;
            GameDate free = Today.AddDays(coin.Settings.DaysToLeave);
            string words = Count(command.Units, listing) + " " + coin.Settings.Name;
            if (command.Move == CoinMove.Lock && coin.Settings.Reward <= Fix.Zero)
            {
                message = coin.Settings.Name + " pays nothing for locking it up.";
                return CommandCode.NotAvailable;
            }
            if (coin.DownUntil > 0)
            {
                message = "The network of " + coin.Settings.Name + " stands still. Nothing can be moved until it runs again.";
                return CommandCode.NotAvailable;
            }
            TradeOutcome outcome;
            switch (command.Move)
            {
                case CoinMove.ToWallet:
                    outcome = Broker.ToWallet(account, listing, command.Units);
                    message = words + " moved to your own wallet.";
                    break;
                case CoinMove.ToBroker:
                    outcome = Broker.FromWallet(account, listing, command.Units, _clock.Tick + 1);
                    message = words + " will be at your broker within the hour.";
                    break;
                case CoinMove.Lock:
                    outcome = Broker.Lock(account, listing, command.Units);
                    message = words + " locked up. New coins come every Monday.";
                    break;
                case CoinMove.Unlock:
                    outcome = Broker.Unlock(account, listing, command.Units, free);
                    message = words + " will be free on " + free.Words + ".";
                    break;
                default:
                    message = "That cannot be done with a coin.";
                    return CommandCode.OutOfRange;
            }
            HandleBrokerEvents();
            AnnounceNotices();
            if (outcome == TradeOutcome.Done) return CommandCode.Accepted;
            message = outcome == TradeOutcome.BadAmount ? "Enter an amount above zero."
                : outcome == TradeOutcome.StillBorrowing ? "These coins stand behind what you borrowed. Pay some of it back first."
                : outcome == TradeOutcome.BrokerIsSelling ? "Settle your margin call first."
                : outcome == TradeOutcome.TooManyOrders ? "Some are already on their way. Wait until they have arrived."
                : command.Move == CoinMove.ToWallet ? "Your broker does not hold that many free." : command.Move == CoinMove.Unlock ? "You have not locked that many up." : "Your wallet does not hold that many free.";
            return outcome == TradeOutcome.StillBorrowing || outcome == TradeOutcome.BrokerIsSelling ? CommandCode.NotAvailable : CommandCode.OutOfRange;
        }

        // ---- News ------------------------------------------------------------------------------------------

        private void AnnounceCoins()
        {
            foreach (CoinNews item in _coinNews)
            {
                Coin? coin = item.Coin < 0 ? null : Coins.Coins[item.Coin];
                if (coin != null && coin.Listing < 0) continue;
                _coinsReact = true;
                _events.Add(new GameEvent(_clock.Tick, Today, GameEventKind.CoinNews, default, -1, CoinText(item, coin), default,
                    new CompanyNews(coin?.Listing ?? Coins.Coins[0].Listing, default, item.Kind == CoinNewsKind.Bad || item.Kind == CoinNewsKind.Good ? item.Size : item.Kind == CoinNewsKind.Crash || item.Kind == CoinNewsKind.Down || item.Kind == CoinNewsKind.Emptied || item.Kind == CoinNewsKind.Died ? -item.Size : Fix.Zero)));
            }
            _coinNews.Clear();
        }

        private static string Part(Fix size) => (Fix.Max(size, -size) * Fix.FromInt(100)).RoundTo(Fix.One).ToString() + "%";

        private static string CoinText(CoinNews item, Coin? coin)
        {
            string name = coin?.Settings.Name ?? "";
            switch (item.Kind)
            {
                case CoinNewsKind.Crash: return "Crypto crashes. " + Part(item.Size) + " of its value is gone within an hour";
                case CoinNewsKind.Good: return name + " jumps on good news about its network";
                case CoinNewsKind.Bad: return name + " drops on bad news about its network";
                case CoinNewsKind.Down: return name + "'s network has stopped. Nobody can send any until it runs again";
                case CoinNewsKind.Up: return name + "'s network is running again";
                case CoinNewsKind.Halved: return "From today only half as many new " + name + " are made each day";
                case CoinNewsKind.Born: return "A new small coin called " + name + " starts trading";
                case CoinNewsKind.Emptied: return "The makers of " + name + " sold everything they had kept and are gone. It lost " + Part(item.Size) + " of its value";
                case CoinNewsKind.Died: return "Nobody trades " + name + " any more. What is left is worth nothing";
                default: return name + " has become one of the main coins";
            }
        }
    }
}
