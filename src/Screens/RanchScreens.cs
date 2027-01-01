using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Ranch country outside a city, and the animals on one's own land.</summary>
    internal sealed class RanchScreens
    {
        private readonly ScreenKit _kit;
        private string _about = "";
        private string _count = "";
        private string _sale = "";

        public RanchScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _about = "";

        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

        /// <summary>How much land one animal needs: "2 acres" or "half an acre".</summary>
        private static string LandFor(Fix acres) => acres < Fix.One ? "less than an acre" : Words.Whole(acres) == "1" ? "an acre" : Words.Whole(acres) + " acres";

        public void AddRange(Page page, RangeView range) => page.Add("land", new FiguresItem().Add("An acre", Words.Money(range.Acre)).Add("Land for one cow", LandFor(range.AcresPerCow)).Add("Ranches", Words.Number(range.Ranches)).Add("For sale", Words.Number(range.ForSale)));

        // ---- On the page of a lot --------------------------------------------------------------------------

        /// <summary>For somebody who thinks about buying it.</summary>
        public void AddOffer(Page page, LotView lot)
        {
            if (!(lot.Ranch is RanchView ranch)) return;
            page.Heading("Animals");
            AnimalView cattle = ranch.Animals[0];
            int cows = Whole(ranch.Room);
            page.Add("room", new RowItem
            {
                Icon = "property", Title = "Room for " + Words.Number(cows) + " " + (cows == 1 ? cattle.One : cattle.Many), Value = Words.Short(cattle.Profit * ranch.Room), Note = "a usual year", NoteTone = Tone.Quiet,
                Detail = "Or for horses, sheep, goats or bison. Full of cattle it would bring in about this much after feed and care. " + Words.Number(cows) + " cows cost " + Words.Short(cattle.Cost * ranch.Room) + ".",
            });
        }

        private static int Whole(Fix number) => (int)(number.Raw / Fix.Scale);

        /// <summary>The player's own land with its animals.</summary>
        public void AddOwn(Page page, LotView lot, MapScene? scene)
        {
            if (!(lot.Ranch is RanchView ranch)) return;
            string number = Text(lot.Quote.Number);
            page.Heading("Animals", _kit.Sheet("Buy animals", "Buy animals for " + lot.Quote.Address, "animals:" + number));
            if (scene != null) page.Add("pasture", new MapItem { Scene = scene, Height = 250 });
            bool isFull = ranch.Taken > ranch.Room;
            page.Add("grass", new RowItem
            {
                Title = ranch.Taken == Fix.Zero ? "The grass feeds " + Words.Number(Whole(ranch.Room)) + " cows" : isFull ? "More animals than the grass feeds" : "Grass for " + Words.Number(Whole(ranch.Room - ranch.Taken)) + " more cows",
                Detail = isFull ? "You buy hay for the rest, " + Words.Money(ranch.Hay) + " a month." : ranch.Taken == Fix.Zero ? "Nothing grazes here yet. Animals bring young ones in April, which are sold in October." : "Grass is free. Above that you would buy hay, " + Words.Money(ranch.HayEach) + " a year for each cow.",
                Meter = Math.Min(1, (double)(ranch.Taken / ranch.Room).ToDecimal()),
            });
            foreach (AnimalView animal in ranch.Animals)
            {
                if (animal.Grown == 0) continue;
                page.Add("herd " + animal.Id, new RowItem
                {
                    Title = animal.Name, Detail = Words.Number(animal.Grown) + " " + (animal.Grown == 1 ? animal.One : animal.Many) + (animal.Young > 0 ? " and " + Words.Number(animal.Young) + " " + animal.Youngs : "") + "\n" + (animal.Grow ? "Half of the young ones stay each fall" : "Young ones are sold each fall"),
                    Value = Words.Money(animal.Worth), Note = "on the market", NoteTone = Tone.Quiet, Tap = _kit.Sheet("Open", "Buy or sell " + animal.Many, "herd:" + number + "-" + animal.Id),
                });
            }
            if (ranch.Taken == Fix.Zero && ranch.Earned == Money.Zero && ranch.Costs == Money.Zero) return;
            page.Add("books", new FiguresItem().Add("Feed and care", Words.Money(ranch.Care) + "/mo").Add("Animals are worth", Words.Money(ranch.Worth)).Add("Young ones brought in", Words.Money(ranch.Earned)).Add("Spent on care", Words.Money(ranch.Costs)));
        }

        // ---- Buying and selling ----------------------------------------------------------------------------

        private async Task<LotView?> FindAsync(Page page, string about)
        {
            LotView? lot = int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? await _kit.Game.GetLotAsync(number) : null;
            if (lot != null && lot.Quote.Mine && lot.Ranch != null) return lot;
            page.Title = "Animals";
            page.Text("none", lot == null ? "There is no such land." : !lot.Quote.Mine ? "You do not own " + lot.Quote.Address + "." : "There is no grazing land here. Look at the ranch country outside a city.");
            return null;
        }

        /// <summary>Which animals could live there.</summary>
        public async Task AddAnimalsAsync(Page page, string about)
        {
            LotView? lot = await FindAsync(page, about);
            if (lot == null) return;
            RanchView ranch = lot.Ranch!;
            page.Title = "Buy animals";
            page.Subtitle = lot.Quote.Address;
            page.Text("about", "Young ones are born in April and sold in October. What is left after feed and care is what you earn.", Tone.Normal);
            foreach (AnimalView animal in ranch.Animals)
            {
                page.Add("animal " + animal.Id, new RowItem
                {
                    Title = animal.Name, Detail = animal.About + "\n" + (animal.Fed > 0 ? "Grass for " + Words.Number(animal.Fed) + " more" : animal.Fits > 0 ? "Only with hay" : "No room left"), Value = Words.Money(animal.Cost), Note = "each", NoteTone = Tone.Quiet,
                    Tap = _kit.Sheet("Open", "Buy " + animal.Many, "herd:" + about + "-" + animal.Id),
                });
            }
        }

        private static string Percent(Fix away) => Words.Percent(away < Fix.Zero ? -away : away, "0");

        /// <summary>One kind of animal on one's own land. The name is the lot and the animal, such as "1234-cattle".</summary>
        public async Task AddHerdAsync(Page page, string about)
        {
            int cut = about.IndexOf('-');
            LotView? lot = await FindAsync(page, cut < 0 ? about : about.Substring(0, cut));
            if (lot == null) return;
            AnimalView? found = lot.Ranch!.Animals.Find(item => cut >= 0 && item.Id == about.Substring(cut + 1));
            if (found == null)
            {
                page.Title = "Animals";
                page.Text("none", "Nobody sells that animal.");
                return;
            }
            AnimalView animal = found;
            int number = lot.Quote.Number;
            if (_about != about)
            {
                _about = about;
                _count = "";
                _sale = "";
            }
            page.Title = animal.Name;
            page.Subtitle = lot.Quote.Address;
            page.Add("photo", new PhotoItem { Name = "photo/animal-" + animal.Look, Shows = animal.Name });
            page.Text("about", animal.About, Tone.Normal);
            page.Add("each", new FiguresItem().Add("One costs", Words.Money(animal.Cost)).Add("A young one brings", Words.Money(animal.YoungSale)).Add("Young ones a year", Words.Times(animal.Born) + " each").Add("Feed and care", Words.Money(animal.Keep) + " a year"));
            page.Add("profit", new RowItem
            {
                Title = animal.Profit < Money.Zero ? "One costs you in a usual year" : "One earns in a usual year", Value = Words.Money(Words.Size(animal.Profit)), Note = Words.Percent(Fix.FromRaw(WideMath.MulDiv(animal.Profit.Cents, Fix.Scale, animal.Cost.Cents))) + " of its price", NoteTone = Words.ToneOf(animal.Profit),
                Detail = animal.Away < Fix.Ratio(-3, 100) ? "Prices are " + Percent(animal.Away) + " below usual, a good time to buy." : animal.Away > Fix.Ratio(3, 100) ? "Prices are " + Percent(animal.Away) + " above usual, a good time to sell." : "Prices are about as usual.",
            });
            if (animal.Grown > 0)
            {
                page.Add("have", new FiguresItem().Add("You have", Words.Number(animal.Grown)).Add(Capital(animal.Youngs), Words.Number(animal.Young)).Add("They cost", Words.Money(animal.Paid)).Add("They would bring", Words.Money(animal.Worth), null, Words.ToneOf(animal.Worth - animal.Paid)));
                bool grow = animal.Grow;
                page.Add("grow", new ToggleItem { Title = "Let the herd grow", Detail = "Up to half of the " + animal.Youngs + " stay each fall, as long as there is grass.", On = grow, Tap = _kit.Act("Let the herd grow", grow ? "Sell all " + animal.Youngs + " in fall" : "Keep some " + animal.Youngs + " in fall", new SetHerd(number, animal.Id, !grow)) });
            }

            page.Heading("Buy");
            if (animal.Fits == 0) page.Text("full", "There is no room for more here.");
            else
            {
                AddCount(page, "count", "How many", _count, text => _count = text);
                AddChips(page, "counts", _count, text => _count = text, animal.Fed > 0 ? animal.Fed : animal.Fits, animal.Fed > 0 ? "All the grass feeds" : "All that fit");
                bool good = TryCount(_count, out int count);
                Money pay = good ? animal.Cost * Fix.FromInt(count) : Money.Zero;
                if (good && count > animal.Fits) page.Text("too-many", "There is room for up to " + Words.Number(animal.Fits) + " more.", Tone.Warning);
                else if (good && pay > lot.Cash) page.Text("cash", "You need " + Words.Money(pay - lot.Cash) + " more in your bank account.", Tone.Warning);
                else if (good && count > animal.Fed) page.Text("hay", "The grass feeds " + Words.Number(animal.Fed) + " more. For the rest you buy hay, about " + Words.Money(lot.Ranch.HayEach * animal.Room * Fix.FromInt(count - animal.Fed)) + " a year.", Tone.Warning);
                page.Actions("buy", new PageButton(good ? "Buy " + Words.Number(count) + " for " + Words.Money(pay) : "Buy", "Buy " + animal.Many, async () =>
                {
                    if (!TryCount(_count, out int many)) return "Type how many you want.";
                    CommandResult result = await _kit.SubmitAsync(new BuyAnimals(number, animal.Id, many));
                    if (result.Accepted) _count = "";
                    return result.Message;
                }, ButtonStyle.Main));
            }
            if (animal.Grown == 0) return;

            page.Heading("Sell");
            AddCount(page, "sale", "How many", _sale, text => _sale = text);
            AddChips(page, "sales", _sale, text => _sale = text, animal.Grown, "All");
            bool sells = TryCount(_sale, out int go) && go <= animal.Grown;
            Money brings = !sells ? Money.Zero : go == animal.Grown ? animal.Worth : animal.Sale * Fix.FromInt(go);
            page.Text("sale-about", sells && go == animal.Grown && animal.Young > 0 ? "The " + animal.Youngs + " go with the last of them. Before October they are still small and bring less." : "The market keeps a part. " + Capital(animal.Youngs) + " stay as long as one grown animal does.");
            page.Actions("sell", new PageButton(sells ? "Sell " + Words.Number(go) + " for " + Words.Money(brings) : "Sell", "Sell " + animal.Many, async () =>
            {
                if (!TryCount(_sale, out int many)) return "Type how many you want to sell.";
                CommandResult result = await _kit.SubmitAsync(new SellAnimals(number, animal.Id, many));
                if (result.Accepted) _sale = "";
                return result.Message;
            }));
        }

        private static string Capital(string words) => char.ToUpperInvariant(words[0]) + words.Substring(1);
        private static bool TryCount(string text, out int count) => int.TryParse(text.Trim().Replace(",", ""), NumberStyles.None, CultureInfo.InvariantCulture, out count) && count > 0;

        private static void AddCount(Page page, string key, string label, string value, Action<string> typed) =>
            page.Add(key, new FieldItem { Label = label, Value = value, Hint = "0", Numeric = true, MostLetters = 9, Typed = typed, Refreshes = true });

        /// <summary>A few round numbers below the most, and the most.</summary>
        private static void AddChips(Page page, string key, string now, Action<string> set, int most, string all)
        {
            var chips = page.Add(key, new ChipsItem());
            var choices = new List<(string, int)>();
            foreach (int count in new[] { 1, 10, 100, 1_000, 10_000 }) if (count < most && most <= count * 1_000) choices.Add((Words.Number(count), count));
            if (most > 3) choices.Add(("Half", most / 2));
            choices.Add((all, most));
            foreach ((string label, int count) in choices)
            {
                string typed = Text(count);
                PageButton chip = PageButton.Do(label, "Choose " + label, () => { set(typed); return ""; });
                chip.Selected = now == typed;
                chips.Choices.Add(chip);
            }
        }
    }
}
