using System;
using Tycoon.Sim.Core;

namespace Tycoon.Sim.Companies
{
    /// <summary>
    /// Something that may throw a price far within some days: how likely it is, how far it goes, and which way it goes on
    /// average. Both sizes are parts of the price.
    /// </summary>
    public readonly struct BigEvent
    {
        public readonly Fix Chance, Size, Move;

        public BigEvent(Fix chance, Fix size, Fix move)
        {
            Chance = Fix.Clamp(chance, Fix.Zero, Fix.One);
            Size = size;
            Move = move;
        }
    }

    /// <summary>What people who trade options count on. It uses only what everybody can see, never how a story ends or when.</summary>
    public sealed partial class CompanyEngine
    {
        private static readonly Fix CrazeLoses = Fix.Ratio(60, 100), LossSpread = Fix.Ratio(26, 100), NearlyOver = Fix.Ratio(1, 100_000);

        /// <summary>The chance that something with this chance on each day happens within some days.</summary>
        public static Fix Within(Fix eachDay, Fix days) => eachDay >= Fix.One ? Fix.One : eachDay <= Fix.Zero ? Fix.Zero : Fix.One - FixMath.Exp(FixMath.Ln(Fix.One - eachDay) * days);

        /// <summary>How much more than usual a share swings on every day of a craze, as a part of its squared move.</summary>
        public static readonly Fix HotStir = Fix.Ratio(70, 10);

        /// <summary>The most that lenders ask for a hot share on each workday, as a part of its price. When it is worth more to them, they lend none.</summary>
        private static readonly Fix MostCrazeFee = Fix.Ratio(3, 100);

        /// <summary>
        /// How much a hot share falls on an average workday, as a part of its price. A craze is a slightly bad bet for whoever
        /// joins in, and a worse one the further it has run, so whoever lends the shares to bet against it asks for that much.
        /// </summary>
        public static Fix CrazeFalls(Company c) => Fix.Min(MostCrazeFee, CrazeFall(c));

        /// <summary>Whether a craze has run so far that nobody lends its shares any more.</summary>
        public static bool NobodyLends(Company c) => CrazeFall(c) > MostCrazeFee;

        private static Fix CrazeFall(Company c)
        {
            if (!c.IsHot) return Fix.Zero;
            CrazeAhead(c, 1000, out _, out Fix left, out Fix days);
            return Fix.Max(Fix.Zero, Fix.One - left) / days;
        }

        /// <summary>
        /// What a craze does to the price of a hot share: whether it ends, how far the price climbs until then, and what is
        /// left of today's price on average.
        /// </summary>
        /// <param name="nights">Workdays that begin until then, because crazes end in the morning.</param>
        /// <param name="days">How many of those days it lasts on average.</param>
        public static BigEvent CrazeAhead(Company c, int nights, out Fix climbs, out Fix left, out Fix days)
        {
            climbs = days = Fix.Zero;
            left = Fix.One;
            if (!c.IsHot || nights <= 0) return default;
            Fix lasts = Fix.One, heat = c.Heat, climb = FixMath.Exp(c.HeatSpeed), price = Fix.One, ended = Fix.Zero, middle = Fix.Zero, squares = Fix.Zero;
            for (int i = 0; i < nights && lasts > NearlyOver; i++)
            {
                Fix kept = FixMath.Exp(-((heat - ColdestHeat) * CrazeLoses));
                Fix chance = heat >= HottestHeat ? Fix.One : Fix.Min(Half, (climb - Fix.One) / (climb - kept) * CrazeOdds);
                Fix now = lasts * chance, moved = heat - c.Heat - (heat - ColdestHeat) * CrazeLoses, spread = (heat - ColdestHeat) * LossSpread;
                ended += now * price * kept;
                middle += now * moved;
                squares += now * (moved * moved + spread * spread);
                days += lasts;
                lasts -= now;
                heat += c.HeatSpeed;
                price *= climb;
            }
            climbs = price - Fix.One;
            left = ended + lasts * price;
            Fix over = Fix.One - lasts;
            middle /= over;
            return new BigEvent(over, FixMath.Sqrt(Fix.Max(Fix.Zero, squares / over - middle * middle)), Fix.Zero);
        }

        /// <summary>A new craze in a share that has them now and then.</summary>
        public static BigEvent CrazeBegins(Company c, Fix days) =>
            c.IsHot || c.Settings.Hype <= Fix.Zero ? default : new BigEvent(Within(c.Settings.Hype * Fix.Ratio(1, TradingDaysInYear), days), Fix.Ratio(35, 100), Fix.Ratio(20, 100));

        /// <summary>
        /// The end of a story that has begun, such as a judge's ruling. Everybody knows how many headlines such stories usually
        /// have and how many days lie between them.
        /// </summary>
        /// <param name="days">Days on the calendar.</param>
        public BigEvent StoryAhead(Company c, GameDate today, long days)
        {
            Story? story = c.Story;
            StorySettings? kind = story == null || story.IsOver ? null : StoryKind(story.Kind);
            if (kind == null || story!.Lines.Count == 0 || story.Factor <= Fix.Zero) return default;
            int seen = story.Lines.Count - 1, most = Math.Max(0, kind.MostBeats - seen), fewest = Math.Max(0, Math.Min(most, kind.FewestBeats - seen));
            long since = Math.Max(0, today.DayNumber - story.Lines[story.Lines.Count - 1].Date.DayNumber);

            // The days until the next headline are anything between the fewest left and the most left.
            long soonest = Math.Max(1, kind.FewestDays - since), latest = Math.Max(soonest, kind.MostDays - since + 1);
            Fix gap = Fix.Ratio(kind.FewestDays + kind.MostDays, 2), chance = Fix.Zero;
            for (int more = fewest; more <= most; more++)
            {
                Fix from = Fix.FromInt(soonest) + gap * Fix.FromInt(more) * Fix.Ratio(85, 100), to = Fix.FromInt(latest) + gap * Fix.FromInt(more) * Fix.Ratio(120, 100);
                chance += Fix.Clamp((Fix.FromInt(days) - from + Fix.One) / (to - from + Fix.One), Fix.Zero, Fix.One);
            }
            chance /= Fix.FromInt(most - fewest + 1);
            Fix good = story.MoveIfGood, bad = story.MoveIfBad;
            return new BigEvent(chance, FixMath.Sqrt(story.Chance * good * good + (Fix.One - story.Chance) * bad * bad), Fix.Zero);
        }

        /// <summary>How much more than usual a share may swing on the next ordinary day, as a part of its squared move.</summary>
        public static Fix ExtraStir(Company c) => (c.Stir - Fix.One) * Fix.Ratio(12, 10);
    }
}
