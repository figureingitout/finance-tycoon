using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads the events that can happen to the world, with every headline.</summary>
    internal static class EventsPack
    {
        /// <summary>Without the line of business or the city, which add up to 18 letters.</summary>
        private const int LongestHeadline = 95;

        public static EventsSettings? Read(IPackFiles files, string name, GoodsSettings? goods, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new EventsSettings
            {
                PerYear = file.Rate("events_per_year", 0m, 12m),
                TalkIsRight = file.Rate("talk_is_right", 0.5m, 0.95m), CrowdTrustsTalk = file.Rate("crowd_trusts_talk", 0.5m, 0.95m),
                ReportIsRight = file.Rate("report_is_right", 0.5m, 0.95m), CrowdTrustsReport = file.Rate("crowd_trusts_report", 0.5m, 0.95m),
            };
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("kinds", 1, 60)) all.Kinds.Add(ReadKind(item, ids, goods));
            if (all.Kinds.FindAll(kind => kind.IsRecession).Count != 1) file.Problem("kinds", "must have exactly one with \"recession\": true");
            file.RejectUnknownFields();
            return all;
        }

        private static EventSettings ReadKind(FieldReader item, HashSet<string> ids, GoodsSettings? goods)
        {
            var kind = new EventSettings { Id = item.NewId("id", ids), Title = item.Text("title"), Weight = item.Rate("weight", 0m, 100m) };
            if (item.Has("lasts")) kind.Lasts = item.Flag("lasts");
            if (item.Has("in_city")) kind.InCity = item.Flag("in_city");
            if (item.Has("sectors"))
            {
                foreach (string sector in item.Texts("sectors"))
                {
                    Sector? found = CompaniesPack.SectorNamed(sector);
                    if (found == null) item.Problem("sectors", "has \"" + sector + "\", which is not a sector");
                    else kind.Sectors.Add(found.Value);
                }
            }
            bool named = kind.InCity || kind.Sectors.Count > 0;
            if (kind.InCity && kind.Sectors.Count > 0) item.Problem("sectors", "cannot be used together with in_city");
            kind.Said = item.Text("said");
            Check(item, "said", kind.Said, named);
            string group = item.Text("group");
            int place = Array.IndexOf(Groups, group);
            if (place < 0) item.Problem("group", "must be one of " + string.Join(", ", Groups));
            else kind.Group = (EventGroup)(place + 1);
            kind.Effects = item.Texts("effects");
            foreach (FieldReader part in item.Items("targets", 0, 12))
            {
                var target = new EventTarget { Hit = part.Rate("hit", -0.5m, 0.5m), Swing = part.Rate("swing", -0.6m, 0.6m) };
                string of = part.Text("of");
                target.Picked = of == "picked";
                target.Sector = CompaniesPack.SectorNamed(of);
                if (target.Picked && kind.Sectors.Count == 0) part.Problem("of", "is picked, but there are no sectors to pick from");
                if (!target.Picked && target.Sector == null && of != "market") part.Problem("of", "must be market, picked or a sector");
                part.RejectUnknownFields();
                kind.Targets.Add(target);
            }
            if (item.Has("signs"))
            {
                kind.Begins = Headlines(item, "begins", named);
                kind.Signs = Stage(item, "signs", named);
            }
            else kind.Strikes = Headlines(item, "strikes", named);
            kind.Course = Stage(item, "course", named) ?? kind.Course;

            if (item.Has("recession")) kind.IsRecession = item.Flag("recession");
            if (kind.IsRecession && kind.Signs == null) item.Problem("recession", "needs \"signs\"");
            if (item.Has("spending")) kind.Spending = item.Rate("spending", -0.15m, 0.15m);
            if (item.Has("costs")) kind.Costs = item.Rate("costs", -0.05m, 0.05m);
            if (item.Has("hired")) kind.Hired = item.Rate("hired", -0.02m, 0.02m);
            if (item.Has("customers")) kind.Customers = item.Rate("customers", -0.5m, 0.5m);
            if (item.Has("worry")) kind.Worry = item.Rate("worry", 0m, 1m);
            if (kind.InCity)
            {
                kind.CityHit = item.Rate("city_hit", -0.4m, 0.4m);
                kind.CitySwing = item.Rate("city_swing", 0m, 0.5m);
                kind.CityJobs = item.Rate("city_jobs", -0.02m, 0.02m);
            }
            if (item.Has("goods"))
            {
                foreach (string id in item.Texts("goods"))
                {
                    int good = goods == null ? 0 : goods.Find(id);
                    if (good < 0) item.Problem("goods", "has \"" + id + "\", which is not a good");
                    else kind.Goods.Add(good);
                }
                kind.GoodsRegions = item.WholeNumber("goods_regions", 1, 4);
                kind.GoodsDays = item.WholeNumber("goods_days", 1, 180);
                kind.GoodsPart = item.Rate("goods_part", 0.01m, 0.9m);
            }
            if (item.Has("victims"))
            {
                StoriesPack.Range(item, "victims", 0, 10, out kind.FewestVictims, out kind.MostVictims);
                kind.VictimCost = item.Rate("victim_cost", 0m, 0.2m);
                kind.VictimText = item.Text("victim_text");
                if (kind.VictimText.IndexOf("{0}", StringComparison.Ordinal) < 0) item.Problem("victim_text", "needs {0}, the cost");
            }
            item.RejectUnknownFields();
            return kind;
        }

        private static readonly string[] Groups = { "economy", "industry", "technology", "property", "crime" };

        private static EventStageSettings? Stage(FieldReader item, string field, bool named)
        {
            FieldReader? part = item.Section(field);
            if (part == null) return null;
            var stage = new EventStageSettings { Chance = part.Rate("chance", 0.25m, 0.75m), Next = part.Text("next") };
            StoriesPack.Range(part, "beats", 0, 12, out stage.FewestBeats, out stage.MostBeats);
            StoriesPack.Range(part, "days", 1, 90, out stage.FewestDays, out stage.MostDays);
            stage.YesTalk = Headlines(part, "yes_talk", named);
            stage.YesReport = Headlines(part, "yes_report", named);
            stage.NoTalk = Headlines(part, "no_talk", named);
            stage.NoReport = Headlines(part, "no_report", named);
            stage.Yes = Headlines(part, "yes", named);
            stage.No = Headlines(part, "no", named);
            part.RejectUnknownFields();
            return stage;
        }

        private static List<string> Headlines(FieldReader item, string field, bool named)
        {
            List<string> texts = item.Texts(field);
            if (texts.Count == 0) item.Problem(field, "needs at least one headline");
            foreach (string text in texts) Check(item, field, text, named);
            return texts;
        }

        private static void Check(FieldReader item, string field, string text, bool named)
        {
            string plain = named ? text.Replace("{0}", "") : text;
            if (plain.IndexOf('{') >= 0 || plain.IndexOf('}') >= 0) item.Problem(field, (named ? "may only use {0}: " : "may not use { or }: ") + text);
            else if (text.Length > LongestHeadline) item.Problem(field, "has a headline of " + text.Length + " letters, above the " + LongestHeadline + " limit: " + text);
        }
    }
}
