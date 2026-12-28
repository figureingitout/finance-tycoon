using System;
using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Content
{
    /// <summary>Reads the stories that can happen to companies, with every headline.</summary>
    internal static class StoriesPack
    {
        private const int LongestHeadline = 110;

        public static StoriesSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new StoriesSettings
            {
                PerYear = file.Rate("stories_per_year", 0m, 6m), TakeoversPerYear = file.Rate("takeovers_per_year", 0m, 1m),
                TalkIsRight = file.Rate("talk_is_right", 0.5m, 0.95m), CrowdTrustsTalk = file.Rate("crowd_trusts_talk", 0.5m, 0.95m),
                ReportIsRight = file.Rate("report_is_right", 0.5m, 0.95m), CrowdTrustsReport = file.Rate("crowd_trusts_report", 0.5m, 0.95m),
                Strong = file.Rate("strong_ends_well", 0m, 0.2m), CrowdSeesStrong = file.Rate("crowd_sees_strong", 0m, 0.2m),
                Weak = file.Rate("weak_ends_badly", 0m, 0.2m), CrowdSeesWeak = file.Rate("crowd_sees_weak", 0m, 0.2m),
            };
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("stories", 1, 100))
            {
                var story = new StorySettings { Id = item.NewId("id", ids), Title = item.Text("title"), Next = item.Text("next"), Weight = item.Rate("weight", 0m, 100m) };
                story.First = item.Rate("first", -0.2m, 0.2m);
                story.Swing = item.Rate("swing", 0.01m, 0.5m);
                story.GoodChance = item.Rate("good_chance", 0.25m, 0.75m);
                string effect = item.Text("effect");
                story.Effect = effect == "outlook" ? StoryEffect.Outlook : effect == "growth" ? StoryEffect.Growth : effect == "sales" ? StoryEffect.Sales : StoryEffect.Deal;
                if (story.Effect == StoryEffect.Deal && effect != "deal") item.Problem("effect", "must be outlook, growth, sales or deal");
                Range(item, "beats", 0, 6, out story.FewestBeats, out story.MostBeats);
                Range(item, "days", 1, 60, out story.FewestDays, out story.MostDays);
                if (item.Has("sectors"))
                {
                    foreach (string sector in item.Texts("sectors"))
                    {
                        Sector? found = CompaniesPack.SectorNamed(sector);
                        if (found == null) item.Problem("sectors", "has \"" + sector + "\", which is not a sector");
                        else story.Sectors.Add(found.Value);
                    }
                }
                if (item.Has("min_research")) story.LeastResearch = item.Rate("min_research", 0m, 1m);
                if (item.Has("only_weak")) story.OnlyWeak = item.Flag("only_weak");
                if (item.Has("needs_board")) story.NeedsBoard = item.Flag("needs_board");
                if (item.Has("rival")) story.HasRival = item.Flag("rival");
                if (story.Effect == StoryEffect.Deal && !story.HasRival) item.Problem("effect", "deal needs \"rival\": true, because somebody must be buying");
                if (story.Effect == StoryEffect.Sales && !story.HasRival) item.Problem("effect", "sales needs \"rival\": true, because one wins what the other loses");
                story.Start = Headlines(item, "start", story.HasRival);
                story.GoodTalk = Headlines(item, "good_talk", story.HasRival);
                story.GoodReport = Headlines(item, "good_report", story.HasRival);
                story.BadTalk = Headlines(item, "bad_talk", story.HasRival);
                story.BadReport = Headlines(item, "bad_report", story.HasRival);
                story.GoodEnd = Headlines(item, "good_end", story.HasRival);
                story.BadEnd = Headlines(item, "bad_end", story.HasRival);
                item.RejectUnknownFields();
                all.Stories.Add(story);
            }
            all.CrazeBegins = Headlines(file, "craze_begins", false);
            all.CrazeEnds = Headlines(file, "craze_ends", false);
            file.RejectUnknownFields();
            return all;
        }

        internal static void Range(FieldReader item, string field, int low, int high, out int fewest, out int most)
        {
            List<int> two = item.WholeNumbers(field, 2, 2, low, high);
            fewest = two.Count == 2 ? two[0] : low;
            most = two.Count == 2 ? two[1] : high;
        }

        private static List<string> Headlines(FieldReader item, string field, bool rival)
        {
            List<string> texts = item.Texts(field);
            foreach (string text in texts)
            {
                string plain = text.Replace("{0}", "");
                if (rival) plain = plain.Replace("{1}", "");
                if (text.IndexOf("{0}", StringComparison.Ordinal) < 0) item.Problem(field, "has a headline without {0}, the company: " + text);
                else if (plain.IndexOf('{') >= 0 || plain.IndexOf('}') >= 0) item.Problem(field, "may only use {0}" + (rival ? " and {1}" : "") + ": " + text);
                else if (text.Length > LongestHeadline) item.Problem(field, "has a headline of " + text.Length + " letters, above the " + LongestHeadline + " limit: " + text);
            }
            return texts;
        }
    }
}
