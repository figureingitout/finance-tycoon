using System;
using System.Collections.Generic;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Trading around the clock. An hour of trading is worked out at once when the hour ends. While someone watches a
    /// share it trades minute by minute instead, and joins the others again afterwards.
    /// </summary>
    public sealed partial class GameWorld
    {
        /// <summary>How many things one player can watch at once.</summary>
        public const int MostWatched = 3;

        /// <summary>What nobody watches trades once in this many minutes between the bells.</summary>
        private const int PartMinutes = 15;

        private readonly List<long> _watched = new List<long>();

        /// <summary>Pairs of a place on the exchange and the minute of this hour that its trading has reached.</summary>
        private readonly List<long> _ahead = new List<long>();

        /// <summary>The minute of this hour that everything on the exchange has reached: 0, or 30 after the opening bell.</summary>
        private int _allReached;

        /// <summary>The minute of this hour that the feelings of the whole market have reached.</summary>
        private int _moodReached;

        /// <summary>The feelings of the whole market when all shares last traded.</summary>
        private Fix _tradedMood;

        /// <summary>News that prices have to react to at once. Companies by their place, or everything.</summary>
        private readonly List<long> _reactTo = new List<long>();
        private bool _allReact;

        public int Minute => _clock.Minute;

        /// <summary>Which part of the trading day it is.</summary>
        public MarketSession Session => MarketHours.SessionAt(Today.IsWeekend, Hour, Minute);

        /// <summary>What trades minute by minute now, by place on the exchange.</summary>
        public IReadOnlyList<long> Watched => _watched;

        /// <summary>Lets some minutes pass. The hour's other work is done when it ends.</summary>
        public void PassMinutes(int minutes)
        {
            for (; minutes > 0; minutes--)
            {
                if (_exchange != null)
                {
                    if (_watched.Count > 0) TradeFunds(StretchAt(_clock.Minute), _clock.Minute + 1, _watched);
                    foreach (long listing in _watched) TradeMinute((int)listing);
                    if (_watched.Count > 0) AfterMinute();
                }
                if (_clock.Minute == 59)
                {
                    Tick();
                    continue;
                }
                _clock.SetMinute(_clock.Minute + 1);
                if (_exchange == null) continue;
                if (_watched.Count > 0) EndHalts(Now, true, true);
                if (IsOpeningBell(_clock.Minute)) RingOpeningBell();
            }
        }

        private bool IsOpeningBell(int minute) => Hour == MarketHours.OpenHour && minute >= MarketHours.OpenMinute && _allReached < MarketHours.OpenMinute && !Today.IsWeekend;

        /// <summary>Works out what is left of this hour's trading.</summary>
        private void FinishHour()
        {
            if (_exchange == null) return;
            for (int minute = CoinPartMinutes; minute < 60; minute += CoinPartMinutes) TradeCoinsUntil(minute);
            if (IsOpeningBell(59))
            {
                _clock.SetMinute(MarketHours.OpenMinute);
                RingOpeningBell();
            }

            // Pauses count from the clock, so it must show the same whether the hour went by at once or minute by minute.
            _clock.SetMinute(59);

            // Between the bells an hour goes by in parts, so that charts of half hours show what happened.
            if (MarketHours.SessionAt(Today.IsWeekend, Hour, 59) == MarketSession.Main)
            {
                for (int minute = _allReached / PartMinutes * PartMinutes + PartMinutes; minute < 60; minute += PartMinutes) TradeUntil(minute);
            }
            TradeUntil(60);
            TradeCoinsUntil(60);
            Exchange.SetMinute(59);
            if (_coins != null)
            {
                Broker.StepWallets(_clock.Tick + 1);
                Broker.StepHour(false);
            }
            EndHalts(Today.DayNumber * (long)MinutesPerDay + (Hour + 1) * 60, false, true);
            _ahead.Clear();
            _allReached = _moodReached = _coinsMoved = _coinsTraded = 0;
        }

        /// <summary>What counted as the usual price before an auction is forgotten when it lies further from the new one than this.</summary>
        private static readonly Fix FarFromAuction = Fix.Ratio(3, 100);

        private int ReachedBy(int listing) => Math.Max(IsCoin(listing) ? _coinsTraded : _allReached, AheadOf(listing));

        private int AheadOf(int listing)
        {
            for (int i = 0; i < _ahead.Count; i += 2)
            {
                if (_ahead[i] == listing) return (int)_ahead[i + 1];
            }
            return 0;
        }

        private void SetReached(int listing, int minute)
        {
            for (int i = 0; i < _ahead.Count; i += 2)
            {
                if (_ahead[i] != listing) continue;
                _ahead[i + 1] = minute;
                return;
            }
            _ahead.Add(listing);
            _ahead.Add(minute);
        }

        /// <summary>Everything that has not traded yet in this stretch does so now.</summary>
        private void TradeUntil(int minute)
        {
            int reached = _allReached;
            _allReached = minute;
            if (!MarketHours.Unwatched(Today.IsWeekend, Hour, reached, out TradingStretch stretch))
            {
                Exchange.SetMinute(minute - 1);
                return;
            }
            Exchange.SetPace(stretch.Pace);
            _allReached = reached;
            if (_assets != null) _assets.SharesAhead = Fix.Zero;
            MoveMoods(stretch, minute, false);
            TradeFunds(stretch, minute, null);
            foreach (Company company in Companies.Companies) TradeCompany(company, stretch, minute);

            // Funds are priced from the shares inside them, and futures from both, so each waits for what it is made of.
            // An old price here would be a free gift to anyone who looks at the shares first.
            if (_assets != null)
            {
                _assets.Update();
                foreach (Fund fund in _assets.All()) TradeAsset(fund.Listing, stretch, minute);
                foreach (Bond bond in _assets.Bonds) TradeAsset(bond.Listing, stretch, minute);
            }
            if (_contracts != null)
            {
                _contracts.Update(Hour);
                foreach (Contract contract in _contracts.Contracts) TradeContract(contract, stretch, minute);
            }
            Exchange.SetMinute(minute - 1);
            if (minute == 60) TradePeople(stretch);
            _allReached = minute;
            _tradedMood = Companies.MarketMood;
            Broker.StepHour(stretch.IsMain);
            CheckMoves();
            _index.Update(Exchange.Listings, Today, Hour, minute - 1, 0);
        }

        private TradingStretch StretchAt(int minute)
        {
            TradingStretch stretch = MarketHours.At(Today.IsWeekend, Hour, minute);
            Exchange.SetPace(stretch.Pace);
            return stretch;
        }

        /// <summary>What moves by itself, whoever watches: moods, interest rates, gold and other countries' money.</summary>
        /// <param name="early">True if this is only for what is watched, and most shares trade later.</param>
        private void MoveMoods(TradingStretch stretch, int minute, bool early)
        {
            int minutes = minute - Math.Max(_moodReached, stretch.From);
            if (minutes <= 0) return;
            _moodReached = minute;
            Fix usual = stretch.MotionIn(minutes), motion = usual * BurstOf(Bursts.WholeMarket, minute);
            Companies.StepMoods(motion);
            if (_assets != null && early) _assets.SharesAhead = Companies.MarketMood - _tradedMood;
            usual *= Companies.Liveliness;
            _assets?.Step(usual * BurstOf(Bursts.GoldAndRates, minute));

            // Other countries' banks rest on weekends.
            if (Today.IsWeekend) usual = Fix.Zero;
            _contracts?.Step(usual, usual * BurstOf(Bursts.OtherMoney, minute), listing => BurstOf(listing, minute));
            if (early) _contracts?.Update(Hour);
        }

        /// <summary>How lively the quarter of an hour is that ends with a minute of this hour, or is still going on.</summary>
        private Fix BurstOf(int place, int minute) => Bursts.At(Seed, place, Today, Hour * 60 + minute - 1);

        /// <summary>The same for something that trades. Contracts and funds follow what they are made of.</summary>
        private Fix BurstIn(Contract contract, int minute) => BurstOf(contract.Settings.Kind == ContractKind.Good ? _contracts!.FirstOf(contract).Listing : contract.Settings.Kind == ContractKind.Currency ? Bursts.OtherMoney : Bursts.WholeMarket, minute);

        private void TradeCompany(Company company, TradingStretch stretch, int minute)
        {
            int from = Math.Max(ReachedBy(company.Listing), stretch.From);
            if (from >= minute || !IsListed(company.Listing)) return;
            int minutes = minute - from;
            Fix burst = Bursts.At(Seed, company.Listing, Today, Hour * 60 + minute - 1, out int side);
            Companies.StepCompany(company, stretch.MotionIn(minutes), minutes == stretch.Minutes ? stretch.Climb : stretch.Climb * Fix.Ratio(minutes, stretch.Minutes), Today,
                MarketHours.IsFirstHour(Today.IsWeekend, Hour, minute), burst, Fix.Ratio(side * minutes, Bursts.QuarterMinutes));
            if (!Exchange.Listings[company.Listing].IsHalted) _crowd!.Trade(company, stretch.Busier(burst), Hour, from, minute);
        }

        private void TradeAsset(int listing, TradingStretch stretch, int minute)
        {
            int from = Math.Max(ReachedBy(listing), stretch.From);
            if (from >= minute) return;
            Exchange.SetMinute(from);
            _assetTraders!.Trade(Hour, listing, stretch.Pace * (Companies.Liveliness * BurstOf(Bursts.WholeMarket, minute)), TraderCrowd.WiderIn(stretch.Session), Fix.Ratio(minute - from, stretch.Minutes));
        }

        private void TradeContract(Contract contract, TradingStretch stretch, int minute)
        {
            int from = Math.Max(ReachedBy(contract.Listing), stretch.From);
            if (from >= minute) return;
            Exchange.SetMinute(from);
            _contractTraders!.Trade(Hour, contract, stretch.Pace * (Companies.Liveliness * BurstIn(contract, minute)), TraderCrowd.WiderIn(stretch.Session), Fix.Ratio(minute - from, stretch.Minutes));
        }

        // ---- Watching --------------------------------------------------------------------------------------

        /// <summary>From now on these trade minute by minute. Whatever was watched before no longer does.</summary>
        private CommandCode ApplyWatch(ActorId actor, WatchMarket command, out string message)
        {
            message = "";
            if (actor != Player || _exchange == null || command.Listings.Count > MostWatched) return CommandCode.NotAvailable;
            foreach (long listing in command.Listings)
            {
                if (listing < 0 || listing >= Exchange.Listings.Count || !IsListed((int)listing)) return CommandCode.NotAvailable;
            }
            var before = new List<long>(_watched);
            _watched.Clear();
            foreach (long listing in command.Listings)
            {
                if (_watched.Contains(listing)) continue;
                _watched.Add(listing);
                if (!before.Contains(listing)) CatchUp((int)listing);
            }
            RequoteCoins();
            HandleBrokerEvents();
            AnnounceNotices();
            return CommandCode.Accepted;
        }

        /// <summary>What someone begins to watch first trades for the minutes that have already passed in this hour.</summary>
        private void CatchUp(int listing)
        {
            int minute = _clock.Minute;
            if (ReachedBy(listing) >= minute) return;
            if (_coins?.At(listing) is Coin coin)
            {
                MoveCoins(minute);
                TradeCoin(coin, minute);
                SetReached(listing, minute);
                return;
            }
            TradingStretch stretch = StretchAt(minute - 1);
            MoveMoods(stretch, minute, true);
            TradeFunds(stretch, minute, new long[] { listing });
            if (Companies.At(listing) is Company company) TradeCompany(company, stretch, minute);
            else if (_contracts?.At(listing) is Contract contract) TradeContract(contract, stretch, minute);
            else TradeAsset(listing, stretch, minute);
            SetReached(listing, minute);
        }

        /// <summary>One minute of trading in something that is watched, from the minute on the clock to the next.</summary>
        private void TradeMinute(int listing)
        {
            int minute = _clock.Minute;
            if (!IsListed(listing) || ReachedBy(listing) > minute) return;
            if (_coins?.At(listing) is Coin coin)
            {
                MoveCoins(minute + 1);
                SetCoinPace(minute);
                _coinTraders!.Trade(minute, coin, CoinEngine.Bustle(Hour, Today.IsWeekend), Fix.Ratio(1, 60));
                SetReached(listing, minute + 1);
                return;
            }
            TradingStretch stretch = StretchAt(minute);
            Fix part = Fix.Ratio(1, stretch.Minutes);
            MoveMoods(stretch, minute + 1, true);
            if (Companies.At(listing) is Company company)
            {
                Fix burst = Bursts.At(Seed, listing, Today, Hour * 60 + minute, out int side);
                Companies.StepCompany(company, stretch.MotionIn(1), stretch.Climb * part, Today, MarketHours.IsFirstHour(Today.IsWeekend, Hour, minute + 1), burst, Fix.Ratio(side, Bursts.QuarterMinutes));
                if (!Exchange.Listings[listing].IsHalted) _crowd!.TradeMinute(company, stretch.Busier(burst), Hour, minute);
            }
            else
            {
                Exchange.SetMinute(minute);
                Fix wider = TraderCrowd.WiderIn(stretch.Session);
                if (_contracts?.At(listing) is Contract contract) _contractTraders!.Trade(minute, contract, stretch.Pace * (Companies.Liveliness * BurstIn(contract, minute + 1)), wider, part);
                else _assetTraders!.Trade(minute, listing, stretch.Pace * (Companies.Liveliness * BurstOf(Bursts.WholeMarket, minute + 1)), wider, part);
            }
            SetReached(listing, minute + 1);
        }

        private void AfterMinute()
        {
            RequoteCoins();
            Broker.StepHour(Session == MarketSession.Main);
            CheckMoves();
            AnnounceCompanies();
            _index.Update(Exchange.Listings, Today, Hour, Minute, 0);
            HandleBrokerEvents();
            AnnounceNotices();
        }

        // ---- Auctions --------------------------------------------------------------------------------------

        /// <summary>9:30 on workdays. What is left of the early trading comes first, then everything opens at one price.</summary>
        private void RingOpeningBell()
        {
            // Coins look at what shares did, so they always go first, whether the bell rings on time or with the rest of the hour.
            TradeCoinsUntil(MarketHours.OpenMinute / CoinPartMinutes * CoinPartMinutes);
            TradeUntil(MarketHours.OpenMinute);
            _crowd!.StartDay();
            Exchange.SetMinute(MarketHours.OpenMinute);
            EndHalts(Today.DayNumber * (long)MinutesPerDay + MarketHours.OpenHour * 60 + MarketHours.OpenMinute, false, false);
            HoldAuction(null, Fix.One, MarketHours.OpenMinute);
            HandleBrokerEvents();
        }

        /// <summary>
        /// Every waiting order of the AI traders is withdrawn, everyone lines up again, and one price is found for all that
        /// wants to trade. Shares go first. Funds are then priced from the shares inside them, so nobody can trade on an old price.
        /// </summary>
        /// <param name="only">The companies it is for, or null for everything.</param>
        /// <param name="minute">The minute of this hour at which it happens.</param>
        private void HoldAuction(List<long>? only, Fix pace, int minute)
        {
            Exchange.SetPace(pace);
            Exchange.BeginAuction();
            if (only == null)
            {
                _tradedMood = Companies.MarketMood;
                if (_assets != null) _assets.SharesAhead = Fix.Zero;
            }
            foreach (Company company in Companies.Companies)
            {
                if (company.State > CompanyState.Failing || (only != null && !only.Contains(company.Listing)) || Exchange.Listings[company.Listing].IsHalted) continue;
                _crowd!.LineUp(company, pace);
                Exchange.OpenPart(company.Listing, 1);
                _crowd.Remember(company.Listing);
                Exchange.KeepSteadyNear(company.Listing, FarFromAuction);

                // A price that everyone agreed on at once is a fresh start. Only what comes after it can bring a pause.
                Exchange.StartHour(company.Listing);
            }
            if (_assets != null)
            {
                _assets.Update();
                foreach (Fund fund in _assets.All()) OpenAsset(fund.Listing, pace);
                foreach (Bond bond in _assets.Bonds) OpenAsset(bond.Listing, pace);
            }
            if (_contracts != null)
            {
                _contracts.Update(Hour);
                foreach (Contract contract in _contracts.Contracts)
                {
                    _contractTraders!.Trade(Hour, contract, pace, Fix.One, Fix.One);
                    Exchange.OpenPart(contract.Listing, 1);
                }
            }
            Exchange.FinishOpening();
            _index.Update(Exchange.Listings, Today, Hour, minute, 0);
        }

        private void OpenAsset(int listing, Fix pace)
        {
            if (Exchange.Listings[listing].IsHalted) return;
            _assetTraders!.Trade(Hour, listing, pace, Fix.One, Fix.One);
            Exchange.OpenPart(listing, 1);
        }

        /// <summary>News moves prices at once, before anybody can trade at the old ones.</summary>
        private void ReactToNews()
        {
            if (!_allReact && _reactTo.Count == 0) return;
            Companies.Revalue(Today);
            Fix pace = Fix.Max(MarketHours.NewsPace, MarketHours.At(Today.IsWeekend, Hour, Minute).Pace);
            HoldAuction(_allReact ? null : _reactTo, pace, Minute);
            _allReact = false;
            _reactTo.Clear();
        }

        private void SyncHours(StateSync s)
        {
            s.Packed("watched", _watched);
            s.Packed("ahead", _ahead);
            s.Packed("react_to", _reactTo);
            _allReact = s.Value("all_react", _allReact);
            _allReached = s.Value("all_reached", _allReached);
            _moodReached = s.Value("mood_reached", _moodReached);
            _tradedMood = s.Value("traded_mood", _tradedMood);
            Fix ahead = s.Value("shares_ahead", _assets?.SharesAhead ?? Fix.Zero);
            if (_assets != null) _assets.SharesAhead = ahead;
            if (s.Loading && (_ahead.Count % 2 != 0 || _watched.Count > MostWatched)) throw new ArgumentException("The trading hours are damaged.");
        }
    }
}
