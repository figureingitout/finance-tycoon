using System;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Things that happen to the player and ask for an answer, and what came of them.</summary>
    internal sealed class ChoiceScreens
    {
        private const int Shown = 20;
        private const int HurryDays = 7;
        private static readonly Ink[] Colors = { Ink.Teal, Ink.Coral, Ink.Gold, Ink.Violet, Ink.Green };

        private readonly ScreenKit _kit;
        private bool _all;

        public ChoiceScreens(ScreenKit kit) { _kit = kit; }

        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

        private static string TimeLeft(ChoiceView choice) => choice.DaysLeft <= 0 ? "Today is the last day to decide" : choice.DaysLeft == 1 ? "One day left to decide" : Words.Number(choice.DaysLeft) + " days left to decide";

        /// <summary>The first sentence.</summary>
        private static string Start(string text)
        {
            int end = text.IndexOf(". ", StringComparison.Ordinal);
            return end < 0 || text.IndexOf('\u201c', 0, end) >= 0 ? text : text.Substring(0, end + 1);
        }

        /// <summary>One line for the profile.</summary>
        public static string Summary(ChoicesView choices)
        {
            if (choices.Open != null) return choices.Open.Title + ". " + TimeLeft(choices.Open);
            int waiting = choices.Before.FindAll(choice => choice.IsWaiting).Count;
            return choices.Before.Count == 0 ? "The first one will find you" : waiting == 0 ? "What you did, and what came of it" : waiting == 1 ? "Something may still come of one of them" : "Something may still come of " + Words.Number(waiting) + " of them";
        }

        /// <summary>On the first page, the one that waits for an answer.</summary>
        public static async Task AddCardAsync(Page page, ScreenKit kit)
        {
            ChoiceView? open = (await kit.Game.GetChoicesAsync()).Open;
            if (open != null) AddOpen(page, kit, open);
        }

        private static void AddOpen(Page page, ScreenKit kit, ChoiceView open)
        {
            var card = page.Add("choice", new CardItem { Kind = open.DaysLeft <= HurryDays ? CardKind.Alert : CardKind.Step, Title = open.Title, Detail = Start(open.Text) + " " + TimeLeft(open) + "." });
            card.Actions.Add(kit.Sheet("Read and decide", "Read " + open.Title + " and decide", "choice:" + Text(open.Number), ButtonStyle.Main));
        }

        // ---- All of them ------------------------------------------------------------------------------------

        public async Task AddChoicesAsync(Page page)
        {
            page.Title = "Your choices";
            ChoicesView choices = await _kit.Game.GetChoicesAsync();
            if (!choices.Exist)
            {
                page.Text("none", "Nothing like that happens in this world.");
                return;
            }
            if (choices.Open != null) AddOpen(page, _kit, choices.Open);
            if (choices.Before.Count == 0)
            {
                page.Text("first", choices.Open != null ? "What you decide, and what comes of it, is kept here." : "A few times a year somebody asks you for something, or something falls into your lap. What you decide, and what comes of it, is kept here.");
                return;
            }
            page.Heading("What you decided");
            int shown = _all ? choices.Before.Count : Math.Min(Shown, choices.Before.Count);
            for (int i = 0; i < shown; i++)
            {
                ChoiceView choice = choices.Before[i];
                page.Add("before " + Text(choice.Number), new RowItem
                {
                    Icon = "choice", Title = choice.Title, Detail = (choice.Passed ? "You let it pass" : choice.Picked) + ", " + choice.On.Year.ToString(CultureInfo.InvariantCulture), Note = choice.IsWaiting ? "Still open" : "", NoteTone = Tone.Accent,
                    Tap = _kit.Go("Open", "Open " + choice.Title, "choice:" + Text(choice.Number)),
                });
            }
            if (shown < choices.Before.Count) page.Actions("more", PageButton.Do("Show all " + choices.Before.Count, "Show all " + choices.Before.Count + " choices", () => { _all = true; return ""; }));
        }

        // ---- One of them ------------------------------------------------------------------------------------

        public async Task AddChoiceAsync(Page page, string about)
        {
            ChoicesView choices = await _kit.Game.GetChoicesAsync();
            ChoiceView? choice = int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? choices.Find(number) : null;
            if (choice == null)
            {
                page.Title = "Your choice";
                page.Text("gone", "This one is too long ago.");
                page.Actions("all", _kit.Go("Your choices", "Open your choices", "choices"));
                return;
            }
            page.Title = choice.Title;
            page.Subtitle = choice.IsOpen ? TimeLeft(choice) : choice.On.Words;
            page.Text("story", choice.Text, Tone.Normal);
            if (choice.Says.Length > 0) page.Add("says", new PersonItem { Initials = choice.Initials, Ink = Colors[choice.Number % Colors.Length], Name = choice.Who, Quote = "\u201c" + choice.Says + "\u201d" });
            if (choice.IsOpen)
            {
                page.Heading("What do you do?");
                for (int i = 0; i < choice.Options.Count; i++)
                {
                    ChoiceOptionView option = choice.Options[i];
                    var card = page.Add("option " + i, new CardItem { Kind = CardKind.Step, Title = option.Label, Detail = option.TooMuch ? option.Detail + " You have too little in the bank for this." : option.Detail });
                    if (!option.TooMuch) card.Actions.Add(_kit.Act("Choose this", option.Label, new Decide(choice.Number, i)));
                }
                page.Text("later", "You can also leave it for now. If you have not decided by " + choice.Until.Words + ", it passes.");
                return;
            }
            page.Heading("What you did");
            if (choice.Passed) page.Text("passed", "You let this one pass.", Tone.Normal);
            else page.Add("picked", new CardItem { Kind = CardKind.Step, Title = choice.Picked, Detail = choice.Reply });
            if (choice.IsWaiting) page.Text("waiting", "Something may still come of this. It can take weeks, or years.");
            if (choice.End.Length > 0)
            {
                page.Heading("What came of it");
                page.Add("end", new CardItem { Kind = CardKind.Step, Title = choice.EndedOn.Words, Detail = choice.End });
            }
            if (choices.Find(choice.Next) is ChoiceView next) page.Actions("next", _kit.Go("Read on", "Open " + next.Title, "choice:" + Text(next.Number), ButtonStyle.Main));
        }
    }
}
