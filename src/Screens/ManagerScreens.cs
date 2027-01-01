using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Assets;
using Tycoon.Sim.Companies;
using Tycoon.Sim.Core;
using Tycoon.Sim.Markets;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>The player's asset manager: the business, making an ETF, and looking after those it has.</summary>
    internal sealed class ManagerScreens
    {
        private enum Pick { Largest, Rising, Dividends, Other, Sector }

        private const int FirstRows = 30, WholePercent = Mix.Whole / 100, TopOfMarket = 100, InsideShown = 10;
        private static readonly Fix FeeStep = Fix.Ratio(5, 10_000);
        private static readonly Sector[] Sectors = (Sector[])Enum.GetValues(typeof(Sector));

        private readonly ScreenKit _kit;

        // What is typed and chosen for an ETF that is not public yet, or for the one in _editing.
        private readonly List<long> _inside = new List<long>();
        private readonly List<long> _parts = new List<long>();
        private MixWay _way = MixWay.Equal;
        private string _editing = "", _house = "", _name = "", _ticker = "", _seed = "", _moves = "", _search = "";
        private Fix _fee, _newFee;
        private string _feeOf = "";
        private bool _feeChosen;
        private Pick _pick;
        private Sector _sector;
        private int _rows = FirstRows;

        public ManagerScreens(ScreenKit kit) { _kit = kit; }

        /// <summary>Nothing typed or chosen in one run belongs in the next.</summary>
        public void Reset()
        {
            Clear();
            _house = _moves = _feeOf = "";
        }

        private void Clear()
        {
            _inside.Clear();
            _parts.Clear();
            _way = MixWay.Equal;
            _editing = _name = _ticker = _seed = _search = "";
            _feeChosen = false;
            _pick = Pick.Largest;
            _rows = FirstRows;
        }

        // ---- On other pages ---------------------------------------------------------------------------------

        /// <summary>One line for other pages.</summary>
        public static string Summary(ManagerView house) => !house.Exists ? "Make your own ETFs and take them public" : house.Etfs.Count == 0 ? "Make your first ETF" : Words.Count(house.Etfs.Count, "ETF") + " with " + Words.Short(house.InAll);

        public static async Task AddRowAsync(Page page, ScreenKit kit)
        {
            ManagerView house = await kit.Game.GetManagerAsync();
            if (!house.CanExist) return;
            page.Add("asset manager", new RowItem { Icon = "etf", Title = house.Exists ? house.Name : "Start an asset manager", Detail = Summary(house), Tap = kit.Go("Open", house.Exists ? "Open your asset manager" : "See how to make your own ETFs", "assetmanager") });
        }

        /// <summary>Who runs an ETF, on its own page on the market.</summary>
        public static void AddMaker(Page page, ScreenKit kit, QuoteView quote, FundView fund)
        {
            if (fund.HasEnded) page.Add("maker", new CardItem { Kind = CardKind.Alert, Title = "This ETF has ended", Detail = "Everyone who had some was paid what was inside." });
            else if (fund.IsOwn) page.Add("maker", new RowItem { Icon = "etf", Title = "You run this ETF", Detail = fund.House + ", since " + fund.Born.Words, Tap = kit.Go("Manage", "Manage " + quote.Name, "etf:" + quote.Id) });
            else page.Add("maker", new RowItem { Icon = "etf", Title = fund.House.Length == 0 ? "Run by another asset manager" : "Run by " + fund.House, Detail = "On the exchange since " + fund.Born.Words });
            if (fund.IsClosing) page.Add("closing", new CardItem { Kind = CardKind.Alert, Title = "This ETF is closing", Detail = "After the next close, everyone is paid what is inside." });
        }

        // ---- The business -----------------------------------------------------------------------------------

        public async Task AddManagerAsync(Page page)
        {
            ManagerView house = await _kit.Game.GetManagerAsync();
            page.Title = house.Exists ? house.Name : "Your own asset manager";
            if (!house.CanExist) page.Text("none", "There are no asset managers in this world.");
            else if (house.Exists) AddHouse(page, house);
            else AddStart(page, house);
        }

        private void AddStart(Page page, ManagerView house)
        {
            page.Text("what", "An asset manager makes ETFs. You choose what goes inside, give it a name and take it public. Then anyone can buy it like a share, and your business earns a small fee on all the money in it.", Tone.Normal);
            page.Actions("term", _kit.Sheet("How ETFs work", "How ETFs work", "term:etf", ButtonStyle.Quiet), _kit.Sheet("How you earn", "How an asset manager earns", "term:asset_manager", ButtonStyle.Quiet));
            page.Heading("Not the same as a hedge fund");
            AddDifference(page);
            page.Heading("What it takes");
            page.Add("rules", new FiguresItem().Add("Lawyers and licenses, once", Words.Money(house.Setup)).Add("To take one ETF public", Words.Money(house.LaunchCost)).Add("Your own money in each ETF, at least", Words.Money(house.LeastSeed)).Add("Your yearly fee", "0% to " + Words.Percent(house.MostFee, "0.#"), _kit.Term("fund_fee")));
            if (house.WhyNot.Length > 0)
            {
                page.Text("why-not", house.WhyNot, Tone.Warning);
                return;
            }
            page.Add("name", new FieldItem { Label = "Name of the business", Value = _house, Hint = "Your choice", MostLetters = 30, Typed = text => _house = text });
            page.Text("bank", "You have " + Words.Money(house.Bank) + " in the bank.", house.Bank < house.Setup + house.LaunchCost + house.LeastSeed ? Tone.Warning : Tone.Quiet);
            page.Footer.Add(new PageButton("Start it for " + Words.Money(house.Setup), "Start your asset manager", async () =>
            {
                if (_house.Trim().Length == 0) return "Choose a name first.";
                CommandResult result = await _kit.SubmitAsync(new StartManager(_house.Trim()));
                if (result.Accepted) _house = "";
                return result.Message;
            }, ButtonStyle.Main));
        }

        private static void AddDifference(Page page)
        {
            page.Add("who", new RowItem { Icon = "etf", Title = "Asset manager", Detail = "Makes ETFs that anyone can buy on the exchange. You decide what is inside and earn a small fee on all of it, in good and bad years." });
            page.Add("other", new RowItem { Icon = "hedgefund", Title = "Hedge fund", Detail = "You trade the money of a few rich clients yourself, every day. You get a fee and a part of what you gain for them. You can have both." });
        }

        private void AddHouse(Page page, ManagerView house)
        {
            page.Subtitle = "Your asset manager since " + house.Since.Words;
            page.Add("size", new HeroItem
            {
                Label = "Money in your ETFs", Value = Words.Money(house.InAll), Amount = house.InAll, Change = house.Etfs.Count == 0 ? "" : Words.Short(house.Others) + " from other people", ChangeTone = house.Others > Money.Zero ? Tone.Up : Tone.Quiet,
                Note = house.Etfs.Count == 0 ? "You have not made one yet" : "Brings about " + Words.Money(house.FeesAYear) + " in fees a year",
            });
            if (house.Etfs.Count < house.MostEtfs)
                page.Actions("make", _kit.Go(house.Etfs.Count == 0 ? "Make your first ETF" : "Make another ETF", "Make an ETF", "etfbuild", ButtonStyle.Main));

            page.Heading("Your ETFs");
            if (house.Etfs.Count == 0) page.Text("no-etfs", "An ETF can hold up to " + house.MostInside + " different shares, gold and bond funds. You choose which ones, and how much of each.");
            foreach (EtfView etf in house.Etfs) AddEtfRow(page, _kit, etf);

            page.Heading("The business", _kit.Sheet("Move money", "Put money in or take some out", "managermoney"));
            page.Add("figures", new FiguresItem().Add("In its account", Words.Money(house.Till)).Add("Fees last month", house.HasFullMonth ? Words.Money(house.LastFees) : "Not yet").Add("Staff and office a month", Words.Money(house.CostsAMonth)).Add("Fees so far", Words.Money(house.Fees))
                .Add("Costs so far", Words.Money(house.Costs)).Add("Profit so far", Words.Money(house.Fees - house.Costs), null, Words.ToneOf(house.Fees - house.Costs)));
            bool pays = house.FeesAYear >= house.CostsAMonth * Fix.FromInt(12);
            page.Text("how-paid", "On the first of each month the fees come into its account, and staff and office are paid from there. " + (pays ? "At today's size the fees cover that." : "At today's size the fees do not cover that yet. What is missing comes out of your bank account."), pays ? Tone.Quiet : Tone.Warning);

            page.Heading("Sell the business");
            page.Add("price", new RowItem { Icon = "companies", Title = house.Price > Money.Zero ? "A buyer would pay" : "Nobody would pay for it yet", Detail = "About " + house.YearsPaid + " years of what it earns on other people's money" + (house.IsYoung ? ". Less than that until " + house.ProvenOn.Words + ", because the business is young" : ""), Value = house.Price > Money.Zero ? Words.Money(house.Price) : "" });
            page.Actions("sell", _kit.Risky("sell_manager", "Sell the business", "Sell " + house.Name, new SellManager(), ButtonStyle.Quiet), _kit.Go("Taxes", "Open taxes", "taxes", ButtonStyle.Quiet));
            page.Heading("And a hedge fund?");
            AddDifference(page);
            page.Text("note", Words.Disclaimer);
        }

        public static void AddEtfRow(Page page, ScreenKit kit, EtfView etf) => page.Add("etf " + etf.Quote.Id, new RowItem
        {
            Icon = "etf", Title = etf.Quote.Name, Detail = etf.Quote.Ticker + (etf.IsClosing ? ", closing" : etf.Quote.NotOpenYet ? ", starts trading soon" : ", " + Words.Short(etf.Others) + " from other people"), Value = Words.Short(etf.InAll),
            Note = Words.Signed(etf.Year) + (etf.IsYoung ? " since it began" : " in a year"), NoteTone = Words.ToneOf(etf.Year), Tap = kit.Go("Manage", "Manage " + etf.Quote.Name, "etf:" + etf.Quote.Id),
        });

        public async Task AddMoneyAsync(Page page)
        {
            page.Title = "Money of the business";
            ManagerView house = await _kit.Game.GetManagerAsync();
            if (!house.Exists)
            {
                page.Text("none", "You do not have an asset manager.");
                return;
            }
            page.Add("both", new FiguresItem().Add("In your bank", Words.Money(house.Bank)).Add("In the business", Words.Money(house.Till)).Add("It costs a month", Words.Money(house.CostsAMonth)));
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _moves, Hint = "0", Numeric = true, MostLetters = 18, Typed = text => _moves = text });
            var chips = page.Add("amounts", new ChipsItem());
            foreach ((string label, string spoken, Money amount) in new[] { ("$10,000", "10,000 dollars", Money.FromUnits(10_000)), ("A year of costs", "What it costs in a year", house.CostsAMonth * Fix.FromInt(12)), ("All it has", "Everything in the business", house.Till) })
            {
                if (amount <= Money.Zero) continue;
                string typed = Words.Typed(amount);
                chips.Choices.Add(PageButton.Do(label, spoken, () => { _moves = typed; return ""; }));
            }
            page.Actions("move", new PageButton("Take out", "Take it out of the business", () => MoveAsync(false), ButtonStyle.Main), new PageButton("Put in", "Put it into the business", () => MoveAsync(true)));
            page.Text("means", "You may take out everything. If the business cannot pay its staff, you get the bill.");
        }

        private async Task<string> MoveAsync(bool into) => Words.TryMoney(_moves, out Money amount) ? (await _kit.SubmitAsync(new MoveManagerMoney(amount, into))).Message : Words.BadMoney;

        // ---- Making one -------------------------------------------------------------------------------------

        /// <param name="id">The ETF whose inside changes, or empty for a new one.</param>
        public async Task AddBuildAsync(Page page, string id)
        {
            ManagerView house = await _kit.Game.GetManagerAsync();
            EtfView? etf = house.Etfs.Find(item => item.Quote.Id == id);
            page.Title = id.Length == 0 ? "Make an ETF" : "Change what is inside";
            if (!house.Exists || (id.Length > 0 && etf == null))
            {
                page.Text("none", house.Exists ? "This ETF is not yours any more." : "Start an asset manager first.");
                if (!house.Exists && house.CanExist) page.Actions("start", _kit.Go("Start one", "See how to start an asset manager", "assetmanager", ButtonStyle.Main));
                return;
            }
            if (_editing != id)
            {
                Clear();
                _editing = id;
                if (etf != null) Take(etf);
            }
            if (etf != null) page.Subtitle = etf.Quote.Name;
            if (!_feeChosen) _fee = etf?.Fee ?? house.UsualFee;
            IReadOnlyList<HoldableView> all = await _kit.Game.GetHoldablesAsync();
            DropGone(all, page);
            bool seeded = Words.TryMoney(_seed, out Money seed) && seed >= house.LeastSeed;
            if (etf != null) seed = etf.InAll;
            else if (!seeded) seed = house.LeastSeed;
            MixView mix = await _kit.Game.TryMixAsync(Chosen(), seed, _fee);

            page.Heading(etf == null ? "1. What goes inside" : "What goes inside", _inside.Count == 0 ? null : _kit.Go("Add", "Choose what goes inside", "etfpick"));
            if (_inside.Count == 0)
            {
                page.Text("empty", "Choose anything from one share to " + house.MostInside + " different shares, gold and bond funds. Start with one of these and change it, or begin with nothing.", Tone.Normal);
                page.Add("ready", ReadyMixes(all));
                page.Actions("pick", _kit.Go("Choose them yourself", "Choose what goes inside", "etfpick", ButtonStyle.Main));
            }
            else AddInside(page, mix, all);

            if (_inside.Count > 0)
            {
                page.Heading("How much of each");
                page.Add("ways", Ways());
                page.Text("way", _way == MixWay.Equal ? "The same amount of money in each. The parts are set right again every quarter." : _way == MixWay.BySize ? "Larger companies get a larger part, like in an index fund." : "You set each part. They always add up to 100%, and are set right again every quarter.");
                AddPast(page, mix);
            }
            if (etf == null) AddPaper(page, house, all, mix);
            else
            {
                page.Text("when", "It changes after the next close at 4:00 PM. Selling the old and buying the new costs a little, and everyone in the ETF pays for that.");
                page.Footer.Add(new PageButton("Change it", "Change what is inside " + etf.Quote.Name, async () =>
                {
                    Mix chosen = Chosen();
                    CommandResult result = await _kit.SubmitAsync(new ChangeEtf(etf.Quote.Id, chosen.Way, chosen.Listings, chosen.Parts));
                    if (result.Accepted)
                    {
                        Clear();
                        _kit.Nav.Back();
                    }
                    return result.Message;
                }, ButtonStyle.Main));
            }
        }

        private void Take(EtfView etf)
        {
            _inside.AddRange(etf.Mix.Listings);
            _way = etf.Mix.Way;
            if (_way == MixWay.Own) _parts.AddRange(etf.Mix.Parts);
        }

        private Mix Chosen() => new Mix(_way, _inside, _way == MixWay.Own ? _parts : null);

        /// <summary>What can no longer be bought leaves the list, such as a company that went bankrupt in the meantime.</summary>
        private void DropGone(IReadOnlyList<HoldableView> all, Page page)
        {
            bool gone = false;
            for (int i = _inside.Count - 1; i >= 0; i--)
            {
                if (Find(all, _inside[i]) != null) continue;
                Remove(_inside[i]);
                gone = true;
            }
            if (gone) page.Text("gone", "Something you had chosen left the exchange, so it is not in here any more.", Tone.Warning);
        }

        private static HoldableView? Find(IReadOnlyList<HoldableView> all, long listing)
        {
            foreach (HoldableView one in all) if (one.Listing == listing) return one;
            return null;
        }

        private ChipsItem ReadyMixes(IReadOnlyList<HoldableView> all)
        {
            var chips = new ChipsItem { Title = "Ready-made" };
            void Offer(string label, string spoken, List<HoldableView> found, MixWay way = MixWay.Equal)
            {
                if (found.Count > 0) chips.Choices.Add(PageButton.Do(label, spoken, () => { Put(found, way); return ""; }));
            }
            List<HoldableView> shares = Only(all, one => one.Quote.Kind == AssetKind.Share);
            Offer("20 largest", "The 20 largest companies, larger ones more than smaller ones", First(shares, 20), MixWay.BySize);
            List<HoldableView> top = First(shares, TopOfMarket);
            Offer("Best of the year", "The 20 of the 100 largest companies that rose most in a year", First(Sorted(top, one => one.YearChange), 20));
            Offer("Dividends", "The 20 of the 100 largest companies that pay the most", First(Sorted(top, one => one.DividendYield), 20));
            Offer("Technology", "The 15 largest technology companies", First(Only(shares, one => one.Quote.Sector == Sector.Technology), 15));
            List<HoldableView> calm = First(shares, 6);
            calm.AddRange(Only(all, one => one.Quote.Kind != AssetKind.Share));
            Offer("Calm mix", "Shares, gold and bonds together", calm);
            return chips;
        }

        private void Put(List<HoldableView> found, MixWay way)
        {
            _inside.Clear();
            _parts.Clear();
            foreach (HoldableView one in found) _inside.Add(one.Listing);
            _way = way;
        }

        private static List<HoldableView> Only(IReadOnlyList<HoldableView> all, Predicate<HoldableView> fits)
        {
            var found = new List<HoldableView>();
            foreach (HoldableView one in all) if (fits(one)) found.Add(one);
            return found;
        }

        private static List<HoldableView> First(List<HoldableView> all, int count) => all.GetRange(0, Math.Min(count, all.Count));

        private static List<HoldableView> Sorted(List<HoldableView> all, Func<HoldableView, Fix> by)
        {
            var sorted = new List<HoldableView>(all);
            sorted.Sort((a, b) => by(a) != by(b) ? by(b).CompareTo(by(a)) : a.Listing.CompareTo(b.Listing));
            return sorted;
        }

        private void AddInside(Page page, MixView mix, IReadOnlyList<HoldableView> all)
        {
            for (int i = 0; i < _inside.Count; i++)
            {
                long listing = _inside[i];
                int place = i;
                HoldableView one = Find(all, listing)!;
                PageButton remove = PageButton.Do("Remove", "Take out " + one.Quote.Name, () => { Remove(listing); return ""; });
                if (_way == MixWay.Own)
                {
                    page.Add("part " + listing, new StepperItem
                    {
                        Title = one.Quote.Name, Detail = Words.KindName(one.Quote), Value = Words.Percent(Fix.Ratio(_parts[i], Mix.Whole), "0.##"),
                        Less = PageButton.Do("-", "Less of " + one.Quote.Name, () => { Step(place, -1); return ""; }), More = PageButton.Do("+", "More of " + one.Quote.Name, () => { Step(place, 1); return ""; }),
                    });
                    continue;
                }
                Fix part = mix.Inside.Count > i ? mix.Inside[i].Share : Fix.Zero;
                page.Add("part " + listing, new RowItem { Title = one.Quote.Name, Detail = Words.KindName(one.Quote) + ", " + Words.Signed(one.YearChange) + " in a year", Value = Words.Percent(part), Meter = Math.Min(1, (double)part.ToDecimal()), Tap = remove });
            }
            page.Actions("inside-more", _kit.Go("Add or remove", "Choose what goes inside", "etfpick"), PageButton.Do("Start over", "Take everything out", () => { _inside.Clear(); _parts.Clear(); _way = MixWay.Equal; return ""; }, ButtonStyle.Quiet));
            if (mix.Idle > Fix.Ratio(1, 100)) page.Text("idle", Words.Percent(mix.Idle, "0") + " would wait as cash, because your ETFs together may own at most 5% of any company. Add more or larger companies.", Tone.Warning);
        }

        private ChipsItem Ways()
        {
            var chips = new ChipsItem();
            foreach ((MixWay way, string label, string spoken) in new[] { (MixWay.Equal, "The same", "The same amount in each"), (MixWay.BySize, "By size", "More in larger companies"), (MixWay.Own, "I choose", "Set each part yourself") })
            {
                MixWay target = way;
                PageButton chip = PageButton.Do(label, spoken, () =>
                {
                    _way = target;
                    if (target == MixWay.Own && _parts.Count != _inside.Count) Even();
                    return "";
                });
                chip.Selected = _way == way;
                chips.Choices.Add(chip);
            }
            return chips;
        }

        // ---- Parts that always add up to 100% ----------------------------------------------------------------

        private void Even()
        {
            _parts.Clear();
            foreach (long _ in _inside) _parts.Add(1);
            Scale(-1, 0);
        }

        /// <summary>One part goes up or down by one percent, and the others make room in step with their own size.</summary>
        private void Step(int place, int way)
        {
            if (_parts.Count < 2) return;
            long part = _parts[place], next = way > 0 ? (part / WholePercent + 1) * WholePercent : (part + WholePercent - 1) / WholePercent * WholePercent - WholePercent;
            Scale(place, Math.Max(1, Math.Min(Mix.Whole - (_parts.Count - 1), next)));
        }

        /// <summary>Gives one part its new size and shares the rest out among the others. Every part stays above zero.</summary>
        /// <param name="fixedAt">The part that is set, or -1 for none.</param>
        private void Scale(int fixedAt, long size)
        {
            int others = _parts.Count - (fixedAt < 0 ? 0 : 1);
            if (others <= 0)
            {
                if (_parts.Count == 1) _parts[0] = Mix.Whole;
                return;
            }
            long before = 0, room = Mix.Whole - (fixedAt < 0 ? 0 : size) - others, given = 0;
            for (int i = 0; i < _parts.Count; i++) if (i != fixedAt) before += _parts[i];
            int largest = -1;
            for (int i = 0; i < _parts.Count; i++)
            {
                if (i == fixedAt) continue;
                _parts[i] = 1 + room * _parts[i] / Math.Max(1, before);
                given += _parts[i] - 1;
                if (largest < 0 || _parts[i] > _parts[largest]) largest = i;
            }
            // What rounding left over goes to those at the front.
            for (int i = 0; given < room; i = (i + 1) % _parts.Count)
            {
                if (i == fixedAt) continue;
                _parts[i]++;
                given++;
            }
            if (fixedAt >= 0) _parts[fixedAt] = size;
        }

        private void Add(long listing)
        {
            _inside.Add(listing);
            if (_way != MixWay.Own) return;
            _parts.Add(1);
            Scale(_parts.Count - 1, Mix.Whole / _parts.Count);
        }

        private void Remove(long listing)
        {
            int at = _inside.IndexOf(listing);
            if (at < 0) return;
            _inside.RemoveAt(at);
            if (at >= _parts.Count) return;
            _parts.RemoveAt(at);
            if (_parts.Count > 0) Scale(-1, 0);
        }

        // ---- How it did before ------------------------------------------------------------------------------

        private void AddPast(Page page, MixView mix)
        {
            page.Heading("If it had existed before");
            if (mix.WhyNot.Length > 0)
            {
                page.Text("why-not", mix.WhyNot, Tone.Warning);
                return;
            }
            if (mix.Dates.Count < 2)
            {
                page.Text("no-past", mix.Youngest.Length == 0 ? "There are not enough prices yet to look back." : mix.Youngest + " is too new to look back.");
                return;
            }
            double gain = mix.Mix[mix.Mix.Count - 1] - 1, market = mix.Market[mix.Market.Count - 1] - 1;
            page.Add("past", new ChartItem { Draw = (width, height, text) => ChartScreens.Against("This mix and the whole market", "This mix", mix.Dates, mix.Mix, mix.Market, width, height, text) });
            page.Add("past figures", new FiguresItem().Add("This mix", Signed(gain), null, gain < 0 ? Tone.Down : Tone.Up).Add("The whole market", Signed(market), null, market < 0 ? Tone.Down : Tone.Up)
                .Add("Its worst fall", Signed(-mix.MixFall)).Add("The market's worst fall", Signed(-mix.MarketFall)));
            page.Text("past words", "Since " + mix.Dates[0].Words + ", after your fee and without dividends." + (mix.Youngest.Length > 0 ? " " + mix.Youngest + " was not on the exchange before that." : "") + " What did well before can do badly next. Buyers look at what the ETF does from now on.");
        }

        private static string Signed(double part) => (part < 0 ? "-" : "+") + (Math.Abs(part) * 100).ToString("0.0", CultureInfo.InvariantCulture) + "%";

        // ---- Name, fee and money ------------------------------------------------------------------------------

        private void AddPaper(Page page, ManagerView house, IReadOnlyList<HoldableView> all, MixView mix)
        {
            if (_inside.Count == 0) return;
            string suggested = Suggest(_name);
            page.Heading("2. Name and ticker");
            page.Add("name", new FieldItem { Label = "Name of the ETF", Value = _name, Hint = "Your choice", MostLetters = GameWorld.LongestEtfName, Typed = text => _name = text, Refreshes = true });
            page.Add("ticker", new FieldItem { Label = "Ticker, 1 to 5 letters", Value = _ticker, Hint = suggested.Length == 0 ? "ABC" : suggested, MostLetters = 5, Typed = text => _ticker = text.Trim().ToUpperInvariant() });

            page.Heading("3. Your yearly fee");
            page.Add("fee", FeeStepper(house, _fee, fee => { _fee = fee; _feeChosen = true; }));
            page.Text("fee words", FeeWords(house, _fee));

            page.Heading("4. Your own money to start with");
            page.Text("seed words", "Somebody has to be first. Your money buys what goes inside, and you get shares of the ETF for it. You can sell them later like any other share.");
            page.Add("seed", new FieldItem { Label = "Amount in dollars", Value = _seed, Hint = Words.Typed(house.LeastSeed), Numeric = true, MostLetters = 18, Typed = text => _seed = text, Refreshes = true });
            var chips = page.Add("seeds", new ChipsItem());
            Money most = house.Bank - house.LaunchCost;
            void Offer(string label, string spoken, Money amount)
            {
                if (amount < house.LeastSeed || amount > most) return;
                string typed = Words.Typed(Money.FromUnits(amount.Cents / 100));
                PageButton chip = PageButton.Do(label, spoken, () => { _seed = typed; return ""; });
                chip.Selected = _seed == typed;
                chips.Choices.Add(chip);
            }
            Offer("The least", "The least that is needed", house.LeastSeed);
            Offer("$1 million", "1 million dollars", Money.FromUnits(1_000_000));
            Offer("$10 million", "10 million dollars", Money.FromUnits(10_000_000));
            Offer("Half", "Half of what is in the bank", most * Fix.Ratio(1, 2));
            if (chips.Choices.Count == 0) page.Items.Remove(chips);
            bool can = most >= house.LeastSeed;
            page.Text("bank", "You have " + Words.Money(house.Bank) + " in the bank. The exchange and lawyers cost " + Words.Money(house.LaunchCost) + (mix.WhyNot.Length == 0 ? ", and buying what goes inside about " + Words.Percent(mix.Cost, "0.0#") + " of the money." : "."), can ? Tone.Quiet : Tone.Warning);
            if (!house.HasBroker)
            {
                page.Text("no-broker", "You need a brokerage account for your shares of it.", Tone.Warning);
                page.Actions("broker", _kit.Sheet("Open an account", "Open a brokerage account", "money", ButtonStyle.Main));
                return;
            }
            page.Footer.Add(new PageButton("Take it public", "Take your ETF public", () => LaunchAsync(house, suggested), ButtonStyle.Main));
        }

        private async Task<string> LaunchAsync(ManagerView house, string suggested)
        {
            if (_name.Trim().Length == 0) return "Give the ETF a name first.";
            if (!Words.TryMoney(_seed, out Money seed)) return "Choose how much of your own money goes in.";
            Mix mix = Chosen();
            var command = new LaunchEtf(_name.Trim(), _ticker.Length == 0 ? suggested : _ticker, _fee, mix.Way, mix.Listings, mix.Parts, seed);
            return await _kit.AskAsync("launch_etf", async () =>
            {
                CommandResult result = await _kit.SubmitAsync(command);
                if (!result.Accepted) return result.Message;
                Clear();
                ManagerView after = await _kit.Game.GetManagerAsync();
                if (after.Etfs.Count > 0) _kit.Nav.Swap("etf:" + after.Etfs[after.Etfs.Count - 1].Quote.Id);
                return result.Message;
            });
        }

        /// <summary>The first letters of a name with several words, or the beginning of a single word.</summary>
        private static string Suggest(string name)
        {
            var first = new StringBuilder();
            var all = new StringBuilder();
            bool starts = true;
            foreach (char letter in name.ToUpperInvariant())
            {
                bool fits = letter >= 'A' && letter <= 'Z';
                if (fits && starts && first.Length < 5) first.Append(letter);
                if (fits && all.Length < 4) all.Append(letter);
                starts = letter == ' ';
            }
            return first.Length >= 3 ? first.ToString() : all.ToString();
        }

        private static StepperItem FeeStepper(ManagerView house, Fix fee, Action<Fix> set)
        {
            void Move(int way) => set(Fix.Clamp(fee + FeeStep * Fix.FromInt(way), Fix.Zero, house.MostFee));
            return new StepperItem
            {
                Title = "Fee a year", Detail = "Part of all the money in it", Value = Words.Percent(fee, "0.00"),
                Less = PageButton.Do("-", "A lower fee", () => { Move(-1); return ""; }), More = PageButton.Do("+", "A higher fee", () => { Move(1); return ""; }),
            };
        }

        private static string FeeWords(ManagerView house, Fix fee)
        {
            string earns = "Each $1 million in it brings you " + Words.Money(Money.FromUnits(1_000_000) * fee) + " a year. ";
            return earns + (fee > house.UsualFee ? "Buyers are used to " + Words.Percent(house.UsualFee, "0.0#") + ". At a higher fee fewer come, and some leave every month." : fee == house.UsualFee ? "That is what buyers are used to." : "That is cheap, so more people come.");
        }

        // ---- Choosing what goes inside ------------------------------------------------------------------------

        public async Task AddPickAsync(Page page)
        {
            ManagerView house = await _kit.Game.GetManagerAsync();
            page.Title = "What goes inside";
            if (!house.Exists)
            {
                page.Text("none", "Start an asset manager first.");
                return;
            }
            page.Subtitle = _inside.Count + " of up to " + house.MostInside + " chosen";
            page.Add("search", new FieldItem { Hint = "Find a company or a fund", Value = _search, Typed = text => { _search = text; _rows = FirstRows; }, Refreshes = true });
            var chips = page.Add("kinds", new ChipsItem());
            void Chip(string label, string spoken, Pick pick, Sector sector = default)
            {
                PageButton chip = PageButton.Do(label, spoken, () => { _pick = pick; _sector = sector; _rows = FirstRows; return ""; });
                chip.Selected = _pick == pick && (pick != Pick.Sector || _sector == sector);
                chips.Choices.Add(chip);
            }
            Chip("Largest", "The largest companies first", Pick.Largest);
            Chip("Up this year", "Companies that rose most in a year first", Pick.Rising);
            Chip("Dividends", "Companies that pay the most first", Pick.Dividends);
            Chip("Gold and bonds", "Gold and bond funds", Pick.Other);
            foreach (Sector sector in Sectors) Chip(Words.SectorName(sector), "Only companies in " + Words.SectorName(sector).ToLowerInvariant(), Pick.Sector, sector);

            string wanted = _search.Trim();
            List<HoldableView> found = Only(await _kit.Game.GetHoldablesAsync(), one => wanted.Length > 0
                ? one.Quote.Name.IndexOf(wanted, StringComparison.OrdinalIgnoreCase) >= 0 || one.Quote.Ticker.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)
                : _pick == Pick.Other ? one.Quote.Kind != AssetKind.Share : one.Quote.Kind == AssetKind.Share && (_pick != Pick.Sector || one.Quote.Sector == _sector));
            if (_pick == Pick.Rising) found = Sorted(found, one => one.YearChange);
            else if (_pick == Pick.Dividends) found = Sorted(found, one => one.DividendYield);
            if (found.Count == 0) page.Text("nothing", "Nothing on the exchange fits.");
            for (int i = 0; i < Math.Min(_rows, found.Count); i++)
            {
                HoldableView one = found[i];
                bool isIn = _inside.Contains(one.Listing);
                string more = _pick == Pick.Dividends ? "Pays " + Words.Percent(one.DividendYield) + " a year" : Words.KindName(one.Quote) + (one.Quote.Kind == AssetKind.Share ? ", " + Words.Short(one.Quote.Worth) : "");
                page.Add("one " + one.Quote.Id, new RowItem
                {
                    Title = one.Quote.Name, Detail = more, Value = Words.Price(one.Quote.Price), Note = Words.Signed(one.YearChange) + " in a year", NoteTone = Words.ToneOf(one.YearChange), Chosen = isIn,
                    Tap = PageButton.Do(isIn ? "Remove" : "Add", (isIn ? "Take out " : "Add ") + one.Quote.Name, () =>
                    {
                        if (isIn) Remove(one.Listing);
                        else if (_inside.Count >= house.MostInside) return "An ETF can hold at most " + house.MostInside + " different things.";
                        else Add(one.Listing);
                        return "";
                    }),
                });
            }
            if (found.Count > _rows) page.Actions("more", PageButton.Do("Show more", "Show more of the list", () => { _rows += FirstRows; return ""; }));
            page.Footer.Add(PageButton.Do(_inside.Count == 0 ? "Done" : "Done, " + _inside.Count + " chosen", "Done choosing", () =>
            {
                if (_kit.Nav.CanGoBack) _kit.Nav.Back();
                return "";
            }, ButtonStyle.Main));
        }

        // ---- Looking after one --------------------------------------------------------------------------------

        public async Task AddEtfAsync(Page page, string id)
        {
            EtfView? etf = await _kit.Game.GetEtfAsync(id);
            if (etf == null)
            {
                page.Title = "ETF";
                page.Text("gone", "You do not run this ETF any more.");
                page.Actions("open", _kit.Go("See it on the market", "See it on the market", "company:" + id));
                return;
            }
            ManagerView house = await _kit.Game.GetManagerAsync();
            page.Title = etf.Quote.Name;
            page.Subtitle = etf.Quote.Ticker + (etf.Quote.NotOpenYet ? ", starts trading soon" : ", on the exchange since " + etf.Born.Words);
            string time = etf.IsYoung ? " since it began" : " in twelve months";
            page.Add("size", new HeroItem { Label = "Money in it", Value = Words.Money(etf.InAll), Amount = etf.InAll, Change = Words.Signed(etf.Year) + time, ChangeTone = Words.ToneOf(etf.Year), Note = "The whole market: " + Words.Signed(etf.MarketYear) });
            if (etf.Quote.NotOpenYet) page.Add("halt", new CardItem { Title = "Not trading yet", Detail = etf.Quote.Halt });
            if (etf.IsClosing) page.Add("closing", new CardItem { Kind = CardKind.Alert, Title = "This ETF is closing", Detail = "After the next close at 4:00 PM everyone is paid what is inside, and so are you." });
            page.Add("figures", new FiguresItem().Add("From other people", Words.Money(etf.Others)).Add("Yours", Words.Money(etf.Mine)).Add("Price of a share", Words.Price(etf.Quote.Price)).Add("Fees it earned you", Words.Money(etf.Fees)));
            page.Add("market page", new RowItem { Icon = "market", Title = "Its page on the market", Detail = "Price chart, buyers and sellers, and your shares", Tap = _kit.Go("Open", "Open " + etf.Quote.Name + " on the market", "company:" + id) });

            page.Heading("What buyers think");
            page.Add("buyers", new FiguresItem().Add("Came this month", Words.Money(etf.CameThisMonth), null, etf.CameThisMonth > Money.Zero ? Tone.Up : Tone.Normal).Add("Left this month", Words.Money(etf.WentThisMonth), null, etf.WentThisMonth > Money.Zero ? Tone.Down : Tone.Normal)
                .Add("Came last month", Words.Money(etf.CameLastMonth)).Add("Left last month", Words.Money(etf.WentLastMonth)));
            page.Text("think", Thoughts(house, etf), Tone.Normal);

            if (etf.Dates.Count > 2)
            {
                var own = etf.Dollars.ConvertAll(value => (double)value.ToDecimal());
                var market = etf.MarketDollars.ConvertAll(value => (double)value.ToDecimal());
                page.Heading("Against the market");
                page.Add("track", new ChartItem { Draw = (width, height, text) => ChartScreens.Against(etf.Quote.Ticker + " and the whole market", etf.Quote.Ticker, etf.Dates, own, market, width, height, text) });
                page.Text("track words", "With everything that was paid out, and after your fee.");
            }

            page.Heading("Your yearly fee");
            page.Add("fee", new RowItem { Title = Words.Percent(etf.Fee, "0.00") + " a year", Detail = "Brings " + Words.Money(etf.InAll * etf.Fee) + " a year at today's size", Tap = etf.IsClosing ? null : _kit.Sheet("Change", "Change the yearly fee", "etffee:" + id) });

            page.Heading("What is inside", etf.IsClosing ? null : _kit.Go("Change", "Change what is inside", "etfbuild:" + id));
            if (etf.Changes) page.Text("changes", "You changed this. It is bought and sold after the next close at 4:00 PM.", Tone.Warning);
            for (int i = 0; i < Math.Min(InsideShown, etf.Inside.Count); i++) AddPart(page, _kit, etf.Inside[i]);
            if (etf.Inside.Count > InsideShown) page.Text("inside-count", "And " + (etf.Inside.Count - InsideShown) + " more with smaller parts.");
            if (etf.Idle > Fix.Ratio(1, 100)) page.Text("idle", Words.Percent(etf.Idle, "0") + " waits as cash, because your ETFs together may own at most 5% of any company. Add more or larger companies. When more than 20% waits, nobody new joins.", Tone.Warning);
            if (!etf.IsClosing) page.Actions("close", _kit.Risky("close_etf", "End this ETF", "End " + etf.Quote.Name, new CloseEtf(id), ButtonStyle.Quiet));
            page.Text("note", Words.Disclaimer);
        }

        /// <summary>One thing inside an ETF. Cash leads nowhere.</summary>
        public static void AddPart(Page page, ScreenKit kit, FundPart part) => page.Add("inside " + (part.Id.Length == 0 ? "cash" : part.Id), new RowItem
        {
            Title = part.Name, Detail = part.Id.Length == 0 ? "Waits until it can buy more" : "", Value = Words.Percent(part.Share), Meter = Math.Min(1, (double)part.Share.ToDecimal()), Tap = part.Id.Length == 0 ? null : kit.Go("Open", "Open " + part.Name, "company:" + part.Id),
        });

        private static string Thoughts(ManagerView house, EtfView etf)
        {
            Fix ahead = etf.Year - etf.MarketYear;
            string time = etf.IsYoung ? "since it began" : "over twelve months";
            string first = etf.Year == Fix.Zero && etf.MarketYear == Fix.Zero ? "It is brand new, and people look at new ETFs for a few months." : ahead > Fix.Ratio(2, 100) ? "It did better than the whole market " + time + ", and that brings people in." : ahead < Fix.Ratio(-2, 100) ? "It did worse than the whole market " + time + ", and that drives people away." : "It did about as well as the whole market " + time + ".";
            string fee = etf.Fee > house.UsualFee ? " They find your fee high." : etf.Fee < house.UsualFee ? " They like your low fee." : "";
            string next = etf.Quote.NotOpenYet ? " Nobody can buy it before it starts trading." : etf.MonthAhead > Money.Zero ? " If this stays so, about " + Words.Short(etf.MonthAhead) + " more comes in each month." : etf.MonthAhead < Money.Zero ? " If this stays so, about " + Words.Short(Words.Size(etf.MonthAhead)) + " leaves each month." : " Nobody wants to join now.";
            return first + fee + next;
        }

        public async Task AddFeeAsync(Page page, string id)
        {
            EtfView? etf = await _kit.Game.GetEtfAsync(id);
            page.Title = "Yearly fee";
            if (etf == null)
            {
                page.Text("gone", "You do not run this ETF any more.");
                return;
            }
            ManagerView house = await _kit.Game.GetManagerAsync();
            if (_feeOf != id) (_feeOf, _newFee) = (id, etf.Fee);
            page.Subtitle = etf.Quote.Name;
            page.Add("fee", FeeStepper(house, _newFee, fee => _newFee = fee));
            page.Add("earns", new FiguresItem().Add("Brings a year now", Words.Money(etf.InAll * etf.Fee)).Add("With this fee", Words.Money(etf.InAll * _newFee)));
            page.Text("fee words", FeeWords(house, _newFee) + " Whoever buys your business one day counts at most " + Words.Percent(house.UsualFee, "0.0#") + ".");
            page.Footer.Add(new PageButton("Set the fee", "Set the yearly fee of " + etf.Quote.Name, async () =>
            {
                CommandResult result = await _kit.SubmitAsync(new SetEtfFee(id, _newFee));
                if (!result.Accepted) return result.Message;
                _feeOf = "";
                _kit.Nav.CloseSheet();
                return result.Message;
            }, ButtonStyle.Main));
        }
    }
}
