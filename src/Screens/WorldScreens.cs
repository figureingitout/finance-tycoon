using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Tycoon.Charts;
using Tycoon.Service;
using Tycoon.Sim.Core;

namespace Tycoon.Screens
{
    /// <summary>Other countries: the map of the world, the list of them, and what is different about owning something there.</summary>
    internal sealed class WorldScreens
    {
        private readonly ScreenKit _kit;
        private string _sort = "";

        /// <summary>The map on the Property tab: empty for the player's own country, or a view of the world.</summary>
        private string _view = "";

        public WorldScreens(ScreenKit kit) { _kit = kit; }

        public void Reset() => _sort = _view = "";

        // ---- The map ----------------------------------------------------------------------------------------

        private PageButton See(string view, string label, string words) => PageButton.Do(label, words, () => { _view = view; return ""; });

        /// <summary>The map of the country with its states, or of the world, and the choice between them.</summary>
        public void AddMap(Page page, CountryView country)
        {
            if (country.Abroad.Count > 0)
            {
                var chips = page.Add("which-map", new ChipsItem());
                PageButton chip = See("", "United States", "Show the map of the United States");
                chip.Selected = _view.Length == 0;
                chips.Choices.Add(chip);
                foreach ((string id, string name) in WorldMap.Views)
                {
                    chip = See(id, name, "Show the map: " + name);
                    chip.Selected = _view == id;
                    chips.Choices.Add(chip);
                }
            }
            if (_view.Length == 0 || country.Abroad.Count == 0)
            {
                page.Add("map", new MapItem { Scene = CountryMap.Country(country, state => _kit.Go("Open", "Open " + state.Name, "state:" + state.Index), own => _kit.Go("Open", "Open " + own.Name, "giant:" + own.Number)) });
                page.Add("map-key", new LegendItem { Low = "You own property", High = "You live there", Inks = new List<Ink> { Ink.EdgeLow, Ink.EdgeMiddle } });
                page.Add("states", new RowItem { Icon = "list", Title = "All states", Detail = "Cities and taxes side by side", Tap = _kit.Go("Open", "See all states as a list", "states") });
                return;
            }
            page.Add("map", new MapItem
            {
                Scene = WorldMap.Draw(country, _view, state => _kit.Go("Open", "Open " + state.Name, "state:" + state.Index), part => See(part, "Look closer", "Show this part of the world larger"), See("", "United States", "Show the map of the United States")),
            });
            page.Add("map-key", new LegendItem { Low = "You own something", High = "You live there", Inks = new List<Ink> { Ink.EdgeLow, Ink.EdgeMiddle } });
            page.Text("map-later", "You can buy and do business in " + Words.Number(country.Abroad.Count) + " other countries" + ", the ones with dots for their cities. The rest opens later.");
            page.Add("nations", new RowItem { Icon = "list", Title = "All countries", Detail = "Taxes, money and rents side by side", Tap = _kit.Go("Open", "See all other countries as a list", "nations") });
        }

        // ---- The list ---------------------------------------------------------------------------------------

        private static readonly (string Id, string Label)[] Sorts = { ("", "Name"), ("yield", "Highest rent yield"), ("price", "Cheapest"), ("tax", "Lowest tax on rent"), ("mine", "Yours") };

        private static Fix YieldOf(CountryView country, StateView state)
        {
            Fix all = Fix.Zero;
            foreach (int city in state.Cities) all += country.Cities[city].HomeYield;
            return all * Fix.Ratio(1, state.Cities.Count);
        }

        private static Money PriceOf(CountryView country, StateView state)
        {
            Money all = Money.Zero;
            foreach (int city in state.Cities) all += country.Cities[city].HomePrice;
            return all * Fix.Ratio(1, state.Cities.Count);
        }

