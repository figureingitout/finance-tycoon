using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Ledger;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Tycoon.Tests")]

namespace Tycoon.Sim.Firms
{
    /// <summary>One good that a person keeps in one region.</summary>
    public sealed class KeptGood
    {
        public int Good { get; internal set; }

        /// <summary>Thousandths of a unit.</summary>
        public long Amount { get; internal set; }

        /// <summary>What it has cost, with trips and rent.</summary>
        public Money Cost { get; internal set; }

        internal static KeptGood Sync(StateSync s, KeptGood item)
        {
            item ??= new KeptGood();
            item.Good = s.Value("good", item.Good);
            item.Amount = s.Value("amount", item.Amount);
            item.Cost = s.Value("cost", item.Cost);
            return item;
        }
    }

    /// <summary>The rented room of one person in one region.</summary>
    public sealed class StorageRoom
    {
        public ActorId Owner { get; internal set; }
        public AccountId Account { get; internal set; }
        public int Region { get; internal set; }
        public List<KeptGood> Goods { get; } = new List<KeptGood>();

        /// <summary>Rent since the first of the month. It is paid on the next first.</summary>
        public Money Rent { get; internal set; }

        internal static StorageRoom Sync(StateSync s, StorageRoom room)
        {
            room ??= new StorageRoom();
            room.Owner = new ActorId(s.Value("owner", room.Owner.Value));
            room.Account = new AccountId(s.Value("account", room.Account.Value));
            room.Region = s.Value("region", room.Region);
            s.List("goods", room.Goods, KeptGood.Sync);
            room.Rent = s.Value("rent", room.Rent);
            return room;
        }
    }

    public enum StorageEventKind
    {
        /// <summary>A sale that only matters for tax.</summary>
        Sold = 1,

        /// <summary>A load reached its region.</summary>
        Arrived = 2,
        RentPaid = 3,

        /// <summary>Goods were sold to pay the rent.</summary>
        SoldForRent = 4,

        /// <summary>Rent that nothing was left to pay with.</summary>
        Unpaid = 5,

        /// <summary>A load reached another country and was sold there. The region is the country.</summary>
        SoldAbroad = 6,

        /// <summary>Sold on the way to another country in a bankruptcy. The region is the country.</summary>
        GivenUpAbroad = 7,
    }

    /// <summary>Something that the owner of stored goods needs to hear about or pay tax on.</summary>
    public readonly struct StorageEvent
    {
        public readonly ActorId Owner;
        public readonly StorageEventKind Kind;
        public readonly int Good;
        public readonly int Region;
        public readonly Money Amount;

        /// <summary>The gain, or a loss below zero.</summary>
        public readonly Money Taxed;

        public StorageEvent(ActorId owner, StorageEventKind kind, int good, int region, Money amount, Money taxed = default)
        {
            Owner = owner;
            Kind = kind;
            Good = good;
            Region = region;
            Amount = amount;
            Taxed = taxed;
        }
    }

    /// <summary>
    /// Goods that people buy to keep. Rent goes by weight and day, some goods spoil, and dealers take a fee when
    /// goods are bought and sold.
    /// </summary>
    public sealed partial class StorageOffice
    {
        public static readonly Fix DealersFee = Fix.Ratio(25, 1_000);
        private readonly GoodsEngine _goods;
        private readonly FirmEngine? _firms;
        private readonly LedgerBook _ledger;
        private readonly AccountId _outside;
        private readonly List<StorageRoom> _rooms = new List<StorageRoom>();

        public StorageOffice(GoodsEngine goods, FirmEngine? firms, LedgerBook ledger, AccountId outside)
        {
            _goods = goods;
            _firms = firms;
            _ledger = ledger;
            _outside = outside;
        }

        /// <summary>Kilograms that fit in a person's own halls in a region.</summary>
        public Func<ActorId, int, long> OwnHalls { get; set; } = (owner, region) => 0;

        /// <summary>Kilograms that lie in rented room, because the owner's own halls are full.</summary>
        public long RentedKilograms(StorageRoom room) => Math.Max(0, Kilograms(room) - OwnHalls(room.Owner, room.Region));

        public IReadOnlyList<StorageRoom> Rooms => _rooms;
        public List<StorageEvent> Events { get; } = new List<StorageEvent>();

        public StorageRoom? RoomOf(ActorId owner, int region) => _rooms.Find(room => room.Owner == owner && room.Region == region);

        public long Kilograms(StorageRoom room)
        {
            long total = 0;
            foreach (KeptGood item in room.Goods) total += _goods.Kilograms(item.Good, item.Amount);
            return total;
        }

