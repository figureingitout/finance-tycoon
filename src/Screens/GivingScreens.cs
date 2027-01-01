using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Giving to hospitals, schools and other places, the names on their walls, and what people think of the player.</summary>
    internal sealed class GivingScreens
    {
        private const int DeedsShown = 30;
        private static readonly Fix Hundred = Fix.FromInt(100);
        private readonly ScreenKit _kit;
        private readonly Func<int, string, PageButton> _mapOf;
        private string _city = "", _name = "", _amount = "", _about = "";
        private bool _inParts;

        /// <param name="mapOf">Makes the button that shows a building on the map, from its number and name.</param>
        public GivingScreens(ScreenKit kit, Func<int, string, PageButton> mapOf)
        {
            _kit = kit;
            _mapOf = mapOf;
        }

        internal static string PhotoOf(CauseView cause) => "photo/cause-" + cause.Id;
        private static string PhotoOf(NamedGiftView gift) => "photo/cause-" + gift.Cause.Id;
        private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

        /// <summary>One line for the profile.</summary>
        public static string Summary(GivingView giving) =>
            giving.Owed > Money.Zero ? Words.Money(giving.Owed) + " of what you promised is still to be paid"
            : giving.Mine.Count > 0 ? "Your name is on " + Words.Count(giving.Mine.Count, "place")
            : giving.Times > 0 ? "You gave " + Words.Money(giving.Given) + " so far" : "Hospitals, schools, and your name on a wall";

        /// <summary>One line for the profile: whoever thinks most of the player, or least.</summary>
        public static string InShort(GivingView giving)
        {
            OpinionView most = giving.Trust[0];
            foreach (OpinionView trust in giving.Trust) if (Size(trust.Level) > Size(most.Level)) most = trust;
            return Size(most.Level) < Known ? "Past deals change how you are treated" : NameOf(most.Group) + ": " + WordOf(most.Level).ToLowerInvariant();
        }

        // ---- Giving ----------------------------------------------------------------------------------------

        public async Task AddGivingAsync(Page page)
        {
            page.Title = "Giving";
            GivingView? found = await FindAsync(page);
            if (found == null) return;
            GivingView giving = found;
            page.Subtitle = Words.Money(giving.Cash) + " in the bank";
            if (giving.Times > 0) page.Add("sums", new FiguresItem().Add("Given so far", Words.Money(giving.Given)).Add("Names on walls", Words.Number(giving.Mine.Count)).Add("Still promised", Words.Money(giving.Owed)));
            else page.Text("about", "Pay for a bench, a hospital room or a whole new school, and put your family's name on it. It stays there for good. The town remembers it, and your tax is lower.", Tone.Normal);

            if (giving.Mine.Count > 0)
            {
                page.Heading("Your name is on");
                foreach (NamedGiftView gift in giving.Mine)
                    page.Add("mine " + Text(gift.Number), new RowItem
                    {
                        Icon = "giving", Title = gift.Sign, Detail = Sentence(gift.Place), Note = StateOf(gift), NoteTone = gift.Owed > Money.Zero && !gift.IsOpen ? Tone.Normal : Tone.Quiet, Meter = gift.IsOpen ? -1 : (double)gift.Done.ToDecimal(),
                        Tap = _kit.Go("Open", "Open " + gift.Sign, "named:" + Text(gift.Number)),
                    });
            }
            page.Heading("Who needs it");
            AddCity(page, giving);
            foreach (CauseView cause in giving.Causes)
                page.Add("cause " + cause.Id, new ListingItem
                {
                    Photo = PhotoOf(cause), Tag = giving.Mine.Exists(gift => gift.Cause == cause) ? "Your name is here" : "", Price = cause.Name, Facts = "From " + Words.Money(cause.Gifts[0].Price) + " to " + Words.Short(cause.Gifts[cause.Gifts.Count - 1].Price), Place = cause.About,
                    Tap = _kit.Go("Open", "Look at what the " + cause.Place + " needs", "cause:" + cause.Id),
                });
            page.Actions("seen", _kit.Go("How people see you", "See what people think of you", "reputation", ButtonStyle.Quiet));
        }

        private async Task<GivingView?> FindAsync(Page page)
        {
            GivingView giving = await _kit.Game.GetGivingAsync();
            if (!giving.Exist)
            {
                page.Text("none", "There is nobody to give to in this world.");
                return null;
            }
            if (!giving.Cities.Exists(city => city.Id == _city)) _city = giving.Cities[0].Id;
            if (!giving.Names.Contains(_name)) _name = giving.Names[0];
            return giving;
        }

        private string CityName(GivingView giving) => giving.Cities.Find(city => city.Id == _city).Name;

        private void AddCity(Page page, GivingView giving) =>
            page.Add("city", new RowItem { Icon = "world", Title = CityName(giving), Detail = _city == giving.Cities[0].Id ? "The city where you live" : "The city you chose", Tap = _kit.Sheet("Change", "Choose another city to give to", "givecity") });

        public async Task AddCitiesAsync(Page page)
        {
            page.Title = "Which city?";
            GivingView? giving = await FindAsync(page);
            if (giving == null) return;
            page.Text("about", "Every city has a hospital, schools and the rest. The building you pay for stands in the city you choose.");
            foreach ((string id, string name) in giving.Cities)
            {
                string chosen = id;
                int gifts = giving.Mine.FindAll(gift => gift.City == name).Count;
                page.Add("city " + id, new RowItem
                {
                    Title = name, Detail = gifts > 0 ? "Your name is on " + Words.Count(gifts, "place") + " here" : id == giving.Cities[0].Id ? "You live here" : "", Chosen = id == _city,
                    Tap = PageButton.Do("Choose", "Give to " + name, () => { _city = chosen; _kit.Nav.CloseSheet(); return ""; }),
                });
            }
        }

        // ---- One place --------------------------------------------------------------------------------------

        public async Task AddCauseAsync(Page page, string about)
        {
            GivingView? found = await FindAsync(page);
            CauseView? cause = found?.Find(about);
            page.Title = cause?.Name ?? "Not found";
            if (found == null) return;
            GivingView giving = found;
            if (cause == null)
            {
                page.Text("gone", "There is no such place.");
                return;
            }
            page.Subtitle = CityName(giving);
            page.Add("photo", new PhotoItem { Name = PhotoOf(cause), Shows = "The " + cause.Place });
            page.Text("about", cause.About, Tone.Normal);
            AddCity(page, giving);
            page.Heading("What can carry your name");
            foreach (GiftOffer gift in cause.Gifts)
            {
                NamedGiftView? mine = Mine(giving, gift);
                page.Add("gift " + gift.Id, new RowItem
                {
                    Title = gift.Name, Detail = gift.About, Value = gift.Price.Cents >= 100_000_000 ? Words.Short(gift.Price) : Words.Money(gift.Price), Note = mine != null ? mine.Sign : "", NoteTone = Tone.Accent,
                    Tap = mine != null ? _kit.Go("Open", "Open " + mine.Sign, "named:" + Text(mine.Number)) : _kit.Go("Open", "Open " + gift.Name, "gift:" + cause.Id + ":" + gift.Id),
                });
            }
            page.Heading("Without a name");
            page.Add("give", new RowItem { Title = "Give any amount", Detail = "It is spent where it is needed most. The town hears about it all the same.", Tap = _kit.Sheet("Give", "Give any amount to the " + cause.Place, "give:" + cause.Id) });
        }

        private NamedGiftView? Mine(GivingView giving, GiftOffer gift) =>
            giving.Mine.Find(mine => mine.Offer == gift && (gift.IsCountry || mine.City == CityName(giving)));

        /// <summary>Any amount, without a name on anything.</summary>
        public async Task AddGiveAsync(Page page, string about)
        {
            page.Title = "Give any amount";
            GivingView? found = await FindAsync(page);
            CauseView? cause = found?.Find(about);
            if (found == null || cause == null) return;
            GivingView giving = found;
            page.Subtitle = "To the " + cause.Place + " in " + CityName(giving);
            if (IsNew("give:" + about)) _amount = "";
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 16, Typed = text => _amount = text, Refreshes = true });
            var chips = page.Add("amounts", new ChipsItem());
            foreach (long dollars in new[] { 100L, 1_000, 10_000, 100_000, 1_000_000, 100_000_000 })
            {
                Money amount = Money.FromUnits(dollars);
                if (amount > giving.Cash && dollars > 100) break;
                string typed = Words.Typed(amount);
                PageButton chip = PageButton.Do(dollars >= 1_000_000 ? Words.Short(amount) : Words.Money(amount), "Choose " + Words.Money(amount), () => { _amount = typed; return ""; });
                chip.Selected = _amount == typed;
                chips.Choices.Add(chip);
            }
            bool good = Words.TryMoney(_amount, out Money gives);
            page.Add("cash", new FiguresItem().Add("In your bank account", Words.Money(giving.Cash)).Add("Left afterwards", good ? Words.Money(giving.Cash - gives) : "\u2013"));
            if (good && gives > giving.Cash) page.Text("short", "You need " + Words.Money(gives - giving.Cash) + " more in your bank account.", Tone.Warning);
            page.Text("how", "People look at how much it is, and at how much it is for you. You do not get it back.");
            string city = _city;
            page.Footer.Add(new PageButton(good ? "Give " + Words.Money(gives) : "Give", "Give it to the " + cause.Place, async () =>
            {
                if (!Words.TryMoney(_amount, out Money amount)) return Words.BadMoney;
                return await _kit.AskAsync("give", async () =>
                {
                    CommandResult result = await _kit.SubmitAsync(new GiveToCause(cause.Id, city, amount));
                    if (result.Accepted) _amount = "";
                    return result.Message;
                });
            }, ButtonStyle.Main));
        }

        private bool IsNew(string about)
        {
            if (_about == about) return false;
            _about = about;
            return true;
        }

        // ---- One thing that can carry a name ---------------------------------------------------------------

        public async Task AddGiftAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            GivingView? found = await FindAsync(page);
            CauseView? cause = found?.Find(parts[0]);
            GiftOffer? gift = parts.Length < 2 ? null : cause?.Find(parts[1]);
            page.Title = gift?.Name ?? "Not found";
            if (found == null) return;
            GivingView giving = found;
            if (cause == null || gift == null)
            {
                page.Text("gone", "Nobody asked for that.");
                return;
            }
            page.Subtitle = gift.IsCountry ? "For the whole country" : "The " + cause.Place + " in " + CityName(giving);
            if (Mine(giving, gift) is NamedGiftView mine)
            {
                AddSign(page, mine.Sign, "Given on " + mine.Given.Words);
                page.Text("mine", "This one carries your name already.", Tone.Normal);
                page.Actions("open", _kit.Go("See it", "Open " + mine.Sign, "named:" + Text(mine.Number), ButtonStyle.Main));
                return;
            }
            if (IsNew("gift:" + about)) _inParts = false;
            page.Text("about", gift.About, Tone.Normal);
            AddSign(page, _name + " " + gift.Sign, gift.IsCountry ? "In every state" : CityName(giving));

            page.Heading("Whose name");
            var names = page.Add("names", new ChipsItem());
            foreach (string name in giving.Names)
            {
                string chosen = name;
                PageButton chip = PageButton.Do(name, "Put the name " + name + " on it", () => { _name = chosen; return ""; });
                chip.Selected = _name == name;
                names.Choices.Add(chip);
            }
            if (!gift.IsCountry) AddCity(page, giving);

            Money now = _inParts ? gift.Part : gift.Price;
            page.Heading("What it costs");
            page.Add("sums", new FiguresItem().Add("Price", Words.Money(gift.Price)).Add("You pay now", Words.Money(now)).Add("In your bank account", Words.Money(giving.Cash)).Add("Open after", gift.Days == 0 ? "At once" : TimeOf(gift.Days)));
            if (gift.CanPledge)
                page.Add("parts", new ToggleItem
                {
                    Title = "Pay over " + giving.PledgeYears + " years", On = _inParts, Detail = Words.Money(gift.Part) + " now, and the same on this day of the next " + (giving.PledgeYears - 1) + " years. If a part is " + giving.PledgeWaits + " days late, the name comes down.",
                    Tap = PageButton.Do("Pay over " + giving.PledgeYears + " years", _inParts ? "Pay everything now instead" : "Pay it in " + giving.PledgeYears + " parts", () => { _inParts = !_inParts; return ""; }),
                });
            if (gift.IsBuilding) page.Text("map", "It goes up on the map of the city, with the name on the roof, as long as a block there is free.");
            page.Text("good", (gift.Price >= giving.NewsFrom ? "The papers will write about it. " : "") + "The town thinks more of you for as long as the name is there, and never less than that.");
            page.Add("tax", new RowItem { Title = "It lowers your tax", Detail = "Up to 60% of a year's income, and what is left over counts in the next five years.", Tap = _kit.Term("gift_deduction") });
            if (giving.IsMinor)
            {
                page.Text("young", "You can do that when you are 18.", Tone.Warning);
                return;
            }
            if (now > giving.Cash) page.Text("short", "You need " + Words.Money(now - giving.Cash) + " more in your bank account.", Tone.Warning);
            string city = gift.IsCountry ? "" : _city;
            page.Footer.Add(new PageButton("Give " + Words.Money(now) + (_inParts ? " now" : ""), "Give " + Words.Money(now) + " for the " + _name + " " + gift.Sign, () => _kit.AskAsync("give", async () =>
            {
                CommandResult result = await _kit.SubmitAsync(new GiveNamed(cause.Id, gift.Id, city, _name, _inParts));
                if (result.Accepted) _kit.Nav.Swap("named:" + Text((await _kit.Game.GetGivingAsync()).Mine[0].Number));
                return result.Message;
            }), ButtonStyle.Main));
        }

        private static string TimeOf(int days) => days < 60 ? Words.Count(days, "day") : days < 700 ? Words.Count((days + 15) / 30, "month") : Words.Count((days + 180) / 365, "year");

        // ---- A place with the player's name on it ----------------------------------------------------------

        public async Task AddNamedAsync(Page page, string about)
        {
            GivingView? found = await FindAsync(page);
            NamedGiftView? gift = found == null || !int.TryParse(about, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? null : found.Mine.Find(item => item.Number == number);
            page.Title = gift == null ? "A gift" : gift.Sign;
            if (found == null) return;
            if (gift == null)
            {
                page.Text("gone", "There is no name of yours here any more.");
                return;
            }
            page.Subtitle = Sentence(gift.Place);
            AddSign(page, gift.Sign, "Given on " + gift.Given.Words);
            if (gift.Lot >= 0)
            {
                TownView? town = await _kit.Game.GetTownAsync(LotMaker.PlaceOf(gift.Lot));
                if (town?.Casinos.Find(item => item.Number == gift.Lot) is LotQuote lot) page.Add("photo", new PhotoItem { Name = "city/" + CityMap.PictureOf(lot), Shows = "A picture of the building" });
            }
            else page.Add("photo", new PhotoItem { Name = PhotoOf(gift), Shows = "The " + gift.Cause.Place });
            page.Text("about", gift.Offer.About, Tone.Normal);
            var figures = page.Add("figures", new FiguresItem().Add("You gave", Words.Money(gift.Paid)).Add(gift.IsOpen ? "Open since" : "Opens on", gift.Opens.Words));
            if (!gift.IsOpen) figures.Add("Finished", Words.Percent(gift.Done, "0"));
            if (gift.Town.Length > 0) figures.Add("Neighborhood", gift.Town);
            if (gift.Owed > Money.Zero)
            {
                page.Add("owed", new CardItem
                {
                    Kind = gift.Part > found.Cash ? CardKind.Alert : CardKind.Step, Title = Words.Money(gift.Owed) + " is still promised",
                    Detail = "The next " + Words.Money(gift.Part) + " is due on " + gift.NextDue.Words + " and is taken from your bank account. If it is not there within " + found.PledgeWaits + " days, the name comes down.", Meter = (double)Fix.Ratio(gift.Paid.Cents, gift.Price.Cents).ToDecimal(),
                });
                page.Footer.Add(_kit.Act("Pay the rest", "Pay the last " + Words.Money(gift.Owed) + " now", new PayPledge(gift.Number)));
            }
            if (gift.Lot >= 0) page.Actions("map", _mapOf(gift.Lot, gift.Sign));
            page.Actions("more", _kit.Go("Give more here", "See what else the " + gift.Cause.Place + " needs", "cause:" + gift.Cause.Id, ButtonStyle.Quiet));
        }

        private static string StateOf(NamedGiftView gift) =>
            (gift.IsOpen ? "Open since " + gift.Opens.Words : "Opens on " + gift.Opens.Words) + (gift.Owed > Money.Zero ? ", " + Words.Money(gift.Owed) + " still promised" : "");

        private static string Sentence(string text) => char.ToUpperInvariant(text[0]) + text.Substring(1);

        // ---- The sign ---------------------------------------------------------------------------------------

        private static void AddSign(Page page, string sign, string below) =>
            page.Add("sign", new ChartItem { Height = 132, Draw = (width, height, text) => DrawSign(sign, below, width, height, text) });

        /// <summary>A brass plate with a screw in each corner.</summary>
        internal static Drawing DrawSign(string sign, string below, float width, float height, float text)
        {
            var drawing = new Drawing(width, height, "A brass sign that says " + sign + ". " + below + ".");
            float wide = Math.Min(width - 8, 420), left = (width - wide) / 2, tall = height - 12, top = 6;
            drawing.Boxes.Add(new BoxShape(left, top, wide, tall, Ink.Gold, 10));
            drawing.Boxes.Add(new BoxShape(left + 4, top + 4, wide - 8, tall - 8, Ink.Bezel, 7));
            drawing.Boxes.Add(new BoxShape(left + 6, top + 6, wide - 12, tall - 12, Ink.Gold, 6));
            foreach (float x in new[] { left + 17, left + wide - 17 })
                foreach (float y in new[] { top + 17, top + tall - 17 })
                {
                    drawing.Boxes.Add(new BoxShape(x - 3.5f, y - 3.5f, 7, 7, Ink.Bezel, 3.5f));
                    drawing.Lines.Add(new LineShape(x - 2, y - 2, x + 2, y + 2, 1, Ink.Gold));
                }
            List<string> lines = Break(sign, sign.Length > 20 ? 2 : 1);
            int longest = 0;
            foreach (string line in lines) longest = Math.Max(longest, line.Length);
            float size = Math.Min(Math.Min(26, text * 1.7f), (wide - 64) / (longest * 0.56f)), step = size * 1.22f, small = Math.Min(text * 0.8f, 13), middle = top + tall / 2;
            float y0 = middle - (lines.Count - 1) * step / 2 - small * 0.8f;
            for (int i = 0; i < lines.Count; i++) drawing.Labels.Add(new LabelShape(width / 2, y0 + i * step, size, lines[i], Ink.Bezel, TextAlign.Center));
            drawing.Labels.Add(new LabelShape(width / 2, y0 + (lines.Count - 1) * step + size * 0.7f + small * 1.1f, small, below, Ink.Bezel, TextAlign.Center));
            return drawing;
        }

        /// <summary>Breaks a name into lines of about the same length.</summary>
        private static List<string> Break(string text, int lines)
        {
            if (lines == 1) return new List<string> { text };
            int best = -1;
            for (int i = 1; i < text.Length - 1; i++) if (text[i] == ' ' && (best < 0 || Math.Abs(i - text.Length / 2) < Math.Abs(best - text.Length / 2))) best = i;
            return best < 0 ? new List<string> { text } : new List<string> { text.Substring(0, best), text.Substring(best + 1) };
        }

        // ---- What people think -----------------------------------------------------------------------------

        private static readonly Fix Known = Fix.FromInt(5);
        private static Fix Size(Fix level) => level < Fix.Zero ? -level : level;

        private static string NameOf(TrustGroup group)
        {
            switch (group)
            {
                case TrustGroup.Sellers: return "Owners who sell";
                case TrustGroup.Builders: return "Builders";
                case TrustGroup.Staff: return "People who work for you";
                case TrustGroup.Tenants: return "Your tenants";
                default: return "The town";
            }
        }

        private static string IconOf(TrustGroup group)
        {
            switch (group)
            {
                case TrustGroup.Sellers: return "property";
                case TrustGroup.Builders: return "goods";
                case TrustGroup.Staff: return "work";
                case TrustGroup.Tenants: return "living";
                default: return "giving";
            }
        }

        private static string WordOf(Fix level)
        {
            int points = (int)level.ToDecimal();
            if (points >= 70) return "They admire you";
            if (points >= 40) return "They trust you";
            if (points >= 15) return "They like you";
            if (points >= 5) return "They heard good things";
            if (points > -5) return "No opinion yet";
            if (points > -15) return "They heard bad things";
            if (points > -40) return "They doubt you";
            return points > -70 ? "They distrust you" : "They avoid you";
        }

        /// <summary>What it changes, in one sentence.</summary>
        private static string MeansOf(OpinionView trust, int callsFrom)
        {
            bool good = trust.Gives > Fix.Zero;
            string part = Words.Percent(Size(trust.Gives), "0.#");
            bool nothing = trust.Group == TrustGroup.Town ? Size(trust.Gives) < Fix.Ratio(1, 2) : Size(trust.Gives) < Fix.Ratio(5, 10_000);
            switch (trust.Group)
            {
                case TrustGroup.Sellers:
                    if (nothing) return "Pay what you agree on, and the next owner goes lower for you.";
                    return "Owners of buildings and businesses go " + (good ? "lower for you than for others, up to " + part + " for a building." + (trust.Level >= Fix.FromInt(callsFrom) ? " Some call you before anybody else hears of it." : "") : "less far down for you than for others.");
                case TrustGroup.Builders:
                    return nothing ? "Pay every stage on time, and the next builder asks less." : "They ask you for " + part + (good ? " less than others pay." : " more than others pay, in case you do not pay them.");
                case TrustGroup.Staff:
                    return nothing ? "Good pay and new jobs are remembered. Strikes and closed doors are too." : "The mood of your staff is " + part + (good ? " better" : " worse") + " for it, in every business you own.";
                case TrustGroup.Tenants:
                    return nothing ? "Keep homes in order and the rent fair, and fewer stand empty." : part + (good ? " less" : " more") + " of your buildings stands empty in the long run.";
                default:
                    return nothing ? "Gifts and kept promises count here." : Words.Whole(Size(trust.Gives)) + (Words.Whole(Size(trust.Gives)) == "1" ? " point" : " points") + (good ? " more" : " less") + " reputation in the long run. It helps with jobs and raises.";
            }
        }

        public async Task AddReputationAsync(Page page)
        {
            page.Title = "How people see you";
            GivingView? found = await FindAsync(page);
            if (found == null) return;
            GivingView giving = found;
            page.Text("about", "People remember how you treated them, and tell others. Being rich never counts against you. Only what you do counts, good or bad, and it slowly fades.", Tone.Normal);
            page.Add("figures", new FiguresItem().Add("Reputation", Words.Whole(giving.Reputation) + " of 100", _kit.Term("reputation")).Add("Given away", Words.Money(giving.Given)));
            foreach (OpinionView trust in giving.Trust)
                page.Add("trust " + trust.Group, new RowItem
                {
                    Icon = IconOf(trust.Group), Title = NameOf(trust.Group), Detail = MeansOf(trust, giving.CallsFrom), Note = WordOf(trust.Level), NoteTone = Size(trust.Level) < Known ? Tone.Quiet : trust.Level > Fix.Zero ? Tone.Up : Tone.Down,
                    Meter = (double)((trust.Level + Hundred) / Fix.FromInt(200)).ToDecimal(),
                });
            if (giving.Calls.Count > 0)
            {
                page.Heading("They called you first");
                foreach (LotQuote lot in giving.Calls) page.Add("call " + Text(lot.Number), new RowItem { Icon = "property", Title = lot.Address, Detail = lot.Kind + " in " + lot.City, Value = Words.Money(lot.Asking), Tap = _kit.Go("Open", "Open " + lot.Address, "lot:" + Text(lot.Number)) });
            }
            page.Heading("What they remember");
            if (giving.Deeds.Count == 0) page.Text("nothing", "Nothing yet. Every deal you make, every builder you pay and every gift goes here.");
            for (int i = 0; i < Math.Min(DeedsShown, giving.Deeds.Count); i++)
            {
                DeedView deed = giving.Deeds[i];
                page.Add("deed " + Text(giving.Deeds.Count - i), new RowItem { Title = deed.Text, Detail = deed.Date.Words, Note = NameOf(deed.Group) + (deed.Change >= Fix.Zero ? ": up" : ": down"), NoteTone = deed.Change >= Fix.Zero ? Tone.Up : Tone.Down });
            }
            page.Actions("give", _kit.Go("Give something", "See who needs something", "giving"));
        }

        /// <summary>One line on a page where somebody is about to deal with the player, or nothing if they have no opinion.</summary>
        internal static void AddWord(Page page, GivingView giving, TrustGroup group)
        {
            if (!giving.Exist) return;
            OpinionView trust = giving.Of(group);
            if (Size(trust.Level) < Known) return;
            bool good = trust.Level > Fix.Zero;
            string text = group == TrustGroup.Builders
                ? good ? "Builders know that you pay on time, so their prices are " + Words.Percent(Size(trust.Gives), "0.#") + " lower." : "Builders heard that you pay late, so their prices are " + Words.Percent(Size(trust.Gives), "0.#") + " higher."
                : good ? "The owner heard good things about you and is ready to go a little lower than for others." : "The owner heard bad things about you and will not go as low as for others.";
            page.Text("heard " + group, text, good ? Tone.Accent : Tone.Warning);
        }
    }
}
