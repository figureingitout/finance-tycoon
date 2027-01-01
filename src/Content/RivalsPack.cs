using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads the people who race the player, and everything they can say.</summary>
    internal static class RivalsPack
    {
        private const int LongestLine = 120;

        /// <summary>In the order of <see cref="RivalCause"/>.</summary>
        private static readonly string[] Causes =
        {
            "hello", "passed_you", "you_passed", "won_auction", "lost_auction", "bought_it", "you_bought_theirs", "good_month", "bad_month", "milestone", "tower", "went_public", "ahead_this_year", "behind_this_year", "farewell",
            "market_rose", "market_fell", "chat", "thanks", "stung",
        };

        private static readonly RivalCause[] WithPlace = { RivalCause.WonAuction, RivalCause.LostAuction, RivalCause.BoughtIt, RivalCause.YouBoughtTheirs, RivalCause.Tower };
        private static readonly RivalCause[] WithAmount = { RivalCause.WonAuction, RivalCause.LostAuction, RivalCause.GoodMonth, RivalCause.BadMonth, RivalCause.Milestone };

        public static RivalsSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new RivalsSettings { SavesAMonth = file.Amount("saves_a_month", 0m, 1_000_000m) };
            var ids = new HashSet<string>();
            foreach (FieldReader item in file.Items("fields", 1, 10))
            {
                all.Fields.Add(new RivalField
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Growth = item.Rate("growth", -0.05m, 0.05m), Swing = item.Rate("swing", 0m, 0.2m), FollowsMarket = item.Rate("follows_market", 0m, 2m),
                    MostBuildings = item.WholeNumber("most_buildings", 1, 12),
                });
                item.RejectUnknownFields();
            }
            ids.Clear();
            foreach (FieldReader item in file.Items("styles", 1, 12))
            {
                var style = new RivalStyle { Id = item.NewId("id", ids), Name = item.Text("name"), About = item.Text("about"), Temper = item.Rate("temper", 0.1m, 3m), Sulks = item.Flag("sulks"), Tries = item.Rate("tries", 0m, 1m) };
                for (int i = 0; i < Causes.Length; i++) style.Lines.Add(Lines(item, Causes[i], (RivalCause)i));
                item.RejectUnknownFields();
                all.Styles.Add(style);
            }
            file.RejectUnknownFields();
            return all;
        }

        private static List<string> Lines(FieldReader item, string field, RivalCause cause)
        {
            List<string> lines = item.Texts(field);
            if (lines.Count < 2) item.Problem(field, "must have at least two lines, so that nobody repeats themselves");
            if (lines.Count > 60) item.Problem(field, "must have at most 60 lines");
            foreach (string line in lines)
            {
                if (line.Trim().Length == 0 || line.Length > LongestLine) item.Problem(field, "must hold lines of 1 to " + LongestLine + " letters");
                foreach (Match word in Regex.Matches(line, "\\{[^}]*\\}"))
                {
                    bool fits = word.Value == "{you}" || word.Value == "{city}" || (word.Value == "{place}" && Array.IndexOf(WithPlace, cause) >= 0) || (word.Value == "{amount}" && Array.IndexOf(WithAmount, cause) >= 0);
                    if (!fits) item.Problem(field, "has " + word.Value + ", which nobody fills in there");
                }
            }
            return lines;
        }
    }
}
