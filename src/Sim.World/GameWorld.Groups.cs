using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Businesses that invest. The player decides about all of them, but the money stays with whoever holds a business: the
    /// player, another business or a family trust.
    /// </summary>
    public sealed partial class GameWorld
    {
        /// <summary>The followed business behind an account at the broker, or null.</summary>
        public Firm? FirmBehind(ActorId actor)
        {
            if (_firms == null || _life.IsPerson(actor)) return null;
            foreach (Firm firm in _firms.Firms) if (firm.Actor == actor && firm.Owner != null) return firm;
            return null;
        }

        /// <summary>Who decides about an account: the owner of the business, or the account's own holder.</summary>
        public ActorId DeciderOf(ActorId actor) => FirmBehind(actor)?.Owner ?? FundBehind(actor)?.Owner ?? actor;

        /// <summary>Whoever gets what a business pays out, as the middle of a sentence.</summary>
        public string HolderOf(Firm firm) => firm.Parent != 0 ? (Firms.Find(firm.Parent) ?? JustGone(firm.Parent)).Name : firm.Trust >= 0 ? _actors.NameOf(new ActorId(firm.Trust)) : "you";

        /// <summary>When a business ends, what it owned is sold in the same moment, and both are told together.</summary>
        private Firm JustGone(int number) => Firms.Events.Find(item => item.Firm.Number == number).Firm ?? throw new InvalidOperationException("Business " + number + " owned another one and is gone.");

        private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text.Substring(1);
        private static string LowerYou(string text) => text.StartsWith("You ", StringComparison.Ordinal) || text.StartsWith("Your ", StringComparison.Ordinal) ? LowerFirst(text) : text;

        // ---- Shares ----------------------------------------------------------------------------------------

        private (Money Worth, Money Cost) SharesOf(Firm firm)
        {
            BrokerAccount? account = _broker?.AccountOf(firm.Actor);
            if (account == null) return default;
            Money cost = Broker.Cash(account);
            foreach (Lot lot in account.Lots) cost += lot.Cost;
            return (Broker.Equity(account), cost);
        }

        public long SharesOfGroup(ActorId actor, int listing)
        {
            long total = 0;
            ActorId decider = DeciderOf(actor);
            foreach (BrokerAccount account in Broker.Accounts) if (DeciderOf(account.Actor) == decider) total += Broker.SharesOf(account, listing);
            return total;
        }

        /// <summary>The account that pays for an order: the player's own, or that of one of their businesses, which opens when it is first needed.</summary>
        private bool FindPayer(Person person, int number, bool buys, out BrokerAccount account, out Firm? firm, out string message)
        {
            firm = null;
            if (number == 0) return FindAccount(person, out account, out message);
            account = null!;
            if (number == FundNumber)
            {
                OwnFund? fund = FundOf(person.Actor);
                message = fund == null ? "You do not have a hedge fund." : fund.IsClosing && buys ? fund.Name + " is closing. It cannot buy anything new." : "";
                if (fund != null) account = Broker.AccountOf(fund.Actor)!;
                return message.Length == 0;
            }
            firm = _firms?.Find(number);
            if (firm == null || firm.Owner != person.Actor || _broker == null)
            {
                message = "You do not own that business.";
                return false;
            }
            if (buys && !MayBuyShares(firm, out message)) return false;
            if (firm.Brokerage.Value < 0)
            {
                message = firm.Name + " has no shares yet.";
                if (!buys) return false;
                firm.Brokerage = _ledger.Open(firm.Actor, AccountKind.Brokerage);
                _broker.Open(firm.Actor, firm.Brokerage);
            }
            account = _broker.AccountOf(firm.Actor)!;
            message = "";
            return true;
        }

        public bool MayBuyShares(Firm firm, out string message)
        {
            if (!Firms.MayInvest(firm, 0, out message)) return false;
            for (Firm? above = firm; above != null; above = Firms.ParentOf(above))
            {
                if (!above.IsForSale && LaunchOf(above) == null) continue;
                message = above.Name + " is for sale, and shares do not go along with a business. Take it off the market first.";
                return false;
            }
            return true;
        }

        /// <summary>At least as much as an order can cost. What is left over goes back at once.</summary>
        private Money CostAtMost(int listing, PlaceOrder order)
        {
            if (order.Type == TradeType.Market) return EstimateOrder(listing, order).Value * Fix.Ratio(101, 100) + Money.FromUnits(1);
            long price = Math.Min(Markets.Exchange.HighestPrice, Math.Max(order.Price, Exchange.Listings[listing].Last));
            return order.Shares > long.MaxValue / 2 / price ? Money.FromCents(long.MaxValue / 2) : Markets.Exchange.Cost(price, order.Shares) + Money.FromCents(Markets.Exchange.Cost(price, order.Shares).Cents / 10) + Money.FromUnits(1);
        }

        private void SendToBroker(Firm firm, BrokerAccount account, Money needed)
        {
            Money amount = Money.Min(needed - Broker.FreeCash(account), Firms.CashOf(firm));
            if (amount <= Money.Zero) return;
            _ledger.Transfer(firm.Account, firm.Brokerage, amount);
            Firms.MovedToBroker(firm, amount);
        }

        /// <summary>A business keeps its money at the bank. Only what an order needs stays at the broker.</summary>
        private void BringBack(Firm firm)
        {
            BrokerAccount? account = _broker?.AccountOf(firm.Actor);
            if (account == null) return;

            // Gains must be in the books before the money moves.
            HandleBrokerEventsOf(firm);
            Money free = Broker.FreeCash(account);
            if (free <= Money.Zero) return;
            _ledger.Transfer(firm.Brokerage, firm.Account, free);
            Firms.MovedToBroker(firm, -free);
        }

        private void HandleBrokerEventsOf(Firm firm)
        {
            for (int i = 0; i < Broker.Events.Count;)
            {
                BrokerEvent item = Broker.Events[i];
                if (item.Account.Actor == firm.Actor && IsBooking(item.Kind) && CountForFirm(firm, item)) Broker.Events.RemoveAt(i);
                else i++;
            }
        }

        private static bool IsBooking(BrokerEventKind kind) => kind == BrokerEventKind.ShortTermGain || kind == BrokerEventKind.LongTermGain || kind == BrokerEventKind.Dividend;

        private void BringMoneyBack()
        {
            if (_firms == null) return;
            foreach (Firm firm in _firms.Firms) if (firm.Brokerage.Value >= 0) BringBack(firm);
        }

        /// <summary>Writes what the broker did in the books of the business. False for what is only told.</summary>
        private bool CountForFirm(Firm firm, BrokerEvent item)
        {
            switch (item.Kind)
            {
                case BrokerEventKind.ShortTermGain:
                case BrokerEventKind.LongTermGain:
                    Firms.CountGain(firm, item.Amount);
                    return true;
                case BrokerEventKind.Dividend:
                    Firms.CountDividend(firm, item.Amount, Companies.At(item.Listing) != null);
                    _notices.Add(new Notice(firm.Owner!.Value, NoticeKind.Quiet, NameOf(item.Listing) + " paid " + firm.Name + " " + item.Amount + ".", PaysInterest(item.Listing) ? NoticeTopic.Interest : NoticeTopic.Dividends, item.Amount, item.Listing));
                    return true;
                case BrokerEventKind.OrderFilled:
                case BrokerEventKind.OrderDropped:
                case BrokerEventKind.Repaid:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>Once a day: a business with unpaid bills sells shares for them, and after a month all of them.</summary>
        private void SellForBills()
        {
            if (_firms == null) return;
            foreach (Firm firm in _firms.Firms)
            {
                if (firm.Brokerage.Value < 0 || !_firms.HasShares(firm)) continue;
                bool late = false;
                for (Firm? above = firm; above != null; above = _firms.ParentOf(above))
                    late |= above.Bills > Money.Zero && Today.DayNumber - above.BillsSince.DayNumber >= FirmEngine.DaysUntilAllSold;
                if (late)
                {
                    SellAll(firm);
                    continue;
                }
                BrokerAccount account = Broker.AccountOf(firm.Actor)!;
                if (firm.Bills == Money.Zero || account.State == MarginState.Selling) continue;
                Money needed = firm.Bills + _firms.DailyCosts(firm) * Fix.FromInt(15) - Broker.FreeCash(account);
                SellSome(account, needed);
            }
        }

        /// <summary>Sells the largest positions first until there is about as much as is needed, no faster than the market can take it.</summary>
        private void SellSome(BrokerAccount account, Money needed)
        {
            foreach (PlayerOrder order in account.Orders.ToArray()) Broker.Cancel(account, order.Number);
            while (needed > Money.Zero && Largest(account) is int listing && listing >= 0)
            {
                long held = Broker.SharesOf(account, listing), price = Exchange.Listings[listing].Last;
                long shares = Math.Min(held, Math.Min(SharesFor(needed, price) + 1, Math.Max(1, Exchange.Listings[listing].NormalVolume / 4)));
                if (Broker.Place(account, listing, TradeSide.Sell, TradeType.Market, shares, 0, false, out _) != TradeOutcome.Done) break;
                needed -= Broker.ValueOf(listing, shares);
                if (shares < held) break;
            }
        }

        private int Largest(BrokerAccount account)
        {
            int best = -1;
            Money most = Money.Zero;
            foreach (Lot lot in account.Lots)
            {
                Money value = account.Orders.Exists(order => order.Listing == lot.Listing) ? Money.Zero : Broker.ValueOf(lot.Listing, Broker.SharesOf(account, lot.Listing));
                if (value <= most) continue;
                most = value;
                best = lot.Listing;
            }
            return best;
        }

        /// <summary>Starts to sell everything that a business and those below it hold.</summary>
        private void SellShares(Firm firm)
        {
            if (Firms.HasShares(firm)) SellAll(firm);
            foreach (Firm other in Firms.OwnedBy(firm)) SellShares(other);
        }

        private void SellAll(Firm firm)
        {
            BrokerAccount account = Broker.AccountOf(firm.Actor)!;
            if (!account.ClosesAll)
            {
                DropOffers(firm.Actor);
                Broker.CloseEverything(account);
            }
            BringBack(firm);
        }

        // ---- Holders ---------------------------------------------------------------------------------------

        private bool FindParent(Person person, int number, out Firm? parent, out string message)
        {
            parent = number == 0 ? null : Firms.Find(number);
            message = number == 0 || (parent != null && parent.Owner == person.Actor) ? "" : "You do not own that business.";
            if (message.Length == 0 && parent != null && LaunchOf(Firms.TopOf(parent)) != null) message = Firms.TopOf(parent).Name + " is about to join the stock market. It cannot buy businesses now.";
            return message.Length == 0;
        }

        /// <summary>Why nobody could stand behind a loan of this business, or null.</summary>
        public string? WhyNoPromise(Person person, Firm firm, Money amount)
        {
            if (firm.Trust >= 0) return "This business belongs to a trust. You cannot stand behind its loans yourself.";
            if (Firms.ParentOf(firm) is Firm parent)
                return parent.Bills > Money.Zero || Firms.ValueOf(parent) - Firms.ValueOf(firm) < amount ? parent.Name + " is not worth enough without " + firm.Name + " to stand behind this loan." : null;
            return CanGuarantee(person) ? null : "Your credit score is too low for your promise to count.";
        }

        private FirmOutcome Refuse(string why, out string message)
        {
            message = why;
            return FirmOutcome.NotAvailable;
        }

        private string? WhyNotMove(Firm firm) => LaunchOf(firm) != null ? firm.Name + " is about to join the stock market."
            : firm.Guaranteed ? Capital(HolderOf(firm)) + (firm.IsHeldDirectly ? " promised" : " has promised") + " to pay the loan of " + firm.Name + " if it cannot. Pay the loan back first." : null;

        /// <summary>What stops a business from being handed one step up, or null.</summary>
        public string? WhyNotUp(Person person, Firm firm)
        {
            if (WhyNotMove(firm) is string why) return why;
            if (Firms.ParentOf(firm) is Firm parent) return parent.Bills > Money.Zero || parent.Emergency > Money.Zero ? parent.Name + " has bills or a loan from the Central Bank to pay first." : null;
            if (firm.Trust < 0) return "It is yours already.";
            Family family = FamilyOf(person.Actor);
            return !MayTake(family, family.Trusts.Find(item => item.Actor.Value == firm.Trust)!) ? "What you gave to this trust is no longer yours. It is there for your children." : person.IsMinor ? "You can take it out when you are 18." : null;
        }

        /// <summary>What stops a business from being put under another one of the same person, or null.</summary>
        public string? WhyNotUnder(Firm firm, Firm parent)
        {
            if (WhyNotMove(firm) is string why) return why;
            if (firm.Parent != 0) return firm.Name + " belongs to " + HolderOf(firm) + ". Take it out of there first.";
            Firm top = Firms.TopOf(parent);
            if (LaunchOf(top) != null) return top.Name + " is about to join the stock market. It cannot take in businesses now.";
            if (top.Trust != firm.Trust) return firm.Trust >= 0 ? "It belongs to a trust, and " + parent.Name + " does not." : parent.Name + " belongs to a trust. Give this business to the trust first.";
            return Firms.MayPutUnder(firm, parent, out string message) ? null : message;
        }

        private FirmOutcome Move(Person person, Firm firm, int to, out string message)
        {
            if (to < 0) return GiveToTrust(person, firm, -to, out message);
            if (to > 0)
            {
                if (!FindParent(person, to, out Firm? parent, out message)) return FirmOutcome.NotAvailable;
                return WhyNotUnder(firm, parent!) is string no ? Refuse(no, out message) : Firms.PutUnder(firm, parent!, out message);
            }
            if (WhyNotUp(person, firm) is string why) return Refuse(why, out message);
            if (firm.Parent != 0) return Firms.HandUp(firm, Today, out message);
            FamilyOf(person.Actor).Trusts.Find(item => item.Actor.Value == firm.Trust)!.TakenOut += Firms.ValueOf(firm);
            Firms.GiveTo(firm, person.Cash, -1);
            message = firm.Name + " is now yours.";
            return FirmOutcome.Done;
        }

        private FirmOutcome GiveToTrust(Person person, Firm firm, int number, out string message)
        {
            if (!HasFamilies) return Refuse("That trust does not exist.", out message);
            Family family = FamilyOf(person.Actor);
            if (!FindTrust(family, number, out Trust trust, out message)) return FirmOutcome.NotAvailable;
            string? why = WhyNotGive(family, person, firm, trust);
            if (why != null) return Refuse(why, out message);
            Money worth = Firms.ValueOf(firm), tax = GiftTaxOn(family, worth);
            CountGift(family, person, trust, worth, tax);
            Firms.GiveTo(firm, trust.Cash, trust.Actor.Value);
            message = firm.Name + " now belongs to " + trust.Name + "." + (tax > Money.Zero ? " Gift tax was " + tax + "." : "") + " You still run it, and its payouts go to the trust.";
            return FirmOutcome.Done;
        }

        /// <summary>What stops a person from giving a business to a trust, or null.</summary>
        public string? WhyNotGive(Family family, Person person, Firm firm, Trust trust)
        {
            if (WhyNotMove(firm) is string why) return why;
            if (firm.Parent != 0) return firm.Name + " belongs to " + HolderOf(firm) + ". Take it out of there first.";
            if (firm.Trust >= 0) return "It is in a trust already.";
            if (trust.Generation != family.Generation) return "This trust was set up by your parents or before them. You can set up your own.";
            if (family.Children().Count == 0) return "A family trust needs a child to be for.";
            Money worth = Firms.ValueOf(firm), tax = GiftTaxOn(family, worth), cash = _ledger.Get(person.Cash).Balance, owed = _life.AllOwed(person, Today);
            if (worth < SmallestTrustAmount) return "It is worth too little to give away.";
            if (tax > cash) return "The gift tax would be " + tax + ". You have " + cash + " in the bank.";
            return owed > Money.Zero && CanPayWith(person) - Firms.QuickPrice(firm) - tax < owed * Fix.FromInt(2) ? "You owe " + owed + ". Lenders come first: what you keep must be worth at least twice that." : null;
        }
    }
}
