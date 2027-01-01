using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>
    /// Partners and children. Families have their own random numbers, so a world in which nobody uses them is the same as
    /// one without them. What happens when somebody dies is in GameWorld.Passing.cs, and trusts are in GameWorld.Trusts.cs.
    /// </summary>
    public sealed partial class GameWorld
    {
        private const int FamilyHour = 7;
        public const int FamilyBillDay = 8;
        private const int PeopleToMeet = 3;
        private const int YearsApart = 10;
        private const int ChildHours = 3;
        private const int GrownChildHours = 1;
        private const int DaysBetweenOutings = 7;
        private const int ColdMonthsToEnd = 3;
        private const int MostGrandchildrenEach = 3;
        private const int WorkUntil = 67;
        private const int CreditUntil = 17;

        /// <summary>What it takes to marry.</summary>
        public const int ClosenessToMarry = 60, DaysToMarry = 180;

        /// <summary>A couple can have a baby while the younger of the two is not older than this.</summary>
        public const int OldestForBaby = 45;
        private static readonly Fix Whole = Fix.FromInt(100), PartOfYear = Fix.Ratio(1, 12);
        private static readonly Fix ClosenessSpeed = Fix.Ratio(3, 100), SavedByRelatives = Fix.Ratio(8, 100);
        private static readonly Fix MarriesPerYear = Fix.Ratio(14, 100), ChildPerYear = Fix.Ratio(22, 100), HasCollege = Fix.Ratio(40, 100);

        private readonly List<Family> _families = new List<Family>();
        private Rng? _familyRng;

        public bool HasFamilies => _familyRng != null;

        /// <summary>The family of a person. Only for worlds with families.</summary>
        public Family FamilyOf(ActorId actor) => _families.Find(item => item.Actor == actor) ?? throw new ArgumentOutOfRangeException(nameof(actor), "That person has no family.");
        private FamilySettings FamilyRules => Settings.Family!;

        private void OpenFamilies()
        {
            _familyRng = Rng.ForStream(Seed, "family");
            foreach (Person person in _life.People)
            {
                var family = new Family { Actor = person.Actor, LastName = LastNameIn(_actors.NameOf(person.Actor)), Gender = Rules.Gender };
                _families.Add(family);
                MeetPeople(family, person);
            }
        }

        private static string LastNameIn(string name)
        {
            string trimmed = name.Trim();
            int space = trimmed.LastIndexOf(' ');
            return space < 0 ? "" : trimmed.Substring(space + 1);
        }

        private void SyncFamilies(StateSync s)
        {
            bool open = s.Value("open", HasFamilies);
            if (!open)
            {
                // A game saved before there were families. Everybody starts out alone.
                if (s.Loading && Settings.Family != null && !HasFamilies) OpenFamilies();
                return;
            }
            if (!HasFamilies) throw new ArgumentException("This save has families, but these settings have none.");
            s.Group("random", _familyRng!.Sync);
            s.List("families", _families, (x, family) =>
            {
                family ??= new Family();
                family.Sync(x);
                return family;
            });
            if (s.Loading) CheckFamilies();
        }

        private void CheckFamilies()
        {
            foreach (Family family in _families)
            {
                if (!_life.IsPerson(family.Actor)) throw new ArgumentException("This save has a family without its person.");
                foreach (Trust trust in family.Trusts)
                {
                    if (!_actors.Exists(trust.Actor) || !_ledger.Exists(trust.Cash) || !_ledger.Exists(trust.TaxSavings)) throw new ArgumentException("This save has a trust without its accounts.");
                    if (FamilyRules.FindPlan(trust.Plan) == null) throw new ArgumentException("This save uses \"" + trust.Plan + "\", which this version of the game does not have.");
                }
                foreach (Relative item in family.Relatives)
                {
                    if (item.Job.Length > 0 && _life.Settings.FindJob(item.Job) == null) throw new ArgumentException("This save uses \"" + item.Job + "\", which this version of the game does not have.");
                }
            }
        }

        private void TellFamily(ActorId actor, NoticeKind kind, string text, Money amount = default) => Tell(actor, kind, text, NoticeTopic.Family, amount);

        /// <summary>First name, and the family's name for those who share it.</summary>
        public static string FullName(Family family, string first) => family.LastName.Length == 0 ? first : first + " " + family.LastName;

        // ---- Each day --------------------------------------------------------------------------------------

        private void StepFamilies()
        {
            if (_familyRng == null || Hour != FamilyHour) return;
            foreach (Family family in _families)
            {
                Person person = _life.PersonOf(family.Actor);
                if (person.IsGone || family.IsWaiting) continue;
                if (person.IsMinor && person.AgeOn(Today) >= LifeEngine.GrownUp) ComeOfAge(family, person);
                if (family.IsExpecting && Today >= family.ArrivesOn) Welcome(family, person);
                foreach (Relative item in family.Relatives.ToArray())
                {
                    if (!item.IsGone && item.AgeOn(Today) != Person.YearsBetween(item.Birthday, Today.AddDays(-1))) HaveBirthday(family, item);
                }
                if (Today.Day == 1) StepFamilyMonth(family, person);
                if (Today.Day == FamilyBillDay) PayForChildren(family, person);
                if (Today.Weekday == 1) StepCloseness(family, person);
                Refresh(family, person);
                InvestTrusts(family, person);
            }
        }

        private void ComeOfAge(Family family, Person person)
        {
            person.IsMinor = false;
            TellFamily(person.Actor, NoticeKind.Urgent, "You are 18. Your guardian steps back: from now on you pay for your own life, and you can work, borrow and date.");
            MeetPeople(family, person);
        }

        private void StepFamilyMonth(Family family, Person person)
        {
            Relative? partner = family.Partner;
            if (partner == null && !person.IsMinor) MeetPeople(family, person);
            if (partner != null && partner.Tie == FamilyTie.Married && partner.YearlyPay > Money.Zero)
            {
                Money share = PartnerPays(partner);
                _ledger.Transfer(OutsideAccount, person.Cash, share);
                TellFamily(person.Actor, NoticeKind.Income, partner.Name + " put " + share + " into the household.", share);
            }
            if (partner != null && partner.Tie == FamilyTie.Dating)
            {
                family.ColdMonths = partner.Closeness < Fix.FromInt(20) ? family.ColdMonths + 1 : 0;
                if (family.ColdMonths >= ColdMonthsToEnd)
                {
                    family.Relatives.Remove(partner);
                    family.ColdMonths = 0;
                    TellFamily(person.Actor, NoticeKind.Info, "You and " + partner.Name + " hardly saw each other, and decided to stop dating.");
                    MeetPeople(family, person);
                }
            }
            foreach (Relative item in family.Relatives)
            {
                if (!item.IsGone) Develop(family, item, person);
            }
            if (person.IsMinor) person.Skills = Taught(person.Skills, FamilyRules.Schools[0].Teaches, PartOfYear);
            LoseRelatives(family, person);
        }

        /// <summary>What a partner's work brings the household in a month.</summary>
        public Money PartnerPays(Relative partner) => partner.YearlyPay * (FamilyRules.PartnerShares * PartOfYear);

        // ---- Growing up and working ------------------------------------------------------------------------

        private static SkillSet Taught(SkillSet skills, SkillSet teaches, Fix part) => new SkillSet
        {
            Finance = LifeEngine.Grow(skills.Finance, teaches.Finance * part), Negotiation = LifeEngine.Grow(skills.Negotiation, teaches.Negotiation * part),
            Management = LifeEngine.Grow(skills.Management, teaches.Management * part),
        };

        /// <summary>One month of school, college or work.</summary>
        private void Develop(Family family, Relative item, Person person)
        {
            int age = item.AgeOn(Today);
            if (age < 5) return;
            if (age < LifeEngine.GrownUp)
            {
                item.Skills = Taught(item.Skills, (FamilyRules.FindSchool(item.School) ?? FamilyRules.Schools[0]).Teaches, PartOfYear);

                // Children also learn from a parent who is good at something and is there for them.
                if (item.Tie == FamilyTie.Child) item.Skills = Taught(item.Skills, person.Skills, item.Closeness / Whole * Fix.Ratio(7, 12_000));
                return;
            }
            if (item.StudyMonths > 0)
            {
                SchoolInfo college = CollegeOf(item);
                item.Skills = Taught(item.Skills, college.Teaches, Fix.Ratio(1, college.Months));
                if (--item.StudyMonths > 0) return;
                item.Credential = FamilyRules.CollegeCredential;
                FindWork(family, item);
                if (item.Tie == FamilyTie.Child) TellFamily(person.Actor, NoticeKind.Info, item.Name + " finished college and " + WorkOf(item) + ".");
                return;
            }
            JobInfo? job = item.Job.Length == 0 ? null : _life.Settings.FindJob(item.Job);
            if (job == null) return;
            item.MonthsWorked++;
            item.Savings += item.YearlyPay * (SavedByRelatives * PartOfYear);
            item.Skills = Taught(item.Skills, job.Teaches, Fix.Ratio(job.WeeklyHours * 52L * 9, 12_000));
        }

        private SchoolInfo CollegeOf(Relative item) => FamilyRules.FindCollege(item.College) ?? OwnLoan;

        /// <summary>The college that costs the parents nothing.</summary>
        private SchoolInfo OwnLoan => FamilyRules.Colleges.Find(item => item.Monthly == Money.Zero && item.Months > 0)!;

        private string WorkOf(Relative item) => item.Job.Length == 0 ? "is looking for work" : "works as " + LifeEngine.WithArticle(_life.Settings.FindJob(item.Job)!.Title) + " now";

        /// <summary>The best paid job that somebody has everything for.</summary>
        private void FindWork(Family family, Relative item)
        {
            JobInfo? best = null;
            foreach (JobInfo job in _life.Settings.Jobs)
            {
                if (job.Credential.Length > 0 && job.Credential != item.Credential) continue;
                if (job.ExperienceMonths > item.MonthsWorked || job.Asks.Finance > item.Skills.Finance || job.Asks.Negotiation > item.Skills.Negotiation || job.Asks.Management > item.Skills.Management) continue;
                if (best == null || job.YearlyPay > best.YearlyPay) best = job;
            }
            item.Job = best?.Id ?? "";
            item.YearlyPay = best == null ? Money.Zero : _life.UsualPay(best, item.Skills, _life.PersonOf(family.Actor).City);
        }

        private void HaveBirthday(Family family, Relative item)
        {
            int age = item.AgeOn(Today);
            bool mine = item.Tie == FamilyTie.Child;
            if (age == 5 && mine) TellFamily(family.Actor, NoticeKind.Info, item.Name + " is 5 and starts school. You can choose which one.");
            if (age == 17 && mine) TellFamily(family.Actor, NoticeKind.Info, item.Name + " is 17. Next year school is over. The plan now: " + LowerFirst(CollegeOf(item).Name) + ". You can change it.");
            if (age < LifeEngine.GrownUp) return;
            if (age == LifeEngine.GrownUp && item.StudyMonths == 0 && item.MonthsWorked == 0)
            {
                item.School = "";
                if (!mine) item.College = _familyRng!.Chance(HasCollege) ? OwnLoan.Id : FamilyRules.Colleges[0].Id;
                item.StudyMonths = CollegeOf(item).Months;
                if (item.StudyMonths == 0) FindWork(family, item);
                if (mine) TellFamily(family.Actor, NoticeKind.Info, item.Name + " is 18 and " + (item.StudyMonths > 0 ? "starts college." : WorkOf(item) + "."));
                return;
            }
            if (age >= WorkUntil)
            {
                item.Job = "";
                item.YearlyPay = Money.Zero;
            }
            else if (item.StudyMonths == 0) FindWork(family, item);
            if ((mine || item.Tie == FamilyTie.Grandchild) && age >= 22 && age <= OldestForBaby) StartOwnFamily(family, item);
        }

        private void StartOwnFamily(Family family, Relative item)
        {
            if (item.PartnerName.Length == 0)
            {
                if (!_familyRng!.Chance(MarriesPerYear)) return;
                if (item.Gender == Gender.Unknown) item.Gender = AnyGender();
                item.PartnerName = FreeName(family, FamilySettings.Other(item.Gender));
                if (item.Tie == FamilyTie.Child) TellFamily(family.Actor, NoticeKind.Info, item.Name + " married " + item.PartnerName + ".");
                return;
            }
            if (!_familyRng!.Chance(ChildPerYear) || family.Relatives.FindAll(other => other.Parent == item.Number).Count >= MostGrandchildrenEach) return;
            if (family.Relatives.FindAll(other => !other.IsGone).Count >= Family.MostRelatives) return;
            Relative child = NewChild(family, "", AnyGender(), Today);
            child.Tie = FamilyTie.Grandchild;
            child.Parent = item.Number;
            TellFamily(family.Actor, NoticeKind.Info, item.Name + " and " + item.PartnerName + " have a baby: " + child.Name + ".");
        }

        private static string LowerFirst(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text.Substring(1);

        // ---- Closeness -------------------------------------------------------------------------------------

        /// <summary>Hours a week that keep everybody as close as can be.</summary>
        public int HoursNeeded(Family family)
        {
            int hours = 0;
            foreach (Relative item in family.Relatives)
            {
                if (item.IsGone) continue;
                if (item.Tie == FamilyTie.Dating || item.Tie == FamilyTie.Married) hours += item.Hours;
                else if (item.Tie == FamilyTie.Child) hours += item.AgeOn(Today) < LifeEngine.GrownUp ? ChildHours : GrownChildHours;
            }
            return hours;
        }

        /// <summary>Where closeness is heading with the hours kept free now.</summary>
        public Fix ClosenessAhead(Family family, Person person)
        {
            int needed = HoursNeeded(family);
            return needed == 0 ? Whole : Fix.Min(Whole, Fix.FromInt(15) + Fix.Ratio(75L * person.FamilyHours, needed));
        }

        private void StepCloseness(Family family, Person person)
        {
            Fix target = ClosenessAhead(family, person);
            foreach (Relative item in family.Relatives)
            {
                if (IsNear(item)) item.Closeness += (target - item.Closeness) * ClosenessSpeed;
            }
        }

        private static bool IsNear(Relative item) => !item.IsGone && (item.Tie == FamilyTie.Dating || item.Tie == FamilyTie.Married || item.Tie == FamilyTie.Child);

        /// <summary>Uses hours that nothing is planned for, when somebody new needs them.</summary>
        private void MakeTime(Family family, Person person)
        {
            int missing = HoursNeeded(family) - person.FamilyHours;
            if (missing > 0) person.FamilyHours += Math.Min(missing, _life.FreeHours(person));
        }

        /// <summary>How many people live in the person's home.</summary>
        public int AtHome(Family family)
        {
            int people = 1;
            foreach (Relative item in family.Relatives)
            {
                if (!item.IsGone && (item.Tie == FamilyTie.Married || (item.Tie == FamilyTie.Child && item.AgeOn(Today) < LifeEngine.GrownUp))) people++;
            }
            return people;
        }

        public int HomeFits(Person person)
        {
            if (person.OwnsHome) return FamilyRules.OwnHomeFits;
            foreach (HomeSize home in FamilyRules.Homes)
            {
                if (home.Home == person.Living[LifeEngine.HousingIndex]) return home.Fits;
            }
            return FamilyRules.OwnHomeFits;
        }

        /// <summary>Keeps what the family does to everyday life up to date.</summary>
        private void Refresh(Family family, Person person)
        {
            Fix comfort = Fix.FromInt(-5 * Math.Max(0, AtHome(family) - HomeFits(person))), children = Fix.Zero;
            int count = 0;
            foreach (Relative item in family.Relatives)
            {
                if (item.IsGone) continue;
                if (item.Tie == FamilyTie.Married) comfort += (item.Closeness - Fix.FromInt(50)) * Fix.Ratio(1, 10);
                else if (item.Tie == FamilyTie.Dating) comfort += Fix.Max(Fix.Zero, item.Closeness - Fix.FromInt(30)) * Fix.Ratio(1, 20);
                else if (item.Tie == FamilyTie.Child)
                {
                    children += item.Closeness;
                    count++;
                }
            }
            if (count > 0) comfort += (children * Fix.Ratio(1, count) - Fix.FromInt(50)) * Fix.Ratio(1, 25);
            person.FamilyComfort = person.IsMinor ? Fix.Zero : comfort + ThingComfort(person) + GiantComfort(person);
            Money costs = Money.Zero;
            if (!family.Trusts.Exists(trust => trust.PaysForChildren))
            {
                foreach (Relative item in family.Relatives) costs += CostOf(person, item);
            }
            person.FamilyCosts = costs;
        }

        // ---- What children cost ----------------------------------------------------------------------------

        private Money AtToday(Money cost) => cost * _macro.PriceLevel;

        /// <summary>What a child costs a month at home, after the child tax credit.</summary>
        public Money LivingCostOf(Person parent, Relative child)
        {
            int age = child.AgeOn(Today);
            if (child.IsGone || child.Tie != FamilyTie.Child || age >= LifeEngine.GrownUp) return Money.Zero;
            Money cost = Money.Zero;
            foreach (AgeCost step in FamilyRules.ChildCosts) if (age >= step.FromAge) cost = step.Monthly;
            return AtToday(Money.Max(Money.Zero, age < CreditUntil ? cost - FamilyRules.ChildCredit * PartOfYear : cost)) * _life.LifeIn(parent.City).Prices;
        }

        /// <summary>What a child's school or college costs a month.</summary>
        public Money SchoolCostOf(Relative child)
        {
            if (child.IsGone || child.Tie != FamilyTie.Child) return Money.Zero;
            int age = child.AgeOn(Today);
            if (age >= 5 && age < LifeEngine.GrownUp) return AtToday((FamilyRules.FindSchool(child.School) ?? FamilyRules.Schools[0]).Monthly);
            return child.StudyMonths > 0 ? AtToday(CollegeOf(child).Monthly) : Money.Zero;
        }

        public Money CostOf(Person parent, Relative child) => LivingCostOf(parent, child) + SchoolCostOf(child);

        private void PayForChildren(Family family, Person person)
        {
            Money living = Money.Zero, paid = Money.Zero;
            foreach (Relative child in family.Children())
            {
                living += LivingCostOf(person, child);
                Money school = SchoolCostOf(child);
                if (school <= Money.Zero) continue;
                if (PayForFamily(family, person, school))
                {
                    paid += school;
                    continue;
                }
                if (child.StudyMonths > 0)
                {
                    int left = child.StudyMonths * OwnLoan.Months / CollegeOf(child).Months;
                    child.College = OwnLoan.Id;
                    child.StudyMonths = Math.Max(1, left);
                    TellFamily(person.Actor, NoticeKind.Urgent, "You could not pay for " + child.Name + "'s college. " + child.Name + " goes on with a loan of their own, and works beside it.");
                }
                else
                {
                    child.School = FamilyRules.Schools[0].Id;
                    TellFamily(person.Actor, NoticeKind.Urgent, "You could not pay for " + child.Name + "'s school. " + child.Name + " goes to " + LowerFirst(FamilyRules.Schools[0].Name) + " now, which is free.");
                }
            }
            if (living > Money.Zero)
            {
                if (PayForFamily(family, person, living)) paid += living;
                else if (NetWorthOf(person) > living * Fix.FromInt(12)) _life.PayBill(person, "Children", living, Today, _notices);
                else TellFamily(person.Actor, NoticeKind.Info, "Money was short this month, so relatives helped with what the children need.");
            }
            if (paid > Money.Zero) TellFamily(person.Actor, NoticeKind.Quiet, "Paid for the children.", paid);
        }

        /// <summary>From a trust that may be used for it, or from the person's own cash. All of it or nothing.</summary>
        private bool PayForFamily(Family family, Person person, Money cost)
        {
            foreach (Trust trust in family.Trusts)
            {
                if (!trust.PaysForChildren || _ledger.Get(trust.Cash).Balance < cost) continue;
                _ledger.Transfer(trust.Cash, OutsideAccount, cost);
                return true;
            }
            return _life.BuyForFamily(person, cost, out _) == LifeOutcome.Done;
        }

        // ---- New people ------------------------------------------------------------------------------------

        private Gender AnyGender() => _familyRng!.NextBelow(2) == 0 ? Gender.Man : Gender.Woman;

        /// <summary>A name nobody in the family has now.</summary>
        private string FreeName(Family family, Gender gender)
        {
            List<string> names = FamilyRules.NamesOf(gender);
            int from = (int)_familyRng!.NextBelow(names.Count), best = from, fewest = int.MaxValue;
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[(from + i) % names.Count];
                int used = _actors.NameOf(family.Actor).StartsWith(name + " ", StringComparison.Ordinal) || _actors.NameOf(family.Actor) == name ? 1 : 0;
                foreach (Relative item in family.Relatives) used += (item.Name == name ? 1 : 0) + (item.PartnerName == name ? 1 : 0);
                foreach (Relative item in family.Candidates) used += item.Name == name ? 1 : 0;
                if (used >= fewest) continue;
                fewest = used;
                best = (from + i) % names.Count;
            }
            return names[best];
        }

        private void MeetPeople(Family family, Person person)
        {
            family.Candidates.Clear();
            MeetMore(family, person);
        }

        /// <summary>Men meet women and women meet men. Somebody who has not said which they are meets nobody yet.</summary>
        private void MeetMore(Family family, Person person)
        {
            if (family.Gender == Gender.Unknown) return;
            while (family.Candidates.Count < PeopleToMeet) family.Candidates.Add(NewAdult(family, person.AgeOn(Today), FamilySettings.Other(family.Gender)));
        }

        /// <summary>A grown-up with a past: school, perhaps college, and years of work.</summary>
        private Relative NewAdult(Family family, int near, Gender gender)
        {
            Rng rng = _familyRng!;
            int age = Math.Max(LifeEngine.GrownUp, near - YearsApart + 1 + (int)rng.NextBelow(2 * YearsApart - 1));
            bool college = age >= 23 && rng.Chance(HasCollege);
            int years = Math.Max(0, Math.Min(age, WorkUntil) - LifeEngine.GrownUp - (college ? 5 : 0));
            var item = new Relative
            {
                Number = ++family.LastNumber, Name = FreeName(family, gender), Gender = gender, Birthday = Today.AddDays(-(365L * age + age / 4 + 1 + rng.NextBelow(360))), Hours = 3 + (int)rng.NextBelow(5),
                Likes = FamilyRules.Likes[(int)rng.NextBelow(FamilyRules.Likes.Count)], Credential = college ? FamilyRules.CollegeCredential : "", MonthsWorked = years * 10,
            };
            SkillSet start = Taught(default, FamilyRules.Schools[0].Teaches, Fix.FromInt(13));
            if (college) start = Taught(start, OwnLoan.Teaches, Fix.One);
            item.Skills = new SkillSet { Finance = Practiced(start.Finance, years), Negotiation = Practiced(start.Negotiation, years), Management = Practiced(start.Management, years) };
            if (age < WorkUntil) FindWork(family, item);
            item.Savings = (item.YearlyPay > Money.Zero ? item.YearlyPay : AtToday(Money.FromUnits(40_000))) * Fix.Ratio(3 * years, 100);
            return item;
        }

        private Fix Practiced(Fix skill, int years) => LifeEngine.Grow(skill, Fix.FromInt(years) * Fix.Ratio(3 + _familyRng!.NextBelow(16), 10));

        /// <param name="name">Empty for one the game picks.</param>
        private Relative NewChild(Family family, string name, Gender gender, GameDate birthday)
        {
            var child = new Relative
            {
                Number = ++family.LastNumber, Name = name.Length > 0 ? name : FreeName(family, gender), Gender = gender, Birthday = birthday, Tie = FamilyTie.Child, Since = Today, Closeness = Fix.FromInt(60),
                School = FamilyRules.Schools[0].Id, College = OwnLoan.Id,
            };
            family.Relatives.Add(child);
            return child;
        }

        private void Welcome(Family family, Person person)
        {
            family.IsExpecting = false;
            int age = family.ExpectsAdopted ? (int)_familyRng!.NextBelow(9) : 0;
            Gender gender = AnyGender();
            string name = gender == Gender.Man ? family.ExpectedBoy : family.ExpectedGirl;
            Relative child = NewChild(family, IsTaken(family, name) ? "" : name, gender, family.ExpectsAdopted ? Today.AddDays(-365L * age - age / 4 - _familyRng!.NextBelow(300)) : Today);
            child.Adopted = family.ExpectsAdopted;
            for (int year = 5; year < age; year++) child.Skills = Taught(child.Skills, FamilyRules.Schools[0].Teaches, Fix.One);
            family.ExpectedBoy = family.ExpectedGirl = "";
            MakeTime(family, person);
            int now = child.AgeOn(Today);
            TellFamily(person.Actor, NoticeKind.Urgent, child.Adopted ? child.Name + ", " + (now == 0 ? "a few months old" : now == 1 ? "1 year old" : now + " years old") + ", is home. Welcome to the family." : "It is a " + (gender == Gender.Man ? "boy" : "girl") + ": " + child.Name + ". Everybody is well.");
        }

        private static bool IsTaken(Family family, string name) => family.Relatives.Exists(item => !item.IsGone && item.Name == name && (item.Tie == FamilyTie.Child || item.Tie == FamilyTie.Married || item.Tie == FamilyTie.Dating));

        // ---- What a person can decide ----------------------------------------------------------------------

        /// <summary>Between somebody's death and the choice who carries on, and after the last one died, nothing else can be done.</summary>
        private bool MayNotAct(Person person, Command command, out string message)
        {
            message = "";
            if (person.IsGone) message = "This life is over. Start a new run to play on.";
            else if (HasFamilies && !(command is ContinueAs) && FamilyOf(person.Actor).IsWaiting) message = "First choose who carries on.";
            else if (person.IsMinor && (command is ApplyForJob || command is WorkShift || command is PlanSideWork || command is TakeLoan || command is OpenCard || command is ChooseLiving || command is BorrowFromBank || command is AskOut || command is PlanChild || command is MoveToCity || command is TakeTrip))
                message = "You can do that when you are 18. Until then your guardian looks after everyday life.";
            else if (person.Trip.IsOn && (command is WorkShift)) message = "You are away from home. You can work again when you are back.";
            return message.Length > 0;
        }

        private CommandCode ApplyToFamily(Person person, FamilyCommand command, out string message)
        {
            if (!HasFamilies) return Deny("There are no families in this world.", out message);
            Family family = FamilyOf(person.Actor);
            CommandCode code;
            switch (command)
            {
                case AskOut c: code = Ask(family, person, c, out message); break;
                case SayGender c: code = Say(family, person, c, out message); break;
                case GoOut c: code = SpendTime(family, person, c, out message); break;
                case StopDating _: code = Stop(family, person, out message); break;
                case Marry c: code = Wed(family, person, c, out message); break;
                case PlanChild c: code = Expect(family, person, c, out message); break;
                case RenameChild c: code = Rename(family, c, out message); break;
                case ChooseSchool c: code = Choose(family, c, out message); break;
                case ChooseCollege c: code = Choose(family, c, out message); break;
                case SetFamilyHours c: code = CodeOf(_life.SetFamilyHours(person, c.WeeklyHours, out message)); break;
                case ChooseHeir c: code = Choose(family, c, out message); break;
                case ContinueAs c: code = Continue(family, person, c.Number, out message); break;
                case MakeLivingTrust _: code = MakeTrust(family, person, out message); break;
                case OpenTrust c: code = Open(family, person, c, out message); break;
                case GiveToTrust c: code = Give(family, person, c, out message); break;
                case SetTrust c: code = Change(family, c, out message); break;
                case TakeFromTrust c: code = Take(family, person, c, out message); break;
                default: return Deny("This version of the game does not know that action.", out message, CommandCode.UnknownCommand);
            }
            if (code == CommandCode.Accepted && !family.IsWaiting) Refresh(family, person);
            AnnounceNotices();
            return code;
        }

        /// <summary>The odds that somebody says yes, shown before asking.</summary>
        public Fix ChanceOfYes(Person person, Relative candidate) =>
            Fix.Clamp(Fix.Ratio(45, 100) + person.Skills.Negotiation * Fix.Ratio(2, 1_000) + (person.Reputation - Fix.FromInt(50)) * Fix.Ratio(3, 1_000) + (person.Energy - Fix.FromInt(50)) * Fix.Ratio(2, 1_000)
                - Fix.Ratio(Math.Abs(candidate.AgeOn(Today) - person.AgeOn(Today)), 100), Fix.Ratio(25, 100), Fix.Ratio(90, 100));

        /// <summary>Only for games saved before this was known. What is there stays: nobody's marriage or dating ends by it.</summary>
        private CommandCode Say(Family family, Person person, SayGender command, out string message)
        {
            if (command.Gender != Gender.Man && command.Gender != Gender.Woman) return Deny("Choose man or woman.", out message, CommandCode.OutOfRange);
            string noun = command.Gender == Gender.Man ? "man" : "woman";
            if (command.Number == 0)
            {
                if (family.Gender != Gender.Unknown) return Deny("That is known already.", out message);
                family.Gender = command.Gender;
                family.Candidates.RemoveAll(item => item.Gender == command.Gender);
                if (family.Partner == null && !person.IsMinor) MeetMore(family, person);
                message = "You are a " + noun + ".";
                return CommandCode.Accepted;
            }
            if (!FindChild(family, command.Number, out Relative child, out message)) return CommandCode.NotAvailable;
            if (child.Gender != Gender.Unknown) return Deny("That is known already.", out message);
            child.Gender = command.Gender;
            message = child.Name + " is your " + (command.Gender == Gender.Man ? "son" : "daughter") + ".";
            return CommandCode.Accepted;
        }

        private CommandCode Ask(Family family, Person person, AskOut command, out string message)
        {
            Relative? found = family.Candidates.Find(item => item.Number == command.Number);
            if (family.Partner is Relative now) return Deny("You are already with " + now.Name + ".", out message);
            if (family.Gender == Gender.Unknown) return Deny("First say on the Family page if you are a man or a woman.", out message);
            if (found == null) return Deny("You have not met them this month.", out message);
            family.Candidates.Remove(found);
            if (!_familyRng!.Chance(ChanceOfYes(person, found)))
            {
                message = found.Name + " said no, kindly. You meet new people every month.";
                return CommandCode.Accepted;
            }
            found.Tie = FamilyTie.Dating;
            found.Since = Today;
            found.Closeness = Fix.FromInt(30);
            family.Relatives.Add(found);
            family.Candidates.Clear();
            family.ColdMonths = 0;
            MakeTime(family, person);
            message = found.Name + " said yes. You are dating now.";
            return CommandCode.Accepted;
        }

        /// <summary>The first day on which the family can go out together again.</summary>
        public GameDate NextOuting(Family family) => family.LastOuting.AddDays(DaysBetweenOutings);

        private CommandCode SpendTime(Family family, Person person, GoOut command, out string message)
        {
            FamilyEvent? outing = FamilyRules.FindOuting(command.Outing);
            if (outing == null) return Deny("That does not exist.", out message);
            if (!family.Relatives.Exists(IsNear)) return Deny("There is nobody to go with yet.", out message);
            if (Today < NextOuting(family)) return Deny("You were out together this week. Next time from " + NextOuting(family).Words + ".", out message);
            CommandCode code = CodeOf(_life.BuyForFamily(person, AtToday(outing.Cost), out message));
            if (code != CommandCode.Accepted) return code;
            family.LastOuting = Today;
            foreach (Relative item in family.Relatives)
            {
                if (IsNear(item)) item.Closeness = LifeEngine.Grow(item.Closeness, Fix.FromInt(outing.Closeness));
            }
            message = outing.Name + ": time well spent.";
            return CommandCode.Accepted;
        }

        private CommandCode Stop(Family family, Person person, out string message)
        {
            Relative? partner = family.Partner;
            if (partner == null) return Deny("You are not dating anyone.", out message);
            if (partner.Tie == FamilyTie.Married) return Deny("You are married.", out message);
            family.Relatives.Remove(partner);
            MeetPeople(family, person);
            message = "You and " + partner.Name + " are no longer dating.";
            return CommandCode.Accepted;
        }

        /// <summary>Why these two cannot marry yet, or empty.</summary>
        public string WhyNotMarry(Family family)
        {
            Relative? partner = family.Partner;
            if (partner == null) return "You are not dating anyone.";
            if (partner.Tie == FamilyTie.Married) return "You are already married.";
            if (Today.DayNumber - partner.Since.DayNumber < DaysToMarry) return "It is early. You can marry from " + partner.Since.AddDays(DaysToMarry).Words + ".";
            return partner.Closeness < Fix.FromInt(ClosenessToMarry) ? "You are not close enough yet. It takes a closeness of " + ClosenessToMarry + "." : "";
        }

        private CommandCode Wed(Family family, Person person, Marry command, out string message)
        {
            message = WhyNotMarry(family);
            if (message.Length > 0) return CommandCode.NotAvailable;
            FamilyEvent? wedding = FamilyRules.FindWedding(command.Wedding);
            if (wedding == null) return Deny("That does not exist.", out message);
            CommandCode code = CodeOf(_life.BuyForFamily(person, AtToday(wedding.Cost), out message));
            if (code != CommandCode.Accepted) return code;
            Relative partner = family.Partner!;
            partner.Tie = FamilyTie.Married;
            partner.Since = Today;
            partner.Closeness = LifeEngine.Grow(partner.Closeness, Fix.FromInt(wedding.Closeness));
            family.WasMarried = true;
            message = "You and " + partner.Name + " are married. Congratulations.";
            return CommandCode.Accepted;
        }

        /// <summary>Why no baby can come, or empty. Adopting is always possible until the family is full.</summary>
        public string WhyNoChild(Family family, Person person, bool adopt)
        {
            if (person.IsMinor) return "You can do that when you are 18.";
            if (family.IsExpecting) return "A child is already on the way.";
            if (family.Relatives.FindAll(item => item.Tie == FamilyTie.Child && !item.IsGone).Count >= Family.MostChildren) return "Your home is full with " + Family.MostChildren + " children.";
            if (adopt) return "";
            Relative? partner = family.Partner;
            if (partner == null || partner.Tie != FamilyTie.Married) return "For a baby you need to be married. You can also adopt.";
            return Math.Min(partner.AgeOn(Today), person.AgeOn(Today)) > OldestForBaby ? "You are both past the age for a baby. You can adopt." : "";
        }

        private CommandCode Expect(Family family, Person person, PlanChild command, out string message)
        {
            message = WhyNoChild(family, person, command.Adopt);
            if (message.Length > 0) return CommandCode.NotAvailable;
            string boy = command.BoyName.Trim(), girl = command.GirlName.Trim();
            if (boy.Length > 0 && !IsGoodName(family, boy, out message)) return CommandCode.OutOfRange;
            if (girl.Length > 0 && !IsGoodName(family, girl, out message)) return CommandCode.OutOfRange;
            CommandCode code = CodeOf(_life.BuyForFamily(person, AtToday(command.Adopt ? FamilyRules.AdoptionCost : FamilyRules.BirthCost), out message));
            if (code != CommandCode.Accepted) return code;
            family.IsExpecting = true;
            family.ExpectsAdopted = command.Adopt;
            family.ExpectedBoy = boy;
            family.ExpectedGirl = girl;
            family.ArrivesOn = Today.AddDays(command.Adopt ? FamilyRules.AdoptionDays : FamilyRules.BirthDays);
            message = command.Adopt ? "The adoption is under way. Your child comes home around " + family.ArrivesOn.Words + "." : "You are expecting a baby around " + family.ArrivesOn.Words + ".";
            return CommandCode.Accepted;
        }

        private static bool IsGoodName(Family family, string name, out string message)
        {
            message = name.Length == 0 || name.Length > Family.LongestName ? "Choose a name of 1 to " + Family.LongestName + " letters." : IsTaken(family, name) ? "Somebody in the family already has that name." : "";
            return message.Length == 0;
        }

        private CommandCode Rename(Family family, RenameChild command, out string message)
        {
            if (!FindChild(family, command.Number, out Relative child, out message)) return CommandCode.NotAvailable;
            if (child.AgeOn(Today) >= LifeEngine.GrownUp) return Deny(child.Name + " is grown up and keeps their name.", out message);
            string name = command.Name.Trim();
            if (name == child.Name) return Deny("That is already the name.", out message);
            if (!IsGoodName(family, name, out message)) return CommandCode.OutOfRange;
            child.Name = name;
            message = "The name is now " + name + ".";
            return CommandCode.Accepted;
        }

        private static bool FindChild(Family family, int number, out Relative child, out string message)
        {
            Relative? found = family.Find(number);
            bool ok = found != null && !found.IsGone && found.Tie == FamilyTie.Child;
            child = found!;
            message = ok ? "" : "You have no such child.";
            return ok;
        }

        private CommandCode Choose(Family family, ChooseSchool command, out string message)
        {
            if (!FindChild(family, command.Number, out Relative child, out message)) return CommandCode.NotAvailable;
            SchoolInfo? school = FamilyRules.FindSchool(command.School);
            if (school == null || child.AgeOn(Today) >= LifeEngine.GrownUp) return Deny("That is not possible.", out message);
            child.School = school.Id;
            message = child.Name + ": " + LowerFirst(school.Name) + (school.Monthly > Money.Zero ? ", " + AtToday(school.Monthly) + " a month" : "") + (child.AgeOn(Today) < 5 ? ", from the age of 5." : ".");
            return CommandCode.Accepted;
        }

        private CommandCode Choose(Family family, ChooseCollege command, out string message)
        {
            if (!FindChild(family, command.Number, out Relative child, out message)) return CommandCode.NotAvailable;
            SchoolInfo? college = FamilyRules.FindCollege(command.College);
            if (college == null || (child.AgeOn(Today) >= LifeEngine.GrownUp && (child.StudyMonths == 0 || college.Months == 0))) return Deny(child.Name + " has already decided.", out message);
            if (child.StudyMonths > 0) child.StudyMonths = Math.Max(1, child.StudyMonths * college.Months / CollegeOf(child).Months);
            child.College = college.Id;
            message = child.Name + ": " + LowerFirst(college.Name) + (college.Monthly > Money.Zero ? ", " + AtToday(college.Monthly) + " a month" : "") + (child.StudyMonths > 0 ? "." : ", from the age of 18.");
            return CommandCode.Accepted;
        }

        private CommandCode Choose(Family family, ChooseHeir command, out string message)
        {
            if (!FindChild(family, command.Number, out Relative child, out message)) return CommandCode.NotAvailable;
            family.Heir = child.Number;
            message = "Your will names " + child.Name + ".";
            return CommandCode.Accepted;
        }
    }
}
