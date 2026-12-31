using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Cards, the wheel and the reels, drawn with the same shapes as charts. The fonts have no suits, so these are drawn too.</summary>
    internal static class CasinoDrawings
    {
        private static readonly string[] Ranks = { "A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K" };
        private static readonly string[] RankNames = { "ace", "2", "3", "4", "5", "6", "7", "8", "9", "10", "jack", "queen", "king" };
        private static readonly string[] SuitNames = { "spades", "hearts", "diamonds", "clubs" };
        private const float Root = 1.41421356f;

        public static string NameOf(int card) => RankNames[Blackjack.RankOf(card)] + " of " + SuitNames[Blackjack.SuitOf(card)];
        public static string NameOf(int pocket, bool withColor) => (pocket == Roulette.DoubleZero ? "00" : pocket.ToString(CultureInfo.InvariantCulture)) + (!withColor || pocket == 0 || pocket == Roulette.DoubleZero ? "" : Roulette.IsRed(pocket) ? " red" : " black");

        private static void Dot(Drawing drawing, float x, float y, float radius, Ink ink) => drawing.Boxes.Add(new BoxShape(x - radius, y - radius, radius * 2, radius * 2, ink, radius));

        /// <summary>A square on its corner. Lines have straight ends, so a short thick one is enough.</summary>
        private static void Rhomb(Drawing drawing, float x, float y, float half, Ink ink) => drawing.Lines.Add(new LineShape(x - half / 2, y - half / 2, x + half / 2, y + half / 2, half * Root, ink));

        private static void Suit(Drawing drawing, int suit, float x, float y, float size)
        {
            Ink ink = suit == 1 || suit == 2 ? Ink.PaperRed : Ink.PaperText;
            float half = size * 0.72f, lobe = half / Root;
            switch (suit)
            {
                case 2:
                    Rhomb(drawing, x, y, size * 0.92f, ink);
                    return;
                case 1:
                    Rhomb(drawing, x, y + size * 0.16f, half, ink);
                    Dot(drawing, x - half / 2, y + size * 0.16f - half / 2, lobe, ink);
                    Dot(drawing, x + half / 2, y + size * 0.16f - half / 2, lobe, ink);
                    return;
                case 0:
                    Rhomb(drawing, x, y - size * 0.2f, half, ink);
                    Dot(drawing, x - half / 2, y - size * 0.2f + half / 2, lobe, ink);
                    Dot(drawing, x + half / 2, y - size * 0.2f + half / 2, lobe, ink);
                    break;
                default:
                    Dot(drawing, x, y - size * 0.44f, size * 0.42f, ink);
                    Dot(drawing, x - size * 0.45f, y + size * 0.2f, size * 0.42f, ink);
                    Dot(drawing, x + size * 0.45f, y + size * 0.2f, size * 0.42f, ink);
                    Dot(drawing, x, y, size * 0.25f, ink);
                    break;
            }
            drawing.Boxes.Add(new BoxShape(x - size * 0.1f, y, size * 0.2f, size * 0.9f, ink));
        }

        /// <summary>A row of cards side by side. Those below others show only their corner, because lines always lie on top of boxes.</summary>
        private static void Cards(Drawing drawing, List<int> cards, bool hidesOne, float left, float width, float top, float height)
        {
            int count = cards.Count + (hidesOne ? 1 : 0);
            if (count == 0) return;
            float wide = height * 0.7f, step = count == 1 ? 0 : Math.Min(wide * 1.08f, (width - wide) / (count - 1)), x = left + (width - wide - step * (count - 1)) / 2;
            for (int i = 0; i < count; i++, x += step)
            {
                float corner = height * 0.07f;
                drawing.Boxes.Add(new BoxShape(x - 1, top - 1, wide + 2, height + 2, Ink.Bezel, corner));
                if (i == cards.Count)
                {
                    drawing.Boxes.Add(new BoxShape(x, top, wide, height, Ink.Paper, corner));
                    drawing.Boxes.Add(new BoxShape(x + wide * 0.07f, top + wide * 0.07f, wide * 0.86f, height - wide * 0.14f, Ink.Blue, corner * 0.7f));
                    continue;
                }
                drawing.Boxes.Add(new BoxShape(x, top, wide, height, Ink.Paper, corner));
                int suit = Blackjack.SuitOf(cards[i]);
                string rank = Ranks[Blackjack.RankOf(cards[i])];
                float shown = i == count - 1 ? wide : Math.Min(wide, step), at = x + Math.Min(wide * 0.2f, shown / 2);
                drawing.Labels.Add(new LabelShape(at, top + height * 0.15f, Math.Min(height * 0.2f, shown * (rank.Length > 1 ? 0.75f : 1.2f)), rank, suit == 1 || suit == 2 ? Ink.PaperRed : Ink.PaperText, TextAlign.Center));
                Suit(drawing, suit, at, top + height * 0.35f, Math.Min(height * 0.065f, shown * 0.4f));
                if (i == count - 1 || step >= wide) Suit(drawing, suit, x + wide * 0.58f, top + height * 0.64f, height * 0.17f);
            }
        }

        public static Drawing Table(CasinosView view, float width, float height, float text)
        {
            var words = new List<string> { view.Dealer.Cards.Count == 0 ? "An empty table" : "The dealer has " + string.Join(", ", view.Dealer.Cards.ConvertAll(NameOf)) + (view.IsPlaying ? " and a hidden card" : "") };
            foreach (CardHandView hand in view.Hands) words.Add((hand.OnTurn && view.Hands.Count > 1 ? "The hand on turn has " : "You have ") + string.Join(", ", hand.Cards.ConvertAll(NameOf)) + ", " + hand.Total);
            var drawing = new Drawing(width, height, string.Join(". ", words) + ".");
            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Felt, 18));
            float line = text * 1.7f, room = (height - line * 2 - 34) / 2, card = Math.Min(room, 132);
            bool empty = view.Dealer.Cards.Count == 0;
            Label(drawing, width / 2, 8 + line / 2, text, empty ? "Dealer stands on 17" : "Dealer " + view.Dealer.Total + (view.IsPlaying ? " and a hidden card" : ""), Ink.Text);
            Cards(drawing, view.Dealer.Cards, view.IsPlaying, 14, width - 28, 10 + line, card);
            float below = height - line - 10 - card;
            if (empty) Label(drawing, width / 2, height / 2, text * 1.2f, "Blackjack pays 3 to 2", Ink.Gold);
            float part = view.Hands.Count == 0 ? 0 : (width - 28) / view.Hands.Count;
            for (int i = 0; i < view.Hands.Count; i++)
            {
                CardHandView hand = view.Hands[i];
                float left = 14 + part * i;
                Cards(drawing, hand.Cards, false, left + (i > 0 ? 6 : 0), part - (view.Hands.Count > 1 ? 6 : 0), below, card);
                string result = view.IsPlaying ? "" : hand.Total > 21 ? ", over" : hand.Paid > hand.Stake ? ", won" : hand.Paid == hand.Stake ? ", even" : ", lost";
                Label(drawing, left + part / 2, height - 6 - line / 2, text, (hand.OnTurn && view.Hands.Count > 1 ? "Now: " : view.Hands.Count > 1 ? "" : "You ") + hand.Total + result, hand.OnTurn && view.Hands.Count > 1 ? Ink.Gold : Ink.Text);
            }
            return drawing;
        }

        /// <summary>The wheel, turned so that the ball lies at the top.</summary>
        public static Drawing Wheel(CasinosView view, float width, float height, float text)
        {
            bool spun = view.Game == CasinoGame.Roulette;
            var drawing = new Drawing(width, height, spun ? "The ball lies on " + NameOf(view.Pocket, true) + "." : "A roulette wheel with a zero and a double zero.");
            float x = width / 2, y = height / 2, radius = Math.Min(width, height) / 2 - 2, outer = radius * 0.93f, inner = radius * 0.72f, middle = (outer + inner) / 2;
            Dot(drawing, x, y, radius, Ink.Gold);
            Dot(drawing, x, y, radius * 0.95f, Ink.Bezel);
            int first = spun ? Array.IndexOf(Roulette.Wheel, view.Pocket) : 0;
            float chord = (float)(2 * middle * Math.Sin(Math.PI / Roulette.Pockets)) * 0.94f;
            for (int i = 0; i < Roulette.Pockets; i++)
            {
                int pocket = Roulette.Wheel[(first + i) % Roulette.Pockets];
                double turn = i * 2 * Math.PI / Roulette.Pockets;
                float dx = (float)Math.Sin(turn), dy = -(float)Math.Cos(turn);
                Ink ink = pocket == 0 || pocket == Roulette.DoubleZero ? Ink.Felt : Roulette.IsRed(pocket) ? Ink.PaperRed : Ink.PaperText;
                drawing.Lines.Add(new LineShape(x + dx * inner, y + dy * inner, x + dx * outer, y + dy * outer, chord, ink));
                drawing.Labels.Add(new LabelShape(x + dx * middle, y + dy * middle, Math.Min(11, chord * 0.62f), NameOf(pocket, false), Ink.Text, TextAlign.Center));
            }
            Dot(drawing, x, y, inner * 0.985f, Ink.Raised);
            Dot(drawing, x, y, inner * 0.72f, Ink.Panel);
            if (!spun)
            {
                Label(drawing, x, y, text, "Place your bets", Ink.QuietText);
                return drawing;
            }
            Dot(drawing, x, y - inner * 0.87f, radius * 0.045f, Ink.Text);
            Label(drawing, x, y - radius * 0.06f, radius * 0.32f, NameOf(view.Pocket, false), Ink.Text);
            if (view.Pocket != 0 && view.Pocket != Roulette.DoubleZero) Label(drawing, x, y + radius * 0.2f, text, Roulette.IsRed(view.Pocket) ? "Red" : "Black", Roulette.IsRed(view.Pocket) ? Ink.Coral : Ink.QuietText);
            return drawing;
        }

        public static Drawing Reels(CasinosView view, float width, float height, float text)
        {
            bool pulled = view.Game == CasinoGame.Slots && view.Reels.Count == 3;
            var drawing = new Drawing(width, height, pulled ? "The reels show " + string.Join(", ", view.Reels.ConvertAll(symbol => symbol.Name)) + "." : "A slot machine with three reels.");
            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Gold, 20));
            drawing.Boxes.Add(new BoxShape(5, 5, width - 10, height - 10, Ink.Bezel, 16));
            float gap = 10, wide = (width - 24 - gap * 2) / 3, high = height - 24;
            for (int i = 0; i < 3; i++)
            {
                float left = 12 + i * (wide + gap);
                drawing.Boxes.Add(new BoxShape(left, 12, wide, high, Ink.Paper, 10));
                Symbol(drawing, pulled ? view.Reels[i].Id : "seven", left + wide / 2, height / 2, Math.Min(wide, high) * 0.34f);
            }
            return drawing;
        }

        private static void Symbol(Drawing drawing, string id, float x, float y, float size)
        {
            switch (id)
            {
                case "seven":
                    drawing.Labels.Add(new LabelShape(x, y, size * 2.2f, "7", Ink.PaperRed, TextAlign.Center));
                    return;
                case "diamond":
                    Rhomb(drawing, x, y, size, Ink.Blue);
                    Rhomb(drawing, x, y, size * 0.55f, Ink.PaperText);
                    return;
                case "bell":
                    Dot(drawing, x, y + size * 0.78f, size * 0.2f, Ink.PaperText);
                    Dot(drawing, x, y - size * 0.25f, size * 0.62f, Ink.Gold);
                    drawing.Boxes.Add(new BoxShape(x - size * 0.62f, y - size * 0.25f, size * 1.24f, size * 0.8f, Ink.Gold));
                    drawing.Boxes.Add(new BoxShape(x - size * 0.9f, y + size * 0.45f, size * 1.8f, size * 0.26f, Ink.Gold, size * 0.12f));
                    Dot(drawing, x, y - size * 0.9f, size * 0.14f, Ink.Gold);
                    return;
                case "candle":
                    drawing.Lines.Add(new LineShape(x, y - size, x, y + size, size * 0.12f, Ink.Felt));
                    drawing.Boxes.Add(new BoxShape(x - size * 0.36f, y - size * 0.6f, size * 0.72f, size * 1.2f, Ink.Felt, size * 0.06f));
                    return;
                case "brick":
                    for (int row = -1; row <= 1; row++)
                    {
                        float top = y + row * size * 0.5f - size * 0.22f;
                        if (row == 0)
                        {
                            drawing.Boxes.Add(new BoxShape(x - size, top, size * 0.46f, size * 0.44f, Ink.PaperRed, 2));
                            drawing.Boxes.Add(new BoxShape(x - size * 0.48f, top, size * 0.96f, size * 0.44f, Ink.PaperRed, 2));
                            drawing.Boxes.Add(new BoxShape(x + size * 0.54f, top, size * 0.46f, size * 0.44f, Ink.PaperRed, 2));
                            continue;
                        }
                        drawing.Boxes.Add(new BoxShape(x - size, top, size * 0.97f, size * 0.44f, Ink.PaperRed, 2));
                        drawing.Boxes.Add(new BoxShape(x + size * 0.03f, top, size * 0.97f, size * 0.44f, Ink.PaperRed, 2));
                    }
                    return;
                default:
                    drawing.Boxes.Add(new BoxShape(x - size * 0.5f, y - size * 0.08f, size, size * 0.16f, Ink.PaperLine, size * 0.08f));
                    return;
            }
        }

        private static void Label(Drawing drawing, float x, float y, float size, string text, Ink ink) => drawing.Labels.Add(new LabelShape(x, y, size, text, ink, TextAlign.Center));
    }
}
