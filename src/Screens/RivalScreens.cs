using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using System;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Somebody with their letters in a circle, and what they said last.</summary>
    public sealed class PersonItem : PageItem
    {
        public string Initials = "";
        public Ink Ink = Ink.Accent;
        public string Name = "";
        public string Detail = "";
        public string Value = "";
        public string Note = "";
        public Tone NoteTone;

        /// <summary>What they said, or empty, with the day.</summary>
        public string Quote = "";
        public string QuoteOn = "";

        /// <summary>What the player did about it and what came back, or empty.</summary>
        public string Answered = "";
        public string Reply = "";
        public bool IsPlayer;
        public PageButton? Tap;
        public List<PageButton> Actions { get; } = new List<PageButton>();

        public override IEnumerable<PageButton> Buttons
        {
            get
            {
                if (Tap != null) yield return Tap;
                foreach (PageButton action in Actions) yield return action;
            }
        }

        public override string Words => Join(Join(Name, Detail, Value, Note), Quote, QuoteOn, Answered, Reply);
    }

    /// <summary>The people who race the player.</summary>
    internal sealed class RivalScreens
    {
        private static readonly Ink[] Colors = { Ink.Coral, Ink.Violet, Ink.Gold, Ink.Teal };
        private readonly ScreenKit _kit;

        public RivalScreens(ScreenKit kit) { _kit = kit; }

        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
        private static Ink ColorOf(RivalView rival) => Colors[rival.StyleIndex % Colors.Length];
        private static string Quoted(string text) => "\u201c" + text + "\u201d";

        /// <summary>One line for the profile.</summary>
        public static string Summary(RivalsView rivals)
        {
            if (!rivals.On) return "Turned off";
            if (rivals.All.Count == 0) return "Nobody has noticed you yet";
            int ahead = rivals.All.FindAll(rival => rival.Ahead > Money.Zero).Count;
            return ahead == 0 ? "You are ahead of all of them" : ahead == rivals.All.Count ? (ahead == 1 ? rivals.All[0].Name + " is ahead of you" : "All of them are ahead of you") : ahead + " of " + rivals.All.Count + " are ahead of you";
        }

        /// <summary>On the first page, the newest thing somebody said that waits for an answer.</summary>
        public static async Task AddCardAsync(Page page, ScreenKit kit)
        {
            RivalView? newest = null;
            foreach (RivalView rival in (await kit.Game.GetRivalsAsync()).All)
                if (rival.Remarks.Count > 0 && rival.Remarks[0].CanAnswer && (newest == null || rival.Remarks[0].On > newest.Remarks[0].On)) newest = rival;
            if (newest == null) return;
            PersonItem item = page.Add("rival", Person(newest, kit));
            item.Detail = "Your rival, " + Lower(newest.Style);
            AddWords(item, newest.Remarks[0], newest, kit, false);
        }

        private static string Lower(string text) => text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text.Substring(1);

        private static PersonItem Person(RivalView rival, ScreenKit kit) => new PersonItem
        {
            Initials = rival.Initials, Ink = ColorOf(rival), Name = rival.Name, Detail = rival.Style + ", " + Lower(rival.Field), Value = Words.Short(rival.Worth),
            Note = rival.Ahead == Money.Zero ? "Level with you" : Words.Short(Words.Size(rival.Ahead)) + (rival.Ahead > Money.Zero ? " ahead" : " behind"), NoteTone = Tone.Quiet,
            Tap = kit.Go("Open", "Open " + rival.Name, "rival:" + Text(rival.Number)),
        };

        private static void AddWords(PersonItem item, RivalRemarkView remark, RivalView rival, ScreenKit kit, bool withDay)
        {
            item.Quote = Quoted(remark.Text);
            if (withDay) item.QuoteOn = remark.On.Words;
            item.Answered = remark.Answer == RivalAnswer.Kind ? "You said something kind" : remark.Answer == RivalAnswer.Tease ? "You teased back" : "";
            if (remark.Reply.Length > 0) item.Reply = Quoted(remark.Reply);
            if (!remark.CanAnswer) return;
            item.Actions.Add(kit.Act("Be kind", "Say something kind to " + rival.Name, new AnswerRival(rival.Number, RivalAnswer.Kind)));
            item.Actions.Add(kit.Act("Tease", "Tease " + rival.Name + " back", new AnswerRival(rival.Number, RivalAnswer.Tease)));
            item.Actions.Add(kit.Act("Let it pass", "Say nothing", new AnswerRival(rival.Number, RivalAnswer.Nothing), ButtonStyle.Quiet));
        }

        // ---- All of them ------------------------------------------------------------------------------------

        public async Task AddRivalsAsync(Page page)
        {
            page.Title = "Rivals";
            RivalsView rivals = await _kit.Game.GetRivalsAsync();
            if (!rivals.Exist)
            {
                page.Text("none", "There are no rivals in this world.");
                return;
            }
            if (rivals.All.Count == 0) page.Text("nobody", rivals.On ? "Nobody races you yet. When somebody notices you, they will let you know." : "You turned rivals off. Nobody bids against you by name, and nobody has an opinion.");
            else
            {
                var all = new List<RivalView>(rivals.All);
                all.Sort((a, b) => a.Worth != b.Worth ? b.Worth.CompareTo(a.Worth) : a.Number.CompareTo(b.Number));
                bool placed = false;
                void AddMe()
                {
                    placed = true;
                    page.Add("me", new PersonItem { Initials = rivals.MyInitials, Ink = Ink.Accent, Name = "You", Detail = rivals.Me, Value = Words.Short(rivals.Mine), IsPlayer = true });
                }
                foreach (RivalView rival in all)
                {
                    if (!placed && rival.Ahead <= Money.Zero) AddMe();
                    PersonItem item = page.Add("rival " + Text(rival.Number), Person(rival, _kit));
                    if (rival.Remarks.Count > 0) AddWords(item, rival.Remarks[0], rival, _kit, false);
                }
                if (!placed) AddMe();
                page.Text("how", "They play by the same prices as you. A rival you are kind to leaves auctions to you and sells to you for less. One you tease bids against you more often, and sometimes pays too much.");
            }
            if (rivals.Past.Count > 0) page.Heading("Earlier races");
            for (int i = 0; i < rivals.Past.Count; i++)
            {
                PastRivalView past = rivals.Past[i];
                page.Add("past " + i, new RowItem { Title = past.Name, Detail = past.Style + ", " + (past.From == past.To ? Text(past.From) : Text(past.From) + " to " + Text(past.To)), Note = past.Beaten ? "You won" : "They got away", NoteTone = past.Beaten ? Tone.Accent : Tone.Quiet });
            }
            page.Add("on", new ToggleItem
            {
                Title = "Rivals in this run", Detail = rivals.On && rivals.All.Count > 0 ? "If you turn them off, the ones you have now are gone for good" : "", On = rivals.On, Tap = _kit.Act("Rivals in this run", rivals.On ? "Turn rivals off" : "Turn rivals on", new RaceRivals(!rivals.On)),
            });
        }

        // ---- One of them ------------------------------------------------------------------------------------

        public async Task AddRivalAsync(Page page, string about)
        {
            RivalsView rivals = await _kit.Game.GetRivalsAsync();
            RivalView? rival = rivals.All.Find(item => Text(item.Number) == about);
            if (rival == null)
            {
                page.Title = "Rival";
                page.Text("gone", "This person is no longer in your race.");
                page.Actions("all", _kit.Go("Your rivals", "Open your rivals", "rivals"));
                return;
            }
            page.Title = rival.Name;
            page.Subtitle = rival.Style + ", " + rival.Age + " years old" + (rival.Place > 0 ? ", number " + Words.Number(rival.Place) + " in the world" : "");
            page.Add("worth", new HeroItem
            {
                Label = "Net worth", Value = Words.Money(rival.Worth), Change = rival.Change == Money.Zero ? "No change this month" : Words.Money(Words.Size(rival.Change)) + " this month", ChangeTone = Words.ToneOf(rival.Change),
                Note = rival.Ahead == Money.Zero ? "Level with you" : Words.Money(Words.Size(rival.Ahead)) + (rival.Ahead > Money.Zero ? " more than you" : " less than you"),
            });
            for (int i = 0; i < rival.Remarks.Count; i++)
            {
                var item = page.Add("said " + i, new PersonItem { Initials = rival.Initials, Ink = ColorOf(rival) });
                AddWords(item, rival.Remarks[i], rival, _kit, true);
            }
            page.Heading("What to know");
            page.Text("about", rival.About + " " + rival.FieldAbout + ".", Tone.Normal);
            page.Add("figures", new FiguresItem().Add("Feels about you", MoodOf(rival)).Add("Met", rival.MetOn.Words).Add("Auctions you won", Words.Number(rival.Lost)).Add("Auctions they won", Words.Number(rival.Won)));
            page.Text("bids", BidsOf(rival));
            if (rival.Lots.Count > 0) page.Heading("Buildings with their name");
            foreach (LotQuote lot in rival.Lots)
                page.Add("lot " + Text(lot.Number), new RowItem { Icon = "property", Title = lot.Address, Detail = lot.Kind + ", " + lot.City, Value = Words.Short(lot.Value), Tap = _kit.Go("Open", "Open " + lot.Address, "lot:" + Text(lot.Number)) });
            if (rival.Rich > 0) page.Actions("rich", _kit.Go("See their fortune", "See what the fortune of " + rival.Name + " is made of", "rich:" + Text(rival.Rich)));
        }

        private static string MoodOf(RivalView rival) => rival.SulksUntil != null && rival.Mood < GameWorld.Friendly ? "Sulking"
            : rival.Mood >= GameWorld.Friendly ? "A friend" : rival.Mood >= 12 ? "Friendly" : rival.Mood <= GameWorld.Cold ? "Furious" : rival.Mood <= -12 ? "Cool" : "Neutral";

        private static string BidsOf(RivalView rival) => rival.Mood >= GameWorld.Friendly ? "Leaves auctions to you, and asks less when you want one of their buildings."
            : rival.SulksUntil is GameDate until ? "Still sulking, and stays away from auctions until " + until.Words + "."
            : rival.Mood <= GameWorld.Cold ? "Bids against you at nearly every auction, often too much, and asks more for their buildings."
            : "Sometimes bids at the same auctions as you, if they have the money.";
    }
}
