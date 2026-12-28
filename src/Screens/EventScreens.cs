using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>What is going on in the world: the list of events, and one event with its headlines and what people expect.</summary>
    internal sealed class EventScreens
    {
        private const int PastShown = 12, LinesShown = 6;
        private readonly ScreenKit _kit;

        /// <summary>The event whose older headlines are open, or zero.</summary>
        private int _allLinesOf;

        public EventScreens(ScreenKit kit) => _kit = kit;

        public void Reset() => _allLinesOf = 0;

        /// <summary>The way in. On the market it only shows while something goes on.</summary>
        public async Task AddRowAsync(Page page, bool always)
        {
            EventsView view = await _kit.Game.GetEventsAsync();
            var open = view.Events.FindAll(item => !item.IsOver);
            if (open.Count == 0 && !always) return;
            string detail = "Recessions, booms and other big news";
            if (open.Count > 0)
            {
                detail = Name(open[0]);
                for (int i = 1; i < open.Count; i++) detail += i == open.Count - 1 ? " and " + Lower(Name(open[i])) : ", " + Lower(Name(open[i]));
            }
            page.Add("world", new RowItem { Icon = "world", Title = "What is going on", Detail = detail, Tap = _kit.Go("Open", "Open what is going on in the world", "world") });
        }

        /// <summary>Such as "Bank panic", "Signs of a recession" or "Property boom in New Yarrow".</summary>
        private static string Name(EventView item)
        {
            string name = item.Sector is Sector sector ? item.Title + ": " + Words.SectorName(sector).ToLowerInvariant() : item.CityName.Length > 0 ? item.Title + " in " + item.CityName : item.Title;
            return item.HasHappened || item.IsOver ? name : "Signs: " + Lower(name);
        }

        private static string Lower(string name) => char.ToLowerInvariant(name[0]) + name.Substring(1);

        // ---- The list --------------------------------------------------------------------------------------

        public async Task AddListAsync(Page page)
        {
            page.Title = "What is going on";
            EventsView view = await _kit.Game.GetEventsAsync();
            page.Text("about", "Big things that happen to the whole country, one line of business or one city. Most show warning signs first, and not every sign comes true.");
            page.Actions("how", _kit.Sheet("How events work", "How world events work", "term:world_event", ButtonStyle.Quiet));
            string group = "";
            int past = 0, open = 0;
            foreach (EventView item in view.Events)
            {
                string now = item.IsOver ? "Over" : "Right now";
                if (item.IsOver && ++past > PastShown) break;
                if (!item.IsOver) open++;
                if (now != group)
                {
                    if (item.IsOver && open == 0) AddQuiet(page, view);
                    page.Heading(now);
                }
                group = now;
                page.Add("event " + item.Number, new RowItem
                {
                    Icon = "world", Title = item.Lines[0].Text, Detail = Name(item) + (item.IsOver && !item.HasHappened ? " \u00B7 came to nothing \u00B7 " : " \u00B7 ") + item.Lines[0].Date.Words,
                    Tap = _kit.Go("Open", "Open " + Name(item), "event:" + item.Number.ToString(CultureInfo.InvariantCulture)),
                });
            }
            if (view.Events.Count == 0) AddQuiet(page, view);
        }

        private static void AddQuiet(Page page, EventsView view) =>
            page.Text("quiet", view.AreOn ? "Nothing big is going on right now." : "World events are turned off in this run.");

        // ---- One event -------------------------------------------------------------------------------------

        public async Task AddEventAsync(Page page, string about)
        {
            page.Title = "What is going on";
            int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number);
            EventView? item = (await _kit.Game.GetEventsAsync()).Events.Find(found => found.Number == number);
            if (item == null)
            {
                page.Text("gone", "This was too long ago. Nobody keeps its headlines any more.");
                return;
            }
            page.Title = Name(item);
            page.Text("state", item.IsOver ? item.HasHappened ? item.Lasts ? item.EndedWell ? "It lasted. What it changed stays." : "It did not last, and prices gave back much of the change." : item.EndedWell ? "It is over, and it ended better than many feared." : "It is over, and it ended badly. The damage stays." : "It came to nothing."
                : item.HasHappened ? "It is under way." : "So far there are only signs. It may come to nothing.", Tone.Normal);

            page.Heading(item.IsOver ? "What happened" : "The news so far");
            int shown = _allLinesOf == item.Number ? item.Lines.Count : Math.Min(LinesShown, item.Lines.Count);
            for (int i = 0; i < shown; i++) page.Add("line " + i, new RowItem { Title = item.Lines[i].Text, Detail = item.Lines[i].Date.Words });
            if (shown < item.Lines.Count) page.Actions("more", PageButton.Do("Older headlines", "Show older headlines", () => { _allLinesOf = item.Number; return ""; }, ButtonStyle.Quiet));

            if (!item.IsOver) AddOutlook(page, item);
            page.Heading("What it can do");
            for (int i = 0; i < item.Effects.Count; i++) page.Text("effect " + i, item.Effects[i], Tone.Normal);
            if (item.City >= 0) page.Add("city", new RowItem { Icon = "property", Title = item.CityName, Detail = "Prices, rents and jobs", Tap = _kit.Go("Open", "Open " + item.CityName, "city:" + item.City.ToString(CultureInfo.InvariantCulture)) });
            else page.Add("economy", new RowItem { Icon = "economy", Title = "The economy", Detail = "Rates, prices, jobs and growth", Tap = _kit.Go("Open", "Open the economy", "economy") });
            page.Text("note", Words.Disclaimer);
        }

        private void AddOutlook(Page page, EventView item)
        {
            bool signs = !item.HasHappened;
            page.Heading("What people expect");
            page.Add("next", new FiguresItem()
                .Add("Everyone waits for", item.Next)
                .Add("At the latest", item.NoLaterThan.Words)
                .Add(signs ? "Traders think it happens" : item.Lasts ? "Traders think it lasts" : "Traders expect a good end", StoryScreens.OutOfTen(item.Chance), _kit.Term("world_event")));
            AddMoves(page, "if-yes", signs ? "If it happens" : item.Lasts ? "If it lasts" : "If it ends well", item.Moves, true);
            AddMoves(page, "if-no", signs ? "If it comes to nothing" : item.Lasts ? "If it does not last" : "If it ends badly", item.Moves, false);
            page.Text("moves-note", "Moves from today's prices, for this news alone. Today's prices already hold what traders expect.");
        }

        private void AddMoves(Page page, string key, string title, List<EventMove> moves, bool yes)
        {
            page.Heading(title);
            var figures = page.Add(key, new FiguresItem());
            foreach (EventMove move in moves)
            {
                Fix size = yes ? move.IfYes : move.IfNo;
                bool none = size > -Fix.Ratio(5, 1000) && size < Fix.Ratio(5, 1000);
                figures.Add(move.IsCity ? "Homes and buildings" : move.Sector is Sector sector ? Words.SectorName(sector) + " shares" : "All shares", none ? "About the same" : "About " + Words.Percent(size, "0"), null, none ? Tone.Normal : Words.ToneOf(size));
            }
        }
    }
}
