using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>What happened while the player was away, or while time was skipped. Every line opens what it is about.</summary>
    internal sealed class AwayScreens
    {
        private const int MostLines = 12;

        private readonly ScreenKit _kit;

        public AwayScreens(ScreenKit kit) { _kit = kit; }

        public string Skip()
        {
            _kit.Nav.CloseAllSheets();
            _kit.Settings.Count("action skip a quarter");
            _kit.Session.Away = _kit.Game.SkipToNextQuarter(_kit.Settings.StopWhenNeeded);
            return "";
        }

        public async Task<Page> BuildAsync(AwayReport away)
        {
            var page = new Page { Subject = "away " + away.From.Words, Title = away.Skipped ? "What you skipped" : "While you were away" };
            page.Subtitle = away.Days == 0 ? "A few hours on " + away.To.Words : away.From.Words + " to " + away.To.Words + ", " + Words.Count(away.Days, "day");
            Money change = away.NetWorthAfter - away.NetWorthBefore;
            page.Add("worth", new HeroItem
            {
                Label = "Net worth", Value = Words.Money(away.NetWorthAfter), Change = change == Money.Zero ? "No change" : Words.Money(Words.Size(change)), ChangeTone = Words.ToneOf(change),
                Tap = Leave("Details", "Open net worth", "worth"),
            });
            NewsItem? reason = away.StoppedEarly && away.Yours.Count > 0 ? away.Yours.FindLast(item => item.Kind == NoticeKind.Urgent) ?? away.Yours.FindLast(item => item.Topic == NoticeTopic.PriceAlert) ?? away.Yours[away.Yours.Count - 1] : null;
            if (reason != null) page.Add("stopped", new CardItem { Kind = CardKind.Alert, Title = reason.Topic == NoticeTopic.PriceAlert ? "Time stopped for your price alert" : "Time stopped because something needs you", Detail = reason.Text });

            var income = new FiguresItem();
            Sum(income, away, "Pay", NoticeTopic.Work, true);
            Sum(income, away, "Dividends", NoticeTopic.Dividends, true);
            Sum(income, away, "Interest", NoticeTopic.Interest, true);
            Sum(income, away, "Living costs", NoticeTopic.Living, false);
            Sum(income, away, "Debt payments", NoticeTopic.Debts, false);
            Sum(income, away, "Tax", NoticeTopic.Taxes, false);
            if (income.Figures.Count > 0)
            {
                page.Heading("Money in and out");
                page.Items.Add(income);
                income.Key = "money";
            }

            List<NewsItem> yours = away.Yours.FindAll(item => item.Kind != NoticeKind.Quiet && item.Topic != NoticeTopic.Dividends && item.Topic != NoticeTopic.Interest && !(item.Topic == NoticeTopic.Work && item.Kind == NoticeKind.Income));
            AddLines(page, "What happened to you", "you", yours);
            AddLines(page, "Companies you own", "companies", away.News.FindAll(item => item.Group == NewsGroup.Companies));
            AddLines(page, "The economy", "economy", away.News.FindAll(item => item.Group == NewsGroup.Economy));
            if (yours.Count == 0 && away.News.Count == 0) page.Text("quiet", "A quiet time. Nothing else happened.");
            if (!away.Skipped) page.Text("rule", "While the app is closed, a game day takes an hour, for up to " + LocalGameService.LongestCatchUpDays + " game days. You can turn that off in Settings.");
            page.Footer.Add(PageButton.Do("Done", "Close the summary", () => { _kit.Session.Away = null; return ""; }, away.Skipped ? ButtonStyle.Second : ButtonStyle.Main));
            if (away.Skipped) page.Footer.Add(PageButton.Do("Skip another", "Skip to the next quarter again", Skip, ButtonStyle.Main));
            await Task.CompletedTask;
            return page;
        }

        private static void Sum(FiguresItem figures, AwayReport away, string label, NoticeTopic topic, bool income)
        {
            Money total = Money.Zero;
            foreach (NewsItem item in away.Yours)
            {
                if (item.Topic == topic && (topic == NoticeTopic.Work || !income ? income == (item.Kind == NoticeKind.Income) : true)) total += Words.Size(item.Amount);
            }
            if (total > Money.Zero) figures.Add(label, (income ? "+" : "-") + Words.Money(total));
        }

        private void AddLines(Page page, string title, string key, List<NewsItem> items)
        {
            if (items.Count == 0) return;
            page.Heading(title);

            // Newest first, and never so many that the important ones drown.
            items.Reverse();
            int most = items.Count < MostLines ? items.Count : MostLines;
            for (int i = 0; i < most; i++)
            {
                PlaceScreens.AddItem(page, _kit, key + " " + i, items[i]);
                if (page.Items[page.Items.Count - 1] is RowItem row && row.Tap != null) row.Tap = Leaving(row.Tap);
            }
            if (items.Count > most) page.Row(key + " more", items.Count - most + " more", "", "", Leave("Open", "Open the news", "news"));
        }

        /// <summary>Following a line closes the summary.</summary>
        private PageButton Leaving(PageButton button) => new PageButton(button.Label, button.Spoken, () => { _kit.Session.Away = null; return button.Run(); }, button.Style);
        private PageButton Leave(string label, string spoken, string place) => Leaving(_kit.Go(label, spoken, place));
    }
}
