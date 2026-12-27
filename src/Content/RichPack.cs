using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>Reads the names and habits of the richest people in the world.</summary>
    internal static class RichPack
    {
        private const decimal LargestFortune = 5_000_000_000_000m;

        public static RichSettings? Read(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var rich = new RichSettings
            {
                Listed = file.WholeNumber("listed", 10, 200), Entry = file.Amount("entry", 1_000_000m, LargestFortune), PrivateFamilies = file.WholeNumber("private_families", 0, 100),
                PrivateLeast = file.Amount("private_least", 1_000_000m, LargestFortune), PrivateMost = file.Amount("private_most", 1_000_000m, LargestFortune),
                FollowsMarket = file.Rate("follows_market", 0m, 1.5m), PrivateGrowth = file.Rate("private_growth", -0.1m, 0.2m), PrivateSwing = file.Rate("private_swing", 0m, 0.2m),
                SellsPerYear = file.Rate("sells_per_year", 0m, 0.5m), SpendsPerYear = file.Rate("spends_per_year", 0m, 0.2m), EstateTax = file.Rate("estate_tax", 0m, 0.9m),
                NewcomersPerYear = file.Rate("newcomers_per_year", 0m, 1m), Adults = (long)file.WholeNumber("adults_in_millions", 1, 100_000) * 1_000_000,
            };
            if (rich.Entry > rich.PrivateLeast) file.Problem("entry", "must not be above private_least");
            if (rich.PrivateLeast > rich.PrivateMost) file.Problem("private_least", "must not be above private_most");
            Names(file, "first_names", rich.FirstNames);
            Names(file, "last_names", rich.LastNames);
            Names(file, "private_sources", rich.Sources);
            if (rich.PrivateFamilies > rich.LastNames.Count) file.Problem("private_families", "needs more last_names, because every family has its own");
            Parts(file, "families", rich.Families);
            Parts(file, "founders", rich.Founders);
            foreach (FieldReader item in file.Items("world", 2, 20))
            {
                var step = new WealthStep(item.Amount("worth", 1m, LargestFortune), item.Amount("people", 1m, 100_000_000_000m).Cents / 100);
                item.RejectUnknownFields();
                if (rich.Steps.Count > 0 && (step.Worth <= rich.Steps[rich.Steps.Count - 1].Worth || step.People >= rich.Steps[rich.Steps.Count - 1].People))
                    item.Problem("worth", "must rise from step to step, while people must fall");
                rich.Steps.Add(step);
            }
            if (rich.Steps.Count > 0 && rich.Steps[0].People >= rich.Adults * 95 / 100) file.Problem("adults_in_millions", "must leave room for people with less than the first step");
            if (rich.Steps.Count > 0 && rich.Steps[rich.Steps.Count - 1].People <= rich.Listed) file.Problem("listed", "must be fewer than the people in the last step of world");
            file.RejectUnknownFields();
            return rich;
        }

        private static void Names(FieldReader file, string field, List<string> into)
        {
            foreach (string text in file.Texts(field))
            {
                if (text.Trim().Length == 0 || text.Length > 40) file.Problem(field, "must hold names of 1 to 40 letters");
                else if (into.Contains(text)) file.Problem(field, "has \"" + text + "\" twice");
                else into.Add(text);
            }
        }

        private static void Parts(FieldReader file, string field, List<FamilyPart> into)
        {
            foreach (FieldReader item in file.Items(field, 1, 10))
            {
                var part = new FamilyPart { From = item.Amount("company_worth", 1m, 100_000_000_000_000m), Chance = item.Rate("chance", 0m, 1m), Least = item.Rate("least", 0m, 0.6m), Most = item.Rate("most", 0m, 0.6m) };
                item.RejectUnknownFields();
                if (part.Least > part.Most) item.Problem("least", "must not be above most");
                if (into.Count > 0 && part.From >= into[into.Count - 1].From) item.Problem("company_worth", "must fall from line to line");
                into.Add(part);
            }
        }
    }
}
