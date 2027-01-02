using System.Collections.Generic;
using System.Text.RegularExpressions;
using Tycoon.Sim.Actors;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Banks;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Credit;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Life;
using Tycoon.Sim.Macro;
using Tycoon.Sim.Property;
using Tycoon.Sim.Tax;
using Tycoon.Sim.World;

namespace Tycoon.Content
{
    /// <summary>An era, checked and ready to play.</summary>
    public sealed class EraPack
    {
        /// <summary>The pack layout this version of the game reads.</summary>
        public const int Format = 1;

        private EraPack(string id, string name, string version, WorldSettings settings, EraLook look)
        {
            Id = id;
            Name = name;
            Version = version;
            Settings = settings;
            Look = look;
        }

        public string Id { get; }
        public string Name { get; }
        public string Version { get; }
        public WorldSettings Settings { get; }
        public EraLook Look { get; }

        /// <summary>Loads a pack, or throws <see cref="PackException"/> listing everything wrong with it.</summary>
        public static EraPack Load(IPackFiles files)
        {
            var problems = new List<PackProblem>();
            EraPack? pack = Read(files, problems);
            if (pack == null || problems.Count > 0) throw new PackException(problems);
            return pack;
        }

        /// <summary>Lists every problem, or nothing if the pack is good.</summary>
        public static IReadOnlyList<PackProblem> Validate(IPackFiles files)
        {
            var problems = new List<PackProblem>();
            Read(files, problems);
            return problems;
        }

