using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Prices the player wants to hear about: a sheet to set one, and the list of all of them.</summary>
    internal sealed class AlertScreens
    {
        private const string Good = "good:";
        private static readonly int[] Steps = { -20, -10, -5, 5, 10, 20 };

        private readonly ScreenKit _kit;
        private string _about = "", _price = "";

        public AlertScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _about = _price = "";

        private string Stops => _kit.Settings.StopWhenNeeded ? "Skipping ahead stops when it happens. " : "";

        /// <summary>The place that shows what an alert is about.</summary>
        public static string PlaceOf(string about) => about.Length == 0 ? "alerts" : about.StartsWith(Good, StringComparison.Ordinal) ? about : "company:" + about;

        /// <summary>The line on the page of a company or a good.</summary>
        /// <param name="about">Its ID on the exchange, or "good:" and the ID of a good.</param>
        public static async Task AddRowAsync(Page page, ScreenKit kit, string about, string name)
        {
            var at = new List<string>();
            foreach (PriceAlertView alert in await kit.Game.GetPriceAlertsAsync())
            {
                if (alert.About == about) at.Add(Words.Price(alert.Price));
            }
            page.Add("alert", new RowItem
            {
                Icon = "bell", Title = at.Count > 1 ? "Price alerts" : "Price alert", Detail = at.Count == 0 ? "Hear when the price gets where you want it" : "Waiting for " + string.Join(", ", at),
                Tap = kit.Sheet(at.Count == 0 ? "Set" : "Change", at.Count == 0 ? "Set a price alert for " + name : "Change your price alerts for " + name, "alert:" + about),
            });
        }

        public async Task AddSheetAsync(Page page, string about)
        {
            if (_about != about)
            {
                _about = about;
                _price = "";
            }
            string name, unit = "";
            long now;
            if (about.StartsWith(Good, StringComparison.Ordinal))
            {
                GoodQuote good = (await _kit.Game.GetGoodAsync(about.Substring(Good.Length)))!.Quote;
                name = good.Name;
                unit = " for a " + good.Unit;
                now = good.Price.Cents * 100;
            }
            else
            {
                QuoteView quote = (await _kit.Game.GetCompanyAsync(about))!.Quote;
                name = quote.Name;
                now = quote.Price;
            }
            page.Title = "Price alert";
            page.Subtitle = name + ", now " + Words.Price(now) + unit;
            page.Add("price", new FieldItem { Label = "Tell me when the price gets to", Value = _price, Hint = Words.Typed(now), Numeric = true, MostLetters = 12, Typed = text => _price = text, Refreshes = true });
            var steps = page.Add("steps", new ChipsItem());
            foreach (int step in Steps)
            {
                string typed = Words.Typed(Math.Max(100, now / 100 * (100 + step)));
                PageButton chip = PageButton.Do((step > 0 ? "+" : "-") + Math.Abs(step) + "%", Math.Abs(step) + "% " + (step > 0 ? "higher" : "lower") + " than now", () => { _price = typed; return ""; });
                chip.Selected = _price == typed;
                steps.Choices.Add(chip);
            }
            bool typedWell = Words.TryPrice(_price, out long wanted);
            page.Text("means", !typedWell ? "Type a price, or pick how far it should move." : wanted == now ? "That is the price now. Pick one above or below it."
                : "You hear once, when " + name + (wanted > now ? " rises to " : " falls to ") + Words.Price(wanted) + ". That is " + Words.Move(Fix.Ratio(wanted - now, now)) + (wanted > now ? " above" : " below") + " the price now.", Tone.Normal);
            page.Text("how", Stops + "Prices are checked every hour of the game. An alert only tells you. It never buys or sells. For that, place an order with your own price.");

            List<PriceAlertView> mine = new List<PriceAlertView>(await _kit.Game.GetPriceAlertsAsync()).FindAll(item => item.About == about);
            if (mine.Count > 0) page.Heading("Waiting", _kit.Go("All alerts", "Open all price alerts", "alerts"));
            foreach (PriceAlertView alert in mine) AddAlert(page, alert, false);
            page.Footer.Add(new PageButton("Set alert", "Set the price alert", () => SetAsync(about), ButtonStyle.Main));
        }

        private async Task<string> SetAsync(string about)
        {
            if (!Words.TryPrice(_price, out long price)) return "Enter a price such as 12.50.";
            CommandResult result = await _kit.Game.AddPriceAlertAsync(about, price);
            if (!result.Accepted) return result.Message;
            _kit.Settings.Count("action price alert");
            _price = "";
            _kit.Nav.CloseSheet();
            return result.Message;
        }

        public async Task AddListAsync(Page page)
        {
            page.Title = "Price alerts";
            page.Text("about", "Each one speaks once and is then gone. " + Stops);
            IReadOnlyList<PriceAlertView> all = await _kit.Game.GetPriceAlertsAsync();
            foreach (PriceAlertView alert in all) AddAlert(page, alert, true);
            if (all.Count == 0)
            {
                page.Text("none", "None yet. Open a company, fund, bond, future, currency or good on the Market tab, and tap Price alert.", Tone.Normal);
                page.Actions("market", _kit.Go("Open the market", "Open the market", "market"));
            }
            page.Row("notes", "Notifications", _kit.Settings.Notes ? "On" : "Hear about it while the app is closed", "", _kit.Go("Open", "Open the notification settings", "notifications"));
        }

        private void AddAlert(Page page, PriceAlertView alert, bool named)
        {
            string way = (alert.Rises ? "Rises to " : "Falls to ") + Words.Price(alert.Price);
            int number = alert.Number;
            if (named) page.Add("open " + number, new RowItem { Title = alert.Name, Detail = way + ". Now " + Words.Price(alert.Now), Tap = _kit.Go("Open", "Open " + alert.Name, PlaceOf(alert.About)) });
            page.Actions("delete " + number, new PageButton(named ? "Delete this alert" : way + ". Delete", "Delete the alert: " + alert.Name + " " + way.ToLowerInvariant(), async () =>
            {
                await _kit.Game.RemovePriceAlertAsync(number);
                return "The alert is deleted.";
            }, ButtonStyle.Quiet));
        }
    }
}
