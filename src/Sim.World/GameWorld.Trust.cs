using System;
using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// What people remember about the way somebody does business, and what it changes. Being rich or successful never
    /// counts against anybody. Only what a person did to others counts, and it fades with the years.
    /// </summary>
    public sealed partial class GameWorld
    {
        public const int DeedsKept = 80;
        private const int ScaleTop = 100;

        /// <summary>A month later people remember this much of what they thought.</summary>
        private static readonly Fix StillThought = Fix.Ratio(98, 100);
        private static readonly Fix FullTrust = Fix.FromInt(ScaleTop);

        // What trust is worth at most. Distrust costs about as much.
        private static readonly Fix SellersMost = Fix.Ratio(2, 100), BusinessMost = Fix.Ratio(3, 100);
        private static readonly Fix BuildersLess = Fix.Ratio(4, 100), BuildersMore = Fix.Ratio(5, 100);
        private static readonly Fix MoraleMost = Fix.Ratio(5, 100), EmptyMost = Fix.Ratio(15, 100), TownMost = Fix.FromInt(15);

        /// <summary>An owner calls somebody they trust this much before anybody else hears that a building is for sale.</summary>
        public const int TrustedFrom = 40;
        private static readonly Fix CallChance = Fix.Ratio(22, 100);

        private readonly struct DeedRule
        {
            public readonly TrustGroup Group;
            public readonly int Points;

            /// <summary>Another one counts only after this many days, so nobody can collect trust by repeating a small thing.</summary>
            public readonly int Days;

            public DeedRule(TrustGroup group, int points, int days)
            {
                Group = group;
                Points = points;
                Days = days;
            }
        }

        /// <summary>In the order of <see cref="DeedKind"/>. The points for a gift follow from its size.</summary>
        private static readonly DeedRule[] DeedRules =
        {
            new DeedRule(TrustGroup.Sellers, 6, 14), new DeedRule(TrustGroup.Sellers, 3, 14), new DeedRule(TrustGroup.Sellers, -6, 7),
            new DeedRule(TrustGroup.Builders, 8, 14), new DeedRule(TrustGroup.Builders, -10, 14), new DeedRule(TrustGroup.Builders, -35, 0),
            new DeedRule(TrustGroup.Staff, 5, 60), new DeedRule(TrustGroup.Staff, -6, 60), new DeedRule(TrustGroup.Staff, 5, 30), new DeedRule(TrustGroup.Staff, -15, 14), new DeedRule(TrustGroup.Staff, -8, 14), new DeedRule(TrustGroup.Staff, -14, 0),
            new DeedRule(TrustGroup.Tenants, 3, 28), new DeedRule(TrustGroup.Tenants, 7, 30), new DeedRule(TrustGroup.Tenants, -7, 28), new DeedRule(TrustGroup.Tenants, -6, 28),
            new DeedRule(TrustGroup.Town, 0, 0), new DeedRule(TrustGroup.Town, 3, 0), new DeedRule(TrustGroup.Town, -25, 0), new DeedRule(TrustGroup.Town, -30, 0),
        };

        private static readonly Fix WellKept = Fix.Ratio(75, 100), RunDown = Fix.Ratio(50, 100), TooDear = Fix.Ratio(130, 100);
        /// <summary>Owners are insulted by an offer below this part of what they ask.</summary>
        public static readonly Fix FairOffer = Fix.Ratio(80, 100);
        private static readonly Fix GoodPay = Fix.Ratio(105, 100), BadPay = Fix.Ratio(85, 100), TheAsk = Fix.Ratio(995, 1_000);

        /// <summary>What others think of a person, and what that person gave. Made when it is first needed.</summary>
        public GoodName NameOf(Person person)
        {
            foreach (GoodName name in _goodNames) if (name.Actor == person.Actor) return name;
            var made = new GoodName { Actor = person.Actor };
            _goodNames.Add(made);
            return made;
        }

        /// <summary>The same, or null if nobody knows the person yet. It only reads.</summary>
        public GoodName? FindName(ActorId actor) => _goodNames.Find(name => name.Actor == actor);

        /// <summary>From -100 to 100. It only reads, so asking changes nothing.</summary>
        public Fix TrustOf(ActorId actor, TrustGroup group)
        {
            foreach (GoodName name in _goodNames) if (name.Actor == actor) return name.Trust[(int)group];
            return Fix.Zero;
        }

        private Fix Trusted(ActorId actor, TrustGroup group) => TrustOf(actor, group) / FullTrust;

        // ---- What it changes -------------------------------------------------------------------------------

        /// <summary>How much further down than for a stranger an owner goes with the price of a building, or below zero how much less.</summary>
        public Fix SellersGive(Person person) => Trusted(person.Actor, TrustGroup.Sellers) * SellersMost;
        public Fix BusinessOwnersGive(Person person) => Trusted(person.Actor, TrustGroup.Sellers) * BusinessMost;

        /// <summary>What outside builders ask this client, compared with others.</summary>
        public Fix BuildersAsk(ActorId client)
        {
            Fix trust = Trusted(client, TrustGroup.Builders);
            if (trust >= Fix.Zero) return Fix.One - trust * BuildersLess;
            return Fix.One - trust * BuildersMore;
        }

        /// <summary>What it adds to how content the staff of this owner's businesses are.</summary>
        public Fix StaffFeels(ActorId owner) => Trusted(owner, TrustGroup.Staff) * MoraleMost;

        /// <summary>How much of a building of this landlord stands empty in the long run, compared with others.</summary>
        public Fix TenantsStay(ActorId owner) => Fix.One - Trusted(owner, TrustGroup.Tenants) * EmptyMost;

        /// <summary>What the town adds to a person's reputation in the long run, in points.</summary>
        public Fix TownAdds(Person person) => Trusted(person.Actor, TrustGroup.Town) * TownMost;

        /// <summary>A name on a wall lifts what the town thinks up to its level within a year, and keeps it there.</summary>
        private static void HoldUp(GoodName name, Fix level)
        {
            Fix now = name.Trust[(int)TrustGroup.Town], top = Fix.Min(FullTrust, level);
            if (now < top) name.Trust[(int)TrustGroup.Town] = Fix.Min(top, now + top / Fix.FromInt(12));
        }

        /// <summary>In the long run the town never thinks less of somebody than this while their name stands on its walls.</summary>
        public Fix NamesHold(Person person)
        {
            Fix level = Fix.Zero;
            foreach (NamedGift gift in _gifts) if (gift.Giver == person.Actor && gift.IsOpen) level = LifeEngine.Grow(level, Fix.FromInt(KindOf(gift).Lasting));
            return level;
        }

        // ---- What people remember --------------------------------------------------------------------------

        private void Remember(ActorId actor, DeedKind kind, string text)
        {
            if (HasGiving && _life.IsPerson(actor)) Remember(_life.PersonOf(actor), kind, text);
        }

        private void Remember(Person person, DeedKind kind, string text)
        {
            if (!HasGiving) return;
            DeedRule rule = DeedRules[(int)kind];
            GoodName name = NameOf(person);
            GameDate last = name.Last[(int)kind];
            if (rule.Days > 0 && last != default && Today.DayNumber - last.DayNumber < rule.Days) return;
            name.Last[(int)kind] = Today;
            Think(name, kind, rule.Group, Fix.FromInt(rule.Points), text);
        }

        /// <summary>The further away from zero, the less one more thing changes. A wrong always weighs in full on somebody who was trusted.</summary>
        private void Think(GoodName name, DeedKind kind, TrustGroup group, Fix points, string text)
        {
            Fix before = name.Trust[(int)group], room = Fix.One;
            if (points > Fix.Zero && before > Fix.Zero) room = (FullTrust - before) / FullTrust;
            else if (points < Fix.Zero && before < Fix.Zero) room = (FullTrust + before) / FullTrust;
            Fix after = Fix.Clamp(before + points * room, -FullTrust, FullTrust);
            name.Trust[(int)group] = after;
            name.Deeds.Add(new Deed { Kind = kind, Group = group, Date = Today, Text = text, Change = after - before });
            if (name.Deeds.Count > DeedsKept) name.Deeds.RemoveAt(0);
        }

        /// <summary>The size of a gift compared with everything its giver has.</summary>
        private Fix ShareOfWorth(Person person, Money amount)
        {
            Money worth = NetWorthOf(person);
            return worth <= amount ? Fix.One : Fix.Ratio(amount.Cents, worth.Cents);
        }

        /// <summary>People look at how much it is, and at how much it is for whoever gives it.</summary>
        private void CountGift(Person person, Money amount, Fix share, string text)
        {
            GoodName name = NameOf(person);
            if (name.Since == default || Today.DayNumber - name.Since.DayNumber >= 30)
            {
                name.Since = Today;
                name.Lately = Money.Zero;
            }
            Fix before = PointsFor(name.Lately);
            name.Lately += amount;
            Fix points = PointsFor(name.Lately) - before + Fix.Min(Fix.FromInt(12), share * Fix.FromInt(60));
            if (points > Fix.Zero) Think(name, DeedKind.Gave, TrustGroup.Town, points, text);
        }

        /// <summary>Two points for every further zero: 2 for $1,000, 8 for a million and 14 for a billion, in the money of the first year.</summary>
        private Fix PointsFor(Money amount)
        {
            Money then = amount * (Fix.One / _macro.PriceLevel);
            if (then <= Money.FromUnits(100)) return Fix.Zero;
            return Logarithm(then.Cents / 10_000) * Fix.Ratio(868_589, 1_000_000);
        }

        /// <summary>The natural logarithm of a whole number of any size.</summary>
        private static Fix Logarithm(long number)
        {
            Fix steps = Fix.Zero;
            while (number >= 1_000_000)
            {
                number /= 1_000;
                steps += FixMath.Ln(Fix.FromInt(1_000));
            }
            return steps + FixMath.Ln(Fix.FromInt((int)Math.Max(1, number)));
        }

        // ---- Every month -----------------------------------------------------------------------------------

        private void StepTrust(Person person)
        {
            if (person.IsGone) return;
            LookAtHomes(person);
            GoodName name = NameOf(person);
            for (int i = 0; i < name.Trust.Length; i++) name.Trust[i] *= StillThought;
            HoldUp(name, NamesHold(person));
            CallFirst(person);
        }

        /// <summary>Tenants talk about the worst building of a landlord, not about the average one.</summary>
        private void LookAtHomes(Person person)
        {
            if (_estate == null) return;
            bool any = false, good = true;
            Holding? worst = null, dear = null;
            foreach (Holding holding in _estate.Holdings)
            {
                if (holding.Owner != person.Actor || holding.Let <= 0 || holding.Tenant >= 0 || holding.UsedBy != 0) continue;
                any = true;
                if (holding.Condition < WellKept || holding.Care != Care.Full) good = false;
                if (holding.Condition < RunDown && holding.Care != Care.Full && !holding.Repairing && !holding.Renovating && (worst == null || holding.Condition < worst.Condition)) worst = holding;
                if (holding.RentLevel >= TooDear && (dear == null || holding.RentLevel > dear.RentLevel)) dear = holding;
            }
            if (worst != null) Remember(person, DeedKind.LetItRot, AddressOf(worst) + " is falling apart, and people live with it.");
            if (dear != null) Remember(person, DeedKind.AskedTooMuch, "The rent at " + AddressOf(dear) + " is far above what others ask.");
            if (any && good && dear == null) Remember(person, DeedKind.KeptItUp, "Your buildings are well kept and the rent is fair.");
        }

        /// <summary>A building that is not on the market, for somebody its owner trusts.</summary>
        private void CallFirst(Person person)
        {
            if (_estate == null || person.IsMinor || person.Credit.Filing || TrustOf(person.Actor, TrustGroup.Sellers) < Fix.FromInt(TrustedFrom) || !_givingRng!.Chance(CallChance)) return;
            Money cash = _ledger.Get(person.Cash).Balance;
            OwnersCall? call = Estate.CallAbout(person.City, cash * Fix.Ratio(1, 2), cash * Fix.FromInt(3), _givingRng, lot => JobOn(lot) != null);
            if (call == null) return;
            Holding holding = Estate.Find(call.Lot)!;
            Tell(person.Actor, NoticeKind.Info, "The owner of " + AddressOf(holding) + " in " + CityOf(holding) + " wants to sell and called you first, because you deal fairly. " + call.Price + ", until " + call.Until.Words + ". Nobody else knows yet.", NoticeTopic.Property, call.Price, call.Lot);
        }

        // ---- What others notice ----------------------------------------------------------------------------

        private void NoteOffer(Person person, Money offer, Money asking, string what)
        {
            if (offer < asking * FairOffer) Remember(person, DeedKind.Insulted, "You offered " + offer + " for " + what + ". The owner wanted " + asking + " and felt insulted.");
        }

        private void NoteDeal(Person person, Money paid, Money asking, string what)
        {
            if (paid >= asking * TheAsk) Remember(person, DeedKind.PaidTheAsk, "You paid what the owner of " + what + " asked, and closed without trouble.");
            else Remember(person, DeedKind.ClosedADeal, "You agreed on a price for " + what + " and kept your word.");
        }

        private void NoteJob(Job job, JobEventKind kind)
        {
            if (!(job.Client is ActorId client) || !HasGiving || !_life.IsPerson(client)) return;
            Firm? own = job.Firm == 0 ? null : Firms.Find(job.Firm);
            if (own?.Owner == client) return;
            if (kind == JobEventKind.Finished)
            {
                Remember(client, DeedKind.PaidABuilder, "You paid " + job.Builder + " for every part of the " + job.Name + ".");
                if (job.Work == JobWork.Renovation && Estate.Find(job.Lot) is Holding done && done.Let > 0) Remember(client, DeedKind.Renovated, "You renovated " + AddressOf(done) + ".");
            }
            else if (kind == JobEventKind.ClientCannotPay) Remember(client, DeedKind.PaidLate, job.Builder + " had to wait for your money for the " + job.Name + ".");
            else if (kind == JobEventKind.Stopped) Remember(client, DeedKind.LeftUnpaid, job.Builder + " was never paid and left the " + job.Name + " unfinished.");
        }

        private void NoteFirm(ActorId owner, Firm firm, FirmEventKind kind)
        {
            switch (kind)
            {
                case FirmEventKind.SiteOpened:
                    Remember(owner, DeedKind.OpenedAPlace, firm.Name + " opened a new " + firm.Kind.Site + " and hired people.");
                    break;
                case FirmEventKind.Strike:
                    Remember(owner, DeedKind.HadAStrike, "The staff of " + firm.Name + " went on strike.");
                    break;
                case FirmEventKind.QuarterClosed:
                    if (firm.Plan.Pay >= GoodPay) Remember(owner, DeedKind.PaidWell, firm.Name + " pays its people better than others.");
                    else if (firm.Plan.Pay <= BadPay) Remember(owner, DeedKind.PaidBadly, firm.Name + " pays its people much less than others.");
                    break;
                case FirmEventKind.Failed:
                    Remember(owner, DeedKind.ClosedABusiness, firm.Name + " closed, and everybody who worked there lost their job.");
                    break;
            }
        }

        /// <summary>An heir is not blamed for everything, and has to earn a part of the trust again.</summary>
        private void PassOnName(Person person)
        {
            if (!HasGiving) return;
            GoodName name = NameOf(person);
            for (int i = 0; i < name.Trust.Length; i++) name.Trust[i] *= Fix.Ratio(1, 2);
        }
    }
}