        /// <summary>Kilograms that still fit in a region, after what everyone keeps there.</summary>
        public long FreeKilograms(int region)
        {
            long free = _goods.StorageRoom * 1_000;
            foreach (StorageRoom room in _rooms) free -= room.Region == region ? RentedKilograms(room) : 0;
            return Math.Max(0, free);
        }

        /// <summary>What buying this much would cost, with the dealer's fee.</summary>
        public Money CostOf(int good, int region, long amount) => _goods.CostOf(good, region, amount) * (Fix.One + DealersFee);

        /// <summary>What selling this much would bring, after the dealer's fee.</summary>
        public Money SaleOf(int good, int region, long amount) => _goods.SaleOf(good, region, amount) * (Fix.One - DealersFee);

        /// <summary>The most that someone could buy in one region today.</summary>
        public long MostToBuy(ActorId owner, int good, int region)
        {
            Good item = _goods.Goods[good];
            if (item.Settings.Moves != GoodMoves.Loads) return 0;
            return Math.Max(0, Math.Min(RoomFor(owner, good, region), Math.Min(item.Markets[region].Stock / 2, _goods.LeftToBuy(good, region))));
        }

        /// <summary>How much more of a good somebody can store in a region: rented room and what is left in halls of their own.</summary>
        private long RoomFor(ActorId owner, int good, int region)
        {
            StorageRoom? room = RoomOf(owner, region);
            long ownRoom = Math.Max(0, OwnHalls(owner, region) - (room == null ? 0 : Kilograms(room)));
            return WideMath.MulDiv(FreeKilograms(region) + ownRoom, Fix.Scale, _goods.Goods[good].Settings.Weight.Raw);
        }

        /// <summary>What one person's stored goods and loads would bring today.</summary>
        public Money WorthOf(ActorId owner)
        {
            Money total = Money.Zero;
            foreach (StorageRoom room in _rooms)
            {
                if (room.Owner != owner) continue;
                foreach (KeptGood item in room.Goods) total += SaleOf(item.Good, room.Region, item.Amount);
                total -= room.Rent;
            }
            foreach (Shipment load in _goods.Sent)
            {
                if (load.Owner == owner && load.Firm == 0) total += SaleOf(load.Good, _goods.HeadedFor(load), load.Amount);
            }
            return total + WorthAbroad(owner);
        }

        // ---- What a person can do --------------------------------------------------------------------------

        public FirmOutcome Buy(ActorId owner, AccountId account, int good, int region, long amount, out string message)
        {
            if (!Known(good, region, amount, out message)) return FirmOutcome.OutOfRange;
            GoodSettings item = _goods.Settings.Goods[good];
            if (item.Moves != GoodMoves.Loads)
            {
                message = item.Name + " cannot be kept.";
                return FirmOutcome.NotAvailable;
            }
            long most = MostToBuy(owner, good, region);
            if (amount > most)
            {
                message = most == 0 ? "Sellers and halls in the " + _goods.Settings.Regions[region].Name + " can do no more today." : "Sellers and halls in the " + _goods.Settings.Regions[region].Name + " can do at most " + Units(good, most) + " today.";
                return FirmOutcome.OutOfRange;
            }
            Money cost = CostOf(good, region, amount), cash = _ledger.Get(account).Balance;
            if (cost > cash)
            {
                message = "Needs " + (cost - cash) + " more.";
                return FirmOutcome.NotEnoughMoney;
            }
            _ledger.Transfer(account, _outside, cost);
            _goods.TakeToKeep(good, region, amount);
            Add(owner, account, good, region, amount, cost);
            message = "Bought " + FreightWords.Of(Units(good, amount), item.Name.ToLowerInvariant()) + " for " + cost + ". It is stored in the " + _goods.Settings.Regions[region].Name + ".";
            return FirmOutcome.Done;
        }

        public FirmOutcome Sell(ActorId owner, int good, int region, long amount, out string message)
        {
            if (!Known(good, region, amount, out message)) return FirmOutcome.OutOfRange;
            StorageRoom? room = RoomOf(owner, region);
            KeptGood? item = room?.Goods.Find(kept => kept.Good == good);
            if (room == null || item == null || amount > item.Amount)
            {
                message = "You do not have that much there.";
                return FirmOutcome.OutOfRange;
            }
            long most = _goods.LeftToSell(good, region);
            if (amount > most)
            {
                message = most == 0 ? "Buyers there have had enough for today." : "Buyers there take at most " + Units(good, most) + " more today.";
                return FirmOutcome.OutOfRange;
            }
            Money cost = CostPart(item, amount), price = SaleOf(good, region, amount), gain = price - cost;
            SellPart(room, item, amount, StorageEventKind.Sold);
            Tidy();
            message = "Sold " + Units(good, amount) + " for " + price + ". " + (gain >= Money.Zero ? "You made " + gain + "." : "You lost " + -gain + ".");
            return FirmOutcome.Done;
        }

