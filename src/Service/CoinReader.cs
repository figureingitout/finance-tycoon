using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>What anyone can see about a coin, and what the player has of it.</summary>
    public sealed class CoinView
    {
        /// <summary>True for a coin that came up lately and may go again.</summary>
        public bool IsSmall;

        /// <summary>Nobody trades it any more.</summary>
        public bool IsDead;

        /// <summary>The network stands still, so nothing can be sent.</summary>
        public bool IsDown;

        /// <summary>For small coins: the day it began, and the part that its makers still hold.</summary>
        public GameDate Born;
        public int DaysOld;
        public Fix Kept;

        /// <summary>All units there are, and how many more are made in a year.</summary>
        public long Units;
        public Fix NewCoins;

        /// <summary>The next day on which that halves, or day 0.</summary>
        public GameDate Halves;

        /// <summary>What locking it up pays in a year, or zero, and how long leaving takes.</summary>
        public Fix Reward;
        public int DaysToLeave;

        /// <summary>How far it moves on a usual day.</summary>
        public Fix Swing;
        public Money TradedToday, TradedUsually;

        /// <summary>The player's units: at the broker, and in their own wallet with what those are doing.</summary>
        public long AtBroker, InWallet, Free, Locked, Leaving, Returning;
        public GameDate LeavesOn;
        public Money Earned;
    }

    /// <summary>Builds what the pages about crypto show.</summary>
    internal static class CoinReader
    {
        public static int PowerOf(GameWorld world, int listing) => world.HasCoins && world.Coins.At(listing) is Coin coin ? coin.UnitPower : 0;

        public static QuoteView Quote(GameWorld world, Coin coin, Fix monthChange)
        {
            Listing listing = world.Exchange.Listings[coin.Listing];
            return new QuoteView
            {
                Id = coin.Settings.Id, Name = coin.Settings.Name, Ticker = coin.Settings.Ticker, Kind = AssetKind.Coin, Power = coin.UnitPower, IsSmall = coin.IsSmall, IsDown = coin.DownUntil > 0,
                IsNew = coin.IsSmall && world.Today.DayNumber - coin.Born.DayNumber < 30, IsDead = coin.State == CoinState.Dead, Born = coin.Born,
                Price = listing.Last, PreviousClose = listing.PreviousClose, Step = 1, Worth = Exchange.Cost(listing.Last, listing.Shares), MonthChange = monthChange,
                Held = MarketReader.Held(world, coin.Listing), InWallet = world.PlayerBroker == null ? 0 : Broker.InWallet(world.PlayerBroker, coin.Listing),
            };
        }

        public static CompanyView Read(GameWorld world, Coin coin)
        {
            Listing listing = world.Exchange.Listings[coin.Listing];
            var view = new CompanyView { Quote = MarketReader.Quote(world, coin.Listing), Business = coin.Settings.About, VolumeToday = listing.VolumeToday, NormalVolume = listing.NormalVolume, Shares = listing.Shares };
            listing.Candles.Power = coin.UnitPower;
            var about = new CoinView
            {
                IsSmall = coin.IsSmall, IsDead = coin.State == CoinState.Dead, IsDown = coin.DownUntil > 0, Born = coin.Born, DaysOld = (int)(world.Today.DayNumber - coin.Born.DayNumber), Kept = coin.Kept,
                Units = listing.Shares, NewCoins = coin.NewCoins, Halves = coin.Halves, Reward = coin.Settings.Reward, DaysToLeave = coin.Settings.DaysToLeave, Swing = world.Coins.DailySwing(coin),
                TradedToday = Exchange.Cost(listing.Last, listing.VolumeToday), TradedUsually = Exchange.Cost(listing.Last, listing.NormalVolume),
            };
            if (world.PlayerBroker is BrokerAccount account)
            {
                about.AtBroker = world.Broker.AtBroker(account, coin.Listing);
                if (Broker.WalletOf(account, coin.Listing) is WalletCoins wallet)
                {
                    about.InWallet = wallet.Units;
                    about.Free = wallet.Free;
                    about.Locked = wallet.Locked;
                    about.Leaving = wallet.Leaving;
                    about.LeavesOn = wallet.LeavesOn;
                    about.Returning = wallet.Returning;
                    about.Earned = wallet.Earned;
                }
            }
            view.Coin = about;
            return view;
        }
    }
}
