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

        /// <summary>What a guest must own.</summary>
        public Money Worth;

        /// <summary>The name of its picture.</summary>
        public string Picture = "";

        /// <summary>The number of the business if it is the player's own, or 0.</summary>
        public int Firm;

        /// <summary>Why the player cannot go in now, or empty.</summary>
        public string WhyNot = "";
    }

    public sealed class CardHandView
    {
        public List<int> Cards = new List<int>();
        public int Total;
        public Money Stake;
        public Money Paid;
        public bool OnTurn;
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
                }
            }
            Money worth = world.NetWorthOf(world.PlayerPerson);
            foreach (CasinoPlace place in all.Places)
            {
                Money needed = world.WorthFor(place);
                view.Places.Add(new CasinoView
                {
                    Id = place.Id, Picture = place.Id, Name = place.Name, Kind = place.Kind, About = place.About, Lowest = world.LowestBet(place), Highest = world.HighestBet(place), Worth = needed,
                    WhyNot = worth < needed ? "Only for guests who own at least " + needed + "." : closed,
                });
            }
            CasinoGuest? guest = world.GuestOf(world.Player);
            if (guest == null) return view;
            (view.Ever, view.Bet, view.BestRound, view.Visits) = (guest.Ever, guest.Bet, guest.BestRound, guest.Visits);
            if (!guest.IsThere) return view;
            view.Here = view.Find(guest.Firm > 0 ? Own + guest.Firm.ToString(System.Globalization.CultureInfo.InvariantCulture) : guest.Place);
            if (view.Here == null) return view;
            (view.Tonight, view.Rounds, view.HighestPull) = (guest.Tonight, guest.Rounds, world.HighestPull(guest));
            (view.Game, view.IsPlaying, view.Staked, view.Paid, view.Pocket) = (guest.Game, guest.IsPlaying, guest.Staked, guest.Paid, guest.Pocket);
            (view.CanDouble, view.CanSplit) = (world.CanDouble(guest), world.CanSplit(guest));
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
    }
}
