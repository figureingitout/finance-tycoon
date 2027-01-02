using System;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>What a coin's page says about it, and the sheet for the player's own wallet.</summary>
    internal sealed class CoinScreens
    {
        /// <summary>Makers who still hold this much can empty a small coin at any moment.</summary>
        private static readonly Fix ManyKept = Fix.Ratio(20, 100);

        private readonly ScreenKit _kit;
        private string _about = "", _amount = "";
        private CoinMove _move;

        public CoinScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _about = _amount = "";

        public void Add(Page page, CompanyView company, CoinView coin)
        {
            QuoteView quote = company.Quote;
            if (coin.IsDead)
            {
                page.Text("dead", "Nobody trades this coin any more. What is left of it is worth nothing.", Tone.Warning);
                return;
            }
            if (coin.IsDown) page.Add("down", new CardItem { Kind = CardKind.Alert, Title = "The network stands still", Detail = "Nothing can be sent until it runs again, usually within a day or two. It still trades at brokers." });
            if (coin.IsSmall) AddSmall(page, quote, coin);
            AddWallet(page, quote, coin);

            page.Heading("Key figures");
            var figures = page.Add("figures", new FiguresItem()
                .Add("All coins together", Words.Short(quote.Worth), _kit.Term("coin_worth")).Add("A usual day", Words.Move(coin.Swing) + " up or down", _kit.Term("crypto"))
                .Add("Traded today", Words.Short(coin.TradedToday), _kit.Term("volume")).Add("On a usual day", Words.Short(coin.TradedUsually), _kit.Term("volume"))
                .Add("Lowest this year", Words.Price(company.YearLow, quote), _kit.Term("year_range")).Add("Highest this year", Words.Price(company.YearHigh, quote), _kit.Term("year_range"))
                .Add("New coins", coin.NewCoins < Fix.Ratio(1, 1000) ? "Almost none" : Words.Percent(coin.NewCoins) + " more a year", _kit.Term("new_coins")));
            if (coin.Halves.DayNumber > 0) figures.Add("Half as many from", coin.Halves.Words, _kit.Term("new_coins"));
            if (coin.Reward > Fix.Zero) figures.Add("Pays when locked", Words.Percent(coin.Reward) + " a year", _kit.Term("locking"));
            page.Add("book", new RowItem { Title = "Buyers and sellers", Detail = "Orders waiting for a price", Tap = _kit.Sheet("Open", "Show waiting orders of other traders", "book:" + quote.Id) });
        }

        private void AddSmall(Page page, QuoteView quote, CoinView coin)
        {
            bool many = coin.Kept >= ManyKept;
            var card = page.Add("small", new CardItem
            {
                Kind = CardKind.Alert, Title = many ? "Its makers hold " + Words.Percent(coin.Kept, "0") + " of it" : "A small coin",
                Detail = many ? "They can sell all of that in minutes, and then the price is gone. Nobody knows if they will." : "Its makers hold only " + Words.Percent(coin.Kept, "0") + ". Even so, most small coins fade away once people lose interest.",
            });
            card.Actions.Add(_kit.Term("small_coins"));
            page.Row("age", "Started " + (coin.DaysOld <= 0 ? "today" : Words.Count(coin.DaysOld, "day") + " ago"), coin.Born.Words, "");
        }

        private void AddWallet(Page page, QuoteView quote, CoinView coin)
        {
            if (coin.AtBroker <= 0 && coin.InWallet <= 0) return;
            page.Heading("Where they are", _kit.Term("wallet"));
            if (coin.AtBroker > 0) page.Row("at-broker", "At your broker", "Ready to sell. Thieves could get at them.", Words.Amount(coin.AtBroker, quote));
            if (coin.Free > 0) page.Row("in-wallet", "In your own wallet", "Safe from thieves. To sell them, send them back first.", Words.Amount(coin.Free, quote));
            if (coin.Locked > 0) page.Row("locked", "Locked up", "They earn " + Words.Percent(coin.Reward) + " a year. " + Words.Money(coin.Earned) + " so far.", Words.Amount(coin.Locked, quote));
            if (coin.Leaving > 0) page.Row("leaving", "Being unlocked", "Free on " + coin.LeavesOn.Words, Words.Amount(coin.Leaving, quote));
            if (coin.Returning > 0) page.Row("returning", "On the way to your broker", "There within the hour", Words.Amount(coin.Returning, quote));
            page.Actions("wallet", _kit.Sheet("Move them", "Move " + quote.Name + " between your broker and your own wallet", "wallet:" + quote.Id));
        }

        public async Task AddWalletAsync(Page page, string id)
        {
            CompanyView company = (await _kit.Game.GetCompanyAsync(id))!;
            QuoteView quote = company.Quote;
            CoinView coin = company.Coin!;
            if (_about != id)
            {
                _about = id;
                _amount = "";
                _move = coin.AtBroker > 0 ? CoinMove.ToWallet : coin.Free > 0 ? CoinMove.ToBroker : coin.Locked > 0 ? CoinMove.Unlock : CoinMove.ToWallet;
            }
            page.Title = "Your " + quote.Name;
            page.Subtitle = Words.Coins(coin.AtBroker, quote.Power) + " at the broker, " + Words.Coins(coin.InWallet, quote.Power) + " in your wallet";
            var moves = page.Add("moves", new ChipsItem());
            void Offer(string label, string spoken, CoinMove move)
            {
                PageButton chip = PageButton.Do(label, spoken, () =>
                {
                    if (_move != move) _amount = "";
                    _move = move;
                    return "";
                });
                chip.Selected = _move == move;
                moves.Choices.Add(chip);
            }
            Offer("To my wallet", "Move coins to your own wallet", CoinMove.ToWallet);
            Offer("To my broker", "Send coins back to your broker", CoinMove.ToBroker);
            if (coin.Reward > Fix.Zero)
            {
                Offer("Lock up", "Lock coins up to earn more of them", CoinMove.Lock);
                Offer("Unlock", "Stop earning and get coins free", CoinMove.Unlock);
            }
            long most = _move == CoinMove.ToWallet ? coin.AtBroker : _move == CoinMove.Unlock ? coin.Locked : coin.Free;
            page.Text("means", _move == CoinMove.ToWallet ? "At once. In your own wallet nobody can steal them, but you cannot sell or borrow against them there."
                : _move == CoinMove.ToBroker ? "Takes an hour. Once they are there, you can sell them."
                : _move == CoinMove.Lock ? "Locked coins earn " + Words.Percent(coin.Reward) + " a year, paid in new coins every Monday. They count as income for your tax. Getting them free again takes " + Words.Count(coin.DaysToLeave, "day") + "."
                : "They stop earning today and are free in " + Words.Count(coin.DaysToLeave, "day") + ". The price can move far until then.");
            if (most <= 0)
            {
                page.Text("none", _move == CoinMove.ToWallet ? "Your broker holds none for you." : _move == CoinMove.Unlock ? "You have none locked up." : "Your wallet has none that are free.");
                return;
            }
            page.Add("amount", new FieldItem { Label = "How many coins", Value = _amount, Hint = "0", Numeric = true, MostLetters = 24, Typed = text => _amount = text, Refreshes = true });
            var amounts = page.Add("amounts", new ChipsItem());
            foreach ((string label, long part) in new[] { ("Half", most / 2), ("All", most) })
            {
                if (part <= 0) continue;
                string typed = Words.TypedCoins(part, quote.Power);
                PageButton chip = PageButton.Do(label, label + ", " + Words.Coins(part, quote.Power), () => { _amount = typed; return ""; });
                chip.Selected = _amount == typed;
                amounts.Choices.Add(chip);
            }
            bool counted = Words.TryCoins(_amount, quote.Power, out long units);
            page.Add("worth", new FiguresItem().Add("Worth now", counted ? Words.Money(quote.Cost(quote.Price, units)) : "-").Add("You can move", Words.Amount(most, quote)));
            CoinMove move = _move;
            page.Footer.Add(new PageButton(move == CoinMove.Lock ? "Lock them up" : move == CoinMove.Unlock ? "Unlock them" : "Move them", move == CoinMove.Lock ? "Lock the coins up" : move == CoinMove.Unlock ? "Unlock the coins" : "Move the coins",
                () => SendAsync(quote, move), ButtonStyle.Main));
        }

        private async Task<string> SendAsync(QuoteView quote, CoinMove move)
        {
            if (!Words.TryCoins(_amount, quote.Power, out long units)) return "Enter an amount such as 0.5. The smallest is " + Words.Coins(1, quote.Power) + ".";
            CommandResult result = await _kit.SubmitAsync(new MoveCoins(quote.Id, move, units));
            if (!result.Accepted) return result.Message;
            Reset();
            _kit.Nav.CloseSheet();
            return result.Message;
        }
    }
}
