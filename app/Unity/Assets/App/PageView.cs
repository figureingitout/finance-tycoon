using System;
using System.Collections.Generic;
using Tycoon.Charts;
using Tycoon.Screens;
using UnityEngine;
using UnityEngine.UIElements;

namespace Tycoon.App
{
    /// <summary>
    /// Shows a <see cref="Page"/>. A refresh rewords blocks in place, so nothing moves under a finger. Only
    /// blocks that mean something new are replaced.
    /// </summary>
    public sealed class PageView : ScrollView
    {
        private readonly List<Block> _blocks = new List<Block>();
        private readonly Action<PageButton> _tapped;
        private readonly float _text;
        private string _subject = "";

        public PageView(float textSize, Action<PageButton> tapped)
            : base(ScrollViewMode.Vertical)
        {
            _text = textSize;
            _tapped = tapped;
            style.flexGrow = 1;
            horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            verticalScrollerVisibility = ScrollerVisibility.Hidden;
        }

        /// <summary>Everything VoiceOver should offer, in order.</summary>
        public IEnumerable<(VisualElement Element, string Words, Action? Tap)> Spoken()
        {
            foreach (Block block in _blocks)
            {
                if (block.Picture != null)
                {
                    yield return (block.Picture, block.Picture.Summary, null);
                    continue;
                }
                yield return (block.Words, block.Item.Title + (block.Item.Title.Length > 0 && block.Item.Detail.Length > 0 ? ". " : "") + block.Item.Detail, null);
                if (block.Box != null)
                {
                    TextField box = block.Box;
                    yield return (box, "Text box, " + (box.value.Length == 0 ? "empty" : box.value), () => box.Focus());
                }
                for (int i = 0; i < block.Buttons.Count; i++)
                {
                    int at = i;
                    Block owner = block;
                    yield return (block.Buttons[i], block.Item.Buttons[i].Spoken, () => _tapped(owner.Item.Buttons[at]));
                }
            }
        }

        /// <returns>True if the blocks themselves changed, not only their words.</returns>
        public bool Show(Page page)
        {
            bool changed = page.Items.Count != _blocks.Count;
            while (_blocks.Count > page.Items.Count)
            {
                _blocks[_blocks.Count - 1].Root.RemoveFromHierarchy();
                _blocks.RemoveAt(_blocks.Count - 1);
            }
            for (int i = 0; i < page.Items.Count; i++)
            {
                PageItem item = page.Items[i];
                if (i < _blocks.Count && Fits(_blocks[i], item))
                {
                    _blocks[i].Reword(item);
                    continue;
                }
                changed = true;
                var block = new Block(item, _text, _tapped);
                if (i < _blocks.Count)
                {
                    _blocks[i].Root.RemoveFromHierarchy();
                    _blocks[i] = block;
                }
                else
                {
                    _blocks.Add(block);
                }
                contentContainer.Insert(i, block.Root);
            }
            if (page.Subject != _subject) scrollOffset = Vector2.zero;
            _subject = page.Subject;
            return changed;
        }

        private static bool Fits(Block block, PageItem item)
        {
            if (block.Item.Key != item.Key || block.Item.Buttons.Count != item.Buttons.Count
                || (block.Item.Chart == null) != (item.Chart == null) || (block.Item.Typed == null) != (item.Typed == null)) return false;
            for (int i = 0; i < item.Buttons.Count; i++)
            {
                if (block.Item.Buttons[i].Label != item.Buttons[i].Label) return false;
            }
            return true;
        }

        private sealed class Block
        {
            private const float ChartHeight = 300;
            private readonly Label _title;
            private readonly Label _detail;
            private readonly float _text;

