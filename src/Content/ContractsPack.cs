using System.Collections.Generic;
using System.Text.RegularExpressions;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;

namespace Tycoon.Content
{
    /// <summary>Reads and checks an era's countries, currencies and futures.</summary>
    internal static class ContractsPack
    {
        private static readonly Dictionary<string, ContractKind> Kinds = new Dictionary<string, ContractKind>
        {
            ["currency"] = ContractKind.Currency,
            ["good"] = ContractKind.Good,
            ["market"] = ContractKind.Market,
            ["fund"] = ContractKind.Fund,
            ["base_rate"] = ContractKind.BaseRate,
            ["long_rate"] = ContractKind.LongRate,
        };

        public static ContractsSettings? Read(IPackFiles files, string name, string forecasts, GoodsSettings? goods, CompaniesSettings? companies, AssetsSettings? assets, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new ContractsSettings { CurrencyFee = file.Rate("currency_fee", 0m, 0.05m) };
            var countries = new HashSet<string>();
            foreach (FieldReader item in file.Items("countries", 1, 50))
            {
                var country = new CountrySettings
                {
                    Id = item.NewId("id", countries), Name = item.Text("name"), About = item.Text("about"),
                    BaseRate = item.Rate("base_rate", 0m, 0.75m), Inflation = item.Rate("inflation", -0.03m, 0.60m), InflationTarget = item.Rate("inflation_target", 0m, 0.30m),
                    NeutralRealRate = item.Rate("neutral_real_rate", -0.03m, 0.10m), TradeBalance = item.Rate("trade_balance", -0.20m, 0.20m),
                    Swing = item.Rate("swing", 0.01m, 0.50m), Worry = item.Rate("worry", -0.95m, 0.95m), Unrest = item.Rate("unrest", 0m, 10m), CrashChance = item.Rate("crash_chance", 0m, 0.50m),
                };
                FieldReader? money = item.Section("money");
                if (money != null)
                {
                    country.Money = new MoneySettings { One = money.Text("one"), Many = money.Text("many"), Sign = money.Text("sign"), Dollars = money.Rate("dollars", 0.000001m, 100m) };
                    money.RejectUnknownFields();
                }
                if (item.Has("follows_dollar")) country.FollowsDollar = item.Flag("follows_dollar");
                FieldReader? links = item.Has("goods") ? item.Section("goods") : null;
                if (links != null)
                {
                    foreach (string id in links.Names())
                    {
                        Fix share = links.Rate(id, -1m, 1m);
                        int good = IndexOf(goods, id);
                        if (good >= 0) country.Goods.Add(new GoodLink(good, share));
                        else if (goods != null) links.Problem(id, "is not a good");
                    }
                }
                item.RejectUnknownFields();
                all.Countries.Add(country);
            }

            var ids = new HashSet<string>();
            var tickers = new HashSet<string>();
            if (companies != null)
            {
                foreach (CompanySettings company in companies.Companies)
                {
                    ids.Add(company.Id);
                    tickers.Add(company.Ticker);
                }
            }
            if (assets != null)
            {
                foreach (FundSettings fund in assets.Funds)
                {
                    ids.Add(fund.Id);
                    tickers.Add(fund.Ticker);
                }
                foreach (BondSettings bond in assets.Bonds)
                {
                    ids.Add(bond.Id);
                    tickers.Add(bond.Ticker);
                }
            }
            foreach (FieldReader item in file.Items("contracts", 1, 200))
            {
                ContractSettings contract = ReadContract(item, ids, tickers, all, goods, assets);
                item.RejectUnknownFields();
                all.Contracts.Add(contract);
            }
            foreach (CountrySettings country in all.Countries)
            {
                if (country.Goods.Exists(link => !all.Contracts.Exists(contract => contract.Kind == ContractKind.Good && contract.Of == link.Good)))
                    file.Problem("countries", "hold a country that lives from a good without a future: " + country.Name);
                if (!country.FollowsDollar && !all.Contracts.Exists(contract => contract.Kind == ContractKind.Currency && contract.Of == all.Countries.IndexOf(country)))
                    file.Problem("countries", "hold a country whose money nobody trades: " + country.Name);
            }
            file.RejectUnknownFields();
            ReadForecasts(files, forecasts, all, goods, assets, problems);
            return all;
        }

