using System;
using System.Collections.Generic;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Ledger;
using Tycoon.Sim.Life;

namespace Tycoon.Sim.World
{
    /// <summary>Betting in casinos. The house always has the better odds, so over time every guest loses.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>A guest who bets nothing for this many days has gone home.</summary>
        public const int IdleDays = 7;

        /// <summary>An own casino takes bets up to this part of its bank balance, so that it can always pay.</summary>
        private static readonly Fix OwnHighest = Fix.Ratio(1, 100);
        /// <summary>Where there is no limit, only one thing is refused: a bet whose winnings would be more than the game can count. This is $10,000 trillion.</summary>
        private static readonly Money MostCounted = Money.FromUnits(10_000_000_000_000_000);
        private static readonly Fix NaturalPays = Fix.Ratio(3, 2);
        private static readonly Money OwnLowest = Money.FromUnits(10);

        private readonly List<CasinoGuest> _guests = new List<CasinoGuest>();
        private Rng? _casinoRng;

        public bool HasCasinos => _casinoRng != null;

        /// <summary>Null for somebody who was never in a casino.</summary>
        public CasinoGuest? GuestOf(ActorId actor) => _guests.Find(guest => guest.Actor == actor);

        private void OpenCasinos() => _casinoRng = Rng.ForStream(Seed, "casino");

        private void SyncCasinos(StateSync s)
        {
            bool open = s.Value("open", HasCasinos);

            // A save from before there were casinos may get its first businesses only now, and some of them are casinos.
            s.Group("houses", x => _firms?.SyncTables(x, open));
            if (!open)
            {
                if (s.Loading && Settings.Casinos != null && !HasCasinos) OpenCasinos();
                return;
            }
            if (!HasCasinos) throw new ArgumentException("This save has casinos, but these settings have none.");
            s.Group("random", _casinoRng!.Sync);
            s.List("guests", _guests, CasinoGuest.Sync);
            s.Group("map", SyncGrounds);
            if (!s.Loading) return;
            foreach (CasinoGuest guest in _guests)
            {
                if (!_life.IsPerson(guest.Actor)) throw new ArgumentException("This save has a visit to a casino without its guest.");
                if (guest.Place.Length > 0 && Settings.Casinos!.Find(guest.Place) == null) throw new ArgumentException("This save uses \"" + guest.Place + "\", which this version of the game does not have.");
                if (guest.Reels.Exists(symbol => symbol < 0 || symbol >= Settings.Casinos!.Symbols.Count) || guest.Turn < 0 || (guest.IsPlaying && guest.Game != CasinoGame.Holdem && guest.Turn >= guest.Hands.Count) || (guest.Game == CasinoGame.Holdem) != (guest.Poker != null) || (guest.Poker != null && !guest.Poker.IsSound(Settings.Casinos!.Regulars.Count))) throw new ArgumentException("This save has a game at a casino that cannot be.");
            }
        }

        // ---- What a guest can know -------------------------------------------------------------------------

        public Money LowestBet(CasinoPlace place) => RoundBet(AtToday(place.Lowest));
        public Money HighestBet(CasinoPlace place, Person person) => place.NoLimit ? AllOf(person, LowestBet(place), 1 + Roulette.Pays(RouletteSpot.Number)) : RoundBet(AtToday(place.Highest));

        /// <summary>All whole dollars that somebody has in the bank, as long as what they could win with them can be counted.</summary>
        /// <param name="times">The most that the game pays for each dollar.</param>
        private Money AllOf(Person person, Money lowest, int times)
        {
            Money cash = _ledger.Get(person.Cash).Balance;
            long counted = Math.Max(0, (MostCounted - cash).Cents) / times;
            return Money.Max(lowest, Money.FromUnits(Math.Min(cash.Cents, counted) / 100));
        }

        public bool HasNoLimit(CasinoGuest guest) => guest.Firm == 0 && Settings.Casinos!.Find(guest.Place)?.NoLimit == true;
        public Money WorthFor(CasinoPlace place) => RoundBet(AtToday(place.Worth));
        public Money LowestBet(Firm firm) => RoundBet(AtToday(OwnLowest));
        public Money HighestBet(Firm firm)
        {
            long most = Money.Max(Money.Zero, Firms.CashOf(firm) * OwnHighest).Cents / 100, step = 1;
            while (most / step >= 100) step *= 10;
            return Money.FromUnits(most / step * step);
        }

