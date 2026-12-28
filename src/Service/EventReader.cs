using System;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Builds what the screens show about world events. How one will end is never part of it.</summary>
    internal static class EventReader
    {
        private const int Weekend = 2;

        public static EventsView All(GameWorld world)
        {
            var view = new EventsView { AreOn = world.HasWorldEvents && world.Rules.WorldEvents };
            for (int i = world.WorldEvents.Count - 1; i >= 0; i--) if (!world.WorldEvents[i].IsOver) view.Events.Add(Of(world, world.WorldEvents[i]));
            for (int i = world.WorldEvents.Count - 1; i >= 0; i--) if (world.WorldEvents[i].IsOver) view.Events.Add(Of(world, world.WorldEvents[i]));
            return view;
        }

        /// <summary>The number of the event that published a headline, or zero.</summary>
        public static int Behind(GameWorld world, string headline)
        {
            string text = headline.TrimEnd('.');
            for (int i = world.WorldEvents.Count - 1; i >= 0; i--)
                if (world.WorldEvents[i].Lines.Exists(line => line.Text == text)) return world.WorldEvents[i].Number;
            return 0;
        }

        private static EventView Of(GameWorld world, WorldEvent item)
        {
            EventSettings kind = world.EventKind(item.Kind)!;
            var view = new EventView
            {
                Number = item.Number, Title = kind.Title, Sector = item.Sector, City = item.City, CityName = item.City >= 0 ? world.PlaceOf(item) : "",
                HasHappened = item.HasStruck, IsOver = item.IsOver, EndedWell = item.EndedWell, Lasts = kind.Lasts, Chance = item.Chance,
            };
            view.Effects.AddRange(kind.Effects);
            for (int i = item.Lines.Count - 1; i >= 0; i--) view.Lines.Add(item.Lines[i]);
            if (item.IsOver) return view;
            EventStageSettings stage = item.HasStruck ? kind.Course : kind.Signs!;
            view.Next = stage.Next;
            view.NoLaterThan = (item.HasStruck ? item.Struck : item.Began).AddDays((stage.MostBeats + 1) * (stage.MostDays + Weekend));
            AddMove(world, item, view, null, false);
            foreach (Sector sector in (Sector[])Enum.GetValues(typeof(Sector))) AddMove(world, item, view, sector, false);
            AddMove(world, item, view, null, true);
            return view;
        }

        private static void AddMove(GameWorld world, WorldEvent item, EventView view, Sector? sector, bool city)
        {
            if (!world.MovesOf(item, sector, city, out Fix ifYes, out Fix ifNo)) return;

            // An event that moves all shares and one line of business still more adds up for that line.
            if (sector != null && world.MovesOf(item, null, false, out Fix allYes, out Fix allNo)) (ifYes, ifNo) = (Both(ifYes, allYes), Both(ifNo, allNo));
            view.Moves.Add(new EventMove { Sector = sector, IsCity = city, IfYes = ifYes, IfNo = ifNo });
        }

        private static Fix Both(Fix one, Fix other) => (Fix.One + one) * (Fix.One + other) - Fix.One;
    }
}
