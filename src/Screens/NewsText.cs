using Tycoon.Sim.Core;
using Tycoon.Sim.Macro;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Turns game events into short headlines.</summary>
    public static class NewsText
    {
        /// <summary>Returns null for events that are not news.</summary>
        public static string? Headline(GameEvent item)
        {
            string date = item.Date + "  ";
            if (item.Kind == GameEventKind.Personal) return date + item.Message;
            if (item.Kind != GameEventKind.MacroNews) return null;
            switch (item.News.Kind)
            {
                case MacroNewsKind.Inflation: return date + "Inflation " + WithForecast(item.News);
                case MacroNewsKind.Jobs: return date + "Unemployment " + WithForecast(item.News);
                case MacroNewsKind.Gdp: return date + "Growth " + WithForecast(item.News);
                case MacroNewsKind.RateDecision:
                    string move = item.News.Actual > item.News.Previous ? "raises rates to "
                        : item.News.Actual < item.News.Previous ? "cuts rates to " : "holds rates at ";
                    return date + "Central Bank " + move + Percent(item.News.Actual);
                case MacroNewsKind.RecessionBegan: return date + "The economy is in recession";
                case MacroNewsKind.RecessionEnded: return date + "The recession is over";
                default: return null;
            }
        }

        private static string WithForecast(MacroNews news) => Percent(news.Actual) + ", forecast " + Percent(news.Forecast);

        private static string Percent(Fix value) =>
            (value.ToDecimal() * 100).ToString("0.0##", System.Globalization.CultureInfo.InvariantCulture) + "%";
    }
}
