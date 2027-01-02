using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Service
{
    /// <summary>A casino the player can walk into.</summary>
    public sealed class CasinoView
    {
        /// <summary>The name of a place, or "own-" and the number of the player's own casino.</summary>
        public string Id = "";
        public string Name = "";
        public string Kind = "";
        public string About = "";
        public Money Lowest, Highest;

        /// <summary>The highest bet is all that the player has in the bank.</summary>
        public bool NoLimit;

        /// <summary>What a guest must own.</summary>
        public Money Worth;

        /// <summary>The name of its picture.</summary>
        public string Picture = "";

        /// <summary>The number of the business if it is the player's own, or 0.</summary>
        public int Firm;

        /// <summary>Why the player cannot go in now, or empty.</summary>
        public string WhyNot = "";

        /// <summary>The number of its lot on the map and where that is, or -1 and nothing in a world without a map.</summary>
        public int Lot = -1;
        public string Town = "";
        public string City = "";
    }

    public sealed class CardHandView
    {
        public List<int> Cards = new List<int>();
        public int Total;
        public Money Stake;
        public Money Paid;
        public bool OnTurn;
    }

    /// <summary>Somebody at a poker table, as the player sees them.</summary>
    public sealed class PokerSeatView
    {
        public string Name = "";
        public string About = "";

        /// <summary>What is in front of them, what they bet since the last cards, what they have in the pot, and what they got out of it.</summary>
        public Money Stack, Bet, In, Won;
        public bool Folded, IsButton;

        /// <summary>Empty as long as the player may not see them.</summary>
        public List<int> Cards = new List<int>();

        /// <summary>Such as "Pair of kings", if the cards can be seen.</summary>
        public string Hand = "";
    }

    public sealed class PokerStepView
    {
        public PokerStepKind Kind;
        public int Who;
        public Money Amount;
        public bool AllIn;
    }

    /// <summary>The poker table. The player has the first seat.</summary>
    public sealed class PokerView
    {
        public Money Blind, Pot, Taken;
        public List<PokerSeatView> Seats = new List<PokerSeatView>();
        public List<int> Board = new List<int>();
        public List<PokerStepView> Steps = new List<PokerStepView>();
        public bool IsOver, IsShown;

        // What the player can do.
        public Money ToCall, LeastRaise, MostRaise, High;
        public bool CanRaise;
        public PokerSeatView Me => Seats[0];
    }

    /// <summary>The casinos, and the table the player sits at.</summary>
    public sealed class CasinosView
    {
        public bool Exist;
        public Money Cash;
        public List<CasinoView> Places = new List<CasinoView>();

        /// <summary>Where the player is, or null.</summary>
        public CasinoView? Here;

        // This visit, and all of them.
        public Money Tonight, Ever, Bet, BestRound;
        public int Rounds, Visits;

        /// <summary>The largest bet on one pull of a slot machine.</summary>
        public Money HighestPull;

        // The last round.
        public CasinoGame Game;
        public bool IsPlaying, CanDouble, CanSplit;
        public Money Staked, Paid;
        public Money Won => Paid - Staked;
        public List<CardHandView> Hands = new List<CardHandView>();

        /// <summary>What can be seen of the dealer's cards. While a hand is going on the second one is hidden.</summary>
        public CardHandView Dealer = new CardHandView();
        public int Pocket;
        public List<RouletteBet> Bets = new List<RouletteBet>();
        public List<SlotSymbol> Reels = new List<SlotSymbol>();

        /// <summary>The poker table of the last hand, or null, and the tables to choose from by their big blind.</summary>
        public PokerView? Poker;
        public List<Money> Blinds = new List<Money>();

        // What the house keeps of a bet on average.
        public Fix BlackjackEdge, RouletteEdge, SlotEdge;
        public List<SlotSymbol> Symbols = new List<SlotSymbol>();

        /// <summary>The kinds of casino that the player could own.</summary>
        public List<FirmKind> Kinds = new List<FirmKind>();
        public CasinoView? Find(string id) => Places.Find(place => place.Id == id);
    }

    internal static class CasinoReader
    {
        public const string Own = "own-";

        public static CasinosView All(GameWorld world)
        {
            var view = new CasinosView { Exist = world.HasCasinos };
            if (!view.Exist) return view;
            CasinoSettings all = world.Settings.Casinos!;
            view.Cash = world.GetAccount(world.PlayerPerson.Cash).Balance;
            view.BlackjackEdge = Blackjack.Edge;
            view.RouletteEdge = Roulette.Edge;
            view.SlotEdge = Fix.One - all.SlotReturn;
            view.Symbols = all.Symbols;
            string closed = world.WhyNoVisit(world.PlayerPerson);
            if (world.HasFirms)
            {
                view.Kinds = world.Firms.Settings.Kinds.FindAll(kind => kind.IsCasino);
                foreach (Firm firm in world.Firms.OwnersFirms(world.Player))
                {
                    if (world.OwnCasino(world.PlayerPerson, firm.Number) == null) continue;
                    string why = world.WhyNoPlay(firm);
                    view.Places.Add(new CasinoView
                    {
                        Id = Own + firm.Number.ToString(System.Globalization.CultureInfo.InvariantCulture), Firm = firm.Number, Picture = firm.Kind.Id, Name = firm.Name, Kind = "Your own " + firm.Kind.Name.ToLowerInvariant(),
                        About = "It is your house, so what you lose here stays in its till, and what you win comes out of it.", Lowest = world.LowestBet(firm), Highest = world.HighestBet(firm), WhyNot = why.Length > 0 ? why : closed,
                    });
                    GroundReader.Place(world, view.Places[view.Places.Count - 1], null);
                }
            }
            Money worth = world.NetWorthOf(world.PlayerPerson);
            foreach (CasinoPlace place in all.Places)
            {
                Money needed = world.WorthFor(place);
                view.Places.Add(new CasinoView
                {
                    Id = place.Id, Picture = place.Id, Name = place.Name, Kind = place.Kind, About = place.About, Lowest = world.LowestBet(place), Highest = world.HighestBet(place, world.PlayerPerson), NoLimit = place.NoLimit, Worth = needed,
                    WhyNot = worth < needed ? "Only for guests who own at least " + needed + "." : closed,
                });
                GroundReader.Place(world, view.Places[view.Places.Count - 1], place);
            }
            CasinoGuest? guest = world.GuestOf(world.Player);
            if (guest == null) return view;
            (view.Ever, view.Bet, view.BestRound, view.Visits) = (guest.Ever, guest.Bet, guest.BestRound, guest.Visits);
            if (!guest.IsThere) return view;
            view.Here = view.Find(guest.Firm > 0 ? Own + guest.Firm.ToString(System.Globalization.CultureInfo.InvariantCulture) : guest.Place);
            if (view.Here == null) return view;
            (view.Tonight, view.Rounds, view.HighestPull) = (guest.Tonight, guest.Rounds, world.HighestPull(guest));
            (view.Game, view.IsPlaying, view.Staked, view.Paid, view.Pocket) = (guest.Game, guest.IsPlaying, guest.Staked, guest.Paid, guest.Pocket);
            // Somebody who bet everything has nothing left to double with.
            bool canAdd = guest.IsPlaying && guest.Turn < guest.Hands.Count && view.Cash >= guest.Hands[guest.Turn].Stake;
            (view.CanDouble, view.CanSplit) = (canAdd && world.CanDouble(guest), canAdd && world.CanSplit(guest));
            view.Blinds = world.BlindsFor(guest);
            if (guest.Poker != null) view.Poker = TableOf(guest.Poker, all.Regulars);
            view.Bets.AddRange(guest.Bets);
            foreach (int symbol in guest.Reels) view.Reels.Add(all.Symbols[symbol]);
            for (int i = 0; i < guest.Hands.Count; i++)
            {
                BlackjackHand hand = guest.Hands[i];
                view.Hands.Add(new CardHandView { Cards = new List<int>(hand.Cards), Total = Blackjack.Total(hand.Cards), Stake = hand.Stake, Paid = hand.Paid, OnTurn = guest.IsPlaying && guest.Turn == i });
            }
            if (guest.Dealer.Count > 0)
            {
                view.Dealer.Cards = guest.IsPlaying ? guest.Dealer.GetRange(0, 1) : new List<int>(guest.Dealer);
                view.Dealer.Total = Blackjack.Total(view.Dealer.Cards);
            }
            return view;
        }

        private static PokerView TableOf(PokerTable table, List<PokerRegular> regulars)
        {
            var view = new PokerView
            {
                Blind = Money.FromUnits(table.Blind), Pot = Money.FromUnits(table.Pot), Taken = Money.FromUnits(table.Taken), IsOver = table.IsOver, IsShown = table.IsShown, Board = new List<int>(table.Board),
                ToCall = Money.FromUnits(table.ToCall(0)), High = Money.FromUnits(table.High), CanRaise = !table.IsOver && table.CanRaise(0), LeastRaise = Money.FromUnits(table.RaiseOf(0).Least), MostRaise = Money.FromUnits(table.RaiseOf(0).Most),
            };
            for (int i = 0; i < table.Seats.Count; i++)
            {
                PokerSeat seat = table.Seats[i];
                var shown = new PokerSeatView
                {
                    Name = seat.Regular < 0 ? "You" : regulars[seat.Regular].Name, About = seat.Regular < 0 ? "" : regulars[seat.Regular].About, Folded = seat.Folded, IsButton = table.Button == i,
                    Stack = Money.FromUnits(seat.Stack), Bet = Money.FromUnits(seat.Bet), In = Money.FromUnits(seat.In), Won = Money.FromUnits(seat.Won),
                };
                if (i == 0 || (table.IsShown && !seat.Folded))
                {
                    shown.Cards.AddRange(seat.Cards);
                    shown.Hand = HandName(seat.Cards, table.Board);
                }
                view.Seats.Add(shown);
            }
            foreach (PokerStep step in table.Steps) view.Steps.Add(new PokerStepView { Kind = step.Kind, Who = step.Who, Amount = Money.FromUnits(step.Dollars), AllIn = step.AllIn });
            return view;
        }

        private static readonly string[] Ranks = { "twos", "threes", "fours", "fives", "sixes", "sevens", "eights", "nines", "tens", "jacks", "queens", "kings", "aces" };
        private static readonly string[] High = { "2", "3", "4", "5", "6", "7", "8", "9", "10", "jack", "queen", "king", "ace" };

        /// <summary>The best five cards in words, such as "Pair of kings".</summary>
        public static string HandName(List<int> own, List<int> board)
        {
            int value = Poker.ValueOf(own, board), first = ((value >> 12) & 15) - 2, top = ((value >> 16) & 15) - 2;
            switch (Poker.HandOf(value))
            {
                case PokerHand.RoyalFlush: return "Royal flush";
                case PokerHand.StraightFlush: return "Straight flush up to the " + High[first];
                case PokerHand.FourOfAKind: return "Four " + Ranks[first];
                case PokerHand.FullHouse: return "Full house, " + Ranks[first] + " over " + Ranks[(value & 15) - 2];
                case PokerHand.Flush: return "Flush, " + High[top] + " high";
                case PokerHand.Straight: return "Straight up to the " + High[first];
                case PokerHand.ThreeOfAKind: return "Three " + Ranks[first];
                case PokerHand.TwoPair: return "Two pairs, " + Ranks[top] + " and " + Ranks[first];
                case PokerHand.Pair: return "Pair of " + Ranks[first];
                default:
                    string high = High[(board.Count == 0 ? Math.Max(Poker.RankOf(own[0]), Poker.RankOf(own[1])) : (value >> 16) & 15) - 2];
                    return char.ToUpperInvariant(high[0]) + high.Substring(1) + " high";
            }
        }
    }
}