            public Block(PageItem item, float text, Action<PageButton> tapped)
            {
                Item = item;
                _text = text;
                Root.style.flexShrink = 0;
                Root.style.paddingTop = item.IsHeading ? 14 : 6;
                Root.style.paddingBottom = 4;
                Words.style.paddingLeft = Words.style.paddingRight = 13;
                Root.Add(Words);
                _title = Ui.NewLabel("", Ink.Text, item.IsHeading ? text * 1.3f : text);
                _detail = Ui.NewLabel("", Ink.QuietText, text);
                Words.Add(_title);
                Words.Add(_detail);
                if (item.Chart != null)
                {
                    Picture = new ChartView();
                    Picture.style.flexGrow = 0;
                    Picture.style.height = ChartHeight;
                    Root.Add(Picture);
                }
                if (item.Typed != null)
                {
                    Box = new TextField { value = item.Detail, maxLength = Sim.World.RunRules.LongestName };
                    Box.style.minHeight = 44;
                    Box.style.fontSize = text * 1.2f;
                    Box.style.marginLeft = Box.style.marginRight = 13;
                    Box.style.color = (Color)Palette.Of(Ink.Text);
                    VisualElement inside = Box.Q(TextField.textInputUssName);
                    inside.style.backgroundColor = (Color)Palette.Surface;
                    inside.style.color = (Color)Palette.Of(Ink.Text);
                    Box.RegisterValueChangedCallback(change => Item.Typed!(change.newValue));
                    Root.Add(Box);
                }
                if (item.Buttons.Count > 0)
                {
                    VisualElement row = Ui.Row();
                    for (int i = 0; i < item.Buttons.Count; i++)
                    {
                        int at = i;
                        Button button = Ui.NewButton(item.Buttons[i].Label, text, () => tapped(Item.Buttons[at]));
                        Buttons.Add(button);
                        row.Add(button);
                    }
                    Root.Add(row);
                }
                Reword(item);
            }

            public PageItem Item { get; private set; }
            public VisualElement Root { get; } = new VisualElement();
            public VisualElement Words { get; } = new VisualElement();
            public List<Button> Buttons { get; } = new List<Button>();
            public TextField? Box { get; }
            public ChartView? Picture { get; }

            public void Reword(PageItem item)
            {
                Item = item;
                Put(_title, item.Title);
                if (item.Chart != null) Picture!.Show((width, height) => item.Chart(width, height, _text));
                Put(_detail, Box == null ? item.Detail : "");

                // The page may fill the box in itself, such as with today's price.
                if (Box != null && Box.value != item.Detail) Box.SetValueWithoutNotify(item.Detail);
            }

            private static void Put(Label label, string text)
            {
                if (label.text != text) label.text = text;
                label.style.display = text.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            }
        }
    }

    /// <summary>The shared look of labels and buttons.</summary>
    internal static class Ui
    {
        public static VisualElement Row(params VisualElement[] items)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.flexWrap = Wrap.Wrap;
            row.style.flexShrink = 0;
            row.style.paddingLeft = row.style.paddingRight = 8;
            foreach (VisualElement item in items) row.Add(item);
            return row;
        }

        public static Button NewButton(string text, float size, Action action)
        {
            var button = new Button(action) { text = text };
            button.style.minHeight = 44; // Apple's smallest comfortable touch size
            button.style.minWidth = 44;
            button.style.flexGrow = 1;
            button.style.fontSize = size;
            button.style.color = (Color)Palette.Of(Ink.Text);
            button.style.backgroundColor = (Color)Palette.Surface;
            button.style.borderTopLeftRadius = button.style.borderTopRightRadius = 12;
            button.style.borderBottomLeftRadius = button.style.borderBottomRightRadius = 12;
            button.style.borderTopWidth = button.style.borderBottomWidth = button.style.borderLeftWidth = button.style.borderRightWidth = 0;
            return button;
        }

        public static Label NewLabel(string text, Ink ink, float size)
        {
            // The text comes from saves and names, so it is never read as formatting.
            var label = new Label(text) { enableRichText = false };
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.flexShrink = 0;
            label.style.fontSize = size;
            label.style.color = (Color)Palette.Of(ink);
            label.style.paddingLeft = label.style.paddingRight = 0;
            label.style.paddingTop = label.style.paddingBottom = 2;
            return label;
        }
    }
}