        /// <summary>To a number that a sign on a table would show, such as $10, $15 or $5,500.</summary>
        private static Money RoundBet(Money amount)
        {
            long dollars = (amount.Cents + 50) / 100, step = 1;
            while (dollars / step >= 10) step *= 10;
            step = Math.Max(1, step / 2);
            return Money.FromUnits((dollars + step / 2) / step * step);
        }

        private static Money WholeDollars(Money amount) => Money.FromUnits((amount.Cents + 50) / 100);

        /// <summary>Why this person cannot go to any casino now, or empty.</summary>
        public string WhyNoVisit(Person person)
        {
            if (!HasCasinos) return "There are no casinos in this world.";
            if (person.AgeOn(Today) < Settings.Casinos!.Youngest) return "Casinos let you in when you are " + Settings.Casinos.Youngest + ".";
            if (person.Trip.IsOn) return "You are away from home. Wait until you are back.";
            return GuestOf(person.Actor) is CasinoGuest guest && guest.IsThere ? "You are at a casino already." : "";
        }

        /// <summary>The person's own open casinos. One in a trust or below another business is not theirs to play with.</summary>
        public Firm? OwnCasino(Person person, int number)
        {
            Firm? firm = _firms?.Find(number);
            return firm != null && firm.Kind.IsCasino && firm.Owner == person.Actor && firm.IsHeldDirectly && firm.Sites > 0 ? firm : null;
        }

        /// <summary>Why there is no play at the person's own casino today, or empty.</summary>
        public string WhyNoPlay(Firm firm)
        {
            if (firm.Bills > Money.Zero) return "It has unpaid bills, so its tables are closed to you.";
            if (Today < firm.StoppedUntil) return "Its staff are on strike.";
            return HighestBet(firm) < LowestBet(firm) ? "It has too little in its bank account to pay you if you win." : "";
        }

        public (Money Lowest, Money Highest) BetsFor(CasinoGuest guest)
        {
            if (guest.Firm > 0) return Firms.Find(guest.Firm) is Firm firm ? (LowestBet(firm), HighestBet(firm)) : (Money.Zero, Money.Zero);
            CasinoPlace place = Settings.Casinos!.Find(guest.Place)!;
            return (LowestBet(place), HighestBet(place, _life.PersonOf(guest.Actor)));
        }

        /// <summary>The largest bet on one pull. A slot machine pays many times the bet, so it takes less.</summary>
        public Money HighestPull(CasinoGuest guest)
        {
            (Money lowest, Money highest) = BetsFor(guest);
            if (HasNoLimit(guest))
            {
                int most = 1;
                foreach (SlotSymbol symbol in Settings.Casinos!.Symbols) most = Math.Max(most, symbol.Pays);
                return AllOf(_life.PersonOf(guest.Actor), lowest, most);
            }
            return Money.Max(lowest, WholeDollars(highest * Settings.Casinos!.SlotPart));
        }

        public bool CanDouble(CasinoGuest guest) => guest.IsPlaying && guest.Game == CasinoGame.Blackjack && guest.Hands[guest.Turn].Cards.Count == 2;

        public bool CanSplit(CasinoGuest guest) =>
            guest.IsPlaying && guest.Game == CasinoGame.Blackjack && guest.Hands.Count == 1 && guest.Hands[0].Cards.Count == 2 && Blackjack.PointsOf(guest.Hands[0].Cards[0]) == Blackjack.PointsOf(guest.Hands[0].Cards[1]);

        // ---- Every day -------------------------------------------------------------------------------------