        public async Task AddNationsAsync(Page page)
        {
            page.Title = "All countries";
            CountryView country = await _kit.Game.GetCountryAsync();
            List<StateView> all = country.Abroad;
            if (all.Count == 0)
            {
                page.Text("none", "This run has no other countries.");
                return;
            }
            page.Text("about", "You can own land and buildings in each of them. Rents and prices there are in the country's own money, so they are worth more or less to you as it rises and falls.", Tone.Normal);
            var chips = page.Add("sort", new ChipsItem { Title = "Sort by" });
            foreach ((string id, string label) in Sorts)
            {
                string target = id;
                PageButton chip = PageButton.Do(label, "Sort by " + label.ToLowerInvariant(), () => { _sort = target; return ""; });
                chip.Selected = _sort == id;
                chips.Choices.Add(chip);
            }
            all.Sort((a, b) =>
            {
                int order = _sort == "yield" ? YieldOf(country, b).CompareTo(YieldOf(country, a)) : _sort == "price" ? PriceOf(country, a).CompareTo(PriceOf(country, b)) : _sort == "tax" ? a.Abroad!.RentTax.CompareTo(b.Abroad!.RentTax)
                    : _sort == "mine" ? StateScreens.Yours(b).CompareTo(StateScreens.Yours(a)) : 0;
                return order != 0 ? order : string.CompareOrdinal(a.Name, b.Name);
            });
            foreach (StateView state in all)
            {
                NationView nation = state.Abroad!;
                page.Add("nation " + state.Index, new RowItem
                {
                    Title = state.Name, Detail = Cities(country, state) + "\nHomes " + Words.Short(PriceOf(country, state)) + " a square foot \u00B7 " + (nation.RentTax == Fix.Zero ? "No tax on rent" : "Tax on rent " + StateScreens.Tax(nation.RentTax))
                        + (state.Mine > 0 ? "\n" + Words.Count(state.Mine, "lot") + " of yours" : "") + (state.HasOffice ? "\nYou have an office here" : ""),
                    Value = Words.Percent(YieldOf(country, state)), Note = "rent yield", NoteTone = Tone.Quiet, Tap = _kit.Go("Open", "Open " + state.Name, "state:" + state.Index),
                });
            }
        }

        private static string Cities(CountryView country, StateView state)
        {
            var names = new List<string>();
            foreach (int city in state.Cities) names.Add(country.Cities[city].Name);
            return string.Join(", ", names);
        }

        // ---- What is different there ------------------------------------------------------------------------

        /// <summary>The country's money: what it costs today and what that means.</summary>
        public static void AddMoney(Page page, ScreenKit kit, NationView nation)
        {
            if (nation.Money.Length == 0) return;
            string moved = Words.Move(nation.Moved);
            page.Add("money", new RowItem
            {
                Icon = "economy", Title = "Its money: " + nation.ManyMoney, Detail = (nation.IsFixed ? "Its Central Bank keeps the price in dollars fixed" : (moved == "0.0%" ? "As much as at the start" : moved + (nation.Moved < Fix.Zero ? " cheaper" : " dearer") + " than at the start") + (nation.CanCrash ? "\nIt can lose a large part of its value overnight" : "")) + "\nPrices there rise " + Words.Percent(nation.Inflation) + " a year",
                Value = OneCosts(nation), Note = nation.Worth < Fix.Ratio(5, 100) ? "for 100" : "for one", NoteTone = Tone.Quiet, Tap = nation.CurrencyId.Length == 0 ? null : kit.Go("Open", "Open the " + nation.Money, "company:" + nation.CurrencyId),
            });
        }

        /// <summary>What one costs in dollars, or a hundred of those that cost less than a nickel.</summary>
        private static string OneCosts(NationView nation) => "$" + Words.Digits(nation.Worth.ToDecimal() * (nation.Worth < Fix.Ratio(5, 100) ? 100 : 1));

        public static void AddTaxes(Page page, ScreenKit kit, NationView nation, Fix propertyTax) =>
            page.Add("taxes", new FiguresItem().Add("Tax on rent", StateScreens.Tax(nation.RentTax), kit.Term("tax_abroad")).Add("Tax on a gain", StateScreens.Tax(nation.GainTax), kit.Term("tax_abroad"))
                .Add("Property tax a year", StateScreens.Tax(propertyTax), kit.Term("property_tax")).Add("Fees when you buy", Words.Percent(nation.BuyingFee, "0.#")));

        /// <summary>An amount of dollars in the country's money, such as "€1.2 million".</summary>
        public static string Local(NationView nation, Money dollars)
        {
            if (nation.Worth <= Fix.Zero) return "";
            return nation.Sign + Words.Rounded(dollars.Cents / 100m / nation.Worth.ToDecimal());
        }
    }
}
