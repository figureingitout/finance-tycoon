using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>The widget on the phone's home screen and lock screen. It keeps the last thing it was given.</summary>
    public interface IPhoneWidget
    {
        /// <param name="data">What <see cref="WidgetData"/> wrote.</param>
        void Show(string data);

        /// <summary>For when the run it showed is gone.</summary>
        void Clear();
    }

    /// <summary>
    /// Writes what the widget shows, as JSON. The widget cannot read a save or play the game, so it gets finished words and
    /// one entry for every game day that will pass while the app is closed. Its other half is app/ios/Widget/Snapshot.swift.
    /// </summary>
    public static class WidgetData
    {
        private const int DaysDrawn = 60, ComingShown = 3;

        /// <summary>The line runs from 0 to this, from its lowest to its highest point.</summary>
        private const int Top = 1000;

        public static async Task<string> MakeAsync(LocalGameService game, AwayForecast forecast, long now, ColorChoice colors)
        {
            WorthView worth = await game.GetWorthAsync();
            GameDate today = (await game.GetClockAsync()).Date;
            IReadOnlyList<ComingUpView> coming = await game.GetComingUpAsync();
            var line = new List<Money>();
            for (int i = Math.Max(0, worth.Days.Count - DaysDrawn); i < worth.Days.Count; i++) line.Add(worth.Days[i].Worth);

            var text = new StringBuilder("{\"version\":1,\"up\":").Append(Theme.Color(Ink.Up, colors).ToString(CultureInfo.InvariantCulture))
                .Append(",\"down\":").Append(Theme.Color(Ink.Down, colors).ToString(CultureInfo.InvariantCulture));
            if (GoalScreens.Short(await game.GetGoalAsync()) is (string title, Fix part)) text.Append(",\"goal\":").Append(Quoted(title)).Append(",\"goalPart\":").Append(Share(part, Fix.One));
            text.Append(",\"entries\":[");
            AddEntry(text, now, today, worth.Now, worth.MonthStart, line, worth.Now, coming);
            Money monthStart = worth.MonthStart;
            foreach (ForeseenDay day in forecast.Days)
            {
                if (day.Date.Day == 1) monthStart = day.Worth;
                line.Add(day.Worth);
                text.Append(',');
                AddEntry(text, day.At, day.Date, day.Worth, monthStart, line, null, coming);
            }
            return text.Append("]}").ToString();
        }

        private static void AddEntry(StringBuilder text, long at, GameDate date, Money worth, Money monthStart, List<Money> line, Money? last, IReadOnlyList<ComingUpView> coming)
        {
            Money change = worth - monthStart;
            text.Append("{\"at\":").Append(at.ToString(CultureInfo.InvariantCulture)).Append(",\"date\":").Append(Quoted(date.Words)).Append(",\"worth\":").Append(Quoted(Words.Money(worth)))
                .Append(",\"short\":").Append(Quoted(Words.Tight(worth))).Append(",\"change\":").Append(Quoted(Words.Tight(Words.Size(change)))).Append(",\"way\":").Append(Math.Sign(change.Cents)).Append(",\"line\":[");
            var points = line.GetRange(Math.Max(0, line.Count - DaysDrawn), Math.Min(DaysDrawn, line.Count));
            if (last != null) points.Add(last.Value);
            Money low = points[0], high = points[0];
            foreach (Money point in points)
            {
                low = Money.Min(low, point);
                high = Money.Max(high, point);
            }
            for (int i = 0; i < points.Count; i++)
            {
                if (i > 0) text.Append(',');
                text.Append(high == low ? "500" : Share(Fix.Ratio((points[i] - low).Cents, (high - low).Cents), Fix.One));
            }
            text.Append("],\"next\":[");
            int shown = 0;
            foreach (ComingUpView item in coming)
            {
                if (item.Date < date || shown == ComingShown) continue;
                if (shown++ > 0) text.Append(',');
                text.Append("{\"what\":").Append(Quoted(item.Text)).Append(",\"when\":").Append(Quoted(Words.Until(item.Date, date)))
                    .Append(",\"amount\":").Append(Quoted(item.Amount == Money.Zero ? "" : (item.IsPayment ? "-" : "+") + Words.Tight(item.Amount))).Append('}');
            }
            text.Append("]}");
        }

        private static string Share(Fix part, Fix whole) => Words.Whole(Fix.Max(Fix.Zero, Fix.Min(whole, part)) * Fix.FromInt(Top));

        internal static string Quoted(string words)
        {
            var text = new StringBuilder("\"");
            foreach (char letter in words)
            {
                if (letter == '"' || letter == '\\') text.Append('\\').Append(letter);
                else if (letter < ' ') text.Append("\\u").Append(((int)letter).ToString("x4", CultureInfo.InvariantCulture));
                else text.Append(letter);
            }
            return text.Append('"').ToString();
        }
    }
}