        private static ContractSettings ReadContract(FieldReader item, HashSet<string> ids, HashSet<string> tickers, ContractsSettings all, GoodsSettings? goods, AssetsSettings? assets)
        {
            var contract = new ContractSettings
            {
                Id = item.NewId("id", ids), Name = item.Text("name"), Ticker = item.Text("ticker"), PricedPer = item.Text("priced_per"), Covers = item.Text("covers"),
                Size = item.WholeNumber("size", 1, 10_000), Step = item.Amount("tick", 0.01m, 1_000m).Cents * 100, Full = item.WholeNumber("full", 1, 1_000), FullCovers = item.Text("full_covers"), Swing = item.Rate("swing", 0.0001m, 2m), ToOpen = item.Rate("to_open", 0.005m, 1m), ToKeep = item.Rate("to_keep", 0.003m, 1m),
                Daily = item.Amount("daily", 1_000m, 10_000_000_000_000m),
            };
            if (contract.Ticker.Length > 0 && !Regex.IsMatch(contract.Ticker, "^[A-Z][A-Z0-9]{0,5}$")) item.Problem("ticker", "must be 1 to 6 capital letters or numbers, starting with a letter");
            else if (contract.Ticker.Length > 0 && !tickers.Add(contract.Ticker)) item.Problem("ticker", "is already used above");
            if (contract.ToKeep > contract.ToOpen) item.Problem("to_keep", "must not be above to_open");
            string kind = item.Text("kind");
            if (kind.Length > 0 && !Kinds.TryGetValue(kind, out contract.Kind)) item.Problem("kind", "must be one of: " + string.Join(", ", Kinds.Keys));
            if (contract.Kind != ContractKind.Currency) contract.Months = item.WholeNumber("months", 1, 8);
            switch (contract.Kind)
            {
                case ContractKind.Currency:
                    string country = item.Text("country");
                    contract.Of = all.Countries.FindIndex(known => known.Id == country);
                    if (country.Length > 0 && contract.Of < 0) item.Problem("country", "is not one of the countries");
                    if (contract.Of >= 0 && all.Countries[contract.Of].FollowsDollar) item.Problem("country", "has money with a fixed price, which nobody trades");
                    contract.Price = item.Amount("price", 1m, 1_000_000m).Cents * 100;
                    break;
                case ContractKind.Good:
                    string good = item.Text("good");
                    contract.Of = IndexOf(goods, good);
                    if (good.Length > 0 && goods != null && contract.Of < 0) item.Problem("good", "is not one of the goods");
                    if (item.Has("quote")) contract.Quote = item.Rate("quote", 0.000001m, 10_000m);
                    break;
                case ContractKind.Fund:
                    contract.FundId = item.Text("fund");
                    if (contract.FundId.Length > 0 && assets != null && !assets.Funds.Exists(fund => fund.Id == contract.FundId)) item.Problem("fund", "is not one of the funds");
                    contract.Price = item.Amount("price", 1m, 1_000_000m).Cents * 100;
                    break;
            }
            return contract;
        }

        private static int IndexOf(GoodsSettings? goods, string id) => goods == null ? -1 : goods.Goods.FindIndex(good => good.Id == id);

        /// <summary>The weights that "tycoon forecasts" writes.</summary>
        private static void ReadForecasts(IPackFiles files, string name, ContractsSettings all, GoodsSettings? goods, AssetsSettings? assets, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return;
            ForecastTables tables = all.Forecasts;
            for (int i = 0; goods != null && i < goods.Goods.Count; i++) tables.Goods.Add(new List<List<Fix>>());
            FieldReader? section = file.Section("goods");
            if (section != null)
            {
                foreach (ContractSettings contract in all.Contracts)
                {
                    if (contract.Kind != ContractKind.Good || contract.Of < 0) continue;
                    FieldReader? good = section.Section(goods!.Goods[contract.Of].Id);
                    if (good == null) continue;
                    foreach (int days in ForecastTables.GoodDays) tables.Goods[contract.Of].Add(good.Rates("days_" + days, ForecastTables.GoodFacts, -100m, 100m));
                    good.RejectUnknownFields();
                }
                section.RejectUnknownFields();
            }
            section = file.Section("shares");
            if (section != null)
            {
                foreach (ContractSettings contract in all.Contracts)
                {
                    var hours = new List<List<Fix>>();
                    tables.Shares.Add(hours);
                    if (contract.Kind != ContractKind.Market && !(contract.Kind == ContractKind.Fund && assets != null && assets.Funds.Exists(fund => fund.Id == contract.FundId && fund.Kind == FundKind.Shares))) continue;
                    FieldReader? shares = section.Section(contract.Id);
                    if (shares == null) continue;
                    for (int hour = 0; hour < GameClock.TicksPerDay; hour++) hours.Add(shares.Rates("hour_" + hour, ForecastTables.ShareFacts, -100m, 100m));
                    shares.RejectUnknownFields();
                }
                section.RejectUnknownFields();
            }
            section = file.Section("base_rate");
            if (section != null)
            {
                for (int i = 1; i <= ForecastTables.MostMeetings; i++) tables.BaseRate.Add(section.Rates("decisions_" + i, ForecastTables.RateFacts, -100m, 100m));
                section.RejectUnknownFields();
            }
            section = file.Section("long_rate");
            if (section != null)
            {
                foreach (int days in ForecastTables.LongRateDays) tables.LongRate.Add(section.Rates("days_" + days, ForecastTables.RateFacts, -100m, 100m));
                section.RejectUnknownFields();
            }
            file.RejectUnknownFields();
        }
    }
}