        private void StepCasinos()
        {
            if (!HasCasinos || Hour != 0) return;
            PlaceCasinos();
            foreach (CasinoGuest guest in _guests)
            {
                if (!guest.IsThere) continue;
                Person person = _life.PersonOf(guest.Actor);
                bool closed = guest.Firm > 0 && OwnCasino(person, guest.Firm) == null;
                if (!closed && !person.IsGone && !person.Trip.IsOn && Today.DayNumber - guest.LastPlayed.DayNumber < IdleDays) continue;

                // The cards on the table are played as they lie. Money goes back only if there still is somebody to take it.
                if (guest.IsPlaying && !person.IsGone && !closed)
                {
                    if (guest.Poker != null) Act(person, guest, PokerMove.Fold, 0);
                    else FinishHands(person, guest);
                }
                guest.IsPlaying = false;
                EndVisit(person, guest);
            }
        }

        private void EndVisit(Person person, CasinoGuest guest)
        {
            Money result = guest.Tonight;
            string name = NameOfCasino(guest);
            guest.Place = "";
            guest.Firm = 0;
            if (!person.IsGone && guest.Rounds > 0) Tell(person.Actor, NoticeKind.Quiet, "You were at " + name + " and " + (result > Money.Zero ? "won " + result + "." : result < Money.Zero ? "lost " + -result + "." : "came out even."), NoticeTopic.Casino, result);
        }

        private string NameOfCasino(CasinoGuest guest) => guest.Firm > 0 ? Firms.Find(guest.Firm)?.Name ?? "your casino" : Settings.Casinos!.Find(guest.Place)!.Name;

        // ---- What guests can do ----------------------------------------------------------------------------

        private CommandCode ApplyToCasino(Person person, CasinoCommand command, out string message)
        {
            if (!HasCasinos) return Deny("There are no casinos in this world.", out message);
            if (command is VisitCasino visit) return Enter(person, visit, out message);
            CasinoGuest? guest = GuestOf(person.Actor);
            if (guest == null || !guest.IsThere) return Deny("Go to a casino first.", out message);
            if (guest.Firm > 0 && (OwnCasino(person, guest.Firm) is not Firm own || (!guest.IsPlaying && WhyNoPlay(own).Length > 0)) && !(command is LeaveCasino)) return Deny("Your casino cannot take bets now.", out message);
            if (command is PlayBlackjack play) return Play(person, guest, play.Move, out message);
            if (command is PlayHoldem poker) return Play(person, guest, poker.Move, poker.To, out message);
            if (guest.IsPlaying) return Deny("Finish your hand first.", out message);
            CommandCode code;
            switch (command)
            {
                case LeaveCasino _:
                    message = "You leave " + NameOfCasino(guest) + ".";
                    EndVisit(person, guest);
                    AnnounceNotices();
                    return CommandCode.Accepted;
                case DealBlackjack c: code = Deal(person, guest, c.Stake, out message); break;
                case SpinRoulette c: code = Spin(person, guest, c.Bets, out message); break;
                case DealHoldem c: code = SitDown(person, guest, c.Blind, out message); break;
                case PullSlots c: code = Pull(person, guest, c.Stake, out message); break;
                default: return Deny("This version of the game does not know that action.", out message);
            }
            return code;
        }

        private CommandCode Enter(Person person, VisitCasino command, out string message)
        {
            message = WhyNoVisit(person);
            if (message.Length > 0) return CommandCode.NotAvailable;
            string name;
            if (command.Firm > 0)
            {
                if (!(OwnCasino(person, command.Firm) is Firm firm)) return Deny("You do not own an open casino like that.", out message);
                message = WhyNoPlay(firm);
                if (message.Length > 0) return CommandCode.NotAvailable;
                name = firm.Name;
            }
            else
            {
                CasinoPlace? place = Settings.Casinos!.Find(command.Place);
                if (place == null) return Deny("There is no casino like that.", out message);
                if (NetWorthOf(person) < WorthFor(place)) return Deny(place.Name + " only lets in guests who own at least " + WorthFor(place) + ".", out message);
                name = place.Name;
            }
            CasinoGuest? guest = GuestOf(person.Actor);
            if (guest == null) _guests.Add(guest = new CasinoGuest { Actor = person.Actor });
            guest.Place = command.Firm > 0 ? "" : command.Place;
            guest.Firm = Math.Max(0, command.Firm);
            guest.LastPlayed = Today;
            guest.Rounds = 0;
            guest.Tonight = Money.Zero;
            guest.Visits++;
            Clear(guest, CasinoGame.None);
            message = "Welcome to " + name + ".";
            return CommandCode.Accepted;
        }