        private static EraPack? Read(IPackFiles files, List<PackProblem> problems)
        {
            FieldReader? pack = FieldReader.Open(files, "pack.json", problems);
            if (pack == null) return null;

            int before = problems.Count;
            int format = pack.WholeNumber("format", 1, int.MaxValue);
            if (problems.Count == before && format != Format)
            {
                pack.Problem("format", "is " + format + ", but this version of the game reads format " + Format);
                return null;
            }

            string id = pack.Text("id");
            if (id.Length > 0 && !Regex.IsMatch(id, "^[a-z][a-z0-9_]{0,39}$"))
                pack.Problem("id", "must be 1 to 40 lowercase letters, numbers or underscores, starting with a letter");
            string name = pack.Text("name");
            string version = pack.Text("version");
            if (version.Length > 0 && !Regex.IsMatch(version, "^[0-9]{1,5}\\.[0-9]{1,5}\\.[0-9]{1,5}$"))
                pack.Problem("version", "must look like 1.0.0");

            before = problems.Count;
            int lowest = pack.WholeNumber("min_engine_version", 1, 1_000_000);
            int highest = pack.WholeNumber("max_engine_version", 1, 1_000_000);
            if (problems.Count == before)
            {
                if (lowest > highest) pack.Problem("min_engine_version", "is above max_engine_version");
                else if (GameWorld.EngineVersion < lowest || GameWorld.EngineVersion > highest)
                    pack.Problem("min_engine_version", "and max_engine_version allow " + lowest + " to " + highest
                        + ", but this game has engine version " + GameWorld.EngineVersion);
            }

            GameDate start = pack.Date("start_date");
            if (start.Day != 1) pack.Problem("start_date", "must be the first day of a month");

            MacroSettings? macro = null;
            LifeSettings? life = null;
            TaxRules? tax = null;
            CompaniesSettings? companies = null;
            AssetsSettings? assets = null;
            LaunchesSettings? launches = null;
            EraLook? look = null;
            GoodsPlan? plan = null;
            FirmsSettings? firms = null;
            MapSettings? map = null;
            BanksSettings? banks = null;
            ContractsSettings? contracts = null;
            CoinsSettings? coins = null;
            RichSettings? rich = null;
            FamilySettings? family = null;
            EventsSettings? events = null;
            RivalsSettings? rivals = null;
            ChoicesSettings? choices = null;
            ThingsSettings? things = null;
            InvestorsSettings? investors = null;
            CasinoSettings? casinos = null;
            GiantsSettings? giants = null;
            GivingSettings? giving = null;
            ChallengesSettings? challenges = null;
            FieldReader? list = pack.Section("files");
            if (list != null)
            {
                string? file = PlainName(list, "macro");
                if (file != null) macro = ReadMacro(files, file, problems);
                file = PlainName(list, "life");
                if (file != null) life = LifePack.Read(files, file, problems);
                file = PlainName(list, "credit");
                CreditSettings? credit = file == null ? null : CreditPack.Read(files, file, problems);
                if (life != null && credit != null) life.Credit = credit;
                file = PlainName(list, "tax");
                if (file != null) tax = TaxPack.Read(files, file, problems);
                file = PlainName(list, "goods");
                string? freight = PlainName(list, "freight");
                GoodsSettings? goods = file == null || freight == null ? null : GoodsPack.Read(files, file, freight, problems);
                file = PlainName(list, "map");
                string? states = PlainName(list, "states");
                if (file != null && states != null && goods != null) map = MapPack.Read(files, file, states, goods, problems);
                file = list.Has("country") ? PlainName(list, "country") : null;
                if (file != null && map != null) CountryPack.Read(files, file, map, problems);
                file = PlainName(list, "businesses");
                if (file != null && goods != null) firms = FirmsPack.Read(files, file, goods, problems);
                file = PlainName(list, "companies");
                if (file != null) companies = CompaniesPack.Read(files, file, goods, problems);
                file = PlainName(list, "stories");
                if (file != null && companies != null) companies.Stories = StoriesPack.Read(files, file, problems);
                if (goods != null && companies != null) plan = GoodsPack.Plan(list, goods, problems);
                file = PlainName(list, "launches");
                if (file != null && goods != null) launches = LaunchPack.ReadEra(files, file, goods, companies, problems);
                file = PlainName(list, "banks");
                if (file != null) banks = BanksPack.Read(files, file, goods, firms, launches, companies, problems);
                file = PlainName(list, "assets");
                if (file != null) assets = AssetsPack.Read(files, file, companies, problems);
                file = PlainName(list, "contracts");
                string? forecasts = PlainName(list, "forecasts");
                if (file != null && forecasts != null) contracts = ContractsPack.Read(files, file, forecasts, goods, companies, assets, problems);
                if (list.Has("coins"))
                {
                    // An era long before crypto simply has no coins.
                    var ids = new HashSet<string>();
                    var tickers = new HashSet<string>();
                    Taken(companies, assets, contracts, ids, tickers);
                    file = PlainName(list, "coins");
                    if (file != null) coins = CoinsPack.Read(files, file, ids, tickers, problems);
                }
                file = PlainName(list, "world");
                if (file != null && map != null) WorldPack.Read(files, file, map, contracts, problems);
                file = PlainName(list, "trade");
                if (file != null && map != null && goods != null && problems.Count == 0) goods.Trade = TradePack.Read(files, file, goods, map, problems);
                file = PlainName(list, "people");
                if (file != null) rich = RichPack.Read(files, file, problems);
                file = PlainName(list, "family");
                if (file != null) family = FamilyPack.Read(files, file, life, assets, problems);
                file = PlainName(list, "events");
                if (file != null) events = EventsPack.Read(files, file, goods, problems);
                file = PlainName(list, "pulls");
                if (file != null && events != null && contracts != null && goods != null) PullsPack.Read(files, file, events, contracts, goods, problems);
                file = PlainName(list, "rivals");
                if (file != null) rivals = RivalsPack.Read(files, file, problems);
                file = PlainName(list, "choices");
                if (file != null) choices = ChoicesPack.Read(files, file, problems);
                file = PlainName(list, "things");
                if (file != null) things = ThingsPack.Read(files, file, firms, problems);
                file = PlainName(list, "investors");
                if (file != null) investors = InvestorsPack.Read(files, file, companies, problems);
                file = PlainName(list, "casino");
                if (file != null) casinos = CasinoPack.Read(files, file, map, problems);
                file = PlainName(list, "giants");
                if (file != null) giants = GiantsPack.Read(files, file, goods, problems);
                file = PlainName(list, "giving");
                if (file != null) giving = GivingPack.Read(files, file, problems);
                file = PlainName(list, "challenges");
                if (file != null) challenges = ChallengesPack.Read(files, file, life, firms, problems);
                file = PlainName(list, "look");
                if (file != null) look = EraLook.Read(files, file, companies, problems);
                list.RejectUnknownFields();
            }
            pack.RejectUnknownFields();
            return macro == null || life == null || tax == null || companies == null || companies.Stories == null || assets == null || launches == null || look == null || plan == null || firms == null || map == null || banks == null || contracts == null || rich == null || family == null || events == null || rivals == null || choices == null || things == null || investors == null || casinos == null || giants == null || giving == null || challenges == null ? null
                : new EraPack(id, name, version, new WorldSettings(id, version, start, macro, life, tax, plan, firms, companies, assets, launches, map, banks, contracts, rich, family, events, rivals, choices, things, investors, casinos, coins, giants, giving, challenges), look);
        }

