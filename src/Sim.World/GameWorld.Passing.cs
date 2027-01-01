using System.Collections.Generic;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Markets;
using Tycoon.Sim.Property;

namespace Tycoon.Sim.World
{
    /// <summary>Growing old, a quiet goodbye, what an estate comes to, and the child who carries on.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>The chance that somebody of this age dies within a year.</summary>
        public Fix YearlyChanceToDie(int age)
        {
            Fix chance = Fix.Zero;
            foreach (AgeStep step in FamilyRules.ChanceToDie) if (age >= step.Age) chance = step.Yearly;
            return chance;
        }

        private bool DiesThisMonth(int age)
        {
            Fix yearly = YearlyChanceToDie(age);
            if (yearly <= Fix.Zero) return false;

            // Twelve months together come to the yearly chance.
            return yearly >= Fix.One || _familyRng!.Chance(Fix.One - FixMath.Exp(FixMath.Ln(Fix.One - yearly) * PartOfYear));
        }

        /// <summary>Partners, parents and siblings grow old too. The player's children and theirs do not die while the player lives.</summary>
        private void LoseRelatives(Family family, Person person)
        {
            if (!Rules.Aging) return;
            foreach (Relative item in family.Relatives)
            {
                if (item.IsGone || item.Tie == FamilyTie.Child || item.Tie == FamilyTie.Grandchild || !DiesThisMonth(item.AgeOn(Today))) continue;
                int age = item.AgeOn(Today);
                item.IsGone = true;
                item.Died = Today;
                item.Job = "";
                item.YearlyPay = Money.Zero;
                Money left = Money.Zero;
                if (item.Tie == FamilyTie.Married)
                {
                    left = item.Savings;
                    _ledger.Transfer(OutsideAccount, person.Cash, left);
                }
                item.Savings = Money.Zero;
                string who = item.Tie == FamilyTie.Married ? "Your " + (Today.DayNumber - item.Since.DayNumber >= 365 ? "partner of " + Years(Person.YearsBetween(item.Since, Today)) : "partner") : item.Tie == FamilyTie.Dating ? "Your partner" : item.Tie == FamilyTie.Parent ? "Your parent" : "Your sibling";
                TellFamily(person.Actor, item.Tie == FamilyTie.Married ? NoticeKind.Urgent : NoticeKind.Info, who + ", " + item.Name + ", died peacefully at " + age + "." + (left > Money.Zero ? " They left you " + left + "." : ""), left);
            }
        }

        private static string Years(int count) => count == 1 ? "1 year" : count + " years";

        private void StepDeaths()
        {
            if (_familyRng == null || !Rules.Aging || Hour != FamilyHour || Today.Day != 1) return;
            foreach (Family family in _families)
            {
                Person person = _life.PersonOf(family.Actor);
                if (person.IsGone || family.IsWaiting) continue;
                Remind(family, person);

                // A court case and a child on the way are waited for.
                if (!person.Credit.Filing && !family.IsExpecting && DiesThisMonth(person.AgeOn(Today))) Die(family, person);
            }
        }

        private void Remind(Family family, Person person)
        {
            int age = person.AgeOn(Today);
            if (age == person.AgeOn(Today.AddDays(-GameDate.DaysInMonth(Today.AddDays(-1).Year, Today.AddDays(-1).Month)))) return;
            bool alone = family.Children().Count == 0;
            if (alone && (age == 60 || age == 65)) TellFamily(person.Actor, NoticeKind.Urgent, "You are " + age + " and have no children. From 65 on, any month can be your last, and without a child the run ends with you. You can adopt at any age.");
            else if (age == 65) TellFamily(person.Actor, NoticeKind.Info, "You are 65. From now on the chance to die grows a little each year. Your family page shows what your children would get.");
        }

        // ---- The estate ------------------------------------------------------------------------------------

        /// <summary>What would happen to everything if its owner died today.</summary>
        public EstateBill EstateOf(Person person)
        {
            var bill = new EstateBill();
            WorkOutEstate(bill, FamilyOf(person.Actor), NetWorthOf(person));
            return bill;
        }

        private void WorkOutEstate(EstateBill bill, Family family, Money worth)
        {
            bill.Worth = worth;
            bill.CourtCosts = bill.Tax = bill.Later = bill.Cleared = Money.Zero;
            bill.Exempt = ExemptionLeft(family);
            if (worth <= Money.Zero) return;
            if (!family.HasLivingTrust) bill.CourtCosts = CourtCostsOf(worth);
            bill.Tax = Money.Max(Money.Zero, worth - bill.CourtCosts - bill.Exempt) * _taxes.Rules.Estate;
        }

