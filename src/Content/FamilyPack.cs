using System.Collections.Generic;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Core;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads what partners, children, growing old and trusts are like in an era.</summary>
    internal static class FamilyPack
    {
        private const decimal Most = 1_000_000_000m;

        public static FamilySettings? Read(IPackFiles files, string name, LifeSettings? life, AssetsSettings? assets, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var family = new FamilySettings
            {
                OwnHomeFits = file.WholeNumber("own_home_fits", 1, 100), PartnerShares = file.Rate("partner_shares", 0m, 0.5m),
                BirthCost = file.Amount("birth_cost", 0m, Most), BirthDays = file.WholeNumber("birth_days", 30, 1_000),
                AdoptionCost = file.Amount("adoption_cost", 0m, Most), AdoptionDays = file.WholeNumber("adoption_days", 30, 1_000), ChildCredit = file.Amount("child_credit", 0m, Most),
                CollegeCredential = file.Text("college_credential"), LivingTrustCost = file.Amount("living_trust_cost", 0m, Most), FamilyTrustCost = file.Amount("family_trust_cost", 0m, Most),
            };
            if (life != null && !life.Courses.Exists(course => course.Credential == family.CollegeCredential)) file.Problem("college_credential", "is not given by any course");
            Names(file, "men_names", family, family.MenNames);
            Names(file, "women_names", family, family.WomenNames);
            family.Likes.AddRange(file.Texts("likes"));
            if (family.Likes.Count == 0) file.Problem("likes", "needs at least one line");
            Events(file, "outings", family.Outings);
            Events(file, "weddings", family.Weddings);
            foreach (FieldReader item in file.Items("homes", 0, 20))
            {
                var home = new HomeSize(item.Text("id"), item.WholeNumber("fits", 1, 100));
                item.RejectUnknownFields();
                if (life != null && life.Living.Count > 0 && life.Living[0].Find(home.Home) == null) item.Problem("id", "is not a home in the life file");
                family.Homes.Add(home);
            }
            foreach (FieldReader item in file.Items("child_costs", 1, 18))
            {
                var cost = new AgeCost(item.WholeNumber("from_age", 0, 17), item.Amount("monthly", 0m, Most));
                item.RejectUnknownFields();
                if (family.ChildCosts.Count == 0 ? cost.FromAge != 0 : cost.FromAge <= family.ChildCosts[family.ChildCosts.Count - 1].FromAge) item.Problem("from_age", "must start at 0 and rise from line to line");
                family.ChildCosts.Add(cost);
            }
            Schools(file, "schools", family.Schools, false);
            Schools(file, "colleges", family.Colleges, true);
            if (family.Schools.Count > 0 && family.Schools[0].Monthly > Money.Zero) file.Problem("schools", "must start with a free one");
            if (family.Colleges.Count > 0 && family.Colleges[0].Months != 0) file.Problem("colleges", "must start with going to work, which takes 0 months");
            if (family.Colleges.FindAll(item => item.Monthly == Money.Zero && item.Months > 0).Count == 0) file.Problem("colleges", "needs one that costs the parents nothing");
            foreach (FieldReader item in file.Items("chance_to_die", 1, 40))
            {
                var step = new AgeStep(item.WholeNumber("age", 65, 130), item.Rate("yearly", 0m, 1m));
                item.RejectUnknownFields();
                if (family.ChanceToDie.Count > 0 && (step.Age <= family.ChanceToDie[family.ChanceToDie.Count - 1].Age || step.Yearly < family.ChanceToDie[family.ChanceToDie.Count - 1].Yearly))
                    item.Problem("age", "and yearly must rise from line to line");
                family.ChanceToDie.Add(step);
            }
            if (family.ChanceToDie.Count > 0 && family.ChanceToDie[family.ChanceToDie.Count - 1].Yearly != Fix.One) file.Problem("chance_to_die", "must end at 1");
            foreach (FieldReader item in file.Items("court_costs", 1, 10))
            {
                var step = new CostStep(item.Amount("from", 0m, 1_000_000_000_000m), item.Rate("rate", 0m, 0.2m));
                item.RejectUnknownFields();
                if (family.CourtCosts.Count == 0 ? step.From != Money.Zero : step.From <= family.CourtCosts[family.CourtCosts.Count - 1].From) item.Problem("from", "must start at 0 and rise from line to line");
                family.CourtCosts.Add(step);
            }
            foreach (FieldReader item in file.Items("trust_plans", 1, 10)) ReadPlan(item, family, assets);
            file.RejectUnknownFields();
            return family;
        }

        private static void Names(FieldReader file, string field, FamilySettings family, List<string> into)
        {
            foreach (string text in file.Texts(field))
            {
                if (text.Trim().Length == 0 || text.Length > Family.LongestName) file.Problem(field, "must hold names of 1 to " + Family.LongestName + " letters");
                else if (family.GenderOf(text) != Gender.Unknown) file.Problem(field, "has \"" + text + "\", which is in the lists already");
                else into.Add(text);
            }
            if (into.Count < 10) file.Problem(field, "needs at least 10 names");
        }

        private static void ReadPlan(FieldReader item, FamilySettings family, AssetsSettings? assets)
        {
            var ids = new List<string>();
            foreach (TrustPlan other in family.TrustPlans) ids.Add(other.Id);
            var plan = new TrustPlan { Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about") };
            Fix total = Fix.Zero;
            foreach (FieldReader part in item.Items("parts", 0, 5))
            {
                var found = new TrustPart(part.Text("fund"), part.Rate("share", 0.01m, 0.97m));
                part.RejectUnknownFields();
                total += found.Share;
                if (assets != null && !assets.Funds.Exists(fund => fund.Id == found.Fund)) part.Problem("fund", "is not a fund in the assets file");
                plan.Parts.Add(found);
            }
            if (total > Fix.Ratio(97, 100)) item.Problem("parts", "must leave at least 3% in cash");
            item.RejectUnknownFields();
            family.TrustPlans.Add(plan);
        }

        private static void Events(FieldReader file, string field, List<FamilyEvent> into)
        {
            var ids = new List<string>();
            foreach (FieldReader item in file.Items(field, 1, 12))
            {
                var found = new FamilyEvent { Id = item.NewId("id", ids), Name = item.Text("name"), Cost = item.Amount("cost", 0m, Most), Closeness = item.WholeNumber("closeness", 0, 50) };
                item.RejectUnknownFields();
                into.Add(found);
            }
        }

        private static void Schools(FieldReader file, string field, List<SchoolInfo> into, bool colleges)
        {
            var ids = new List<string>();
            foreach (FieldReader item in file.Items(field, 1, 10))
            {
                var school = new SchoolInfo
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Monthly = item.Amount("monthly", 0m, Most), Months = colleges ? item.WholeNumber("months", 0, 120) : 0,
                };
                FieldReader? teaches = item.Section("teaches");
                if (teaches != null)
                {
                    school.Teaches = new SkillSet { Finance = teaches.Rate("finance", 0m, 60m), Negotiation = teaches.Rate("negotiation", 0m, 60m), Management = teaches.Rate("management", 0m, 60m) };
                    teaches.RejectUnknownFields();
                }
                item.RejectUnknownFields();
                into.Add(school);
            }
        }
    }
}
