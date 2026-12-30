using System;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Tax;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Trusts for a person's own money. What is in a family trust is no longer theirs: it is not part of their net worth, lenders
    /// cannot take it, and it passes on without estate tax.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int MostTrusts = 10;

        /// <summary>The least that can be given to a trust, or taken out, at once.</summary>
        public static readonly Money SmallestTrustAmount = Money.FromUnits(100);

        // The trustee keeps a little cash, trades only when something is off by enough, and never more than a part of a normal day's trade.
        private static readonly Fix TrustCash = Fix.Ratio(3, 100), OffBy = Fix.Ratio(3, 100), PartOfTrade = Fix.Ratio(1, 4), RoomForPrice = Fix.Ratio(96, 100);
        private static readonly Money SmallestTrade = Money.FromUnits(200);

        private bool IsTrustAccount(AccountId account)
        {
            foreach (Family family in _families)
            {
                if (family.Trusts.Exists(trust => trust.Cash.Value == account.Value || trust.TaxSavings.Value == account.Value || trust.Brokerage.Value == account.Value)) return true;
            }
            return false;
        }

        /// <summary>Everything in a trust at today's prices, less the tax it owes.</summary>
        public Money TrustWorth(Trust trust)
        {
            Money total = TrustMoney(trust);
            if (_firms != null) foreach (Firm firm in _firms.Firms) if (firm.Trust == trust.Actor.Value) total += _firms.ValueOf(firm);
            return total;
        }

        /// <summary>The same without its businesses: what the trustee can invest or pay out.</summary>
        public Money TrustMoney(Trust trust)
        {
            Money total = _ledger.Get(trust.Cash).Balance + _ledger.Get(trust.TaxSavings).Balance;
            BrokerAccount? account = _broker?.AccountOf(trust.Actor);
            if (account != null) total += Broker.Equity(account);
            return Money.Max(Money.Zero, total - TrustTax(trust));
        }

        private Money TrustTax(Trust trust)
        {
            TaxFile file = _taxes.FileOf(trust.Actor);
            return file.Owed() + Money.Max(Money.Zero, _taxes.OwedSoFar(file, Today)) - file.Refund;
        }

        /// <summary>Why a trust cannot put this amount into its business: what it owes in tax stays with it. Null if it can.</summary>
        private string? WhyTrustKeeps(Person person, Firm firm, Money amount)
        {
            if (firm.Trust <= 0 || FamilyOf(person.Actor).Trusts.Find(item => item.Actor.Value == firm.Trust) is not { } trust) return null;
            Money tax = Money.Max(Money.Zero, TrustTax(trust) - _ledger.Get(trust.TaxSavings).Balance), cash = _ledger.Get(trust.Cash).Balance;
            if (tax == Money.Zero || amount <= cash - tax || amount > cash) return null;
            return trust.Name + " needs " + tax + " of its cash for tax. It can put in up to " + Money.Max(Money.Zero, cash - tax) + ".";
        }

        // ---- The trustee -----------------------------------------------------------------------------------

        private void InvestTrusts(Family family, Person person)
        {
            foreach (Trust trust in family.Trusts)
            {
                BrokerAccount? account = _broker?.AccountOf(trust.Actor);
                Money worth = TrustMoney(trust);
                trust.Promised = Money.Min(trust.Promised, worth);
                Money keep = worth * TrustCash + Money.Max(Money.Zero, TrustTax(trust)) + trust.Promised;
                if (account != null) MoveTrustCash(trust, account, keep);
                if (trust.Promised > Money.Zero) PayOut(trust, person);
                if (account != null) Rebalance(trust, account, worth - trust.Promised, trust.Promised > Money.Zero);
            }
        }

        private void MoveTrustCash(Trust trust, BrokerAccount account, Money keep)
        {
            Money cash = _ledger.Get(trust.Cash).Balance;
            if (cash < keep)
            {
                Money move = Money.Min(keep - cash, Broker.FreeCash(account));
                if (move <= Money.Zero) return;
                _ledger.Transfer(trust.Brokerage, trust.Cash, move);
            }
            else
            {
                if (cash == keep || FamilyRules.FindPlan(trust.Plan)!.Parts.Count == 0) return;
                _ledger.Transfer(trust.Cash, trust.Brokerage, cash - keep);
            }
            Broker.CashMoved(account);
        }

        private void PayOut(Trust trust, Person person)
        {
            Money pay = Money.Min(trust.Promised, _ledger.Get(trust.Cash).Balance);
            if (pay <= Money.Zero) return;
            _ledger.Transfer(trust.Cash, person.Cash, pay);
            trust.Promised -= pay;
            trust.TakenOut += pay;
            TellFamily(person.Actor, NoticeKind.Income, trust.Name + " paid you " + pay + "." + (trust.Promised > Money.Zero ? " The rest follows as the trustee sells." : ""), pay);
        }

        private void Rebalance(Trust trust, BrokerAccount account, Money worth, bool hurry)
        {
            if (account.Orders.Count > 0) return;
            TrustPlan plan = FamilyRules.FindPlan(trust.Plan)!;
            Money smallest = hurry ? SmallestTrade : Money.Max(SmallestTrade, worth * OffBy);
            foreach (TrustPlan any in FamilyRules.TrustPlans)
            {
                foreach (TrustPart part in any.Parts)
                {
                    int listing = FindListing(part.Fund);
                    if (listing < 0 || (any != plan && plan.Parts.Exists(item => item.Fund == part.Fund))) continue;
                    Money target = any == plan ? worth * part.Share : Money.Zero;
                    long held = Broker.SharesOf(account, listing), price = Exchange.Listings[listing].Last;
                    Money now = Broker.ValueOf(listing, held), off = target - now;
                    long most = Math.Max(1, (Fix.FromInt(Math.Min(Exchange.Listings[listing].NormalVolume, 1_000_000_000)) * PartOfTrade).Raw / Fix.Scale);
                    if (target == Money.Zero && held > 0) Broker.Place(account, listing, TradeSide.Sell, TradeType.Market, Math.Min(most, held), 0, false, out _);
                    else if (off < -smallest) Broker.Place(account, listing, TradeSide.Sell, TradeType.Market, Math.Min(most, Math.Min(held, SharesFor(-off, price) + 1)), 0, false, out _);
                    else if (off > smallest)
                    {
                        long shares = Math.Min(most, SharesFor(Money.Min(off, Broker.BuyingPower(account, listing) * RoomForPrice), price));
                        if (shares > 0) Broker.Place(account, listing, TradeSide.Buy, TradeType.Market, shares, 0, false, out _);
                    }
                }
            }
        }

        private static long SharesFor(Money value, long price) => value <= Money.Zero ? 0 : WideMath.MulDiv(value.Cents, Markets.Exchange.Tick, price);

        // ---- What a person can decide ----------------------------------------------------------------------

        private CommandCode MakeTrust(Family family, Person person, out string message)
        {
            if (family.HasLivingTrust) return Deny("You already have a living trust.", out message);
            CommandCode code = CodeOf(_life.BuyForFamily(person, AtToday(FamilyRules.LivingTrustCost), out message));
            if (code != CommandCode.Accepted) return code;
            family.HasLivingTrust = true;
            message = "Your living trust is set up. Your estate goes straight to your heir, without court costs.";
            return CommandCode.Accepted;
        }

        private CommandCode Open(Family family, Person person, OpenTrust command, out string message)
        {
            TrustPlan? plan = FamilyRules.FindPlan(command.Plan);
            string name = command.Name.Trim();
            Money fee = AtToday(FamilyRules.FamilyTrustCost);
            if (plan == null) return Deny("Choose how the trustee invests.", out message);
            if (name.Length == 0 || name.Length > RunRules.LongestName) return Deny("Choose a name of 1 to " + RunRules.LongestName + " letters.", out message, CommandCode.OutOfRange);
            if (family.Trusts.Exists(item => item.Name == name)) return Deny("You already have a trust with that name.", out message);
            if (family.Trusts.Count >= MostTrusts) return Deny("A family can have at most " + MostTrusts + " trusts.", out message);
            if (!MayGive(family, person, command.Amount, fee, out Money tax, out message)) return CommandCode.NotAvailable;
            CommandCode code = CodeOf(_life.BuyForFamily(person, fee, out message));
            if (code != CommandCode.Accepted) return code;
            ActorId actor = _actors.Add(name, Role.Ai);
            var trust = new Trust
            {
                Number = ++family.LastNumber, Name = name, Actor = actor, Cash = _ledger.Open(actor, AccountKind.Cash), TaxSavings = _ledger.Open(actor, AccountKind.TaxSavings), Plan = plan.Id, Generation = family.Generation,
            };
            Tax.TaxFile file = _taxes.Register(actor, trust.Cash, trust.TaxSavings);
            file.SetAside = true;
            _taxes.Move(file, _taxes.FileOf(person.Actor).LocalShare, Today, true);
            if (_broker != null)
            {
                trust.Brokerage = _ledger.Open(actor, AccountKind.Brokerage);
                _broker.Open(actor, trust.Brokerage);
            }
            family.Trusts.Add(trust);
            Pass(family, person, trust, command.Amount, tax);
            message = name + " is set up with " + command.Amount + ".";
            return CommandCode.Accepted;
        }

        /// <summary>What can still be given this year without using up the estate exemption.</summary>
        public Money AllowanceLeft(Family family)
        {
            int count = 0;
            foreach (Relative item in family.Relatives)
            {
                if (!item.IsGone && (item.Tie == FamilyTie.Child || item.Tie == FamilyTie.Grandchild)) count++;
            }
            bool couple = family.Partner?.Tie == FamilyTie.Married;
            Money whole = _taxes.Rules.GiftAllowance * Fix.FromInt(count * (couple ? 2 : 1));
            return Money.Max(Money.Zero, family.GiftYear == Today.Year ? whole - family.Gifts : whole);
        }

        /// <summary>The gift tax on giving this much today.</summary>
        public Money GiftTaxOn(Family family, Money amount) => Money.Max(Money.Zero, amount - AllowanceLeft(family) - ExemptionLeft(family)) * _taxes.Rules.Estate;

        /// <summary>Checks the amount, the tax, and that lenders still get their money.</summary>
        private bool MayGive(Family family, Person person, Money amount, Money fee, out Money tax, out string message)
        {
            tax = Money.Zero;
            message = "";
            Money cash = _ledger.Get(person.Cash).Balance;
            if (family.Children().Count == 0) message = "A family trust needs a child to be for.";
            else if (amount < SmallestTrustAmount) message = "Give at least " + SmallestTrustAmount + ".";
            else if (amount > cash) message = "You have " + cash + " in the bank.";
            else
            {
                tax = GiftTaxOn(family, amount);
                Money total = amount + tax + fee, owed = _life.AllOwed(person, Today);
                if (total > cash) message = "With " + (tax > Money.Zero ? tax + " of gift tax" + (fee > Money.Zero ? " and " + fee + " of costs" : "") : fee + " of costs") + " this comes to " + total + ". You have " + cash + " in the bank.";
                else if (owed > Money.Zero && CanPayWith(person) - total < owed * Fix.FromInt(2)) message = "You owe " + owed + ". Lenders come first: what you keep must be worth at least twice that.";
            }
            return message.Length == 0;
        }

        private void Pass(Family family, Person person, Trust trust, Money amount, Money tax)
        {
            _ledger.Transfer(person.Cash, trust.Cash, amount);
            CountGift(family, person, trust, amount, tax);
        }

        /// <summary>Uses up the yearly amount and the exemption, and pays the gift tax.</summary>
        private void CountGift(Family family, Person person, Trust trust, Money amount, Money tax)
        {
            Money free = Money.Min(amount, AllowanceLeft(family)), exemption = _taxes.Rules.EstateExemption;
            Money used = Money.Min(amount - free, ExemptionLeft(family));
            if (used > Money.Zero && exemption > Money.Zero) family.ExemptionUsed = Fix.Min(Fix.FromInt(2), family.ExemptionUsed + Fix.Ratio(used.Cents, exemption.Cents));
            if (family.GiftYear != Today.Year) family.Gifts = Money.Zero;
            family.GiftYear = Today.Year;
            family.Gifts += amount;
            if (tax > Money.Zero) _ledger.Transfer(person.Cash, GovernmentCash, tax);
            trust.Given += amount;
        }

        private static bool FindTrust(Family family, int number, out Trust trust, out string message)
        {
            Trust? found = family.Trusts.Find(item => item.Number == number);
            trust = found!;
            message = found == null ? "That trust does not exist." : "";
            return found != null;
        }

        private CommandCode Give(Family family, Person person, GiveToTrust command, out string message)
        {
            if (!FindTrust(family, command.Trust, out Trust trust, out message)) return CommandCode.NotAvailable;
            if (trust.Generation != family.Generation) return Deny("This trust was set up by your parents or before them. You can set up your own.", out message);
            if (!MayGive(family, person, command.Amount, Money.Zero, out Money tax, out message)) return CommandCode.NotAvailable;
            Pass(family, person, trust, command.Amount, tax);
            message = "You gave " + command.Amount + " to " + trust.Name + "." + (tax > Money.Zero ? " Gift tax was " + tax + "." : "");
            return CommandCode.Accepted;
        }

        private CommandCode Change(Family family, SetTrust command, out string message)
        {
            if (!FindTrust(family, command.Trust, out Trust trust, out message)) return CommandCode.NotAvailable;
            TrustPlan? plan = FamilyRules.FindPlan(command.Plan);
            if (plan == null) return Deny("Choose how the trustee invests.", out message);
            trust.Plan = plan.Id;
            trust.PaysForChildren = command.PaysForChildren;
            message = "The trustee keeps " + trust.Name + " in " + LowerFirst(plan.Name) + (command.PaysForChildren ? ", and pays what your children cost." : ".");
            return CommandCode.Accepted;
        }

        /// <summary>Whether this person may take money out of a trust: only somebody from a later generation than whoever set it up.</summary>
        public static bool MayTake(Family family, Trust trust) => trust.Generation < family.Generation;

        private CommandCode Take(Family family, Person person, TakeFromTrust command, out string message)
        {
            if (!FindTrust(family, command.Trust, out Trust trust, out message)) return CommandCode.NotAvailable;
            if (!MayTake(family, trust)) return Deny("What you gave to this trust is no longer yours. It is there for your children.", out message);
            if (person.IsMinor) return Deny("You can take money out when you are 18.", out message);
            Money most = TrustMoney(trust) - trust.Promised;
            if (command.Amount < SmallestTrustAmount || command.Amount > most) return Deny("Enter an amount from " + SmallestTrustAmount + " to " + most + ".", out message, CommandCode.OutOfRange);
            trust.Promised += command.Amount;
            message = "The trustee pays you " + command.Amount + ". If something has to be sold first, that can take a few trading days.";
            return CommandCode.Accepted;
        }
    }
}
