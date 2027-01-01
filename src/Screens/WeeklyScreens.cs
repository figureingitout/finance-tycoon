using System;
using System.Threading.Tasks;
using Tycoon.Service;

namespace Tycoon.Screens
{
    /// <summary>A small goal for this week, for players who want one.</summary>
    internal sealed class WeeklyScreens
    {
        private const string MainPage = "portfolio";
        private readonly ScreenKit _kit;

        public WeeklyScreens(ScreenKit kit) { _kit = kit; }

        /// <summary>One line for the profile.</summary>
        public static string Summary(WeeklyView week) => week.Picked != null ? week.Picked.Title + (week.Picked.Progress.Length == 0 ? "" : ", " + week.Picked.Progress) : week.Skipped ? "None this week" : week.Offers.Count == 0 ? "None right now" : "Pick one of " + (week.Offers.Count == 1 ? "one" : week.Offers.Count == 2 ? "two" : "three");

        /// <summary>On the first page, the picked goal, or that there are some to pick from.</summary>
        /// <param name="isBusy">True while something more important waits there. Then only a picked goal is shown.</param>
        public static async Task AddRowAsync(Page page, ScreenKit kit, bool isBusy)
        {
            WeeklyView week = await kit.Game.GetWeeklyAsync();
            if (week.Picked != null) page.Add("weekly", Row(week.Picked, kit.Go("Open", "Open your weekly goal", "weekly")));
            else if (!isBusy && week.Offers.Count > 0 && week.DoneThisWeek == 0) page.Add("weekly", new RowItem { Icon = "weekly", Title = "Pick a goal for this week", Detail = "Three that fit how you play", Tap = kit.Go("Open", "Open weekly goals", "weekly") });
        }

        /// <summary>Something that is done in one go has no bar.</summary>
        private static double MeterOf(WeeklyGoalView goal) => goal.Progress.Length == 0 ? -1 : (double)goal.Part.ToDecimal();

        private static RowItem Row(WeeklyGoalView goal, PageButton tap) => new RowItem { Icon = "weekly", Title = goal.Title, Detail = goal.Progress.Length == 0 ? "Your weekly goal" : "Weekly goal, " + goal.Progress, Meter = MeterOf(goal), Tap = tap };

        public async Task AddWeeklyAsync(Page page)
        {
            page.Title = "Weekly goals";
            WeeklyView week = await _kit.Game.GetWeeklyAsync();
            page.Subtitle = week.DaysLeft <= 1 ? "A new week begins tomorrow" : "A new week begins in " + week.DaysLeft + " days";
            if (week.Picked is WeeklyGoalView mine)
            {
                var card = page.Add("mine", new CardItem { Kind = CardKind.Step, Title = mine.Title, Detail = mine.Progress.Length == 0 ? mine.Text : mine.Text + " So far: " + mine.Progress + ".", Meter = MeterOf(mine) });
                if (mine.Place != MainPage) card.Actions.Add(_kit.Go("Go there", "Open the page where you can do it", mine.Place, ButtonStyle.Main));
                card.Actions.Add(Do("Let go of it", "Let go of this goal and pick another one", game => game.SkipWeeklyAsync().AsTask(), ButtonStyle.Quiet));
                page.Text("on", "It stays until you reach it, also when a new week begins.");
            }
            else if (week.Offers.Count > 0)
            {
                page.Text("pick", week.DoneThisWeek > 0 ? "Well done. If you like, pick another one." : "Pick one that you like, or none. They come from what you do in the game.");
                foreach (WeeklyGoalView offer in week.Offers)
                {
                    var card = page.Add("offer " + offer.Id, new CardItem { Kind = CardKind.Step, Title = offer.Title, Detail = offer.Text });
                    card.Actions.Add(Do("Pick this", "Pick the goal: " + offer.Title, game => game.PickWeeklyAsync(offer.Id).AsTask()));
                }
                page.Actions("others", Do("Three others", "Show three other goals", game => game.OtherWeeklyAsync().AsTask()), Do("Not this week", "No goal this week", game => game.SkipWeeklyAsync().AsTask(), ButtonStyle.Quiet));
            }
            else
            {
                page.Text("none", week.Skipped ? "No goal this week. New ones come on Monday." : "There is no goal for you right now.");
                if (week.Skipped) page.Actions("again", Do("Show me three after all", "Show three goals for this week", game => game.OtherWeeklyAsync().AsTask()));
            }
            if (week.DoneEver > 0) page.Add("count", new FiguresItem().Add("Reached this week", Words.Number(week.DoneThisWeek)).Add("Reached so far", Words.Number(week.DoneEver)).Add("Weeks in a row", Words.Number(week.Streak)).Add("Most weeks in a row", Words.Number(week.BestStreak)));
            if (week.Latest.Count > 0) page.Heading("Reached last");
            for (int i = 0; i < week.Latest.Count; i++) page.Add("done " + i, new RowItem { Icon = "weekly", Title = week.Latest[i] });
            page.Text("why", "Weekly goals go by the days of your real week. They are only for fun: they pay nothing, and you miss nothing without them.");
        }

        private PageButton Do(string label, string spoken, Func<LocalGameService, Task> run, ButtonStyle style = ButtonStyle.Second) => new PageButton(label, spoken, async () =>
        {
            await run(_kit.Game);
            return "";
        }, style);
    }
}
