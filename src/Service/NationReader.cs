using System.Collections.Generic;
using Tycoon.Sim.Contracts;
using Tycoon.Sim.Core;
using Tycoon.Sim.Property;
using Tycoon.Sim.World;
using CountrySettings = Tycoon.Sim.Contracts.CountrySettings;

namespace Tycoon.Service
{
    /// <summary>Another country where the player can own buildings. Its cities and taxes on property are in its <see cref="StateView"/>.</summary>
    public sealed class NationView
    {
        public string Name = "";
        public string About = "";

        /// <summary>europe, asia or americas: the part of the world map that shows it larger.</summary>
        public string Part = "";
        public IReadOnlyList<List<int>> WorldLand = new List<List<int>>();

        /// <summary>What it takes of the profit from rent and of the gain from a sale, and what lawyers and the land office cost a buyer.</summary>
        public Fix RentTax;
        public Fix GainTax;
        public Fix BuyingFee;

        /// <summary>Its money, such as euro, euros and the sign. Empty in a run without other money.</summary>
        public string Money = "";
        public string ManyMoney = "";
        public string Sign = "";

        /// <summary>What one costs in dollars today, and how far that moved since the first day.</summary>
        public Fix Worth;
        public Fix Moved;

        /// <summary>True if its Central Bank keeps the price in dollars where it is.</summary>
        public bool IsFixed;
        public Fix Inflation;

        /// <summary>The currency to trade, or empty.</summary>
        public string CurrencyId = "";
        public bool CanCrash;
    }

    internal static class NationReader
    {
        /// <summary>Null for a state at home.</summary>
        public static NationView? Of(GameWorld world, State state)
        {
            if (!(state.Abroad is Nation nation)) return null;
            var view = new NationView { Name = state.Name, About = nation.About, Part = nation.Part, WorldLand = nation.WorldLand, RentTax = nation.RentTax, GainTax = nation.GainTax, BuyingFee = nation.BuyingFee };
            if (!(world.MoneyOf(nation) is Country country)) return view;
            CountrySettings item = country.Settings;
            Fix level = world.Contracts.Foreign.Level(country.Index);
            view.Money = item.Money.One;
            view.ManyMoney = item.Money.Many;
            view.Sign = item.Money.Sign;
            view.Worth = item.Money.Dollars * level;
            view.Moved = level - Fix.One;
            view.IsFixed = item.FollowsDollar;
            view.Inflation = country.PublicInflation;
            view.CanCrash = item.CrashChance > Fix.Zero;
            foreach (Contract contract in world.Contracts.Contracts)
            {
                if (contract.Settings.Kind == ContractKind.Currency && contract.Settings.Of == country.Index) view.CurrencyId = contract.Id;
            }
            return view;
        }
    }
}
