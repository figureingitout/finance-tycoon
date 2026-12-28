using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>What is going on around companies: the list of stories, and one story on a company's page.</summary>
    internal sealed class StoryScreens
    {
        private const int LinesShown = 5;
        private readonly ScreenKit _kit;

        public StoryScreens(ScreenKit kit) => _kit = kit;

        /// <summary>The way in from the market.</summary>
        public async Task AddRowAsync(Page page)
        {
            int open = 0, mine = 0;
            foreach (StoryView story in await _kit.Game.GetStoriesAsync())
            {
                if (story.IsOver) continue;
                open++;
                if (story.Quote.Held != 0) mine++;
            }
            page.Add("stories", new RowItem
            {
                Icon = "news", Title = "Stories to watch",
                Detail = open == 0 ? "Court cases, takeovers and more" : Number(open) + " under way" + (mine == 0 ? "" : ", " + Words.Number(mine) + " about your shares"),
                Tap = _kit.Go("Open", "Open stories to watch", "stories"),
            });
        }

        private static string Number(int stories) => stories == 1 ? "1 story" : Words.Number(stories) + " stories";

        public async Task AddListAsync(Page page)
        {
            page.Title = "Stories to watch";
            IReadOnlyList<StoryView> stories = await _kit.Game.GetStoriesAsync();
            page.Text("about", "Things that go on around a company for weeks. Read the hints, decide how you think it ends, and remember that nobody knows for sure.");
            page.Actions("how", _kit.Sheet("How stories work", "How stories work", "term:story", ButtonStyle.Quiet));
            string group = "";
            foreach (StoryView story in stories)
            {
                string now = story.IsOver ? "Just ended" : story.Quote.Held != 0 ? "About your shares" : "Under way";
                if (now != group) page.Heading(now);
                group = now;
                page.Add("story " + story.Quote.Id, new RowItem
                {
                    Title = story.Lines[0].Text, Detail = story.Title + " \u00B7 " + story.Lines[0].Date.Words,
                    Value = Words.Price(story.Quote.Price), Note = Words.Move(story.Quote.MonthChange) + " in a month", NoteTone = Words.ToneOf(story.Quote.MonthChange),
                    Tap = _kit.Go("Open", "Open " + story.Quote.Name, "company:" + story.Quote.Id),
                });
            }
            if (stories.Count == 0) page.Text("none", "Nothing is going on right now. New stories begin every few days.");
            page.Text("note", Words.Disclaimer);
        }

        /// <summary>The part of a company's page about its story.</summary>
        public void Add(Page page, StoryView story)
        {
            page.Heading(story.IsOver ? "What happened" : "The story so far", _kit.Go("All stories", "Open all stories", "stories"));
            for (int i = 0; i < Math.Min(LinesShown, story.Lines.Count); i++)
            {
                StoryLine line = story.Lines[i];
                page.Add("story line " + i, new RowItem { Title = line.Text, Detail = line.Date.Words + (i == 0 ? " \u00B7 " + story.Title : "") });
            }
            if (story.Other.Length > 0) page.Add("story other", new RowItem { Icon = "companies", Title = story.Other, Detail = "The other company in this story", Tap = _kit.Go("Open", "Open " + story.Other, "company:" + story.OtherId) });
            if (story.IsOver) return;
            page.Add("story next", new FiguresItem()
                .Add("Everyone waits for", story.Next)
                .Add("At the latest", story.NoLaterThan.Words)
                .Add("Traders expect a good end", OutOfTen(story.Chance), _kit.Term("story"))
                .Add("If it ends well", "About " + Rounded(story.IfGood), _kit.Term("story"), Words.ToneOf(story.IfGood))
                .Add("If it ends badly", "About " + Rounded(story.IfBad), _kit.Term("story"), Words.ToneOf(story.IfBad)));
        }

        internal static string OutOfTen(Fix chance)
        {
            int tenths = (int)Math.Round(chance.ToDecimal() * 10, MidpointRounding.AwayFromZero);
            return tenths < 1 ? "Under 1 in 10" : tenths > 9 ? "Over 9 in 10" : tenths + " in 10";
        }

        private static string Rounded(Fix move) => Words.Percent(move < Fix.Zero ? -move : move, "0");
    }
}
