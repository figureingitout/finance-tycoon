using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>The companies and news tabs.</summary>
    internal sealed class PlaceScreens
    {
        private readonly ScreenKit _kit;
        private readonly FirmScreens _firms;
        private readonly BankScreens _banks;
        private readonly EventScreens _events;
        private NewsGroup _group;

        public PlaceScreens(ScreenKit kit, FirmScreens firms, BankScreens banks, EventScreens events)
        {
            _kit = kit;
            _firms = firms;
            _banks = banks;
            _events = events;
        }

        public async Task AddCompaniesAsync(Page page)
        {
            page.Title = "My companies";
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            await _firms.AddOwnAsync(page);
            await _banks.AddOwnAsync(page);
            page.Add("freight", new RowItem { Icon = "freight", Title = "Freight and storage", Detail = "Routes, loads on the way and goods you keep", Tap = _kit.Go("Open", "Open freight and storage", "freight") });
            page.Add("launches", new RowItem { Icon = "companies", Title = "New on the market", Detail = "Order shares before trading starts", Tap = _kit.Go("Open", "Open new companies", "launches") });
            page.Heading("Your part of listed companies", _kit.Go("Market", "Open the market", "market"));
            bool any = false;
            foreach (PositionView position in mine.Positions)
            {
                if (position.Shares <= 0 || position.Quote.Kind != AssetKind.Share) continue;
                CompanyView company = (await _kit.Game.GetCompanyAsync(position.Quote.Id))!;
                any = true;
                page.Add("part " + position.Quote.Id, new RowItem
                {
                    Title = position.Quote.Name, Detail = Words.SectorName(position.Quote.Sector), Value = Words.Money(position.Value), Note = (company.IsMine ? "You run it \u00B7 " : "") + Part(position.Shares, company.Shares), NoteTone = company.IsMine ? Tone.Accent : Tone.Quiet,
                    Tap = _kit.Go("Open", "Open " + position.Quote.Name, "company:" + position.Quote.Id),
                });
            }
            if (!any) page.Text("none", "You do not own part of any company yet. Even one share makes you an owner.");

            page.Heading("Your side work", _kit.Go("Change", "Open work", "work"));
            any = false;
            foreach (SideWorkView work in await _kit.Game.GetSideWorkAsync())
            {
                if (!work.Started && work.WeeklyHours == 0) continue;
                any = true;
                page.Row("side " + work.Id, work.Name, work.WeeklyHours == 0 ? "No weekly hours planned" : work.WeeklyHours + " hours every week", "About " + Words.Money(work.HourlyProfit) + " an hour", _kit.Go("Open", "Open work", "work"));
            }
            if (!any) page.Text("no-side", "None yet.");
        }

        private static string Part(long mine, long all)
        {
            decimal share = all <= 0 ? 0 : (decimal)mine / all * 100;
            return share == 0 ? "0%" : share < 0.0001m ? "Under 0.0001% of it" : share.ToString(share < 0.01m ? "0.0000" : share < 1 ? "0.000" : "0.00", CultureInfo.InvariantCulture) + "% of it";
        }

        /// <summary>All news, or only that of one day.</summary>
        public async Task AddNewsAsync(Page page, string day)
        {
            page.Title = "News";
            if (int.TryParse(day, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
            {
                await AddDayAsync(page, number);
                return;
            }
            await _events.AddRowAsync(page, true);
            var groups = page.Add("group", new ChipsItem());
            foreach ((NewsGroup group, string label) in new[] { (NewsGroup.You, "For you"), (NewsGroup.Economy, "Economy and goods"), (NewsGroup.Companies, "Companies") })
            {
                NewsGroup target = group;
                PageButton chip = PageButton.Do(label, "News: " + label, () => { _group = target; return ""; });
                chip.Selected = _group == group;
                groups.Choices.Add(chip);
            }
            IReadOnlyList<NewsItem> news = await _kit.Game.GetNewsAsync(_group);
            int shown = 0;
            for (int i = 0; i < news.Count; i++)
            {
                if (news[i].Kind == NoticeKind.Quiet) continue;
                AddItem(page, _kit, "news " + shown++, news[i]);
            }
            if (shown == 0) page.Text("none", "Nothing yet. News arrives as time passes.");
        }

        private async Task AddDayAsync(Page page, int day)
        {
            page.Title = GameDate.FromDayNumber(day).Words;
            page.Subtitle = "What happened that day";
            int shown = 0;
            foreach ((NewsGroup group, string label) in new[] { (NewsGroup.You, "For you"), (NewsGroup.Companies, "Companies"), (NewsGroup.Economy, "Economy and goods") })
            {
                bool any = false;
                foreach (NewsItem item in await _kit.Game.GetNewsAsync(group))
                {
                    if (item.Kind == NoticeKind.Quiet || item.Date.DayNumber != day) continue;
                    if (!any) page.Heading(label);
                    any = true;
                    AddItem(page, _kit, "news " + shown++, item);
                }
            }
            if (shown == 0) page.Text("none", "There is no news from this day.");
            page.Row("all", "All news", "", "", _kit.Go("Open", "Open all news", "news"));
        }

        public static void AddItem(Page page, ScreenKit kit, string key, NewsItem item)
        {
            // News without a page of its own leads to its day, which is where the reader may be already.
            string place = Routes.For(item);
            if (place == Routes.NewsOf(item.Date)) place = "";
            page.Add(key, new RowItem
            {
                Icon = item.Kind == NoticeKind.Urgent ? "alert" : Routes.Icon(item.Topic, item.Group), Title = item.Text, Detail = item.Date.Words,
                Tap = place.Length == 0 ? null : kit.Go("Open", "Open what this is about", place),
            });
        }
    }
}
