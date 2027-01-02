using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Ledger;

namespace Tycoon.Sim.Firms
{
    /// <summary>Goods that people bring from other countries or sell there. Everything is paid when a load leaves, with customs and the trip.</summary>
    public sealed partial class StorageOffice
    {
        private const string NoTrade = "There is no trade with other countries in this game.";

        /// <summary>Null in a world without other countries.</summary>
        public TradeEngine? Trade { get; set; }

        /// <summary>What a load from abroad costs somebody who keeps it: goods, dealer, customs and trip.</summary>
        public Money CostFromAbroad(int good, int country, int region, int way, long amount)
        {
            Money goods = Trade!.CostOf(country, good, amount);
            return goods * (Fix.One + DealersFee) + Trade.DutyOn(good, goods) + Trade.TripOf(country, region, way, good, amount);
        }

        /// <summary>What goods would bring in another country today, after its customs and the dealer's fee.</summary>
        public Money SaleAbroad(int good, int country, long amount) => Trade!.SaleOf(country, good, amount) * (Fix.One - DealersFee);

        /// <summary>How much one person can buy there today: what sellers have, and what fits into storage at home.</summary>
        public long MostFromAbroad(ActorId owner, int good, int country, int region) => Trade == null || !Trade.Moves(good) ? 0 : Math.Min(Trade.LeftToBuy(country, good), RoomFor(owner, good, region));

        public FirmOutcome BuyAbroad(ActorId owner, AccountId account, int good, int country, int region, int way, long amount, GameDate today, out string message)
        {
            if (!KnownTrip(good, country, region, way, amount, out message)) return FirmOutcome.OutOfRange;
            GoodSettings item = _goods.Settings.Goods[good];
            string there = Trade!.Settings.Countries[country].Name;
            long most = MostFromAbroad(owner, good, country, region);
            if (amount > most)
            {
                message = "Sellers there and halls in the " + _goods.Settings.Regions[region].Name + " can do " + (most == 0 ? "no more" : "at most " + Units(good, most)) + " today.";
                return FirmOutcome.OutOfRange;
            }
            Money cost = CostFromAbroad(good, country, region, way, amount), cash = _ledger.Get(account).Balance;
            if (cost > cash)
            {
                message = "Needs " + (cost - cash) + " more.";
                return FirmOutcome.NotEnoughMoney;
            }
            _ledger.Transfer(account, _outside, cost);
            Trade.Bought(country, good, amount);
            _goods.BringIn(good, amount, true);
            TradeLoad load = Trade.Send(good, amount, country, region, way, false, owner, account.Value, 0, cost, today);
            message = "Bought " + FreightWords.Of(Units(good, amount), item.Name.ToLowerInvariant()) + " in " + there + " for " + cost + ", with customs and the trip. Arrives in the " + _goods.Settings.Regions[region].Name + " on " + load.Arrives.Words + ".";
            return FirmOutcome.Done;
        }

        /// <summary>Sends stored goods to another country. They are sold on the day they arrive, at the price of that day.</summary>
        public FirmOutcome SendAbroad(ActorId owner, AccountId account, int good, int region, int country, int way, long amount, GameDate today, out string message)
        {
            if (!KnownTrip(good, country, region, way, amount, out message)) return FirmOutcome.OutOfRange;
            KeptGood? item = RoomOf(owner, region)?.Goods.Find(kept => kept.Good == good);
            if (item == null || amount > item.Amount)
            {
                message = "You do not have that much there.";
                return FirmOutcome.OutOfRange;
            }
            long most = Trade!.LeftToSell(country, good);
            if (amount > most)
            {
                message = most == 0 ? "Buyers there have had enough for now." : "Buyers there take at most " + Units(good, most) + " more for now.";
                return FirmOutcome.OutOfRange;
            }
            Money price = Trade.TripOf(country, region, way, good, amount), cash = _ledger.Get(account).Balance;
            if (price > cash)
            {
                message = "Needs " + (price - cash) + " more.";
                return FirmOutcome.NotEnoughMoney;
            }
            _ledger.Transfer(account, _outside, price);
            Money cost = CostPart(item, amount);
            item.Cost -= cost;
            item.Amount -= amount;
            _goods.TakeOut(good, amount);
            TradeLoad load = Trade.Send(good, amount, country, region, way, true, owner, account.Value, 0, cost + price, today);
            Tidy();
            message = "On its way to " + Trade.Settings.Countries[country].Name + " for " + price + ". It is sold there when it arrives on " + load.Arrives.Words + ".";
            return FirmOutcome.Done;
        }

        private bool KnownTrip(int good, int country, int region, int way, long amount, out string message)
        {
            if (Trade == null)
            {
                message = NoTrade;
                return false;
            }
            if (!Known(good, region, amount, out message)) return false;
            message = "There is no such trip.";
            if (!Trade.Goes(country, way)) return false;
            message = _goods.Settings.Goods[good].Name + " cannot be sent.";
            return Trade.Moves(good);
        }

        /// <summary>What a person's loads from and to other countries would bring today.</summary>
        private Money WorthAbroad(ActorId owner)
        {
            Money total = Money.Zero;
            if (Trade == null) return total;
            foreach (TradeLoad load in Trade.Loads)
            {
                if (load.Owner != owner || load.Firm != 0) continue;
                total += load.IsExport ? SaleAbroad(load.Good, load.Country, load.Amount) : SaleOf(load.Good, load.Region, load.Amount);
            }
            return total;
        }

        private void SellThere(TradeLoad load, StorageEventKind why)
        {
            Money price = SaleAbroad(load.Good, load.Country, load.Amount);
            Trade!.Sold(load.Country, load.Good, load.Amount);
            if (price > Money.Zero) _ledger.Transfer(_outside, new AccountId(load.PaysFrom), price);
            Events.Add(new StorageEvent(load.Owner, why, load.Good, load.Country, price, price - load.Cost));
        }

        private void HandOverFromAbroad()
        {
            if (Trade == null) return;
            foreach (TradeLoad load in Trade.Arrived)
            {
                if (load.Firm != 0) _firms?.Receive(load.Firm, load.Good, load.Amount, load.Cost);
                else if (load.IsExport) SellThere(load, StorageEventKind.SoldAbroad);
                else
                {
                    Add(load.Owner, new AccountId(load.PaysFrom), load.Good, load.Region, load.Amount, load.Cost);
                    Events.Add(new StorageEvent(load.Owner, StorageEventKind.Arrived, load.Good, load.Region, SaleOf(load.Good, load.Region, load.Amount)));
                }
            }
            Trade.Arrived.Clear();
        }

        /// <summary>In a bankruptcy loads to other countries are sold on the way, and those from there join what is in store.</summary>
        private void GiveUpAbroad(ActorId owner)
        {
            if (Trade == null) return;
            for (int i = Trade.Loads.Count - 1; i >= 0; i--)
            {
                TradeLoad load = Trade.Loads[i];
                if (load.Owner != owner || load.Firm != 0) continue;
                Trade.TakeOff(load);
                if (load.IsExport) SellThere(load, StorageEventKind.GivenUpAbroad);
                else Add(owner, new AccountId(load.PaysFrom), load.Good, load.Region, load.Amount, load.Cost);
            }
        }
    }
}
