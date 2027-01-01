using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;
using Tycoon.Sim.Goods;
using Tycoon.Sim.Life;
using Tycoon.Sim.World;

namespace Tycoon.Screens
{
    /// <summary>States, trips, moving to another city, and offices in other states.</summary>
    internal sealed class StateScreens
    {
        private readonly ScreenKit _kit;
        private string _sort = "";
        private bool _abroad;
        private int _nights = 2;
        private TripWay _way = TripWay.Fly;

        public StateScreens(ScreenKit kit) { _kit = kit; }

        public void Reset()
        {
            _sort = "";
            _abroad = false;
            _nights = 2;
            _way = TripWay.Fly;
        }

        private static int Number(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : -1;
        internal static string Tax(Fix rate) => rate == Fix.Zero ? "None" : Words.Percent(rate, "0.0#");

        // ---- States -----------------------------------------------------------------------------------------

        private static readonly (string Id, string Label)[] StateSorts = { ("", "Name"), ("income", "Lowest income tax"), ("property", "Lowest property tax"), ("mine", "Yours") };

        public async Task AddStatesAsync(Page page)
        {
            page.Title = "All states";
            CountryView country = await _kit.Game.GetCountryAsync();
            var chips = page.Add("sort", new ChipsItem { Title = "Sort by" });
            foreach ((string id, string label) in StateSorts)
            {
                string target = id;
                PageButton chip = PageButton.Do(label, "Sort by " + label.ToLowerInvariant(), () => { _sort = target; return ""; });
                chip.Selected = _sort == id;
                chips.Choices.Add(chip);
            }
            List<StateView> states = country.AtHome;
            states.Sort((a, b) =>
            {
                int order = _sort == "income" ? a.IncomeTax.CompareTo(b.IncomeTax) : _sort == "property" ? a.PropertyTax.CompareTo(b.PropertyTax) : _sort == "mine" ? Yours(b).CompareTo(Yours(a)) : 0;
                return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
            });
            foreach (StateView state in states)
            {
                var names = new List<string>();
                foreach (int city in state.Cities) names.Add(country.Cities[city].Name);
                page.Add("state " + state.Index, new RowItem
                {
                    Title = state.Name, Detail = string.Join(", ", names) + "\nProperty tax " + Tax(state.PropertyTax) + " a year" + (state.Mine > 0 ? "\n" + Words.Count(state.Mine, "lot") + " of yours" : "") + (state.HasOffice ? "\nYou have an office here" : ""),
                    Value = Tax(state.IncomeTax), Note = "income tax", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open " + state.Name, "state:" + state.Index),
                });
            }
        }

        internal static int Yours(StateView state) => state.Mine * 2 + (state.HasOffice ? 1 : 0);

        public async Task AddStateAsync(Page page, string about)
        {
            CountryView country = await _kit.Game.GetCountryAsync();
            int index = Number(about);
            if (index < 0 || index >= country.States.Count)
            {
                page.Title = "State";
                page.Text("none", "There is no such place.");
                return;
            }
            StateView state = country.States[index];
            page.Title = state.Name;
            var facts = new List<string>();
            if (state.Mine > 0) facts.Add(Words.Count(state.Mine, "lot") + " of yours");
            if (country.Cities[country.Home].State == index) facts.Add("You live here");
            else if (country.Now >= 0 && country.Cities[country.Now].State == index) facts.Add("You are here now");
            page.Subtitle = string.Join(", ", facts);
            page.Add("map", new MapItem { Scene = CountryMap.State(country, state, city => _kit.Go("Open", "Open " + city.Name, "city:" + city.Index)) });
            NationView? nation = state.Abroad;
            if (nation != null)
            {
                page.Text("about", nation.About, Tone.Normal);
                WorldScreens.AddMoney(page, _kit, nation);
                WorldScreens.AddTaxes(page, _kit, nation, state.PropertyTax);
            }
            else page.Add("taxes", new FiguresItem().Add("Income tax", Tax(state.IncomeTax), _kit.Term("state_tax")).Add("Property tax a year", Tax(state.PropertyTax), _kit.Term("property_tax")));
            page.Heading(state.Cities.Count == 1 ? "City" : "Cities");
            foreach (int city in state.Cities) AddCityRow(page, _kit, country.Cities[city]);

            if (nation != null)
            {
                FirmNationView? firms = await _kit.Game.GetFirmNationAsync(state.Id);
                if (firms != null)
                {
                    page.Heading("Business there");
                    page.Add("firmnation", new RowItem
                    {
                        Icon = "companies", Title = "Own a business in " + firms.Quote.Called, Detail = firms.Mine.Count > 0 ? "You have " + Words.Number(firms.Mine.Count) + " here, and " + Words.Number(firms.ForSale.Count) + " for sale" : "Start one or buy one. Pay is " + Words.Percent(firms.Quote.Pay, "0") + " of home",
                        Value = Words.Percent(firms.Quote.Tax, "0"), Note = "tax on profit", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open business in " + firms.Quote.Called, "firmnation:" + state.Id),
                    });
                }
                await TradeScreens.AddToNationAsync(page, _kit, state);
            }
            EstateView estate = await _kit.Game.GetEstateAsync();
            page.Heading("What you can do here");
            TravelView travel = await _kit.Game.GetTravelAsync();
            AddTravelRow(page, travel, country.Cities[state.Cities[0]], state.Cities.Count > 1);
            page.Add("office", new RowItem
            {
                Icon = "companies", Title = "Your office", Detail = state.HasOffice ? "The people who work for you in " + TradeCountry.NameIn(state.Name) : "Hire people who bid, bargain and look after buildings for you", Value = state.HasOffice ? "Open" : "None", Tap = _kit.Go("Open", "Open your office in " + state.Name, "office:" + index),
            });
            int auctions = estate.Auctions.FindAll(lot => lot.State == index).Count;
            page.Add("auctions", new RowItem { Icon = "orders", Title = "Auctions here", Detail = auctions == 0 ? "None right now" : "Banks sell buildings whose owners stopped paying", Value = Words.Number(auctions), Tap = _kit.Go("Open", "Open auctions", "auctions") });
            List<LotQuote> mine = estate.Mine.FindAll(lot => lot.State == index);
            if (mine.Count == 0) return;
            page.Heading("Yours here");
            foreach (LotQuote lot in mine) EstateScreens.AddOwnRow(page, _kit, lot);
        }

        public static void AddCityRow(Page page, ScreenKit kit, CityQuote city) => page.Add("city " + city.Index, new RowItem
        {
            Title = city.IsAbroad ? city.Place : city.Name, Detail = "Homes " + Words.Short(city.HomePrice) + " a square foot\nRent yield " + Words.Percent(city.HomeYield) + (city.Mine > 0 ? " \u00B7 " + Words.Count(city.Mine, "lot") + " of yours" : ""),
            Value = city.IsAbroad ? "" : city.StateId, Note = Words.Move(city.YearChange) + " in a year", NoteTone = Words.ToneOf(city.YearChange), Tap = kit.Go("Open", "Open " + city.Place, "city:" + city.Index),
        });

        private void AddTravelRow(Page page, TravelView travel, CityQuote city, bool many)
        {
            if (travel.Now >= 0 && travel.Now == city.Index && !many) page.Add("travel", new RowItem { Icon = "freight", Title = travel.IsAway ? "You are here" : "You live here", Detail = travel.IsAway ? "Until " + travel.Leaves.Words : "You can bid at auctions and meet owners all around", Tap = travel.IsAway ? _kit.Go("Open", "Open your trip", "travel") : null });
            else page.Add("travel", new RowItem { Icon = "freight", Title = "Travel here", Detail = "To bid at auctions and meet owners yourself", Tap = travel.IsAway && travel.Now < 0 || many ? _kit.Go("Open", "Open travel", "travel") : _kit.Sheet("Plan", "Plan a trip to " + city.Place, "trip:" + city.Index) });
        }

        // ---- What a city page says about living there and going there ---------------------------------------

        public async Task AddToCityAsync(Page page, CityView city)
        {
            CityLifeView life = city.Life;
            TravelView travel = await _kit.Game.GetTravelAsync();
            if (city.Abroad != null)
            {
                page.Heading("Owning something here");
                WorldScreens.AddMoney(page, _kit, city.Abroad);
                WorldScreens.AddTaxes(page, _kit, city.Abroad, life.PropertyTaxThere);
                AddTravelRow(page, travel, city.Quote, false);
                page.Add("state", new RowItem { Icon = "economy", Title = city.Quote.StateName, Detail = "Its other cities, auctions and your office there", Tap = _kit.Go("Open", "Open " + city.Quote.StateName, "state:" + city.Quote.State) });
                return;
            }
            page.Heading("Living here");
            page.Add("living", new FiguresItem().Add("Rent", Against(city.Quote.Rent), _kit.Term("city_life")).Add("Other prices", Against(city.Quote.Prices)).Add("Pay", Against(city.Quote.Pay))
                .Add("State income tax", Tax(life.IncomeTaxThere), _kit.Term("state_tax")).Add("Property tax a year", Tax(life.PropertyTaxThere), _kit.Term("property_tax")));
            if (life.IsHome) page.Row("move", "You live here", "");
            else page.Add("move", new RowItem { Icon = "property", Title = "Move here", Detail = "See what would change for you", Value = life.MoveCost <= Money.Zero ? "Free" : Words.Money(life.MoveCost), Tap = _kit.Sheet("Look", "See what moving to " + city.Quote.Place + " would change", "move:" + city.Quote.Index) });
            if (!life.IsHome || travel.IsAway) AddTravelRow(page, travel, city.Quote, false);
            page.Add("state", new RowItem { Icon = "economy", Title = city.Quote.StateName, Detail = "Taxes, other cities and your office there", Tap = _kit.Go("Open", "Open " + city.Quote.StateName, "state:" + city.Quote.State) });
        }

        /// <summary>A level compared with the country, such as "12% above usual".</summary>
        internal static string Against(Fix level)
        {
            Fix part = level - Fix.One;
            string words = Words.Percent(part < Fix.Zero ? -part : part, "0");
            return words == "0%" ? "As usual" : words + (part < Fix.Zero ? " below usual" : " above usual");
        }

        // ---- Moving -----------------------------------------------------------------------------------------

        public async Task AddMoveAsync(Page page, string about)
        {
            CityView? city = await _kit.Game.GetCityAsync(Number(about));
            page.Title = "Move";
            if (city == null)
            {
                page.Text("none", "There is no such city.");
                return;
            }
            CityLifeView life = city.Life;
            page.Title = "Move to " + city.Quote.Name;
            page.Subtitle = "You live in " + life.HomePlace;
            if (life.IsHome)
            {
                page.Text("home", "You live here now.", Tone.Normal);
                page.Actions("home-page", _kit.Go("Pick a home", "Open where you live", "home", ButtonStyle.Main));
                return;
            }
            Money there = After(life.PayThere, life.IncomeTaxThere) - life.RentThere - life.OtherThere, now = After(life.PayHome, life.IncomeTaxHome) - life.RentHome - life.OtherHome, more = there - now;
            page.Add("sum", new HeroItem
            {
                Label = "Each month you would have", Value = Words.Money(Words.Size(more)) + (more < Money.Zero ? " less" : " more"), Change = "", Note = "Pay after state tax, less rent and daily life" + (life.PayHome > Money.Zero ? "" : ". You have no job now"),
            });
            void Row(string key, string title, string before, string after) => page.Row(key, title, "Now " + before, after);
            if (life.PayHome > Money.Zero) Row("pay", "Your job comes along and pays", Words.Money(life.PayHome) + " a year", Words.Money(life.PayThere));
            Row("rent", life.Renting + ", rent a month", Words.Money(life.RentHome), Words.Money(life.RentThere));
            Row("other", "Food, transport and the rest a month", Words.Money(life.OtherHome), Words.Money(life.OtherThere));
            Row("income", "State income tax", Tax(life.IncomeTaxHome), Tax(life.IncomeTaxThere));
            Row("property", "Property tax there, a year", Tax(life.PropertyTaxHome), Tax(life.PropertyTaxThere));
            page.Text("how", life.LeavesOwnHome ? "Your own home stays yours, but empty. You can let it, sell it or come back to it. Until you pick a new home you sleep on a friend's couch." : "You rent the same kind of home there. What you own, your businesses and your accounts stay as they are.");
            page.Footer.Add(_kit.Risky("move_city", life.MoveCost <= Money.Zero ? "Move, this time for free" : "Move for " + Words.Money(life.MoveCost), "Move to " + city.Quote.Place, new MoveToCity(city.Quote.Id), ButtonStyle.Main));
        }

        private static Money After(Money yearly, Fix tax) => yearly * ((Fix.One - tax) * Fix.Ratio(1, 12));

        // ---- Trips ------------------------------------------------------------------------------------------

        public async Task AddTravelAsync(Page page)
        {
            page.Title = "Travel";
            TravelView travel = await _kit.Game.GetTravelAsync();
            if (!travel.Exists)
            {
                page.Text("none", "This run has no map.");
                return;
            }
            page.Add("now", new RowItem { Icon = "property", Title = travel.HomePlace, Detail = "Your home city", Tap = _kit.Go("Open", "Open " + travel.HomePlace, "city:" + travel.Home) });
            if (travel.IsAway)
            {
                var card = page.Add("trip", new CardItem
                {
                    Kind = CardKind.Step, Title = travel.IsBound ? "On the way to " + travel.TripPlace : travel.IsThere ? "You are in " + travel.TripPlace : "On the way home from " + travel.TripPlace,
                    Detail = (travel.IsBound ? "You arrive on " + travel.Arrives.Words + " and are" : travel.IsThere ? "You stay until " + travel.Leaves.Words + " and are" : "You are") + " back home on " + travel.BackHome.Words + ".",
                });
                if (travel.IsBound || travel.IsThere) card.Actions.Add(_kit.Act(travel.IsBound ? "Turn back" : "Go home now", "Start the way home now", new GoHome()));
                if (travel.IsThere) card.Actions.Add(_kit.Go("Look around", "Open " + travel.TripPlace, "city:" + travel.TripCity));
            }
            page.Text("why", "While you are in a state or a country you can bid at its auctions, and owners there take " + Words.Percent(GameWorld.VisitDiscount, "0") + " less because you came to see them. Your businesses, orders and rents go on without you, but an employer does not pay for workdays away.");
            if (travel.IsAway && travel.Now < 0) return;
            page.Heading("Where to?");
            CountryView country = await _kit.Game.GetCountryAsync();
            if (country.Abroad.Count > 0)
            {
                var where = page.Add("where", new ChipsItem());
                foreach (bool abroad in new[] { false, true })
                {
                    bool target = abroad;
                    PageButton chip = PageButton.Do(abroad ? "Other countries" : "United States", abroad ? "Show other countries" : "Show the United States", () => { _abroad = target; return ""; });
                    chip.Selected = _abroad == abroad;
                    where.Choices.Add(chip);
                }
            }
            foreach (StateView state in ByName(_abroad && country.Abroad.Count > 0 ? country.Abroad : country.AtHome))
            {
                foreach (int index in state.Cities)
                {
                    if (index == travel.Now) continue;
                    CityQuote city = country.Cities[index];
                    page.Add("to " + index, new RowItem { Title = city.Name, Detail = state.Name + (city.Mine > 0 ? ", " + Words.Count(city.Mine, "lot") + " of yours" : ""), Value = index == travel.Home ? "Home" : "", Tap = index == travel.Home ? _kit.Act("Go", "Go home now", new GoHome()) : _kit.Sheet("Plan", "Plan a trip to " + city.Place, "trip:" + index) });
                }
            }
        }

        internal static List<StateView> ByName(List<StateView> states)
        {
            var sorted = new List<StateView>(states);
            sorted.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return sorted;
        }

        private static string NameOf(TripWay way) => way == TripWay.Drive ? "Drive" : way == TripWay.Fly ? "Fly" : way == TripWay.Charter ? "Charter a jet" : "Your own aircraft";
        private static string Hours(int hours) => hours < 24 ? Words.Count(hours, "hour") : hours % 24 == 0 ? Words.Count(hours / 24, "day") : Words.Count(hours / 24, "day") + " and " + Words.Count(hours % 24, "hour");

        public async Task AddTripAsync(Page page, string about)
        {
            TripPlanView? found = await _kit.Game.GetTripPlanAsync(Number(about), _nights);
            page.Title = "Plan a trip";
            if (found == null)
            {
                TravelView travel = await _kit.Game.GetTravelAsync();
                page.Text("none", travel.IsBound || travel.IsAway && travel.Now < 0 ? "You are on the way. You are back home on " + travel.BackHome.Words + "." : "You are there now.", Tone.Normal);
                page.Actions("travel", _kit.Go("See your trip", "Open travel", "travel", ButtonStyle.Main));
                return;
            }
            TripPlanView plan = found;
            page.Title = plan.Place;
            page.Subtitle = Words.Number(plan.Miles) + " miles from " + plan.From;
            JourneyView chosen = plan.Ways.Find(way => way.Way == _way && way.IsPossible) ?? plan.Ways.Find(way => way.Way == TripWay.Fly)!;
            page.Add("nights", new StepperItem
            {
                Title = "Nights", Detail = plan.HasBed ? "Free, because you have an empty home there" : "A hotel costs " + Words.Money(plan.Night) + " a night", Value = Words.Number(_nights),
                Less = PageButton.Do("One night less", "One night less", () => { _nights = Math.Max(1, _nights - 1); return ""; }), More = PageButton.Do("One night more", "One night more", () => { _nights = Math.Min(GameWorld.MostNights, _nights + 1); return ""; }),
            });
            page.Heading("How to get there");
            foreach (JourneyView way in plan.Ways)
            {
                TripWay target = way.Way;
                page.Add("way " + (int)way.Way, new RowItem
                {
                    Title = NameOf(way.Way), Detail = way.IsPossible ? Hours(way.Hours) + " each way" + (way.Way == TripWay.Drive && way.Hours > 24 ? ", with nights on the road" : "") : way.Way == TripWay.Own ? "Too far for what you own" : "No road goes there", Value = way.IsPossible ? Words.Money(way.Cost) : "", Note = way.IsPossible ? "for the whole trip" : "", NoteTone = Tone.Quiet,
                    Chosen = way == chosen, Tap = way.IsPossible ? PageButton.Do("Choose", "Choose: " + NameOf(way.Way), () => { _way = target; return ""; }) : null,
                });
            }
            page.Add("sums", new FiguresItem().Add("You arrive", chosen.Arrives.Words).Add("Back home", chosen.Home.Words).Add("In your bank account", Words.Money(plan.Cash)));
            if (chosen.LostPay > Money.Zero) page.Text("job", "Your job does not pay for days away. This trip takes up to " + Words.Count(chosen.Workdays, "workday") + ", about " + Words.Money(chosen.LostPay) + " before tax.");
            page.Text("there", "There you can bid at auctions all over " + TradeCountry.NameIn(plan.StateName) + ", and owners take " + Words.Percent(GameWorld.VisitDiscount, "0") + " less. You can turn back at any time, but the money is spent.");
            if (chosen.Cost > plan.Cash) page.Text("cash", "You need " + Words.Money(chosen.Cost - plan.Cash) + " more in your bank account.", Tone.Warning);
            page.Footer.Add(_kit.Act("Go for " + Words.Money(chosen.Cost), "Go to " + plan.Place, new TakeTrip(plan.CityId, chosen.Way, _nights), ButtonStyle.Main));
        }

        // ---- Offices ----------------------------------------------------------------------------------------

        private static readonly string[] Levels = { "Nobody", "A beginner", "An experienced one", "One of the best" };

        public async Task AddOfficesAsync(Page page)
        {
            page.Title = "Your offices";
            TravelView travel = await _kit.Game.GetTravelAsync();
            page.Text("about", "An office in a state or a country has people who bid at auctions, sit down with owners, find bargains and look after your buildings, so you do not have to be there. One office is enough for all of it.", Tone.Normal);
            foreach (OfficeView office in travel.Offices)
                page.Add("office " + office.State, new RowItem { Icon = "companies", Title = office.StateName, Detail = office.Place + "\n" + People(office), Value = Words.Money(office.Monthly), Note = "a month", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open your office in " + TradeCountry.NameIn(office.StateName), "office:" + office.State) });
            PageButton state = _kit.Go("Pick a state", "Pick a state for an office", "states", travel.Offices.Count == 0 ? ButtonStyle.Main : ButtonStyle.Second);
            if ((await _kit.Game.GetCountryAsync()).Abroad.Count > 0) page.Actions("new", state, _kit.Go("Pick a country", "Pick another country for an office", "nations"));
            else page.Actions("new", state);
        }

        private static string People(OfficeView office)
        {
            var parts = new List<string>();
            if (office.DealMaker > 0) parts.Add("a deal maker");
            if (office.Scout > 0) parts.Add("a scout");
            if (office.Managers > 0) parts.Add(Words.Count(office.Managers, "property manager"));
            string all = parts.Count == 0 ? "Nobody works there yet" : string.Join(", ", parts);
            return char.ToUpperInvariant(all[0]) + all.Substring(1);
        }

        public async Task AddOfficeAsync(Page page, string about)
        {
            OfficeView? found = await _kit.Game.GetOfficeAsync(Number(about));
            page.Title = "Your office";
            if (found == null)
            {
                page.Text("none", "There is no such state.");
                return;
            }
            OfficeView office = found;
            page.Title = "Office in " + TradeCountry.NameIn(office.StateName);
            if (!office.IsOpen)
            {
                page.Text("about", "People who work for you in " + TradeCountry.NameIn(office.StateName) + " do there what you would have to travel for. They can also save you agents' fees and find places that cost less than they are worth.", Tone.Normal);
                AddSites(page, office, "Open an office");
                page.Heading("Then you can hire");
                page.Row("deal", "A deal maker", "Bids at auctions for you, and gets " + Words.Percent(office.DealMakers[1].GetsOff, "0.0") + " to " + Words.Percent(office.DealMakers[3].GetsOff, "0.0") + " off prices", Words.Short(office.DealMakers[1].MonthlyPay) + " to " + Words.Short(office.DealMakers[3].MonthlyPay));
                page.Row("scout", "A scout", "Lists " + office.Scouts[1].Finds + " to " + office.Scouts[3].Finds + " places below their value every month", Words.Short(office.Scouts[1].MonthlyPay) + " to " + Words.Short(office.Scouts[3].MonthlyPay));
                page.Row("manager", "Property managers", "Each looks after " + Office.TenantsEach + " tenants, instead of agents who take 8% of the rent", Words.Short(office.ManagerPay));
                page.Text("month", "Pay is for one month. The first bill covers the rest of this month, and then one comes on the first of every month.");
                return;
            }
            page.Subtitle = office.Place + (office.Lot >= 0 ? ", " + office.Address : ", rented rooms");
            page.Add("cost", new FiguresItem().Add("All costs a month", Words.Money(office.Monthly)).Add("Rooms alone", Words.Money(office.Rooms)).Add("Next bill", "On the first").Add("In your bank account", Words.Money(office.Cash)));

            page.Heading("Deal maker", _kit.Term("deal_maker"));
            page.Text("deal-about", office.DealMaker > 0 ? office.DealMakerName + " bids at auctions for you and sits down with owners, all over " + TradeCountry.NameIn(office.StateName) + "." : "Without one you have to be in " + TradeCountry.NameIn(office.StateName) + " to bid at auctions.");
            foreach (StaffChoiceView choice in office.DealMakers) AddLevel(page, office, OfficeJob.DealMaker, choice, choice.Level == 0 ? "You travel there yourself" : "Gets " + Words.Percent(choice.GetsOff, "0.0") + " off what owners ask");
            page.Heading("Scout", _kit.Term("scout"));
            foreach (StaffChoiceView choice in office.Scouts) AddLevel(page, office, OfficeJob.Scout, choice, choice.Level == 0 ? "You look around yourself" : "Up to " + choice.Finds + " places below their value");
            if (office.Scout > 0)
            {
                page.Heading("What " + office.ScoutName + " found");
                foreach (FindView find in office.Finds)
                {
                    page.Add("find " + find.Lot.Number, new RowItem
                    {
                        Title = find.Lot.Address, Detail = find.Lot.Kind + " in " + find.Lot.City + "\nWorth " + Words.Money(find.Value) + ", asks " + Words.Money(find.Lot.Asking), Value = Words.Money(find.Try), Note = "try this", NoteTone = Tone.Accent, Tap = _kit.Go("Open", "Open " + find.Lot.Address, "lot:" + find.Lot.Number),
                    });
                }
                if (office.Finds.Count == 0) page.Text("no-finds", "Nothing in " + TradeCountry.NameIn(office.StateName) + " costs clearly less than it is worth right now.");
            }
            page.Heading("Property managers", _kit.Term("property_manager"));
            PageButton To(string label, int count) => _kit.Act(label, label, new StaffOffice(office.StateId, OfficeJob.Manager, Math.Max(0, count)));
            page.Add("managers", new StepperItem { Holds = false, Title = "Property managers", Detail = Words.Money(office.ManagerPay) + " a month each, for " + Office.TenantsEach + " tenants", Value = Words.Number(office.Managers), Less = To("One fewer", office.Managers - 1), More = To("One more", office.Managers + 1) });
            page.Add("tenants", new FiguresItem().Add("Your tenants there", Words.Number(office.Tenants)).Add("They look after", Words.Number(office.Covered)).Add("Agents' fees saved", Words.Money(office.Saved) + " a month").Add("Still paid to agents", Words.Money(office.AgentFees) + " a month"));
            int needed = (office.Tenants + Office.TenantsEach - 1) / Office.TenantsEach;
            page.Text("managers-about", office.Tenants == 0 ? "You have no buildings here that an agent looks after." : "All of your tenants here need " + Words.Count(needed, "property manager") + ". They pay off once the fees they save are more than their pay." + (office.Lot < 0 ? " Rented rooms hold " + office.MostManagers + "." : ""));

            AddSites(page, office, "Move the office");
            page.Actions("close", _kit.Risky("close_office", "Close it", "Close your office in " + TradeCountry.NameIn(office.StateName), new CloseOffice(office.StateId), ButtonStyle.Quiet));
        }

        private void AddLevel(Page page, OfficeView office, OfficeJob job, StaffChoiceView choice, string does) => page.Add((job == OfficeJob.DealMaker ? "deal " : "scout ") + choice.Level, new RowItem
        {
            Title = Levels[choice.Level], Detail = does, Value = choice.Level == 0 ? "" : Words.Money(choice.MonthlyPay), Note = choice.Level == 0 ? "" : "a month", NoteTone = Tone.Quiet, Chosen = choice.Chosen,
            Tap = choice.Chosen ? null : _kit.Act(choice.Level == 0 ? "Let go" : "Hire", choice.Level == 0 ? "Work without one" : "Hire " + Levels[choice.Level].ToLowerInvariant(), new StaffOffice(office.StateId, job, choice.Level)),
        });

        private void AddSites(Page page, OfficeView office, string heading)
        {
            page.Heading(heading);
            foreach (OfficeSiteView site in office.Sites)
            {
                page.Add("site " + site.City + " " + site.Lot, new RowItem
                {
                    Title = site.Lot < 0 ? "Rented rooms in " + site.Place : "Your building at " + site.Address, Detail = Words.Money(site.SetUp) + " to set up" + (site.Lot < 0 ? "" : "\nIt takes one unit of the building"), Value = Words.Money(site.Monthly), Note = "a month", NoteTone = Tone.Quiet, Chosen = site.Current,
                    Tap = site.Current ? null : _kit.Act("Choose", (office.IsOpen ? "Move the office to " : "Open an office in ") + site.Place, new OpenOffice(site.CityId, site.Lot)),
                });
            }
            if (!office.Sites.Exists(site => site.Lot >= 0)) page.Text("own", "In an office building of your own with an empty unit you pay no rent, and there is room for as many property managers as you like.");
        }
    }
}
