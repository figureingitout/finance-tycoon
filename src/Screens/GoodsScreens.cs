using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>The list of goods, and one good with its regions, recipe and buyers.</summary>
    internal sealed class GoodsScreens
    {
        private const int CompaniesShown = 6;
        private readonly ScreenKit _kit;
        private bool _year = true;

        public GoodsScreens(ScreenKit kit) { _kit = kit; }

        /// <summary>Adds the list below the choices of the market screen.</summary>
        public async Task AddListAsync(Page page, string wanted)
        {
            GoodsView goods = await _kit.Game.GetGoodsAsync();
            page.Text("goods-means", "What companies buy and make. When a material gets dear, everyone who needs it earns less. Your own businesses buy at these prices too.");
            page.Actions("goods-more", _kit.Go("Freight and storage", "Open freight and storage", "freight"), _kit.Go("Other countries", "Open trade with other countries", "shipping"), _kit.Sheet("How goods work", "How goods work", "term:good", ButtonStyle.Quiet));
            string group = "";
            int shown = 0;
            foreach (GoodQuote good in goods.Goods)
            {
                if (wanted.Length > 0 && good.Name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) < 0 && good.Group.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (good.Group != group) page.Heading(good.Group);
                group = good.Group;
                shown++;
                page.Add("good " + good.Id, new RowItem
                {
                    Icon = good.InTrouble ? "alert" : "", Title = good.Name, Detail = "A " + good.Unit + (good.InTrouble ? " \u00B7 Output is cut" : "") + (good.Mine ? " \u00B7 You use it" : ""), Value = Words.Money(good.Price),
                    Note = Words.Move(good.MonthChange) + " in a month", NoteTone = Words.ToneOf(good.MonthChange), Tap = _kit.Go("Open", "Open " + good.Name, "good:" + good.Id),
                });
            }
            if (shown == 0) page.Text("none", goods.Exists ? "Nothing matches that." : "This run has no goods.");
        }

        public async Task AddGoodAsync(Page page, string id)
        {
            GoodView good = (await _kit.Game.GetGoodAsync(id))!;
            GoodQuote quote = good.Quote;
            page.Title = quote.Name;
            page.Subtitle = quote.Group;
            page.Add("price", new HeroItem { Label = "Average price of a " + quote.Unit, Value = Words.Money(quote.Price), Change = Words.Move(quote.MonthChange) + " in a month", ChangeTone = Words.ToneOf(quote.MonthChange), Note = quote.Mine ? "Your business uses it" : "" });
            foreach (RegionPrice region in good.Regions)
            {
                if (region.Trouble <= Fix.Zero) continue;
                page.Add("trouble " + region.Region, new CardItem { Kind = CardKind.Alert, Title = "Less is made in the " + region.Region, Detail = "Makers there are missing " + Words.Percent(region.Trouble, "0") + " of their usual output until about " + region.TroubleUntil.Words + "." });
            }
            bool year = _year;
            page.Add("chart", new ChartItem { Draw = (width, height, text) => ChartScreens.Goods(quote.Name, year ? good.Weeks : good.Days, year, good.PricedOn, width, height, text) });
            var range = page.Add("range", new ChipsItem());
            foreach ((string label, bool years) in new[] { ("3 months", false), ("5 years", true) })
            {
                PageButton chip = PageButton.Do(label, "Chart of " + label, () => { _year = years; return ""; });
                chip.Selected = _year == years;
                range.Choices.Add(chip);
            }

            page.Heading("Where it is made and sold");
            foreach (RegionPrice region in good.Regions)
            {
                page.Add("region " + region.Region, new RowItem
                {
                    Title = region.Region, Detail = region.Made <= Fix.Zero ? "None is made here" : Words.Percent(region.Made, "0") + " of all that is made", Value = Words.Money(region.Price), Meter = Math.Min(1, (double)region.Made.ToDecimal()),
                });
            }
            page.Add("figures", new FiguresItem()
                .Add("Importers ask", Words.Money(good.ImportPrice), _kit.Term("import_price"))
                .Add("In store", Words.Whole(good.DaysInStore) + " days of sales", _kit.Term("days_in_store")).Add("Normal", good.NormalDaysInStore + " days of sales", _kit.Term("days_in_store"))
                .Add("Over a year", Words.Signed(good.YearChange), null, Words.ToneOf(good.YearChange)));
            await AlertScreens.AddRowAsync(page, _kit, "good:" + id, quote.Name);

            await TradeScreens.AddToGoodAsync(page, _kit, id);
            if (quote.CanKeep)
            {
                List<KeptView> kept = (await _kit.Game.GetFreightAsync()).Kept.FindAll(item => item.Good == id);
                if (kept.Count > 0) page.Heading("Yours in store", _kit.Go("All", "Open freight and storage", "freight"));
                foreach (KeptView item in kept)
                {
                    page.Add("kept " + item.RegionId, new RowItem { Title = item.Region, Detail = item.Amount, Value = Words.Money(item.Worth), Tap = _kit.Go("Open", "Open your " + item.Name + " in the " + item.Region, "kept:" + id + ":" + item.RegionId) });
                }
                page.Footer.Add(_kit.Go("Buy to keep", "Buy " + quote.Name.ToLowerInvariant() + " to keep", "keep:" + id, ButtonStyle.Main));
            }

            ContractScreens.AddExpected(page, _kit, await _kit.Game.GetMarketAsync(), item => item.Subject == id);
            AddGoods(page, "Made from", "from", good.MadeFrom, "of its price", "It comes straight from the ground, forest or field.");
            AddGoods(page, "Needed for", "into", good.UsedIn, "of their price", "No other good on this list needs it.");
            AddCompanies(page, "Listed companies that make it", "maker", good.Makers, "of its sales");
            AddCompanies(page, "Listed companies that buy it", "buyer", good.Buyers, "of its materials");
            page.Text("note", Words.Disclaimer);
        }

        private void AddGoods(Page page, string title, string key, List<GoodLink> links, string share, string none)
        {
            page.Heading(title);
            foreach (GoodLink link in links)
                page.Add(key + " " + link.Id, new RowItem { Title = link.Name, Detail = Words.Percent(link.Share, "0") + " " + share, Meter = Math.Min(1, (double)link.Share.ToDecimal()), Tap = _kit.Go("Open", "Open " + link.Name, "good:" + link.Id) });
            if (links.Count == 0) page.Text(key + " none", none);
        }

        private void AddCompanies(Page page, string title, string key, List<GoodLink> links, string share)
        {
            if (links.Count == 0) return;
            page.Heading(title);
            for (int i = 0; i < Math.Min(CompaniesShown, links.Count); i++)
                page.Add(key + " " + links[i].Id, new RowItem { Title = links[i].Name, Detail = Words.Percent(links[i].Share, "0") + " " + share, Tap = _kit.Go("Open", "Open " + links[i].Name, "company:" + links[i].Id) });
            if (links.Count > CompaniesShown) page.Text(key + " more", "And " + (links.Count - CompaniesShown) + " more.");
        }

        /// <summary>What a listed company buys and makes, on its own page.</summary>
        public static void AddLinks(Page page, ScreenKit kit, CompanyView company)
        {
            if (company.Uses.Count + company.Makes.Count + company.Carries.Count == 0) return;
            page.Heading("What it makes and buys");
            foreach (GoodLink link in company.Carries)
                page.Add("carries " + link.Id, new RowItem { Title = link.Name, Detail = "It sells this: " + Words.Percent(link.Share, "0") + " of its sales", Tap = kit.Go("Open", "Open freight and storage", "freight") });
            foreach (GoodLink link in company.Makes)
                page.Add("makes " + link.Id, new RowItem { Title = link.Name, Detail = "It makes this: " + Words.Percent(link.Share, "0") + " of its sales", Tap = kit.Go("Open", "Open " + link.Name, "good:" + link.Id) });
            foreach (GoodLink link in company.Uses)
                page.Add("uses " + link.Id, new RowItem { Title = link.Name, Detail = "It buys this: " + Words.Percent(link.Share, "0") + " of its materials", Tap = kit.Go("Open", "Open " + link.Name, "good:" + link.Id) });
        }
    }
}
