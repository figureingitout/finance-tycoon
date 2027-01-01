using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Casinos: where to play, the three games, and the table limits of a casino the player owns. Every page says what the house keeps.</summary>
    internal sealed class CasinoScreens
    {
        private static readonly int[] Steps = { 1, 5, 25, 100, 1_000 };

        private readonly ScreenKit _kit;

        /// <summary>The bet as typed, and the casino it was typed in.</summary>
        private string _stake = "", _at = "";

        /// <summary>Places on the roulette table that the next bet goes on.</summary>
        private readonly List<(RouletteSpot Spot, int Which)> _spots = new List<(RouletteSpot, int)>();

        public CasinoScreens(ScreenKit kit) { _kit = kit; }

        /// <summary>The movement at the table the player sits at.</summary>
        public CasinoShow Show { get; } = new CasinoShow();

        internal static string PhotoOf(string id) => "photo/casino-" + id;

        /// <summary>One line for the profile.</summary>
        public static string Summary(CasinosView casinos) =>
            casinos.Here != null ? "You are at " + casinos.Here.Name : casinos.Visits == 0 ? "Play at the tables, or own the house" : "So far you " + Result(casinos.Ever);

        public static string LimitsWords(TableLimits limits) => limits == TableLimits.NoLimit ? "No limit" : limits + " limits";

        private static string Result(Money won) => won > Money.Zero ? "won " + Words.Money(won) : won < Money.Zero ? "lost " + Words.Money(-won) : "came out even";
        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
        private static string Signed(Money amount) => (amount > Money.Zero ? "+" : "") + Words.Money(amount);

        /// <summary>Such as "5.3 cents of every dollar".</summary>
        private static string Keeps(Fix edge) => Words.Percent(edge, "0.#").TrimEnd('%') + (edge == Fix.Ratio(1, 100) ? " cent" : " cents") + " of every dollar";

        // ---- Where to play ----------------------------------------------------------------------------------

        public async Task AddCasinosAsync(Page page)
        {
            page.Title = "Casinos";
            CasinosView all = await _kit.Game.GetCasinosAsync();
            if (!all.Exist)
            {
                page.Text("none", "There are no casinos in this world.");
                return;
            }
            page.Subtitle = Words.Money(all.Cash) + " in the bank";
            if (all.Here != null)
            {
                var card = page.Add("here", new CardItem { Kind = CardKind.Step, Title = "You are at " + all.Here.Name, Detail = all.Rounds == 0 ? "You have not played yet." : "So far you " + Result(all.Tonight) + " in this visit." });
                card.Actions.Add(_kit.Go("Go on", "Go back to the tables at " + all.Here.Name, "casino:" + all.Here.Id, ButtonStyle.Main));
            }
            if (all.Bet > Money.Zero) page.Add("sums", new FiguresItem().Add("Won or lost so far", Signed(all.Ever), null, Words.ToneOf(all.Ever)).Add("Bet so far", Words.Money(all.Bet)).Add("Best round", Words.Money(all.BestRound)).Add("Visits", Words.Number(all.Visits)));
            page.Heading("Play");
            foreach (CasinoView place in all.Places)
            {
                page.Add("casino " + place.Id, new ListingItem
                {
                    Photo = PhotoOf(place.Picture), IsTall = true, Tag = place.Firm > 0 ? "Yours" : "", Price = place.Name, Facts = place.Kind + "\nBets from " + Words.Money(place.Lowest) + " to " + Words.Money(place.Highest),
                    Place = place.Worth > Money.Zero ? "For guests who own at least " + Words.Money(place.Worth) : place.About, Tap = _kit.Go("Open", "Open " + place.Name, "casino:" + place.Id),
                });
            }
            page.Text("odds", "The house always has the better odds. The longer you play, the more certain it is that you lose. No real money is used or won.");
            if (all.Kinds.Count == 0) return;
            page.Heading("Be the house");
            page.Text("house", "A casino is a business. On any night guests can win, but over a year the house does.");
            foreach (FirmKind kind in all.Kinds)
            {
                page.Add("kind " + kind.Id, new ListingItem
                {
                    Photo = PhotoOf(kind.Id), IsTall = true, Price = kind.Name, Facts = "Costs about " + Words.Money(kind.SiteCost) + " to build", Place = kind.About,
                    Tap = _kit.Go("Open", "Build a " + kind.Name.ToLowerInvariant(), "founding:" + kind.Id),
                });
            }
        }

        // ---- One of them ------------------------------------------------------------------------------------

        public async Task AddCasinoAsync(Page page, string about)
        {
            CasinosView all = await _kit.Game.GetCasinosAsync();
            CasinoView? place = all.Find(about);
            if (place == null)
            {
                page.Title = "Not found";
                page.Text("gone", "There is no open casino here.");
                return;
            }
            page.Title = place.Name;
            page.Subtitle = place.Kind;
            bool here = all.Here == place;
            if (here)
            {
                page.Add("tonight", new HeroItem { Label = "In your bank account", Value = Words.Money(all.Cash), Amount = all.Cash, Change = all.Rounds == 0 ? "" : Signed(all.Tonight) + " in this visit", ChangeTone = Words.ToneOf(all.Tonight), Note = all.IsPlaying ? "A hand of blackjack is waiting for you" : "" });
                page.Heading("Games");
                Game(page, "blackjack", "Blackjack", "Get closer to 21 than the dealer. Played well, it costs you about " + Keeps(all.BlackjackEdge) + ".");
                Game(page, "roulette", "Roulette", "Red, black or a number. It costs you about " + Keeps(all.RouletteEdge) + ".");
                Game(page, "slots", "Slot machines", "Three reels and big prizes. They cost you about " + Keeps(all.SlotEdge) + ".");
                if (!all.IsPlaying) page.Footer.Add(new PageButton("Leave", "Leave " + place.Name, async () =>
                {
                    CommandResult result = await _kit.SubmitAsync(new LeaveCasino());
                    if (result.Accepted) _kit.Nav.Go("casinos");
                    return result.Message;
                }));
                return;
            }
            page.Add("photo", new PhotoItem { Name = PhotoOf(place.Picture), Shows = "A picture of " + place.Name });
            page.Text("about", place.About, Tone.Normal);
            page.Add("bets", new FiguresItem().Add("Lowest bet", Words.Money(place.Lowest)).Add("Highest bet", Words.Money(place.Highest)));
            page.Heading("What the house keeps");
            page.Row("blackjack", "Blackjack", "If you make no mistakes", Words.Percent(all.BlackjackEdge, "0.0"));
            page.Row("roulette", "Roulette", "Whatever you bet on", Words.Percent(all.RouletteEdge, "0.0"));
            page.Row("slots", "Slot machines", "On average, over a very long time", Words.Percent(all.SlotEdge, "0.0"));
            page.Text("tax", "What you win in a year counts as income, less what you lost in the same year. A loss does not lower your other tax.");
            if (place.WhyNot.Length > 0)
            {
                page.Text("why not", place.WhyNot, Tone.Warning);
                return;
            }
            page.Footer.Add(_kit.Act("Go in", "Go into " + place.Name, new VisitCasino(place.Firm > 0 ? "" : place.Id, place.Firm), ButtonStyle.Main));
        }

        private void Game(Page page, string screen, string title, string detail) => page.Add(screen, new RowItem { Title = title, Detail = detail, Tap = _kit.Go("Play", "Play " + title, screen) });

        /// <summary>The table the player sits at, or null after saying that there is none.</summary>
        private async Task<CasinosView?> SitDownAsync(Page page, string title, bool isCards)
        {
            CasinosView all = await _kit.Game.GetCasinosAsync();
            page.Title = title;
            if (all.Here == null || (all.IsPlaying && !isCards))
            {
                page.Text("away", all.Here == null ? "You are not at a casino. Go into one first." : "Finish your hand of blackjack first.", Tone.Normal);
                page.Footer.Add(all.Here == null ? _kit.Go("Casinos", "Open the list of casinos", "casinos", ButtonStyle.Main) : _kit.Go("Blackjack", "Go to the blackjack table", "blackjack", ButtonStyle.Main));
                return null;
            }
            page.Subtitle = all.Here.Name + ". " + Words.Money(all.Cash - Show.Hidden) + " in the bank";
            if (_at != all.Here.Id)
            {
                _at = all.Here.Id;
                _stake = "";
                _spots.Clear();
            }
            return all;
        }

        /// <summary>The table with everything on it. While it moves, a touch on it goes to the end.</summary>
        private void AddTable(Page page, string key, float height, Func<float, float, float, Drawing> draw) =>
            page.Add(key, new ChartItem { Height = height, Draw = draw, Lives = Show.IsRunning, Skips = Show.IsRunning ? Skip() : null });

        private PageButton Skip() => PageButton.Do("Skip", "Skip the movement and see how it ends", () => { Show.Skip(); return ""; });

        /// <summary>A button that plays a round, or goes on with one.</summary>
        private PageButton Play(string label, string spoken, Command command, CasinosView before, ButtonStyle style = ButtonStyle.Second) => new PageButton(label, spoken, async () =>
        {
            CommandResult result = await _kit.SubmitAsync(command);
            if (!result.Accepted) return result.Message;
            Show.Start(before, await _kit.Game.GetCasinosAsync());

            // The words would say how it ends before that can be seen.
            return Show.IsRunning ? "" : result.Message;
        }, style);

        private void AddRound(Page page, CasinosView all, CasinoGame game)
        {
            bool mine = all.Game == game, goesOn = all.IsPlaying || Show.IsRunning;
            string last = !mine ? "None yet" : goesOn ? "Going on" : Signed(all.Won);
            Money visit = Show.IsRunning ? Show.Before.Tonight : all.Tonight;
            page.Add("round", new FiguresItem().Add(goesOn ? "Your bet" : "Last bet", mine ? Words.Money(all.Staked) : "None yet").Add("This round", last, null, mine && !goesOn ? Words.ToneOf(all.Won) : Tone.Normal).Add("This visit", Signed(visit), null, Words.ToneOf(visit)));
        }

        /// <summary>Chips from the lowest bet to the highest, and a box for anything between. Returns the bet, or nothing if it is not one.</summary>
        private Money? AddStake(Page page, CasinosView all, string title, Money highest)
        {
            Money lowest = all.Here!.Lowest;
            if (_stake.Length == 0) _stake = Words.Typed(lowest);
            bool good = Words.TryMoney(_stake, out Money stake) && stake.Cents % 100 == 0 && stake >= lowest && stake <= highest;
            var chips = page.Add("chips", new ChipsItem { Title = title });
            var amounts = new List<Money>();
            foreach (int step in Steps) if (lowest * Fix.FromInt(step) < highest) amounts.Add(lowest * Fix.FromInt(step));
            amounts.Add(highest);
            foreach (Money amount in amounts)
            {
                string words = Words.Money(amount);
                chips.Choices.Add(PageButton.Do(words, "Bet " + words, () => { _stake = Words.Typed(amount); return ""; }));
                chips.Choices[chips.Choices.Count - 1].Selected = good && stake == amount;
            }
            page.Add("stake", new FieldItem { Label = "Your bet", Value = _stake, Hint = Words.Typed(lowest), Numeric = true, MostLetters = 15, Typed = text => _stake = text, Refreshes = true });
            if (good) return stake;
            page.Text("bad bet", "Bets here are whole dollars from " + Words.Money(lowest) + " to " + Words.Money(highest) + ".", Tone.Warning);
            return null;
        }

        // ---- The games --------------------------------------------------------------------------------------

        public async Task AddBlackjackAsync(Page page)
        {
            CasinosView? all = await SitDownAsync(page, "Blackjack", true);
            if (all == null) return;
            CasinosView shown = all.Game == CasinoGame.Blackjack ? all : new CasinosView();
            AddTable(page, "table", 340, (width, height, text) => CasinoDrawings.Table(shown, Show, width, height, text));
            AddRound(page, all, CasinoGame.Blackjack);
            if (Show.IsRunning)
            {
                page.Footer.Add(Skip());
                return;
            }
            if (all.IsPlaying)
            {
                Money more = all.Hands.Find(hand => hand.OnTurn)!.Stake;
                if (all.CanDouble || all.CanSplit)
                {
                    ButtonsItem extra = page.Actions("extra");
                    if (all.CanDouble) extra.All.Add(Play("Double", "Double your bet for " + Words.Money(more) + " more and take exactly one card", new PlayBlackjack(BlackjackMove.Double), all));
                    if (all.CanSplit) extra.All.Add(Play("Split", "Make two hands of your pair for " + Words.Money(more) + " more", new PlayBlackjack(BlackjackMove.Split), all));
                    page.Text("extra costs", (all.CanDouble && all.CanSplit ? "Either costs " : "This costs ") + Words.Money(more) + " more.");
                }
                page.Footer.Add(Play("Hit", "Take another card", new PlayBlackjack(BlackjackMove.Hit), all, ButtonStyle.Main));
                page.Footer.Add(Play("Stand", "Take no more cards", new PlayBlackjack(BlackjackMove.Stand), all));
                return;
            }
            Money? stake = AddStake(page, all, "Bet on the next hand", all.Here!.Highest);
            page.Heading("The rules");
            page.Text("rules", "Get closer to 21 than the dealer without going over. Picture cards count 10, and an ace counts 1 or 11. The dealer takes cards up to 16 and stands on 17.\nAn ace with a 10 is a blackjack and pays 3 to 2. With two cards you can double your bet for one more card, or split a pair once.\nSix decks are shuffled before every hand. Without mistakes you lose about " + Keeps(all.BlackjackEdge) + " on average, and more if you guess.");
            if (stake is Money bet) page.Footer.Add(Play("Deal for " + Words.Money(bet), "Bet " + Words.Money(bet) + " on a new hand", new DealBlackjack(bet), all, ButtonStyle.Main));
        }

        public async Task AddRouletteAsync(Page page)
        {
            CasinosView? all = await SitDownAsync(page, "Roulette", false);
            if (all == null) return;
            AddTable(page, "wheel", 320, (width, height, text) => CasinoDrawings.Wheel(all, Show, width, height, text));
            AddRound(page, all, CasinoGame.Roulette);
            Money? stake = AddStake(page, all, "Bet on each place you pick", all.Here!.Highest);
            ChipsItem half = page.Add("half", new ChipsItem { Title = "Pays 1 to 1" }), third = page.Add("third", new ChipsItem { Title = "Pays 2 to 1" }), number = page.Add("number", new ChipsItem { Title = "One number, pays 35 to 1" });
            for (RouletteSpot spot = RouletteSpot.Red; spot <= RouletteSpot.High; spot++) Spot(half, spot, 0);
            foreach (RouletteSpot spot in new[] { RouletteSpot.Dozen, RouletteSpot.Column }) for (int which = 1; which <= 3; which++) Spot(third, spot, which);
            Spot(number, RouletteSpot.Number, 0);
            Spot(number, RouletteSpot.Number, Roulette.DoubleZero);
            for (int which = 1; which <= 36; which++) Spot(number, RouletteSpot.Number, which);
            page.Text("rules", "The wheel has 18 red numbers, 18 black ones, and two green zeros. The zeros are why the house wins: whatever you bet on, you lose about " + Keeps(all.RouletteEdge) + " on average.");
            if (Show.IsRunning) page.Footer.Add(Skip());
            else if (_spots.Count == 0) page.Text("pick", "Pick where to put your bet.", Tone.Normal);
            else if (stake is Money bet)
            {
                Money total = bet * Fix.FromInt(_spots.Count);
                if (total > all.Here.Highest) page.Text("too much", "All bets together can be at most " + Words.Money(all.Here.Highest) + ". Yours come to " + Words.Money(total) + ".", Tone.Warning);
                else page.Footer.Add(Play("Spin for " + Words.Money(total), "Bet " + Words.Money(total) + " and spin the wheel", new SpinRoulette(_spots.ConvertAll(spot => new RouletteBet(spot.Spot, spot.Which, bet)).ToArray()), all, ButtonStyle.Main));
            }
        }

        private static string NameOf(RouletteSpot spot, int which)
        {
            switch (spot)
            {
                case RouletteSpot.Number: return CasinoDrawings.NameOf(which, false);
                case RouletteSpot.Low: return "1 to 18";
                case RouletteSpot.High: return "19 to 36";
                case RouletteSpot.Dozen: return Text(which * 12 - 11) + " to " + Text(which * 12);
                case RouletteSpot.Column: return "Column " + Text(which);
                default: return spot.ToString();
            }
        }

        private void Spot(ChipsItem chips, RouletteSpot spot, int which)
        {
            string name = NameOf(spot, which);
            bool picked = _spots.Contains((spot, which));
            chips.Choices.Add(PageButton.Do(name, (picked ? "Take your bet off " : "Bet on ") + name, () =>
            {
                if (_spots.Remove((spot, which))) return "";
                if (_spots.Count == SpinRoulette.MostBets) return "You can bet on " + SpinRoulette.MostBets + " places at once.";
                _spots.Add((spot, which));
                return "";
            }));
            chips.Choices[chips.Choices.Count - 1].Selected = picked;
        }

        public async Task AddSlotsAsync(Page page)
        {
            CasinosView? all = await SitDownAsync(page, "Slot machines", false);
            if (all == null) return;
            AddTable(page, "reels", 190, (width, height, text) => CasinoDrawings.Reels(all, Show, width, height, text));
            AddRound(page, all, CasinoGame.Slots);
            Money? stake = AddStake(page, all, "Bet on the next pull", all.HighestPull);
            page.Heading("What it pays");
            foreach (SlotSymbol symbol in all.Symbols)
                if (symbol.Pays > 0) page.Row("pays " + symbol.Id, "Three times " + char.ToLowerInvariant(symbol.Name[0]) + symbol.Name.Substring(1), symbol.Pair > 0 ? "Two of them pay " + symbol.Pair + " times your bet" : "", Text(symbol.Pays) + " times your bet");
            page.Text("rules", "Most pulls pay nothing, and a few pay a lot. On average you lose about " + Keeps(all.SlotEdge) + ".");
            if (Show.IsRunning) page.Footer.Add(Skip());
            else if (stake is Money bet) page.Footer.Add(Play("Pull for " + Words.Money(bet), "Bet " + Words.Money(bet) + " and pull the lever", new PullSlots(bet), all, ButtonStyle.Main));
        }

        // ---- For owners -------------------------------------------------------------------------------------

        public async Task AddTablesAsync(Page page, string about)
        {
            FirmView? firm = int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? await _kit.Game.GetFirmAsync(number) : null;
            if (firm == null || !firm.IsCasino || !firm.Quote.Mine)
            {
                page.Title = "Not found";
                page.Text("gone", "This casino is not yours.");
                return;
            }
            page.Title = "Table limits";
            page.Subtitle = firm.Quote.Name;
            page.Text("about", "How high guests may bet. High bets bring richer guests, who cost you free rooms and dinners. They also bring nights when one of them walks out with your week's profit, so keep enough money in the bank.", Tone.Normal);
            page.Add("luck", new FiguresItem().Add("Guests lose in a usual year", Words.Money(firm.TablesWin)).Add("Luck this quarter", Signed(firm.Luck), null, Words.ToneOf(firm.Luck)).Add("Luck in the last year", Signed(firm.PastLuck), null, Words.ToneOf(firm.PastLuck)));
            page.Heading("Choose");
            foreach (TableLimits limits in new[] { TableLimits.Low, TableLimits.Usual, TableLimits.High, TableLimits.NoLimit })
            {
                // One year in twenty is worse than 1.65 times the usual swing. A year has 365 nights, whose luck evens out by the root of that.
                Money gain = firm.TablesWin * FirmEngine.GainOf(limits), bad = firm.TablesWin * (FirmEngine.SwingOf(limits) * Fix.Ratio(165, 1_910));
                string brings = limits == TableLimits.Usual ? "What most casinos do." : (gain < Money.Zero ? "Costs about " : "Brings about ") + Words.Money(Words.Size(gain)) + " a year against the usual.";
                page.Add("limits " + limits, new RowItem
                {
                    Title = LimitsWords(limits), Detail = brings + " In one year out of twenty, bad luck takes " + Words.Money(bad) + " or more.", Chosen = firm.Limits == limits, Value = firm.Limits == limits ? "Now" : "",
                    Tap = firm.Limits == limits ? null : _kit.Act("Choose", "Choose " + LimitsWords(limits), new SetTableLimits(firm.Quote.Number, limits)),
                });
            }
            page.Text("worth", "Luck does not change what a buyer pays for the casino. They look at what it earns without it.");
        }
    }
}
