using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>Something a rival said, and what came of it.</summary>
    public sealed class RivalRemarkView
    {
        public string Text = "";
        public GameDate On;
        public RivalAnswer Answer;

        /// <summary>What they said to the answer, or empty.</summary>
        public string Reply = "";
        public bool CanAnswer;
    }

    public sealed class RivalView
    {
        public int Number;
        public string Name = "";
        public string Initials = "";
        public int Age;

        /// <summary>Their way of being, as the place in the list of all ways, its name and what it means.</summary>
        public int StyleIndex;
        public string Style = "";
        public string About = "";
        public string Field = "";
        public string FieldAbout = "";
        public Money Worth;
        public Money Change;

        /// <summary>How much more they have than the player. Below zero if they have less.</summary>
        public Money Ahead;
        public int Mood;

        /// <summary>The day until which they stay away from auctions, if that is still to come.</summary>
        public GameDate? SulksUntil;
        public int Won;
        public int Lost;
        public GameDate MetOn;

        /// <summary>Their number on the rich list, or 0, and their place in the world. Somebody who lost it all can end up behind billions of people, or has no place while they are off the list.</summary>
        public int Rich;
        public long Place;
        public List<LotQuote> Lots { get; } = new List<LotQuote>();

        /// <summary>The newest first.</summary>
        public List<RivalRemarkView> Remarks { get; } = new List<RivalRemarkView>();
    }

    public sealed class RivalsView
    {
        /// <summary>False in a world without rivals.</summary>
        public bool Exist;

        /// <summary>False if the player turned them off.</summary>
        public bool On;
        public string Me = "";
        public string MyInitials = "";
        public Money Mine;

        /// <summary>The closest first.</summary>
        public List<RivalView> All { get; } = new List<RivalView>();

        /// <summary>The newest first.</summary>
        public List<PastRivalView> Past { get; } = new List<PastRivalView>();
    }

    public sealed class PastRivalView
    {
        public string Name = "";
        public string Style = "";
        public int From;
        public int To;
        public bool Beaten;
    }

    /// <summary>Reads the player's rivals out of a world. Never changes it.</summary>
    internal static class RivalReader
    {
        public static RivalsView All(GameWorld world)
        {
            var view = new RivalsView { Exist = world.HasRivals, On = world.RivalsRace, Me = world.Actors.NameOf(world.Player), Mine = world.NetWorthOf(world.PlayerPerson) };
            view.MyInitials = Initials(view.Me);
            if (!world.HasRivals) return view;
            foreach (Rival rival in world.Rivals) view.All.Add(One(world, rival, view.Mine));
            for (int i = world.PastRivals.Count - 1; i >= 0; i--)
            {
                PastRival past = world.PastRivals[i];
                view.Past.Add(new PastRivalView { Name = past.Name, Style = world.Settings.Rivals!.Styles[past.Style].Name, From = past.MetOn.Year, To = past.LeftOn.Year, Beaten = past.Beaten });
            }
            return view;
        }

        private static RivalView One(GameWorld world, Rival rival, Money mine)
        {
            RivalStyle style = world.Settings.Rivals!.Styles[rival.Style];
            RivalField field = world.Settings.Rivals.Fields[rival.Field];
            // Between leaving the rich list and leaving the race at the end of the month, the last known fortune stands.
            Money worth = rival.Rich == 0 || world.IsOnRichList(rival) ? world.WorthOf(rival) : rival.MonthStart;
            var view = new RivalView
            {
                Number = rival.Number, Name = rival.Name, Initials = Initials(rival.Name), Age = AgeOn(rival.Birthday, world.Today), StyleIndex = rival.Style, Style = style.Name, About = style.About, Field = field.Name, FieldAbout = field.About,
                Worth = worth, Change = worth - rival.MonthStart, Ahead = worth - mine, Mood = rival.Mood, SulksUntil = rival.SulksUntil > world.Today ? rival.SulksUntil : (GameDate?)null, Won = rival.Won, Lost = rival.Lost, MetOn = rival.MetOn,
                Rich = rival.Rich, Place = world.IsOnRichList(rival) ? world.PlaceOf(worth) : 0,
            };
            foreach (RivalLot lot in rival.Lots) view.Lots.Add(EstateReader.QuoteOf(world, lot.Lot));
            RivalRemark? open = rival.Open(world.Today);
            for (int i = rival.Remarks.Count - 1; i >= 0; i--)
            {
                RivalRemark item = rival.Remarks[i];
                view.Remarks.Add(new RivalRemarkView { Text = world.LineOf(rival, item), On = item.On, Answer = item.Answer, Reply = world.ReplyOf(rival, item), CanAnswer = item == open });
            }
            return view;
        }

        private static int AgeOn(GameDate birthday, GameDate today)
        {
            int years = today.Year - birthday.Year;
            return today.Month < birthday.Month || (today.Month == birthday.Month && today.Day < birthday.Day) ? years - 1 : years;
        }

        /// <summary>The first letters of the first and the last word.</summary>
        internal static string Initials(string name)
        {
            string[] words = name.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return "";
            return (words.Length == 1 ? words[0].Substring(0, 1) : words[0].Substring(0, 1) + words[words.Length - 1].Substring(0, 1)).ToUpperInvariant();
        }

        /// <summary>Who will bid at an auction because the player does.</summary>
        public static void AddBidders(GameWorld world, Auction auction, List<string> names)
        {
            foreach (Rival rival in world.RivalsAt(auction)) names.Add(rival.Name);
        }
    }
}
