using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>The property, companies and news tabs.</summary>
    internal sealed class PlaceScreens
    {
        private const string Housing = "housing";

        private readonly ScreenKit _kit;
        private readonly FirmScreens _firms;
        private NewsGroup _group;

        public PlaceScreens(ScreenKit kit, FirmScreens firms)
        {
            _kit = kit;
            _firms = firms;
        }

        /// <summary>The ID of where the player lives now.</summary>
        public static async Task<string> HomeAsync(ScreenKit kit)
        {
            foreach (LivingView kind in await kit.Game.GetLivingAsync())
            {
                if (kind.Id == Housing) return kind.Options.Find(option => option.Chosen)!.Id;
            }
            return "room";
        }

        public async Task AddPropertyAsync(Page page)
        {
            page.Title = "Property";
            foreach (LivingView kind in await _kit.Game.GetLivingAsync())
            {
                if (kind.Id != Housing) continue;
                LivingOptionView home = kind.Options.Find(option => option.Chosen)!;
                page.Add("home", new PictureItem { Name = "home-" + home.Id, Shows = "Your home: " + home.Name });
                page.Heading(home.Name);
                page.Add("home-figures", new FiguresItem().Add("Rent", home.MonthlyCost <= Money.Zero ? "Free" : Words.Money(home.MonthlyCost) + " a month")
                    .Add("Comfort", Words.Whole(home.Comfort), _kit.Term("comfort")));
                page.Heading("Other places to rent");
                LifeScreens.AddOptions(page, _kit, kind, true);
            }
            page.Heading("Buying property");
            page.Text("later", "Buying homes, shops, offices and land, and renting them out, comes in a later version. The map of the city will be here.");
        }

        public async Task AddCompaniesAsync(Page page)
        {
            page.Title = "My companies";
            PortfolioView mine = await _kit.Game.GetPortfolioAsync();
            await _firms.AddOwnAsync(page);
            page.Add("freight", new RowItem { Icon = "freight", Title = "Freight and storage", Detail = "Routes, loads on the way and goods you keep", Tap = _kit.Go("Open", "Open freight and storage", "freight") });
            page.Add("launches", new RowItem { Icon = "companies", Title = "New on the market", Detail = "Bid for shares before trading starts", Tap = _kit.Go("Open", "Open new companies", "launches") });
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

        public async Task AddNewsAsync(Page page)
        {
            page.Title = "News";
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

        public static void AddItem(Page page, ScreenKit kit, string key, NewsItem item)
        {
            string place = Routes.For(item.Topic, item.Company);
            if (item.Group == NewsGroup.Economy && item.Topic != NoticeTopic.Goods && item.Topic != NoticeTopic.Freight) place = "economy";
            if (item.Group == NewsGroup.Companies && place.Length == 0) place = "launches";
            page.Add(key, new RowItem
            {
                Icon = item.Kind == NoticeKind.Urgent ? "alert" : Routes.Icon(item.Topic, item.Group), Title = item.Text, Detail = item.Date.Words,
                Tap = place.Length == 0 ? null : kit.Go("Open", "Open what this is about", place),
            });
        }
    }
}
