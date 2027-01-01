using System.Collections.Generic;
using System.Text.RegularExpressions;
using Tycoon.Sim.Coins;
using Tycoon.Sim.Core;

namespace Tycoon.Content
{
    /// <summary>Reads and checks an era's coins.</summary>
    internal static class CoinsPack
    {
        public static CoinsSettings? Read(IPackFiles files, string name, ICollection<string> ids, ICollection<string> tickers, List<PackProblem> problems)
        {
            FieldReader? file = FieldReader.Open(files, name, problems);
            if (file == null) return null;
            var all = new CoinsSettings();
            foreach (FieldReader item in file.Items("coins", 1, 30))
            {
                var coin = new CoinSettings
                {
                    Id = item.NewId("id", ids), Name = item.Text("name"), Ticker = item.Text("ticker"), About = item.Text("about"), UnitPower = item.WholeNumber("unit_power", -8, 12), UnitPrice = item.Amount("unit_price", 1m, 1_000m).Cents * 100,
                    Worth = item.Amount("worth", 10_000_000m, 5_000_000_000_000m), Traded = item.Rate("traded_daily", 0.001m, 1m), Follows = item.Rate("follows", 0.2m, 2m), Swing = item.Rate("swing", 0.05m, 2m),
                    Return = item.Rate("return", -0.5m, 0.5m), NewCoins = item.Rate("new_coins", 0m, 0.5m), Breakdowns = item.Rate("breakdowns", 0m, 6m),
                };
                CheckTicker(item, coin.Ticker, tickers);
                if (item.Has("halves")) coin.Halves = item.Date("halves");
                if (item.Has("reward"))
                {
                    coin.Reward = item.Rate("reward", 0.001m, 0.3m);
                    coin.DaysToLeave = item.WholeNumber("days_to_leave", 1, 60);
                }
                item.RejectUnknownFields();
                all.Coins.Add(coin);
            }
            FieldReader? small = file.Section("small");
            if (small != null)
            {
                all.MostSmall = small.WholeNumber("most", 0, 40);
                all.SmallPerYear = small.Rate("per_year", 0m, 60m);
                foreach (FieldReader item in small.Items("names", 1, 300))
                {
                    var made = new SmallCoinName { Name = item.Text("name"), Ticker = item.Text("ticker"), About = item.Text("about") };
                    CheckTicker(item, made.Ticker, tickers);
                    item.RejectUnknownFields();
                    all.SmallNames.Add(made);
                }
                small.RejectUnknownFields();
            }
            file.RejectUnknownFields();
            return all;
        }

        private static void CheckTicker(FieldReader item, string ticker, ICollection<string> tickers)
        {
            if (ticker.Length == 0) return;
            if (!Regex.IsMatch(ticker, "^[A-Z][A-Z0-9]{0,5}$")) item.Problem("ticker", "must be 1 to 6 capital letters or numbers, starting with a letter");
            else if (tickers.Contains(ticker)) item.Problem("ticker", "is already used above");
            else tickers.Add(ticker);
        }
    }
}
