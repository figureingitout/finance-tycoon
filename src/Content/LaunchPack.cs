using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>
    /// A list of companies that will join the stock market, as a .json file or as a .csv table with one company on each
    /// line. Players can write their own, so every problem names the file, the line and the limit.
    /// </summary>
    public sealed class LaunchPack
    {
        public const int Format = 1, MostEntries = 200;
        private const int LongestFile = 1_000_000;
        private const decimal Most = 5_000_000_000_000m;

        private static readonly string[] Numbers = { "valuation", "sold", "revenue", "net_margin", "growth", "cash", "debt", "price", "risk", "beta", "hype" };
        private static readonly string[] Words = { "id", "name", "ticker", "sector", "business", "list_date" };

        /// <summary>A small file that works, for players to start from.</summary>
        public const string Example =
            "# One company on each line. sold, net_margin and growth are shares: 0.25 means 25%. The last five columns may stay empty.\n" +
            "id,name,ticker,sector,business,list_date,valuation,sold,revenue,net_margin,growth,cash,debt,price,risk,beta,hype,uses\n" +
            "example_robots,Example Robots,EXRO,industrials,Robots for warehouses,2027-06-01,900000000,0.20,150000000,0.05,0.12,60000000,20000000,18,2,1.4,,chips 0.2; motors 0.1\n" +
            "example_snacks,Example Snacks,EXSN,consumer_staples,Snack bars,2027-09-01,300000000,0.25,200000000,0.06,0.04,20000000,30000000,,,,,\n";

        private LaunchPack(string name, List<LaunchEntry> entries)
        {
            Name = name;
            Entries = entries;
        }

        public string Name { get; }
        public List<LaunchEntry> Entries { get; }

        /// <summary>Reads one file. When anything is wrong, it lists every problem and returns null.</summary>
        public static LaunchPack? Read(IPackFiles files, string file, GoodsSettings goods, List<PackProblem> problems)
        {
            int before = problems.Count;
            IPackFiles source = files;
            if (file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
            {
                string? table = ReadTable(files, file, problems);
                if (table == null) return null;
                source = new OneFile(table);
            }
            FieldReader? pack = FieldReader.Open(source, file, problems, true);
            if (pack == null) return null;
            int format = pack.WholeNumber("format", 1, int.MaxValue);
            if (problems.Count == before && format != Format) pack.Problem("format", format + " is newer than this version of the game can read. Update the game, or set format to " + Format);
            if (problems.Count > before) return null;
            if (pack.Has("min_engine_version"))
            {
                int needs = pack.WholeNumber("min_engine_version", 1, 1_000_000);
                if (needs > GameWorld.EngineVersion) pack.Problem("min_engine_version", needs + " is above " + GameWorld.EngineVersion + ", which this game has. Update the game");
            }
            string name = pack.Text("name");
            List<LaunchEntry> entries = ReadEntries(pack, goods, 1);
            pack.RejectUnknownFields();
            return problems.Count > before ? null : new LaunchPack(name, entries);
        }

        internal static List<LaunchEntry> ReadEntries(FieldReader pack, GoodsSettings goods, int fewest)
        {
            var entries = new List<LaunchEntry>();
            var ids = new HashSet<string>();
            var names = new HashSet<string>();
            var tickers = new HashSet<string>();
            foreach (FieldReader item in pack.Items("launches", fewest, MostEntries))
            {
                var e = new LaunchEntry { Id = item.NewId("id", ids), Name = Short(item, "name", 40), Ticker = item.Text("ticker"), Sector = CompaniesPack.SectorOf(item), Business = Short(item, "business", 60), Date = item.Date("list_date") };
                if (e.Name.Length > 0 && !names.Add(e.Name)) item.Problem("name", e.Name + " is already used above");
                if (e.Ticker.Length > 0 && !Regex.IsMatch(e.Ticker, "^[A-Z]{1,5}$")) item.Problem("ticker", "must be 1 to 5 capital letters");
                else if (e.Ticker.Length > 0 && !tickers.Add(e.Ticker)) item.Problem("ticker", e.Ticker + " is already used above");
                e.Valuation = item.Amount("valuation", 20_000_000m, Most);
                e.Sold = item.Rate("sold", 0.02m, 0.60m);
                e.Revenue = item.Amount("revenue", 1_000_000m, Most);
                e.NetMargin = item.Rate("net_margin", -0.6m, 0.6m);
                e.Growth = item.Rate("growth", -0.05m, 0.30m);
                e.Cash = item.Amount("cash", 0m, Most);
                e.Debt = item.Amount("debt", 0m, Most);
                if (item.Has("price")) e.Price = item.Amount("price", 5m, 500m).Cents * 100;
                if (item.Has("risk")) e.Risk = item.Rate("risk", 0.5m, 4m);
                if (item.Has("beta")) e.Beta = item.Rate("beta", 0.1m, 4m);
                if (item.Has("hype")) e.Hype = item.Rate("hype", 0m, 3m);
                foreach (GoodShare use in GoodsPack.Shares(item, "uses", goods, 0.90m)) e.Uses.Add(new GoodUse(use.Good, use.Share));
                if (e.Revenue > Money.Zero && e.NetMargin != Fix.Zero && e.NetMargin < e.LowestMargin())
                    item.Problem("net_margin", e.NetMargin + " is a bigger loss than a company in this sector with this debt can grow out of. Use " + e.LowestMargin() + " or more");
                if (e.Revenue > Money.Zero && e.Valuation > e.Revenue * Fix.FromInt(400)) item.Problem("valuation", "is more than 400 times the revenue");
                if (e.Price > 0 && e.Valuation > Money.Zero && e.Valuation.Cents / (e.Price / 100) < 1_000_000) item.Problem("price", "leaves fewer than 1,000,000 shares. Use a lower price");
                item.RejectUnknownFields();
                entries.Add(e);
            }
            return entries;
        }

        private static string Short(FieldReader item, string field, int most)
        {
            string text = item.Text(field);
            if (text.Length > most) item.Problem(field, "has " + text.Length + " letters, above the " + most + " limit");
            foreach (char letter in text)
            {
                if (!char.IsControl(letter) && letter != '<' && letter != '>') continue;
                item.Problem(field, "has a sign that cannot be shown");
                break;
            }
            return text;
        }

        // ---- The table form --------------------------------------------------------------------------------

        /// <summary>Turns a table into the .json form with each company on the same line as before, so problems point to the right one.</summary>
        private static string? ReadTable(IPackFiles files, string file, List<PackProblem> problems)
        {
            string? text;
            try
            {
                text = files.Read(file);
            }
            catch (Exception error) when (error is System.IO.IOException || error is UnauthorizedAccessException)
            {
                problems.Add(new PackProblem(file, 0, "the file could not be read: " + error.Message));
                return null;
            }
            if (text == null || text.Length > LongestFile)
            {
                problems.Add(new PackProblem(file, 0, text == null ? "the file is missing" : "the file is too large"));
                return null;
            }
            string[] lines = text.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            string name = file.Substring(0, file.Length - 4);
            var json = new StringBuilder("{\"format\":" + Format + ",\"name\":" + JsonConvert.ToString(name) + ",\"launches\":[");
            List<string>? columns = null;
            int before = problems.Count;
            bool any = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) json.Append('\n');
                string line = lines[i];
                if (line.Trim(' ', ',', ';', '\t').Length == 0 || line.TrimStart()[0] == '#') continue;
                List<string>? cells = Cells(line);
                if (cells == null)
                {
                    problems.Add(new PackProblem(file, i + 1, "a quote is opened but not closed on this line"));
                    continue;
                }
                if (columns == null)
                {
                    columns = cells;
                    foreach (string column in cells)
                    {
                        if (column.Length > 0 && column != "uses" && Array.IndexOf(Numbers, column) < 0 && Array.IndexOf(Words, column) < 0)
                            problems.Add(new PackProblem(file, i + 1, "there is no column called " + column + ". Use: " + string.Join(", ", Words) + ", " + string.Join(", ", Numbers) + ", uses"));
                    }
                    if (problems.Count > before) return null;
                    continue;
                }
                if (cells.Count > columns.Count && cells.FindLastIndex(cell => cell.Length > 0) >= columns.Count)
                {
                    problems.Add(new PackProblem(file, i + 1, "has " + cells.Count + " cells, but there are " + columns.Count + " columns. Put text with a comma in quotes"));
                    continue;
                }
                if (any) json.Append(',');
                any = true;
                AddRow(json, columns, cells);
            }
            if (columns == null) problems.Add(new PackProblem(file, 1, "the first line must name the columns: " + string.Join(", ", Words) + ", " + string.Join(", ", Numbers) + ", uses"));
            else if (!any && problems.Count == before) problems.Add(new PackProblem(file, 1, "there is no company in the table"));
            json.Append("]}");
            return problems.Count > before ? null : json.ToString();
        }

        private static void AddRow(StringBuilder json, List<string> columns, List<string> cells)
        {
            json.Append('{');
            bool first = true;
            for (int i = 0; i < columns.Count && i < cells.Count; i++)
            {
                // An empty cell counts as a missing field, which is fine for the ones that may be left out.
                if (columns[i].Length == 0 || cells[i].Length == 0) continue;
                if (!first) json.Append(',');
                first = false;
                json.Append(JsonConvert.ToString(columns[i])).Append(':');
                if (columns[i] == "uses") AddUses(json, cells[i]);
                else if (Array.IndexOf(Numbers, columns[i]) >= 0 && IsNumber(cells[i], out string number)) json.Append(number);
                else json.Append(JsonConvert.ToString(cells[i]));
            }
            json.Append('}');
        }

        private static bool IsNumber(string cell, out string number)
        {
            number = "";
            if (!decimal.TryParse(cell.TrimStart('$'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out decimal value)) return false;
            number = value.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        /// <summary>Such as "chips 0.2; motors 0.1".</summary>
        private static void AddUses(StringBuilder json, string cell)
        {
            json.Append('{');
            bool first = true;
            foreach (string part in cell.Split(';'))
            {
                if (part.Trim().Length == 0) continue;
                string[] words = part.Trim().Split(new[] { ' ' }, 2);
                if (!first) json.Append(',');
                first = false;
                string share = words.Length > 1 ? words[1].Trim() : "";
                json.Append(JsonConvert.ToString(words[0])).Append(':').Append(IsNumber(share, out string number) ? number : JsonConvert.ToString(share));
            }
            json.Append('}');
        }

        /// <summary>Null when a quote is not closed.</summary>
        private static List<string>? Cells(string line)
        {
            var cells = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < line.Length; i++)
            {
                char c = line[i];
                if (quoted && c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"') quoted = !quoted;
                else if (c == ',' && !quoted)
                {
                    cells.Add(cell.ToString().Trim());
                    cell.Clear();
                }
                else cell.Append(c);
            }
            cells.Add(cell.ToString().Trim());
            return quoted ? null : cells;
        }

        private sealed class OneFile : IPackFiles
        {
            private readonly string _text;
            public OneFile(string text) { _text = text; }
            public string? Read(string name) => _text;
        }

        // ---- The era's own file ----------------------------------------------------------------------------

        internal static LaunchesSettings? ReadEra(IPackFiles files, string name, GoodsSettings goods, CompaniesSettings? companies, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new LaunchesSettings { MostListed = file.WholeNumber("most_listed", 1, 300) };
            all.Entries.AddRange(ReadEntries(file, goods, 0));
            foreach (LaunchEntry entry in all.Entries)
            {
                if (companies != null && companies.Companies.Exists(c => c.Id == entry.Id || c.Ticker == entry.Ticker || c.Name == entry.Name)) file.Problem("launches", "has " + entry.Id + ", but its id, name or ticker is already used by a listed company");
            }
            all.Fronts.AddRange(file.Texts("name_fronts"));
            all.Backs.AddRange(file.Texts("name_backs"));
            foreach (FieldReader item in file.Items("businesses", 1, 200))
            {
                var business = new LaunchBusiness { Ending = item.Text("name_ending"), Sector = CompaniesPack.SectorOf(item), Business = item.Text("business") };
                foreach (GoodShare use in GoodsPack.Shares(item, "uses", goods, 0.90m)) business.Uses.Add(new GoodUse(use.Good, use.Share));
                item.RejectUnknownFields();
                all.Businesses.Add(business);
            }
            file.RejectUnknownFields();
            return all;
        }
    }
}
