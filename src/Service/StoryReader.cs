using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what the screens show about company stories. How a story will end is never part of it.</summary>
    internal static class StoryReader
    {
        private const int DaysShownAfter = 60;
        private const int Weekend = 2;

        /// <summary>Stories under way, those of the player's own shares first and then the newest headline first. Those that just ended come last.</summary>
        public static List<StoryView> All(GameWorld world)
        {
            var found = new List<StoryView>();
            if (!world.HasMarket) return found;
            foreach (Company company in world.Companies.Companies)
            {
                StoryView? story = Of(world, company);
                if (story != null) found.Add(story);
            }
            found.Sort((a, b) =>
            {
                int order = a.IsOver.CompareTo(b.IsOver);
                if (order == 0) order = (b.Quote.Held != 0).CompareTo(a.Quote.Held != 0);
                if (order == 0) order = b.Lines[0].Date.CompareTo(a.Lines[0].Date);
                return order != 0 ? order : string.CompareOrdinal(a.Quote.Name, b.Quote.Name);
            });
            return found;
        }

        public static StoryView? Of(GameWorld world, Company company)
        {
            Story? story = company.Story;
            StorySettings? kind = story == null ? null : world.Companies.StoryKind(story.Kind);
            if (story == null || kind == null || story.Lines.Count == 0) return null;
            GameDate last = story.Lines[story.Lines.Count - 1].Date;
            if (story.IsOver && world.Today > last.AddDays(DaysShownAfter)) return null;
            var view = new StoryView
            {
                Quote = MarketReader.Quote(world, company.Listing), Title = kind.Title, IsOver = story.IsOver, Next = kind.Next, Chance = story.Chance,
                NoLaterThan = story.Lines[0].Date.AddDays((kind.MostBeats + 1) * (kind.MostDays + Weekend)), IfGood = story.MoveIfGood, IfBad = story.MoveIfBad,
            };
            if (story.Rival >= 0)
            {
                view.OtherId = world.IdOf(story.Rival);
                view.Other = world.NameOf(story.Rival);
            }
            for (int i = story.Lines.Count - 1; i >= 0; i--) view.Lines.Add(story.Lines[i]);
            return view;
        }
    }
}
