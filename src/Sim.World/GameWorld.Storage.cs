using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>Goods that people keep and send themselves.</summary>
    public sealed partial class GameWorld
    {
        private StorageOffice? _storage;

        public StorageOffice Storage => _storage ?? throw new InvalidOperationException("This world has no goods.");

        private void OpenStorage() => _storage = new StorageOffice(Goods, _firms, _ledger, OutsideAccount) { OwnHalls = (owner, region) => _estate?.HallRoom(owner, region) ?? 0, Trade = _trade };

        private void SyncStorage(StateSync s)
        {
            bool open = s.Value("open", _storage != null);
            if (open) Storage.Sync(s);
        }

        /// <summary>What a person's stored goods and loads would bring today.</summary>
        public Money GoodsWorth(Person person) => _storage == null ? Money.Zero : _storage.WorthOf(person.Actor);

        private void StepStorage()
        {
            if (_storage == null || Hour != GoodsHour) return;
            _storage.StepDay(Today);
            HandleStorageEvents();
        }

        /// <summary>Tells everyone with a load on a blocked route that it will be late.</summary>
        private void TellAboutDelay(Route route)
        {
            foreach (Shipment load in Goods.Sent)
            {
                if (load.Route != route.Index || !(load.Owner is ActorId owner)) continue;
                Tell(owner, NoticeKind.Urgent, "Your " + Goods.Settings.Goods[load.Good].Name.ToLowerInvariant() + " for the " + Goods.Settings.Regions[Goods.HeadedFor(load)].Name + " will be " + route.Delay + " days late. It should arrive " + load.Arrives.Words + ".", NoticeTopic.Storage);
            }
        }

        /// <summary>Tells everyone with a load from or to a country that its ports hold it up.</summary>
        private void TellAboutPort(int country)
        {
            foreach (TradeLoad load in _trade!.Loads)
            {
                TradeWay way = _trade.Settings.Ways[load.Way];
                if (load.Country != country || way.Trouble.Length == 0) continue;
                Tell(load.Owner, NoticeKind.Urgent, way.Trouble + " in " + _trade.Settings.Countries[country].Called + ". Your " + Goods.Settings.Goods[load.Good].Name.ToLowerInvariant() + " will be " + load.Late + " days late and should arrive " + load.Arrives.Words + ".", NoticeTopic.Storage);
            }
        }

        private void HandleStorageEvents()
        {
            foreach (StorageEvent item in Storage.Events)
            {
                Person person = _life.PersonOf(item.Owner);
                _taxes.FileOf(item.Owner).Year.ShortGains += item.Taxed;
                string region = item.Kind == StorageEventKind.SoldAbroad || item.Kind == StorageEventKind.GivenUpAbroad ? _trade!.Settings.Countries[item.Region].Called : Goods.Settings.Regions[item.Region].Name;
                string good = item.Good < 0 ? "" : Goods.Settings.Goods[item.Good].Name;
                switch (item.Kind)
                {
                    case StorageEventKind.Arrived:
                        Tell(item.Owner, NoticeKind.Info, "Your " + good.ToLowerInvariant() + " arrived in the " + region + ". It would sell for " + item.Amount + " there.", NoticeTopic.Storage);
                        break;
                    case StorageEventKind.SoldAbroad:
                        Tell(item.Owner, NoticeKind.Info, "Your " + good.ToLowerInvariant() + " sold in " + region + " on arrival. " + (item.Taxed >= Money.Zero ? "You made " + item.Taxed : "You lost " + -item.Taxed) + " after all costs.", NoticeTopic.Storage, item.Amount);
                        break;
                    case StorageEventKind.RentPaid:
                        if (item.Amount > Money.Zero) Tell(item.Owner, NoticeKind.Quiet, "Storage in the " + region + " for the past month.", NoticeTopic.Storage, -item.Amount);
                        break;
                    case StorageEventKind.SoldForRent:
                        Tell(item.Owner, NoticeKind.Urgent, "You could not pay for storage in the " + region + ", so your " + good.ToLowerInvariant() + " was sold for " + item.Amount + ".", NoticeTopic.Storage, item.Amount);
                        break;
                    case StorageEventKind.Unpaid:
                        _life.AddBusinessDebt(person, item.Amount, _macro.BaseRate + Fix.Ratio(6, 100), Today);
                        Tell(item.Owner, NoticeKind.Urgent, "You still owe " + item.Amount + " for storage in the " + region + ". It is now a debt, paid off each month.", NoticeTopic.Storage);
                        break;
                }
            }
            Storage.Events.Clear();
        }

        private CommandCode ApplyToStorage(Person person, StorageCommand command, out string message)
        {
            if (_storage == null)
            {
                message = "There are no goods to trade in this game.";
                return CommandCode.NotAvailable;
            }
            GoodsSettings all = Goods.Settings;
            int good = all.Find(command.Good), region = all.FindRegion(command.Region);
            FirmOutcome outcome;
            switch (command)
            {
                case BuyGoods c: outcome = _storage.Buy(person.Actor, person.Cash, good, region, c.Amount, out message); break;
                case SellGoods c: outcome = _storage.Sell(person.Actor, good, region, c.Amount, out message); break;
                case SendGoods c: outcome = _storage.Send(person.Actor, person.Cash, good, region, all.FindRegion(c.To), all.Freight.Find(c.Way), c.Amount, Today, out message); break;
                case BuyAbroad c: outcome = _storage.BuyAbroad(person.Actor, person.Cash, good, _trade?.Settings.Find(c.Country) ?? -1, region, _trade?.Settings.FindWay(c.Way) ?? -1, c.Amount, Today, out message); break;
                case SendAbroad c: outcome = _storage.SendAbroad(person.Actor, person.Cash, good, region, _trade?.Settings.Find(c.Country) ?? -1, _trade?.Settings.FindWay(c.Way) ?? -1, c.Amount, Today, out message); break;
                default:
                    message = "This version of the game does not know that action.";
                    return CommandCode.UnknownCommand;
            }
            HandleStorageEvents();
            AnnounceNotices();
            return CodeOf(outcome);
        }
    }
}
