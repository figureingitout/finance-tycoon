using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Reads the player's family out of a world. Never changes it.</summary>
    internal static class FamilyReader
    {
        /// <summary>True while time stands still, because somebody died and nobody has taken over.</summary>
        public static bool StopsTime(GameWorld world)
        {
            if (!world.HasFamilies) return false;
            Family family = world.FamilyOf(world.Player);
            return family.IsWaiting || family.IsOver;
        }

        public static FamilyView Read(GameWorld world)
        {
            Person person = world.PlayerPerson;
            var view = new FamilyView { HasFamilies = world.HasFamilies, Aging = world.Rules.Aging, Player = world.Actors.NameOf(world.Player), Age = person.AgeOn(world.Today), IsMinor = person.IsMinor };
            if (!world.HasFamilies) return view;
            Family family = world.FamilyOf(world.Player);
            FamilySettings rules = world.Settings.Family!;
            view.Generation = family.Generation;
            view.Gender = family.Gender;
            view.Partner = family.Partner == null ? null : One(world, family, family.Partner);
            foreach (Relative item in family.Candidates)
            {
                RelativeView candidate = One(world, family, item);
                candidate.Chance = world.ChanceOfYes(person, item);
                view.Candidates.Add(candidate);
            }
            Relative? heir = world.HeirOf(family);
            foreach (Relative child in family.Children())
            {
                RelativeView one = One(world, family, child);
                one.IsHeir = child == heir;
                view.Children.Add(one);
                view.MonthlyCosts += one.LivingCost + one.SchoolCost;
            }
            foreach (Relative item in family.Relatives)
            {
                if (item.IsGone) view.Gone.Add(One(world, family, item));
                else if (item.Tie == FamilyTie.Grandchild || item.Tie == FamilyTie.Parent || item.Tie == FamilyTie.Sibling) view.Others.Add(One(world, family, item));
            }
            view.IsExpecting = family.IsExpecting;
            view.ExpectsAdopted = family.ExpectsAdopted;
            view.ArrivesOn = family.ArrivesOn;
            view.HoursKept = person.FamilyHours;
            view.HoursNeeded = world.HoursNeeded(family);
            view.FreeHours = world.Life.FreeHours(person);
            view.ClosenessAhead = world.ClosenessAhead(family, person);
            view.AtHome = world.AtHome(family);
            view.HomeFits = world.HomeFits(person);
            view.TrustPays = family.Trusts.Exists(trust => trust.PaysForChildren);

            Money At(Money cost) => cost * world.Macro.PriceLevel;
            foreach (FamilyEvent item in rules.Outings) view.Outings.Add(new FamilyOfferView { Id = item.Id, Name = item.Name, Cost = At(item.Cost), Closeness = item.Closeness });
            foreach (FamilyEvent item in rules.Weddings) view.Weddings.Add(new FamilyOfferView { Id = item.Id, Name = item.Name, Cost = At(item.Cost), Closeness = item.Closeness });
            foreach (SchoolInfo item in rules.Schools) view.Schools.Add(new FamilyOfferView { Id = item.Id, Name = item.Name, About = item.About, Cost = At(item.Monthly) });
            foreach (SchoolInfo item in rules.Colleges) view.Colleges.Add(new FamilyOfferView { Id = item.Id, Name = item.Name, About = item.About, Cost = At(item.Monthly), Months = item.Months });
            foreach (TrustPlan item in rules.TrustPlans) view.Plans.Add(new FamilyOfferView { Id = item.Id, Name = item.Name, About = item.About });
            view.NextOuting = world.NextOuting(family);
            view.CanGoOut = world.Today >= view.NextOuting;
            view.WhyNotMarry = world.WhyNotMarry(family);
            view.WhyNoBaby = world.WhyNoChild(family, person, false);
            view.WhyNoAdoption = world.WhyNoChild(family, person, true);
            view.BirthCost = At(rules.BirthCost);
            view.AdoptionCost = At(rules.AdoptionCost);

            view.ChanceToDie = world.Rules.Aging ? world.YearlyChanceToDie(view.Age) : Fix.Zero;
            view.Estate = Bill(world.EstateOf(person));
            view.LastEstate = Bill(family.Estate);
            view.EstateRate = world.Taxes.Rules.Estate;
            view.WasMarried = family.WasMarried;
            view.HasLivingTrust = family.HasLivingTrust;
            view.LivingTrustCost = At(rules.LivingTrustCost);
            view.FamilyTrustCost = At(rules.FamilyTrustCost);
            view.AllowanceLeft = world.AllowanceLeft(family);
            view.ExemptionLeft = world.ExemptionLeft(family);
            foreach (Trust trust in family.Trusts)
            {
                var item = new TrustView
                {
                    Number = trust.Number, Name = trust.Name, Worth = world.TrustWorth(trust), Given = trust.Given, TakenOut = trust.TakenOut, Promised = trust.Promised, Plan = trust.Plan, PlanName = rules.FindPlan(trust.Plan)!.Name,
                    PaysForChildren = trust.PaysForChildren, IsMine = trust.Generation == family.Generation, MayTake = GameWorld.MayTake(family, trust) && !person.IsMinor,
                };
                item.InBusinesses = item.Worth - world.TrustMoney(trust);
                if (world.HasFirms) foreach (Firm firm in world.Firms.Firms) if (firm.Trust == trust.Actor.Value) item.Businesses.Add(FirmReader.Quote(world, firm));
                view.Trusts.Add(item);
            }
            foreach (Ancestor item in family.Ancestors) view.Ancestors.Add(new AncestorView { Name = item.Name, Born = item.Born, Died = item.Died, Age = Person.YearsBetween(item.Born, item.Died), Worth = item.Worth });
            view.IsWaiting = family.IsWaiting;
            view.IsOver = family.IsOver;
            return view;
        }

        private static EstateBillView Bill(EstateBill bill) => new EstateBillView
        {
            Worth = bill.Worth, CourtCosts = bill.CourtCosts, Exempt = bill.Exempt, Tax = bill.Tax, Later = bill.Later, Cleared = bill.Cleared, Left = bill.Left,
        };

        private static RelativeView One(GameWorld world, Family family, Relative item)
        {
            int age = item.AgeOn(world.Today);
            var view = new RelativeView
            {
                Number = item.Number, Name = item.Name, Gender = item.Gender, Age = age, Tie = item.Tie, Since = item.Since, IsGone = item.IsGone, Died = item.Died, Adopted = item.Adopted, Closeness = item.Closeness, Hours = item.Hours, Likes = item.Likes,
                YearlyPay = item.YearlyPay, Pays = item.Tie == FamilyTie.Married && !item.IsGone ? world.PartnerPays(item) : Money.Zero, Finance = item.Skills.Finance, Negotiation = item.Skills.Negotiation, Management = item.Skills.Management,
                LivingCost = world.LivingCostOf(world.PlayerPerson, item), SchoolCost = world.SchoolCostOf(item), School = item.School, College = item.College, StudyMonths = item.StudyMonths, PartnerName = item.PartnerName,
                Children = family.Relatives.FindAll(other => other.Parent == item.Number && !other.IsGone).Count,
            };
            view.Doing = item.IsGone ? "" : age < 5 ? "At home" : age < LifeEngine.GrownUp ? "At school" : item.StudyMonths > 0 ? "At college"
                : item.Job.Length > 0 ? world.Life.Settings.FindJob(item.Job)!.Title : age >= 67 ? "Retired" : "Looking for work";
            return view;
        }
    }
}