        /// <summary>The ids and tickers that something else on the exchange already has.</summary>
        private static void Taken(CompaniesSettings? companies, AssetsSettings? assets, ContractsSettings? contracts, HashSet<string> ids, HashSet<string> tickers)
        {
            foreach (CompanySettings item in companies?.Companies ?? new List<CompanySettings>()) Add(item.Id, item.Ticker);
            foreach (Sim.Assets.FundSettings item in assets?.Funds ?? new List<Sim.Assets.FundSettings>()) Add(item.Id, item.Ticker);
            foreach (BondSettings item in assets?.Bonds ?? new List<BondSettings>()) Add(item.Id, item.Ticker);
            foreach (ContractSettings item in contracts?.Contracts ?? new List<ContractSettings>()) Add(item.Id, item.Ticker);

            void Add(string id, string ticker)
            {
                ids.Add(id);
                tickers.Add(ticker);
            }
        }

        private static string? PlainName(FieldReader list, string field)
        {
            string name = list.Text(field);
            if (name.Length == 0) return null;
            if (Regex.IsMatch(name, "^[A-Za-z0-9_-]+\\.json$")) return name;
            list.Problem(field, "must be a plain .json file name in the same folder");
            return null;
        }

        private static MacroSettings? ReadMacro(IPackFiles files, string name, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var macro = new MacroSettings();

            FieldReader? limits = file.Section("limits");
            if (limits != null)
            {
                macro.MinBaseRate = limits.Rate("min_base_rate", 0m, 0.10m);
                macro.MaxBaseRate = limits.Rate("max_base_rate", 0.01m, 0.50m);
                if (macro.MinBaseRate >= macro.MaxBaseRate) limits.Problem("min_base_rate", "must be below max_base_rate");
                limits.RejectUnknownFields();
            }

            FieldReader? start = file.Section("start");
            if (start != null)
            {
                macro.BaseRate = start.Rate("base_rate", 0m, 0.50m);
                if (limits != null && (macro.BaseRate < macro.MinBaseRate || macro.BaseRate > macro.MaxBaseRate))
                    start.Problem("base_rate", "is outside the range set in limits");
                macro.Inflation = start.Rate("inflation", -0.10m, 0.25m);
                macro.ExpectedInflation = start.Rate("expected_inflation", -0.05m, 0.20m);
                macro.Unemployment = start.Rate("unemployment", 0.01m, 0.30m);
                macro.WageGrowth = start.Rate("wage_growth", -0.10m, 0.25m);
                macro.OutputGap = start.Rate("output_gap", -0.15m, 0.10m);
                macro.AnnualGdp = start.Amount("annual_gdp", 1_000_000m, 100_000_000_000_000m);
                start.RejectUnknownFields();
            }

            FieldReader? longRun = file.Section("long_run");
            if (longRun != null)
            {
                macro.InflationTarget = longRun.Rate("inflation_target", 0m, 0.10m);
                macro.NeutralRealRate = longRun.Rate("neutral_real_rate", -0.02m, 0.06m);
                macro.NaturalUnemployment = longRun.Rate("natural_unemployment", 0.01m, 0.15m);
                macro.LaborForce = longRun.WholeNumber("labor_force", 1_000_000, 2_000_000_000);
                macro.PotentialGrowth = longRun.Rate("potential_growth", -0.02m, 0.10m);
                macro.TermPremium = longRun.Rate("term_premium", -0.02m, 0.05m);
                macro.NormalCreditSpread = longRun.Rate("normal_credit_spread", 0m, 0.10m);
                longRun.RejectUnknownFields();
            }

            FieldReader? random = file.Section("monthly_randomness");
            if (random != null)
            {
                macro.DemandShockSize = random.Rate("demand_shock", 0m, 0.02m);
                macro.SupplyShockSize = random.Rate("supply_shock", 0m, 0.02m);
                macro.RecessionChance = random.Rate("recession_chance", 0m, 0.10m);
                random.RejectUnknownFields();
            }
            file.RejectUnknownFields();
            return macro;
        }
    }
}
