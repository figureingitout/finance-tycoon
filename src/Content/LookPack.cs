using System.Collections.Generic;
using Tycoon.Sim.Companies;

namespace Tycoon.Content
{
    /// <summary>Which picture belongs to what in an era. It never touches the simulation.</summary>
    public sealed class EraLook
    {
        private readonly SortedDictionary<string, string> _buildings = new SortedDictionary<string, string>(System.StringComparer.Ordinal);

        /// <summary>The kinds of building there is a picture of.</summary>
        public static readonly IReadOnlyList<string> Kinds = new[] { "tower", "bank", "plant", "campus", "store", "depot" };

        /// <summary>The name of the picture of a company's headquarters.</summary>
        public string Building(string company, Sector sector) => "hq-" + (_buildings.TryGetValue(company, out string? kind) ? kind : UsualFor(sector));

        /// <summary>For companies that joined later.</summary>
        private static string UsualFor(Sector sector)
        {
            switch (sector)
            {
                case Sector.Technology:
                case Sector.HealthCare: return "campus";
                case Sector.Financials: return "bank";
                case Sector.ConsumerDiscretionary:
                case Sector.ConsumerStaples: return "store";
                case Sector.Energy:
                case Sector.Materials:
                case Sector.Utilities: return "plant";
                case Sector.Industrials: return "depot";
                default: return "tower";
            }
        }

        internal static EraLook? Read(IPackFiles files, string name, CompaniesSettings? companies, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var look = new EraLook();
            var seen = new HashSet<string>();
            foreach (FieldReader item in file.Items("buildings", 1, 500))
            {
                string company = item.NewId("company", seen);
                string kind = item.Text("looks_like");
                bool known = false;
                foreach (string one in Kinds) known |= one == kind;
                if (kind.Length > 0 && !known) item.Problem("looks_like", "must be one of: " + string.Join(", ", Kinds));
                if (company.Length > 0 && companies != null && !companies.Companies.Exists(c => c.Id == company)) item.Problem("company", "is not a company in this pack");
                item.RejectUnknownFields();
                if (company.Length > 0) look._buildings[company] = kind;
            }
            if (companies != null)
            {
                foreach (CompanySettings company in companies.Companies)
                {
                    if (!look._buildings.ContainsKey(company.Id)) file.Problem("buildings", "has no building for " + company.Id);
                }
            }
            file.RejectUnknownFields();
            return look;
        }
    }
}