        /// <summary>What can still be passed on without estate or gift tax.</summary>
        public Money ExemptionLeft(Family family) => _taxes.Rules.EstateExemption * Fix.Max(Fix.Zero, Fix.FromInt(family.WasMarried ? 2 : 1) - family.ExemptionUsed);

        public Money CourtCostsOf(Money worth)
        {
            Money total = Money.Zero;
            List<CostStep> steps = FamilyRules.CourtCosts;
            for (int i = 0; i < steps.Count; i++)
            {
                Money from = AtToday(steps[i].From);
                if (worth <= from) break;
                Money to = i + 1 < steps.Count ? Money.Min(worth, AtToday(steps[i + 1].From)) : worth;
                total += (to - from) * steps[i].Rate;
            }
            return total;
        }

        private void Die(Family family, Person person)
        {
            string name = _actors.NameOf(person.Actor);
            int age = person.AgeOn(Today);
            Money worth = NetWorthOf(person);
            if (HasRichList && PlaceOf(worth) <= RichListLength) AnnounceRich(name + " has died at " + age + " and leaves " + worth.Said);
            WorkOutEstate(family.Estate, family, worth);
            family.Ancestors.Add(new Ancestor { Name = name, Born = person.Birthday, Died = Today, Worth = worth });
            if (family.Children().Count == 0)
            {
                family.IsOver = person.IsGone = true;
                string end = name + " died peacefully at " + age + ". ";
                if (person.Actor == Player) EndRun(end);
                else TellFamily(person.Actor, NoticeKind.Urgent, end + "There are no children, so this family's story ends here.");
                return;
            }
            SettleEstate(family, person);
            family.IsWaiting = true;
            TellFamily(person.Actor, NoticeKind.Urgent, name + " died peacefully at " + age + ". Choose who carries on.");
        }

        private void SettleEstate(Family family, Person person)
        {
            EstateBill bill = family.Estate;
            bill.Cleared = _life.ClearDebts(person, bill.Worth, Today);
            bill.Later = _life.PayEstate(person, bill.Tax, bill.CourtCosts, Today);

            // For tax on gains, the family counts as having bought everything today.
            if (_broker?.AccountOf(person.Actor) is BrokerAccount account) Broker.StepUp(account);
            if (_firms != null) foreach (Firm firm in _firms.Firms) if (firm.Owner == person.Actor && firm.IsHeldDirectly) _firms.StepUp(firm);
            if (_banks != null) foreach (Bank bank in _banks.Banks) if (bank.Owner == person.Actor) _banks.StepUp(bank);
            foreach (Thing thing in _things) if (thing.Owner == person.Actor) thing.Paid = Money.Max(thing.Paid, ValueOf(thing));
            foreach (Giant giant in _giants) if (giant.Owner == person.Actor) giant.Basis = Money.Max(giant.Basis, WorthOf(giant));
            if (_estate == null) return;
            foreach (Holding holding in _estate.Holdings)
            {
                Money value = IsMine(holding, person) ? _estate.ValueOf(holding) : Money.Zero;
                if (value <= holding.Paid - holding.WrittenOff) continue;
                holding.Paid = value;
                holding.WrittenOff = Money.Zero;
            }
        }

        // ---- The next generation ---------------------------------------------------------------------------

        /// <summary>The child named in the will, or the oldest.</summary>
        public Relative? HeirOf(Family family)
        {
            List<Relative> children = family.Children();
            return children.Count == 0 ? null : children.Find(item => item.Number == family.Heir) ?? children[0];
        }

        /// <summary>Time never passes while a choice is open. Whoever runs the world without asking gets the will.</summary>
        private void FinishWaiting()
        {
            foreach (Family family in _families)
            {
                if (family.IsWaiting) Continue(family, _life.PersonOf(family.Actor), HeirOf(family)!.Number, out _);
            }
        }