        /// <summary>Takes the cards, the bets and the last result off the table.</summary>
        private static void Clear(CasinoGuest guest, CasinoGame game)
        {
            guest.Game = game;
            guest.Staked = guest.Paid = Money.Zero;
            guest.Hands.Clear();
            guest.Dealer.Clear();
            guest.Bets.Clear();
            guest.Reels.Clear();
            guest.Turn = guest.Pocket = 0;
            if (game != CasinoGame.Holdem) guest.Poker = null;
        }

        private CommandCode Check(Person person, CasinoGuest guest, Money stake, Money highest, out string message)
        {
            Money lowest = BetsFor(guest).Lowest;
            if (stake < lowest || stake > highest || stake.Cents % 100 != 0) return Deny("Bets here are whole dollars from " + lowest + " to " + (!HasNoLimit(guest) ? highest + "." : highest.Cents / 100 < _ledger.Get(person.Cash).Balance.Cents / 100 ? highest + ". If you won with more, nobody could pay it out." : "all that is in your bank account, which is " + highest + "."), out message, CommandCode.OutOfRange);
            return CanPay(person, stake, out message);
        }

        private CommandCode CanPay(Person person, Money stake, out string message)
        {
            Money cash = _ledger.Get(person.Cash).Balance;
            message = "You have " + cash + " in your bank account.";
            return stake > cash ? CommandCode.NotEnoughMoney : CommandCode.Accepted;
        }

        /// <summary>The bet goes to the house. If it wins, the house pays it back with what was won.</summary>
        private void Take(Person person, CasinoGuest guest, Money stake)
        {
            if (guest.Firm > 0 && guest.Game != CasinoGame.Holdem) Firms.TakeBet(Firms.Find(guest.Firm)!, person.Cash, stake);
            else _ledger.Transfer(person.Cash, OutsideAccount, stake);
            guest.LastPlayed = Today;
            guest.Staked += stake;
            guest.Bet += stake;
            Count(person, guest, -stake);
        }

        private void Settle(Person person, CasinoGuest guest, Money paid)
        {
            guest.IsPlaying = false;
            guest.Paid = paid;
            if (paid > Money.Zero)
            {
                if (guest.Firm > 0 && guest.Game != CasinoGame.Holdem) Firms.PayWinner(Firms.Find(guest.Firm)!, person.Cash, paid, Today);
                else _ledger.Transfer(OutsideAccount, person.Cash, paid);
                Count(person, guest, paid);
            }
            guest.BestRound = Money.Max(guest.BestRound, paid - guest.Staked);
        }

        /// <summary>What was won in a year is income. Losses only count against winnings of the same year.</summary>
        private void Count(Person person, CasinoGuest guest, Money change)
        {
            guest.Tonight += change;
            guest.Ever += change;
            _taxes.FileOf(person.Actor).Year.Winnings += change;
        }

        private static string Result(CasinoGuest guest)
        {
            Money won = guest.Paid - guest.Staked;
            return won > Money.Zero ? "You win " + won + "." : won < Money.Zero ? "You lose " + -won + "." : "Your bet comes back.";
        }

        // ---- Blackjack -------------------------------------------------------------------------------------

        private int NextCard(CasinoGuest guest)
        {
            while (true)
            {
                int card = (int)_casinoRng!.NextBelow(52 * Blackjack.Decks);
                if (!guest.Dealer.Contains(card) && !guest.Hands.Exists(hand => hand.Cards.Contains(card))) return card;
            }
        }

        private CommandCode Deal(Person person, CasinoGuest guest, Money stake, out string message)
        {
            CommandCode code = Check(person, guest, stake, BetsFor(guest).Highest, out message);
            if (code != CommandCode.Accepted) return code;
            Clear(guest, CasinoGame.Blackjack);
            guest.Rounds++;
            Take(person, guest, stake);
            var hand = new BlackjackHand { Stake = stake };
            guest.Hands.Add(hand);
            for (int i = 0; i < 2; i++)
            {
                hand.Cards.Add(NextCard(guest));
                guest.Dealer.Add(NextCard(guest));
            }
            guest.IsPlaying = true;

            // The dealer looks at the second card first, so nobody doubles against a blackjack.
            if (Blackjack.IsNatural(hand.Cards) || Blackjack.IsNatural(guest.Dealer)) FinishHands(person, guest);
            message = guest.IsPlaying ? "You have " + Blackjack.Total(hand.Cards) + "." : HandsResult(guest);
            return CommandCode.Accepted;
        }

