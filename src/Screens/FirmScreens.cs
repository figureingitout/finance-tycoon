using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Goods;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>Private businesses: those for sale, and everything an owner decides.</summary>
    internal sealed class FirmScreens
    {
        private const int ReportsShown = 8;
        private readonly ScreenKit _kit;

        // What is being typed or planned, and for which screen.
        private string _about = "";
        private string _amount = "";
        private string _name = "";
        private string _sort = "";
        private FirmPlan _plan;
        private int _hours = 20;
        private int _count = 1;
        private Fix _share = Fix.Ratio(8, 10);

        /// <summary>The business that pays for another one, or 0 for the player.</summary>
        private int _payer;
        private readonly GroupScreens _groups;

        public FirmScreens(ScreenKit kit, GroupScreens groups)
        {
            _kit = kit;
            _groups = groups;
        }

        public void Reset() => _about = _sort = "";

        /// <summary>Finds the business a screen is about. Writes a sentence and returns null if the player no longer has it.</summary>
        private async Task<FirmView?> FindAsync(Page page, string number, bool own = true)
        {
            FirmView? firm = int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int wanted) ? await _kit.Game.GetFirmAsync(wanted) : null;
            if (firm != null && (firm.Quote.Mine || !own))
            {
                page.Title = firm.Quote.Name;
                return firm;
            }
            page.Title = "Business";
            page.Text("gone", own ? "You do not own this business any more." : "This business is not for sale any more.");
            page.Actions("others", _kit.Go("See others", "See businesses for sale", "firms"));
            return null;
        }

        /// <summary>True the first time a screen opens for something new, so that old input does not stay.</summary>
        private bool IsNew(string about)
        {
            if (_about == about) return false;
            _about = about;
            return true;
        }

        private static string Places(FirmQuote quote) => Words.Count(quote.Sites, quote.Site).Replace("bakerys", "bakeries").Replace("factorys", "factories");
        private static string OfUsual(Fix value) => Words.Percent(value, "0") + " of usual";
        private static Tone ToneOfUsual(Fix value) => value >= Fix.Ratio(95, 100) ? Tone.Normal : value >= Fix.Ratio(80, 100) ? Tone.Quiet : Tone.Warning;

        // ---- Lists ------------------------------------------------------------------------------------------

        /// <summary>The player's own businesses, on the companies tab.</summary>
        public async Task AddOwnAsync(Page page)
        {
            FirmsView firms = await _kit.Game.GetFirmsAsync();
            if (!firms.Exists) return;
            page.Heading("Your businesses");
            List<FirmQuote> asking = firms.Mine.FindAll(firm => firm.Asks);
            if (asking.Count > 1)
            {
                var card = page.Add("asking", new CardItem { Kind = CardKind.Step, Title = asking.Count + " businesses wait for your answer", Detail = "Their managers want to change the plan. Open one to see what." });
                card.Actions.Add(new PageButton("Yes to all", "Say yes to every suggestion", async () =>
                {
                    int done = 0;
                    foreach (FirmQuote firm in asking) if ((await _kit.SubmitAsync(new AnswerFirmIdea(firm.Number, true))).Accepted) done++;
                    return "You said yes to " + Words.Count(done, "suggestion") + ".";
                }));
            }
            foreach (FirmQuote firm in firms.Mine) AddOwnRow(page, _kit, firm);
            bool none = firms.Mine.Count == 0;
            if (none) page.Text("no-firms", "You do not run a business yet. Start one from nothing, or buy a small one. Then set its prices, pay and suppliers, and grow it from there.");
            page.Actions("find", _kit.Go("Start a business", "Start a business from nothing", "founding", none ? ButtonStyle.Main : ButtonStyle.Second), _kit.Go("Buy a business", "See businesses for sale", "firms"));
            if (firms.WorksAbroad) page.Add("firmnations", new RowItem { Icon = "economy", Title = "Business in other countries", Detail = "Taxes, pay and customers in each, and what is for sale there", Tap = _kit.Go("Open", "Compare business in other countries", "firmnations") });
        }

        /// <summary>A business of the player, here and in the portfolio.</summary>
        public static void AddOwnRow(Page page, ScreenKit kit, FirmQuote firm)
        {
            page.Add("firm " + firm.Number, new RowItem
            {
                Icon = firm.Bills > Money.Zero || firm.IsStopped ? "alert" : firm.Asks ? "help" : "", Title = firm.Name, Detail = firm.Kind + (firm.IsAbroad ? " " + firm.Where : "") + " \u00B7 " + Places(firm) + (firm.Holder.Length > 0 ? "\nBelongs to " + firm.Holder : "") + (firm.Bills > Money.Zero ? "\nUnpaid bills: " + Words.Money(firm.Bills) : firm.IsStopped ? "\nOn strike" : firm.Asks ? "\nWaits for your answer" : ""),
                Value = Words.Money(firm.Worth), Note = Words.Money(Words.Size(firm.LastProfit)) + (firm.LastProfit < Money.Zero ? " lost" : " profit") + " last quarter", NoteTone = Words.ToneOf(firm.LastProfit), Tap = kit.Go("Open", "Open " + firm.Name, "firm:" + firm.Number),
            });
        }

        public async Task AddForSaleAsync(Page page)
        {
            page.Title = "Businesses for sale";
            FirmsView firms = await _kit.Game.GetFirmsAsync();
            Money cash = (await _kit.Game.GetPlayerAsync()).Cash;
            page.Text("about", "Each comes with its sites, materials, bank balance and loans. Offers change every few weeks. You have " + Words.Money(cash) + " in the bank.");
            List<FirmQuote> home = firms.ForSale.FindAll(firm => !firm.IsAbroad), abroad = firms.ForSale.FindAll(firm => firm.IsAbroad);
            foreach (FirmQuote firm in home) AddOfferRow(page, _kit, firm);
            if (abroad.Count > 0) page.Heading("In other countries", _kit.Go("Compare", "Compare business in other countries", "firmnations"));
            foreach (FirmQuote firm in abroad) AddOfferRow(page, _kit, firm);
            if (firms.ForSale.Count == 0) page.Text("none", "Nothing is for sale right now. New offers come every few weeks.");
        }

        private static void AddOfferRow(Page page, ScreenKit kit, FirmQuote firm) =>
                page.Add("offer " + firm.Number, new RowItem
                {
                    Title = firm.Name, Detail = firm.Kind + " " + firm.Where + " \u00B7 " + Places(firm), Value = Words.Money(firm.Asking),
                    Note = Words.Money(Words.Size(firm.Profit)) + (firm.Profit < Money.Zero ? " lost" : " profit") + " last year", NoteTone = Words.ToneOf(firm.Profit), Tap = kit.Go("Open", "Open " + firm.Name, "firm:" + firm.Number),
                });

        // ---- Other countries --------------------------------------------------------------------------------

        /// <summary>What business is like in every other country, side by side.</summary>
        public async Task AddNationsAsync(Page page)
        {
            page.Title = "Business in other countries";
            List<FirmNationQuote> all = await _kit.Game.GetFirmNationsAsync();
            if (all.Count == 0)
            {
                page.Text("none", "In this run you can only own businesses at home.");
                return;
            }
            page.Text("about", "You can start or buy a business in each of them. A manager from there runs it, so you do not have to go. Where pay is low, prices and sales are low too. What differs most is the tax, the number of customers and how the country is doing.", Tone.Normal);
            var chips = page.Add("sort", new ChipsItem { Title = "Sort by" });
            foreach ((string id, string label) in new[] { ("", "Name"), ("size", "Most customers"), ("tax", "Lowest tax"), ("pay", "Lowest pay"), ("pace", "Doing best"), ("mine", "Yours") })
            {
                string target = id;
                PageButton chip = PageButton.Do(label, "Sort by " + label.ToLowerInvariant(), () => { _sort = target; return ""; });
                chip.Selected = _sort == id;
                chips.Choices.Add(chip);
            }
            all.Sort((a, b) =>
            {
                int order = _sort == "size" ? b.Size.CompareTo(a.Size) : _sort == "tax" ? a.Tax.CompareTo(b.Tax) : _sort == "pay" ? a.Pay.CompareTo(b.Pay) : _sort == "pace" ? b.Gap.CompareTo(a.Gap) : _sort == "mine" ? b.Mine.CompareTo(a.Mine) : 0;
                return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
            });
            foreach (FirmNationQuote nation in all)
                page.Add("nation " + nation.Id, new RowItem
                {
                    Title = nation.Name, Detail = "Pay " + Words.Percent(nation.Pay, "0") + " and customers " + Words.Percent(nation.Size, "0") + " of home" + (nation.Mine > 0 ? "\n" + Words.Count(nation.Mine, "business").Replace("businesss", "businesses") + " of yours" : ""),
                    Value = Words.Percent(nation.Tax, "0"), Note = "tax on profit", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open business in " + nation.Called, "firmnation:" + nation.Id),
                });
        }

        public async Task AddNationAsync(Page page, string country)
        {
            FirmNationView? found = await _kit.Game.GetFirmNationAsync(country);
            page.Title = "Business in another country";
            if (found == null)
            {
                page.Text("none", "You cannot own a business there.");
                return;
            }
            FirmNationQuote nation = found.Quote;
            page.Title = "Business in " + nation.Called;
            page.Add("figures", new FiguresItem().Add("Tax on profit", Words.Percent(nation.Tax, "0"), _kit.Term("business_abroad")).Add("Pay against home", Words.Percent(nation.Pay, "0"))
                .Add("Customers against home", Words.Percent(nation.Size, "0")).Add("The country now", PaceOf(nation.Gap), null, nation.Gap < Fix.Ratio(-2, 100) ? Tone.Warning : Tone.Normal));
            if (found.Money != null) WorldScreens.AddMoney(page, _kit, found.Money);
            if (found.Mine.Count > 0) page.Heading("Yours");
            foreach (FirmQuote firm in found.Mine) AddOwnRow(page, _kit, firm);
            page.Heading("For sale");
            foreach (FirmQuote firm in found.ForSale) AddOfferRow(page, _kit, firm);
            if (found.ForSale.Count == 0) page.Text("none", "Nobody sells a business there right now. Look again in a few weeks.");
            page.Actions("start", _kit.Go("Start one there", "Start a business in " + nation.Called, "founding:" + nation.Id, ButtonStyle.Main), _kit.Go("See the country", "Open " + nation.Name, "state:" + nation.State));
        }

        private static string PaceOf(Fix gap) => gap < Fix.Ratio(-2, 100) ? "In a slump" : gap < Fix.Ratio(-1, 200) ? "A little slow" : gap > Fix.Ratio(2, 100) ? "Booming" : gap > Fix.Ratio(1, 200) ? "Doing well" : "As usual";

        // ---- One business -----------------------------------------------------------------------------------

        public async Task AddFirmAsync(Page page, string number)
        {
            FirmView? firm = await FindAsync(page, number, false);
            if (firm == null) return;
            page.Subtitle = firm.Quote.Kind + " " + firm.Quote.Where;
            if (firm.Quote.Mine) AddOwned(page, firm);
            else await AddOfferedAsync(page, firm);
        }

        private void AddOwned(Page page, FirmView firm)
        {
            FirmQuote quote = firm.Quote;
            string about = quote.Number.ToString(CultureInfo.InvariantCulture);
            page.Add("worth", new HeroItem
            {
                Label = "What it could sell for", Value = Words.Money(quote.Worth), Change = Words.Money(Words.Size(quote.LastProfit)) + (quote.LastProfit < Money.Zero ? " lost" : " profit") + " last quarter", ChangeTone = Words.ToneOf(quote.LastProfit),
                Note = (quote.Holder.Length > 0 ? "It cost " + quote.Holder + " " : "You paid ") + Words.Money(firm.Basis) + " so far",
            });
            if (quote.Bills > Money.Zero)
            {
                var card = page.Add("bills", new CardItem { Kind = CardKind.Alert, Title = "Unpaid bills: " + Words.Money(quote.Bills), Detail = "If they are still unpaid on " + firm.ClosesOn.Words + ", the business is closed and its things are sold cheaply." + (firm.Guaranteed ? quote.Parent != 0 ? " " + quote.Holder + " guaranteed its loan, so it has to pay what is left of that." : " You guaranteed its loan, so what is left of that becomes your own debt." : "") });
                card.Actions.Add(_kit.Go("Add money", "Put money into the business", "firmmoney:" + about, ButtonStyle.Main));
            }
            if (firm.HasIdea) AddIdea(page, firm, true);
            if (quote.IsStopped)
            {
                var card = page.Add("strike", new CardItem { Kind = CardKind.Alert, Title = "Staff are on strike", Detail = "Nothing is made or sold until " + firm.StoppedUntil.Words + ". Better pay and enough staff keep people content." });
                card.Actions.Add(_kit.Go("Change the plan", "Change the plan", "firmplan:" + about));
            }
            if (quote.Asking > Money.Zero) page.Add("listed", new CardItem { Kind = CardKind.Step, Title = "It is for sale", Detail = "The first buyer who offers at least " + Words.Money(quote.Asking) + " gets it." });

            if (quote.Sites == 0 && firm.Opening.Count > 0) page.Add("not-open", new CardItem { Kind = CardKind.Step, Title = "It opens on " + firm.Opening[0].Words, Detail = "Until then it sells nothing. You can already set prices, pay and suppliers." });
            Fix busy = firm.Reports.Count == 0 ? Fix.Zero : firm.Reports[0].Busy;
            page.Add("figures", new FiguresItem()
                .Add("In its bank account", Words.Money(firm.Cash)).Add("Loan", firm.Debt == Money.Zero ? "None" : Words.Money(firm.Debt), _kit.Term("business_loan"))
                .Add("Busy last quarter", Words.Percent(busy, "0"), _kit.Term("busy")).Add("Quality", OfUsual(firm.Quality), _kit.Term("firm_quality"), ToneOfUsual(firm.Quality))
                .Add("Reputation", OfUsual(firm.Reputation), _kit.Term("firm_reputation"), ToneOfUsual(firm.Reputation)).Add("Mood of the staff", OfUsual(firm.Morale), _kit.Term("morale"), ToneOfUsual(firm.Morale)));

            if (firm.Abroad != null)
            {
                page.Heading("In " + quote.Region, _kit.Go("The country", "Open business in " + quote.Region, "firmnation:" + quote.CountryId));
                page.Add("abroad", new FiguresItem().Add("Tax there", Words.Percent(firm.TaxAbroad, "0") + " of profit", _kit.Term("business_abroad")).Add("Pay against home", Words.Percent(firm.PayAbroad, "0")));
                WorldScreens.AddMoney(page, _kit, firm.Abroad);
            }
            AddCarrying(page, firm);
            page.Heading("Decide");
            Row(page, "firmplan", about, "Prices, pay and spending", firm.Control == PlanControl.Owner ? "Only you decide" : (firm.Manager.Length == 0 ? "Your staff " : firm.Manager + " ") + (firm.Control == PlanControl.Asks ? (firm.Manager.Length == 0 ? "ask" : "asks") + " before a change" : (firm.Manager.Length == 0 ? "adjust" : "adjusts") + " it every quarter"));
            Row(page, "firmboss", about, "Who runs it", firm.Manager.Length > 0 ? firm.Manager + ", " + Words.Money(firm.ManagerPay) + " a year" : "You, " + firm.OwnerHours + " hours a week");
            if (firm.IsCasino) Row(page, "firmtables", about, "Table limits", CasinoScreens.LimitsWords(firm.Limits) + ". How high guests may bet");
            if (firm.IsCasino && quote.Sites > 0 && quote.Parent == 0 && quote.Holder.Length == 0) page.Add("play", new RowItem { Title = "Play here yourself", Detail = "Blackjack, roulette and slot machines", Tap = _kit.Go("Open", "Play at " + quote.Name, "casino:own-" + about) });
            if (firm.Grounds.Count > 0) _groups.AddGrounds(page, firm);
            if (firm.Builds) Row(page, "firmjobs", about, "Building jobs", "Bid for work and see what is going up");
            Row(page, "firmgoods", about, "Materials", firm.Materials.Count == 0 ? "It needs none that are followed" : Words.Count(firm.Materials.Count, "material") + " and what they cost");
            Row(page, "firmsites", about, "Places of work", Places(quote) + (firm.Opening.Count > 0 ? ", " + firm.Opening.Count + " more on the way" : ""));
            Row(page, "firmmoney", about, quote.Holder.Length > 0 || quote.IsAbroad ? "Money and loans" : "Money, loans and tax", "Put in, take out, borrow");
            if (!quote.IsAbroad) Row(page, "gopublic", about, "Go public", "Sell shares of it on the stock market");
            Row(page, "firmsell", about, "Sell, rename or close", "About " + Words.Money(quote.Worth));
            _groups.AddOwning(page, firm);
            AddReports(page, firm);
            page.Text("note", Words.Disclaimer);
        }

        /// <summary>For businesses that carry or keep goods for others: how that trade is going where they are.</summary>
        private void AddCarrying(Page page, FirmView firm)
        {
            if (firm.Carries.Length == 0) return;
            page.Heading(firm.Carries + " " + firm.Quote.Where, _kit.Go("Routes", "Open freight and storage", "freight"));
            var figures = page.Add("carrying", new FiguresItem().Add("Going price", FreightScreens.Against(firm.CarryRate), _kit.Term("freight_price")));
            if (firm.CarryTraffic > Fix.Zero) figures.Add("To carry", OfUsual(firm.CarryTraffic));
            page.Text("carrying-means", firm.CarryTraffic > Fix.Zero ? "It earns the going price. When you send goods or order materials on its routes, it carries them for you." : "It earns the going price, which rises when stores in the region are full.");
        }

        private void Row(Page page, string screen, string number, string title, string detail) =>
            page.Add(screen, new RowItem { Title = title, Detail = detail, Tap = _kit.Go("Open", "Open " + title, screen + ":" + number) });

        private void AddReports(Page page, FirmView firm)
        {
            page.Heading("Results");
            if (firm.Quote.Mine) page.Row("now", "This quarter so far", "Sales " + Words.Money(firm.Current.Sales), Words.Money(firm.Current.BeforeTax) + (firm.Current.BeforeTax < Money.Zero ? "" : " profit"));
            if (firm.Reports.Count > 0)
                page.Add("sheet", new RowItem { Title = "Profit and loss sheet", Detail = "Every line, by quarter or by year", Tap = _kit.Go("Open", "Open the profit and loss sheet", "firmsheet:" + firm.Quote.Number) });
            for (int i = 0; i < Math.Min(ReportsShown, firm.Reports.Count); i++)
            {
                FirmReport q = firm.Reports[i];
                page.Add("results " + q.Year + " " + q.Quarter, new RowItem
                {
                    Title = "Quarter " + q.Quarter + " of " + q.Year, Detail = "Sales " + Words.Money(q.Sales), Value = Words.Money(q.Profit), Note = q.Profit < Money.Zero ? "Loss" : "Profit", NoteTone = Words.ToneOf(q.Profit),
                    Tap = _kit.Sheet("Open", "Open these results", "firmbooks:" + firm.Quote.Number + ":" + q.Year + "-" + q.Quarter),
                });
            }
        }

        private async Task AddOfferedAsync(Page page, FirmView firm)
        {
            FirmQuote quote = firm.Quote;
            page.Add("price", new HeroItem { Label = "Asking price", Value = Words.Money(quote.Asking), Change = Words.Money(Words.Size(quote.Profit)) + (quote.Profit < Money.Zero ? " lost" : " profit") + " last year", ChangeTone = Words.ToneOf(quote.Profit) });
            page.Text("about", firm.About, Tone.Normal);
            page.Add("figures", new FiguresItem()
                .Add("Sales last year", Words.Money(quote.Sales), _kit.Term("sales")).Add("Price to profit", quote.Profit <= Money.Zero ? "No profit" : Words.Times(Fix.Ratio(quote.Asking.Cents, quote.Profit.Cents)), _kit.Term("price_to_profit"))
                .Add("Money that comes with it", Words.Money(firm.Cash)).Add("Loan that comes with it", firm.Debt == Money.Zero ? "None" : Words.Money(firm.Debt) + " at " + Words.Percent(firm.DebtRate), _kit.Term("business_loan"))
                .Add("Places of work", Places(quote)).Add("Staff", Words.Number(firm.Staff))
                .Add("Quality", OfUsual(firm.Quality), _kit.Term("firm_quality"), ToneOfUsual(firm.Quality)).Add("Reputation", OfUsual(firm.Reputation), _kit.Term("firm_reputation"), ToneOfUsual(firm.Reputation)));
            page.Text("boss", firm.Manager.Length > 0 ? firm.Manager + " runs it and stays."
                : quote.IsAbroad ? "The owner runs it alone, without pay. When you buy it, a beginner from there takes over for " + Words.Money(firm.Managers[0].YearlyPay) + " a year. You can hire a better manager any time."
                : "The owner runs it alone, without pay. You would have to pay a manager from " + Words.Money(firm.Managers[0].YearlyPay) + " a year, or run it yourself for about " + firm.HoursNeeded + " hours a week.", Tone.Normal);
            AddCarrying(page, firm);
            if (firm.Materials.Count > 0)
            {
                page.Heading("What it needs");
                foreach (MaterialView material in firm.Materials) AddMaterialRow(page, material);
            }
            AddReports(page, firm);

            page.Heading("Your offer");
            GameDate today = firm.Today;
            if (firm.TalksFrom > today)
            {
                page.Text("talks", "The owner turned down your last offer and will talk again on " + firm.TalksFrom.Words + ".", Tone.Normal);
                return;
            }
            if (IsNew("firm:" + quote.Number))
            {
                _amount = Words.Typed(quote.Asking);
                _payer = 0;
            }
            FirmQuote? payer = await GroupScreens.AddPayersAsync(page, _kit, "Who buys it", _payer, chosen => _payer = chosen, other => other.WhyNoFirms.Length == 0, other => other.WhyNoFirms);
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 14, Typed = text => _amount = text, Refreshes = true });
            var chips = page.Add("amounts", new ChipsItem());
            foreach ((string label, int percent) in new[] { ("Asking price", 100), ("5% less", 95), ("10% less", 90), ("15% less", 85) })
            {
                string typed = Words.Typed(Money.FromUnits((quote.Asking * Fix.Ratio(percent, 100)).Cents / 100));
                PageButton chip = PageButton.Do(label, "Offer " + label, () => { _amount = typed; return ""; });
                chip.Selected = _amount == typed;
                chips.Choices.Add(chip);
            }
            bool good = Words.TryMoney(_amount, out Money amount);
            Money cash = (await _kit.Game.GetPlayerAsync()).Cash;
            GivingScreens.AddWord(page, await _kit.Game.GetGivingAsync(), TrustGroup.Sellers);
            if (good && amount < quote.Asking * GameWorld.FairOffer) page.Text("insult", "An offer this low insults the owner, and other owners hear about it.", Tone.Warning);
            page.Text("fee", "A lawyer and the paperwork cost 2% on top" + (good && amount <= quote.Asking ? ": " + Words.Money(amount + FirmEngine.FeeOn(amount)) + " in all" : "") + (payer == null ? ". You have " + Words.Money(cash) + " in the bank" : "") + ". If you offer too little, the owner stops talking for a few days.");
            page.Footer.Add(new PageButton("Make the offer", "Make the offer for " + quote.Name, async () =>
                good ? await _kit.AskAsync("buy_firm", async () => (await _kit.SubmitAsync(new BuyFirm(quote.Number, amount, _payer))).Message) : Words.BadMoney, ButtonStyle.Main));
        }

        private void AddMaterialRow(Page page, MaterialView material) =>
            page.Add("material " + material.Good, new RowItem
            {
                Title = material.Name, Detail = Words.Percent(material.Share, "0.#") + " of normal sales \u00B7 A " + material.Unit, Value = Words.Money(material.Price), Note = Words.Move(material.MonthChange) + " in a month", NoteTone = Words.ToneOf(material.MonthChange),
                Tap = _kit.Go("Open", "Open " + material.Name, "good:" + material.Good),
            });

        // ---- The plan ---------------------------------------------------------------------------------------

        public async Task AddPlanAsync(Page page, string number)
        {
            FirmView? firm = await FindAsync(page, number);
            if (firm == null) return;
            page.Subtitle = "Prices, pay and spending";
            if (IsNew("firmplan:" + number)) _plan = firm.NextPlan;
            string boss = firm.Manager.Length == 0 ? "your staff" : firm.Manager;
            if (firm.HasIdea) AddIdea(page, firm, false);
            AddControl(_kit, page, firm.Control, boss, firm.Manager.Length == 0, control => new SetFirmControl(firm.Quote.Number, control),
                firm.Control == PlanControl.Manager ? "It changes a little every quarter, and spare cash goes into new places of work." : firm.Control == PlanControl.Asks ? "Every quarter you get a suggestion. Without your yes, everything stays as it is." : "Nothing changes until you change it, and nobody suggests anything.");
            page.Heading("Next quarter");
            Step(page, "price", "Price", "Against what others charge. Lower brings more customers, higher earns more on each.", _plan.Price, 50, 200, value => _plan.Price = value);
            Step(page, "pay", "Pay", "Against the usual for this work. Content staff do better work and do not strike.", _plan.Pay, 60, 200, value => _plan.Pay = value);
            Step(page, "staff", "Staff", "Against the usual number. Too few cannot serve everyone, too many stand around.", _plan.Staff, 40, 130, value => _plan.Staff = value);
            Step(page, "marketing", "Marketing", "Share of sales. Makes the name known over the coming year.", _plan.Marketing, 0, 25, value => _plan.Marketing = value);
            Step(page, "research", "Improving the product", "Share of sales. Raises quality over the coming year.", _plan.Research, 0, 25, value => _plan.Research = value);
            page.Add("stock", new StepperItem
            {
                Title = "Materials in store", Detail = "How many days they should last. More protects against price jumps, but ties up money.", Value = Words.Count(_plan.StockDays, "day"),
                Less = PageButton.Do("Less", "Less material in store", () => { _plan.StockDays = Math.Max(5, _plan.StockDays - 1); return ""; }),
                More = PageButton.Do("More", "More material in store", () => { _plan.StockDays = Math.Min(180, _plan.StockDays + 1); return ""; }),
            });
            Step(page, "payout", firm.Quote.Holder.Length > 0 ? "Paid out to " + firm.Quote.Holder : "Paid out to you", "Share of each quarter's profit. The rest stays in the business.", _plan.Payout, 0, 100, value => _plan.Payout = value);
            if (firm.Reports.Count > 0)
            {
                FirmReport q = firm.Reports[0];
                Fix staff = firm.Plan.Pay * firm.Plan.Staff;
                Money change = q.Wages * (_plan.Pay * _plan.Staff / staff - Fix.One) + q.Sales * (_plan.Marketing + _plan.Research - firm.Plan.Marketing - firm.Plan.Research);
                page.Text("effect", change == Money.Zero ? "Costs stay as they are now." : "If sales stay the same, costs " + (change > Money.Zero ? "rise" : "fall") + " by about " + Words.Money(Money.FromUnits(Words.Size(change).Cents / 100)) + " a quarter. How customers react shows over the following months.", Tone.Normal);
            }
            page.Footer.Add(new PageButton("Use this plan", "Use this plan from next quarter", async () => (await _kit.SubmitAsync(new SetFirmPlan(firm.Quote.Number, _plan, false))).Message, ButtonStyle.Main));
        }

        /// <summary>Who changes the plan: you, the manager after asking, or the manager alone.</summary>
        internal static void AddControl(ScreenKit kit, Page page, PlanControl now, string boss, bool many, Func<PlanControl, Command> choose, string means)
        {
            page.Heading("Who decides");
            var chips = page.Add("control", new ChipsItem());
            string capital = char.ToUpperInvariant(boss[0]) + boss.Substring(1);
            foreach ((PlanControl control, string label) in new[] { (PlanControl.Owner, "Only me"), (PlanControl.Asks, capital + (many ? " ask me" : " asks me")), (PlanControl.Manager, capital + (many ? " decide" : " decides")) })
            {
                PageButton chip = kit.Act(label, "Who decides: " + label, choose(control));
                chip.Selected = now == control;
                chips.Choices.Add(chip);
            }
            page.Text("control-means", means);
        }

        /// <summary>What the manager wants to change, with a yes and a no.</summary>
        private void AddIdea(Page page, FirmView firm, bool link)
        {
            int number = firm.Quote.Number;
            FirmPlan now = firm.NextPlan, idea = firm.Idea;
            var lines = new List<string>();
            void Line(string what, Fix from, Fix to) { if (from != to) lines.Add(what + ": " + Words.Percent(from, "0.#") + " to " + Words.Percent(to, "0.#")); }
            Line("Price", now.Price, idea.Price);
            Line("Pay", now.Pay, idea.Pay);
            Line("Staff", now.Staff, idea.Staff);
            Line("Marketing", now.Marketing, idea.Marketing);
            Line("Improving the product", now.Research, idea.Research);
            Line(firm.Quote.Holder.Length > 0 ? "Paid out to " + firm.Quote.Holder : "Paid out to you", now.Payout, idea.Payout);
            if (firm.IdeaSite) lines.Add("One more " + firm.Quote.Site + " for " + Words.Money(firm.SiteCost));
            var card = page.Add("idea", new CardItem { Kind = CardKind.Step, Title = (firm.Manager.Length == 0 ? "Your staff ask" : firm.Manager + " asks") + " for your yes", Detail = string.Join("\n", lines) });
            card.Actions.Add(_kit.Act("Yes", "Say yes to the new plan", new AnswerFirmIdea(number, true), ButtonStyle.Main));
            card.Actions.Add(_kit.Act("No", "Say no. Everything stays as it is", new AnswerFirmIdea(number, false)));
            if (link) card.Actions.Add(_kit.Go("Change it", "Open the plan to set it yourself", "firmplan:" + number));
        }

        /// <summary>A share that goes up and down by 1%. Holding the button goes faster.</summary>
        internal static void Step(Page page, string key, string title, string detail, Fix value, int low, int high, Action<Fix> set)
        {
            // A manager can leave a share between two steps. The first tap then goes to the nearest whole one.
            decimal percent = value.ToDecimal() * 100;
            int less = (int)Math.Ceiling(percent) - 1, more = (int)Math.Floor(percent) + 1;
            PageButton To(string label, int target) => PageButton.Do(label, label + ": " + title, () => { set(Fix.Ratio(Math.Min(high, Math.Max(low, target)), 100)); return ""; });
            page.Add(key, new StepperItem { Title = title, Detail = detail, Value = Words.Percent(value, "0.#"), Less = To("Less", less), More = To("More", more) });
        }

        // ---- Who runs it ------------------------------------------------------------------------------------

        public async Task AddBossAsync(Page page, string number)
        {
            FirmView? firm = await FindAsync(page, number);
            if (firm == null) return;
            page.Subtitle = "Who runs it";
            page.Add("now", new RowItem { Title = firm.Manager.Length > 0 ? firm.Manager : "You", Detail = firm.Manager.Length > 0 ? Words.Money(firm.ManagerPay) + " a year" : firm.OwnerHours + " of the " + firm.HoursNeeded + " hours a week it needs", Note = "Runs it now", NoteTone = Tone.Quiet, Meter = (double)firm.Skill.ToDecimal() });
            page.Text("skill", "The bar shows how well it is run. Good management wastes less and makes better things." + (firm.Quote.IsAbroad ? "" : " Your own skill grows as you do it, and faster with a course."));
            if (firm.Quote.IsAbroad) page.Text("there", "It is in another country, so somebody from there has to run it.", Tone.Normal);
            else AddOwnHours(page, firm, number);
            page.Heading("Hire a manager");
            foreach (ManagerOffer offer in firm.Managers)
            {
                page.Add("manager " + offer.Level, new RowItem
                {
                    Title = offer.Words, Detail = Words.Money(offer.YearlyPay) + " a year", Meter = (double)offer.Skill.ToDecimal(), Tap = _kit.Act("Hire", "Hire a manager: " + offer.Words, new SetFirmBoss(firm.Quote.Number, offer.Level, 0)),
                });
            }
            page.Text("replace", "A new manager takes the place of whoever runs it now.");
        }

        private void AddOwnHours(Page page, FirmView firm, string number)
        {
            page.Heading("Run it yourself");
            if (IsNew("firmboss:" + number)) _hours = Math.Min(60, firm.OwnerHours > 0 ? firm.OwnerHours : firm.HoursNeeded);
            page.Add("hours", new StepperItem
            {
                Title = "Your hours each week", Detail = "It needs about " + firm.HoursNeeded + ". You have " + firm.FreeHours + " free.", Value = Words.Count(_hours, "hour"),
                Less = PageButton.Do("Less", "Fewer hours", () => { _hours = Math.Max(0, _hours - 1); return ""; }), More = PageButton.Do("More", "More hours", () => { _hours = Math.Min(60, _hours + 1); return ""; }),
            });
            page.Actions("self", _kit.Act("Run it myself", "Run it yourself for " + _hours + " hours a week", new SetFirmBoss(firm.Quote.Number, 0, _hours), ButtonStyle.Main));
        }

        // ---- Money ------------------------------------------------------------------------------------------

        public async Task AddMoneyAsync(Page page, string number)
        {
            FirmView? firm = await FindAsync(page, number);
            if (firm == null) return;
            int id = firm.Quote.Number;
            string holder = firm.Quote.Holder;
            page.Subtitle = holder.Length > 0 || firm.Quote.IsAbroad ? "Money and loans" : "Money, loans and tax";
            page.Add("cash", new HeroItem { Label = "In its bank account", Value = Words.Money(firm.Cash), Note = firm.DailyCosts <= Money.Zero ? "" : "It spends about " + Words.Money(firm.DailyCosts * Fix.FromInt(30)) + " a month" });
            if (IsNew("firmmoney:" + number)) _amount = "1000";
            page.Add("amount", new FieldItem { Label = "Amount in dollars", Value = _amount, Hint = "0", Numeric = true, MostLetters = 14, Typed = text => _amount = text });
            page.Actions("move", Typed("Put in", "Put this amount into the business", amount => new MoveFirmMoney(id, amount, true), ButtonStyle.Main), Typed("Take out", "Take this amount out of the business", amount => new MoveFirmMoney(id, amount, false)));
            if (firm.MostOut < firm.Cash) page.Text("most-out", firm.MostOut > Money.Zero ? "At most " + Words.Money(firm.MostOut) + " can be taken out now, so that its debts stay covered." : "Nothing can be taken out now, because its debts come first.");
            page.Text("free", holder.Length > 0 ? "The money comes from " + holder + " and goes back there. Moving it is not taxed." : firm.FreeOfTax > Money.Zero ? "You can take out " + Words.Money(firm.FreeOfTax) + " without tax, because you put it in or have already paid tax on it. The rest counts as a dividend." : "What you take out counts as a dividend, and you pay tax on it.");

            page.Heading("Loan", _kit.Term("business_loan"));
            bool first = firm.Emergency == Money.Zero;
            if (firm.Debt > Money.Zero)
            {
                page.Add("loan", new FiguresItem().Add("Still owed", Words.Money(firm.Debt)).Add("Interest", Words.Percent(firm.DebtRate) + " a year", _kit.Term("interest_rate")).Add("Paid back each month", Words.Money(firm.Payment)).Add(firm.Quote.Parent != 0 ? "Guarantee by its owner" : "Your guarantee", firm.Guaranteed ? "Yes" : "No", _kit.Term("guarantee")));
                if (first) page.Actions("repay", Typed("Pay back", "Pay back this amount of the loan", amount => new RepayFirmLoan(id, amount)));
            }
            if (firm.Emergency > Money.Zero)
            {
                page.Add("reserve-loan", new FiguresItem().Add("Owed to the Central Bank", Words.Money(firm.Emergency), _kit.Term("last_lender")).Add("Interest", Words.Percent(firm.EmergencyRate) + " a year", _kit.Term("interest_rate")).Add("Paid back each month", Words.Money(firm.EmergencyPayment)));
                page.Actions("reserve-repay", Typed("Pay back the Central Bank", "Pay back this amount to the Central Bank", amount => new RepayFirmLoan(id, amount)));
                page.Text("reserve-means", "Until this is repaid you cannot take money out. It is paid back before any other loan.");
            }
            page.Text("most", firm.GuaranteedLoan.Most <= Money.Zero ? "No lender would give it more right now. They look at its profit, its property and its unpaid bills."
                : "Lenders would give it up to " + Words.Money(firm.Loan.Most) + " at " + Words.Percent(firm.Loan.Rate) + " a year" + (firm.CanGuarantee ? ", or up to " + Words.Money(firm.GuaranteedLoan.Most) + " at " + Words.Percent(firm.GuaranteedLoan.Rate) + " if " + (firm.Quote.Parent != 0 ? holder + " guarantees" : "you guarantee") + " it" : "") + ". It is paid back over seven years.", Tone.Normal);
            if (firm.GuaranteedLoan.Most > Money.Zero)
            {
                ButtonsItem borrow = page.Actions("borrow", Typed("Borrow", "Borrow this amount for the business", amount => new BorrowForFirm(id, amount, false)));
                if (firm.CanGuarantee)
                {
                    borrow.All.Add(new PageButton(firm.Quote.Parent != 0 ? "Borrow with its owner's guarantee" : "Borrow with my guarantee", firm.Quote.Parent != 0 ? "Borrow this amount, guaranteed by " + holder : "Borrow this amount and guarantee it yourself", () => Words.TryMoney(_amount, out Money amount)
                        ? _kit.AskAsync(firm.Quote.Parent != 0 ? "guarantee_group" : "guarantee", async () => (await _kit.SubmitAsync(new BorrowForFirm(id, amount, true))).Message) : Task.FromResult(Words.BadMoney)));
                }
            }

            if (!firm.Quote.IsAbroad) page.Add("reserve", new RowItem { Title = "Ask the Central Bank", Detail = "A last resort when no lender helps", Tap = _kit.Sheet("Ask", "Ask the Central Bank for a loan", "askreserve:firm:" + number) });

            page.Heading("Tax on its profit", _kit.Term(firm.Quote.IsAbroad ? "business_abroad" : "business_tax"));
            if (firm.Quote.IsAbroad)
            {
                page.Text("tax-means", "It pays " + Words.Percent(firm.TaxAbroad, "0") + " of its profit to " + TradeCountry.NameIn(firm.Quote.Region) + ". " + (firm.Quote.Parent != 0 ? "What it pays out to " + holder + " is not taxed again on the way." : holder.Length > 0 ? "What it pays out goes to the trust." : "What it pays out to you is taxed at home as a dividend."));
                return;
            }
            if (holder.Length > 0)
            {
                page.Text("tax-means", "It pays tax on its profit itself. " + (firm.Quote.Parent != 0 ? "What it pays out to " + holder + " is not taxed again on the way." : "What it pays out goes to the trust."));
                return;
            }
            var tax = page.Add("tax", new ChipsItem());
            foreach ((string label, bool passes) in new[] { ("The business pays", false), ("I pay", true) })
            {
                PageButton chip = _kit.Act(label, "Tax on its profit: " + label, new SetFirmTax(id, passes));
                chip.Selected = firm.PassesNextYear == passes;
                tax.Choices.Add(chip);
            }
            page.Text("tax-means", firm.PassesNextYear ? "Its profit counts as your own income, whether you take it out or not. Taking it out is then free. A loss lowers your other tax."
                : "It pays tax on its profit first. What it pays out to you is taxed again as a dividend. This is often better if the profit stays in the business.");
            if (firm.PassesNextYear != firm.PassesThrough) page.Text("tax-from", "This starts in January.");
        }

        /// <summary>A button that uses the typed amount.</summary>
        private PageButton Typed(string label, string spoken, Func<Money, Command> command, ButtonStyle style = ButtonStyle.Second) =>
            new PageButton(label, spoken, async () => Words.TryMoney(_amount, out Money amount) ? (await _kit.SubmitAsync(command(amount))).Message : Words.BadMoney, style);

        // ---- Materials --------------------------------------------------------------------------------------

        public async Task AddMaterialsAsync(Page page, string number)
        {
            FirmView? firm = await FindAsync(page, number);
            if (firm == null) return;
            int id = firm.Quote.Number;
            page.Subtitle = "Materials";
            page.Text("about", (firm.Quote.IsAbroad ? "It buys where it is, at the day's price there. You can buy ahead when something is cheap, or fix a price with a supplier." : "The store is refilled at the day's price. You can buy ahead when something is cheap, order it from another region, or fix a price with a supplier.") + " The business has room for 60 days of each. More than that costs rent.");
            if (firm.ExtraRoom > Money.Zero) page.Row("extra-room", "Rent for large stores", "For what is above 60 days", Words.Money(firm.ExtraRoom) + " a month");
            if (firm.Loads.Count > 0)
            {
                page.Heading("On the way", _kit.Go("Routes", "Open freight and storage", "freight"));
                foreach (LoadView load in firm.Loads) FreightScreens.AddLoad(page, _kit, load, firm.Today);
            }
            if (firm.Materials.Count == 0) page.Text("none", "It needs none that are followed one by one.");
            else
            {
                page.Heading("How much a fixed price covers", _kit.Term("supply_contract"));
                var shares = page.Add("share", new ChipsItem());
                foreach (int percent in new[] { 50, 80, 100 })
                {
                    PageButton chip = PageButton.Do(percent + "%", "Cover " + percent + "% of the usual need", () => { _share = Fix.Ratio(percent, 100); return ""; });
                    chip.Selected = _share == Fix.Ratio(percent, 100);
                    shares.Choices.Add(chip);
                }
            }
            foreach (MaterialView material in firm.Materials)
            {
                page.Heading(material.Name, _kit.Go("Prices", "Open " + material.Name, "good:" + material.Good));
                page.Add("material " + material.Good, new RowItem
                {
                    Title = "Today's price", Detail = "A " + material.Unit + " " + firm.Quote.Where, Value = Words.Money(material.Price), Note = Words.Move(material.MonthChange) + " in a month", NoteTone = Words.ToneOf(material.MonthChange),
                });
                page.Add("store " + material.Good, new RowItem
                {
                    Title = "In store for " + Words.Count(material.Days, "day"), Detail = "Cost " + Words.Money(material.InStore) + (material.DaysComing > 0 ? "\n" + Words.Count(material.DaysComing, "more day") + " on the way" : ""),
                    Tap = _kit.Act("Buy 30 days for " + Words.Money(material.MonthCost), "Buy 30 more days of " + material.Name + " for " + Words.Money(material.MonthCost), new StockUp(id, material.Good, 30)),
                });
                if (material.CanOrder) page.Add("order " + material.Good, new RowItem { Icon = "freight", Title = "Order from somewhere else", Detail = "Compare other regions and countries, with the trip", Tap = _kit.Go("Compare", "Order " + material.Name + " from somewhere else", "firmorder:" + number + ":" + material.Good) });
                if (material.HasContract)
                {
                    page.Row("contract " + material.Good, "Fixed price", "Until " + material.ContractUntil.Words, Words.Money(material.ContractPrice));
                    continue;
                }
                var offers = page.Add("contracts " + material.Good, new ButtonsItem());
                foreach ((int months, Money price) in material.Offers)
                    offers.All.Add(_kit.Act(Words.Money(price) + " for " + months + " months", "Fix the price of " + material.Name + " at " + Words.Money(price) + " for " + months + " months", new SignContract(id, material.Good, months, _share)));
            }
        }

        // ---- Places of work ---------------------------------------------------------------------------------

        public async Task AddSitesAsync(Page page, string number)
        {
            FirmView? firm = await FindAsync(page, number);
            if (firm == null) return;
            int id = firm.Quote.Number;
            page.Subtitle = "Places of work";
            page.Add("figures", new FiguresItem().Add("Open now", Places(firm.Quote)).Add("Staff", Words.Number(firm.Staff)).Add("Busy last quarter", firm.Reports.Count == 0 ? "-" : Words.Percent(firm.Reports[0].Busy, "0"), _kit.Term("busy")).Add("In its bank account", Words.Money(firm.Cash)));
            for (int i = 0; i < firm.Opening.Count; i++) page.Row("opening " + i, "A new " + firm.Quote.Site, "Opens " + Words.Until(firm.Opening[i], firm.Today));
            page.Heading("Open more");
            if (IsNew("firmsites:" + number)) _count = 1;
            page.Text("grow", "New places need some months to become known. Opening them only pays if the ones you have are busy.");
            page.Add("count", new StepperItem
            {
                Title = "How many", Detail = Words.Money(firm.SiteCost) + " each, open after " + firm.DaysToOpen + " days", Value = Words.Number(_count),
                Less = PageButton.Do("Less", "Fewer", () => { _count = Math.Max(1, _count - 1); return ""; }), More = PageButton.Do("More", "More", () => { _count = Math.Min(500, _count + 1); return ""; }),
            });
            page.Actions("open", _kit.Act("Open for " + Words.Money(firm.SiteCost * Fix.FromInt(_count)), "Open " + _count + " more for " + Words.Money(firm.SiteCost * Fix.FromInt(_count)), new OpenFirmSites(id, _count), ButtonStyle.Main));
            page.Heading("Close one");
            page.Text("close-means", "Its machines bring about half of what they are worth. Rent and wages for it stop at once.");
            page.Actions("close", _kit.Risky("close_site", "Close one", "Close one " + firm.Quote.Site, new CloseFirmSite(id)));
        }

        // ---- Selling ----------------------------------------------------------------------------------------

        public async Task AddSellAsync(Page page, string number)
        {
            FirmView? firm = await FindAsync(page, number);
            if (firm == null) return;
            int id = firm.Quote.Number;
            string here = "firmsell:" + number;
            page.Subtitle = "Sell, rename or close";
            page.Add("worth", new HeroItem { Label = "What it could sell for", Value = Words.Money(firm.Quote.Worth), Note = (firm.Quote.Holder.Length > 0 ? "It cost " + firm.Quote.Holder + " " : "You paid ") + Words.Money(firm.Basis) + " so far" });
            if (firm.GroupHasShares) page.Text("has-shares", "It owns shares, funds or bonds, or a business of its own does. Sell those first. Then it can be sold or closed.", Tone.Warning);
            if (firm.Owned.Count > 0) page.Text("has-firms", "The businesses it owns go with it. To keep one, take it out first.", Tone.Warning);
            if (firm.Quote.Holder.Length > 0) page.Text("goes-to", "The money goes to " + firm.Quote.Holder + ".");
            if (IsNew(here))
            {
                _amount = Words.Typed(firm.Quote.Asking > Money.Zero ? firm.Quote.Asking : Money.FromUnits(firm.Quote.Worth.Cents / 100));
                _name = firm.Quote.Name;
            }
            page.Heading("Find a buyer");
            page.Text("how", "Buyers look at it every week or two. Most offer a little less than it is worth. The first one who reaches your lowest price gets it.");
            page.Add("amount", new FieldItem { Label = "Your lowest price", Value = _amount, Hint = "0", Numeric = true, MostLetters = 14, Typed = text => _amount = text });
            ButtonsItem offer = page.Actions("offer", Typed(firm.Quote.Asking > Money.Zero ? "Change the price" : "Put it up for sale", "Put it up for sale at this price", amount => new OfferFirm(id, amount), ButtonStyle.Main));
            if (firm.Quote.Asking > Money.Zero) offer.All.Add(_kit.Act("Stop selling", "Take it off the market", new OfferFirm(id, Money.Zero)));

            page.Heading("Sell it today");
            page.Text("quick", firm.QuickPrice > Money.Zero ? "Someone would take it right away for " + Words.Money(firm.QuickPrice) + "." : "Nobody would pay anything for it right now.");
            if (firm.QuickPrice > Money.Zero) page.Actions("sell", Ending("sell_firm", "Sell for " + Words.Money(firm.QuickPrice), "Sell it today for " + Words.Money(firm.QuickPrice), new SellFirm(id), here));

            page.Heading("Name");
            page.Add("name", new FieldItem { Label = "Name", Value = _name, Hint = "2 to 32 letters", MostLetters = 32, Typed = text => _name = text });
            page.Actions("rename", new PageButton("Rename", "Give it this name", async () => (await _kit.SubmitAsync(new RenameFirm(id, _name))).Message));

            page.Heading("Close it for good");
            page.Text("close-means", "Everything is sold for part of its worth, debts are paid first, and " + (firm.Quote.Holder.Length > 0 ? firm.Quote.Holder + " gets" : "you get") + " the rest. Selling is nearly always better.");
            page.Actions("close", Ending("close_firm", "Close the business", "Close the business for good", new CloseFirm(id), here, ButtonStyle.Quiet));
        }

        /// <summary>A button after which the business is gone. It asks first, then leads back to the list.</summary>
        private PageButton Ending(string warning, string label, string spoken, Command command, string here, ButtonStyle style = ButtonStyle.Second) =>
            new PageButton(label, spoken, () => _kit.AskAsync(warning, async () =>
            {
                CommandResult result = await _kit.SubmitAsync(command);
                if (result.Accepted && _kit.Nav.Here == here) _kit.Nav.Go("companies");
                return result.Message;
            }), style);

        // ---- Results ----------------------------------------------------------------------------------------

        /// <summary>One quarter's books, on a sheet.</summary>
        public async Task AddSheetAsync(Page page, string number, SheetScreens sheets)
        {
            FirmView? firm = await FindAsync(page, number, false);
            if (firm != null) sheets.AddFirm(page, firm);
        }

        public async Task AddBooksAsync(Page page, string about)
        {
            string[] parts = about.Split(':');
            FirmView? firm = await FindAsync(page, parts[0], false);
            if (firm == null) return;
            FirmReport? q = firm.Reports.Find(item => item.Year + "-" + item.Quarter == parts[1]);
            if (q == null)
            {
                page.Text("gone", "These results are too old to be kept.");
                return;
            }
            page.Subtitle = "Quarter " + q.Quarter + " of " + q.Year;
            page.Heading("Sales and profit");
            page.Add("profit", new FiguresItem().Add("Sales", Words.Money(q.Sales), _kit.Term("sales")).Add("Costs", Words.Money(q.Costs)).Add("Interest", Words.Money(q.Interest)).Add("Tax", Words.Money(q.Tax)).Add(q.Profit < Money.Zero ? "Loss" : "Profit", Words.Money(Words.Size(q.Profit)), _kit.Term("profit"), Words.ToneOf(q.Profit)).Add("Busy", Words.Percent(q.Busy, "0"), _kit.Term("busy")));
            page.Heading("Where the sales went");
            var costs = page.Add("costs", new FiguresItem().Add("Materials", Words.Money(q.Goods)).Add("Other wares and parts", Words.Money(q.OtherMaterials)).Add("Wages", Words.Money(q.Wages)).Add("Manager", Words.Money(q.Manager)).Add("Rent and energy", Words.Money(q.Rent))
                .Add("Marketing", Words.Money(q.Marketing)).Add("Improving the product", Words.Money(q.Research)).Add("Wear and tear", Words.Money(q.Wear), _kit.Term("wear")));
            if (q.OneTime != Money.Zero) costs.Add("One-time losses", Words.Money(q.OneTime));
            if (q.FromInvestments != Money.Zero || q.Dividends != Money.Zero || q.FromOwned != Money.Zero)
            {
                page.Heading("From what it owns");
                page.Add("from", new FiguresItem().Add("Dividends and interest", Words.Money(q.Dividends)).Add(q.Gains < Money.Zero ? "Lost on what it sold" : "Gained on what it sold", Words.Money(Words.Size(q.Gains)), null, Words.ToneOf(q.Gains)).Add("Paid by its businesses", Words.Money(q.FromOwned)));
            }
            page.Heading("Cash");
            string who = firm.Quote.Holder.Length > 0 || !firm.Quote.Mine ? "its owner" : "you";
            var flows = page.Add("cash", new FiguresItem().Add("Put into the store", Words.Money(q.AddedStock)).Add("Spent on sites and machines", Words.Money(q.Invested)).Add("Borrowed, less paid back", Words.Money(q.Borrowed))
                .Add("Put in by " + who, Words.Money(q.PaidIn)).Add("Paid out to " + who, Words.Money(q.PaidOut)));
            if (q.AddedInvestments != Money.Zero) flows.Add(q.AddedInvestments < Money.Zero ? "Back from investments" : "Put into investments", Words.Money(Words.Size(q.AddedInvestments)));
            flows.Add("Change in cash", Words.Money(Words.Size(q.CashChange)), null, Words.ToneOf(q.CashChange));
            page.Heading("What it has and owes");
            var balance = page.Add("balance", new FiguresItem().Add("Cash", Words.Money(q.Cash)).Add("Materials", Words.Money(q.Stock)).Add("Sites and machines", Words.Money(q.Property)));
            if (q.Investments != Money.Zero) balance.Add("Shares and businesses, at cost", Words.Money(q.Investments));
            balance.Add("Loan", Words.Money(q.Debt)).Add("Unpaid bills", Words.Money(q.Bills)).Add("Left for the owner", Words.Money(q.Equity));
        }
    }
}
