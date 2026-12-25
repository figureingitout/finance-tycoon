using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;

namespace Tycoon.Screens
{
    /// <summary>Something the player can tap. Running it gives a sentence to show, which may be empty.</summary>
    public sealed class PageButton
    {
        public readonly string Label;

        /// <summary>What VoiceOver says, which makes sense without the text around the button.</summary>
        public readonly string Spoken;
        public readonly Func<Task<string>> Run;

        public PageButton(string label, string spoken, Func<Task<string>> run)
        {
            Label = label;
            Spoken = spoken;
            Run = run;
        }
    }

    /// <summary>One block on a page: some text, then any buttons, or a box to type in.</summary>
    public sealed class PageItem
    {
        /// <summary>Stays the same while the block means the same thing, so a page can refresh without moving under a finger.</summary>
        public readonly string Key;
        public readonly string Title;
        public readonly string Detail;
        public readonly bool IsHeading;
        public readonly List<PageButton> Buttons = new List<PageButton>();

        /// <summary>Set for a text box. It is called with each change.</summary>
        public Action<string>? Typed;

        /// <summary>Set for a chart. It makes a drawing for a width, a height and a text size.</summary>
        public Func<float, float, float, Drawing>? Chart;

        public PageItem(string key, string title, string detail = "", bool isHeading = false)
        {
            Key = key;
            Title = title;
            Detail = detail;
            IsHeading = isHeading;
        }
    }

    /// <summary>A screen described in plain data, so that it can be tested without a phone.</summary>
    public sealed class Page
    {
        public List<PageItem> Items { get; } = new List<PageItem>();

        /// <summary>What the page is about, if one tab has several pages. A new subject starts at the top.</summary>
        public string Subject = "";

        public PageItem Heading(string title) => Add(new PageItem("heading " + title, title, "", true));

        public PageItem Text(string key, string title, string detail = "") => Add(new PageItem(key, title, detail));

        private PageItem Add(PageItem item)
        {
            Items.Add(item);
            return item;
        }
    }
}