        private CommandCode Continue(Family family, Person person, int number, out string message)
        {
            if (!family.IsWaiting) return Deny("There is nobody to take over from.", out message);
            if (!FindChild(family, number, out Relative child, out message)) return CommandCode.NotAvailable;
            family.IsWaiting = false;
            string name = FullName(family, child.Name);
            _actors.Rename(person.Actor, name);
            _life.TakeOver(person, new Heir
            {
                Birthday = child.Birthday, Skills = child.Skills, Job = child.Job, YearlyPay = child.YearlyPay, MonthsWorked = child.MonthsWorked, Credential = child.Credential, Savings = child.Savings,
            }, Today);
            Hand(family, child);
            family.Generation++;
            family.Heir = family.ColdMonths = 0;
            family.HasLivingTrust = false;
            family.ExemptionUsed = Fix.Zero;
            family.Gifts = Money.Zero;
            family.LastOuting = default;
            foreach (Trust trust in family.Trusts) trust.PaysForChildren = false;
            foreach (Thing thing in _things) if (thing.Owner == person.Actor) thing.GivenTo = "";
            PassOnName(person);
            MakeTime(family, person);
            family.Candidates.Clear();
            if (family.Partner == null && !person.IsMinor) MeetPeople(family, person);
            Refresh(family, person);
            if (HasFirmsOrBanks) CountHours(person);
            message = "You carry on as " + name + ", " + person.AgeOn(Today) + " years old." + (person.IsMinor ? " Until you are 18, a guardian pays for everyday life. Your investments and businesses are yours to run." : "");
            TellFamily(person.Actor, NoticeKind.Info, message);
            return CommandCode.Accepted;
        }

        private bool HasFirmsOrBanks => _firms != null || _banks != null;

        /// <summary>Everybody becomes to the child what they are to the child.</summary>
        private void Hand(Family family, Relative child)
        {
            var kept = new List<Relative>();
            foreach (Relative item in family.Relatives)
            {
                if (item == child || item.IsGone) continue;
                switch (item.Tie)
                {
                    case FamilyTie.Married: item.Tie = FamilyTie.Parent; break;
                    case FamilyTie.Child: item.Tie = FamilyTie.Sibling; break;
                    case FamilyTie.Grandchild when item.Parent == child.Number:
                        item.Tie = FamilyTie.Child;
                        item.Parent = 0;
                        item.Closeness = Fix.FromInt(70);
                        if (item.College.Length == 0) item.College = OwnLoan.Id;
                        break;
                    case FamilyTie.Grandchild when ComesFrom(family, item, child.Number): break;
                    default: continue;
                }
                kept.Add(item);
            }
            family.Relatives.Clear();
            family.Relatives.AddRange(kept);
            family.Gender = child.Gender;
            family.WasMarried = child.PartnerName.Length > 0;
            if (!family.WasMarried) return;
            Gender gender = FamilyRules.GenderOf(child.PartnerName);
            if (gender == Gender.Unknown) gender = child.Gender == Gender.Unknown ? AnyGender() : FamilySettings.Other(child.Gender);
            Relative partner = NewAdult(family, child.AgeOn(Today), gender);
            partner.Name = child.PartnerName;
            partner.Tie = FamilyTie.Married;
            partner.Since = Today;
            partner.Closeness = Fix.FromInt(70);
            family.Relatives.Add(partner);
        }

        private static bool ComesFrom(Family family, Relative item, int number)
        {
            for (int parent = item.Parent, steps = 0; parent != 0 && steps < Family.MostRelatives; steps++)
            {
                if (parent == number) return true;
                parent = family.Find(parent)?.Parent ?? 0;
            }
            return false;
        }

        // ---- For test builds -------------------------------------------------------------------------------

        private const int MostYearsAtOnce = 20;

        private CommandCode ApplyAging(Person person, AgeFamily command, out string message)
        {
            if (!HasFamilies || person.IsGone) return Deny("There is no family to age.", out message);
            if (command.Years < 1 || command.Years > MostYearsAtOnce) return Deny("Choose from 1 to " + MostYearsAtOnce + " years.", out message, CommandCode.OutOfRange);
            Family family = FamilyOf(person.Actor);
            if (family.IsWaiting) return Deny("First choose who carries on.", out message);
            for (int year = 0; year < command.Years; year++)
            {
                person.Birthday = Earlier(person.Birthday);
                foreach (Relative item in family.Relatives.ToArray())
                {
                    if (item.IsGone) continue;
                    for (int month = 0; month < 12; month++) Develop(family, item, person);
                    item.Birthday = Earlier(item.Birthday);
                    HaveBirthday(family, item);
                }
            }
            if (person.IsMinor && person.AgeOn(Today) >= LifeEngine.GrownUp) ComeOfAge(family, person);
            Refresh(family, person);
            message = _actors.NameOf(person.Actor) + " is now " + person.AgeOn(Today) + " years old, and the family aged with them.";
            return CommandCode.Accepted;
        }

        private static GameDate Earlier(GameDate day) => GameDate.Of(day.Year - 1, day.Month, System.Math.Min(day.Day, GameDate.DaysInMonth(day.Year - 1, day.Month)));
    }
}