        private CommandCode Play(Person person, CasinoGuest guest, BlackjackMove move, out string message)
        {
            if (!guest.IsPlaying || guest.Game != CasinoGame.Blackjack) return Deny("Bet on a new hand first.", out message);
            BlackjackHand hand = guest.Hands[guest.Turn];
            switch (move)
            {
                case BlackjackMove.Hit:
                    hand.Cards.Add(NextCard(guest));
                    hand.IsDone = Blackjack.Total(hand.Cards) >= 21;
                    break;
                case BlackjackMove.Stand:
                    hand.IsDone = true;
                    break;
                case BlackjackMove.Double:
                    if (!CanDouble(guest)) return Deny("You can only double with your first two cards.", out message);
                    if (CanPay(person, hand.Stake, out message) != CommandCode.Accepted) return CommandCode.NotEnoughMoney;
                    Take(person, guest, hand.Stake);
                    hand.Stake += hand.Stake;
                    hand.Cards.Add(NextCard(guest));
                    hand.IsDone = true;
                    break;
                case BlackjackMove.Split:
                    if (!CanSplit(guest)) return Deny("You can only split a pair, and only once.", out message);
                    if (CanPay(person, hand.Stake, out message) != CommandCode.Accepted) return CommandCode.NotEnoughMoney;
                    Take(person, guest, hand.Stake);
                    var second = new BlackjackHand { Stake = hand.Stake };
                    second.Cards.Add(hand.Cards[1]);
                    hand.Cards.RemoveAt(1);
                    guest.Hands.Add(second);
                    foreach (BlackjackHand half in guest.Hands)
                    {
                        half.Cards.Add(NextCard(guest));

                        // Split aces get one card each.
                        half.IsDone = Blackjack.RankOf(half.Cards[0]) == 0 || Blackjack.Total(half.Cards) == 21;
                    }
                    break;
                default: return Deny("Choose what to do with your hand.", out message);
            }
            while (guest.Turn < guest.Hands.Count && guest.Hands[guest.Turn].IsDone) guest.Turn++;
            if (guest.Turn == guest.Hands.Count)
            {
                FinishHands(person, guest);
                message = HandsResult(guest);
            }
            else message = "You have " + Blackjack.Total(guest.Hands[guest.Turn].Cards) + (guest.Hands.Count > 1 ? " in your " + (guest.Turn == 0 ? "first" : "second") + " hand." : ".");
            return CommandCode.Accepted;
        }

        /// <summary>The dealer turns the second card over, draws up to 17, and every hand is paid.</summary>
        private void FinishHands(Person person, CasinoGuest guest)
        {
            bool natural = guest.Hands.Count == 1 && Blackjack.IsNatural(guest.Hands[0].Cards), dealerNatural = Blackjack.IsNatural(guest.Dealer);
            if (!natural && guest.Hands.Exists(hand => Blackjack.Total(hand.Cards) <= 21)) while (Blackjack.Total(guest.Dealer) < 17) guest.Dealer.Add(NextCard(guest));
            int dealer = Blackjack.Total(guest.Dealer);
            Money all = Money.Zero;
            foreach (BlackjackHand hand in guest.Hands)
            {
                int own = Blackjack.Total(hand.Cards);
                hand.IsDone = true;
                hand.Paid = own > 21 ? Money.Zero
                    : natural ? hand.Stake + (dealerNatural ? Money.Zero : hand.Stake * NaturalPays)
                    : dealerNatural ? Money.Zero
                    : dealer > 21 || own > dealer ? hand.Stake + hand.Stake
                    : own == dealer ? hand.Stake : Money.Zero;
                all += hand.Paid;
            }
            guest.Turn = 0;
            Settle(person, guest, all);
        }