        /// <param name="way">The place of the way in the era's list.</param>
        public FirmOutcome Send(ActorId owner, AccountId account, int good, int from, int to, int way, long amount, GameDate today, out string message)
        {
            if (!Known(good, from, amount, out message)) return FirmOutcome.OutOfRange;
            KeptGood? item = RoomOf(owner, from)?.Goods.Find(kept => kept.Good == good);
            if (item == null || amount > item.Amount)
            {
                message = "You do not have that much there.";
                return FirmOutcome.OutOfRange;
            }
            Route? route = _goods.FindRoute(way, from, to);
            if (route == null)
            {
                message = "There is no such route.";
                return FirmOutcome.NotAvailable;
            }
            if (!_goods.Fits(route, good, amount))
            {
                message = "That is more than the route can still take today. Send less, or go another way.";
                return FirmOutcome.OutOfRange;
            }
            Money price = _goods.CostToSend(good, route, amount), cash = _ledger.Get(account).Balance;
            if (price > cash)
            {
                message = "Needs " + (price - cash) + " more.";
                return FirmOutcome.NotEnoughMoney;
            }
            _ledger.Transfer(account, _outside, price);
            Money cost = CostPart(item, amount);
            item.Cost -= cost;
            item.Amount -= amount;
            Shipment load = _goods.Send(good, route, from, amount, owner, account.Value, 0, _firms?.Book(owner, way, from, to, price) ?? 0, cost + price, today);
            Tidy();
            message = "On its way to the " + _goods.Settings.Regions[to].Name + " for " + price + ". Arrives " + load.Arrives.Words + ".";
            return FirmOutcome.Done;
        }

        /// <summary>In a bankruptcy everything goes at once.</summary>
        public void SellEverything(ActorId owner)
        {
            GiveUpAbroad(owner);
            for (int i = _goods.Sent.Count - 1; i >= 0; i--)
            {
                Shipment load = _goods.Sent[i];
                if (load.Owner != owner || load.Firm != 0) continue;
                _goods.TakeOff(load);
                StorageRoom? there = RoomOf(owner, _goods.HeadedFor(load)) ?? _rooms.Find(room => room.Owner == owner);
                AccountId account = there == null ? new AccountId(load.PaysFrom) : there.Account;
                Add(owner, account, load.Good, _goods.HeadedFor(load), load.Amount, load.Cost);
            }
            foreach (StorageRoom room in _rooms)
            {
                if (room.Owner != owner) continue;
                for (int i = room.Goods.Count - 1; i >= 0; i--) SellPart(room, room.Goods[i], room.Goods[i].Amount, StorageEventKind.Sold);
                PayRent(room);
            }
            Tidy();
        }

        // ---- Every day -------------------------------------------------------------------------------------

        public void StepDay(GameDate today)
        {
            foreach (Shipment load in _goods.Arrived)
            {
                if (load.Firm != 0)
                {
                    _firms?.Receive(load.Firm, load.Good, load.Amount, load.Cost);
                    continue;
                }
                int region = _goods.HeadedFor(load);
                Add(load.Owner!.Value, new AccountId(load.PaysFrom), load.Good, region, load.Amount, load.Cost);
                Events.Add(new StorageEvent(load.Owner.Value, StorageEventKind.Arrived, load.Good, region, SaleOf(load.Good, region, load.Amount)));
            }
            _goods.Arrived.Clear();
            HandOverFromAbroad();
            foreach (StorageRoom room in _rooms)
            {
                if (today.Day == 1)
                {
                    PayRent(room);
                    foreach (KeptGood item in room.Goods)
                    {
                        long lost = WideMath.MulDiv(item.Amount, (_goods.Settings.Goods[item.Good].Spoils * Fix.Ratio(1, 12)).Raw, Fix.Scale);
                        _goods.Spoil(item.Good, lost);
                        item.Amount -= lost;
                    }
                }
                room.Rent += RentPerDay(room.Region, RentedKilograms(room));
            }
            Tidy();
        }

        public Money RentPerDay(int region, long kilograms) => Money.FromCents(WideMath.MulDiv(kilograms, (_goods.StoragePrice(region) * Fix.FromInt(100)).Cents, 100_000));

