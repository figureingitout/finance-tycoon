using System.Collections.Generic;
using System.Text.RegularExpressions;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads the things that happen to the player, with every way to answer them and how each turns out.</summary>
    internal static class ChoicesPack
    {
        private const int LongestTitle = 40, LongestText = 320, LongestSays = 140, LongestLabel = 34, LongestDetail = 110, LongestReply = 180, LongestEnd = 240;
        private const int LongestWait = 2_000;

        private static readonly string[] Subjects = { "", "firm", "building", "let_building", "rival", "partner", "school_child", "grown_child" };

        public static ChoicesSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new ChoicesSettings { DaysToDecide = file.WholeNumber("days_to_decide", 5, 90), AgainAfterYears = file.WholeNumber("again_after_years", 1, 50) };
            (all.FirstFrom, all.FirstTo) = Days(file, "days_until_first");
            (all.BetweenFrom, all.BetweenTo) = Days(file, "days_between");
            var ids = new HashSet<string>();
            var from = new List<(FieldReader Item, string Then, string Story)>();
            foreach (FieldReader item in file.Items("stories", 1, 200))
            {
                ChoiceStory story = ReadStory(item, ids, from);
                all.Stories.Add(story);
            }
            foreach ((FieldReader item, string then, string id) in from)
            {
                ChoiceStory? next = all.Find(then);
                if (next == null || !next.OnlyLater) item.Problem("then", "must be the ID of a story with only_later");
                else if (next.About != ChoiceAbout.Nobody && next.About != all.Find(id)!.About) item.Problem("then", "leads to a story about something else");
            }
            foreach (ChoiceStory story in all.Stories)
                if (story.OnlyLater && !from.Exists(item => item.Then == story.Id)) file.Problem("stories", "has " + story.Id + ", which no other story leads to");
            file.RejectUnknownFields();
            return all;
        }

        private static (int, int) Days(FieldReader item, string field)
        {
            List<int> days = item.WholeNumbers(field, 2, 2, 1, LongestWait, false);
            if (days.Count != 2) return (1, 1);
            if (days[1] < days[0]) item.Problem(field, "must have the shorter time first");
            return (days[0], days[1]);
        }

        private static ChoiceStory ReadStory(FieldReader item, HashSet<string> ids, List<(FieldReader, string, string)> from)
        {
            var story = new ChoiceStory { Id = item.NewId("id", ids), OnlyLater = item.Has("only_later") && item.Flag("only_later") };
            FieldReader? needs = item.Has("needs") ? item.Section("needs") : null;
            if (needs != null)
            {
                if (needs.Has("worth_from")) story.WorthFrom = needs.Amount("worth_from", 0m, 1_000_000_000m);
                if (needs.Has("age_from")) story.AgeFrom = needs.WholeNumber("age_from", 18, 90);
                story.NeedsJob = needs.Has("job") && needs.Flag("job");
                foreach (string field in new[] { "owns", "family" })
                {
                    if (!needs.Has(field)) continue;
                    int about = System.Array.IndexOf(Subjects, needs.Text(field));
                    if (about < 1 || (about >= (int)ChoiceAbout.Partner) != (field == "family")) needs.Problem(field, "is not something a story can be about");
                    else story.About = (ChoiceAbout)about;
                }
                needs.RejectUnknownFields();
            }
            string subject = story.About == ChoiceAbout.Nobody ? "" : story.About == ChoiceAbout.Firm ? "{firm}" : story.About == ChoiceAbout.Rival ? "{rival}" : story.About == ChoiceAbout.Building || story.About == ChoiceAbout.LetBuilding ? "{place}" : "{relative}";
            var known = new List<string> { "{you}", "{name}", "{last}", "{full}", "{city}" };
            if (subject.Length > 0) known.Add(subject);

            // A story that goes on may still name the place it began at.
            if (story.OnlyLater) known.AddRange(new[] { "{stake}", "{place}", "{firm}" });
            var options = new List<FieldReader>(item.Items("options", 2, 3));
            bool costs = options.Exists(option => option.Has("cost")), gains = options.Exists(option => option.Has("gain"));
            var above = new List<string>(known);
            if (costs) above.Add("{cost}");
            if (gains) above.Add("{gain}");
            story.Title = Text(item, "title", LongestTitle, known);
            story.Text = Text(item, "text", LongestText, above);
            if (item.Has("says")) story.Says = Text(item, "says", LongestSays, known);
            foreach (FieldReader part in options)
            {
                var words = new List<string>(known);
                var option = new ChoiceOption();
                if (part.Has("cost"))
                {
                    option.Cost = Sum(part, "cost");
                    words.Add("{cost}");
                }
                if (part.Has("gain"))
                {
                    option.Gain = Sum(part, "gain");
                    words.Add("{gain}");
                    if (option.Cost != null) part.Problem("gain", "cannot be there together with a cost");
                }
                option.Label = Text(part, "label", LongestLabel, words);
                option.Detail = Text(part, "detail", LongestDetail, words);
                option.Reply = Text(part, "reply", LongestReply, words);
                option.Effects = Effects(part, story.About);
                if (part.Has("ends"))
                {
                    Fix total = Fix.Zero;
                    foreach (FieldReader end in part.Items("ends", 1, 4))
                    {
                        ChoiceEnd read = ReadEnd(end, story, option, known, from);
                        total += read.Chance;
                        option.Ends.Add(read);
                    }
                    if (total != Fix.One) part.Problem("ends", "must have chances that add up to 1");
                }
                part.RejectUnknownFields();
                story.Options.Add(option);
            }
            item.RejectUnknownFields();
            return story;
        }

        private static ChoiceEnd ReadEnd(FieldReader item, ChoiceStory story, ChoiceOption option, List<string> known, List<(FieldReader, string, string)> from)
        {
            var end = new ChoiceEnd { Chance = item.Rate("chance", 0.01m, 1m) };
            (end.DaysFrom, end.DaysTo) = Days(item, "days");
            var words = new List<string>(known);
            int amounts = 0;
            if (item.Has("back"))
            {
                end.Back = item.Rate("back", 0m, 10m);
                if (option.Cost == null && !story.OnlyLater) item.Problem("back", "needs a cost to come back");
                if (end.Back > Fix.Zero) words.Add("{back}");
                amounts++;
            }
            if (item.Has("gain"))
            {
                end.Gain = Sum(item, "gain");
                words.Add("{gain}");
                amounts++;
            }
            if (item.Has("bill"))
            {
                end.Bill = Sum(item, "bill");
                words.Add("{bill}");
                amounts++;
            }
            if (amounts > 1) item.Problem("text", "can only have one amount");
            end.Text = Text(item, "text", LongestEnd, words);
            string amount = end.Back > Fix.Zero ? "{back}" : end.Gain != null ? "{gain}" : end.Bill != null ? "{bill}" : "";
            if (amount.Length > 0 && !end.Text.Contains(amount) && end.Back != Fix.One) item.Problem("text", "must say how much money it is, with " + amount);
            if (item.Has("then"))
            {
                end.Then = item.Text("then");
                if (amounts > 0) item.Problem("then", "cannot be there together with money");
                from.Add((item, end.Then, story.Id));
            }
            end.Effects = Effects(item, story.About);
            item.RejectUnknownFields();
            return end;
        }

        private static ChoiceSum Sum(FieldReader item, string field)
        {
            var sum = new ChoiceSum();
            FieldReader? part = item.Section(field);
            if (part == null) return sum;
            sum.Share = part.Rate("share", 0m, 0.05m);
            sum.Least = part.Amount("least", 1m, 1_000_000m);
            sum.Most = part.Amount("most", 1m, 1_000_000_000m);
            if (sum.Most < sum.Least) part.Problem("most", "must not be less than the least");
            part.RejectUnknownFields();
            return sum;
        }

        private static ChoiceEffects Effects(FieldReader item, ChoiceAbout about)
        {
            var effects = new ChoiceEffects();
            FieldReader? part = item.Has("effects") ? item.Section("effects") : null;
            if (part == null) return effects;
            effects.Finance = Points(part, "finance", 0, 10);
            effects.Negotiation = Points(part, "negotiation", 0, 10);
            effects.Management = Points(part, "management", 0, 10);
            effects.Reputation = Points(part, "reputation", -10, 10);
            effects.Energy = Points(part, "energy", -30, 30);
            if (about >= ChoiceAbout.Partner) effects.Closeness = Points(part, "closeness", -15, 15);
            if (about == ChoiceAbout.Rival) effects.Rival = Points(part, "rival", -50, 50);
            if (about == ChoiceAbout.Firm)
            {
                if (part.Has("firm_reputation")) effects.FirmReputation = part.Rate("firm_reputation", -0.2m, 0.2m);
                if (part.Has("morale")) effects.Morale = part.Rate("morale", -0.2m, 0.2m);
            }
            if ((about == ChoiceAbout.Building || about == ChoiceAbout.LetBuilding) && part.Has("condition")) effects.Condition = part.Rate("condition", -0.2m, 0.2m);
            part.RejectUnknownFields();
            return effects;
        }

        private static int Points(FieldReader item, string field, int low, int high) => item.Has(field) ? item.WholeNumber(field, low, high) : 0;

        private static string Text(FieldReader item, string field, int longest, List<string> known)
        {
            string text = item.Text(field);
            if (text.Length > longest) item.Problem(field, "must have at most " + longest + " letters, and has " + text.Length);
            foreach (Match word in Regex.Matches(text, "\\{[^}]*\\}"))
                if (!known.Contains(word.Value)) item.Problem(field, "has " + word.Value + ", which nobody fills in there");
            return text;
        }
    }
}
