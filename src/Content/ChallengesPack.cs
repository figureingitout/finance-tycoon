using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads the challenges: runs with a hard beginning or narrow rules.</summary>
    internal static class ChallengesPack
    {
        private static readonly Dictionary<string, ChallengeGoal> Goals = new Dictionary<string, ChallengeGoal>
        {
            ["clear_debt"] = ChallengeGoal.ClearDebt, ["turn_around"] = ChallengeGoal.TurnAround, ["own_property"] = ChallengeGoal.OwnProperty,
        };

        public static ChallengesSettings? Read(IPackFiles files, string name, LifeSettings? life, FirmsSettings? firms, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new ChallengesSettings();
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("challenges", 1, 30))
            {
                var challenge = new ChallengeInfo { Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Start = item.Text("start"), Cash = item.Amount("cash", 0m, 1_000_000_000m) };
                challenge.Rules.AddRange(item.Texts("rules"));
                if (life != null && challenge.Start.Length > 0 && life.FindStart(challenge.Start) == null) item.Problem("start", "names \"" + challenge.Start + "\", which is not one of the backgrounds");
                string goal = item.Text("goal");
                if (Goals.TryGetValue(goal, out ChallengeGoal known)) challenge.Goal = known;
                else if (goal.Length > 0) item.Problem("goal", "must be one of: " + string.Join(", ", Goals.Keys));
                challenge.GoldDays = item.WholeNumber("gold_days", 1, 36_500);
                challenge.SilverDays = item.WholeNumber("silver_days", 1, 36_500);
                if (challenge.SilverDays <= challenge.GoldDays) item.Problem("silver_days", "must be above gold_days");
                if (challenge.Goal == ChallengeGoal.OwnProperty) challenge.Target = item.Amount("target", 1m, 1_000_000_000_000m);
                if (challenge.Goal == ChallengeGoal.ClearDebt) challenge.Debt = ReadDebt(item);
                if (challenge.Goal == ChallengeGoal.TurnAround) challenge.Business = ReadBusiness(item, firms);
                if (item.Has("allowed"))
                {
                    foreach (string area in item.Texts("allowed"))
                    {
                        if (area == area.ToLowerInvariant() && Enum.TryParse(area, true, out PlayArea part) && part != PlayArea.Other && Enum.IsDefined(typeof(PlayArea), part) && !char.IsDigit(area[0])) challenge.Allowed.Add(part);
                        else item.Problem("allowed", "has \"" + area + "\", which is not a part of the game");
                    }
                    challenge.NotAllowed = item.Text("not_allowed");
                }
                item.RejectUnknownFields();
                all.All.Add(challenge);
            }
            file.RejectUnknownFields();
            return all;
        }

        private static StartingDebt? ReadDebt(FieldReader item)
        {
            FieldReader? debt = item.Section("debt");
            if (debt == null) return null;
            var found = new StartingDebt
            {
                Name = debt.Text("name"), Amount = debt.Amount("amount", 1m, 1_000_000_000_000m), Rate = debt.Rate("rate", 0m, 0.30m), OfIncome = debt.Rate("of_income", 0m, 0.50m), LeastPayment = debt.Amount("least_payment", 1m, 1_000_000m),
            };
            debt.RejectUnknownFields();
            return found;
        }

        private static FailingBusiness? ReadBusiness(FieldReader item, FirmsSettings? firms)
        {
            FieldReader? business = item.Section("business");
            if (business == null) return null;
            var found = new FailingBusiness
            {
                Kind = business.Text("kind"), Sites = business.WholeNumber("sites", 1, 50), Quality = business.Rate("quality", 0.3m, 1.5m), Reputation = business.Rate("reputation", 0.3m, 1.5m), Morale = business.Rate("morale", 0.3m, 1.2m),
                Skill = business.Rate("skill", 0m, 1m), Price = business.Rate("price", 0.5m, 2m), Staff = business.Rate("staff", 0.4m, 1.3m), Debt = business.Rate("debt", 0m, 3m), Rate = business.Rate("rate", 0m, 0.30m),
                Cash = business.Rate("cash", 0m, 1m), GoodQuarters = business.WholeNumber("good_quarters", 1, Firm.ReportsKept),
            };
            FirmKind? kind = firms?.Find(found.Kind);
            if (firms != null && kind == null) business.Problem("kind", "names \"" + found.Kind + "\", which is not one of the kinds of business");
            else if (kind != null && found.Sites > kind.MostSites) business.Problem("sites", "is above the " + kind.MostSites + " that this kind can have at the start");
            business.RejectUnknownFields();
            return found;
        }
    }
}