        private void PayRent(StorageRoom room)
        {
            if (room.Rent <= Money.Zero) return;
            Money rent = room.Rent, cash = _ledger.Get(room.Account).Balance;
            if (cash < rent)
            {
                // The hall sells what it holds until the rent is covered, dearest first.
                while (cash < rent && room.Goods.Count > 0)
                {
                    int most = 0;
                    for (int i = 1; i < room.Goods.Count; i++)
                    {
                        if (SaleOf(room.Goods[i].Good, room.Region, room.Goods[i].Amount) > SaleOf(room.Goods[most].Good, room.Region, room.Goods[most].Amount)) most = i;
                    }
                    SellPart(room, room.Goods[most], room.Goods[most].Amount, StorageEventKind.SoldForRent);
                    cash = _ledger.Get(room.Account).Balance;
                }
            }
            Money paid = Money.Min(rent, cash);
            if (paid > Money.Zero) _ledger.Transfer(room.Account, _outside, paid);
            room.Rent = Money.Zero;
            long all = Kilograms(room);
            Money spread = Money.Zero;
            if (all > 0)
            {
                foreach (KeptGood item in room.Goods)
                {
                    Money part = Money.FromCents(WideMath.MulDiv(rent.Cents, _goods.Kilograms(item.Good, item.Amount), all));
                    item.Cost += part;
                    spread += part;
                }
            }

            // Rent for goods that are already gone is a loss of its own.
            Events.Add(new StorageEvent(room.Owner, StorageEventKind.RentPaid, -1, room.Region, paid, spread - rent));
            if (paid < rent) Events.Add(new StorageEvent(room.Owner, StorageEventKind.Unpaid, -1, room.Region, rent - paid));
        }

        // ---- Small steps -----------------------------------------------------------------------------------

        private bool Known(int good, int region, long amount, out string message)
        {
            message = "Enter an amount above zero.";
            if (good >= 0 && good < _goods.Goods.Count && region >= 0 && region < _goods.Settings.Regions.Count) return amount > 0;
            message = "Choose a good and a region from the lists.";
            return false;
        }

        private void Add(ActorId owner, AccountId account, int good, int region, long amount, Money cost)
        {
            StorageRoom? room = RoomOf(owner, region);
            if (room == null)
            {
                room = new StorageRoom { Owner = owner, Account = account, Region = region };
                _rooms.Add(room);
            }
            KeptGood? item = room.Goods.Find(kept => kept.Good == good);
            if (item == null)
            {
                item = new KeptGood { Good = good };
                room.Goods.Add(item);
            }
            item.Amount += amount;
            item.Cost += cost;
        }

        public static Money CostPart(KeptGood item, long amount) => amount >= item.Amount ? item.Cost : Money.FromCents(WideMath.MulDiv(item.Cost.Cents, amount, item.Amount));

        private void SellPart(StorageRoom room, KeptGood item, long amount, StorageEventKind why)
        {
            Money cost = CostPart(item, amount), price = SaleOf(item.Good, room.Region, amount);
            _goods.GiveBack(item.Good, room.Region, amount);
            item.Amount -= amount;
            item.Cost -= cost;
            if (item.Amount == 0) room.Goods.Remove(item);
            if (price > Money.Zero) _ledger.Transfer(_outside, room.Account, price);
            Events.Add(new StorageEvent(room.Owner, why, item.Good, room.Region, price, price - cost));
        }

        /// <summary>Empty shelves disappear, and rooms once their rent is paid.</summary>
        private void Tidy()
        {
            foreach (StorageRoom room in _rooms) room.Goods.RemoveAll(item => item.Amount == 0);
            _rooms.RemoveAll(room => room.Goods.Count == 0 && room.Rent == Money.Zero);
        }

        private string Units(int good, long amount) => FreightWords.Units(_goods.Settings.Goods[good], amount);

        public void Sync(StateSync s) => s.List("rooms", _rooms, StorageRoom.Sync);
    }

    /// <summary>Amounts in words.</summary>
    public static class FreightWords
    {
        /// <summary>Such as "1,240 tons" or "3.5 barrels".</summary>
        public static string Units(GoodSettings good, long amount)
        {
            string number = amount >= 100_000 || amount % 1_000 == 0 ? (amount / 1_000).ToString("#,##0", System.Globalization.CultureInfo.InvariantCulture)
                : (amount / 1_000m).ToString("#,##0.###", System.Globalization.CultureInfo.InvariantCulture);
            return number + " " + (amount == 1_000 ? good.Unit : Many(good.Unit));
        }

        /// <summary>Such as "40 tons of grain", but "40 motors" for motors.</summary>
        public static string Of(string units, string name) => units.EndsWith(" " + name, StringComparison.Ordinal) ? units : units + " of " + name;

        public static string Many(string unit)
        {
            if (unit.StartsWith("square ", StringComparison.Ordinal) || unit.StartsWith("cubic ", StringComparison.Ordinal)) return unit + "s";
            if (unit == "thousand" || unit == "million BTU" || unit.EndsWith("feet", StringComparison.Ordinal)) return unit;
            return unit == "box" ? "boxes" : unit + "s";
        }
    }
}
