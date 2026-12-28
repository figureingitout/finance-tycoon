using System.Collections.Generic;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.World
{
    public enum EventStage
    {
        /// <summary>There are warning signs. It may come to nothing.</summary>
        Signs = 1,

        /// <summary>It has happened and goes on.</summary>
        Course = 2,
        Over = 3,
    }

    /// <summary>What an event does to one part of the market, or to a city. Moves are powers of e.</summary>
    internal sealed class EventPush
    {
        /// <summary>Zero for the whole market, below zero for the city, or a line of business.</summary>
        public int Of;

        /// <summary>For an event of normal size: the move when it happens, and how far apart the good and the bad end are.</summary>
        public Fix Hit, Swing;

        /// <summary>What is left after each end of the stage, where 1 is the worth before the event.</summary>
        public Fix IfYes = Fix.One, IfNo = Fix.One;

        /// <summary>What it did last, as a power of e.</summary>
        public Fix Now;

        internal static EventPush Sync(StateSync s, EventPush item)
        {
            item ??= new EventPush();
            item.Of = s.Value("of", item.Of);
            item.Hit = s.Value("hit", item.Hit);
            item.Swing = s.Value("swing", item.Swing);
            item.IfYes = s.Value("if_yes", item.IfYes);
            item.IfNo = s.Value("if_no", item.IfNo);
            item.Now = s.Value("now", item.Now);
            return item;
        }
    }

    /// <summary>
    /// Something that happens to the whole country, a line of business or a city. How each stage ends is decided on its
    /// first day and stays hidden. Each headline is a hint, and prices move to what the crowd makes of it.
    /// </summary>
    public sealed class WorldEvent
    {
        public int Number { get; internal set; }
        public string Kind { get; internal set; } = "";
        public EventStage Stage { get; internal set; }

        /// <summary>The line of business that was picked, or null.</summary>
        public Sector? Sector { get; internal set; }

        /// <summary>The city it happens in, or -1.</summary>
        public int City { get; internal set; } = -1;

        /// <summary>How large it is, where 1 is usual.</summary>
        public Fix Size { get; internal set; } = Fix.One;
        internal bool EndsYes;

        /// <summary>How likely other traders think a yes is: that it happens at all, or later that it ends well.</summary>
        public Fix Chance { get; internal set; }
        internal int BeatsLeft;
        internal GameDate Next;
        public GameDate Began { get; internal set; }

        /// <summary>The day it happened. Nothing for one that has not, or that came to nothing.</summary>
        public GameDate Struck { get; internal set; }
        public bool HasStruck => Struck != default;
        public GameDate Ended { get; internal set; }

        /// <summary>Whether it ended well. Only for one that happened and is over.</summary>
        public bool EndedWell { get; internal set; }

        /// <summary>The drop in spending it brought, as a part.</summary>
        internal Fix Spending;
        internal List<EventPush> Pushes { get; } = new List<EventPush>();

        /// <summary>Everything published so far, oldest first.</summary>
        public List<StoryLine> Lines { get; } = new List<StoryLine>();
        public bool IsOver => Stage == EventStage.Over;

        internal static WorldEvent Sync(StateSync s, WorldEvent item)
        {
            item ??= new WorldEvent();
            item.Number = s.Value("number", item.Number);
            item.Kind = s.Value("kind", item.Kind);
            item.Stage = (EventStage)s.Value("stage", (int)item.Stage);
            int sector = s.Value("sector", item.Sector == null ? 0 : (int)item.Sector.Value);
            item.Sector = sector == 0 ? (Sector?)null : (Sector)sector;
            item.City = s.Value("city", item.City);
            item.Size = s.Value("size", item.Size);
            item.EndsYes = s.Value("ends_yes", item.EndsYes);
            item.Chance = s.Value("chance", item.Chance);
            item.BeatsLeft = s.Value("beats_left", item.BeatsLeft);
            item.Next = s.Value("next", item.Next);
            item.Began = s.Value("began", item.Began);
            item.Struck = s.Value("struck", item.Struck);
            item.Ended = s.Value("ended", item.Ended);
            item.EndedWell = s.Value("ended_well", item.EndedWell);
            item.Spending = s.Value("spending", item.Spending);
            s.List("pushes", item.Pushes, EventPush.Sync);
            s.List("lines", item.Lines, StoryLine.Sync);
            return item;
        }
    }

    internal static class EventMath
    {
        private static readonly Fix Smallest = Fix.Ratio(25, 100), Widest = Fix.Ratio(90, 100);

        /// <summary>
        /// What a drop in spending of 100% would pull shares down by in the months after it, through profits, rates and
        /// lenders. Measured with pairs of worlds that differ in nothing else. In months and in hundredths.
        /// </summary>
        private static readonly int[] Months = { 0, 1, 3, 6, 9, 12, 18, 24, 30, 36, 48 };
        private static readonly int[] Pull = { 0, 25, 90, 190, 225, 215, 170, 130, 85, 50, 0 };
        private const int LastDay = 48 * 30;

        /// <summary>The part of a slump that has reached the figures by now, and that shares held in their price from the first day.</summary>
        public static Fix AlreadyExpected(Fix drop, long days)
        {
            if (drop <= Fix.Zero || days <= 0 || days >= LastDay) return Fix.Zero;
            int at = 1;
            while (Months[at] * 30 < days) at++;
            long from = Months[at - 1] * 30, to = Months[at] * 30;
            Fix part = Fix.Ratio(days - from, to - from);
            return drop * (Fix.Ratio(Pull[at - 1], 100) + part * Fix.Ratio(Pull[at] - Pull[at - 1], 100));
        }

        public static bool IsFelt(Fix drop, long days) => drop > Fix.Zero && days < LastDay;

        /// <summary>Before it happens: yes brings the whole move, and no takes prices back to where they were.</summary>
        public static void PrepareSigns(EventPush push, Fix size)
        {
            push.IfYes = Fix.Max(Smallest, Fix.One + push.Hit * size);
            push.IfNo = Fix.One;
        }

        /// <summary>Works out both ends so that today's price is a fair bet between them.</summary>
        public static void PrepareCourse(EventPush push, Fix size, Fix chance)
        {
            Fix now = Fix.Max(Smallest + Fix.Ratio(5, 100), Fix.One + push.Hit * size);
            bool up = push.Swing >= Fix.Zero;
            Fix swing = Fix.Min(Fix.Min((up ? push.Swing : -push.Swing) * size, Widest), (now - Smallest) / (up ? chance : Fix.One - chance));
            if (!up) swing = -swing;
            push.IfYes = now + (Fix.One - chance) * swing;
            push.IfNo = now - chance * swing;
        }

        /// <summary>What everyone expects of it today, as a power of e.</summary>
        public static Fix Expected(EventPush push, Fix chance) => FixMath.Ln(chance * push.IfYes + (Fix.One - chance) * push.IfNo);

        /// <summary>What the crowd believes after one more hint.</summary>
        public static Fix After(Fix chance, bool yes, Fix trust)
        {
            if (!yes) trust = Fix.One - trust;
            return chance * trust / (chance * trust + (Fix.One - chance) * (Fix.One - trust));
        }
    }
}
