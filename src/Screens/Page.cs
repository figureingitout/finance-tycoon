using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;

namespace Tycoon.Screens
{
    public enum ButtonStyle
    {
        /// <summary>Quiet blue, for one of several equal choices.</summary>
        Second = 0,

        /// <summary>Gold. At most one group per page, for the thing most people came to do.</summary>
        Main = 1,

        /// <summary>Only words.</summary>
        Quiet = 2,
    }

    /// <summary>What a color says. An arrow, a sign or a word always says it too.</summary>
    public enum Tone
    {
        Normal = 0,
        Quiet = 1,
        Up = 2,
        Down = 3,
        Accent = 4,
        Warning = 5,
    }

    /// <summary>Something the player can tap. Running it gives a sentence to show, which may be empty.</summary>
    public sealed class PageButton
    {
        public readonly string Label;

        /// <summary>What VoiceOver says, which makes sense without the text around the button.</summary>
        public readonly string Spoken;
        public readonly Func<Task<string>> Run;
        public ButtonStyle Style;

        /// <summary>True for the chosen one of a group.</summary>
        public bool Selected;

        public PageButton(string label, string spoken, Func<Task<string>> run, ButtonStyle style = ButtonStyle.Second)
        {
            Label = label;
            Spoken = spoken;
            Run = run;
            Style = style;
        }

        public static PageButton Do(string label, string spoken, Func<string> run, ButtonStyle style = ButtonStyle.Second) =>
            new PageButton(label, spoken, () => Task.FromResult(run()), style);
    }

    /// <summary>One block on a page.</summary>
    public abstract class PageItem
    {
        /// <summary>Stays the same while the block means the same thing, so a page can refresh without moving under a finger.</summary>
        public string Key = "";

        /// <summary>Everything on it that can be tapped.</summary>
        public virtual IEnumerable<PageButton> Buttons => Array.Empty<PageButton>();

        /// <summary>Everything written on it, for tests and search.</summary>
        public abstract string Words { get; }

        protected static string Join(params string[] parts) => string.Join("\n", Array.FindAll(parts, part => part.Length > 0));

        protected static IEnumerable<PageButton> Only(PageButton? button) => button == null ? Array.Empty<PageButton>() : new[] { button };
    }

    public sealed class HeadingItem : PageItem
    {
        public string Title = "";

        /// <summary>A small link on the right, such as "See all".</summary>
        public PageButton? Link;
        public override IEnumerable<PageButton> Buttons => Only(Link);
        public override string Words => Title;
    }

    /// <summary>The one big number a page is about.</summary>
    public sealed class HeroItem : PageItem
    {
        public string Label = "";
        public string Value = "";
        public string Change = "";
        public Tone ChangeTone;
        public string Note = "";

        /// <summary>A small line under the figure, oldest first. Empty for none.</summary>
        public List<double> Line = new List<double>();
        public string LineWords = "";

        /// <summary>A picture beside the figure, or empty.</summary>
        public string Picture = "";
        public PageButton? Tap;
        public override IEnumerable<PageButton> Buttons => Only(Tap);
        public override string Words => Join(Label, Value, Change, Note);
    }

    /// <summary>One line of a list.</summary>
    public sealed class RowItem : PageItem
    {
        /// <summary>A name from <see cref="Icons"/>, or empty.</summary>
        public string Icon = "";
        public string Title = "";
        public string Detail = "";
        public string Value = "";
        public string Note = "";
        public Tone NoteTone;

        /// <summary>A bar from 0 to 1, or below zero for none.</summary>
        public double Meter = -1;
        public PageButton? Tap;

        /// <summary>True for the one of several that the player has now.</summary>
        public bool Chosen;
        public override IEnumerable<PageButton> Buttons => Only(Tap);
        public override string Words => Join(Title, Detail, Value, Note);
    }

    public sealed class Figure
    {
        public string Label = "";
        public string Value = "";
        public Tone Tone;

        /// <summary>Opens what the label means.</summary>
        public PageButton? Term;
    }

