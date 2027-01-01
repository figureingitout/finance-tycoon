using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Sim.Core;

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

        /// <summary>The value as an amount of money, if it is one. It then runs to a new value instead of jumping.</summary>
        public Money? Amount;
        public string Change = "";
        public Tone ChangeTone;
        public string Note = "";

        /// <summary>A small line under the figure, oldest first, or null.</summary>
        public ReadableLine? Line;
        public string LineWords = "";

        /// <summary>True to keep the value in sight under the name of the page once it has scrolled away.</summary>
        public bool Stays;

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

    /// <summary>Colors to choose from. A button's label is the name of its color.</summary>
    public sealed class SwatchesItem : PageItem
    {
        public string Title = "";

        /// <summary>Each color as six letters and digits, such as a94f33.</summary>
        public List<(PageButton Button, string Color)> Choices = new List<(PageButton, string)>();
        public override IEnumerable<PageButton> Buttons => Choices.ConvertAll(choice => choice.Button);

        /// <summary>The color that is chosen now.</summary>
        public string Chosen => Choices.Find(choice => choice.Button.Selected).Button?.Label ?? "";
        public override string Words => Join(Title, Chosen);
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

    /// <summary>How far the player has slid the price charts to a side. They all share it.</summary>
    public sealed class ChartSlide
    {
        private string _of = "";

        /// <summary>A part of the width of the candles. Above zero there is that much room to the right of the newest one. Below zero it goes back in time.</summary>
        public float By;

        /// <summary>The room to the right stays from one chart to the next. Going back in time was only meant for the chart it was done on.</summary>
        /// <param name="chart">What is on it, and how much time it covers.</param>
        public ChartSlide For(string chart)
        {
            if (_of != chart && By < 0) By = 0;
            _of = chart;
            return this;
        }
    }

    /// <summary>A chart. A finger on it reads the values, so it is never a button.</summary>
    public sealed class ChartItem : PageItem
    {
        /// <summary>Makes a drawing for a width, a height and a text size.</summary>
        public Func<float, float, float, Drawing> Draw = null!;

        /// <summary>How far a finger has slid it to a side, or null if it stays put.</summary>
        public ChartSlide? Slide;
        public float Height = 260;

        /// <summary>True to fill everything the page has left.</summary>
        public bool Fills;

        /// <summary>True while the drawing changes by itself, so it is made anew all the time.</summary>
        public bool Lives;

        /// <summary>What a touch does while it changes, or null. The page has a button for the same.</summary>
        public PageButton? Skips;
        public override string Words => "";
    }

    /// <summary>One line of the list on a monitor.</summary>
    public sealed class DeskQuote
    {
        public string Name = "";
        public string Ticker = "";
        public string Price = "";
        public string Change = "";
        public Tone Tone;

        /// <summary>True for the one on the chart.</summary>
        public bool IsShown;
    }

    public sealed class DeskNews
    {
        public string When = "";
        public string Text = "";
    }

    /// <summary>Everyone who waits for the same price.</summary>
    public sealed class DeskOrder
    {
        public string Price = "";
        public string Shares = "";

        /// <summary>From 0 to 1, where 1 is the largest one shown.</summary>
        public float Part;
    }

    /// <summary>What the player has won or lost, and the buttons to trade at once. It lies on the desk below the monitors.</summary>
    public sealed class DeskPad
    {
        /// <summary>What the player holds of the one on the chart, and what it has won or lost.</summary>
        public string Held = "";
        public string Gain = "";
        public Tone GainTone;

        /// <summary>What everything together has won or lost today.</summary>
        public string Today = "";
        public Tone TodayTone;

        /// <summary>Whose trades these are, or empty where only the player trades. Then a tap changes who trades.</summary>
        public string TodayOf = "";
        public PageButton? ChangeTrader;

        /// <summary>How many to trade, and what is counted. For futures a tap changes it.</summary>
        public FieldItem Amount = new FieldItem();
        public string Unit = "";
        public PageButton? ChangeUnit;
        public List<PageButton> Amounts = new List<PageButton>();

        /// <summary>Each with what it costs or brings in, which is a warning if it moves the price far.</summary>
        public List<(PageButton Button, string Note, Tone Tone)> Trades = new List<(PageButton, string, Tone)>();

        /// <summary>Opens the page for every other kind of order.</summary>
        public PageButton More = null!;
    }

    /// <summary>A desk with monitors in front of a window, which fills the page. A tap on a monitor fills the phone with what it shows.</summary>
    public sealed class DeskItem : PageItem
    {
        /// <summary>True for the city at night behind the window.</summary>
        public bool IsDark;
        public List<DeskQuote> List = new List<DeskQuote>();
        public List<DeskNews> News = new List<DeskNews>();

        /// <summary>What is on the chart.</summary>
        public string Name = "";
        public string Ticker = "";
        public string Price = "";
        public string Change = "";
        public Tone Tone;
        public ChipsItem Ranges = new ChipsItem();

        /// <summary>Makes the chart for a width, a height and a text size.</summary>
        public Func<float, float, float, Drawing> Draw = null!;

        /// <summary>How far a finger has slid the chart to a side.</summary>
        public ChartSlide? Slide;

        /// <summary>The best price first.</summary>
        public List<DeskOrder> Sellers = new List<DeskOrder>();
        public List<DeskOrder> Buyers = new List<DeskOrder>();

        /// <summary>How far the best prices are apart, or empty.</summary>
        public string Apart = "";

        /// <summary>Null if nothing can be traded, such as without a brokerage account.</summary>
        public DeskPad? Pad;
        public PageButton OpenList = null!, OpenNews = null!, OpenChart = null!, OpenOrders = null!;

        public override IEnumerable<PageButton> Buttons
        {
            get
            {
                yield return OpenList;
                yield return OpenNews;
                yield return OpenChart;
                foreach (PageButton range in Ranges.Choices) yield return range;
                yield return OpenOrders;
                if (Pad == null) yield break;
                if (Pad.ChangeTrader != null) yield return Pad.ChangeTrader;
                if (Pad.ChangeUnit != null) yield return Pad.ChangeUnit;
                foreach (PageButton amount in Pad.Amounts) yield return amount;
                yield return Pad.More;
                foreach ((PageButton button, string _, Tone _) in Pad.Trades) yield return button;
            }
        }

        public override string Words => Join(Name, Price, Change, string.Join("\n", List.ConvertAll(quote => quote.Ticker + " " + quote.Price + " " + quote.Change)), string.Join("\n", News.ConvertAll(news => news.When + " " + news.Text)), Ranges.Words,
            string.Join("\n", Sellers.ConvertAll(order => order.Price + " " + order.Shares)), Apart, string.Join("\n", Buyers.ConvertAll(order => order.Price + " " + order.Shares)),
            Pad == null ? "" : Join(Pad.Held, Pad.Gain, Pad.TodayOf, Pad.Today, Pad.Unit, Pad.Amount.Value, string.Join("\n", Pad.Trades.ConvertAll(trade => trade.Note))));
    }

    public sealed class PictureItem : PageItem
    {
        public string Name = "";

        /// <summary>What it shows, for VoiceOver.</summary>
        public string Shows = "";
        public override string Words => "";
    }

    /// <summary>A photo from edge to edge. A tap shows the next one, and a small picture in its corner leads somewhere else.</summary>
    public sealed class PhotoItem : PageItem
    {
        public string Name = "";
        public string Shows = "";

        /// <summary>Which photo it is, such as "Street, 1 of 3", or empty.</summary>
        public string Count = "";
        public PageButton? Next;
        public string Corner = "";
        public PageButton? CornerTap;

        /// <summary>Saves it to look at again, or null for what the player owns.</summary>
        public PageButton? Heart;

        public override IEnumerable<PageButton> Buttons
        {
            get
            {
                if (Next != null) yield return Next;
                if (Heart != null) yield return Heart;
                if (CornerTap != null) yield return CornerTap;
            }
        }

        public override string Words => Join(Count, CornerTap == null ? "" : CornerTap.Label);
    }

    /// <summary>Something for sale: a photo, its price and what it is.</summary>
    public sealed class ListingItem : PageItem
    {
        public string Photo = "";

        /// <summary>True for a photo that needs more room, such as one with a mast.</summary>
        public bool IsTall;

        /// <summary>A word or two on the photo, such as "New today", or empty.</summary>
        public string Tag = "";
        public string Price = "";
        public string Facts = "";
        public string Place = "";
        public PageButton Tap = null!;

        /// <summary>Saves it to look at again, selected if it is saved. Null for what nobody can save.</summary>
        public PageButton? Heart;
        public override IEnumerable<PageButton> Buttons => Heart == null ? new[] { Tap } : new[] { Tap, Heart };
        public override string Words => Join(Tag, Price, Facts, Place);
    }

    /// <summary>The light card at the top of something for sale: the price, where it is, and small facts with the value first.</summary>
    public sealed class SummaryItem : PageItem
    {
        public string Value = "";

        /// <summary>A few words beside the price, or empty.</summary>
        public string Side = "";
        public string Place = "";
        public List<Figure> Facts = new List<Figure>();

        public override IEnumerable<PageButton> Buttons
        {
            get
            {
                foreach (Figure fact in Facts) if (fact.Term != null) yield return fact.Term;
            }
        }

        public override string Words => Join(Value, Side, Place, string.Join("\n", Facts.ConvertAll(fact => fact.Value + " " + fact.Label)));

        public SummaryItem Add(string value, string label, PageButton? term = null)
        {
            Facts.Add(new Figure { Label = label, Value = value, Term = term });
            return this;
        }
    }

    /// <summary>The edge of a list that lies over a map. Pulling it, or a tap, makes room for the map or brings the list back.</summary>
    public sealed class GripItem : PageItem
    {
        public PageButton Tap = null!;

        /// <summary>True under a map that fills the page. Then it says what comes up.</summary>
        public bool IsDown;
        public override IEnumerable<PageButton> Buttons => Only(Tap);
        public override string Words => IsDown ? Tap.Label : "";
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

        /// <summary>What happens when the page is pulled down past its top, or null. A button on the page must do the same.</summary>
        public PageButton? Pulled;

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
