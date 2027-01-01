using System;
using System.Collections.Generic;
using System.Globalization;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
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

        /// <summary>Quick at first, and slow at the end.</summary>
        private static float Ease(float part) => 1 - (1 - part) * (1 - part) * (1 - part);

        /// <summary>
        /// A row of cards side by side. Those below others show only their corner, because lines always lie on top of boxes.
        /// A new one comes from the right edge, and the others make room for it.
        /// </summary>
        private static void Cards(Drawing drawing, List<DealtCard> cards, float now, float left, float width, float top, float height)
        {
            int count = 0;
            while (count < cards.Count && cards[count].IsThere(now)) count++;
            if (count == 0) return;
            float wide = height * 0.7f, corner = height * 0.07f, way = Ease(cards[count - 1].Way(now));
            float StepOf(int all) => all < 2 ? 0 : Math.Min(wide * 1.08f, (width - wide) / (all - 1));
            float Place(int which, int all) => left + (width - wide - StepOf(all) * (all - 1)) / 2 + StepOf(all) * which;
            float step = StepOf(count), rowTop = top;
            for (int i = 0; i < count; i++)
            {
                bool isNew = i == count - 1 && way < 1;
                float x = isNew ? drawing.Width + (Place(i, count) - drawing.Width) * way : count == 1 ? Place(i, 1) : Place(i, count - 1) + (Place(i, count) - Place(i, count - 1)) * way;
                if (i == count - 1 && !isNew) x = Place(i, count);
                top = isNew ? (drawing.Height - height) / 2 + (rowTop - (drawing.Height - height) / 2) * way : rowTop;
                float turned = cards[i].Card < 0 ? 0 : cards[i].Turned(now);
                if (turned < 1)
                {
                    // Seen from above, a card that is turned over gets narrow and then wide again.
                    float seen = wide * Math.Max(0.04f, Math.Abs(1 - turned * 2)), from = x + (wide - seen) / 2;
                    drawing.Boxes.Add(new BoxShape(from - 1, top - 1, seen + 2, height + 2, Ink.Bezel, corner));
                    drawing.Boxes.Add(new BoxShape(from, top, seen, height, Ink.Paper, corner));
                    if (turned < 0.5f) drawing.Boxes.Add(new BoxShape(from + seen * 0.07f, top + wide * 0.07f, seen * 0.86f, height - wide * 0.14f, Ink.Blue, corner * 0.7f));
                    continue;
                }
                drawing.Boxes.Add(new BoxShape(x - 1, top - 1, wide + 2, height + 2, Ink.Bezel, corner));
                drawing.Boxes.Add(new BoxShape(x, top, wide, height, Ink.Paper, corner));
                int suit = Blackjack.SuitOf(cards[i].Card);
                string rank = Ranks[Blackjack.RankOf(cards[i].Card)];
                float shown = i == count - 1 ? wide : Math.Min(wide, step), at = x + Math.Min(wide * 0.2f, shown / 2);
                drawing.Labels.Add(new LabelShape(at, top + height * 0.15f, Math.Min(height * 0.2f, shown * (rank.Length > 1 ? 0.75f : 1.2f)), rank, suit == 1 || suit == 2 ? Ink.PaperRed : Ink.PaperText, TextAlign.Center));
                Suit(drawing, suit, at, top + height * 0.35f, Math.Min(height * 0.065f, shown * 0.4f));
                if (i == count - 1 || step >= wide) Suit(drawing, suit, x + wide * 0.58f, top + height * 0.64f, height * 0.17f);
            }
        }

        /// <summary>What the cards that lie open come to, or empty before the first.</summary>
        private static string TotalOf(List<DealtCard> cards, float now)
        {
            List<int> open = cards.FindAll(card => card.IsRead(now)).ConvertAll(card => card.Card);
            return open.Count == 0 ? "" : Blackjack.Total(open).ToString(CultureInfo.InvariantCulture);
        }

        public static Drawing Table(CasinosView view, CasinoShow show, float width, float height, float text)
        {
            bool moves = show.IsRunning && show.Cards != null;
            Deal deal = moves ? show.Cards! : Deal.Still(view);
            float now = moves ? show.Seconds : 0;
            var words = new List<string> { moves ? "Cards are being dealt" : view.Dealer.Cards.Count == 0 ? "An empty table" : "The dealer has " + string.Join(", ", view.Dealer.Cards.ConvertAll(NameOf)) + (view.IsPlaying ? " and a hidden card" : "") };
            if (!moves) foreach (CardHandView hand in view.Hands) words.Add((hand.OnTurn && view.Hands.Count > 1 ? "The hand on turn has " : "You have ") + string.Join(", ", hand.Cards.ConvertAll(NameOf)) + ", " + hand.Total);
            var drawing = new Drawing(width, height, string.Join(". ", words) + ".");
            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Felt, 18));
            float line = text * 1.7f, room = (height - line * 2 - 34) / 2, card = Math.Min(room, 132);
            bool empty = view.Dealer.Cards.Count == 0;
            Label(drawing, width / 2, 8 + line / 2, text, empty ? "Dealer stands on 17" : "Dealer " + TotalOf(deal.Dealer, now) + (deal.Dealer.Exists(card => card.IsThere(now) && card.Turned(now) <= 0 && card.Way(now) >= 1) ? " and a hidden card" : ""), Ink.Text);
            Cards(drawing, deal.Dealer, now, 14, width - 28, 10 + line, card);
            float below = height - line - 10 - card;
            if (empty) Label(drawing, width / 2, height / 2, text * 1.2f, "Blackjack pays 3 to 2", Ink.Gold);
            float part = view.Hands.Count == 0 ? 0 : (width - 28) / view.Hands.Count;
            for (int i = 0; i < view.Hands.Count; i++)
            {
                CardHandView hand = view.Hands[i];
                float left = 14 + part * i;
                Cards(drawing, deal.Hands[i], now, left + (i > 0 ? 6 : 0), part - (view.Hands.Count > 1 ? 6 : 0), below, card);
                string result = view.IsPlaying || moves ? "" : hand.Total > 21 ? ", over" : hand.Paid > hand.Stake ? ", won" : hand.Paid == hand.Stake ? ", even" : ", lost";
                Label(drawing, left + part / 2, height - 6 - line / 2, text, (hand.OnTurn && view.Hands.Count > 1 ? "Now: " : view.Hands.Count > 1 ? "" : "You ") + TotalOf(deal.Hands[i], now) + result, hand.OnTurn && view.Hands.Count > 1 ? Ink.Gold : Ink.Text);
            }
            return drawing;
        }

        /// <summary>A small card that is only a few letters wide: its rank, and its suit below.</summary>
        private static void SmallCard(Drawing drawing, int card, float x, float y, float wide, float high)
        {
            drawing.Boxes.Add(new BoxShape(x - 1, y - 1, wide + 2, high + 2, Ink.Bezel, high * 0.1f));
            drawing.Boxes.Add(new BoxShape(x, y, wide, high, Ink.Paper, high * 0.1f));
            if (card < 0)
            {
                drawing.Boxes.Add(new BoxShape(x + wide * 0.1f, y + wide * 0.1f, wide * 0.8f, high - wide * 0.2f, Ink.Blue, high * 0.06f));
                return;
            }
            int suit = Blackjack.SuitOf(card);
            string rank = Ranks[Blackjack.RankOf(card)];
            drawing.Labels.Add(new LabelShape(x + wide / 2, y + high * 0.3f, Math.Min(high * 0.42f, wide * (rank.Length > 1 ? 0.62f : 0.8f)), rank, suit == 1 || suit == 2 ? Ink.PaperRed : Ink.PaperText, TextAlign.Center));
            Suit(drawing, suit, x + wide / 2, y + high * 0.72f, high * 0.15f);
        }

        /// <summary>The largest size up to the usual one at which these words fit.</summary>
        private static float Fit(string words, float text, float width) => Math.Min(text, width / Math.Max(1, words.Length) / 0.56f);

        /// <summary>The poker table: the others at the top and the sides, the cards for everybody in the middle, and the player's own below.</summary>
        public static Drawing Holdem(PokerView? view, CasinoShow show, float width, float height, float text)
        {
            bool moves = show.IsRunning && show.Poker != null && view != null;
            var drawing = new Drawing(width, height, view == null ? "An empty poker table with six seats." : moves ? "The hand is being played." : SpokenTable(view));
            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Felt, 18));
            if (view == null)
            {
                Label(drawing, width / 2, height / 2 - text, text * 1.2f, "Texas hold 'em", Ink.Gold);
                Label(drawing, width / 2, height / 2 + text, text, "Five others wait for you", Ink.Text);
                return drawing;
            }
            PokerMoment now = moves ? show.Poker!.At(show.Seconds) : PokerShow.Still(view);
            text = Math.Min(text, 15);
            const float edge = 8;
            float gap = 7, wide = (width - edge * 2 - gap * 2) / 3, high = text * 4.3f + 8, second = edge + high + gap;
            Plate(drawing, view, now, 2, edge, edge, wide, high, text);
            Plate(drawing, view, now, 3, edge + wide + gap, edge, wide, high, text);
            Plate(drawing, view, now, 4, edge + (wide + gap) * 2, edge, wide, high, text);
            Plate(drawing, view, now, 1, edge, second, wide, high, text);
            Plate(drawing, view, now, 5, edge + (wide + gap) * 2, second, wide, high, text);
            Label(drawing, width / 2, second + high * 0.3f, text * 0.9f, now.IsPaid ? "Pot was" : "Pot", Ink.Text);
            string pot = Words.Short(now.Pot);
            Label(drawing, width / 2, second + high * 0.62f, Fit(pot, text * 1.35f, wide), pot, Ink.Gold);

            float below = second + high, line = text * 1.6f, room = height - below - line - gap * 3 - 4, board = room * 0.42f, own = room - board, cardWide = Math.Min(board * 0.72f, (width - 60) / 5);
            board = Math.Min(board, cardWide / 0.72f);
            float left = width / 2 - cardWide * 2.5f - 12, top = below + gap;
            for (int i = 0; i < 5; i++)
            {
                float x = left + i * (cardWide + 6);
                if (i >= now.Board)
                {
                    drawing.Boxes.Add(new BoxShape(x, top, cardWide, board, Ink.Bezel, board * 0.1f));
                    drawing.Boxes.Add(new BoxShape(x + 1, top + 1, cardWide - 2, board - 2, Ink.Felt, board * 0.1f));
                    continue;
                }
                float way = i < now.OldBoard ? 1 : Ease(now.NewCards);
                SmallCard(drawing, view.Board[i], width + (x - width) * way, top, cardWide, board);
            }

            // The player's own cards, and beside them what they have and did.
            float ownTop = below + gap * 2 + board, ownHigh = Math.Min(own, 120), ownWide = ownHigh * 0.7f, side = (width - ownWide * 2 - 30) / 2;
            bool isOut = now.Folded[0];
            if (now.OwnCards > 0)
            {
                float way = Ease(now.OwnCards);
                for (int i = 0; i < 2; i++)
                {
                    float x = width / 2 + (i == 0 ? -ownWide - 3 : 3);
                    SmallCard(drawing, view.Me.Cards[i], width + (x - width) * way, ownTop, ownWide, ownHigh);
                }
            }
            string stack = Words.Short(now.Stacks[0]), did = now.Words[0];
            Label(drawing, 8 + side / 2, ownTop + ownHigh * 0.34f, text * 0.9f, "Your chips", Ink.Text);
            Label(drawing, 8 + side / 2, ownTop + ownHigh * 0.6f, Fit(stack, text * 1.1f, side), stack, Ink.Gold);
            if (view.Me.IsButton) Button(drawing, 8 + side / 2, ownTop + ownHigh * 0.9f, text);
            if (did.Length > 0) Label(drawing, width - 8 - side / 2, ownTop + ownHigh * 0.34f, Fit(did, text * 0.95f, side), isOut ? "You folded" : did == "Gets" ? "You get" : did == "All in" ? "You: all in" : did == "Blind" ? "Your blind" : "You " + did.ToLowerInvariant().TrimEnd('s'), Ink.Text);
            if (now.Bets[0] > Money.Zero)
            {
                string bet = Words.Short(now.Bets[0]);
                Label(drawing, width - 8 - side / 2, ownTop + ownHigh * 0.6f, Fit(bet, text * 1.1f, side), bet, Ink.Gold);
            }
            string hand = isOut || (moves && now.Board < view.Board.Count) || now.OwnCards < 1 ? "" : view.Me.Hand;
            string said = hand.Length == 0 ? "" : "You have: " + hand;
            if (now.IsPaid && view.IsShown && view.Me.Won == Money.Zero)
            {
                PokerSeatView best = view.Seats.Find(seat => seat.Won > Money.Zero && seat.Hand.Length > 0)!;
                said = best.Name + " wins: " + best.Hand;
            }
            if (said.Length > 0) Label(drawing, width / 2, height - 5 - line / 2, Fit(said, text, width - 24), said, Ink.Text);
            return drawing;
        }

        private static void Button(Drawing drawing, float x, float y, float text)
        {
            Dot(drawing, x, y, text * 0.62f, Ink.Paper);
            Label(drawing, x, y, text * 0.75f, "D", Ink.PaperText);
        }

        /// <summary>One of the others: name, cards, what is left in front of them, and what they did last.</summary>
        private static void Plate(Drawing drawing, PokerView view, PokerMoment now, int seat, float x, float y, float wide, float high, float text)
        {
            PokerSeatView who = view.Seats[seat];
            bool isOut = now.Folded[seat], isNow = now.Now == seat, hasWon = now.Words[seat] == "Gets";
            if (isNow || hasWon) drawing.Boxes.Add(new BoxShape(x - 2, y - 2, wide + 4, high + 4, Ink.Gold, 12));
            drawing.Boxes.Add(new BoxShape(x, y, wide, high, Ink.Panel, 10));
            float inner = wide - 14, row = (high - 8) / 3, cardHigh = row * 1.75f, cardWide = cardHigh * 0.62f, cards = cardWide * 2 + 5;
            drawing.Labels.Add(new LabelShape(x + 7, y + 4 + row / 2, Fit(who.Name, text, inner - (who.IsButton ? text * 1.4f : 0)), who.Name, isOut ? Ink.QuietText : Ink.Text, TextAlign.Left));
            if (who.IsButton) Button(drawing, x + wide - 7 - text * 0.62f, y + 4 + row / 2, text);
            string stack = Words.Short(now.Stacks[seat]), did = now.Words[seat], bet = now.Bets[seat] > Money.Zero ? Words.Short(now.Bets[seat]) : "";
            float side = inner - (isOut ? 0 : cards + 3);
            if (isOut)
            {
                drawing.Labels.Add(new LabelShape(x + 7, y + 4 + row * 1.5f, Fit(stack, text * 0.9f, side), stack, Ink.QuietText, TextAlign.Left));
                drawing.Labels.Add(new LabelShape(x + 7, y + 4 + row * 2.5f, Fit(did, text * 0.9f, side), did, Ink.QuietText, TextAlign.Left));
                return;
            }
            string first = bet.Length == 0 ? stack : did.Length > 0 ? did : "Has bet", next = bet.Length > 0 ? bet : did;
            drawing.Labels.Add(new LabelShape(x + 7, y + 4 + row * 1.5f, Fit(first, text * 0.9f, side), first, bet.Length > 0 ? Ink.Text : Ink.QuietText, TextAlign.Left));
            if (next.Length > 0) drawing.Labels.Add(new LabelShape(x + 7, y + 4 + row * 2.5f, Fit(next, text * 0.9f, side), next, bet.Length > 0 ? Ink.Gold : Ink.Text, TextAlign.Left));
            if (now.OwnCards < 1) return;
            for (int i = 0; i < 2; i++) SmallCard(drawing, now.IsShown && who.Cards.Count == 2 ? who.Cards[i] : -1, x + wide - 7 - cards + i * (cardWide + 5), y + high - 5 - cardHigh, cardWide, cardHigh);
        }

        /// <summary>The whole table for somebody who listens to it.</summary>
        private static string SpokenTable(PokerView view)
        {
            var words = new List<string> { "You have " + string.Join(", ", view.Me.Cards.ConvertAll(NameOf)) + ", " + view.Me.Hand };
            words.Add(view.Board.Count == 0 ? "No cards lie on the table yet" : "On the table lie " + string.Join(", ", view.Board.ConvertAll(NameOf)));
            words.Add("The pot is " + Words.Money(view.Pot));
            for (int i = 1; i < view.Seats.Count; i++)
            {
                PokerSeatView seat = view.Seats[i];
                if (seat.Folded) continue;
                words.Add(seat.Name + (seat.Won > Money.Zero ? " wins " + Words.Money(seat.Won) : seat.Bet > Money.Zero ? " has bet " + Words.Money(seat.Bet) : " is in") + (seat.Cards.Count > 0 ? " with " + string.Join(", ", seat.Cards.ConvertAll(NameOf)) + ", " + seat.Hand : ""));
            }
            return string.Join(". ", words) + ".";
        }

        /// <summary>The wheel, turned so that the ball lies at the top.</summary>
        /// <remarks>While it spins, the wheel starts with the last number at the top, and turns against the ball until that lies in the new one.</remarks>
        public static Drawing Wheel(CasinosView view, CasinoShow show, float width, float height, float text)
        {
            bool moves = show.IsRunning && view.Game == CasinoGame.Roulette, spun = view.Game == CasinoGame.Roulette;
            float now = moves ? show.Seconds : CasinoShow.WheelTurns;
            var drawing = new Drawing(width, height, moves ? "The wheel is spinning." : spun ? "The ball lies on " + NameOf(view.Pocket, true) + "." : "A roulette wheel with a zero and a double zero.");
            float x = width / 2, y = height / 2, radius = Math.Min(width, height) / 2 - 2, outer = radius * 0.93f, inner = radius * 0.72f, middle = (outer + inner) / 2;
            Dot(drawing, x, y, radius, Ink.Gold);
            Dot(drawing, x, y, radius * 0.95f, Ink.Bezel);
            int first = spun ? Array.IndexOf(Roulette.Wheel, view.Pocket) : 0;
            double wheel = 0, ball = 0;
            if (moves)
            {
                int last = show.Before.Game == CasinoGame.Roulette ? Array.IndexOf(Roulette.Wheel, show.Before.Pocket) : 0;
                double left = 1 - Math.Min(1, now / CasinoShow.WheelTurns), run = 1 - Math.Min(1, now / CasinoShow.BallLies);
                wheel = -2 * Math.PI * (2 + (last - first + Roulette.Pockets) % Roulette.Pockets / (double)Roulette.Pockets) * left * left;
                ball = 2 * Math.PI * 9 * run * run;
            }
            float chord = (float)(2 * middle * Math.Sin(Math.PI / Roulette.Pockets)) * 0.94f;
            for (int i = 0; i < Roulette.Pockets; i++)
            {
                int pocket = Roulette.Wheel[(first + i) % Roulette.Pockets];
                double turn = i * 2 * Math.PI / Roulette.Pockets + wheel;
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
            Ball(drawing, x, y, wheel + ball, BallAt(now, radius * 0.965f, inner * 0.87f), radius * 0.045f);
            if (moves)
            {
                Label(drawing, x, y, text, "No more bets", Ink.QuietText);
                return drawing;
            }
            Label(drawing, x, y - radius * 0.06f, radius * 0.32f, NameOf(view.Pocket, false), Ink.Text);
            if (view.Pocket != 0 && view.Pocket != Roulette.DoubleZero) Label(drawing, x, y + radius * 0.2f, text, Roulette.IsRed(view.Pocket) ? "Red" : "Black", Roulette.IsRed(view.Pocket) ? Ink.Coral : Ink.QuietText);
            return drawing;
        }

        /// <summary>How far the ball is from the middle: it runs along the rim, then falls and jumps a few times.</summary>
        private static float BallAt(float now, float rim, float pocket)
        {
            float part = Math.Max(0, Math.Min(1, (now - CasinoShow.BallFalls) / (CasinoShow.BallLies - CasinoShow.BallFalls)));
            return rim + (pocket - rim) * (1 - (1 - part) * (float)Math.Abs(Math.Cos(part * Math.PI * 2.5)));
        }

        /// <summary>Lines lie on top of boxes, and the ball must lie on top of the numbers. So it is made of four short lines, whose ends form its edge.</summary>
        private static void Ball(Drawing drawing, float x, float y, double turn, float away, float radius)
        {
            float middleX = x + (float)Math.Sin(turn) * away, middleY = y - (float)Math.Cos(turn) * away;
            for (int i = 0; i < 4; i++)
            {
                float dx = (float)Math.Cos(i * Math.PI / 4) * radius, dy = (float)Math.Sin(i * Math.PI / 4) * radius;
                drawing.Lines.Add(new LineShape(middleX - dx, middleY - dy, middleX + dx, middleY + dy, radius * 0.83f, Ink.Text));
            }
        }

        /// <summary>How many symbols still pass on a reel before the one it stops at. It runs evenly, and slows down at the end.</summary>
        private static float ToCome(float now, int reel)
        {
            const float slows = 0.35f;
            float stop = CasinoShow.ReelStops[reel];
            int all = 12 + reel * 7;
            if (now >= stop) return 0;

            // Even speed until it slows down, and from there a steady braking to nothing.
            float speed = all / (stop - slows / 2), braking = Math.Max(0, now - (stop - slows)), run = Math.Min(now, stop - slows);
            return Math.Max(0, all - speed * run - speed * (braking - braking * braking / (2 * slows)));
        }

        public static Drawing Reels(CasinosView view, CasinoShow show, float width, float height, float text)
        {
            bool moves = show.IsRunning && view.Game == CasinoGame.Slots && view.Symbols.Count > 0;
            bool pulled = view.Game == CasinoGame.Slots && view.Reels.Count == 3;
            var drawing = new Drawing(width, height, moves ? "The reels are rolling." : pulled ? "The reels show " + string.Join(", ", view.Reels.ConvertAll(symbol => symbol.Name)) + "." : "A slot machine with three reels.");
            drawing.Boxes.Add(new BoxShape(0, 0, width, height, Ink.Gold, 20));
            drawing.Boxes.Add(new BoxShape(5, 5, width - 10, height - 10, Ink.Bezel, 16));
            float gap = 10, wide = (width - 24 - gap * 2) / 3, high = height - 24;
            for (int i = 0; i < 3; i++)
            {
                float left = 12 + i * (wide + gap);
                drawing.Boxes.Add(new BoxShape(left, 12, wide, high, Ink.Paper, 10));
                float size = Math.Min(wide, high) * 0.34f;
                if (!moves)
                {
                    Symbol(drawing, pulled ? view.Reels[i].Id : "seven", left + wide / 2, height / 2, size);
                    continue;
                }
                float come = ToCome(show.Seconds, i), way = (float)Math.Sqrt(high * high / 4 - size * size) * 0.96f;
                for (int k = (int)Math.Floor(come); k <= (int)Math.Ceiling(come); k++)
                {
                    // The reel is a drum, so a symbol gets smaller towards its edges.
                    double angle = (k - come) * Math.PI / 2;
                    float seen = (float)Math.Cos(angle);
                    if (seen > 0.05f) Symbol(drawing, SymbolAt(view, show.Before, i, k), left + wide / 2, height / 2 + (float)Math.Sin(angle) * way, size * seen);
                }
            }
            return drawing;
        }

        /// <summary>What passes on a reel. The last one is what it stops at, and the first one what it showed before.</summary>
        private static string SymbolAt(CasinosView view, CasinosView before, int reel, int toCome)
        {
            if (toCome == 0) return view.Reels[reel].Id;
            if (toCome == 12 + reel * 7) return before.Game == CasinoGame.Slots && before.Reels.Count == 3 ? before.Reels[reel].Id : "seven";
            return view.Symbols[(toCome * 5 + reel * 2) % view.Symbols.Count].Id;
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