    /// <summary>Small figures side by side.</summary>
    public sealed class FiguresItem : PageItem
    {
        public List<Figure> Figures = new List<Figure>();

        public override IEnumerable<PageButton> Buttons
        {
            get
            {
                foreach (Figure figure in Figures)
                {
                    if (figure.Term != null) yield return figure.Term;
                }
            }
        }

        public override string Words => string.Join("\n", Figures.ConvertAll(figure => figure.Label + " " + figure.Value));

        public FiguresItem Add(string label, string value, PageButton? term = null, Tone tone = Tone.Normal)
        {
            Figures.Add(new Figure { Label = label, Value = value, Term = term, Tone = tone });
            return this;
        }
    }

    public sealed class TableLine
    {
        public string Label = "";
        public List<string> Values = new List<string>();

        /// <summary>A sum of the lines above it.</summary>
        public bool Total;
    }

    /// <summary>Lines with one value under each column, such as the books of a company.</summary>
    public sealed class TableItem : PageItem
    {
        public string Title = "";
        public List<string> Columns = new List<string>();

        /// <summary>The names of the columns for VoiceOver.</summary>
        public List<string> SpokenColumns = new List<string>();
        public List<TableLine> Lines = new List<TableLine>();
        public override string Words => string.Join("\n", Columns) + "\n" + string.Join("\n", Lines.ConvertAll(line => line.Label + " " + string.Join(" ", line.Values)));

        public void Add(string label, List<string> values, bool total = false)
        {
            if (values.Count != Columns.Count) throw new ArgumentException("Every column needs a value.", nameof(values));
            Lines.Add(new TableLine { Label = label, Values = values, Total = total });
        }
    }

    /// <summary>A few choices of which one is on.</summary>
    public sealed class ChipsItem : PageItem
    {
        /// <summary>A few words above the choices, or empty.</summary>
        public string Title = "";
        public List<PageButton> Choices = new List<PageButton>();
        public override IEnumerable<PageButton> Buttons => Choices;
        public override string Words => Join(Title, string.Join("\n", Choices.ConvertAll(choice => choice.Label)));
    }

    public sealed class ButtonsItem : PageItem
    {
        public List<PageButton> All = new List<PageButton>();
        public override IEnumerable<PageButton> Buttons => All;
        public override string Words => string.Join("\n", All.ConvertAll(button => button.Label));
    }

    /// <summary>A box to type in.</summary>
    public sealed class FieldItem : PageItem
    {
        public string Label = "";
        public string Value = "";
        public string Hint = "";
        public bool Numeric;
        public int MostLetters = 20;

        /// <summary>True for a box with room for several lines.</summary>
        public bool Long;

        /// <summary>Called with each change.</summary>
        public Action<string> Typed = _ => { };

        /// <summary>True if the page around it depends on what is typed.</summary>
        public bool Refreshes;
        public override string Words => Join(Label, Value, Hint);
    }

    /// <summary>A number with a button on each side.</summary>
    public sealed class StepperItem : PageItem
    {
        public string Title = "";
        public string Detail = "";
        public string Value = "";
        public PageButton Less = null!;
        public PageButton More = null!;

        /// <summary>True if holding a finger on a button keeps going. Not for steps that act in the game at once.</summary>
        public bool Holds = true;
        public override IEnumerable<PageButton> Buttons => new[] { Less, More };
        public override string Words => Join(Title, Detail, Value);
    }

    public sealed class ToggleItem : PageItem
    {
        public string Title = "";
        public string Detail = "";
        public bool On;
        public PageButton Tap = null!;
        public override IEnumerable<PageButton> Buttons => Only(Tap);
        public override string Words => Join(Title, Detail);
    }

    public sealed class ChartItem : PageItem
    {
        /// <summary>Makes a drawing for a width, a height and a text size.</summary>
        public Func<float, float, float, Drawing> Draw = null!;
        public float Height = 260;

        /// <summary>True to fill everything the page has left.</summary>
        public bool Fills;
        public PageButton? Tap;
        public override IEnumerable<PageButton> Buttons => Only(Tap);
        public override string Words => "";
    }

