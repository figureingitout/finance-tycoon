using System;
using System.Collections.Generic;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Firms;
using Tycoon.Sim.Life;
using Tycoon.Sim.Property;
using Tycoon.Sim.Tax;
using CountrySettings = Tycoon.Sim.Contracts.CountrySettings;

namespace Tycoon.Sim.World
{
    /// <summary>Other countries: what their economies do to buildings, their taxes, and what works differently there.</summary>
    public sealed partial class GameWorld
    {
        /// <summary>Banks at home lend a smaller part of the price abroad, and want more for it where more can go wrong.</summary>
        private static readonly Fix LessLentAbroad = Fix.Ratio(15, 100), LoanExtraAbroad = Fix.Ratio(1, 100), RiskInLoans = Fix.Ratio(1, 2);
        private const string HomeOnly = "You can own buildings abroad, but you live at home in the United States.";

        /// <summary>What a country's economy does today, by its place in the list of nations.</summary>
        private Outlook OutlookOf(int nation)
        {
            if (!(MoneyOf(Settings.Map!.Nations[nation]) is Country country)) return Outlook.Still;
            CountrySettings item = country.Settings;
            return new Outlook(Contracts.Foreign.Level(country.Index), country.PriceLevel, country.PublishedGap, country.PublicInflation, country.BaseRate, item.InflationTarget + item.NeutralRealRate, item.NeutralRealRate);
        }

        /// <summary>The economy behind the money that is used in a country, or null in a world without other money.</summary>
        public Country? MoneyOf(Nation nation)
        {
            if (_contracts == null) return null;
            foreach (Country country in _contracts.Foreign.Countries) if (country.Settings.Id == nation.Money) return country;
            return null;
        }

        /// <summary>How prices in a city moved against those at home since the first day, both in dollars. 1 at home.</summary>
        public Fix CostsAgainstHome(int city)
        {
            if (!Map.IsAbroad(city)) return Fix.One;
            Economy economy = Estate.Market.EconomyOf(city);
            return economy.Level * economy.Rate / _macro.PriceLevel;
        }

        /// <summary>A country of the trade list, as the map knows it.</summary>
        public Nation NationOfTrade(int country) => Settings.Map!.Nations[_trade!.Settings.Countries[country].Nation];

        private Surroundings AroundBusinesses(int country)
        {
            Nation nation = NationOfTrade(country);
            Economy economy = Estate.Market.EconomyOf(Map.States[nation.State].Cities[0]);
            return new Surroundings(economy.CostNow, economy.Level * economy.Rate / _macro.PriceLevel, economy.Size, economy.Gap, nation.BusinessTax);
        }

        private (IReadOnlyList<string>, IReadOnlyList<string>) PeopleIn(int country) => (NationOfTrade(country).Owners, NationOfTrade(country).FirstNames);

        /// <summary>True if a business works where a building stands: in the same region at home, or in the same country.</summary>
        public bool IsNear(Firm firm, int lot) => firm.IsAbroad ? NationOfTrade(firm.Country) == Map.NationOf(Estate.CityOf(lot)) : firm.Region == RegionOf(lot);

        /// <summary>What building on a lot abroad costs against the prices of the first year at home.</summary>
        private Fix BuildingAbroad(int lot) => Estate.Market.EconomyOf(Estate.CityOf(lot)).CostNow;
        private IReadOnlyList<string> NamesAbroad(int lot) => Map.NationOf(Estate.CityOf(lot))!.Owners;

        /// <summary>What a country takes of a month's profit from rent. It counts against the tax at home.</summary>
        private Money TaxRentAbroad(Person person, Holding holding, Money profit)
        {
            if (!(Map.NationOf(Estate.CityOf(holding.Lot)) is Nation nation) || profit <= Money.Zero) return Money.Zero;
            Money tax = profit * nation.RentTax;
            TaxYear year = _taxes.FileOf(person.Actor).Year;
            year.AbroadProfit += profit;
            year.AbroadProfitTax += tax;
            return tax;
        }

        /// <summary>What a country takes of the gain from a sale. The buyer's lawyer keeps it back from the price.</summary>
        private Money TaxGainAbroad(TaxYear year, Holding holding, Money gain, bool isLong)
        {
            if (!(Map.NationOf(Estate.CityOf(holding.Lot)) is Nation nation) || gain <= Money.Zero) return Money.Zero;
            Money tax = gain * nation.GainTax;
            if (isLong) year.AbroadLongGains += gain;
            else year.AbroadShortGains += gain;
            year.AbroadGainsTax += tax;
            return tax;
        }

        /// <summary>The part of a price that banks lend on a building to let abroad, for each band of credit score.</summary>
        private static List<Fix> SharesAbroad(MortgageTerms terms)
        {
            var shares = new List<Fix>();
            foreach (Fix share in terms.LetShare) shares.Add(Fix.Max(Fix.Zero, share - LessLentAbroad));
            return shares;
        }
    }
}