        private static string HandsResult(CasinoGuest guest)
        {
            int dealer = Blackjack.Total(guest.Dealer);
            string what = guest.Hands.Count == 1 && Blackjack.IsNatural(guest.Hands[0].Cards) ? "Blackjack. "
                : guest.Hands.TrueForAll(hand => Blackjack.Total(hand.Cards) > 21) ? "Over 21. "
                : Blackjack.IsNatural(guest.Dealer) ? "The dealer has a blackjack. "
                : dealer > 21 ? "The dealer is over 21. " : "The dealer has " + dealer + ". ";
            return what + Result(guest);
        }

        // ---- Poker -----------------------------------------------------------------------------------------

        /// <summary>The tables of a casino by their big blind, each ten times as high as the one before.</summary>
        public List<Money> BlindsFor(CasinoGuest guest)
        {
            var all = new List<Money>();
            if (Settings.Casinos!.Regulars.Count < Poker.Seats) return all;
            (Money lowest, Money highest) = BetsFor(guest);

            // Without a limit there is a table for every purse: the highest is one that the guest can still sit down at.
            if (HasNoLimit(guest)) highest = Money.FromCents(highest.Cents / 20);
            for (Money blind = lowest; all.Count == 0 || blind * Fix.FromInt(10) <= highest; blind *= Fix.FromInt(10)) all.Add(blind);
            return all;
        }

        /// <summary>What somebody needs in the bank to sit down.</summary>
        public static Money LeastForTable(Money blind) => blind * Fix.FromInt(20);

        private CommandCode SitDown(Person person, CasinoGuest guest, Money blind, out string message)
        {
            if (!BlindsFor(guest).Contains(blind)) return Deny("There is no table with that blind here.", out message, CommandCode.OutOfRange);
            CommandCode code = CanPay(person, LeastForTable(blind), out message);
            if (code != CommandCode.Accepted) return Deny("You need at least " + LeastForTable(blind) + " in your bank account for this table.", out message, code);
            long dollars = blind.Cents / 100;
            Clear(guest, CasinoGame.Holdem);
            List<PokerRegular> regulars = Settings.Casinos!.Regulars;
            if (guest.Poker == null || guest.Poker.Blind != dollars) (guest.Poker = new PokerTable()).Open(dollars, regulars.Count, _casinoRng!);
            PokerTable table = guest.Poker;
            guest.Rounds++;

            // A stack below the full one is filled up before every hand. What was won stays on the table.
            table.Deal(Math.Min(_ledger.Get(person.Cash).Balance.Cents / 100, Math.Max(table.Guest.Stack, PokerTable.FullStack * dollars)), regulars, _casinoRng!);
            AfterPoker(person, guest, 0);
            message = guest.IsPlaying ? "It is your turn." : PokerResult(guest);
            return CommandCode.Accepted;
        }

        private CommandCode Play(Person person, CasinoGuest guest, PokerMove move, Money to, out string message)
        {
            if (!guest.IsPlaying || !(guest.Poker is PokerTable table)) return Deny("Take a seat at a poker table first.", out message);

            // Bills may have been paid since the cards came. Nobody bets what is no longer there.
            long there = _ledger.Get(person.Cash).Balance.Cents / 100;
            if (move != PokerMove.Fold && there < table.Guest.Stack) table.Guest.Stack = Math.Max(0, there);
            switch (move)
            {
                case PokerMove.Fold:
                    if (table.ToCall(0) == 0 && table.High == table.Guest.Bet) return Deny("You can check for free, so there is no reason to fold.", out message);
                    break;
                case PokerMove.Call: break;
                case PokerMove.Raise:
                    if (!table.CanRaise(0)) return Deny("You cannot raise now.", out message);
                    (long least, long most) = table.RaiseOf(0);
                    if (to.Cents % 100 != 0 || to.Cents / 100 < least || to.Cents / 100 > most) return Deny("Bet whole dollars from " + Money.FromUnits(least) + " to " + Money.FromUnits(most) + ".", out message, CommandCode.OutOfRange);
                    break;
                default: return Deny("Choose what to do with your hand.", out message);
            }
            Act(person, guest, move, to.Cents / 100);
            message = guest.IsPlaying ? "It is your turn." : PokerResult(guest);
            return CommandCode.Accepted;
        }