    public sealed class PictureItem : PageItem
    {
        public string Name = "";

        /// <summary>What it shows, for VoiceOver.</summary>
        public string Shows = "";
        public override string Words => "";
    }

    public sealed class TextItem : PageItem
    {
        public string Text = "";
        public Tone Tone = Tone.Quiet;
        public override string Words => Text;
    }

    public enum CardKind
    {
        /// <summary>Help the player can turn off.</summary>
        Tip = 0,

        /// <summary>Something to do, such as a first step.</summary>
        Step = 1,

        /// <summary>Something that needs the player.</summary>
        Alert = 2,

        /// <summary>A lesson the player can take now.</summary>
        Lesson = 3,
    }

    /// <summary>A raised block with a message and what can be done about it.</summary>
    public sealed class CardItem : PageItem
    {
        public CardKind Kind;
        public string Title = "";
        public string Detail = "";

        /// <summary>A bar from 0 to 1, or below zero for none.</summary>
        public double Meter = -1;
        public List<PageButton> Actions = new List<PageButton>();
        public override IEnumerable<PageButton> Buttons => Actions;
        public override string Words => Join(Title, Detail);
    }

    public readonly struct SplitPart
    {
        public readonly string Label;
        public readonly string Value;

        /// <summary>From 0 to 1.</summary>
        public readonly double Share;

        public SplitPart(string label, string value, double share)
        {
            Label = label;
            Value = value;
            Share = share;
        }
    }

    /// <summary>One bar split into what something is made of, largest first.</summary>
    public sealed class SplitItem : PageItem
    {
        public string Title = "";
        public List<SplitPart> Parts = new List<SplitPart>();
        public override string Words => Join(Title, string.Join("\n", Parts.ConvertAll(part => part.Label + " " + part.Value)));
    }

    /// <summary>A screen or a sheet described in plain data, so that it can be tested without a phone.</summary>
    public sealed class Page
    {
        /// <summary>Which screen this is, such as "company". The guide explains screens by this name.</summary>
        public string Screen = "";

        /// <summary>What the screen is about, such as one company. A new subject starts at the top.</summary>
        public string Subject = "";

        /// <summary>True if the player came back to it. It then opens where it was left.</summary>
        public bool Returned;
        public string Title = "";
        public string Subtitle = "";
        public PageButton? Back;

        /// <summary>A small button at the top right, such as "?".</summary>
        public PageButton? Help;

        /// <summary>A choice about the whole page that stands beside its name, such as what a map shows.</summary>
        public PageButton? Option;
        public List<PageItem> Items { get; } = new List<PageItem>();

        /// <summary>Buttons that stay at the bottom while the page scrolls.</summary>
        public List<PageButton> Footer { get; } = new List<PageButton>();

        public T Add<T>(string key, T item) where T : PageItem
        {
            item.Key = key;
            Items.Add(item);
            return item;
        }

        public HeadingItem Heading(string title, PageButton? link = null) => Add("heading " + title, new HeadingItem { Title = title, Link = link });
        public TextItem Text(string key, string text, Tone tone = Tone.Quiet) => Add(key, new TextItem { Text = text, Tone = tone });

        public RowItem Row(string key, string title, string detail = "", string value = "", PageButton? tap = null) =>
            Add(key, new RowItem { Title = title, Detail = detail, Value = value, Tap = tap });

        public ButtonsItem Actions(string key, params PageButton[] buttons)
        {
            var item = new ButtonsItem();
            item.All.AddRange(buttons);
            return Add(key, item);
        }

        /// <summary>Everything that can be tapped, in reading order.</summary>
        public IEnumerable<PageButton> AllButtons()
        {
            if (Back != null) yield return Back;
            if (Help != null) yield return Help;
            if (Option != null) yield return Option;
            foreach (PageItem item in Items)
            {
                foreach (PageButton button in item.Buttons) yield return button;
            }
            foreach (PageButton button in Footer) yield return button;
        }
    }
}
