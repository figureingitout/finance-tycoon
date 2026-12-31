using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>A year of the player on one picture that can be shared.</summary>
    public sealed class PosterItem : PageItem
    {
        public int Year;
        public string Title = "";
        public string Name = "";
        public string From = "";
        public string To = "";
        public string Change = "";
        public Tone ChangeTone;
        public ReadableLine? Line;

        /// <summary>The home or the largest building of the player, or empty.</summary>
        public string Picture = "";
        public List<Figure> Facts { get; } = new List<Figure>();
        public override string Words
        {
            get
            {
                string words = Join(Year.ToString(CultureInfo.InvariantCulture), Title, From, To, Change);
                foreach (Figure fact in Facts) words = Join(words, fact.Label, fact.Value);
                return words;
            }
        }
    }

    /// <summary>The player's years, and a look back at each of them.</summary>
    internal sealed class YearScreens
    {
        /// <summary>The key of the poster, by which the phone finds what to share.</summary>
        public const string PosterKey = "poster";
        private const int MostFacts = 6;

        private readonly ScreenKit _kit;
        private readonly Action<string, string>? _share;

        public YearScreens(ScreenKit kit, Action<string, string>? share)
        {
            _kit = kit;
            _share = share;
        }

        private static string Text(int year) => year.ToString(CultureInfo.InvariantCulture);

        /// <summary>On the first page, until the player has looked.</summary>
        public static async Task AddCardAsync(Page page, ScreenKit kit)
        {
            int year = await kit.Game.GetFreshYearAsync();
            if (year == 0) return;
            var card = page.Add("year", new CardItem { Kind = CardKind.Step, Title = Text(year) + " is over", Detail = "What you earned, bought and reached in one picture." });
            card.Actions.Add(kit.Sheet("See your year", "Look back at " + Text(year), "year:" + Text(year), ButtonStyle.Main));
            card.Actions.Add(new PageButton("Not now", "Put the look back at " + Text(year) + " away. It stays under Profile", async () =>
            {
                await kit.Game.SeeYearAsync(year);
                return "You find it under Profile, Your years.";
            }));
        }

        public async Task AddYearsAsync(Page page)
        {
            page.Title = "Your years";
            IReadOnlyList<YearView> years = await _kit.Game.GetYearsAsync();
            if (years.Count == 0) page.Text("none", "Every January 1 you can look back at the year that ended. The first one comes when this year is over.");
            foreach (YearView year in years)
            {
                Money change = year.End - year.Start;
                page.Add("year " + Text(year.Year), new RowItem
                {
                    Icon = "medal", Title = Text(year.Year), Detail = TitleOf(year), Value = Words.Short(year.End), Note = change == Money.Zero ? "" : Words.Short(Words.Size(change)), NoteTone = Words.ToneOf(change),
                    Tap = _kit.Sheet("Open", "Look back at " + Text(year.Year), "year:" + Text(year.Year)),
                });
            }
        }

        public async Task AddYearAsync(Page page, string about)
        {
            IReadOnlyList<YearView> years = await _kit.Game.GetYearsAsync();
            YearView? year = null;
            foreach (YearView item in years) if (Text(item.Year) == about) year = item;
            page.Title = year == null ? "Your year" : "Your year " + about;
            if (year == null)
            {
                page.Text("none", "There is nothing to look back at.");
                return;
            }
            await _kit.Game.SeeYearAsync(year.Year);
            Money change = year.End - year.Start;
            var poster = page.Add(PosterKey, new PosterItem
            {
                Year = year.Year, Title = TitleOf(year), Name = (await _kit.Game.GetPlayerAsync()).Name, From = Words.Money(year.Start), To = Words.Money(year.End),
                Change = change == Money.Zero ? "" : Words.Money(Words.Size(change)) + (year.Start >= Money.FromUnits(1_000) ? ", " + Percent(change, year.Start) : ""), ChangeTone = Words.ToneOf(change),
                Line = LineOf(year), Picture = year == years[0] ? await PictureAsync() : "",
            });
            foreach (Figure fact in FactsOf(year)) if (poster.Facts.Count < MostFacts) poster.Facts.Add(fact);
            if (_share != null)
                page.Footer.Add(PageButton.Do("Share the picture", "Share this picture of your year", () => { _share(PosterKey, "My year " + about + " in Bricks & Tickers"); return ""; }, ButtonStyle.Main));
            page.Footer.Add(PageButton.Do("Done", "Close", () => { _kit.Nav.CloseAllSheets(); return ""; }, _share == null ? ButtonStyle.Main : ButtonStyle.Second));
        }

        /// <summary>Such as "34%", and "12 times as much" for a very good year.</summary>
        private static string Percent(Money change, Money start)
        {
            decimal part = (decimal)change.Cents / start.Cents;
            return part >= 4 ? decimal.Truncate(part + 1).ToString("N0", CultureInfo.InvariantCulture) + " times as much" : (Math.Abs(part) * 100).ToString(Math.Abs(part) < 0.1m ? "0.0" : "0", CultureInfo.InvariantCulture) + "%";
        }

        private static string TitleOf(YearView year)
        {
            bool up = year.End >= year.Start;
            switch (year.Kind)
            {
                case YearKind.Shares: return "A year on the stock market";
                case YearKind.Property: return "The year of bricks";
                case YearKind.Businesses: return "The year of the boss";
                case YearKind.Banks: return "The banker's year";
                case YearKind.FreshStart: return "The year of the fresh start";
                case YearKind.Fell: return "The year that tested you";
                case YearKind.Doubled: return "The year your money doubled";
                case YearKind.TookOff: return "The year everything took off";
                default: return up ? "One step at a time" : "A year to learn from";
            }
        }

        private static IEnumerable<Figure> FactsOf(YearView year)
        {
            if (year.BestTrade.Length > 0) yield return Fact("Best trade, " + year.BestTrade, Words.Tight(year.BestGain), Tone.Up);
            if (year.Bought.Length > 0) yield return Fact("Biggest buy", year.Bought + ", " + Words.Tight(year.BoughtFor));
            if (year.Family.Length > 0) yield return Fact("Family", year.Family);
            string owned = Owned(year);
            if (owned.Length > 0) yield return Fact("You own", owned);
            if (year.Place > 0 && year.Place <= 1_000_000) yield return Fact("Among the richest", "Number " + Words.Number(year.Place));
            if (year.Achievements > 0) yield return Fact("Achievements", Words.Number(year.Achievements) + " new");
            if (year.Trades > 0) yield return Fact("Trades", Words.Number(year.Trades));
            if (year.Market != Fix.Zero) yield return Fact("The stock market", Words.Move(year.Market), Words.ToneOf(year.Market));
        }

        private static Figure Fact(string label, string value, Tone tone = Tone.Normal) => new Figure { Label = label, Value = value, Tone = tone };

        private static string Owned(YearView year)
        {
            var parts = new List<string>();
            if (year.Buildings > 0) parts.Add(Words.Count(year.Buildings, "building"));
            if (year.Businesses > 0) parts.Add(year.Businesses == 1 ? "1 business" : Words.Number(year.Businesses) + " businesses");
            if (year.Banks > 0) parts.Add(Words.Count(year.Banks, "bank"));
            return string.Join(", ", parts);
        }

        private static ReadableLine? LineOf(YearView year)
        {
            if (year.Worth.Count < 3) return null;
            var points = new List<WorthPoint>();
            for (int i = 0; i < year.Worth.Count; i++)
            {
                // The last ones are firsts of months, and the very last is the end of the year.
                int month = 13 - (year.Worth.Count - 1) + i;
                GameDate day = i == year.Worth.Count - 1 ? GameDate.Of(year.Year, 12, 31) : i == 0 ? year.From : GameDate.Of(year.Year, Math.Max(1, Math.Min(12, month)), 1);
                points.Add(new WorthPoint(day, year.Worth[i]));
            }
            return ChartScreens.Worth(points, null);
        }

        /// <summary>The most valuable building of the player, or the home they rent.</summary>
        private async Task<string> PictureAsync()
        {
            LotQuote? best = null;
            EstateView estate = await _kit.Game.GetEstateAsync();
            if (estate.Exists) foreach (LotQuote lot in estate.Mine) if (lot.Building.Length > 0 && (best == null || lot.Value > best.Value)) best = lot;
            return best != null ? "city/" + CityMap.PictureOf(best) : await EstateScreens.HomePictureAsync(_kit);
        }
    }
}
