using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;

namespace Tycoon.Screens
{
    /// <summary>Every trade, why it was made, and how it compares with the whole market.</summary>
    internal sealed class JournalScreens
    {
        private const int Shown = 60;

        private readonly ScreenKit _kit;
        private string _editing = "", _note = "";
        private bool _all;

        public JournalScreens(ScreenKit kit) { _kit = kit; }

        public async Task AddJournalAsync(Page page)
        {
            page.Title = "Trade journal";
            List<JournalEntry> entries = (await _kit.Game.GetJournalAsync()).Entries;
            if (entries.Count == 0)
            {
                page.Text("none", "No trades yet. Every trade you make is listed here, with room to note why you made it.");
                page.Actions("go", _kit.Go("Open the market", "Open the market", "market", ButtonStyle.Main));
                return;
            }
            AddSummary(page, entries.FindAll(entry => entry.HasResult));
            page.Heading("Trades");
            int most = _all ? entries.Count : Math.Min(Shown, entries.Count);
            for (int i = 0; i < most; i++)
            {
                JournalEntry entry = entries[i];
                page.Add("trade " + entry.Id, new RowItem
                {
                    Title = Words.Did(entry.Side) + " " + entry.Company, Detail = entry.Date.Words + " \u00B7 " + Words.Units(entry.Shares, entry.Kind, entry.Full, entry.Power) + " at " + Words.Price(entry.Price, entry.Kind, entry.Power)
                        + (entry.Reason == TradeReason.None ? "" : "\n" + Words.ReasonName(entry.Reason)),
                    Value = Words.Money(entry.Value), Note = entry.IsClosing ? Words.Money(Words.Size(entry.Gain)) : "", NoteTone = Words.ToneOf(entry.Gain),
                    Tap = _kit.Sheet("Open", "Open this trade of " + entry.Company, "trade:" + entry.Id),
                });
            }
            if (most < entries.Count) page.Actions("more", PageButton.Do("Show all " + Words.Number(entries.Count), "Show all trades", () => { _all = true; return ""; }));
        }

        private void AddSummary(Page page, List<JournalEntry> finished)
        {
            if (finished.Count == 0)
            {
                page.Text("no-results", "When you sell something, a review of the trade appears here.");
                return;
            }
            page.Heading("Finished trades");
            Measure(finished, out int won, out Fix average, out int compared, out int beat);
            var figures = page.Add("summary", new FiguresItem().Add("Finished", Words.Number(finished.Count)).Add("Made money", won + " of " + finished.Count)
                .Add("Average result", Words.Move(average), _kit.Term("gain"), Words.ToneOf(average)));
            if (compared > 0) figures.Add("Beat the market", beat + " of " + compared, _kit.Term("index"));

            var byReason = new SortedDictionary<TradeReason, List<JournalEntry>>();
            foreach (JournalEntry entry in finished)
            {
                if (entry.OpenedFor == TradeReason.None) continue;
                if (!byReason.TryGetValue(entry.OpenedFor, out List<JournalEntry>? list)) byReason[entry.OpenedFor] = list = new List<JournalEntry>();
                list.Add(entry);
            }
            if (byReason.Count == 0) return;
            page.Heading("By reason");
            foreach (KeyValuePair<TradeReason, List<JournalEntry>> item in byReason)
            {
                Measure(item.Value, out int good, out Fix mean, out _, out _);
                page.Add("reason " + item.Key, new RowItem
                {
                    Title = Words.ReasonName(item.Key), Detail = Words.Count(item.Value.Count, "trade") + ", " + good + " made money", Value = Words.Signed(mean), Note = "on average", NoteTone = Tone.Quiet,
                });
            }
            if (finished.Count < 10) page.Text("few", "With so few trades, luck still decides most of this.");
        }

        private static void Measure(List<JournalEntry> trades, out int won, out Fix average, out int compared, out int beat)
        {
            won = compared = beat = 0;
            decimal sum = 0;
            foreach (JournalEntry trade in trades)
            {
                sum += trade.Return.ToDecimal();
                if (trade.Return > Fix.Zero) won++;
                if (!trade.HasMarket) continue;
                compared++;
                if (trade.Return > trade.Market) beat++;
            }
            Fix.TryFromDecimal(Math.Round(sum / trades.Count, 6), out average);
        }

