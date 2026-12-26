using System;
using System.Globalization;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Turns game events into short headlines.</summary>
    internal static class NewsText
    {
        /// <summary>Returns null for events that are not news.</summary>
        public static string? Headline(GameEvent item, GameWorld world)
        {
            if (item.Kind == GameEventKind.Personal) return item.Notice.Kind == NoticeKind.Quiet ? null : item.Message;
            if (item.Kind == GameEventKind.BankNews || item.Kind == GameEventKind.ForeignNews) return item.Message;
            if (item.Kind == GameEventKind.CompanyNews) return About(item.Message, item.Company);
            if (item.Kind == GameEventKind.GoodsNews) return About(world.Goods.Settings, item.Goods);
            if (item.Kind != GameEventKind.MacroNews) return null;
            switch (item.News.Kind)
            {
                case MacroNewsKind.Inflation: return "Inflation " + WithForecast(item.News);
                case MacroNewsKind.Jobs: return "Unemployment " + WithForecast(item.News);
                case MacroNewsKind.Gdp: return "Growth " + WithForecast(item.News);
                case MacroNewsKind.RateDecision:
                    string move = item.News.Actual > item.News.Previous ? "raises rates to "
                        : item.News.Actual < item.News.Previous ? "cuts rates to " : "holds rates at ";
                    return "Central Bank " + move + Percent(item.News.Actual);
                case MacroNewsKind.RecessionBegan: return "The economy is in recession";
                case MacroNewsKind.RecessionEnded: return "The recession is over";
                default: return null;
            }
        }

        private static string About(GoodsSettings goods, GoodsNews news)
        {
            if (news.Kind == GoodsNewsKind.RouteTrouble)
            {
                RouteSettings route = goods.Freight.Routes[news.Region];
                return goods.Freight.Ways[route.Way].Trouble + " between " + goods.Regions[route.From].Name + " and " + goods.Regions[route.To].Name + ". Loads arrive late";
            }
            GoodSettings good = goods.Goods[news.Good];
            if (news.Kind == GoodsNewsKind.Trouble) return goods.Groups[good.Group].Trouble + " in " + goods.Regions[news.Region].Name + ". " + good.Name + " may get scarce";
            string size = (Math.Abs(news.Size.ToDecimal()) * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
            return good.Name + (Plural(good.Name) ? " cost " : " costs ") + size + (news.Size > Fix.Zero ? " more" : " less") + " than three months ago";
        }

        /// <summary>For names such as "Softwood logs" and "Bricks", but not "Window glass" or "Natural gas".</summary>
        private static bool Plural(string name) => name.EndsWith("s", StringComparison.Ordinal) && !name.EndsWith("ss", StringComparison.Ordinal) && !name.EndsWith("gas", StringComparison.Ordinal);

        private static string About(string name, CompanyNews news)
        {
            if (news.Text != null) return news.Text;
            bool good = news.Size > Fix.Zero;
            switch (news.Kind)
            {
                case CompanyNewsKind.Results:
                    if (news.Size > -Fix.Ratio(2, 100) && news.Size < Fix.Ratio(2, 100)) return name + " earns what analysts expected";
                    return name + " earns " + (Math.Abs(news.Size.ToDecimal()) * 100).ToString("0", CultureInfo.InvariantCulture) + "% " + (good ? "more" : "less") + " than expected";
                case CompanyNewsKind.NewProduct: return name + (good ? " shows a promising product" : " drops a failed product");
                case CompanyNewsKind.BigCustomer: return name + (good ? " wins a large customer" : " loses a large customer");
                case CompanyNewsKind.CostsChange: return name + (good ? " finds ways to cut costs" : " warns of rising costs");
                case CompanyNewsKind.CourtCase: return name + (good ? " wins an important court case" : " loses an important court case");
                case CompanyNewsKind.NewBoss: return name + (good ? " names a popular new boss" : "'s boss quits without warning");
                case CompanyNewsKind.Split: return name + " splits each share into " + news.Size.ToDecimal().ToString("0", CultureInfo.InvariantCulture);
                case CompanyNewsKind.Dividend: return name + (good ? " raises" : " cuts") + " its dividend by " + (Math.Abs(news.Size.ToDecimal()) * 100).ToString("0", CultureInfo.InvariantCulture) + "%";
                case CompanyNewsKind.CrazeBegan: return "Everyone is talking about " + name + ". The price jumps";
                case CompanyNewsKind.CrazeEnded: return "The craze around " + name + " is over. The price dives";
                case CompanyNewsKind.Rating: return name + (good ? " looks safer to lenders. Its credit rating goes up" : " looks riskier to lenders. Its credit rating goes down");
                case CompanyNewsKind.MissedPayment: return name + " cannot pay its lenders, who settle for part of the money";

                // The name already says which fund.
                case CompanyNewsKind.JoinedFund: return name;
                case CompanyNewsKind.LeftFund: return name;
                case CompanyNewsKind.Merged: return name + " turns every " + news.Size.ToDecimal().ToString("0", CultureInfo.InvariantCulture) + " shares into 1";
                case CompanyNewsKind.Failing: return name + " cannot pay its lenders and is bankrupt";
                case CompanyNewsKind.Failed: return name + " is gone. Its shares ended worth nothing";

                // The name already says who buys whom.
                case CompanyNewsKind.BeingBought: return name + " for " + (news.Size.ToDecimal() * 100).ToString("0", CultureInfo.InvariantCulture) + "% more than its last price";
                case CompanyNewsKind.InCourt: return name + " cannot pay its lenders and goes to bankruptcy court";
                case CompanyNewsKind.OutOfCourt: return name + " leaves bankruptcy court with less debt. Its lenders now own most of it";
                case CompanyNewsKind.Rescued: return "The Central Bank rescues " + name + " with a loan and buys most of its shares";
                case CompanyNewsKind.RescueRepaid: return name + " has paid back the Central Bank";
                default: return name + " is in the news";
            }
        }

        private static string WithForecast(MacroNews news) => Percent(news.Actual) + ", forecast " + Percent(news.Forecast);

        private static string Percent(Fix value) =>
            (value.ToDecimal() * 100).ToString("0.0##", CultureInfo.InvariantCulture) + "%";
    }
}