        private void Act(Person person, CasinoGuest guest, PokerMove move, long to)
        {
            PokerTable table = guest.Poker!;
            long before = table.Guest.In;
            table.Steps.Clear();
            table.Act(0, move, to);
            table.GoOn(Settings.Casinos!.Regulars, _casinoRng!);
            AfterPoker(person, guest, before);
        }

        /// <summary>The bets of the guest leave the bank at once. What they win comes back when the hand is over.</summary>
        private void AfterPoker(Person person, CasinoGuest guest, long before)
        {
            PokerTable table = guest.Poker!;
            guest.IsPlaying = !table.IsOver;
            if (table.Guest.In > before) Take(person, guest, Money.FromUnits(table.Guest.In - before));
            if (!table.IsOver) return;
            Settle(person, guest, Money.FromUnits(table.Guest.Won));
            if (guest.Firm > 0 && table.Taken > 0) Firms.TakeRake(Firms.Find(guest.Firm)!, Money.FromUnits(table.Taken));
        }

        private static string PokerResult(CasinoGuest guest) => (guest.Poker!.Guest.Folded ? "You folded. " : guest.Poker.IsShown ? "" : "Everybody else folded. ") + Result(guest);

        // ---- Roulette and slot machines --------------------------------------------------------------------

        private CommandCode Spin(Person person, CasinoGuest guest, List<RouletteBet> bets, out string message)
        {
            if (bets.Count == 0 || bets.Count > SpinRoulette.MostBets) return Deny("Put from 1 to " + SpinRoulette.MostBets + " bets on the table.", out message);
            (Money lowest, Money highest) = BetsFor(guest);
            Money all = Money.Zero;
            foreach (RouletteBet bet in bets)
            {
                if (!Roulette.Exists(bet.Spot, bet.Which)) return Deny("There is no such place on the table.", out message);

                // Each one is checked before they are added up, so no sum can be too large.
                if (bet.Stake < lowest || bet.Stake > highest || bet.Stake.Cents % 100 != 0) return Check(person, guest, bet.Stake, highest, out message);
                all += bet.Stake;
            }
            CommandCode code = Check(person, guest, all, highest, out message);
            if (code != CommandCode.Accepted) return code;
            Clear(guest, CasinoGame.Roulette);
            guest.Rounds++;
            Take(person, guest, all);
            guest.Bets.AddRange(bets);
            guest.Pocket = (int)_casinoRng!.NextBelow(Roulette.Pockets);
            Money paid = Money.Zero;
            foreach (RouletteBet bet in bets) if (Roulette.Covers(bet.Spot, bet.Which, guest.Pocket)) paid += bet.Stake * Fix.FromInt(1 + Roulette.Pays(bet.Spot));
            Settle(person, guest, paid);
            message = "The ball lands on " + (guest.Pocket == Roulette.DoubleZero ? "00" : guest.Pocket.ToString(System.Globalization.CultureInfo.InvariantCulture)) + ". " + Result(guest);
            return CommandCode.Accepted;
        }

        private CommandCode Pull(Person person, CasinoGuest guest, Money stake, out string message)
        {
            CommandCode code = Check(person, guest, stake, HighestPull(guest), out message);
            if (code != CommandCode.Accepted) return code;
            Clear(guest, CasinoGame.Slots);
            guest.Rounds++;
            Take(person, guest, stake);
            List<SlotSymbol> symbols = Settings.Casinos!.Symbols;
            int stops = Settings.Casinos.Stops;
            for (int reel = 0; reel < 3; reel++)
            {
                long at = _casinoRng!.NextBelow(stops);
                int symbol = 0;
                while (at >= symbols[symbol].Stops) at -= symbols[symbol++].Stops;
                guest.Reels.Add(symbol);
            }
            int times = 0;
            for (int i = 0; i < symbols.Count; i++)
            {
                int count = guest.Reels.FindAll(symbol => symbol == i).Count;
                times += count == 3 ? symbols[i].Pays : count == 2 ? symbols[i].Pair : 0;
            }
            Settle(person, guest, stake * Fix.FromInt(times));
            message = Result(guest);
            return CommandCode.Accepted;
        }
    }
}
