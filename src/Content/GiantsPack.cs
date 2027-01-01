using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads the projects that take years: their steps, what can go wrong, and the sports leagues.</summary>
    internal static class GiantsPack
    {
        public static GiantsSettings? Read(IPackFiles files, string name, GoodsSettings? goods, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new GiantsSettings { AnswerDays = file.WholeNumber("answer_days", 7, 365), Unfinished = file.Rate("unfinished", 0m, 1m), GrowsMonths = file.WholeNumber("grows_months", 4, 120) };
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("kinds", 1, 20))
            {
                var kind = new GiantKind
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), Noun = item.Text("noun"), About = item.Text("about"), FirstName = item.Text("first_name"),
                    NeedsSea = item.Has("needs_sea") && item.Flag("needs_sea"), IsTeam = item.Has("is_team") && item.Flag("is_team"), SellingFee = item.Rate("selling_fee", 0m, 0.3m),
                };
                if (kind.FirstName.Length > GameWorld.LongestGiantName) item.Problem("first_name", "can have up to " + GameWorld.LongestGiantName + " letters");
                var steps = new HashSet<string>();
                foreach (FieldReader step in item.Items("steps", 1, 10)) kind.Steps.Add(ReadStep(step, steps, goods));
                if (kind.IsTeam && (kind.Steps.Count != 2 || kind.Steps[0].Months != 0 || kind.Steps[1].Months == 0)) item.Problem("steps", "of a team must be a place in the league that is bought at once, and a stadium");
                var troubles = new HashSet<string>();
                foreach (FieldReader trouble in item.Items("troubles", 0, 40)) kind.Troubles.Add(ReadTrouble(trouble, troubles, steps, kind));
                item.RejectUnknownFields();
                all.Kinds.Add(kind);
            }
            FieldReader? league = file.Section("league");
            if (league != null) ReadLeague(league, all.League);
            file.RejectUnknownFields();
            return all;
        }

        private static GiantStep ReadStep(FieldReader item, HashSet<string> ids, GoodsSettings? goods)
        {
            var step = new GiantStep
            {
                Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Done = item.Text("done"), Price = item.Amount("price", 1_000_000m, 10_000_000_000_000m), Months = item.WholeNumber("months", 0, 240),
                Earns = Sum(item, "earns"), Keep = Sum(item, "keep"), Worth = item.Rate("worth", 0m, 1.5m), Growth = Part(item, "growth", 0.1m), Trouble = Part(item, "trouble", 0.5m), Swing = Part(item, "swing", 20m),
                Fame = Points(item, "fame", 60), Comfort = Points(item, "comfort", 20), Rest = Points(item, "rest", 60), Party = Sum(item, "party"), PartyFame = Points(item, "party_fame", 40),
            };
            if (step.Party > Money.Zero != step.PartyFame > 0) item.Problem("party", "and party_fame belong together");
            var plans = new HashSet<string>();
            foreach (FieldReader plan in item.Items("plans", 1, 4))
            {
                step.Plans.Add(new GiantPlan
                {
                    Id = plan.NewId("id", plans), Name = plan.Text("name"), About = plan.Text("about"), Price = Times(plan, "price", 5m), Months = Times(plan, "months", 5m), Earns = Times(plan, "earns", 5m), Trouble = Times(plan, "trouble", 5m), Size = Times(plan, "size", 5m),
                });
                plan.RejectUnknownFields();
            }
            if (item.Has("materials"))
            {
                FieldReader? materials = item.Section("materials");
                if (materials != null)
                {
                    foreach (string good in materials.Names())
                    {
                        int at = goods == null ? 0 : goods.Goods.FindIndex(other => other.Id == good);
                        if (at < 0) materials.Problem(good, "is not one of the goods");
                        step.Materials.Add(new GiantMaterial { Good = at, Share = materials.Rate(good, 0.001m, 0.5m) });
                    }
                    materials.RejectUnknownFields();
                }
            }
            item.RejectUnknownFields();
            return step;
        }

        private static GiantTrouble ReadTrouble(FieldReader item, HashSet<string> ids, HashSet<string> steps, GiantKind kind)
        {
            var trouble = new GiantTrouble { Id = item.NewId("id", ids), Title = item.Text("title"), Text = item.Text("text") };
            if (item.Has("steps")) trouble.Steps.AddRange(item.Texts("steps"));
            foreach (string step in trouble.Steps) if (!steps.Contains(step)) item.Problem("steps", "names \"" + step + "\", which is not one of the steps");
            if (trouble.Steps.Count == 0 && !kind.IsTeam) item.Problem("steps", "must say when this can happen");
            foreach (FieldReader part in item.Items("answers", 2, 4))
            {
                var answer = new GiantAnswer
                {
                    Name = part.Text("name"), About = part.Text("about"), Cost = part.Has("cost") ? part.Rate("cost", trouble.Steps.Count == 0 ? -1m : 0m, 1m) : Fix.Zero, Months = Points(part, "months", 36),
                    Strength = part.Has("strength") ? part.WholeNumber("strength", -30, 30) : 0, Fans = part.Has("fans") ? part.WholeNumber("fans", -30, 30) : 0,
                };
                if (part.Has("risk"))
                {
                    answer.Risk = part.Rate("risk", 0.01m, 1m);
                    answer.Again = part.Rate("again", 0.01m, 0.9m);
                    answer.LaterMonths = part.WholeNumber("later_months", 1, 60);
                    answer.Later = part.Text("later");
                    answer.Luck = part.Text("luck");
                    if (trouble.Steps.Count == 0) part.Problem("risk", "is only for work on a step");
                }
                part.RejectUnknownFields();
                trouble.Answers.Add(answer);
            }
            if (trouble.Answers.Count > 0 && trouble.Answers[trouble.Answers.Count - 1].Cost > Fix.Zero) item.Problem("answers", "must end with one that costs nothing");
            item.RejectUnknownFields();
            return trouble;
        }

        private static void ReadLeague(FieldReader item, LeagueSettings league)
        {
            league.Teams = item.WholeNumber("teams", 8, 60);
            league.Last = item.WholeNumber("last", 2, 32);
            if ((league.Last & (league.Last - 1)) != 0 || league.Last >= league.Teams) item.Problem("last", "must be 2, 4, 8, 16 or 32, and fewer than the teams");
            league.Television = item.Amount("television", 1m, 100_000_000_000m);
            league.Gate = item.Amount("gate", 1m, 100_000_000_000m);
            league.Fans = item.Amount("fans", 1m, 100_000_000_000m);
            league.Payroll = item.Amount("payroll", 1m, 100_000_000_000m);
            league.Staff = item.Amount("staff", 1m, 100_000_000_000m);
            league.Title = item.Amount("title", 1m, 100_000_000_000m);
            league.PayLevels.AddRange(item.Rates("pay_levels", 4, 0.1m, 5m));
            league.Strengths.AddRange(item.Rates("strengths", 4, 1m, 99m));
            league.TicketLevels.AddRange(item.Rates("ticket_levels", 4, 0.1m, 5m));
            league.Trouble = item.Rate("trouble", 0m, 1m);
            var ids = new HashSet<string>();
            foreach (FieldReader part in item.Items("sports", 1, 12))
            {
                var sport = new Sport
                {
                    Id = part.NewId("id", ids), Name = part.Text("name"), Ground = part.Text("ground"), Size = part.Rate("size", 0.1m, 10m), StartMonth = part.WholeNumber("start_month", 1, 12), Weeks = part.WholeNumber("weeks", 4, 40), Games = part.WholeNumber("games", 4, 200),
                    HasTies = part.Has("ties") && part.Flag("ties"),
                };
                sport.Names.AddRange(part.Texts("names"));
                foreach (string name in sport.Names) if (name.Length > GameWorld.LongestGiantName) part.Problem("names", "can have up to " + GameWorld.LongestGiantName + " letters");
                part.RejectUnknownFields();
                league.Sports.Add(sport);
            }
            item.RejectUnknownFields();
        }

        private static int Points(FieldReader item, string field, int most) => item.Has(field) ? item.WholeNumber(field, 1, most) : 0;
        private static Money Sum(FieldReader item, string field) => item.Has(field) ? item.Amount(field, 1m, 1_000_000_000_000m) : Money.Zero;
        private static Fix Part(FieldReader item, string field, decimal most) => item.Has(field) ? item.Rate(field, 0m, most) : Fix.Zero;
        private static Fix Times(FieldReader item, string field, decimal most) => item.Has(field) ? item.Rate(field, 0.1m, most) : Fix.One;
    }
}