        public async Task AddTradeAsync(Page page, string id)
        {
            JournalEntry? entry = (await _kit.Game.GetJournalAsync()).Entries.Find(item => item.Id == id);
            if (entry == null)
            {
                page.Title = "Trade";
                page.Text("gone", "This trade is no longer on record.");
                return;
            }
            if (_editing != id)
            {
                _editing = id;
                _note = entry.Note;
            }
            page.Title = Words.Did(entry.Side) + " " + entry.Company;
            page.Subtitle = entry.Date.Words;
            page.Add("facts", new FiguresItem().Add(entry.Kind == AssetKind.Coin ? "Coins" : entry.Kind == AssetKind.Bond ? "Bonds" : entry.Kind == AssetKind.Share || entry.Kind == AssetKind.Fund ? "Shares" : "Contracts", entry.Kind == AssetKind.Coin ? Sim.Coins.CoinEngine.Words(entry.Shares, entry.Power) : Words.Number(entry.Shares)).Add("Price", Words.Price(entry.Price, entry.Kind, entry.Power)).Add("Total", Words.Money(entry.Value))
                .Add("Price since then", entry.HasEnded ? "It has ended" : Words.Move(entry.PriceSince), null, Words.ToneOf(entry.PriceSince)));
            if (entry.HasResult)
            {
                if (_kit.Settings.CountOf("help review") == 0) _kit.Settings.Count("help review");
                AddReview(page, entry);
            }
            else if (entry.IsClosing) page.Text("no-review", "The purchase is too old to be on record, so there is no review.");

            page.Heading("Why did you do it?");
            var reasons = page.Add("reasons", new ChipsItem());
            foreach (TradeReason reason in Words.ReasonsFor(entry.Side, entry.Kind))
            {
                TradeReason target = entry.Reason == reason ? TradeReason.None : reason;
                var chip = new PageButton(Words.ReasonName(reason), "Reason: " + Words.ReasonName(reason), () => SaveAsync(id, target, "")) { Selected = entry.Reason == reason };
                reasons.Choices.Add(chip);
            }
            page.Add("note", new FieldItem { Hint = "A note to yourself", Value = _note, MostLetters = 300, Typed = text => _note = text });
            page.Actions("save", new PageButton("Save note", "Save the note", () => SaveAsync(id, entry.Reason, _note.Trim().Length > 0 ? "Your note is saved." : "The note is empty."), ButtonStyle.Main),
                _kit.Go(entry.Kind == AssetKind.Share ? "Open company" : "Open it", "Open " + entry.Company, "company:" + entry.CompanyId));
        }

        private async Task<string> SaveAsync(string id, TradeReason reason, string done)
        {
            _kit.Settings.Count("action NoteTrade");
            return await _kit.Game.NoteTradeAsync(id, reason, _note.Trim()) ? done : "This trade is no longer on record.";
        }

        private void AddReview(Page page, JournalEntry entry)
        {
            page.Heading("How it turned out");
            var figures = page.Add("review", new FiguresItem()
                .Add("Your result", Words.Move(entry.Return), _kit.Term("gain"), Words.ToneOf(entry.Return))
                .Add("Gain or loss", Words.Money(Words.Size(entry.Gain)), null, Words.ToneOf(entry.Gain)));
            if (entry.HasMarket) figures.Add("All companies", Words.Move(entry.Market), _kit.Term("index"), Words.ToneOf(entry.Market));
            figures.Add("Held for", entry.DaysHeld == 0 ? "Under a day" : Words.Count(entry.DaysHeld, "day"));
            page.Text("review-words", Review(entry), Tone.Normal);
            if (entry.Kind == AssetKind.Future || entry.Kind == AssetKind.Currency) page.Text("full", "The result is compared with the full value. Compared with the deposit it was many times larger.");
            if (entry.OpenedFor != TradeReason.None || entry.OpenedNote.Length > 0)
                page.Text("opened", "When you opened it you noted: " + (entry.OpenedFor == TradeReason.None ? "" : Words.ReasonName(entry.OpenedFor) + ". ") + entry.OpenedNote);
        }

        /// <summary>What the numbers say, without telling anyone what to do.</summary>
        private static string Review(JournalEntry entry)
        {
            string text = "";
            if (entry.HasMarket)
            {
                Fix ahead = entry.Return - entry.Market;
                string side = entry.Side == TradeSide.Cover ? "" : " in the same time";
                text = ahead > -Fix.Ratio(1, 100) && ahead < Fix.Ratio(1, 100) ? "You did about as well as all companies together" + side + "."
                    : ahead > Fix.Zero ? "You did " + Words.Move(ahead) + " better than all companies together" + side + "." : "All companies together did " + Words.Move(ahead) + " better" + side + ".";
                if (entry.Return > Fix.Zero && ahead < Fix.Zero) text += " The gain came from a rising market more than from this choice.";
                else if (entry.Return < Fix.Zero && ahead > Fix.Zero) text += " The loss came from a falling market more than from this choice.";
            }
            if (entry.PriceSince >= Fix.Ratio(5, 100) || entry.PriceSince <= -Fix.Ratio(5, 100))
                text += (text.Length > 0 ? " " : "") + "Since then the price has " + (entry.PriceSince > Fix.Zero ? "risen " : "fallen ") + Words.Move(entry.PriceSince) + ".";
            text += (text.Length > 0 ? " " : "") + "One trade says little about skill. A pattern over many says more.";
            return text;
        }
    }
}
