using System;
using System.Globalization;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Turns game events into short headlines.</summary>
    internal static class NewsText
    {
        /// <summary>Returns null for events that are not news.</summary>
        public static string? Headline(GameEvent item)
        {
            if (item.Kind == GameEventKind.Personal) return item.Notice.Kind == NoticeKind.Quiet ? null : item.Message;
            if (item.Kind == GameEventKind.CompanyNews) return About(item.Message, item.Company);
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

        private static string About(string name, CompanyNews news)
        {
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
                default: return name + " is in the news";
            }
        }

        private static string WithForecast(MacroNews news) => Percent(news.Actual) + ", forecast " + Percent(news.Forecast);

        private static string Percent(Fix value) =>
            (value.ToDecimal() * 100).ToString("0.0##", CultureInfo.InvariantCulture) + "%";
    }
}
