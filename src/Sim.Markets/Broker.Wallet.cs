using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Markets
{
    /// <summary>
    /// Coins that the owner keeps in a wallet of their own. They still belong to the account for tax and net worth, but the
    /// broker cannot sell them, lend against them or lose them.
    /// </summary>
    public sealed partial class Broker
    {
        public static WalletCoins? WalletOf(BrokerAccount account, int listing) => account.Wallet.Count == 0 ? null : account.Wallet.Find(item => item.Listing == listing);

        public static long InWallet(BrokerAccount account, int listing) => WalletOf(account, listing)?.Units ?? 0;

        /// <summary>What the broker keeps. Only this can be sold, and only this stands behind loans.</summary>
        public long AtBroker(BrokerAccount account, int listing) => Beside(account, listing, SharesOf(account, listing));

        private static long Beside(BrokerAccount account, int listing, long held) => account.Wallet.Count == 0 ? held : held - InWallet(account, listing);

        public Money WalletValue(BrokerAccount account)
        {
            Money total = Money.Zero;
            foreach (WalletCoins item in account.Wallet) total += SafeValueOf(item.Listing, item.Units);
            return total;
        }

        /// <summary>Moves coins into the wallet at once. Orders that would sell them give way.</summary>
        public TradeOutcome ToWallet(BrokerAccount account, int listing, long units)
        {
            if (units <= 0 || units > Exchange.MostShares) return TradeOutcome.BadAmount;
            if (account.State >= MarginState.Called) return TradeOutcome.BrokerIsSelling;
            long free = AtBroker(account, listing);
            foreach (PlayerOrder order in account.Orders)
            {
                if (order.Listing == listing && order.Side == TradeSide.Sell && order.Type != TradeType.Exit) free -= order.Remaining;
            }
            if (units > free) return TradeOutcome.NotEnoughShares;
            WalletCoins? item = WalletOf(account, listing);
            if (item == null)
            {
                item = new WalletCoins { Listing = listing };
                account.Wallet.Add(item);
            }
            item.Units += units;
            if ((account.Loan > Money.Zero || ShortValue(account) > Money.Zero || account.Contracts.Count > 0) && RoomToOpen(account) < Money.Zero)
            {
                item.Units -= units;
                Tidy(account);
                return TradeOutcome.StillBorrowing;
            }
            DropUnpaidOrders(account);
            TrimExits(account);
            return TradeOutcome.Done;
        }

        /// <summary>Sends coins back to the broker, where they arrive a little later.</summary>
        public static TradeOutcome FromWallet(BrokerAccount account, int listing, long units, long arrives)
        {
            WalletCoins? item = WalletOf(account, listing);
            if (units <= 0) return TradeOutcome.BadAmount;
            if (item == null || units > item.Free) return TradeOutcome.NotEnoughShares;
            if (item.Returning > 0) return TradeOutcome.TooManyOrders;
            item.Returning = units;
            item.ArrivesAt = arrives;
            return TradeOutcome.Done;
        }

        public static TradeOutcome Lock(BrokerAccount account, int listing, long units)
        {
            WalletCoins? item = WalletOf(account, listing);
            if (units <= 0) return TradeOutcome.BadAmount;
            if (item == null || units > item.Free) return TradeOutcome.NotEnoughShares;
            item.Locked += units;
            return TradeOutcome.Done;
        }

        public static TradeOutcome Unlock(BrokerAccount account, int listing, long units, GameDate free)
        {
            WalletCoins? item = WalletOf(account, listing);
            if (units <= 0) return TradeOutcome.BadAmount;
            if (item == null || units > item.Locked) return TradeOutcome.NotEnoughShares;
            if (item.Leaving > 0) return TradeOutcome.TooManyOrders;
            item.Locked -= units;
            item.Leaving = units;
            item.LeavesOn = free;
            return TradeOutcome.Done;
        }

        /// <summary>Coins that have arrived at the broker, and those whose time of leaving is over.</summary>
        /// <param name="now">The hour of the run.</param>
        public void StepWallets(long now)
        {
            foreach (BrokerAccount account in _accounts)
            {
                if (account.Wallet.Count == 0) continue;
                for (int i = 0; i < account.Wallet.Count; i++)
                {
                    WalletCoins item = account.Wallet[i];
                    if (item.Returning > 0 && now >= item.ArrivesAt)
                    {
                        Events.Add(new BrokerEvent(account, BrokerEventKind.CoinsArrived, item.Listing, Money.Zero, null, item.Returning));
                        item.Units -= item.Returning;
                        item.Returning = 0;
                    }
                    if (item.Leaving > 0 && _today >= item.LeavesOn)
                    {
                        Events.Add(new BrokerEvent(account, BrokerEventKind.CoinsUnlocked, item.Listing, Money.Zero, null, item.Leaving));
                        item.Leaving = 0;
                    }
                }
                Tidy(account);
            }
        }

        /// <summary>Pays new coins for coins that are locked up, and locks those up too. They count as income on the day they come.</summary>
        /// <param name="part">What a year of rewards is of what is locked, times the part of the year that has passed.</param>
        public void PayRewards(int listing, Fix part)
        {
            foreach (BrokerAccount account in _accounts)
            {
                WalletCoins? item = WalletOf(account, listing);
                if (item == null || item.Locked <= 0) continue;

                // Small holdings earn less than one unit at a time, so the rest is kept for the next time.
                long earned = checked(WideMath.MulDiv(item.Locked, part.Raw, 1_000) + item.Owed), units = earned / (Fix.Scale / 1_000);
                item.Owed = earned % (Fix.Scale / 1_000);
                if (units == 0) continue;
                Money value = ValueOf(listing, units);
                _exchange.Create(listing, account.Trader, units);
                AddReward(account, listing, units, value);
                item.Units += units;
                item.Locked += units;
                item.Earned += value;
                Events.Add(new BrokerEvent(account, BrokerEventKind.Reward, listing, value, null, units));
            }
        }

        /// <summary>One lot for each month, so that years of rewards stay a short list.</summary>
        private void AddReward(BrokerAccount account, int listing, long units, Money value)
        {
            GameDate month = GameDate.Of(_today.Year, _today.Month, 1);
            Lot? lot = account.Lots.Find(item => item.Listing == listing && item.Opened == month && item.Shares > 0);
            if (lot == null)
            {
                lot = new Lot { Listing = listing, Opened = month };
                account.Lots.Add(lot);
            }
            lot.Shares += units;
            lot.Cost += value;
        }

        /// <summary>Thieves take a part of every coin that the broker keeps for its customers. Wallets are not touched.</summary>
        /// <param name="thief">The trader who has them from now on.</param>
        public void Rob(int listing, Fix part, int thief)
        {
            foreach (BrokerAccount account in _accounts)
            {
                long lost = WideMath.MulDiv(Math.Max(0, AtBroker(account, listing)), part.Raw, Fix.Scale);
                if (lost <= 0) continue;
                Money worth = ValueOf(listing, lost);
                _exchange.Hand(listing, account.Trader, thief, lost);
                DropOrders(account, listing);
                Money gain = ChangeLots(account, listing, -lost, Money.Zero);
                account.GainsTaken += gain;
                account.History.Add(new TradeRecord { Date = _today, Hour = _hour, Listing = listing, Side = TradeSide.Sell, Shares = lost, Value = Money.Zero, Gain = gain });
                if (account.History.Count > HistoryKept) account.History.RemoveAt(0);
                Events.Add(new BrokerEvent(account, BrokerEventKind.Stolen, listing, -worth, null, lost));
            }
        }

        /// <summary>For a bankruptcy, nothing stays out of reach.</summary>
        private static void EmptyWallet(BrokerAccount account) => account.Wallet.Clear();

        private static void Tidy(BrokerAccount account) => account.Wallet.RemoveAll(item => item.Units <= 0);
    }

    /// <summary>What of one coin is in an owner's wallet.</summary>
    public sealed class WalletCoins
    {
        public int Listing { get; internal set; }

        /// <summary>Everything in the wallet, whatever it is doing.</summary>
        public long Units { get; internal set; }

        /// <summary>The part that is locked up for rewards.</summary>
        public long Locked { get; internal set; }

        /// <summary>The part that no longer earns and is free again on a day to come.</summary>
        public long Leaving { get; internal set; }
        public GameDate LeavesOn { get; internal set; }

        /// <summary>The part on its way back to the broker, and the hour of the run in which it arrives.</summary>
        public long Returning { get; internal set; }
        public long ArrivesAt { get; internal set; }

        /// <summary>What all rewards were worth on the days they came.</summary>
        public Money Earned { get; internal set; }

        /// <summary>Less than one unit of reward, in millionths.</summary>
        internal long Owed;
        public long Free => Units - Locked - Leaving - Returning;

        internal void Split(int parts)
        {
            Units *= parts;
            Locked *= parts;
            Leaving *= parts;
            Returning *= parts;
            Owed = 0;
        }

        /// <summary>Units were joined. What does not make a whole one was paid out with the rest.</summary>
        internal void Join(int parts)
        {
            Units /= parts;
            Locked /= parts;
            Leaving /= parts;
            Returning /= parts;
            Owed /= parts;
        }

        internal static WalletCoins Sync(StateSync s, WalletCoins w)
        {
            w ??= new WalletCoins();
            w.Listing = s.Value("listing", w.Listing);
            w.Units = s.Value("units", w.Units);
            w.Locked = s.Value("locked", w.Locked);
            w.Leaving = s.Value("leaving", w.Leaving);
            w.LeavesOn = s.Value("leaves_on", w.LeavesOn);
            w.Returning = s.Value("returning", w.Returning);
            w.ArrivesAt = s.Value("arrives_at", w.ArrivesAt);
            w.Earned = s.Value("earned", w.Earned);
            w.Owed = s.Value("owed", w.Owed);
            return w;
        }
    }
}
